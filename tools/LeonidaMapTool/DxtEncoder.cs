using System;

namespace LeonidaMapTool
{
    /// <summary>
    /// Nén DXT1 (BC1) / DXT5 (BC3) theo khối 4x4 (code thuần - có test).
    /// Màu: lấy hai đầu mút theo trục chính (PCA) của 16 điểm ảnh, lượng tử 5:6:5, chọn chỉ số gần nhất.
    /// DXT1 có điểm trong suốt (alpha &lt; 128) thì dùng chế độ 3 màu + trong suốt.
    /// </summary>
    internal static class DxtEncoder
    {
        public static byte[] Encode(Image32 img, bool dxt5)
        {
            int bw = Math.Max(1, (img.Width + 3) / 4), bh = Math.Max(1, (img.Height + 3) / 4);
            int bytes = dxt5 ? 16 : 8;
            var output = new byte[bw * bh * bytes];
            var block = new byte[64];
            int o = 0;
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    for (int i = 0; i < 16; i++)
                    {
                        int x = Math.Min(img.Width - 1, bx * 4 + (i & 3)), y = Math.Min(img.Height - 1, by * 4 + (i >> 2));
                        Buffer.BlockCopy(img.Rgba, (y * img.Width + x) * 4, block, i * 4, 4);
                    }
                    if (dxt5) { EncodeAlpha(block, output, o); o += 8; }
                    EncodeColor(block, output, o, !dxt5);
                    o += 8;
                }
            return output;
        }

        private static void EncodeAlpha(byte[] px, byte[] dst, int o)
        {
            int lo = 255, hi = 0;
            for (int i = 0; i < 16; i++) { int a = px[i * 4 + 3]; if (a < lo) lo = a; if (a > hi) hi = a; }
            dst[o] = (byte)hi; dst[o + 1] = (byte)lo;
            ulong bits = 0;
            if (hi > lo)
            {
                // chế độ 8 mức: 0 = hi, 1 = lo, 2..7 nội suy từ hi về lo
                for (int i = 0; i < 16; i++)
                {
                    int a = px[i * 4 + 3];
                    int t = (int)Math.Round((hi - a) * 7.0 / (hi - lo)); // 0..7 theo khoảng cách từ hi
                    int idx = t == 0 ? 0 : t == 7 ? 1 : t + 1;
                    bits |= (ulong)idx << (3 * i);
                }
            }
            for (int k = 0; k < 6; k++) dst[o + 2 + k] = (byte)(bits >> (8 * k));
        }

        private static void EncodeColor(byte[] px, byte[] dst, int o, bool allowTransparent)
        {
            bool transparent = false;
            if (allowTransparent) for (int i = 0; i < 16; i++) if (px[i * 4 + 3] < 128) { transparent = true; break; }

            // trung bình + hiệp phương sai của các điểm dùng màu (bỏ điểm trong suốt ở DXT1)
            float mr = 0, mg = 0, mb = 0; int n = 0;
            for (int i = 0; i < 16; i++)
            {
                if (transparent && px[i * 4 + 3] < 128) continue;
                mr += px[i * 4]; mg += px[i * 4 + 1]; mb += px[i * 4 + 2]; n++;
            }
            if (n == 0) { dst[o] = 0; dst[o + 1] = 0; dst[o + 2] = 0; dst[o + 3] = 0; for (int k = 4; k < 8; k++) dst[o + k] = 0xFF; return; }
            mr /= n; mg /= n; mb /= n;
            float crr = 0, cgg = 0, cbb = 0, crg = 0, crb = 0, cgb = 0;
            for (int i = 0; i < 16; i++)
            {
                if (transparent && px[i * 4 + 3] < 128) continue;
                float r = px[i * 4] - mr, g = px[i * 4 + 1] - mg, b = px[i * 4 + 2] - mb;
                crr += r * r; cgg += g * g; cbb += b * b; crg += r * g; crb += r * b; cgb += g * b;
            }
            float vr = 1f, vg = 1f, vb = 1f;
            for (int it = 0; it < 6; it++)
            {
                float nr = crr * vr + crg * vg + crb * vb, ng = crg * vr + cgg * vg + cgb * vb, nb = crb * vr + cgb * vg + cbb * vb;
                float len = Math.Max(Math.Abs(nr), Math.Max(Math.Abs(ng), Math.Abs(nb)));
                if (len < 1e-6f) break;
                vr = nr / len; vg = ng / len; vb = nb / len;
            }
            float tmin = float.MaxValue, tmax = float.MinValue; int imin = 0, imax = 0;
            for (int i = 0; i < 16; i++)
            {
                if (transparent && px[i * 4 + 3] < 128) continue;
                float t = (px[i * 4] - mr) * vr + (px[i * 4 + 1] - mg) * vg + (px[i * 4 + 2] - mb) * vb;
                if (t < tmin) { tmin = t; imin = i; }
                if (t > tmax) { tmax = t; imax = i; }
            }
            int c0 = To565(px[imax * 4], px[imax * 4 + 1], px[imax * 4 + 2]);
            int c1 = To565(px[imin * 4], px[imin * 4 + 1], px[imin * 4 + 2]);
            // DXT1: c0 > c1 = 4 màu đặc; c0 <= c1 = 3 màu + trong suốt
            if (transparent ? c0 > c1 : c0 < c1) { int t = c0; c0 = c1; c1 = t; }

            var pal = new int[12];
            Expand(c0, pal, 0); Expand(c1, pal, 3);
            int count;
            if (transparent)
            {
                for (int k = 0; k < 3; k++) pal[6 + k] = (pal[k] + pal[3 + k]) / 2;
                count = 3;
            }
            else if (c0 == c1) count = 1;
            else
            {
                for (int k = 0; k < 3; k++) { pal[6 + k] = (2 * pal[k] + pal[3 + k]) / 3; pal[9 + k] = (pal[k] + 2 * pal[3 + k]) / 3; }
                count = 4;
            }

            uint idx = 0;
            for (int i = 0; i < 16; i++)
            {
                int best = 0;
                if (transparent && px[i * 4 + 3] < 128) best = 3;
                else
                {
                    int bestD = int.MaxValue;
                    for (int c = 0; c < count; c++)
                    {
                        int dr = px[i * 4] - pal[c * 3], dg = px[i * 4 + 1] - pal[c * 3 + 1], db = px[i * 4 + 2] - pal[c * 3 + 2];
                        int d = dr * dr + dg * dg + db * db;
                        if (d < bestD) { bestD = d; best = c; }
                    }
                }
                idx |= (uint)best << (2 * i);
            }
            dst[o] = (byte)c0; dst[o + 1] = (byte)(c0 >> 8);
            dst[o + 2] = (byte)c1; dst[o + 3] = (byte)(c1 >> 8);
            dst[o + 4] = (byte)idx; dst[o + 5] = (byte)(idx >> 8); dst[o + 6] = (byte)(idx >> 16); dst[o + 7] = (byte)(idx >> 24);
        }

        private static int To565(int r, int g, int b) =>
            ((r * 31 + 127) / 255 << 11) | ((g * 63 + 127) / 255 << 5) | ((b * 31 + 127) / 255);

        private static void Expand(int c, int[] pal, int o)
        {
            int r = (c >> 11) & 31, g = (c >> 5) & 63, b = c & 31;
            pal[o] = (r << 3) | (r >> 2); pal[o + 1] = (g << 2) | (g >> 4); pal[o + 2] = (b << 3) | (b >> 2);
        }
    }
}
