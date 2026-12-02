using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace TrunkInventory
{
    /// <summary>
    /// Cốp xe kiểu GTA 6: chữ thao tác gắn ngay trên đuôi xe (WorldPrompt), không mở bảng lớn.
    ///  - Cốp khóa (xe lạ): "PHA KHOA" - GIỮ E vài giây, vòng chấm chạy quanh phím; có thể hú còi báo động.
    ///  - Cốp mở: LOADOUT (chọn vũ khí mang theo), DO DAC (kho ô lưới cũ), CAT XAC / LAY XAC (cần CarryInteract), DONG.
    ///  - LOADOUT: danh sách vũ khí trên người / trong cốp; E để mang theo hoặc cất. Lấy súng thì lấy luôn đạn cùng loại trong cốp.
    /// Tắt bằng PromptUI=false (quay lại nhắc "Nhan E de mo cop xe" + bảng kho).
    /// </summary>
    public partial class Main
    {
        private enum TState { None, Menu, Loadout }
        private const int ActLoadout = 1, ActStorage = 2, ActStow = 3, ActTakeBody = 4, ActClose = 5;
        private const int MaxBodies = 4;

        private readonly bool _promptOn;
        private readonly int _breakMs, _breakAlarmChance;
        private readonly WorldPrompt _wp = new WorldPrompt();
        private readonly int[] _acts = new int[WorldPrompt.MaxLines];
        private readonly uint[] _loHash = new uint[WorldPrompt.MaxLines];
        private readonly ItemStack[] _loStack = new ItemStack[WorldPrompt.MaxLines];

        private TState _tstate = TState.None;
        private int _holdStart = -1;
        private Vehicle _holdVehicle;

        // Định danh theo handle CHỈ trong phiên chơi (không lưu ra file): xe đã phá khóa cốp, xác đang nằm trong cốp.
        private readonly HashSet<int> _brokenIn = new HashSet<int>();
        private readonly Dictionary<int, int> _bodies = new Dictionary<int, int>();
        private readonly List<int> _bodyScratch = new List<int>();
        private int _nextBodyCheck;

        private void TickPromptClosed(Ped player, Vehicle v)
        {
            Vector3 anchor = Trunks.TrunkPosition(v) + new Vector3(0f, 0f, 0.35f);
            bool locked = !Trunks.IsBoat(v) && VehicleId.IsLockedForPlayer(v) && !_brokenIn.Contains(v.Handle);
            _wp.Clear();
            _wp.Add(locked ? "PHA KHOA" : Trunks.IsBoat(v) ? "MO KHOANG" : "MO COP", locked ? "GIU E" : null);

            if (locked)
            {
                bool held = WorldPrompt.Held(GTA.Control.Context) && !GridUI.AnyOpen;
                if (held)
                {
                    if (_holdStart < 0 || _holdVehicle != v) StartBreakIn(player, v);
                    Game.DisableControlThisFrame(GTA.Control.MoveLeftRight);
                    Game.DisableControlThisFrame(GTA.Control.MoveUpDown);
                    Game.DisableControlThisFrame(GTA.Control.Sprint);
                    Game.DisableControlThisFrame(GTA.Control.Jump);
                    float p = PromptRules.HoldProgress(Game.GameTime - _holdStart, _breakMs);
                    _wp.Hold = p;
                    if (p >= 1f) FinishBreakIn(player, v);
                }
                else if (_holdStart >= 0) CancelBreakIn();
            }
            else
            {
                if (_holdStart >= 0) CancelBreakIn();
                if (!GridUI.AnyOpen && Game.IsControlJustPressed(GTA.Control.Context)) { OpenTrunkPrompt(player, v); return; }
            }
            _wp.Draw(anchor, PromptRules.DistanceAlpha(player.Position.DistanceTo(anchor), 1.8f, 3f));
        }

        // ------------------------------------------------------------------ phá khóa cốp

        private void StartBreakIn(Ped player, Vehicle v)
        {
            _holdStart = Game.GameTime;
            _holdVehicle = v;
            player.Heading = (Trunks.TrunkPosition(v) - player.Position).ToHeading();
            if (_animations && ModUtil.RequestAnimDict("mini@repair", 300))
                player.Task.PlayAnimation("mini@repair", "fixing_a_ped", 4f, -1, AnimationFlags.Loop);
        }

        private void CancelBreakIn()
        {
            _holdStart = -1;
            _holdVehicle = null;
            StopRummage();
        }

        private void FinishBreakIn(Ped player, Vehicle v)
        {
            CancelBreakIn();
            _brokenIn.Add(v.Handle);
            if (_brokenIn.Count > 200) _brokenIn.Clear();
            bool police = v.ClassType == VehicleClass.Emergency;
            if (police || ModUtil.Rng.Next(100) < _breakAlarmChance)
            {
                Function.Call(Hash.SET_VEHICLE_ALARM, v, true);
                Function.Call(Hash.START_VEHICLE_ALARM, v);
                ModBus.ReportCrime(police ? "Pha khoa cop xe canh sat" : "Pha khoa cop xe", police ? 2 : 1, v.Position, false);
                Notification.Show("~r~Coi bao dong!~s~");
            }
            OpenTrunkPrompt(player, v);
        }

        // ------------------------------------------------------------------ cốp đang mở

        private void OpenTrunkPrompt(Ped player, Vehicle v)
        {
            if (!Trunks.IsBoat(v) && VehicleId.IsLockedForPlayer(v) && !_brokenIn.Contains(v.Handle)) return;
            if (v.Doors.Contains(VehicleDoorIndex.Trunk)) v.Doors[VehicleDoorIndex.Trunk].Open(false, false);
            _openVehicle = v;
            _openPos = player.Position;
            player.Heading = (Trunks.TrunkPosition(v) - player.Position).ToHeading();
            _tstate = TState.Menu;
            BuildMenu();
        }

        private void ClosePrompt()
        {
            _tstate = TState.None;
            CloseStorage();
        }

        private void BuildMenu()
        {
            int keep = _wp.Selected;
            _wp.Clear();
            Vehicle v = _openVehicle;
            if (v == null) return;
            bool carrying = ModBus.CallFunc("Carry.Handle", 0) != 0;
            bool hasBody = _bodies.ContainsKey(v.Handle);
            if (carrying && !hasBody) AddAct("CAT XAC", "DAT NGUOI DANG VAC VAO COP", ActStow);
            AddAct("LOADOUT", "CHON VU KHI MANG THEO", ActLoadout);
            AddAct("DO DAC", Trunks.StorageName(v).ToUpperInvariant(), ActStorage);
            if (hasBody && !carrying) AddAct("LAY XAC", null, ActTakeBody);
            AddAct("DONG", null, ActClose);
            _wp.Selected = Math.Min(Math.Max(0, keep), _wp.Count - 1);
        }

        private void AddAct(string label, string sub, int act)
        {
            int i = _wp.Add(label, sub);
            if (i >= 0) _acts[i] = act;
        }

        private void TickPromptOpen(Ped player)
        {
            Vehicle v = _openVehicle;
            bool far = v == null || !v.Exists() || v.IsDead || player.IsDead || player.IsInVehicle() || player.IsRagdoll
                       || player.Position.DistanceTo(_openPos) > 3.5f || ModUtil.ShouldPause();
            if (far) { ClosePrompt(); return; }

            WorldPrompt.BlockGameControls();
            int mv = WorldPrompt.ReadMove();
            if (mv != 0) _wp.Move(mv);

            if (WorldPrompt.ReadBack())
            {
                if (_tstate == TState.Loadout) { _tstate = TState.Menu; _storage = null; BuildMenu(); }
                else { ClosePrompt(); return; }
            }
            else if (Game.IsControlJustPressed(GTA.Control.Context) && _wp.Count > 0)
            {
                if (_tstate == TState.Menu) Activate(player, v, _acts[_wp.Selected]);
                else ToggleLoadout(_wp.Selected);
                if (_tstate == TState.None || _grid.Visible || _menu.Visible) return;
            }
            _wp.Draw(Trunks.TrunkPosition(v) + new Vector3(0f, 0f, 0.45f), 255);
        }

        private void Activate(Ped player, Vehicle v, int act)
        {
            switch (act)
            {
                case ActLoadout:
                    _storage = Trunks.ContainerFor(v);
                    _storageName = Trunks.StorageName(v);
                    _tstate = TState.Loadout;
                    _wp.Selected = 0;
                    BuildLoadout();
                    break;
                case ActStorage:
                    StartRummage(v);
                    Open(Trunks.ContainerFor(v), Trunks.StorageName(v));
                    break;
                case ActStow: StowBody(player, v); BuildMenu(); break;
                case ActTakeBody: TakeBody(v); BuildMenu(); break;
                default: ClosePrompt(); break;
            }
        }

        // ------------------------------------------------------------------ loadout

        private void BuildLoadout()
        {
            int keep = _wp.Selected;
            _wp.Clear();
            Ped player = ModUtil.PlayerPed;
            Container me = PlayerContainer();
            _wp.Add($"TREN NGUOI  {me.Weight:0.0}/{me.MaxWeight:0} KG", null, true);
            foreach (WeaponHash w in CarriedWeapons(player))
            {
                uint hash = (uint)w;
                WeaponCatalog.Ensure(hash);
                ItemStack s = me.Find(Inventory.WeaponItemId(hash));
                int i = _wp.Add(Inventory.NameOf(Inventory.WeaponItemId(hash)).ToUpperInvariant(),
                    s != null ? $"DANG MANG · {s.GetFloat("dur", 100f):0}%  ·  E: CAT VAO COP" : "DANG MANG  ·  E: CAT VAO COP");
                if (i < 0) break;
                _loHash[i] = hash; _loStack[i] = null;
            }

            _wp.Add($"TRONG COP  {_storage.Weight:0.0}/{_storage.MaxWeight:0} KG", null, true);
            int before = _wp.Count;
            foreach (ItemStack s in _storage.Items)
            {
                if (!Inventory.IsWeaponItem(s.Id, out uint wh)) continue;
                WeaponCatalog.Ensure(wh);
                string block = player.Weapons.HasWeapon((WeaponHash)wh) ? "DA CO" : WeaponRules.Check(wh);
                if (block == null && !me.CanFit(s.Id, 1)) block = "QUA NANG";
                int i = _wp.Add(Inventory.NameOf(s.Id).ToUpperInvariant(),
                    block != null ? block.ToUpperInvariant() : $"{s.GetFloat("dur", 100f):0}%  ·  E: MANG THEO", false, block != null);
                if (i < 0) break;
                _loHash[i] = wh; _loStack[i] = s;
            }
            if (_wp.Count == before) _wp.Add("(KHONG CO VU KHI)", null, true);
            _wp.Selected = keep;
            if (_wp.Selected <= 0 || _wp.Selected >= _wp.Count || _wp.Headers[_wp.Selected]) _wp.SelectFirst();
        }

        private void ToggleLoadout(int i)
        {
            if (i < 0 || i >= _wp.Count || _wp.Headers[i] || _storage == null) return;
            uint hash = _loHash[i];
            ItemStack stack = _loStack[i];
            if (stack == null) StoreWeapon(hash);
            else if (_wp.Disabled[i]) Notification.Show("~r~" + _wp.Subs[i].ToLowerInvariant() + ".");
            else
            {
                TakeWeapon(stack, hash);
                // Lấy súng thì lấy luôn đạn cùng loại đang có trong cốp (vừa sức mang)
                uint ammoType = WeaponCatalog.AmmoTypeOf(hash);
                int inTrunk = ammoType != 0 ? _storage.Count(Inventory.AmmoItemId(ammoType)) : 0;
                if (inTrunk > 0 && ModUtil.PlayerPed.Weapons.HasWeapon((WeaponHash)hash)) TakeAmmo(ammoType, inTrunk);
            }
            BuildLoadout();
        }

        // ------------------------------------------------------------------ cất / lấy xác (CarryInteract)

        private void StowBody(Ped player, Vehicle v)
        {
            if (_bodies.ContainsKey(v.Handle)) { Notification.Show("Cop nay da co nguoi."); return; }
            if (_bodies.Count >= MaxBodies) { Notification.Show($"Chi cat duoc toi da {MaxBodies} nguoi trong cac cop xe."); return; }
            bool wasDead = ModBus.CallFunc("Carry.WasDead", false);
            int handle = ModBus.CallFunc("Carry.Release", 0);
            if (!(Entity.FromHandle(handle) is Ped ped) || !ped.Exists()) return;

            ped.IsPersistent = true;
            ped.BlockPermanentEvents = true;
            ped.IsInvincible = true;
            ped.Task.ClearAllImmediately();
            // Nằm trong cốp: gắn vào xe ở phía trong đuôi, ẩn đi (tránh xuyên qua thân xe khi cửa cốp đóng)
            Vector3 local = v.GetPositionOffset(Trunks.TrunkPosition(v)) + new Vector3(0f, 0.7f, -0.1f);
            Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, ped, v, 0, local.X, local.Y, local.Z, 0f, 0f, 90f, false, false, false, false, 2, true);
            ped.IsCollisionEnabled = false;
            ped.IsVisible = false;
            if (wasDead) ped.Kill();
            _bodies[v.Handle] = ped.Handle;
            PlaceAnimation();
            Notification.Show(wasDead ? "Da cat xac vao cop." : "Da dua nguoi vao cop.");
        }

        private void TakeBody(Vehicle v)
        {
            if (!_bodies.TryGetValue(v.Handle, out int h)) return;
            _bodies.Remove(v.Handle);
            if (!(Entity.FromHandle(h) is Ped ped) || !ped.Exists()) return;
            ReleaseBody(ped, Trunks.TrunkPosition(v) - v.ForwardVector * 0.5f);
            // Có CarryInteract: vác luôn lên vai; không thì để nằm sau xe
            ModBus.CallFunc("Carry.PickUp", ped.Handle, false);
        }

        private static void ReleaseBody(Ped ped, Vector3 at)
        {
            bool dead = ped.IsDead;
            ped.Detach();
            ped.IsVisible = true;
            ped.IsCollisionEnabled = true;
            if (at != Vector3.Zero) ped.Position = at;
            ped.IsInvincible = false;
            ped.BlockPermanentEvents = false;
            if (dead) ped.Kill();
            ped.MarkAsNoLongerNeeded();
        }

        /// <summary>Xe chứa xác biến mất / nổ: thả xác ra tại chỗ (không để người vô hình kẹt lại).</summary>
        private void CheckBodies()
        {
            if (_bodies.Count == 0 || !ModUtil.Every(ref _nextBodyCheck, 2000)) return;
            _bodyScratch.Clear();
            foreach (var kv in _bodies)
            {
                Entity veh = Entity.FromHandle(kv.Key);
                if (veh != null && veh.Exists() && !veh.IsDead) continue;
                _bodyScratch.Add(kv.Key);
                if (Entity.FromHandle(kv.Value) is Ped ped && ped.Exists()) ReleaseBody(ped, Vector3.Zero);
            }
            for (int i = 0; i < _bodyScratch.Count; i++) _bodies.Remove(_bodyScratch[i]);
        }

        private void ReleaseAllBodies()
        {
            foreach (var kv in _bodies)
                if (Entity.FromHandle(kv.Value) is Ped ped && ped.Exists()) ReleaseBody(ped, Vector3.Zero);
            _bodies.Clear();
        }
    }
}
