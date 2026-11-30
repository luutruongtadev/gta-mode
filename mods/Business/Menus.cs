using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GTA;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;
using LemonUI.Elements;
using LemonUI.Menus;
using CoreInv = GtaMods.Core.Inventory;

namespace Business
{
    /// <summary>
    /// Menu F9 "Doanh nghiep" – trung tâm điều khiển:
    ///   Trang chủ: Tổng quan (việc cần xử lý) · Cơ sở của tôi · Chuỗi cung ứng · Hợp đồng sỉ · Thị trường · Mua cơ sở · Thu tiền · Công cụ
    ///   Mỗi cơ sở: tình trạng + việc khẩn -> Vận hành / Chiến lược / Kho hàng / Nâng cấp / Tài chính / Xe chở hàng / Báo cáo.
    /// Mỗi menu tự dựng lại khi mở (luôn có số liệu mới), giữ vị trí con trỏ; Backspace quay lại menu trước.
    /// </summary>
    public partial class Main
    {
        private static readonly string[] PriceNames = { "Thap", "Vua", "Cao" };
        private static readonly Color Brand = Color.FromArgb(255, 18, 92, 150);

        private NativeMenu _hub, _dash, _sitesMenu, _site, _ops, _strategy, _goodsMenu, _perksMenu, _finance, _cargoMenu,
                           _supply, _routesMenu, _contractsMenu, _marketMenu, _shop, _tools;
        private readonly Dictionary<NativeMenu, Action<NativeMenu>> _builders = new Dictionary<NativeMenu, Action<NativeMenu>>();
        private SiteDef _cur;
        private bool _curOnSite;
        private int _sellConfirm;

        // ------------------------------------------------------------------ khung menu

        private NativeMenu NewMenu(string subtitle, Action<NativeMenu> build)
        {
            var m = new NativeMenu("Doanh nghiep", subtitle)
            {
                Banner = new ScaledRectangle(PointF.Empty, SizeF.Empty) { Color = Brand },
                MaxItems = 12,
            };
            _pool.Add(m);
            if (build != null)
            {
                _builders[m] = build;
                m.Shown += (o, e) => Rebuild(m);
            }
            return m;
        }

        /// <summary>Dựng lại nội dung menu, giữ vị trí con trỏ.</summary>
        private void Rebuild(NativeMenu m)
        {
            if (!_builders.TryGetValue(m, out Action<NativeMenu> build)) return;
            int idx = m.SelectedIndex;
            m.Clear();
            build(m);
            if (m.Items.Count > 0) m.SelectedIndex = Math.Max(0, Math.Min(m.Items.Count - 1, idx));
        }

        private void Open(NativeMenu target, NativeMenu parent)
        {
            target.Parent = parent;
            _pool.HideAll();
            target.Visible = true;
        }

        /// <summary>Mục mở menu con (dựng lại khi mở).</summary>
        private NativeItem Link(NativeMenu m, string title, string desc, NativeMenu target, string alt = "", Action before = null)
        {
            var item = new NativeItem(title, desc) { AltTitle = alt + "  >" };
            item.Activated += (o, e) => { before?.Invoke(); Open(target, m); };
            m.Add(item);
            return item;
        }

        private static NativeItem Info(NativeMenu m, string title, string desc, string alt = "")
        {
            var item = new NativeItem(title, desc) { AltTitle = alt };
            m.Add(item);
            return item;
        }

        private static NativeItem Action(NativeMenu m, string title, string desc, string alt, Action act, bool enabled = true)
        {
            var item = new NativeItem(title, desc) { AltTitle = alt, Enabled = enabled };
            item.Activated += (o, e) => act();
            m.Add(item);
            return item;
        }

        private void Refresh()
        {
            foreach (NativeMenu m in _builders.Keys) if (m.Visible) Rebuild(m);
        }

        private void InitMenus()
        {
            _hub = NewMenu("Trung tam dieu khien", BuildHub);
            _dash = NewMenu("Tong quan", BuildDashboard);
            _sitesMenu = NewMenu("Co so cua toi", BuildSites);
            _site = NewMenu("Co so", BuildSite);
            _ops = NewMenu("Van hanh", BuildOps);
            _strategy = NewMenu("Chien luoc", BuildStrategy);
            _goodsMenu = NewMenu("Kho hang", BuildGoods);
            _perksMenu = NewMenu("Nang cap", BuildPerks);
            _finance = NewMenu("Tai chinh", BuildFinance);
            _cargoMenu = NewMenu("Xe cho hang", BuildCargo);
            _supply = NewMenu("Chuoi cung ung", BuildSupply);
            _routesMenu = NewMenu("Tuyen xe", BuildRoutes);
            _contractsMenu = NewMenu("Hop dong si", BuildContracts);
            _marketMenu = NewMenu("Thi truong", BuildMarket);
            _shop = NewMenu("Mua co so moi", BuildShop);
            _tools = NewMenu("Cong cu", BuildTools);
            Menu.Banner = new ScaledRectangle(PointF.Empty, SizeF.Empty) { Color = Brand };
        }

        private void OpenHub()
        {
            EnsureCharacter();
            Open(_hub, null);
        }

        internal void OpenSite(SiteDef d, bool onSite, NativeMenu parent = null)
        {
            _cur = d;
            _curOnSite = onSite;
            Open(_site, parent);
        }

        // ------------------------------------------------------------------ tiện ích số liệu

        private int TotalSafe() { int t = 0; foreach (BizState s in Owned.Values) t += Math.Max(0, s.Safe); return t; }

        private int AssetValue()
        {
            CycleKind c = CityEconomy.Cycle(Today);
            WeekEvent ev = CityEconomy.EventOf(Today);
            int v = 0;
            foreach (var kv in Owned)
            {
                SiteDef d = Def(kv.Key);
                v += Rules.SellBackPrice(d, kv.Value) + Math.Max(0, kv.Value.Safe) - kv.Value.Loan + (int)kv.Value.Goods.Value(g => Prices.Price(g, c, ev));
            }
            return v;
        }

        /// <summary>Các việc cần xử lý của một cơ sở (mỗi việc một dòng chữ ngắn).</summary>
        private List<string> Alerts(SiteDef d, BizState s)
        {
            var l = new List<string>();
            if (s.AuditFine > 0) l.Add($"Thanh tra thue doi phat ${s.AuditFine:N0}");
            if (s.Loan > 0 && s.LoanLate >= 3) l.Add("No vay qua han - nguoi doi no se toi");
            if (s.StrikeDays > 0) l.Add("Nhan vien dinh cong");
            if (s.Broken) l.Add("Thiet bi / may moc hong");
            if (s.RivalDays > 0) l.Add($"Doi thu {Strategy.RivalNames[s.RivalId]} gianh khach");
            if (s.Disease > 0 && (d.Type == BizType.Farm || d.Type == BizType.Ranch)) l.Add(d.Type == BizType.Farm ? "Sau benh pha ruong" : "Dich benh o trai");
            if (IsRetail(d) && s.Stock + s.Pending < Rules.Capacity(d, s) / 6) l.Add("Sap het hang");
            if (s.Safe < 0) l.Add("Ket am");
            else if (s.Safe > 30000) l.Add($"Ket day ${s.Safe:N0} - nen thu tien");
            if (s.Morale < 35 && s.StrikeDays == 0 && (IsRetail(d) || Supply.IsProducer(d.Type))) l.Add("Nhan vien chan nan (luong thap?)");
            if (d.Type == BizType.Warehouse && s.Goods.Weight() > Supply.WarehouseCapacity(s)) l.Add("Kho qua tai");
            return l;
        }

        internal static string StatusLine(SiteDef d, BizState s)
        {
            switch (d.Type)
            {
                case BizType.Rental:
                    return $"{s.Tenants.Count(t => !t.Applicant)}/{Rules.Capacity(d, s)} can co nguoi thue, uy tin {s.Reputation}";
                case BizType.ChopShop:
                    return $"Do nong {s.Heat}/100" + (s.ClosedDays > 0 ? $", dong cua {s.ClosedDays} ngay" : "") + $", da nhan {s.Delivered} xe hom nay";
                case BizType.Farm:
                    return $"{Supply.Fields(s)} ruong, {s.Staff} cong nhan, hang trong kho {s.Goods.Weight():N0} kg";
                case BizType.Ranch:
                    return $"{Supply.Cattle(s)} bo, {Supply.Hens(s)} ga, {s.Staff} cong nhan" + (s.Disease > 0 ? ", DANG CO DICH" : "");
                case BizType.Factory:
                case BizType.FoodPlant:
                    return $"Cong suat {Supply.PlantCapacity(s)} kg/ngay, {s.Staff} cong nhan, may {s.Condition}%";
                case BizType.Warehouse:
                    return $"Kho {s.Goods.Weight():N0}/{Supply.WarehouseCapacity(s):N0} kg, {s.Staff} nhan vien";
                default:
                    return $"Kho {s.Stock}/{Rules.Capacity(d, s)}{(s.Pending > 0 ? $" (+{s.Pending} dang ve)" : "")}, danh tieng {s.Reputation}, {s.Staff} nhan vien";
            }
        }

        private static string Describe(SiteDef d)
        {
            switch (d.Type)
            {
                case BizType.Store: return "Ban hang moi ngay. Nhap hang (hoac nhan tu chuoi cung ung cua ban), chinh gia, thue nhan vien, bao ve.";
                case BizType.Restaurant: return "Can nguyen lieu: mua si, hoac thit / rau tu trang trai, nha may cua ban, hoac thit / ca san ban, cau duoc.";
                case BizType.Bar: return "Dong khach ban dem, cuoi tuan dong hon. Hay co au da - nen thue bao ve.";
                case BizType.Rental: return $"{d.BaseDemand} can ho. Nguoi thue tra tien theo tuan; gap ho tai toa nha de thu no, sua chua, duyet nguoi moi.";
                case BizType.ChopShop: return "Giao xe trom toi xuong de ban. Mua xuong: gia cao hon, don dat hang moi ngay, nhung co do nong va nguy co bi dot kich.";
                case BizType.Farm: return "Trong rau, trai cay, lua mi theo vu (3-5 ngay). Mua mua tot cho mua mang. Ban ra cho, hoac cho toi nha may / nha hang cua ban.";
                case BizType.Ranch: return "Nuoi bo, ga: moi ngay co thit bo, sua, thit ga, trung. Ton thuc an, co the co dich benh.";
                case BizType.Factory: return "Che bien: thit bo -> xuc xich, thit ga -> ga dong goi, sua -> pho mai. Lai gap doi nguyen lieu tho.";
                case BizType.FoodPlant: return "Che bien: lua mi -> banh mi, trai cay -> nuoc ep, rau -> rau sach dong goi.";
                default: return "Kho lon o cang: gom hang tu cac co so, phan phoi di cua hang, cung cap cho hop dong si. Nen co kho lanh.";
            }
        }

        private string WaypointTo(SiteDef d)
        {
            World.WaypointPosition = Pos(d);
            return $"Da dat diem den: {d.Name}.";
        }

        // ------------------------------------------------------------------ trang chủ

        private void BuildHub(NativeMenu m)
        {
            int safe = TotalSafe(), alerts = 0;
            foreach (var kv in Owned) alerts += Alerts(Def(kv.Key), kv.Value).Count;
            int offers = Contracts.Count(c => !c.Accepted);
            m.Name = Owned.Count == 0 ? "Chua co co so nao" : $"Tai san ${AssetValue():N0}  -  Ket ${safe:N0}";

            Link(m, "Tong quan", "Kinh te thanh pho, lai hom qua va cac viec can xu ly.", _dash, alerts > 0 ? $"~o~{alerts} viec~s~" : "On dinh");
            Link(m, "Co so cua toi", "Quan ly tung co so: van hanh, chien luoc, kho, nang cap, tai chinh.", _sitesMenu, $"{Owned.Count}");
            Link(m, "Chuoi cung ung", "Kho hang cac co so san xuat, tuyen xe cho hang tu dong, cho dau moi.", _supply, $"{Routes.Count} tuyen");
            Link(m, "Hop dong si", "Khach NPC dat mua hang dai han voi gia cao hon thi truong.", _contractsMenu, offers > 0 ? $"~g~{offers} loi moi~s~" : "");
            Link(m, "Thi truong", "Gia tung mat hang hom nay (theo cung cau, chu ky kinh te, su kien).", _marketMenu, CityEconomy.CycleName(CityEconomy.Cycle(Today)));
            Link(m, "Mua co so moi", "Danh sach co so dang rao ban, chi duong toi tan noi de mua.", _shop);

            m.Add(new NativeSeparatorItem("Thu tien"));
            Action(m, "Chuyen tat ca ket ve ngan hang", $"Phi {Rules.TransferFee * 100:0}% (can mod Economy). Toi tan noi lay tien mat thi mien phi.", $"${safe:N0}", () =>
            {
                int total = TotalSafe();
                if (total <= 0) { Notification.Show("Cac ket deu trong."); return; }
                int fee = (int)(total * Rules.TransferFee);
                if (!ModBus.DepositToBank(total - fee)) { Notification.Show("~o~Can mod Economy de chuyen khoan."); return; }
                foreach (BizState s in Owned.Values) if (s.Safe > 0) s.Safe = 0;
                SaveAll();
                Notification.Show($"~g~Da chuyen ${total - fee:N0}~s~ ve ngan hang (phi ${fee:N0}).");
                Refresh();
            }, safe > 0);
            SiteDef fullest = null;
            foreach (var kv in Owned) if (kv.Value.Safe > 0 && (fullest == null || kv.Value.Safe > StateOf(fullest).Safe)) fullest = Def(kv.Key);
            Action(m, "Chi duong toi ket day nhat", "Dat diem den tren ban do toi co so dang giu nhieu tien nhat.", fullest != null ? fullest.Name : "", () =>
            {
                if (fullest == null) return;
                Notification.Show(WaypointTo(fullest));
                _pool.HideAll();
            }, fullest != null);

            m.Add(new NativeSeparatorItem(""));
            Link(m, "Cong cu", "Dat lai vi tri co so, huong dan.", _tools);
        }

        private void BuildDashboard(NativeMenu m)
        {
            int today = Today;
            CycleKind c = CityEconomy.Cycle(today);
            WeekEvent ev = CityEconomy.EventOf(today);
            Info(m, $"Kinh te: {CityEconomy.CycleName(c)}", c == CycleKind.Boom ? "Khach +15%, gia hang +10%." : c == CycleKind.Recession ? "Khach -15%, gia hang -10%." : "Thi truong on dinh.");
            Info(m, ev == WeekEvent.None ? "Tuan nay: khong co su kien" : $"Tuan nay: {CityEconomy.EventName(ev)}", CityEconomy.EventDesc(ev));
            int yesterday = 0, week = 0;
            foreach (BizState s in Owned.Values) { if (s.History.Count > 0) yesterday += s.History[s.History.Count - 1]; foreach (int h in s.History) week += h; }
            Info(m, "Lai hom qua", "Tong lai / lo cua tat ca co so trong ngay gan nhat.", Money(yesterday));
            Info(m, "Lai 7 ngay", "Tong lai / lo 7 ngay gan nhat.", Money(week));

            m.Add(new NativeSeparatorItem("Viec can xu ly"));
            int n = 0;
            foreach (SiteDef d in SitesList)
            {
                if (!Owned.TryGetValue(d.Id, out BizState s)) continue;
                foreach (string a in Alerts(d, s))
                {
                    SiteDef site = d;
                    var item = new NativeItem(a, $"{d.Name}. Chon de mo co so nay.") { AltTitle = d.Name.Length > 22 ? d.Name.Substring(0, 22) : d.Name };
                    item.Activated += (o, e) => OpenSite(site, false, _dash);
                    m.Add(item);
                    n++;
                }
            }
            if (n == 0) Info(m, "~g~Moi thu deu on~s~", "Khong co viec gi khan cap.");
        }

        private static string Money(int v) => v >= 0 ? $"~g~+${v:N0}~s~" : $"~r~-${-v:N0}~s~";

        private void BuildSites(NativeMenu m)
        {
            if (Owned.Count == 0)
            {
                Info(m, "Chua co co so nao", "Vao 'Mua co so moi' de xem cac co so dang rao ban.");
                return;
            }
            foreach (BizType t in Enum.GetValues(typeof(BizType)))
            {
                bool header = false;
                foreach (SiteDef d in SitesList)
                {
                    if (d.Type != t || !Owned.TryGetValue(d.Id, out BizState s)) continue;
                    if (!header) { m.Add(new NativeSeparatorItem(Sites.TypeName(t))); header = true; }
                    int alerts = Alerts(d, s).Count;
                    SiteDef site = d;
                    var item = new NativeItem((alerts > 0 ? "~o~!~s~ " : "") + d.Name, StatusLine(d, s)) { AltTitle = $"${s.Safe:N0}  >" };
                    item.Activated += (o, e) => OpenSite(site, false, _sitesMenu);
                    m.Add(item);
                }
            }
        }

        // ------------------------------------------------------------------ một cơ sở

        private void BuildSite(NativeMenu m)
        {
            SiteDef d = _cur;
            if (d == null) return;
            BizState s = StateOf(d);
            m.Name = d.Name;

            if (s == null)
            {
                Info(m, Sites.TypeName(d.Type), Describe(d), $"${d.Price:N0}");
                if (_curOnSite)
                {
                    Action(m, "Mua co so nay", "Tra bang tien ngan hang (neu co mod Economy), khong du thi tien mat.", $"${d.Price:N0}", () => Buy(d));
                }
                else Action(m, "Chi duong toi day", "Mua truc tiep tai co so.", $"{Pos(d).DistanceTo(ModUtil.PlayerPed.Position) / 1000f:0.0} km", () => { Notification.Show(WaypointTo(d)); _pool.HideAll(); });
                return;
            }

            Info(m, "Tinh trang", StatusLine(d, s), $"Lai tong ${s.TotalProfit:N0}");

            // Việc khẩn: xử lý ngay tại đây
            foreach (string a in Alerts(d, s)) Info(m, "~o~!~s~ " + a, "Xem cach xu ly o muc ben duoi (Van hanh / Chien luoc / Tai chinh), hoac toi tan noi.");
            if (s.Broken || s.Condition < 60)
            {
                int cost = Finance.RepairCost(d, s);
                Action(m, s.Broken ? "Goi tho sua ngay" : "Bao tri thiet bi", $"Tinh trang {s.Condition}%. Ban o gan thi xe tho toi tan noi.", $"${cost:N0}", () =>
                {
                    if (!Pay(cost, "sua thiet bi")) return;
                    RequestRepair(d, s);
                    Refresh();
                });
            }

            // Tiền
            Action(m, _curOnSite ? "Lay tien trong ket" : $"Chuyen ket ve ngan hang (phi {Rules.TransferFee * 100:0}%)",
                _curOnSite ? "Lay tien mat (mien phi)." : "Can mod Economy. Hoac toi tan noi lay tien mat mien phi.", $"${s.Safe:N0}", () => TakeSafe(d, s, _curOnSite), s.Safe > 0);

            m.Add(new NativeSeparatorItem("Quan ly"));
            Link(m, "Van hanh", OpsHint(d), _ops);
            if (IsRetail(d)) Link(m, "Chien luoc", "Dinh vi, luong nhan vien, quang cao, quan ly, doi thu.", _strategy, Strategy.TierNames[s.Tier]);
            if (Supply.HasGoods(d.Type)) Link(m, "Kho hang", "Hang dang co, ban ngay ra thi truong, tu dong ban phan du.", _goodsMenu, $"{s.Goods.Weight():N0} kg");
            Link(m, "Nang cap", "Nang cap theo nganh va mo rong quy mo.", _perksMenu, $"Cap {s.Level}");
            Link(m, "Tai chinh", "Bao hiem, thue, vay ngan hang.", _finance, s.Loan > 0 ? $"No ${s.Loan:N0}" : "");
            if (_curOnSite && NearbyCargoVehicle() != null)
                Link(m, "Xe cho hang cua ban", "Chat hang tu kho len xe / do hang tren xe xuong co so nay.", _cargoMenu, $"{CargoOf(NearbyCargoVehicle()).Weight():N0} kg");

            m.Add(new NativeSeparatorItem(""));
            Info(m, "Bao cao 7 ngay", ReportText(d, s), s.History.Count > 0 ? Money(s.History.Sum() / s.History.Count) + "/ngay" : "");
            if (!_curOnSite) Action(m, "Chi duong toi day", "", $"{Pos(d).DistanceTo(ModUtil.PlayerPed.Position) / 1000f:0.0} km", () => { Notification.Show(WaypointTo(d)); _pool.HideAll(); });
            int back = Rules.SellBackPrice(d, s) - s.Loan;
            Action(m, "Ban lai co so", "Nhan 70% gia mua + 50% tien nang cap, tru no vay. Tien trong ket va hang trong kho cung duoc tra lai. Nhan 2 lan de xac nhan.", $"${back:N0}", () => SellSite(d, s, back));
        }

        private static string OpsHint(SiteDef d)
        {
            switch (d.Type)
            {
                case BizType.Rental: return "Tien thue, nguoi thue va nguoi xin thue.";
                case BizType.ChopShop: return "Tho, don dat hang, do nong, hoi lo.";
                case BizType.Farm: return "Ke hoach trong trot tung ruong, cong nhan.";
                case BizType.Ranch: return "Dan bo / ga, cong nhan, thu y.";
                case BizType.Factory: case BizType.FoodPlant: return "Cong thuc che bien, cong nhan, cong suat.";
                case BizType.Warehouse: return "Nhan vien, suc chua.";
                default: return "Gia ban, nhan vien, bao ve, nhap hang.";
            }
        }

        private void Buy(SiteDef d)
        {
            if (!Pay(d.Price, "mua " + d.Name)) return;
            var st = new BizState { Id = d.Id, Staff = d.Type == BizType.Rental ? 0 : Supply.IsProducer(d.Type) ? 2 : 1 };
            if (IsRetail(d)) st.Stock = Rules.Capacity(d, st) / 2;
            if (d.Type == BizType.Rental)
                for (int i = 0; i < d.BaseDemand / 2; i++) st.Tenants.Add(Sim.NewTenant(Rng, Rules.ByType[BizType.Rental].Prices[1]));
            if (d.Type == BizType.Farm) st.CropPlan = "VW";
            Owned[d.Id] = st;
            SaveAll();
            RefreshBlip(d);
            RefreshMarketBlip();
            _pool.HideAll();
            QueueCutscene(() => PlayBuyCutscene(d));
        }

        private void SellSite(SiteDef d, BizState s, int back)
        {
            if (Game.GameTime > _sellConfirm) { _sellConfirm = Game.GameTime + 5000; Notification.Show("~o~Nhan lan nua de xac nhan ban."); return; }
            CycleKind c = CityEconomy.Cycle(Today);
            WeekEvent ev = CityEconomy.EventOf(Today);
            int goods = 0;
            foreach (Good g in Goods.All) goods += Supply.SellToMarket(s.Goods, g, s.Goods[g], Prices, c, ev);
            int total = back + Math.Max(0, s.Safe) + goods;
            if (total < 0) { Notification.Show("~r~No vay lon hon gia ban.~s~ Tra bot no truoc da."); return; }
            if (!ModBus.DepositToBank(total)) Game.Player.Money += total;
            Owned.Remove(d.Id);
            Routes.RemoveAll(r => r.From == d.Id || r.To == d.Id);
            SaveAll();
            RefreshBlip(d);
            RefreshMarketBlip();
            Notification.Show($"Da ban {d.Name}, nhan ${total:N0}.");
            Open(_sitesMenu, _hub);
        }

        private void TakeSafe(SiteDef d, BizState s, bool onSite)
        {
            if (s.Safe <= 0) { Notification.Show("Ket trong."); return; }
            int amount = s.Safe;
            if (onSite)
            {
                Game.Player.Money += amount;
                Notification.Show($"~g~Lay ${amount:N0}~s~ tien mat tu ket.");
            }
            else
            {
                int fee = (int)(amount * Rules.TransferFee);
                if (!ModBus.DepositToBank(amount - fee)) { Notification.Show("~o~Can mod Economy de chuyen khoan.~s~ Hay toi tan noi lay tien."); return; }
                Notification.Show($"~g~Chuyen ${amount - fee:N0}~s~ ve ngan hang (phi ${fee:N0}).");
            }
            s.Safe = 0;
            SaveAll();
            Refresh();
        }

        // ------------------------------------------------------------------ vận hành

        private void BuildOps(NativeMenu m)
        {
            SiteDef d = _cur;
            BizState s = d != null ? StateOf(d) : null;
            if (s == null) return;
            m.Name = d.Name;
            TypeRules t = Rules.ByType[d.Type];
            switch (d.Type)
            {
                case BizType.Rental: BuildRental(m, d, s); break;
                case BizType.ChopShop: BuildChop(m, d, s); break;
                case BizType.Farm: case BizType.Ranch: case BizType.Factory: case BizType.FoodPlant: case BizType.Warehouse: BuildProducer(m, d, s, t); break;
                default: BuildRetail(m, d, s, t); break;
            }
        }

        private void StaffItem(NativeMenu m, BizState s, TypeRules t, string what, int max, string perPerson)
        {
            var values = new List<int>();
            for (int i = 0; i <= max; i++) values.Add(i);
            var staff = new NativeListItem<int>(what, $"{perPerson} Luong ${t.Wage}/nguoi/ngay (theo muc luong). 0 = dung hoat dong.", values.ToArray())
            { SelectedIndex = Math.Max(0, Math.Min(max, s.Staff)) };
            staff.ItemChanged += (o, e) => { s.Staff = staff.SelectedItem; SaveAll(); };
            m.Add(staff);
        }

        private void GuardItem(NativeMenu m, BizState s, TypeRules t, string effect)
        {
            var guard = new NativeCheckboxItem("Thue bao ve", $"${t.GuardWage}/ngay. {effect}", s.Guard);
            guard.CheckboxChanged += (o, e) => { s.Guard = guard.Checked; SaveAll(); };
            m.Add(guard);
        }

        private void BuildRetail(NativeMenu m, SiteDef d, BizState s, TypeRules t)
        {
            var price = new NativeListItem<string>("Muc gia", $"Thap ${t.Prices[0]} / Vua ${t.Prices[1]} / Cao ${t.Prices[2]} (x{Strategy.TierPrice(s.Tier):0.0} theo dinh vi). Gia cao: it khach, giam danh tieng." +
                (s.Manager ? " Dang co quan ly tu chon gia." : ""), PriceNames) { SelectedIndex = s.PriceLevel };
            price.ItemChanged += (o, e) => { s.PriceLevel = price.SelectedIndex; SaveAll(); };
            m.Add(price);
            StaffItem(m, s, t, "Nhan vien", 3, $"Moi nguoi phuc vu {t.StaffCapacity} khach/ngay.");
            GuardItem(m, s, t, $"Giam nguy co {(d.Type == BizType.Bar ? "au da" : "bi cuop")} con 1/4.");

            m.Add(new NativeSeparatorItem("Hang hoa"));
            Info(m, "Ton kho", "Ban hang tu chuoi cung ung cua ban: tao tuyen xe trong Chuoi cung ung, hoac tu cho hang toi va do xuong.",
                $"{s.Stock}/{Rules.Capacity(d, s)}{(s.Pending > 0 ? $" +{s.Pending}" : "")}");
            var auto = new NativeCheckboxItem("Tu dong nhap hang si", "Kho duoi 30% thi tu dat day kho, tra bang tien trong ket.", s.AutoRestock);
            auto.CheckboxChanged += (o, e) => { s.AutoRestock = auto.Checked; SaveAll(); };
            m.Add(auto);

            Market mk = MarketFor(d, Today);
            float unit = Sim.UnitCost(d, s, Today, mk);
            var order = new NativeListItem<string>("Dat hang si (ve hom sau)", $"Gia si hom nay ${unit:0.0}/mon (chi so tuan x{Rules.PriceIndex(Today):0.00}" +
                (mk.Discount > 0 ? $", chiet khau chuoi -{mk.Discount * 100:0}%" : "") + "). Ban o gan thi thay xe hang toi giao.", "25% kho", "50% kho", "Day kho");
            order.Activated += (o, e) =>
            {
                int cap = Rules.Capacity(d, s);
                int want = order.SelectedIndex == 0 ? cap / 4 : order.SelectedIndex == 1 ? cap / 2 : cap;
                int cost = Sim.Order(d, s, want, Today, out int qty, mk);
                if (qty <= 0) { Notification.Show("Kho da day."); return; }
                if (!Pay(cost, "nhap hang")) return;
                s.Pending += qty;
                s.DeliveryDue = true;
                SaveAll();
                Notification.Show($"Da dat {qty} mon (${cost:N0}), hang ve vao ngay mai.");
                Refresh();
            };
            m.Add(order);
            if (d.Type == BizType.Restaurant && _curOnSite) AddIngredientDelivery(m, d, s);
        }

        /// <summary>Nhà hàng: giao thịt / cá săn - câu được (kho đồ chung) làm nguyên liệu. 1 kg = 4 suất.</summary>
        private void AddIngredientDelivery(NativeMenu m, SiteDef d, BizState s)
        {
            Container bag = WeaponRules.PlayerContainer?.Invoke() ?? CoreInv.TryGetLoaded(CoreInv.PlayerContainerId(Character.Current));
            var food = bag == null ? new List<ItemStack>() : bag.Items.Where(i => i.Id == CoreInv.MeatId || i.Id == CoreInv.FishId).ToList();
            float kg = food.Sum(CoreInv.StackWeight);
            Action(m, "Giao thit / ca san ban, cau duoc", food.Count == 0
                ? "Khong co thit / ca trong tui. Di san ban, cau ca (mod HuntingFishing)."
                : $"{food.Count} mon, {kg:0.0} kg -> khoang {(int)(kg * 4)} suat (khong ton tien mua si).", $"{kg:0.0} kg", () =>
            {
                int room = Rules.Capacity(d, s) - s.Stock - s.Pending;
                int added = 0;
                foreach (ItemStack st in food)
                {
                    int portions = (int)(CoreInv.StackWeight(st) * 4);
                    if (portions > room - added) break;
                    CoreInv.RemoveStack(bag, st);
                    added += portions;
                }
                s.Stock += added;
                SaveAll();
                Notification.Show(added > 0 ? $"~g~Da giao nguyen lieu: +{added} suat." : "~r~Kho nha hang da day.");
                Refresh();
            }, food.Count > 0);
        }

        private void BuildProducer(NativeMenu m, SiteDef d, BizState s, TypeRules t)
        {
            switch (d.Type)
            {
                case BizType.Farm:
                {
                    int fields = Supply.Fields(s);
                    while (s.FieldDays.Count < fields) s.FieldDays.Add(Supply.GrowDays(Supply.CropOf(s, s.FieldDays.Count)));
                    StaffItem(m, s, t, "Cong nhan", 4, $"Can {(fields + 1) / 2} nguoi cho {fields} ruong; thieu nguoi thi cay lon cham.");
                    m.Add(new NativeSeparatorItem("Ke hoach trong trot"));
                    string[] names = { "Rau (3 ngay)", "Trai cay (5 ngay)", "Lua mi (4 ngay)" };
                    for (int i = 0; i < fields; i++)
                    {
                        int idx = i;
                        Good crop = Supply.CropOf(s, i);
                        var item = new NativeListItem<string>($"Ruong {i + 1}", $"Dang trong {Goods.Name(crop).ToLowerInvariant()}, con {s.FieldDays[i]} ngay thu hoach (~{Supply.CropYield(crop):0} kg). " +
                            "Doi loai cay: vu sau trong lai tu dau.", names) { SelectedIndex = Array.IndexOf(Supply.Crops, crop) };
                        item.ItemChanged += (o, e) =>
                        {
                            char[] plan = s.CropPlan.PadRight(fields, 'V').ToCharArray();
                            plan[idx] = Supply.CropChar(Supply.Crops[item.SelectedIndex]);
                            s.CropPlan = new string(plan);
                            s.FieldDays[idx] = Supply.GrowDays(Supply.Crops[item.SelectedIndex]);
                            SaveAll();
                        };
                        m.Add(item);
                    }
                    if (s.Disease > 0) Info(m, "~o~Sau benh~s~", $"San luong giam mot nua, con {s.Disease} ngay.");
                    break;
                }
                case BizType.Ranch:
                    StaffItem(m, s, t, "Cong nhan", 4, "Can 3 nguoi de cham dan day du.");
                    Info(m, "Dan vat nuoi", $"{Supply.Cattle(s)} bo (thit bo, sua), {Supply.Hens(s)} ga (thit ga, trung). Nang cap de tang dan.", $"{Supply.Cattle(s)} bo / {Supply.Hens(s)} ga");
                    if (s.Disease > 0)
                        Action(m, "~o~Goi thu y chua dich~s~", $"Dich benh lam san luong giam mot nua ({s.Disease} ngay).", "$2,000", () =>
                        {
                            if (!Pay(2000, "goi thu y")) return;
                            s.Disease = 0; SaveAll();
                            Notification.Show("~g~Thu y da chua khoi dan vat nuoi.");
                            Refresh();
                        });
                    break;
                case BizType.Factory:
                case BizType.FoodPlant:
                    StaffItem(m, s, t, "Cong nhan", 4, "Moi nguoi che bien 250 kg nguyen lieu/ngay.");
                    m.Add(new NativeSeparatorItem("Cong thuc (uu tien tu tren xuong)"));
                    for (int i = 0; i < Recipes.All.Length; i++)
                    {
                        Recipe rc = Recipes.All[i];
                        if (rc.Plant != d.Type) continue;
                        int bit = 1 << i;
                        var on = new NativeCheckboxItem(rc.Name, $"{rc.InQty:0} {Goods.Info[rc.In].Unit} {Goods.Name(rc.In).ToLowerInvariant()} -> {rc.OutQty:0} {Goods.Info[rc.Out].Unit} " +
                            $"{Goods.Name(rc.Out).ToLowerInvariant()}. Can nguyen lieu trong kho nha may (tuyen xe tu trang trai, hoac tu cho toi).", (s.RecipeOff & bit) == 0);
                        on.CheckboxChanged += (o, e) => { s.RecipeOff = on.Checked ? s.RecipeOff & ~bit : s.RecipeOff | bit; SaveAll(); };
                        m.Add(on);
                    }
                    break;
                case BizType.Warehouse:
                    StaffItem(m, s, t, "Nhan vien", 4, "Nhan vien boc xep.");
                    Info(m, "Suc chua", "Nang cap de chua nhieu hon. Kho lanh giup hang tuoi khong hu.", $"{s.Goods.Weight():N0}/{Supply.WarehouseCapacity(s):N0} kg");
                    break;
            }
            GuardItem(m, s, t, "Xe hang di tu day it bi cuop hon.");
        }

        private void BuildRental(NativeMenu m, SiteDef d, BizState s)
        {
            TypeRules t = Rules.ByType[BizType.Rental];
            var price = new NativeListItem<string>("Muc tien thue", $"Thap ${t.Prices[0]} / Vua ${t.Prices[1]} / Cao ${t.Prices[2]} moi tuan. Re thi nhieu nguoi xin thue.", PriceNames)
            { SelectedIndex = s.PriceLevel };
            price.ItemChanged += (o, e) => { s.PriceLevel = price.SelectedIndex; SaveAll(); };
            m.Add(price);

            m.Add(new NativeSeparatorItem("Nguoi thue (gap tai toa nha de noi chuyen)"));
            if (s.Tenants.Count == 0) Info(m, "(Chua co ai)", "Cho nguoi xin thue - giam tien thue de thu hut.");
            foreach (Tenant tn in s.Tenants.ToList())
            {
                string info = tn.Applicant
                    ? $"Xin thue ${tn.Rent}/tuan. {TenantImpression(tn)} Chon de cho thue."
                    : $"${tn.Rent}/tuan, no ${tn.Debt}, hai long {tn.Mood}/100{(tn.Repair ? ", DANG CAN SUA CHUA" : "")}";
                var item = new NativeItem(tn.Applicant ? $"[Xin thue] {tn.Name}" : tn.Name, info)
                { AltTitle = tn.Applicant ? "cho duyet" : tn.Debt > 0 ? $"no ${tn.Debt}" : "" };
                Tenant tenant = tn;
                if (tn.Applicant) item.Activated += (o, e) => { AcceptApplicant(s, tenant); Refresh(); };
                m.Add(item);
            }
        }

        internal static string TenantImpression(Tenant t) =>
            t.Reliability >= 70 ? "Co ve dang tin." : t.Reliability >= 40 ? "Binh thuong." : "Hoi dang ngo...";

        internal void AcceptApplicant(BizState s, Tenant t)
        {
            t.Applicant = false;
            t.Days = 0;
            SaveAll();
            Notification.Show($"~g~{t.Name} da don vao.");
        }

        private void BuildChop(NativeMenu m, SiteDef d, BizState s)
        {
            var staff = new NativeListItem<int>("Tho", $"Moi tho: nhan them 2 xe/ngay, luong ${Rules.ByType[BizType.ChopShop].Wage}/ngay.", 0, 1, 2, 3)
            { SelectedIndex = s.Staff };
            staff.ItemChanged += (o, e) => { s.Staff = staff.SelectedItem; SaveAll(); };
            m.Add(staff);
            Info(m, "Don dat hang hom nay (+50%)", string.Join(", ", s.Contracts.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)));
            int bribe = Sim.BribeCost(s.Heat);
            Action(m, "Hoi lo canh sat", "Dua do nong ve 0. Do nong tren 50 la bat dau co nguy co dot kich.", $"${bribe:N0}", () =>
            {
                if (!Pay(bribe, "hoi lo")) return;
                s.Heat = 0;
                SaveAll();
                Notification.Show("Canh sat khu vuc se 'nham mat' mot thoi gian.");
                Refresh();
            }, s.Heat > 0);
            Action(m, "Tam dong cua 3 ngay", "Nguoi do nong nhanh hon, khong nhan xe.", "", () => { s.ClosedDays = 3; SaveAll(); Refresh(); }, s.ClosedDays == 0);
        }

        // ------------------------------------------------------------------ chiến lược (bán lẻ)

        private void BuildStrategy(NativeMenu m)
        {
            SiteDef d = _cur;
            BizState s = d != null ? StateOf(d) : null;
            if (s == null) return;
            m.Name = d.Name;
            Market mk = MarketFor(d, Today);
            int dow = (int)World.CurrentDate.DayOfWeek;
            float demand = Sim.ExpectedDemand(d, s, s.PriceLevel, dow, mk);
            int cap = Sim.ServiceCapacity(d, s);
            Info(m, "Thi truong hom nay", $"Kinh te {CityEconomy.CycleName(mk.Cycle)}" +
                (mk.Event != WeekEvent.None ? $", {CityEconomy.EventName(mk.Event)} ({CityEconomy.EventDesc(mk.Event)})" : "") +
                (mk.SameTypeNearby > 0 ? $", {mk.SameTypeNearby} co so cung nganh cua ban gan day chia khach" : "") +
                (s.RivalDays > 0 ? $", DOI THU {Strategy.RivalNames[s.RivalId]} dang gianh khach" : "") + ".",
                $"~{(int)demand} khach / phuc vu {cap}");

            var tier = new NativeListItem<string>("Dinh vi", "Binh dan: gia x0.8, dong khach, hop khu ngheo. Cao cap: gia x1.5, hang nhap dat, it khach, can danh tieng >= 60, " +
                "de bi cuop hon - hop khu giau va co so luon qua tai.", Strategy.TierNames) { SelectedIndex = s.Tier };
            tier.ItemChanged += (o, e) => { s.Tier = tier.SelectedIndex; SaveAll(); };
            m.Add(tier);

            var wage = new NativeListItem<string>("Muc luong", $"Tinh than hien tai {s.Morale}/100. Luong thap: tinh than giam, phuc vu cham, co the DINH CONG. " +
                "Luong cao: x1.3 chi phi, tinh than len 100.", Strategy.WageNames) { SelectedIndex = s.Wage };
            wage.ItemChanged += (o, e) => { s.Wage = wage.SelectedIndex; SaveAll(); };
            m.Add(wage);

            var mgr = new NativeCheckboxItem("Thue quan ly", $"${Strategy.ManagerWage}/ngay. Tu chon muc gia co lai nhat moi ngay, tu nhap hang, tu goi tho. Ban gap ho o co so.", s.Manager);
            mgr.CheckboxChanged += (o, e) => { s.Manager = mgr.Checked; if (s.Manager) s.AutoRestock = true; SaveAll(); RefreshDressing(); };
            m.Add(mgr);

            var ad = new NativeListItem<string>("Chay quang cao", s.AdDays > 0 ? $"Dang chay {Strategy.AdNames[s.AdKind]}: +{s.AdBoost}% khach, con {s.AdDays} ngay."
                : "To roi $500 (+10%, 5 ngay) - Bien quang cao $3k (+25%, 7 ngay) - MXH $5k (+40%, 7 ngay, hien tren app MXH).", Strategy.AdNames);
            ad.Activated += (o, e) =>
            {
                int k = ad.SelectedIndex;
                if (!Pay(Strategy.AdCost[k], "quang cao")) return;
                s.AdKind = k; s.AdBoost = Strategy.AdBoost[k]; s.AdDays = Strategy.AdDays[k];
                SaveAll();
                if (k == 2) ModBus.SocialEvent("business", $"{d.Name} dang khuyen mai lon, ghe ngay!", 2, Pos(d), true);
                Notification.Show($"~g~Da chay {Strategy.AdNames[k]}~s~: +{s.AdBoost}% khach trong {s.AdDays} ngay.");
                RefreshDressing();
                Refresh();
            };
            m.Add(ad);

            if (s.RivalDays > 0)
            {
                int buy = Strategy.RivalBuyout(d);
                Action(m, $"Mua lai doi thu {Strategy.RivalNames[s.RivalId]}", $"Gianh khach con {s.RivalDays} ngay. Mua lai de ho dong cua ngay (hoac toi quay hang cua ho gan co so).", $"${buy:N0}", () =>
                {
                    if (!Pay(buy, "mua lai doi thu")) return;
                    s.RivalDays = 0;
                    SaveAll();
                    Notification.Show($"~g~Da mua lai {Strategy.RivalNames[s.RivalId]}.~s~ Khach quay ve voi ban.");
                    Refresh();
                });
            }
            if (s.StrikeDays > 0)
                Action(m, "Dong y tang luong (dinh cong)", "Tang luong len muc Cao de nhan vien quay lai ngay. Hoac toi tan noi noi chuyen voi ho.", "", () => { ResolveStrike(s, raise: true); Refresh(); });
        }

        // ------------------------------------------------------------------ kho hàng (cơ sở sản xuất)

        private void BuildGoods(NativeMenu m)
        {
            SiteDef d = _cur;
            BizState s = d != null ? StateOf(d) : null;
            if (s == null) return;
            m.Name = d.Name;
            CycleKind c = CityEconomy.Cycle(Today);
            WeekEvent ev = CityEconomy.EventOf(Today);

            var auto = new NativeCheckboxItem("Tu dong ban phan du", $"Cuoi moi ngay ban ra thi truong moi mat hang vuot muc du tru. Tien vao ket.", s.AutoSell);
            auto.CheckboxChanged += (o, e) => { s.AutoSell = auto.Checked; SaveAll(); };
            m.Add(auto);
            int[] reserves = { 0, 100, 200, 500, 1000, 2000, 5000 };
            var reserve = new NativeListItem<int>("Muc du tru moi mat hang", "Giu lai bao nhieu don vi moi mat hang (cho tuyen xe, hop dong, che bien).", reserves)
            { SelectedIndex = Math.Max(0, Array.IndexOf(reserves, s.Reserve)) };
            reserve.ItemChanged += (o, e) => { s.Reserve = reserve.SelectedItem; SaveAll(); };
            m.Add(reserve);

            m.Add(new NativeSeparatorItem("Hang trong kho (chon de ban ngay)"));
            bool any = false;
            foreach (Good g in Goods.All)
            {
                float q = s.Goods[g];
                if (q < 1f) continue;
                any = true;
                Good good = g;
                float price = Prices.Price(g, c, ev);
                var sell = new NativeListItem<string>($"{Goods.Name(g)}  {q:N0} {Goods.Info[g].Unit}",
                    $"Gia thi truong ${price:0.00}/{Goods.Info[g].Unit} (ban nhieu se rot gia). Gia tri ~${q * price:N0}. Tu cho ra cho dau moi duoc +10%.", "Ban 25%", "Ban 50%", "Ban het");
                sell.Activated += (o, e) =>
                {
                    float frac = sell.SelectedIndex == 0 ? 0.25f : sell.SelectedIndex == 1 ? 0.5f : 1f;
                    int money = Supply.SellToMarket(s.Goods, good, s.Goods[good] * frac, Prices, c, ev);
                    s.Safe += money;
                    SaveAll();
                    Notification.Show($"Da ban {Goods.Name(good).ToLowerInvariant()}: +${money:N0} vao ket.");
                    Refresh();
                };
                m.Add(sell);
            }
            if (!any) Info(m, "(Kho trong)", "Hang san xuat moi ngay se vao day.");
        }

        // ------------------------------------------------------------------ nâng cấp

        private void BuildPerks(NativeMenu m)
        {
            SiteDef d = _cur;
            BizState s = d != null ? StateOf(d) : null;
            if (s == null) return;
            m.Name = d.Name;
            TypeRules t = Rules.ByType[d.Type];
            if (s.Level < 3)
            {
                int cost = t.UpgradeCost[s.Level - 1];
                string what = d.Type == BizType.Rental ? "+2 can ho" : d.Type == BizType.ChopShop ? "mo rong xuong"
                    : d.Type == BizType.Farm ? "+1 ruong" : d.Type == BizType.Ranch ? "+20 bo, +150 ga"
                    : d.Type == BizType.Factory || d.Type == BizType.FoodPlant ? "+150 kg cong suat/ngay" : d.Type == BizType.Warehouse ? "+15 tan suc chua"
                    : $"kho {Rules.ByType[d.Type].Capacity[s.Level]} mon";
                Action(m, $"Mo rong len cap {s.Level + 1}", what, $"${cost:N0}", () =>
                {
                    if (!Pay(cost, "mo rong")) return;
                    s.Level++;
                    s.Upgrades += cost;
                    SaveAll();
                    Notification.Show($"~g~{d.Name} da len cap {s.Level}.");
                    Refresh();
                });
            }
            else Info(m, "Quy mo toi da", "Co so da o cap 3.", "Cap 3");

            m.Add(new NativeSeparatorItem("Nang cap theo nganh"));
            foreach (PerkDef p in Perks.For(d.Type))
            {
                bool has = Perks.Has(s, p.Bit);
                PerkDef perk = p;
                Action(m, p.Name, p.Desc, has ? "~g~Da co~s~" : $"${p.Cost:N0}", () =>
                {
                    if (!Pay(perk.Cost, perk.Name)) return;
                    s.Perks |= (int)perk.Bit;
                    s.Upgrades += perk.Cost;
                    SaveAll();
                    Notification.Show($"~g~Da lap: {perk.Name}.");
                    RefreshDressing();
                    Refresh();
                }, !has);
            }
        }

        // ------------------------------------------------------------------ tài chính

        private void BuildFinance(NativeMenu m)
        {
            SiteDef d = _cur;
            BizState s = d != null ? StateOf(d) : null;
            if (s == null) return;
            m.Name = d.Name;
            var ins = new NativeCheckboxItem("Bao hiem", $"${Finance.InsurancePremium(d):N0}/ngay. Boi thuong {Finance.InsuranceCover * 100:0}% thiet hai khi bi cuop / au da / dot kich.", s.Insured);
            ins.CheckboxChanged += (o, e) => { s.Insured = ins.Checked; SaveAll(); };
            m.Add(ins);

            var tax = new NativeCheckboxItem("Khai gian thue", $"Thue moi tuan {Finance.TaxRate * 100:0}% loi nhuan. Khai gian chi nop {Finance.EvadeRate * 100:0}%, " +
                $"nhung {Finance.AuditChance * 100:0}% bi thanh tra: phat gap 3 phan tron thue va mat danh tieng.", s.TaxEvade);
            tax.CheckboxChanged += (o, e) => { s.TaxEvade = tax.Checked; SaveAll(); };
            m.Add(tax);

            if (s.AuditFine > 0)
                Action(m, "~o~Nop phat thanh tra~s~", "Qua 3 ngay khong nop se bi cuong che gap doi. Toi tan noi de gap thanh tra (co the hoi lo).", $"${s.AuditFine:N0}", () =>
                {
                    if (!Pay(s.AuditFine, "nop phat")) return;
                    s.AuditFine = 0; s.AuditDays = 0;
                    SaveAll();
                    Notification.Show("Da nop phat thanh tra thue.");
                    Refresh();
                });

            m.Add(new NativeSeparatorItem("Vay ngan hang"));
            int max = Finance.MaxLoan(d);
            Info(m, "Du no", $"Lai {Finance.LoanDailyInterest * 100:0.0}%/ngay tru tu ket. Ket am nhieu ngay thi nguoi cua ngan hang toi doi no.", $"${s.Loan:N0} / ${max:N0}");
            Action(m, "Vay them $25,000", "Tien vao tai khoan ngan hang (hoac tien mat).", "", () =>
            {
                s.Loan += 25000;
                if (!ModBus.DepositToBank(25000)) Game.Player.Money += 25000;
                SaveAll();
                Notification.Show($"~g~Da vay $25,000.~s~ Tong no: ${s.Loan:N0}.");
                Refresh();
            }, s.Loan + 25000 <= max);
            if (s.Loan > 0)
            {
                var repay = new NativeListItem<string>("Tra no", "Tra bang tien trong ket truoc, thieu thi ngan hang / tien mat.", "$10,000", "Tat ca");
                repay.Activated += (o, e) =>
                {
                    int amount = repay.SelectedIndex == 0 ? Math.Min(10000, s.Loan) : s.Loan;
                    int fromSafe = Math.Min(Math.Max(0, s.Safe), amount);
                    if (!Pay(amount - fromSafe, "tra no")) return;
                    s.Safe -= fromSafe;
                    s.Loan -= amount;
                    SaveAll();
                    Notification.Show($"Da tra ${amount:N0}. Con no ${s.Loan:N0}.");
                    Refresh();
                };
                m.Add(repay);
            }
        }

        internal static string ReportText(SiteDef d, BizState s)
        {
            if (s.History.Count == 0) return "Chua co so lieu - doi het ngay dau tien.";
            var sb = new System.Text.StringBuilder("Lai tung ngay: ");
            for (int i = 0; i < s.History.Count; i++) sb.Append(i > 0 ? ", " : "").Append(s.History[i] >= 0 ? "+" : "-").Append('$').Append(Math.Abs(s.History[i]).ToString("N0"));
            sb.Append($". Tinh than {s.Morale}, thiet bi {s.Condition}%, danh tieng {s.Reputation}");
            if (s.Loan > 0) sb.Append($", no ${s.Loan:N0}");
            return sb.Append('.').ToString();
        }

        // ------------------------------------------------------------------ xe chở hàng của bạn

        private void BuildCargo(NativeMenu m)
        {
            SiteDef d = _cur;
            BizState s = d != null ? StateOf(d) : null;
            Vehicle v = NearbyCargoVehicle();
            if (s == null || v == null) { Info(m, "Khong thay xe", "Dau xe (xe van / xe tai cho duoc nhieu nhat) trong vong 15m."); return; }
            GoodsStore cargo = CargoOf(v);
            float cap = CargoCapacity(v);
            m.Name = $"{v.LocalizedName}: {cargo.Weight():N0}/{cap:N0} kg";

            if (Supply.HasGoods(d.Type))
            {
                m.Add(new NativeSeparatorItem("Chat hang tu kho len xe"));
                foreach (Good g in Goods.All)
                {
                    if (s.Goods[g] < 1f) continue;
                    Good good = g;
                    var load = new NativeListItem<string>($"Chat: {Goods.Name(g)}", $"Kho co {s.Goods[g]:N0} {Goods.Info[g].Unit}. Xe con cho {Math.Max(0, cap - cargo.Weight()):N0} kg.", "100", "500", "Day xe");
                    load.Activated += (o, e) =>
                    {
                        float room = Math.Max(0, cap - cargo.Weight()) / Goods.Info[good].Weight;
                        float want = load.SelectedIndex == 0 ? 100 : load.SelectedIndex == 1 ? 500 : room;
                        float q = s.Goods.Take(good, Math.Min(want, room));
                        if (q <= 0) { Notification.Show("Xe da day."); return; }
                        cargo.Add(good, q);
                        CarryAnimation();
                        SaveAll();
                        Notification.Show($"Da chat {q:N0} {Goods.Info[good].Unit} {Goods.Name(good).ToLowerInvariant()} len xe.");
                        Refresh();
                    };
                    m.Add(load);
                }
            }

            m.Add(new NativeSeparatorItem("Do hang tren xe xuong day"));
            bool any = false;
            foreach (Good g in Goods.All)
            {
                if (cargo[g] < 1f) continue;
                any = true;
                Good good = g;
                bool accepts = Supply.HasGoods(d.Type) || Supply.RetailUnits(d.Type, g) > 0;
                Action(m, $"Do: {Goods.Name(g)}", accepts ? (IsRetail(d) ? $"Thanh {Supply.RetailUnits(d.Type, g):0.##} mon / {Goods.Info[g].Unit} trong kho ban hang." : "Vao kho cua co so.")
                    : "Co so nay khong dung mat hang nay.", $"{cargo[g]:N0} {Goods.Info[g].Unit}", () =>
                {
                    float q = cargo.Take(good, cargo[good]);
                    float got = Supply.Deliver(d, s, good, q);
                    if (got < q) cargo.Add(good, q - got);
                    CarryAnimation();
                    SaveAll();
                    Notification.Show(got > 0 ? $"~g~Da do {got:N0} {Goods.Info[good].Unit} {Goods.Name(good).ToLowerInvariant()}.~s~" : "~o~Kho da day hoac khong nhan mat hang nay.");
                    Refresh();
                }, accepts);
            }
            if (!any) Info(m, "(Xe trong)", "Chat hang o trang trai / nha may / kho, roi cho toi co so khac hoac cho dau moi (+10%).");
        }

        // ------------------------------------------------------------------ chuỗi cung ứng

        private void BuildSupply(NativeMenu m)
        {
            CycleKind c = CityEconomy.Cycle(Today);
            WeekEvent ev = CityEconomy.EventOf(Today);
            m.Name = "Nong trai -> nha may -> kho -> cua hang";
            Link(m, "Tuyen xe tu dong", "Moi ngay xe cua ban cho hang giua cac co so. Ton phi cho hang, co rui ro bi cuop.", _routesMenu, $"{Routes.Count(r => !r.Paused)} dang chay");
            Action(m, "Chi duong toi cho dau moi", "Tu lai xe cho hang toi ban duoc gia +10%.", "", () =>
            {
                World.WaypointPosition = MarketPos;
                Notification.Show("Da dat diem den: cho dau moi (cang Los Santos).");
                _pool.HideAll();
            });

            m.Add(new NativeSeparatorItem("Kho cac co so san xuat"));
            bool any = false;
            foreach (SiteDef d in SitesList)
            {
                if (!Owned.TryGetValue(d.Id, out BizState s) || !Supply.HasGoods(d.Type)) continue;
                any = true;
                SiteDef site = d;
                float value = s.Goods.Value(g => Prices.Price(g, c, ev));
                var item = new NativeItem(d.Name, $"{StatusLine(d, s)}. Chon de xem kho.") { AltTitle = $"~${value:N0}  >" };
                item.Activated += (o, e) => { _cur = site; _curOnSite = false; Open(_goodsMenu, _supply); };
                m.Add(item);
            }
            if (!any) Info(m, "Chua co co so san xuat", "Mua trang trai, trai chan nuoi, nha may hoac kho phan phoi trong 'Mua co so moi'.");
        }

        // Trình tạo tuyến mới
        private int _rFrom, _rTo, _rGood, _rQty = 2;
        private static readonly int[] RouteQty = { 50, 100, 200, 500, 1000, 2000 };

        private void BuildRoutes(NativeMenu m)
        {
            var producers = SitesList.Where(d => Owned.ContainsKey(d.Id) && Supply.HasGoods(d.Type)).ToList();
            var targets = SitesList.Where(d => Owned.ContainsKey(d.Id) && (Supply.HasGoods(d.Type) || IsRetail(d))).ToList();

            if (Routes.Count == 0) Info(m, "Chua co tuyen nao", "Tao tuyen o ben duoi: chon noi lay, noi giao, mat hang va so luong moi ngay.");
            foreach (Route r in Routes.ToList())
            {
                SiteDef a = SitesList.FirstOrDefault(x => x.Id == r.From), b = SitesList.FirstOrDefault(x => x.Id == r.To);
                if (a == null || b == null) continue;
                Route route = r;
                int cost = Supply.TripCost(Pos(a).DistanceTo(Pos(b)), r.Qty * Goods.Info[r.Good].Weight);
                var item = new NativeListItem<string>($"{(r.Paused ? "~c~" : "")}{a.Name} -> {b.Name}",
                    $"{r.Qty} {Goods.Info[r.Good].Unit} {Goods.Name(r.Good).ToLowerInvariant()} moi ngay, phi cho ~${cost:N0}/ngay. Trai/phai de chon, Enter de thuc hien.",
                    r.Paused ? "Bat lai" : "Tam dung", "Xoa tuyen");
                item.Activated += (o, e) =>
                {
                    if (item.SelectedIndex == 0) route.Paused = !route.Paused; else Routes.Remove(route);
                    SaveAll();
                    Refresh();
                };
                m.Add(item);
            }

            m.Add(new NativeSeparatorItem("Tao tuyen moi"));
            if (producers.Count == 0 || targets.Count < 2) { Info(m, "Can it nhat 1 co so san xuat va 1 noi nhan", ""); return; }
            _rFrom = Math.Min(_rFrom, producers.Count - 1);
            _rTo = Math.Min(_rTo, targets.Count - 1);
            var from = new NativeListItem<string>("Lay tu", "Co so san xuat / kho.", producers.Select(x => x.Name).ToArray()) { SelectedIndex = _rFrom };
            from.ItemChanged += (o, e) => _rFrom = from.SelectedIndex;
            var to = new NativeListItem<string>("Giao toi", "Cua hang / nha hang / bar (thanh mon ban) hoac co so san xuat / kho.", targets.Select(x => x.Name).ToArray()) { SelectedIndex = _rTo };
            to.ItemChanged += (o, e) => _rTo = to.SelectedIndex;
            var good = new NativeListItem<string>("Mat hang", "", Goods.All.Select(Goods.Name).ToArray()) { SelectedIndex = Math.Min(_rGood, Goods.All.Length - 1) };
            good.ItemChanged += (o, e) => _rGood = good.SelectedIndex;
            var qty = new NativeListItem<int>("So luong moi ngay", "", RouteQty) { SelectedIndex = Math.Min(_rQty, RouteQty.Length - 1) };
            qty.ItemChanged += (o, e) => _rQty = qty.SelectedIndex;
            m.Add(from); m.Add(to); m.Add(good); m.Add(qty);
            Action(m, "~g~Tao tuyen~s~", "Xe chay moi ngay sau khi cac co so san xuat xong.", "", () =>
            {
                SiteDef a = producers[from.SelectedIndex], b = targets[to.SelectedIndex];
                Good g = Goods.All[good.SelectedIndex];
                if (a == b) { Notification.Show("Noi lay va noi giao phai khac nhau."); return; }
                if (IsRetail(b) && Supply.RetailUnits(b.Type, g) <= 0) { Notification.Show($"~o~{b.Name} khong dung {Goods.Name(g).ToLowerInvariant()}."); return; }
                Routes.Add(new Route { From = a.Id, To = b.Id, Good = g, Qty = qty.SelectedItem });
                SaveAll();
                Notification.Show($"~g~Da tao tuyen~s~ {a.Name} -> {b.Name}: {qty.SelectedItem} {Goods.Info[g].Unit} {Goods.Name(g).ToLowerInvariant()}/ngay.");
                Refresh();
            });
        }

        private void BuildContracts(NativeMenu m)
        {
            if (Contracts.Count == 0) { Info(m, "Chua co hop dong", "Loi moi hop dong se gui ve dien thoai khi ban co co so san xuat."); return; }
            m.Add(new NativeSeparatorItem("Loi moi"));
            foreach (Contract c in Contracts.Where(x => !x.Accepted).ToList())
            {
                Contract con = c;
                Action(m, $"{c.Buyer}: {Goods.Name(c.Good)}", $"{c.QtyPerDay} {Goods.Info[c.Good].Unit}/ngay trong {c.DaysLeft} ngay, gia ${c.Price:0.##}/{Goods.Info[c.Good].Unit} " +
                    $"(~${c.QtyPerDay * c.Price * c.DaysLeft:N0}). Hang lay tu kho cac co so cua ban (uu tien kho phan phoi). Giao thieu bi phat 50%; thieu 3 lan bi huy. Het han nhan sau {c.Expire} ngay.",
                    "Nhan", () => { con.Accepted = true; SaveAll(); Notification.Show($"~g~Da ky hop dong voi {con.Buyer}."); Refresh(); });
            }
            m.Add(new NativeSeparatorItem("Dang thuc hien"));
            foreach (Contract c in Contracts.Where(x => x.Accepted))
                Info(m, $"{c.Buyer}: {Goods.Name(c.Good)}", $"{c.QtyPerDay} {Goods.Info[c.Good].Unit}/ngay, gia ${c.Price:0.##}, giao thieu {c.Missed} lan.", $"con {c.DaysLeft} ngay");
        }

        private void BuildMarket(NativeMenu m)
        {
            CycleKind c = CityEconomy.Cycle(Today);
            WeekEvent ev = CityEconomy.EventOf(Today);
            m.Name = $"Kinh te {CityEconomy.CycleName(c)}" + (ev != WeekEvent.None ? $" - {CityEconomy.EventName(ev)}" : "");
            m.Add(new NativeSeparatorItem("Nguyen lieu"));
            foreach (Good g in Goods.All.Where(x => Goods.Info[x].Raw)) MarketRow(m, g, c, ev);
            m.Add(new NativeSeparatorItem("Thanh pham"));
            foreach (Good g in Goods.All.Where(x => !Goods.Info[x].Raw)) MarketRow(m, g, c, ev);
        }

        private void MarketRow(NativeMenu m, Good g, CycleKind c, WeekEvent ev)
        {
            float p = Prices.Price(g, c, ev), b = Goods.Info[g].Price;
            string trend = p > b * 1.05f ? "~g~^~s~" : p < b * 0.95f ? "~r~v~s~" : "=";
            Info(m, Goods.Name(g), $"Gia goc ${b:0.00}. Ban ban gan day: {Prices.Sold[(int)g]:N0} {Goods.Info[g].Unit} (ban nhieu thi rot gia, toi da -40%). Hu {Goods.Info[g].SpoilPct:0}%/ngay neu khong co kho lanh.",
                $"{trend} ${p:0.00}/{Goods.Info[g].Unit}");
        }

        private void BuildShop(NativeMenu m)
        {
            Ped player = ModUtil.PlayerPed;
            foreach (BizType t in Enum.GetValues(typeof(BizType)))
            {
                bool header = false;
                foreach (SiteDef d in SitesList)
                {
                    if (d.Type != t || Owned.ContainsKey(d.Id)) continue;
                    if (!header) { m.Add(new NativeSeparatorItem(Sites.TypeName(t))); header = true; }
                    SiteDef site = d;
                    var item = new NativeItem(d.Name, $"{Describe(d)} Chon de chi duong; toi noi nhan E de mua.") { AltTitle = $"${d.Price:N0} - {Pos(d).DistanceTo(player.Position) / 1000f:0.0} km" };
                    item.Activated += (o, e) => { Notification.Show(WaypointTo(site)); _pool.HideAll(); };
                    m.Add(item);
                }
            }
        }

        private void BuildTools(NativeMenu m)
        {
            Info(m, "Huong dan nhanh", "E tai co so: mo menu co so (mua, lay tien, xe cho hang). F9: trung tam dieu khien. Muc co dau ~o~!~s~ la viec can xu ly. " +
                "Backspace: quay lai. Trai / phai: doi lua chon.");
            Vector3Text(out string here);
            Info(m, "Vi tri hien tai", here);
            m.Add(new NativeSeparatorItem("Dat lai vi tri co so (dung tai dung cho roi chon)"));
            foreach (SiteDef d in SitesList)
            {
                SiteDef site = d;
                Action(m, d.Name, $"{Sites.TypeName(d.Type)} - dat tai cho ban dang dung (ghi de vi tri mac dinh).", $"{Pos(d).DistanceTo(ModUtil.PlayerPed.Position):0}m",
                    () => { MoveSite(site, ModUtil.PlayerPed.Position); Refresh(); });
            }
        }

        private static void Vector3Text(out string s)
        {
            var p = ModUtil.PlayerPed.Position;
            s = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0}, {1:0.0}, {2:0.0}", p.X, p.Y, p.Z);
        }
    }
}
