using System;
using Focus;

// Test kỹ năng Tập trung (mod Focus): năng lượng, hồi, lên cấp, lưu / đọc.
internal static class FocusTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine();
        Console.WriteLine("Focus (ky nang tap trung):");
        var s = new FocusState();
        float t = 0;
        while (FocusRules.Drain(s, 0.1f)) t += 0.1f;
        check(t > 7.5f && t < 9f, $"cap 1: tap trung duoc ~{t:0.0} giay roi het nang luong");

        FocusRules.Regen(s, 1f, 5f);
        check(s.Energy == 0f, "vua tha phim chua hoi ngay (cho 2 giay)");
        FocusRules.Regen(s, 3f, 5f);
        check(Math.Abs(s.Energy - 30f) < 0.01f, "nghi du lau: hoi 6 nang luong / giay");

        bool up = FocusRules.AddXp(s, 59), up2 = FocusRules.AddXp(s, 1);
        check(!up && up2 && s.Level == 2, "60 XP thi len cap 2");
        FocusRules.AddXp(s, 100000);
        check(s.Level == FocusRules.MaxLevel && FocusRules.MaxEnergy(5) == 200f, "toi da cap 5, nang luong 200");
        check(FocusRules.TimeScale(5) < FocusRules.TimeScale(1) && FocusRules.SenseRadius(5) > FocusRules.SenseRadius(1)
              && FocusRules.MaxMarks(5) > FocusRules.MaxMarks(1) && FocusRules.DrainPerSecond(5) < FocusRules.DrainPerSecond(1),
              "cap cao: cham sau hon, thay xa hon, danh dau nhieu hon, can cham hon");

        var full = new FocusState { Xp = 500, Energy = 77.5f };
        var back = FocusRules.Parse(FocusRules.Serialize(full));
        check(back.Xp == 500 && Math.Abs(back.Energy - 77.5f) < 0.1f && FocusRules.Parse("rac|xx").Xp == 0, "luu / doc cap va nang luong, du lieu hong khong loi");
    }
}
