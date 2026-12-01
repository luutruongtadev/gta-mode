using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Social
{
    public enum PostKind { Ambient, Viral, Mine }

    public sealed class Post
    {
        public string Author, Text;
        public PostKind Kind;
        public int Intensity = 1;     // 1-5 mức độ gây chú ý
        public long Views, Likes;
        public int AgeMinutes;        // tuổi bài (phút trong game)
        public bool AboutPlayer;      // clip có bạn lộ mặt
        public float X, Y, Z;         // nơi quay clip (0 = không có) - xem reels thì máy quay bay tới đây
        public int Filmers;           // số người quay (càng nhiều góc quay càng lan nhanh)

        public bool HasPlace => X != 0f || Y != 0f;
    }

    /// <summary>Luật mạng xã hội - code thuần (không gọi hàm GTA), có test tự động.</summary>
    public static class SocialSim
    {
        public const int MaxPosts = 25;

        /// <summary>Lượt xem tăng theo thời gian, nhanh lúc đầu rồi chậm dần (bài cũ hơn 12 giờ gần như đứng).</summary>
        public static void Grow(Post p, int minutes, long followers, Random rng)
        {
            for (int i = 0; i < minutes; i++, p.AgeMinutes++)
            {
                double fresh = p.AgeMinutes < 720 ? Math.Exp(-p.AgeMinutes / 240.0) : 0.02;
                double rate = p.Kind == PostKind.Mine
                    ? (5 + followers * 0.004) * fresh
                    : p.Kind == PostKind.Viral ? 40 * p.Intensity * p.Intensity * fresh * ClipRules.FilmerBoost(p.Filmers)
                    : 3 * fresh;
                long add = (long)(rate * (0.6 + rng.NextDouble() * 0.8));
                p.Views += add;
                p.Likes += (long)(add * (p.Kind == PostKind.Mine ? 0.12 : 0.06));
            }
        }

        /// <summary>Người theo dõi mới từ lượt thích bài của mình.</summary>
        public static long FollowersFromLikes(long likes) => likes / 15;

        /// <summary>Tiền tài trợ mỗi ngày: từ 1.000 người theo dõi, $1 cho mỗi 20 người.</summary>
        public static int Sponsorship(long followers) => followers < 1000 ? 0 : (int)(followers / 20);

        /// <summary>Clip phạm tội lộ mặt làm tăng "tai tiếng" (0-100); mỗi ngày nguội 3.</summary>
        public static int AddInfamy(int infamy, int intensity, bool faceVisible) =>
            faceVisible ? Math.Min(100, infamy + intensity * 5) : infamy;

        public static int DecayInfamy(int infamy, int days) => Math.Max(0, infamy - 3 * days);

        /// <summary>Hệ số khoảng cách cảnh sát nhận ra bạn theo tai tiếng (1.0 - 2.0).</summary>
        public static float RecognitionFactor(int infamy) => 1f + Math.Max(0, Math.Min(100, infamy)) / 100f;

        public static string FormatCount(long n) =>
            n >= 1_000_000 ? (n / 1_000_000.0).ToString("0.#", CultureInfo.InvariantCulture) + "tr"
            : n >= 1000 ? (n / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k" : n.ToString(CultureInfo.InvariantCulture);

        public static void Trim(List<Post> posts)
        {
            if (posts.Count > MaxPosts) posts.RemoveRange(MaxPosts, posts.Count - MaxPosts);
        }

        // ------------------------------------------------------------------ lưu / đọc

        public static string Serialize(List<Post> posts)
        {
            var sb = new StringBuilder();
            foreach (Post p in posts)
            {
                if (sb.Length > 0) sb.Append('^');
                sb.Append(E(p.Author)).Append('~').Append(E(p.Text)).Append('~').Append((int)p.Kind).Append('~').Append(p.Intensity)
                  .Append('~').Append(p.Views.ToString(CultureInfo.InvariantCulture)).Append('~').Append(p.Likes.ToString(CultureInfo.InvariantCulture))
                  .Append('~').Append(p.AgeMinutes).Append('~').Append(p.AboutPlayer ? "1" : "0")
                  .Append('~').Append(p.X.ToString("0.#", CultureInfo.InvariantCulture)).Append('~').Append(p.Y.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append('~').Append(p.Z.ToString("0.#", CultureInfo.InvariantCulture)).Append('~').Append(p.Filmers);
            }
            return sb.ToString();
        }

        public static List<Post> Parse(string raw)
        {
            var list = new List<Post>();
            if (string.IsNullOrEmpty(raw)) return list;
            foreach (string part in raw.Split('^'))
            {
                string[] f = part.Split('~');
                if (f.Length < 8) continue;
                long.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out long views);
                long.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out long likes);
                int.TryParse(f[2], out int kind);
                int.TryParse(f[3], out int intensity);
                int.TryParse(f[6], out int age);
                var post = new Post { Author = U(f[0]), Text = U(f[1]), Kind = (PostKind)Math.Max(0, Math.Min(2, kind)), Intensity = Math.Max(1, Math.Min(5, intensity)),
                                      Views = Math.Max(0, views), Likes = Math.Max(0, likes), AgeMinutes = Math.Max(0, age), AboutPlayer = f[7] == "1" };
                if (f.Length >= 12) // bản cũ không có vị trí / số người quay
                {
                    float.TryParse(f[8], NumberStyles.Float, CultureInfo.InvariantCulture, out post.X);
                    float.TryParse(f[9], NumberStyles.Float, CultureInfo.InvariantCulture, out post.Y);
                    float.TryParse(f[10], NumberStyles.Float, CultureInfo.InvariantCulture, out post.Z);
                    int.TryParse(f[11], out post.Filmers);
                }
                list.Add(post);
            }
            return list;
        }

        private static string E(string s) => (s ?? "").Replace("%", "%25").Replace("^", "%5E").Replace("~", "%7E");
        private static string U(string s) => s.Replace("%7E", "~").Replace("%5E", "^").Replace("%25", "%");
    }
}
