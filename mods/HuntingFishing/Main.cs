using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.UI;
using GtaMods.Core;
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

        private readonly LootBag _inv;
        private readonly float _shopVehicleRange;
        private string _lastCharacter;
        private int _nextCharCheck;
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

            // Túi đồ nay là kho đồ chung (GtaMods.Core), tính theo kg
            _inv = new LootBag(BaseDirectory, Settings.GetValue("General", "CarryWeightKgWithoutWeaponSystem", 30f),
                Settings.GetValue("General", "OverflowVehicleRange", 50f));
            _shopVehicleRange = Settings.GetValue("General", "ShopVehicleRange", 30f);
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

            Tick += Perf.Wrap(this, "HuntingFishing", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) =>
            {
                _fishing.Stop(null);
                _hunting.Cleanup();
                foreach (Shop shop in _shops) if (shop.Blip != null && shop.Blip.Exists()) shop.Blip.Delete();
            };
        }

        private void OnTick(object sender, EventArgs e)
        {
            // Đổi nhân vật -> chuyển túi cũ của nhân vật đó (một lần); lưu file theo lô
            if (ModUtil.Every(ref _nextCharCheck, 1000))
            {
                string who = Character.Current;
                if (who != _lastCharacter) { _lastCharacter = who; _inv.MigrateCurrentCharacter(); }
                SaveManager.Tick();
            }
            _pool.Process();

            Ped player = ModUtil.PlayerPed;
            // An toàn: không săn / câu / lột da khi đang làm nhiệm vụ hoặc cutscene (không xóa thú của nhiệm vụ)
            if (ModUtil.ShouldPause())
            {
                if (_fishing.Active) _fishing.Stop(null);
                return;
            }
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
            if (ModUtil.PlayerPed.IsDead || ModUtil.ShouldPause()) return;
            if (e.KeyCode == _fishKey) _fishing.OnKey();
            else if (e.KeyCode == _callKey && !_fishing.Active) _hunting.UseCall();
            else if (e.KeyCode == _bagKey && !ModBus.HasFlag("Backpack")) ToggleBag(); // có Backpack: phím I mở vòng túi đồ của Backpack
        }

        // ------------------------------------------------------------------ túi đồ & cửa hàng

        private void ToggleBag()
        {
            if (_bagMenu.Visible) { _bagMenu.Visible = false; return; }
            _bagMenu.Clear();
            List<Item> items = new List<Item>(_inv.Items);
            _bagMenu.Name = $"Dang mang {_inv.WeightText} - do san/cau ${items.Sum(i => i.Value):N0}";
            if (items.Count == 0) _bagMenu.Add(new NativeItem("(Trong)", "Di san ban hoac cau ca. Do trong cop xe xem bang cach mo cop."));
            foreach (var g in items.GroupBy(i => i.Kind))
            {
                _bagMenu.Add(new NativeSeparatorItem(KindName(g.Key)));
                foreach (Item i in g) _bagMenu.Add(new NativeItem(i.Name, $"{i.Kg:0.0} kg") { AltTitle = $"${i.Value}" });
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

            // Bán được cả đồ trên người lẫn đồ trong cốp xe / khoang thuyền đậu gần (cá ngừ, cá kiếm không vác tay được)
            Container vehicle = _inv.NearbyVehicleStorage(_shopVehicleRange, out string vname);
            var sellable = new List<Item>(_inv.Items).Where(i => Accepts(shop, i)).ToList();
            if (vehicle != null) sellable.AddRange(new List<Item>(_inv.ItemsIn(vehicle)).Where(i => Accepts(shop, i)));
            if (vehicle != null) _shopMenu.Name = $"{shop.Name} (gom ca {vname})";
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
            Container vehicle = _inv.NearbyVehicleStorage(_shopVehicleRange, out _);
            int money = _inv.Sell(new[] { _inv.Bag, vehicle }, i => Accepts(shop, i) && filter(i));
            if (money > 0)
            {
                Game.Player.Money += money;
                Notification.Show($"~g~Da ban duoc ${money:N0}");
            }
            OpenShop(shop);
        }
    }
}
