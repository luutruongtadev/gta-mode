using System;
using System.Linq;
using BankRobbery;
using Pets;

// Test luật cướp ngân hàng và thú cưng.
internal static class BankPetTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("BankRobbery (luat cuop ngan hang):");
        var banks = BankRules.Defaults();
        check(banks.Length == 6 && banks.Select(b => b.Id).Distinct().Count() == 6, "6 chi nhanh Fleeca, ma khong trung");

        float c = 100f;
        for (int i = 0; i < 100; i++) c = BankRules.ControlStep(c, false, 0.1f); // 10 giây không chĩa súng
        check(Math.Abs(c - 50f) < 0.01f, "khong chia sung 10 giay: kiem soat 100 -> 50");
        for (int i = 0; i < 300; i++) c = BankRules.ControlStep(c, false, 0.1f);
        check(c == 0f, "kiem soat khong am");
        for (int i = 0; i < 300; i++) c = BankRules.ControlStep(c, true, 0.1f);
        check(c == 100f, "chia sung lai: kiem soat hoi ve toi da 100");
        check(BankRules.PanicChancePerSec(60f) == 0 && BankRules.PanicChancePerSec(0f) > 0.2, "kiem soat cao: khong ai bo chay; mat kiem soat: de bi bao dong");

        check(!BankRules.DrillTriggersAlarm(14.9f) && BankRules.DrillTriggersAlarm(15f), "khoan ket qua 15 giay thi bao dong");
        check(BankRules.CooldownOver(-1, 100) && !BankRules.CooldownOver(100, 102) && BankRules.CooldownOver(100, 103), "moi chi nhanh 3 ngay moi cuop lai");
        check(BankRules.AlarmStars(false) == 3 && BankRules.AlarmStars(true) == 4, "bao dong: tien quay 3 sao, dung ket 4 sao");

        var rng = new Random(1);
        bool ranges = Enumerable.Range(0, 1000).All(_ =>
        {
            int counter = BankRules.CounterCash(rng), bag = BankRules.VaultBagValue(rng), n = BankRules.VaultBagCount(rng);
            return counter >= 8000 && counter <= 15000 && bag >= 15000 && bag <= 30000 && n >= 4 && n <= 6;
        });
        check(ranges, "tien quay $8k-15k, moi tui ket $15k-30k, 4-6 tui");
        check(BankRules.BagKg * 6 > 20f, "6 tui tien du nang (>20kg) de phai tinh toan cho mang / cop xe");

        Console.WriteLine("Pets (thu cung):");
        var p = new Pet { Affection = 50, Hunger = 20 };
        PetSim.DayStep(p); PetSim.DayStep(p);
        check(p.Hunger == 90 && p.Affection == 43, "2 ngay khong an: doi 90, bot than thiet");
        PetSim.Feed(p, 3f);
        check(p.Hunger == 30 && p.Affection == 48, "cho an 3kg thit: het doi, tang than");
        for (int i = 0; i < 100; i++) { PetSim.DayStep(p); PetSim.Petting(p); }
        check(p.Hunger >= 0 && p.Hunger <= 100 && p.Affection >= 0 && p.Affection <= 100, "chi so luon trong 0..100");

        var loyal = new Pet { Affection = 100, Hunger = 0 };
        var hungry = new Pet { Affection = 10, Hunger = 95 };
        check(PetSim.ObeyChance(loyal) >= 0.99 && PetSim.ObeyChance(hungry) <= 0.36, "than thiet thi nghe loi, doi + lanh nhat thi buong");

        var pet = new Pet { Name = "Lu|cky %1", Model = "a_c_husky", Affection = 77, Hunger = 12, Dead = true, LastDay = 9000, Mode = PetMode.Stay };
        var back = PetSim.Parse(PetSim.Serialize(pet));
        check(back.Name == pet.Name && back.Model == "a_c_husky" && back.Affection == 77 && back.Hunger == 12 && back.Dead && back.LastDay == 9000 && back.Mode == PetMode.Stay,
              "luu / doc ho so thu cung giong het");
        check(PetSim.Parse("") == null && PetSim.Parse("rac") == null, "du lieu hong khong loi");
        check(!PetSim.DogModels.Contains("a_c_chop"), "khong cho nhan nuoi Chop (cho cot truyen)");
    }
}
