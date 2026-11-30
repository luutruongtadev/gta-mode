using System;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.UI;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Menus;

namespace HuntingFishing
{
    /// <summary>
    /// Săn bắn &amp; câu cá. Bán thịt, da tại đại lý thu mua; bán cá tại chợ cá.
    /// Kết hợp WildAnimals: thú hoang do WildAnimals sinh ra đều săn được, và còi gọi thú nhờ WildAnimals sinh thú.
    /// </summary>
    public class Main : Script
    {
        private sealed class Shop
        {
            public string Name;
            public Vector3 Pos;
            public bool BuysGame;   // thịt + da
            public bool BuysFish;
            public Blip Blip;
        }

        private readonly Shop[] _shops =
        {
            new Shop { Name = "Dai ly thu mua Sandy Shores", Pos = new Vector3(1693.4f, 3759.5f, 34.7f), BuysGame = true },
            new Shop { Name = "Dai ly thu mua Paleto Bay", Pos = new Vector3(-330.2f, 6083.8f, 31.5f), BuysGame = true },
            new Shop { Name = "Cho ca Del Perro", Pos = new Vector3(-1816.6f, -1193.7f, 14.3f), BuysFish = true },
            new Shop { Name = "Cho ca Galilee (ho Alamo)", Pos = new Vector3(1299.0f, 4216.0f, 33.9f), BuysFish = true, BuysGame = true },
            new Shop { Name = "Cho ca Paleto Cove", Pos = new Vector3(-275.5f, 6635.8f, 7.4f), BuysFish = true },
        };

        private readonly Inventory _inv;
        private readonly Hunting _hunting;
        private readonly Fishing _fishing;
        private readonly Keys _fishKey, _callKey, _bagKey;

        private readonly ObjectPool _pool = new ObjectPool();
        private readonly NativeMenu _shopMenu, _bagMenu;
        private Shop _openShop;

        public Main()
        {
            _fishKey = Settings.GetValue("Keys", "Fish", Keys.U);
            _callKey = Settings.GetValue("Keys", "AnimalCall", Keys.B);
            _bagKey = Settings.GetValue("Keys", "Bag", Keys.I);

            _inv = new Inventory(BaseDirectory, Settings.GetValue("General", "BagSize", 25));
            _hunting = new Hunting(_inv, Settings.GetValue("Hunting", "RequireKnife", false),
                Settings.GetValue("Hunting", "CallCooldownSeconds", 90) * 1000);
            _fishing = new Fishing(_inv, _fishKey);

            _shopMenu = new NativeMenu("Thu mua", "");
            _bagMenu = new NativeMenu("Tui do", "Do san & ca");
            _pool.Add(_shopMenu);
            _pool.Add(_bagMenu);

            foreach (Shop s in _shops)
            {
                s.Blip = World.CreateBlip(s.Pos);
                s.Blip.Sprite = s.BuysFish && !s.BuysGame ? (BlipSprite)68 /* radar_fishing */ : BlipSprite.Hunting;
                s.Blip.Color = BlipColor.Green;
                s.Blip.Scale = 0.8f;
                s.Blip.IsShortRange = true;
                s.Blip.Name = s.Name;
            }

            Tick += Perf.Wrap("HuntingFishing", OnTick);
            KeyDown += OnKeyDown;
            Aborted += (s, e) =>
            {
                _fishing.Stop(null);
                _hunting.Cleanup();
                foreach (Shop shop in _shops) if (shop.Blip != null && shop.Blip.Exists()) shop.Blip.Delete();
            };
        }

        private void OnTick(object sender, EventArgs e)
        {
            _inv.EnsureCharacter();
            _pool.Process();

            Ped player = ModUtil.PlayerPed;
            _fishing.Update();
            if (!_fishing.Active && !_pool.AreAnyVisible) _hunting.Update();

            if (_shopMenu.Visible && (_openShop == null || player.Position.DistanceTo(_openShop.Pos) > 4f)) _shopMenu.Visible = false;

            if (!_pool.AreAnyVisible && !player.IsInVehicle())
            {
                Shop shop = _shops.FirstOrDefault(s => s.Pos.DistanceTo(player.Position) < 2.5f);
                if (shop != null)
                {
                    ModUtil.HelpText($"Nhan ~INPUT_CONTEXT~ de ban hang cho {shop.Name}");
                    if (Game.IsControlJustPressed(GTA.Control.Context)) OpenShop(shop);
                }
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (ModUtil.PlayerPed.IsDead) return;
            if (e.KeyCode == _fishKey) _fishing.OnKey();
            else if (e.KeyCode == _callKey && !_fishing.Active) _hunting.UseCall();
            else if (e.KeyCode == _bagKey) ToggleBag();
        }

        // ------------------------------------------------------------------ túi đồ & cửa hàng

        private void ToggleBag()
        {
            if (_bagMenu.Visible) { _bagMenu.Visible = false; return; }
            _bagMenu.Clear();
            _bagMenu.Name = $"{_inv.Count}/{_inv.Max} mon - tong ${_inv.Items.Sum(i => i.Value):N0}";
            if (_inv.Count == 0) _bagMenu.Add(new NativeItem("(Trong)", "Di san ban hoac cau ca"));
            foreach (var g in _inv.Items.GroupBy(i => i.Kind))
            {
                _bagMenu.Add(new NativeSeparatorItem(KindName(g.Key)));
                foreach (Item i in g) _bagMenu.Add(new NativeItem(i.Name) { AltTitle = $"${i.Value}" });
            }
            _bagMenu.Visible = true;
        }

        private static string KindName(ItemKind k) => k == ItemKind.Meat ? "Thit" : k == ItemKind.Pelt ? "Da / long" : "Ca";

        private bool Accepts(Shop shop, Item i) => i.Kind == ItemKind.Fish ? shop.BuysFish : shop.BuysGame;

        private void OpenShop(Shop shop)
        {
            _openShop = shop;
            _shopMenu.Clear();
            _shopMenu.Name = shop.Name;

            var sellable = _inv.Items.Where(i => Accepts(shop, i)).ToList();
            if (sellable.Count == 0)
            {
                string wants = shop.BuysFish && shop.BuysGame ? "thit, da va ca" : shop.BuysFish ? "ca" : "thit va da thu";
                _shopMenu.Add(new NativeItem("Khong co gi de ban", $"Noi nay thu mua {wants}."));
            }
            else
            {
                var all = new NativeItem($"Ban tat ca ({sellable.Count} mon)", "") { AltTitle = $"${sellable.Sum(i => i.Value):N0}" };
                all.Activated += (s, e) => Sell(shop, _ => true);
                _shopMenu.Add(all);

                foreach (var g in sellable.GroupBy(i => i.Kind))
                {
                    ItemKind kind = g.Key;
                    var item = new NativeItem($"Ban {KindName(kind).ToLower()} ({g.Count()} mon)", "") { AltTitle = $"${g.Sum(i => i.Value):N0}" };
                    item.Activated += (s, e) => Sell(shop, i => i.Kind == kind);
                    _shopMenu.Add(item);
                }
            }
            _shopMenu.Visible = true;
        }

        private void Sell(Shop shop, Func<Item, bool> filter)
        {
            int money = _inv.Sell(i => Accepts(shop, i) && filter(i));
            if (money > 0)
            {
                Game.Player.Money += money;
                Notification.Show($"~g~Da ban duoc ${money:N0}");
            }
            OpenShop(shop);
        }
    }
}
