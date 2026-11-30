using System;
using RealisticWanted;

// Test hồ sơ truy nã dài hạn (mod RealisticWanted): vùng đỏ, thời hạn, mức nghi ngờ, lưu / đọc.
internal static class WantedTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine();
        Console.WriteLine("RealisticWanted (ho so truy na):");

        // Vùng đỏ & thời hạn tăng theo số sao
        check(ProfileRules.ZoneRadius(1) < ProfileRules.ZoneRadius(3) && ProfileRules.ZoneRadius(3) < ProfileRules.ZoneRadius(6), "vung do lon dan theo so sao");
        check(ProfileRules.DurationMinutes(1) == 1440 && ProfileRules.DurationMinutes(5) == 7 * 1440 && ProfileRules.DurationMinutes(6) == 10 * 1440, "thoi han: 1 sao 1 ngay, 5 sao 7 ngay, 6 sao 10 ngay");

        var p = new WantedProfile { Stars = 2, X = 100, Y = 100, ExpireMinute = 5000, FaceKnown = true, Outfit = "A", VehicleModel = 77, Plate = "ABC 123 ", VehicleText = "Sultan", Weapon = 9, WeaponText = "Sung", Accomplice = true };
        check(ProfileRules.InZone(p, 300, 300) && !ProfileRules.InZone(p, 1000, 100), "trong / ngoai vung do");
        check(!ProfileRules.Expired(p, 4999) && ProfileRules.Expired(p, 5000), "het han dung phut");

        var same = new CurrentLook { Outfit = "A", VehicleModel = 77, Plate = "abc 123", Weapon = 9, WithPassenger = true };
        var changed = new CurrentLook { Outfit = "B", VehicleModel = 12, Plate = "ZZZ", Weapon = 0 };
        var masked = new CurrentLook { Outfit = "B", Masked = true };

        float fullWalk = ProfileRules.SuspicionRate(p, same, 8f, false);
        float faceOnly = ProfileRules.SuspicionRate(p, changed, 8f, false);
        float nothing = ProfileRules.SuspicionRate(p, masked, 8f, false);
        check(fullWalk > faceOnly * 3, "con nguyen do + sung -> bi nhan ra nhanh hon nhieu so voi chi co mat");
        check(faceOnly > 0 && nothing == 0f, "doi do: van bi nhan mat; doi do + deo mat na: khong bi nhan ra");
        check(ProfileRules.SuspicionRate(p, changed, 25f, false) == 0f, "mat chi nhan ra o gan (<15m)");

        float car = ProfileRules.SuspicionRate(p, same, 40f, true);
        float otherCar = ProfileRules.SuspicionRate(p, changed, 40f, true);
        check(car > 0 && otherCar == 0f, "xe trong ho so (bien so khong phan biet hoa thuong) bi nhan ra tu xa, doi xe thi khong");

        // Mức nghi ngờ: có "khoảng thời gian để chạy"
        float s = 0; bool hit = false; int ticks = 0;
        while (!hit && ticks < 200) { hit = ProfileRules.StepSuspicion(ref s, faceOnly, 0.25f); ticks++; }
        check(hit && ticks * 0.25f >= 6f, $"chi co mat: can bi nhin ~{ticks * 0.25f:0}s moi bi truy na lai (co thoi gian chay)");
        s = 0.5f;
        for (int i = 0; i < 20; i++) ProfileRules.StepSuspicion(ref s, 0f, 0.25f);
        check(s < 0.01f, "ra khoi tam nhin thi muc nghi ngo giam dan");

        // Gộp hồ sơ
        var fresh = new WantedProfile { Stars = 1, X = 900, Y = 900, FaceKnown = false, Outfit = "C" };
        ProfileRules.Merge(p, fresh, 10000);
        check(p.Stars == 2 && p.X == 900 && p.Outfit == "C" && p.FaceKnown && p.ExpireMinute >= 10000 + 2 * 1440, "gop vu moi: giu so sao cao, cap nhat vung, do moi, van nho mat, gia han");

        // Lưu / đọc
        p.Plate = "A|B;C=D%";
        var back = ProfileCodec.Parse(ProfileCodec.Serialize(p));
        check(back != null && back.Stars == p.Stars && back.Plate == p.Plate && back.VehicleModel == 77 && back.Accomplice && back.ExpireMinute == p.ExpireMinute && back.Outfit == "C",
              "luu / doc ho so (ky tu dac biet trong bien so)");
        check(ProfileCodec.Parse("") == null && ProfileCodec.Parse("rac|1") == null && ProfileCodec.Serialize(null) == "", "du lieu hong / rong khong loi");
        check(ProfileRules.Describe(p, changed).Contains("Mat: da biet"), "dong mo ta co thong tin mat");
    }
}
