using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using GtaMods.Core;
using GtaMods.Shared;

// Test tự động cho các phần GHI FILE của bộ mod (GtaMods.ini, GtaMods.save.ini).
// Mục tiêu: chắc chắn mod không làm hỏng / mất dữ liệu khi đọc - ghi file.
internal static class Program
{
    private static int _pass, _fail;

    private static int Main()
    {
        // Chạy với văn hóa Việt Nam (dấu phẩy thập phân) để bắt lỗi định dạng số
        Thread.CurrentThread.CurrentCulture = new CultureInfo("vi-VN");

        IniTests();
        CodecTests();
        SectionKeyTests();
        BusinessTests.Run(Check);
        BankPetTests.Run(Check);
        XeOmTests.Run(Check);
        SocialJobsTests.Run(Check);
        BusinessEconomyTests.Run(Check);
        SupplyTests.Run(Check);
        WantedTests.Run(Check);
        BackpackTests.Run(Check);
        ValuablesTests.Run(Check);
        FocusTests.Run(Check);
        BuckUpTests.Run(Check);
        TheftTests.Run(Check);
        RegistryTests.Run(Check);
        BilingualTests.Run(Check);
        SocialMediaTests.Run(Check);
        GridTests.Run(Check);
        PromptTests.Run(Check);
        HudTests.Run(Check);
        MapToolTests.Run(Check);

        Console.WriteLine();
        Console.WriteLine($"KET QUA: {_pass} dat, {_fail} loi");
        return _fail == 0 ? 0 : 1;
    }

    internal static void Check(bool ok, string name)
    {
        if (ok) { _pass++; Console.WriteLine("  [OK]   " + name); }
        else { _fail++; Console.WriteLine("  [LOI]  " + name); }
    }

    // ------------------------------------------------------------------ GtaMods.ini (menu F8)

    private static readonly string[] SampleIni =
    {
        "; chu thich dau file",
        "[Performance]",
        "; Potato | Low | Balanced | High",
        "Preset=Balanced",
        "TargetFps=60",
        "",
        "[Limits]",
        ";ModSpawnedNpcs=6",
        "",
        "[Modules]",
        "RealisticWanted=true",
        "Economy=true",
    };

    private static void IniTests()
    {
        Console.WriteLine("IniText (sua GtaMods.ini):");

        var r = IniText.SetValue(SampleIni, "Performance", "Preset", "High");
        Check(r.Contains("Preset=High") && !r.Contains("Preset=Balanced"), "doi gia tri khoa co san");
        Check(r.Count == SampleIni.Length, "khong them / bot dong khi doi gia tri");
        Check(r.Contains("; chu thich dau file") && r.Contains("; Potato | Low | Balanced | High"), "giu nguyen chu thich");

        r = IniText.SetValue(SampleIni, "Limits", "ModSpawnedNpcs", "3");
        Check(r.Contains(";ModSpawnedNpcs=6") && r.Contains("ModSpawnedNpcs=3"), "khoa bi chu thich khong bi ghi de, them dong moi");
        Check(r.IndexOf("ModSpawnedNpcs=3") > r.IndexOf("[Limits]") && r.IndexOf("ModSpawnedNpcs=3") < r.IndexOf("[Modules]"), "dong moi nam dung muc [Limits]");

        r = IniText.SetValue(SampleIni, "Modules", "economy", "false");
        Check(r.Contains("economy=false") && !r.Contains("Economy=true") && r.Contains("RealisticWanted=true"), "khong phan biet hoa thuong, khong dung khoa khac");

        r = IniText.SetValue(SampleIni, "Features", "WeaponSystem.Recoil", "false");
        Check(r[r.Count - 2] == "[Features]" && r[r.Count - 1] == "WeaponSystem.Recoil=false", "them muc moi o cuoi file");
        Check(r.Take(SampleIni.Length).SequenceEqual(SampleIni), "noi dung cu giu nguyen khi them muc");

        r = IniText.SetValue(new string[0], "Modules", "Trainer", "false");
        Check(r.Count == 2 && r[0] == "[Modules]" && r[1] == "Trainer=false", "file rong / chua co file");

        var twoSections = new[] { "[A]", "Key=1", "[B]", "Key=2" };
        r = IniText.SetValue(twoSections, "B", "Key", "9");
        Check(r[1] == "Key=1" && r[3] == "Key=9", "cung ten khoa o muc khac khong bi sua");

        r = IniText.SetValue(SampleIni, "Performance", "Preset", "Low");
        r = IniText.SetValue(r, "Performance", "Preset", "Potato");
        Check(r.Count(l => l.StartsWith("Preset=")) == 1 && r.Contains("Preset=Potato"), "sua nhieu lan khong tao dong trung");
    }

    // ------------------------------------------------------------------ GtaMods.save.ini (kho đồ)

    private static ItemStack Stack(string id, int qty, params (string k, string v)[] data)
    {
        var s = new ItemStack { Id = id, Quantity = qty };
        foreach (var (k, v) in data) s.Data[k] = v;
        return s;
    }

    private static bool Same(List<ItemStack> a, List<ItemStack> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].Id != b[i].Id || a[i].Quantity != b[i].Quantity || a[i].Data.Count != b[i].Data.Count) return false;
            foreach (var kv in a[i].Data)
                if (!b[i].Data.TryGetValue(kv.Key, out string v) || v != kv.Value) return false;
        }
        return true;
    }

    private static void CodecTests()
    {
        Console.WriteLine("InventoryCodec (luu kho do):");

        var items = new List<ItemStack>
        {
            Stack("weapon:453432689", 1, ("dur", "73.5")),
            Stack("ammo:1950175060", 250),
            Stack("cash", 12000),
            Stack("loot:fish", 1, ("name", "Ca hong 3.2kg"), ("value", "70"), ("kg", "3.2")),
        };
        string raw = InventoryCodec.Serialize(items);
        Check(Same(items, InventoryCodec.Parse(raw)), "luu roi doc lai giong het (vu khi, dan, tien, ca)");

        var nasty = new List<ItemStack>
        {
            Stack("loot:meat", 1, ("name", "Thit; *dac biet* {x=1,y=2} 100%"), ("value", "5")),
            Stack("id;voi*ky{tu}la,=%", 3, ("k=;*{},%", "v=;*{},%")),
            Stack("loot:pelt", 1, ("name", "%253B la chuoi binh thuong"), ("kg", "2")),
        };
        raw = InventoryCodec.Serialize(nasty);
        Check(Same(nasty, InventoryCodec.Parse(raw)), "ky tu dac biet ; * { } , = % khong pha cau truc");

        var errors = new List<string>();
        var parsed = InventoryCodec.Parse("cash*100;hong_khong_co_so_luong;ammo:1*abc;weapon:1*1{dur=50};;", errors.Add);
        Check(parsed.Count == 2 && parsed[0].Id == "cash" && parsed[1].Id == "weapon:1", "muc hong bi bo qua, muc tot van con");
        Check(errors.Count == 2, "bao loi cho tung muc hong");

        Check(InventoryCodec.Parse("").Count == 0 && InventoryCodec.Parse(null).Count == 0, "chuoi rong / null khong loi");
        Check(InventoryCodec.Parse("cash*0;cash*-5").Count == 0, "so luong 0 / am bi bo");

        var f = new ItemStack { Id = "loot:fish", Quantity = 1 };
        f.SetFloat("kg", 3.25f);
        Check(f.Data["kg"] == "3.25" && Math.Abs(f.GetFloat("kg", 0) - 3.25f) < 0.001f, "so thap phan luon dung dau cham (may dung dau phay)");
        Check(InventoryCodec.Serialize(new List<ItemStack> { Stack("cash", 1234567) }) == "cash*1234567", "so nguyen khong co dau phan cach hang nghin");

        var big = new List<ItemStack>();
        for (int i = 0; i < 500; i++) big.Add(Stack("loot:fish", 1, ("name", "Ca " + i), ("value", i.ToString(CultureInfo.InvariantCulture))));
        Check(Same(big, InventoryCodec.Parse(InventoryCodec.Serialize(big))), "500 mon luu / doc dung");
    }

    private static void SectionKeyTests()
    {
        Console.WriteLine("ParseSectionKeys (doc danh sach kho cho 'go mod an toan'):");
        var lines = new[]
        {
            "[Migration]", "WeaponLimit=done",
            "[Inventory]", "player:Franklin=cash*1", "trunk:ABCD_12XYZ=weapon:1*1", "home:Michael=", "; trunk:cu=xxx",
            "[Other]", "trunk:khac=1",
        };
        var keys = InventoryCodec.ParseSectionKeys(lines, "Inventory");
        Check(keys.SequenceEqual(new[] { "player:Franklin", "trunk:ABCD_12XYZ" }), "chi lay khoa co du lieu trong [Inventory], bo chu thich & muc khac");
    }
}
