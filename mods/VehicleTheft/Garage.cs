using System;
using System.Collections.Generic;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Menus;

namespace VehicleTheft
{
    /// <summary>
    /// Xưởng đăng ký xe kiểu nhà có CỬA CUỐN (giống xưởng sơn / LS Customs của game):
    ///  - Cửa cuốn là vật thể của mod đặt vào khung cửa của một tòa nhà. Lái xe tới gần: cửa tự kéo lên (nếu xưởng nhận xe), không nhận thì cửa đóng + lý do.
    ///  - Chạy qua cửa: màn hình tối, xe vào chỗ đậu bên trong, cửa đóng, camera nhìn xe, menu kiểu LS Customs (LemonUI):
    ///    màu sơn chính / phụ xem trước ngay trên xe, gỡ định vị, đăng ký, đổi biển, hủy đăng ký, BÁN XE, rời xưởng.
    ///  - Rời xưởng: cửa mở, xe ra ngoài quay đầu về phía đường.
    ///  - Vị trí xưởng chỉnh ngay trong game (app CarScan → "Chinh vi tri xuong"): đứng giữa khung cửa, mặt hướng vào trong, bấm đặt.
    ///    Lưu trong GtaMods.save.ini (file lưu có sẵn của bộ mod).
    /// Không dùng xưởng thật của game (Pay 'n' Spray / LS Customs) để tránh đụng script gốc.
    /// </summary>
    public partial class Main
    {
        private sealed class Shop
        {
            public string Key, Name;
            public Vector3 DefPos, Pos;      // giữa khung cửa, sát mặt đất
            public float DefHeading, Heading; // hướng nhìn VÀO trong xưởng
            public float Depth = 4.5f;        // chỗ đậu xe: cách cửa bao nhiêu mét vào trong
            public float DoorZ;               // nâng / hạ vật thể cửa cho khớp khung
            public int DoorModel;
            public Blip Blip;
            public Prop Door;
            public float DoorHeight = 3f, DoorRatio, DoorTarget;
            public Vector3 Fwd => new Vector3(-(float)Math.Sin(Heading * Math.PI / 180.0), (float)Math.Cos(Heading * Math.PI / 180.0), 0f);
            public Vector3 Right => new Vector3(Fwd.Y, -Fwd.X, 0f);
            public Vector3 CarSpot => Pos + Fwd * Depth;
            public bool HasExit;              // xưởng thật của game (LscHook): ra thì đặt xe ở điểm đường này
            public Vector3 Exit;
            public float ExitHeading;
        }

        private enum GState { None, Menu, Removing }

        private static readonly string[] DoorModels = { "prop_com_ls_door_01", "prop_gar_door_01", "prop_gar_door_02", "prop_gar_door_04" };
        private readonly List<Shop> _shops = new List<Shop>();
        private readonly ObjectPool _gPool = new ObjectPool();
        private NativeMenu _gMenu, _setupMenu;
        private bool _setupInApp;
        private int _sellCooldownMs, _sellReadyAt;

        // Phiên trong xưởng
        private GState _gState;
        private Shop _gShop;
        private Vehicle _gCar;
        private CarState _gSt;
        private RegEntry _gEntry;
        private int _origP, _origS, _paintP, _paintS;
        private Camera _gCam;
        private bool _gLeaving;

        // Gỡ định vị (trong xưởng)
        private int _trkStart, _trkMs, _trkFee;

        // Cửa xưởng: từ chối / mở
        private int _nextRefuseCheck, _lastDoorTick;
        private string _refuse;
        private Shop _nearShop;

        private void InitGarages()
        {
            _setupInApp = Settings.GetValue("Registry", "SetupInApp", true);
            _sellCooldownMs = Math.Max(0, Settings.GetValue("Registry", "SellCooldownMinutes", 5)) * 60_000;
            AddShop("Shop1", "Xuong Hayes", 481.5f, -1317.6f, 29.2f, 120f);
            AddShop("Shop2", "Xuong Sandy Shores", 1380.0f, 3610.0f, 34.9f, 200f);
            BuildSetupMenu();
        }

        private void AddShop(string key, string name, float x, float y, float z, float h)
        {
            if (!Settings.GetValue("Registry", key + "Enabled", true)) return;
            var s = new Shop
            {
                Key = key,
                Name = Settings.GetValue("Registry", key + "Name", name),
                DefPos = new Vector3(Settings.GetValue("Registry", key + "X", x), Settings.GetValue("Registry", key + "Y", y), Settings.GetValue("Registry", key + "Z", z)),
                DefHeading = Settings.GetValue("Registry", key + "Heading", h),
                DoorModel = Game.GenerateHash(Settings.GetValue("Registry", "DoorModel", DoorModels[0])),
            };
            s.Pos = s.DefPos;
            s.Heading = s.DefHeading;
            // Vị trí đã chỉnh trong game (nếu có) ưu tiên hơn .ini
            if (RegistryRules.DecodeGeo(SaveManager.Get(SaveSection, key + "Geo", ""), out float gx, out float gy, out float gz, out float gh,
                    out float depth, out float doorZ, out int model))
            {
                s.Pos = new Vector3(gx, gy, gz);
                s.Heading = gh;
                s.Depth = Math.Max(2f, depth);
                s.DoorZ = doorZ;
                if (model != 0) s.DoorModel = model;
            }
            s.Blip = World.CreateBlip(s.Pos);
            s.Blip.Sprite = (BlipSprite)72; // biểu tượng Pay 'n' Spray (bình xịt sơn)
            s.Blip.Color = BlipColor.Blue;
            s.Blip.IsShortRange = true;
            s.Blip.Name = s.Name + " (dang ky / ban xe)";
            _shops.Add(s);
        }

        private void SaveGeo(Shop s)
        {
            SaveManager.Set(SaveSection, s.Key + "Geo", RegistryRules.EncodeGeo(s.Pos.X, s.Pos.Y, s.Pos.Z, s.Heading, s.Depth, s.DoorZ, s.DoorModel));
            if (s.Blip != null && s.Blip.Exists()) s.Blip.Position = s.Pos;
        }

        private void ShutdownGarages()
        {
            if (_gState != GState.None) EndSession(false, true);
            foreach (Shop s in _shops)
            {
                if (s.Blip != null && s.Blip.Exists()) s.Blip.Delete();
                DeleteDoor(s);
            }
            if (_setupMenu != null) _setupMenu.Visible = false;
        }

        // ------------------------------------------------------------------ cửa cuốn

        private void SpawnDoor(Shop s)
        {
            if (s.Door != null && s.Door.Exists()) return;
            if (!Perf.TryReserveSpawn(1, true)) return;
            var model = new Model(s.DoorModel);
            if (!model.IsInCdImage)
            {
                foreach (string name in DoorModels)
                {
                    model = new Model(name);
                    if (model.IsInCdImage) { s.DoorModel = model.Hash; break; }
                }
            }
            if (!model.IsInCdImage || !model.Request(2000)) return;
            Prop p = World.CreateProp(model, DoorBase(s), false, false);
            model.MarkAsNoLongerNeeded();
            if (p == null || !p.Exists()) return;
            p.Heading = s.Heading;
            p.IsPositionFrozen = true;
            (Vector3 min, Vector3 max) = model.Dimensions;
            s.DoorHeight = Math.Max(1.5f, max.Z - min.Z);
            s.Door = p;
            s.DoorRatio = s.DoorTarget;
            PlaceDoor(s);
        }

        private static Vector3 DoorBase(Shop s) => s.Pos + new Vector3(0f, 0f, s.DoorZ);

        private static void PlaceDoor(Shop s)
        {
            if (s.Door == null || !s.Door.Exists()) return;
            Vector3 p = DoorBase(s) + new Vector3(0f, 0f, s.DoorHeight * 0.95f * s.DoorRatio);
            Function.Call(Hash.SET_ENTITY_COORDS_NO_OFFSET, s.Door, p.X, p.Y, p.Z, false, false, false);
        }

        private static void DeleteDoor(Shop s)
        {
            if (s.Door != null && s.Door.Exists()) s.Door.Delete(); // vật thể của chính mod
            s.Door = null;
        }

        /// <summary>Tạo / xóa cửa theo khoảng cách, kéo cửa lên / xuống mượt.</summary>
        private void TickDoors(Ped player, int now)
        {
            float dt = _lastDoorTick == 0 ? 0f : Math.Min(0.1f, (now - _lastDoorTick) / 1000f);
            _lastDoorTick = now;
            for (int i = 0; i < _shops.Count; i++)
            {
                Shop s = _shops[i];
                float d = player.Position.DistanceTo(s.Pos);
                if (d < 120f) SpawnDoor(s);
                else if (d > 200f) { DeleteDoor(s); s.DoorRatio = s.DoorTarget = 0f; continue; }
                if (Math.Abs(s.DoorRatio - s.DoorTarget) > 0.001f)
                {
                    float step = dt / 1.8f; // ~1.8 giây kéo hết cửa
                    s.DoorRatio = s.DoorTarget > s.DoorRatio ? Math.Min(s.DoorTarget, s.DoorRatio + step) : Math.Max(s.DoorTarget, s.DoorRatio - step);
                    PlaceDoor(s);
                }
            }
        }

        // ------------------------------------------------------------------ vòng lặp

        private void TickGarages(Ped player, int now)
        {
            _gPool.Process();
            TickDoors(player, now);
            if (_setupMenu != null && _setupMenu.Visible) { DrawSetupMarkers(); return; }
            if (_gState != GState.None) { TickSession(player); return; }
            if (TickLscHook(player, now)) return;

            Vehicle v = player.CurrentVehicle;
            Shop near = null;
            if (v != null && v.Driver == player)
                for (int i = 0; i < _shops.Count; i++)
                {
                    Shop s = _shops[i];
                    Vector3 to = v.Position - s.Pos;
                    if (to.Length() < 22f && Vector3.Dot(to, s.Fwd) < 1.0f) { near = s; break; }
                }
            if (near != _nearShop)
            {
                if (_nearShop != null) _nearShop.DoorTarget = 0f;
                _nearShop = near;
                _nextRefuseCheck = 0;
            }
            if (near == null) return;

            if (now >= _nextRefuseCheck)
            {
                _nextRefuseCheck = now + 500;
                _refuse = ShopRefusal(player, v);
                near.DoorTarget = _refuse == null ? 1f : 0f;
            }
            if (_refuse != null) { ModUtil.HelpText(near.Name + " khong nhan xe: " + _refuse); return; }

            // Cửa đã mở gần hết và xe tới khung cửa: vào xưởng
            Vector3 rel = v.Position - near.Pos;
            if (near.DoorRatio > 0.8f && Math.Abs(Vector3.Dot(rel, near.Right)) < 2.5f && Vector3.Dot(rel, near.Fwd) > -3.5f)
                EnterGarage(player, near, v);
        }

        /// <summary>Lý do xưởng không nhận (null = nhận).</summary>
        private string ShopRefusal(Ped player, Vehicle v)
        {
            if (Game.Player.WantedLevel > 0) return "dang bi truy na";
            foreach (Ped p in SharedScan.Peds(50f))
                if (p != player && ModUtil.IsAlive(p) && ModUtil.IsCop(p)) return "co canh sat gan day";
            if (IsRegistered(v)) return null;
            if (!Eligible(v)) return "xe nhiem vu / cong vu / xe ca nhan";
            if (Function.Call<float>(Hash.GET_VEHICLE_ENGINE_HEALTH, v) < 250f || Function.Call<float>(Hash.GET_VEHICLE_BODY_HEALTH, v) < 250f)
                return "xe qua hong";
            return null;
        }

        // ------------------------------------------------------------------ vào / ra xưởng

        private void EnterGarage(Ped player, Shop s, Vehicle v)
        {
            FadeOut();
            _gShop = s;
            _gCar = v;
            _gEntry = EntryOf(v);
            _gSt = _gEntry == null ? Decide(v) : null;
            _gLeaving = false;
            OutputArgument a = new OutputArgument(), b = new OutputArgument();
            Function.Call(Hash.GET_VEHICLE_COLOURS, v, a, b);
            _origP = a.GetResult<int>();
            _origS = b.GetResult<int>();
            _paintP = _paintS = 0;

            v.Velocity = Vector3.Zero;
            Vector3 spot = s.CarSpot;
            Function.Call(Hash.SET_ENTITY_COORDS_NO_OFFSET, v, spot.X, spot.Y, spot.Z + 0.3f, false, false, false);
            v.Heading = s.Heading + 180f; // mũi xe quay ra cửa (camera ở cửa nhìn thấy đầu xe)
            Function.Call(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, v, 5f);
            v.IsPositionFrozen = true;
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, false, true, true);
            s.DoorTarget = s.DoorRatio = 0f;
            PlaceDoor(s);

            Vector3 camPos = s.Pos + s.Fwd * 1.0f + s.Right * 1.8f + new Vector3(0f, 0f, 1.6f);
            _gCam = World.CreateCamera(camPos, Vector3.Zero, 55f);
            _gCam.PointAt(v);
            World.RenderingCamera = _gCam;

            _gState = GState.Menu;
            BuildGarageMenu();
            FadeIn();
        }

        /// <summary>Rời xưởng. sold = xe đã bán (xóa xe, người chơi ra ngoài đi bộ).</summary>
        private void EndSession(bool sold, bool quick = false)
        {
            if (_gState == GState.None) return;
            _gLeaving = true;
            if (_gMenu != null) _gMenu.Visible = false;
            if (_gState == GState.Removing) RefundTracker();
            Shop s = _gShop;
            Vehicle v = _gCar;
            Ped player = ModUtil.PlayerPed;
            if (!quick) FadeOut();

            if (ModUtil.IsAlive(v))
            {
                if (_gEntry == null && !sold) Function.Call(Hash.SET_VEHICLE_COLOURS, v, _origP, _origS); // chưa đăng ký: không giữ màu xem thử
                else if (_gEntry != null && !sold) SaveEntryColors(v, _gEntry);
                v.IsPositionFrozen = false;
            }

            Vector3 outPos = s.HasExit ? s.Exit : s.Pos - s.Fwd * 6f;
            float outHeading = s.HasExit ? s.ExitHeading : s.Heading + 180f;
            if (sold)
            {
                if (ModUtil.IsAlive(v) && player.CurrentVehicle == v) player.Task.WarpOutOfVehicle(v);
                player.Position = outPos + new Vector3(0f, 0f, 0.5f);
                player.Heading = outHeading;
                Yield(); // chờ người chơi ra khỏi xe hẳn rồi mới xóa xe
                if (v != null && v.Exists())
                {
                    if (_activeCar == v) ReleaseActive();
                    v.Delete(); // xe đã bán cho xưởng
                }
            }
            else if (ModUtil.IsAlive(v))
            {
                Function.Call(Hash.SET_ENTITY_COORDS_NO_OFFSET, v, outPos.X, outPos.Y, outPos.Z + 0.3f, false, false, false);
                v.Heading = outHeading;
                Function.Call(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, v, 5f);
                Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, true, true, false);
            }

            World.RenderingCamera = null;
            if (_gCam != null) { _gCam.Delete(); _gCam = null; }
            s.DoorRatio = 1f;
            s.DoorTarget = 0f; // tự kéo xuống sau khi ra
            PlaceDoor(s);
            _gState = GState.None;
            _gShop = null;
            _gCar = null;
            _gSt = null;
            _gEntry = null;
            _nearShop = null;
            if (!quick) FadeIn();
        }

        private void TickSession(Ped player)
        {
            if (!ModUtil.IsAlive(_gCar) || player.IsDead || player.CurrentVehicle != _gCar) { EndSession(false); return; }
            if (_gShop.HasExit) SuppressLscScript(); // đang dùng menu mod trong LS Customs thật: không cho script gốc mở lại
            Function.Call(Hash.HIDE_HUD_AND_RADAR_THIS_FRAME);
            Game.DisableControlThisFrame(GTA.Control.VehicleExit);
            Game.DisableControlThisFrame(GTA.Control.VehicleHorn);
            Game.DisableControlThisFrame(GTA.Control.VehicleAccelerate);
            Game.DisableControlThisFrame(GTA.Control.VehicleBrake);
            Game.DisableControlThisFrame(GTA.Control.Phone);
            Game.DisableControlThisFrame(GTA.Control.VehicleRadioWheel);

            if (_gState == GState.Removing) { TickTrackerRemoval(); return; }
            if (!_gMenu.Visible && !_gLeaving) EndSession(false); // Backspace / Esc thoát menu = rời xưởng
        }

        private void FadeOut()
        {
            Function.Call(Hash.DO_SCREEN_FADE_OUT, 400);
            int until = Game.GameTime + 1500;
            while (!Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT) && Game.GameTime < until) Yield();
        }

        private void FadeIn()
        {
            Wait(200);
            Function.Call(Hash.DO_SCREEN_FADE_IN, 500);
        }

        // ------------------------------------------------------------------ menu kiểu LS Customs

        private void BuildGarageMenu()
        {
            if (_gMenu == null)
            {
                _gMenu = new NativeMenu("", "");
                _gMenu.Closed += (o, e) => { if (_gState == GState.Menu && !_gLeaving) EndSession(false); };
                _gPool.Add(_gMenu);
            }
            _gMenu.Clear();
            _gMenu.BannerText.Text = _gShop.Name;
            string carName = _gCar.LocalizedName;
            if (string.IsNullOrEmpty(carName) || carName == "NULL") carName = _gCar.DisplayName;
            _gMenu.Name = (_gEntry != null ? "XE CUA BAN · " + _gEntry.Plate : "XE TROM · " + TheftRules.TierName(_gSt.Tier).ToUpperInvariant()) + " · " + carName.ToUpperInvariant();

            var primary = new NativeListItem<string>("Mau son chinh", "Xem truoc ngay tren xe. Xe trom: chi giu mau khi DANG KY.", RegistryRules.PaintNames) { SelectedIndex = _paintP };
            primary.ItemChanged += (o, e) => { _paintP = primary.SelectedIndex; PreviewPaint(); };
            var secondary = new NativeListItem<string>("Mau son phu", "Mau phu (vien, chi tiet).", RegistryRules.PaintNames) { SelectedIndex = _paintS };
            secondary.ItemChanged += (o, e) => { _paintS = secondary.SelectedIndex; PreviewPaint(); };
            _gMenu.Add(primary);
            _gMenu.Add(secondary);

            int resale = _gEntry != null ? TheftRules.Resale(_gEntry.Price, _gEntry.Tier) : TheftRules.Resale(_gSt.Price, _gSt.Tier);
            int sell = RegistryRules.SellPrice(resale, Function.Call<float>(Hash.GET_VEHICLE_ENGINE_HEALTH, _gCar), Function.Call<float>(Hash.GET_VEHICLE_BODY_HEALTH, _gCar));

            if (_gEntry == null)
            {
                CarState st = _gSt;
                if (st.Tracker)
                {
                    bool can = RegistryRules.CanRemoveTracker(st.Tier, _regEver, _luxNeed);
                    int fee = RegistryRules.TrackerFee(st.Tier, _feeMid, _feeLux);
                    int sec = RegistryRules.TrackerMs(st.Tier, _secMid, _secLux) / 1000;
                    var trk = new NativeItem("Go dinh vi", can
                        ? $"Tho go dinh vi trong {sec} giay. Trong luc cho dinh vi VAN BAO vi tri cho canh sat."
                        : $"Xe sang: xuong chi go dinh vi khi ban da dang ky it nhat {_luxNeed} xe (da dang ky {_regEver}).", $"${fee:N0}") { Enabled = can };
                    trk.Activated += (o, e) => StartTrackerRemoval();
                    _gMenu.Add(trk);
                }
                int regFee = RegistryRules.RegisterFee(_regEver, st.Price, _regPct);
                string regWhy = st.Tracker ? "Xe con dinh vi: xuong khong dang ky. Go dinh vi truoc."
                    : _reg.Count >= _maxCars ? $"Da du {_maxCars} xe. Huy dang ky / ban bot xe cu."
                    : "Son mau dang chon, gan bien so moi, xe thanh xe cua ban (goi xe / lay lai xe trong app CarScan).";
                var reg = new NativeItem("Dang ky xe", regWhy, regFee == 0 ? "Mien phi" : $"${regFee:N0}") { Enabled = !st.Tracker && _reg.Count < _maxCars };
                reg.Activated += (o, e) => RegisterInGarage();
                _gMenu.Add(reg);
                AddSellItem(sell, st.Tracker ? "Xuong khong mua xe con dinh vi." : null);
            }
            else
            {
                var plate = new NativeItem("Doi bien so", $"Bien moi thay cho {_gEntry.Plate}. Bien cu trong ho so canh sat se khong con khop.", $"${_plateFee:N0}");
                plate.Activated += (o, e) => ChangePlateInGarage();
                _gMenu.Add(plate);
                var unreg = new NativeItem("Huy dang ky", "Xe thanh xe thuong, khong con trong danh sach xe cua ban.");
                unreg.Activated += (o, e) => UnregisterInGarage();
                _gMenu.Add(unreg);
                AddSellItem(sell, null);
            }

            var leave = new NativeItem("Roi xuong", "Mau xe cua ban duoc giu. Xe trom chua dang ky tro ve mau cu.");
            leave.Activated += (o, e) => EndSession(false);
            _gMenu.Add(leave);
            _gMenu.Visible = true;
        }

        private void AddSellItem(int price, string block)
        {
            bool cooling = Game.GameTime < _sellReadyAt;
            string why = block ?? (cooling ? $"Xuong vua mua xe cua ban. Quay lai sau {(_sellReadyAt - Game.GameTime) / 60000 + 1} phut."
                : "Ban xe cho xuong, nhan tien mat. Gia theo gia ban lai va tinh trang xe. Xe se bi xuong giu lai.");
            var sell = new NativeItem("Ban xe", why, $"${price:N0}") { Enabled = block == null && !cooling };
            sell.Activated += (o, e) => SellInGarage(price);
            _gMenu.Add(sell);
        }

        private void PreviewPaint()
        {
            if (!ModUtil.IsAlive(_gCar)) return;
            int p = _paintP > 0 ? RegistryRules.PaintIds[_paintP] : _origP;
            int s = _paintS > 0 ? RegistryRules.PaintIds[_paintS] : _origS;
            Function.Call(Hash.SET_VEHICLE_COLOURS, _gCar, p, s);
        }

        private static void SaveEntryColors(Vehicle v, RegEntry e)
        {
            OutputArgument a = new OutputArgument(), b = new OutputArgument();
            Function.Call(Hash.GET_VEHICLE_COLOURS, v, a, b);
            e.Primary = a.GetResult<int>();
            e.Secondary = b.GetResult<int>();
        }

        private HashSet<string> TakenPlates() => new HashSet<string>(_regByPlate.Keys, StringComparer.Ordinal);

        private void RegisterInGarage()
        {
            Vehicle v = _gCar;
            CarState st = _gSt;
            if (st == null || st.Tracker || _reg.Count >= _maxCars) return;
            int fee = RegistryRules.RegisterFee(_regEver, st.Price, _regPct);
            if (!Pay(fee)) { Notification.Show($"~r~Khong du tien~s~ (can ${fee:N0})."); return; }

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
            _gEntry = e;
            _gSt = null;
            _origP = e.Primary; _origS = e.Secondary;
            _paintP = _paintS = 0;
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET", true);
            Notification.Show($"~g~Da dang ky {e.Name}~s~ · bien {plate}" + (fee > 0 ? $" (${fee:N0})." : " (mien phi)."));
            BuildGarageMenu();
        }

        private void ChangePlateInGarage()
        {
            RegEntry e = _gEntry;
            if (e == null) return;
            if (!Pay(_plateFee)) { Notification.Show($"~r~Khong du tien~s~ (can ${_plateFee:N0})."); return; }
            string plate = RegistryRules.NewPlate(ModUtil.Rng, TakenPlates());
            _regByPlate.Remove(e.Plate);
            _readyAt.Remove(e.Plate);
            e.Plate = plate;
            _regByPlate[plate] = e;
            Function.Call(Hash.SET_VEHICLE_NUMBER_PLATE_TEXT, _gCar, plate);
            SaveRegistry();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET", true);
            Notification.Show($"~g~Bien moi:~s~ {plate}. Bien cu trong ho so canh sat khong con khop.");
            BuildGarageMenu();
        }

        private void UnregisterInGarage()
        {
            RegEntry e = _gEntry;
            if (e == null) return;
            SaveEntryColors(_gCar, e);
            RemoveEntry(e);
            _gEntry = null;
            _gSt = Decide(_gCar);
            _gSt.Tracker = false;   // xe vốn đã sạch
            _gSt.Reported = false;
            OutputArgument a = new OutputArgument(), b = new OutputArgument();
            Function.Call(Hash.GET_VEHICLE_COLOURS, _gCar, a, b);
            _origP = a.GetResult<int>(); _origS = b.GetResult<int>();
            _paintP = _paintS = 0;
            Notification.Show($"Da huy dang ky {e.Name}.");
            BuildGarageMenu();
        }

        private void RemoveEntry(RegEntry e)
        {
            _reg.Remove(e);
            _regByPlate.Remove(e.Plate);
            _readyAt.Remove(e.Plate);
            if (_callEntry == e) _callEntry = null;
            if (_activeEntry == e) ReleaseActive();
            SaveRegistry();
        }

        private void SellInGarage(int price)
        {
            if (_gEntry == null && _gSt != null && _gSt.Tracker) return;
            if (Game.GameTime < _sellReadyAt) return;
            RegEntry e = _gEntry;
            if (e != null) RemoveEntry(e);
            Game.Player.Money += price;
            _sellReadyAt = Game.GameTime + _sellCooldownMs;
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET", true);
            Notification.Show($"~g~Da ban xe~s~ cho xuong: +${price:N0} tien mat.");
            EndSession(true);
        }

        // ------------------------------------------------------------------ gỡ định vị (trong xưởng, có thanh tiến độ)

        private void StartTrackerRemoval()
        {
            CarState st = _gSt;
            if (st == null || !st.Tracker || !RegistryRules.CanRemoveTracker(st.Tier, _regEver, _luxNeed)) return;
            int fee = RegistryRules.TrackerFee(st.Tier, _feeMid, _feeLux);
            if (!Pay(fee)) { Notification.Show($"~r~Khong du tien~s~ (can ${fee:N0})."); return; }
            _trkFee = fee;
            _trkStart = Game.GameTime;
            _trkMs = RegistryRules.TrackerMs(st.Tier, _secMid, _secLux);
            _gState = GState.Removing;
            _gMenu.Visible = false;
            Notification.Show("Tho dang go dinh vi. ~o~Dinh vi van bao vi tri trong luc cho.~s~ Backspace: huy.");
        }

        private void TickTrackerRemoval()
        {
            if (Game.Player.WantedLevel > 0 || WorldPrompt.ReadBack())
            {
                bool wanted = Game.Player.WantedLevel > 0;
                RefundTracker();
                _gState = GState.Menu;
                Notification.Show(wanted ? "~o~Bi truy na:~s~ xuong huy go dinh vi, hoan tien." : "Da huy go dinh vi, hoan tien.");
                if (wanted) EndSession(false); else BuildGarageMenu();
                return;
            }
            float p = (Game.GameTime - _trkStart) / (float)_trkMs;
            ProgressUI.Bar("DANG GO DINH VI", p, RegColor, "Backspace: huy");
            if (p < 1f) return;

            _gSt.Tracker = false;
            if (_trackedCar == _gCar) { _trackedCar = null; _trackerLeft = 0; }
            _trkFee = 0;
            _gState = GState.Menu;
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET", true);
            Notification.Show("~g~Da go dinh vi.~s~ Gio co the dang ky hoac ban xe.");
            BuildGarageMenu();
        }

        private void RefundTracker()
        {
            if (_trkFee > 0 && !ModBus.DepositToBank(_trkFee)) Game.Player.Money += _trkFee;
            _trkFee = 0;
        }

        // ------------------------------------------------------------------ chỉnh vị trí xưởng trong game

        private int _setupShop;

        private void BuildSetupMenu()
        {
            if (_shops.Count == 0) return;
            _setupMenu = new NativeMenu("Vi tri xuong", "DAT CUA CUON VAO KHUNG CUA MOT TOA NHA");
            var names = new string[_shops.Count];
            for (int i = 0; i < names.Length; i++) names[i] = _shops[i].Name;
            var pick = new NativeListItem<string>("Xuong", "Chon xuong can chinh.", names);
            pick.ItemChanged += (o, e) => { _setupShop = pick.SelectedIndex; };
            var place = new NativeItem("Dat cua tai cho dang dung",
                "Di bo toi GIUA khung cua cua mot nha / garage con trong, MAT HUONG VAO TRONG, roi bam. Xe se dau phia trong (dau mau xanh).");
            place.Activated += (o, e) =>
            {
                Shop s = _shops[_setupShop];
                Ped pl = ModUtil.PlayerPed;
                float gz = World.GetGroundHeight(pl.Position + new Vector3(0f, 0f, 1f));
                s.Pos = new Vector3(pl.Position.X, pl.Position.Y, gz > 0f ? gz : pl.Position.Z - 1f);
                s.Heading = pl.Heading;
                RespawnDoor(s);
                SaveGeo(s);
                Notification.Show("Da dat cua " + s.Name + ".");
            };
            var depths = new float[17];
            for (int i = 0; i < depths.Length; i++) depths[i] = 2f + i * 0.5f;
            var depth = new NativeListItem<float>("Do sau cho dau xe (m)", "Xe dau cach cua bao nhieu met vao trong.", depths) { SelectedIndex = 5 };
            depth.ItemChanged += (o, e) => { Shop s = _shops[_setupShop]; s.Depth = depth.SelectedItem; SaveGeo(s); };
            var lifts = new float[21];
            for (int i = 0; i < lifts.Length; i++) lifts[i] = -2f + i * 0.25f;
            var lift = new NativeListItem<float>("Nang / ha cua (m)", "Chinh cho mep duoi cua cuon cham dat.", lifts) { SelectedIndex = 8 };
            lift.ItemChanged += (o, e) => { Shop s = _shops[_setupShop]; s.DoorZ = lift.SelectedItem; PlaceDoor(s); SaveGeo(s); };
            var models = new NativeListItem<string>("Mau cua cuon", "Chon mau vua khung cua.", DoorModels);
            models.ItemChanged += (o, e) => { Shop s = _shops[_setupShop]; s.DoorModel = Game.GenerateHash(models.SelectedItem); RespawnDoor(s); SaveGeo(s); };
            var test = new NativeItem("Mo / dong cua (thu)", "Kiem tra cua keo len co lot het khung khong.");
            test.Activated += (o, e) => { Shop s = _shops[_setupShop]; s.DoorTarget = s.DoorTarget > 0.5f ? 0f : 1f; };
            var reset = new NativeItem("Ve vi tri mac dinh", "Bo vi tri da chinh, dung toa do trong .ini.");
            reset.Activated += (o, e) =>
            {
                Shop s = _shops[_setupShop];
                s.Pos = s.DefPos; s.Heading = s.DefHeading; s.Depth = 4.5f; s.DoorZ = 0f;
                SaveManager.Set(SaveSection, s.Key + "Geo", "");
                if (s.Blip != null && s.Blip.Exists()) s.Blip.Position = s.Pos;
                RespawnDoor(s);
            };
            var go = new NativeItem("Dat diem den toi xuong nay");
            go.Activated += (o, e) => { World.WaypointPosition = _shops[_setupShop].Pos; };
            _setupMenu.Add(pick);
            _setupMenu.Add(place);
            _setupMenu.Add(depth);
            _setupMenu.Add(lift);
            _setupMenu.Add(models);
            _setupMenu.Add(test);
            _setupMenu.Add(reset);
            _setupMenu.Add(go);
            _gPool.Add(_setupMenu);
        }

        private void RespawnDoor(Shop s)
        {
            DeleteDoor(s);
            s.DoorRatio = s.DoorTarget = 0f;
            SpawnDoor(s);
        }

        private void OpenSetupMenu()
        {
            if (_setupMenu == null || _gState != GState.None) return;
            _setupMenu.Visible = true;
        }

        private void DrawSetupMarkers()
        {
            Shop s = _shops[_setupShop];
            World.DrawMarker(MarkerType.VerticalCylinder, s.CarSpot - new Vector3(0f, 0f, 0.2f), Vector3.Zero, Vector3.Zero,
                new Vector3(2.5f, 2.5f, 0.6f), Color.FromArgb(120, 90, 200, 255));
            World.DrawMarker(MarkerType.ChevronUpx1, s.Pos + new Vector3(0f, 0f, 0.4f), s.Fwd, new Vector3(90f, 0f, 0f),
                new Vector3(1.2f, 1.2f, 1.2f), Color.FromArgb(200, 255, 255, 255));
        }
    }
}
