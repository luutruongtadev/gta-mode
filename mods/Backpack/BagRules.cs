using System;
using System.Collections.Generic;
using System.Globalization;

namespace Backpack
{
    // =====================================================================================
    // TÚI ĐEO – code thuần (không gọi hàm GTA) -> có test tự động.
    // Đeo túi thì kho đồ trên người chứa được nhiều hơn. Mỗi nhân vật có túi riêng.
    // =====================================================================================

    public sealed class BagType
    {
        public int Id;
        public string Name, Model, Desc;
        public float BonusKg;
        public int Price;
        public int Bone;                 // xương gắn túi
        public float X, Y, Z, RX, RY, RZ; // vị trí / góc gắn (chỉnh được trong Backpack.ini)
    }

    public static class BagRules
    {
        public static readonly BagType[] All =
        {
            new BagType { Id = 1, Name = "Tui deo cheo", Desc = "Nho gon, ai cung co.", BonusKg = 8f, Price = 150,
                          Model = "prop_ld_handbag", Bone = 11816, X = 0.12f, Y = -0.12f, Z = 0.05f, RX = 0f, RY = 90f, RZ = 0f },
            new BagType { Id = 2, Name = "Balo", Desc = "Deo sau lung, cho duoc kha nhieu.", BonusKg = 15f, Price = 400,
                          Model = "p_michael_backpack_s", Bone = 24818, X = 0.07f, Y = -0.11f, Z = -0.05f, RX = 0f, RY = 90f, RZ = 175f },
            new BagType { Id = 3, Name = "Tui xach lon", Desc = "Kieu tui di cuop: rat rong, nhung to va de bi chu y.", BonusKg = 30f, Price = 1200,
                          Model = "hei_p_m_bag_var22_arm_s", Bone = 24818, X = 0f, Y = -0.18f, Z = 0f, RX = 0f, RY = 90f, RZ = 180f },
        };

        public static BagType ById(int id)
        {
            foreach (BagType b in All) if (b.Id == id) return b;
            return null;
        }

        public static float Bonus(int wornId) => ById(wornId)?.BonusKg ?? 0f;

        /// <summary>
        /// Đổi / tháo túi: không cho nếu đồ đang mang vượt sức chứa mới.
        /// baseKg = sức chứa khi không đeo túi, carried = kg đang mang.
        /// </summary>
        public static bool CanSwitch(float carried, float baseKg, int newWornId, out float newCapacity)
        {
            newCapacity = baseKg + Bonus(newWornId);
            return carried <= newCapacity + 0.001f;
        }

        // ------------------------------------------------------------------ lưu / đọc: "owned=1,2;worn=2"

        public static string Serialize(ICollection<int> owned, int worn)
        {
            var ids = new List<string>();
            foreach (int id in owned) if (ById(id) != null) ids.Add(id.ToString(CultureInfo.InvariantCulture));
            return "owned=" + string.Join(",", ids) + ";worn=" + (owned.Contains(worn) ? worn : 0).ToString(CultureInfo.InvariantCulture);
        }

        public static void Parse(string raw, HashSet<int> owned, out int worn)
        {
            owned.Clear();
            worn = 0;
            if (string.IsNullOrEmpty(raw)) return;
            foreach (string part in raw.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq), v = part.Substring(eq + 1);
                if (k == "owned")
                {
                    foreach (string x in v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                        if (int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && ById(id) != null) owned.Add(id);
                }
                else if (k == "worn") int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out worn);
            }
            if (!owned.Contains(worn)) worn = 0;
        }
    }
}
