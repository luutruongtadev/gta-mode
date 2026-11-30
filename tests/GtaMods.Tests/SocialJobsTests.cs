using System;
using System.Collections.Generic;
using System.Linq;
using Jobs;
using Social;

// Test mạng xã hội và phi vụ ngẫu nhiên.
internal static class SocialJobsTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("Social (mang xa hoi):");
        var rng = new Random(5);
        var viral = new Post { Kind = PostKind.Viral, Intensity = 5 };
        var small = new Post { Kind = PostKind.Viral, Intensity = 1 };
        SocialSim.Grow(viral, 600, 0, rng);
        SocialSim.Grow(small, 600, 0, rng);
        check(viral.Views > 100_000 && small.Views < viral.Views / 10, $"clip lon lan truyen manh hon clip nho ({SocialSim.FormatCount(viral.Views)} vs {SocialSim.FormatCount(small.Views)})");

        long day1 = viral.Views;
        SocialSim.Grow(viral, 1440, 0, rng);
        check(viral.Views - day1 < day1 / 5, "bai cu gan nhu dung luot xem (khong tang vo han)");

        var mine0 = new Post { Kind = PostKind.Mine };
        var mine10k = new Post { Kind = PostKind.Mine };
        SocialSim.Grow(mine0, 600, 0, new Random(1));
        SocialSim.Grow(mine10k, 600, 10_000, new Random(1));
        check(mine10k.Views > mine0.Views * 5 && mine10k.Likes > 0, "nhieu nguoi theo doi thi bai dang cua ban duoc xem nhieu hon");

        check(SocialSim.Sponsorship(999) == 0 && SocialSim.Sponsorship(10_000) == 500, "tai tro: duoi 1k khong co, 10k nguoi = $500/ngay");
        check(SocialSim.AddInfamy(0, 5, true) == 25 && SocialSim.AddInfamy(0, 5, false) == 0 && SocialSim.AddInfamy(90, 5, true) == 100,
              "lo mat moi tang tai tieng; toi da 100");
        check(SocialSim.DecayInfamy(10, 5) == 0 && SocialSim.DecayInfamy(50, 2) == 44, "tai tieng nguoi 3 moi ngay, khong am");
        check(Math.Abs(SocialSim.RecognitionFactor(100) - 2f) < 0.001f && SocialSim.RecognitionFactor(-5) == 1f, "tai tieng 100: canh sat nhan ra tu xa gap doi");
        check(SocialSim.FormatCount(1234) == "1.2k" && SocialSim.FormatCount(2_500_000) == "2.5tr" && SocialSim.FormatCount(999) == "999", "hien so luot xem gon");

        var feed = new List<Post>();
        for (int i = 0; i < 40; i++) feed.Add(new Post { Author = "a" + i, Text = "t^~%" + i, Kind = PostKind.Ambient, Views = i * 1000, AgeMinutes = i });
        SocialSim.Trim(feed);
        var back = SocialSim.Parse(SocialSim.Serialize(feed));
        check(feed.Count == SocialSim.MaxPosts && back.Count == feed.Count && back[3].Text == "t^~%3" && back[24].Views == 24000,
              "bang tin gioi han 25 bai; luu / doc giong het (ky tu dac biet)");

        Console.WriteLine("Jobs (phi vu ngau nhien):");
        var r = new Random(9);
        var types = Enumerable.Range(0, 3000).Select(_ => JobRules.PickType(r)).ToList();
        double van = types.Count(t => t == JobType.ArmoredVan) / 3000.0, car = types.Count(t => t == JobType.CarOrder) / 3000.0;
        check(van > 0.25 && van < 0.35 && car > 0.35 && car < 0.45, "ty le phi vu: xe cho tien ~30%, trom xe ~40%, doi no ~30%");
        check(JobRules.CarOrderPay(10000, 1000, 1000) == 10000 && JobRules.CarOrderPay(10000, -100, -500) == 3000, "giao xe: nguyen ven du tien, nat nhat 30%");
        check(!JobRules.DebtorPays(1.5f, 0.9f) && JobRules.DebtorPays(2f, 1f) && JobRules.DebtorPays(0f, 0.5f), "con no tra khi bi chia sung 2 giay hoac bi danh duoi 60% mau");
        check(JobRules.DebtCut(3000) == 1500, "doi no duoc giu 50%");
        bool ranges = Enumerable.Range(0, 500).All(_ =>
        {
            int bags = JobRules.VanBags(r), v = JobRules.VanBagValue(r), d = JobRules.DebtAmount(r), iv = JobRules.OfferIntervalMs(r);
            return bags >= 2 && bags <= 4 && v >= 6000 && v <= 12000 && d >= 1500 && d <= 4000 && iv >= 300_000 && iv < 600_000;
        });
        check(ranges, "xe cho tien 2-4 tui $6k-12k; no $1.5k-4k; loi moi moi 5-10 phut");
    }
}
