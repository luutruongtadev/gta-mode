using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Menus;

namespace TrunkInventory
{
    /// <summary>
    /// Kho đồ cốp xe (đặc tả mục 4), dùng Inventory chung của GtaMods.Core:
    ///  - Đứng sau đuôi xe nhấn E: mở cốp (cửa cốp mở thật), menu cất / lấy.
    ///  - Mỗi xe một kho riêng, định danh bằng model + biển số (không dùng entity handle).
    ///  - Cất / lấy: vũ khí (giữ độ bền), đạn theo loại, tiền mặt, chiến lợi phẩm & vật phẩm khác.
    ///  - Sức chứa (kg) theo loại xe; trọng lượng người mang theo WeaponSystem (nếu cài).
    ///  - Xe bị khóa (không phải xe của bạn) thì không mở được cốp.
    ///  - Cốp xe quan trọng (xe cá nhân / xe bạn vừa lái) được lưu qua các lần chơi.
    ///  - Xe bị phá hủy: mất đồ trong cốp (tùy cấu hình).
    ///  - Tủ đồ ở nhà Michael / Franklin / Trevor dùng cùng menu.
    /// </summary>
    public partial class Main : Script
    {
        private const string ModName = "TrunkInventory";
        private static readonly int[] AmmoAmounts = { 10, 50, 100, 250 };
        private static readonly int[] CashAmounts = { 100, 500, 1000, 5000 };

        private static readonly WeaponHash[] AllWeapons = ((WeaponHash[])Enum.GetValues(typeof(WeaponHash)))
            .Where(h => h != WeaponHash.Unarmed).Distinct().ToArray();

        private readonly float _defaultCarryKg;
        private readonly bool _loseOnDestroy;

        private readonly ObjectPool _pool = new ObjectPool();
        private readonly NativeMenu _menu;

        private Container _storage;
        private string _storageName;
        private Vehicle _openVehicle;
        private GTA.Math.Vector3 _openPos;

        private Vehicle _nearTrunk;
        private int _nearHome = -1, _announcedHome = -1;
        private readonly System.Windows.Forms.Keys _homeKey, _trunkKey;
        private readonly float _homeRadius;
        private readonly bool _animations;
        private int _nextNearCheck, _nextDestroyCheck, _nextSave;
        private readonly HashSet<int> _destroyedHandled = new HashSet<int>();

        public Main()
        {
            _defaultCarryKg = Settings.GetValue("Inventory", "CarryWeightKgWithoutWeaponSystem", 30f);
            _loseOnDestroy = Features.Feature(ModName, "LoseItemsOnDestroy") && Settings.GetValue("Inventory", "LoseItemsOnDestroy", true);
            _homeKey = Settings.GetValue("Keys", "HomeLocker", System.Windows.Forms.Keys.G);
            _trunkKey = Settings.GetValue("Keys", "Trunk", System.Windows.Forms.Keys.E);
            _homeRadius = Settings.GetValue("Inventory", "HomeRadius", 25f);
            _animations = Settings.GetValue("Inventory", "Animations", true);
            _gridOn = Settings.GetValue("Inventory", "GridUI", true);
            _promptOn = Settings.GetValue("Inventory", "PromptUI", true);
            _breakMs = (int)(Math.Max(0.5f, Settings.GetValue("Inventory", "BreakInSeconds", 4f)) * 1000f);
            _breakAlarmChance = Settings.GetValue("Inventory", "BreakInAlarmChance", 50);
            InitGrid();

            _menu = new NativeMenu("Cop xe", "");
            _pool.Add(_menu);
            _menu.Closed += (s, e) => CloseStorage();

            ModBus.SetFlag(ModName, true);
            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) => { _tstate = TState.None; _grid.Close(); CloseStorage(); ReleaseAllBodies(); ModBus.SetFlag(ModName, false); SaveManager.Flush(); };
        }

        private Container PlayerContainer() =>
            WeaponRules.PlayerContainer?.Invoke() ?? Inventory.Get(Inventory.PlayerContainerId(Character.Current), _defaultCarryKg, true);

        /// <summary>Tên phím dễ hiểu: .NET gọi Page Down là "Next", Page Up là "Prior".</summary>
        private static string KeyName(System.Windows.Forms.Keys k) =>
            k == System.Windows.Forms.Keys.Next ? "Page Down" : k == System.Windows.Forms.Keys.Prior ? "Page Up" : k.ToString();

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            _pool.Process();
            Ped player = ModUtil.PlayerPed;
            Migration.RunOnce();
            if (ModUtil.Every(ref _nextSave, 1000)) SaveManager.Tick();

            if (_grid.Visible)
            {
                bool far = player.Position.DistanceTo(_openPos) > 3.5f || player.IsInVehicle() || player.IsDead ||
                           (_openVehicle != null && (!_openVehicle.Exists() || _openVehicle.IsDead));
                if (far) _grid.Close();
                else UpdateGrid();
                return;
            }
            if (_menu.Visible)
            {
                bool tooFar = player.Position.DistanceTo(_openPos) > 3.5f || player.IsInVehicle() || player.IsDead ||
                              (_openVehicle != null && (!_openVehicle.Exists() || _openVehicle.IsDead));
                if (tooFar) _menu.Visible = false;
                return;
            }
            CheckBodies();
            if (_tstate != TState.None) { TickPromptOpen(player); return; }
            if (player.IsDead || ModUtil.ShouldPause()) { if (_holdStart >= 0) CancelBreakIn(); return; }

            if (ModUtil.Every(ref _nextNearCheck, 200)) FindNearStorage(player);

            // Đứng ở cửa lái xe khóa: VehicleTheft đang hiện chữ thao tác của nó, không đè chữ cốp lên
            if (_promptOn && _nearTrunk != null && _nearTrunk.Exists() && !player.IsInVehicle() && !ModBus.HasFlag("VehicleTheft.DoorPrompt"))
                TickPromptClosed(player, _nearTrunk);
            else if (_holdStart >= 0) CancelBreakIn();
            if (!_promptOn && _nearTrunk != null && _nearTrunk.Exists() && !player.IsInVehicle())
            {
                bool useE = _trunkKey == System.Windows.Forms.Keys.E;
                string key = useE ? "~INPUT_CONTEXT~" : _trunkKey.ToString();
                ModUtil.HelpText(Trunks.IsBoat(_nearTrunk) ? $"Nhan {key} de mo khoang thuyen" : $"Nhan {key} de mo cop xe");
                if (useE && !GridUI.AnyOpen && Game.IsControlJustPressed(GTA.Control.Context)) OpenTrunk(_nearTrunk);
            }

            // Tủ đồ ở nhà: bấm phím riêng ở bất kỳ đâu trong nhà (không cần đứng đúng chỗ); nhắc một lần khi về nhà
            if (_nearHome >= 0 && _nearHome != _announcedHome)
            {
                _announcedHome = _nearHome;
                Notification.Show($"~b~{Trunks.Homes[_nearHome].Name}:~s~ nhan ~y~{KeyName(_homeKey)}~s~ de mo tu do.");
            }
            else if (_nearHome < 0) _announcedHome = -1;

            if (_loseOnDestroy && ModUtil.Every(ref _nextDestroyCheck, 2000)) CheckDestroyed();
        }

        private void FindNearStorage(Ped player)
        {
            _nearTrunk = null;
            _nearHome = -1;
            if (player.IsInVehicle()) return;
            for (int i = 0; i < Trunks.Homes.Length; i++)
                if (Trunks.Homes[i].Pos.DistanceTo(player.Position) < _homeRadius) { _nearHome = i; break; }
            foreach (Vehicle v in SharedScan.Vehicles(6f))
            {
                if (!Trunks.HasTrunk(v)) continue;
                if (Trunks.TrunkPosition(v).DistanceTo(player.Position) < Trunks.AccessRadius(v)) { _nearTrunk = v; return; }
            }
            if (_nearHome >= 0) return;
        }

        private void OnKeyDown(object sender, System.Windows.Forms.KeyEventArgs e)
        {
            Ped player = ModUtil.PlayerPed;
            if (_menu.Visible || _grid.Visible || GridUI.AnyOpen || _tstate != TState.None || player.IsDead || player.IsInVehicle() || ModUtil.ShouldPause()) return;
            if (!_promptOn && e.KeyCode == _trunkKey && _trunkKey != System.Windows.Forms.Keys.E && _nearTrunk != null && _nearTrunk.Exists())
            {
                OpenTrunk(_nearTrunk);
                return;
            }
            if (e.KeyCode == _homeKey)
            {
                FindNearStorage(player);
                if (_nearHome < 0) { Notification.Show("Tu do chi mo duoc khi ban o trong / gan nha cua nhan vat."); return; }
                _openVehicle = null;
                _openPos = player.Position;
                Open(Trunks.HomeContainer(), Trunks.Homes[_nearHome].Name);
            }
        }

        // ------------------------------------------------------------------ động tác

        /// <summary>Đứng quay mặt vào cốp, cúi lục đồ (lặp) trong lúc menu mở.</summary>
        private void StartRummage(Vehicle v)
        {
            if (!_animations) return;
            Ped p = ModUtil.PlayerPed;
            if (v != null) p.Heading = (Trunks.TrunkPosition(v) - p.Position).ToHeading();
            if (ModUtil.RequestAnimDict("mini@repair", 500))
                p.Task.PlayAnimation("mini@repair", "fixing_a_ped", 4f, -1, AnimationFlags.Loop);
        }

        private void StopRummage()
        {
            Ped p = ModUtil.PlayerPed;
            if (_animations && p.Exists() && ModUtil.IsPlayingAnim(p, "mini@repair", "fixing_a_ped")) p.Task.ClearAll();
        }

        /// <summary>Động tác đặt / lấy một món đồ (thân trên, chạy chồng lên động tác lục cốp).</summary>
        private void PlaceAnimation()
        {
            if (!_animations) return;
            Ped p = ModUtil.PlayerPed;
            if (ModUtil.RequestAnimDict("mp_common", 300))
                p.Task.PlayAnimation("mp_common", "givetake1_a", 8f, 1200, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
        }

        private void CheckDestroyed()
        {
            foreach (Vehicle v in SharedScan.Vehicles(80f))
            {
                if (!v.Exists() || !v.IsDead || !_destroyedHandled.Add(v.Handle)) continue;
                string id = Inventory.TrunkContainerId(VehicleId.Of(v));
                if (!Inventory.Exists(id)) continue;
                Container c = Inventory.TryGetLoaded(id);
                bool hadItems = c == null || c.Items.Count > 0;
                Inventory.Delete(id);
                if (hadItems && VehicleId.IsImportant(v)) Notification.Show($"~r~{v.LocalizedName} bi pha huy~s~ - do trong cop da mat.");
            }
            if (_destroyedHandled.Count > 300) _destroyedHandled.Clear();
        }

        // ------------------------------------------------------------------ mở / đóng

        private void OpenTrunk(Vehicle v)
        {
            if (VehicleId.IsLockedForPlayer(v)) { Notification.Show("~r~Xe bi khoa.~s~ Khong mo duoc cop."); return; }
            if (v.Doors.Contains(VehicleDoorIndex.Trunk)) v.Doors[VehicleDoorIndex.Trunk].Open(false, false);
            _openVehicle = v;
            _openPos = ModUtil.PlayerPed.Position;
            Open(Trunks.ContainerFor(v), Trunks.StorageName(v));
            StartRummage(v);
        }

        private void Open(Container storage, string name)
        {
            _storage = storage;
            _storageName = name;
            if (_gridOn) { OpenGrid(); return; }
            Rebuild();
            _menu.Visible = true;
        }

        private void CloseStorage()
        {
            // Đóng bảng kho mở từ menu cốp kiểu GTA 6: quay lại danh sách lựa chọn, cốp vẫn mở
            if (_tstate != TState.None && _openVehicle != null && _openVehicle.Exists())
            {
                _storage = null;
                StopRummage();
                _tstate = TState.Menu;
                BuildMenu();
                return;
            }
            if (_openVehicle != null && _openVehicle.Exists() && _openVehicle.Doors.Contains(VehicleDoorIndex.Trunk))
                _openVehicle.Doors[VehicleDoorIndex.Trunk].Close(false);
            _openVehicle = null;
            _storage = null;
            StopRummage();
        }

        // ------------------------------------------------------------------ menu

        private void Rebuild()
        {
            if (_storage == null || _tstate == TState.Loadout) return;
            Ped player = ModUtil.PlayerPed;
            Container me = PlayerContainer();
            int selected = _menu.SelectedIndex;
            _menu.Clear();
            _menu.BannerText.Text = _storageName.Length > 18 ? "Kho do" : _storageName;
            _menu.Name = $"Kho {_storage.Weight:0.0}/{_storage.MaxWeight:0} kg  |  Nguoi {me.Weight:0.0}/{me.MaxWeight:0} kg";

            // ---- Trên người
            _menu.Add(new NativeSeparatorItem("Tren nguoi - Enter de cat vao"));

            foreach (WeaponHash w in CarriedWeapons(player))
            {
                uint hash = (uint)w;
                WeaponCatalog.Ensure(hash);
                ItemStack stack = me.Find(Inventory.WeaponItemId(hash));
                var item = new NativeItem(Inventory.NameOf(Inventory.WeaponItemId(hash)), "Cat vu khi vao kho (dan van giu tren nguoi)")
                { AltTitle = stack != null ? $"{stack.GetFloat("dur", 100f):0}%" : "" };
                item.Activated += (s, e) => StoreWeapon(hash);
                _menu.Add(item);
            }

            foreach (uint ammoType in CarriedAmmoTypes(player))
            {
                int have = Function.Call<int>(Hash.GET_PED_AMMO_BY_TYPE, player, ammoType);
                if (have <= 0) continue;
                uint type = ammoType;
                AddAmountItem($"Cat {Inventory.NameOf(Inventory.AmmoItemId(type))}", $"Dang co {have} vien", AmmoAmounts, have, n => StoreAmmo(type, n));
            }

            // Túi đang đeo (mod Backpack): tháo ra cất vào kho
            if (Carry.TakeOffBag != null && Carry.BonusKg > 0)
            {
                var bagItem = new NativeItem($"Cat {Carry.BagName} vao kho", $"Thao tui dang deo (+{Carry.BonusKg:0} kg) va cat vao day. Do dang mang phai vua suc chua khi khong deo tui.");
                bagItem.Activated += (o, e) => StoreBag();
                _menu.Add(bagItem);
            }

            if (Game.Player.Money > 0)
                AddAmountItem("Cat tien mat", $"Dang co ${Game.Player.Money:N0}", CashAmounts, Game.Player.Money, StoreCash);

            foreach (ItemStack s in me.Items.ToList())
            {
                if (Inventory.IsWeaponItem(s.Id, out _) || Inventory.IsAmmoItem(s.Id, out _)) continue;
                ItemStack stack = s;
                var item = new NativeItem(Inventory.DisplayName(s), OtherDesc(s)) { AltTitle = OtherAlt(s) };
                item.Activated += (o, e) => MoveOther(me, _storage, stack);
                _menu.Add(item);
            }

            // ---- Trong kho
            _menu.Add(new NativeSeparatorItem($"Trong kho ({_storage.Items.Count}) - Enter de lay"));
            foreach (ItemStack s in _storage.Items.ToList())
            {
                ItemStack stack = s;
                if (Inventory.IsWeaponItem(s.Id, out uint wh))
                {
                    WeaponCatalog.Ensure(wh);
                    string block = player.Weapons.HasWeapon((WeaponHash)wh) ? "Ban da co vu khi nay" : WeaponRules.Check(wh);
                    var item = new NativeItem(Inventory.NameOf(s.Id), block != null ? $"~r~{block}" : "Lay vu khi")
                    { AltTitle = $"{s.GetFloat("dur", 100f):0}%", Enabled = block == null };
                    item.Activated += (o, e) => TakeWeapon(stack, wh);
                    _menu.Add(item);
                }
                else if (Inventory.IsAmmoItem(s.Id, out uint at))
                {
                    uint type = at;
                    AddAmountItem($"Lay {Inventory.NameOf(s.Id)}", $"Trong kho {s.Quantity} vien", AmmoAmounts, s.Quantity, n => TakeAmmo(type, n));
                }
                else if (s.Id == Inventory.CashId)
                {
                    AddAmountItem("Lay tien mat", $"Trong kho ${s.Quantity:N0}", CashAmounts, s.Quantity, TakeCash);
                }
                else if (Carry.IsBagItem(s.Id, out int bagId))
                {
                    var item = new NativeItem($"Lay va deo {Inventory.NameOf(s.Id)}", Carry.GiveBag != null ? "Deo tui vao nguoi (tang suc chua)." : "Can cai mod Backpack.")
                    { AltTitle = "Tui", Enabled = Carry.GiveBag != null };
                    item.Activated += (o, e) => TakeBag(stack, bagId);
                    _menu.Add(item);
                }
                else
                {
                    var item = new NativeItem(Inventory.DisplayName(s), OtherDesc(s)) { AltTitle = OtherAlt(s) };
                    item.Activated += (o, e) => MoveOther(_storage, me, stack);
                    _menu.Add(item);
                }
            }

            if (_menu.Items.Count > 0) _menu.SelectedIndex = Math.Min(Math.Max(selected, 0), _menu.Items.Count - 1);
        }

        private static string OtherAlt(ItemStack s)
        {
            int value = Inventory.ValueOf(s);
            return value > 0 ? $"${value:N0}" : $"x{s.Quantity}";
        }

        private static string OtherDesc(ItemStack s) => $"{Inventory.StackWeight(s):0.0} kg";

        /// <summary>Mục chọn số lượng: các mức cố định + "Tat ca".</summary>
        private void AddAmountItem(string title, string desc, int[] amounts, int max, Action<int> act)
        {
            var labels = amounts.Where(a => a < max).Select(a => a.ToString("N0")).Concat(new[] { $"Tat ca ({max:N0})" }).ToArray();
            var item = new NativeListItem<string>(title, desc, labels);
            item.Activated += (s, e) =>
            {
                int idx = item.SelectedIndex;
                var valid = amounts.Where(a => a < max).ToArray();
                act(idx < valid.Length ? valid[idx] : max);
            };
            _menu.Add(item);
        }

        private static List<WeaponHash> CarriedWeapons(Ped p)
        {
            var list = new List<WeaponHash>();
            for (int i = 0; i < AllWeapons.Length; i++) if (p.Weapons.HasWeapon(AllWeapons[i])) list.Add(AllWeapons[i]);
            return list;
        }

        private static HashSet<uint> CarriedAmmoTypes(Ped p)
        {
            var set = new HashSet<uint>();
            foreach (WeaponHash w in CarriedWeapons(p))
            {
                uint t = Function.Call<uint>(Hash.GET_PED_AMMO_TYPE_FROM_WEAPON, p, (uint)w);
                if (t != 0) set.Add(t);
            }
            return set;
        }

        // ------------------------------------------------------------------ thao tác

        private void StoreWeapon(uint hash)
        {
            PlaceAnimation();
            Ped player = ModUtil.PlayerPed;
            Container me = PlayerContainer();
            string id = Inventory.WeaponItemId(hash);
            if (!_storage.CanFit(id, 1)) { Notification.Show("~r~Kho khong du cho."); return; }

            ItemStack stack = me.Find(id);
            if (stack != null) Inventory.MoveStack(me, _storage, stack);
            else Inventory.Add(_storage, id, 1, new Dictionary<string, string> { ["dur"] = "100" });

            player.Weapons.Remove((WeaponHash)hash);
            EventBus.Publish(new WeaponMoved { WeaponHash = hash, From = me.Id, To = _storage.Id });
            Rebuild();
        }

        private void TakeWeapon(ItemStack stack, uint hash)
        {
            PlaceAnimation();
            Ped player = ModUtil.PlayerPed;
            Container me = PlayerContainer();
            string reason = player.Weapons.HasWeapon((WeaponHash)hash) ? "Ban da co vu khi nay" : WeaponRules.Check(hash);
            if (reason == null && !me.CanFit(stack.Id, 1)) reason = "Qua nang";
            if (reason != null) { Notification.Show($"~r~{reason}."); return; }

            if (!Inventory.MoveStack(_storage, me, stack)) return;
            player.Weapons.Give((WeaponHash)hash, 0, false, false); // đạn nằm riêng theo loại
            EventBus.Publish(new WeaponMoved { WeaponHash = hash, From = _storage.Id, To = me.Id });
            Rebuild();
        }

        private void StoreAmmo(uint ammoType, int n)
        {
            PlaceAnimation();
            Ped player = ModUtil.PlayerPed;
            string id = Inventory.AmmoItemId(ammoType);
            int have = Function.Call<int>(Hash.GET_PED_AMMO_BY_TYPE, player, ammoType);
            n = Math.Min(n, Math.Min(have, _storage.MaxFit(id)));
            if (n <= 0) { Notification.Show("~r~Kho khong du cho."); return; }

            Function.Call(Hash.SET_PED_AMMO_BY_TYPE, player, ammoType, have - n);
            Inventory.Add(_storage, id, n);
            Inventory.SetCount(PlayerContainer(), id, have - n);
            Rebuild();
        }

        private void TakeAmmo(uint ammoType, int n)
        {
            PlaceAnimation();
            Ped player = ModUtil.PlayerPed;
            Container me = PlayerContainer();
            string id = Inventory.AmmoItemId(ammoType);
            n = Math.Min(n, Math.Min(_storage.Count(id), me.MaxFit(id)));
            if (n <= 0) { Notification.Show("~r~Mang qua nang."); return; }

            int have = Function.Call<int>(Hash.GET_PED_AMMO_BY_TYPE, player, ammoType);
            Function.Call(Hash.SET_PED_AMMO_BY_TYPE, player, ammoType, have + n);
            Inventory.Remove(_storage, id, n);
            Inventory.SetCount(me, id, have + n);
            Rebuild();
        }

        private void StoreCash(int n)
        {
            PlaceAnimation();
            n = Math.Min(n, Game.Player.Money);
            if (n <= 0) return;
            Game.Player.Money -= n;
            Inventory.Add(_storage, Inventory.CashId, n);
            Rebuild();
        }

        private void TakeCash(int n)
        {
            PlaceAnimation();
            n = Inventory.Remove(_storage, Inventory.CashId, n);
            Game.Player.Money += n;
            Rebuild();
        }

        private void StoreBag()
        {
            string probe = "bag:2";
            if (!_storage.CanFit(probe, 1)) { Notification.Show("~r~Kho khong du cho."); return; }
            int id = Carry.TakeOffBag?.Invoke() ?? 0;
            if (id <= 0) return;
            Inventory.Add(_storage, "bag:" + id, 1);
            PlaceAnimation();
            Notification.Show($"Da cat {Inventory.NameOf("bag:" + id)} vao {_storageName}.");
            Rebuild();
        }

        private void TakeBag(ItemStack stack, int bagId)
        {
            if (Carry.GiveBag == null) return;
            if (Carry.BonusKg > 0) { Notification.Show("Dang deo mot tui khac. Cat tui do vao kho truoc."); return; }
            if (!Inventory.RemoveStack(_storage, stack)) return;
            Carry.GiveBag(bagId);
            PlaceAnimation();
            Rebuild();
        }

        private void MoveOther(Container from, Container to, ItemStack s)
        {
            PlaceAnimation();
            ItemDef def = Inventory.Def(s.Id);
            bool ok = def != null && !def.Stackable ? Inventory.MoveStack(from, to, s) : Inventory.Move(from, to, s.Id, s.Quantity) > 0;
            if (!ok) Notification.Show("~r~Khong du cho (qua nang).");
            Rebuild();
        }
    }
}
