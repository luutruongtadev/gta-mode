using System;
using LeonidaHud;

// Test HUD LeonidaHud: khoảng cách, tốc độ, chỉ hướng, vòng chọn.
internal static class HudTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("HUD Leonida:");
        check(HudRules.Distance(357f, false) == "350 m" && HudRules.Distance(1500f, false) == "1.5 km", "khoang cach met / km");
        check(HudRules.Distance(100f, true) == "320 ft" && HudRules.Distance(3218.7f, true) == "2.0 mi", "khoang cach feet / dam");
        check(HudRules.Speed(27.78f, false) == 100 && HudRules.Speed(26.82f, true) == 60, "toc do km/h va mph");
        check(HudRules.ToastAlpha(0, 4000) == 0 && HudRules.ToastAlpha(100, 4000) == 127 && HudRules.ToastAlpha(2000, 4000) == 255
              && HudRules.ToastAlpha(3800, 4000) == 127 && HudRules.ToastAlpha(4000, 4000) == 0, "thong bao BuckUp: hien dan / mo dan / het gio");
        check(HudRules.ToastSlide(0) == 1f && HudRules.ToastSlide(300) == 0f && HudRules.ToastSlide(125) > 0f && HudRules.ToastSlide(125) < 0.5f, "thong bao BuckUp: truot vao");
        check(HudRules.ParseTx("-1500|Thanh toan", out int amt, out string lbl) && amt == -1500 && lbl == "Thanh toan"
              && !HudRules.ParseTx("0|x", out _, out _) && !HudRules.ParseTx("abc", out _, out _) && !HudRules.ParseTx(null, out _, out _)
              && HudRules.Money(1500) == "+$1,500" && HudRules.Money(-20) == "-$20", "thong bao BuckUp: doc giao dich, dinh dang tien");

        check(Math.Abs(HudRules.RelativeBearing(0, 0, 0, 100, 0)) < 0.01f, "dich phia truoc: lech 0");
        check(Math.Abs(HudRules.RelativeBearing(0, 0, -100, 0, 0) - 90f) < 0.01f, "dich phia tay (ben trai khi nhin Bac): +90");
        check(HudRules.DirectionText(5f) == "Di thang" && HudRules.DirectionText(90f) == "Re trai" && HudRules.DirectionText(-90f) == "Re phai" && HudRules.DirectionText(170f) == "Quay dau", "loi chi huong");
        check(HudRules.TurnText(4) == "Re trai" && HudRules.TurnIcon(5) == "arrow_right" && !HudRules.TurnHasDistance(1), "ma huong re");
        check(HudRules.WheelSector(0f, -1f, 8, 0.4f) == 0 && HudRules.WheelSector(1f, 0f, 8, 0.4f) == 2 && HudRules.WheelSector(0.1f, 0.1f, 8, 0.4f) == -1, "vong chon: tren = o 0, phai = o 2, tam = khong chon");

    }
}
