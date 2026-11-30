using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GtaMods.Core;
using GtaMods.Shared;

namespace Business
{
    /// <summary>
    /// Khách ra vào cơ sở của bạn, nhiều ít theo lượng khách mô phỏng (giá, định vị, quảng cáo, sự kiện, đối thủ...).
    ///  - Ưu tiên MƯỢN người đi đường có sẵn (NpcControl), hết người mới tạo thêm trong ngân sách NPC chung.
    ///  - Đông hơn sức phục vụ -> xếp hàng trước cửa.
    ///  - Cửa hàng: khách ra cầm túi đồ. Cao cấp: khách ăn mặc sang + xe sang đỗ trước cửa.
    /// Chỉ chạy khi bạn ở trong ~70m và tải game cho phép (Perf.CosmeticAllowed).
    /// </summary>
    public partial class Main
    {
        private const string Owner = "Business.Customers";
        private const int MaxCustomers = 6;

        private sealed class Customer
        {
            public Ped Ped;
            public bool Spawned;
            public int Stage;      // 0 tới cửa, 1 xếp hàng, 2 trong cửa, 3 rời đi
            public int Until;
            public bool Idle;      // đã bắt đầu đứng chờ trong hàng (ra lệnh một lần)
        }

        private static readonly string[] RichModels = { "a_m_y_bevhills_01", "a_f_y_bevhills_01", "a_m_y_business_01", "a_f_y_business_02", "a_m_m_bevhills_02" };
        private static readonly string[] PlainModels = { "a_m_y_downtown_01", "a_f_y_hipster_01", "a_m_m_eastsa_01", "a_f_y_eastsa_01", "a_m_y_stbla_01", "a_f_m_downtown_01" };
        private static readonly string[] LuxuryCars = { "cogcabrio", "exemplar", "superd", "felon", "windsor" };

        private readonly List<Customer> _customers = new List<Customer>();
        private readonly List<Tuple<Prop, int>> _bags = new List<Tuple<Prop, int>>();
        private readonly HashSet<int> _recentPeds = new HashSet<int>();
        private SiteDef _custSite;
        private Vector3 _custDoor, _custOut;
        private int _nextArrival;
        private float _busy;
        private bool _queueMode;
        private Vehicle _luxCar;

        private int SpawnedCustomers()
        {
            int n = 0;
            foreach (Customer c in _customers) if (c.Spawned && c.Ped != null && c.Ped.Exists()) n++;
            return n;
        }

        private void UpdateCustomers(Ped player)
        {
            // Túi đồ hết hạn
            for (int i = _bags.Count - 1; i >= 0; i--)
                if (Game.GameTime > _bags[i].Item2) { if (_bags[i].Item1 != null && _bags[i].Item1.Exists()) _bags[i].Item1.Delete(); _bags.RemoveAt(i); }

            SiteDef near = null;
            if (_customersOn && Perf.CosmeticAllowed && (!player.IsInVehicle() || player.Speed < 8f))
                foreach (SiteDef d in SitesList)
                {
                    if (!IsRetail(d) || !Owned.TryGetValue(d.Id, out BizState st) || !IsOpen(st)) continue;
                    if (Pos(d).DistanceTo(player.Position) < 70f) { near = d; break; }
                }

            if (near != _custSite)
            {
                if (_custSite != null && (near != null || Pos(_custSite).DistanceTo(player.Position) > 100f)) CleanupCustomers();
                if (near != null) EnterCustomerSite(near);
            }
            if (_custSite == null) return;

            int now = Game.GameTime;
            for (int i = _customers.Count - 1; i >= 0; i--)
            {
                Customer c = _customers[i];
                if (c.Ped == null || !c.Ped.Exists() || c.Ped.IsDead || c.Ped.IsFleeing || c.Ped.IsInCombat) { DropCustomer(c, false); _customers.RemoveAt(i); continue; }
                if (StepCustomer(c, now)) { _customers.RemoveAt(i); }
            }

            if (near == null || now < _nextArrival || _customers.Count >= Math.Min(MaxCustomers, 2 + (int)(_busy * 4f))) return;
            _nextArrival = now + (int)(12000f / (0.5f + _busy * 1.5f)) + ModUtil.Rng.Next(2000);
            AddCustomer(player);
        }

        private void EnterCustomerSite(SiteDef d)
        {
            _custSite = d;
            _custDoor = Pos(d);
            _custOut = OutDir(_custDoor);
            BizState s = StateOf(d);
            Market m = MarketFor(d, Today);
            float demand = Sim.ExpectedDemand(d, s, s.PriceLevel, (int)World.CurrentDate.DayOfWeek, m);
            int cap = Math.Max(1, Sim.ServiceCapacity(d, s));
            _busy = Math.Max(0.2f, Math.Min(1.5f, demand / cap));
            _queueMode = demand > cap * 0.9f || s.AdDays > 0 || m.Event == WeekEvent.FoodFestival && d.Type == BizType.Restaurant
                         || m.Event == WeekEvent.SportsSeason && d.Type == BizType.Bar;
            _nextArrival = Game.GameTime + 1500;

            // Cao cấp / kinh tế tăng trưởng: một chiếc xe sang đỗ trước cửa
            if ((s.Tier == 2 || m.Cycle == CycleKind.Boom) && Perf.CosmeticAllowed && ModUtil.TryGetRoadNode(_custDoor + _custOut * 8f, out Vector3 node, out float h) && node.DistanceTo(_custDoor) < 30f)
            {
                _luxCar = ModUtil.SpawnVehicle(LuxuryCars[ModUtil.Rng.Next(LuxuryCars.Length)], node + Vector3.Cross(_custOut, Vector3.WorldUp) * 2.5f, h);
                if (_luxCar != null) { _luxCar.IsPersistent = true; _luxCar.LockStatus = VehicleLockStatus.CannotEnter; }
            }
        }

        private void AddCustomer(Ped player)
        {
            BizState s = StateOf(_custSite);
            Ped ped = null;
            bool spawned = false;
            foreach (Ped p in SharedScan.Peds(45f))
            {
                if (p == null || !p.Exists() || p == player || p.IsDead || !p.IsHuman || p.IsInVehicle() || p.IsPersistent || ModUtil.IsCop(p)) continue;
                if (_recentPeds.Contains(p.Handle) || p.Position.DistanceTo(_custDoor) < 6f) continue;
                if (Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY, p) || p.IsFleeing || p.IsInCombat) continue;
                if (!NpcControl.TryAcquire(p, Owner, 1, 90000)) continue;
                ped = p;
                break;
            }
            if (ped == null && ModUtil.Rng.NextDouble() < 0.6 && Perf.TryReserveSpawn(1))
            {
                Vector3 at = Sidewalk(_custDoor + _custOut * 25f + Vector3.Cross(_custOut, Vector3.WorldUp) * (ModUtil.Rng.Next(2) == 0 ? 15f : -15f));
                if (at.DistanceTo(player.Position) > 12f)
                {
                    string[] pool = s.Tier == 2 ? RichModels : PlainModels;
                    ped = ModUtil.SpawnPed(pool[ModUtil.Rng.Next(pool.Length)], at, 0f);
                    if (ped != null) { ped.IsPersistent = true; spawned = true; }
                }
            }
            if (ped == null) return;
            _recentPeds.Add(ped.Handle);
            if (_recentPeds.Count > 200) _recentPeds.Clear();

            int inside = 0, queued = 0;
            foreach (Customer c in _customers) { if (c.Stage == 2) inside++; else if (c.Stage == 1) queued++; }
            var cu = new Customer { Ped = ped, Spawned = spawned };
            ped.Task.ClearAll();
            ped.BlockPermanentEvents = false;
            if (_queueMode && inside >= 2)
            {
                cu.Stage = 1;
                ped.Task.GoTo(QueueSpot(queued));
                cu.Until = Game.GameTime + 15000 + ModUtil.Rng.Next(10000);
            }
            else { cu.Stage = 0; ped.Task.GoTo(_custDoor); cu.Until = Game.GameTime + 30000; }
            _customers.Add(cu);
            ReportSpawned();
        }

        private Vector3 QueueSpot(int index) => _custDoor + _custOut * (2.2f + index * 1.1f);

        /// <summary>Một bước của khách. Trả về true nếu khách đã xong (rời khỏi danh sách).</summary>
        private bool StepCustomer(Customer c, int now)
        {
            switch (c.Stage)
            {
                case 0: // đi tới cửa
                    if (c.Ped.Position.DistanceTo(_custDoor) < 2.5f)
                    {
                        c.Stage = 2;
                        c.Until = now + 5000 + ModUtil.Rng.Next(5000);
                        c.Ped.Task.StandStill(c.Until - now);
                    }
                    else if (now > c.Until) { DropCustomer(c, false); return true; }
                    break;
                case 1: // xếp hàng: chờ tới lượt
                    if (now > c.Until)
                    {
                        c.Stage = 0;
                        c.Until = now + 30000;
                        c.Ped.Task.GoTo(_custDoor);
                    }
                    else if (!c.Idle && c.Ped.Position.DistanceTo(_custDoor) < 15f && c.Ped.Speed < 0.3f)
                    {
                        c.Idle = true;
                        c.Ped.Task.StartScenario("WORLD_HUMAN_STAND_IMPATIENT", c.Ped.Heading);
                    }
                    break;
                case 2: // trong cửa
                    if (now > c.Until) { DropCustomer(c, true); return true; }
                    break;
            }
            return false;
        }

        private void DropCustomer(Customer c, bool bought)
        {
            Ped p = c.Ped;
            if (p == null || !p.Exists()) return;
            if (bought && _custSite != null && !LiveSale(_custSite)) bought = false; // hết hàng: khách về tay không
            if (bought && _custSite != null && _custSite.Type == BizType.Store && Perf.CosmeticAllowed && ModUtil.Rng.NextDouble() < 0.7 && _bags.Count < 8)
            {
                Prop bag = ModUtil.SpawnProp("prop_shopping_bags02", p.Position);
                if (bag != null)
                {
                    AttachToHand(bag, p, new Vector3(0.05f, 0f, -0.05f), Vector3.Zero);
                    _bags.Add(Tuple.Create(bag, Game.GameTime + 40000));
                }
            }
            if (!p.IsDead)
            {
                p.Task.ClearAll();
                p.Task.WanderAround();
            }
            NpcControl.Release(p, Owner);
            if (c.Spawned) p.MarkAsNoLongerNeeded();
        }

        /// <summary>
        /// Khách bạn thấy mua thật: trừ 1-3 món trong kho, tiền vào két ngay. Cuối ngày mô phỏng coi đây là một phần
        /// nhu cầu của ngày (không tính hai lần). Hết hàng thì khách về tay không và than phiền.
        /// </summary>
        private bool LiveSale(SiteDef d)
        {
            BizState s = StateOf(d);
            if (s == null || !IsOpen(s)) return false;
            if (s.Stock <= 0)
            {
                if (ModUtil.Rng.NextDouble() < 0.3) GTA.UI.Notification.Show($"~o~Khach o {d.Name} ve tay khong:~s~ \"Het hang roi a?\"");
                return false;
            }
            int qty = Math.Min(s.Stock, d.Type == BizType.Store ? 1 + ModUtil.Rng.Next(3) : 1 + ModUtil.Rng.Next(2));
            TypeRules t = Rules.ByType[d.Type];
            int money = (int)(qty * t.Prices[Math.Max(0, Math.Min(2, s.PriceLevel))] * Strategy.TierPrice(s.Tier) * Rules.IncomeMultiplier);
            s.Stock -= qty;
            s.LiveSold += qty;
            s.LiveRevenue += money;
            s.Safe += money;
            if (Pos(d).DistanceTo(ModUtil.PlayerPed.Position) < 40f) GTA.UI.Screen.ShowSubtitle($"~g~+${money:N0}~s~ khach mua {qty} mon - {d.Name}", 1500);
            SaveAll();
            return true;
        }

        private void CleanupCustomers()
        {
            foreach (Customer c in _customers)
            {
                if (c.Ped == null || !c.Ped.Exists()) continue;
                if (c.Spawned && !c.Ped.IsOnScreen) c.Ped.Delete();
                else DropCustomer(c, false);
            }
            _customers.Clear();
            foreach (var b in _bags) if (b.Item1 != null && b.Item1.Exists()) b.Item1.Delete();
            _bags.Clear();
            if (_luxCar != null) ReleaseEntity(_luxCar);
            _luxCar = null;
            _custSite = null;
            ReportSpawned();
        }
    }
}
