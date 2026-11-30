using System;
using System.Collections.Generic;
using System.Linq;
using Business;

// Test chuỗi cung ứng (mod Business, Supply.cs): bảo toàn hàng hóa, sản xuất, giá thị trường, tuyến xe, hợp đồng, lưu / đọc.
internal static class SupplyTests
{
    public static void Run(Action<bool, string> check)
    {
        Console.WriteLine();
        Console.WriteLine("Business (chuoi cung ung):");

        // Kho hàng: lấy không âm, bảo toàn
        var st = new GoodsStore();
        st.Add(Good.Beef, 100);
        float got = st.Take(Good.Beef, 150);
        check(got == 100 && st[Good.Beef] == 0 && st.Take(Good.Beef, 5) == 0, "kho hang: lay toi da so dang co, khong am");

        // Hư hỏng: hàng tươi hư, kho lạnh hư ít, lúa mì không hư
        var a = new GoodsStore(); a.Add(Good.Veg, 1000); a.Add(Good.Wheat, 1000); a.Spoil(false);
        var b = new GoodsStore(); b.Add(Good.Veg, 1000); b.Spoil(true);
        check(Math.Abs(a[Good.Veg] - 900) < 0.1f && a[Good.Wheat] == 1000 && Math.Abs(b[Good.Veg] - 980) < 0.1f, "rau hu 10%/ngay, kho lanh con 2%, lua mi khong hu");

        // Nông trại: thu hoạch theo vụ
        var farm = new SiteDef { Id = "f", Name = "F", Type = BizType.Farm, Price = 300000 };
        var fs = new BizState { Staff = 1, CropPlan = "VW" };
        var rng = new Random(1);
        float veg = 0, wheat = 0;
        for (int day = 0; day < 12; day++)
        {
            Sim.SimulateDay(farm, fs, day, day % 7, rng, new Market { Prices = new MarketState() });
            veg = Math.Max(veg, fs.Goods[Good.Veg]); wheat = Math.Max(wheat, fs.Goods[Good.Wheat]);
        }
        check(veg > 400 && wheat > 900, $"nong trai: thu hoach rau va lua mi theo vu (rau {veg:0} kg, lua mi {wheat:0} kg)");

        // Trại chăn nuôi + tự bán: có lãi vừa phải
        var ranch = new SiteDef { Id = "r", Name = "R", Type = BizType.Ranch, Price = 350000 };
        var rs = new BizState { Staff = 3, AutoSell = true, Reserve = 0 };
        var mkt = new MarketState();
        var rr = new Random(2);
        for (int day = 0; day < 30; day++) Sim.SimulateDay(ranch, rs, day, day % 7, rr, new Market { Prices = mkt });
        double ranchDay = rs.TotalProfit / 30.0;
        check(ranchDay > 500 && ranchDay < 6000, $"trai chan nuoi tu ban nguyen lieu tho: lai ~${ranchDay:0}/ngay");

        // Nhà máy: bảo toàn công thức, tôn trọng công suất và công thức tắt
        var fac = new SiteDef { Id = "x", Name = "X", Type = BizType.Factory, Price = 500000 };
        var xs = new BizState { Staff = 2, RecipeOff = 1 << 2, Perks = (int)Perk.Cold }; // tắt sữa -> phô mai; kho lạnh để dễ kiểm
        xs.Goods.Add(Good.Beef, 300); xs.Goods.Add(Good.Chicken, 1000); xs.Goods.Add(Good.Milk, 400);
        Sim.SimulateDay(fac, xs, 1, 1, new Random(3), new Market());
        // Công suất 500 kg: hết 300 kg bò (-> 900 gói), 200 kg gà (-> 200 gói); sau đó hàng hư nhẹ trong kho lạnh
        check(Math.Abs(xs.Goods[Good.Sausage] - 900) < 5 && Math.Abs(xs.Goods[Good.PackedChicken] - 200) < 2 && Math.Abs(xs.Goods[Good.Chicken] - 800) < 15
              && xs.Goods[Good.Cheese] == 0, $"nha may: dung cong thuc (1 kg bo -> 3 goi xuc xich), khong vuot cong suat {Supply.PlantCapacity(xs)} kg, cong thuc tat khong chay");

        // Chế biến có lãi hơn bán thô
        float rawValue = Goods.Info[Good.Beef].Price, processed = 3 * Goods.Info[Good.Sausage].Price;
        float vegRaw = Goods.Info[Good.Veg].Price, vegPacked = Goods.Info[Good.PackedVeg].Price;
        check(processed > rawValue * 1.3f && vegPacked > vegRaw * 2f, "che bien tang gia tri: bo -> xuc xich x1.5, rau -> rau dong goi x2.3");

        // Giá thị trường: bán nhiều thì rớt (tối đa -40%), hồi lại theo ngày
        var m = new MarketState();
        float p0 = m.Price(Good.Beef, CycleKind.Normal, WeekEvent.None);
        m.RecordSale(Good.Beef, 100000);
        float pLow = m.Price(Good.Beef, CycleKind.Normal, WeekEvent.None);
        for (int i = 0; i < 60; i++) m.NewDay();
        float pBack = m.Price(Good.Beef, CycleKind.Normal, WeekEvent.None);
        check(pLow < p0 && Math.Abs(pLow - Goods.Info[Good.Beef].Price * 0.6f) < 0.01f && Math.Abs(pBack - p0) < 0.1f, "gia rot khi ban o at (toi thieu 60% gia goc), hoi lai sau vai tuan");
        check(m.Price(Good.Veg, CycleKind.Normal, WeekEvent.FoodPriceUp) > m.Price(Good.Veg, CycleKind.Normal, WeekEvent.None), "su kien gia thuc pham tang lam gia ban cao hon");

        // Tuyến xe: bảo toàn hàng, chuyển thành món ở cửa hàng, không vượt kho, trả lại phần dư
        var src = new SiteDef { Id = "src", Name = "Kho", Type = BizType.Warehouse, Price = 1 };
        var store = new SiteDef { Id = "sto", Name = "Shop", Type = BizType.Store, Price = 1, BaseDemand = 100 };
        var ss = new BizState { Safe = 10000 };
        ss.Goods.Add(Good.Sausage, 5000);
        var ts = new BizState { Stock = Rules.Capacity(store, new BizState()) - 300 };
        var defs = new Dictionary<string, SiteDef> { ["src"] = src, ["sto"] = store };
        var states = new Dictionary<string, BizState> { ["src"] = ss, ["sto"] = ts };
        var routes = new List<Route> { new Route { From = "src", To = "sto", Good = Good.Sausage, Qty = 1000 } };
        int moved = 0, lost = 0, stockBefore = ts.Stock;
        var rep = new ChainReport();
        Supply.RunRoutes(routes, id => defs[id], id => states[id], (x, y) => 5000f, new Random(4), rep);
        moved = rep.Moved; lost = rep.Lost;
        check(ts.Stock <= Rules.Capacity(store, ts) && (moved == ts.Stock - stockBefore || lost > 0) && Math.Abs(5000 - ss.Goods[Good.Sausage] - moved - lost) < 1f && ss.Safe < 10000,
              $"tuyen xe: giao {moved} goi (kho cua hang chi con 300 cho), phan du cho ve, tru phi cho hang");
        var bad = new List<Route> { new Route { From = "src", To = "sto", Good = Good.Wheat, Qty = 100 } };
        ss.Goods.Add(Good.Wheat, 100);
        Supply.RunRoutes(bad, id => defs[id], id => states[id], (x, y) => 1000f, new Random(5), new ChainReport());
        check(ss.Goods[Good.Wheat] >= 99 || ss.Goods[Good.Wheat] == 0, "cua hang khong nhan lua mi: hang duoc cho ve (hoac bi cuop)");

        // Hợp đồng: giao đủ thì có tiền, thiếu thì phạt, thiếu 3 lần thì hủy; lời mời hết hạn
        var hs = new BizState();
        hs.Goods.Add(Good.Egg, 300);
        var sources = new List<KeyValuePair<SiteDef, BizState>> { new KeyValuePair<SiteDef, BizState>(src, hs) };
        var cons = new List<Contract> { new Contract { Buyer = "A", Good = Good.Egg, QtyPerDay = 200, DaysLeft = 5, Price = 1f, Accepted = true },
                                         new Contract { Buyer = "B", Good = Good.Egg, QtyPerDay = 10, DaysLeft = 5, Price = 1f, Accepted = false, Expire = 1 } };
        var cr = new ChainReport();
        Supply.RunContracts(cons, sources, cr);
        bool paid = cr.ContractRevenue == 200 && hs.Safe == 200;
        Supply.RunContracts(cons, sources, cr); Supply.RunContracts(cons, sources, cr); Supply.RunContracts(cons, sources, cr);
        check(paid && cr.Penalty > 0 && cons.Count == 0, "hop dong: giao du co tien, thieu bi phat, thieu 3 lan bi huy, loi moi het han tu xoa");

        // Lưu / đọc
        var g2 = GoodsStore.Parse(xs.Goods.Serialize());
        check(Goods.All.All(g => Math.Abs(g2[g] - xs.Goods[g]) < 0.01f) && GoodsStore.Parse("Beef:-5,Rac:9,Veg:abc").IsEmpty(), "luu / doc kho hang, du lieu hong bi bo qua");
        var r2 = Supply.ParseRoutes(Supply.SerializeRoutes(new List<Route> { new Route { From = "a", To = "b", Good = Good.Juice, Qty = 77, Paused = true } }));
        var c2 = Supply.ParseContracts(Supply.SerializeContracts(new List<Contract> { new Contract { Buyer = "Cluckin' Bell", Good = Good.Bread, QtyPerDay = 50, DaysLeft = 3, Missed = 1, Price = 4.5f, Accepted = true, Expire = 1 } }));
        var m2 = MarketState.Parse(m.Serialize());
        check(r2.Count == 1 && r2[0].Good == Good.Juice && r2[0].Qty == 77 && r2[0].Paused && c2.Count == 1 && c2[0].Buyer == "Cluckin' Bell" && c2[0].Price == 4.5f
              && c2[0].Missed == 1 && Math.Abs(m2.Sold[0] - m.Sold[0]) < 0.1f, "luu / doc tuyen xe, hop dong, thi truong");

        // Khách mua trực tiếp không bị tính hai lần
        var shop = new SiteDef { Id = "s", Name = "S", Type = BizType.Store, BaseDemand = 100, Price = 200000 };
        var live = new BizState { Stock = 1000, Staff = 2, AutoRestock = false, LiveSold = 50, LiveRevenue = 900, Safe = 900 };
        var lr = Sim.SimulateDay(shop, live, 2, 2, new Random(6));
        check(live.Safe == 900 + lr.Revenue - 900 - lr.Costs - lr.Loss && lr.Sold >= 50 && live.LiveSold == 0, "khach mua truc tiep: tien vao ket mot lan, tinh vao bao cao ngay");
    }
}
