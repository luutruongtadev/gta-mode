using System;
using System.Linq;
using XeOm;

// Test luật xe ôm công nghệ.
internal static class XeOmTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("XeOm (xe om cong nghe):");
        check(XeOmRules.Fare(JobKind.Ride, 2f, 14) == 39, "cho khach 2km gio thuong: $15 + 2 x $12 = $39");
        check(XeOmRules.Fare(JobKind.Ride, 2f, 8) == 59, "gio cao diem sang x1.5: $59");
        check(XeOmRules.Fare(JobKind.Food, 3f, 12) == 52, "giao do an 3km buoi trua x1.3: $52");
        check(XeOmRules.Fare(JobKind.Ride, -1f, 14) == 15, "quang duong am khong lam sai gia");

        check(XeOmRules.Rating(0, 0, 0) == 5, "lai can than, dung gio: 5 sao");
        check(XeOmRules.Rating(1, 0, 0) == 4 && XeOmRules.Rating(2, 15, 0) <= 2, "va cham / chay au bi tru sao");
        check(XeOmRules.Rating(10, 100, 9999) == 1, "te nhat van la 1 sao (khong am)");
        check(XeOmRules.Rating(0, 0, 30) == 5 && XeOmRules.Rating(0, 0, 150) == 3 && XeOmRules.Rating(0, 0, 600) == 3, "an han 30s; tre 2.5 phut con 3 sao; tre lau nhat tru 2 sao");

        check(XeOmRules.Tip(5, 100) == 20 && XeOmRules.Tip(4, 100) == 5 && XeOmRules.Tip(3, 100) == 0, "tien boa: 5 sao 20%, 4 sao 5%, duoi 4 sao khong");
        check(XeOmRules.AllowedSeconds(2f) == 240, "2km duoc 4 phut (40km/h + 60s)");

        var rng = new Random(3);
        double rush = Enumerable.Range(0, 2000).Average(_ => XeOmRules.RequestIntervalMs(8, 4.8f, rng));
        double normal = Enumerable.Range(0, 2000).Average(_ => XeOmRules.RequestIntervalMs(14, 4.8f, rng));
        double bad = Enumerable.Range(0, 2000).Average(_ => XeOmRules.RequestIntervalMs(14, 2.5f, rng));
        check(rush < normal && bad > normal, "gio cao diem nhieu cuoc hon; danh gia thap it cuoc hon");
        check(XeOmRules.Average(0, 0) == 0f && Math.Abs(XeOmRules.Average(47, 10) - 4.7f) < 0.001f, "sao trung binh");
    }
}
