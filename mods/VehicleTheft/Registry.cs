using System;
using System.Collections.Generic;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace VehicleTheft
{
    /// <summary>
    /// Đăng ký xe kiểu GTA 6:
    ///  - Hai xưởng (Los Santos, Sandy Shores; có biểu tượng trên bản đồ). Lái xe trộm vào, dừng lại: chữ thao tác ngay tại xưởng.
    ///  - ĐĂNG KÝ: sơn lại (chọn màu), biển số mới, xe thành xe của bạn. Lần đầu miễn phí, sau đó % giá xe.
    ///  - Xưởng không nhận xe còn ĐỊNH VỊ: GỠ ĐỊNH VỊ tốn tiền và phải chờ (định vị vẫn báo cảnh sát trong lúc chờ).
    ///    Xe sang chỉ gỡ được khi đã có uy tín (đã đăng ký đủ số xe).
    ///  - Không nhận khi đang bị truy nã, có cảnh sát gần, xe quá hỏng, xe nhiệm vụ / công vụ.
    ///  - Xe đã đăng ký: lưu theo BIỂN SỐ (mẫu xe, màu, đồ độ). Gọi xe / lấy lại xe bị phá hủy trong app CarScan.
    ///  - Đổi biển (xe đã đăng ký) để biển cũ trong hồ sơ truy nã (RealisticWanted) không còn khớp.
    ///  - Tùy chọn (mặc định TẮT): cảnh sát quét biển xe trộm đã bị báo mất.
    /// Xe của mod không bao giờ bị xóa: trả xe về chỉ bỏ ghim (game tự dọn khi bạn đi xa).
    /// </summary>
    public partial class Main
    {
        private sealed class Shop
        {
            public string Name;
            public Vector3 Pos;
            public Blip Blip;
        }

        private const string SaveSection = "VehicleRegistry";
        private static readonly Color RegColor = Color.FromArgb(255, 90, 200, 255);

        private bool _regOn;
        private readonly List<Shop> _shops = new List<Shop>();
        private readonly List<RegEntry> _reg = new List<RegEntry>();
        private readonly Dictionary<string, RegEntry> _regByPlate = new Dictionary<string, RegEntry>(StringComparer.Ordinal);
        private int _regEver;        // số xe đã từng đăng ký (uy tín với xưởng)
        private int _maxCars, _regPct, _feeMid, _feeLux, _secMid, _secLux, _luxNeed, _plateFee, _recoverPct, _recoverMs, _callMs;
        private bool _plateScan;
        private int _plateScanChance, _plateScanCooldownMs;

        // Xe đã đăng ký đang ở ngoài thế giới (chỉ trong phiên chơi)
        private Vehicle _activeCar;
        private RegEntry _activeEntry;
        private Blip _activeBlip;
        private readonly Dictionary<string, int> _readyAt = new Dictionary<string, int>(StringComparer.Ordinal); // lấy lại xe: sẵn sàng lúc
        private RegEntry _callEntry;
        private int _callAt;

        // Xưởng
        private readonly WorldPrompt _regWp = new WorldPrompt();
        private readonly int[] _regActs = new int[WorldPrompt.MaxLines];
        private const int RActRegister = 1, RActPaint = 2, RActTracker = 3, RActPlate = 4, RActUnregister = 5;
        private Shop _atShop;
        private Vehicle _shopCar;
        private int _paint;
        private int _nextShopCheck;
        private string _shopBlock;   // lý do xưởng từ chối (tính 2 lần / giây)
        private bool _shopBlockChanged;

        // Gỡ định vị
        private Vehicle _trkCar;
        private CarState _trkSt;
        private int _trkStart, _trkMs, _trkFee;

        private int _nextRegTick, _plateScanBlockUntil, _nextSave;

        private void InitRegistry()
        {
            _regOn = Settings.GetValue("Registry", "Enabled", true);
            if (!_regOn) return;
            _maxCars = Math.Max(1, Settings.GetValue("Registry", "MaxCars", 10));
            _regPct = Settings.GetValue("Registry", "RegisterPercent", 5);
            _feeMid = Settings.GetValue("Registry", "TrackerFeeMid", 1500);
            _feeLux = Settings.GetValue("Registry", "TrackerFeeLuxury", 6000);
            _secMid = Math.Max(1, Settings.GetValue("Registry", "TrackerSecondsMid", 30));
            _secLux = Math.Max(1, Settings.GetValue("Registry", "TrackerSecondsLuxury", 60));
            _luxNeed = Settings.GetValue("Registry", "LuxuryTrackerNeedsRegistered", 3);
            _plateFee = Settings.GetValue("Registry", "PlateChangeFee", 500);
            _recoverPct = Settings.GetValue("Registry", "RecoverPercent", 3);
            _recoverMs = Math.Max(0, Settings.GetValue("Registry", "RecoverMinutes", 3)) * 60_000;
            _callMs = Math.Max(0, Settings.GetValue("Registry", "CallSeconds", 15)) * 1000;
            _plateScan = Settings.GetValue("Registry", "PolicePlateScan", false);
            _plateScanChance = Settings.GetValue("Registry", "PlateScanChancePerSecond", 25);
            _plateScanCooldownMs = Math.Max(5, Settings.GetValue("Registry", "PlateScanCooldownSeconds", 60)) * 1000;

            AddShop("Shop1", "Xuong Hayes (dang ky xe)", 481.5f, -1317.6f, 29.2f);
            AddShop("Shop2", "Xuong Sandy Shores (dang ky xe)", 1380.0f, 3610.0f, 34.9f);
            _regWp.Accent = RegColor;
            LoadRegistry();
        }

        private void AddShop(string key, string name, float x, float y, float z)
        {
            if (!Settings.GetValue("Registry", key + "Enabled", true)) return;
            var s = new Shop
            {
                Name = Settings.GetValue("Registry", key + "Name", name),
                Pos = new Vector3(Settings.GetValue("Registry", key + "X", x), Settings.GetValue("Registry", key + "Y", y), Settings.GetValue("Registry", key + "Z", z)),
            };
            s.Blip = World.CreateBlip(s.Pos);
            s.Blip.Sprite = (BlipSprite)72; // biểu tượng Pay 'n' Spray (bình xịt sơn)
            s.Blip.Color = BlipColor.Blue;
            s.Blip.IsShortRange = true;
            s.Blip.Name = s.Name;
            _shops.Add(s);
        }

        private void ShutdownRegistry()
        {
            if (!_regOn) return;
            foreach (Shop s in _shops) if (s.Blip != null && s.Blip.Exists()) s.Blip.Delete();
            if (_trkCar != null && _trkFee > 0) { RefundTracker(); }
            ReleaseActive();
            SaveRegistry();
            SaveManager.Flush();
        }

        // ------------------------------------------------------------------ lưu / đọc (khóa = biển số)

        private void LoadRegistry()
        {
            _reg.Clear();
            _regByPlate.Clear();
            int.TryParse(SaveManager.Get(SaveSection, "Ever", "0"), out _regEver);
            int.TryParse(SaveManager.Get(SaveSection, "Count", "0"), out int n);
            for (int i = 0; i < n; i++)
            {
                RegEntry e = RegistryRules.Decode(SaveManager.Get(SaveSection, "Car" + i, ""));
                if (e == null || _regByPlate.ContainsKey(e.Plate)) continue;
                _reg.Add(e);
                _regByPlate[e.Plate] = e;
            }
        }

        private void SaveRegistry()
        {
            int.TryParse(SaveManager.Get(SaveSection, "Count", "0"), out int old);
            SaveManager.Set(SaveSection, "Ever", _regEver.ToString(System.Globalization.CultureInfo.InvariantCulture));
            SaveManager.Set(SaveSection, "Count", _reg.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            for (int i = 0; i < _reg.Count; i++) SaveManager.Set(SaveSection, "Car" + i, RegistryRules.Encode(_reg[i]));
            for (int i = _reg.Count; i < old; i++) SaveManager.Set(SaveSection, "Car" + i, "");
        }

        private static string PlateOf(Vehicle v) =>
            RegistryRules.NormPlate(Function.Call<string>(Hash.GET_VEHICLE_NUMBER_PLATE_TEXT, v));

        /// <summary>Xe đã đăng ký của bạn (đúng biển + đúng mẫu xe).</summary>
        private RegEntry EntryOf(Vehicle v)
        {
            if (!_regOn || v == null || !v.Exists() || _reg.Count == 0) return null;
            if (_activeCar != null && v == _activeCar) return _activeEntry;
            return _regByPlate.TryGetValue(PlateOf(v), out RegEntry e) && e.Model == v.Model.Hash ? e : null;
        }

        private bool IsRegistered(Vehicle v) => EntryOf(v) != null;

        // ------------------------------------------------------------------ ngoại hình xe

        private static RegEntry Snapshot(Vehicle v, string plate, int price, Tier tier)
        {
            Function.Call(Hash.SET_VEHICLE_MOD_KIT, v, 0);
            OutputArgument a = new OutputArgument(), b = new OutputArgument();
            Function.Call(Hash.GET_VEHICLE_COLOURS, v, a, b);
            var e = new RegEntry
            {
                Plate = plate, Model = v.Model.Hash, Price = price, Tier = tier,
                Primary = a.GetResult<int>(), Secondary = b.GetResult<int>(),
                WheelType = Function.Call<int>(Hash.GET_VEHICLE_WHEEL_TYPE, v),
                Tint = Function.Call<int>(Hash.GET_VEHICLE_WINDOW_TINT, v),
                Livery = Function.Call<int>(Hash.GET_VEHICLE_LIVERY, v),
                PlateStyle = Function.Call<int>(Hash.GET_VEHICLE_NUMBER_PLATE_TEXT_INDEX, v),
            };
            a = new OutputArgument(); b = new OutputArgument();
            Function.Call(Hash.GET_VEHICLE_EXTRA_COLOURS, v, a, b);
            e.Pearl = a.GetResult<int>();
            e.WheelColor = b.GetResult<int>();
            e.Name = v.LocalizedName;
            if (string.IsNullOrEmpty(e.Name) || e.Name == "NULL") e.Name = v.DisplayName;

            var mods = new System.Text.StringBuilder();
            for (int t = 0; t <= 49; t++)
            {
                if (t >= 17 && t <= 22) continue; // mod dạng bật / tắt
                int idx = Function.Call<int>(Hash.GET_VEHICLE_MOD, v, t);
                if (idx < 0) continue;
                if (mods.Length > 0) mods.Append(',');
                mods.Append(t).Append(':').Append(idx);
            }
            e.Mods = mods.ToString();
            var tg = new System.Text.StringBuilder();
            foreach (int t in new[] { 18, 20, 22 })
                if (Function.Call<bool>(Hash.IS_TOGGLE_MOD_ON, v, t)) { if (tg.Length > 0) tg.Append(','); tg.Append(t); }
            e.Toggles = tg.ToString();
            return e;
        }

        private static void Apply(Vehicle v, RegEntry e)
        {
            Function.Call(Hash.SET_VEHICLE_MOD_KIT, v, 0);
            if (e.WheelType >= 0) Function.Call(Hash.SET_VEHICLE_WHEEL_TYPE, v, e.WheelType);
            foreach (var kv in RegistryRules.ParseMods(e.Mods)) Function.Call(Hash.SET_VEHICLE_MOD, v, kv.Key, kv.Value, false);
            foreach (int t in RegistryRules.ParseInts(e.Toggles)) Function.Call(Hash.TOGGLE_VEHICLE_MOD, v, t, true);
            Function.Call(Hash.SET_VEHICLE_COLOURS, v, e.Primary, e.Secondary);
            if (e.Pearl >= 0 && e.WheelColor >= 0) Function.Call(Hash.SET_VEHICLE_EXTRA_COLOURS, v, e.Pearl, e.WheelColor);
            if (e.Tint >= 0) Function.Call(Hash.SET_VEHICLE_WINDOW_TINT, v, e.Tint);
            if (e.Livery >= 0) Function.Call(Hash.SET_VEHICLE_LIVERY, v, e.Livery);
            Function.Call(Hash.SET_VEHICLE_NUMBER_PLATE_TEXT_INDEX, v, e.PlateStyle);
            Function.Call(Hash.SET_VEHICLE_NUMBER_PLATE_TEXT, v, e.Plate);
        }

        // ------------------------------------------------------------------ xe đang dùng

        private void SetActive(Vehicle v, RegEntry e)
        {
            if (_activeCar != null && _activeCar != v) ReleaseActive();
            _activeCar = v;
            _activeEntry = e;
            v.IsPersistent = true;
            v.LockStatus = VehicleLockStatus.Unlocked;
            Function.Call(Hash.SET_VEHICLE_NEEDS_TO_BE_HOTWIRED, v, false);
            Function.Call(Hash.SET_VEHICLE_HAS_BEEN_OWNED_BY_PLAYER, v, true);
            if (_activeBlip == null || !_activeBlip.Exists())
            {
                _activeBlip = v.AddBlip();
                _activeBlip.Sprite = v.ClassType == VehicleClass.Motorcycles ? BlipSprite.PersonalVehicleBike : BlipSprite.PersonalVehicleCar;
                _activeBlip.Color = BlipColor.Blue;
                _activeBlip.Name = "Xe cua ban: " + e.Name;
            }
        }

        /// <summary>Bỏ ghim xe đang dùng (không xóa xe: game tự dọn khi bạn đi xa).</summary>
        private void ReleaseActive()
        {
            Vehicle v = _activeCar;
            if (_activeBlip != null && _activeBlip.Exists()) _activeBlip.Delete();
            _activeBlip = null;
            _activeCar = null;
            _activeEntry = null;
            if (v != null && v.Exists()) v.IsPersistent = false; // game không dọn xe khi bạn còn ngồi trong / ở gần
        }

        /// <summary>Gọi khi người chơi vừa vào ghế lái (Main.OnTick).</summary>
        private void RegistryOnEntered(Vehicle v)
        {
            if (!_regOn || v == _activeCar) return;
            RegEntry e = EntryOf(v);
            if (e != null && !e.Destroyed) SetActive(v, e);
        }

        // ------------------------------------------------------------------ vòng lặp

        private void TickRegistry(Ped player)
        {
            if (!_regOn) return;
            int now = Game.GameTime;
            if (ModUtil.Every(ref _nextSave, 1000)) SaveManager.Tick();

            if (now >= _nextRegTick)
            {
                _nextRegTick = now + 1000;
                if (_activeCar != null && (!_activeCar.Exists() || _activeCar.IsDead))
                {
                    if (_activeEntry != null)
                    {
                        _activeEntry.Destroyed = true;
                        SaveRegistry();
                        Notification.Show($"~r~{_activeEntry.Name} bi pha huy.~s~ Lay lai trong app CarScan (mat phi).");
                    }
                    ReleaseActive();
                }
                if (_callEntry != null && now >= _callAt) DeliverCall(player);
                if (_plateScan) TickPlateScan(player);
            }

            if (_trkCar != null) { TickTrackerRemoval(player); return; }
            TickShop(player, now);
        }

        // ------------------------------------------------------------------ xưởng

        private Shop ShopNear(Vector3 p)
        {
            for (int i = 0; i < _shops.Count; i++)
                if (_shops[i].Pos.DistanceTo2D(p) < 6f && Math.Abs(_shops[i].Pos.Z - p.Z) < 4f) return _shops[i];
            return null;
        }

        private void TickShop(Ped player, int now)
        {
            Vehicle v = player.CurrentVehicle;
            Shop shop = v != null && v.Driver == player ? ShopNear(v.Position) : null;
            if (shop == null) { _atShop = null; _shopCar = null; return; }

            if (shop != _atShop || v != _shopCar)
            {
                _atShop = shop;
                _shopCar = v;
                _paint = 0;
                _shopBlock = null;
                _nextShopCheck = 0;
                _shopBlockChanged = true;
            }
            if (now >= _nextShopCheck)
            {
                _nextShopCheck = now + 500;
                string why = ShopRefusal(player, v);
                if (why != _shopBlock) { _shopBlock = why; _shopBlockChanged = true; }
            }
            if (_shopBlockChanged) { _shopBlockChanged = false; BuildShopPrompt(v); }

            BlockListKeys();
            Game.DisableControlThisFrame(GTA.Control.VehicleHorn);
            Game.DisableControlThisFrame(GTA.Control.VehicleRadioWheel);
            int mv = WorldPrompt.ReadMove();
            if (mv != 0) _regWp.Move(mv);

            if (_shopBlock == null && _regWp.Count > 0 && WorldPrompt.JustPressed(GTA.Control.Context) && !_regWp.Disabled[_regWp.Selected])
            {
                int keep = _regWp.Selected;
                DoShopAction(player, v, _regActs[keep]);
                if (_trkCar != null) return;
                BuildShopPrompt(v);
                if (keep < _regWp.Count) _regWp.Selected = keep;
            }
            _regWp.Draw(shop.Pos + new Vector3(0f, 0f, 1.6f), 255);
        }

        /// <summary>Lý do xưởng không làm (null = làm được).</summary>
        private string ShopRefusal(Ped player, Vehicle v)
        {
            if (Game.Player.WantedLevel > 0) return "DANG BI TRUY NA";
            if (v.Speed > 1.5f) return "DUNG XE LAI";
            foreach (Ped p in SharedScan.Peds(50f))
                if (p != player && ModUtil.IsAlive(p) && ModUtil.IsCop(p)) return "CO CANH SAT GAN DAY";
            if (IsRegistered(v)) return null;
            if (!Eligible(v)) return "XUONG KHONG NHAN XE NAY";
            if (Function.Call<float>(Hash.GET_VEHICLE_ENGINE_HEALTH, v) < 250f || Function.Call<float>(Hash.GET_VEHICLE_BODY_HEALTH, v) < 250f)
                return "XE QUA HONG";
            return null;
        }

        private void BuildShopPrompt(Vehicle v)
        {
            _regWp.Clear();
            _regWp.Add(_atShop.Name.ToUpperInvariant(), null, true);
            if (_shopBlock != null) { AddRegAct("KHONG NHAN XE", _shopBlock, 0, true); return; }

            RegEntry e = EntryOf(v);
            if (e != null)
            {
                AddRegAct("DOI BIEN SO", $"${_plateFee:N0} · BIEN HIEN TAI {e.Plate}", RActPlate, false);
                AddRegAct("SON LAI", PaintSub(), RActPaint, false);
                AddRegAct("HUY DANG KY", "XE THANH XE THUONG", RActUnregister, false);
                return;
            }

            CarState st = Decide(v);
            AddRegAct("MAU SON", PaintSub(), RActPaint, false);
            if (st.Tracker)
            {
                bool can = RegistryRules.CanRemoveTracker(st.Tier, _regEver, _luxNeed);
                int fee = RegistryRules.TrackerFee(st.Tier, _feeMid, _feeLux);
                int sec = RegistryRules.TrackerMs(st.Tier, _secMid, _secLux) / 1000;
                AddRegAct("GO DINH VI", can ? $"${fee:N0} · CHO {sec} GIAY" : $"XE SANG: CAN DA DANG KY {_luxNeed} XE", RActTracker, !can);
                AddRegAct("DANG KY", "XE CON DINH VI - XUONG KHONG NHAN", RActRegister, true);
                return;
            }
            if (_reg.Count >= _maxCars) { AddRegAct("DANG KY", $"DA DU {_maxCars} XE - HUY BOT XE CU", RActRegister, true); return; }
            int regFee = RegistryRules.RegisterFee(_regEver, st.Price, _regPct);
            AddRegAct("DANG KY", regFee == 0 ? "MIEN PHI (LAN DAU) · BIEN MOI" : $"${regFee:N0} · BIEN MOI", RActRegister, false);
        }

        private string PaintSub() => "< " + RegistryRules.PaintNames[_paint].ToUpperInvariant() + " > · E DOI MAU";

        private void AddRegAct(string label, string sub, int act, bool disabled)
        {
            int i = _regWp.Add(label, sub, false, disabled);
            if (i >= 0) _regActs[i] = act;
        }

        private void DoShopAction(Ped player, Vehicle v, int act)
        {
            switch (act)
            {
                case RActPaint:
                    _paint = (_paint + 1) % RegistryRules.PaintNames.Length;
                    if (IsRegistered(v) && _paint != 0) Respray(v, EntryOf(v));
                    break;
                case RActRegister: Register(v); break;
                case RActTracker: StartTrackerRemoval(v); break;
                case RActPlate: ChangePlate(v, EntryOf(v)); break;
                case RActUnregister: Unregister(v, EntryOf(v)); break;
            }
        }

        private HashSet<string> TakenPlates()
        {
            var set = new HashSet<string>(_regByPlate.Keys, StringComparer.Ordinal);
            return set;
        }

        private void Register(Vehicle v)
        {
            CarState st = Decide(v);
            if (st.Tracker) return;
            int fee = RegistryRules.RegisterFee(_regEver, st.Price, _regPct);
            if (!Pay(fee)) { Notification.Show($"~r~Khong du tien~s~ (can ${fee:N0})."); return; }

            Fade(() =>
            {
                if (_paint > 0) Function.Call(Hash.SET_VEHICLE_COLOURS, v, RegistryRules.PaintIds[_paint], RegistryRules.PaintIds[_paint]);
                Function.Call(Hash.SET_VEHICLE_DIRT_LEVEL, v, 0f);
                string plate = RegistryRules.NewPlate(ModUtil.Rng, TakenPlates());
                Function.Call(Hash.SET_VEHICLE_NUMBER_PLATE_TEXT, v, plate);
                RegEntry e = Snapshot(v, plate, st.Price, st.Tier);
                _reg.Add(e);
                _regByPlate[plate] = e;
                _regEver++;
                if (_trackedCar == v) { _trackedCar = null; _trackerLeft = 0; }
                SetActive(v, e);
                SaveRegistry();
                Notification.Show($"~g~Da dang ky {e.Name}~s~ · bien {plate}" + (fee > 0 ? $" (${fee:N0})." : " (mien phi)."));
            });
        }

        private void Respray(Vehicle v, RegEntry e)
        {
            if (e == null) return;
            // Xe của bạn: đổi màu ngay (bấm E tiếp để xem màu kế tiếp), không mất tiền
            int c = RegistryRules.PaintIds[_paint];
            Function.Call(Hash.SET_VEHICLE_COLOURS, v, c, c);
            e.Primary = e.Secondary = c;
            SaveRegistry();
        }

        private void ChangePlate(Vehicle v, RegEntry e)
        {
            if (e == null) return;
            if (!Pay(_plateFee)) { Notification.Show($"~r~Khong du tien~s~ (can ${_plateFee:N0})."); return; }
            Fade(() =>
            {
                string plate = RegistryRules.NewPlate(ModUtil.Rng, TakenPlates());
                _regByPlate.Remove(e.Plate);
                e.Plate = plate;
                _regByPlate[plate] = e;
                Function.Call(Hash.SET_VEHICLE_NUMBER_PLATE_TEXT, v, plate);
                SaveRegistry();
                Notification.Show($"~g~Bien moi:~s~ {plate}. Bien cu trong ho so canh sat khong con khop.");
            });
        }

        private void Unregister(Vehicle v, RegEntry e)
        {
            if (e == null) return;
            _reg.Remove(e);
            _regByPlate.Remove(e.Plate);
            _readyAt.Remove(e.Plate);
            if (_activeEntry == e) ReleaseActive();
            SaveRegistry();
            Notification.Show($"Da huy dang ky {e.Name}.");
        }

        /// <summary>Tối màn hình một chút khi làm ở xưởng (như sơn xe), làm việc ở giữa.</summary>
        private void Fade(Action work)
        {
            Function.Call(Hash.DO_SCREEN_FADE_OUT, 400);
            int until = Game.GameTime + 1500;
            while (!Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT) && Game.GameTime < until) Yield();
            try { work(); }
            finally
            {
                Wait(300);
                Function.Call(Hash.DO_SCREEN_FADE_IN, 500);
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET", true);
            }
        }

        // ------------------------------------------------------------------ gỡ định vị

        private void StartTrackerRemoval(Vehicle v)
        {
            CarState st = Decide(v);
            if (!st.Tracker || !RegistryRules.CanRemoveTracker(st.Tier, _regEver, _luxNeed)) return;
            int fee = RegistryRules.TrackerFee(st.Tier, _feeMid, _feeLux);
            if (!Pay(fee)) { Notification.Show($"~r~Khong du tien~s~ (can ${fee:N0})."); return; }
            _trkCar = v;
            _trkSt = st;
            _trkFee = fee;
            _trkStart = Game.GameTime;
            _trkMs = RegistryRules.TrackerMs(st.Tier, _secMid, _secLux);
            Notification.Show("Tho dang go dinh vi. ~o~Dinh vi van bao vi tri trong luc cho~s~ - o yen trong xe.");
        }

        private void TickTrackerRemoval(Ped player)
        {
            Vehicle v = _trkCar;
            bool lost = !ModUtil.IsAlive(v) || player.CurrentVehicle != v || ShopNear(v.Position) == null;
            if (lost || Game.Player.WantedLevel > 0)
            {
                RefundTracker();
                Notification.Show(lost ? "~o~Da roi xuong:~s~ huy go dinh vi, hoan tien." : "~o~Bi truy na:~s~ xuong huy go dinh vi, hoan tien.");
                return;
            }
            Game.DisableControlThisFrame(GTA.Control.VehicleAccelerate);
            Game.DisableControlThisFrame(GTA.Control.VehicleBrake);
            Game.DisableControlThisFrame(GTA.Control.VehicleExit);
            float p = (Game.GameTime - _trkStart) / (float)_trkMs;
            ProgressUI.Bar("DANG GO DINH VI", p, RegColor);
            if (p < 1f) return;

            _trkSt.Tracker = false;
            if (_trackedCar == v) { _trackedCar = null; _trackerLeft = 0; }
            _trkCar = null;
            _trkSt = null;
            _trkFee = 0;
            _shopBlockChanged = true;
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET", true);
            Notification.Show("~g~Da go dinh vi.~s~ Gio co the dang ky xe.");
        }

        private void RefundTracker()
        {
            if (_trkFee > 0)
            {
                if (!ModBus.DepositToBank(_trkFee)) Game.Player.Money += _trkFee;
            }
            _trkCar = null;
            _trkSt = null;
            _trkFee = 0;
            _shopBlockChanged = true;
        }

        // ------------------------------------------------------------------ gọi xe / lấy lại xe (app CarScan)

        private void CallCar(RegEntry e)
        {
            if (e.Destroyed) return;
            if (_readyAt.TryGetValue(e.Plate, out int ready) && Game.GameTime < ready)
            {
                Notification.Show($"{e.Name} chua san sang (con khoang {(ready - Game.GameTime) / 60000 + 1} phut).");
                return;
            }
            if (_activeEntry == e && ModUtil.IsAlive(_activeCar))
            {
                World.WaypointPosition = _activeCar.Position;
                Notification.Show($"{e.Name} dang o ngoai: da dat diem den toi xe.");
                return;
            }
            _callEntry = e;
            _callAt = Game.GameTime + _callMs;
            Notification.Show($"Dang dua {e.Name} toi cho ban (khoang {_callMs / 1000} giay).");
        }

        private void DeliverCall(Ped player)
        {
            RegEntry e = _callEntry;
            _callEntry = null;
            if (e == null || e.Destroyed || !_regByPlate.ContainsKey(e.Plate)) return;

            // Xe cũ cùng biển còn ở gần (đã bỏ ghim): dùng lại, không tạo xe trùng
            foreach (Vehicle near in SharedScan.Vehicles(150f))
                if (ModUtil.IsAlive(near) && near.Model.Hash == e.Model && PlateOf(near) == e.Plate)
                {
                    SetActive(near, e);
                    Notification.Show($"{e.Name} o gan day (bieu tuong xe tren ban do).");
                    return;
                }

            if (!Perf.TryReserveSpawn(1, true)) { _callEntry = e; _callAt = Game.GameTime + 5000; return; }
            Vector3 want = player.Position - player.ForwardVector * 35f;
            if (!ModUtil.TryGetRoadNode(want, out Vector3 pos, out float heading) || pos.DistanceTo(player.Position) > 150f)
            {
                pos = player.Position + player.RightVector * 6f;
                heading = player.Heading;
            }
            var model = new Model(e.Model);
            if (!model.IsInCdImage || !model.Request(3000)) { Notification.Show("~r~Khong tai duoc mau xe.~s~ Thu lai sau."); return; }
            Vehicle v = World.CreateVehicle(model, pos, heading);
            model.MarkAsNoLongerNeeded();
            if (v == null || !v.Exists()) { Notification.Show("~r~Khong goi duoc xe.~s~ Thu lai sau."); return; }
            Apply(v, e);
            Function.Call(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, v, 5f);
            SetActive(v, e);
            Perf.SetSpawned("VehicleTheft", 1);
            Notification.Show($"~g~{e.Name} da toi.~s~ Xem bieu tuong xe tren ban do.");
        }

        private void RecoverCar(RegEntry e)
        {
            if (!e.Destroyed) return;
            int fee = RegistryRules.RecoverFee(e.Price, _recoverPct);
            if (!Pay(fee)) { Notification.Show($"~r~Khong du tien~s~ (can ${fee:N0})."); return; }
            e.Destroyed = false;
            _readyAt[e.Plate] = Game.GameTime + _recoverMs;
            SaveRegistry();
            Notification.Show($"~g~Da tra ${fee:N0}.~s~ {e.Name} san sang sau {_recoverMs / 60000} phut, roi goi xe trong app.");
        }

        /// <summary>Các dòng "Xe cua ban" trong app CarScan.</summary>
        private void AddRegistryRows(List<Tuple<string, string, Action>> l)
        {
            if (!_regOn) return;
            l.Add(Row($"--- Xe cua ban ({_reg.Count}/{_maxCars})", null));
            if (_reg.Count == 0) l.Add(Row("Chua co xe", "Lai xe trom toi xuong dang ky (bieu tuong xanh)"));
            for (int i = 0; i < _reg.Count; i++)
            {
                RegEntry e = _reg[i];
                string title = e.Name + " [" + e.Plate + "]";
                if (e.Destroyed)
                {
                    RegEntry ee = e;
                    l.Add(Row("Lay lai " + title, $"Bi pha huy · ${RegistryRules.RecoverFee(e.Price, _recoverPct):N0}", () => RecoverCar(ee)));
                }
                else if (_readyAt.TryGetValue(e.Plate, out int ready) && Game.GameTime < ready)
                    l.Add(Row(title, $"San sang sau {(ready - Game.GameTime) / 60000 + 1} phut"));
                else
                {
                    RegEntry ee = e;
                    bool outNow = _activeEntry == e && ModUtil.IsAlive(_activeCar);
                    l.Add(Row((outNow ? "Tim " : "Goi ") + title, outNow ? "Dang o ngoai: dat diem den" : "Xe chay toi cho ban", () => CallCar(ee)));
                }
            }
            l.Add(Row("Chi duong toi xuong dang ky", "Xuong gan nhat", () =>
            {
                Shop best = null;
                float bd = float.MaxValue;
                foreach (Shop s in _shops) { float d = s.Pos.DistanceTo(ModUtil.PlayerPed.Position); if (d < bd) { bd = d; best = s; } }
                if (best == null) return;
                World.WaypointPosition = best.Pos;
                Notification.Show("Da dat diem den: " + best.Name + ".");
            }));
        }

        // ------------------------------------------------------------------ cảnh sát quét biển (tùy chọn, mặc định tắt)

        private void TickPlateScan(Ped player)
        {
            Vehicle v = player.CurrentVehicle;
            if (v == null || v.Driver != player || Game.Player.WantedLevel > 0 || Game.GameTime < _plateScanBlockUntil) return;
            CarState st = StateOf(v);
            if (st == null || !st.Reported || IsRegistered(v)) return;
            foreach (Ped p in SharedScan.Peds(25f))
            {
                if (p == player || !ModUtil.IsAlive(p) || !ModUtil.IsCop(p)) continue;
                if (ModUtil.Rng.Next(100) >= _plateScanChance) return;
                _plateScanBlockUntil = Game.GameTime + _plateScanCooldownMs;
                ModBus.ReportCrime("Bien so xe trom", 1, v.Position, true);
                Notification.Show("~r~Canh sat quet bien so:~s~ xe nay da bi bao mat!");
                return;
            }
        }
    }
}
