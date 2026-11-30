using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace WildAnimals
{
    /// <summary>
    /// Thú hoang nguy hiểm:
    ///  - Ở núi, rừng, sa mạc, đầm lầy: báo sư tử, sói đồng cỏ (theo bầy), lợn rừng xuất hiện và rình tấn công.
    ///  - Ban đêm thú dữ nhiều hơn.
    ///  - Bơi ra vùng nước sâu: cá mập tới.
    ///  - Khu nghèo ban đêm: bầy chó hoang.
    ///  - Đảo Cayo Perico: báo đen.
    /// </summary>
    public class Main : Script
    {
        private enum Biome { None, Mountain, Forest, Desert, Swamp, Island, Ghetto }

        private sealed class Animal
        {
            public Ped Ped;
            public string Kind;
            public float AggroRange;
            public bool Hostile;      // có tấn công không
            public bool Attacking;
            public Blip Blip;
            public int NextUpdate;    // LOD: thú gần cập nhật thường xuyên, thú xa thưa hơn
        }

        private static readonly Dictionary<string, Biome> Zones = new Dictionary<string, Biome>
        {
            ["MTCHIL"] = Biome.Mountain, ["MTGORDO"] = Biome.Mountain, ["MTJOSE"] = Biome.Mountain,
            ["CMSW"] = Biome.Forest, ["PALFOR"] = Biome.Forest, ["CANNY"] = Biome.Forest, ["TONGVAH"] = Biome.Forest,
            ["TONGVAV"] = Biome.Forest, ["TATAMO"] = Biome.Mountain, ["PALHIGH"] = Biome.Mountain, ["SANCHIA"] = Biome.Mountain,
            ["CHIL"] = Biome.Forest, ["NCHU"] = Biome.Forest, ["GREATC"] = Biome.Forest, ["BRADP"] = Biome.Mountain,
            ["CCREAK"] = Biome.Forest, ["MTCHIL2"] = Biome.Mountain,
            ["DESRT"] = Biome.Desert, ["SANDY"] = Biome.Desert, ["HARMO"] = Biome.Desert, ["GRAPES"] = Biome.Desert,
            ["JAIL"] = Biome.None, ["RTRAK"] = Biome.Desert, ["ZQ_UAR"] = Biome.Desert, ["SLAB"] = Biome.Desert,
            ["LAGO"] = Biome.Swamp, ["ZANCUDO"] = Biome.Swamp, ["ALAMO"] = Biome.Swamp, ["GALFISH"] = Biome.Swamp,
            ["ISHEIST"] = Biome.Island,
            ["DAVIS"] = Biome.Ghetto, ["STRAW"] = Biome.Ghetto, ["RANCHO"] = Biome.Ghetto, ["CHAMH"] = Biome.Ghetto,
            ["CYPRE"] = Biome.Ghetto, ["EBURO"] = Biome.Ghetto,
        };

        private readonly int _maxAnimals, _spawnIntervalMs, _spawnChance;
        private readonly bool _sharks, _strayDogs, _blips;

        private readonly List<Animal> _animals = new List<Animal>();
        private int _nextSpawnTry, _nextSharkTry, _nextUpdate;
        private RelationshipGroup _wildGroup;

        public Main()
        {
            _maxAnimals = Settings.GetValue("Spawn", "MaxAnimals", 4);
            _spawnIntervalMs = Settings.GetValue("Spawn", "IntervalSeconds", 45) * 1000;
            _spawnChance = Settings.GetValue("Spawn", "Chance", 50);
            _sharks = Settings.GetValue("Spawn", "Sharks", true);
            _strayDogs = Settings.GetValue("Spawn", "StrayDogs", true);
            _blips = Settings.GetValue("General", "ShowBlips", true);

            _wildGroup = World.AddRelationshipGroup("GTAMODS_WILD");
            _wildGroup.SetRelationshipBetweenGroups(Game.Player.Character.RelationshipGroup, Relationship.Hate, true);

            // Cho mod khác (HuntingFishing - còi gọi thú) nhờ sinh thú
            ModBus.RegisterAnimalSpawner(SpawnRequested);

            Tick += Perf.Wrap(this, "WildAnimals", OnTick);
            Aborted += (s, e) => { ModBus.Unregister("animal"); DespawnAll(); };
        }

        private void OnTick(object sender, EventArgs e)
        {
            Ped player = ModUtil.PlayerPed;
            if (player.IsDead || ModUtil.ShouldPause()) { if (_animals.Count > 0) DespawnAll(); return; }

            if (_animals.Count > 0 && ModUtil.Every(ref _nextUpdate, 150)) UpdateAnimals(player);

            // Spawn môi trường: chỉ khi game không quá tải và còn ngân sách entity chung
            if (!Perf.AmbientAllowed) return;
            if (ModUtil.Every(ref _nextSpawnTry, _spawnIntervalMs / (ModUtil.IsNight() ? 2 : 1))) TrySpawnLand(player);
            if (_sharks && ModUtil.Every(ref _nextSharkTry, 20_000)) TrySpawnShark(player);
        }

        // ------------------------------------------------------------------ sinh thú

        private void TrySpawnLand(Ped player)
        {
            if (AliveCount >= _maxAnimals || player.IsInVehicle() && player.CurrentVehicle.Speed > 15f) return;
            if (ModUtil.Rng.Next(100) >= _spawnChance) return;

            Biome biome = Zones.TryGetValue(ModUtil.ZoneAt(player.Position), out Biome b) ? b : Biome.None;
            bool night = ModUtil.IsNight();

            switch (biome)
            {
                case Biome.Mountain:
                case Biome.Forest:
                    Pick(player, night,
                        ("a_c_mtlion", 1, 35f, true, night ? 45 : 25),
                        ("a_c_coyote", 3, 25f, true, 20),
                        ("a_c_boar", 1, 10f, true, 25),
                        ("a_c_deer", 1, 0f, false, night ? 10 : 30));
                    break;
                case Biome.Desert:
                    Pick(player, night,
                        ("a_c_coyote", 4, 30f, true, night ? 60 : 40),
                        ("a_c_mtlion", 1, 30f, true, 20),
                        ("a_c_rabbit_01", 1, 0f, false, 40));
                    break;
                case Biome.Swamp:
                    Pick(player, night,
                        ("a_c_boar", 2, 12f, true, 50),
                        ("a_c_coyote", 2, 20f, true, 30),
                        ("a_c_cormorant", 1, 0f, false, 20));
                    break;
                case Biome.Island:
                    Pick(player, night, ("a_c_panther", 1, 35f, true, 100));
                    break;
                case Biome.Ghetto:
                    if (_strayDogs && night)
                        Pick(player, night, ("a_c_rottweiler", 3, 15f, true, 60), ("a_c_shepherd", 2, 15f, true, 40));
                    break;
            }
        }

        private void Pick(Ped player, bool night, params (string model, int pack, float aggro, bool hostile, int weight)[] options)
        {
            int total = options.Sum(o => o.weight);
            int roll = ModUtil.Rng.Next(total);
            foreach (var o in options)
            {
                if ((roll -= o.weight) >= 0) continue;
                Vector3 pos = ModUtil.RandomGroundPoint(player.Position, 70f, 110f);
                if (pos == Vector3.Zero) return;
                if (GameplayCamera.Position.DistanceTo(pos) < 50f) return;

                int count = o.pack > 1 ? ModUtil.Rng.Next(2, o.pack + 1) : 1;
                if (!Perf.TryReserveSpawn(count)) return;                 // hết ngân sách entity chung
                for (int i = 0; i < count && AliveCount < _maxAnimals + 2; i++)
                    Spawn(o.model, pos + new Vector3(i * 1.5f, i, 0), o.aggro, o.hostile);

                if (o.hostile && o.model == "a_c_mtlion")
                    Notification.Show("~o~Ban nghe tieng gam gu gan day...");
                return;
            }
        }

        private static readonly Dictionary<string, (float aggro, bool hostile)> Behaviour = new Dictionary<string, (float, bool)>
        {
            ["a_c_mtlion"] = (35f, true), ["a_c_panther"] = (35f, true), ["a_c_coyote"] = (25f, true),
            ["a_c_boar"] = (10f, true), ["a_c_rottweiler"] = (15f, true), ["a_c_shepherd"] = (15f, true),
            ["a_c_sharktiger"] = (60f, true), ["a_c_sharkhammer"] = (60f, true),
        };

        private Ped SpawnRequested(string model, Vector3 pos)
        {
            var b = Behaviour.TryGetValue(model, out var v) ? v : (0f, false);
            return Spawn(model, pos, b.Item1, b.Item2);
        }

        private Ped Spawn(string model, Vector3 pos, float aggro, bool hostile)
        {
            Ped ped = ModUtil.SpawnPed(model, pos, (float)ModUtil.Rng.NextDouble() * 360f);
            if (ped == null) return null;
            ped.IsPersistent = true;
            if (hostile)
            {
                ped.RelationshipGroup = _wildGroup;
                ped.Task.WanderAround(pos, 20f);
            }
            else ped.Task.WanderAround();
            _animals.Add(new Animal { Ped = ped, Kind = model, AggroRange = aggro, Hostile = hostile });
            Perf.SetSpawned("WildAnimals", _animals.Count);
            return ped;
        }

        private void TrySpawnShark(Ped player)
        {
            if (!player.IsSwimming && !player.IsSwimmingUnderWater) return;
            if (_animals.Any(a => a.Kind.StartsWith("a_c_shark"))) return;

            Vector3 p = player.Position;
            float ground = World.GetGroundHeight(new Vector3(p.X, p.Y, p.Z + 2f));
            bool deep = ground == 0f || p.Z - ground > 12f;
            if (!deep || ModUtil.Rng.Next(100) >= 35) return;

            double angle = ModUtil.Rng.NextDouble() * Math.PI * 2;
            var pos = new Vector3(p.X + (float)Math.Cos(angle) * 40f, p.Y + (float)Math.Sin(angle) * 40f, p.Z - 3f);
            string model = ModUtil.Rng.Next(2) == 0 ? "a_c_sharktiger" : "a_c_sharkhammer";
            if (!Perf.TryReserveSpawn(1)) return;
            Spawn(model, pos, 60f, true);
            Notification.Show("~r~Co vay ca map gan ban!");
        }

        // ------------------------------------------------------------------ cập nhật

        private void UpdateAnimals(Ped player)
        {
            int now = Game.GameTime;
            Vector3 playerPos = player.Position;
            for (int i = _animals.Count - 1; i >= 0; i--)
            {
                Animal a = _animals[i];
                if (now < a.NextUpdate) continue;
                if (a.Ped == null || !a.Ped.Exists()) { Remove(i, false); continue; }

                float dist = a.Ped.Position.DistanceTo(playerPos);
                // Simulation LOD: 0-25m mỗi 150ms, 25-75m mỗi 750ms, xa hơn mỗi 2.5s
                a.NextUpdate = now + Perf.Interval(dist < 25f ? 150 : dist < 75f ? 750 : 2500);
                // Xác thú giữ lại lâu hơn để kịp tới lột da (HuntingFishing), kể cả khi bắn tỉa từ xa
                if ((!a.Ped.IsDead && dist > 180f) || (a.Ped.IsDead && dist > 300f)) { Remove(i, true); continue; }
                if (a.Ped.IsDead) { if (a.Blip != null && a.Blip.Exists()) a.Blip.Delete(); continue; }

                if (!a.Hostile)
                {
                    if (dist < 20f && !a.Ped.IsFleeing) a.Ped.Task.FleeFrom(player);
                    continue;
                }

                if (!a.Attacking && dist < a.AggroRange && !player.IsDead)
                {
                    a.Attacking = true;
                    a.Ped.Task.ClearAll();
                    a.Ped.Task.FightAgainst(player);
                    if (_blips)
                    {
                        a.Blip = a.Ped.AddBlip();
                        a.Blip.Color = BlipColor.Red;
                        a.Blip.Scale = 0.7f;
                    }
                }
                else if (a.Attacking && dist > a.AggroRange * 3f)
                {
                    a.Attacking = false;
                    a.Ped.Task.ClearAll();
                    a.Ped.Task.WanderAround();
                    if (a.Blip != null && a.Blip.Exists()) a.Blip.Delete();
                }
            }
        }

        private int AliveCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _animals.Count; i++)
                {
                    Ped p = _animals[i].Ped;
                    if (p != null && p.Exists() && !p.IsDead) n++;
                }
                return n;
            }
        }

        private void Remove(int i, bool delete)
        {
            Animal a = _animals[i];
            if (a.Blip != null && a.Blip.Exists()) a.Blip.Delete();
            if (a.Ped != null && a.Ped.Exists())
            {
                if (delete && !a.Ped.IsOnScreen) a.Ped.Delete();
                else a.Ped.MarkAsNoLongerNeeded();
            }
            _animals.RemoveAt(i);
            Perf.SetSpawned("WildAnimals", _animals.Count);
        }

        private void DespawnAll()
        {
            for (int i = _animals.Count - 1; i >= 0; i--) Remove(i, true);
        }
    }
}
