using System;
using System.Collections.Generic;
using GTA;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace TrunkInventory
{
    /// <summary>
    /// Kho dạng Ô LƯỚI, KÉO THẢ bằng chuột (thay menu danh sách, tắt bằng GridUI=false):
    ///   [TREN NGUOI]  [COP XE / TU DO]  [MAT DAT]
    ///  - Kéo từ người sang kho = cất; từ kho sang người = lấy (vũ khí, đạn, tiền mặt, túi đeo, đồ khác).
    ///  - Kéo sang "Mat dat" hoặc ra NGOÀI cửa sổ = vứt xuống đường (thành vật thể thật, nhặt lại bằng E).
    ///    Vũ khí / đạn / tiền mặt / túi đang đeo không vứt ra đường được (để trong cốp / tủ).
    ///  - Đồ dưới đất quanh bạn (4m) hiện ở bảng "Mat dat": kéo vào người / kho để nhặt.
    ///  - Thả vào ô khác trong cùng bảng = tự sắp xếp; vị trí được lưu cùng vật phẩm.
    /// </summary>
    public partial class Main
    {
        private const int PBody = 0, PStore = 1, PGround = 2;
        private const float GroundRadius = 4f;

        private readonly GridUI _grid = new GridUI();
        private readonly Dictionary<string, int> _bodySlots = new Dictionary<string, int>(); // vũ khí / đạn / tiền trên người (không nằm trong kho)
        private readonly bool _gridOn;
        private int _nextGridRefresh;

        private sealed class BodyThing
        {
            public string Kind;   // "w" vũ khí, "a" đạn, "c" tiền, "bag" túi đang đeo
            public uint Hash;
            public string Key => Kind + ":" + Hash;
        }

        private void InitGrid()
        {
            _grid.Panels.Add(new GridPanel { Columns = 5, MinSlots = 30, QuickTarget = PStore });
            _grid.Panels.Add(new GridPanel { Columns = 6, MinSlots = 36, QuickTarget = PBody });
            _grid.Panels.Add(new GridPanel { Columns = 3, MinSlots = 18, Ground = true, QuickTarget = PBody, Title = "MAT DAT" });
            _grid.Refresh = BuildGrid;
            _grid.OnMove = GridMove;
            _grid.SetSlot = GridSetSlot;
            _grid.Closed = CloseStorage;
        }

        private void OpenGrid()
        {
            _nextGridRefresh = Game.GameTime + 1000;
            _grid.Open();
            if (!_grid.Visible) CloseStorage(); // cửa sổ lưới khác (túi đồ) đang mở
        }

        private void UpdateGrid()
        {
            // Đồ dưới đất / tiền / đạn có thể thay đổi bên ngoài: dựng lại mỗi giây
            if (Game.GameTime >= _nextGridRefresh) { _nextGridRefresh = Game.GameTime + 1000; BuildGrid(); _grid.Layout(); }
            _grid.Update();
        }

        private static long GameMinute() => (long)(World.CurrentDate - new DateTime(2000, 1, 1)).TotalMinutes;

        private static GridEntry StackEntry(ItemStack s, long minute)
        {
            string name = Inventory.DisplayName(s);
            ItemDef def = Inventory.Def(s.Id);
            return new GridEntry
            {
                Label = name, Sub = ItemVisuals.Describe(s, minute), Icon = ItemVisuals.Icon(s.Id, name), ItemId = s.Id, Color = ItemVisuals.ColorOf(s.Id),
                Quantity = s.Quantity, Splittable = def == null || def.Stackable, Slot = ItemVisuals.Slot(s), Tag = s,
            };
        }

        private GridEntry BodyEntry(BodyThing b, string label, string sub, string id, int qty)
        {
            _bodySlots.TryGetValue(b.Key, out int slot);
            return new GridEntry
            {
                Label = label, Sub = sub, Icon = ItemVisuals.Icon(id, label), ItemId = id, Color = ItemVisuals.ColorOf(id), Quantity = qty,
                Splittable = b.Kind == "a" || b.Kind == "c", Slot = _bodySlots.ContainsKey(b.Key) ? slot : -1, Tag = b,
            };
        }

        private void BuildGrid()
        {
            if (_storage == null) return;
            Ped player = ModUtil.PlayerPed;
            Container me = PlayerContainer();
            long minute = GameMinute();
            _grid.Title = _storageName.ToUpperInvariant();

            // ---- Trên người
            GridPanel body = _grid.Panels[PBody];
            body.Entries.Clear();
            body.Title = "TREN NGUOI" + (Carry.BonusKg > 0 ? " + " + Carry.BagName.ToUpperInvariant() : "");
            body.Info = $"{me.Weight:0.#} / {me.MaxWeight:0} kg";
            body.Fill = me.MaxWeight > 0 ? me.Weight / me.MaxWeight : -1f;
            foreach (WeaponHash w in CarriedWeapons(player))
            {
                uint hash = (uint)w;
                WeaponCatalog.Ensure(hash);
                string id = Inventory.WeaponItemId(hash);
                ItemStack st = me.Find(id);
                body.Entries.Add(BodyEntry(new BodyThing { Kind = "w", Hash = hash }, Inventory.NameOf(id),
                    $"{Inventory.WeightOf(id):0.#} kg  -  do ben {(st != null ? st.GetFloat("dur", 100f) : 100f):0}%  -  keo vao kho de cat", id, 1));
            }
            foreach (uint ammoType in CarriedAmmoTypes(player))
            {
                int have = Function.Call<int>(Hash.GET_PED_AMMO_BY_TYPE, player, ammoType);
                if (have <= 0) continue;
                string id = Inventory.AmmoItemId(ammoType);
                body.Entries.Add(BodyEntry(new BodyThing { Kind = "a", Hash = ammoType }, Inventory.NameOf(id), $"{have} vien  -  Shift: mot nua, Ctrl: 1 vien", id, have));
            }
            if (Game.Player.Money > 0)
                body.Entries.Add(BodyEntry(new BodyThing { Kind = "c" }, "Tien mat", $"${Game.Player.Money:N0}  -  Shift: mot nua", Inventory.CashId, Game.Player.Money));
            if (Carry.TakeOffBag != null && Carry.BonusKg > 0)
                body.Entries.Add(BodyEntry(new BodyThing { Kind = "bag" }, Carry.BagName, $"Dang deo (+{Carry.BonusKg:0} kg)  -  keo vao kho de thao ra cat", "bag:1", 1));
            foreach (ItemStack s in me.Items)
            {
                if (Inventory.IsWeaponItem(s.Id, out _) || Inventory.IsAmmoItem(s.Id, out _)) continue;
                body.Entries.Add(StackEntry(s, minute));
            }

            // ---- Kho
            GridPanel store = _grid.Panels[PStore];
            store.Entries.Clear();
            store.Title = (_openVehicle != null ? "COP XE" : "TU DO");
            store.Info = $"{_storage.Weight:0.#} / {_storage.MaxWeight:0} kg";
            store.Fill = _storage.MaxWeight > 0 ? _storage.Weight / _storage.MaxWeight : -1f;
            foreach (ItemStack s in _storage.Items)
            {
                GridEntry e = StackEntry(s, minute);
                if (Inventory.IsWeaponItem(s.Id, out uint wh))
                {
                    WeaponCatalog.Ensure(wh);
                    string block = player.Weapons.HasWeapon((WeaponHash)wh) ? "Ban da co vu khi nay" : WeaponRules.Check(wh);
                    if (block != null) e.Sub += "  -  ~r~" + block;
                }
                store.Entries.Add(e);
            }

            // ---- Mặt đất
            GridPanel ground = _grid.Panels[PGround];
            ground.Entries.Clear();
            var near = new List<ItemStack>();
            WorldItems.NearStacks(player.Position, GroundRadius, near);
            ground.Info = near.Count == 0 ? "Khong co gi" : $"{near.Count} mon quanh ban";
            foreach (ItemStack s in near) ground.Entries.Add(StackEntry(s, minute));
        }

        private bool GridMove(GridEntry e, int from, int to, int cell, int amount)
        {
            Container me = PlayerContainer();
            Container target = to == PBody ? me : to == PStore ? _storage : null;

            // ---- từ người: vũ khí / đạn / tiền / túi đang đeo
            if (e.Tag is BodyThing b)
            {
                if (to == PGround) { _grid.Toast(b.Kind == "c" ? "Khong vut tien mat ra duong." : "Vu khi / dan / tui dang deo khong vut ra duong duoc - cat vao kho."); return false; }
                float before = _storage.Weight;
                int money = Game.Player.Money;
                switch (b.Kind)
                {
                    case "w": StoreWeapon(b.Hash); break;
                    case "a": StoreAmmo(b.Hash, amount); break;
                    case "c": StoreCash(amount); break;
                    case "bag": StoreBag(); break;
                }
                bool moved = _storage.Weight != before || Game.Player.Money != money;
                if (!moved) _grid.Toast("Kho khong du cho.");
                else if (cell >= 0) PlaceInCell(_storage, b.Kind == "w" ? Inventory.WeaponItemId(b.Hash) : b.Kind == "a" ? Inventory.AmmoItemId(b.Hash) : b.Kind == "c" ? Inventory.CashId : null, cell);
                return moved;
            }

            if (!(e.Tag is ItemStack s)) return false;

            // ---- từ mặt đất: nhặt vào người / kho
            if (from == PGround)
            {
                if (Inventory.IsWeaponItem(s.Id, out _) || Inventory.IsAmmoItem(s.Id, out _)) { _grid.Toast("Nhat mon nay bang E."); return false; }
                ItemDef def = Inventory.Def(s.Id);
                int n = def == null || def.Stackable ? Math.Min(amount, target.MaxFit(s.Id)) : (target.CanFitStack(s) ? s.Quantity : 0);
                if (n <= 0) { _grid.Toast(to == PBody ? "Mang qua nang." : "Kho khong du cho."); return false; }
                ItemStack got = WorldItems.Take(s, n);
                if (got == null) return false;
                ItemVisuals.SetSlot(got, cell);
                Inventory.AddStack(target, got);
                PickAnimation();
                return true;
            }

            // ---- từ kho
            if (from == PStore)
            {
                if (to == PGround) return DropToGround(_storage, s, amount);
                if (Inventory.IsWeaponItem(s.Id, out uint wh)) { int c0 = _storage.Items.Count; TakeWeapon(s, wh); return Done(_storage.Items.Count != c0); }
                if (Inventory.IsAmmoItem(s.Id, out uint at)) { int q = _storage.Count(s.Id); TakeAmmo(at, amount); return Done(_storage.Count(s.Id) != q); }
                if (s.Id == Inventory.CashId) { TakeCash(amount); return true; }
                if (Carry.IsBagItem(s.Id, out int bagId))
                {
                    if (Carry.GiveBag == null) { _grid.Toast("Can cai mod Backpack de deo tui."); return false; }
                    int c0 = _storage.Items.Count; TakeBag(s, bagId); return Done(_storage.Items.Count != c0);
                }
                return MoveAmount(_storage, me, s, amount, cell);
            }

            // ---- từ người (đồ trong kho trên người)
            if (to == PGround) return DropToGround(me, s, amount);
            return MoveAmount(me, _storage, s, amount, cell);
        }

        private bool Done(bool ok)
        {
            if (!ok) _grid.Toast("Khong lay duoc (qua nang / vuot gioi han mang theo).");
            return ok;
        }

        /// <summary>Chuyển vật phẩm thường (một phần nếu xếp chồng) giữa hai kho, đặt vào ô đích.</summary>
        private bool MoveAmount(Container from, Container to, ItemStack s, int amount, int cell)
        {
            ItemDef def = Inventory.Def(s.Id);
            bool ok;
            if (def != null && !def.Stackable) { ok = Inventory.MoveStack(from, to, s); if (ok) { ItemVisuals.SetSlot(s, cell); Inventory.Changed(to); } }
            else { ok = Inventory.Move(from, to, s.Id, amount) > 0; if (ok && cell >= 0) PlaceInCell(to, s.Id, cell); }
            if (!ok) _grid.Toast(to == _storage ? "Kho khong du cho." : "Mang qua nang.");
            else PlaceAnimation();
            return ok;
        }

        /// <summary>Vứt xuống đường trước mặt (thành vật thể thật).</summary>
        private bool DropToGround(Container from, ItemStack s, int amount)
        {
            if (Inventory.IsWeaponItem(s.Id, out _) || Inventory.IsAmmoItem(s.Id, out _) || s.Id == Inventory.CashId || Carry.IsBagItem(s.Id, out _))
            { _grid.Toast("Mon nay khong vut ra duong duoc."); return false; }
            ItemDef def = Inventory.Def(s.Id);
            ItemStack drop;
            if (def != null && !def.Stackable || amount >= s.Quantity)
            {
                if (!Inventory.RemoveStack(from, s)) return false;
                drop = s;
            }
            else
            {
                int n = Inventory.Remove(from, s.Id, amount);
                if (n <= 0) return false;
                drop = new ItemStack { Id = s.Id, Quantity = n };
            }
            ItemVisuals.SetSlot(drop, -1);
            Ped p = ModUtil.PlayerPed;
            WorldItems.Place(drop, p.Position + p.ForwardVector * 0.9f);
            if (_animations && ModUtil.RequestAnimDict("pickup_object", 300)) p.Task.PlayAnimation("pickup_object", "putdown_low", 8f, 900, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
            return true;
        }

        private void PickAnimation()
        {
            if (!_animations) return;
            Ped p = ModUtil.PlayerPed;
            if (ModUtil.RequestAnimDict("pickup_object", 300)) p.Task.PlayAnimation("pickup_object", "pickup_low", 8f, 900, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
        }

        /// <summary>Đặt chồng vừa chuyển (tìm theo mã) vào ô người chơi thả, nếu chồng đó chưa có ô.</summary>
        private static void PlaceInCell(Container c, string id, int cell)
        {
            if (id == null || cell < 0) return;
            ItemStack st = c.Find(id);
            if (st == null || ItemVisuals.Slot(st) >= 0) return;
            ItemVisuals.SetSlot(st, cell);
            Inventory.Changed(c);
        }

        private void GridSetSlot(GridEntry e, int cell)
        {
            if (e.Tag is BodyThing b) { _bodySlots[b.Key] = cell; return; }
            if (!(e.Tag is ItemStack s)) return;
            ItemVisuals.SetSlot(s, cell);
            Container me = PlayerContainer();
            if (me.Items.Contains(s)) Inventory.Changed(me);
            else if (_storage != null && _storage.Items.Contains(s)) Inventory.Changed(_storage);
        }
    }
}
