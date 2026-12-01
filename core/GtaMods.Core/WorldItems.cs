using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;

namespace GtaMods.Core
{
    /// <summary>
    /// Vật phẩm nằm dưới đất trong thế giới game: hiện thành vật thể thật + mũi tên vàng phía trên (kiểu pickup của GTA).
    /// Đứng gần, nhấn E để nhặt vào túi (có động tác cúi nhặt). Vật thể chỉ được tạo khi bạn ở gần (&lt; 120m).
    /// Mod nào cũng gọi Update() được (chỉ chạy một lần mỗi frame); gọi Shutdown() khi script dừng để xóa vật thể.
    /// Không lưu qua lần chơi: đồ rơi tồn tại tối đa vài phút (mặc định 10 phút).
    /// </summary>
    public static class WorldItems
    {
        private sealed class Drop
        {
            public ItemStack Stack;
            public Vector3 Pos;
            public Prop Prop;
            public int Expire;
            public string Label;
        }

        private static readonly List<Drop> Drops = new List<Drop>();
        private static int _lastFrame, _nextScan;
        private static Drop _near;

        /// <summary>Kho trên người (mod vũ khí / mặc định 30 kg).</summary>
        public static Func<Container> PlayerContainer = () =>
            WeaponRules.PlayerContainer?.Invoke() ?? Inventory.TryGetLoaded(Inventory.PlayerContainerId(Character.Current))
            ?? Inventory.Get(Inventory.PlayerContainerId(Character.Current), 30f, true);

        public static int Count => Drops.Count;

        /// <summary>Vị trí và tên các món đồ đang nằm dưới đất (cho chế độ Tập trung).</summary>
        public static void CopyTo(List<FocusHint> into, Vector3 near, float radius)
        {
            foreach (Drop d in Drops)
                if (d.Pos.DistanceTo(near) < radius) into.Add(new FocusHint { Pos = d.Pos, Label = d.Label, Kind = HintKind.Loot });
        }

        /// <summary>
        /// Mod Valuables đăng ký: rải đồ quý theo bảng ("vault", "debtor"...) quanh vị trí. Mod khác (cướp ngân hàng, phi vụ)
        /// gọi qua đây; không cài Valuables thì không có gì xảy ra.
        /// </summary>
        public static Action<string, Vector3> SpawnLoot;

        /// <summary>Đặt một chồng vật phẩm xuống đất tại vị trí.</summary>
        public static void Place(ItemStack stack, Vector3 pos, int lifetimeMs = 600000)
        {
            if (stack == null) return;
            if (Drops.Count >= 40) RemoveAt(0);
            float z = World.GetGroundHeight(pos + new Vector3(0, 0, 1.5f));
            if (z > 0 && Math.Abs(z - pos.Z) < 3f) pos.Z = z;
            Drops.Add(new Drop { Stack = stack, Pos = pos, Expire = Game.GameTime + lifetimeMs, Label = Inventory.DisplayName(stack) });
        }

        /// <summary>Các chồng đồ đang nằm dưới đất trong bán kính (cho bảng "Mặt đất" của kho dạng lưới).</summary>
        public static void NearStacks(Vector3 pos, float radius, List<ItemStack> into)
        {
            foreach (Drop d in Drops) if (d.Pos.DistanceTo(pos) < radius) into.Add(d.Stack);
        }

        /// <summary>
        /// Nhặt (một phần) chồng đồ dưới đất: trả về chồng đã lấy ra, null nếu không còn.
        /// Lấy hết thì vật thể biến mất; lấy một phần thì phần còn lại vẫn nằm đó.
        /// </summary>
        public static ItemStack Take(ItemStack stack, int amount)
        {
            int i = Drops.FindIndex(d => d.Stack == stack);
            if (i < 0 || amount <= 0) return null;
            Drop drop = Drops[i];
            if (amount < stack.Quantity)
            {
                var part = new ItemStack { Id = stack.Id, Quantity = amount };
                foreach (var kv in stack.Data) part.Data[kv.Key] = kv.Value;
                stack.Quantity -= amount;
                drop.Label = Inventory.DisplayName(stack);
                return part;
            }
            RemoveAt(i);
            if (_near == drop) _near = null;
            return stack;
        }

        /// <summary>Tạo vật phẩm mới rồi đặt xuống đất (giá trị, tên riêng trong data).</summary>
        public static void Spawn(string itemId, Vector3 pos, Dictionary<string, string> data = null, int lifetimeMs = 600000)
        {
            var s = new ItemStack { Id = itemId, Quantity = 1 };
            if (data != null) foreach (var kv in data) s.Data[kv.Key] = kv.Value;
            Place(s, pos, lifetimeMs);
        }

        /// <summary>Gọi mỗi frame. Tạo / xóa vật thể theo khoảng cách, vẽ mũi tên, cho nhặt bằng E.</summary>
        public static void Update()
        {
            int frame = Game.FrameCount;
            if (frame == _lastFrame || Drops.Count == 0) return;
            _lastFrame = frame;
            Ped player = Game.Player.Character;
            int now = Game.GameTime;

            if (now >= _nextScan)
            {
                _nextScan = now + 500;
                _near = null;
                float best = 1.6f;
                for (int i = Drops.Count - 1; i >= 0; i--)
                {
                    Drop d = Drops[i];
                    if (now > d.Expire) { RemoveAt(i); continue; }
                    float dist = d.Pos.DistanceTo(player.Position);
                    if (dist < 120f && (d.Prop == null || !d.Prop.Exists())) SpawnProp(d);
                    else if (dist > 160f && d.Prop != null) { if (d.Prop.Exists()) d.Prop.Delete(); d.Prop = null; }
                    if (dist < best && !player.IsInVehicle()) { best = dist; _near = d; }
                }
            }

            // Mũi tên vàng nhấp nhô trên đồ rơi ở gần
            foreach (Drop d in Drops)
            {
                if (d.Pos.DistanceTo(player.Position) > 40f) continue;
                Function.Call(Hash.DRAW_MARKER, 2, d.Pos.X, d.Pos.Y, d.Pos.Z + 0.7f, 0f, 0f, 0f, 180f, 0f, 0f, 0.25f, 0.25f, 0.25f,
                    255, 200, 40, 180, true, true, 2, false, null, null, false);
            }

            if (_near != null && !player.IsDead)
            {
                Container bag = PlayerContainer();
                bool fits = bag.CanFitStack(_near.Stack);
                Screen.ShowHelpTextThisFrame(fits ? $"~INPUT_CONTEXT~ Nhat {_near.Label}" : $"{_near.Label}: ~r~tui da day~s~ ({bag.Weight:0.#}/{bag.MaxWeight:0} kg)");
                if (fits && Game.IsControlJustPressed(Control.Context)) PickUp(_near, bag);
            }
        }

        private static void PickUp(Drop d, Container bag)
        {
            Ped p = Game.Player.Character;
            Function.Call(Hash.REQUEST_ANIM_DICT, "pickup_object");
            if (Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "pickup_object"))
                p.Task.PlayAnimation("pickup_object", "pickup_low", 8f, 1000, AnimationFlags.None);
            Inventory.AddStack(bag, d.Stack);
            Notification.Show($"Da nhat ~g~{d.Label}~s~ ({bag.Weight:0.#}/{bag.MaxWeight:0} kg)");
            Drops.Remove(d);
            if (d.Prop != null && d.Prop.Exists()) d.Prop.Delete();
            _near = null;
        }

        private static void SpawnProp(Drop d)
        {
            string model = Inventory.Def(d.Stack.Id)?.Model;
            foreach (string m in new[] { model, "prop_paper_bag_small" })
            {
                if (string.IsNullOrEmpty(m)) continue;
                var mdl = new Model(m);
                if (!mdl.IsInCdImage || !mdl.Request(1000)) continue;
                d.Prop = World.CreateProp(mdl, d.Pos + new Vector3(0, 0, 0.3f), false, true);
                mdl.MarkAsNoLongerNeeded();
                if (d.Prop == null) continue;
                d.Prop.IsPositionFrozen = false;
                d.Prop.IsCollisionEnabled = true;
                return;
            }
        }

        private static void RemoveAt(int i)
        {
            Drop d = Drops[i];
            if (d.Prop != null && d.Prop.Exists()) d.Prop.Delete();
            Drops.RemoveAt(i);
        }

        /// <summary>Xóa mọi vật thể đã tạo (gọi khi script dừng / tải lại).</summary>
        public static void Shutdown()
        {
            for (int i = Drops.Count - 1; i >= 0; i--) RemoveAt(i);
        }
    }
}
