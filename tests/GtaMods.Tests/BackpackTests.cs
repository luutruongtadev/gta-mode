using System;
using System.Collections.Generic;
using Backpack;

// Test túi đeo (mod Backpack): sức chứa, đổi / tháo túi khi đang mang nặng, lưu / đọc.
internal static class BackpackTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine();
        Console.WriteLine("Backpack (tui deo):");
        check(BagRules.Bonus(0) == 0 && BagRules.Bonus(1) < BagRules.Bonus(2) && BagRules.Bonus(2) < BagRules.Bonus(3), "tui cang to cang chua nhieu, khong deo = +0 kg");

        check(BagRules.CanSwitch(40f, 30f, 2, out float cap) && cap == 45f, "dang mang 40 kg: deo balo (30 + 15 = 45 kg) duoc");
        check(!BagRules.CanSwitch(40f, 30f, 0, out float cap0) && cap0 == 30f, "dang mang 40 kg: khong thao tui duoc (chi con 30 kg)");
        check(!BagRules.CanSwitch(40f, 30f, 1, out _), "dang mang 40 kg: khong doi sang tui nho 38 kg duoc");

        var owned = new HashSet<int>();
        BagRules.Parse(BagRules.Serialize(new HashSet<int> { 1, 3 }, 3), owned, out int worn);
        check(owned.Count == 2 && owned.Contains(3) && worn == 3, "luu / doc tui da mua va tui dang deo");
        BagRules.Parse("owned=2,99,abc;worn=3", owned, out worn);
        check(owned.Count == 1 && owned.Contains(2) && worn == 0, "du lieu hong: bo tui khong ton tai, khong deo tui chua mua");
    }
}
