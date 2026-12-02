using System;
using VehicleTheft;

// Test trộm xe kiểu GTA 6 (VehicleTheft): mức bảo mật, giá bán lại, mini-game Slim Jim.
internal static class TheftTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("Trom xe kieu GTA 6 (VehicleTheft):");
        check(TheftRules.TierOf(TheftRules.ClassSuper, 10_000) == Tier.Luxury
              && TheftRules.TierOf(TheftRules.ClassSports, 20_000) == Tier.Mid
              && TheftRules.TierOf(TheftRules.ClassCompacts, 18_000) == Tier.Basic
              && TheftRules.TierOf(TheftRules.ClassSedans, 200_000) == Tier.Luxury
              && TheftRules.TierOf(TheftRules.ClassMotorcycles, 500_000) == Tier.Mid, "muc bao mat theo lop xe va gia");
        check(TheftRules.EstimatePrice(TheftRules.ClassSedans, 45f) == 30_000
              && TheftRules.EstimatePrice(TheftRules.ClassSedans, 0f) == 30_000
              && TheftRules.EstimatePrice(TheftRules.ClassSedans, 100f) == 48_000
              && TheftRules.EstimatePrice(TheftRules.ClassSedans, 10f) == 18_000, "gia uoc tinh: theo toc do, gioi han he so");
        check(TheftRules.LockChance(Tier.Luxury) > TheftRules.LockChance(Tier.Mid) && TheftRules.LockChance(Tier.Mid) > TheftRules.LockChance(Tier.Basic)
              && TheftRules.TrackerChance(Tier.Basic) == 0 && TheftRules.AlarmChance(Tier.Luxury) > TheftRules.AlarmChance(Tier.Basic),
              "xe xin hay khoa, bao dong, dinh vi hon");
        check(!TheftRules.SlimJimWorks(Tier.Luxury) && TheftRules.SlimJimWorks(Tier.Mid) && TheftRules.SlimJimHits(Tier.Mid) > TheftRules.SlimJimHits(Tier.Basic)
              && TheftRules.CopierMs(Tier.Luxury) > TheftRules.CopierMs(Tier.Basic), "Slim Jim vo dung voi xe sang, may sao chep lau hon");
        check(TheftRules.Resale(100_000, Tier.Mid) == 10_000 && TheftRules.Resale(-5, Tier.Basic) == 0, "gia ban lai");
        check(Math.Abs(TheftRules.CursorPos(0, 1f)) < 0.001f && Math.Abs(TheftRules.CursorPos(500, 1f) - 0.5f) < 0.001f
              && Math.Abs(TheftRules.CursorPos(1500, 1f) - 0.5f) < 0.001f && Math.Abs(TheftRules.CursorPos(2000, 1f)) < 0.001f
              && TheftRules.CursorPos(-50, 1f) == 0f, "mini-game: vach chay qua lai 0..1");
        float w = TheftRules.ZoneWidth(0.22f, Tier.Basic);
        check(Math.Abs(w - 0.22f) < 0.001f && TheftRules.ZoneWidth(0.22f, Tier.Mid) < w && TheftRules.ZoneWidth(0.01f, Tier.Mid) >= 0.05f,
              "mini-game: vung xanh hep dan theo muc bao mat");
        float c0 = TheftRules.ZoneCenter(0, w), c1 = TheftRules.ZoneCenter(1, w);
        check(Math.Abs(c0 - w / 2f) < 0.001f && Math.Abs(c1 - (1f - w / 2f)) < 0.001f
              && TheftRules.InZone(c0, c0, w) && TheftRules.InZone(c0 + w / 2f, c0, w) && !TheftRules.InZone(c0 + w, c0, w),
              "mini-game: vung xanh nam trong thanh, kiem tra trung");
    }
}
