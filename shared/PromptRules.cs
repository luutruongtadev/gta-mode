using System;

namespace GtaMods.Shared
{
    /// <summary>
    /// Luật thuần của chữ thao tác gắn vào vật (WorldPrompt) - không gọi hàm GTA, có test.
    /// </summary>
    internal static class PromptRules
    {
        /// <summary>Tiến độ giữ phím 0..1 (needMs &lt;= 0 coi như xong ngay).</summary>
        public static float HoldProgress(int heldMs, int needMs) =>
            needMs <= 0 ? 1f : Math.Max(0f, Math.Min(1f, heldMs / (float)needMs));

        /// <summary>Chọn mục kế tiếp (vòng lại đầu / cuối). count = 0 thì trả về 0.</summary>
        public static int Step(int index, int delta, int count)
        {
            if (count <= 0) return 0;
            int i = (index + delta) % count;
            return i < 0 ? i + count : i;
        }

        /// <summary>Chấm thứ i (trên tổng n chấm, bắt đầu từ đỉnh, theo chiều kim đồng hồ) đã sáng chưa ở tiến độ ratio.</summary>
        public static bool DotLit(int i, int n, float ratio) => n > 0 && i < (int)Math.Round(ratio * n);

        /// <summary>Vị trí chấm thứ i trên vòng tròn bán kính 1 (đỉnh = (0, -1), chiều kim đồng hồ trên màn hình).</summary>
        public static void DotPosition(int i, int n, out float x, out float y)
        {
            double a = 2.0 * Math.PI * i / Math.Max(1, n);
            x = (float)Math.Sin(a);
            y = (float)-Math.Cos(a);
        }

        /// <summary>Độ mờ khi đứng xa: rõ hẳn trong near mét, mờ dần tới far, xa hơn thì ẩn (0..255).</summary>
        public static int DistanceAlpha(float dist, float near, float far)
        {
            if (dist <= near) return 255;
            if (dist >= far || far <= near) return 0;
            return (int)(255f * (far - dist) / (far - near));
        }
    }
}
