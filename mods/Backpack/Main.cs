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
    public partial class Main : Script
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

        private readonly Keys _menuKey, _wheelKey;
        private readonly RadialMenu _wheel = new RadialMenu { Title = "TUI DO" };
        private readonly RadialMenu _actions = new RadialMenu { Title = "LAM GI?" };
        private ItemStack _picked;
        private readonly bool _showProp;
        private readonly float _defaultCarryKg;
        private readonly ObjectPool _pool = new ObjectPool();
        private readonly NativeMenu _menu;

        private string _character;
        private readonly HashSet<int> _owned = new HashSet<int>();
        private int _worn, _lastWorn;
        private Prop _prop;
        private int _propBag;
        private bool _nearShop;
        private int _nextCheck;

        public Main()
        {
            _menuKey = Settings.GetValue("Keys", "Menu", Keys.F7);
            _wheelKey = Settings.GetValue("Keys", "BagWheel", Keys.I);
            _wheel.Confirmed = it => { _picked = it.Tag as ItemStack; if (_picked != null) OpenActions(); };
            _actions.Confirmed = DoAction;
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

            InitGrid();
            ModBus.RegisterPhoneApp("backpack", "Tui do", unchecked((int)0xFFB8701A), PhoneItems);
            // Cất túi vào cốp xe / tủ đồ (mod TrunkInventory) và lấy lại
            Carry.TakeOffBag = TakeOffForStorage;
            // Vòng phụ kiện (QuickMask): đeo / tháo túi nhanh, nhớ túi vừa tháo
            ModBus.RegisterAction("Backpack.Toggle", () =>
            {
                EnsureCharacter();
                if (_worn != 0) { _lastWorn = _worn; Wear(0); }
                else if (_owned.Contains(_lastWorn)) Wear(_lastWorn);
                else foreach (int id in _owned) { Wear(id); break; }
            });
            Carry.GiveBag = id => { EnsureCharacter(); if (BagRules.ById(id) == null) return false; _owned.Add(id); Wear(id); Save(); return true; };
            ModBus.SetFlag("Backpack", true);
            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            KeyUp += Perf.WrapKey(GetType().Namespace, OnKeyUp);
            Aborted += (s, e) =>
            {
                _fitting = false;
                Save();
                RemoveProp();
                Carry.SetBonus(0f, "");
                Carry.TakeOffBag = null;
                ModBus.RegisterAction("Backpack.Toggle", null);
                Carry.GiveBag = null;
                ModBus.UnregisterPhoneApp("backpack");
                ModBus.SetFlag("Backpack", false);
                _wheel.Close(false); _actions.Close(false); _grid.Close();
                WorldItems.Shutdown();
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
            if (_grid.Visible) { UpdateGrid(player); return; }
            if (TickFit(player)) { if (ModUtil.Every(ref _nextCheck, 500)) UpdateProp(player); return; }
            if (!GridUI.AnyOpen) WorldItems.Update(); // cốp xe dạng lưới đang mở: không nhắc "E nhat"


            // Vòng túi đồ (giữ I) và vòng hành động (Enter / chuột trái để chọn, Backspace / chuột phải để bỏ)
            if (_wheel.Visible) { if (player.IsDead || ModUtil.ShouldPause()) _wheel.Close(false); else _wheel.Draw(); }
            if (_actions.Visible)
            {
                _actions.Draw();
                if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 24) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 201)) _actions.Close(true);
                else if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 25) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 202)) _actions.Close(false);
            }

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
            if (FitKeyDown(e)) return;
            if (_wheel.Visible || _actions.Visible)
            {
                RadialMenu m = _actions.Visible ? _actions : _wheel;
                if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up) m.Step(-1);
                else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down) m.Step(1);
                return;
            }
            if (_grid.Visible || GridUI.AnyOpen) return;
            if (e.KeyCode == _wheelKey && !_pool.AreAnyVisible && !ModUtil.PlayerPed.IsDead && !ModUtil.ShouldPause()) { _wheelAt = Environment.TickCount; OpenWheel(); return; }
            if (e.KeyCode != _menuKey) return;
            if (_pool.AreAnyVisible) { _pool.HideAll(); return; }
            OpenMenu(atShop: false);
        }

        private void OnKeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _wheelKey || !_wheel.Visible) return;
            // Bấm nhanh I (dưới 0,25 giây): mở túi dạng ô lưới; giữ rồi thả: chọn món trên vòng
            if (Environment.TickCount - _wheelAt < 250) { _wheel.Close(false); OpenGrid(); }
            else _wheel.Close(true);
        }

        // ------------------------------------------------------------------ vòng túi đồ

        private static string IconOf(ItemStack s)
        {
            if (s.Id.StartsWith("val:")) return "$$";
            if (s.Id == Inventory.MeatId) return "Th";
            if (s.Id == Inventory.PeltId) return "Da";
            if (s.Id == Inventory.FishId) return "Ca";
            if (s.Id.StartsWith("bag:")) return "Tu";
            if (s.Id.StartsWith("loot:cashbag")) return "$";
            string n = Inventory.DisplayName(s);
            return n.Length >= 2 ? n.Substring(0, 2) : n;
        }

        private void OpenWheel()
        {
            Container c = PlayerBag();
            _wheel.Items.Clear();
            BagType worn = BagRules.ById(_worn);
            _wheel.Title = $"TUI DO  {c.Weight:0.#}/{c.MaxWeight:0} KG";
            _wheel.Footer = "Chuot / mui ten: chon   -   Tha phim " + _wheelKey + ": chon mon   -   Bam nhanh " + _wheelKey + ": xem dang luoi, keo tha" + (worn != null ? $"   -   Dang deo {worn.Name}" : "");
            int shown = 0;
            foreach (ItemStack s in c.Items)
            {
                if (Inventory.IsWeaponItem(s.Id, out _) || Inventory.IsAmmoItem(s.Id, out _) || s.Id == Inventory.CashId) continue;
                if (shown == 12) break;
                int value = Inventory.ValueOf(s);
                bool hot = s.Data.TryGetValue("hot", out string h) && long.TryParse(h, out long until) && until > GameMinute();
                _wheel.Items.Add(new RadialItem
                {
                    Title = Fit(Inventory.DisplayName(s), 14),
                    Sub = $"{Inventory.StackWeight(s):0.##} kg" + (value > 0 ? $"  -  ~${value:N0}" : "") + (s.Quantity > 1 ? $"  -  x{s.Quantity}" : "") + (hot ? "  -  ~r~DO NONG~s~" : ""),
                    Icon = IconOf(s),
                    ItemId = s.Id,
                    Color = s.Id.StartsWith("val:") ? Color.FromArgb(255, 150, 110, 20) : s.Id.StartsWith("loot:") ? Color.FromArgb(255, 40, 120, 60) : Color.FromArgb(255, 70, 80, 100),
                    Tag = s,
                });
                shown++;
            }
            _wheel.Open();
        }

        private static long GameMinute() => (long)(World.CurrentDate - new DateTime(2000, 1, 1)).TotalMinutes;

        private static string Fit(string s, int max) => s.Length <= max ? s : s.Substring(0, max - 2) + "..";

        private void OpenActions()
        {
            _actions.Items.Clear();
            _actions.Title = Fit(Inventory.DisplayName(_picked), 22).ToUpperInvariant();
            _actions.Footer = "Chuot / mui ten: chon   -   Enter / chuot trai: lam   -   Backspace / chuot phai: thoi";
            _actions.Items.Add(new RadialItem { Title = "Vut xuong", Sub = "Dat mon nay xuong dat truoc mat (nhat lai duoc trong vai phut).", Icon = "v", Tag = "drop", Color = Color.FromArgb(255, 150, 60, 50) });
            _actions.Items.Add(new RadialItem { Title = "Xem", Sub = "Xem chi tiet mon do.", Icon = "?", Tag = "info", Color = Color.FromArgb(255, 50, 90, 150) });
            _actions.Items.Add(new RadialItem { Title = "Thoi", Sub = "", Icon = "x", Tag = "cancel" });
            _actions.Open();
        }

        private void DoAction(RadialItem it)
        {
            ItemStack s = _picked;
            _picked = null;
            if (s == null) return;
            Container c = PlayerBag();
            switch (it.Tag as string)
            {
                case "drop":
                    if (!Inventory.RemoveStack(c, s)) return;
                    Ped p = ModUtil.PlayerPed;
                    if (ModUtil.RequestAnimDict("pickup_object", 300)) p.Task.PlayAnimation("pickup_object", "putdown_low", 8f, 1000, AnimationFlags.None);
                    WorldItems.Place(s, p.Position + p.ForwardVector * 0.8f);
                    Notification.Show($"Da vut {Inventory.DisplayName(s)} xuong dat.");
                    break;
                case "info":
                    int value = Inventory.ValueOf(s);
                    Notification.Show($"~b~{Inventory.DisplayName(s)}~s~~n~{Inventory.StackWeight(s):0.##} kg" + (value > 0 ? $", gia tri khoang ${value:N0}" : "") +
                                      (s.Quantity > 1 ? $", so luong {s.Quantity}" : ""));
                    break;
            }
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
            AttachBag(player, b, FitFor(b));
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
                var fit = new NativeItem("Chinh vi tri tui", "Tui bi lech / xuyen nguoi: chinh ngay tren nguoi nhan vat, luu rieng cho tung nhan vat.");
                fit.Activated += (o, e) => StartFit();
                _menu.Add(fit);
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
