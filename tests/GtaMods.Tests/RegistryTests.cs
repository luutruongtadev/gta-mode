using System;
using System.Collections.Generic;
using VehicleTheft;

// Test đăng ký xe kiểu GTA 6 (VehicleTheft/Registry): phí, gỡ định vị, biển số mới, lưu / đọc theo biển số.
internal static class RegistryTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("Dang ky xe (VehicleTheft):");
        check(RegistryRules.RegisterFee(0, 900_000, 5) == 0 && RegistryRules.RegisterFee(1, 100_000, 5) == 5_000
              && RegistryRules.RegisterFee(3, 1_000, 5) == 250 && RegistryRules.RegisterFee(2, -10, 5) == 250, "phi dang ky: lan dau mien phi, toi thieu $250");
        check(RegistryRules.RecoverFee(100_000, 3) == 3_000 && RegistryRules.RecoverFee(1_000, 3) == 500, "phi lay lai xe, toi thieu $500");
        check(RegistryRules.CanRemoveTracker(Tier.Mid, 0, 3) && !RegistryRules.CanRemoveTracker(Tier.Luxury, 2, 3)
              && RegistryRules.CanRemoveTracker(Tier.Luxury, 3, 3), "go dinh vi xe sang can uy tin");
        check(RegistryRules.TrackerFee(Tier.Luxury, 1500, 6000) == 6000 && RegistryRules.TrackerFee(Tier.Mid, 1500, 6000) == 1500
              && RegistryRules.TrackerMs(Tier.Luxury, 30, 60) == 60_000 && RegistryRules.TrackerMs(Tier.Mid, 30, 60) == 30_000, "phi va thoi gian go dinh vi");

        var rnd = new Random(7);
        var taken = new HashSet<string>();
        bool okPlates = true;
        for (int i = 0; i < 200; i++)
        {
            string p = RegistryRules.NewPlate(rnd, taken);
            if (p.Length != RegistryRules.PlateLength || taken.Contains(p) || p != RegistryRules.NormPlate(p)) okPlates = false;
            taken.Add(p);
        }
        check(okPlates, "bien so moi 8 ky tu, khong trung");
        check(RegistryRules.NormPlate(" 12abc345 ") == "12ABC345" && RegistryRules.NormPlate(null) == "", "chuan hoa bien so");

        var e = new RegEntry
        {
            Plate = "12ABC345", Model = -1216765807, Name = "Ten|la %7C", Tier = Tier.Luxury, Price = 250_000,
            Primary = 27, Secondary = 0, Pearl = 5, WheelColor = 156, WheelType = 7, Tint = 1, Livery = -1, PlateStyle = 3,
            Mods = "11:3,12:2,23:14", Toggles = "18,22", Destroyed = true,
        };
        RegEntry d = RegistryRules.Decode(RegistryRules.Encode(e));
        check(d != null && d.Plate == e.Plate && d.Model == e.Model && d.Name == e.Name && d.Tier == Tier.Luxury && d.Price == 250_000
              && d.Primary == 27 && d.Pearl == 5 && d.WheelColor == 156 && d.WheelType == 7 && d.Tint == 1 && d.Livery == -1 && d.PlateStyle == 3
              && d.Mods == e.Mods && d.Toggles == e.Toggles && d.Destroyed, "luu / doc xe dang ky (ten co ky tu dac biet)");
        check(RegistryRules.Decode("") == null && RegistryRules.Decode("1|ABC") == null && RegistryRules.Decode("2|" + new string('|', 20)) == null
              && RegistryRules.Decode(RegistryRules.Encode(new RegEntry { Plate = " " })) == null, "dong luu hong thi bo qua");
        var mods = RegistryRules.ParseMods("11:3,x:1,12:-1,,23:14");
        check(mods.Count == 2 && mods[0].Key == 11 && mods[0].Value == 3 && mods[1].Key == 23 && RegistryRules.ParseInts("18,a,22").Count == 2,
              "doc chuoi do do, bo phan sai");
        check(RegistryRules.SellPrice(10_000, 1000f, 1000f) == 10_000 && RegistryRules.SellPrice(10_000, 500f, 900f) == 5_000
              && RegistryRules.SellPrice(10_000, -4000f, 1000f) == 4_000 && RegistryRules.SellPrice(-5, 1000f, 1000f) == 0, "gia xuong mua xe theo tinh trang");
        RegistryRules.Forward(0f, out float fx, out float fy);
        RegistryRules.Forward(90f, out float gx, out float gy);
        check(Math.Abs(fx) < 1e-4 && Math.Abs(fy - 1f) < 1e-4 && Math.Abs(gx + 1f) < 1e-4 && Math.Abs(gy) < 1e-4, "huong tu heading (0 = bac, 90 = tay)");
        check(RegistryRules.DecodeGeo(RegistryRules.EncodeGeo(481.5f, -1317.6f, 29.2f, 135f, 4.5f, -0.25f, -12345), out float x, out float y, out float z,
                  out float h, out float dep, out float dz, out int mdl)
              && Math.Abs(x - 481.5f) < 1e-3 && Math.Abs(y + 1317.6f) < 1e-3 && Math.Abs(h - 135f) < 1e-3 && Math.Abs(dz + 0.25f) < 1e-3 && mdl == -12345
              && !RegistryRules.DecodeGeo("1,2", out x, out y, out z, out h, out dep, out dz, out mdl), "luu / doc vi tri xuong");
        check(RegistryRules.PaintNames.Length == RegistryRules.PaintIds.Length && RegistryRules.PaintIds[0] == -1, "bang mau son");
    }
}
