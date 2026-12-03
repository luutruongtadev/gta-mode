using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BilingualText
{
    /// <summary>
    /// Công cụ phụ đề SONG NGỮ cho GTA V (chạy trên PC, không phải mod trong game):
    ///   merge  - ghép chữ tiếng Anh gốc với bản Việt hóa: mỗi câu thành "English" + xuống dòng + "Tieng Viet"
    ///   check  - xem một thư mục .gxt2: số file, số câu, có tiếng Việt không
    ///   dump   - xuất một file .gxt2 ra file chữ để đọc thử
    /// Đầu vào là các file .gxt2 xuất từ OpenIV. Đầu ra ghi vào thư mục khác (không bao giờ ghi đè file đầu vào).
    /// Không chứa chữ của Rockstar hay của nhóm dịch: chỉ xử lý file có sẵn trên máy người dùng.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            Console.OutputEncoding = Encoding.UTF8;
            try
            {
                if (args.Length == 0) return Help();
                switch (args[0].ToLowerInvariant())
                {
                    case "merge": return MergeCmd(Arg(args, 1), Arg(args, 2), Arg(args, 3), args);
                    case "check": return CheckCmd(Arg(args, 1));
                    case "dump": return DumpCmd(Arg(args, 1), Arg(args, 2));
                    default: return Help();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("LOI: " + ex.Message);
                return 1;
            }
        }

        private static int Help()
        {
            Console.WriteLine(@"BilingualText - phu de song ngu Anh / Viet cho GTA V

  BilingualText merge <thu muc EN> <thu muc VI> <thu muc ra> [tuy chon]
      Ghep chu tieng Anh goc (EN) voi ban Viet hoa (VI). Ket qua ghi vao <thu muc ra>,
      giu nguyen ten file va thu muc con cua EN.
      --min-words 3      chi ghep cau co it nhat 3 tu (bo ten, nhan menu ngan)
      --color c          mau dong tieng Viet: c xam, b xanh, y vang, g xanh la, none = khong doi mau
      --vi-first         tieng Viet o tren, tieng Anh o duoi
      --skip global.gxt2 bo qua cac file nay (cach nhau bang dau phay). Mac dinh: global.gxt2
      --all-files        khong bo qua file nao

  BilingualText check <thu muc>          xem so file, so cau, co tieng Viet khong
  BilingualText dump <file.gxt2> <file.txt>   xuat ra file chu de doc thu");
            return 0;
        }

        // ------------------------------------------------------------------ merge

        private static int MergeCmd(string enDir, string viDir, string outDir, string[] args)
        {
            var o = new MergeOptions
            {
                MinWords = int.Parse(Opt(args, "--min-words", "3"), CultureInfo.InvariantCulture),
                VietColor = Opt(args, "--color", "c"),
                VietFirst = Has(args, "--vi-first"),
            };
            if (o.VietColor == "none") o.VietColor = "";
            if (!Merge.ValidColor(o.VietColor)) throw new ArgumentException("--color phai la 1 chu cai (vd. c, b, y, g) hoac none.");
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!Has(args, "--all-files"))
                foreach (string s in Opt(args, "--skip", "global.gxt2").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) skip.Add(s.Trim());

            enDir = Full(enDir); viDir = Full(viDir); outDir = Full(outDir);
            if (!Directory.Exists(enDir)) throw new DirectoryNotFoundException("Khong thay thu muc EN: " + enDir);
            if (!Directory.Exists(viDir)) throw new DirectoryNotFoundException("Khong thay thu muc VI: " + viDir);
            if (Inside(outDir, enDir) || Inside(outDir, viDir) || Inside(enDir, outDir) || Inside(viDir, outDir))
                throw new ArgumentException("Thu muc ra phai KHAC va khong nam trong thu muc EN / VI (de khong ghi de file goc).");

            // Bản dịch: gom mọi file .gxt2 trong thư mục VI theo hash nhãn (bố cục file của gói Việt hóa có thể khác bản gốc)
            var vi = new Dictionary<uint, string>();
            int viFiles = 0, viBad = 0;
            foreach (string f in Directory.GetFiles(viDir, "*.gxt2", SearchOption.AllDirectories))
            {
                try
                {
                    foreach (var kv in Gxt2.Read(File.ReadAllBytes(f)))
                        if (!vi.ContainsKey(kv.Key)) vi[kv.Key] = kv.Value;
                    viFiles++;
                }
                catch (InvalidDataException ex) { viBad++; Console.WriteLine($"  [bo qua VI] {Rel(viDir, f)}: {ex.Message}"); }
            }
            if (viFiles == 0) throw new InvalidDataException("Thu muc VI khong co file .gxt2 doc duoc. Goi Viet hoa co the khong dung file .gxt2 (xem HUONG_DAN.md).");
            Console.WriteLine($"Ban Viet hoa: {viFiles} file, {vi.Count} cau.");

            var report = new StringBuilder();
            report.AppendLine("file\tso cau\tda ghep\tchua co ban dich\tbo qua (ngan / giong nhau)");
            int files = 0, totalMerged = 0, totalLines = 0, totalMissing = 0;
            foreach (string f in Directory.GetFiles(enDir, "*.gxt2", SearchOption.AllDirectories))
            {
                string rel = Rel(enDir, f);
                if (skip.Contains(Path.GetFileName(f))) { Console.WriteLine($"  [giu nguyen] {rel}"); continue; }
                Dictionary<uint, string> en;
                try { en = Gxt2.Read(File.ReadAllBytes(f)); }
                catch (InvalidDataException ex) { Console.WriteLine($"  [bo qua EN] {rel}: {ex.Message}"); continue; }

                int merged = 0, missing = 0, kept = 0;
                var outEntries = new Dictionary<uint, string>(en.Count);
                foreach (var kv in en)
                {
                    if (!vi.TryGetValue(kv.Key, out string v)) { missing++; outEntries[kv.Key] = kv.Value; continue; }
                    if (Merge.ShouldMerge(kv.Value, v, o)) { outEntries[kv.Key] = Merge.Combine(kv.Value, v, o); merged++; }
                    else { outEntries[kv.Key] = kv.Value; kept++; }
                }
                if (merged == 0) { Console.WriteLine($"  [khong co gi de ghep] {rel}"); continue; }

                string dest = Path.Combine(outDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.WriteAllBytes(dest, Gxt2.Write(outEntries));
                files++; totalMerged += merged; totalLines += en.Count; totalMissing += missing;
                report.AppendLine($"{rel}\t{en.Count}\t{merged}\t{missing}\t{kept}");
                Console.WriteLine($"  {rel}: ghep {merged}/{en.Count} cau");
            }
            Directory.CreateDirectory(outDir);
            File.WriteAllText(Path.Combine(outDir, "BAO_CAO.txt"), report.ToString(), Encoding.UTF8);
            Console.WriteLine();
            Console.WriteLine($"Xong: {files} file, ghep {totalMerged} cau (chua co ban dich: {totalMissing}). Bao cao: BAO_CAO.txt");
            if (files == 0) Console.WriteLine("Khong ghep duoc cau nao: kiem tra lai EN la chu GOC tieng Anh, VI la file cua goi Viet hoa.");
            return files > 0 ? 0 : 2;
        }

        // ------------------------------------------------------------------ check / dump

        private static int CheckCmd(string dir)
        {
            dir = Full(dir);
            int files = 0, lines = 0, viet = 0;
            foreach (string f in Directory.GetFiles(dir, "*.gxt2", SearchOption.AllDirectories))
            {
                try
                {
                    var d = Gxt2.Read(File.ReadAllBytes(f));
                    int v = 0;
                    foreach (string s in d.Values) if (HasNonAscii(s)) v++;
                    files++; lines += d.Count; viet += v;
                    Console.WriteLine($"  {Rel(dir, f)}: {d.Count} cau, {v} cau co ky tu ngoai ASCII");
                }
                catch (InvalidDataException ex) { Console.WriteLine($"  [loi] {Rel(dir, f)}: {ex.Message}"); }
            }
            Console.WriteLine($"Tong: {files} file, {lines} cau, {viet} cau co ky tu ngoai ASCII (tieng Viet / ky tu dac biet).");
            return 0;
        }

        private static int DumpCmd(string file, string outFile)
        {
            file = Full(file); outFile = Full(outFile);
            if (string.Equals(file, outFile, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("File ra phai khac file vao.");
            var d = Gxt2.Read(File.ReadAllBytes(file));
            var keys = new List<uint>(d.Keys);
            keys.Sort();
            var sb = new StringBuilder();
            foreach (uint k in keys) sb.Append(k.ToString("X8")).Append('\t').AppendLine(d[k].Replace("\n", "\\n"));
            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
            Console.WriteLine($"Da xuat {d.Count} cau ra {outFile}");
            return 0;
        }

        // ------------------------------------------------------------------ tiện ích

        private static bool HasNonAscii(string s)
        {
            foreach (char c in s) if (c > 127) return true;
            return false;
        }

        private static string Full(string p) => Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        private static bool Inside(string child, string parent) =>
            string.Equals(child, parent, StringComparison.OrdinalIgnoreCase)
            || child.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        private static string Rel(string root, string file) => file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        private static string Arg(string[] a, int i) => i < a.Length && !a[i].StartsWith("--") ? a[i] : throw new ArgumentException("Thieu tham so. Chay khong tham so de xem huong dan.");

        private static bool Has(string[] a, string flag) => Array.IndexOf(a, flag) >= 0;

        private static string Opt(string[] a, string name, string fallback)
        {
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }
    }
}
