using System;
using System.Linq;
using Valuables;

// Test đồ quý & chợ đen (mod Valuables): định giá theo nơi bán, đồ nóng, kinh tế, bảng rơi đồ.
internal static class ValuablesTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine();
        Console.WriteLine("Valuables (do quy & cho den):");
        ValuableDef diamond = ValuableRules.ById("val:diamond"), laptop = ValuableRules.ById("val:laptop");
        int day = 0;
        while (ValuableRules.PreciousCycle(day) != 1f) day += 14; // ngày kinh tế bình thường

        int pawn = ValuableRules.Offer(Buyer.Pawn, diamond, 10000, false, day);
        int fence = ValuableRules.Offer(Buyer.Fence, diamond, 10000, false, day);
        int jeweler = ValuableRules.Offer(Buyer.Jeweler, diamond, 10000, false, day);
        check(pawn < fence && fence < jeweler && jeweler == 9000, $"tiem cam do ({pawn}) < tay buon ({fence}) < tiem vang ({jeweler})");
        check(ValuableRules.Offer(Buyer.Jeweler, diamond, 10000, true, day) == 0 && ValuableRules.Offer(Buyer.Jeweler, laptop, 800, false, day) == 0,
              "tiem vang khong nhan do nong, khong nhan laptop");
        check(ValuableRules.Offer(Buyer.Pawn, diamond, 10000, true, day) < pawn && ValuableRules.Offer(Buyer.Fence, diamond, 10000, true, day) > ValuableRules.Offer(Buyer.Pawn, diamond, 10000, true, day),
              "do nong: tiem cam do tra re hon nhieu, tay buon van tra kha");

        int rec = 0;
        while (ValuableRules.PreciousCycle(rec) <= 1f) rec += 14;
        check(ValuableRules.Offer(Buyer.Fence, diamond, 10000, false, rec) > fence && ValuableRules.Offer(Buyer.Fence, laptop, 800, false, rec) == ValuableRules.Offer(Buyer.Fence, laptop, 800, false, day),
              "kinh te suy thoai: vang / kim cuong len gia, laptop khong doi");

        var rng = new Random(1);
        int sting = 0, rip = 0;
        for (int i = 0; i < 10000; i++) { var o = ValuableRules.RollFence(rng); if (o == FenceOutcome.Sting) sting++; else if (o == FenceOutcome.RipOff) rip++; }
        check(sting > 800 && sting < 1200 && rip > 550 && rip < 850, $"tay buon: ~10% canh sat chim ({sting}), ~7% bay cuop ({rip})");

        var r2 = new Random(2);
        double richAvg = Enumerable.Range(0, 2000).Average(_ => ValuableRules.Loot("rich", r2).Sum(id => (ValuableRules.ById(id).Min + ValuableRules.ById(id).Max) / 2.0));
        double poorAvg = Enumerable.Range(0, 2000).Average(_ => ValuableRules.Loot("person", r2).Sum(id => (ValuableRules.ById(id).Min + ValuableRules.ById(id).Max) / 2.0));
        check(richAvg > poorAvg * 3, $"nguoi giau co do gia tri hon nhieu (~${richAvg:0} so voi ~${poorAvg:0})");
        check(Enumerable.Range(0, 200).All(_ => { var v = ValuableRules.Loot("vault", r2); return v.Count >= 1 && v.Contains("val:goldbar"); }), "ket ngan hang luon co thoi vang");
        check(Enumerable.Range(0, 200).All(_ => { int n = ValuableRules.Loot("case", r2).Count; return n >= 2 && n <= 3; }), "moi tu kinh co 2-3 mon trang suc");
        check(ValuableRules.All.All(d => d.Id.StartsWith("val:") && d.Min > 0 && d.Max >= d.Min && d.Weight > 0) && ValuableRules.All.Select(d => d.Id).Distinct().Count() == ValuableRules.All.Length,
              "danh muc do quy hop le, ma khong trung");
        check(Enumerable.Range(0, 500).All(_ => { int v = ValuableRules.RollValue(diamond, r2); return v >= diamond.Min - 10 && v <= diamond.Max; }), "gia tri ngau nhien trong khoang");
    }
}
