using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;
using LemonUI.Menus;

namespace Business
{
    /// <summary>
    /// Cảnh sự kiện trong thành phố quanh cơ sở của bạn:
    ///  - Sự kiện tuần: lễ hội ẩm thực, mùa giải thể thao, du lịch, khủng hoảng nguồn cung; suy thoái; mưa.
    ///  - Đối thủ thật (mua lại / dọa / phá), cướp & ẩu đả xảy ra trước mắt, giám định bảo hiểm,
    ///    thanh tra thuế, người đòi nợ.
    ///  - Nhân viên: đình công, thiết bị hỏng; đồ trang trí theo nâng cấp, quản lý, người bán vé số, người phát tờ rơi.
    /// </summary>
    public partial class Main
    {
        private readonly Dictionary<string, int> _lastRoll = new Dictionary<string, int>();

        private static int GameHourStamp() => (int)((World.CurrentDate - new DateTime(2000, 1, 1)).TotalHours);

        /// <summary>Gieo xúc xắc tối đa 1 lần / giờ trong game cho mỗi cơ sở.</summary>
        private bool HourlyRoll(SiteDef d, string kind, double chance)
        {
            string key = d.Id + kind;
            int stamp = GameHourStamp();
            if (_lastRoll.TryGetValue(key, out int last) && last == stamp) return false;
            _lastRoll[key] = stamp;
            return Rng.NextDouble() < chance;
        }

        private LiveScene PickEventScene(SiteDef d, BizState s, Ped player, int hour, WeekEvent ev)
        {
            bool retail = IsRetail(d);
            if (s.AuditFine > 0) return new InspectorScene();
            if (s.Loan > 0 && s.LoanLate >= 3) return new CollectorScene();
            bool producer = Supply.IsProducer(d.Type);
            if ((retail || producer) && s.StrikeDays > 0) return StrikeScene(d);
            if (retail && s.RivalDays > 0 && _rivals) return new RivalScene();

            if (Perf.AmbientAllowed && Pos(d).DistanceTo(player.Position) < 120f)
            {
                TypeRules t = Rules.ByType[d.Type];
                double risk = (d.PoorArea ? t.PoorRiskChance : t.RiskChance) * (s.Guard ? Rules.GuardRiskFactor : 1f) * (Perks.Has(s, Perk.Camera) ? 0.6f : 1f);
                bool night = hour >= 21 || hour < 4;
                if ((d.Type == BizType.Store || d.Type == BizType.Restaurant) && IsOpen(s) && HourlyRoll(d, "rob", risk * 0.5)) return new RobberyScene();
                if (d.Type == BizType.Bar && night && IsOpen(s) && HourlyRoll(d, "brawl", risk)) return new BrawlScene();
            }
            if (s.RobberyDue > 0) return new AftermathScene();
            if ((retail || producer) && s.Broken) return BrokenScene(d);
            if (producer) return ProducerScene(d, s);

            if (retail && IsOpen(s))
            {
                if (ev == WeekEvent.FoodFestival && d.Type == BizType.Restaurant && hour >= 10 && hour <= 22) return FestivalScene();
                if (ev == WeekEvent.SportsSeason && d.Type == BizType.Bar && (hour >= 17 || hour < 3)) return SportsScene();
                if (ev == WeekEvent.TourismBoom && hour >= 8 && hour <= 19) return TourismScene();
                if (ev == WeekEvent.SupplyCrisis && (s.Pending > 0 || s.DeliveryDue)) return SupplyCrisisScene();
                if (CityEconomy.Cycle(Today) == CycleKind.Recession && Perf.CosmeticAllowed && HourlyRoll(d, "bum", 0.5)) return RecessionScene();
            }
            return null;
        }

        /// <summary>Mùa mưa: thỉnh thoảng trời mưa thật (tắt được trong Business.ini).</summary>
        private void DailyWeather(int today)
        {
            if (!_scenesOn || !Settings.GetValue("Scenes", "RainWeather", true) || ModUtil.ShouldPause()) return;
            if (CityEconomy.EventOf(today) == WeekEvent.RainySeason && Rng.NextDouble() < 0.5)
                World.TransitionToWeather(Weather.Raining, 45f);
        }

        // ------------------------------------------------------------------ cảnh đám đông (dữ liệu)

        private sealed class ActorDef { public string Model, Scenario; public float Out, Side; }
        private sealed class PropDef { public string Model; public float Out, Side, Heading; }

        /// <summary>Cảnh dựng từ dữ liệu: NPC làm hành động có sẵn, đồ vật, xe đỗ; có cutscene lần đầu.</summary>
        private class CrowdScene : LiveScene
        {
            public string CutsceneId, CutsceneText, Help, VehicleModel;
            public float VehicleAlong;
            public Func<BizState, bool> Active;
            public readonly List<ActorDef> Actors = new List<ActorDef>();
            public readonly List<PropDef> Props = new List<PropDef>();
            protected readonly List<Ped> Peds = new List<Ped>();
            protected Vehicle Veh;
            protected Vector3 Door, Out, Side;
            private int _nextCheck;

            public CrowdScene A(string model, string scenario, float o, float s) { Actors.Add(new ActorDef { Model = model, Scenario = scenario, Out = o, Side = s }); return this; }
            public CrowdScene P(string model, float o, float s, float heading = 0f) { Props.Add(new PropDef { Model = model, Out = o, Side = s, Heading = heading }); return this; }

            protected Vector3 At(float o, float s)
            {
                Vector3 p = Door + Out * o + Side * s;
                float z = World.GetGroundHeight(p + new Vector3(0, 0, 3f));
                p.Z = z > 0 && Math.Abs(z - Door.Z) < 4f ? z : Door.Z - 0.9f;
                return p;
            }

            public override bool Start(Ped player)
            {
                Door = Pos(Site);
                Out = OutDir(Door);
                Side = Vector3.Cross(Out, Vector3.WorldUp);
                int n = Actors.Count;
                while (n > 0 && !Perf.TryReserveSpawn(n)) n--;
                if (n == 0 && Actors.Count > 0) return false;

                if (VehicleModel != null && ModUtil.TryGetRoadNode(Door + Out * 12f + Side * VehicleAlong, out Vector3 node, out float h)
                    && node.DistanceTo(Door) < 40f && node.DistanceTo(player.Position) > 8f)
                {
                    Veh = AddVehicle(VehicleModel, node + Side * 2.5f, h);
                    if (Veh != null) Veh.LockStatus = VehicleLockStatus.CannotEnter;
                }
                foreach (PropDef p in Props) AddProp(p.Model, At(p.Out, p.Side), (Door - At(p.Out, p.Side)).ToHeading() + p.Heading);
                for (int i = 0; i < n; i++)
                {
                    ActorDef a = Actors[i];
                    Vector3 at = At(a.Out, a.Side);
                    Ped p = AddPed(a.Model, at, (Door - at).ToHeading());
                    if (p == null) continue;
                    if (a.Scenario != null) p.Task.StartScenario(a.Scenario, p.Heading);
                    else p.Task.WanderAround(at, 5f); // vật nuôi đi lại quanh chỗ
                    Peds.Add(p);
                }
                OnStarted(player);
                if (CutsceneId != null && Peds.Count > 0 && M.FirstTime(CutsceneId) && M._cutscenesOn)
                    M.QueueCutscene(() => M.PlayCutscene(CutsceneId, Shots()));
                return Peds.Count > 0 || Veh != null || Entities.Count > 0;
            }

            protected virtual void OnStarted(Ped player) { }

            protected virtual List<Shot> Shots()
            {
                Vector3 focus = Peds.Count > 0 && Peds[0].Exists() ? Peds[0].Position : Door;
                return new List<Shot>
                {
                    new Shot { From = focus + Out * 9f + Side * 7f + new Vector3(0, 0, 3f), To = focus + Out * 7f - Side * 6f + new Vector3(0, 0, 2f),
                               LookAt = focus, Duration = 5000, Subtitle = CutsceneText },
                };
            }

            public override void Update(Ped player)
            {
                if (Game.GameTime < _nextCheck) return;
                _nextCheck = Game.GameTime + 5000;
                if (Active != null && !Active(State)) Done = true;
            }

            public override bool Interact(Ped player)
            {
                if (Help == null) return false;
                foreach (Ped p in Peds)
                    if (p != null && p.Exists() && p.Position.DistanceTo(player.Position) < 4f) { ModUtil.HelpText(Help); return false; }
                return false;
            }
        }

        // ------------------------------------------------------------------ sự kiện tuần

        private LiveScene FestivalScene()
        {
            var c = new CrowdScene
            {
                CutsceneId = "festival", CutsceneText = "Le hoi am thuc: khach keo toi nha hang cua ban (+30% khach tuan nay).",
                VehicleModel = "taco", VehicleAlong = 9f, Active = s => CityEconomy.EventOf(Today_()) == WeekEvent.FoodFestival,
            };
            c.P("prop_table_03", 5f, -3f).P("prop_table_03", 5f, 3f).P("prop_chair_01a", 6.2f, -3f).P("prop_chair_01a", 6.2f, 3f).P("prop_bbq_1", 4f, 6.5f);
            c.A("s_m_m_linecook", "PROP_HUMAN_BBQ", 4.8f, 6.5f).A("a_m_y_beach_01", "WORLD_HUMAN_DRINKING", 5.5f, -1.8f)
             .A("a_f_y_beach_01", "WORLD_HUMAN_PARTYING", 6f, 1.5f).A("a_m_y_genstreet_01", "WORLD_HUMAN_STAND_MOBILE", 3.5f, -5f);
            return c;
        }

        private LiveScene SportsScene()
        {
            var c = new CrowdScene
            {
                CutsceneId = "sports", CutsceneText = "Mua giai the thao: dan ham mo do ve quan bar cua ban (+30% khach).",
                Active = s => CityEconomy.EventOf(Today_()) == WeekEvent.SportsSeason,
            };
            c.A("a_m_y_hipster_01", "WORLD_HUMAN_CHEERING", 3.5f, -2f).A("a_m_y_hipster_02", "WORLD_HUMAN_DRINKING", 4.2f, 0f)
             .A("a_f_y_hipster_01", "WORLD_HUMAN_CHEERING", 3.5f, 2f).A("a_m_m_beach_01", "WORLD_HUMAN_PARTYING", 5f, -3.5f);
            return c;
        }

        private LiveScene TourismScene()
        {
            var c = new CrowdScene
            {
                CutsceneId = "tourism", CutsceneText = "Du lich bung no: xe buyt du lich dung ngay truoc co so cua ban.",
                VehicleModel = "tourbus", VehicleAlong = -6f, Active = s => CityEconomy.EventOf(Today_()) == WeekEvent.TourismBoom,
            };
            c.A("a_f_y_tourist_01", "WORLD_HUMAN_TOURIST_MAP", 4f, -2f).A("a_m_m_tourist_01", "WORLD_HUMAN_TOURIST_MOBILE", 5f, 1f)
             .A("a_f_y_tourist_02", "WORLD_HUMAN_MOBILE_FILM_SHOCKING", 6f, -4f);
            return c;
        }

        private LiveScene SupplyCrisisScene()
        {
            var c = new CrowdScene
            {
                CutsceneId = "supply", CutsceneText = "Khung hoang nguon cung: xe hang khong toi, nhan vien goi giuc nha cung cap.",
                Help = "Xe hang tre vi khung hoang nguon cung. Hang se ve khi het khung hoang (hoac ngau nhien vai ngay).",
                Active = s => s.Pending > 0 || s.DeliveryDue,
            };
            c.A("mp_m_shopkeep_01", "WORLD_HUMAN_STAND_MOBILE", 2.5f, 1f);
            return c;
        }

        private LiveScene RecessionScene()
        {
            var c = new CrowdScene { Active = s => CityEconomy.Cycle(Today_()) == CycleKind.Recession };
            c.A("a_m_m_tramp_01", "WORLD_HUMAN_BUM_SLUMPED", 3.5f, 5f).A("a_m_o_tramp_01", "WORLD_HUMAN_BUM_FREEWAY", 5f, -5f);
            return c;
        }

        /// <summary>Cảnh làm việc ở cơ sở sản xuất: công nhân, máy móc, vật nuôi (khi bạn tới gần).</summary>
        private LiveScene ProducerScene(SiteDef d, BizState s)
        {
            if (s.Staff <= 0) return null;
            var c = new CrowdScene { CutsceneId = "producer_" + d.Type, CutsceneText = $"{d.Name}: {Describe(d)}" };
            switch (d.Type)
            {
                case BizType.Farm:
                    c.VehicleModel = "tractor2"; c.VehicleAlong = 6f;
                    c.P("prop_haybale_01", 6f, -4f).P("prop_haybale_01", 7f, -5.5f);
                    c.A("a_m_m_farmer_01", "WORLD_HUMAN_GARDENER_PLANT", 7f, 3f).A("a_m_m_farmer_01", "WORLD_HUMAN_GARDENER_PLANT", 9f, -1f);
                    if (s.Staff >= 3) c.A("a_m_m_hillbilly_01", "WORLD_HUMAN_CLIPBOARD", 4f, 0f);
                    break;
                case BizType.Ranch:
                    c.A("a_m_m_farmer_01", "WORLD_HUMAN_CLIPBOARD", 3f, 1f).A("a_c_cow", null, 9f, 2f).A("a_c_cow", null, 11f, -3f).A("a_c_hen", null, 5f, -3f).A("a_c_hen", null, 5.5f, -4f);
                    break;
                case BizType.Factory:
                case BizType.FoodPlant:
                    c.VehicleModel = "forklift"; c.VehicleAlong = 4f;
                    c.P("prop_boxpile_07d", 5f, -4f).P("prop_boxpile_06a", 6f, 4f);
                    c.A("s_m_y_factory_01", "WORLD_HUMAN_CLIPBOARD", 3f, 1f).A("s_m_y_factory_01", "WORLD_HUMAN_WELDING", 5f, -2.5f);
                    if (s.Staff >= 3) c.A("s_m_y_construct_01", "WORLD_HUMAN_HAMMERING", 6f, 2.5f);
                    break;
                default:
                    c.VehicleModel = "forklift"; c.VehicleAlong = 5f;
                    c.P("prop_boxpile_06a", 5f, -4f).P("prop_boxpile_07d", 5f, 4f).P("prop_boxpile_06a", 7f, 0f);
                    c.A("s_m_y_dockwork_01", "WORLD_HUMAN_CLIPBOARD", 3f, 1f).A("s_m_y_dockwork_01", "WORLD_HUMAN_STAND_MOBILE", 6f, -3f);
                    break;
            }
            return c;
        }

        private static Main _instance;
        private static int Today_() => _instance?.Today ?? 0;

        // ------------------------------------------------------------------ đối thủ

        /// <summary>Quầy hàng / xe bán hàng của đối thủ gần cơ sở: mua lại, dọa, hoặc phá (phạm tội).</summary>
        private sealed class RivalScene : CrowdScene
        {
            private Ped _seller;
            private Blip _blip;
            private bool _resolved;

            public RivalScene() { }

            public override bool Start(Ped player)
            {
                string truck = Site.Type == BizType.Restaurant ? "taco" : Site.Type == BizType.Bar ? "pony" : "speedo";
                VehicleModel = truck;
                VehicleAlong = 22f;
                CutsceneId = "rival";
                CutsceneText = $"Doi thu {Strategy.RivalNames[State.RivalId]} vua mo quay ngay canh ban, gianh khach cua ban!";
                Active = s => s.RivalDays > 0;
                Actors.Clear();
                A("s_m_m_strvend_01", "WORLD_HUMAN_STAND_IMPATIENT", 0f, 0f).A("a_m_y_downtown_01", "WORLD_HUMAN_STAND_MOBILE", 0f, 0f)
                    .A("a_f_y_eastsa_01", "WORLD_HUMAN_STAND_IMPATIENT", 0f, 0f);
                if (!base.Start(player) || Veh == null) return false;
                // Người bán và khách đứng cạnh xe đối thủ
                Vector3 back = Veh.Position + Veh.RightVector * 2.5f;
                for (int i = 0; i < Peds.Count; i++)
                {
                    Ped p = Peds[i];
                    p.Position = back + Veh.ForwardVector * (i * 1.4f - 1.4f);
                    p.Heading = (Veh.Position - p.Position).ToHeading();
                    p.Task.StartScenario(i == 0 ? "WORLD_HUMAN_STAND_IMPATIENT" : "WORLD_HUMAN_STAND_MOBILE", p.Heading);
                }
                _seller = Peds.Count > 0 ? Peds[0] : null;
                _blip = Veh.AddBlip();
                _blip.Sprite = BlipSprite.Store;
                _blip.Color = BlipColor.Red;
                _blip.Name = "Doi thu: " + Strategy.RivalNames[State.RivalId];
                return true;
            }

            protected override List<Shot> Shots()
            {
                Vector3 v = Veh != null && Veh.Exists() ? Veh.Position : Door;
                return new List<Shot>
                {
                    new Shot { From = Door + Out * 3f + new Vector3(0, 0, 1.6f), To = Door + Out * 5f + Side * 4f + new Vector3(0, 0, 2.2f), LookAt = v, Duration = 5000, Subtitle = CutsceneText },
                    new Shot { From = v + Out * 6f - Side * 3f + new Vector3(0, 0, 1.5f), LookAt = v, Duration = 3500,
                               Subtitle = "Toi noi chuyen voi chu quay: mua lai, doa - hoac pha quay (pham toi)." },
                };
            }

            public override void Update(Ped player)
            {
                base.Update(player);
                if (_resolved || Veh == null || !Veh.Exists()) return;
                if (Veh.IsDead || Veh.IsOnFire || Veh.BodyHealth < 250f)
                {
                    Resolve("Quay hang doi thu bi pha tan! Ho bo chay.");
                    ModBus.ReportCrime("Pha hoai quay hang", 2, Veh.Position, false);
                    M.ShiftReputation(State, -3);
                }
            }

            private void Resolve(string msg)
            {
                _resolved = true;
                State.RivalDays = 0;
                M.SaveAll();
                Notification.Show("~g~" + msg + "~s~ Khach quay ve voi ban.");
                foreach (Ped p in Peds) if (p != null && p.Exists() && !p.IsDead) { p.Task.ClearAll(); p.Task.FleeFrom(Game.Player.Character); }
                Done = true;
            }

            public override bool Interact(Ped player)
            {
                if (_resolved || !ModUtil.IsAlive(_seller) || _seller.Position.DistanceTo(player.Position) > 2.8f || player.IsInVehicle()) return false;
                ModUtil.HelpText($"~INPUT_CONTEXT~ Noi chuyen voi chu quay {Strategy.RivalNames[State.RivalId]}");
                if (!Game.IsControlJustPressed(GTA.Control.Context)) return true;
                _seller.Task.ClearAll();
                _seller.Task.TurnTo(player, 1500);
                ModUtil.Speak(_seller, "GENERIC_HI");

                NativeMenu menu = M.Menu;
                menu.Clear();
                menu.BannerText.Text = "Doi thu";
                menu.Name = Strategy.RivalNames[State.RivalId];
                int price = Strategy.RivalBuyout(Site);
                var buy = new NativeItem("Mua lai quay hang", "Ho dong cua, khach quay ve voi ban.") { AltTitle = $"${price:N0}" };
                buy.Activated += (o, e) =>
                {
                    if (!M.Pay(price, "mua lai doi thu")) return;
                    menu.Visible = false;
                    ModUtil.Speak(_seller, "GENERIC_THANKS");
                    Resolve($"Da mua lai {Strategy.RivalNames[State.RivalId]}.");
                };
                var threat = new NativeItem("Doa cho ho cuon goi", "Can cam vu khi. Ho se bo di ngay, nhung co nguoi thay se bao canh sat.");
                threat.Activated += (o, e) =>
                {
                    menu.Visible = false;
                    if (player.Weapons.Current.Hash == WeaponHash.Unarmed) { Notification.Show("Can cam vu khi tren tay."); return; }
                    _seller.Task.HandsUp(2500);
                    ModUtil.Speak(_seller, "GENERIC_FRIGHTENED_HIGH");
                    ModBus.ReportCrime("De doa chu quay hang", 1, _seller.Position, false);
                    Resolve($"{Strategy.RivalNames[State.RivalId]} so qua, dep quay.");
                };
                var leave = new NativeItem("Thoi", "Canh tranh bang gia va quang cao (F9).");
                leave.Activated += (o, e) => menu.Visible = false;
                menu.Add(buy); menu.Add(threat); menu.Add(leave);
                menu.Visible = true;
                return true;
            }

            public override void End()
            {
                if (_blip != null && _blip.Exists()) _blip.Delete();
                base.End();
            }
        }

        internal void ShiftReputation(BizState s, int delta)
        {
            s.Reputation = Sim.Clamp(s.Reputation + delta, 0, 100);
            SaveAll();
        }

        // ------------------------------------------------------------------ cướp & ẩu đả xảy ra trước mắt

        /// <summary>Hai tên cướp chạy tới cơ sở của bạn. Ngăn được (hạ gục / dọa chạy) thì không mất gì.</summary>
        private sealed class RobberyScene : LiveScene
        {
            private readonly List<Ped> _robbers = new List<Ped>();
            private Vector3 _door;
            private int _stage, _until, _start;
            private bool _over;

            public override bool Start(Ped player)
            {
                _door = Pos(Site);
                Vector3 from = ModUtil.RandomGroundPoint(_door, 45f, 65f);
                if (from == Vector3.Zero || from.DistanceTo(player.Position) < 25f || !Perf.TryReserveSpawn(2)) return false;
                string[] models = { "g_m_y_mexgoon_02", "g_m_y_salvagoon_01" };
                for (int i = 0; i < 2; i++)
                {
                    Ped r = AddPed(models[i], from + new Vector3(i * 1.2f, 0, 0), 0f);
                    if (r == null) continue;
                    r.Weapons.Give(WeaponHash.Pistol, 60, true, true);
                    r.BlockPermanentEvents = true;
                    ModBus.MarkAttacker(r);
                    Blip b = r.AddBlip();
                    b.Color = BlipColor.Red;
                    b.Scale = 0.7f;
                    b.Name = "Ke cuop";
                    r.Task.RunTo(_door + OutDir(_door) * 1.5f);
                    _robbers.Add(r);
                }
                if (_robbers.Count == 0) return false;
                _start = Game.GameTime;
                Notification.Show($"~r~Co cuop o {Site.Name}!~s~ Ngan chung lai truoc khi chung lay tien.");
                return true;
            }

            public override void Update(Ped player)
            {
                if (_over) { if (Game.GameTime > _until) Done = true; return; }
                int now = Game.GameTime, alive = 0;
                foreach (Ped r in _robbers)
                {
                    if (!ModUtil.IsAlive(r) || r.IsFleeing) continue;
                    alive++;
                    // Bị chĩa súng: 50% đầu hàng bỏ chạy; bị tấn công: đánh trả
                    if (Game.Player.IsTargeting(r) && ModUtil.Rng.NextDouble() < 0.02) { r.Task.ClearAll(); r.Task.FleeFrom(player); ModUtil.Speak(r, "GENERIC_FRIGHTENED_HIGH"); }
                    else if (r.HasBeenDamagedBy(player) && !r.IsInCombat) { r.Task.FightAgainst(player); }
                }
                if (alive == 0) { Win(); return; }

                switch (_stage)
                {
                    case 0:
                        bool arrived = false;
                        foreach (Ped r in _robbers) if (ModUtil.IsAlive(r) && r.Position.DistanceTo(_door) < 4f) arrived = true;
                        if (arrived || now - _start > 30000)
                        {
                            foreach (Ped r in _robbers) if (ModUtil.IsAlive(r) && !r.IsInCombat) { r.Task.AimAt(_door, 25000); ModUtil.Speak(r, "GENERIC_INSULT_HIGH"); }
                            _stage = 1; _until = now + 25000;
                        }
                        break;
                    case 1:
                        if (now > _until) Lose(player);
                        break;
                }
            }

            private void Win()
            {
                _over = true; _until = Game.GameTime + 8000;
                M.ShiftReputation(State, 3);
                int reward = 300 + ModUtil.Rng.Next(500);
                Game.Player.Money += reward;
                Notification.Show($"~g~Ban da ngan vu cuop o {Site.Name}!~s~ Nhan vien biet on: +${reward}. Danh tieng tang.");
            }

            private void Lose(Ped player)
            {
                _over = true; _until = Game.GameTime + 15000;
                int loss = Math.Min(Math.Max(0, State.Safe) / 5, 5000);
                State.Safe -= loss;
                if (State.Insured && loss > 0) State.Claim += (int)(loss * Finance.InsuranceCover);
                State.RobberyDue = 1;
                M.ShiftReputation(State, -3);
                Notification.Show($"~r~Bon cuop da lay ${loss:N0} tu ket {Site.Name} va bo chay!");
                foreach (Ped r in _robbers) if (ModUtil.IsAlive(r)) { r.Task.ClearAll(); r.Task.FleeFrom(player); }
            }

            public override void End()
            {
                foreach (Ped r in _robbers)
                {
                    ModBus.UnmarkAttacker(r);
                    if (r != null && r.Exists() && r.AttachedBlip != null && r.AttachedBlip.Exists()) r.AttachedBlip.Delete();
                }
                base.End();
            }
        }

        /// <summary>Ẩu đả trước bar lúc đêm. Có bảo vệ thì bảo vệ ra can; bạn có thể tự dẹp loạn (tự vệ, không bị báo tội).</summary>
        private sealed class BrawlScene : LiveScene
        {
            private readonly List<Ped> _drunks = new List<Ped>();
            private int _until;
            private bool _helped;

            public override bool Start(Ped player)
            {
                Vector3 door = Pos(Site), outDir = OutDir(door), side = Vector3.Cross(outDir, Vector3.WorldUp);
                int n = State.Guard ? 4 : 3;
                if (!Perf.TryReserveSpawn(n)) return false;
                string[] models = { "a_m_y_hipster_02", "a_m_m_salton_01", "a_m_y_beachvesp_01" };
                for (int i = 0; i < 3; i++)
                {
                    Ped p = AddPed(models[i], door + outDir * (4f + i) + side * (i - 1) * 1.5f, 0f);
                    if (p == null) continue;
                    ModBus.MarkAttacker(p);
                    _drunks.Add(p);
                }
                if (_drunks.Count < 2) return false;
                for (int i = 0; i < _drunks.Count; i++) _drunks[i].Task.FightAgainst(_drunks[(i + 1) % _drunks.Count]);
                if (State.Guard)
                {
                    Ped g = AddPed("s_m_m_bouncer_01", door + outDir * 1.5f, 0f);
                    if (g != null) g.Task.FightAgainst(_drunks[0]);
                }
                _until = Game.GameTime + 45000;
                ModUtil.Speak(_drunks[0], "GENERIC_INSULT_HIGH");
                return true;
            }

            public override void Update(Ped player)
            {
                int standing = 0;
                foreach (Ped d in _drunks)
                {
                    if (!ModUtil.IsAlive(d) || d.IsFleeing) continue;
                    standing++;
                    if (d.HasBeenDamagedBy(player)) _helped = true;
                }
                if (standing <= 1 || Game.GameTime > _until)
                {
                    if (_helped && standing <= 1) { M.ShiftReputation(State, 2); Notification.Show($"~g~Ban da dep loan truoc {Site.Name}.~s~ Danh tieng tang."); }
                    foreach (Ped d in _drunks) if (ModUtil.IsAlive(d)) { d.Task.ClearAll(); d.Task.WanderAround(); }
                    Done = true;
                }
            }

            public override bool Interact(Ped player)
            {
                if (player.Position.DistanceTo(Pos(Site)) < 15f) ModUtil.HelpText(State.Guard ? "Au da truoc quan! Bao ve dang can." : "Au da truoc quan! Ban co the tu dep loan (khong bi tinh la pham toi).");
                return false;
            }

            public override void End()
            {
                foreach (Ped d in _drunks) ModBus.UnmarkAttacker(d);
                base.End();
            }
        }

        /// <summary>Sau vụ cướp / ẩu đả: giám định bảo hiểm chụp ảnh rồi chi tiền; không có bảo hiểm thì cảnh sát lập biên bản.</summary>
        private sealed class AftermathScene : LiveScene
        {
            private Ped _ped;
            private int _until;
            private bool _insurer;

            public override bool Start(Ped player)
            {
                if (!Perf.TryReserveSpawn(1)) return false;
                Vector3 door = Pos(Site), at = door + OutDir(door) * 2.5f;
                _insurer = State.Insured && State.Claim > 0;
                _ped = AddPed(_insurer ? "a_m_y_business_02" : "s_m_y_cop_01", at, (door - at).ToHeading());
                if (_ped == null) return false;
                _ped.BlockPermanentEvents = true;
                _ped.Task.StartScenario(_insurer ? "WORLD_HUMAN_PAPARAZZI" : "WORLD_HUMAN_CLIPBOARD", _ped.Heading);
                _until = Game.GameTime + 25000;
                return true;
            }

            public override void Update(Ped player)
            {
                if (Game.GameTime < _until) return;
                if (_insurer && State.Claim > 0)
                {
                    State.Safe += State.Claim;
                    Notification.Show($"~g~Giam dinh bao hiem~s~ da chi tra ${State.Claim:N0} vao ket {Site.Name}.");
                    State.Claim = 0;
                }
                State.RobberyDue = 0;
                M.SaveAll();
                if (ModUtil.IsAlive(_ped)) { _ped.Task.ClearAll(); _ped.Task.WanderAround(); }
                Done = true;
            }

            public override bool Interact(Ped player)
            {
                if (ModUtil.IsAlive(_ped) && _ped.Position.DistanceTo(player.Position) < 5f)
                    ModUtil.HelpText(_insurer ? "Nguoi giam dinh bao hiem dang chup anh hien truong..." : "Canh sat dang lap bien ban vu viec dem qua.");
                return false;
            }
        }

        // ------------------------------------------------------------------ khách đến làm việc: thanh tra thuế, người đòi nợ

        /// <summary>Xe chạy tới, người xuống xe đứng chờ ở cửa; bạn tới nói chuyện (E); xong thì họ lên xe đi.</summary>
        private abstract class VisitorScene : LiveScene
        {
            protected Vehicle Car;
            protected readonly List<Ped> People = new List<Ped>();
            protected Vector3 Door, Stop;
            protected int Stage, Until, StartTime;
            protected bool Handled, Announced;

            protected abstract string CarModel { get; }
            protected abstract string[] Models { get; }
            protected abstract string CutsceneId { get; }
            protected abstract string CutsceneLine { get; }
            protected abstract string HelpLine { get; }
            protected abstract void OpenMenu(Ped player);

            public override bool Start(Ped player)
            {
                Door = Pos(Site);
                if (!ModUtil.TryGetRoadNode(Door + OutDir(Door) * 10f, out Stop, out _) || Stop.DistanceTo(Door) > 45f) return false;
                Vector3 far = ModUtil.RandomGroundPoint(Stop, 90f, 140f);
                if (far == Vector3.Zero || !ModUtil.TryGetRoadNode(far, out Vector3 start, out float heading) || !Perf.TryReserveSpawn(Models.Length)) return false;
                Car = AddVehicle(CarModel, start, heading);
                if (Car == null) return false;
                for (int i = 0; i < Models.Length; i++)
                {
                    Ped p = AddPed(Models[i], start + new Vector3(0, 0, 3f), heading);
                    if (p == null) continue;
                    p.SetIntoVehicle(Car, i == 0 ? VehicleSeat.Driver : VehicleSeat.Passenger);
                    p.BlockPermanentEvents = true;
                    People.Add(p);
                }
                if (People.Count == 0) return false;
                People[0].Task.DriveTo(Car, Stop, 6f, 12f, DrivingStyle.Normal);
                StartTime = Game.GameTime;
                return true;
            }

            public override void Update(Ped player)
            {
                if (People.Count == 0 || !ModUtil.IsAlive(People[0]) || Car == null || !Car.Exists()) { Done = true; return; }
                int now = Game.GameTime;
                switch (Stage)
                {
                    case 0: // xe tới
                        if (Car.Position.DistanceTo(Stop) < 10f && Car.Speed < 1f || now - StartTime > 70000)
                        {
                            if (Car.Position.DistanceTo(Stop) > 30f && !Car.IsOnScreen) Car.Position = Stop;
                            foreach (Ped p in People) p.Task.LeaveVehicle(Car, false);
                            Stage = 1; Until = now + 2500;
                        }
                        break;
                    case 1: // đi tới cửa
                        if (now < Until) break;
                        for (int i = 0; i < People.Count; i++) People[i].Task.GoTo(Door + OutDir(Door) * (2f + i * 0.8f) + Vector3.Cross(OutDir(Door), Vector3.WorldUp) * (i * 1.2f));
                        Stage = 2; Until = now + 25000;
                        break;
                    case 2: // đứng chờ
                        if (People[0].Position.DistanceTo(Door) < 5f || now > Until)
                        {
                            foreach (Ped p in People) p.Task.StartScenario(p == People[0] ? "WORLD_HUMAN_CLIPBOARD" : "WORLD_HUMAN_STAND_IMPATIENT", (Door - p.Position).ToHeading() + 180f);
                            Stage = 3;
                        }
                        break;
                    case 3: // chờ người chơi
                        if (!Announced && player.Position.DistanceTo(Door) < 18f)
                        {
                            Announced = true;
                            if (M._cutscenesOn && M.FirstTime(CutsceneId))
                            {
                                Ped who = People[0];
                                M.QueueCutscene(() => M.PlayCutscene(CutsceneId, new List<Shot>
                                {
                                    new Shot { From = who.Position + who.ForwardVector * 3f + who.RightVector * 1.2f + new Vector3(0, 0, 0.8f), LookAtEntity = who, Duration = 4500, Subtitle = CutsceneLine },
                                }));
                            }
                        }
                        if (Handled) { Leave(); Stage = 4; Until = now + 20000; }
                        break;
                    case 4: // lên xe đi
                        if (People[0].IsInVehicle(Car) || now > Until)
                        {
                            People[0].Task.CruiseWithVehicle(Car, 14f, DrivingStyle.Normal);
                            Stage = 5; Until = now + 10000;
                        }
                        break;
                    case 5:
                        if (now > Until) Done = true;
                        break;
                }
            }

            protected void Leave()
            {
                for (int i = 0; i < People.Count; i++)
                    if (ModUtil.IsAlive(People[i])) { People[i].Task.ClearAll(); People[i].Task.EnterVehicle(Car, i == 0 ? VehicleSeat.Driver : VehicleSeat.Passenger); }
            }

            public override bool Interact(Ped player)
            {
                if (Stage != 3 || Handled || player.IsInVehicle() || !ModUtil.IsAlive(People[0]) || People[0].Position.DistanceTo(player.Position) > 2.5f) return false;
                ModUtil.HelpText("~INPUT_CONTEXT~ " + HelpLine);
                if (Game.IsControlJustPressed(GTA.Control.Context))
                {
                    People[0].Task.ClearAll();
                    People[0].Task.TurnTo(player, 1500);
                    OpenMenu(player);
                }
                return true;
            }
        }

        private sealed class InspectorScene : VisitorScene
        {
            protected override string CarModel => "schafter2";
            protected override string[] Models => new[] { "s_m_m_fiboffice_01" };
            protected override string CutsceneId => "audit";
            protected override string CutsceneLine => "Thanh tra thue: \"Ong chu, so sach cua ong co van de. Chung ta can noi chuyen.\"";
            protected override string HelpLine => $"Noi chuyen voi thanh tra thue (phat ${State.AuditFine:N0})";

            protected override void OpenMenu(Ped player)
            {
                NativeMenu menu = M.Menu;
                int fine = State.AuditFine, bribe = Math.Max(500, fine * 2 / 5);
                menu.Clear();
                menu.BannerText.Text = "Thanh tra";
                menu.Name = "Phat khai gian thue";
                var pay = new NativeItem("Nop phat", "Ket thuc thanh tra.") { AltTitle = $"${fine:N0}" };
                pay.Activated += (o, e) =>
                {
                    if (!M.Pay(fine, "nop phat")) return;
                    State.AuditFine = 0; State.AuditDays = 0; M.SaveAll();
                    menu.Visible = false; Handled = true;
                    Notification.Show("Da nop phat. Thanh tra ra ve.");
                };
                var bribeItem = new NativeItem("Hoi lo", "60% thanh cong: xong chuyen. That bai: phat gap doi, mat danh tieng va bi bao canh sat.") { AltTitle = $"${bribe:N0}" };
                bribeItem.Activated += (o, e) =>
                {
                    if (!M.Pay(bribe, "hoi lo")) return;
                    menu.Visible = false; Handled = true;
                    if (ModUtil.Rng.NextDouble() < 0.6)
                    {
                        State.AuditFine = 0; State.AuditDays = 0;
                        ModUtil.Speak(People[0], "GENERIC_THANKS");
                        Notification.Show("~g~Thanh tra nhan phong bi~s~ va 'quen' ho so cua ban.");
                    }
                    else
                    {
                        State.AuditFine *= 2;
                        State.Reputation = Sim.Clamp(State.Reputation - 10, 0, 100);
                        ModUtil.Speak(People[0], "GENERIC_INSULT_HIGH");
                        ModBus.ReportCrime("Hoi lo can bo thue", 1, People[0].Position, false);
                        Notification.Show($"~r~Thanh tra tu choi hoi lo!~s~ Phat tang len ${State.AuditFine:N0}.");
                    }
                    M.SaveAll();
                };
                var refuse = new NativeItem("Tu choi", "Thanh tra se cuong che tru tien trong ket gap doi sau 3 ngay.");
                refuse.Activated += (o, e) => { menu.Visible = false; Handled = true; ModUtil.Speak(People[0], "GENERIC_CURSE_MED"); };
                menu.Add(pay); menu.Add(bribeItem); menu.Add(refuse);
                menu.Visible = true;
            }
        }

        private sealed class CollectorScene : VisitorScene
        {
            protected override string CarModel => "cognoscenti";
            protected override string[] Models => new[] { "s_m_m_highsec_01", "s_m_m_highsec_02" };
            protected override string CutsceneId => "debt";
            protected override string CutsceneLine => "Nguoi cua ngan hang: \"Khoan vay cua ong qua han roi. Hom nay phai co tien.\"";
            protected override string HelpLine => $"Noi chuyen voi nguoi doi no (no ${State.Loan:N0})";

            protected override void OpenMenu(Ped player)
            {
                NativeMenu menu = M.Menu;
                int due = Math.Min(State.Loan, Math.Max(5000, State.Loan / 10));
                menu.Clear();
                menu.BannerText.Text = "Doi no";
                menu.Name = $"No ${State.Loan:N0} - qua han";
                var pay = new NativeItem("Tra mot phan no", "Tra bang ket truoc, thieu thi ngan hang / tien mat.") { AltTitle = $"${due:N0}" };
                pay.Activated += (o, e) =>
                {
                    int fromSafe = Math.Min(Math.Max(0, State.Safe), due);
                    if (!M.Pay(due - fromSafe, "tra no")) return;
                    State.Safe -= fromSafe; State.Loan -= due; State.LoanLate = 0; M.SaveAll();
                    menu.Visible = false; Handled = true;
                    Notification.Show($"Da tra ${due:N0}. Con no ${State.Loan:N0}.");
                };
                var extend = new NativeItem("Xin gia han", "No tang 5% (phat cham tra).");
                extend.Activated += (o, e) =>
                {
                    State.Loan = (int)(State.Loan * 1.05f); State.LoanLate = 0; M.SaveAll();
                    menu.Visible = false; Handled = true;
                    Notification.Show($"Duoc gia han. No moi: ${State.Loan:N0}.");
                };
                var fight = new NativeItem("Duoi ho di", "Ho se danh nhau voi ban. Hanh hung nguoi khac la pham toi; ngan hang se quay lai.");
                fight.Activated += (o, e) =>
                {
                    menu.Visible = false; Handled = true;
                    State.LoanLate = 0; State.Reputation = Sim.Clamp(State.Reputation - 5, 0, 100); M.SaveAll();
                    foreach (Ped p in People) if (ModUtil.IsAlive(p)) { p.Weapons.Give(WeaponHash.Bat, 1, true, true); p.Task.FightAgainst(player); }
                    Done = true;
                };
                menu.Add(pay); menu.Add(extend); menu.Add(fight);
                menu.Visible = true;
            }
        }

        // ------------------------------------------------------------------ nhân viên & thiết bị

        private LiveScene StrikeScene(SiteDef d)
        {
            var c = new StrikeCrowd
            {
                CutsceneId = "strike", CutsceneText = "Nhan vien dinh cong doi tang luong - co so dong cua!",
                Active = s => s.StrikeDays > 0,
            };
            c.A("s_m_y_shop_mask", "WORLD_HUMAN_STAND_IMPATIENT", 3f, -1.5f).A("s_f_y_shop_mid", "WORLD_HUMAN_STAND_IMPATIENT", 3.3f, 0.5f)
             .A("s_m_m_linecook", "WORLD_HUMAN_STAND_IMPATIENT", 3f, 2.5f);
            return c;
        }

        private sealed class StrikeCrowd : CrowdScene
        {
            private int _nextShout;

            protected override void OnStarted(Ped player)
            {
                foreach (Ped p in Peds)
                {
                    Prop sign = ModUtil.SpawnProp("prop_cs_protest_sign_01", p.Position);
                    if (sign != null) { Entities.Add(sign); AttachToHand(sign, p, new Vector3(0.1f, 0.05f, 0f), new Vector3(0f, 0f, 90f)); }
                }
            }

            public override void Update(Ped player)
            {
                base.Update(player);
                if (Game.GameTime < _nextShout || Peds.Count == 0) return;
                _nextShout = Game.GameTime + 6000 + ModUtil.Rng.Next(4000);
                Ped p = Peds[ModUtil.Rng.Next(Peds.Count)];
                if (ModUtil.IsAlive(p)) ModUtil.Speak(p, "GENERIC_CURSE_HIGH");
            }

            public override bool Interact(Ped player)
            {
                if (Peds.Count == 0 || !ModUtil.IsAlive(Peds[0]) || player.IsInVehicle()) return false;
                Ped lead = null;
                foreach (Ped p in Peds) if (ModUtil.IsAlive(p) && p.Position.DistanceTo(player.Position) < 2.5f) lead = p;
                if (lead == null) return false;
                ModUtil.HelpText("~INPUT_CONTEXT~ Noi chuyen voi nhan vien dinh cong");
                if (!Game.IsControlJustPressed(GTA.Control.Context)) return true;

                NativeMenu menu = M.Menu;
                TypeRules t = Rules.ByType[Site.Type];
                int hire = State.Staff * t.Wage * 3;
                menu.Clear();
                menu.BannerText.Text = "Dinh cong";
                menu.Name = $"Tinh than {State.Morale}/100";
                var raise = new NativeItem("Tang luong len muc Cao", "Ho quay lai lam ngay, tinh than tang manh. Chi phi luong x1.3.");
                raise.Activated += (o, e) => { menu.Visible = false; M.ResolveStrike(State, true); Calm(); };
                var promise = new NativeItem("Hua se xem xet", "50% ho tin va quay lai (tam thoi). Khong thi ho con buc hon.");
                promise.Activated += (o, e) =>
                {
                    menu.Visible = false;
                    if (ModUtil.Rng.NextDouble() < 0.5) { M.ResolveStrike(State, false); Calm(); }
                    else { State.Morale = Math.Max(0, State.Morale - 5); M.SaveAll(); ModUtil.Speak(lead, "GENERIC_INSULT_HIGH"); Notification.Show("~o~Nhan vien khong tin loi hua!"); }
                };
                var fire = new NativeItem("Duoi het, tuyen nguoi moi", "Tuyen moi ton phi, danh tieng giam. Co the co nguoi noi dien.") { AltTitle = $"${hire:N0}" };
                fire.Activated += (o, e) =>
                {
                    if (!M.Pay(hire, "tuyen nguoi moi")) return;
                    menu.Visible = false;
                    State.StrikeDays = 0; State.Morale = 50; State.Reputation = Sim.Clamp(State.Reputation - 5, 0, 100); M.SaveAll();
                    Notification.Show("Da duoi nhan vien cu va tuyen nguoi moi.");
                    foreach (Ped p in Peds)
                    {
                        if (!ModUtil.IsAlive(p)) continue;
                        p.Task.ClearAll();
                        if (ModUtil.Rng.NextDouble() < 0.3) { ModBus.MarkAttacker(p); p.Task.FightAgainst(player); }
                        else p.Task.WanderAround();
                    }
                    Done = true;
                };
                menu.Add(raise); menu.Add(promise); menu.Add(fire);
                menu.Visible = true;
                return true;
            }

            private void Calm()
            {
                foreach (Ped p in Peds) if (ModUtil.IsAlive(p)) { p.Task.ClearAll(); p.Task.GoTo(Door); }
                Done = true;
            }

            public override void End()
            {
                foreach (Ped p in Peds) ModBus.UnmarkAttacker(p);
                base.End();
            }
        }

        private LiveScene BrokenScene(SiteDef d)
        {
            var c = new BrokenCrowd
            {
                Help = "Thiet bi HONG - chi phuc vu duoc mot nua. Mo F9 > Thiet bi de goi tho.",
                Active = s => s.Broken,
            };
            c.A("mp_m_shopkeep_01", "WORLD_HUMAN_STAND_IMPATIENT", 2.5f, 1.5f);
            return c;
        }

        private sealed class BrokenCrowd : CrowdScene
        {
            private int _fx;

            protected override void OnStarted(Ped player)
            {
                Function.Call(Hash.REQUEST_NAMED_PTFX_ASSET, "core");
                int until = Game.GameTime + 1500;
                while (!Function.Call<bool>(Hash.HAS_NAMED_PTFX_ASSET_LOADED, "core") && Game.GameTime < until) Script.Yield();
                Function.Call(Hash.USE_PARTICLE_FX_ASSET, "core");
                Vector3 p = Door + Out * 1.5f + new Vector3(0, 0, 1.5f);
                _fx = Function.Call<int>(Hash.START_PARTICLE_FX_LOOPED_AT_COORD, "ent_amb_smoke_foundry", p.X, p.Y, p.Z, 0f, 0f, 0f, 0.6f, false, false, false, false);
            }

            public override void End()
            {
                if (_fx != 0) Function.Call(Hash.STOP_PARTICLE_FX_LOOPED, _fx, false);
                _fx = 0;
                base.End();
            }
        }

        // ------------------------------------------------------------------ trang trí theo nâng cấp + NPC thường trực

        private SiteDef _dressSite;
        private readonly List<Entity> _dressing = new List<Entity>();
        private Ped _managerNpc, _lottery, _flyer;
        private int _nextDressCheck, _nextFlyerWave;

        private void UpdateDressing(Ped player)
        {
            if (ModUtil.Every(ref _nextDressCheck, 1000))
            {
                SiteDef near = null;
                foreach (SiteDef d in SitesList)
                    if (IsRetail(d) && Owned.ContainsKey(d.Id) && Pos(d).DistanceTo(player.Position) < 80f) { near = d; break; }
                if (near != _dressSite)
                {
                    if (_dressSite != null && (near != null || Pos(_dressSite).DistanceTo(player.Position) > 110f)) CleanupDressing();
                    if (near != null) BuildDressing(near);
                }
            }
            if (_dressSite == null) return;

            // Người phát tờ rơi vẫy chào người qua đường
            if (ModUtil.IsAlive(_flyer) && Game.GameTime > _nextFlyerWave)
            {
                _nextFlyerWave = Game.GameTime + 7000 + Rng.Next(4000);
                ModUtil.Speak(_flyer, "GENERIC_HI");
                if (ModUtil.RequestAnimDict("gestures@m@standing@casual", 100))
                    _flyer.Task.PlayAnimation("gestures@m@standing@casual", "gesture_hello", 8f, 2000, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
            }
        }

        private void BuildDressing(SiteDef d)
        {
            _dressSite = d;
            BizState s = StateOf(d);
            if (s == null) return;
            Vector3 door = Pos(d), outDir = OutDir(door), side = Vector3.Cross(outDir, Vector3.WorldUp);
            Vector3 At(float o, float sd)
            {
                Vector3 p = door + outDir * o + side * sd;
                float z = World.GetGroundHeight(p + new Vector3(0, 0, 3f));
                p.Z = z > 0 && Math.Abs(z - door.Z) < 4f ? z : door.Z - 0.9f;
                return p;
            }
            void Prop(string model, float o, float sd)
            {
                if (!Perf.CosmeticAllowed) return;
                Prop p = ModUtil.SpawnProp(model, At(o, sd));
                if (p == null) return;
                p.Heading = (door - p.Position).ToHeading();
                Function.Call(Hash.PLACE_OBJECT_ON_GROUND_PROPERLY, p);
                p.IsPositionFrozen = true;
                _dressing.Add(p);
            }
            Ped Npc(string model, string scenario, float o, float sd)
            {
                if (!Perf.TryReserveSpawn(1)) return null;
                Vector3 at = At(o, sd);
                Ped p = ModUtil.SpawnPed(model, at, (door - at).ToHeading() + 180f);
                if (p == null) return null;
                p.IsPersistent = true;
                p.BlockPermanentEvents = true;
                if (scenario != null) p.Task.StartScenario(scenario, p.Heading);
                _dressing.Add(p);
                return p;
            }

            if (Perks.Has(s, Perk.Camera)) Prop("prop_cctv_pole_01a", 3f, 3.5f); // RealisticWanted nhận ra camera này
            if (Perks.Has(s, Perk.Decor))
            {
                Prop("prop_plant_int_01a", 1.5f, -2.5f);
                Prop("prop_plant_int_01a", 1.5f, 2.5f);
                if (d.Type != BizType.Store) { Prop("prop_table_04", 5f, -4f); Prop("prop_chair_04a", 5.8f, -4f); Prop("prop_chair_04a", 4.2f, -4f); }
            }
            if (d.Type == BizType.Bar && Perks.Has(s, Perk.Special)) { Prop("prop_speaker_06", 3f, -3f); Prop("prop_speaker_06", 3f, 3f); Prop("prop_studio_light_02", 4f, 0f); }
            if (s.Manager) _managerNpc = Npc("a_f_y_business_02", "WORLD_HUMAN_CLIPBOARD", 2f, 2f);
            if (d.Type == BizType.Store && Perks.Has(s, Perk.Special)) _lottery = Npc("a_m_o_genstreet_01", "WORLD_HUMAN_STAND_MOBILE", 3f, -2.5f);
            if (s.AdDays > 0 && s.AdKind == 0) _flyer = Npc("u_m_y_pogo_01", null, 4f, 0f);
            ReportSpawned();
        }

        private void CleanupDressing()
        {
            foreach (Entity e in _dressing) ReleaseEntity(e);
            _dressing.Clear();
            _managerNpc = _lottery = _flyer = null;
            _dressSite = null;
        }

        internal void RefreshDressing()
        {
            CleanupDressing();
            _nextDressCheck = 0;
        }

        private int DressingPeds()
        {
            int n = 0;
            foreach (Entity e in _dressing) if (e is Ped && e.Exists()) n++;
            return n;
        }

        /// <summary>Nói chuyện với quản lý (báo cáo) / người bán vé số (mua vé).</summary>
        private bool DressingInteraction(Ped player)
        {
            if (_dressSite == null || player.IsInVehicle()) return false;
            BizState s = StateOf(_dressSite);
            if (s == null) return false;
            if (ModUtil.IsAlive(_managerNpc) && _managerNpc.Position.DistanceTo(player.Position) < 2.2f)
            {
                ModUtil.HelpText("~INPUT_CONTEXT~ Nghe quan ly bao cao");
                if (Game.IsControlJustPressed(GTA.Control.Context))
                {
                    ModUtil.Speak(_managerNpc, "GENERIC_HI");
                    Notification.Show($"~b~Quan ly {_dressSite.Name}:~s~ {ReportText(_dressSite, s)}");
                }
                return true;
            }
            if (ModUtil.IsAlive(_lottery) && _lottery.Position.DistanceTo(player.Position) < 2.2f)
            {
                ModUtil.HelpText("~INPUT_CONTEXT~ Mua ve so ($20)");
                if (Game.IsControlJustPressed(GTA.Control.Context))
                {
                    if (!Pay(20, "mua ve so")) return true;
                    double r = Rng.NextDouble();
                    int win = r < 0.01 ? 5000 : r < 0.05 ? 500 : r < 0.2 ? 40 : 0;
                    ModUtil.Speak(_lottery, win > 0 ? "GENERIC_THANKS" : "GENERIC_WHATEVER");
                    if (win > 0) { Game.Player.Money += win; Notification.Show($"~g~Trung ve so ${win:N0}!"); }
                    else Notification.Show("Ve so: chuc ban may man lan sau.");
                }
                return true;
            }
            return false;
        }
    }
}
