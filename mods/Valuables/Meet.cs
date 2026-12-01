using GTA;
using GTA.Math;
using GTA.UI;
using GtaMods.Shared;

namespace Valuables
{
    /// <summary>
    /// Tay buôn chợ đen: hẹn qua điện thoại (ban đêm), điểm hẹn đổi mỗi lần. Tới nơi thấy xe tải mở cửa sau, tay buôn và vệ sĩ.
    /// 10% là cảnh sát chìm (mất hàng, bị truy nã), 7% là bẫy cướp (vệ sĩ nổ súng - chống trả là tự vệ).
    /// </summary>
    public partial class Main
    {
        private Place _meet;
        private int _meetExpire;
        private FenceOutcome _meetOutcome;
        private Vehicle _meetVan;
        private Ped _fence, _guard;
        private Blip _meetBlip;
        private bool _ripTriggered, _metOnce;

        private static bool IsNight() { int h = World.CurrentTimeOfDay.Hours; return h >= 20 || h < 5; }

        private void StartMeet()
        {
            if (!IsNight()) { Notification.Show("Tay buon: \"Ban ngay khong lam an. Goi lai sau 20h.\""); return; }
            _meet = _meetSpots[Rng.Next(_meetSpots.Count)];
            _meetExpire = Game.GameTime + 8 * 60 * 1000;
            _meetOutcome = ValuableRules.RollFence(Rng);
            _ripTriggered = _metOnce = false;
            _meetBlip = World.CreateBlip(_meet.Pos);
            _meetBlip.Sprite = BlipSprite.Standard;
            _meetBlip.Color = BlipColor.Red;
            _meetBlip.Name = "Diem hen tay buon";
            _meetBlip.ShowRoute = true;
            ModBus.PhoneMessage("Tay buon", $"Gap o {_meet.Name}. Den mot minh, dung mang theo canh sat. Toi doi 8 phut.");
        }

        private void EndMeet(bool fenceLeaves)
        {
            if (_meetBlip != null && _meetBlip.Exists()) _meetBlip.Delete();
            _meetBlip = null;
            if (fenceLeaves && ModUtil.IsAlive(_fence) && _meetVan != null && _meetVan.Exists())
            {
                _fence.Task.EnterVehicle(_meetVan, VehicleSeat.Driver);
            }
            ModBus.UnmarkAttacker(_guard);
            Release(_fence); Release(_guard); Release(_meetVan);
            _fence = _guard = null;
            _meetVan = null;
            _meet = null;
        }

        private void UpdateMeet(Ped player)
        {
            if (_meet == null) return;
            float dist = _meet.Pos.DistanceTo(player.Position);
            if (Game.GameTime > _meetExpire && _fence == null) { ModBus.PhoneMessage("Tay buon", "Ban khong toi. Thoi."); EndMeet(false); return; }
            if (_metOnce && dist > 150f) { EndMeet(false); return; }

            if (dist < 120f && _meetVan == null && Perf.TryReserveSpawn(2))
            {
                Vector3 at = _meet.Pos;
                if (ModUtil.TryGetRoadNode(_meet.Pos, out Vector3 node, out float h) && node.DistanceTo(_meet.Pos) < 30f) at = node;
                _meetVan = ModUtil.SpawnVehicle("burrito3", at, 0f);
                if (_meetVan == null) { EndMeet(false); return; }
                _meetVan.IsPersistent = true;
                _meetVan.LockStatus = VehicleLockStatus.CannotEnter;
                _meetVan.Doors[VehicleDoorIndex.BackLeftDoor].Open(false, true);
                _meetVan.Doors[VehicleDoorIndex.BackRightDoor].Open(false, true);
                Vector3 back = _meetVan.Position - _meetVan.ForwardVector * 3.2f;
                _fence = ModUtil.SpawnPed("g_m_m_armboss_01", back, _meetVan.Heading + 180f);
                _guard = ModUtil.SpawnPed("g_m_m_armgoon_01", back + _meetVan.RightVector * 1.8f, _meetVan.Heading + 180f);
                if (_fence != null) { _fence.IsPersistent = true; _fence.BlockPermanentEvents = true; _fence.Task.StartScenario("WORLD_HUMAN_SMOKING", _fence.Heading); }
                if (_guard != null)
                {
                    _guard.IsPersistent = true;
                    _guard.Weapons.Give(WeaponHash.Pistol, 60, false, true);
                    _guard.Task.StartScenario("WORLD_HUMAN_GUARD_STAND", _guard.Heading);
                }
            }

            // Bẫy cướp: vệ sĩ rút súng khi bạn lại gần
            if (_meetOutcome == FenceOutcome.RipOff && !_ripTriggered && ModUtil.IsAlive(_guard) && _guard.Position.DistanceTo(player.Position) < 9f)
            {
                _ripTriggered = true;
                ModBus.MarkAttacker(_guard);
                _guard.Task.ClearAll();
                _guard.Task.FightAgainst(player);
                if (ModUtil.IsAlive(_fence)) { ModBus.MarkAttacker(_fence); _fence.Task.ClearAll(); _fence.Task.FleeFrom(player); }
                Notification.Show("~r~Bi gai bay!~s~ Ve si cua tay buon no sung.");
                _metOnce = true;
            }
        }

        private bool MeetInteraction(Ped player)
        {
            if (_meet == null || _ripTriggered || !ModUtil.IsAlive(_fence) || player.IsInVehicle() || _fence.Position.DistanceTo(player.Position) > 2.5f) return false;
            ModUtil.HelpText("~INPUT_CONTEXT~ Ban do cho tay buon");
            if (Game.IsControlJustPressed(GTA.Control.Context))
            {
                _metOnce = true;
                OpenSell(Buyer.Fence, "Tay buon cho den", _fence);
            }
            return true;
        }
    }
}
