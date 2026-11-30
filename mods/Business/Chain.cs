using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GTA;
using GTA.Math;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace Business
{
    /// <summary>
    /// Chuỗi cung ứng trong game (phần tính toán ở Supply.cs):
    ///  - Mỗi ngày: sản xuất -> tuyến xe chở hàng -> hợp đồng sỉ -> giá thị trường hồi dần.
    ///  - Bạn tự chở: chất hàng lên xe ở cơ sở của mình, lái tới cơ sở khác dỡ xuống, hoặc bán ở chợ đầu mối (+10%).
    ///  - Hợp đồng sỉ: lời mời gửi về điện thoại; nhận trong menu F9.
    /// </summary>
    public partial class Main
    {
        internal MarketState Prices = new MarketState();
        internal List<Route> Routes = new List<Route>();
        internal List<Contract> Contracts = new List<Contract>();
        private readonly Dictionary<string, GoodsStore> _cargo = new Dictionary<string, GoodsStore>();
        private Blip _marketBlip;

        internal static Vector3 MarketPos => new Vector3(Sites.WholesaleMarket[0], Sites.WholesaleMarket[1], Sites.WholesaleMarket[2]);

        private void LoadChain()
        {
            Prices = MarketState.Parse(SaveManager.Get(Section, "_prices", ""));
            Routes = Supply.ParseRoutes(SaveManager.Get(Section, "_routes", ""));
            Contracts = Supply.ParseContracts(SaveManager.Get(Section, "_contracts", ""));
            _cargo.Clear();
            foreach (string part in SaveManager.Get(Section, "_cargo", "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int i = part.IndexOf('#');
                if (i > 0) _cargo[part.Substring(0, i)] = GoodsStore.Parse(part.Substring(i + 1));
            }
            RefreshMarketBlip();
        }

        private void SaveChain()
        {
            SaveManager.Set(Section, "_prices", Prices.Serialize());
            SaveManager.Set(Section, "_routes", Supply.SerializeRoutes(Routes));
            SaveManager.Set(Section, "_contracts", Supply.SerializeContracts(Contracts));
            var sb = new StringBuilder();
            foreach (var kv in _cargo)
            {
                if (kv.Value.IsEmpty()) continue;
                if (sb.Length > 0) sb.Append('|');
                sb.Append(kv.Key.Replace("|", "").Replace("#", "")).Append('#').Append(kv.Value.Serialize());
            }
            SaveManager.Set(Section, "_cargo", sb.ToString());
        }

        internal bool OwnsProducer()
        {
            foreach (string id in Owned.Keys) if (Supply.IsProducer(Def(id).Type)) return true;
            return false;
        }

        private void RefreshMarketBlip()
        {
            if (_marketBlip != null && _marketBlip.Exists()) _marketBlip.Delete();
            _marketBlip = null;
            if (!OwnsProducer()) return;
            _marketBlip = World.CreateBlip(MarketPos);
            _marketBlip.Sprite = BlipSprite.Package;
            _marketBlip.Color = BlipColor.Yellow;
            _marketBlip.IsShortRange = true;
            _marketBlip.Name = "Cho dau moi (ban hang)";
        }

        /// <summary>Phần chuỗi cung ứng của một ngày: sau khi mọi cơ sở đã mô phỏng.</summary>
        private ChainReport ChainDay(int dayNo)
        {
            var rep = new ChainReport();
            Prices.NewDay();
            Supply.RunRoutes(Routes, id => Owned.ContainsKey(id) ? Def(id) : null, id => Owned.TryGetValue(id, out BizState st) ? st : null, (a, b) => Pos(a).DistanceTo(Pos(b)), Rng, rep);

            var sources = new List<KeyValuePair<SiteDef, BizState>>();
            foreach (SiteDef d in SitesList)
                if (Owned.TryGetValue(d.Id, out BizState s) && Supply.HasGoods(d.Type))
                {
                    if (d.Type == BizType.Warehouse) sources.Insert(0, new KeyValuePair<SiteDef, BizState>(d, s));
                    else sources.Add(new KeyValuePair<SiteDef, BizState>(d, s));
                }
            Supply.RunContracts(Contracts, sources, rep);

            // Lời mời hợp đồng mới (chỉ khi đã có cơ sở sản xuất)
            if (sources.Count > 0 && Contracts.Count < 6 && Rng.NextDouble() < 0.45)
            {
                Contract c = Supply.NewOffer(Rng, Prices, CityEconomy.Cycle(dayNo), CityEconomy.EventOf(dayNo));
                Contracts.Add(c);
                ModBus.PhoneMessage(c.Buyer, $"Can mua {c.QtyPerDay} {Goods.Info[c.Good].Unit} {Goods.Name(c.Good).ToLowerInvariant()}/ngay trong {c.DaysLeft} ngay, " +
                                             $"gia ${c.Price:0.##}. Nhan trong F9 > Hop dong si (con {c.Expire} ngay).");
            }
            return rep;
        }

        // ------------------------------------------------------------------ xe chở hàng của bạn

        internal static float CargoCapacity(Vehicle v)
        {
            if (v == null) return 0;
            switch (v.ClassType)
            {
                case VehicleClass.Industrial: return 5000f;
                case VehicleClass.Commercial: return 3000f;
                case VehicleClass.Vans: return 800f;
                case VehicleClass.OffRoad: case VehicleClass.SUVs: return 300f;
                case VehicleClass.Motorcycles: case VehicleClass.Cycles: return 0f;
                default: return 80f;
            }
        }

        /// <summary>Xe gần bạn dùng để chở hàng (xe vừa lái, trong 15m).</summary>
        internal Vehicle NearbyCargoVehicle()
        {
            Ped p = ModUtil.PlayerPed;
            Vehicle v = p.CurrentVehicle ?? p.LastVehicle;
            if (v == null || !v.Exists() || v.IsDead || v.Position.DistanceTo(p.Position) > 15f || CargoCapacity(v) <= 0) return null;
            return v;
        }

        internal GoodsStore CargoOf(Vehicle v)
        {
            string key = VehicleId.Of(v);
            if (!_cargo.TryGetValue(key, out GoodsStore g)) { g = new GoodsStore(); _cargo[key] = g; }
            return g;
        }

        /// <summary>Hoạt cảnh bê thùng hàng ngắn khi chất / dỡ.</summary>
        internal void CarryAnimation()
        {
            Ped p = ModUtil.PlayerPed;
            if (p.IsInVehicle() || !ModUtil.RequestAnimDict("anim@heists@box_carry@", 300)) return;
            p.Task.PlayAnimation("anim@heists@box_carry@", "idle", 8f, 1500, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
        }

        /// <summary>Đứng ở chợ đầu mối với xe chở hàng: E để bán cả xe (+10% so với giá thị trường).</summary>
        private bool MarketInteraction(Ped player)
        {
            if (player.IsInVehicle() || player.Position.DistanceTo(MarketPos) > 6f) return false;
            Vehicle v = NearbyCargoVehicle();
            GoodsStore cargo = v != null ? CargoOf(v) : null;
            if (cargo == null || cargo.IsEmpty())
            {
                ModUtil.HelpText("Cho dau moi: lai xe cho hang toi day de ban (+10% gia thi truong).");
                return true;
            }
            CycleKind c = CityEconomy.Cycle(Today);
            WeekEvent ev = CityEconomy.EventOf(Today);
            int value = (int)cargo.Value(g => Prices.Price(g, c, ev) * 1.1f);
            ModUtil.HelpText($"~INPUT_CONTEXT~ Ban toan bo hang tren xe (~${value:N0})");
            if (!Game.IsControlJustPressed(GTA.Control.Context)) return true;
            int total = 0;
            foreach (Good g in Goods.All) total += Supply.SellToMarket(cargo, g, cargo[g], Prices, c, ev, 0.1f);
            CarryAnimation();
            Game.Player.Money += total;
            SaveAll();
            Notification.Show($"~g~Da ban hang o cho dau moi: +${total:N0}~s~ (tien mat).");
            return true;
        }
    }
}
