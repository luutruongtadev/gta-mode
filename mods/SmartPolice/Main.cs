using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace SmartPolice
{
    /// <summary>
    /// Cảnh sát thông minh hơn (chạy với truy nã gốc lẫn RealisticWanted):
    ///  - Bộ đàm điều phối: mô tả xe, màu, hướng chạy, khu vực khi bạn bị truy nã.
    ///  - Từ 3 sao: lập chốt chặn phía trước đường bạn chạy, kèm dải đinh.
    ///  - Khi mất dấu bạn: lập chốt quanh vị trí cuối cùng.
    ///  - Cảnh sát đi bộ bắn thủng lốp xe bạn.
    ///  - Trực thăng bật đèn rọi ban đêm.
    ///  - Chiến thuật tốt hơn: núp chỗ nấp, áp sát, độ chính xác tăng theo số sao.
    /// </summary>
    public class Main : Script
    {
        private sealed class Roadblock
        {
            public readonly List<Entity> Entities = new List<Entity>();
            public Prop Spikes;
            public Vector3 Position;
            public readonly HashSet<int> Engaged = new HashSet<int>();
            public readonly List<Ped> Cops = new List<Ped>();
        }

        private static readonly string[] CountyZones =
            { "SANDY", "DESRT", "GRAPES", "HARMO", "ALAMO", "PALETO", "PALFOR", "CMSW", "MTCHIL", "ZANCUDO", "LAGO", "GALFISH", "NCHU", "GREATC", "SLAB", "RTRAK" };

        private readonly int _roadblockMinStars, _roadblockIntervalMs, _tireShotChance;
        private readonly bool _spikes, _dispatch, _cordon;

        private readonly List<Roadblock> _roadblocks = new List<Roadblock>();
        private readonly HashSet<int> _tunedCops = new HashSet<int>();
        private int _lastStars;
        private bool _wasLost;
        private int _nextRoadblock, _nextTireCheck, _nextTune, _nextDispatch;

        public Main()
        {
            _roadblockMinStars = Settings.GetValue("Roadblock", "MinStars", 3);
            _roadblockIntervalMs = Settings.GetValue("Roadblock", "IntervalSeconds", 50) * 1000;
            _spikes = Settings.GetValue("Roadblock", "SpikeStrips", true);
            _cordon = Settings.GetValue("Roadblock", "CordonWhenLost", true);
            _tireShotChance = Settings.GetValue("Tactics", "TireShotChancePercent", 15);
            _dispatch = Settings.GetValue("Tactics", "DispatchRadio", true);

            Tick += Perf.Wrap(this, "SmartPolice", OnTick);
            Aborted += (s, e) => ClearRoadblocks(true);
        }

        private void OnTick(object sender, EventArgs e)
        {
            Ped player = ModUtil.PlayerPed;
            int stars = Game.Player.WantedLevel;
            int now = Game.GameTime;

            if (player.IsDead || stars == 0 || ModUtil.ShouldPause())
            {
                if (_roadblocks.Count > 0) ClearRoadblocks(false);
                _lastStars = 0;
                _wasLost = false;
                return;
            }

            if (_dispatch && (stars > _lastStars || now >= _nextDispatch)) Dispatch(player, stars);
            _lastStars = stars;

            bool lost = Function.Call<bool>(Hash.ARE_PLAYER_STARS_GREYED_OUT, Game.Player);
            if (lost && !_wasLost && _cordon && stars >= 2) SetupCordon(Game.Player.WantedCenterPosition, stars);
            _wasLost = lost;

            Vehicle veh = player.CurrentVehicle;
            if (!lost && veh != null && veh.Speed > 10f && stars >= _roadblockMinStars && now >= _nextRoadblock)
            {
                _nextRoadblock = now + _roadblockIntervalMs;
                Vector3 ahead = player.Position + veh.ForwardVector * (160f + veh.Speed * 2f);
                CreateRoadblock(ahead, player.Position, stars);
            }

            if (_roadblocks.Count > 0)
            {
                CheckSpikes(veh);                                       // mỗi frame: xe chạy nhanh có thể vượt qua dải đinh trong vài frame
                if (ModUtil.Every(ref _nextRoadblockUpdate, 200)) UpdateRoadblocks(player);
            }

            if (ModUtil.Every(ref _nextTireCheck, 3000))
            {
                if (veh != null && stars >= 2) TryShootTires(player, veh);
                HeliSpotlights(player);
            }
            if (ModUtil.Every(ref _nextTune, 2000)) TuneCops(player, stars);
        }

        // ------------------------------------------------------------------ bộ đàm

        private void Dispatch(Ped player, int stars)
        {
            _nextDispatch = Game.GameTime + 60_000;
            string zone = World.GetZoneLocalizedName(player.Position);
            Vehicle v = player.CurrentVehicle;
            string what = v != null
                ? $"nghi pham lai {v.LocalizedName}, mau {v.Mods.PrimaryColor}, huong {ModUtil.CardinalDirection(v.Heading)}"
                : $"nghi pham di bo, huong {ModUtil.CardinalDirection(player.Heading)}";
            string level = stars >= 4 ? "Cho phep dung vu luc toi da." : stars >= 3 ? "Lap chot chan tren tuyen duong." : "Tiep can than trong.";
            Notification.Show($"~b~[Dieu phoi]~s~ Tat ca don vi gan {zone}: {what}. {level}");
        }

        // ------------------------------------------------------------------ chốt chặn

        private void CreateRoadblock(Vector3 around, Vector3 approachFrom, int stars)
        {
            // Giới hạn theo preset: High 2 chốt, còn lại 1 chốt; không lập chốt khi game quá tải
            if (_roadblocks.Count >= (Perf.Preset == PerfPreset.High ? 2 : 1) || Perf.Level == LoadLevel.Critical) return;
            int copsPerCar = Perf.Preset == PerfPreset.High ? 2 : 1;
            if (!Perf.TryReserveSpawn(copsPerCar * 2)) return;
            if (!ModUtil.TryGetRoadNode(around, out Vector3 node, out _)) return;
            if (node.DistanceTo(approachFrom) < 90f) return;                 // quá gần, kịp nhìn thấy lúc xuất hiện
            if (GameplayCamera.Position.DistanceTo(node) < 70f) return;
            for (int i = 0; i < _roadblocks.Count; i++) if (_roadblocks[i].Position.DistanceTo(node) < 80f) return;

            bool county = CountyZones.Contains(ModUtil.ZoneAt(node));
            string carModel = stars >= 4 ? "fbi2" : county ? "sheriff" : (ModUtil.Rng.Next(2) == 0 ? "police" : "police2");
            string copModel = stars >= 4 ? "s_m_y_swat_01" : county ? "s_m_y_sheriff_01" : "s_m_y_cop_01";
            WeaponHash gun = stars >= 4 ? WeaponHash.CarbineRifle : stars >= 3 ? WeaponHash.PumpShotgun : WeaponHash.Pistol;

            Vector3 dir = (node - approachFrom);
            dir.Z = 0;
            dir.Normalize();
            var right = new Vector3(dir.Y, -dir.X, 0f);
            float barrierHeading = (right).ToHeading();

            var rb = new Roadblock { Position = node };
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 carPos = node + right * (3.2f * side);
                Vehicle car = ModUtil.SpawnVehicle(carModel, carPos, barrierHeading + (side > 0 ? 0f : 180f));
                if (car == null) continue;
                car.PlaceOnGround();
                car.IsSirenActive = true;
                car.IsPersistent = true;
                rb.Entities.Add(car);

                for (int i = 0; i < copsPerCar; i++)
                {
                    Vector3 copPos = carPos + dir * 3f + right * (i == 0 ? -1f : 1f);
                    Ped cop = ModUtil.SpawnPed(copModel, copPos, (-dir).ToHeading());
                    if (cop == null) continue;
                    cop.IsPersistent = true;
                    cop.RelationshipGroup = Game.GenerateHash("COP");
                    cop.Weapons.Give(gun, 300, true, true);
                    cop.Task.GuardCurrentPosition();
                    rb.Entities.Add(cop);
                    rb.Cops.Add(cop);
                }
            }

            if (_spikes)
            {
                Vector3 spikePos = node - dir * 12f;
                rb.Spikes = ModUtil.SpawnProp("p_ld_stinger_s", spikePos);
                if (rb.Spikes != null)
                {
                    rb.Spikes.Heading = barrierHeading;
                    Function.Call<bool>(Hash.PLACE_OBJECT_ON_GROUND_PROPERLY, rb.Spikes);
                    rb.Spikes.IsPositionFrozen = true;
                    rb.Entities.Add(rb.Spikes);
                }
            }

            if (rb.Entities.Count > 0) _roadblocks.Add(rb);
            ReportSpawned();
        }

        private void SetupCordon(Vector3 lastKnown, int stars)
        {
            for (int i = 0; i < 2; i++)
            {
                double a = ModUtil.Rng.NextDouble() * Math.PI * 2;
                Vector3 p = lastKnown + new Vector3((float)Math.Cos(a), (float)Math.Sin(a), 0) * 130f;
                CreateRoadblock(p, lastKnown, stars);
            }
            if (_dispatch) Notification.Show("~b~[Dieu phoi]~s~ Mat dau nghi pham. Phong toa khu vuc xung quanh!");
        }

        private static readonly int[] Wheels = { 0, 1, 4, 5 };
        private int _nextRoadblockUpdate;

        private void ReportSpawned()
        {
            int n = 0;
            for (int i = 0; i < _roadblocks.Count; i++)
                for (int c = 0; c < _roadblocks[i].Cops.Count; c++)
                    if (_roadblocks[i].Cops[c].Exists()) n++;
            Perf.SetSpawned("SmartPolice", n);
        }

        private void UpdateRoadblocks(Ped player)
        {
            for (int i = _roadblocks.Count - 1; i >= 0; i--)
            {
                Roadblock rb = _roadblocks[i];
                float dist = rb.Position.DistanceTo(player.Position);

                if (dist > 350f) { DeleteRoadblock(rb, true); _roadblocks.RemoveAt(i); ReportSpawned(); continue; }

                // Chỉ ra lệnh chiến đấu MỘT lần cho mỗi cảnh sát (không ghi đè task liên tục)
                if (dist < 70f)
                    for (int c = 0; c < rb.Cops.Count; c++)
                    {
                        Ped cop = rb.Cops[c];
                        if (ModUtil.IsAlive(cop) && rb.Engaged.Add(cop.Handle)) cop.Task.FightAgainst(player);
                    }
            }
        }

        private void CheckSpikes(Vehicle veh)
        {
            if (veh == null) return;
            for (int i = 0; i < _roadblocks.Count; i++)
            {
                Roadblock rb = _roadblocks[i];
                if (rb.Spikes != null && rb.Spikes.Exists() && veh.Position.DistanceTo(rb.Spikes.Position) < 3f)
                {
                    foreach (int wheel in Wheels)
                        Function.Call(Hash.SET_VEHICLE_TYRE_BURST, veh, wheel, true, 1000f);
                    rb.Spikes.Delete();
                    rb.Spikes = null;
                    Notification.Show("~r~Ban can phai dai dinh!");
                }
            }
        }

        private void DeleteRoadblock(Roadblock rb, bool hard)
        {
            foreach (Entity e in rb.Entities)
            {
                if (e == null || !e.Exists()) continue;
                if (hard && !e.IsOnScreen) e.Delete();
                else e.MarkAsNoLongerNeeded();
            }
        }

        private void ClearRoadblocks(bool hard)
        {
            foreach (Roadblock rb in _roadblocks) DeleteRoadblock(rb, hard);
            _roadblocks.Clear();
            Perf.SetSpawned("SmartPolice", 0);
        }

        // ------------------------------------------------------------------ chiến thuật

        private void TryShootTires(Ped player, Vehicle veh)
        {
            bool copShooting = false;
            foreach (Ped c in SharedScan.Peds(35f))
                if (ModUtil.IsAlive(c) && ModUtil.IsCop(c) && !c.IsInVehicle() && ModUtil.CanSee(c, veh)) { copShooting = true; break; }
            if (!copShooting || ModUtil.Rng.Next(100) >= _tireShotChance) return;

            int[] wheels = { 0, 1, 4, 5 };
            Function.Call(Hash.SET_VEHICLE_TYRE_BURST, veh, wheels[ModUtil.Rng.Next(wheels.Length)], false, 1000f);
            Notification.Show("~o~Canh sat ban thung lop xe ban!");
        }

        private void HeliSpotlights(Ped player)
        {
            if (!ModUtil.IsNight()) return;
            int polmav = Game.GenerateHash("polmav");
            foreach (Vehicle heli in SharedScan.Vehicles(Perf.Radius(200f)))
                if (heli.Exists() && heli.Model.Hash == polmav) Function.Call(Hash.SET_VEHICLE_SEARCHLIGHT, heli, true, true);
        }

        private void TuneCops(Ped player, int stars)
        {
            foreach (Ped cop in SharedScan.Peds(Perf.Radius(90f)))
            {
                if (!ModUtil.IsAlive(cop) || !ModUtil.IsCop(cop)) continue;
                cop.Accuracy = stars <= 1 ? 10 : Math.Min(50, 10 + stars * 8); // 2 sao 26, 3 sao 34, 5 sao 50
                if (!_tunedCops.Add(cop.Handle)) continue;

                Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, cop, 0, true);   // dùng chỗ nấp
                Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, cop, 1, true);   // dùng xe
                Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, cop, 2, true);   // bắn từ xe
                Function.Call(Hash.SET_PED_COMBAT_ABILITY, cop, 2);            // chuyên nghiệp
                Function.Call(Hash.SET_PED_COMBAT_MOVEMENT, cop, 2);           // áp sát
                Function.Call(Hash.SET_PED_SEEING_RANGE, cop, 90f);
            }
            if (_tunedCops.Count > 400) _tunedCops.Clear();
        }
    }
}
