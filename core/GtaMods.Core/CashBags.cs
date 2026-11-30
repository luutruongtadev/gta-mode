using System.Collections.Generic;
using System.Linq;
using GTA;

namespace GtaMods.Core
{
    /// <summary>
    /// Túi tiền chưa đếm (cướp ngân hàng, xe chở tiền...): vật phẩm nặng trong kho đồ chung.
    /// Chỉ đổi thành tiền mặt khi đã an toàn (hết truy nã, xa nơi gây án); chết / bị bắt thì mất.
    /// Dùng chung cho BankRobbery và Jobs -> cài mod nào cũng đếm được túi tiền.
    /// </summary>
    public static class CashBags
    {
        public const string Id = "loot:cashbag";
        public const float Kg = 4f;

        static CashBags()
        {
            Inventory.Register(new ItemDef { Id = Id, Name = "Tui tien (chua dem)", Category = ItemCategory.Loot, Weight = Kg, Stackable = false });
        }

        public static void EnsureDef() { /* gọi để chạy static constructor */ }

        private static Container Bag() =>
            WeaponRules.PlayerContainer?.Invoke() ?? Inventory.TryGetLoaded(Inventory.PlayerContainerId(Character.Current))
            ?? Inventory.Get(Inventory.PlayerContainerId(Character.Current), 30f, true);

        /// <summary>Thêm một túi tiền vào người. false nếu quá nặng.</summary>
        public static bool Add(int value, out string error)
        {
            Container bag = Bag();
            var probe = new ItemStack { Id = Id, Quantity = 1 };
            if (!bag.CanFitStack(probe)) { error = $"Qua nang ({bag.Weight:0}/{bag.MaxWeight:0} kg)"; return false; }
            Inventory.Add(bag, Id, 1, new Dictionary<string, string> { ["value"] = value.ToString(System.Globalization.CultureInfo.InvariantCulture), ["name"] = $"Tui tien ${value:N0}" });
            error = null;
            return true;
        }

        public static bool HasAny() => Bag().Find(Id) != null;

        /// <summary>Đổi mọi túi đang mang thành tiền mặt; trả về tổng tiền.</summary>
        public static int ConvertAll()
        {
            Container bag = Bag();
            int total = 0;
            foreach (ItemStack s in bag.Items.Where(i => i.Id == Id).ToList())
            {
                total += Inventory.ValueOf(s);
                Inventory.RemoveStack(bag, s);
            }
            if (total > 0) Game.Player.Money += total;
            return total;
        }

        /// <summary>Mất mọi túi đang mang (chết / bị bắt). Trả về true nếu có túi bị mất.</summary>
        public static bool LoseAll()
        {
            Container bag = Bag();
            var list = bag.Items.Where(i => i.Id == Id).ToList();
            foreach (ItemStack s in list) Inventory.RemoveStack(bag, s);
            return list.Count > 0;
        }
    }
}
