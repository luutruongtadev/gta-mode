using System;
using System.Collections.Generic;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace VehicleTheft
{
    /// <summary>
    /// App "CarScan" trên điện thoại:
    ///  - Điện thoại F2 (mod SmartPhone) và ô app trên màn hình chính iFruit gốc (cần thư viện iFruit Jailbreak, không có thì bỏ qua).
    ///  - Mở app = quét xe đang nhìn (tia từ camera, không trúng thì xe gần nhất phía trước).
    ///  - Thẻ thông tin kiểu GTA 6 hiện NGAY TRÊN XE vài giây: tên, mức bảo mật, khóa, báo động, định vị, giá bán lại, dụng cụ cần.
    ///  - Trong app: đặt mua dụng cụ online (đắt hơn, giao sau 1 phút), chỉ đường tới tiệm kim khí.
    /// </summary>
    public partial class Main
    {
        private IFruitBridge _scanIFruit;
        private int _cardMs;
        private Vehicle _scanCar;
        private int _scanAt = -100000;
        private readonly WorldPrompt _card = new WorldPrompt();

        // Kết quả quét gần nhất (chuỗi dựng một lần lúc quét, không dựng mỗi frame)
        private string _scanName, _scanTier, _scanLock, _scanAlarm, _scanTracker, _scanResale, _scanTool, _scanStatus;
        private bool _scanEligible;

        private readonly List<Action> _scanActions = new List<Action>();
        private readonly List<string> _scanTexts = new List<string>();
        private readonly List<bool> _scanEnabled = new List<bool>();

        private void InitCarScan()
        {
            _cardMs = Math.Max(2, Settings.GetValue("CarScan", "CardSeconds", 10)) * 1000;
            _card.Accent = Color.FromArgb(255, 170, 110, 255);
            _card.Key = null;
            ModBus.RegisterPhoneApp("carscan", "CarScan", unchecked((int)0xFFAA6EFF), ScanAppItems);
            if (Settings.GetValue("CarScan", "IFruitHomeApp", true))
                _scanIFruit = new IFruitBridge("VehicleTheft", "CarScan", Settings.GetValue("CarScan", "IFruitAppIcon", "Trackify"),
                    ScanIFruitOpened, ScanIFruitSelect, () => _scanIFruit.Close());
        }

        private void ShutdownCarScan()
        {
            ModBus.UnregisterPhoneApp("carscan");
            _scanIFruit?.Shutdown();
        }

        private void TickCarScanApp() => _scanIFruit?.Tick(Game.GameTime);

        // ------------------------------------------------------------------ quét

        private static Vehicle FindTarget(Ped player)
        {
            Vector3 cam = GameplayCamera.Position;
            RaycastResult r = World.Raycast(cam, cam + GameplayCamera.Direction * 60f, IntersectFlags.Vehicles, player);
            if (r.DidHit && r.HitEntity is Vehicle hit && hit.Exists()) return hit;

            // Không trúng: xe gần nhất phía trước mặt trong 15m
            Vehicle best = null;
            float bestD = float.MaxValue;
            foreach (Vehicle v in World.GetNearbyVehicles(player.Position, 15f))
            {
                if (v == player.CurrentVehicle) continue;
                Vector3 to = v.Position - player.Position;
                float d = to.Length();
                if (d < 0.1f || Vector3.Dot(to / d, player.ForwardVector) < 0.4f) continue;
                if (d < bestD) { bestD = d; best = v; }
            }
            return best;
        }

        private void Scan()
        {
            _scanAt = Game.GameTime;
            Ped player = ModUtil.PlayerPed;
            Vehicle v = FindTarget(player);
            _scanCar = v;
            _card.Clear();
            _card.Selected = -1;
            if (v == null) return;

            _scanName = v.LocalizedName;
            if (string.IsNullOrEmpty(_scanName) || _scanName == "NULL") _scanName = v.DisplayName;
            _scanEligible = Eligible(v);
            _card.Add("CARSCAN", null, true);
            RegEntry mine = EntryOf(v);
            if (mine != null)
            {
                _scanTier = "Xe cua ban";
                _scanStatus = "Da dang ky · bien " + mine.Plate;
                _scanLock = _scanAlarm = _scanTracker = _scanResale = _scanTool = null;
                _card.Add(_scanName.ToUpperInvariant(), "XE CUA BAN");
                _card.Add("DA DANG KY", "BIEN " + mine.Plate);
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                return;
            }
            if (!_scanEligible)
            {
                _scanTier = "Khong the trom";
                _scanStatus = null;
                _scanLock = _scanAlarm = _scanTracker = _scanResale = _scanTool = null;
                _card.Add(_scanName.ToUpperInvariant(), "XE CA NHAN / NHIEM VU / CONG VU");
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                return;
            }

            CarState st = Decide(v);
            bool locked = st.LockedByUs && v.LockStatus == VehicleLockStatus.CannotEnter;
            _scanTier = TheftRules.TierName(st.Tier);
            _scanLock = locked ? "Dang khoa" : "Khong khoa";
            _scanAlarm = st.Alarm ? "Co bao dong" : "Khong bao dong";
            _scanTracker = st.Tracker ? "Co dinh vi" : "Khong dinh vi";
            _scanResale = "~$" + TheftRules.Resale(st.Price, st.Tier).ToString("N0");
            _scanTool = TheftRules.ToolHint(st.Tier, locked);
            _scanStatus = st.Reported ? "Xe trom · da bi bao mat" : "Chua bi bao mat";

            _card.Add(_scanName.ToUpperInvariant(), _scanTier.ToUpperInvariant() + " · GIA ~$" + st.Price.ToString("N0"));
            _card.Add(_scanLock.ToUpperInvariant(), "KHOA", false, !locked);
            _card.Add(_scanAlarm.ToUpperInvariant(), "BAO DONG", false, !st.Alarm);
            _card.Add(_scanTracker.ToUpperInvariant(), "DINH VI", false, !st.Tracker);
            _card.Add(_scanResale, "GIA BAN LAI");
            _card.Add(_scanTool.ToUpperInvariant(), "DUNG CU");
            if (_regOn) _card.Add(st.Reported ? "DA BI BAO MAT" : "CHUA BI BAO MAT", "TINH TRANG", false, !st.Reported);
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
        }

        /// <summary>Vẽ thẻ trên xe vừa quét trong vài giây (alpha mờ dần theo khoảng cách).</summary>
        private void TickCarScanCard(Ped player)
        {
            Vehicle v = _scanCar;
            if (v == null || _card.Count == 0) return;
            if (!v.Exists() || Game.GameTime - _scanAt > _cardMs) { _scanCar = null; return; }
            Vector3 top = v.Position + new Vector3(0f, 0f, v.Model.Dimensions.frontTopRight.Z + 0.9f);
            int alpha = PromptRules.DistanceAlpha(player.Position.DistanceTo(v.Position), 25f, 60f);
            int left = _cardMs - (Game.GameTime - _scanAt);
            if (left < 1000) alpha = alpha * Math.Max(0, left) / 1000;
            _card.Draw(top, alpha);
        }

        // ------------------------------------------------------------------ danh sách app

        private static Tuple<string, string, Action> Row(string title, string sub, Action act = null) => Tuple.Create(title, sub, act);

        private List<Tuple<string, string, Action>> ScanAppItems()
        {
            // Mở app (hoặc quay lại sau vài giây) thì tự quét xe đang nhìn
            if (Game.GameTime - _scanAt > 3000) Scan();
            var l = new List<Tuple<string, string, Action>>();
            l.Add(Row("--- Xe dang nhin", null));
            if (_scanCar == null || !_scanCar.Exists())
                l.Add(Row("Khong thay xe", "Huong camera vao xe roi bam Quet lai"));
            else
            {
                l.Add(Row(_scanName, _scanTier));
                if (_scanLock == null && _scanStatus != null && !_scanEligible) l.Add(Row("Tinh trang", _scanStatus));
                else if (_scanEligible)
                {
                    l.Add(Row("Khoa", _scanLock));
                    l.Add(Row("Bao dong", _scanAlarm));
                    l.Add(Row("Dinh vi", _scanTracker));
                    l.Add(Row("Gia ban lai", _scanResale));
                    l.Add(Row("Dung cu", _scanTool));
                    if (_regOn) l.Add(Row("Tinh trang", _scanStatus));
                }
                else l.Add(Row("Xe ca nhan / nhiem vu / cong vu", "Khong trom duoc"));
            }
            l.Add(Row("Quet lai", "Quet xe dang nhin, the hien tren xe", Scan));
            AddRegistryRows(l);

            l.Add(Row("--- Do nghe", null));
            l.Add(Row("Dang co", $"Slim Jim x{ToolCount(ToolSlimJim)} · May sao chep: {(HasTool(ToolCloner) ? "co" : "chua")}"));
            AddOrderRow(l, ToolSlimJim, _priceSlim);
            AddOrderRow(l, ToolCloner, _priceCloner);
            if (_orderSlim > 0 || _orderCloner > 0)
                l.Add(Row("Dang giao hang", $"Con {Math.Max(0, (_orderArrive - Game.GameTime) / 1000)} giay"));
            l.Add(Row("Chi duong toi YouTool", "Tiem kim khi Grand Senora", () =>
            {
                World.WaypointPosition = _shopPos;
                Notification.Show("Da dat diem den: tiem kim khi YouTool.");
            }));
            return l;
        }

        private void AddOrderRow(List<Tuple<string, string, Action>> l, string id, int price)
        {
            string why = CannotBuy(id);
            string name = GtaMods.Core.Inventory.NameOf(id);
            if (why != null) l.Add(Row("Dat " + name, why));
            else l.Add(Row($"Dat {name} ${OnlinePrice(price):N0}", $"Giao sau {_orderDelayMs / 1000} giay", () => Buy(id, true)));
        }

        // ------------------------------------------------------------------ ô app iFruit

        private void ScanIFruitOpened() => RebuildScanIFruit(-1);

        private void ScanIFruitSelect(int row)
        {
            if (row < 0 || row >= _scanActions.Count || _scanActions[row] == null) return;
            _scanActions[row]();
            RebuildScanIFruit(row);
        }

        private void RebuildScanIFruit(int keepRow)
        {
            _scanActions.Clear();
            _scanTexts.Clear();
            _scanEnabled.Clear();
            int first = -1;
            foreach (var it in ScanAppItems())
            {
                bool action = it.Item3 != null;
                if (action && first < 0) first = _scanTexts.Count;
                _scanActions.Add(it.Item3);
                _scanTexts.Add(PhoneRow(it.Item1, it.Item2, action));
                _scanEnabled.Add(action);
            }
            int sel = keepRow >= 0 && keepRow < _scanTexts.Count ? keepRow : Math.Max(0, first);
            _scanIFruit.SetRows(_scanTexts, _scanEnabled, sel, "CarScan");
        }

        /// <summary>Mỗi dòng iFruit chỉ có một chuỗi: "[ Nhom ]", "Tieu de: chi tiet" (dòng thông tin), "Tieu de" (dòng bấm được).</summary>
        internal static string PhoneRow(string title, string sub, bool action)
        {
            string t = title ?? "";
            string text = t.StartsWith("---") ? "[ " + t.Trim('-', ' ') + " ]"
                : !action && !string.IsNullOrEmpty(sub) ? t + ": " + sub : t;
            return text.Length > 40 ? text.Substring(0, 38) + ".." : text;
        }
    }
}
