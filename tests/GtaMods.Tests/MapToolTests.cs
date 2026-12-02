using System;
using System.IO;
using LeonidaMapTool;

// Test công cụ texture bản đồ: đọc DDS (DXT1/3/5, không nén), ghi lại, mặt nạ radar, đổi màu, pastel.
// File mẫu trong fixtures/ tạo bằng Pillow; giá trị mong đợi lấy từ bộ giải mã của Pillow.
internal static class MapToolTests
{
    private static string Fixture(string name)
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && dir != null; i++)
        {
            string p = Path.Combine(dir, "tests", "GtaMods.Tests", "fixtures", name);
            if (File.Exists(p)) return p;
            p = Path.Combine(dir, "fixtures", name);
            if (File.Exists(p)) return p;
            dir = Path.GetDirectoryName(dir);
        }
        return Path.Combine("tests", "GtaMods.Tests", "fixtures", name);
    }

    private static bool Near(Image32 img, int x, int y, int r, int g, int b, int a, int tol = 6)
    {
        int o = (y * img.Width + x) * 4;
        return Math.Abs(img.Rgba[o] - r) <= tol && Math.Abs(img.Rgba[o + 1] - g) <= tol && Math.Abs(img.Rgba[o + 2] - b) <= tol && Math.Abs(img.Rgba[o + 3] - a) <= tol;
    }

    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("Cong cu texture ban do (LeonidaMapTool):");
        Image32 d1 = Dds.Load(Fixture("t_DXT1.dds")), d3 = Dds.Load(Fixture("t_DXT3.dds")), d5 = Dds.Load(Fixture("t_DXT5.dds")), raw = Dds.Load(Fixture("t_rgba.dds"));
        check(d1.Width == 64 && d1.Height == 32, "doc kich thuoc DDS");
        check(Near(d1, 0, 0, 0, 0, 49, 255) && Near(d1, 50, 20, 200, 170, 101, 255) && Near(d1, 63, 31, 252, 243, 206, 255), "giai DXT1 dung nhu Pillow");
        check(Near(d3, 50, 20, 200, 170, 101, 136) && Near(d3, 10, 5, 38, 48, 49, 255), "giai DXT3 (alpha 4 bit)");
        check(Near(d5, 50, 20, 200, 170, 101, 128) && Near(d5, 63, 31, 252, 243, 206, 128), "giai DXT5 (alpha noi suy)");
        check(Near(raw, 10, 5, 40, 40, 50, 255, 0) && Near(raw, 50, 20, 200, 160, 200, 128, 0), "doc DDS khong nen chinh xac");

        var ms = new MemoryStream();
        raw.Mips = 4;
        Dds.Write(raw, ms);
        ms.Position = 0;
        Image32 back = Dds.Read(ms);
        bool same = back.Width == raw.Width && back.Height == raw.Height && back.Mips == 4;
        for (int i = 0; same && i < raw.Rgba.Length; i++) same = raw.Rgba[i] == back.Rgba[i];
        check(same, "ghi A8R8G8B8 + mip roi doc lai: giong het");
        check(ms.Length == 128 + 64 * 32 * 4 + 32 * 16 * 4 + 16 * 8 * 4 + 8 * 4 * 4, "du chuoi mip trong file");
        check(Dds.MaxMips(256, 128) == 9 && Dds.MaxMips(1, 1) == 1, "so mip toi da");

        // Nén DXT1 / DXT5: đọc lại gần giống ảnh gốc, kích thước file đúng chuẩn
        var grad = new Image32(64, 32) { Mips = 3 };
        for (int yy = 0; yy < 32; yy++)
            for (int xx = 0; xx < 64; xx++)
            {
                int o = (yy * 64 + xx) * 4;
                grad.Rgba[o] = (byte)(xx * 4); grad.Rgba[o + 1] = (byte)(yy * 8); grad.Rgba[o + 2] = (byte)(255 - xx * 2);
                grad.Rgba[o + 3] = (byte)(xx < 8 ? 0 : 255);
            }
        foreach (DdsFormat f in new[] { DdsFormat.Dxt1, DdsFormat.Dxt5 })
        {
            var ms2 = new MemoryStream();
            Dds.Write(grad, ms2, f);
            int bb = f == DdsFormat.Dxt1 ? 8 : 16;
            check(ms2.Length == 128 + (16 * 8 + 8 * 4 + 4 * 2) * bb, "nen " + f + ": kich thuoc file + mip dung chuan");
            ms2.Position = 0;
            Image32 back2 = Dds.Read(ms2);
            long err = 0; int cnt = 0; bool alphaOk = true;
            for (int i = 0; i < 64 * 32; i++)
            {
                alphaOk &= (back2.Rgba[i * 4 + 3] >= 128) == (grad.Rgba[i * 4 + 3] >= 128);
                if (grad.Rgba[i * 4 + 3] < 128) continue;
                for (int k = 0; k < 3; k++) err += Math.Abs(back2.Rgba[i * 4 + k] - grad.Rgba[i * 4 + k]);
                cnt += 3;
            }
            check(back2.Format == f && back2.Mips == 3, "nen " + f + ": doc lai dung dinh dang va so mip");
            check(err / (double)cnt < 4.0, "nen " + f + ": sai so mau trung binh nho (" + (err / (double)cnt).ToString("0.00") + ")");
            check(alphaOk, "nen " + f + ": giu dung vung trong suot");
        }
        var re = new MemoryStream();
        Dds.Write(d1, re);
        re.Position = 0;
        Image32 d1b = Dds.Read(re);
        long e1 = 0;
        for (int i = 0; i < d1.Rgba.Length; i++) e1 += Math.Abs(d1.Rgba[i] - d1b.Rgba[i]);
        check(d1.Format == DdsFormat.Dxt1 && d1b.Format == DdsFormat.Dxt1 && e1 / (double)d1.Rgba.Length < 3.0, "DXT1 goc ghi lai van la DXT1, gan nhu khong doi");

        Image32 small = Recolor.Resize(grad, 16, 8), big = Recolor.Resize(grad, 128, 64);
        check(small.Width == 16 && small.Height == 8 && big.Width == 128 && small.Rgba[3] == 0 && small.Rgba[(4 * 16 + 10) * 4 + 3] == 255
              && Math.Abs(big.Rgba[(10 * 128 + 100) * 4] - 200) < 4, "doi co anh: thu nho / phong to giu mau va vung trong suot");

        Image32 m = Recolor.Mask(128, 128, "rounded", 0.2f);
        check(m.Rgba[3] == 0 && m.Rgba[(64 * 128 + 64) * 4 + 3] == 255 && m.Rgba[(64 * 128 + 1) * 4 + 3] > 200, "mat na bo goc: goc trong suot, giua va canh dac");
        Image32 c = Recolor.Mask(128, 128, "circle", 0f);
        check(c.Rgba[(64 * 128 + 1) * 4 + 3] > 100 && c.Rgba[(10 * 128 + 10) * 4 + 3] == 0 && c.Rgba[(64 * 128 + 64) * 4] == 255, "mat na tron: ngoai vong trong suot, RGB = alpha");

        var src = new Image32(64, 32);
        for (int yy = 2; yy < 20; yy++)
            for (int xx = 4; xx < 30; xx++) { int o = (yy * 64 + xx) * 4; src.Rgba[o] = src.Rgba[o + 1] = src.Rgba[o + 2] = src.Rgba[o + 3] = 255; }
        check(Recolor.WhiteBounds(src, out int bx, out int by, out int bw, out int bh) && bx == 4 && by == 2 && bw == 26 && bh == 18, "tim vung trang cua mat na goc");
        check(!Recolor.WhiteBounds(new Image32(8, 8), out bx, out by, out bw, out bh), "mat na den: khong co vung trang");
        Image32 part = Recolor.Mask(64, 32, "rounded", 0.2f, 4, 2, 26, 18);
        check(part.Rgba[(10 * 64 + 17) * 4 + 3] == 255 && part.Rgba[(10 * 64 + 50) * 4 + 3] == 0 && part.Rgba[(25 * 64 + 17) * 4 + 3] == 0
              && part.Rgba[(2 * 64 + 4) * 4 + 3] < 128, "mat na theo vung: trong vung dac, ngoai vung den, goc vung bo tron");

        var pal = new Palette { LandMax = 0.2f, BuildingMax = 0.42f, Building = new Rgb(255, 120, 190), Detail = 0f };
        check(pal.Classify(30, 30, 30) == Palette.Kind.Land && pal.Classify(80, 80, 80) == Palette.Kind.Building &&
              pal.Classify(200, 200, 200) == Palette.Kind.Road && pal.Classify(30, 60, 120) == Palette.Kind.Water, "phan lop dat / nha / duong / nuoc");
        var def = new Palette();
        check(def.Classify(30, 31, 30) == Palette.Kind.Land && def.Classify(66, 65, 66) == Palette.Kind.Building &&
              def.Classify(57, 74, 79) == Palette.Kind.Water && def.Classify(99, 121, 132) == Palette.Kind.Water &&
              def.Classify(150, 150, 150) == Palette.Kind.Road, "nguong mac dinh theo mau that: nen / nha / nuoc nong / nuoc sau / duong");
        byte r = 80, g = 80, b = 80;
        pal.Apply(ref r, ref g, ref b);
        check(r == 255 && g == 120 && b == 190, "nha doi sang mau hong");
        r = 200; g = 200; b = 200;
        pal.Apply(ref r, ref g, ref b);
        check(r == 200 && g == 200 && b == 200, "lop khong dat mau thi giu nguyen");

        var icon = new Image32(1, 2);
        icon.Rgba[0] = 220; icon.Rgba[1] = 30; icon.Rgba[2] = 40; icon.Rgba[3] = 255;
        icon.Rgba[4] = 255; icon.Rgba[5] = 255; icon.Rgba[6] = 255; icon.Rgba[7] = 255;
        Recolor.Pastel(icon, 1f);
        check(icon.Rgba[1] > 60 && icon.Rgba[0] > icon.Rgba[1] && icon.Rgba[4] == 255, "pastel: mau nhat hon nhung giu sac, trang giu nguyen");
    }
}
