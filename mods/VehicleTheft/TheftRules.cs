using System;

namespace VehicleTheft
{
    /// <summary>Ba mức bảo mật của xe (kiểu GTA 6).</summary>
    public enum Tier { Basic = 0, Mid = 1, Luxury = 2 }

    /// <summary>
    /// Luật thuần của VehicleTheft (không gọi hàm GTA → test tự động được):
    /// mức bảo mật theo lớp xe + giá ước tính, khóa / báo động / định vị theo mức, giá bán lại, mini-game canh thời gian.
    /// Lớp xe dùng số của enum VehicleClass trong game (Compacts = 0 … Trains = 21).
    /// </summary>
    public static class TheftRules
    {
        public const int ClassCompacts = 0, ClassSedans = 1, ClassSuvs = 2, ClassCoupes = 3, ClassMuscle = 4, ClassSportsClassics = 5,
            ClassSports = 6, ClassSuper = 7, ClassMotorcycles = 8, ClassOffRoad = 9, ClassVans = 12;

        // ------------------------------------------------------------------ giá và mức bảo mật

        /// <summary>Giá gốc ước tính theo lớp xe (game không có native giá xe ở mọi bản).</summary>
        public static int ClassBasePrice(int vehicleClass)
        {
            switch (vehicleClass)
            {
                case ClassSuper: return 900_000;
                case ClassSportsClassics: return 180_000;
                case ClassSports: return 150_000;
                case ClassCoupes: return 70_000;
                case ClassSuvs: return 60_000;
                case ClassOffRoad: return 40_000;
                case ClassMuscle: return 35_000;
                case ClassSedans: return 30_000;
                case ClassVans: return 25_000;
                case ClassMotorcycles: return 20_000;
                case ClassCompacts: return 18_000;
                default: return 25_000;
            }
        }

        /// <summary>Giá ước tính: giá lớp xe × hệ số tốc độ tối đa (xe nhanh hơn trong cùng lớp thì đắt hơn), làm tròn 500.</summary>
        public static int EstimatePrice(int vehicleClass, float maxSpeedMs)
        {
            float f = maxSpeedMs > 0f ? Clamp(maxSpeedMs / 45f, 0.6f, 1.6f) : 1f;
            return (int)Math.Round(ClassBasePrice(vehicleClass) * f / 500f) * 500;
        }

        public const int MidPrice = 35_000, LuxuryPrice = 120_000;

        public static Tier TierOf(int vehicleClass, int price)
        {
            if (vehicleClass == ClassSuper) return Tier.Luxury;
            Tier t = price >= LuxuryPrice ? Tier.Luxury : price >= MidPrice ? Tier.Mid : Tier.Basic;
            if (vehicleClass == ClassSports && t == Tier.Basic) t = Tier.Mid;
            if (vehicleClass == ClassMotorcycles && t == Tier.Luxury) t = Tier.Mid;
            return t;
        }

        public static string TierName(Tier t) => t == Tier.Luxury ? "Xe sang" : t == Tier.Mid ? "Tam trung" : "Thuong";

        // ------------------------------------------------------------------ đặc tính theo mức

        private static readonly int[] LockPct = { 40, 65, 90 };
        private static readonly int[] AlarmPct = { 25, 55, 85 };
        private static readonly int[] TrackerPct = { 0, 20, 60 };
        private static readonly int[] CopierMsByTier = { 2500, 4000, 6000 };
        private static readonly int[] SlimHits = { 2, 3, 0 };
        private static readonly float[] ZoneScale = { 1f, 0.75f, 0.55f };
        private static readonly float[] ResaleRate = { 0.12f, 0.10f, 0.08f };

        public static int LockChance(Tier t) => LockPct[(int)t];
        public static int AlarmChance(Tier t) => AlarmPct[(int)t];
        public static int TrackerChance(Tier t) => TrackerPct[(int)t];
        public static int CopierMs(Tier t) => CopierMsByTier[(int)t];

        /// <summary>Xe sang dùng khóa điện tử: Slim Jim không mở được.</summary>
        public static bool SlimJimWorks(Tier t) => t != Tier.Luxury;

        /// <summary>Số lần phải bấm trúng vùng xanh để mở bằng Slim Jim (0 = không dùng được).</summary>
        public static int SlimJimHits(Tier t) => SlimHits[(int)t];

        /// <summary>Giá bán lại cho xưởng (ước tính), làm tròn 50.</summary>
        public static int Resale(int price, Tier t) => Math.Max(0, (int)Math.Round(price * ResaleRate[(int)t] / 50f) * 50);

        /// <summary>Dụng cụ nên dùng (chữ trên thẻ CarScan).</summary>
        public static string ToolHint(Tier t, bool locked)
        {
            if (!locked) return "Khong khoa - vao thang";
            return t == Tier.Luxury ? "May sao chep chia (Slim Jim vo dung)" : "Slim Jim hoac may sao chep chia";
        }

        // ------------------------------------------------------------------ mini-game canh thời gian

        /// <summary>Con trỏ chạy qua lại 0..1. <paramref name="sweepsPerSec"/> = số lượt chạy hết thanh mỗi giây.</summary>
        public static float CursorPos(int elapsedMs, float sweepsPerSec)
        {
            if (elapsedMs < 0) elapsedMs = 0;
            double t = elapsedMs / 1000.0 * Math.Max(0.05f, sweepsPerSec);
            double f = t % 2.0;
            return (float)(f <= 1.0 ? f : 2.0 - f);
        }

        /// <summary>Bề rộng vùng xanh theo mức bảo mật (xe xịn vùng hẹp hơn), tối thiểu 0.05.</summary>
        public static float ZoneWidth(float baseWidth, Tier t) => Math.Max(0.05f, Math.Min(0.9f, baseWidth * ZoneScale[(int)t]));

        /// <summary>Tâm vùng xanh từ số ngẫu nhiên 0..1, luôn nằm trọn trong thanh.</summary>
        public static float ZoneCenter(double random01, float width)
        {
            float half = width / 2f;
            return half + (float)Clamp((float)random01, 0f, 1f) * (1f - width);
        }

        public static bool InZone(float cursor, float center, float width) => Math.Abs(cursor - center) <= width / 2f + 0.0001f;

        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
