using System;
using System.IO;

namespace LeonidaMapTool
{
    /// <summary>Ảnh RGBA 8 bit / kênh, lưu theo hàng (code thuần - có test).</summary>
    internal sealed class Image32
    {
        public readonly int Width, Height;
        public readonly byte[] Rgba; // R, G, B, A
        public int Mips = 1;        // số mip của file gốc (giữ nguyên khi ghi lại)
        public DdsFormat Format = DdsFormat.Rgba; // định dạng của file gốc (ghi lại cùng định dạng)

        public Image32(int w, int h) { Width = w; Height = h; Rgba = new byte[w * h * 4]; }
    }

    /// <summary>Định dạng ghi DDS. Game cần texture cùng định dạng nén như bản gốc (nhập bản không nén lớn gấp 4-8 lần có thể làm hỏng file .rpf).</summary>
    internal enum DdsFormat { Rgba, Dxt1, Dxt5 }

    /// <summary>
    /// Đọc / ghi DDS. Đọc: DXT1 (BC1), DXT3 (BC2), DXT5 (BC3), không nén 32/24/8 bit (theo mặt nạ màu), cả dạng DX10.
    /// Ghi: DXT1 / DXT5 (nén, giống bản gốc) hoặc A8R8G8B8, kèm chuỗi mip. Chỉ đọc mip lớn nhất.
    /// </summary>
    internal static class Dds
    {
        private const uint Magic = 0x20534444; // "DDS "
        private const uint FourDXT1 = 0x31545844, FourDXT3 = 0x33545844, FourDXT5 = 0x35545844, FourDX10 = 0x30315844;

        public static Image32 Load(string path)
        {
            using (var fs = File.OpenRead(path)) return Read(fs);
        }

        public static Image32 Read(Stream s)
        {
            var r = new BinaryReader(s);
            if (r.ReadUInt32() != Magic) throw new InvalidDataException("Khong phai file DDS");
            r.ReadUInt32(); // size 124
            r.ReadUInt32(); // flags
            int height = r.ReadInt32(), width = r.ReadInt32();
            r.ReadUInt32(); r.ReadUInt32(); // pitch, depth
            int mips = Math.Max(1, r.ReadInt32());
            for (int i = 0; i < 11; i++) r.ReadUInt32();
            r.ReadUInt32(); // pf size
            uint pfFlags = r.ReadUInt32(), four = r.ReadUInt32(), bits = r.ReadUInt32();
            uint rm = r.ReadUInt32(), gm = r.ReadUInt32(), bm = r.ReadUInt32(), am = r.ReadUInt32();
            for (int i = 0; i < 5; i++) r.ReadUInt32(); // caps + reserved
            if (width <= 0 || height <= 0 || width > 16384 || height > 16384) throw new InvalidDataException("Kich thuoc DDS khong hop le");

            if ((pfFlags & 0x4) != 0 && four == FourDX10)
            {
                uint dxgi = r.ReadUInt32();
                r.ReadUInt32(); r.ReadUInt32(); r.ReadUInt32(); r.ReadUInt32();
                switch (dxgi)
                {
                    case 70: case 71: case 72: four = FourDXT1; break;
                    case 73: case 74: case 75: four = FourDXT3; break;
                    case 76: case 77: case 78: four = FourDXT5; break;
                    case 28: case 29: pfFlags = 0x41; bits = 32; rm = 0xFF; gm = 0xFF00; bm = 0xFF0000; am = 0xFF000000; break;
                    case 87: case 91: pfFlags = 0x41; bits = 32; rm = 0xFF0000; gm = 0xFF00; bm = 0xFF; am = 0xFF000000; break;
                    default: throw new NotSupportedException("Dinh dang DXGI " + dxgi + " chua ho tro (vd. BC7). Xuat lai sang DXT5 hoac A8R8G8B8.");
                }
            }

            var img = new Image32(width, height) { Mips = mips };
            if ((pfFlags & 0x4) != 0)
            {
                if (four == FourDXT1) { DecodeBlocks(r, img, 8, 1); img.Format = DdsFormat.Dxt1; }
                else if (four == FourDXT3) { DecodeBlocks(r, img, 16, 3); img.Format = DdsFormat.Dxt5; }
                else if (four == FourDXT5) { DecodeBlocks(r, img, 16, 5); img.Format = DdsFormat.Dxt5; }
                else throw new NotSupportedException("Dinh dang nen chua ho tro: " + FourCC(four));
            }
            else DecodeMasks(r, img, (int)bits, rm, gm, bm, am, pfFlags);
            return img;
        }

        private static string FourCC(uint f) =>
            new string(new[] { (char)(f & 0xFF), (char)((f >> 8) & 0xFF), (char)((f >> 16) & 0xFF), (char)(f >> 24) });

        // ------------------------------------------------------------------ không nén

        private static void DecodeMasks(BinaryReader r, Image32 img, int bits, uint rm, uint gm, uint bm, uint am, uint pfFlags)
        {
            int bpp = bits / 8;
            if (bpp < 1 || bpp > 4) throw new NotSupportedException("So bit / diem anh khong ho tro: " + bits);
            bool alphaOnly = (pfFlags & 0x2) != 0 && (pfFlags & 0x40) == 0 && (pfFlags & 0x20000) == 0; // A8
            bool luminance = (pfFlags & 0x20000) != 0 || (!alphaOnly && gm == 0 && bm == 0);           // L8 / A8L8
            bool hasAlpha = (pfFlags & 0x1) != 0 && am != 0;
            if (alphaOnly && am == 0) am = 0xFF;
            if (luminance && rm == 0) rm = 0xFF;
            int n = img.Width * img.Height;
            byte[] px = r.ReadBytes(n * bpp);
            if (px.Length < n * bpp) throw new EndOfStreamException("File DDS bi cat ngang");
            for (int i = 0, o = 0; i < n; i++, o += bpp)
            {
                uint v = 0;
                for (int b = 0; b < bpp; b++) v |= (uint)px[o + b] << (8 * b);
                int k = i * 4;
                if (alphaOnly)
                {
                    img.Rgba[k] = img.Rgba[k + 1] = img.Rgba[k + 2] = 255;
                    img.Rgba[k + 3] = Extract(v, am);
                }
                else if (luminance)
                {
                    img.Rgba[k] = img.Rgba[k + 1] = img.Rgba[k + 2] = Extract(v, rm);
                    img.Rgba[k + 3] = hasAlpha ? Extract(v, am) : (byte)255;
                }
                else
                {
                    img.Rgba[k] = Extract(v, rm);
                    img.Rgba[k + 1] = Extract(v, gm);
                    img.Rgba[k + 2] = Extract(v, bm);
                    img.Rgba[k + 3] = hasAlpha ? Extract(v, am) : (byte)255;
                }
            }
        }

        /// <summary>Lấy kênh theo mặt nạ bit rồi kéo về 0..255.</summary>
        public static byte Extract(uint v, uint mask)
        {
            if (mask == 0) return 0;
            int shift = 0;
            while (((mask >> shift) & 1) == 0) shift++;
            uint m = mask >> shift, x = (v & mask) >> shift;
            return (byte)(x * 255 / m);
        }

        // ------------------------------------------------------------------ DXT

        private static void DecodeBlocks(BinaryReader r, Image32 img, int blockBytes, int kind)
        {
            int bw = (img.Width + 3) / 4, bh = (img.Height + 3) / 4;
            byte[] data = r.ReadBytes(bw * bh * blockBytes);
            if (data.Length < bw * bh * blockBytes) throw new EndOfStreamException("File DDS bi cat ngang");
            var block = new byte[64];
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    int o = (by * bw + bx) * blockBytes;
                    DecodeBlock(data, o, kind, block);
                    for (int py = 0; py < 4; py++)
                        for (int pxl = 0; pxl < 4; pxl++)
                        {
                            int x = bx * 4 + pxl, y = by * 4 + py;
                            if (x >= img.Width || y >= img.Height) continue;
                            Buffer.BlockCopy(block, (py * 4 + pxl) * 4, img.Rgba, (y * img.Width + x) * 4, 4);
                        }
                }
        }

        /// <summary>Giải một khối 4x4 ra 16 điểm RGBA (kind 1 = DXT1, 3 = DXT3, 5 = DXT5).</summary>
        public static void DecodeBlock(byte[] d, int o, int kind, byte[] outRgba)
        {
            int colorOff = kind == 1 ? o : o + 8;
            ushort c0 = (ushort)(d[colorOff] | d[colorOff + 1] << 8), c1 = (ushort)(d[colorOff + 2] | d[colorOff + 3] << 8);
            var pal = new byte[16];
            Rgb565(c0, pal, 0); Rgb565(c1, pal, 4);
            bool four = kind != 1 || c0 > c1;
            for (int ch = 0; ch < 3; ch++)
            {
                if (four)
                {
                    pal[8 + ch] = (byte)((2 * pal[ch] + pal[4 + ch] + 1) / 3);
                    pal[12 + ch] = (byte)((pal[ch] + 2 * pal[4 + ch] + 1) / 3);
                }
                else
                {
                    pal[8 + ch] = (byte)((pal[ch] + pal[4 + ch]) / 2);
                    pal[12 + ch] = 0;
                }
            }
            pal[3] = pal[7] = pal[11] = 255;
            pal[15] = (byte)(four ? 255 : 0);
            uint idx = (uint)(d[colorOff + 4] | d[colorOff + 5] << 8 | d[colorOff + 6] << 16 | d[colorOff + 7] << 24);
            for (int i = 0; i < 16; i++)
            {
                int p = (int)((idx >> (2 * i)) & 3);
                Buffer.BlockCopy(pal, p * 4, outRgba, i * 4, 4);
            }
            if (kind == 3)
            {
                for (int i = 0; i < 16; i++)
                {
                    int nib = (d[o + i / 2] >> (4 * (i & 1))) & 0xF;
                    outRgba[i * 4 + 3] = (byte)(nib * 17);
                }
            }
            else if (kind == 5)
            {
                byte a0 = d[o], a1 = d[o + 1];
                var ap = new byte[8];
                ap[0] = a0; ap[1] = a1;
                if (a0 > a1) for (int i = 1; i < 7; i++) ap[i + 1] = (byte)(((7 - i) * a0 + i * a1 + 3) / 7);
                else { for (int i = 1; i < 5; i++) ap[i + 1] = (byte)(((5 - i) * a0 + i * a1 + 2) / 5); ap[6] = 0; ap[7] = 255; }
                ulong bitsA = 0;
                for (int i = 0; i < 6; i++) bitsA |= (ulong)d[o + 2 + i] << (8 * i);
                for (int i = 0; i < 16; i++) outRgba[i * 4 + 3] = ap[(int)((bitsA >> (3 * i)) & 7)];
            }
        }

        private static void Rgb565(ushort c, byte[] p, int o)
        {
            int r = (c >> 11) & 31, g = (c >> 5) & 63, b = c & 31;
            p[o] = (byte)((r << 3) | (r >> 2));
            p[o + 1] = (byte)((g << 2) | (g >> 4));
            p[o + 2] = (byte)((b << 3) | (b >> 2));
            p[o + 3] = 255;
        }

        // ------------------------------------------------------------------ ghi

        public static void Save(Image32 img, string path)
        {
            using (var fs = File.Create(path)) Write(img, fs);
        }

        /// <summary>Ghi theo img.Format: DXT1 / DXT5 (nén khối 4x4) hoặc A8R8G8B8 (byte B, G, R, A), kèm chuỗi mip thu nhỏ 2x2.</summary>
        public static void Write(Image32 img, Stream s) => Write(img, s, img.Format);

        public static void Write(Image32 img, Stream s, DdsFormat format)
        {
            int mips = Math.Max(1, Math.Min(img.Mips, MaxMips(img.Width, img.Height)));
            bool packed = format != DdsFormat.Rgba;
            int blockBytes = format == DdsFormat.Dxt1 ? 8 : 16;
            var w = new BinaryWriter(s);
            w.Write(Magic);
            w.Write(124u);
            // caps, height, width, pixelformat (+ pitch hoặc linearsize) (+ mipcount)
            uint flags = 0x1 | 0x2 | 0x4 | 0x1000 | (packed ? 0x80000u : 0x8u) | (mips > 1 ? 0x20000u : 0u);
            w.Write(flags);
            w.Write(img.Height); w.Write(img.Width);
            w.Write(packed ? Math.Max(1, (img.Width + 3) / 4) * Math.Max(1, (img.Height + 3) / 4) * blockBytes : img.Width * 4);
            w.Write(0); // depth
            w.Write(mips);
            for (int i = 0; i < 11; i++) w.Write(0);
            if (packed)
            {
                w.Write(32u); w.Write(0x4u); w.Write(format == DdsFormat.Dxt1 ? FourDXT1 : FourDXT5);
                w.Write(0u); w.Write(0u); w.Write(0u); w.Write(0u); w.Write(0u);
            }
            else
            {
                w.Write(32u); w.Write(0x41u); w.Write(0u); w.Write(32u); // pf: size, RGB|ALPHAPIXELS, fourcc, bits
                w.Write(0x00FF0000u); w.Write(0x0000FF00u); w.Write(0x000000FFu); w.Write(0xFF000000u);
            }
            w.Write(0x1000u | (mips > 1 ? 0x400008u : 0u)); // caps: TEXTURE (+ MIPMAP | COMPLEX)
            w.Write(0); w.Write(0); w.Write(0); w.Write(0);

            Image32 level = img;
            for (int m = 0; m < mips; m++)
            {
                if (packed) w.Write(DxtEncoder.Encode(level, format == DdsFormat.Dxt5));
                else
                {
                    var row = new byte[level.Width * level.Height * 4];
                    for (int i = 0; i < level.Width * level.Height; i++)
                    {
                        row[i * 4] = level.Rgba[i * 4 + 2];
                        row[i * 4 + 1] = level.Rgba[i * 4 + 1];
                        row[i * 4 + 2] = level.Rgba[i * 4];
                        row[i * 4 + 3] = level.Rgba[i * 4 + 3];
                    }
                    w.Write(row);
                }
                if (m + 1 < mips) level = Half(level);
            }
            w.Flush();
        }

        public static int MaxMips(int w, int h)
        {
            int n = 1;
            while (w > 1 || h > 1) { w = Math.Max(1, w / 2); h = Math.Max(1, h / 2); n++; }
            return n;
        }

        /// <summary>Thu nhỏ một nửa (trung bình 2x2, có trọng số alpha để viền không bị đen).</summary>
        public static Image32 Half(Image32 src)
        {
            int w = Math.Max(1, src.Width / 2), h = Math.Max(1, src.Height / 2);
            var dst = new Image32(w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int sr = 0, sg = 0, sb = 0, sa = 0, n = 0;
                    for (int dy = 0; dy < 2; dy++)
                        for (int dx = 0; dx < 2; dx++)
                        {
                            int sx = Math.Min(src.Width - 1, x * 2 + dx), sy = Math.Min(src.Height - 1, y * 2 + dy);
                            int k = (sy * src.Width + sx) * 4, a = src.Rgba[k + 3];
                            sr += src.Rgba[k] * a; sg += src.Rgba[k + 1] * a; sb += src.Rgba[k + 2] * a; sa += a; n++;
                        }
                    int o = (y * w + x) * 4;
                    if (sa > 0) { dst.Rgba[o] = (byte)(sr / sa); dst.Rgba[o + 1] = (byte)(sg / sa); dst.Rgba[o + 2] = (byte)(sb / sa); }
                    dst.Rgba[o + 3] = (byte)(sa / n);
                }
            return dst;
        }
    }
}
