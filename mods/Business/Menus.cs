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
                Notification.Show($"~g~Ban da mua {d.Name}!~s~ Nhan F9 de quan ly.");
                OpenSite(d, true);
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

            // Nâng cấp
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

            int back = Rules.SellBackPrice(d, s);
            var sell = new NativeItem("Ban lai co so", "Nhan 70% gia mua + 50% tien nang cap. Tien trong ket cung duoc tra lai.") { AltTitle = $"${back:N0}" };
            sell.Activated += (o, e) =>
            {
                if (Game.GameTime > _sellConfirm) { _sellConfirm = Game.GameTime + 5000; Notification.Show("~o~Nhan lan nua de xac nhan ban."); return; }
                int total = back + Math.Max(0, s.Safe);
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

            float idx = Rules.PriceIndex(_lastDay);
            var order = new NativeListItem<string>("Nhap hang (ve hom sau)", $"Gia si tuan nay x{idx:0.00} (${t.UnitCost * idx:0.0}/mon). Tra bang ngan hang / tien mat.",
                "25% kho", "50% kho", "Day kho");
            order.Activated += (o, e) =>
            {
                int cap = Rules.Capacity(d, s);
                int want = order.SelectedIndex == 0 ? cap / 4 : order.SelectedIndex == 1 ? cap / 2 : cap;
                int cost = Sim.Order(d, s, want, _lastDay, out int qty);
                if (qty <= 0) { Notification.Show("Kho da day."); return; }
                if (!Pay(cost, "nhap hang")) return;
                s.Pending += qty;
                SaveAll();
                Notification.Show($"Da dat {qty} mon (${cost:N0}), hang ve vao ngay mai.");
                OpenSite(d, onSite);
            };
            Menu.Add(order);

            if (d.Type == BizType.Restaurant && onSite) AddIngredientDelivery(d, s, onSite);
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
