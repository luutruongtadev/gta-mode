using System.Drawing;
using GTA.Native;

namespace LeonidaHud
{
    /// <summary>
    /// Vẽ bằng native (tọa độ 0..1 theo màn hình). Đếm số lệnh vẽ mỗi frame: GTA bỏ các lệnh vượt giới hạn
    /// (các mod khác dùng chung), nên khi chạm ngân sách thì ngừng vẽ thay vì để mất phần cuối.
    /// </summary>
    internal static class Draw
    {
        public static int Budget = 700;
        public static int Used;
        public static float Scale = 1f;
        public static float Aspect = 16f / 9f;

        public static void BeginFrame()
        {
            Used = 0;
            float a = Function.Call<float>(Hash.GET_ASPECT_RATIO, false);
            Aspect = a > 0.1f ? a : 16f / 9f;
        }

        private static bool Take() { if (Used >= Budget) return false; Used++; return true; }

        /// <summary>Đổi chiều rộng "vuông" (theo chiều cao) sang tọa độ ngang.</summary>
        public static float W(float h) => h / Aspect;

        public static void Rect(float x, float y, float w, float h, Color c)
        {
            if (c.A == 0 || !Take()) return;
            Function.Call(Hash.DRAW_RECT, x, y, w, h, (int)c.R, (int)c.G, (int)c.B, (int)c.A, false);
        }

        /// <summary>Hình chữ nhật theo góc trên-trái.</summary>
        public static void Box(float left, float top, float w, float h, Color c) => Rect(left + w / 2f, top + h / 2f, w, h, c);

        public static void Sprite(string dict, string name, float x, float y, float w, float h, float rot, Color c)
        {
            if (c.A == 0) return;
            if (!Function.Call<bool>(Hash.HAS_STREAMED_TEXTURE_DICT_LOADED, dict))
            {
                Function.Call(Hash.REQUEST_STREAMED_TEXTURE_DICT, dict, false);
                return;
            }
            if (!Take()) return;
            Function.Call(Hash.DRAW_SPRITE, dict, name, x, y, w, h, rot, (int)c.R, (int)c.G, (int)c.B, (int)c.A, false, 0);
        }

        public enum Align { Left, Center, Right }

        public static void Text(string s, float x, float y, float size, Color c, Align align = Align.Left, int font = 4, bool outline = true)
        {
            if (string.IsNullOrEmpty(s) || c.A == 0 || !Take()) return;
            float sc = size * Scale;
            Function.Call(Hash.SET_TEXT_FONT, font);
            Function.Call(Hash.SET_TEXT_SCALE, sc, sc);
            Function.Call(Hash.SET_TEXT_COLOUR, (int)c.R, (int)c.G, (int)c.B, (int)c.A);
            if (outline) Function.Call(Hash.SET_TEXT_DROPSHADOW, 1, 0, 0, 0, (int)c.A);
            if (align == Align.Center) Function.Call(Hash.SET_TEXT_CENTRE, true);
            else if (align == Align.Right)
            {
                Function.Call(Hash.SET_TEXT_RIGHT_JUSTIFY, true);
                Function.Call(Hash.SET_TEXT_WRAP, 0f, x);
            }
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, s);
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y, 0);
        }

        /// <summary>Thanh tiến độ ngang (nền + phần đầy).</summary>
        public static void Bar(float left, float top, float w, float h, float ratio, Color fill, Color back)
        {
            Box(left, top, w, h, back);
            if (ratio > 0f) Box(left, top, w * (ratio > 1f ? 1f : ratio), h, fill);
        }

        public static Color Fade(Color c, int alpha) => Color.FromArgb(c.A * alpha / 255, c.R, c.G, c.B);
    }
}
