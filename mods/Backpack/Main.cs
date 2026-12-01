using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Elements;
using LemonUI.Menus;

namespace Backpack
{
    /// <summary>
    /// Túi đeo: túi đeo chéo (+8 kg), balo (+15 kg), túi xách lớn (+30 kg) cho kho đồ trên người.
    ///  - Mua ở tiệm quần áo (Binco, Discount Store, Suburban, Ponsonbys: đứng ở cửa, nhấn E) hoặc đặt online trong app điện thoại.
    ///  - F7: đeo / đổi / tháo túi. Túi hiện trên người (ẩn khi ngồi xe).
    ///  - Mọi mod dùng kho đồ chung (săn bắn, cốp xe, cướp...) tự nhận sức chứa mới qua GtaMods.Core.Carry.
    /// </summary>
    public class Main : Script
    {
        private const string ModName = "Backpack";
        private const string SaveSection = "Backpack";
        private const int OnlineFee = 50;

        /// <summary>Cửa các tiệm quần áo (tọa độ ước lượng).</summary>
        private static readonly Vector3[] Shops =
        {
            new Vector3(425.6f, -806.0f, 29.5f),    // Binco Textile City
            new Vector3(-822.2f, -1074.1f, 11.3f),  // Binco Vespucci
            new Vector3(75.3f, -1392.9f, 29.4f),    // Discount Store Strawberry
            new Vector3(5.9f, 6511.4f, 31.9f),      // Discount Store Paleto
            new Vector3(1693.9f, 4822.8f, 42.1f),   // Discount Store Grapeseed
            new Vector3(1196.5f, 2709.5f, 38.2f),   // Discount Store Route 68
            new Vector3(125.8f, -223.9f, 54.6f),    // Suburban Hawick
            new Vector3(-1192.9f, -768.3f, 17.3f),  // Suburban Del Perro
            new Vector3(-3172.5f, 1048.1f, 20.9f),  // Suburban Chumash
            new Vector3(614.2f, 2762.8f, 42.1f),    // Suburban Harmony
            new Vector3(-709.0f, -153.3f, 37.4f),   // Ponsonbys Rockford
            new Vector3(-163.5f, -302.0f, 39.7f),   // Ponsonbys Burton
            new Vector3(-1450.7f, -237.3f, 49.8f),  // Ponsonbys Morningwood
        };

        private readonly Keys _menuKey;
        private readonly bool _showProp;
        private readonly float _defaultCarryKg;
        private readonly ObjectPool _pool = new ObjectPool();
        private readonly NativeMenu _menu;

        private string _character;
        private readonly HashSet<int> _owned = new HashSet<int>();
        private int _worn;
        private Prop _prop;
        private int _propBag;
        private bool _nearShop;
        private int _nextCheck;

        public Main()
        {
            _menuKey = Settings.GetValue("Keys", "Menu", Keys.F7);
            _showProp = Settings.GetValue("General", "ShowBagOnBody", true);
            _defaultCarryKg = Settings.GetValue("General", "BaseCarryKg", 30f);
            foreach (BagType b in BagRules.All)
            {
                string sec = "Bag" + b.Id;
                b.BonusKg = Settings.GetValue(sec, "BonusKg", b.BonusKg);
                b.Price = Settings.GetValue(sec, "Price", b.Price);
                b.Model = Settings.GetValue(sec, "Model", b.Model);
                b.Bone = Settings.GetValue(sec, "Bone", b.Bone);
                b.X = Settings.GetValue(sec, "X", b.X); b.Y = Settings.GetValue(sec, "Y", b.Y); b.Z = Settings.GetValue(sec, "Z", b.Z);
                b.RX = Settings.GetValue(sec, "RotX", b.RX); b.RY = Settings.GetValue(sec, "RotY", b.RY); b.RZ = Settings.GetValue(sec, "RotZ", b.RZ);
            }

            _menu = new NativeMenu("Tui do", "Tui deo")
            {
                Banner = new ScaledRectangle(PointF.Empty, SizeF.Empty) { Color = Color.FromArgb(255, 150, 90, 20) },
            };
            _pool.Add(_menu);

            ModBus.RegisterPhoneApp("backpack", "Tui do", unchecked((int)0xFFB8701A), PhoneItems);
            // Cất túi vào cốp xe / tủ đồ (mod TrunkInventory) và lấy lại
            Carry.TakeOffBag = TakeOffForStorage;
            Carry.GiveBag = id => { EnsureCharacter(); if (BagRules.ById(id) == null) return false; _owned.Add(id); Wear(id); Save(); return true; };
            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) =>
            {
                Save();
                RemoveProp();
                Carry.SetBonus(0f, "");
                Carry.TakeOffBag = null;
                Carry.GiveBag = null;
                ModBus.UnregisterPhoneApp("backpack");
                SaveManager.Flush();
            };
        }

        // ------------------------------------------------------------------ dữ liệu

        private void EnsureCharacter()
        {
            string who = Character.Current;
            if (who == _character) return;
            Save();
            _character = who;
            BagRules.Parse(SaveManager.Get(SaveSection, who, ""), _owned, out _worn);
            Apply();
        }

        private void Save()
        {
            if (_character == null) return;
            SaveManager.Set(SaveSection, _character, BagRules.Serialize(_owned, _worn));
        }

        /// <summary>Áp sức chứa túi đang đeo vào kho trên người và cập nhật túi hiển thị.</summary>
        private void Apply()
        {
            BagType b = BagRules.ById(_worn);
            Carry.SetBonus(b?.BonusKg ?? 0f, b?.Name ?? "");
            RemoveProp();
        }

        private Container PlayerBag() =>
            WeaponRules.PlayerContainer?.Invoke() ?? Inventory.TryGetLoaded(Inventory.PlayerContainerId(Character.Current))
            ?? Inventory.Get(Inventory.PlayerContainerId(Character.Current), _defaultCarryKg, true);

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            _pool.Process();
            EnsureCharacter();
            SaveManager.Tick();
            Ped player = ModUtil.PlayerPed;

            if (ModUtil.Every(ref _nextCheck, 500))
            {
                UpdateProp(player);
                _nearShop = false;
                if (!player.IsInVehicle() && !ModUtil.ShouldPause())
                    foreach (Vector3 s in Shops)
                        if (s.DistanceTo(player.Position) < 4f) { _nearShop = true; break; }
            }

            if (_nearShop && !_pool.AreAnyVisible)
            {
                ModUtil.HelpText("~INPUT_CONTEXT~ Xem tui deo (tang suc chua do mang theo)");
                if (Game.IsControlJustPressed(GTA.Control.Context)) OpenMenu(atShop: true);
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _menuKey) return;
            if (_pool.AreAnyVisible) { _pool.HideAll(); return; }
            OpenMenu(atShop: false);
        }

        // ------------------------------------------------------------------ túi hiện trên người

        private void UpdateProp(Ped player)
        {
            BagType b = BagRules.ById(_worn);
            bool want = _showProp && b != null && player.Exists() && !player.IsDead && !player.IsInVehicle() && !Cutscene.IsPlaying;
            if (!want) { RemoveProp(); return; }
            if (_prop != null && _prop.Exists() && _propBag == b.Id && _prop.IsAttachedTo(player)) return;
            RemoveProp();
            _prop = ModUtil.SpawnProp(b.Model, player.Position + new Vector3(0, 0, 1f));
            if (_prop == null) return; // không có model: vẫn được cộng sức chứa, chỉ không hiện túi
            _propBag = b.Id;
            _prop.IsCollisionEnabled = false;
            Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, _prop, player, Function.Call<int>(Hash.GET_PED_BONE_INDEX, player, b.Bone),
                b.X, b.Y, b.Z, b.RX, b.RY, b.RZ, true, true, false, true, 1, true);
        }

        private void RemoveProp()
        {
            if (_prop != null && _prop.Exists()) _prop.Delete();
            _prop = null;
            _propBag = 0;
        }

        // ------------------------------------------------------------------ menu F7 / tiệm quần áo

        private void OpenMenu(bool atShop)
        {
            EnsureCharacter();
            _menu.Clear();
            Container c = PlayerBag();
            BagType worn = BagRules.ById(_worn);
            _menu.Name = $"Dang mang {c.Weight:0.#}/{c.MaxWeight:0} kg";
            _menu.Add(new NativeItem("Dang deo", worn == null ? "Khong deo tui." : $"{worn.Name}: +{worn.BonusKg:0} kg suc chua.")
            { AltTitle = worn?.Name ?? "Khong co" });

            _menu.Add(new NativeSeparatorItem(atShop ? "Tiem quan ao" : "Tui cua ban / dat online"));
            foreach (BagType b in BagRules.All)
            {
                BagType bag = b;
                bool own = _owned.Contains(b.Id), wearing = _worn == b.Id;
                string alt = wearing ? "~g~Dang deo~s~" : own ? "Deo" : atShop ? $"${b.Price:N0}" : $"${b.Price + OnlineFee:N0} online";
                var item = new NativeItem($"{b.Name} (+{b.BonusKg:0} kg)", b.Desc + (own ? "" : atShop ? " Mua va deo ngay." : $" Dat online: them ${OnlineFee} phi giao, giao ngay."))
                { AltTitle = alt, Enabled = !wearing };
                item.Activated += (o, e) =>
                {
                    if (!_owned.Contains(bag.Id))
                    {
                        int price = bag.Price + (atShop ? 0 : OnlineFee);
                        if (!Pay(price)) { Notification.Show($"~r~Khong du tien~s~ (${price:N0})."); return; }
                        _owned.Add(bag.Id);
                        Notification.Show($"~g~Da mua {bag.Name}.");
                    }
                    Wear(bag.Id);
                    OpenMenu(atShop);
                };
                _menu.Add(item);
            }

            if (worn != null)
            {
                var off = new NativeItem("Thao tui", "Do dang mang phai nam trong suc chua khi khong deo tui.");
                off.Activated += (o, e) => { Wear(0); OpenMenu(atShop); };
                _menu.Add(off);
            }
            _menu.Visible = true;
        }

        private void Wear(int id)
        {
            Container c = PlayerBag();
            float baseKg = c.MaxWeight - Carry.BonusKg;
            if (!BagRules.CanSwitch(c.Weight, baseKg, id, out float cap))
            {
                Notification.Show($"~o~Dang mang {c.Weight:0.#} kg~s~, nhieu hon suc chua {cap:0} kg neu doi tui. Cat bot do vao cop xe / tu do truoc.");
                return;
            }
            _worn = id;
            Apply();
            Save();
            BagType b = BagRules.ById(id);
            Notification.Show(b == null ? $"Da thao tui. Suc chua: {cap:0} kg." : $"Da deo {b.Name}. Suc chua: {cap:0} kg.");
        }

        /// <summary>Tháo túi để cất vào kho: túi rời khỏi người (không còn trong danh sách túi đang có) cho tới khi lấy ra.</summary>
        private int TakeOffForStorage()
        {
            EnsureCharacter();
            if (_worn == 0) return 0;
            Container c = PlayerBag();
            float baseKg = c.MaxWeight - Carry.BonusKg;
            if (!BagRules.CanSwitch(c.Weight, baseKg, 0, out float cap))
            {
                Notification.Show($"~o~Trong tui con nhieu do~s~ ({c.Weight:0.#} kg > {cap:0} kg khi khong deo tui). Cat bot do vao kho truoc.");
                return 0;
            }
            int id = _worn;
            _owned.Remove(id);
            _worn = 0;
            Apply();
            Save();
            return id;
        }

        private static bool Pay(int amount)
        {
            bool? bank = ModBus.TryPayFromBank(amount);
            if (bank == true) return true;
            if (Game.Player.Money < amount) return false;
            Game.Player.Money -= amount;
            return true;
        }

        // ------------------------------------------------------------------ app điện thoại

        private List<Tuple<string, string, Action>> PhoneItems()
        {
            EnsureCharacter();
            Container c = PlayerBag();
            BagType worn = BagRules.ById(_worn);
            var l = new List<Tuple<string, string, Action>>
            {
                Tuple.Create($"Dang mang {c.Weight:0.#}/{c.MaxWeight:0} kg", worn == null ? "Khong deo tui - F7 de chon" : $"Dang deo {worn.Name} (+{worn.BonusKg:0} kg)", (Action)null),
            };
            foreach (BagType b in BagRules.All)
            {
                BagType bag = b;
                bool own = _owned.Contains(b.Id);
                if (_worn == b.Id) continue;
                l.Add(Tuple.Create(own ? $"Deo {b.Name}" : $"Dat online {b.Name}", own ? $"+{b.BonusKg:0} kg" : $"${b.Price + OnlineFee:N0} (gom ${OnlineFee} phi giao), +{b.BonusKg:0} kg",
                    (Action)(() =>
                    {
                        if (!_owned.Contains(bag.Id))
                        {
                            if (!Pay(bag.Price + OnlineFee)) { Notification.Show("~r~Khong du tien."); return; }
                            _owned.Add(bag.Id);
                        }
                        Wear(bag.Id);
                    })));
            }
            if (worn != null) l.Add(Tuple.Create("Thao tui", "", (Action)(() => Wear(0))));
            return l;
        }
    }
}
