using System.Collections.Generic;
using System.Globalization;

namespace GtaMods.Core
{
    // Kiểu dữ liệu thuần (không gọi hàm GTA) -> dùng được trong test tự động ngoài game.

    public enum ItemCategory { Weapon, Ammo, Cash, Loot, Misc }

    /// <summary>Định nghĩa vật phẩm (đăng ký một lần, dùng chung mọi module).</summary>
    public sealed class ItemDef
    {
        public string Id;
        public string Name;
        public ItemCategory Category;
        public float Weight;        // kg mỗi đơn vị
        public bool Stackable;
        public string Model;        // vật thể hiện ra khi nằm dưới đất (null = túi giấy)
    }

    /// <summary>Một chồng vật phẩm. Vật phẩm không xếp chồng (vũ khí) có Quantity = 1 và dữ liệu riêng (độ bền...).</summary>
    public sealed class ItemStack
    {
        public string Id;
        public int Quantity;
        public readonly Dictionary<string, string> Data = new Dictionary<string, string>();

        public float GetFloat(string key, float fallback) =>
            Data.TryGetValue(key, out string v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;

        public void SetFloat(string key, float value) => Data[key] = value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
