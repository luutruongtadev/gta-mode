using System;
using System.Linq;
using Business;

// Test kinh tế thành phố & chiến lược kinh doanh (mod Business, Economy.cs).
internal static class BusinessEconomyTests
{
    private static Action<bool, string> _check;

    public static void Run(Action<bool, string> check)
    {
        _check = check;
        Console.WriteLine();
        Console.WriteLine("Business (kinh te & chien luoc):");

        // Chu kỳ / sự kiện: xác định theo ngày, có đủ loại
        bool sameCycle = Enumerable.Range(0, 14).All(i => CityEconomy.Cycle(28 + i) == CityEconomy.Cycle(28));
        var cycles = Enumerable.Range(0, 200).Select(w => CityEconomy.Cycle(w * 14)).ToList();
        check(sameCycle && cycles.Contains(CycleKind.Boom) && cycles.Contains(CycleKind.Recession) && cycles.Count(c => c == CycleKind.Normal) > 60,
              "chu ky kinh te co dinh 2 tuan, du 3 loai, binh thuong chiem nhieu nhat");
        var events = Enumerable.Range(0, 300).Select(w => CityEconomy.EventOf(w * 7)).ToList();
        check(Enum.GetValues(typeof(WeekEvent)).Cast<WeekEvent>().All(events.Contains) && events.Count(e => e == WeekEvent.None) > 100,
              "du 6 loai su kien tuan, khoang mot nua so tuan khong co su kien");

        // Định vị: cao cấp hợp khu giàu đông khách, thua ở khu nghèo
        double Profit(BizType t, int demand, bool poor, int tier, int rep, int days = 60, int staff = 2, int wage = 1, int perks = 0, Market m = null, bool manager = false)
        {
            var d = new SiteDef { Id = "x", Name = "X", Type = t, BaseDemand = demand, PoorArea = poor, Price = 200000 };
            var s = new BizState { Stock = 500, Staff = staff, PriceLevel = 1, Tier = tier, Reputation = rep, Wage = wage, Perks = perks, Manager = manager };
            var rng = new Random(42);
            for (int day = 0; day < days; day++) Sim.SimulateDay(d, s, day, day % 7, rng, m);
            return s.TotalProfit / (double)days;
        }
        double richStd = Profit(BizType.Store, 260, false, 1, 80, staff: 1), richPrem = Profit(BizType.Store, 260, false, 2, 80, staff: 1);
        double poorStd = Profit(BizType.Store, 160, true, 1, 60), poorPrem = Profit(BizType.Store, 160, true, 2, 60);
        check(richPrem > richStd, $"khu giau, qua tai: cao cap lai hon (${richPrem:0} > ${richStd:0}/ngay)");
        check(poorPrem < poorStd, $"khu ngheo: cao cap lo hon tieu chuan (${poorPrem:0} < ${poorStd:0}/ngay)");

        // Lương thấp -> tinh thần giảm -> đình công
        var site = new SiteDef { Id = "s", Name = "S", Type = BizType.Store, BaseDemand = 160, Price = 200000 };
        var low = new BizState { Stock = 500, Staff = 2, Wage = 0 };
        var rl = new Random(3); bool strike = false;
        for (int day = 0; day < 40; day++) strike |= Sim.SimulateDay(site, low, day, day % 7, rl).Strike;
        var high = new BizState { Stock = 500, Staff = 2, Wage = 2 };
        for (int day = 0; day < 20; day++) Sim.SimulateDay(site, high, day, day % 7, rl);
        check(strike && high.Morale >= 95, "luong thap -> dinh cong; luong cao -> tinh than cao");

        // Hàng hư: nhà hàng không kho lạnh mất hàng, có kho lạnh thì không
        var rest = new SiteDef { Id = "r", Name = "R", Type = BizType.Restaurant, BaseDemand = 10, Price = 300000 };
        var noCold = new BizState { Stock = 1000, Staff = 1, AutoRestock = false };
        var cold = new BizState { Stock = 1000, Staff = 1, AutoRestock = false, Perks = (int)Perk.Cold };
        var rr = new Random(5);
        int spoiled = Sim.SimulateDay(rest, noCold, 1, 1, rr).Spoiled, spoiledCold = Sim.SimulateDay(rest, cold, 1, 1, rr).Spoiled;
        check(spoiled > 30 && spoiledCold == 0, "nguyen lieu hu 5%/ngay neu khong co kho lanh");

        // Mở rộng quầy: +30% sức phục vụ; thiết bị hỏng: còn một nửa
        var cap = new BizState { Staff = 2 };
        int baseCap = Sim.ServiceCapacity(site, cap);
        cap.Perks = (int)Perk.Expand; int exp = Sim.ServiceCapacity(site, cap);
        cap.Perks = 0; cap.Broken = true; int broken = Sim.ServiceCapacity(site, cap);
        check(exp == (int)(baseCap * 1.3f) && broken == baseCap / 2, "mo rong +30% suc phuc vu, thiet bi hong con 1/2");

        // Thuế: khai thật 10%; khai gian trung bình không lời (phạt gấp 3 + mất danh tiếng)
        double honest = 0, evade = 0; int audits = 0;
        var rt = new Random(9);
        for (int w = 0; w < 2000; w++)
        {
            var h = new BizState { WeekProfit = 10000 }; var e = new BizState { WeekProfit = 10000, TaxEvade = true };
            var m = new Market { TaxDay = true };
            var rh = Sim.SimulateDay(new SiteDef { Type = BizType.ChopShop, Price = 1 }, h, 7, 0, rt, m);
            var re = Sim.SimulateDay(new SiteDef { Type = BizType.ChopShop, Price = 1 }, e, 7, 0, rt, m);
            honest += rh.Tax; evade += re.Tax + e.AuditFine; if (re.Audited) audits++;
        }
        check(Math.Abs(honest / 2000 - 1000) < 60, $"thue khai that 10% loi nhuan tuan (~${honest / 2000:0})");
        check(evade >= honest * 0.98 && audits > 500 && audits < 900, $"khai gian: bi thanh tra ~35% ({audits}/2000), trung binh khong re hon");

        // Đối thủ làm giảm khách; hạ giá thì đỡ hơn
        var rv = new BizState { Reputation = 60 };
        float before = Sim.ExpectedDemand(site, rv, 1, 2, null);
        rv.RivalDays = 5;
        float after = Sim.ExpectedDemand(site, rv, 1, 2, null), cheap = Sim.ExpectedDemand(site, rv, 0, 2, null) / Rules.ByType[BizType.Store].PriceDemand[0];
        check(after < before * 0.8f && cheap > after, "doi thu lam giam khach 25%, ha gia chi con giam 10%");

        // Hai cơ sở cùng ngành gần nhau chia khách; chu kỳ suy thoái giảm khách
        float alone = Sim.ExpectedDemand(site, new BizState(), 1, 2, new Market());
        float near = Sim.ExpectedDemand(site, new BizState(), 1, 2, new Market { SameTypeNearby = 1 });
        float rec = Sim.ExpectedDemand(site, new BizState(), 1, 2, new Market { Cycle = CycleKind.Recession });
        check(near < alone && rec < alone, "co so cung nganh gan nhau chia khach; suy thoai giam khach");

        // Quảng cáo
        var ad = new BizState { AdDays = 3, AdBoost = 25 };
        check(Math.Abs(Sim.ExpectedDemand(site, ad, 1, 2, null) / Sim.ExpectedDemand(site, new BizState(), 1, 2, null) - 1.25f) < 0.01f, "quang cao +25% khach");

        // Vay & bảo hiểm
        var loanSite = new SiteDef { Type = BizType.ChopShop, Price = 200000 };
        var loan = new BizState { Loan = 100000, Safe = 1000000 };
        int costs = Sim.SimulateDay(loanSite, loan, 1, 1, new Random(1)).Costs;
        check(costs >= Finance.LoanInterest(100000) && Finance.LoanInterest(100000) == 200 && Finance.MaxLoan(loanSite) == 120000, "lai vay 0.2%/ngay, vay toi da 60% gia tri");
        var ins = new BizState { Insured = true, Claim = 4000 };
        int safeBefore = ins.Safe;
        var ri = Sim.SimulateDay(loanSite, ins, 1, 1, new Random(1));
        check(ins.Claim == 0 && ins.Safe >= safeBefore + 4000 - ri.Costs - ri.Loss, "bao hiem tra tien vao ket hom sau");

        // Quản lý: tự chọn giá, không lỗ hơn tự làm quá tiền lương quản lý
        double self = Profit(BizType.Store, 200, false, 1, 70), managed = Profit(BizType.Store, 200, false, 1, 70, manager: true);
        check(managed > self - Strategy.ManagerWage - 300, $"quan ly tu chon gia (tu lam ${self:0}, quan ly ${managed:0}/ngay)");

        // 365 ngày với thị trường đầy đủ: không vượt giới hạn, có lịch sử 7 ngày
        bool ok = true;
        foreach (BizType t in new[] { BizType.Store, BizType.Restaurant, BizType.Bar })
        {
            var d = new SiteDef { Id = "z", Name = "Z", Type = t, BaseDemand = 200, Price = 300000 };
            var s = new BizState { Stock = 500, Staff = 2, Wage = 0, Tier = 2, TaxEvade = true, Insured = true, Loan = 50000 };
            var rg = new Random(11);
            for (int day = 0; day < 365; day++)
            {
                var m = new Market { Cycle = CityEconomy.Cycle(day), Event = CityEconomy.EventOf(day), TaxDay = day % 7 == 0 };
                Sim.SimulateDay(d, s, day, day % 7, rg, m);
                if (s.Reputation < 0 || s.Reputation > 100 || s.Morale < 0 || s.Morale > 100 || s.Condition < 0 || s.Stock < 0 || s.History.Count > 7) ok = false;
            }
        }
        check(ok, "365 ngay thi truong day du: chi so trong gioi han");

        // Lưu / đọc các trường mới
        var full = new BizState { Tier = 2, Wage = 0, Morale = 12, Condition = 33, Broken = true, Insured = true, TaxEvade = true, Manager = true,
            Loan = 50000, LoanLate = 2, WeekProfit = -300, Perks = 21, RivalDays = 7, RivalId = 3, AdDays = 4, AdBoost = 40, AdKind = 2,
            StrikeDays = 1, AuditFine = 9000, AuditDays = 2, Claim = 1234, DeliveryDue = true, RobberyDue = 1 };
        full.History.AddRange(new[] { 100, -50, 3000 });
        var back = BizCodec.Parse("x", BizCodec.Serialize(full));
        check(back.Tier == 2 && back.Wage == 0 && back.Morale == 12 && back.Condition == 33 && back.Broken && back.Insured && back.TaxEvade && back.Manager
              && back.Loan == 50000 && back.LoanLate == 2 && back.WeekProfit == -300 && back.Perks == 21 && back.RivalDays == 7 && back.RivalId == 3
              && back.AdDays == 4 && back.AdBoost == 40 && back.AdKind == 2 && back.StrikeDays == 1 && back.AuditFine == 9000 && back.AuditDays == 2
              && back.Claim == 1234 && back.DeliveryDue && back.RobberyDue == 1 && back.History.SequenceEqual(new[] { 100, -50, 3000 }),
              "luu / doc day du cac chi so kinh te moi");
        var old = BizCodec.Parse("x", "stock=10;staff=1");
        check(old.Tier == 1 && old.Wage == 1 && old.Morale == 70 && old.Condition == 100 && !old.Manager, "file luu cu: chi so moi bat dau trung tinh");
    }
}
