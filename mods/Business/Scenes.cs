using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace Business
{
    /// <summary>
    /// Kinh tế "nhìn thấy được": khi bạn ở gần cơ sở của mình, các con số hiện ra thành cảnh thật.
    ///  - Khách ra vào theo lượng khách tính được (ưu tiên mượn người đi đường có sẵn, xếp hàng khi đông).
    ///  - Một "cảnh" lớn mỗi lúc (xe hàng tới giao, sự kiện tuần, đối thủ, đình công, thanh tra...).
    ///  - Cutscene dựng bằng script (shared/Cutscene.cs) cho các khoảnh khắc quan trọng.
    /// Ngoài tầm (~150m) mọi thứ chỉ là số liệu + tin nhắn điện thoại. Mọi NPC tạo mới nằm trong ngân sách chung (Perf).
    /// </summary>
    public partial class Main
    {
        private bool _scenesOn, _cutscenesOn, _customersOn;
        private Action _queuedCutscene;
        private LiveScene _scene;
        private int _nextSceneCheck, _nextCustomerTick;
        private readonly HashSet<string> _seen = new HashSet<string>();
        private bool _seenLoaded;

        private void InitScenes()
        {
            _scenesOn = Settings.GetValue("Scenes", "Enabled", true);
            _cutscenesOn = Settings.GetValue("Scenes", "Cutscenes", true);
            _customersOn = Settings.GetValue("Scenes", "Customers", true);
            _instance = this;
        }

        // ------------------------------------------------------------------ cutscene

        internal void QueueCutscene(Action a) => _queuedCutscene = a;

        private bool RunQueuedCutscene()
        {
            if (_queuedCutscene == null) return false;
            Action a = _queuedCutscene;
            _queuedCutscene = null;
            a();
            return true;
        }

        /// <summary>Lần đầu xem loại cảnh này (bản đầy đủ); những lần sau rút gọn.</summary>
        internal bool FirstTime(string id)
        {
            if (!_seenLoaded)
            {
                _seenLoaded = true;
                foreach (string x in SaveManager.Get(ModName, "seen", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) _seen.Add(x);
            }
            return !_seen.Contains(id);
        }

        internal void MarkSeen(string id)
        {
            if (!FirstTime(id)) return;
            _seen.Add(id);
            SaveManager.Set(ModName, "seen", string.Join(",", _seen));
        }

        /// <summary>Chiếu cutscene nếu được bật và đang an toàn; luôn đánh dấu đã xem.</summary>
        internal bool PlayCutscene(string id, List<Shot> shots)
        {
            bool played = _cutscenesOn && Cutscene.Play(shots);
            MarkSeen(id);
            return played;
        }

        private void PlayBuyCutscene(SiteDef d)
        {
            Ped player = ModUtil.PlayerPed;
            Vector3 c = Pos(d);
            bool full = FirstTime("buy");
            Ped seller = null;
            if (_cutscenesOn && full && Cutscene.CanPlay() && Perf.TryReserveSpawn(1))
            {
                seller = ModUtil.SpawnPed("a_m_m_business_01", player.Position + player.ForwardVector * 1.3f, player.Heading + 180f);
                ModUtil.RequestAnimDict("mp_common");
            }

            var shots = new List<Shot>
            {
                new Shot { From = Cutscene.Orbit(c, 20f, 14f, 6f), To = Cutscene.Orbit(c, 75f, 12f, 4f), LookAt = c, Duration = full ? 4500 : 2500,
                           Subtitle = $"{d.Name} - tu hom nay la cua ban." },
            };
            if (seller != null)
            {
                Ped s = seller;
                shots.Add(new Shot
                {
                    From = player.Position + player.RightVector * 1.7f - player.ForwardVector * 0.8f + new Vector3(0, 0, 0.7f),
                    LookAt = (player.Position + s.Position) * 0.5f + new Vector3(0, 0, 0.5f),
                    Duration = 4000,
                    Subtitle = "Chu cu: \"Chia khoa day. Chuc ong chu lam an phat dat!\"",
                    OnStart = () =>
                    {
                        s.Task.ClearAllImmediately();
                        s.Heading = (player.Position - s.Position).ToHeading();
                        player.Heading = (s.Position - player.Position).ToHeading();
                        player.Task.PlayAnimation("mp_common", "givetake1_a", 8f, 2500, AnimationFlags.None);
                        s.Task.PlayAnimation("mp_common", "givetake1_b", 8f, 2500, AnimationFlags.None);
                        ModUtil.Speak(s, "GENERIC_THANKS");
                    },
                });
            }
            if (full)
                shots.Add(new Shot { From = Cutscene.Orbit(c, 200f, 26f, 16f), To = Cutscene.Orbit(c, 245f, 26f, 19f), LookAt = c, Duration = 4500,
                                     Subtitle = "F9: gia, nhan vien, quang cao, nang cap, vay von. Tin thi truong gui ve dien thoai (F2)." });

            // Thành chuỗi: sở hữu 3 cơ sở cùng ngành -> cảnh lướt qua các cơ sở của bạn (một lần mỗi ngành)
            var chain = new List<SiteDef>();
            foreach (SiteDef o in SitesList) if (o.Type == d.Type && Owned.ContainsKey(o.Id)) chain.Add(o);
            string chainId = "chain_" + d.Type;
            if (chain.Count >= 3 && FirstTime(chainId))
            {
                for (int i = 0; i < chain.Count && i < 4; i++)
                {
                    Vector3 p = Pos(chain[i]);
                    shots.Add(new Shot { From = Cutscene.Orbit(p, 40f + i * 30f, 35f, 28f), To = Cutscene.Orbit(p, 70f + i * 30f, 30f, 24f), LookAt = p, Duration = 2500,
                                         Subtitle = i == 0 ? $"Chuoi {Sites.TypeName(d.Type)} cua ban: {chain.Count} co so - hang si giam 10%." : chain[i].Name });
                }
                MarkSeen(chainId);
            }
            PlayCutscene("buy", shots);
            if (seller != null && seller.Exists()) { seller.Task.WanderAround(); seller.MarkAsNoLongerNeeded(); }
            Notification.Show($"~g~Ban da mua {d.Name}!~s~ Nhan F9 de quan ly.");
        }

        // ------------------------------------------------------------------ cảnh lớn (một cảnh mỗi lúc)

        internal abstract class LiveScene
        {
            public Main M;
            public SiteDef Site;
            public BizState State;
            public bool Done;
            public readonly List<Entity> Entities = new List<Entity>();

            public abstract bool Start(Ped player);
            public abstract void Update(Ped player);
            /// <summary>Tương tác (E) khi đứng gần; trả về true nếu đã hiện gợi ý / xử lý.</summary>
            public virtual bool Interact(Ped player) => false;
            public virtual void End() { foreach (Entity e in Entities) ReleaseEntity(e); Entities.Clear(); }

            protected Ped AddPed(string model, Vector3 pos, float heading)
            {
                Ped p = ModUtil.SpawnPed(model, pos, heading);
                if (p != null) { p.IsPersistent = true; Entities.Add(p); }
                return p;
            }

            protected Vehicle AddVehicle(string model, Vector3 pos, float heading)
            {
                Vehicle v = ModUtil.SpawnVehicle(model, pos, heading);
                if (v != null) { v.IsPersistent = true; Entities.Add(v); }
                return v;
            }

            protected Prop AddProp(string model, Vector3 pos, float heading)
            {
                Prop p = ModUtil.SpawnProp(model, pos);
                if (p == null) return null;
                p.Heading = heading;
                Function.Call(Hash.PLACE_OBJECT_ON_GROUND_PROPERLY, p);
                p.IsPositionFrozen = true;
                Entities.Add(p);
                return p;
            }

            public int PedCount()
            {
                int n = 0;
                foreach (Entity e in Entities) if (e is Ped && e.Exists()) n++;
                return n;
            }
        }

        internal static void ReleaseEntity(Entity e)
        {
            if (e == null || !e.Exists()) return;
            if (e is Prop) { e.Delete(); return; }
            if (e is Vehicle v && v == ModUtil.PlayerPed.CurrentVehicle) { v.MarkAsNoLongerNeeded(); return; }
            if (!e.IsOnScreen) e.Delete(); else e.MarkAsNoLongerNeeded();
        }

        private int SceneSpawnedCount() => (_scene?.PedCount() ?? 0) + SpawnedCustomers() + DressingPeds();

        private void UpdateScenes(Ped player)
        {
            if (!_scenesOn || Cutscene.IsPlaying) return;
            if (ModUtil.Every(ref _nextCustomerTick, 250)) UpdateCustomers(player);
            UpdateDressing(player);

            if (_scene != null)
            {
                if (_scene.Done || Pos(_scene.Site).DistanceTo(player.Position) > 220f || StateOf(_scene.Site) == null)
                {
                    _scene.End();
                    _scene = null;
                    ReportSpawned();
                }
                else _scene.Update(player);
                return;
            }

            if (!ModUtil.Every(ref _nextSceneCheck, 1500) || Owned.Count == 0) return;
            SiteDef best = null;
            float bestDist = 150f;
            foreach (SiteDef d in SitesList)
            {
                if (!Owned.ContainsKey(d.Id)) continue;
                float dist = Pos(d).DistanceTo(player.Position);
                if (dist < bestDist) { bestDist = dist; best = d; }
            }
            if (best == null) return;
            LiveScene sc = PickScene(best, StateOf(best), player);
            if (sc == null) return;
            sc.M = this; sc.Site = best; sc.State = StateOf(best);
            if (sc.Start(player)) { _scene = sc; ReportSpawned(); }
            else sc.End();
        }

        private void CleanupScenes()
        {
            if (_scene != null) { _scene.End(); _scene = null; }
            CleanupCustomers();
            CleanupDressing();
            ReportSpawned();
        }

        private bool SceneInteraction(Ped player) => (_scene != null && !_scene.Done && _scene.Interact(player)) || DressingInteraction(player);

        private static bool IsRetail(SiteDef d) => d.Type == BizType.Store || d.Type == BizType.Restaurant || d.Type == BizType.Bar;

        private static bool IsOpen(BizState s) => s.Staff > 0 && s.ClosedDays == 0 && s.StrikeDays == 0;

        /// <summary>Chọn cảnh cho cơ sở gần nhất theo mức ưu tiên.</summary>
        private LiveScene PickScene(SiteDef d, BizState s, Ped player)
        {
            int hour = World.CurrentTimeOfDay.Hours;
            WeekEvent ev = CityEconomy.EventOf(Today);
            if ((IsRetail(d) || Supply.HasGoods(d.Type)) && (s.DeliveryDue || s.Pending > 0) && hour >= 7 && hour <= 20 && ev != WeekEvent.SupplyCrisis && Perf.AmbientAllowed)
                return new DeliveryScene();
            return PickEventScene(d, s, player, hour, ev);
        }

        // ------------------------------------------------------------------ vị trí tiện ích

        /// <summary>Hướng từ cửa ra phía đường (để xếp hàng, đỗ xe).</summary>
        internal static Vector3 OutDir(Vector3 door)
        {
            if (ModUtil.TryGetRoadNode(door, out Vector3 node, out _))
            {
                Vector3 d = node - door;
                d.Z = 0;
                if (d.Length() > 1f) return Vector3.Normalize(d);
            }
            return Vector3.RelativeFront;
        }

        /// <summary>Điểm vỉa hè gần một vị trí (cho NPC đứng).</summary>
        internal static Vector3 Sidewalk(Vector3 near)
        {
            var o = new OutputArgument();
            if (Function.Call<bool>(Hash.GET_SAFE_COORD_FOR_PED, near.X, near.Y, near.Z, true, o, 16)) return o.GetResult<Vector3>();
            return near;
        }

        internal static void AttachToHand(Entity prop, Ped ped, Vector3 offset, Vector3 rot, int bone = 57005)
        {
            Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, prop, ped, Function.Call<int>(Hash.GET_PED_BONE_INDEX, ped, bone),
                offset.X, offset.Y, offset.Z, rot.X, rot.Y, rot.Z, true, true, false, true, 1, true);
        }

        // ------------------------------------------------------------------ xe hàng tới giao

        /// <summary>Xe tải chạy tới, công nhân bê thùng hàng vào 2 chuyến rồi đi. Xong thì hàng vào kho ngay.</summary>
        private sealed class DeliveryScene : LiveScene
        {
            private Vehicle _truck;
            private Ped _driver, _worker;
            private Prop _box;
            private Vector3 _door, _stop;
            private int _stage, _until, _trips, _startTime;

            public override bool Start(Ped player)
            {
                _door = Pos(Site);
                Vector3 outDir = OutDir(_door);
                if (!ModUtil.TryGetRoadNode(_door + outDir * 12f, out _stop, out float stopHeading) || _stop.DistanceTo(_door) > 45f) return false;
                // Xe xuất phát ở xa rồi chạy tới (không hiện ra trước mặt)
                Vector3 far = ModUtil.RandomGroundPoint(_stop, 90f, 140f);
                if (far == Vector3.Zero || !ModUtil.TryGetRoadNode(far, out Vector3 start, out float heading)) return false;
                if (!Perf.TryReserveSpawn(2)) return false;

                _truck = AddVehicle(Site.Type == BizType.Restaurant || Site.Type == BizType.Bar ? "pony" : "mule", start, heading);
                if (_truck == null) return false;
                _driver = AddPed("s_m_m_trucker_01", start + new Vector3(0, 0, 3f), heading);
                _worker = AddPed("s_m_y_dockwork_01", start + new Vector3(0, 0, 3f), heading);
                if (_driver == null || _worker == null) return false;
                _driver.SetIntoVehicle(_truck, VehicleSeat.Driver);
                _worker.SetIntoVehicle(_truck, VehicleSeat.Passenger);
                _driver.BlockPermanentEvents = _worker.BlockPermanentEvents = true;
                _driver.Task.DriveTo(_truck, _stop, 6f, 12f, DrivingStyle.Normal);
                _startTime = Game.GameTime;
                return true;
            }

            public override void Update(Ped player)
            {
                if (!ModUtil.IsAlive(_driver) || !ModUtil.IsAlive(_worker) || _truck == null || !_truck.Exists() || _truck.IsDead) { Done = true; return; }
                int now = Game.GameTime;
                switch (_stage)
                {
                    case 0: // đang chạy tới
                        if (_truck.Position.DistanceTo(_stop) < 10f && _truck.Speed < 1f || now - _startTime > 70000)
                        {
                            if (_truck.Position.DistanceTo(_stop) > 30f && !_truck.IsOnScreen) { _truck.Position = _stop; }
                            _truck.IsEngineRunning = true;
                            _worker.Task.LeaveVehicle(_truck, false);
                            _stage = 1; _until = now + 2500;
                        }
                        break;
                    case 1: // xuống xe, bê thùng
                        if (now < _until) break;
                        if (_box == null || !_box.Exists())
                        {
                            _box = ModUtil.SpawnProp("hei_prop_heist_box", _worker.Position);
                            if (_box != null) { Entities.Add(_box); AttachToHand(_box, _worker, new Vector3(0.025f, 0.08f, 0.255f), new Vector3(-145f, 290f, 0f), 60309); }
                        }
                        if (ModUtil.RequestAnimDict("anim@heists@box_carry@", 300))
                            _worker.Task.PlayAnimation("anim@heists@box_carry@", "idle", 8f, -1, AnimationFlags.Loop | AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
                        _worker.Task.GoTo(_door);
                        _stage = 2; _until = now + 25000;
                        break;
                    case 2: // tới cửa
                        if (_worker.Position.DistanceTo(_door) < 2.5f || now > _until)
                        {
                            if (_box != null && _box.Exists()) _box.Delete();
                            _box = null;
                            _worker.Task.ClearAll();
                            _stage = 3; _until = now + 2000;
                        }
                        break;
                    case 3: // quay lại xe
                        if (now < _until) break;
                        _trips++;
                        _worker.Task.GoTo(_truck.Position - _truck.ForwardVector * 4f);
                        _stage = 4; _until = now + 25000;
                        break;
                    case 4:
                        if (_worker.Position.DistanceTo(_truck.Position - _truck.ForwardVector * 4f) < 2.5f || now > _until)
                        {
                            if (_trips < 2) { _stage = 1; _until = now + 1000; }
                            else { _worker.Task.EnterVehicle(_truck, VehicleSeat.Passenger); _stage = 5; _until = now + 15000; }
                        }
                        break;
                    case 5: // lên xe, chạy đi
                        if (_worker.IsInVehicle(_truck) || now > _until)
                        {
                            Finish();
                            _driver.Task.CruiseWithVehicle(_truck, 12f, DrivingStyle.Normal);
                            _stage = 6; _until = now + 12000;
                        }
                        break;
                    case 6:
                        if (now > _until) Done = true;
                        break;
                }
            }

            private void Finish()
            {
                BizState s = State;
                if (s.Pending > 0)
                {
                    int cap = Rules.Capacity(Site, s);
                    int got = Math.Min(s.Pending, Math.Max(0, cap - s.Stock));
                    s.Stock += got;
                    s.Pending = 0;
                    if (got > 0) Notification.Show($"~g~Hang da ve {Site.Name}:~s~ +{got} mon vao kho.");
                }
                s.DeliveryDue = false;
                M.SaveAll();
            }

            public override void End()
            {
                if (_stage < 5 && _stage > 0) Finish(); // người chơi bỏ đi giữa chừng: hàng vẫn tới
                base.End();
            }
        }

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

        // ------------------------------------------------------------------ dịch vụ dùng chung

        internal void RequestRepair(SiteDef d, BizState s)
        {
            if (_scene is BrokenCrowd && _scene.Site == d) { _scene.End(); _scene = null; }
            if (_scenesOn && Pos(d).DistanceTo(ModUtil.PlayerPed.Position) < 150f && _scene == null && Perf.AmbientAllowed)
            {
                var sc = new RepairScene { M = this, Site = d, State = s };
                if (sc.Start(ModUtil.PlayerPed)) { _scene = sc; ReportSpawned(); Notification.Show("Tho dang toi sua thiet bi."); return; }
                sc.End();
            }
            s.Condition = 100; s.Broken = false;
            SaveAll();
            Notification.Show($"~g~Da sua xong thiet bi o {d.Name}.");
        }

        internal void ResolveStrike(BizState s, bool raise)
        {
            if (raise) s.Wage = 2;
            s.StrikeDays = 0;
            s.Morale = Math.Max(s.Morale, raise ? 70 : 45);
            SaveAll();
            Notification.Show(raise ? "~g~Nhan vien quay lai lam viec~s~ voi muc luong moi." : "Nhan vien tam quay lai lam viec.");
        }
    }
}
