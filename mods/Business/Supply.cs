using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Business
{
    // =====================================================================================
    // CHUỖI CUNG ỨNG – code thuần (không gọi hàm GTA) -> có test tự động.
    //   Nông trại / trại chăn nuôi -> nhà máy chế biến -> kho phân phối -> cửa hàng / nhà hàng / bar -> NPC mua.
    //  - Hàng hóa có giá thị trường theo cung cầu toàn thành phố (bán ồ ạt thì rớt giá), chu kỳ kinh tế, sự kiện tuần.
    //  - Hàng tươi hư dần (kho lạnh giữ được), tuyến xe chở hàng mỗi ngày, hợp đồng sỉ với khách NPC.
    //  - Hàng không tự sinh ra / mất đi ngoài sản xuất, tiêu thụ, hư hỏng, bị cướp (có test bảo toàn).
    // =====================================================================================

    public enum Good { Beef, Chicken, Egg, Milk, Veg, Fruit, Wheat, Sausage, PackedChicken, Cheese, Bread, Juice, PackedVeg }

    public sealed class GoodInfo
    {
        public string Name, Unit;
        public float Price, SpoilPct, Weight;   // giá gốc / đơn vị, % hư mỗi ngày, kg / đơn vị
        public bool Raw;
    }

    public static class Goods
    {
        public static readonly Good[] All = (Good[])Enum.GetValues(typeof(Good));

        private static GoodInfo G(string name, string unit, float price, float spoil, float weight, bool raw) =>
            new GoodInfo { Name = name, Unit = unit, Price = price, SpoilPct = spoil, Weight = weight, Raw = raw };

        public static readonly Dictionary<Good, GoodInfo> Info = new Dictionary<Good, GoodInfo>
        {
            [Good.Beef] = G("Thit bo", "kg", 14f, 8f, 1f, true),
            [Good.Chicken] = G("Thit ga", "kg", 9f, 8f, 1f, true),
            [Good.Egg] = G("Trung", "qua", 0.8f, 3f, 0.06f, true),
            [Good.Milk] = G("Sua", "lit", 2f, 8f, 1f, true),
            [Good.Veg] = G("Rau", "kg", 6f, 10f, 1f, true),
            [Good.Fruit] = G("Trai cay", "kg", 8f, 6f, 1f, true),
            [Good.Wheat] = G("Lua mi", "kg", 3f, 0f, 1f, true),
            [Good.Sausage] = G("Xuc xich", "goi", 7f, 1f, 0.5f, false),
            [Good.PackedChicken] = G("Ga dong goi", "goi", 16f, 2f, 1f, false),
            [Good.Cheese] = G("Pho mai", "mieng", 14f, 1f, 0.5f, false),
            [Good.Bread] = G("Banh mi", "o", 4f, 4f, 0.5f, false),
            [Good.Juice] = G("Nuoc ep", "chai", 20f, 1f, 1f, false),
            [Good.PackedVeg] = G("Rau sach dong goi", "goi", 14f, 3f, 1f, false),
        };

        public static string Name(Good g) => Info[g].Name;
        public static bool IsFood(Good g) => true;
    }

    /// <summary>Kho hàng của một cơ sở / một chiếc xe.</summary>
    public sealed class GoodsStore
    {
        private readonly float[] _q = new float[Goods.All.Length];

        public float this[Good g] => _q[(int)g];
        public void Add(Good g, float qty) { if (qty > 0) _q[(int)g] += qty; }

        /// <summary>Lấy tối đa qty; trả về số thực lấy được.</summary>
        public float Take(Good g, float qty)
        {
            float t = Math.Max(0f, Math.Min(qty, _q[(int)g]));
            _q[(int)g] -= t;
            if (_q[(int)g] < 0.001f) _q[(int)g] = 0f;
            return t;
        }

        public float Weight()
        {
            float w = 0;
            foreach (Good g in Goods.All) w += _q[(int)g] * Goods.Info[g].Weight;
            return w;
        }

        public float Value(Func<Good, float> price)
        {
            float v = 0;
            foreach (Good g in Goods.All) v += _q[(int)g] * price(g);
            return v;
        }

        public bool IsEmpty() { foreach (float q in _q) if (q >= 1f) return false; return true; }

        /// <summary>Hàng tươi hư theo ngày; kho lạnh chỉ hư 1/5. Trả về giá trị số lượng đã hư (theo đơn vị).</summary>
        public float Spoil(bool cold)
        {
            float lost = 0;
            foreach (Good g in Goods.All)
            {
                float pct = Goods.Info[g].SpoilPct * (cold ? 0.2f : 1f) / 100f;
                float l = _q[(int)g] * pct;
                _q[(int)g] -= l;
                lost += l;
            }
            return lost;
        }

        public string Serialize()
        {
            var sb = new StringBuilder();
            foreach (Good g in Goods.All)
            {
                if (_q[(int)g] < 0.01f) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(g).Append(':').Append(_q[(int)g].ToString("0.##", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static GoodsStore Parse(string s)
        {
            var st = new GoodsStore();
            if (string.IsNullOrEmpty(s)) return st;
            foreach (string part in s.Split(','))
            {
                int i = part.IndexOf(':');
                if (i <= 0) continue;
                if (Enum.TryParse(part.Substring(0, i), out Good g) && Enum.IsDefined(typeof(Good), g) &&
                    float.TryParse(part.Substring(i + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float q) && q > 0 && !float.IsNaN(q) && !float.IsInfinity(q))
                    st._q[(int)g] = Math.Min(q, 1e7f);
            }
            return st;
        }
    }

    /// <summary>Công thức chế biến: In x InQty -> Out x OutQty.</summary>
    public sealed class Recipe
    {
        public Good In, Out;
        public float InQty, OutQty;
        public BizType Plant;
        public string Name => $"{Goods.Name(In)} -> {Goods.Name(Out)}";
    }

    public static class Recipes
    {
        public static readonly Recipe[] All =
        {
            new Recipe { Plant = BizType.Factory, In = Good.Beef, InQty = 1, Out = Good.Sausage, OutQty = 3 },
            new Recipe { Plant = BizType.Factory, In = Good.Chicken, InQty = 1, Out = Good.PackedChicken, OutQty = 1 },
            new Recipe { Plant = BizType.Factory, In = Good.Milk, InQty = 4, Out = Good.Cheese, OutQty = 1 },
            new Recipe { Plant = BizType.FoodPlant, In = Good.Wheat, InQty = 1, Out = Good.Bread, OutQty = 2 },
            new Recipe { Plant = BizType.FoodPlant, In = Good.Fruit, InQty = 2, Out = Good.Juice, OutQty = 1 },
            new Recipe { Plant = BizType.FoodPlant, In = Good.Veg, InQty = 1, Out = Good.PackedVeg, OutQty = 1 },
        };
    }

    /// <summary>Giá thị trường: bán nhiều trong 7 ngày gần đây thì giá rớt (tối đa -40%), ít người bán thì giá nhích lên.</summary>
    public sealed class MarketState
    {
        public readonly float[] Sold = new float[Goods.All.Length]; // lượng bạn đã bán ra thị trường, giảm dần theo ngày

        public static float RefVolume(Good g) => Goods.Info[g].Raw ? 3000f : 2000f;

        public float Price(Good g, CycleKind cycle, WeekEvent ev)
        {
            float supply = Math.Max(0.6f, Math.Min(1.2f, 1.2f - 0.5f * Sold[(int)g] / RefVolume(g)));
            float c = cycle == CycleKind.Boom ? 1.1f : cycle == CycleKind.Recession ? 0.9f : 1f;
            float e = ev == WeekEvent.FoodPriceUp ? 1.25f : ev == WeekEvent.SupplyCrisis ? 1.15f : 1f;
            return Goods.Info[g].Price * supply * c * e;
        }

        public void RecordSale(Good g, float qty) { if (qty > 0) Sold[(int)g] += qty; }

        public void NewDay() { for (int i = 0; i < Sold.Length; i++) Sold[i] *= 6f / 7f; }

        public string Serialize()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Sold.Length; i++) { if (i > 0) sb.Append(','); sb.Append(Sold[i].ToString("0.#", CultureInfo.InvariantCulture)); }
            return sb.ToString();
        }

        public static MarketState Parse(string s)
        {
            var m = new MarketState();
            if (string.IsNullOrEmpty(s)) return m;
            string[] p = s.Split(',');
            for (int i = 0; i < p.Length && i < m.Sold.Length; i++)
                if (float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v >= 0 && !float.IsInfinity(v)) m.Sold[i] = Math.Min(v, 1e7f);
            return m;
        }
    }

    /// <summary>Tuyến xe chở hàng tự động mỗi ngày.</summary>
    public sealed class Route
    {
        public string From, To;
        public Good Good;
        public int Qty;          // mỗi ngày
        public bool Paused;
    }

    /// <summary>Hợp đồng sỉ: khách NPC mua một mặt hàng mỗi ngày trong vài ngày, giá cố định.</summary>
    public sealed class Contract
    {
        public string Buyer;
        public Good Good;
        public int QtyPerDay, DaysLeft, Missed;
        public int Expire = 2;   // lời mời: còn bao nhiêu ngày để nhận
        public float Price;
        public bool Accepted;
    }

    public sealed class ChainReport
    {
        public int Produced, Moved, Lost, TransportCost, ContractRevenue, Penalty;
        public readonly List<string> Notes = new List<string>();
    }

    public static class Supply
    {
        public static bool IsProducer(BizType t) => t == BizType.Farm || t == BizType.Ranch || t == BizType.Factory || t == BizType.FoodPlant || t == BizType.Warehouse;
        public static bool HasGoods(BizType t) => IsProducer(t);

        /// <summary>Số đơn vị bán lẻ (món / suất / ly) mà 1 đơn vị hàng tạo ra khi giao cho cơ sở bán lẻ. 0 = không nhận.</summary>
        public static float RetailUnits(BizType t, Good g)
        {
            switch (t)
            {
                case BizType.Store:
                    switch (g)
                    {
                        case Good.Sausage: case Good.Bread: return 1f;
                        case Good.PackedChicken: case Good.Cheese: case Good.Juice: case Good.PackedVeg: return 2f;
                        case Good.Egg: return 0.1f;
                        case Good.Milk: return 0.25f;
                        case Good.Fruit: return 0.5f;
                        default: return 0f;
                    }
                case BizType.Restaurant:
                    switch (g)
                    {
                        case Good.Beef: case Good.Chicken: case Good.PackedChicken: return 4f;
                        case Good.Veg: case Good.PackedVeg: return 3f;
                        case Good.Cheese: return 2f;
                        case Good.Sausage: case Good.Bread: return 1f;
                        case Good.Milk: return 0.5f;
                        case Good.Egg: return 0.25f;
                        default: return 0f;
                    }
                case BizType.Bar:
                    switch (g)
                    {
                        case Good.Juice: return 4f;
                        case Good.Fruit: case Good.Sausage: return 1f;
                        case Good.Bread: return 0.5f;
                        default: return 0f;
                    }
                default: return 0f;
            }
        }

        // ------------------------------------------------------------------ sản xuất

        public const int FieldsBase = 2;
        public static int Fields(BizState s) => FieldsBase + Math.Max(0, s.Level - 1);
        public static int Cattle(BizState s) => 40 + (s.Level - 1) * 20;
        public static int Hens(BizState s) => 300 + (s.Level - 1) * 150;
        public static int PlantCapacity(BizState s) => Math.Max(0, s.Staff) * 250 + (s.Level - 1) * 150; // kg nguyên liệu / ngày
        public static float WarehouseCapacity(BizState s) => 20000f + (s.Level - 1) * 15000f;               // kg

        public static readonly Good[] Crops = { Good.Veg, Good.Fruit, Good.Wheat };
        public static int GrowDays(Good c) => c == Good.Veg ? 3 : c == Good.Fruit ? 5 : 4;
        public static float CropYield(Good c) => c == Good.Veg ? 600f : c == Good.Fruit ? 750f : 1300f;

        /// <summary>Kế hoạch ruộng: chuỗi ký tự V / F / W cho từng ruộng; ngày còn lại lưu trong FieldDays.</summary>
        public static Good CropOf(BizState s, int i)
        {
            char c = i < s.CropPlan.Length ? s.CropPlan[i] : 'V';
            return c == 'F' ? Good.Fruit : c == 'W' ? Good.Wheat : Good.Veg;
        }

        public static char CropChar(Good g) => g == Good.Fruit ? 'F' : g == Good.Wheat ? 'W' : 'V';

        /// <summary>Mô phỏng một ngày cho cơ sở sản xuất. Ghi vào r (doanh thu = 0: tiền đến từ bán hàng / tuyến / hợp đồng).</summary>
        public static void SimProducer(SiteDef d, BizState s, Random rng, DayReport r, Market m)
        {
            TypeRules t = Rules.ByType[d.Type];
            r.Costs = Math.Max(0, s.Staff) * (int)(t.Wage * Strategy.WageCost(s.Wage)) + (s.Guard ? t.GuardWage : 0) + t.Upkeep + (s.Manager ? Strategy.ManagerWage : 0);

            // Tinh thần nhân viên theo lương (dùng chung quy tắc bán lẻ)
            if (s.Wage <= 0) s.Morale -= 3; else if (s.Wage >= 2) s.Morale += 3; else s.Morale += s.Morale < 70 ? 2 : s.Morale > 70 ? -1 : 0;
            s.Morale = Sim.Clamp(s.Morale, 0, 100);
            float work = Strategy.MoraleCapacity(s.Morale) * (s.Broken ? 0.5f : 1f);
            if (s.ClosedDays > 0) { s.ClosedDays--; work = 0f; r.Notes.Add("Tam dong cua"); }
            if (s.StrikeDays > 0) { s.StrikeDays--; work = 0f; r.Notes.Add("Dong cua vi dinh cong"); }
            else if (s.Morale < 25 && rng.NextDouble() < 0.3) { s.StrikeDays = 2; r.Strike = true; r.Notes.Add("Cong nhan DINH CONG doi tang luong"); }

            bool rain = m != null && m.Event == WeekEvent.RainySeason;
            switch (d.Type)
            {
                case BizType.Farm:
                {
                    int fields = Fields(s);
                    while (s.FieldDays.Count < fields) s.FieldDays.Add(GrowDays(CropOf(s, s.FieldDays.Count)));
                    int staffNeeded = (fields + 1) / 2;
                    float pace = Math.Min(1f, s.Staff / (float)Math.Max(1, staffNeeded)) * work;
                    for (int i = 0; i < fields; i++)
                    {
                        if (pace <= 0f) break;
                        // Thiếu người thì ruộng lớn chậm (xác suất tiến một ngày = pace)
                        if (rng.NextDouble() > pace) continue;
                        s.FieldDays[i]--;
                        if (s.FieldDays[i] > 0) continue;
                        Good crop = CropOf(s, i);
                        float yield = CropYield(crop) * (rain ? 1.2f : 1f) * (Perks.Has(s, Perk.Special) ? 1.2f : 1f) * (0.85f + (float)rng.NextDouble() * 0.3f);
                        if (s.Disease > 0) yield *= 0.5f; // sâu bệnh
                        s.Goods.Add(crop, yield);
                        r.Produced += (int)yield;
                        r.Notes.Add($"Thu hoach {yield:0} kg {Goods.Name(crop).ToLowerInvariant()}");
                        s.FieldDays[i] = GrowDays(crop);
                    }
                    if (s.Disease > 0) s.Disease--;
                    else if (rng.NextDouble() < 0.03) { s.Disease = 3; r.Notes.Add("Sau benh pha ruong - san luong giam mot nua 3 ngay"); }
                    r.Costs += fields * 60; // giống, phân
                    break;
                }
                case BizType.Ranch:
                {
                    float f = work * (s.Disease > 0 ? 0.5f : 1f) * Math.Min(1f, s.Staff / 3f);
                    int cattle = Cattle(s), hens = Hens(s);
                    float beef = cattle * 3f * f, milk = cattle * 8f * f, chicken = hens * 0.4f * f, eggs = hens * 1f * f;
                    s.Goods.Add(Good.Beef, beef); s.Goods.Add(Good.Milk, milk); s.Goods.Add(Good.Chicken, chicken); s.Goods.Add(Good.Egg, eggs);
                    r.Produced += (int)(beef + milk + chicken + eggs);
                    r.Costs += (int)(cattle * 8 + hens * 0.5f); // thức ăn
                    if (s.Disease > 0) s.Disease--;
                    else if (rng.NextDouble() < (Perks.Has(s, Perk.Special) ? 0.007 : 0.02)) { s.Disease = 3; r.Notes.Add("DICH BENH o trai - san luong giam mot nua 3 ngay (goi thu y de chua ngay)"); }
                    break;
                }
                case BizType.Factory:
                case BizType.FoodPlant:
                {
                    float cap = PlantCapacity(s) * work * (Perks.Has(s, Perk.Expand) ? 1.3f : 1f);
                    foreach (Recipe rc in Recipes.All)
                    {
                        if (rc.Plant != d.Type || (s.RecipeOff & (1 << Array.IndexOf(Recipes.All, rc))) != 0 || cap <= 0) continue;
                        float batches = Math.Min(s.Goods[rc.In] / rc.InQty, cap / rc.InQty);
                        if (batches < 1f) continue;
                        batches = (float)Math.Floor(batches);
                        s.Goods.Take(rc.In, batches * rc.InQty);
                        s.Goods.Add(rc.Out, batches * rc.OutQty);
                        cap -= batches * rc.InQty;
                        r.Produced += (int)(batches * rc.OutQty);
                    }
                    r.Costs += r.Produced / 20; // điện
                    if (work > 0 && (r.Produced > 0 || d.Type == BizType.Factory) && rng.NextDouble() < 0.5) s.Condition = Math.Max(0, s.Condition - 1);
                    if (!s.Broken && s.Condition < 40 && rng.NextDouble() < 0.08) { s.Broken = true; r.Broke = true; r.Notes.Add("May moc HONG - cong suat con mot nua"); }
                    break;
                }
                case BizType.Warehouse:
                    break;
            }

            // Hàng hư; kho phân phối có kho lạnh (nâng cấp) giữ hàng tươi lâu
            r.Spoiled = (int)s.Goods.Spoil(Perks.Has(s, Perk.Cold));

            // Bán phần dư ra thị trường (giữ lại mức dự trữ) – tiền vào két
            if (s.AutoSell && m != null && m.Prices != null)
                foreach (Good g in Goods.All)
                {
                    float extra = s.Goods[g] - s.Reserve;
                    if (extra < 1f) continue;
                    float q = s.Goods.Take(g, extra);
                    float price = m.Prices.Price(g, m.Cycle, m.Event);
                    r.Revenue += (int)(q * price * Rules.IncomeMultiplier);
                    m.Prices.RecordSale(g, q);
                }

            // Kho phân phối: vượt sức chứa thì phải bán tống bán tháo (rẻ 50%)
            if (d.Type == BizType.Warehouse)
            {
                float over = s.Goods.Weight() - WarehouseCapacity(s);
                if (over > 0) r.Notes.Add($"Kho qua tai {over:0} kg");
            }
        }

        /// <summary>Bán hàng ra thị trường bây giờ. Trả về tiền thu được (chưa nhân IncomeMultiplier nếu bonus = 0).</summary>
        public static int SellToMarket(GoodsStore from, Good g, float qty, MarketState mkt, CycleKind c, WeekEvent ev, float bonus = 0f)
        {
            float q = from.Take(g, qty);
            if (q <= 0) return 0;
            float price = mkt.Price(g, c, ev) * (1f + bonus);
            mkt.RecordSale(g, q);
            return (int)(q * price * Rules.IncomeMultiplier);
        }

        /// <summary>Chi phí chở một chuyến hàng (xe 2 tấn) đi dist mét.</summary>
        public static int TripCost(float distMeters, float weightKg)
        {
            int trips = Math.Max(1, (int)Math.Ceiling(weightKg / 2000f));
            return trips * (150 + (int)(distMeters / 1000f * 60f));
        }

        /// <summary>Giao hàng tới cơ sở đích: bán lẻ -> chuyển thành món trong kho; sản xuất / kho -> thêm hàng. Trả về lượng đã nhận.</summary>
        public static float Deliver(SiteDef to, BizState ts, Good g, float qty)
        {
            if (qty <= 0) return 0;
            if (HasGoods(to.Type))
            {
                float room = to.Type == BizType.Warehouse ? Math.Max(0, WarehouseCapacity(ts) - ts.Goods.Weight()) / Goods.Info[g].Weight : qty;
                float q = Math.Min(qty, room);
                ts.Goods.Add(g, q);
                return q;
            }
            float per = RetailUnits(to.Type, g);
            if (per <= 0) return 0;
            int roomUnits = Math.Max(0, Rules.Capacity(to, ts) - ts.Stock - ts.Pending);
            float accept = Math.Min(qty, roomUnits / per);
            ts.Stock += (int)(accept * per);
            return accept;
        }

        /// <summary>Chạy các tuyến xe trong ngày. sites: id -> (định nghĩa, trạng thái), dist(a,b) -> mét.</summary>
        public static void RunRoutes(List<Route> routes, Func<string, SiteDef> def, Func<string, BizState> state, Func<SiteDef, SiteDef, float> dist, Random rng, ChainReport rep)
        {
            foreach (Route rt in routes)
            {
                if (rt.Paused || rt.Qty <= 0) continue;
                SiteDef a = def(rt.From), b = def(rt.To);
                BizState sa = state(rt.From), sb = state(rt.To);
                if (a == null || b == null || sa == null || sb == null || !HasGoods(a.Type)) continue;
                float avail = Math.Min(rt.Qty, sa.Goods[rt.Good]);
                if (avail < 1f) { rep.Notes.Add($"Tuyen {a.Name} -> {b.Name}: het {Goods.Name(rt.Good).ToLowerInvariant()}"); continue; }
                float taken = sa.Goods.Take(rt.Good, avail);
                int cost = TripCost(dist(a, b), taken * Goods.Info[rt.Good].Weight);
                if (a.Type == BizType.Warehouse && Perks.Has(sa, Perk.Special)) cost = cost * 7 / 10;
                sa.Safe -= cost;
                rep.TransportCost += cost;
                // Rủi ro dọc đường: khu nghèo dễ bị cướp xe hàng
                double risk = (a.PoorArea || b.PoorArea ? 0.03 : 0.012) * (sa.Guard ? 0.4 : 1.0) * (Perks.Has(sa, Perk.Camera) ? 0.6 : 1.0);
                if (rng.NextDouble() < risk)
                {
                    rep.Lost += (int)taken;
                    rep.Notes.Add($"XE HANG BI CUOP tren tuyen {a.Name} -> {b.Name}: mat {taken:0} {Goods.Info[rt.Good].Unit} {Goods.Name(rt.Good).ToLowerInvariant()}");
                    continue;
                }
                float got = Deliver(b, sb, rt.Good, taken);
                if (got < taken) sa.Goods.Add(rt.Good, taken - got); // không nhận hết: chở về
                if (got > 0) { sb.DeliveryDue = true; rep.Moved += (int)got; }
            }
        }

        /// <summary>Thực hiện hợp đồng sỉ trong ngày: lấy hàng từ các cơ sở có hàng (ưu tiên kho phân phối).</summary>
        public static void RunContracts(List<Contract> contracts, List<KeyValuePair<SiteDef, BizState>> sources, ChainReport rep)
        {
            for (int i = contracts.Count - 1; i >= 0; i--)
            {
                Contract c = contracts[i];
                if (!c.Accepted) { if (--c.Expire <= 0) contracts.RemoveAt(i); continue; }
                float need = c.QtyPerDay;
                foreach (var kv in sources)
                {
                    if (need <= 0) break;
                    float q = kv.Value.Goods.Take(c.Good, need);
                    if (q <= 0) continue;
                    int money = (int)(q * c.Price * Rules.IncomeMultiplier);
                    kv.Value.Safe += money;
                    rep.ContractRevenue += money;
                    need -= q;
                }
                if (need >= 1f)
                {
                    c.Missed++;
                    int penalty = (int)(need * c.Price * 0.5f);
                    if (sources.Count > 0) sources[0].Value.Safe -= penalty;
                    rep.Penalty += penalty;
                    rep.Notes.Add($"Hop dong {c.Buyer}: thieu {need:0} {Goods.Info[c.Good].Unit} - phat ${penalty:N0}");
                }
                if (--c.DaysLeft <= 0 || c.Missed >= 3)
                {
                    rep.Notes.Add(c.Missed >= 3 ? $"{c.Buyer} huy hop dong vi giao thieu nhieu lan" : $"Hop dong {c.Buyer} da hoan thanh");
                    contracts.RemoveAt(i);
                }
            }
        }

        private static readonly string[] Buyers = { "Burger Shot", "Cluckin' Bell", "Up-n-Atom", "Bean Machine", "Pisswasser Bar", "Taco Bomb", "Sieu thi LTD", "Benny's Diner", "Nha hang Vespucci", "Khach san Von Crastenburg" };

        /// <summary>Tạo lời mời hợp đồng sỉ: giá cao hơn thị trường 15-30%.</summary>
        public static Contract NewOffer(Random rng, MarketState mkt, CycleKind c, WeekEvent ev)
        {
            Good g = Goods.All[rng.Next(Goods.All.Length)];
            float baseQty = Goods.Info[g].Weight < 0.2f ? 1500 : Goods.Info[g].Raw ? 200 : 120;
            return new Contract
            {
                Buyer = Buyers[rng.Next(Buyers.Length)],
                Good = g,
                QtyPerDay = (int)(baseQty * (0.6 + rng.NextDouble() * 0.8)) / 10 * 10,
                DaysLeft = 3 + rng.Next(5),
                Price = (float)Math.Round(mkt.Price(g, c, ev) * (1.15 + rng.NextDouble() * 0.15), 2),
            };
        }

        // ------------------------------------------------------------------ lưu / đọc

        public static string SerializeRoutes(List<Route> rs)
        {
            var sb = new StringBuilder();
            foreach (Route r in rs)
            {
                if (sb.Length > 0) sb.Append('^');
                sb.Append(r.From).Append('~').Append(r.To).Append('~').Append(r.Good).Append('~').Append(r.Qty.ToString(CultureInfo.InvariantCulture)).Append('~').Append(r.Paused ? '1' : '0');
            }
            return sb.ToString();
        }

        public static List<Route> ParseRoutes(string s)
        {
            var l = new List<Route>();
            if (string.IsNullOrEmpty(s)) return l;
            foreach (string part in s.Split('^'))
            {
                string[] f = part.Split('~');
                if (f.Length < 5 || !Enum.TryParse(f[2], out Good g) || !Enum.IsDefined(typeof(Good), g)) continue;
                int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int q);
                l.Add(new Route { From = f[0], To = f[1], Good = g, Qty = Math.Max(0, Math.Min(100000, q)), Paused = f[4] == "1" });
            }
            return l;
        }

        public static string SerializeContracts(List<Contract> cs)
        {
            var sb = new StringBuilder();
            foreach (Contract c in cs)
            {
                if (sb.Length > 0) sb.Append('^');
                sb.Append(c.Buyer.Replace("~", "").Replace("^", "")).Append('~').Append(c.Good).Append('~').Append(c.QtyPerDay.ToString(CultureInfo.InvariantCulture))
                  .Append('~').Append(c.DaysLeft.ToString(CultureInfo.InvariantCulture)).Append('~').Append(c.Missed.ToString(CultureInfo.InvariantCulture))
                  .Append('~').Append(c.Price.ToString("0.##", CultureInfo.InvariantCulture)).Append('~').Append(c.Accepted ? '1' : '0')
                  .Append('~').Append(c.Expire.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static List<Contract> ParseContracts(string s)
        {
            var l = new List<Contract>();
            if (string.IsNullOrEmpty(s)) return l;
            foreach (string part in s.Split('^'))
            {
                string[] f = part.Split('~');
                if (f.Length < 7 || !Enum.TryParse(f[1], out Good g) || !Enum.IsDefined(typeof(Good), g)) continue;
                int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int q);
                int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int days);
                int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int missed);
                float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float price);
                int expire = 2;
                if (f.Length > 7) int.TryParse(f[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out expire);
                l.Add(new Contract { Buyer = f[0], Good = g, QtyPerDay = Math.Max(0, q), DaysLeft = Math.Max(0, days), Missed = Math.Max(0, missed), Price = Math.Max(0, price), Accepted = f[6] == "1", Expire = expire });
            }
            return l;
        }
    }
}
