using System;

namespace Jobs
{
    public enum JobType { ArmoredVan, CarOrder, DebtCollect }

    /// <summary>Luật phi vụ ngẫu nhiên - code thuần (không gọi hàm GTA), có test tự động.</summary>
    public static class JobRules
    {
        public static readonly string[] OrderModels = { "sultan", "banshee", "comet2", "elegy2", "kuruma", "baller", "felon", "tailgater", "dominator", "infernus", "zentorno", "coquette" };

        /// <summary>Chọn loại phi vụ: xe chở tiền 30%, trộm xe theo đơn 40%, đòi nợ 30%.</summary>
        public static JobType PickType(Random rng)
        {
            int r = rng.Next(100);
            return r < 30 ? JobType.ArmoredVan : r < 70 ? JobType.CarOrder : JobType.DebtCollect;
        }

        /// <summary>Thời gian cho phép (giây thật).</summary>
        public static int TimeLimitSec(JobType t) => t == JobType.ArmoredVan ? 360 : t == JobType.CarOrder ? 480 : 420;

        public static int VanBags(Random rng) => 2 + rng.Next(3);                       // 2-4 túi
        public static int VanBagValue(Random rng) => 6000 + rng.Next(6001) / 100 * 100; // $6k-12k mỗi túi

        /// <summary>Giá trả cho xe theo đơn: theo giá trị xe và tình trạng (thân + máy, 0-1000 mỗi thứ), tối thiểu 30%.</summary>
        public static int CarOrderPay(int classValue, float body, float engine)
        {
            float cond = Math.Max(0.3f, Math.Min(1f, (Math.Max(0f, body) + Math.Max(0f, engine)) / 2000f));
            return (int)(classValue * cond) / 10 * 10;
        }

        public static int DebtAmount(Random rng) => 1500 + rng.Next(2501) / 100 * 100;   // $1.5k-4k
        public static int DebtCut(int debt) => debt / 2;                                  // bạn được giữ 50%

        /// <summary>Con nợ chịu trả: bị chĩa súng đủ lâu hoặc bị đánh tới máu dưới 60%.</summary>
        public static bool DebtorPays(float aimedSec, float healthRatio) => aimedSec >= 2f || healthRatio < 0.6f;

        /// <summary>Khoảng cách giữa các lời mời (ms thật): 5-10 phút.</summary>
        public static int OfferIntervalMs(Random rng) => 300_000 + rng.Next(300_000);

        public const int OfferValidMs = 180_000;
    }
}
