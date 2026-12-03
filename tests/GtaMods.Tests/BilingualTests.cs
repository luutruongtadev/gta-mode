using System;
using System.Collections.Generic;
using System.IO;
using BilingualText;

// Test công cụ phụ đề song ngữ: đọc / ghi .gxt2, luật ghép Anh / Việt.
internal static class BilingualTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("Phu de song ngu (BilingualText):");
        check(Gxt2.Joaat("adder") == 0xB779A091u && Gxt2.Joaat("ADDER") == 0xB779A091u, "hash nhan joaat dung voi game");

        var src = new Dictionary<uint, string> { [30] = "Go to the ~y~car~s~.", [5] = "Xin chào Los Santos", [17] = "" };
        byte[] bin = Gxt2.Write(src);
        var back = Gxt2.Read(bin);
        check(back.Count == 3 && back[30] == src[30] && back[5] == "Xin chào Los Santos" && back[17] == "", "gxt2: ghi roi doc lai dung, giu UTF-8");
        check(BitConverter.ToUInt32(bin, 8) == 5 && BitConverter.ToUInt32(bin, 16) == 17 && BitConverter.ToUInt32(bin, 24) == 30
              && BitConverter.ToUInt32(bin, 8 + 3 * 8 + 4) == (uint)bin.Length, "gxt2: xep theo hash, ghi do dai file");
        bool threw = false;
        try { Gxt2.Read(new byte[] { 1, 2, 3, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }); } catch (InvalidDataException) { threw = true; }
        check(threw && !Gxt2.LooksLikeGxt2(null), "gxt2: bao loi file sai dinh dang");

        var o = new MergeOptions();
        check(Merge.CountWords("Press ~INPUT_CONTEXT~ to talk to ~b~Lamar~s~.") == 5 && Merge.CountWords("~n~") == 0 && Merge.CountWords("") == 0,
              "dem tu bo qua ma ~x~");
        check(Merge.ShouldMerge("You need to calm down, man.", "Anh can binh tinh lai di.", o)
              && !Merge.ShouldMerge("Franklin", "Franklin", o)
              && !Merge.ShouldMerge("Display Subtitles", "Hien phu de", o)
              && !Merge.ShouldMerge("Go to the car.", "", o)
              && !Merge.ShouldMerge("Go to the car.", "Go to the car.~n~~c~Den xe.~s~", o), "chi ghep cau du dai, co ban dich, chua ghep");
        check(Merge.Combine("Go now.", "Di ngay.", o) == "Go now.~n~~c~Di ngay.~s~"
              && Merge.Combine("Go now.", "Di ngay.", new MergeOptions { VietColor = "", VietFirst = true }) == "Di ngay.~n~Go now.",
              "ghep: Anh tren, Viet duoi mau xam; tuy chon dao / khong mau");
        check(Merge.Combine("Go to Lamar's house.", "Den ~y~nha Lamar~s~ ngay.", o) == "Go to Lamar's house.~n~~c~Den ~y~nha Lamar~s~~c~ ngay.~s~",
              "ghep: giu mau xam sau ma mau rieng cua cau dich");
        check(Merge.ValidColor("c") && Merge.ValidColor("") && !Merge.ValidColor("cc") && !Merge.ValidColor("~"), "ma mau hop le");
        check(!Merge.ShouldMerge("one two three four", new string('x', 2000), o), "bo qua cau qua dai");
    }
}
