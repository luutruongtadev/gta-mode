using System;
using LeonidaHud;

// Test HUD LeonidaHud: định dạng tiền / khoảng cách, popup mờ dần, xăng, chỉ hướng, ví / ngân hàng.
internal static class HudTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("HUD Leonida:");
        check(HudRules.Money(1234567) == "$1,234,567" && HudRules.Money(0) == "$0", "tien co dau phay, khong phu thuoc ngon ngu");
        check(HudRules.Delta(500) == "+$500" && HudRules.Delta(-1200) == "-$1,200", "bao tien thay doi +/-");
        check(HudRules.Distance(357f, false) == "350 m" && HudRules.Distance(1500f, false) == "1.5 km", "khoang cach met / km");
        check(HudRules.Distance(100f, true) == "320 ft" && HudRules.Distance(3218.7f, true) == "2.0 mi", "khoang cach feet / dam");
        check(HudRules.Speed(27.78f, false) == 100 && HudRules.Speed(26.82f, true) == 60, "toc do km/h va mph");

        check(HudRules.PopupAlpha(0, 5000, 600) == 255 && HudRules.PopupAlpha(4000, 5000, 600) == 255, "popup hien ro truoc doan mo");
        int mid = HudRules.PopupAlpha(4700, 5000, 600);
        check(mid > 0 && mid < 255 && HudRules.PopupAlpha(5000, 5000, 600) == 0 && HudRules.PopupAlpha(-5, 5000, 600) == 0, "popup mo dan roi tat");

        float idle = HudRules.Burn(50f, 0f, 0f, 60f, 2.5f), full = HudRules.Burn(50f, 1f, 40f, 60f, 2.5f);
        check(idle < 50f && idle > 49.7f, "no may dung yen ton rat it");
        check(Math.Abs(full - 47.5f) < 0.01f, "het ga 1 phut = BurnPerMinute lit");
        check(HudRules.Burn(0.01f, 1f, 40f, 60f, 2.5f) == 0f, "xang khong am");
        check(Math.Abs(HudRules.RefuelAmount(20f, 60f, 60f, 1000, 3f) - 40f) < 0.01f, "do day binh: chi phan con trong");
        check(Math.Abs(HudRules.RefuelAmount(20f, 60f, 60f, 30, 3f) - 10f) < 0.01f, "it tien: do theo so tien co");
        check(HudRules.FuelCost(10f, 3f) == 30 && HudRules.FuelCost(0.1f, 3f) == 1 && HudRules.FuelCost(0f, 3f) == 0, "tien xang lam tron len, toi thieu $1");

        check(Math.Abs(HudRules.RelativeBearing(0, 0, 0, 100, 0)) < 0.01f, "dich phia truoc: lech 0");
        check(Math.Abs(HudRules.RelativeBearing(0, 0, -100, 0, 0) - 90f) < 0.01f, "dich phia tay (ben trai khi nhin Bac): +90");
        check(HudRules.DirectionText(5f) == "Di thang" && HudRules.DirectionText(90f) == "Re trai" && HudRules.DirectionText(-90f) == "Re phai" && HudRules.DirectionText(170f) == "Quay dau", "loi chi huong");
        check(HudRules.TurnText(4) == "Re trai" && HudRules.TurnIcon(5) == "arrow_right" && !HudRules.TurnHasDistance(1), "ma huong re");
        check(HudRules.WheelSector(0f, -1f, 8, 0.4f) == 0 && HudRules.WheelSector(1f, 0f, 8, 0.4f) == 2 && HudRules.WheelSector(0.1f, 0.1f, 8, 0.4f) == -1, "vong chon: tren = o 0, phai = o 2, tam = khong chon");

        var w = new WalletModel();
        w.Start(5000, 1000);
        check(w.Wallet == 1000 && w.Bank == 4000, "lan dau: vi toi da WalletStart, con lai ngan hang");
        w.Sync(5300, 20000, 2500);
        check(w.Wallet == 1300 && w.Bank == 4000, "tien nho vao vi");
        w.Sync(15300, 20000, 2500);
        check(w.Wallet == 1300 && w.Bank == 14000, "tien lon (nhiem vu) vao ngan hang");
        w.Sync(14000, 20000, 2500);
        check(w.Wallet == 0 && w.Bank == 14000, "tieu tien tru vi truoc");
        w.Sync(13000, 20000, 2500);
        check(w.Wallet == 0 && w.Bank == 13000 && w.Total == 13000, "vi het thi tru ngan hang, tong luon dung");
        w.Set(19900, 0); w.Sync(20900, 20000, 2500);
        check(w.Wallet == 20000 && w.Bank == 900, "vi vuot WalletCap: phan du sang ngan hang");
        w.Set(100, 100); w.Sync(0, 20000, 2500);
        check(w.Total == 0 && w.Wallet == 0 && w.Bank == 0, "mat het tien");
    }
}
