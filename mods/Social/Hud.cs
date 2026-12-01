using GTA.Native;

namespace Social
{
    /// <summary>Vẽ chữ / khung đơn giản bằng native (tọa độ 0..1 theo màn hình).</summary>
    internal static class Hud
    {
        public enum Align { Left, Center, Right }

        public static void Text(string s, float x, float y, float scale, int r, int g, int b, int a, Align align = Align.Left, float wrapStart = 0f, float wrapEnd = 1f, int font = 4)
        {
            Function.Call(Hash.SET_TEXT_FONT, font);
            Function.Call(Hash.SET_TEXT_SCALE, scale, scale);
            Function.Call(Hash.SET_TEXT_COLOUR, r, g, b, a);
            Function.Call(Hash.SET_TEXT_OUTLINE);
            if (align == Align.Center) Function.Call(Hash.SET_TEXT_CENTRE, true);
            else if (align == Align.Right) Function.Call(Hash.SET_TEXT_RIGHT_JUSTIFY, true);
            Function.Call(Hash.SET_TEXT_WRAP, wrapStart, wrapEnd);
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, s ?? "");
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y, 0);
        }

        public static void Rect(float x, float y, float w, float h, int r, int g, int b, int a) =>
            Function.Call(Hash.DRAW_RECT, x, y, w, h, r, g, b, a, false);

        /// <summary>Độ rộng khung dọc 9:16 trên màn hình hiện tại (16:9 -> ~0.316).</summary>
        public static float VerticalFrameWidth()
        {
            float aspect = Function.Call<float>(Hash.GET_ASPECT_RATIO, false);
            if (aspect <= 0.1f) aspect = 16f / 9f;
            return (9f / 16f) / aspect;
        }

        /// <summary>Che hai bên để thành khung dọc 9:16 (alpha 255 = viền đen đặc).</summary>
        public static void VerticalBars(int alpha)
        {
            float fw = VerticalFrameWidth();
            float side = (1f - fw) / 2f;
            Rect(side / 2f, 0.5f, side, 1f, 0, 0, 0, alpha);
            Rect(1f - side / 2f, 0.5f, side, 1f, 0, 0, 0, alpha);
        }
    }
}
