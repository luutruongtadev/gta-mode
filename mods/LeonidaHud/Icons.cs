using System.Collections.Generic;
using System.Drawing;
using System.IO;
using GTA.UI;

namespace LeonidaHud
{
    /// <summary>
    /// Icon PNG trong thư mục scripts\LeonidaHud\ (bộ icon riêng của mod, có thể thay bằng ảnh khác cùng tên).
    /// Mỗi icon tạo một CustomSprite một lần rồi dùng lại (không cấp phát mỗi frame). Thiếu file thì bỏ qua, không lỗi.
    /// </summary>
    internal static class Icons
    {
        private const string Folder = "LeonidaHud";
        private static string _dir;
        private static readonly Dictionary<string, CustomSprite> Cache = new Dictionary<string, CustomSprite>();
        private static readonly HashSet<string> Missing = new HashSet<string>();
        private static readonly string[] RingNames = new string[37];

        public static void Init(string baseDirectory)
        {
            _dir = Path.Combine(baseDirectory, Folder);
            for (int i = 0; i < RingNames.Length; i++) RingNames[i] = "ring_" + i.ToString("00");
        }

        private static CustomSprite Get(string name)
        {
            if (Cache.TryGetValue(name, out CustomSprite s)) return s;
            if (Missing.Contains(name) || _dir == null) return null;
            string path = Path.Combine(_dir, name + ".png");
            try
            {
                if (!File.Exists(path)) { Missing.Add(name); return null; }
                s = new CustomSprite(path, new SizeF(16f, 16f), PointF.Empty, Color.White, 0f, true);
                Cache[name] = s;
                return s;
            }
            catch { Missing.Add(name); return null; }
        }

        /// <summary>Vẽ icon vuông cạnh h (theo chiều cao màn hình) tại tâm (x, y), tọa độ 0..1.</summary>
        public static bool Draw(string name, float x, float y, float h, Color c, float rotation = 0f)
        {
            if (c.A == 0) return true;
            CustomSprite s = Get(name);
            if (s == null) return false;
            float w = LeonidaHud.Draw.W(h);
            s.Position = new PointF(x * Screen.Width, y * Screen.Height);
            s.Size = new SizeF(w * Screen.Width, h * Screen.Height);
            s.Color = c;
            s.Rotation = rotation;
            s.Draw();
            return true;
        }

        /// <summary>Vòng tiến độ (0..1) - 37 nấc.</summary>
        public static bool Ring(float ratio, float x, float y, float h, Color c)
        {
            int i = (int)(ratio * 36f + 0.5f);
            if (i < 0) i = 0; else if (i > 36) i = 36;
            return Draw(RingNames[i], x, y, h, c);
        }
    }
}
