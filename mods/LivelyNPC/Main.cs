using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GtaMods.Shared;

namespace LivelyNPC
{
    /// <summary>
    /// NPC sống động hơn:
    ///  - Có chuyện (tai nạn, xác người, cháy nổ) -> người đi đường xúm lại, rút điện thoại quay phim.
    ///  - Xác người nằm lâu -> có người gọi xe cứu thương.
    ///  - Tông xe người khác -> tài xế xuống xe chửi, có người lao vào đánh.
    ///  - Va vào người đi bộ -> họ chửi lại, đôi khi đánh.
    ///  - Bạn đánh người -> người tốt bụng xung quanh có thể can thiệp.
    ///  - Bấm phím nói chuyện (mặc định Y) với người gần bạn.
    /// </summary>
    public class Main : Script
    {
        private const string FilmScenario = "WORLD_HUMAN_MOBILE_FILM_SHOCKING";

        private sealed class Spectator
        {
            public Ped Ped;
            public int ReleaseAt;
        }

        private sealed class Scene
        {
            public Vector3 Position;
            public int ExpireAt;
            public Ped Body;
            public bool AmbulanceCalled;
            public int AmbulanceAt;
        }

        private readonly int _maxSpectators, _crowdChance, _roadRageChance, _heroChance, _ambulanceDelayMs;
        private readonly Keys _talkKey;

        private readonly List<Spectator> _spectators = new List<Spectator>();
        private readonly List<Scene> _scenes = new List<Scene>();
        private readonly HashSet<int> _seenBodies = new HashSet<int>();
        private readonly HashSet<int> _angryDrivers = new HashSet<int>();
        private readonly Dictionary<int, int> _bumpCooldown = new Dictionary<int, int>();
        private float _lastPlayerVehSpeed;
        private int _nextScan, _nextHeroCheck, _nextExplosionCheck, _nextUpdate;

        public Main()
        {
            _maxSpectators = Settings.GetValue("Crowd", "MaxSpectators", 8);
            _crowdChance = Settings.GetValue("Crowd", "JoinChance", 60);
            _ambulanceDelayMs = Settings.GetValue("Crowd", "AmbulanceDelaySeconds", 25) * 1000;
            _roadRageChance = Settings.GetValue("Reactions", "RoadRageChance", 35);
            _heroChance = Settings.GetValue("Reactions", "HeroChance", 20);
            _talkKey = Settings.GetValue("Reactions", "TalkKey", Keys.Y);

            Tick += Perf.Wrap(this, "LivelyNPC", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) => ReleaseAll();
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (ModUtil.ShouldPause()) { if (_spectators.Count > 0) ReleaseAll(); return; }

            Ped player = ModUtil.PlayerPed;
            int now = Game.GameTime;

            DetectCrash(player);
            if (ModUtil.Every(ref _nextExplosionCheck, 150)) DetectExplosion(player);
            if (ModUtil.Every(ref _nextScan, 400)) ScanPeds(player, now);

            if (ModUtil.Every(ref _nextUpdate, 250))
            {
                UpdateScenes(now);
                UpdateSpectators(now);
            }
        }

        // ------------------------------------------------------------------ phát hiện sự kiện

        private void DetectCrash(Ped player)
        {
            Vehicle v = player.CurrentVehicle;
            if (v == null || !v.Exists()) { _lastPlayerVehSpeed = 0; return; }

            float speed = v.Speed;
            bool hardStop = _lastPlayerVehSpeed - speed > 9f; // giảm hơn ~32 km/h trong 1 frame
            _lastPlayerVehSpeed = speed;
            if (!hardStop || !Function.Call<bool>(Hash.HAS_ENTITY_COLLIDED_WITH_ANYTHING, v)) return;

            AddScene(v.Position, null, 40_000);
            if (v.Speed < 3f && _lastPlayerVehSpeed >= 0) ModBus.SocialEvent("accident", "Tai nan xe kinh hoang", 1, v.Position, false);

            // Tông vào xe có người lái -> road rage
            Vehicle other = World.GetNearbyVehicles(v.Position, 7f).FirstOrDefault(x => x != v && x.Driver != null && x.Driver.Exists() && !x.Driver.IsPlayer);
            if (other != null) RoadRage(other.Driver, player);
        }

        private void DetectExplosion(Ped player)
        {
            Vector3 p = player.Position;
            if (!Function.Call<bool>(Hash.IS_EXPLOSION_IN_SPHERE, -1, p.X, p.Y, p.Z, 60f)) return;
            for (int i = 0; i < _scenes.Count; i++) if (_scenes[i].Position.DistanceTo(p) < 40f) return;
            AddScene(p, null, 45_000);
        }

        private void ScanPeds(Ped player, int now)
        {
            foreach (Ped ped in SharedScan.Peds(Perf.Radius(70f)))
            {
                if (ped == null || !ped.Exists() || ped.IsPlayer || !ped.IsHuman) continue;

                // Xác người mới
                if (ped.IsDead)
                {
                    if (_seenBodies.Add(ped.Handle)) AddScene(ped.Position, ped, 60_000);
                    continue;
                }

                // Bị người chơi va phải khi đi bộ
                if (!player.IsInVehicle() && ped.IsRagdoll && ped.Position.DistanceTo(player.Position) < 2.5f &&
                    (!_bumpCooldown.TryGetValue(ped.Handle, out int until) || now > until))
                {
                    _bumpCooldown[ped.Handle] = now + 15_000;
                    Bumped(ped, player);
                }
            }
            if (_seenBodies.Count > 300) _seenBodies.Clear();
            if (_bumpCooldown.Count > 200) _bumpCooldown.Clear();

            // Người tốt bụng can thiệp khi bạn đánh người
            if (now >= _nextHeroCheck && player.IsInMeleeCombat)
            {
                _nextHeroCheck = now + 10_000;
                if (ModUtil.Rng.Next(100) < _heroChance) CallHero(player);
            }
        }

        // ------------------------------------------------------------------ đám đông

        private void AddScene(Vector3 pos, Ped body, int durationMs)
        {
            // Giới hạn số sự kiện đang hoạt động (mặc định 2) để không quá tải
            if (_scenes.Count >= Perf.MaxAmbientEvents) return;
            var scene = new Scene { Position = pos, Body = body, ExpireAt = Game.GameTime + durationMs };
            if (body != null) scene.AmbulanceAt = Game.GameTime + _ambulanceDelayMs;
            _scenes.Add(scene);
            GatherCrowd(scene);
        }

        private void GatherCrowd(Scene scene)
        {
            Ped player = ModUtil.PlayerPed;
            bool dangerous = player.IsShooting || Game.Player.WantedLevel >= 3;
            if (dangerous || !Perf.CosmeticAllowed) return; // đám đông là "trang trí": bỏ khi game chịu tải
            int maxSpectators = Math.Min(_maxSpectators, Perf.MaxAdvancedNpcs); // đang đấu súng thì người ta bỏ chạy chứ không xúm lại

            foreach (Ped ped in SharedScan.Peds(Perf.Radius(45f)))
            {
                if (_spectators.Count >= maxSpectators) break;
                if (!ModUtil.IsAlive(ped) || ped.IsPlayer || !ped.IsHuman || ped.IsInVehicle() || ModUtil.IsCop(ped)) continue;
                if (ped.IsInGroup || IsSpectator(ped)) continue;
                if (ModUtil.Rng.Next(100) >= _crowdChance) continue;

                ped.IsPersistent = true;
                Vector3 offset = (ped.Position - scene.Position).Normalized * (6f + (float)ModUtil.Rng.NextDouble() * 5f);
                Vector3 standAt = scene.Position + offset;

                // Đi tới gần hiện trường rồi giơ điện thoại quay
                var seq = new TaskSequence();
                seq.AddTask.GoTo(standAt);
                seq.AddTask.TurnTo(scene.Position, 1000);
                seq.AddTask.StartScenario(FilmScenario, (scene.Position - standAt).ToHeading());
                seq.Close();
                ped.Task.PerformSequence(seq);
                seq.Dispose();

                _spectators.Add(new Spectator { Ped = ped, ReleaseAt = Game.GameTime + 25_000 + ModUtil.Rng.Next(15_000) });
            }
        }

        private bool IsSpectator(Ped ped)
        {
            for (int i = 0; i < _spectators.Count; i++) if (_spectators[i].Ped == ped) return true;
            return false;
        }

        private void UpdateScenes(int now)
        {
            for (int i = _scenes.Count - 1; i >= 0; i--)
            {
                Scene s = _scenes[i];
                if (s.Body != null && !s.AmbulanceCalled && now >= s.AmbulanceAt && s.Body.Exists())
                {
                    s.AmbulanceCalled = true;
                    var incident = new OutputArgument();
                    Function.Call(Hash.CREATE_INCIDENT_WITH_ENTITY, 5, s.Body, 2, 3f, incident); // 5 = cứu thương
                    GTA.UI.Notification.Show("~b~Co nguoi da goi xe cuu thuong");
                }
                if (now > s.ExpireAt) _scenes.RemoveAt(i);
            }
        }

        private void UpdateSpectators(int now)
        {
            Ped player = ModUtil.PlayerPed;
            for (int i = _spectators.Count - 1; i >= 0; i--)
            {
                Spectator s = _spectators[i];
                bool gone = s.Ped == null || !s.Ped.Exists() || s.Ped.IsDead;
                bool scared = !gone && (player.IsShooting && s.Ped.Position.DistanceTo(player.Position) < 50f);

                if (gone || scared || now > s.ReleaseAt)
                {
                    if (!gone)
                    {
                        s.Ped.Task.ClearAll();
                        if (scared) s.Ped.Task.ReactAndFlee(player);
                        else s.Ped.Task.WanderAround();
                        s.Ped.MarkAsNoLongerNeeded();
                    }
                    _spectators.RemoveAt(i);
                }
            }
        }

        // ------------------------------------------------------------------ phản ứng cá nhân

        private void RoadRage(Ped driver, Ped player)
        {
            if (!ModUtil.IsAlive(driver) || ModUtil.IsCop(driver) || !_angryDrivers.Add(driver.Handle)) return;
            if (ModUtil.Rng.Next(100) >= _roadRageChance) return;

            driver.IsPersistent = true;
            driver.BlockPermanentEvents = true;
            bool fight = ModUtil.Rng.Next(100) < 40;

            var seq = new TaskSequence();
            seq.AddTask.LeaveVehicle();
            seq.AddTask.GoTo(player);
            seq.Close();
            driver.Task.PerformSequence(seq);
            seq.Dispose();

            // Chửi khi tới gần, rồi đánh hoặc bỏ đi (xử lý trễ trong một script nhỏ)
            int start = Game.GameTime;
            EventHandler handler = null;
            handler = (s, e) =>
            {
              // Handler riêng (ngoài Perf.Wrap): lỗi ở đây sẽ làm ScriptHookVDotNet dừng cả mod -> tự bắt lỗi
              try
              {
                if (!ModUtil.IsAlive(driver) || Game.GameTime - start > 20_000)
                {
                    Tick -= handler;
                    if (driver != null && driver.Exists()) { driver.BlockPermanentEvents = false; driver.MarkAsNoLongerNeeded(); }
                    return;
                }
                if (driver.Position.DistanceTo(ModUtil.PlayerPed.Position) < 3f)
                {
                    Tick -= handler;
                    ModUtil.Speak(driver, "GENERIC_CURSE_HIGH");
                    driver.BlockPermanentEvents = false;
                    if (fight) driver.Task.FightAgainst(ModUtil.PlayerPed);
                    else
                    {
                        driver.Task.ClearAll();
                        Vehicle car = driver.LastVehicle;
                        if (car != null && car.Exists() && !car.IsDead) driver.Task.EnterVehicle(car, VehicleSeat.Driver);
                        else driver.Task.WanderAround();
                    }
                    driver.MarkAsNoLongerNeeded();
                }
              }
              catch
              {
                  Tick -= handler;
              }
            };
            Tick += handler;
        }

        private void Bumped(Ped ped, Ped player)
        {
            if (ModUtil.IsCop(ped)) { ModUtil.Speak(ped, "GENERIC_INSULT_MED"); return; }
            ModUtil.Speak(ped, ModUtil.Rng.Next(2) == 0 ? "GENERIC_CURSE_MED" : "GENERIC_INSULT_HIGH");
            if (ModUtil.Rng.Next(100) < 15) ped.Task.FightAgainst(player);
        }

        private void CallHero(Ped player)
        {
            Ped hero = World.GetNearbyPeds(player, 25f)
                .Where(p => ModUtil.IsAlive(p) && !p.IsPlayer && p.IsHuman && !p.IsInVehicle() && !ModUtil.IsCop(p) &&
                            p.Gender == Gender.Male && !p.IsInMeleeCombat && !p.IsInGroup)
                .OrderBy(p => p.Position.DistanceTo(player.Position))
                .FirstOrDefault();
            if (hero == null) return;
            ModUtil.Speak(hero, "GENERIC_INSULT_HIGH");
            hero.Task.FightAgainst(player);
            GTA.UI.Notification.Show("~o~Mot nguoi qua duong lao vao can thiep!");
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _talkKey) return;
            Ped player = ModUtil.PlayerPed;
            if (player.IsInVehicle()) return;

            Ped target = World.GetNearbyPeds(player, 4f)
                .Where(p => ModUtil.IsAlive(p) && !p.IsPlayer && p.IsHuman)
                .OrderBy(p => p.Position.DistanceTo(player.Position))
                .FirstOrDefault();
            if (target == null) return;

            bool armed = player.Weapons.Current.Hash != WeaponHash.Unarmed;
            ModUtil.Speak(player, armed ? "GENERIC_INSULT_HIGH" : "GENERIC_HI");
            target.Task.TurnTo(player, 1500);

            Wait(700);
            if (!ModUtil.IsAlive(target)) return;
            if (armed && Game.Player.IsAiming)
            {
                ModUtil.Speak(target, "GENERIC_FRIGHTENED_HIGH");
                target.Task.HandsUp(4000);
            }
            else if (Game.Player.WantedLevel > 0) ModUtil.Speak(target, "GENERIC_FRIGHTENED_MED");
            else ModUtil.Speak(target, ModUtil.Rng.Next(3) == 0 ? "GENERIC_HOWS_IT_GOING" : "GENERIC_HI");
        }

        private void ReleaseAll()
        {
            foreach (Spectator s in _spectators)
            {
                if (s.Ped == null || !s.Ped.Exists()) continue;
                s.Ped.Task.ClearAll();
                s.Ped.MarkAsNoLongerNeeded();
            }
            _spectators.Clear();
            _scenes.Clear();
        }
    }
}
