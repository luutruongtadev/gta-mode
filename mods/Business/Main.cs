using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Menus;

namespace Business
{
    /// <summary>
    /// Kinh doanh: bạn là ông chủ. Ngành: cửa hàng tiện lợi, nhà hàng, bar / club, cho thuê nhà (người thuê là NPC có hồ sơ),
    /// xưởng xe ăn cắp (thợ là NPC). Tính toán kinh doanh trong Sim.cs (thuần, có test); file này lo phần trong game.
    ///  - Mua tận nơi: đứng ở quầy / cửa, nhấn E.
    ///  - F9: quản lý mọi cơ sở từ xa (giá, nhân viên, bảo vệ, nhập hàng, nâng cấp, chuyển khoản, bán, đặt lại vị trí).
    ///  - Mỗi ngày trong game: tính doanh thu / chi phí / rủi ro, báo cáo cuối ngày.
    /// </summary>
    public partial class Main : Script
    {
        internal const string ModName = "Business";

        private readonly Keys _menuKey;
        private readonly bool _showForSale;
        private readonly float _priceMult;
        private readonly bool _rivals;
        internal readonly bool TenantNpcs, ChopNpcs;

        internal List<SiteDef> SitesList;
        internal readonly Dictionary<string, BizState> Owned = new Dictionary<string, BizState>();
        private readonly Dictionary<string, Blip> _blips = new Dictionary<string, Blip>();
        private string _character;
        private int _lastDay = -1;
        internal readonly Random Rng = new Random();

        private readonly ObjectPool _pool = new ObjectPool();
        internal readonly NativeMenu Menu;

        private SiteDef _near;
        private int _nextNearCheck, _nextDayCheck, _nextSave;
        private readonly string _sitesPath;

        public Main()
        {
            _menuKey = Settings.GetValue("Keys", "Menu", Keys.F9);
            _showForSale = Settings.GetValue("General", "ShowForSaleBlips", true);
            _priceMult = Settings.GetValue("Economy", "PriceMultiplier", 1f);
            Rules.IncomeMultiplier = Settings.GetValue("Economy", "IncomeMultiplier", 1f);
            TenantNpcs = Settings.GetValue("NPC", "TenantNpcs", true);
            _rivals = Settings.GetValue("Economy", "Rivals", true);
            InitScenes();
            ChopNpcs = Settings.GetValue("NPC", "ChopShopNpcs", true);

            _sitesPath = Path.Combine(BaseDirectory, "Business.data.ini");
            SitesList = LoadSites();

            Menu = new NativeMenu("Doanh nghiep", "");
            _pool.Add(Menu);
            InitMenus();

            ModBus.RegisterOwnedCheck(IsOwnedAt);
            ModBus.RegisterBusinessCollectAll(CollectAllSafes);
            ModBus.RegisterPhoneApp("business", "Kinh doanh", unchecked((int)0xFF1E5AA8), PhoneItems);

            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) =>
            {
                SaveAll();
                SaveManager.Flush();
                DespawnTenants();
                DespawnChopCrew();
                CleanupScenes();
                foreach (Blip b in _blips.Values) if (b.Exists()) b.Delete();
                if (_marketBlip != null && _marketBlip.Exists()) _marketBlip.Delete();
                ModBus.UnregisterPhoneApp("business");
                Perf.SetSpawned(ModName, 0);
            };
        }

        // ------------------------------------------------------------------ dữ liệu

        private List<SiteDef> LoadSites()
        {
            List<SiteDef> list = Sites.Defaults();
            ScriptSettings ov = ScriptSettings.Load(_sitesPath);
            foreach (SiteDef d in list)
            {
                string v = ov.GetValue("Sites", d.Id, "");
                string[] p = v.Split(',');
                if (p.Length != 3) continue;
                if (float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) &&
                    float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y) &&
                    float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
                { d.X = x; d.Y = y; d.Z = z; }
            }
            foreach (SiteDef d in list) d.Price = (int)(d.Price * _priceMult);
            return list;
        }

        internal void MoveSite(SiteDef d, Vector3 p)
        {
            d.X = p.X; d.Y = p.Y; d.Z = p.Z;
            ScriptSettings ov = ScriptSettings.Load(_sitesPath);
            ov.SetValue("Sites", d.Id, string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0},{1:0.0},{2:0.0}", p.X, p.Y, p.Z));
            ov.Save();
            RefreshBlip(d);
            Notification.Show($"Da dat {d.Name} tai vi tri hien tai.");
        }

        private string Section => "Business." + _character;

        private void EnsureCharacter()
        {
            string who = Character.Current;
            if (who == _character) return;
            if (_character != null) SaveAll();
            _character = who;
            Owned.Clear();
            if (!int.TryParse(SaveManager.Get(Section, "_day", "-1"), out _lastDay)) _lastDay = -1; // file lưu hỏng -> bắt đầu lại ngày
            foreach (SiteDef d in SitesList)
            {
                string raw = SaveManager.Get(Section, d.Id, "");
                if (raw != "") Owned[d.Id] = BizCodec.Parse(d.Id, raw);
            }
            foreach (SiteDef d in SitesList) RefreshBlip(d);
            LoadChain();
        }

        internal void SaveAll()
        {
            if (_character == null) return;
            foreach (SiteDef d in SitesList)
                SaveManager.Set(Section, d.Id, Owned.TryGetValue(d.Id, out BizState s) ? BizCodec.Serialize(s) : "");
            SaveManager.Set(Section, "_day", _lastDay.ToString());
            SaveChain();
        }

        internal SiteDef Def(string id) => SitesList.First(d => d.Id == id);
        internal static Vector3 Pos(SiteDef d) => new Vector3(d.X, d.Y, d.Z);
        internal BizState StateOf(SiteDef d) => Owned.TryGetValue(d.Id, out BizState s) ? s : null;

        private bool IsOwnedAt(Vector3 pos)
        {
            foreach (var kv in Owned)
            {
                SiteDef d = Def(kv.Key);
                if ((d.Type == BizType.Store || d.Type == BizType.Restaurant) && Pos(d).DistanceTo(pos) < 15f) return true;
            }
            return false;
        }

        /// <summary>Ứng dụng "Kinh doanh" trong điện thoại F2: tổng quan + chuyển khoản tất cả két về ngân hàng.</summary>
        private List<Tuple<string, string, Action>> PhoneItems()
        {
            EnsureCharacter();
            var l = new List<Tuple<string, string, Action>>();
            int total = Owned.Values.Sum(s => Math.Max(0, s.Safe));
            l.Add(Tuple.Create($"{Owned.Count} co so - ket ${total:N0}", "F9 de quan ly chi tiet", (Action)null));
            WeekEvent ev = CityEconomy.EventOf(Today);
            l.Add(Tuple.Create($"Kinh te: {CityEconomy.CycleName(CityEconomy.Cycle(Today))}", ev == WeekEvent.None ? "Tuan nay khong co su kien" : $"{CityEconomy.EventName(ev)}: {CityEconomy.EventDesc(ev)}", (Action)null));
            if (total > 0)
                l.Add(Tuple.Create($"Chuyen khoan tat ca ve ngan hang", $"Phi {Rules.TransferFee * 100:0}% (can Economy)", (Action)(() =>
                {
                    int fee = (int)(total * Rules.TransferFee);
                    if (!ModBus.DepositToBank(total - fee)) { Notification.Show("~o~Can mod Economy de chuyen khoan."); return; }
                    foreach (BizState s in Owned.Values) if (s.Safe > 0) s.Safe = 0;
                    SaveAll();
                    Notification.Show($"~g~Da chuyen ${total - fee:N0}~s~ ve ngan hang (phi ${fee:N0}).");
                })));
            int offers = 0;
            foreach (Contract c in Contracts) if (!c.Accepted) offers++;
            if (offers > 0) l.Add(Tuple.Create($"{offers} loi moi hop dong si", "Nhan trong F9 > Hop dong si", (Action)null));
            foreach (SiteDef d in SitesList)
            {
                if (!Owned.TryGetValue(d.Id, out BizState s)) continue;
                List<string> al = Alerts(d, s);
                l.Add(Tuple.Create((al.Count > 0 ? "! " : "") + d.Name, al.Count > 0 ? al[0] : $"Ket ${s.Safe:N0} - {StatusLine(d, s)}", (Action)null));
            }
            return l;
        }

        private int CollectAllSafes()
        {
            EnsureCharacter();
            int total = 0;
            foreach (BizState s in Owned.Values)
            {
                if (s.Safe <= 0) continue;
                total += s.Safe;
                s.Safe = 0;
            }
            Game.Player.Money += total;
            SaveAll();
            SaveManager.Flush();
            return total;
        }

        // ------------------------------------------------------------------ tiền

        /// <summary>Trả tiền: ngân hàng (Economy) trước, không đủ / không cài thì tiền mặt.</summary>
        internal bool Pay(int amount, string what)
        {
            if (amount <= 0) return true;
            bool? bank = ModBus.TryPayFromBank(amount);
            if (bank == true) return true;
            if (Game.Player.Money >= amount) { Game.Player.Money -= amount; return true; }
            Notification.Show($"~r~Khong du tien~s~ de {what} (${amount:N0}).");
            return false;
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            _pool.Process();
            EnsureCharacter();
            Ped player = ModUtil.PlayerPed;
            bool paused = ModUtil.ShouldPause() || player.IsDead;

            if (!paused && ModUtil.Every(ref _nextDayCheck, 2000)) CheckNewDay();
            if (ModUtil.Every(ref _nextSave, 1000)) SaveManager.Tick();

            if (paused) { DespawnTenants(); DespawnChopCrew(); if (!Cutscene.IsPlaying) CleanupScenes(); return; }

            UpdateTenants(player);
            UpdateChopShop(player);
            UpdateScenes(player);
            if (_pool.AreAnyVisible) return;
            if (RunQueuedCutscene()) return;

            if (ModUtil.Every(ref _nextNearCheck, 300))
            {
                _near = null;
                if (!player.IsInVehicle())
                    foreach (SiteDef d in SitesList)
                        if (Pos(d).DistanceTo(player.Position) < 3f) { _near = d; break; }
            }

            if (SceneInteraction(player) || TenantInteraction(player) || ChopInteraction(player) || MarketInteraction(player)) return;

            if (_near != null)
            {
                BizState s = StateOf(_near);
                ModUtil.HelpText(s == null
                    ? $"~INPUT_CONTEXT~ Xem {_near.Name} (dang ban ${_near.Price:N0})"
                    : $"~INPUT_CONTEXT~ Quan ly {_near.Name} (ket ${s.Safe:N0})");
                if (Game.IsControlJustPressed(GTA.Control.Context)) OpenSite(_near, onSite: true);
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _menuKey) return;
            if (_pool.AreAnyVisible) { _pool.HideAll(); return; }
            OpenHub();
        }

        // ------------------------------------------------------------------ ngày mới

        private static int DayNumber(DateTime d) => (int)(d.Date - new DateTime(2000, 1, 1)).TotalDays;

        private void CheckNewDay()
        {
            DateTime now = World.CurrentDate;
            int today = DayNumber(now);
            if (_lastDay < 0) { _lastDay = today; SaveAll(); return; }
            if (today <= _lastDay) return;

            int days = Math.Min(Rules.MaxCatchUpDays, today - _lastDay);
            int revenue = 0, costs = 0, loss = 0;
            var notes = new List<string>();
            for (int i = days - 1; i >= 0; i--)
            {
                int dayNo = today - i;
                int dow = (int)now.AddDays(-i).DayOfWeek;
                foreach (var kv in Owned)
                {
                    SiteDef d = Def(kv.Key);
                    DayReport r = Sim.SimulateDay(d, kv.Value, dayNo, dow, Rng, MarketFor(d, dayNo));
                    revenue += r.Revenue; costs += r.Costs + r.Tax; loss += r.Loss;
                    foreach (string n in r.Notes)
                        if (n != "Dong cua" && !n.StartsWith("Tu nhap") && !n.StartsWith("Thu hoach")) notes.Add($"{d.Name}: {n}");
                }
                ChainReport cr = ChainDay(dayNo);
                revenue += cr.ContractRevenue; costs += cr.TransportCost + cr.Penalty;
                notes.AddRange(cr.Notes);
            }
            _lastDay = today;
            SaveAll();
            AnnounceMarket(today);
            DailyWeather(today);

            if (Owned.Count == 0) return;
            int profit = revenue - costs - loss;
            Notification.Show($"~b~Bao cao kinh doanh~s~ ({days} ngay)~n~Doanh thu ~g~${revenue:N0}~s~, chi phi ~r~${costs:N0}~s~" +
                              (loss > 0 ? $", thiet hai ~r~${loss:N0}~s~" : "") +
                              $"~n~{(profit >= 0 ? "~g~Lai" : "~r~Lo")} ${Math.Abs(profit):N0}~s~. Tien nam trong ket tung co so.");
            foreach (string n in notes.Take(4)) Notification.Show("~o~" + n);
            if (notes.Count > 4) Notification.Show($"... va {notes.Count - 4} su kien khac (xem F9).");
        }

        // ------------------------------------------------------------------ thị trường

        /// <summary>Bối cảnh thị trường của một cơ sở: chu kỳ, sự kiện tuần, cơ sở cùng ngành gần đó, chiết khấu chuỗi.</summary>
        internal Market MarketFor(SiteDef d, int dayNo)
        {
            var m = new Market { Cycle = CityEconomy.Cycle(dayNo), Event = CityEconomy.EventOf(dayNo), TaxDay = dayNo % 7 == 0, RivalsAllowed = _rivals, Prices = Prices };
            int sameType = 0, nearby = 0;
            bool ownStore = false;
            foreach (string id in Owned.Keys)
            {
                SiteDef o = Def(id);
                if (o.Type == BizType.Store) ownStore = true;
                if (o.Type != d.Type) continue;
                sameType++;
                if (o != d && Pos(o).DistanceTo(Pos(d)) < 800f) nearby++;
            }
            m.SameTypeNearby = nearby;
            m.Discount = (sameType >= 3 ? 0.1f : 0f) + ((d.Type == BizType.Restaurant || d.Type == BizType.Bar) && ownStore ? 0.1f : 0f);
            return m;
        }

        internal int Today => _lastDay < 0 ? DayNumber(World.CurrentDate) : _lastDay;

        private void AnnounceMarket(int today)
        {
            int key = (int)CityEconomy.Cycle(today) * 100 + (int)CityEconomy.EventOf(today);
            int.TryParse(SaveManager.Get(Section, "_market", "-1"), out int last);
            if (key == last) return;
            SaveManager.Set(Section, "_market", key.ToString());
            if (last < 0) return;
            CycleKind c = CityEconomy.Cycle(today);
            WeekEvent ev = CityEconomy.EventOf(today);
            string text = $"Kinh te thanh pho: {CityEconomy.CycleName(c)}" + (c == CycleKind.Boom ? " (khach +15%)" : c == CycleKind.Recession ? " (khach -15%)" : "") +
                          (ev != WeekEvent.None ? $". Tuan nay: {CityEconomy.EventName(ev)} - {CityEconomy.EventDesc(ev)}." : ".");
            ModBus.PhoneMessage("Weazel News", text);
        }

        // ------------------------------------------------------------------ bản đồ

        internal void RefreshBlip(SiteDef d)
        {
            if (_blips.TryGetValue(d.Id, out Blip old) && old.Exists()) old.Delete();
            _blips.Remove(d.Id);
            bool owned = Owned.ContainsKey(d.Id);
            if (!owned && !_showForSale) return;

            Blip b = World.CreateBlip(Pos(d));
            b.Sprite = owned ? BlipSprite.Business : BlipSprite.BusinessForSale;
            b.Color = owned ? BlipColor.Blue : BlipColor.Green;
            b.Scale = owned ? 0.85f : 0.6f;
            b.IsShortRange = !owned;
            b.Name = owned ? d.Name : $"Dang ban: {d.Name}";
            _blips[d.Id] = b;
        }
    }
}
