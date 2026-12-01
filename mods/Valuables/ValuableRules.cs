using System;
using System.Collections.Generic;

namespace Valuables
{
    // =====================================================================================
    // ĐỒ QUÝ & CHỢ ĐEN – code thuần (không gọi hàm GTA) -> có test tự động.
    //  - Danh mục đồ quý (giá, trọng lượng, vật thể khi nằm dưới đất).
    //  - Nơi thu mua: tiệm cầm đồ (rẻ, hỏi han), tay buôn chợ đen (khá, rủi ro), tiệm vàng (cao, chỉ đồ sạch).
    //  - Đồ "nóng": vừa cướp trong 2 ngày trong game; vàng / kim cương tăng giá khi kinh tế suy thoái.
    //  - Bảng rơi đồ: người đi đường, người giàu, két ngân hàng, tủ trang sức, két nhà giàu, đồ trong nhà.
    // =====================================================================================

    public sealed class ValuableDef
    {
        public string Id, Name, Model;
        public int Min, Max;
        public float Weight;
        public bool Jewelry;     // tiệm vàng nhận
        public bool Precious;    // vàng / kim cương: giá theo kinh tế
    }

    public enum Buyer { Pawn, Fence, Jeweler }

    public enum FenceOutcome { Deal, Sting, RipOff }

    public static class ValuableRules
    {
        public const int HotMinutes = 2 * 1440;

        private static ValuableDef V(string id, string name, int min, int max, float kg, string model, bool jewelry = false, bool precious = false) =>
            new ValuableDef { Id = "val:" + id, Name = name, Min = min, Max = max, Weight = kg, Model = model, Jewelry = jewelry, Precious = precious };

        public static readonly ValuableDef[] All =
        {
            V("diamond", "Kim cuong", 3000, 15000, 0.05f, "h4_prop_h4_diamond_01a", true, true),
            V("ring", "Nhan vang", 500, 2000, 0.02f, "prop_ld_wallet_01", true, true),
            V("necklace", "Day chuyen", 800, 3000, 0.05f, "prop_ld_wallet_01", true, true),
            V("watch", "Dong ho dat tien", 1000, 8000, 0.15f, "prop_ld_wallet_01", true),
            V("goldbar", "Thoi vang", 9000, 11000, 1f, "prop_gold_bar", true, true),
            V("wallet", "Vi tien", 40, 400, 0.1f, "prop_ld_wallet_01"),
            V("phone", "Dien thoai", 100, 400, 0.2f, "prop_npc_phone"),
            V("laptop", "Laptop", 300, 900, 2f, "prop_laptop_01a"),
            V("painting", "Tranh nghe thuat", 5000, 40000, 6f, "prop_cs_cardbox_01"),
            V("statue", "Tuong co", 3000, 20000, 8f, "prop_ld_case_01"),
        };

        public static ValuableDef ById(string id)
        {
            foreach (ValuableDef d in All) if (d.Id == id) return d;
            return null;
        }

        public static int RollValue(ValuableDef d, Random rng) => (d.Min + rng.Next(d.Max - d.Min + 1)) / 10 * 10;

        public static string BuyerName(Buyer b) => b == Buyer.Pawn ? "Tiem cam do" : b == Buyer.Fence ? "Tay buon cho den" : "Tiem vang";

        /// <summary>Hệ số vàng / kim cương theo chu kỳ kinh tế (giống Business): suy thoái 1.15, tăng trưởng 0.95.</summary>
        public static float PreciousCycle(int dayNumber)
        {
            double x = Math.Sin((dayNumber / 14) * 12.9898 + 3.1 * 78.233) * 43758.5453;
            double f = x - Math.Floor(x);
            return f < 0.25 ? 1.15f : f > 0.75 ? 0.95f : 1f;
        }

        /// <summary>Có mua không (tiệm vàng chỉ nhận trang sức sạch).</summary>
        public static bool Accepts(Buyer b, ValuableDef d, bool hot) => b != Buyer.Jeweler || (d != null && d.Jewelry && !hot);

        /// <summary>Giá trả cho một món (0 nếu không mua).</summary>
        public static int Offer(Buyer b, ValuableDef d, int value, bool hot, int dayNumber)
        {
            if (!Accepts(b, d, hot) || value <= 0) return 0;
            float f = b == Buyer.Pawn ? 0.45f : b == Buyer.Fence ? 0.68f : 0.9f;
            if (hot) f *= b == Buyer.Pawn ? 0.7f : 0.9f;
            if (d != null && d.Precious) f *= PreciousCycle(dayNumber);
            return (int)(value * f);
        }

        /// <summary>Tiệm cầm đồ: bán đồ nóng thì chủ tiệm có thể báo cảnh sát.</summary>
        public const double PawnReportChance = 0.5;

        public static FenceOutcome RollFence(Random rng)
        {
            double r = rng.NextDouble();
            return r < 0.10 ? FenceOutcome.Sting : r < 0.17 ? FenceOutcome.RipOff : FenceOutcome.Deal;
        }

        // ------------------------------------------------------------------ bảng rơi đồ

        /// <summary>Danh sách mã đồ rơi ra theo bảng.</summary>
        public static List<string> Loot(string table, Random rng)
        {
            var l = new List<string>();
            void Maybe(string id, double p) { if (rng.NextDouble() < p) l.Add("val:" + id); }
            switch (table)
            {
                case "rich":       // người ăn mặc sang
                    Maybe("wallet", 0.9); Maybe("phone", 0.6); Maybe("watch", 0.35); Maybe("ring", 0.2); Maybe("necklace", 0.12);
                    break;
                case "person":     // người đi đường
                    Maybe("wallet", 0.6); Maybe("phone", 0.35); Maybe("watch", 0.05);
                    break;
                case "vault":      // két ngân hàng
                    for (int i = 1 + rng.Next(3); i > 0; i--) l.Add("val:goldbar");
                    for (int i = rng.Next(3); i > 0; i--) l.Add("val:diamond");
                    break;
                case "case":       // tủ kính tiệm trang sức
                    for (int i = 2 + rng.Next(2); i > 0; i--)
                    {
                        double r = rng.NextDouble();
                        l.Add(r < 0.15 ? "val:diamond" : r < 0.45 ? "val:watch" : r < 0.75 ? "val:necklace" : "val:ring");
                    }
                    break;
                case "safe":       // két sắt nhà giàu
                    Maybe("goldbar", 0.5); Maybe("diamond", 0.5); Maybe("watch", 0.6); Maybe("necklace", 0.4); l.Add("val:wallet");
                    break;
                case "house":      // đồ giá trị trong nhà / sân
                    Maybe("laptop", 0.8); Maybe("painting", 0.4); Maybe("statue", 0.25);
                    break;
                case "debtor":     // con nợ (phi vụ đòi nợ)
                    Maybe("watch", 0.7); Maybe("ring", 0.4);
                    break;
            }
            return l;
        }
    }
}
