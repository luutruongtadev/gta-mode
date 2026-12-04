using System.Drawing;
using GTA.Math;
using GTA.Native;

namespace GtaMods.Shared
{
    /// <summary>
    /// Hiển thị TIẾN ĐỘ bằng hình thay cho chữ "45%" / "3.2s" (quy ước chung của bộ mod):
    ///  - Bar: thanh tiến độ dưới giữa màn hình, nhãn ngắn ở trên (vd. "DANG CAU DIEN"), gợi ý nhỏ ở dưới (vd. "Backspace: bo").
    ///  - Ring / WorldRing: vòng chấm tiến độ (giống vòng giữ phím của WorldPrompt), đặt tại điểm trên màn hình hoặc tại vật 3D (ổ khóa, két...).
    /// Chỉ vẽ bằng DRAW_RECT + chữ của game; không cấp phát khi vẽ (nhãn là chuỗi hằng / do mod dựng sẵn).
    /// Gọi mỗi frame trong lúc tiến trình đang chạy.
    /// </summary>
    internal static class ProgressUI
    {
        private const int RingDots = 32;
        public static readonly Color DefaultAccent = Color.FromArgb(255, 255, 105, 180);

        private static readonly OutputArgument SxArg = new OutputArgument(), SyArg = new OutputArgument();

        /// <summary>Thanh tiến độ dưới giữa màn hình. ratio 0..1.</summary>
        public static void Bar(string label, float ratio, Color accent, string hint = null, float y = 0.88f)
        {
            ratio = Clamp01(ratio);
            const float w = 0.22f, h = 0.010f;
            float left = 0.5f - w / 2f;
            Rect(0.5f, y, w + 0.006f, h + 0.008f, Color.FromArgb(170, 10, 8, 18));
            Rect(0.5f, y, w, h, Color.FromArgb(150, 255, 255, 255));
            if (ratio > 0f) Rect(left + w * ratio / 2f, y, w * ratio, h, accent);
            if (!string.IsNullOrEmpty(label)) Text(label, 0.5f, y - 0.040f, 0.40f, Color.White);
            if (!string.IsNullOrEmpty(hint)) Text(hint, 0.5f, y + 0.010f, 0.28f, Color.FromArgb(200, 255, 255, 255));
        }

        public static void Bar(string label, float ratio, string hint = null) => Bar(label, ratio, DefaultAccent, hint);

        /// <summary>Vòng chấm tiến độ tại tọa độ màn hình (0..1), nhãn ở dưới vòng.</summary>
        public static void Ring(float x, float y, float ratio, Color accent, string label = null, float radius = 0.030f)
        {
            ratio = Clamp01(ratio);
            float aspect = Function.Call<float>(Hash.GET_ASPECT_RATIO, false);
            if (aspect < 0.5f) aspect = 16f / 9f;
            float wk = 1f / aspect;
            for (int i = 0; i < RingDots; i++)
            {
                PromptRules.DotPosition(i, RingDots, out float dx, out float dy);
                bool lit = PromptRules.DotLit(i, RingDots, ratio);
                Color c = lit ? accent : Color.FromArgb(110, 255, 255, 255);
                float s = lit ? 0.0050f : 0.0036f;
                Rect(x + dx * radius * wk, y + dy * radius, s * wk, s, c);
            }
            if (!string.IsNullOrEmpty(label)) Text(label, x, y + radius + 0.010f, 0.32f, Color.White);
        }

        /// <summary>Vòng tiến độ tại vị trí 3D. Điểm ngoài màn hình thì vẽ ở giữa phía dưới. </summary>
        public static void WorldRing(Vector3 world, float ratio, Color accent, string label = null)
        {
            float x = 0.5f, y = 0.80f;
            if (Function.Call<bool>(Hash.GET_SCREEN_COORD_FROM_WORLD_COORD, world.X, world.Y, world.Z, SxArg, SyArg))
            {
                x = SxArg.GetResult<float>();
                y = SyArg.GetResult<float>();
            }
            Ring(x, y, ratio, accent, label);
        }

        private static float Clamp01(float r) => r < 0f ? 0f : r > 1f ? 1f : r;

        private static void Rect(float x, float y, float w, float h, Color c) =>
            Function.Call(Hash.DRAW_RECT, x, y, w, h, (int)c.R, (int)c.G, (int)c.B, (int)c.A, false);

        private static void Text(string s, float x, float y, float size, Color c)
        {
            Function.Call(Hash.SET_TEXT_FONT, 4);
            Function.Call(Hash.SET_TEXT_SCALE, 0f, size);
            Function.Call(Hash.SET_TEXT_COLOUR, (int)c.R, (int)c.G, (int)c.B, (int)c.A);
            Function.Call(Hash.SET_TEXT_CENTRE, true);
            Function.Call(Hash.SET_TEXT_OUTLINE);
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, s);
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y, 0);
        }
    }
}
