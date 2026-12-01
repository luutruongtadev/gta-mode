using System;
using System.Globalization;

namespace Focus
{
    // =====================================================================================
    // KỸ NĂNG TẬP TRUNG – code thuần (không gọi hàm GTA) -> có test tự động.
    // Năng lượng cạn khi dùng, hồi khi nghỉ. Dùng nhiều thì lên cấp (tối đa 5):
    // năng lượng nhiều hơn, cạn chậm hơn, chậm thời gian sâu hơn, thấy xa hơn, đánh dấu nhiều mục tiêu hơn.
    // =====================================================================================

    public sealed class FocusState
    {
        public float Energy = 100f;
        public int Xp;
        public int Level => FocusRules.LevelOf(Xp);
    }

    public static class FocusRules
    {
        public const int MaxLevel = 5;
        public static readonly int[] LevelXp = { 0, 60, 180, 400, 800 };   // XP cần để đạt cấp 1..5

        public static int LevelOf(int xp)
        {
            int lv = 1;
            for (int i = 1; i < LevelXp.Length; i++) if (xp >= LevelXp[i]) lv = i + 1;
            return lv;
        }

        public static float MaxEnergy(int level) => 100f + (Clamp(level) - 1) * 25f;
        public static float DrainPerSecond(int level) => new[] { 12f, 10f, 8.5f, 7f, 6f }[Clamp(level) - 1];
        public const float RegenPerSecond = 6f, RegenDelay = 2f, MinToStart = 15f;
        public static float TimeScale(int level) => new[] { 0.45f, 0.40f, 0.35f, 0.30f, 0.25f }[Clamp(level) - 1];
        public static float SenseRadius(int level) => 40f + (Clamp(level) - 1) * 15f;
        public static int MaxMarks(int level) => level >= 5 ? 4 : level >= 3 ? 3 : 2;

        public const int XpPerSecond = 1, XpPerMarkedKill = 5;

        private static int Clamp(int l) => l < 1 ? 1 : l > MaxLevel ? MaxLevel : l;

        /// <summary>Cạn năng lượng khi đang tập trung. Trả về false nếu hết (phải thoát).</summary>
        public static bool Drain(FocusState s, float dt)
        {
            s.Energy = Math.Max(0f, s.Energy - DrainPerSecond(s.Level) * dt);
            return s.Energy > 0f;
        }

        /// <summary>Hồi năng lượng khi không dùng (sau RegenDelay giây nghỉ).</summary>
        public static void Regen(FocusState s, float idleSeconds, float dt)
        {
            if (idleSeconds < RegenDelay) return;
            s.Energy = Math.Min(MaxEnergy(s.Level), s.Energy + RegenPerSecond * dt);
        }

        /// <summary>Cộng XP; trả về true nếu vừa lên cấp.</summary>
        public static bool AddXp(FocusState s, int xp)
        {
            int before = s.Level;
            s.Xp = Math.Max(0, s.Xp + xp);
            return s.Level > before;
        }

        public static string Serialize(FocusState s) => s.Xp.ToString(CultureInfo.InvariantCulture) + "|" + s.Energy.ToString("0.#", CultureInfo.InvariantCulture);

        public static FocusState Parse(string raw)
        {
            var s = new FocusState();
            if (string.IsNullOrEmpty(raw)) return s;
            string[] f = raw.Split('|');
            if (int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int xp)) s.Xp = Math.Max(0, Math.Min(1000000, xp));
            if (f.Length > 1 && float.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float e) && !float.IsNaN(e))
                s.Energy = Math.Max(0f, Math.Min(MaxEnergy(s.Level), e));
            return s;
        }
    }
}
