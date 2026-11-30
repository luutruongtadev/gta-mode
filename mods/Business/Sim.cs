using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Business
{
    // =====================================================================================
    // BỘ TÍNH TOÁN KINH DOANH – code thuần (không gọi hàm GTA) -> có test tự động trong tests/.
    // Mọi ngành chỉ tính MỘT LẦN MỖI NGÀY TRONG GAME.
    // =====================================================================================

    public enum BizType { Store, Restaurant, Bar, Rental, ChopShop, Farm, Ranch, Factory, FoodPlant, Warehouse }

    /// <summary>Định nghĩa một cơ sở (cố định, đặt lại vị trí được trong game).</summary>
    public sealed class SiteDef
    {
        public string Id, Name;
        public BizType Type;
        public float X, Y, Z;
        public int Price;
        public int BaseDemand;      // món / suất / khách mỗi ngày; với cho thuê nhà = số căn hộ
        public bool PoorArea;       // khu nghèo: dễ bị cướp / ẩu đả hơn
    }

    /// <summary>Người thuê nhà (có hồ sơ, gặp được ngoài đời khi tới tòa nhà).</summary>
    public sealed class Tenant
    {
        public string Name, Model;
        public int Rent;            // tiền thuê mỗi tuần
        public int Reliability;     // 0-100: hay trả đúng hạn
        public int Mood = 70;       // 0-100: hài lòng
        public int Debt;            // nợ tiền thuê
        public int Days;            // số ngày đã thuê
        public bool Repair;         // đang yêu cầu sửa chữa
        public int RepairDays;
        public bool Applicant;      // mới xin thuê, chờ chủ nhà duyệt
    }

    /// <summary>Trạng thái một cơ sở đã mua (lưu ra file).</summary>
    public sealed class BizState
    {
        public string Id;
        public int Stock, Pending, Level = 1, PriceLevel = 1, Staff = 1;
        public bool Guard, AutoRestock = true;
        public int Reputation = 50, Safe, ClosedDays, Heat, Upgrades;
        public long TotalProfit;
        public string Contracts = "";     // xưởng xe: model được đặt hàng hôm nay (cách nhau bởi |)
        public int Delivered;             // xưởng xe: số xe đã nhận hôm nay
        public readonly List<Tenant> Tenants = new List<Tenant>();

        // ---- Chiến lược & kinh tế (Economy.cs)
        public int Tier = 1;              // 0 bình dân, 1 tiêu chuẩn, 2 cao cấp
        public int Wage = 1;              // 0 thấp, 1 vừa, 2 cao
        public int Morale = 70;           // tinh thần nhân viên 0-100
        public int Condition = 100;       // tình trạng thiết bị 0-100
        public bool Broken;               // thiết bị hỏng: chỉ phục vụ được một nửa
        public bool Insured, TaxEvade, Manager;
        public int Loan, LoanLate;        // nợ vay; số ngày két âm khi đang nợ
        public int WeekProfit;            // lãi tuần này (tính thuế)
        public int Perks;                 // bitmask Perk
        public int RivalDays, RivalId;    // đối thủ đang mở gần đây
        public int AdDays, AdBoost, AdKind;
        public int StrikeDays;            // nhân viên đình công
        public int AuditFine, AuditDays;  // tiền phạt thanh tra đang chờ xử lý
        public int Claim;                 // tiền bảo hiểm đang chờ chi trả
        public bool DeliveryDue;          // có xe hàng sắp giao (để hiện cảnh trong game)
        public int RobberyDue;            // đêm qua bị cướp / ẩu đả (cảnh hiện trường + giám định)
        public readonly List<int> History = new List<int>(); // lãi 7 ngày gần nhất

        // ---- Chuỗi cung ứng (Supply.cs)
        public GoodsStore Goods = new GoodsStore();
        public string CropPlan = "VW";    // nông trại: loại cây từng ruộng (V rau, F trái cây, W lúa mì)
        public readonly List<int> FieldDays = new List<int>();
        public int Disease;               // số ngày còn sâu bệnh / dịch bệnh
        public int RecipeOff;             // nhà máy: bitmask công thức đang tắt
        public bool AutoSell;             // tự bán phần dư ra thị trường
        public int Reserve = 200;         // mức giữ lại khi tự bán
        public int LiveSold, LiveRevenue; // bán trực tiếp cho khách bạn thấy trong game (cộng vào ngày)
    }

    public sealed class DayReport
    {
        public int Revenue, Costs, Sold;
        public bool Stockout, Robbed, Incident, Raid, Strike, Broke, RivalOpened, Audited;
        public int Loss, Tax, Spoiled, Demand, Produced;
        public readonly List<string> Notes = new List<string>();
        public int Profit => Revenue - Costs;
    }

    /// <summary>Thông số theo ngành (mặc định theo kế hoạch, nhân hệ số trong Business.ini).</summary>
    public sealed class TypeRules
    {
        public int UnitCost;                 // giá sỉ / nguyên liệu mỗi món
        public int[] Prices;                 // giá bán theo mức thấp / vừa / cao
        public float[] PriceDemand = { 1.3f, 1f, 0.7f };
        public int StaffCapacity, Wage, GuardWage, Upkeep;
        public int[] Capacity = { 300, 600, 1000 };
        public int[] UpgradeCost = { 25000, 60000 };
        public float RiskChance, PoorRiskChance; // cướp (cửa hàng / nhà hàng) hoặc ẩu đả (bar)
        public float DemandScale = 1f;           // nhân với BaseDemand của địa điểm
    }

    public static class Rules
    {
        public static float IncomeMultiplier = 1f;
        public const float GuardRiskFactor = 0.25f;
        public const float TransferFee = 0.03f;
        public const int MaxCatchUpDays = 7;

        public static readonly Dictionary<BizType, TypeRules> ByType = new Dictionary<BizType, TypeRules>
        {
            // Mục tiêu (kế hoạch): cơ sở vận hành tốt lãi khoảng $2k-6k / ngày trong game - đã kiểm bằng test tự động
            [BizType.Store] = new TypeRules { UnitCost = 10, Prices = new[] { 14, 18, 24 }, StaffCapacity = 300, Wage = 300, GuardWage = 400, Upkeep = 200, RiskChance = 0.08f, PoorRiskChance = 0.15f, DemandScale = 4f, Capacity = new[] { 1000, 2000, 3500 } },
            [BizType.Restaurant] = new TypeRules { UnitCost = 14, Prices = new[] { 30, 40, 55 }, StaffCapacity = 150, Wage = 350, GuardWage = 400, Upkeep = 300, RiskChance = 0.05f, PoorRiskChance = 0.10f, DemandScale = 2f, Capacity = new[] { 500, 1000, 1800 } },
            [BizType.Bar] = new TypeRules { UnitCost = 3, Prices = new[] { 8, 12, 18 }, StaffCapacity = 300, Wage = 280, GuardWage = 450, Upkeep = 350, RiskChance = 0.12f, PoorRiskChance = 0.20f, DemandScale = 2f, Capacity = new[] { 1000, 2000, 3500 } },
            [BizType.Rental] = new TypeRules { Prices = new[] { 2200, 3000, 4000 }, Upkeep = 20, UpgradeCost = new[] { 30000, 70000 } },
            [BizType.ChopShop] = new TypeRules { Wage = 250, Upkeep = 250, UpgradeCost = new[] { 40000, 90000 } },
            // Chuỗi cung ứng: Capacity không dùng (kho tính theo hàng hóa); nâng cấp = thêm ruộng / đàn / dây chuyền / sức chứa
            [BizType.Farm] = new TypeRules { Wage = 250, GuardWage = 300, Upkeep = 200, UpgradeCost = new[] { 60000, 120000 } },
            [BizType.Ranch] = new TypeRules { Wage = 260, GuardWage = 300, Upkeep = 250, UpgradeCost = new[] { 80000, 150000 } },
            [BizType.Factory] = new TypeRules { Wage = 300, GuardWage = 350, Upkeep = 400, UpgradeCost = new[] { 90000, 180000 } },
            [BizType.FoodPlant] = new TypeRules { Wage = 280, GuardWage = 350, Upkeep = 350, UpgradeCost = new[] { 80000, 160000 } },
            [BizType.Warehouse] = new TypeRules { Wage = 220, GuardWage = 350, Upkeep = 300, UpgradeCost = new[] { 70000, 140000 } },
        };

        /// <summary>Chỉ số giá sỉ theo tuần (0.85 - 1.20), xác định theo số tuần -> mọi lần chơi giống nhau.</summary>
        public static float PriceIndex(int dayNumber)
        {
            int week = dayNumber / 7;
            double x = Math.Sin(week * 12.9898) * 43758.5453;
            double frac = x - Math.Floor(x);
            return (float)(0.85 + 0.35 * frac);
        }

        public static int SellBackPrice(SiteDef d, BizState s) => (int)(d.Price * 0.7f + s.Upgrades * 0.5f);

        public static int Capacity(SiteDef d, BizState s) =>
            d.Type == BizType.Rental ? d.BaseDemand + (s.Level - 1) * 2
            : Supply.IsProducer(d.Type) ? (int)Supply.WarehouseCapacity(s)
            : ByType[d.Type].Capacity[Math.Max(0, Math.Min(2, s.Level - 1))];
    }

    public static class Sim
    {
        // ------------------------------------------------------------------ bán lẻ: cửa hàng / nhà hàng / bar

        /// <summary>
        /// Mô phỏng một ngày. dayOfWeek: 0 = Chủ nhật ... 6 = Thứ bảy.
        /// m = bối cảnh thị trường (chu kỳ, sự kiện, đối thủ, thuế); null = thị trường trung tính (dùng trong test cân bằng).
        /// </summary>
        public static DayReport SimulateDay(SiteDef d, BizState s, int dayNumber, int dayOfWeek, Random rng, Market m = null)
        {
            var r = new DayReport();

            // Bảo hiểm trả tiền vụ hôm trước (nếu chưa được giám định tận nơi)
            if (s.Claim > 0) { s.Safe += s.Claim; r.Notes.Add($"Bao hiem boi thuong ${s.Claim:N0}"); s.Claim = 0; }

            // Hàng đặt hôm trước về kho (khủng hoảng nguồn cung: xe hàng hay trễ)
            if (s.Pending > 0)
            {
                bool late = m != null && m.Event == WeekEvent.SupplyCrisis && rng.NextDouble() < 0.5;
                if (late) r.Notes.Add("Xe hang giao tre");
                else { s.Stock = Math.Min(Rules.Capacity(d, s), s.Stock + s.Pending); s.Pending = 0; }
            }

            int live = s.LiveRevenue; // tiền khách mua trực tiếp đã vào két trong ngày
            switch (d.Type)
            {
                case BizType.Rental: SimRental(d, s, rng, r); break;
                case BizType.ChopShop: SimChopShop(d, s, rng, r); break;
                case BizType.Farm: case BizType.Ranch: case BizType.Factory: case BizType.FoodPlant: case BizType.Warehouse:
                    Supply.SimProducer(d, s, rng, r, m); break;
                default: SimRetail(d, s, dayNumber, dayOfWeek, rng, r, m); break;
            }
            s.LiveSold = 0; s.LiveRevenue = 0;

            // Chi phí tài chính chung
            if (s.Insured) r.Costs += Finance.InsurancePremium(d);
            if (s.Loan > 0) r.Costs += Finance.LoanInterest(s.Loan);
            if (s.Insured && r.Loss > 0) { s.Claim += (int)(r.Loss * Finance.InsuranceCover); s.RobberyDue = 1; }

            s.Reputation = Clamp(s.Reputation, 0, 100);
            s.Safe += r.Revenue - live - r.Costs - r.Loss;
            s.WeekProfit += r.Profit - r.Loss;

            // Thuế cuối tuần
            if (m != null && m.TaxDay) PayTax(d, s, rng, r);

            // Thanh tra chờ quá 3 ngày -> tự trừ gấp đôi
            if (s.AuditFine > 0 && ++s.AuditDays > 3)
            {
                int fine = s.AuditFine * 2;
                s.Safe -= fine;
                r.Loss += fine;
                r.Notes.Add($"Khong gap thanh tra - bi cuong che ${fine:N0}");
                s.AuditFine = 0; s.AuditDays = 0;
            }

            s.Reputation = Clamp(s.Reputation, 0, 100);
            if (s.Safe < 0)
            {
                s.Reputation = Clamp(s.Reputation - 5, 0, 100);
                r.Notes.Add("Ket am - cham tra luong");
                if (s.Loan > 0 && ++s.LoanLate == 3) r.Notes.Add("No vay qua han - ngan hang se cho nguoi toi doi");
                if (s.Loan > 0 && s.LoanLate >= 7)
                {
                    // Quá hạn lâu: ngân hàng phạt 10% và hạ uy tín
                    s.Loan = (int)(s.Loan * 1.1f);
                    s.LoanLate = 0;
                    s.Reputation = Clamp(s.Reputation - 10, 0, 100);
                    r.Notes.Add($"Ngan hang phat no qua han: no tang len ${s.Loan:N0}");
                }
            }
            else s.LoanLate = 0;

            s.TotalProfit += r.Profit - r.Loss;
            s.History.Add(r.Profit - r.Loss);
            while (s.History.Count > 7) s.History.RemoveAt(0);
            return r;
        }

        private static void PayTax(SiteDef d, BizState s, Random rng, DayReport r)
        {
            int taxable = Math.Max(0, s.WeekProfit);
            s.WeekProfit = 0;
            if (taxable <= 0) return;
            r.Tax = (int)(taxable * (s.TaxEvade ? Finance.EvadeRate : Finance.TaxRate));
            s.Safe -= r.Tax;
            r.Notes.Add($"Nop thue ${r.Tax:N0}" + (s.TaxEvade ? " (khai gian)" : ""));
            if (s.TaxEvade && rng.NextDouble() < Finance.AuditChance)
            {
                r.Audited = true;
                s.AuditFine += Finance.AuditFine(taxable);
                s.AuditDays = 0;
                s.Reputation -= 5;
                r.Notes.Add($"THANH TRA THUE phat hien khai gian: phat ${s.AuditFine:N0} - toi co so de giai quyet");
            }
        }

        /// <summary>Giá sỉ một món hôm nay (chỉ số tuần, định vị, sự kiện, chiết khấu chuỗi).</summary>
        public static float UnitCost(SiteDef d, BizState s, int dayNumber, Market m)
        {
            TypeRules t = Rules.ByType[d.Type];
            float c = t.UnitCost * Rules.PriceIndex(dayNumber) * Strategy.TierUnitCost(s.Tier);
            if (m != null) c *= CityEconomy.EventCost(m.Event, d.Type) * (1f - Math.Max(0f, Math.Min(0.3f, m.Discount)));
            return c;
        }

        /// <summary>Số khách dự kiến (không ngẫu nhiên) ở mức giá priceLevel - dùng cho quản lý tự chọn giá và hiển thị.</summary>
        public static float ExpectedDemand(SiteDef d, BizState s, int priceLevel, int dayOfWeek, Market m)
        {
            TypeRules t = Rules.ByType[d.Type];
            float f = t.PriceDemand[Clamp(priceLevel, 0, 2)] * (0.5f + s.Reputation / 100f);
            if (d.Type == BizType.Bar && (dayOfWeek == 5 || dayOfWeek == 6)) f *= Perks.Has(s, Perk.Special) ? 2f : 1.5f;
            else if (d.Type == BizType.Bar && dayOfWeek == 0) f *= 1.2f;
            f *= Strategy.TierDemand(s.Tier, d.PoorArea, s.Reputation);
            if (Perks.Has(s, Perk.Decor)) f *= 1.1f;
            if (d.Type == BizType.Restaurant && Perks.Has(s, Perk.Special)) f *= 1.15f;
            if (s.AdDays > 0) f *= 1f + s.AdBoost / 100f;
            if (m != null)
            {
                f *= CityEconomy.CycleDemand(m.Cycle) * CityEconomy.EventDemand(m.Event, d.Type);
                f /= 1f + 0.2f * Math.Max(0, m.SameTypeNearby);
            }
            if (s.RivalDays > 0) f *= priceLevel == 0 ? 0.9f : 0.75f;
            return d.BaseDemand * t.DemandScale * f;
        }

        public static int ServiceCapacity(SiteDef d, BizState s)
        {
            TypeRules t = Rules.ByType[d.Type];
            float c = Clamp(s.Staff, 0, 3) * t.StaffCapacity * Strategy.MoraleCapacity(s.Morale);
            if (s.Broken) c *= 0.5f;
            if (Perks.Has(s, Perk.Expand)) c *= 1.3f;
            return (int)c;
        }

        /// <summary>Quản lý chọn mức giá cho lãi cao nhất (tránh giá cao khi danh tiếng thấp).</summary>
        public static int ManagerPrice(SiteDef d, BizState s, int dayOfWeek, Market m)
        {
            TypeRules t = Rules.ByType[d.Type];
            int best = 1; float bestValue = float.MinValue;
            int cap = ServiceCapacity(d, s);
            int stock = Math.Max(s.Stock, Rules.Capacity(d, s) / 3); // quản lý biết hàng sắp về
            for (int p = 0; p <= 2; p++)
            {
                if (p == 2 && s.Reputation < 50) continue;
                float sold = Math.Min(ExpectedDemand(d, s, p, dayOfWeek, m), Math.Min(cap, stock));
                float value = sold * (t.Prices[p] * Strategy.TierPrice(s.Tier) - t.UnitCost);
                if (p == 2) value *= 0.95f; // giá cao làm mất danh tiếng
                if (value > bestValue) { bestValue = value; best = p; }
            }
            return best;
        }

        private static void SimRetail(SiteDef d, BizState s, int dayNumber, int dayOfWeek, Random rng, DayReport r, Market m)
        {
            TypeRules t = Rules.ByType[d.Type];
            int upkeep = (int)(t.Upkeep * Strategy.TierUpkeep(s.Tier));
            int managerCost = s.Manager ? Strategy.ManagerWage : 0;

            // Quản lý: tự sửa thiết bị, tự chọn giá, luôn tự nhập hàng
            if (s.Manager)
            {
                s.AutoRestock = true;
                if ((s.Broken || s.Condition < 50) && s.Safe > Finance.RepairCost(d, s))
                {
                    r.Costs += Finance.RepairCost(d, s);
                    s.Condition = 100; s.Broken = false;
                    r.Notes.Add("Quan ly da goi tho sua thiet bi");
                }
                s.PriceLevel = ManagerPrice(d, s, dayOfWeek, m);
            }
            int priceLevel = Clamp(s.PriceLevel, 0, 2);

            // Tinh thần nhân viên theo mức lương
            if (s.Staff > 0)
            {
                if (s.Wage <= 0) s.Morale -= 3;
                else if (s.Wage >= 2) s.Morale += 3;
                else s.Morale += s.Morale < 70 ? 2 : s.Morale > 70 ? -1 : 0;
                s.Morale = Clamp(s.Morale, 0, 100);
                if (s.StrikeDays == 0 && s.Morale < 25 && rng.NextDouble() < 0.3)
                {
                    s.StrikeDays = 2;
                    r.Strike = true;
                    r.Notes.Add("Nhan vien DINH CONG doi tang luong");
                }
            }

            // Quảng cáo / đối thủ đếm ngày
            if (s.AdDays > 0) s.AdDays--;
            if (s.RivalDays > 0) { s.RivalDays--; if (s.RivalDays == 0) r.Notes.Add("Doi thu gan day da dong cua"); }
            else if (m != null && m.RivalsAllowed && rng.NextDouble() < (priceLevel == 2 ? 0.025 : 0.012))
            {
                s.RivalDays = 10 + rng.Next(11);
                s.RivalId = rng.Next(Strategy.RivalNames.Length);
                r.RivalOpened = true;
                r.Notes.Add($"Doi thu {Strategy.RivalNames[s.RivalId]} mo quay ngay gan day!");
            }

            if (s.ClosedDays > 0 || s.Staff <= 0 || s.StrikeDays > 0)
            {
                if (s.ClosedDays > 0) s.ClosedDays--;
                if (s.StrikeDays > 0) { s.StrikeDays--; s.Reputation -= 2; r.Notes.Add("Dong cua vi dinh cong"); }
                else r.Notes.Add("Dong cua");
                r.Costs = upkeep + managerCost;
                return;
            }

            float noise = 0.85f + (float)rng.NextDouble() * 0.30f;
            int demand = (int)(ExpectedDemand(d, s, priceLevel, dayOfWeek, m) * noise);
            int capacity = ServiceCapacity(d, s);
            r.Demand = demand;

            // Khách bạn đã thấy mua trực tiếp trong ngày là một phần nhu cầu (không tính hai lần)
            int remaining = Math.Max(0, demand - s.LiveSold);
            int simSold = Math.Max(0, Math.Min(s.Stock, Math.Min(remaining, Math.Max(0, capacity - s.LiveSold))));
            s.Stock -= simSold;
            r.Sold = simSold + s.LiveSold;
            r.Stockout = r.Sold < demand && s.Stock == 0;
            r.Revenue = (int)(simSold * t.Prices[priceLevel] * Strategy.TierPrice(s.Tier) * Rules.IncomeMultiplier) + s.LiveRevenue;
            if (d.Type == BizType.Store && Perks.Has(s, Perk.Special)) r.Revenue += 200;
            r.Costs = (int)(s.Staff * t.Wage * Strategy.WageCost(s.Wage)) + (s.Guard ? t.GuardWage : 0) + upkeep + managerCost;

            // Hàng hư (nhà hàng / bar không có kho lạnh)
            if ((d.Type == BizType.Restaurant || d.Type == BizType.Bar) && !Perks.Has(s, Perk.Cold) && s.Stock > 0)
            {
                r.Spoiled = s.Stock * 5 / 100;
                s.Stock -= r.Spoiled;
            }

            // Thiết bị xuống cấp; dưới 40% dễ hỏng
            if (r.Sold > capacity * 0.8f || dayNumber % 2 == 0) s.Condition = Math.Max(0, s.Condition - 1);
            if (!s.Broken && s.Condition < 40 && rng.NextDouble() < 0.08)
            {
                s.Broken = true;
                r.Broke = true;
                r.Notes.Add("Thiet bi HONG - chi phuc vu duoc mot nua, can goi tho");
            }

            // Danh tiếng
            if (r.Stockout) { s.Reputation -= 5; r.Notes.Add("Het hang"); }
            else if (priceLevel <= 1) s.Reputation += 2;
            if (priceLevel == 2) s.Reputation -= 3;
            if (s.Tier == 2 && s.Reputation >= 60 && !r.Stockout) s.Reputation += 1;
            if (Perks.Has(s, Perk.Decor) && dayNumber % 3 == 0) s.Reputation += 1;
            if (s.Morale < 40) s.Reputation -= 1;

            // Rủi ro: cướp (cửa hàng, nhà hàng) hoặc ẩu đả (bar)
            float risk = (d.PoorArea ? t.PoorRiskChance : t.RiskChance) * (s.Guard ? Rules.GuardRiskFactor : 1f)
                         * (Perks.Has(s, Perk.Camera) ? 0.6f : 1f) * (s.Tier == 2 ? 1.3f : 1f);
            if (rng.NextDouble() < risk)
            {
                if (d.Type == BizType.Bar)
                {
                    r.Incident = true;
                    r.Loss = 500 + rng.Next(1500);
                    s.Reputation -= 6;
                    r.Notes.Add("Au da trong quan");
                }
                else
                {
                    // Cướp lấy tiền trong máy thu ngân hôm đó (không phải cả két)
                    r.Robbed = true;
                    r.Loss = (int)(r.Revenue * (0.5 + rng.NextDouble() * 0.4));
                    s.Reputation -= 5;
                    r.Notes.Add("Bi cuop");
                }
                s.RobberyDue = 1;
            }

            // Tự nhập hàng khi dưới 30% kho: trả bằng tiền trong két
            if (s.AutoRestock)
            {
                int cap = Rules.Capacity(d, s);
                if (s.Stock + s.Pending < cap * 0.3f)
                {
                    float unit = UnitCost(d, s, dayNumber, m);
                    int afford = Math.Max(0, (int)((s.Safe + r.Revenue - r.Costs - r.Loss) / Math.Max(1f, unit)));
                    int qty = Math.Min(cap - s.Stock - s.Pending, afford);
                    if (qty > 0)
                    {
                        s.Pending += qty;
                        s.DeliveryDue = true;
                        r.Costs += (int)Math.Ceiling(qty * unit);
                        r.Notes.Add($"Tu nhap {qty} mon");
                    }
                    else r.Notes.Add("Khong du tien tu nhap hang");
                }
            }
        }

        /// <summary>Đặt hàng thủ công: trả về số tiền phải trả (0 nếu kho đã đầy).</summary>
        public static int Order(SiteDef d, BizState s, int qty, int dayNumber, out int ordered, Market m = null)
        {
            int room = Math.Max(0, Rules.Capacity(d, s) - s.Stock - s.Pending);
            ordered = Math.Max(0, Math.Min(qty, room));
            return (int)Math.Ceiling(ordered * UnitCost(d, s, dayNumber, m));
        }

        // ------------------------------------------------------------------ cho thuê nhà

        private static void SimRental(SiteDef d, BizState s, Random rng, DayReport r)
        {
            TypeRules t = Rules.ByType[BizType.Rental];
            int units = Rules.Capacity(d, s);
            r.Costs = units * t.Upkeep;

            for (int i = s.Tenants.Count - 1; i >= 0; i--)
            {
                Tenant tn = s.Tenants[i];
                if (tn.Applicant) continue;
                tn.Days++;

                // Yêu cầu sửa chữa
                if (!tn.Repair && rng.NextDouble() < 0.04) { tn.Repair = true; tn.RepairDays = 0; r.Notes.Add($"{tn.Name} can sua chua"); }
                if (tn.Repair && ++tn.RepairDays > 3) tn.Mood -= 5;

                // Tiền thuê mỗi 7 ngày
                if (tn.Days % 7 == 0)
                {
                    double payChance = tn.Reliability / 100.0 * (0.6 + tn.Mood / 250.0) + (Perks.Has(s, Perk.Camera) ? 0.1 : 0);
                    if (rng.NextDouble() < payChance) { r.Revenue += (int)(tn.Rent * Rules.IncomeMultiplier); tn.Mood += 1; }
                    else { tn.Debt += tn.Rent; r.Notes.Add($"{tn.Name} khat tien thue"); }
                }

                if (Perks.Has(s, Perk.Decor) && tn.Days % 5 == 0) tn.Mood += 1;
                tn.Mood = Clamp(tn.Mood, 0, 100);
                // Nợ quá 3 tuần hoặc quá bực -> bỏ đi
                if (tn.Debt >= tn.Rent * 3 || tn.Mood <= 5)
                {
                    r.Notes.Add($"{tn.Name} da bo di" + (tn.Debt > 0 ? $" (quyt ${tn.Debt})" : ""));
                    r.Loss += 0;
                    s.Reputation -= 3;
                    s.Tenants.RemoveAt(i);
                }
            }

            // Căn trống -> có người xin thuê (tối đa 2 người chờ duyệt)
            int occupied = 0, applicants = 0;
            foreach (Tenant tn in s.Tenants) { if (tn.Applicant) applicants++; else occupied++; }
            int priceLevel = Clamp(s.PriceLevel, 0, 2);
            double applyChance = 0.25 * new[] { 1.5, 1.0, 0.6 }[priceLevel] * (0.5 + s.Reputation / 100.0) * (Perks.Has(s, Perk.Decor) ? 1.3 : 1.0);
            if (occupied + applicants < units && applicants < 2 && rng.NextDouble() < applyChance)
            {
                Tenant a = NewTenant(rng, t.Prices[priceLevel]);
                a.Applicant = true;
                s.Tenants.Add(a);
                r.Notes.Add($"{a.Name} xin thue nha");
            }
            if (occupied > 0 && r.Notes.Count == 0) s.Reputation += 1;
        }

        private static readonly string[] FirstNames = { "Tony", "Maria", "Kevin", "Lisa", "Marcus", "Jenny", "Carlos", "Amy", "Derek", "Rosa", "Hank", "Tiffany", "Luis", "Grace", "Omar", "Nina" };
        private static readonly string[] LastNames = { "Miller", "Garcia", "Johnson", "Lee", "Brown", "Lopez", "Walker", "Nguyen", "Smith", "Ortiz", "Kim", "Davis" };
        public static readonly string[] TenantModels =
        {
            "a_m_y_business_01", "a_f_y_business_01", "a_m_y_hipster_01", "a_f_y_hipster_02", "a_m_m_bevhills_01", "a_f_m_bevhills_01",
            "a_m_y_vinewood_01", "a_f_y_vinewood_01", "a_m_m_eastsa_01", "a_f_y_eastsa_01", "a_m_y_stbla_01", "a_f_y_tourist_01",
        };

        public static Tenant NewTenant(Random rng, int baseRent)
        {
            int rel = 20 + rng.Next(81);
            // Người trả cao hơn thường kém uy tín hơn
            int rent = (int)(baseRent * (0.9 + rng.NextDouble() * 0.3) * (rel < 50 ? 1.1 : 1.0));
            return new Tenant
            {
                Name = FirstNames[rng.Next(FirstNames.Length)] + " " + LastNames[rng.Next(LastNames.Length)],
                Model = TenantModels[rng.Next(TenantModels.Length)],
                Rent = rent / 10 * 10,
                Reliability = rel,
                Mood = 60 + rng.Next(31),
            };
        }

        /// <summary>Thu nợ trực tiếp: true nếu người thuê chịu trả.</summary>
        public static bool TryCollectDebt(Tenant t, Random rng, bool threatened)
        {
            if (t.Debt <= 0) return true;
            double chance = threatened ? 0.85 : t.Reliability / 100.0 * 0.5 + t.Mood / 200.0;
            if (rng.NextDouble() >= chance) { t.Mood -= 5; return false; }
            t.Mood += threatened ? -30 : 2;
            t.Mood = Clamp(t.Mood, 0, 100);
            return true;
        }

        // ------------------------------------------------------------------ xưởng xe ăn cắp

        public static readonly string[] ContractModels =
        {
            "sultan", "banshee", "comet2", "elegy2", "zentorno", "adder", "kuruma", "baller", "felon", "schafter2",
            "buffalo", "dominator", "infernus", "jackal", "oracle", "tailgater", "rocoto", "huntley", "carbonizzare", "coquette",
        };

        private static void SimChopShop(SiteDef d, BizState s, Random rng, DayReport r)
        {
            TypeRules t = Rules.ByType[BizType.ChopShop];
            r.Costs = s.Staff * t.Wage + t.Upkeep;

            // Độ nóng nguội dần; tạm đóng cửa nguội nhanh hơn
            s.Heat = Math.Max(0, s.Heat - (s.ClosedDays > 0 ? 15 : 8));
            if (s.ClosedDays > 0) s.ClosedDays--;

            // Đột kích khi quá nóng
            double raid = Math.Max(0, (s.Heat - 50) / 100.0) * (Perks.Has(s, Perk.Camera) ? 0.5 : 1.0);
            if (raid > 0 && rng.NextDouble() < raid)
            {
                r.Raid = true;
                r.Loss = (int)(Math.Max(0, s.Safe) * (0.6 + rng.NextDouble() * 0.4));
                s.ClosedDays = 3;
                s.Heat = 20;
                r.Notes.Add("Canh sat dot kich xuong!");
            }

            s.Delivered = 0;

            // Đơn đặt hàng hôm nay: 3 mẫu xe được trả thêm 50%
            var picks = new List<string>();
            while (picks.Count < 3)
            {
                string m = ContractModels[rng.Next(ContractModels.Length)];
                if (!picks.Contains(m)) picks.Add(m);
            }
            s.Contracts = string.Join("|", picks);
        }

        /// <summary>Giá xưởng trả cho một chiếc xe.</summary>
        public static int QuoteCar(int classValue, float bodyHealth, float engineHealth, bool contract, bool owned, bool paintShop = false)
        {
            float condition = Math.Max(0.2f, Math.Min(1f, (Math.Max(0f, bodyHealth) + Math.Max(0f, engineHealth)) / 2000f));
            float price = classValue * condition * (contract ? 1.5f : 1f) * (owned ? 1f : 0.6f) * (paintShop ? 1.2f : 1f) * Rules.IncomeMultiplier;
            return (int)price / 10 * 10;
        }

        /// <summary>Độ nóng tăng thêm khi giao một chiếc xe (xe càng xịn càng gây chú ý).</summary>
        public static int HeatForCar(int classValue) => 3 + Math.Min(12, classValue / 1500);

        public static int BribeCost(int heat) => heat * 150;

        /// <summary>Số xe xưởng nhận mỗi ngày: chưa mua xưởng 2 xe; đã mua 2 + 2 x thợ.</summary>
        public static int DailyCarLimit(bool owned, int staff) => owned ? 2 + 2 * Clamp(staff, 0, 3) : 2;

        public static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    }

    // =====================================================================================
    // Lưu / đọc trạng thái (thuần, có test). Định dạng: khóa=giátrị;... và người thuê trong "T".
    // =====================================================================================
    public static class BizCodec
    {
        public static string Serialize(BizState s)
        {
            var sb = new StringBuilder();
            void Put(string k, string v) { if (sb.Length > 0) sb.Append(';'); sb.Append(k).Append('=').Append(v); }
            Put("stock", I(s.Stock)); Put("pend", I(s.Pending)); Put("lvl", I(s.Level)); Put("price", I(s.PriceLevel));
            Put("staff", I(s.Staff)); Put("guard", s.Guard ? "1" : "0"); Put("auto", s.AutoRestock ? "1" : "0");
            Put("rep", I(s.Reputation)); Put("safe", I(s.Safe)); Put("closed", I(s.ClosedDays)); Put("heat", I(s.Heat));
            Put("upg", I(s.Upgrades)); Put("total", s.TotalProfit.ToString(CultureInfo.InvariantCulture));
            Put("contracts", Esc(s.Contracts)); Put("deliv", I(s.Delivered));
            Put("tier", I(s.Tier)); Put("wage", I(s.Wage)); Put("mor", I(s.Morale)); Put("cond", I(s.Condition));
            Put("brk", s.Broken ? "1" : "0"); Put("ins", s.Insured ? "1" : "0"); Put("evade", s.TaxEvade ? "1" : "0"); Put("mgr", s.Manager ? "1" : "0");
            Put("loan", I(s.Loan)); Put("late", I(s.LoanLate)); Put("wk", I(s.WeekProfit)); Put("perks", I(s.Perks));
            Put("rival", I(s.RivalDays)); Put("rid", I(s.RivalId)); Put("ad", I(s.AdDays)); Put("adb", I(s.AdBoost)); Put("adk", I(s.AdKind));
            Put("strike", I(s.StrikeDays)); Put("audit", I(s.AuditFine)); Put("auditd", I(s.AuditDays)); Put("claim", I(s.Claim));
            Put("due", s.DeliveryDue ? "1" : "0"); Put("rob", I(s.RobberyDue));
            Put("hist", string.Join(",", s.History.ConvertAll(I)));
            Put("goods", s.Goods.Serialize()); Put("crop", Esc(s.CropPlan)); Put("fdays", string.Join(",", s.FieldDays.ConvertAll(I)));
            Put("dis", I(s.Disease)); Put("roff", I(s.RecipeOff)); Put("asell", s.AutoSell ? "1" : "0"); Put("resv", I(s.Reserve));
            Put("lsold", I(s.LiveSold)); Put("lrev", I(s.LiveRevenue));
            var t = new StringBuilder();
            foreach (Tenant tn in s.Tenants)
            {
                if (t.Length > 0) t.Append('^');
                t.Append(Esc(tn.Name)).Append('~').Append(Esc(tn.Model)).Append('~').Append(I(tn.Rent)).Append('~')
                 .Append(I(tn.Reliability)).Append('~').Append(I(tn.Mood)).Append('~').Append(I(tn.Debt)).Append('~')
                 .Append(I(tn.Days)).Append('~').Append(tn.Repair ? "1" : "0").Append('~').Append(I(tn.RepairDays)).Append('~')
                 .Append(tn.Applicant ? "1" : "0");
            }
            Put("T", t.ToString());
            return sb.ToString();
        }

        public static BizState Parse(string id, string raw)
        {
            var s = new BizState { Id = id };
            if (string.IsNullOrEmpty(raw)) return s;
            foreach (string part in raw.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq), v = part.Substring(eq + 1);
                switch (k)
                {
                    case "stock": s.Stock = P(v); break;
                    case "pend": s.Pending = P(v); break;
                    case "lvl": s.Level = Sim.Clamp(P(v), 1, 3); break;
                    case "price": s.PriceLevel = Sim.Clamp(P(v), 0, 2); break;
                    case "staff": s.Staff = Sim.Clamp(P(v), 0, 3); break;
                    case "guard": s.Guard = v == "1"; break;
                    case "auto": s.AutoRestock = v == "1"; break;
                    case "rep": s.Reputation = Sim.Clamp(P(v), 0, 100); break;
                    case "safe": s.Safe = P(v); break;
                    case "closed": s.ClosedDays = P(v); break;
                    case "heat": s.Heat = P(v); break;
                    case "upg": s.Upgrades = P(v); break;
                    case "total": long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out s.TotalProfit); break;
                    case "contracts": s.Contracts = Unesc(v); break;
                    case "deliv": s.Delivered = P(v); break;
                    case "tier": s.Tier = Sim.Clamp(P(v), 0, 2); break;
                    case "wage": s.Wage = Sim.Clamp(P(v), 0, 2); break;
                    case "mor": s.Morale = Sim.Clamp(P(v), 0, 100); break;
                    case "cond": s.Condition = Sim.Clamp(P(v), 0, 100); break;
                    case "brk": s.Broken = v == "1"; break;
                    case "ins": s.Insured = v == "1"; break;
                    case "evade": s.TaxEvade = v == "1"; break;
                    case "mgr": s.Manager = v == "1"; break;
                    case "loan": s.Loan = Math.Max(0, P(v)); break;
                    case "late": s.LoanLate = Math.Max(0, P(v)); break;
                    case "wk": s.WeekProfit = P(v); break;
                    case "perks": s.Perks = P(v) & 31; break;
                    case "rival": s.RivalDays = Math.Max(0, P(v)); break;
                    case "rid": s.RivalId = Sim.Clamp(P(v), 0, Strategy.RivalNames.Length - 1); break;
                    case "ad": s.AdDays = Math.Max(0, P(v)); break;
                    case "adb": s.AdBoost = Sim.Clamp(P(v), 0, 100); break;
                    case "adk": s.AdKind = Sim.Clamp(P(v), 0, 2); break;
                    case "strike": s.StrikeDays = Math.Max(0, P(v)); break;
                    case "audit": s.AuditFine = Math.Max(0, P(v)); break;
                    case "auditd": s.AuditDays = Math.Max(0, P(v)); break;
                    case "claim": s.Claim = Math.Max(0, P(v)); break;
                    case "due": s.DeliveryDue = v == "1"; break;
                    case "rob": s.RobberyDue = Math.Max(0, P(v)); break;
                    case "goods": s.Goods = GoodsStore.Parse(v); break;
                    case "crop": s.CropPlan = Unesc(v).Length > 0 ? Unesc(v) : "VW"; break;
                    case "fdays":
                        foreach (string h in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) if (s.FieldDays.Count < 8) s.FieldDays.Add(Sim.Clamp(P(h), 0, 10));
                        break;
                    case "dis": s.Disease = Sim.Clamp(P(v), 0, 10); break;
                    case "roff": s.RecipeOff = P(v) & 63; break;
                    case "asell": s.AutoSell = v == "1"; break;
                    case "resv": s.Reserve = Math.Max(0, P(v)); break;
                    case "lsold": s.LiveSold = Math.Max(0, P(v)); break;
                    case "lrev": s.LiveRevenue = Math.Max(0, P(v)); break;
                    case "hist":
                        foreach (string h in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) if (s.History.Count < 7) s.History.Add(P(h));
                        break;
                    case "T":
                        foreach (string tr in v.Split(new[] { '^' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string[] f = tr.Split('~');
                            if (f.Length < 10) continue;
                            s.Tenants.Add(new Tenant
                            {
                                Name = Unesc(f[0]), Model = Unesc(f[1]), Rent = P(f[2]), Reliability = P(f[3]), Mood = P(f[4]),
                                Debt = P(f[5]), Days = P(f[6]), Repair = f[7] == "1", RepairDays = P(f[8]), Applicant = f[9] == "1",
                            });
                        }
                        break;
                }
            }
            return s;
        }

        private static string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        private static int P(string v) => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
        private static string Esc(string s) => (s ?? "").Replace("%", "%25").Replace(";", "%3B").Replace("=", "%3D").Replace("^", "%5E").Replace("~", "%7E");
        private static string Unesc(string s) => s.Replace("%7E", "~").Replace("%5E", "^").Replace("%3D", "=").Replace("%3B", ";").Replace("%25", "%");
    }
}
