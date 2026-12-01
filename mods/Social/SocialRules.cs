using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Social
{
    /// <summary>Các "khoảnh khắc" được ghi vào clip / livestream. Mỗi loại cộng điểm khác nhau.</summary>
    public enum Moment { Speed, Air, Wanted, Shooting, Landmark, GoldenHour, Supercar, Crash, Swim, Height }

    /// <summary>Điểm của một clip đang quay (người chơi tự quay). Code thuần - có test.</summary>
    public sealed class ClipScore
    {
        public float Points;
        public float Seconds;
        public int MaxStars;
        public float BestAir, TopSpeedKmh;
        public string Landmark;
        public readonly HashSet<Moment> Tags = new HashSet<Moment>();
        public readonly HashSet<Moment> Once = new HashSet<Moment>();
    }

    public static class ClipRules
    {
        public const float MinSeconds = 5f, MaxSeconds = 60f;

        /// <summary>Nhiều người quay cùng một vụ (nhiều góc máy) -> lan truyền nhanh hơn, tối đa x2.</summary>
        public static double FilmerBoost(int filmers) => filmers <= 1 ? 1.0 : Math.Min(2.0, 1.0 + 0.35 * (filmers - 1));

        /// <summary>Cộng điểm cho một khoảnh khắc. Landmark / giờ vàng / siêu xe chỉ tính một lần mỗi clip.</summary>
        public static float Add(ClipScore c, Moment m, float amount)
        {
            float pts;
            switch (m)
            {
                case Moment.Speed: pts = amount >= 150f ? (amount - 120f) / 30f : 0f; c.TopSpeedKmh = Math.Max(c.TopSpeedKmh, amount); break; // amount = km/h, gọi mỗi giây
                case Moment.Air: pts = amount >= 1f ? amount * amount * 6f : 0f; c.BestAir = Math.Max(c.BestAir, amount); break;              // amount = giây bay
                case Moment.Wanted: pts = amount * 1.5f; c.MaxStars = Math.Max(c.MaxStars, (int)amount); break;                              // amount = số sao, mỗi giây
                case Moment.Shooting: pts = 0.8f; break;
                case Moment.Crash: pts = 6f; break;
                case Moment.Swim: pts = 0.3f; break;
                case Moment.Height: pts = 0.6f; break;
                case Moment.Landmark: pts = 15f; break;
                case Moment.GoldenHour: pts = 6f; break;
                case Moment.Supercar: pts = 10f; break;
                default: pts = 0f; break;
            }
            if (pts <= 0f) return 0f;
            if (m == Moment.Landmark || m == Moment.GoldenHour || m == Moment.Supercar)
            {
                if (c.Once.Contains(m)) return 0f;
                c.Once.Add(m);
            }
            c.Points += pts;
            c.Tags.Add(m);
            return pts;
        }

        /// <summary>Mức độ 1-5 của clip. Clip quá dài mà ít chuyện thì bị "chán" (chia theo độ dài).</summary>
        public static int Intensity(ClipScore c)
        {
            if (c.Seconds < MinSeconds) return 0;
            float pts = c.Points * (c.Seconds > 30f ? 30f / c.Seconds * 0.5f + 0.5f : 1f);
            return pts < 12 ? 1 : pts < 30 ? 2 : pts < 60 ? 3 : pts < 110 ? 4 : 5;
        }

        /// <summary>Clip tự quay có cảnh sát truy đuổi mà lộ mặt -> tự "tố" mình (tăng tai tiếng).</summary>
        public static bool SelfIncriminating(ClipScore c, bool faceVisible) => faceVisible && c.MaxStars > 0;

        public static string Caption(ClipScore c, string zone)
        {
            var sb = new StringBuilder();
            if (c.MaxStars >= 3) sb.Append("Canh sat duoi ca thanh pho ma van chill. ");
            else if (c.MaxStars > 0) sb.Append("Bi canh sat de y chut thoi. ");
            if (c.BestAir >= 2.5f) sb.Append("Bay " + c.BestAir.ToString("0.0", CultureInfo.InvariantCulture) + "s tren khong!! ");
            else if (c.BestAir >= 1f) sb.Append("Cu nhay nhe. ");
            if (c.TopSpeedKmh >= 200f) sb.Append(c.TopSpeedKmh.ToString("0", CultureInfo.InvariantCulture) + "km/h, ai theo kip? ");
            if (c.Tags.Contains(Moment.Supercar)) sb.Append("Xe moi ve. ");
            if (c.Tags.Contains(Moment.Shooting)) sb.Append("Hoi on ao mot chut. ");
            if (c.Landmark != null) sb.Append($"View {c.Landmark} dinh that. ");
            else if (c.Tags.Contains(Moment.GoldenHour)) sb.Append("Hoang hon dep qua. ");
            if (sb.Length == 0) sb.Append($"Mot ngay binh thuong o {zone}. ");
            sb.Append(Hashtags(c));
            return sb.ToString().Trim();
        }

        public static string Hashtags(ClipScore c)
        {
            var sb = new StringBuilder("#LosSantos");
            if (c.MaxStars > 0) sb.Append(" #truyduoi");
            if (c.BestAir >= 1f) sb.Append(" #stunt");
            if (c.TopSpeedKmh >= 150f) sb.Append(" #tocdo");
            if (c.Landmark != null || c.Tags.Contains(Moment.GoldenHour)) sb.Append(" #view");
            return sb.ToString();
        }
    }

    /// <summary>Phát trực tiếp: người xem, độ "hype", tiền donate, chat. Code thuần - có test.</summary>
    public static class LiveRules
    {
        /// <summary>Người xem mục tiêu: 20 + 2% người theo dõi, nhân theo hype (0..1) -> 0.3x..2.5x.</summary>
        public static int TargetViewers(long followers, float hype)
        {
            double baseV = 20 + followers * 0.02;
            return (int)(baseV * (0.3 + Clamp01(hype) * 2.2));
        }

        /// <summary>Người xem tiến dần về mục tiêu (không nhảy số đột ngột).</summary>
        public static int StepViewers(int current, int target, float dt, Random rng)
        {
            double diff = target - current;
            double step = diff * Math.Min(1.0, dt * 0.25) + (rng.NextDouble() - 0.5) * Math.Max(2, current * 0.02);
            return Math.Max(0, (int)Math.Round(current + step));
        }

        /// <summary>Hype tăng theo điểm khoảnh khắc, tự nguội ~4%/giây. Đứng yên lâu thì chán.</summary>
        public static float StepHype(float hype, float dt, float points) =>
            Clamp01(hype * (float)Math.Pow(0.96, dt) + points * 0.02f);

        /// <summary>Xác suất có người donate trong dt giây.</summary>
        public static double DonateChance(int viewers, float hype, float dt) => Math.Min(0.9, viewers * 0.00025 * (0.2 + hype) * dt);

        public static int DonateAmount(Random rng, float hype)
        {
            int[] tiers = { 5, 10, 20, 50, 100, 500 };
            int max = hype > 0.8f ? 6 : hype > 0.5f ? 5 : 4;
            return tiers[rng.Next(max)];
        }

        /// <summary>Người theo dõi mới khi kết thúc live: theo số người xem cao nhất và thời lượng.</summary>
        public static long FollowersGained(int peakViewers, float minutes) =>
            (long)(peakViewers * 0.08 * Math.Min(1.0, minutes / 5.0));

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }

    /// <summary>Tình huống đang diễn ra để chat / bình luận "phản ứng".</summary>
    [Flags]
    public enum ChatCtx { None = 0, Fast = 1, Air = 2, Wanted = 4, Shooting = 8, Idle = 16, Night = 32, Water = 64, Crash = 128 }

    /// <summary>Bình luận / chat của "người xem" (chữ không dấu - font game không có dấu).</summary>
    public static class ChatRules
    {
        public static readonly string[] Users =
        {
            "minhthu.ls", "baodz99", "vespucci_vibes", "kyle_lsc", "ngoc.anh", "trucker_mike", "dev_ls", "hoangbeo", "lsc_racer", "sandy_sam",
            "tuananh_2k", "mirror.mom", "grove_g", "chill_cat", "anon_8892", "leo_moto", "maze_bank_fan", "luxe.lana", "jaylo", "nini.vlog",
        };

        private static readonly string[] Generic = { "hello moi nguoi", "dang lam gi vay", "tha tim", "xem tu Paleto ne", "di dau day", "hay qua", "ai xem cung khong", "LOL", "follow roi nha" };
        private static readonly string[] FastL = { "cham thoi ong oi", "toc do vl", "xe gi ma nhanh vay", "dung luot nua", "ga het co" };
        private static readonly string[] AirL = { "BAYYYY", "dinh cao", "replay di", "tim dap chan", "GTA ngoai doi" };
        private static readonly string[] WantedL = { "canh sat kia!!!", "chay di", "tat live di ong", "lam vay co bi bat khong", "chac chet roi", "dang live ma bi duoi kkk" };
        private static readonly string[] ShootL = { "ui ui", "tieng gi vay", "bao cong an bay gio", "dien that roi" };
        private static readonly string[] IdleL = { "chan qua", "lam gi di", "ngu gat roi", "di choi dau di", "out day" };
        private static readonly string[] NightL = { "thanh pho ve dem dep ghe", "dem roi chua ngu a" };
        private static readonly string[] WaterL = { "boi luon ha", "nuoc co lanh khong" };
        private static readonly string[] CrashL = { "ui do xe", "co sao khong", "tieng do kinh vl", "bao hiem lo" };

        public static string Line(ChatCtx ctx, Random rng)
        {
            var pools = new List<string[]>(4) { Generic };
            if ((ctx & ChatCtx.Fast) != 0) pools.Add(FastL);
            if ((ctx & ChatCtx.Air) != 0) { pools.Add(AirL); pools.Add(AirL); }
            if ((ctx & ChatCtx.Wanted) != 0) { pools.Add(WantedL); pools.Add(WantedL); }
            if ((ctx & ChatCtx.Shooting) != 0) pools.Add(ShootL);
            if ((ctx & ChatCtx.Idle) != 0) { pools.Add(IdleL); pools.Add(IdleL); }
            if ((ctx & ChatCtx.Night) != 0) pools.Add(NightL);
            if ((ctx & ChatCtx.Water) != 0) pools.Add(WaterL);
            if ((ctx & ChatCtx.Crash) != 0) pools.Add(CrashL);
            string[] pool = pools[ctx == ChatCtx.None ? 0 : rng.Next(pools.Count)];
            return pool[rng.Next(pool.Length)];
        }

        public static string User(Random rng) => Users[rng.Next(Users.Length)];

        /// <summary>Bình luận dưới một bài (khi xem reels). Ổn định theo bài (cùng seed -> cùng bình luận).</summary>
        public static List<string> Comments(Post p, int count)
        {
            var rng = new Random((p.Text ?? "").GetHashCode() ^ (p.Author ?? "").GetHashCode());
            string[] pool = p.Kind == PostKind.Viral && p.AboutPlayer
                ? new[] { "nhin quen quen", "ai biet nguoi nay khong", "tag canh sat vao", "o gan nha toi!!", "may ma toi vua di qua", "mat ro luon kia" }
                : p.Kind == PostKind.Viral
                ? new[] { "ghe qua", "o dau vay", "toi cung thay", "LS bay gio loan qua", "share cho moi nguoi biet", "camera quay ro ghe" }
                : p.Kind == PostKind.Mine
                ? new[] { "dinh qua", "idol", "cho xin info", "lan sau quay tiep nhe", "follow roi", "xe dep vay", "quay bang may gi vay" }
                : new[] { "dung roi", "+1", "that luon", "hom qua cung vay", "LS muon nam" };
            var list = new List<string>(count);
            for (int i = 0; i < count; i++) list.Add("@" + Users[rng.Next(Users.Length)] + ": " + pool[rng.Next(pool.Length)]);
            return list;
        }
    }

    /// <summary>Fan / người nhận ra bạn ngoài đường. Code thuần - có test.</summary>
    public static class FanRules
    {
        /// <summary>Xác suất (mỗi lần kiểm tra ~30 giây) có fan ra xin chụp ảnh. Dưới 2.000 người theo dõi: không ai biết bạn.</summary>
        public static double FanChance(long followers) => followers < 2000 ? 0 : Math.Min(0.35, 0.05 + Math.Log10(followers / 2000.0) * 0.12);

        /// <summary>Xác suất người lạ nhận ra "tội phạm trên mạng" và gọi cảnh sát (tai tiếng từ 50, không đeo mặt nạ).</summary>
        public static double SnitchChance(int infamy, bool masked) => masked || infamy < 50 ? 0 : Math.Min(0.3, (infamy - 40) * 0.005);

        /// <summary>Chụp ảnh cùng fan: +người theo dõi (nhiều fan hơn khi đã nổi tiếng).</summary>
        public static long SelfieFollowers(long followers, Random rng) => 5 + rng.Next(10) + followers / 2000;
    }
}
