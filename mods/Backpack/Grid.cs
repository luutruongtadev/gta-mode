using System;
using System.Collections.Generic;
using GTA;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace Backpack
{
    /// <summary>
    /// Xem túi đồ dạng Ô LƯỚI (bấm nhanh I; giữ I vẫn là vòng túi đồ):
    ///   [TUI DO]  [MAT DAT]
    ///  - Kéo món đồ sang "Mat dat" hoặc ra NGOÀI cửa sổ = vứt xuống đường (vật thể thật, nhặt lại bằng E).
    ///  - Đồ dưới đất quanh bạn (3m) hiện bên phải: kéo vào túi để nhặt. Shift = một nửa chồng, Ctrl = 1 cái.
    ///  - Thả vào ô khác trong túi = tự sắp xếp (lưu lại). Vũ khí / đạn / tiền mặt không hiện ở đây (dùng vòng súng / cốp xe).
    /// </summary>
    public partial class Main
    {
        private const int PBag = 0, PGround = 1;
        private readonly GridUI _grid = new GridUI();
        private int _wheelAt, _nextGridRefresh;

        private void InitGrid()
        {
            _grid.Panels.Add(new GridPanel { Columns = 6, MinSlots = 36, QuickTarget = PGround });
            _grid.Panels.Add(new GridPanel { Columns = 4, MinSlots = 24, Ground = true, QuickTarget = PBag, Title = "MAT DAT" });
            _grid.Title = "TUI DO";
            _grid.Refresh = BuildGrid;
            _grid.OnMove = GridMove;
            _grid.SetSlot = (e, cell) =>
            {
                if (!(e.Tag is ItemStack s)) return;
                ItemVisuals.SetSlot(s, cell);
                Container c = PlayerBag();
                if (c.Items.Contains(s)) Inventory.Changed(c);
            };
        }

        private void OpenGrid()
        {
            if (ModUtil.PlayerPed.IsInVehicle()) { Notification.Show("Xuong xe de sap xep tui do."); return; }
            _nextGridRefresh = Game.GameTime + 1000;
            _grid.Open();
        }

        /// <summary>Gọi mỗi frame khi lưới đang mở.</summary>
        private void UpdateGrid(Ped player)
        {
            if (player.IsDead || player.IsInVehicle() || ModUtil.ShouldPause()) { _grid.Close(); return; }
            if (Game.GameTime >= _nextGridRefresh) { _nextGridRefresh = Game.GameTime + 1000; BuildGrid(); _grid.Layout(); }
            _grid.Update();
        }

        private static GridEntry Entry(ItemStack s, long minute)
        {
            string name = Inventory.DisplayName(s);
            ItemDef def = Inventory.Def(s.Id);
            return new GridEntry
            {
                Label = name, Sub = ItemVisuals.Describe(s, minute), Icon = ItemVisuals.Icon(s.Id, name), ItemId = s.Id, Color = ItemVisuals.ColorOf(s.Id),
                Quantity = s.Quantity, Splittable = def == null || def.Stackable, Slot = ItemVisuals.Slot(s), Tag = s,
            };
        }

        private void BuildGrid()
        {
            Container c = PlayerBag();
            long minute = GameMinute();
            BagType worn = BagRules.ById(_worn);
            GridPanel bag = _grid.Panels[PBag];
            bag.Entries.Clear();
            bag.Title = worn != null ? worn.Name.ToUpperInvariant() : "TREN NGUOI (KHONG DEO TUI)";
            bag.Info = $"{c.Weight:0.#} / {c.MaxWeight:0} kg" + (worn != null ? $"  (tui +{worn.BonusKg:0})" : "");
            bag.Fill = c.MaxWeight > 0 ? c.Weight / c.MaxWeight : -1f;
            foreach (ItemStack s in c.Items)
            {
                if (Inventory.IsWeaponItem(s.Id, out _) || Inventory.IsAmmoItem(s.Id, out _) || s.Id == Inventory.CashId) continue;
                bag.Entries.Add(Entry(s, minute));
            }

            GridPanel ground = _grid.Panels[PGround];
            ground.Entries.Clear();
            var near = new List<ItemStack>();
            WorldItems.NearStacks(ModUtil.PlayerPed.Position, 3f, near);
            ground.Info = near.Count == 0 ? "Khong co gi" : $"{near.Count} mon quanh ban";
            foreach (ItemStack s in near) ground.Entries.Add(Entry(s, minute));
        }

        private bool GridMove(GridEntry e, int from, int to, int cell, int amount)
        {
            if (!(e.Tag is ItemStack s)) return false;
            Container c = PlayerBag();
            Ped p = ModUtil.PlayerPed;

            if (from == PGround)
            {
                if (Inventory.IsWeaponItem(s.Id, out _) || Inventory.IsAmmoItem(s.Id, out _)) { _grid.Toast("Nhat mon nay bang E."); return false; }
                ItemDef def = Inventory.Def(s.Id);
                int n = def == null || def.Stackable ? Math.Min(amount, c.MaxFit(s.Id)) : (c.CanFitStack(s) ? s.Quantity : 0);
                if (n <= 0) { _grid.Toast($"Tui da day ({c.Weight:0.#}/{c.MaxWeight:0} kg)."); return false; }
                ItemStack got = WorldItems.Take(s, n);
                if (got == null) return false;
                ItemVisuals.SetSlot(got, cell);
                Inventory.AddStack(c, got);
                if (ModUtil.RequestAnimDict("pickup_object", 300)) p.Task.PlayAnimation("pickup_object", "pickup_low", 8f, 900, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
                return true;
            }

            // Từ túi ra đường
            if (Carry.IsBagItem(s.Id, out _)) { _grid.Toast("Mon nay khong vut ra duong duoc."); return false; }
            ItemDef d = Inventory.Def(s.Id);
            ItemStack drop;
            if (d != null && !d.Stackable || amount >= s.Quantity)
            {
                if (!Inventory.RemoveStack(c, s)) return false;
                drop = s;
            }
            else
            {
                int n = Inventory.Remove(c, s.Id, amount);
                if (n <= 0) return false;
                drop = new ItemStack { Id = s.Id, Quantity = n };
            }
            ItemVisuals.SetSlot(drop, -1);
            WorldItems.Place(drop, p.Position + p.ForwardVector * 0.9f);
            if (ModUtil.RequestAnimDict("pickup_object", 300)) p.Task.PlayAnimation("pickup_object", "putdown_low", 8f, 900, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
            return true;
        }
    }
}
