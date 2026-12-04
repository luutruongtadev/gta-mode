using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Elements;
using LemonUI.Menus;

namespace Valuables
{
    /// <summary>
    /// Đồ quý & chợ đen:
    ///  - Đồ quý (kim cương, vàng, trang sức, đồng hồ, điện thoại, laptop, tranh, tượng) nằm trong kho đồ chung; rơi ra thành vật thể
    ///    thật dưới đất, nhặt bằng E (GtaMods.Core.WorldItems).
    ///  - Nguồn: lục soát người (chĩa súng hoặc xác), két ngân hàng (BankRobbery), con nợ (Jobs), tủ kính Vangelico (Heist.cs),
    ///    két sắt / đồ trong sân nhà giàu ban đêm (Burglary.cs).
    ///  - Bán: tiệm cầm đồ (có NPC chủ tiệm), tiệm vàng Vangelico (chỉ đồ sạch), tay buôn chợ đen (hẹn qua điện thoại, gặp ban đêm, có xe tải).
    ///  - Đồ "nóng" 2 ngày trong game sau khi cướp: tiệm cầm đồ trả rẻ và có thể báo cảnh sát, tiệm vàng không nhận.
    /// </summary>
    public partial class Main : Script
    {
        private const string ModName = "Valuables", Section = "Valuables";

        internal sealed class Place
        {
            public string Id, Name;
            public Vector3 Pos;
        }

        private readonly List<Place> _pawns = new List<Place>
        {
            new Place { Id = "pawn_strawberry", Name = "Tiem cam do Strawberry", Pos = new Vector3(182.7f, -1319.6f, 29.3f) },
            new Place { Id = "pawn_vespucci", Name = "Tiem cam do Vespucci", Pos = new Vector3(-1205.0f, -785.0f, 17.0f) },
            new Place { Id = "pawn_sandy", Name = "Tiem cam do Sandy Shores", Pos = new Vector3(1708.3f, 3594.7f, 35.4f) },
            new Place { Id = "pawn_paleto", Name = "Tiem cam do Paleto", Pos = new Vector3(-147.5f, 6306.0f, 31.5f) },
        };

        private readonly List<Place> _meetSpots = new List<Place>
        {
            new Place { Id = "meet_docks", Name = "Ben cang", Pos = new Vector3(1201.0f, -3110.0f, 5.8f) },
            new Place { Id = "meet_rancho", Name = "Gam cau Rancho", Pos = new Vector3(196.0f, -2016.0f, 18.3f) },
            new Place { Id = "meet_cypress", Name = "Kho hang Cypress Flats", Pos = new Vector3(893.0f, -2340.0f, 30.5f) },
            new Place { Id = "meet_lapuerta", Name = "Bai dat La Puerta", Pos = new Vector3(-469.0f, -1715.0f, 18.7f) },
            new Place { Id = "meet_airport", Name = "Rao san bay", Pos = new Vector3(-1135.0f, -1985.0f, 13.2f) },
            new Place { Id = "meet_sandy", Name = "Bai phe lieu Sandy", Pos = new Vector3(2353.0f, 3137.0f, 48.2f) },
        };

        private static readonly HashSet<int> RichModels = new HashSet<int>();
        private static readonly string[] RichNames =
        {
            "a_m_y_bevhills_01", "a_m_y_bevhills_02", "a_f_y_bevhills_01", "a_f_y_bevhills_02", "a_f_y_bevhills_03", "a_f_y_bevhills_04",
            "a_m_m_bevhills_01", "a_m_m_bevhills_02", "a_f_m_bevhills_01", "a_f_m_bevhills_02", "a_m_y_business_01", "a_m_y_business_02",
            "a_m_y_business_03", "a_f_y_business_01", "a_f_y_business_02", "a_f_y_business_03", "a_f_y_business_04", "a_m_m_business_01",
            "a_m_y_golfer_01", "a_f_y_golfer_01", "a_m_m_golfer_01", "a_m_y_vinewood_01", "a_m_y_vinewood_02", "a_m_y_vinewood_03",
            "a_f_y_vinewood_01", "a_f_y_vinewood_02", "a_f_y_vinewood_03", "a_f_y_vinewood_04", "a_m_m_tennis_01", "a_f_y_tennis_01",
        };

        internal readonly Random Rng = new Random();
        private readonly ObjectPool _pool = new ObjectPool();
        private readonly NativeMenu _sell;
        private readonly Dictionary<string, Blip> _blips = new Dictionary<string, Blip>();
        private readonly HashSet<int> _searched = new HashSet<int>();
        private int _nextScan, _searchUntil;
        private Ped _searchTarget, _candidate;
        private bool _candidateDead;

        // Chủ tiệm cầm đồ
        private Place _nearPawn;
        private Ped _pawnBroker;

        public Main()
        {
            foreach (string n in RichNames) RichModels.Add(Game.GenerateHash(n));
            foreach (ValuableDef d in ValuableRules.All)
                Inventory.Register(new ItemDef { Id = d.Id, Name = d.Name, Category = ItemCategory.Loot, Weight = d.Weight, Stackable = false, Model = d.Model });

            LoadPlaces();
            _sell = new NativeMenu("Cho den", "Ban do")
            {
                Banner = new ScaledRectangle(PointF.Empty, SizeF.Empty) { Color = Color.FromArgb(255, 110, 85, 20) },
            };
            _pool.Add(_sell);

            WorldItems.SpawnLoot = SpawnLoot;
            ModBus.SetFlag(ModName, true);
            ModBus.RegisterPhoneApp("blackmarket", "Cho den", unchecked((int)0xFF6E5514), PhoneItems);
            InitHeist();
            InitBurglary();

            Tick += Perf.Wrap(this, ModName, OnTick);
            Aborted += (s, e) =>
            {
                WorldItems.SpawnLoot = null;
                WorldItems.Shutdown();
                ModBus.SetFlag(ModName, false);
                ModBus.UnregisterPhoneApp("blackmarket");
                foreach (Blip b in _blips.Values) if (b.Exists()) b.Delete();
                Release(_pawnBroker);
                EndMeet(false);
                CleanupHeist();
                CleanupBurglary();
                SaveManager.Flush();
            };
        }

        // ------------------------------------------------------------------ tiện ích

        internal static long GameMinute() => (long)(World.CurrentDate - new DateTime(2000, 1, 1)).TotalMinutes;
        internal static int DayNumber() => (int)(World.CurrentDate.Date - new DateTime(2000, 1, 1)).TotalDays;

        internal static bool IsHot(ItemStack s) =>
            s.Data.TryGetValue("hot", out string h) && long.TryParse(h, NumberStyles.Integer, CultureInfo.InvariantCulture, out long until) && until > GameMinute();

        internal static void Release(Entity e)
        {
            if (e == null || !e.Exists()) return;
            if (!e.IsOnScreen) e.Delete(); else e.MarkAsNoLongerNeeded();
        }

        internal static Container Bag() => WorldItems.PlayerContainer();

        /// <summary>Tạo một món đồ quý (giá ngẫu nhiên, có thể "nóng") và đặt xuống đất.</summary>
        internal void Drop(string id, Vector3 pos, bool hot)
        {
            ValuableDef d = ValuableRules.ById(id);
            if (d == null) return;
            var data = new Dictionary<string, string>
            {
                ["value"] = ValuableRules.RollValue(d, Rng).ToString(CultureInfo.InvariantCulture),
            };
            if (hot) data["hot"] = (GameMinute() + ValuableRules.HotMinutes).ToString(CultureInfo.InvariantCulture);
            Vector3 jitter = new Vector3((float)(Rng.NextDouble() - 0.5) * 0.9f, (float)(Rng.NextDouble() - 0.5) * 0.9f, 0f);
            WorldItems.Spawn(id, pos + jitter, data);
        }

        /// <summary>Rải đồ theo bảng (gọi từ mod khác qua WorldItems.SpawnLoot).</summary>
        private void SpawnLoot(string table, Vector3 pos)
        {
            foreach (string id in ValuableRules.Loot(table, Rng)) Drop(id, pos, hot: true);
        }

        // ------------------------------------------------------------------ vị trí (đặt lại được trong game)

        private IEnumerable<Place> AllPlaces()
        {
            foreach (Place p in _pawns) yield return p;
            foreach (Place p in _meetSpots) yield return p;
            foreach (Place p in _houses) yield return p;
            yield return _vangelico;
        }

        private void LoadPlaces()
        {
            foreach (Place p in AllPlaces())
            {
                string v = SaveManager.Get(Section, "pos." + p.Id, "");
                string[] f = v.Split(',');
                if (f.Length == 3 && float.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                    float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                    float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z))
                    p.Pos = new Vector3(x, y, z);
            }
            foreach (Place p in _pawns) MakeBlip(p, (BlipSprite)431, BlipColor.Yellow, "Tiem cam do (ban do quy)");
        }

        private void MakeBlip(Place p, BlipSprite sprite, BlipColor color, string name)
        {
            if (_blips.TryGetValue(p.Id, out Blip old) && old.Exists()) old.Delete();
            Blip b = World.CreateBlip(p.Pos);
            b.Sprite = sprite;
            b.Color = color;
            b.IsShortRange = true;
            b.Name = name;
            _blips[p.Id] = b;
        }

        private void MoveNearestPlace()
        {
            Ped player = ModUtil.PlayerPed;
            Place best = null;
            float bestDist = 250f;
            foreach (Place p in AllPlaces())
            {
                float dd = p.Pos.DistanceTo(player.Position);
                if (dd < bestDist) { bestDist = dd; best = p; }
            }
            if (best == null) { Notification.Show("Khong co dia diem nao trong 250m."); return; }
            best.Pos = player.Position;
            SaveManager.Set(Section, "pos." + best.Id, string.Format(CultureInfo.InvariantCulture, "{0:0.0},{1:0.0},{2:0.0}", best.Pos.X, best.Pos.Y, best.Pos.Z));
            if (_blips.ContainsKey(best.Id)) MakeBlip(best, (BlipSprite)431, BlipColor.Yellow, "Tiem cam do (ban do quy)");
            Notification.Show($"~g~Da dat {best.Name}~s~ tai cho ban dang dung.");
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            _pool.Process();
            SaveManager.Tick();
            WorldItems.Update();
            Ped player = ModUtil.PlayerPed;
            if (player.IsDead || ModUtil.ShouldPause()) { if (_searchTarget != null) EndSearch(false); return; }

            PublishFocusHints(player);
            UpdateHeist(player);
            UpdateBurglary(player);
            UpdateMeet(player);
            if (_pool.AreAnyVisible) return;

            if (_searchTarget != null) { UpdateSearch(player); return; }
            if (ModUtil.Every(ref _nextScan, 250)) Scan(player);

            if (HeistInteraction(player) || BurglaryInteraction(player) || MeetInteraction(player)) return;

            // Lục soát người: chĩa súng vào người sống, hoặc đứng cạnh xác
            if (_candidate != null && ModUtil.IsAlive(_candidate) == !_candidateDead && !player.IsInVehicle())
            {
                ModUtil.HelpText(_candidateDead ? "~INPUT_CONTEXT~ Luc soat xac" : "~INPUT_CONTEXT~ Luc soat nguoi nay (dang chia sung)");
                if (Game.IsControlJustPressed(GTA.Control.Context)) StartSearch(player, _candidate, _candidateDead);
                return;
            }

            // Tiệm cầm đồ
            if (_nearPawn != null && !player.IsInVehicle() && _nearPawn.Pos.DistanceTo(player.Position) < 3f)
            {
                ModUtil.HelpText($"~INPUT_CONTEXT~ Ban do quy cho {_nearPawn.Name}");
                if (Game.IsControlJustPressed(GTA.Control.Context)) OpenSell(Buyer.Pawn, _nearPawn.Name, _pawnBroker);
            }
        }

        private void Scan(Ped player)
        {
            // Chủ tiệm cầm đồ đứng ở cửa khi bạn tới gần
            Place pawn = null;
            foreach (Place p in _pawns) if (p.Pos.DistanceTo(player.Position) < 60f) { pawn = p; break; }
            if (pawn != _nearPawn) { Release(_pawnBroker); _pawnBroker = null; _nearPawn = pawn; }
            if (_nearPawn != null && !ModUtil.IsAlive(_pawnBroker) && Perf.TryReserveSpawn(1))
            {
                _pawnBroker = ModUtil.SpawnPed("a_m_m_eastsa_02", _nearPawn.Pos + new Vector3(0, 1.2f, 0), 0f);
                if (_pawnBroker != null)
                {
                    _pawnBroker.IsPersistent = true;
                    _pawnBroker.BlockPermanentEvents = true;
                    _pawnBroker.Heading = (player.Position - _pawnBroker.Position).ToHeading();
                    _pawnBroker.Task.StartScenario("WORLD_HUMAN_STAND_IMPATIENT", _pawnBroker.Heading);
                }
            }

            // Người có thể lục soát
            _candidate = null;
            if (player.IsInVehicle()) return;
            foreach (Ped p in SharedScan.Peds(4f))
            {
                if (p == null || !p.Exists() || p == player || !p.IsHuman || _searched.Contains(p.Handle) || p == _pawnBroker) continue;
                if (Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY, p) && !p.IsDead) continue;
                float dist = p.Position.DistanceTo(player.Position);
                if (p.IsDead && dist < 1.8f) { _candidate = p; _candidateDead = true; return; }
                if (!p.IsDead && dist < 2.8f && player.Weapons.Current.Hash != WeaponHash.Unarmed && Game.Player.IsTargeting(p))
                { _candidate = p; _candidateDead = false; return; }
            }
            if (_searched.Count > 300) _searched.Clear();
        }

        // ------------------------------------------------------------------ gợi ý cho chế độ Tập trung (mod Focus)

        private readonly List<FocusHint> _hints = new List<FocusHint>();
        private int _nextHints;

        private void PublishFocusHints(Ped player)
        {
            if (!FocusHints.Active || !ModUtil.Every(ref _nextHints, 500)) return;
            _hints.Clear();
            if (HeistOpen && _vangelico.Pos.DistanceTo(player.Position) < 80f)
                for (int i = 0; i < Cases.Length; i++) if (!_smashed[i]) _hints.Add(new FocusHint { Pos = Cases[i] + new Vector3(0, 0, 1f), Kind = HintKind.Loot, Label = "Tu kinh" });
            if (_safe != null && _safe.Exists() && !_safeOpen) _hints.Add(new FocusHint { Entity = _safe, Kind = HintKind.Loot, Label = "Ket sat" });
            if (ModUtil.IsAlive(_owner)) _hints.Add(new FocusHint { Entity = _owner, Kind = HintKind.Enemy, Label = "Chu nha" });
            FocusHints.Publish(ModName, _hints);
        }

                // ------------------------------------------------------------------ lục soát

        private void StartSearch(Ped player, Ped target, bool dead)
        {
            _searchTarget = target;
            _searchUntil = Game.GameTime + 2800;
            _searched.Add(target.Handle);
            if (!dead)
            {
                target.Task.ClearAll();
                target.Task.HandsUp(6000);
                ModUtil.Speak(target, "GENERIC_FRIGHTENED_HIGH");
            }
            player.Heading = (target.Position - player.Position).ToHeading();
            if (dead && ModUtil.RequestAnimDict("amb@medic@standing@kneel@base", 500))
                player.Task.PlayAnimation("amb@medic@standing@kneel@base", "base", 8f, 2800, AnimationFlags.Loop);
            else if (ModUtil.RequestAnimDict("mp_common", 300))
                player.Task.PlayAnimation("mp_common", "givetake1_a", 8f, 2800, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
        }

        private void UpdateSearch(Ped player)
        {
            ProgressUI.Bar("DANG LUC SOAT", 1f - (_searchUntil - Game.GameTime) / 2800f);
            if (_searchTarget == null || !_searchTarget.Exists() || player.Position.DistanceTo(_searchTarget.Position) > 4f) { EndSearch(false); return; }
            if (Game.GameTime >= _searchUntil) EndSearch(true);
        }

        private void EndSearch(bool done)
        {
            Ped t = _searchTarget;
            _searchTarget = null;
            if (!done || t == null || !t.Exists()) return;
            bool dead = t.IsDead;
            bool rich = WorldTypes.IsRich(t);
            List<string> loot = ValuableRules.Loot(rich ? "rich" : "person", Rng);
            Vector3 at = t.Position + t.ForwardVector * 0.6f;
            foreach (string id in loot) Drop(id, at, hot: true);
            if (loot.Count == 0) Notification.Show("Khong co gi dang gia.");
            else Notification.Show($"Do roi ra dat: {loot.Count} mon. Nhan ~b~E~s~ de nhat.");
            if (!dead)
            {
                ModBus.ReportCrime("Cuop do nguoi di duong", 1, t.Position, false);
                t.Task.ClearAll();
                t.Task.FleeFrom(ModUtil.PlayerPed);
            }
        }

        // ------------------------------------------------------------------ bán đồ

        private Buyer _sellBuyer;
        private Ped _sellNpc;

        internal void OpenSell(Buyer buyer, string title, Ped npc)
        {
            _sellBuyer = buyer;
            _sellNpc = npc;
            if (ModUtil.IsAlive(npc)) { npc.Task.ClearAll(); npc.Task.TurnTo(ModUtil.PlayerPed, 1500); ModUtil.Speak(npc, "GENERIC_HI"); }
            BuildSell(title);
            _sell.Visible = true;
        }

        private void BuildSell(string title)
        {
            Container bag = Bag();
            int day = DayNumber();
            _sell.Clear();
            _sell.BannerText.Text = ValuableRules.BuyerName(_sellBuyer);
            _sell.Name = title;
            var items = new List<ItemStack>();
            int total = 0;
            foreach (ItemStack s in bag.Items)
            {
                ValuableDef d = ValuableRules.ById(s.Id);
                if (d == null) continue;
                int offer = ValuableRules.Offer(_sellBuyer, d, Inventory.ValueOf(s), IsHot(s), day);
                if (offer > 0) { items.Add(s); total += offer; }
            }
            string note = _sellBuyer == Buyer.Pawn ? "Tiem cam do tra 45% gia tri. Do NONG: tra it hon va chu tiem co the bao canh sat."
                        : _sellBuyer == Buyer.Fence ? "Tay buon tra 68% gia tri, nhan ca do nong."
                        : "Tiem vang tra 90%, chi nhan trang suc, vang, kim cuong, dong ho SACH (khong nong).";
            var all = new NativeItem($"Ban tat ca ({items.Count} mon)", note) { AltTitle = $"${total:N0}", Enabled = items.Count > 0 };
            all.Activated += (o, e) => SellItems(items, title);
            _sell.Add(all);
            _sell.Add(new NativeSeparatorItem("Tung mon"));
            foreach (ItemStack s in bag.Items)
            {
                ValuableDef d = ValuableRules.ById(s.Id);
                if (d == null) continue;
                bool hot = IsHot(s);
                int offer = ValuableRules.Offer(_sellBuyer, d, Inventory.ValueOf(s), hot, day);
                ItemStack stack = s;
                var it = new NativeItem((hot ? "~r~[nong]~s~ " : "") + Inventory.DisplayName(s), $"Gia tri ~${Inventory.ValueOf(s):N0}. {(offer > 0 ? "" : "Noi nay khong mua mon nay.")}")
                { AltTitle = offer > 0 ? $"${offer:N0}" : "Khong mua", Enabled = offer > 0 };
                it.Activated += (o, e) => SellItems(new List<ItemStack> { stack }, title);
                _sell.Add(it);
            }
            if (items.Count == 0 && _sell.Items.Count <= 2) _sell.Add(new NativeItem("(Khong co do quy nao ban duoc)", "Luc soat nguoi, cuop tiem trang suc, ket ngan hang, dot nhap nha giau..."));
        }

        private void SellItems(List<ItemStack> stacks, string title)
        {
            Container bag = Bag();
            int day = DayNumber(), money = 0;
            bool anyHot = false;
            foreach (ItemStack s in stacks)
            {
                ValuableDef d = ValuableRules.ById(s.Id);
                bool hot = IsHot(s);
                int offer = ValuableRules.Offer(_sellBuyer, d, Inventory.ValueOf(s), hot, day);
                if (offer <= 0 || !Inventory.RemoveStack(bag, s)) continue;
                money += offer;
                anyHot |= hot;
            }
            if (money <= 0) return;
            if (ModUtil.IsAlive(_sellNpc) && ModUtil.RequestAnimDict("mp_common", 300))
            {
                _sellNpc.Task.PlayAnimation("mp_common", "givetake1_b", 8f, 1500, AnimationFlags.None);
                ModUtil.PlayerPed.Task.PlayAnimation("mp_common", "givetake1_a", 8f, 1500, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
            }

            if (_sellBuyer == Buyer.Fence && _meetOutcome == FenceOutcome.Sting)
            {
                // Cảnh sát chìm: mất hàng, không có tiền, bị truy nã
                _sell.Visible = false;
                Notification.Show("~r~Tay buon la CANH SAT CHIM!~s~ Hang bi tich thu.");
                ModBus.ReportCrime("Tieu thu hang an cap (canh sat chim)", 2, ModUtil.PlayerPed.Position, true);
                EndMeet(true);
                return;
            }

            Game.Player.Money += money;
            Notification.Show($"~g~Ban duoc ${money:N0}~s~ (tien mat).");
            if (_sellBuyer == Buyer.Pawn && anyHot && Rng.NextDouble() < ValuableRules.PawnReportChance)
            {
                ModBus.ReportCrime("Ban do an cap o tiem cam do", 1, ModUtil.PlayerPed.Position, false);
                Notification.Show("~o~Chu tiem nhin ban dang ngo... co the da goi cho canh sat.");
            }
            BuildSell(title);
        }

        // ------------------------------------------------------------------ ứng dụng "Chợ đen"

        private List<Tuple<string, string, Action>> PhoneItems()
        {
            Container bag = Bag();
            int count = 0, value = 0, hot = 0;
            foreach (ItemStack s in bag.Items) if (ValuableRules.ById(s.Id) != null) { count++; value += Inventory.ValueOf(s); if (IsHot(s)) hot++; }
            float pc = ValuableRules.PreciousCycle(DayNumber());
            int hour = World.CurrentTimeOfDay.Hours;
            var l = new List<Tuple<string, string, Action>>
            {
                Tuple.Create($"Trong tui: {count} mon do quy", count > 0 ? $"Gia tri ~${value:N0}" + (hot > 0 ? $", {hot} mon dang NONG" : "") : "Chua co", (Action)null),
                Tuple.Create("Gia vang / kim cuong", pc > 1 ? "Dang cao (+15%, kinh te suy thoai)" : pc < 1 ? "Hoi thap (-5%)" : "Binh thuong", (Action)null),
                Tuple.Create(_meet != null ? $"Dang hen: {_meet.Name}" : "Hen gap tay buon", _meet != null ? "Toi diem hen (da danh dau tren ban do)" :
                    (hour >= 20 || hour < 5) ? "68% gia tri, nhan do nong. Rui ro: canh sat chim, bi cuop" : "Tay buon chi gap ban dem (20h - 5h)",
                    (Action)(() => { if (_meet == null) StartMeet(); else World.WaypointPosition = _meet.Pos; })),
                Tuple.Create("Tiem cam do gan nhat", "45% gia tri, mo ca ngay", (Action)(() => WaypointNearest(_pawns))),
                Tuple.Create("Tiem vang Vangelico", "90% gia tri, chi do sach", (Action)(() => { World.WaypointPosition = _vangelico.Pos; Notification.Show("Da dat diem den: Vangelico."); })),
            };
            int h = World.CurrentTimeOfDay.Hours;
            if (h >= 22 || h < 5) l.Add(Tuple.Create("Nha giau gan nhat (dot nhap)", "Chi ban dem. Lang le: chay, ban sung lam chu nha thuc giac", (Action)(() => WaypointNearest(_houses))));
            l.Add(Tuple.Create("Dat lai vi tri dia diem gan nhat", "Dung dung cho (cua tiem, diem hen, cong nha...) roi chon", (Action)MoveNearestPlace));
            return l;
        }

        private static void WaypointNearest(List<Place> places)
        {
            Ped player = ModUtil.PlayerPed;
            Place best = null;
            foreach (Place p in places) if (best == null || p.Pos.DistanceTo(player.Position) < best.Pos.DistanceTo(player.Position)) best = p;
            if (best == null) return;
            World.WaypointPosition = best.Pos;
            Notification.Show($"Da dat diem den: {best.Name}.");
        }
    }
}
