using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace Business
{
    /// <summary>Cảnh sự kiện trong thành phố quanh cơ sở của bạn (sự kiện tuần, đối thủ, rủi ro, nhân viên).</summary>
    public partial class Main
    {
        private LiveScene PickEventScene(SiteDef d, BizState s, Ped player, int hour, WeekEvent ev) => null;

        // ------------------------------------------------------------------ thợ sửa thiết bị

        /// <summary>Xe thợ tới, thợ hàn sửa trước cửa khoảng 20 giây rồi đi; xong thì thiết bị như mới.</summary>
        private sealed class RepairScene : LiveScene
        {
            private Vehicle _van;
            private Ped _tech;
            private Vector3 _door, _stop;
            private int _stage, _until, _start;

            public override bool Start(Ped player)
            {
                _door = Pos(Site);
                if (!ModUtil.TryGetRoadNode(_door + OutDir(_door) * 10f, out _stop, out _) || _stop.DistanceTo(_door) > 45f) return false;
                Vector3 far = ModUtil.RandomGroundPoint(_stop, 90f, 140f);
                if (far == Vector3.Zero || !ModUtil.TryGetRoadNode(far, out Vector3 start, out float heading) || !Perf.TryReserveSpawn(1)) return false;
                _van = AddVehicle("burrito", start, heading);
                _tech = AddPed("s_m_y_construct_01", start + new Vector3(0, 0, 3f), heading);
                if (_van == null || _tech == null) return false;
                _tech.SetIntoVehicle(_van, VehicleSeat.Driver);
                _tech.BlockPermanentEvents = true;
                _tech.Task.DriveTo(_van, _stop, 6f, 12f, DrivingStyle.Normal);
                _start = Game.GameTime;
                return true;
            }

            public override void Update(Ped player)
            {
                if (!ModUtil.IsAlive(_tech) || _van == null || !_van.Exists()) { Fix(); Done = true; return; }
                int now = Game.GameTime;
                switch (_stage)
                {
                    case 0:
                        if (_van.Position.DistanceTo(_stop) < 10f && _van.Speed < 1f || now - _start > 70000)
                        {
                            if (_van.Position.DistanceTo(_stop) > 30f && !_van.IsOnScreen) _van.Position = _stop;
                            _tech.Task.LeaveVehicle(_van, false);
                            _stage = 1; _until = now + 2500;
                        }
                        break;
                    case 1:
                        if (now < _until) break;
                        _tech.Task.GoTo(_door + OutDir(_door) * 1.5f);
                        _stage = 2; _until = now + 25000;
                        break;
                    case 2:
                        if (_tech.Position.DistanceTo(_door) < 3.5f || now > _until)
                        {
                            _tech.Task.StartScenario("WORLD_HUMAN_WELDING", (_door - _tech.Position).ToHeading());
                            _stage = 3; _until = now + 20000;
                        }
                        break;
                    case 3:
                        if (now < _until) break;
                        Fix();
                        ModUtil.Speak(_tech, "GENERIC_BYE");
                        _tech.Task.ClearAll();
                        _tech.Task.EnterVehicle(_van, VehicleSeat.Driver);
                        _stage = 4; _until = now + 15000;
                        break;
                    case 4:
                        if (_tech.IsInVehicle(_van) || now > _until)
                        {
                            _tech.Task.CruiseWithVehicle(_van, 12f, DrivingStyle.Normal);
                            _stage = 5; _until = now + 10000;
                        }
                        break;
                    case 5:
                        if (now > _until) Done = true;
                        break;
                }
            }

            private bool _fixed;
            private void Fix()
            {
                if (_fixed) return;
                _fixed = true;
                State.Condition = 100; State.Broken = false;
                M.SaveAll();
                Notification.Show($"~g~Tho da sua xong thiet bi o {Site.Name}.");
            }

            public override void End() { Fix(); base.End(); }
        }

        // ------------------------------------------------------------------ đồ trang trí theo nâng cấp (giai đoạn sau)

        private void UpdateDressing(Ped player) { }
        private void CleanupDressing() { }
        internal void RefreshDressing() { }
    }
}
