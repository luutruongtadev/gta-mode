using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;
using LemonUI.Menus;
using CoreInv = GtaMods.Core.Inventory;

namespace Business
{
    public partial class Main
    {
        private static readonly string[] PriceNames = { "Thap", "Vua", "Cao" };

        // ------------------------------------------------------------------ menu tổng (F9)

        private void OpenManager()
        {
            EnsureCharacter();
            _manager.Clear();
            int totalSafe = Owned.Values.Sum(s => Math.Max(0, s.Safe));
            _manager.Name = $"{Owned.Count} co so - ket ${totalSafe:N0}";

            if (Owned.Count == 0)
                _manager.Add(new NativeItem("Chua co co so nao", "Tim bieu tuong $ mau xanh la tren ban do, toi tan noi va nhan E de mua."));

            foreach (BizType t in Enum.GetValues(typeof(BizType)))
            {
                var mine = SitesList.Where(d => d.Type == t && Owned.ContainsKey(d.Id)).ToList();
                if (mine.Count == 0) continue;
                _manager.Add(new NativeSeparatorItem(Sites.TypeName(t)));
                foreach (SiteDef d in mine)
                {
                    BizState s = Owned[d.Id];
                    var item = new NativeItem(d.Name, StatusLine(d, s)) { AltTitle = $"${s.Safe:N0}" };
                    SiteDef site = d;
                    item.Activated += (o, e) => OpenSite(site, onSite: false);
                    _manager.Add(item);
                }
            }

            _manager.Add(new NativeSeparatorItem("Cong cu"));
            var place = new NativeItem("Dat lai vi tri co so", "Dung tai dung cho (quay / cua) roi chon co so de dat vi tri moi. Dung khi toa do mac dinh chua chuan.");
            place.Activated += (o, e) => OpenPlacement();
            _manager.Add(place);
            _manager.Visible = true;
        }

        private static string StatusLine(SiteDef d, BizState s)
        {
            switch (d.Type)
            {
                case BizType.Rental:
                    return $"{s.Tenants.Count(t => !t.Applicant)}/{Rules.Capacity(d, s)} can co nguoi thue, uy tin {s.Reputation}";
                case BizType.ChopShop:
                    return $"Do nong {s.Heat}/100" + (s.ClosedDays > 0 ? $", dong cua {s.ClosedDays} ngay" : "") + $", da nhan {s.Delivered} xe hom nay";
                default:
                    return $"Kho {s.Stock}/{Rules.Capacity(d, s)}{(s.Pending > 0 ? $" (+{s.Pending} dang ve)" : "")}, danh tieng {s.Reputation}, {s.Staff} nhan vien";
            }
        }

        private void OpenPlacement()
        {
            Menu.Clear();
            Menu.Name = "Dat lai vi tri (ghi de mac dinh)";
            Vector3Text(out string here);
            Menu.Add(new NativeItem("Vi tri hien tai", here));
            foreach (SiteDef d in SitesList)
            {
                SiteDef site = d;
                var item = new NativeItem(d.Name, $"{Sites.TypeName(d.Type)} - dat tai cho ban dang dung") { AltTitle = $"{Main.Pos(d).DistanceTo(ModUtil.PlayerPed.Position):0}m" };
                item.Activated += (o, e) => MoveSite(site, ModUtil.PlayerPed.Position);
                Menu.Add(item);
            }
            _manager.Visible = false;
            Menu.Visible = true;
        }

        private static void Vector3Text(out string s)
        {
            var p = ModUtil.PlayerPed.Position;
            s = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0}, {1:0.0}, {2:0.0}", p.X, p.Y, p.Z);
        }

        // ------------------------------------------------------------------ menu một cơ sở

        internal void OpenSite(SiteDef d, bool onSite)
        {
            BizState s = StateOf(d);
            Menu.Clear();
            Menu.BannerText.Text = Sites.TypeName(d.Type).Length > 16 ? "Kinh doanh" : Sites.TypeName(d.Type);
            Menu.Name = d.Name;

            if (s == null) BuildBuy(d, onSite);
            else BuildOwned(d, s, onSite);

            _manager.Visible = false;
            Menu.Visible = true;
        }

        private void BuildBuy(SiteDef d, bool onSite)
        {
            Menu.Add(new NativeItem("Gia mua", Describe(d)) { AltTitle = $"${d.Price:N0}" });
            if (!onSite)
            {
                Menu.Add(new NativeItem("Toi tan noi de mua", "Mua truc tiep tai co so."));
                return;
            }
            var buy = new NativeItem("Mua co so nay", "Tra bang tien ngan hang (neu co mod Economy), khong du thi tien mat.") { AltTitle = $"${d.Price:N0}" };
            buy.Activated += (o, e) =>
            {
                if (!Pay(d.Price, "mua " + d.Name)) return;
                var st = new BizState { Id = d.Id, Staff = d.Type == BizType.Rental ? 0 : 1 };
                if (d.Type != BizType.Rental && d.Type != BizType.ChopShop) st.Stock = Rules.Capacity(d, st) / 2;
                if (d.Type == BizType.Rental)
                    for (int i = 0; i < d.BaseDemand / 2; i++) st.Tenants.Add(Sim.NewTenant(Rng, Rules.ByType[BizType.Rental].Prices[1]));
                Owned[d.Id] = st;
                SaveAll();
                RefreshBlip(d);
                Menu.Visible = false;
                QueueCutscene(() => PlayBuyCutscene(d));
            };
            Menu.Add(buy);
        }

        private static string Describe(SiteDef d)
        {
            switch (d.Type)
            {
                case BizType.Store: return "Ban hang moi ngay. Nhap hang, chinh gia, thue nhan vien va bao ve.";
                case BizType.Restaurant: return "Can nguyen lieu: mua si hoac giao thit / ca ban san / cau duoc (re hon).";
                case BizType.Bar: return "Dong khach ban dem, cuoi tuan dong hon. Hay co au da - nen thue bao ve.";
                case BizType.Rental: return $"{d.BaseDemand} can ho. Nguoi thue tra tien theo tuan; gap ho tai toa nha de thu no, sua chua, duyet nguoi moi.";
                default: return "Giao xe trom toi xuong de ban. Mua xuong: gia cao hon, don dat hang moi ngay, nhung co do nong va nguy co bi dot kich.";
            }
        }

        private void BuildOwned(SiteDef d, BizState s, bool onSite)
        {
            TypeRules t = Rules.ByType[d.Type];
            Menu.Add(new NativeItem("Tinh trang", StatusLine(d, s)) { AltTitle = $"Lai tong ${s.TotalProfit:N0}" });

            // Két
            var safe = new NativeItem(onSite ? "Lay tien trong ket" : $"Chuyen khoan ve ngan hang (phi {Rules.TransferFee * 100:0}%)",
                onSite ? "Lay tien mat (mien phi)." : "Can mod Economy. Hoac toi tan noi lay tien mat mien phi.") { AltTitle = $"${s.Safe:N0}" };
            safe.Activated += (o, e) => TakeSafe(d, s, onSite);
            Menu.Add(safe);

            switch (d.Type)
            {
                case BizType.Rental: BuildRental(d, s); break;
                case BizType.ChopShop: BuildChop(d, s); break;
                default: BuildRetail(d, s, t, onSite); break;
            }

            BuildPerks(d, s, onSite);
            BuildFinance(d, s, onSite);
            Menu.Add(new NativeItem("Bao cao 7 ngay", ReportText(d, s)) { AltTitle = s.History.Count > 0 ? $"${s.History.Sum() / s.History.Count:N0}/ngay" : "" });

            // Nâng cấp kho
            if (s.Level < 3)
            {
                int cost = t.UpgradeCost[s.Level - 1];
                string what = d.Type == BizType.Rental ? "+2 can ho" : d.Type == BizType.ChopShop ? "mo rong xuong" : $"kho {Rules.ByType[d.Type].Capacity[s.Level]}";
                var up = new NativeItem($"Nang cap len cap {s.Level + 1}", what) { AltTitle = $"${cost:N0}" };
                up.Activated += (o, e) =>
                {
                    if (!Pay(cost, "nang cap")) return;
                    s.Level++;
                    s.Upgrades += cost;
                    SaveAll();
                    OpenSite(d, onSite);
                };
                Menu.Add(up);
            }

            int back = Rules.SellBackPrice(d, s) - s.Loan;
            var sell = new NativeItem("Ban lai co so", "Nhan 70% gia mua + 50% tien nang cap, tru no vay. Tien trong ket cung duoc tra lai.") { AltTitle = $"${back:N0}" };
            sell.Activated += (o, e) =>
            {
                if (Game.GameTime > _sellConfirm) { _sellConfirm = Game.GameTime + 5000; Notification.Show("~o~Nhan lan nua de xac nhan ban."); return; }
                int total = back + Math.Max(0, s.Safe);
                if (total < 0) { Notification.Show("~r~No vay lon hon gia ban.~s~ Tra bot no truoc da."); return; }
                if (!ModBus.DepositToBank(total)) Game.Player.Money += total;
                Owned.Remove(d.Id);
                SaveAll();
                RefreshBlip(d);
                Menu.Visible = false;
                Notification.Show($"Da ban {d.Name}, nhan ${total:N0}.");
            };
            Menu.Add(sell);
        }

        private int _sellConfirm;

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
            OpenSite(d, onSite);
        }

        private void BuildRetail(SiteDef d, BizState s, TypeRules t, bool onSite)
        {
            var price = new NativeListItem<string>("Muc gia", $"Thap ${t.Prices[0]} / Vua ${t.Prices[1]} / Cao ${t.Prices[2]}. Gia cao: it khach, giam danh tieng.", PriceNames)
            { SelectedIndex = s.PriceLevel };
            price.ItemChanged += (o, e) => { s.PriceLevel = price.SelectedIndex; SaveAll(); };
            Menu.Add(price);

            var staff = new NativeListItem<int>("Nhan vien", $"Moi nguoi phuc vu {t.StaffCapacity}/ngay, luong ${t.Wage}/ngay. 0 = dong cua.", 0, 1, 2, 3)
            { SelectedIndex = s.Staff };
            staff.ItemChanged += (o, e) => { s.Staff = staff.SelectedItem; SaveAll(); };
            Menu.Add(staff);

            var guard = new NativeCheckboxItem("Thue bao ve", $"${t.GuardWage}/ngay. Giam nguy co {(d.Type == BizType.Bar ? "au da" : "bi cuop")} con 1/4.", s.Guard);
            guard.CheckboxChanged += (o, e) => { s.Guard = guard.Checked; SaveAll(); };
            Menu.Add(guard);

            var auto = new NativeCheckboxItem("Tu dong nhap hang", "Kho duoi 30% thi tu dat day kho, tra bang tien trong ket.", s.AutoRestock);
            auto.CheckboxChanged += (o, e) => { s.AutoRestock = auto.Checked; SaveAll(); };
            Menu.Add(auto);

            Market m = MarketFor(d, Today);
            float unit = Sim.UnitCost(d, s, Today, m);
            var order = new NativeListItem<string>("Nhap hang (ve hom sau)", $"Gia si hom nay ${unit:0.0}/mon (chi so tuan x{Rules.PriceIndex(Today):0.00}" +
                (m.Discount > 0 ? $", chiet khau chuoi -{m.Discount * 100:0}%" : "") + "). Ban o gan thi thay xe hang toi giao.",
                "25% kho", "50% kho", "Day kho");
            order.Activated += (o, e) =>
            {
                int cap = Rules.Capacity(d, s);
                int want = order.SelectedIndex == 0 ? cap / 4 : order.SelectedIndex == 1 ? cap / 2 : cap;
                int cost = Sim.Order(d, s, want, Today, out int qty, m);
                if (qty <= 0) { Notification.Show("Kho da day."); return; }
                if (!Pay(cost, "nhap hang")) return;
                s.Pending += qty;
                s.DeliveryDue = true;
                SaveAll();
                Notification.Show($"Da dat {qty} mon (${cost:N0}), hang ve vao ngay mai.");
                OpenSite(d, onSite);
            };
            Menu.Add(order);

            if (d.Type == BizType.Restaurant && onSite) AddIngredientDelivery(d, s, onSite);
            BuildStrategy(d, s, t, onSite, m);
        }

        // ------------------------------------------------------------------ chiến lược (cửa hàng / nhà hàng / bar)

        private void BuildStrategy(SiteDef d, BizState s, TypeRules t, bool onSite, Market m)
        {
            Menu.Add(new NativeSeparatorItem("Chien luoc"));
            int dow = (int)World.CurrentDate.DayOfWeek;
            float demand = Sim.ExpectedDemand(d, s, s.PriceLevel, dow, m);
            int cap = Sim.ServiceCapacity(d, s);
            Menu.Add(new NativeItem("Thi truong hom nay", $"Kinh te {CityEconomy.CycleName(m.Cycle)}" +
                (m.Event != WeekEvent.None ? $", {CityEconomy.EventName(m.Event)} ({CityEconomy.EventDesc(m.Event)})" : "") +
                (m.SameTypeNearby > 0 ? $", {m.SameTypeNearby} co so cung nganh cua ban gan day chia khach" : "") +
                (s.RivalDays > 0 ? $", DOI THU {Strategy.RivalNames[s.RivalId]} dang gianh khach" : "") + ".")
            { AltTitle = $"~{(int)demand} khach / suc phuc vu {cap}" });

            var tier = new NativeListItem<string>("Dinh vi", "Binh dan: gia x0.8, dong khach, hop khu ngheo. Cao cap: gia x1.5, hang nhap dat, it khach, can danh tieng >= 60, " +
                "de bi cuop hon - hop khu giau va co so luon qua tai.", Strategy.TierNames) { SelectedIndex = s.Tier };
            tier.ItemChanged += (o, e) => { s.Tier = tier.SelectedIndex; SaveAll(); };
            Menu.Add(tier);

            var wage = new NativeListItem<string>("Muc luong nhan vien", $"Tinh than hien tai {s.Morale}/100. Luong thap: tinh than giam, phuc vu cham, co the DINH CONG. " +
                "Luong cao: x1.3 chi phi, tinh than len 100.", Strategy.WageNames) { SelectedIndex = s.Wage };
            wage.ItemChanged += (o, e) => { s.Wage = wage.SelectedIndex; SaveAll(); };
            Menu.Add(wage);

            var mgr = new NativeCheckboxItem("Thue quan ly", $"${Strategy.ManagerWage}/ngay. Tu chon muc gia co lai nhat moi ngay, tu nhap hang, tu goi tho sua thiet bi.", s.Manager);
            mgr.CheckboxChanged += (o, e) => { s.Manager = mgr.Checked; if (s.Manager) s.AutoRestock = true; SaveAll(); };
            Menu.Add(mgr);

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
                OpenSite(d, onSite);
            };
            Menu.Add(ad);

            int repair = Finance.RepairCost(d, s);
            var fix = new NativeItem("Thiet bi", $"Tinh trang {s.Condition}%{(s.Broken ? " - DANG HONG, chi phuc vu duoc mot nua" : "")}. Duoi 40% de hong. " +
                (onSite ? "Goi tho sua: tho se toi tan noi." : "Goi tho sua tu xa.")) { AltTitle = repair > 0 ? $"Sua ${repair:N0}" : "Tot", Enabled = repair > 0 };
            fix.Activated += (o, e) =>
            {
                if (!Pay(repair, "sua thiet bi")) return;
                RequestRepair(d, s);
                OpenSite(d, onSite);
            };
            Menu.Add(fix);

            if (s.RivalDays > 0)
            {
                int buy = Strategy.RivalBuyout(d);
                var rival = new NativeItem($"Doi thu: {Strategy.RivalNames[s.RivalId]}", $"Gianh khach con {s.RivalDays} ngay. Mua lai de dong cua ho ngay (hoac toi quay hang cua ho gan co so)." )
                { AltTitle = $"Mua lai ${buy:N0}" };
                rival.Activated += (o, e) =>
                {
                    if (!Pay(buy, "mua lai doi thu")) return;
                    s.RivalDays = 0;
                    SaveAll();
                    Notification.Show($"~g~Da mua lai {Strategy.RivalNames[s.RivalId]}.~s~ Khach quay ve voi ban.");
                    OpenSite(d, onSite);
                };
                Menu.Add(rival);
            }
            if (s.StrikeDays > 0)
            {
                var strike = new NativeItem("Nhan vien dang dinh cong", "Dong y tang luong len muc Cao de ho quay lai lam ngay. Hoac toi tan noi noi chuyen voi ho.") { AltTitle = "Tang luong" };
                strike.Activated += (o, e) => { ResolveStrike(s, raise: true); OpenSite(d, onSite); };
                Menu.Add(strike);
            }
        }

        // ------------------------------------------------------------------ nâng cấp theo ngành

        private void BuildPerks(SiteDef d, BizState s, bool onSite)
        {
            Menu.Add(new NativeSeparatorItem("Nang cap"));
            foreach (PerkDef p in Perks.For(d.Type))
            {
                bool has = Perks.Has(s, p.Bit);
                var item = new NativeItem(p.Name, p.Desc) { AltTitle = has ? "Da co" : $"${p.Cost:N0}", Enabled = !has };
                PerkDef perk = p;
                item.Activated += (o, e) =>
                {
                    if (!Pay(perk.Cost, perk.Name)) return;
                    s.Perks |= (int)perk.Bit;
                    s.Upgrades += perk.Cost;
                    SaveAll();
                    Notification.Show($"~g~Da lap: {perk.Name}.");
                    RefreshDressing();
                    OpenSite(d, onSite);
                };
                Menu.Add(item);
            }
        }

        // ------------------------------------------------------------------ tài chính

        private void BuildFinance(SiteDef d, BizState s, bool onSite)
        {
            Menu.Add(new NativeSeparatorItem("Tai chinh"));
            var ins = new NativeCheckboxItem("Bao hiem", $"${Finance.InsurancePremium(d):N0}/ngay. Boi thuong {Finance.InsuranceCover * 100:0}% thiet hai khi bi cuop / au da / dot kich.", s.Insured);
            ins.CheckboxChanged += (o, e) => { s.Insured = ins.Checked; SaveAll(); };
            Menu.Add(ins);

            var tax = new NativeCheckboxItem("Khai gian thue", $"Thue moi tuan {Finance.TaxRate * 100:0}% loi nhuan. Khai gian chi nop {Finance.EvadeRate * 100:0}%, " +
                $"nhung {Finance.AuditChance * 100:0}% bi thanh tra: phat gap 3 phan tron thue va mat danh tieng.", s.TaxEvade);
            tax.CheckboxChanged += (o, e) => { s.TaxEvade = tax.Checked; SaveAll(); };
            Menu.Add(tax);

            if (s.AuditFine > 0)
            {
                var fine = new NativeItem("Nop phat thanh tra", $"Qua 3 ngay khong nop se bi cuong che gap doi. Toi tan noi de gap thanh tra (co the hoi lo).") { AltTitle = $"${s.AuditFine:N0}" };
                fine.Activated += (o, e) =>
                {
                    if (!Pay(s.AuditFine, "nop phat")) return;
                    s.AuditFine = 0; s.AuditDays = 0;
                    SaveAll();
                    Notification.Show("Da nop phat thanh tra thue.");
                    OpenSite(d, onSite);
                };
                Menu.Add(fine);
            }

            int max = Finance.MaxLoan(d);
            var borrow = new NativeItem("Vay ngan hang $25,000", $"Lai {Finance.LoanDailyInterest * 100:0.0}%/ngay tru tu ket. Vay toi da ${max:N0}. Ket am nhieu ngay thi nguoi cua ngan hang toi doi no.")
            { AltTitle = $"No ${s.Loan:N0}", Enabled = s.Loan + 25000 <= max };
            borrow.Activated += (o, e) =>
            {
                s.Loan += 25000;
                if (!ModBus.DepositToBank(25000)) Game.Player.Money += 25000;
                SaveAll();
                Notification.Show($"~g~Da vay $25,000.~s~ Tong no: ${s.Loan:N0}.");
                OpenSite(d, onSite);
            };
            Menu.Add(borrow);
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
                    OpenSite(d, onSite);
                };
                Menu.Add(repay);
            }
        }

        private static string ReportText(SiteDef d, BizState s)
        {
            if (s.History.Count == 0) return "Chua co so lieu - doi het ngay dau tien.";
            var sb = new System.Text.StringBuilder("Lai tung ngay: ");
            for (int i = 0; i < s.History.Count; i++) sb.Append(i > 0 ? ", " : "").Append(s.History[i] >= 0 ? "+" : "-").Append('$').Append(Math.Abs(s.History[i]).ToString("N0"));
            sb.Append($". Tinh than {s.Morale}, thiet bi {s.Condition}%, danh tieng {s.Reputation}");
            if (s.Loan > 0) sb.Append($", no ${s.Loan:N0}");
            return sb.Append('.').ToString();
        }

        /// <summary>Nhà hàng: giao thịt / cá săn - câu được (kho đồ chung) làm nguyên liệu. 1 kg = 4 suất.</summary>
        private void AddIngredientDelivery(SiteDef d, BizState s, bool onSite)
        {
            Container bag = WeaponRules.PlayerContainer?.Invoke() ?? CoreInv.TryGetLoaded(CoreInv.PlayerContainerId(Character.Current));
            var food = bag == null ? new List<ItemStack>() : bag.Items.Where(i => i.Id == CoreInv.MeatId || i.Id == CoreInv.FishId).ToList();
            float kg = food.Sum(CoreInv.StackWeight);
            var item = new NativeItem("Giao nguyen lieu tu tui", food.Count == 0
                ? "Khong co thit / ca trong tui. Di san ban, cau ca (mod HuntingFishing)."
                : $"{food.Count} mon, {kg:0.0} kg -> khoang {(int)(kg * 4)} suat (khong ton tien mua si).") { Enabled = food.Count > 0, AltTitle = $"{kg:0.0} kg" };
            item.Activated += (o, e) =>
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
                OpenSite(d, onSite);
            };
            Menu.Add(item);
        }

        private void BuildRental(SiteDef d, BizState s)
        {
            TypeRules t = Rules.ByType[BizType.Rental];
            var price = new NativeListItem<string>("Muc tien thue", $"Thap ${t.Prices[0]} / Vua ${t.Prices[1]} / Cao ${t.Prices[2]} moi tuan. Re thi nhieu nguoi xin thue.", PriceNames)
            { SelectedIndex = s.PriceLevel };
            price.ItemChanged += (o, e) => { s.PriceLevel = price.SelectedIndex; SaveAll(); };
            Menu.Add(price);

            Menu.Add(new NativeSeparatorItem("Nguoi thue (gap tai toa nha de noi chuyen)"));
            if (s.Tenants.Count == 0) Menu.Add(new NativeItem("(Chua co ai)", "Cho nguoi xin thue - giam tien thue de thu hut."));
            foreach (Tenant tn in s.Tenants.ToList())
            {
                string info = tn.Applicant
                    ? $"Xin thue ${tn.Rent}/tuan. {TenantImpression(tn)}"
                    : $"${tn.Rent}/tuan, no ${tn.Debt}, hai long {tn.Mood}/100{(tn.Repair ? ", DANG CAN SUA CHUA" : "")}";
                var item = new NativeItem(tn.Applicant ? $"[Xin thue] {tn.Name}" : tn.Name, info)
                { AltTitle = tn.Applicant ? "cho duyet" : tn.Debt > 0 ? $"no ${tn.Debt}" : "" };
                Tenant tenant = tn;
                if (tn.Applicant)
                    item.Activated += (o, e) => { AcceptApplicant(s, tenant); OpenSite(d, false); };
                Menu.Add(item);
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

        private void BuildChop(SiteDef d, BizState s)
        {
            var staff = new NativeListItem<int>("Tho", $"Moi tho: nhan them 2 xe/ngay, luong ${Rules.ByType[BizType.ChopShop].Wage}/ngay.", 0, 1, 2, 3)
            { SelectedIndex = s.Staff };
            staff.ItemChanged += (o, e) => { s.Staff = staff.SelectedItem; SaveAll(); };
            Menu.Add(staff);

            Menu.Add(new NativeItem("Don dat hang hom nay (+50%)", string.Join(", ", s.Contracts.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))));

            int bribe = Sim.BribeCost(s.Heat);
            var b = new NativeItem("Hoi lo canh sat", $"Dua do nong ve 0. Do nong tren 50 la bat dau co nguy co dot kich.") { AltTitle = $"${bribe:N0}", Enabled = s.Heat > 0 };
            b.Activated += (o, e) =>
            {
                if (!Pay(bribe, "hoi lo")) return;
                s.Heat = 0;
                SaveAll();
                Notification.Show("Canh sat khu vuc se 'nham mat' mot thoi gian.");
                OpenSite(d, false);
            };
            Menu.Add(b);

            var close = new NativeItem("Tam dong cua 3 ngay", "Nguoi do nong nhanh hon, khong nhan xe.") { Enabled = s.ClosedDays == 0 };
            close.Activated += (o, e) => { s.ClosedDays = 3; SaveAll(); OpenSite(d, false); };
            Menu.Add(close);
        }
    }
}
