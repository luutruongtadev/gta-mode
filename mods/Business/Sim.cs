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

    public enum BizType { Store, Restaurant, Bar, Rental, ChopShop }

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
    }

    public sealed class DayReport
    {
        public int Revenue, Costs, Sold;
        public bool Stockout, Robbed, Incident, Raid;
        public int Loss;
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
            d.Type == BizType.Rental ? d.BaseDemand + (s.Level - 1) * 2 : ByType[d.Type].Capacity[Math.Max(0, Math.Min(2, s.Level - 1))];
    }

    public static class Sim
    {
        // ------------------------------------------------------------------ bán lẻ: cửa hàng / nhà hàng / bar

        /// <summary>Mô phỏng một ngày. dayOfWeek: 0 = Chủ nhật ... 6 = Thứ bảy.</summary>
        public static DayReport SimulateDay(SiteDef d, BizState s, int dayNumber, int dayOfWeek, Random rng)
        {
            var r = new DayReport();

            // Hàng đặt hôm trước về kho
            if (s.Pending > 0) { s.Stock = Math.Min(Rules.Capacity(d, s), s.Stock + s.Pending); s.Pending = 0; }

            switch (d.Type)
            {
                case BizType.Rental: SimRental(d, s, rng, r); break;
                case BizType.ChopShop: SimChopShop(d, s, rng, r); break;
                default: SimRetail(d, s, dayNumber, dayOfWeek, rng, r); break;
            }

            s.Reputation = Clamp(s.Reputation, 0, 100);
            s.Safe += r.Revenue - r.Costs - r.Loss;
            if (s.Safe < 0)
            {
                s.Reputation = Clamp(s.Reputation - 5, 0, 100);
                r.Notes.Add("Ket am - cham tra luong");
            }
            s.TotalProfit += r.Profit - r.Loss;
            return r;
        }

        private static void SimRetail(SiteDef d, BizState s, int dayNumber, int dayOfWeek, Random rng, DayReport r)
        {
            TypeRules t = Rules.ByType[d.Type];
            int priceLevel = Clamp(s.PriceLevel, 0, 2);

            if (s.ClosedDays > 0 || s.Staff <= 0)
            {
                if (s.ClosedDays > 0) s.ClosedDays--;
                r.Costs = t.Upkeep;
                r.Notes.Add("Dong cua");
                return;
            }

            float demandFactor = t.PriceDemand[priceLevel] * (0.5f + s.Reputation / 100f) * (0.85f + (float)rng.NextDouble() * 0.30f);
            if (d.Type == BizType.Bar) demandFactor *= dayOfWeek == 5 || dayOfWeek == 6 ? 1.5f : dayOfWeek == 0 ? 1.2f : 1f;
            int demand = (int)(d.BaseDemand * t.DemandScale * demandFactor);
            int capacity = Clamp(s.Staff, 0, 3) * t.StaffCapacity;

            r.Sold = Math.Max(0, Math.Min(s.Stock, Math.Min(demand, capacity)));
            s.Stock -= r.Sold;
            r.Stockout = r.Sold < demand && s.Stock == 0;
            r.Revenue = (int)(r.Sold * t.Prices[priceLevel] * Rules.IncomeMultiplier);
            r.Costs = s.Staff * t.Wage + (s.Guard ? t.GuardWage : 0) + t.Upkeep;

            // Danh tiếng
            if (r.Stockout) { s.Reputation -= 5; r.Notes.Add("Het hang"); }
            else if (priceLevel <= 1) s.Reputation += 2;
            if (priceLevel == 2) s.Reputation -= 3;

            // Rủi ro: cướp (cửa hàng, nhà hàng) hoặc ẩu đả (bar)
            float risk = (d.PoorArea ? t.PoorRiskChance : t.RiskChance) * (s.Guard ? Rules.GuardRiskFactor : 1f);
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
            }

            // Tự nhập hàng khi dưới 30% kho: trả bằng tiền trong két
            if (s.AutoRestock)
            {
                int cap = Rules.Capacity(d, s);
                if (s.Stock + s.Pending < cap * 0.3f)
                {
                    int unit = (int)Math.Ceiling(t.UnitCost * Rules.PriceIndex(dayNumber));
                    int afford = Math.Max(0, (s.Safe + r.Revenue - r.Costs - r.Loss) / Math.Max(1, unit));
                    int qty = Math.Min(cap - s.Stock - s.Pending, afford);
                    if (qty > 0)
                    {
                        s.Pending += qty;
                        r.Costs += qty * unit;
                        r.Notes.Add($"Tu nhap {qty} mon");
                    }
                    else r.Notes.Add("Khong du tien tu nhap hang");
                }
            }
        }

        /// <summary>Đặt hàng thủ công: trả về số tiền phải trả (0 nếu kho đã đầy).</summary>
        public static int Order(SiteDef d, BizState s, int qty, int dayNumber, out int ordered)
        {
            TypeRules t = Rules.ByType[d.Type];
            int room = Math.Max(0, Rules.Capacity(d, s) - s.Stock - s.Pending);
            ordered = Math.Max(0, Math.Min(qty, room));
            return (int)Math.Ceiling(ordered * t.UnitCost * Rules.PriceIndex(dayNumber));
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
                    double payChance = tn.Reliability / 100.0 * (0.6 + tn.Mood / 250.0);
                    if (rng.NextDouble() < payChance) { r.Revenue += (int)(tn.Rent * Rules.IncomeMultiplier); tn.Mood += 1; }
                    else { tn.Debt += tn.Rent; r.Notes.Add($"{tn.Name} khat tien thue"); }
                }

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
            double applyChance = 0.25 * new[] { 1.5, 1.0, 0.6 }[priceLevel] * (0.5 + s.Reputation / 100.0);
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
            double raid = Math.Max(0, (s.Heat - 50) / 100.0);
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
        public static int QuoteCar(int classValue, float bodyHealth, float engineHealth, bool contract, bool owned)
        {
            float condition = Math.Max(0.2f, Math.Min(1f, (Math.Max(0f, bodyHealth) + Math.Max(0f, engineHealth)) / 2000f));
            float price = classValue * condition * (contract ? 1.5f : 1f) * (owned ? 1f : 0.6f) * Rules.IncomeMultiplier;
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
