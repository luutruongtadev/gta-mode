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
    /// Khóa xe, đập kính, câu điện:
    ///  - Xe đậu ven đường (không người lái, tắt máy) phần lớn bị KHÓA. Xe càng xịn càng hay khóa.
    ///  - Xe khóa: [N] đập kính (nhanh, ồn, dễ hú còi báo động) hoặc [M] cạy khóa (chậm, yên lặng, có thể hỏng).
    ///  - Vào ghế lái xe đậu: phải CÂU ĐIỆN vài giây mới nổ máy. Xe xịn câu lâu hơn.
    ///  - Cướp xe đang chạy (có chìa trong ổ) thì không cần câu điện.
    ///  - Xe cá nhân (có biểu tượng trên bản đồ), xe nhiệm vụ: không bị ảnh hưởng.
    /// </summary>
    public class Main : Script
    {
        private sealed class CarState
        {
            public bool Parked;      // xe đậu, tắt máy, không người lái lúc bạn tới gần
            public bool LockedByUs;
            public bool Hotwired;
        }

        private readonly Dictionary<int, CarState> _cars = new Dictionary<int, CarState>();
        private readonly Keys _smashKey, _pickKey;
        private readonly int _alarmSmashChance, _pickFailPerSec;
        private readonly float _lockMult;

        private Vehicle _hotwireCar;
        private int _hotwireStart, _hotwireDuration;
        private Vehicle _lastVehicle;
        private int _nextScan;
        private Vehicle _near;
        private readonly TextElement _hud;

        public Main()
        {
            _smashKey = Settings.GetValue("Keys", "SmashWindow", Keys.N);
            _pickKey = Settings.GetValue("Keys", "Lockpick", Keys.M);
            _alarmSmashChance = Settings.GetValue("Theft", "SmashAlarmChance", 40);
            _pickFailPerSec = Settings.GetValue("Theft", "LockpickFailChancePerSecond", 4);
            _lockMult = Settings.GetValue("Theft", "LockChanceMultiplier", 1f);

            _hud = new TextElement("", new PointF(GTA.UI.Screen.Width / 2f, GTA.UI.Screen.Height - 120f), 0.45f, Color.White,
                GTA.UI.Font.ChaletLondon, Alignment.Center) { Outline = true, Shadow = true };

            ModBus.SetFlag("VehicleTheft", true);
            Tick += Perf.Wrap(this, "VehicleTheft", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) => ModBus.SetFlag("VehicleTheft", false);
        }

        // ------------------------------------------------------------------ độ khó theo loại xe

        private static (int lockChance, int pickMs, int hotwireMs) Difficulty(Vehicle v)
        {
            switch (v.ClassType)
            {
                case VehicleClass.Super:
                case VehicleClass.Sports: return (90, 10_000, 9_000);
                case VehicleClass.SportsClassics:
                case VehicleClass.Coupes:
                case VehicleClass.SUVs:
                case VehicleClass.Sedans: return (70, 7_000, 6_000);
                case VehicleClass.Compacts:
                case VehicleClass.Muscle:
                case VehicleClass.OffRoad:
                case VehicleClass.Vans: return (55, 5_000, 4_500);
                case VehicleClass.Motorcycles: return (0, 0, 2_500);
                default: return (40, 4_000, 4_000);
            }
        }

        private static bool Eligible(Vehicle v)
        {
            if (v == null || !v.Exists() || v.IsDead) return false;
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

        private CarState StateOf(Vehicle v) => _cars.TryGetValue(v.Handle, out CarState s) ? s : null;

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            Ped player = ModUtil.PlayerPed;
            if (player.IsDead || ModUtil.ShouldPause()) { CancelHotwire(); return; }

            Vehicle current = player.CurrentVehicle;
            if (current != _lastVehicle)
            {
                if (current != null && current.Driver == player) OnEnteredDriverSeat(current);
                if (current == null) CancelHotwire();
                _lastVehicle = current;
            }

            if (_hotwireCar != null) { UpdateHotwire(player); return; }
            if (current != null) return;

            if (ModUtil.Every(ref _nextScan, 250))
            {
                DecideNearbyCars(player);
                _near = World.GetClosestVehicle(player.Position, 3.5f);   // cache 250ms thay vì mỗi frame
            }

            Vehicle near = _near != null && _near.Exists() ? _near : null;
            CarState st = near != null ? StateOf(near) : null;
            if (st != null && st.LockedByUs && near.LockStatus == VehicleLockStatus.CannotEnter)
                ModUtil.HelpText($"Xe bi khoa.~n~~b~{_smashKey}~s~: dap kinh (on ao)~n~~b~{_pickKey}~s~: cay khoa (yen lang)");

            if (_cars.Count > 400) Prune();
        }

        private void DecideNearbyCars(Ped player)
        {
            foreach (Vehicle v in SharedScan.Vehicles(6f))
            {
                if (_cars.ContainsKey(v.Handle) || !Eligible(v)) continue;
                bool parked = v.Driver == null && !v.IsEngineRunning && v.PassengerCount == 0;
                var st = new CarState { Parked = parked };
                _cars[v.Handle] = st;
                if (!parked) continue;

                Function.Call(Hash.SET_VEHICLE_NEEDS_TO_BE_HOTWIRED, v, false); // mod tự xử lý câu điện
                var (lockChance, _, _) = Difficulty(v);
                if (v.LockStatus <= VehicleLockStatus.Unlocked && ModUtil.Rng.Next(100) < lockChance * _lockMult)
                {
                    v.LockStatus = VehicleLockStatus.CannotEnter;
                    st.LockedByUs = true;
                }
            }
        }

        private void Prune()
        {
            var dead = new List<int>();
            foreach (var kv in _cars)
                if (!Function.Call<bool>(Hash.DOES_ENTITY_EXIST, kv.Key)) dead.Add(kv.Key);
            foreach (int h in dead) _cars.Remove(h);
        }

        // ------------------------------------------------------------------ đập kính / cạy khóa

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _smashKey && e.KeyCode != _pickKey) return;
            Ped player = ModUtil.PlayerPed;
            if (player.IsInVehicle() || player.IsDead) return;

            Vehicle v = World.GetClosestVehicle(player.Position, 3.5f);
            CarState st = v != null ? StateOf(v) : null;
            if (st == null || !st.LockedByUs || v.LockStatus != VehicleLockStatus.CannotEnter) return;

            if (e.KeyCode == _smashKey) Smash(player, v, st);
            else Lockpick(player, v, st);
        }

        private void Smash(Ped player, Vehicle v, CarState st)
        {
            st.LockedByUs = false;
            v.LockStatus = VehicleLockStatus.CanBeBrokenInto;   // game tự chơi animation đập kính khi vào xe
            player.Task.EnterVehicle(v, VehicleSeat.Driver);

            // Chỉ bị báo án khi còi xe hú (người xung quanh mới để ý)
            if (ModUtil.Rng.Next(100) < _alarmSmashChance)
            {
                TriggerAlarm(v);
                ModBus.ReportCrime("Dap kinh trom xe", 1, v.Position, false);
            }
        }

        private void Lockpick(Ped player, Vehicle v, CarState st)
        {
            var (_, pickMs, _) = Difficulty(v);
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
                        TriggerAlarm(v);
                        ModBus.ReportCrime("Trom xe", 1, v.Position, false);
                        Notification.Show("~r~Truot tay! Coi bao dong hu.~s~ Dap kinh hoac chay di!");
                        return;
                    }
                }
                int pct = (Game.GameTime - start) * 100 / pickMs;
                _hud.Caption = $"Dang cay khoa... ~b~{pct}%~s~  (Backspace: bo)";
                _hud.Draw();
                Yield();
            }

            player.Task.ClearAll();
            st.LockedByUs = false;
            v.LockStatus = VehicleLockStatus.Unlocked;
            player.Task.EnterVehicle(v, VehicleSeat.Driver);
            Notification.Show("~g~Mo khoa thanh cong.");
        }

        private static void TriggerAlarm(Vehicle v)
        {
            Function.Call(Hash.SET_VEHICLE_ALARM, v, true);
            Function.Call(Hash.START_VEHICLE_ALARM, v);
        }

        // ------------------------------------------------------------------ câu điện

        private void OnEnteredDriverSeat(Vehicle v)
        {
            CarState st = StateOf(v);
            if (st == null || !st.Parked || st.Hotwired || !Eligible(v)) return;

            var (_, _, hotwireMs) = Difficulty(v);
            _hotwireCar = v;
            _hotwireStart = Game.GameTime;
            _hotwireDuration = hotwireMs;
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
            _hud.Caption = $"Dang cau dien... ~y~{Math.Min(100, elapsed * 100 / _hotwireDuration)}%";
            _hud.Draw();
            if (elapsed < _hotwireDuration) return;

            StateOf(v).Hotwired = true;
            _hotwireCar = null;
            player.Task.ClearAll();
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, true, false, true);
            Notification.Show("~g~Xe da no may.");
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
