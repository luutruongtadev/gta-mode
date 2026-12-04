using System;
using System.Collections.Generic;
using System.Globalization;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace Valuables
{
    /// <summary>
    /// Đột nhập nhà giàu ban đêm (22h - 5h), Vinewood Hills / Rockford / Richman:
    ///  - Tới gần nhà: trong sân có két sắt, laptop trên bàn, tranh / tượng đóng thùng (vật thể thật).
    ///  - Két sắt: giữ E khoảng 8 giây (động tác vặn khóa) -> két mở, vàng / kim cương / đồng hồ rơi ra để nhặt.
    ///  - TIẾNG ỒN: chạy, nổ súng, phá két làm chủ nhà thức giấc -> chủ nhà cầm súng ra, gọi cảnh sát.
    ///    30% nhà có chuông báo động: bắt đầu phá két là chuông kêu, 20 giây sau cảnh sát biết.
    ///  - Mỗi nhà phải chờ 3 ngày trong game mới có đồ lại. Ngôi nhà nội thất không vào được: đồ để ngoài sân / hiên.
    /// </summary>
    public partial class Main
    {
        private readonly List<Place> _houses = new List<Place>
        {
            new Place { Id = "house_vinewood", Name = "Biet thu Vinewood Hills", Pos = new Vector3(-174.0f, 502.0f, 137.4f) },
            new Place { Id = "house_richman", Name = "Biet thu Richman", Pos = new Vector3(-1294.0f, 454.0f, 97.0f) },
            new Place { Id = "house_rockford", Name = "Biet thu Rockford Hills", Pos = new Vector3(-1517.0f, 125.0f, 50.0f) },
            new Place { Id = "house_kimble", Name = "Biet thu Kimble Hill", Pos = new Vector3(-1040.0f, 798.0f, 167.4f) },
            new Place { Id = "house_mirror", Name = "Nha giau Mirror Park", Pos = new Vector3(1301.0f, -574.0f, 71.7f) },
            new Place { Id = "house_eclipse", Name = "Biet thu Eclipse", Pos = new Vector3(-678.0f, 511.0f, 113.5f) },
        };

        private Place _burgHouse;
        private Prop _safe;
        private readonly List<Entity> _burgProps = new List<Entity>();
        private bool _safeOpen, _hasAlarm, _alarmed, _ownerAwake, _announcedHouse;
        private float _crack, _noise;
        private int _alarmPoliceAt, _nextBurgTick, _lastCrackTick;
        private Ped _owner;

        private void InitBurglary() { }

        private static bool IsBurglaryHour() { int h = World.CurrentTimeOfDay.Hours; return h >= 22 || h < 5; }

        private long HouseCooldown(Place p)
        {
            long.TryParse(SaveManager.Get(Section, "house." + p.Id, "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v);
            return v;
        }

        private void UpdateBurglary(Ped player)
        {
            if (!ModUtil.Every(ref _nextBurgTick, 250)) { if (_burgHouse != null) DrawNoise(); return; }

            if (_burgHouse == null)
            {
                if (!IsBurglaryHour()) return;
                foreach (Place h in _houses)
                    if (h.Pos.DistanceTo(player.Position) < 80f && GameMinute() >= HouseCooldown(h)) { SetupHouse(h); break; }
                return;
            }

            float dist = _burgHouse.Pos.DistanceTo(player.Position);
            if (dist > 130f || (!IsBurglaryHour() && dist > 40f)) { EndHouse(); return; }
            if (!_announcedHouse && dist < 40f)
            {
                _announcedHouse = true;
                Notification.Show($"~b~{_burgHouse.Name}:~s~ chu nha dang ngu. Ket sat, laptop, do co trong san. ~o~Di cham, dung ban sung~s~ - on qua chu nha se thuc day.");
            }

            // Tiếng ồn: chạy, nổ súng, đánh nhau gần nhà
            if (dist < 45f)
            {
                if (player.IsSprinting) _noise += 3f;
                else if (player.IsRunning) _noise += 1f;
                if (player.IsShooting) _noise += 45f;
                if (player.IsInMeleeCombat) _noise += 8f;
                if (player.IsInVehicle() && player.CurrentVehicle.Speed > 8f) _noise += 4f;
            }
            _noise = Math.Max(0f, _noise - 0.5f);
            if (_noise >= 100f && !_ownerAwake) WakeOwner(player);

            if (_hasAlarm && _alarmed && _alarmPoliceAt > 0 && Game.GameTime >= _alarmPoliceAt)
            {
                _alarmPoliceAt = 0;
                ModBus.ReportCrime("Bao dong dot nhap nha", 2, _burgHouse.Pos, true);
            }
        }

        private void DrawNoise()
        {
            if (_burgHouse == null || _noise < 5f || _burgHouse.Pos.DistanceTo(ModUtil.PlayerPed.Position) > 45f) return;
            int bars = Math.Min(10, (int)(_noise / 10f));
            string bar = new string('|', bars) + new string('.', 10 - bars);
            Function.Call(Hash.SET_TEXT_FONT, 4);
            Function.Call(Hash.SET_TEXT_SCALE, 0.4f, 0.4f);
            Function.Call(Hash.SET_TEXT_COLOUR, 255, _noise > 70 ? 80 : 220, 80, 230);
            Function.Call(Hash.SET_TEXT_CENTRE, true);
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, "Tieng on [" + bar + "]");
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, 0.5f, 0.82f, 0);
        }

        private Vector3 Yard(Place h, float side, float fwd)
        {
            Vector3 p = h.Pos + new Vector3(side, fwd, 0f);
            float z = World.GetGroundHeight(p + new Vector3(0, 0, 3f));
            if (z > 0 && Math.Abs(z - h.Pos.Z) < 4f) p.Z = z;
            return p;
        }

        private void SetupHouse(Place h)
        {
            _burgHouse = h;
            _safeOpen = _alarmed = _ownerAwake = _announcedHouse = false;
            _crack = _noise = 0f;
            _hasAlarm = Rng.NextDouble() < 0.3;

            _safe = ModUtil.SpawnProp("prop_ld_int_safe_01", Yard(h, 3f, 2f));
            if (_safe != null) { Function.Call(Hash.PLACE_OBJECT_ON_GROUND_PROPERLY, _safe); _safe.IsPositionFrozen = true; _burgProps.Add(_safe); }
            Prop table = ModUtil.SpawnProp("prop_table_03", Yard(h, -3f, 2.5f));
            if (table != null) { Function.Call(Hash.PLACE_OBJECT_ON_GROUND_PROPERLY, table); table.IsPositionFrozen = true; _burgProps.Add(table); }

            // Đồ giá trị để ngoài: laptop trên bàn, tranh / tượng
            List<string> loot = ValuableRules.Loot("house", Rng);
            for (int i = 0; i < loot.Count; i++)
            {
                Vector3 at = loot[i] == "val:laptop" ? Yard(h, -3f, 2.5f) + new Vector3(0, 0, 0.8f) : Yard(h, -1f + i * 1.5f, 4f);
                ValuableDef d = ValuableRules.ById(loot[i]);
                var data = new Dictionary<string, string>
                {
                    ["value"] = ValuableRules.RollValue(d, Rng).ToString(CultureInfo.InvariantCulture),
                    ["hot"] = (GameMinute() + ValuableRules.HotMinutes).ToString(CultureInfo.InvariantCulture),
                };
                WorldItems.Spawn(loot[i], at, data, 900000);
            }
        }

        private bool BurglaryInteraction(Ped player)
        {
            if (_burgHouse == null || _safe == null || !_safe.Exists() || _safeOpen || player.IsInVehicle()) return false;
            if (_safe.Position.DistanceTo(player.Position) > 1.6f) { _crack = Math.Max(0f, _crack - 0.01f); return false; }

            bool holding = Game.IsControlPressed(GTA.Control.Context);
            if (!holding) ModUtil.HelpText("Giu ~INPUT_CONTEXT~ de pha ket sat");
            if (holding || _crack > 0f)
                ProgressUI.WorldRing(_safe.Position + new GTA.Math.Vector3(0f, 0f, 0.7f), _crack, ProgressUI.DefaultAccent, holding ? "DANG PHA KET" : null);
            if (!holding) { _lastCrackTick = 0; return true; }

            int now = Game.GameTime;
            float dt = _lastCrackTick == 0 ? 0f : (now - _lastCrackTick) / 1000f;
            if (_lastCrackTick == 0)
            {
                player.Heading = (_safe.Position - player.Position).ToHeading();
                if (ModUtil.RequestAnimDict("mini@safe_cracking", 500))
                    player.Task.PlayAnimation("mini@safe_cracking", "dial_turn_anticlock_fast", 8f, -1, AnimationFlags.Loop);
                if (_hasAlarm && !_alarmed)
                {
                    _alarmed = true;
                    _alarmPoliceAt = now + 20000;
                    Function.Call(Hash.PLAY_SOUND_FROM_COORD, -1, "Burglar_Alarm", _burgHouse.Pos.X, _burgHouse.Pos.Y, _burgHouse.Pos.Z, 0, false, 0, false);
                    Notification.Show("~r~Nha co chuong bao dong!~s~ Canh sat se biet sau 20 giay.");
                }
            }
            _lastCrackTick = now;
            _crack = Math.Min(1f, _crack + dt / 8f);
            _noise += dt * 5f;
            if (_crack >= 1f)
            {
                _safeOpen = true;
                player.Task.ClearAll();
                Function.Call(Hash.PLAY_SOUND_FROM_COORD, -1, "Drill_Pin_Break", _safe.Position.X, _safe.Position.Y, _safe.Position.Z, "DLC_HEIST_FLEECA_SOUNDSET", false, 0, false);
                foreach (string id in ValuableRules.Loot("safe", Rng)) Drop(id, _safe.Position + _safe.ForwardVector * -0.8f, hot: true);
                Notification.Show("~g~Ket da mo!~s~ Nhat do roi chuon.");
                SetHouseCooldown();
            }
            return true;
        }

        private void WakeOwner(Ped player)
        {
            _ownerAwake = true;
            SetHouseCooldown();
            if (!Perf.TryReserveSpawn(1)) return;
            _owner = ModUtil.SpawnPed("a_m_m_bevhills_02", Yard(_burgHouse, 0f, 6f), 0f);
            if (_owner == null) return;
            _owner.IsPersistent = true;
            _owner.Weapons.Give(WeaponHash.Pistol, 30, true, true);
            ModUtil.Speak(_owner, "GENERIC_SHOCKED_HIGH");
            _owner.Task.FightAgainst(player);
            ModBus.ReportCrime("Dot nhap nha giau", 2, _burgHouse.Pos, false);
            Notification.Show("~r~Chu nha thuc day!~s~ Ho cam sung ra va goi canh sat.");
        }

        private void SetHouseCooldown()
        {
            if (_burgHouse == null) return;
            SaveManager.Set(Section, "house." + _burgHouse.Id, (GameMinute() + 3 * 1440).ToString(CultureInfo.InvariantCulture));
        }

        private void EndHouse()
        {
            foreach (Entity e in _burgProps) if (e != null && e.Exists()) e.Delete();
            _burgProps.Clear();
            _safe = null;
            Release(_owner);
            _owner = null;
            _burgHouse = null;
        }

        private void CleanupBurglary() => EndHouse();
    }
}
