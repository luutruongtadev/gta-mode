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

        // ------------------------------------------------------------------ chỉnh vị trí túi trong game

        public static readonly string[] FitNames = { "X (trai/phai)", "Y (truoc/sau)", "Z (len/xuong)", "Xoay X", "Xoay Y", "Xoay Z" };
        public const float FitMaxOffset = 0.6f;

        /// <summary>Vị trí mặc định của túi: X, Y, Z (m), RX, RY, RZ (độ).</summary>
        public static float[] DefaultFit(BagType b) => new[] { b.X, b.Y, b.Z, b.RX, b.RY, b.RZ };

        /// <summary>Đổi một trục: vị trí bước 1 cm (tinh 2 mm), góc bước 5° (tinh 1°). Vị trí giới hạn ±0,6 m, góc quay vòng -180..180.</summary>
        public static void Nudge(float[] fit, int field, int dir, bool fine)
        {
            if (fit == null || field < 0 || field > 5 || dir == 0) return;
            if (field < 3)
            {
                float v = fit[field] + dir * (fine ? 0.002f : 0.01f);
                fit[field] = (float)Math.Round(Math.Max(-FitMaxOffset, Math.Min(FitMaxOffset, v)), 3);
            }
            else
            {
                float v = fit[field] + dir * (fine ? 1f : 5f);
                while (v > 180f) v -= 360f;
                while (v <= -180f) v += 360f;
                fit[field] = v;
            }
        }

        public static string FormatFit(float[] fit)
        {
            var parts = new string[6];
            for (int i = 0; i < 6; i++) parts[i] = fit[i].ToString(i < 3 ? "0.###" : "0.#", CultureInfo.InvariantCulture);
            return string.Join(",", parts);
        }

        /// <summary>Đọc "x,y,z,rx,ry,rz". Sai định dạng / vượt giới hạn thì trả null (dùng mặc định).</summary>
        public static float[] ParseFit(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            string[] p = s.Split(',');
            if (p.Length != 6) return null;
            var fit = new float[6];
            for (int i = 0; i < 6; i++)
            {
                if (!float.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out fit[i]) || float.IsNaN(fit[i]) || float.IsInfinity(fit[i])) return null;
                if (i < 3 && Math.Abs(fit[i]) > FitMaxOffset + 0.001f) return null;
            }
            return fit;
        }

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
