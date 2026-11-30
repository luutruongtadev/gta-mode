using System;

namespace XeOm
{
    public enum JobKind { Ride, Food }

    /// <summary>Luật xe ôm công nghệ - code thuần (không gọi hàm GTA), có test tự động.</summary>
    public static class XeOmRules
    {
        /// <summary>Hệ số giá theo giờ: cao điểm sáng / trưa / chiều, khuya.</summary>
        public static float Surge(int hour)
        {
            if ((hour >= 7 && hour < 9) || (hour >= 17 && hour < 19)) return 1.5f;
            if (hour >= 11 && hour < 13) return 1.3f;
            if (hour >= 23 || hour < 5) return 1.2f;
            return 1f;
        }

        /// <summary>Cước: chở khách $15 + $12/km; giao đồ ăn $10 + $10/km (nhân hệ số giờ cao điểm).</summary>
        public static int Fare(JobKind kind, float km, int hour)
        {
            float baseFare = kind == JobKind.Ride ? 15f : 10f;
            float perKm = kind == JobKind.Ride ? 12f : 10f;
            return (int)Math.Round((baseFare + perKm * Math.Max(0f, km)) * Surge(hour), MidpointRounding.AwayFromZero);
        }

        /// <summary>Thời gian cho phép (giây) theo quãng đường: ~40 km/h trong phố + 60 giây.</summary>
        public static int AllowedSeconds(float km) => (int)(km / 40f * 3600f) + 60;

        /// <summary>Chấm sao 1-5: trừ khi đâm xe, chạy quá nhanh, trễ giờ (30 giây ân hạn, sau đó mỗi phút trễ -1 sao, tối đa -2).</summary>
        public static int Rating(int crashes, float recklessSec, int lateSec)
        {
            float stars = 5f - crashes * 1.0f - Math.Min(2f, recklessSec / 10f) - Math.Min(2f, Math.Max(0, lateSec - 30) / 60f);
            return Math.Max(1, Math.Min(5, (int)Math.Round(stars, MidpointRounding.AwayFromZero)));
        }

        /// <summary>Tiền boa: chỉ khi 5 sao (20%) hoặc 4 sao (5%).</summary>
        public static int Tip(int stars, int fare) => stars == 5 ? fare / 5 : stars == 4 ? fare / 20 : 0;

        /// <summary>Chu kỳ có cuốc mới (ms): cao điểm nhanh hơn, đánh giá thấp thì chậm hơn.</summary>
        public static int RequestIntervalMs(int hour, float avgRating, Random rng)
        {
            int min = 15000, max = 40000;
            float factor = Surge(hour) > 1.2f ? 0.6f : 1f;
            if (avgRating > 0 && avgRating < 3.5f) factor *= 1.8f;
            return (int)((min + rng.Next(max - min)) * factor);
        }

        /// <summary>Đánh giá trung bình (0 nếu chưa có chuyến).</summary>
        public static float Average(long sum, int count) => count <= 0 ? 0f : (float)sum / count;
    }
}
