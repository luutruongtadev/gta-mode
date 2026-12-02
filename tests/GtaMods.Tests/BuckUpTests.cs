using System;
using System.Collections.Generic;
using Economy;

// Test app BuckUp (Economy): lãi tiết kiệm, phí, lịch sử giao dịch và lưu / đọc lịch sử.
internal static class BuckUpTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("App BuckUp (Economy):");
        check(BuckRules.DailyInterest(100000, 0.1f) == 100 && BuckRules.DailyInterest(0, 0.1f) == 0 && BuckRules.DailyInterest(-50, 1f) == 0
              && BuckRules.DailyInterest(5000, 0f) == 0, "lai tiet kiem: theo %, khong am");
        check(BuckRules.Fee(1000, 2f, 10) == 20 && BuckRules.Fee(100, 2f, 10) == 10 && BuckRules.Fee(0, 2f, 10) == 0, "phi: theo % co muc toi thieu");

        var h = new List<BuckTx>();
        for (int i = 1; i <= 40; i++) BuckRules.Add(h, i, "Giao dich " + i, "01/01 08:00");
        BuckRules.Add(h, 0, "bo qua", "");
        check(h.Count == BuckRules.MaxHistory && h[0].Amount == 40 && h[h.Count - 1].Amount == 11, "lich su: moi nhat o dau, giu 30 dong");

        var t = new List<BuckTx>();
        BuckRules.Add(t, -500, "Gui Franklin|^~r~", "02/03 10:15");
        BuckRules.Add(t, 1200, "Tien nhan", "02/03 11:00");
        var back = BuckRules.Decode(BuckRules.Encode(t));
        check(back.Count == 2 && back[0].Amount == 1200 && back[1].Amount == -500 && back[1].Label == "Gui Franklinr" && back[1].When == "02/03 10:15",
              "lich su: luu / doc lai dung, bo ky tu phan cach");
        check(BuckRules.Decode("abc|x^0|y^25|ok").Count == 1 && BuckRules.Decode("").Count == 0, "lich su: bo qua dong hong");
        check(BuckRules.Signed(1500) == "+$1,500" && BuckRules.Signed(-20) == "-$20", "so tien co dau");
        check(BuckRules.ClampTransfer(500, 1000, 10) == 500 && BuckRules.ClampTransfer(5000, 1000, 10) == 990 && BuckRules.ClampTransfer(100, 5, 10) == 0,
              "chuyen tien: khong vuot so du");
        check(BuckRules.StripColors("~g~+$1,500~s~  Luong") == "+$1,500  Luong" && BuckRules.StripColors("") == "", "iFruit: bo ma mau");
        check(BuckRules.PhoneRow("--- Chuc nang", null, false) == "[ Chuc nang ]"
              && BuckRules.PhoneRow("Tiet kiem", "$500", false) == "Tiet kiem: $500"
              && BuckRules.PhoneRow("Gui tien", "Chuyen cho ...", true) == "Gui tien"
              && BuckRules.PhoneRow(new string('a', 60), "", true).Length == BuckRules.PhoneRowMax,
              "iFruit: dong app gon, tieu de, cat chu dai");
    }
}
