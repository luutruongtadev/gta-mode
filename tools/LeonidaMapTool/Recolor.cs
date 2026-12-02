using System;
using System.Collections.Generic;
using System.Globalization;

namespace LeonidaMapTool
{
    /// <summary>Màu RGB đơn giản.</summary>
    internal struct Rgb
    {
        public byte R, G, B;
        public Rgb(int r, int g, int b) { R = Clamp(r); G = Clamp(g); B = Clamp(b); }
        public static byte Clamp(int v) => (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
        public override string ToString() => R + "," + G + "," + B;

        public static bool TryParse(string s, out Rgb c)
        {
            c = default;
            if (string.IsNullOrWhiteSpace(s)) return false;
            string[] p = s.Split(',');
            if (p.Length != 3) return false;
            if (!int.TryParse(p[0].Trim(), out int r) || !int.TryParse(p[1].Trim(), out int g) || !int.TryParse(p[2].Trim(), out int b)) return false;
            c = new Rgb(r, g, b);
            return true;
        }
    }

    /// <summary>
    /// Bảng màu bản đồ. Mỗi điểm ảnh được xếp vào một lớp theo độ sáng (và nước theo sắc xanh):
    /// tối nhất = đất / nền, trung bình = nhà, sáng = đường. Lớp nào có màu đích thì đổi sang màu đó
    /// (giữ chi tiết sáng tối của ảnh gốc theo Detail), lớp không đặt màu thì giữ nguyên.
    /// Ngưỡng tùy ảnh gốc -> chạy "analyze" để xem phân bố độ sáng rồi chỉnh trong LeonidaMap.ini.
    /// </summary>
    internal sealed class Palette
    {
        public float LandMax = 0.235f, BuildingMax = 0.34f; // ngưỡng độ sáng 0..1
        public int WaterBlueMargin = 9;                     // B hơn R ít nhất bấy nhiêu và G hơn R ít nhất một nửa -> nước (xanh ngọc)
        public Rgb? Land, Building, Road, Water;
        public float Detail = 0.6f;                         // 0 = màu phẳng, 1 = giữ hết sáng tối gốc
        public float Strength = 1f;                         // 0..1 trộn với màu gốc

        public static Palette FromIni(IDictionary<string, string> ini)
        {
            var p = new Palette();
            p.LandMax = GetF(ini, "LandMax", p.LandMax);
            p.BuildingMax = GetF(ini, "BuildingMax", p.BuildingMax);
            p.WaterBlueMargin = (int)GetF(ini, "WaterBlueMargin", p.WaterBlueMargin);
            p.Detail = GetF(ini, "Detail", p.Detail);
            p.Strength = GetF(ini, "Strength", p.Strength);
            p.Land = GetC(ini, "Land"); p.Building = GetC(ini, "Building"); p.Road = GetC(ini, "Road"); p.Water = GetC(ini, "Water");
            return p;
        }

        private static float GetF(IDictionary<string, string> ini, string k, float def) =>
            ini.TryGetValue(k, out string v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : def;

        private static Rgb? GetC(IDictionary<string, string> ini, string k) =>
            ini.TryGetValue(k, out string v) && Rgb.TryParse(v, out Rgb c) ? c : (Rgb?)null;

        public enum Kind { Land, Building, Road, Water }

        public static float Luma(int r, int g, int b) => (0.299f * r + 0.587f * g + 0.114f * b) / 255f;

        public Kind Classify(int r, int g, int b)
        {
            // Nước GTA V có R thấp nhất, G và B cao hơn (vd. 57,74,79). Nhà / đất / đường gần như xám trung tính.
            if (b - r >= WaterBlueMargin && g - r >= WaterBlueMargin / 2) return Kind.Water;
            float l = Luma(r, g, b);
            if (l <= LandMax) return Kind.Land;
            if (l <= BuildingMax) return Kind.Building;
            return Kind.Road;
        }

        /// <summary>Đổi màu một điểm ảnh (alpha giữ nguyên).</summary>
        public void Apply(ref byte r, ref byte g, ref byte b)
        {
            Kind k = Classify(r, g, b);
            Rgb? target = k == Kind.Land ? Land : k == Kind.Building ? Building : k == Kind.Road ? Road : Water;
            if (target == null) return;
            float l = Luma(r, g, b);
            float lo = k == Kind.Land ? 0f : k == Kind.Building ? LandMax : k == Kind.Road ? BuildingMax : 0f;
            float hi = k == Kind.Land ? LandMax : k == Kind.Building ? BuildingMax : k == Kind.Road ? 1f : 1f;
            float mid = (lo + hi) / 2f, span = Math.Max(0.05f, hi - lo);
            float shade = 1f + Detail * (l - mid) / span; // sáng hơn / tối hơn giữa lớp
            Rgb t = target.Value;
            int nr = (int)(t.R * shade), ng = (int)(t.G * shade), nb = (int)(t.B * shade);
            r = Rgb.Clamp((int)(r + (nr - r) * Strength));
            g = Rgb.Clamp((int)(g + (ng - g) * Strength));
            b = Rgb.Clamp((int)(b + (nb - b) * Strength));
        }

        public void Apply(Image32 img)
        {
            byte[] p = img.Rgba;
            for (int i = 0; i < p.Length; i += 4) Apply(ref p[i], ref p[i + 1], ref p[i + 2]);
        }
    }

    internal static class Recolor
    {
        /// <summary>Kiểu pastel: giảm độ bão hòa một chút và kéo về trắng (cho icon bản đồ).</summary>
        public static void Pastel(Image32 img, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            byte[] p = img.Rgba;
            for (int i = 0; i < p.Length; i += 4)
            {
                if (p[i + 3] == 0) continue;
                int r = p[i], g = p[i + 1], b = p[i + 2];
                int grey = (r + g + b) / 3;
                // giữ màu đen / trắng (viền, ký hiệu) - chỉ làm nhạt phần có màu
                int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                if (max - min < 24) continue;
                float sat = 1f - amount * 0.35f;
                r = (int)(grey + (r - grey) * sat); g = (int)(grey + (g - grey) * sat); b = (int)(grey + (b - grey) * sat);
                r += (int)((255 - r) * amount * 0.45f); g += (int)((255 - g) * amount * 0.45f); b += (int)((255 - b) * amount * 0.45f);
                p[i] = Rgb.Clamp(r); p[i + 1] = Rgb.Clamp(g); p[i + 2] = Rgb.Clamp(b);
            }
        }

        /// <summary>
        /// Mặt nạ radar: trắng đục bên trong hình, trong suốt bên ngoài (cạnh mềm 1.5 điểm ảnh).
        /// shape: "rounded" (chữ nhật bo góc, radius = tỉ lệ cạnh ngắn) hoặc "circle".
        /// Ghi cả RGB = alpha để đúng dù game đọc kênh màu hay kênh alpha.
        /// </summary>
        public static Image32 Mask(int w, int h, string shape, float radius) => Mask(w, h, shape, radius, 0, 0, w, h);

        /// <summary>
        /// Mặt nạ cỡ w x h, hình chỉ nằm trong vùng (rx, ry, rw, rh), ngoài vùng là đen / trong suốt.
        /// Dùng khi mặt nạ gốc chỉ có hình radar ở một góc của texture (radarmasksm 512x256).
        /// </summary>
        public static Image32 Mask(int w, int h, string shape, float radius, int rx, int ry, int rw, int rh)
        {
            var img = new Image32(w, h);
            bool circle = string.Equals(shape, "circle", StringComparison.OrdinalIgnoreCase);
            float rad = circle ? Math.Min(rw, rh) / 2f : Math.Max(0f, Math.Min(0.5f, radius)) * Math.Min(rw, rh);
            float cx = rx + rw / 2f, cy = ry + rh / 2f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f, d;
                    if (circle) d = (float)Math.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy)) - rad;
                    else
                    {
                        // khoảng cách có dấu tới chữ nhật bo góc
                        float qx = Math.Abs(px - cx) - (rw / 2f - rad), qy = Math.Abs(py - cy) - (rh / 2f - rad);
                        float ox = Math.Max(qx, 0f), oy = Math.Max(qy, 0f);
                        d = (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0f) - rad;
                    }
                    float a = 0.5f - d / 1.5f;
                    byte v = Rgb.Clamp((int)(Math.Max(0f, Math.Min(1f, a)) * 255f));
                    int o = (y * w + x) * 4;
                    img.Rgba[o] = img.Rgba[o + 1] = img.Rgba[o + 2] = v;
                    img.Rgba[o + 3] = v;
                }
            img.Mips = Dds.MaxMips(w, h);
            return img;
        }

        /// <summary>
        /// Khung bao vùng trắng của mặt nạ gốc (độ phủ = min(sáng nhất RGB, alpha) &gt;= 128).
        /// Trả về false nếu không có điểm trắng nào.
        /// </summary>
        public static bool WhiteBounds(Image32 img, out int x, out int y, out int w, out int h)
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            byte[] p = img.Rgba;
            for (int yy = 0; yy < img.Height; yy++)
                for (int xx = 0; xx < img.Width; xx++)
                {
                    int o = (yy * img.Width + xx) * 4;
                    int v = Math.Min(Math.Max(p[o], Math.Max(p[o + 1], p[o + 2])), p[o + 3]);
                    if (v < 128) continue;
                    if (xx < x0) x0 = xx; if (xx > x1) x1 = xx;
                    if (yy < y0) y0 = yy; if (yy > y1) y1 = yy;
                }
            if (x1 < 0) { x = y = w = h = 0; return false; }
            x = x0; y = y0; w = x1 - x0 + 1; h = y1 - y0 + 1;
            return true;
        }

        /// <summary>Đổi cỡ ảnh: thu nhỏ = trung bình vùng (có trọng số alpha), phóng to = nội suy song tuyến.</summary>
        public static Image32 Resize(Image32 src, int w, int h)
        {
            var dst = new Image32(w, h);
            float sx = src.Width / (float)w, sy = src.Height / (float)h;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int o = (y * w + x) * 4;
                    if (sx > 1f || sy > 1f)
                    {
                        int x0 = (int)(x * sx), x1 = Math.Max(x0 + 1, Math.Min(src.Width, (int)Math.Ceiling((x + 1) * sx)));
                        int y0 = (int)(y * sy), y1 = Math.Max(y0 + 1, Math.Min(src.Height, (int)Math.Ceiling((y + 1) * sy)));
                        long r = 0, g = 0, b = 0, a = 0; int n = 0;
                        for (int yy = y0; yy < y1; yy++)
                            for (int xx = x0; xx < x1; xx++)
                            {
                                int k = (yy * src.Width + xx) * 4, al = src.Rgba[k + 3];
                                r += src.Rgba[k] * al; g += src.Rgba[k + 1] * al; b += src.Rgba[k + 2] * al; a += al; n++;
                            }
                        if (a > 0) { dst.Rgba[o] = (byte)(r / a); dst.Rgba[o + 1] = (byte)(g / a); dst.Rgba[o + 2] = (byte)(b / a); }
                        dst.Rgba[o + 3] = (byte)(a / n);
                    }
                    else
                    {
                        float fx = Math.Max(0f, (x + 0.5f) * sx - 0.5f), fy = Math.Max(0f, (y + 0.5f) * sy - 0.5f);
                        int ix = Math.Min(src.Width - 1, (int)fx), iy = Math.Min(src.Height - 1, (int)fy);
                        int jx = Math.Min(src.Width - 1, ix + 1), jy = Math.Min(src.Height - 1, iy + 1);
                        float tx = fx - ix, ty = fy - iy;
                        for (int c = 0; c < 4; c++)
                        {
                            float v = (src.Rgba[(iy * src.Width + ix) * 4 + c] * (1 - tx) + src.Rgba[(iy * src.Width + jx) * 4 + c] * tx) * (1 - ty)
                                    + (src.Rgba[(jy * src.Width + ix) * 4 + c] * (1 - tx) + src.Rgba[(jy * src.Width + jx) * 4 + c] * tx) * ty;
                            dst.Rgba[o + c] = (byte)(v + 0.5f);
                        }
                    }
                }
            return dst;
        }

        /// <summary>Phân bố độ sáng (16 khoảng) - dùng để chọn ngưỡng LandMax / BuildingMax.</summary>
        public static int[] LumaHistogram(Image32 img, int buckets)
        {
            var h = new int[buckets];
            byte[] p = img.Rgba;
            for (int i = 0; i < p.Length; i += 4)
            {
                if (p[i + 3] < 16) continue;
                int k = (int)(Palette.Luma(p[i], p[i + 1], p[i + 2]) * buckets);
                h[Math.Min(buckets - 1, k)]++;
            }
            return h;
        }
    }
}
