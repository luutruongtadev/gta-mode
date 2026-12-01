using System.Drawing;
using System.Globalization;

namespace GtaMods.Core
{
    /// <summary>Biểu tượng (2 chữ), màu ô và dòng mô tả của vật phẩm - dùng chung cho kho dạng lưới / vòng túi đồ.</summary>
    public static class ItemVisuals
    {
        public static string Icon(string id, string name)
        {
            if (id.StartsWith("val:")) return "$$";
            if (id == Inventory.CashId || id.StartsWith("loot:cashbag")) return "$";
            if (id == Inventory.MeatId) return "Th";
            if (id == Inventory.PeltId) return "Da";
            if (id == Inventory.FishId) return "Ca";
            if (id.StartsWith("bag:")) return "Tu";
            if (id.StartsWith("ammo:")) return "Dn";
            if (id.StartsWith("weapon:")) return Short(name, "Sg");
            return Short(name, "?");
        }

        private static string Short(string name, string fallback)
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            string[] w = name.Split(' ');
            if (w.Length >= 2 && w[0].Length > 0 && w[1].Length > 0) return char.ToUpperInvariant(w[0][0]).ToString() + char.ToLowerInvariant(w[1][0]);
            return name.Length >= 2 ? name.Substring(0, 2) : name;
        }

        public static Color ColorOf(string id)
        {
            if (id.StartsWith("weapon:")) return Color.FromArgb(255, 120, 45, 45);
            if (id.StartsWith("ammo:")) return Color.FromArgb(255, 150, 90, 30);
            if (id == Inventory.CashId || id.StartsWith("loot:cashbag")) return Color.FromArgb(255, 40, 120, 60);
            if (id.StartsWith("val:")) return Color.FromArgb(255, 160, 120, 20);
            if (id.StartsWith("loot:")) return Color.FromArgb(255, 60, 110, 70);
            if (id.StartsWith("bag:")) return Color.FromArgb(255, 70, 70, 130);
            return Color.FromArgb(255, 70, 80, 100);
        }

        /// <summary>"0.5 kg - ~$1.200 - DO NONG"...</summary>
        public static string Describe(ItemStack s, long gameMinute)
        {
            string text = Inventory.StackWeight(s).ToString("0.##", CultureInfo.InvariantCulture) + " kg";
            int value = Inventory.ValueOf(s);
            if (value > 0) text += "  -  ~$" + value.ToString("N0", CultureInfo.InvariantCulture);
            if (s.Data.TryGetValue("dur", out string dur)) text += "  -  do ben " + dur + "%";
            if (s.Data.TryGetValue("hot", out string h) && long.TryParse(h, NumberStyles.Integer, CultureInfo.InvariantCulture, out long until) && until > gameMinute)
                text += "  -  ~r~DO NONG~s~";
            return text;
        }

        /// <summary>Ô đã lưu trong lưới (người chơi tự sắp xếp), -1 nếu chưa có.</summary>
        public static int Slot(ItemStack s) =>
            s.Data.TryGetValue("slot", out string v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : -1;

        public static void SetSlot(ItemStack s, int slot)
        {
            if (slot < 0) s.Data.Remove("slot");
            else s.Data["slot"] = slot.ToString(CultureInfo.InvariantCulture);
        }
    }
}
