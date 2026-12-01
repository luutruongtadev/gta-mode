using System;
using System.Collections.Generic;
using Social;

// Test mạng xã hội kiểu GTA 6: chấm điểm clip tự quay, livestream, fan, lưu vị trí clip.
internal static class SocialMediaTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine("Social GTA6 (clip, live, fan):");

        var boring = new ClipScore { Seconds = 20 };
        check(ClipRules.Intensity(boring) == 1, "clip di bo binh thuong: do hot 1");
        check(ClipRules.Intensity(new ClipScore { Seconds = 3, Points = 500 }) == 0, "clip duoi 5 giay bi bo");

        var chase = new ClipScore { Seconds = 25 };
        for (int i = 0; i < 20; i++) { ClipRules.Add(chase, Moment.Wanted, 3); ClipRules.Add(chase, Moment.Speed, 190); }
        ClipRules.Add(chase, Moment.Air, 3.2f);
        check(ClipRules.Intensity(chase) >= 4, $"truy duoi 3 sao + toc do + bay xe: clip rat hot ({ClipRules.Intensity(chase)}/5)");
        check(ClipRules.SelfIncriminating(chase, true) && !ClipRules.SelfIncriminating(chase, false), "clip co canh sat + lo mat = tu to minh");

        var lm = new ClipScore { Seconds = 10 };
        float a = ClipRules.Add(lm, Moment.Landmark, 0), b = ClipRules.Add(lm, Moment.Landmark, 0);
        check(a > 0 && b == 0, "view dep chi tinh mot lan moi clip");
        check(ClipRules.Add(lm, Moment.Speed, 100) == 0 && ClipRules.Add(lm, Moment.Air, 0.5f) == 0, "di cham / nhay thap khong duoc diem");

        var longDull = new ClipScore { Seconds = 60, Points = 40 };
        var shortFun = new ClipScore { Seconds = 20, Points = 40 };
        check(ClipRules.Intensity(longDull) <= ClipRules.Intensity(shortFun), "clip dai le the bi cham diem thap hon");

        string cap = ClipRules.Caption(chase, "Vinewood");
        check(cap.Contains("#truyduoi") && cap.Contains("#stunt") && cap.Contains("Bay 3.2s"), "caption tu sinh theo noi dung clip: " + cap);

        check(ClipRules.FilmerBoost(1) == 1.0 && ClipRules.FilmerBoost(3) > 1.5 && ClipRules.FilmerBoost(10) == 2.0, "nhieu nguoi quay -> lan nhanh hon, toi da x2");
        var one = new Post { Kind = PostKind.Viral, Intensity = 3, Filmers = 1 };
        var three = new Post { Kind = PostKind.Viral, Intensity = 3, Filmers = 3 };
        SocialSim.Grow(one, 300, 0, new Random(2));
        SocialSim.Grow(three, 300, 0, new Random(2));
        check(three.Views > one.Views * 1.4, "clip 3 goc quay duoc xem nhieu hon clip 1 nguoi quay");

        // Livestream
        check(LiveRules.TargetViewers(10_000, 1f) > LiveRules.TargetViewers(10_000, 0f) * 5, "live hype cao: nguoi xem gap nhieu lan luc chan");
        check(LiveRules.TargetViewers(100_000, 0.5f) > LiveRules.TargetViewers(100, 0.5f) * 20, "nhieu nguoi theo doi thi live dong nguoi xem");
        float h = 1f;
        for (int i = 0; i < 60; i++) h = LiveRules.StepHype(h, 1f, 0f);
        check(h < 0.12f, "dung yen 1 phut: hype nguoi het, nguoi xem chan");
        check(LiveRules.StepHype(0f, 0f, 100f) == 1f, "hype toi da 1");
        var rng = new Random(3);
        int v = 10;
        for (int i = 0; i < 60; i++) v = LiveRules.StepViewers(v, 1000, 1f, rng);
        check(v > 800 && v < 1200, $"nguoi xem tang dan ve muc tieu ({v})");
        check(LiveRules.DonateChance(0, 1f, 2f) == 0 && LiveRules.DonateChance(5000, 1f, 2f) > LiveRules.DonateChance(100, 1f, 2f), "khong ai xem thi khong ai donate");
        check(LiveRules.FollowersGained(1000, 10) == 80 && LiveRules.FollowersGained(1000, 1) < 80, "live lau hon thi them nhieu nguoi theo doi");

        // Chat / bình luận
        bool wantedLine = false;
        for (int i = 0; i < 200 && !wantedLine; i++)
            wantedLine = Array.IndexOf(new[] { "canh sat kia!!!", "chay di", "tat live di ong", "lam vay co bi bat khong", "chac chet roi", "dang live ma bi duoi kkk" },
                                       ChatRules.Line(ChatCtx.Wanted, rng)) >= 0;
        check(wantedLine, "chat phan ung khi bi canh sat duoi");
        var p = new Post { Author = "x", Text = "abc", Kind = PostKind.Viral, AboutPlayer = true };
        List<string> c1 = ChatRules.Comments(p, 3), c2 = ChatRules.Comments(p, 3);
        check(c1.Count == 3 && c1[0] == c2[0] && c1[2] == c2[2], "binh luan on dinh theo bai (xem lai khong doi)");

        // Fan / người nhận ra
        check(FanRules.FanChance(1999) == 0 && FanRules.FanChance(20_000) > FanRules.FanChance(3000) && FanRules.FanChance(100_000_000) <= 0.35, "fan: tu 2k nguoi theo doi, toi da 35%");
        check(FanRules.SnitchChance(49, false) == 0 && FanRules.SnitchChance(90, true) == 0 && FanRules.SnitchChance(90, false) > 0, "nguoi la goi canh sat: tai tieng tu 50, deo mat na thi khong ai nhan ra");

        // Lưu vị trí clip (và đọc được bản lưu cũ)
        var feed = new List<Post> { new Post { Author = "a", Text = "t", Kind = PostKind.Viral, X = -622.3f, Y = -231f, Z = 38.1f, Filmers = 2 } };
        Post back = SocialSim.Parse(SocialSim.Serialize(feed))[0];
        check(back.HasPlace && Math.Abs(back.X + 622.3f) < 0.06f && back.Filmers == 2, "luu / doc vi tri clip + so nguoi quay");
        Post old = SocialSim.Parse("a~t~1~2~100~5~10~0")[0];
        check(!old.HasPlace && old.Views == 100, "doc duoc ban luu cu (khong co vi tri)");
    }
}
