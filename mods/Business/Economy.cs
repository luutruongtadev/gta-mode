using System;

namespace Business
{
    // =====================================================================================
    // KINH TẾ THÀNH PHỐ & CHIẾN LƯỢC – code thuần (không gọi hàm GTA) -> có test tự động.
    //  - Chu kỳ kinh tế 2 tuần / lần: suy thoái, bình thường, tăng trưởng.
    //  - Sự kiện tuần: lễ hội ẩm thực, mùa giải thể thao, giá thực phẩm tăng, khủng hoảng nguồn cung,
    //    du lịch bùng nổ, mùa mưa. Xác định theo số tuần -> mọi mod / mọi lần chơi giống nhau.
    //  - Định vị (bình dân / tiêu chuẩn / cao cấp), mức lương, quảng cáo, nâng cấp theo ngành,
    //    thuế, vay, bảo hiểm.
    // =====================================================================================

    public enum CycleKind { Recession, Normal, Boom }

    public enum WeekEvent { None, FoodFestival, SportsSeason, FoodPriceUp, SupplyCrisis, TourismBoom, RainySeason }

    /// <summary>Bối cảnh thị trường của một cơ sở trong một ngày (do Main tính rồi đưa vào Sim).</summary>
    public sealed class Market
    {
        public CycleKind Cycle = CycleKind.Normal;
        public WeekEvent Event = WeekEvent.None;
        public int SameTypeNearby;     // cơ sở cùng ngành của bạn trong 800m (chia khách)
        public float Discount;         // giảm giá sỉ: chuỗi cửa hàng, cung ứng nội bộ
        public bool TaxDay;            // cuối tuần: nộp thuế
        public bool RivalsAllowed = true;
        public MarketState Prices;     // giá hàng hóa (chuỗi cung ứng); null = không bán ra thị trường
    }

    [Flags]
    public enum Perk { None = 0, Camera = 1, Cold = 2, Decor = 4, Expand = 8, Special = 16 }

    public sealed class PerkDef
    {
        public Perk Bit;
        public string Name, Desc;
        public int Cost;
    }

    public static class CityEconomy
    {
        private static double Hash01(int n, double salt)
        {
            double x = Math.Sin(n * 12.9898 + salt * 78.233) * 43758.5453;
            return x - Math.Floor(x);
        }

        public static CycleKind Cycle(int dayNumber)
        {
            double f = Hash01(dayNumber / 14, 3.1);
            return f < 0.25 ? CycleKind.Recession : f > 0.75 ? CycleKind.Boom : CycleKind.Normal;
        }

        public static float CycleDemand(CycleKind c) => c == CycleKind.Recession ? 0.85f : c == CycleKind.Boom ? 1.15f : 1f;

        public static string CycleName(CycleKind c) => c == CycleKind.Recession ? "Suy thoai" : c == CycleKind.Boom ? "Tang truong" : "Binh thuong";

        public static WeekEvent EventOf(int dayNumber)
        {
            double f = Hash01(dayNumber / 7, 9.7);
            if (f < 0.5) return WeekEvent.None;
            int i = (int)((f - 0.5) * 12); // 0..5
            return (WeekEvent)(1 + Math.Min(5, i));
        }

        public static string EventName(WeekEvent e)
        {
            switch (e)
            {
                case WeekEvent.FoodFestival: return "Le hoi am thuc";
                case WeekEvent.SportsSeason: return "Mua giai the thao";
                case WeekEvent.FoodPriceUp: return "Gia thuc pham tang";
                case WeekEvent.SupplyCrisis: return "Khung hoang nguon cung";
                case WeekEvent.TourismBoom: return "Du lich bung no";
                case WeekEvent.RainySeason: return "Mua mua";
                default: return "Khong co su kien";
            }
        }

        public static string EventDesc(WeekEvent e)
        {
            switch (e)
            {
                case WeekEvent.FoodFestival: return "Nha hang dong khach +30%";
                case WeekEvent.SportsSeason: return "Bar dong khach +30%";
                case WeekEvent.FoodPriceUp: return "Nguyen lieu nha hang / bar dat hon 25%";
                case WeekEvent.SupplyCrisis: return "Hang si dat hon 20%, xe hang hay tre";
                case WeekEvent.TourismBoom: return "Cua hang, nha hang, bar +15% khach";
                case WeekEvent.RainySeason: return "Cua hang +10%, bar -10%";
                default: return "";
            }
        }

        public static float EventDemand(WeekEvent e, BizType t)
        {
            switch (e)
            {
                case WeekEvent.FoodFestival: return t == BizType.Restaurant ? 1.3f : 1f;
                case WeekEvent.SportsSeason: return t == BizType.Bar ? 1.3f : 1f;
                case WeekEvent.TourismBoom: return t == BizType.Store || t == BizType.Restaurant || t == BizType.Bar ? 1.15f : 1f;
                case WeekEvent.RainySeason: return t == BizType.Store ? 1.1f : t == BizType.Bar ? 0.9f : 1f;
                default: return 1f;
            }
        }

        public static float EventCost(WeekEvent e, BizType t)
        {
            if (e == WeekEvent.FoodPriceUp && (t == BizType.Restaurant || t == BizType.Bar)) return 1.25f;
            if (e == WeekEvent.SupplyCrisis) return 1.2f;
            return 1f;
        }
    }

    public static class Strategy
    {
        public static readonly string[] TierNames = { "Binh dan", "Tieu chuan", "Cao cap" };
        public static readonly string[] WageNames = { "Thap", "Vua", "Cao" };

        public static float TierPrice(int tier) => tier <= 0 ? 0.8f : tier >= 2 ? 1.5f : 1f;
        public static float TierUnitCost(int tier) => tier <= 0 ? 0.9f : tier >= 2 ? 1.5f : 1f; // hàng cao cấp nhập đắt
        public static float TierUpkeep(int tier) => tier <= 0 ? 0.85f : tier >= 2 ? 1.5f : 1f;

        public static float TierDemand(int tier, bool poorArea, int reputation)
        {
            if (tier <= 0) return poorArea ? 1.35f : 1.15f;
            if (tier == 1) return 1f;
            float d = poorArea ? 0.35f : 0.75f;
            return reputation < 60 ? d * 0.7f : d;
        }

        public static float WageCost(int wage) => wage <= 0 ? 0.8f : wage >= 2 ? 1.3f : 1f;

        /// <summary>Tinh thần 70 = bình thường (x1.0); 100 = x1.09; 20 = x0.86.</summary>
        public static float MoraleCapacity(int morale) => 0.8f + Sim.Clamp(morale, 0, 100) / 350f;

        public const int ManagerWage = 800;

        // Quảng cáo: chi phí, % khách thêm, số ngày
        public static readonly string[] AdNames = { "To roi", "Bien quang cao", "Quang cao MXH" };
        public static readonly int[] AdCost = { 500, 3000, 5000 };
        public static readonly int[] AdBoost = { 10, 25, 40 };
        public static readonly int[] AdDays = { 5, 7, 7 };

        /// <summary>Đối thủ mua lại được với giá này.</summary>
        public static int RivalBuyout(SiteDef d) => Math.Max(10000, d.Price / 10) / 1000 * 1000;

        public static readonly string[] RivalNames = { "Quick Mart", "Burger Shot Lite", "Cluckin Express", "Nhau Bar 24h", "Mega Deal", "Taco Loco", "Pisswasser Corner", "Snack Attack" };
    }

    public static class Finance
    {
        public const float TaxRate = 0.10f, EvadeRate = 0.03f, AuditChance = 0.35f; // khai gian trung binh ~10.4% > 10%: lo hon con mat danh tieng
        public const float LoanDailyInterest = 0.002f, InsuranceCover = 0.8f;

        public static int InsurancePremium(SiteDef d) => (int)(d.Price * 0.0012f);
        public static int MaxLoan(SiteDef d) => (int)(d.Price * 0.6f) / 1000 * 1000;
        public static int LoanInterest(int loan) => (Math.Max(0, loan) + 499) / 500; // 0.2%/ngày, làm tròn lên

        /// <summary>Tiền phạt khi bị thanh tra phát hiện khai gian: gấp 3 phần trốn thuế.</summary>
        public static int AuditFine(int taxable) => (int)(Math.Max(0, taxable) * (TaxRate - EvadeRate) * 3f);

        /// <summary>Chi phí sửa thiết bị.</summary>
        public static int RepairCost(SiteDef d, BizState s) => (100 - Sim.Clamp(s.Condition, 0, 100)) * d.Price / 4000 + (s.Broken ? 2000 : 0);
    }

    public static class Perks
    {
        private static PerkDef P(Perk b, string name, string desc, int cost) => new PerkDef { Bit = b, Name = name, Desc = desc, Cost = cost };

        public static PerkDef[] For(BizType t)
        {
            switch (t)
            {
                case BizType.Store: return new[]
                {
                    P(Perk.Camera, "Camera an ninh", "Nguy co bi cuop x0.6. Ke cuop bi camera ghi hinh (RealisticWanted).", 15000),
                    P(Perk.Decor, "Trang tri", "+10% khach, danh tieng tang dan.", 20000),
                    P(Perk.Expand, "Quay tu thanh toan", "+30% suc phuc vu.", 30000),
                    P(Perk.Special, "Quay ve so / ATM", "+$200 / ngay co dinh. Co nguoi ban ve so truoc cua.", 25000),
                };
                case BizType.Restaurant: return new[]
                {
                    P(Perk.Camera, "Camera an ninh", "Nguy co bi cuop x0.6.", 15000),
                    P(Perk.Cold, "Kho lanh", "Nguyen lieu khong bi hu (binh thuong hu 5%/ngay).", 20000),
                    P(Perk.Decor, "Trang tri + ban ngoai troi", "+10% khach, danh tieng tang dan.", 25000),
                    P(Perk.Expand, "Bep moi", "+30% suc phuc vu.", 35000),
                    P(Perk.Special, "Dich vu giao do an", "+15% khach.", 30000),
                };
                case BizType.Bar: return new[]
                {
                    P(Perk.Camera, "Camera an ninh", "Au da x0.6.", 15000),
                    P(Perk.Cold, "Kho lanh", "Do uong khong bi hu.", 15000),
                    P(Perk.Decor, "Trang tri", "+10% khach, danh tieng tang dan.", 25000),
                    P(Perk.Expand, "Quay bar thu hai", "+30% suc phuc vu.", 30000),
                    P(Perk.Special, "San khau DJ", "Cuoi tuan dong x2 (thay vi x1.5).", 40000),
                };
                case BizType.Rental: return new[]
                {
                    P(Perk.Camera, "Bao ve toa nha", "Nguoi thue tra tien deu hon (+10%).", 20000),
                    P(Perk.Decor, "Sua sang can ho", "Nguoi thue vui hon, nhieu nguoi xin thue hon.", 40000),
                };
                case BizType.Farm: return new[]
                {
                    P(Perk.Camera, "Bao ve & hang rao", "Xe hang tu day it bi cuop hon (x0.6).", 15000),
                    P(Perk.Special, "Tuoi tieu tu dong", "San luong thu hoach +20%.", 35000),
                    P(Perk.Cold, "Kho lanh tai trai", "Rau, trai cay hu cham hon (con 1/5).", 25000),
                };
                case BizType.Ranch: return new[]
                {
                    P(Perk.Camera, "Bao ve & hang rao", "Xe hang tu day it bi cuop hon (x0.6).", 15000),
                    P(Perk.Special, "Bac si thu y thuong truc", "Dich benh hiem gap 3 lan.", 30000),
                    P(Perk.Cold, "Kho lanh tai trai", "Thit, sua hu cham hon (con 1/5).", 30000),
                };
                case BizType.Factory:
                case BizType.FoodPlant: return new[]
                {
                    P(Perk.Expand, "Day chuyen moi", "Cong suat che bien +30%.", 60000),
                    P(Perk.Cold, "Kho lanh", "Nguyen lieu va thanh pham hu cham hon (con 1/5).", 30000),
                    P(Perk.Camera, "Bao ve & hang rao", "Xe hang tu day it bi cuop hon (x0.6).", 15000),
                };
                case BizType.Warehouse: return new[]
                {
                    P(Perk.Cold, "Kho lanh", "Hang tuoi hu cham hon (con 1/5). Gan nhu bat buoc cho kho phan phoi.", 40000),
                    P(Perk.Camera, "Bao ve & camera", "Xe hang tu day it bi cuop hon (x0.6).", 20000),
                    P(Perk.Special, "Doi xe dong lanh", "Hang tuoi khong hu tren duong, chi phi cho hang -30%.", 50000),
                };
                default: return new[]
                {
                    P(Perk.Camera, "Giay to gia", "Nguy co bi dot kich giam mot nua.", 30000),
                    P(Perk.Special, "Xuong son", "Gia moi xe +20%.", 35000),
                };
            }
        }

        public static bool Has(BizState s, Perk p) => (s.Perks & (int)p) != 0;
    }
}
