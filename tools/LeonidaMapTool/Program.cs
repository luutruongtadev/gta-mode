using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace LeonidaMapTool
{
    /// <summary>
    /// Công cụ texture cho LeonidaHud (chạy trên PC, không phải mod trong game):
    ///   analyze  - xem phân bố độ sáng của texture bản đồ để chọn ngưỡng
    ///   recolor  - đổi màu nhà / đường / đất / nước theo LeonidaMap.ini
    ///   pastel   - làm icon bản đồ (blip) nhạt kiểu pastel
    ///   mask     - tạo mặt nạ radar bo góc / tròn
    /// Đầu vào là file .dds xuất từ OpenIV. Đầu ra ghi vào thư mục khác (không bao giờ ghi đè file đầu vào).
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            try
            {
                if (args.Length == 0) return Help();
                _forceRgba = Has(args, "--rgba");
                switch (args[0].ToLowerInvariant())
                {
                    case "analyze": return Analyze(Arg(args, 1));
                    case "recolor": return RecolorCmd(Arg(args, 1), Arg(args, 2), Opt(args, "--ini", DefaultIni()), Has(args, "--preview"));
                    case "pastel": return PastelCmd(Arg(args, 1), Arg(args, 2), float.Parse(Opt(args, "--amount", "0.5"), CultureInfo.InvariantCulture), Has(args, "--preview"));
                    case "mask": return MaskCmd(Arg(args, 1), args);
                    case "topng": return ToPngCmd(Arg(args, 1), Arg(args, 2));
                    case "image": return ImageCmd(Arg(args, 1), Arg(args, 2), Opt(args, "--like", null));
                    default: return Help();
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("LOI: " + ex.Message);
                return 1;
            }
        }

        private static int Help()
        {
            Console.WriteLine("LeonidaMapTool - cong cu texture ban do cho LeonidaHud (xem docs/LEONIDA_TEXTURES.md)");
            Console.WriteLine("  LeonidaMapTool analyze <file.dds | thu_muc>");
            Console.WriteLine("  LeonidaMapTool recolor <vao.dds | thu_muc_vao> <thu_muc_ra> [--ini LeonidaMap.ini] [--preview]");
            Console.WriteLine("  LeonidaMapTool pastel  <vao.dds | thu_muc_vao> <thu_muc_ra> [--amount 0.5] [--preview]");
            Console.WriteLine("  LeonidaMapTool mask    <ra.dds> [--like goc.dds | --size 256x256] [--shape rounded|circle] [--radius 0.12] [--preview]");
            Console.WriteLine("  LeonidaMapTool topng   <vao.dds | thu_muc_vao> <thu_muc_ra>          (xem texture goc duoi dang .png)");
            Console.WriteLine("  LeonidaMapTool image   <anh.png|.jpg> <ra.dds> --like goc.dds         (anh cua ban -> DDS cung co, dinh dang, mip voi goc)");
            Console.WriteLine("--preview: ghi them file .png de xem truoc.");
            Console.WriteLine("File ra cung dinh dang nen voi file goc (DXT1 / DXT5). --rgba: ghi khong nen (lon hon 4-8 lan, khong nen dung).");
            return 2;
        }

        private static string Arg(string[] a, int i)
        {
            if (i >= a.Length || a[i].StartsWith("--")) throw new ArgumentException("Thieu tham so (chay khong tham so de xem huong dan)");
            return a[i];
        }

        private static string Opt(string[] a, string name, string def)
        {
            for (int i = 0; i < a.Length - 1; i++) if (string.Equals(a[i], name, StringComparison.OrdinalIgnoreCase)) return a[i + 1];
            return def;
        }

        private static bool Has(string[] a, string name)
        {
            foreach (string s in a) if (string.Equals(s, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string DefaultIni() => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LeonidaMap.ini");

        private static List<string> Inputs(string input)
        {
            var list = new List<string>();
            if (Directory.Exists(input)) list.AddRange(Directory.GetFiles(input, "*.dds"));
            else if (File.Exists(input)) list.Add(input);
            else throw new FileNotFoundException("Khong tim thay: " + input);
            if (list.Count == 0) throw new FileNotFoundException("Khong co file .dds trong " + input);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        /// <summary>Thư mục ra phải khác thư mục chứa file vào (không ghi đè bản gốc).</summary>
        private static string OutputDir(string output, List<string> inputs)
        {
            string full = Path.GetFullPath(output).TrimEnd('\\', '/');
            foreach (string f in inputs)
                if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(f)).TrimEnd('\\', '/'), full, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Thu muc ra phai khac thu muc chua file goc (de khong ghi de ban goc)");
            Directory.CreateDirectory(full);
            return full;
        }

        private static int Analyze(string input)
        {
            foreach (string f in Inputs(input))
            {
                Image32 img = Dds.Load(f);
                int[] h = Recolor.LumaHistogram(img, 20);
                long total = 0; foreach (int v in h) total += v;
                Console.WriteLine(Path.GetFileName(f) + "  " + img.Width + "x" + img.Height + "  mip " + img.Mips);
                for (int i = 0; i < h.Length; i++)
                {
                    double pct = total == 0 ? 0 : 100.0 * h[i] / total;
                    if (pct < 0.2) continue;
                    Console.WriteLine("  do sang " + (i / 20.0).ToString("0.00") + "-" + ((i + 1) / 20.0).ToString("0.00") + "  " + new string('#', (int)Math.Ceiling(pct / 2)) + " " + pct.ToString("0.0") + "%");
                }
            }
            Console.WriteLine("Goi y: dinh lon nhat (toi) thuong la dat/nen, dinh vua la nha, phan sang la duong. Dat LandMax / BuildingMax nam giua cac dinh.");
            return 0;
        }

        private static int RecolorCmd(string input, string output, string iniPath, bool preview)
        {
            if (!File.Exists(iniPath)) throw new FileNotFoundException("Khong tim thay file cau hinh " + iniPath);
            Palette pal = Palette.FromIni(ReadIni(iniPath, "Map"));
            List<string> files = Inputs(input);
            string dir = OutputDir(output, files);
            foreach (string f in files)
            {
                // mặt nạ radar không phải ảnh bản đồ -> bỏ qua (tạo bằng lệnh "mask")
                if (Path.GetFileName(f).StartsWith("radarmask", StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("  bo qua " + Path.GetFileName(f) + " (mat na radar)"); continue; }
                Image32 img = Dds.Load(f);
                pal.Apply(img);
                Write(img, Path.Combine(dir, Path.GetFileName(f)), preview);
            }
            Console.WriteLine("Xong " + files.Count + " file -> " + dir);
            return 0;
        }

        private static int PastelCmd(string input, string output, float amount, bool preview)
        {
            List<string> files = Inputs(input);
            string dir = OutputDir(output, files);
            foreach (string f in files)
            {
                Image32 img = Dds.Load(f);
                Recolor.Pastel(img, amount);
                Write(img, Path.Combine(dir, Path.GetFileName(f)), preview);
            }
            Console.WriteLine("Xong " + files.Count + " file -> " + dir);
            return 0;
        }

        private static int MaskCmd(string output, string[] args)
        {
            int w = 256, h = 256, rx = 0, ry = 0, rw = 0, rh = 0, mips = 0;
            DdsFormat format = DdsFormat.Dxt5;
            bool opaque = false;
            string like = Opt(args, "--like", null);
            if (like != null)
            {
                if (string.Equals(Path.GetFullPath(like), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("File ra phai khac file goc");
                Image32 orig = Dds.Load(like);
                w = orig.Width; h = orig.Height; mips = orig.Mips; format = orig.Format;
                opaque = true;
                for (int i = 3; i < orig.Rgba.Length && opaque; i += 4) opaque = orig.Rgba[i] == 255;
                // Giữ đúng vị trí / kích thước vùng radar của mặt nạ gốc, chỉ đổi hình dạng.
                if (Recolor.WhiteBounds(orig, out rx, out ry, out rw, out rh))
                    Console.WriteLine("Vung radar trong mat na goc: x=" + rx + " y=" + ry + " rong=" + rw + " cao=" + rh);
                else Console.WriteLine("Mat na goc khong co vung trang, dung ca texture");
            }
            else
            {
                string[] size = Opt(args, "--size", "256x256").ToLowerInvariant().Split('x');
                w = int.Parse(size[0]); h = size.Length > 1 ? int.Parse(size[1]) : w;
            }
            float radius = float.Parse(Opt(args, "--radius", "0.12"), CultureInfo.InvariantCulture);
            if (rw <= 0 || rh <= 0) { rx = 0; ry = 0; rw = w; rh = h; }
            Image32 m = Recolor.Mask(w, h, Opt(args, "--shape", "rounded"), radius, rx, ry, rw, rh);
            if (mips > 0) m.Mips = mips; // cùng số mip với file gốc
            m.Format = format;           // cùng định dạng nén với file gốc
            // Mặt nạ gốc đặc (alpha 255, chỉ đen / trắng) thì giữ đặc: game đọc kênh màu, không có điểm trong suốt.
            if (opaque) for (int i = 3; i < m.Rgba.Length; i += 4) m.Rgba[i] = 255;
            string dir = Path.GetDirectoryName(Path.GetFullPath(output));
            Directory.CreateDirectory(dir);
            Write(m, Path.GetFullPath(output), Has(args, "--preview"));
            Console.WriteLine("Da tao mat na " + w + "x" + h + " -> " + output);
            return 0;
        }

        /// <summary>--rgba: ghi không nén (A8R8G8B8). Mặc định ghi cùng định dạng nén với file gốc.</summary>
        private static bool _forceRgba;

        private static void Write(Image32 img, string path, bool preview)
        {
            if (_forceRgba) img.Format = DdsFormat.Rgba;
            Dds.Save(img, path);
            if (preview) SavePng(img, Path.ChangeExtension(path, ".png"));
            Console.WriteLine("  " + Path.GetFileName(path));
        }

        private static int ToPngCmd(string input, string output)
        {
            List<string> files = Inputs(input);
            string dir = OutputDir(output, files);
            foreach (string f in files)
            {
                Image32 img = Dds.Load(f);
                SavePng(img, Path.Combine(dir, Path.GetFileNameWithoutExtension(f) + ".png"));
                Console.WriteLine("  " + Path.GetFileName(f) + "  " + img.Width + "x" + img.Height + "  " + img.Format + "  mip " + img.Mips);
            }
            Console.WriteLine("Xong " + files.Count + " file -> " + dir);
            return 0;
        }

        /// <summary>Ảnh PNG / JPG của người dùng -> DDS cùng kích thước, định dạng nén và số mip với texture gốc.</summary>
        private static int ImageCmd(string input, string output, string like)
        {
            if (like == null) throw new ArgumentException("Can --like <texture_goc.dds> de biet kich thuoc va dinh dang");
            string outFull = Path.GetFullPath(output);
            if (string.Equals(outFull, Path.GetFullPath(like), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("File ra phai khac file goc");
            Image32 orig = Dds.Load(like);
            Image32 src = LoadImage(input);
            Image32 dst = Recolor.Resize(src, orig.Width, orig.Height);
            dst.Mips = orig.Mips; dst.Format = orig.Format;
            Directory.CreateDirectory(Path.GetDirectoryName(outFull));
            Write(dst, outFull, true);
            Console.WriteLine("Da tao " + orig.Width + "x" + orig.Height + " " + orig.Format + " mip " + orig.Mips + " -> " + output);
            return 0;
        }

        private static Image32 LoadImage(string path)
        {
            using (var bmp = new Bitmap(path))
            using (var b32 = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b32)) g.DrawImage(bmp, 0, 0, bmp.Width, bmp.Height);
                var img = new Image32(b32.Width, b32.Height);
                BitmapData d = b32.LockBits(new Rectangle(0, 0, b32.Width, b32.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var row = new byte[b32.Width * 4];
                for (int y = 0; y < b32.Height; y++)
                {
                    Marshal.Copy(d.Scan0 + y * d.Stride, row, 0, row.Length);
                    for (int x = 0; x < b32.Width; x++)
                    {
                        int o = (y * b32.Width + x) * 4;
                        img.Rgba[o] = row[x * 4 + 2]; img.Rgba[o + 1] = row[x * 4 + 1]; img.Rgba[o + 2] = row[x * 4]; img.Rgba[o + 3] = row[x * 4 + 3];
                    }
                }
                b32.UnlockBits(d);
                return img;
            }
        }

        private static void SavePng(Image32 img, string path)
        {
            using (var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb))
            {
                BitmapData d = bmp.LockBits(new Rectangle(0, 0, img.Width, img.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                var bgra = new byte[img.Width * img.Height * 4];
                for (int i = 0; i < img.Width * img.Height; i++)
                {
                    bgra[i * 4] = img.Rgba[i * 4 + 2]; bgra[i * 4 + 1] = img.Rgba[i * 4 + 1];
                    bgra[i * 4 + 2] = img.Rgba[i * 4]; bgra[i * 4 + 3] = img.Rgba[i * 4 + 3];
                }
                for (int y = 0; y < img.Height; y++) Marshal.Copy(bgra, y * img.Width * 4, d.Scan0 + y * d.Stride, img.Width * 4);
                bmp.UnlockBits(d);
                bmp.Save(path, ImageFormat.Png);
            }
        }

        /// <summary>Đọc một mục của file .ini đơn giản (key=value, ; là chú thích).</summary>
        private static Dictionary<string, string> ReadIni(string path, string section)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool inSec = false;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                if (line[0] == '[') { inSec = string.Equals(line.Trim('[', ']'), section, StringComparison.OrdinalIgnoreCase); continue; }
                int eq = line.IndexOf('=');
                if (!inSec || eq <= 0) continue;
                d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return d;
        }
    }
}
