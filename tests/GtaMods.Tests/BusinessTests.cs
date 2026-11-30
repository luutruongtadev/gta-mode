using System;
using System.Collections.Generic;
using System.Linq;
using Business;

// Test bộ tính toán kinh doanh (mod Business).
internal static class BusinessTests
{
    private static Action<bool, string> _check;

    public static void Run(Action<bool, string> check)
    {
        _check = check;
        Console.WriteLine("Business (tinh toan kinh doanh):");
        Retail();
        Rental();
        ChopShop();
        CodecAndSites();
    }

    private static SiteDef Site(BizType t, int demand = 150, bool poor = false) =>
        new SiteDef { Id = "x", Name = "X", Type = t, Price = 200000, BaseDemand = demand, PoorArea = poor };

    private static void Retail()
    {
        var rng = new Random(1);
        // Không bán quá tồn kho
        var d = Site(BizType.Store, 1000);
        var s = new BizState { Stock = 50, Staff = 3, AutoRestock = false };
        var r = Sim.SimulateDay(d, s, 10, 2, rng);
        _check(r.Sold == 50 && s.Stock == 0 && r.Stockout, "khong ban qua ton kho, bao het hang");

        // Không bán quá sức phục vụ nhân viên
        s = new BizState { Stock = 1000, Staff = 1, AutoRestock = false, Level = 3 };
        r = Sim.SimulateDay(d, s, 10, 2, new Random(2));
        _check(r.Sold <= Rules.ByType[BizType.Store].StaffCapacity, "khong ban qua suc phuc vu (1 nhan vien = 120 mon)");

        // Chi phí = lương + bảo vệ + duy trì
        s = new BizState { Stock = 0, Staff = 2, Guard = true, AutoRestock = false };
        r = Sim.SimulateDay(Site(BizType.Store, 0), s, 10, 2, new Random(3));
        var t = Rules.ByType[BizType.Store];
        _check(r.Costs == 2 * t.Wage + t.GuardWage + t.Upkeep, "chi phi = luong + bao ve + duy tri");

        // 0 nhân viên = đóng cửa, chỉ tốn phí duy trì
        s = new BizState { Stock = 100, Staff = 0 };
        r = Sim.SimulateDay(d, s, 10, 2, new Random(4));
        _check(r.Sold == 0 && r.Costs == t.Upkeep, "0 nhan vien = dong cua");

        // Bảo vệ giảm khả năng bị cướp còn 1/4 (thống kê 20.000 ngày)
        int robbedNoGuard = 0, robbedGuard = 0;
        var rr = new Random(5);
        for (int i = 0; i < 20000; i++)
        {
            var a = new BizState { Stock = 300, Staff = 1, AutoRestock = false, Safe = 1000 };
            if (Sim.SimulateDay(Site(BizType.Store, 50, true), a, 10, 2, rr).Robbed) robbedNoGuard++;
            var b = new BizState { Stock = 300, Staff = 1, AutoRestock = false, Safe = 1000, Guard = true };
            if (Sim.SimulateDay(Site(BizType.Store, 50, true), b, 10, 2, rr).Robbed) robbedGuard++;
        }
        double ratio = robbedGuard / (double)robbedNoGuard;
        _check(ratio > 0.18 && ratio < 0.32, $"bao ve giam cuop con ~1/4 (do duoc {ratio:0.00})");

        // Danh tiếng luôn trong 0..100 và tiền không bị NaN qua 365 ngày
        foreach (BizType type in new[] { BizType.Store, BizType.Restaurant, BizType.Bar })
        {
            var site = Site(type, 200, true);
            var st = new BizState { Stock = 300, Staff = 2, PriceLevel = 2, Safe = 5000 };
            bool ok = true;
            var rg = new Random(7);
            for (int day = 0; day < 365; day++)
            {
                Sim.SimulateDay(site, st, day, day % 7, rg);
                if (st.Reputation < 0 || st.Reputation > 100 || st.Stock < 0 || st.Stock > Rules.Capacity(site, st)) ok = false;
            }
            _check(ok, $"{type}: 365 ngay - danh tieng 0..100, ton kho hop le");
        }

        // Kinh doanh hợp lý thì có lãi
        var good = new BizState { Stock = 300, Staff = 2, PriceLevel = 1, Safe = 0 };
        var gs = Site(BizType.Store, 160);
        var g = new Random(8);
        for (int day = 0; day < 60; day++) Sim.SimulateDay(gs, good, day, day % 7, g);
        double perDay = good.TotalProfit / 60.0;
        _check(perDay > 1500 && perDay < 8000, $"cua hang van hanh tot lai ~$2k-6k/ngay (do duoc ~${perDay:0}/ngay)");

        // Nhà hàng và bar cũng trong khoảng mục tiêu
        foreach (BizType type in new[] { BizType.Restaurant, BizType.Bar })
        {
            var st = new BizState { Stock = 500, Staff = 2, PriceLevel = 1 };
            var site = Site(type, type == BizType.Bar ? 300 : 150);
            var rg = new Random(9);
            for (int day = 0; day < 60; day++) Sim.SimulateDay(site, st, day, day % 7, rg);
            double pd = st.TotalProfit / 60.0;
            _check(pd > 1500 && pd < 8000, $"{type} van hanh tot lai ~$2k-6k/ngay (do duoc ~${pd:0}/ngay)");
        }

        // Cướp chỉ lấy tiền thu trong ngày, không lấy cả két tích lũy
        var rich = new BizState { Stock = 3000, Staff = 3, AutoRestock = false, Safe = 1000000, Level = 3 };
        DayReport robbed = null;
        var rb = new Random(10);
        for (int i = 0; i < 200 && robbed == null; i++) { var rep = Sim.SimulateDay(Site(BizType.Store, 200, true), rich, 1, 1, rb); if (rep.Robbed) robbed = rep; }
        _check(robbed != null && robbed.Loss <= robbed.Revenue, "bi cuop chi mat tien thu trong ngay, ket tich luy an toan");

        // Đặt hàng không vượt sức chứa kho
        var full = new BizState { Stock = Rules.Capacity(d, new BizState()) - 20, Pending = 10, Level = 1 };
        Sim.Order(d, full, 500, 3, out int ordered);
        _check(ordered == 10, "dat hang khong vuot suc chua kho");

        // Chỉ số giá theo tuần trong 0.85..1.2 và giống nhau trong cùng tuần
        bool idx = Enumerable.Range(0, 700).All(n => Rules.PriceIndex(n) >= 0.85f && Rules.PriceIndex(n) <= 1.2f)
                   && Rules.PriceIndex(14) == Rules.PriceIndex(20);
        _check(idx, "chi so gia si theo tuan 0.85..1.20, co dinh trong tuan");
    }

    private static void Rental()
    {
        var d = Site(BizType.Rental, 6);
        var s = new BizState { PriceLevel = 1, Reputation = 70 };
        var rng = new Random(11);
        for (int day = 0; day < 120; day++) Sim.SimulateDay(d, s, day, day % 7, rng);
        int occupied = s.Tenants.Count(t => !t.Applicant), applicants = s.Tenants.Count(t => t.Applicant);
        _check(occupied + applicants <= Rules.Capacity(d, s) && applicants <= 2, "cho thue: khong vuot so can, toi da 2 nguoi cho duyet");
        _check(s.Tenants.All(t => t.Mood >= 0 && t.Mood <= 100 && t.Debt >= 0), "cho thue: tam trang 0..100, no >= 0");

        // Người thuê đã duyệt trả tiền mỗi tuần
        s = new BizState();
        s.Tenants.Add(new Tenant { Name = "A", Model = "m", Rent = 1000, Reliability = 100, Mood = 100 });
        int revenue = 0;
        var r2 = new Random(12);
        for (int day = 0; day < 14; day++) revenue += Sim.SimulateDay(Site(BizType.Rental, 1), s, day, day % 7, r2).Revenue;
        _check(revenue == 2000, "nguoi thue uy tin tra du 2 tuan");

        // Nợ 3 tuần thì bỏ đi
        s = new BizState();
        s.Tenants.Add(new Tenant { Name = "B", Model = "m", Rent = 1000, Reliability = 0, Mood = 50 });
        var r3 = new Random(13);
        for (int day = 0; day < 21; day++) Sim.SimulateDay(Site(BizType.Rental, 1), s, day, day % 7, r3);
        _check(s.Tenants.All(t => t.Name != "B"), "nguoi thue no 3 tuan thi bo di");
    }

    private static void ChopShop()
    {
        int q1 = Sim.QuoteCar(10000, 1000, 1000, false, true);
        int q2 = Sim.QuoteCar(10000, 1000, 1000, true, true);
        int q3 = Sim.QuoteCar(10000, 1000, 1000, false, false);
        int q4 = Sim.QuoteCar(10000, -500, -4000, false, true);
        _check(q1 == 10000 && q2 == 15000 && q3 == 6000 && q4 == 2000, "xuong xe: gia theo tinh trang, don dat hang +50%, chua mua xuong -40%");

        var d = Site(BizType.ChopShop, 0);
        var s = new BizState { Heat = 100, Safe = 10000 };
        bool raided = false;
        var rng = new Random(21);
        for (int day = 0; day < 10 && !raided; day++) raided = Sim.SimulateDay(d, s, day, 1, rng).Raid;
        _check(raided && s.ClosedDays > 0 && s.Heat <= 20, "xuong qua nong thi bi dot kich, dong cua, ha nhiet");
        _check(s.Contracts.Split('|').Distinct().Count() == 3, "moi ngay 3 don dat hang khac nhau");
    }

    private static void CodecAndSites()
    {
        var s = new BizState { Stock = 123, Pending = 45, Level = 2, PriceLevel = 0, Staff = 3, Guard = true, AutoRestock = false,
                               Reputation = 77, Safe = -500, ClosedDays = 2, Heat = 61, Upgrades = 25000, TotalProfit = 9876543210L,
                               Contracts = "sultan|adder|kuruma" };
        s.Tenants.Add(new Tenant { Name = "Tony; = ^~ %x", Model = "a_m_y_business_01", Rent = 1250, Reliability = 40, Mood = 33, Debt = 2500, Days = 15, Repair = true, RepairDays = 2 });
        s.Tenants.Add(new Tenant { Name = "Ung vien", Model = "a_f_y_hipster_02", Rent = 900, Reliability = 90, Applicant = true });
        var p = BizCodec.Parse("x", BizCodec.Serialize(s));
        bool same = p.Stock == 123 && p.Pending == 45 && p.Level == 2 && p.PriceLevel == 0 && p.Staff == 3 && p.Guard && !p.AutoRestock
                    && p.Reputation == 77 && p.Safe == -500 && p.ClosedDays == 2 && p.Heat == 61 && p.Upgrades == 25000
                    && p.TotalProfit == 9876543210L && p.Contracts == "sultan|adder|kuruma" && p.Tenants.Count == 2
                    && p.Tenants[0].Name == "Tony; = ^~ %x" && p.Tenants[0].Debt == 2500 && p.Tenants[0].Repair && p.Tenants[1].Applicant;
        _check(same, "luu / doc trang thai co so giong het (ke ca ten co ky tu dac biet)");
        _check(BizCodec.Parse("x", "rep=999;staff=-4;lvl=9;rac").Reputation == 100, "du lieu hong bi gioi han, khong loi");

        var sites = Sites.Defaults();
        _check(sites.Select(x => x.Id).Distinct().Count() == sites.Count, "ma co so khong trung");
        _check(sites.Count(x => x.Type == BizType.Store) == 19 && sites.All(x => x.Price > 0), "du 19 cua hang, co gia mua");
    }
}
