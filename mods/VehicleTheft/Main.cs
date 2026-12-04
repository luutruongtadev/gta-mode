using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace VehicleTheft
{
    /// <summary>
    /// Trộm xe kiểu GTA 6:
    ///  - Ba mức bảo mật (Thuong / Tam trung / Xe sang) theo lớp xe + giá ước tính. Xe càng xịn càng hay khóa, có báo động, có định vị.
    ///  - Đứng ở cửa lái xe khóa: chữ thao tác SLIM JIM / SAO CHEP CHIA / DAP KINH (DoorPrompt.cs). Phím N, M cũ vẫn dùng được.
    ///  - Slim Jim: mini-game canh thời gian. Máy sao chép chìa: giữ E, mở khóa và nổ máy luôn (Tools.cs).
    ///  - App CarScan trên điện thoại: quét xe phía trước, thẻ thông tin hiện ngay trên xe (CarScan.cs).
    ///  - Vào ghế lái xe đậu: phải câu điện (có máy sao chép chìa thì nhanh hơn). Cướp xe đang chạy thì không cần.
    ///  - Xe có định vị: lái đi một lúc thì cảnh sát được báo vị trí.
    ///  - Xe cá nhân (có biểu tượng trên bản đồ), xe nhiệm vụ: không bị ảnh hưởng.
    /// Định danh xe theo handle CHỈ trong phiên chơi (không lưu ra file).
    /// </summary>
    public partial class Main : Script
    {
        private sealed class CarState
        {
            public bool Parked;      // xe đậu, tắt máy, không người lái lúc bạn tới gần
            public bool LockedByUs;
            public bool Hotwired;
            public Tier Tier;
            public int Price;
            public bool Alarm, Tracker;
            public bool TrackerFired;
            public bool Reported;    // đã bị báo mất (báo động hú, có người thấy, cướp xe có người lái, định vị đã báo)
        }

        private readonly Dictionary<int, CarState> _cars = new Dictionary<int, CarState>();
        private readonly Keys _smashKey, _pickKey;
        private readonly int _smashWitnessChance, _pickFailPerSec;
        private readonly float _lockMult;
        private readonly int _trackerDelayMs, _trackerEveryMs, _trackerReports;

        private Vehicle _hotwireCar;
        private int _hotwireStart, _hotwireDuration;
        private bool _hotwireCopier;
        private Vehicle _lastVehicle;
        private int _nextScan;
        private Vehicle _near;
        private readonly TextElement _hud;
        private static readonly Color PickColor = Color.FromArgb(255, 170, 110, 255), WireColor = Color.FromArgb(255, 255, 200, 60);

        // Xe trộm có định vị đang lái
        private Vehicle _trackedCar;
        private int _trackerNext, _trackerLeft;

        public Main()
        {
            _smashKey = Settings.GetValue("Keys", "SmashWindow", Keys.N);
            _pickKey = Settings.GetValue("Keys", "Lockpick", Keys.M);
            _smashWitnessChance = Settings.GetValue("Theft", "SmashAlarmChance", 40);
            _pickFailPerSec = Settings.GetValue("Theft", "LockpickFailChancePerSecond", 4);
            _lockMult = Settings.GetValue("Theft", "LockChanceMultiplier", 1f);
            _trackerDelayMs = Settings.GetValue("Theft", "TrackerDelaySeconds", 20) * 1000;
            _trackerEveryMs = Math.Max(10, Settings.GetValue("Theft", "TrackerEverySeconds", 45)) * 1000;
            _trackerReports = Settings.GetValue("Theft", "TrackerReports", 3);

            _hud = new TextElement("", new PointF(GTA.UI.Screen.Width / 2f, GTA.UI.Screen.Height - 120f), 0.45f, Color.White,
                GTA.UI.Font.ChaletLondon, Alignment.Center) { Outline = true, Shadow = true };

            InitTools();
            InitDoorPrompt();
            InitCarScan();
            InitRegistry();

            ModBus.SetFlag("VehicleTheft", true);
            Tick += Perf.Wrap(this, "VehicleTheft", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) =>
            {
                ModBus.SetFlag("VehicleTheft", false);
                ShutdownDoorPrompt();
                ShutdownTools();
                ShutdownCarScan();
                ShutdownRegistry();
            };
        }

        // ------------------------------------------------------------------ mức bảo mật

        private static int HotwireMs(Vehicle v, Tier t)
        {
            if (v.ClassType == VehicleClass.Motorcycles) return 2_500;
            return t == Tier.Luxury ? 9_000 : t == Tier.Mid ? 6_000 : 4_000;
        }

        private static int LockpickMs(Tier t) => t == Tier.Luxury ? 10_000 : t == Tier.Mid ? 7_000 : 4_500;

        private static int PriceOf(Vehicle v) =>
            TheftRules.EstimatePrice((int)v.ClassType, Function.Call<float>(Hash.GET_VEHICLE_MODEL_ESTIMATED_MAX_SPEED, v.Model.Hash));

        private bool Eligible(Vehicle v)
        {
            if (v == null || !v.Exists() || v.IsDead) return false;
            if (IsRegistered(v)) return false;                                            // xe đã đăng ký của bạn
            switch (v.ClassType)
            {
                case VehicleClass.Cycles:
                case VehicleClass.Boats:
                case VehicleClass.Helicopters:
                case VehicleClass.Planes:
                case VehicleClass.Emergency:
                case VehicleClass.Military:
                case VehicleClass.Trains:
                    return false;
            }
            if (Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY, v)) return false;   // xe nhiệm vụ / xe mod khác tạo
            if (v.AttachedBlip != null && v.AttachedBlip.Exists()) return false;          // xe cá nhân
            return true;
        }

        private CarState StateOf(Vehicle v) => v != null && _cars.TryGetValue(v.Handle, out CarState s) ? s : null;

        /// <summary>Quyết định một lần cho mỗi xe: mức bảo mật, báo động, định vị; xe đậu thì có thể bị khóa.</summary>
        private CarState Decide(Vehicle v)
        {
            CarState st = StateOf(v);
            if (st != null) return st;
            bool parked = v.Driver == null && !v.IsEngineRunning && v.PassengerCount == 0;
            int price = PriceOf(v);
            Tier tier = TheftRules.TierOf((int)v.ClassType, price);
            st = new CarState
            {
                Parked = parked,
                Price = price,
                Tier = tier,
                Alarm = ModUtil.Rng.Next(100) < TheftRules.AlarmChance(tier),
                Tracker = ModUtil.Rng.Next(100) < TheftRules.TrackerChance(tier),
            };
            _cars[v.Handle] = st;
            if (!parked) return st;

            Function.Call(Hash.SET_VEHICLE_NEEDS_TO_BE_HOTWIRED, v, false); // mod tự xử lý câu điện
            if (v.ClassType != VehicleClass.Motorcycles && v.LockStatus <= VehicleLockStatus.Unlocked
                && ModUtil.Rng.Next(100) < TheftRules.LockChance(tier) * _lockMult)
            {
                v.LockStatus = VehicleLockStatus.CannotEnter;
                st.LockedByUs = true;
            }
            return st;
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            TickCarScanApp(); // ô app iFruit: mỗi frame, trước mọi lệnh return
            Ped player = ModUtil.PlayerPed;
            if (player.IsDead || ModUtil.ShouldPause())
            {
                CancelHotwire(); CancelDoorAction(); HideDoorPrompt();
                if (_regOn && _gState != GState.None) EndSession(false);
                return;
            }

            TickTools(player);
            TickCarScanCard(player);
            TickRegistry(player);

            Vehicle current = player.CurrentVehicle;
            if (current != _lastVehicle)
            {
                if (current != null && current.Driver == player) { RegistryOnEntered(current); OnEnteredDriverSeat(current); }
                if (current == null) { CancelHotwire(); _trackedCar = null; }
                _lastVehicle = current;
            }

            if (_hotwireCar != null) { UpdateHotwire(player); return; }
            if (current != null) { HideDoorPrompt(); UpdateTracker(player, current); return; }

            if (ModUtil.Every(ref _nextScan, 250))
            {
                DecideNearbyCars();
                _near = World.GetClosestVehicle(player.Position, 3.5f);   // cache 250ms thay vì mỗi frame
            }

            Vehicle near = _near != null && _near.Exists() ? _near : null;
            CarState st = StateOf(near);
            bool locked = st != null && st.LockedByUs && near.LockStatus == VehicleLockStatus.CannotEnter;
            if (!TickDoorPrompt(player, locked ? near : null, st) && locked)
                ModUtil.HelpText($"Xe bi khoa.~n~~b~{_smashKey}~s~: dap kinh (on ao)~n~~b~{_pickKey}~s~: cay khoa (yen lang)");

            if (_cars.Count > 400) Prune();
        }

        private void DecideNearbyCars()
        {
            foreach (Vehicle v in SharedScan.Vehicles(6f))
                if (!_cars.ContainsKey(v.Handle) && Eligible(v)) Decide(v);
        }

        private void Prune()
        {
            var dead = new List<int>();
            foreach (var kv in _cars)
                if (!Function.Call<bool>(Hash.DOES_ENTITY_EXIST, kv.Key)) dead.Add(kv.Key);
            foreach (int h in dead) _cars.Remove(h);
        }

        // ------------------------------------------------------------------ định vị

        private void UpdateTracker(Ped player, Vehicle v)
        {
            if (_trackedCar != v || _trackerLeft <= 0 || v.Driver != player) return;
            if (Game.GameTime < _trackerNext) return;
            CarState st = StateOf(v);
            if (st != null && !st.TrackerFired)
            {
                st.TrackerFired = true;
                st.Reported = true;
                Notification.Show("~r~Xe co dinh vi!~s~ Canh sat dang nhan vi tri. Bo xe hoac chay that xa.");
            }
            ModBus.ReportCrime("Xe trom bi dinh vi", 1, v.Position, true);
            _trackerLeft--;
            _trackerNext = Game.GameTime + _trackerEveryMs;
        }

        /// <summary>Bắt đầu đếm định vị khi đã lấy được xe trộm (câu điện xong / sao chép chìa xong).</summary>
        private void StartTracker(Vehicle v, CarState st)
        {
            if (st == null || !st.Tracker || st.TrackerFired || _trackerReports <= 0) return; // đã bị báo rồi thì không đếm lại
            _trackedCar = v;
            _trackerLeft = _trackerReports;
            _trackerNext = Game.GameTime + _trackerDelayMs;
        }

        // ------------------------------------------------------------------ đập kính / cạy khóa (phím cũ)

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (_regOn && e.KeyCode == _lscKey) _lscPressedAt = Game.GameTime;
            if (e.KeyCode != _smashKey && e.KeyCode != _pickKey) return;
            Ped player = ModUtil.PlayerPed;
            if (player.IsInVehicle() || player.IsDead || DoorBusy) return;

            Vehicle v = World.GetClosestVehicle(player.Position, 3.5f);
            CarState st = StateOf(v);
            if (st == null || !st.LockedByUs || v.LockStatus != VehicleLockStatus.CannotEnter) return;

            if (e.KeyCode == _smashKey) Smash(player, v, st);
            else Lockpick(player, v, st);
        }

        private void Smash(Ped player, Vehicle v, CarState st)
        {
            st.LockedByUs = false;
            v.LockStatus = VehicleLockStatus.CanBeBrokenInto;   // game tự chơi animation đập kính khi vào xe
            player.Task.EnterVehicle(v, VehicleSeat.Driver);

            // Xe có báo động: chắc chắn hú còi. Không có: kính vỡ vẫn ồn, người xung quanh có thể báo.
            if (st.Alarm)
            {
                TriggerAlarm(v);
                st.Reported = true;
                ModBus.ReportCrime("Dap kinh trom xe", 1, v.Position, false);
            }
            else if (ModUtil.Rng.Next(100) < _smashWitnessChance / 2)
            {
                st.Reported = true;
                ModBus.ReportCrime("Dap kinh trom xe", 1, v.Position, false);
            }
        }

        private void Lockpick(Ped player, Vehicle v, CarState st)
        {
            int pickMs = LockpickMs(st.Tier);
            const string dict = "anim@amb@clubhouse@tutorial@bkr_tut_ig3@";
            const string anim = "machinic_loop_mechandplayer";

            player.Task.TurnTo(v, 500);
            Wait(500);
            if (ModUtil.RequestAnimDict(dict))
                player.Task.PlayAnimation(dict, anim, 4f, -1, AnimationFlags.Loop);

            int start = Game.GameTime, nextRoll = start + 1000;
            while (Game.GameTime - start < pickMs)
            {
                Game.DisableAllControlsThisFrame();
                Game.EnableControlThisFrame(GTA.Control.LookLeftRight);
                Game.EnableControlThisFrame(GTA.Control.LookUpDown);

                if (player.IsDead || player.IsRagdoll || !v.Exists() || player.Position.DistanceTo(v.Position) > 4f || Game.IsKeyPressed(Keys.Back))
                {
                    player.Task.ClearAll();
                    Notification.Show("Da bo cay khoa.");
                    return;
                }
                if (Game.GameTime >= nextRoll)
                {
                    nextRoll += 1000;
                    if (ModUtil.Rng.Next(100) < _pickFailPerSec)
                    {
                        player.Task.ClearAll();
                        FailNoise(v, st, "Trom xe");
                        Notification.Show(st.Alarm ? "~r~Truot tay! Coi bao dong hu.~s~ Dap kinh hoac chay di!" : "~o~Truot tay!~s~ Thu lai di.");
                        return;
                    }
                }
                ProgressUI.WorldRing(DoorPos(v), (Game.GameTime - start) / (float)pickMs, PickColor, "CAY KHOA · Backspace: bo");
                Yield();
            }

            player.Task.ClearAll();
            Unlock(v, st, false);
            player.Task.EnterVehicle(v, VehicleSeat.Driver);
            Notification.Show("~g~Mo khoa thanh cong.");
        }

        private static void TriggerAlarm(Vehicle v)
        {
            Function.Call(Hash.SET_VEHICLE_ALARM, v, true);
            Function.Call(Hash.START_VEHICLE_ALARM, v);
        }

        /// <summary>Thao tác hỏng: xe có báo động thì hú còi và bị báo án; không có thì chỉ bị báo án khi có người thấy.</summary>
        private void FailNoise(Vehicle v, CarState st, string crime)
        {
            if (st.Alarm)
            {
                TriggerAlarm(v);
                st.Reported = true;
                ModBus.ReportCrime(crime, 1, v.Position, false);
            }
            else if (ModUtil.Rng.Next(100) < 30)
            {
                st.Reported = true;
                ModBus.ReportCrime(crime, 1, v.Position, false);
            }
        }

        private static void Unlock(Vehicle v, CarState st, bool keyCopied)
        {
            st.LockedByUs = false;
            v.LockStatus = VehicleLockStatus.Unlocked;
            if (keyCopied) st.Hotwired = true; // có chìa: không cần câu điện
        }

        // ------------------------------------------------------------------ câu điện

        private void OnEnteredDriverSeat(Vehicle v)
        {
            CarState st = StateOf(v);
            if (st == null && Eligible(v)) st = Decide(v);
            if (st != null && !st.Parked && Eligible(v)) st.Reported = true; // cướp xe đang có người lái: chủ xe báo mất
            if (st == null || !st.Parked || !Eligible(v)) return;
            if (st.Hotwired)
            {
                // Đã có chìa (sao chép) hoặc đã câu điện lần trước: nổ máy luôn
                Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, true, false, true);
                if (_trackedCar != v) StartTracker(v, st);
                return;
            }

            _hotwireCopier = HasTool(ToolCloner);
            _hotwireCar = v;
            _hotwireStart = Game.GameTime;
            _hotwireDuration = _hotwireCopier ? TheftRules.CopierMs(st.Tier) : HotwireMs(v, st.Tier);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, false, true, true);
            if (ModUtil.RequestAnimDict("veh@std@ds@base"))
                ModUtil.PlayerPed.Task.PlayAnimation("veh@std@ds@base", "hotwire", 4f, -1, AnimationFlags.Loop | AnimationFlags.Secondary);
        }

        private void UpdateHotwire(Ped player)
        {
            Vehicle v = _hotwireCar;
            if (!ModUtil.IsAlive(v) || player.CurrentVehicle != v) { CancelHotwire(); return; }

            Game.DisableControlThisFrame(GTA.Control.VehicleAccelerate);
            Game.DisableControlThisFrame(GTA.Control.VehicleBrake);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, false, true, true);

            int elapsed = Game.GameTime - _hotwireStart;
            ProgressUI.Bar(_hotwireCopier ? "DANG SAO CHEP CHIA" : "DANG CAU DIEN", elapsed / (float)_hotwireDuration,
                _hotwireCopier ? PickColor : WireColor);
            if (elapsed < _hotwireDuration) return;

            CarState st = StateOf(v);
            st.Hotwired = true;
            _hotwireCar = null;
            player.Task.ClearAll();
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, true, false, true);
            Notification.Show(_hotwireCopier ? "~g~Da sao chep chia, xe no may." : "~g~Xe da no may.");
            StartTracker(v, st);
        }

        private void CancelHotwire()
        {
            if (_hotwireCar == null) return;
            _hotwireCar = null;
            Ped player = ModUtil.PlayerPed;
            if (ModUtil.IsPlayingAnim(player, "veh@std@ds@base", "hotwire")) player.Task.ClearAll();
        }
    }
}
