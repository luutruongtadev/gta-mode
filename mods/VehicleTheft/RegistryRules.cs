using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VehicleTheft
{
    /// <summary>Một xe đã đăng ký. Khóa là BIỂN SỐ (không dùng handle entity để lưu).</summary>
    public sealed class RegEntry
    {
        public string Plate = "";
        public int Model;
        public string Name = "";
        public Tier Tier;
        public int Price;
        public int Primary, Secondary, Pearl = -1, WheelColor = -1, WheelType = -1, Tint = -1, Livery = -1, PlateStyle;
        public string Mods = "";     // "loai:chiso,loai:chiso" (chỉ mod đã lắp)
        public string Toggles = "";  // "18,22" (turbo, xenon...)
        public bool Destroyed;
    }

    /// <summary>
    /// Luật thuần của Đăng ký xe (không gọi hàm GTA → test tự động được): giá, điều kiện gỡ định vị, biển số mới, lưu / đọc.
    /// </summary>
    public static class RegistryRules
    {
        public const int PlateLength = 8;
        private const string Letters = "ABCDEFGHJKLMNPRSTUVWXYZ"; // bỏ I, O, Q cho dễ đọc

        // Màu sơn cho phép chọn ở tiệm: tên hiển thị (không dấu) + mã màu của game
        public static readonly string[] PaintNames = { "Giu mau cu", "Den", "Bac", "Trang", "Do", "Cam", "Vang", "Xanh la", "Xanh duong", "Tim", "Hong" };
        public static readonly int[] PaintIds = { -1, 0, 4, 111, 27, 38, 89, 53, 64, 145, 135 };

        private static int Round50(double v) => (int)Math.Round(v / 50.0) * 50;

        /// <summary>Phí đăng ký: lần đầu (chưa từng đăng ký xe nào) miễn phí; sau đó % giá xe, tối thiểu $250.</summary>
        public static int RegisterFee(int registeredEver, int price, int percent) =>
            registeredEver <= 0 ? 0 : Math.Max(250, Round50(Math.Max(0, price) * Math.Max(0, percent) / 100.0));

        /// <summary>Phí lấy lại xe bị phá hủy: % giá xe, tối thiểu $500.</summary>
        public static int RecoverFee(int price, int percent) => Math.Max(500, Round50(Math.Max(0, price) * Math.Max(0, percent) / 100.0));

        /// <summary>Giá xưởng mua xe: giá bán lại × tình trạng xe (máy / thân xe 0..1000, xe nát nhất còn 40%), làm tròn 50.</summary>
        public static int SellPrice(int resale, float engineHealth, float bodyHealth)
        {
            float h = Math.Min(engineHealth, bodyHealth) / 1000f;
            float f = h < 0.4f ? 0.4f : h > 1f ? 1f : h;
            return Math.Max(0, Round50(Math.Max(0, resale) * f));
        }

        /// <summary>Vector hướng (x, y) từ heading của GTA (độ, 0 = bắc, ngược chiều kim đồng hồ).</summary>
        public static void Forward(float headingDeg, out float x, out float y)
        {
            double a = headingDeg * Math.PI / 180.0;
            x = (float)-Math.Sin(a);
            y = (float)Math.Cos(a);
        }

        /// <summary>Lưu vị trí xưởng: "x,y,z,heading,sâu,nâng cửa,mẫu cửa".</summary>
        public static string EncodeGeo(float x, float y, float z, float h, float depth, float doorZ, int model) =>
            string.Join(",", F(x), F(y), F(z), F(h), F(depth), F(doorZ), model.ToString(CultureInfo.InvariantCulture));

        public static bool DecodeGeo(string s, out float x, out float y, out float z, out float h, out float depth, out float doorZ, out int model)
        {
            x = y = z = h = depth = doorZ = 0f; model = 0;
            if (string.IsNullOrEmpty(s)) return false;
            string[] f = s.Split(',');
            if (f.Length < 7) return false;
            var ci = CultureInfo.InvariantCulture;
            const NumberStyles ns = NumberStyles.Float;
            return float.TryParse(f[0], ns, ci, out x) && float.TryParse(f[1], ns, ci, out y) && float.TryParse(f[2], ns, ci, out z)
                   && float.TryParse(f[3], ns, ci, out h) && float.TryParse(f[4], ns, ci, out depth) && float.TryParse(f[5], ns, ci, out doorZ)
                   && int.TryParse(f[6], NumberStyles.Integer, ci, out model);
        }

        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>Gỡ định vị: xe thường không có định vị; xe sang cần uy tín (đã đăng ký đủ số xe).</summary>
        public static bool CanRemoveTracker(Tier t, int registeredEver, int luxuryNeed) =>
            t != Tier.Luxury || registeredEver >= luxuryNeed;

        public static int TrackerFee(Tier t, int feeMid, int feeLuxury) => t == Tier.Luxury ? feeLuxury : t == Tier.Mid ? feeMid : 0;

        public static int TrackerMs(Tier t, int secMid, int secLuxury) => (t == Tier.Luxury ? secLuxury : secMid) * 1000;

        /// <summary>Chuẩn hóa biển số để so sánh (game hay thêm khoảng trắng).</summary>
        public static string NormPlate(string p) => (p ?? "").Trim().ToUpperInvariant();

        /// <summary>Biển mới dạng "12ABC345", không trùng biển đã có.</summary>
        public static string NewPlate(Random rnd, ICollection<string> taken)
        {
            var sb = new StringBuilder(PlateLength);
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                sb.Clear();
                sb.Append((char)('0' + rnd.Next(10))).Append((char)('0' + rnd.Next(10)));
                for (int i = 0; i < 3; i++) sb.Append(Letters[rnd.Next(Letters.Length)]);
                for (int i = 0; i < 3; i++) sb.Append((char)('0' + rnd.Next(10)));
                string p = sb.ToString();
                if (taken == null || !taken.Contains(p)) return p;
            }
            return "LN" + rnd.Next(100000, 999999).ToString(CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------ lưu / đọc

        private static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

        private static string Esc(string s) => (s ?? "").Replace("%", "%25").Replace("|", "%7C");
        private static string Unesc(string s) => s.Replace("%7C", "|").Replace("%25", "%");

        public static string Encode(RegEntry e) => string.Join("|", new[]
        {
            "1", Esc(NormPlate(e.Plate)), I(e.Model), Esc(e.Name), I((int)e.Tier), I(e.Price),
            I(e.Primary), I(e.Secondary), I(e.Pearl), I(e.WheelColor), I(e.WheelType), I(e.Tint), I(e.Livery), I(e.PlateStyle),
            e.Mods ?? "", e.Toggles ?? "", e.Destroyed ? "1" : "0",
        });

        /// <summary>Đọc một dòng đã lưu; sai định dạng thì trả null (bỏ qua, không làm hỏng các xe khác).</summary>
        public static RegEntry Decode(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            string[] f = s.Split('|');
            if (f.Length < 17 || f[0] != "1") return null;
            var e = new RegEntry { Plate = NormPlate(Unesc(f[1])), Name = Unesc(f[3]), Mods = f[14], Toggles = f[15], Destroyed = f[16] == "1" };
            if (e.Plate.Length == 0) return null;
            int[] n = new int[12];
            int[] idx = { 2, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13 };
            for (int i = 0; i < idx.Length; i++)
                if (!int.TryParse(f[idx[i]], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i])) return null;
            e.Model = n[0];
            e.Tier = (Tier)Math.Max(0, Math.Min(2, n[1]));
            e.Price = n[2]; e.Primary = n[3]; e.Secondary = n[4]; e.Pearl = n[5]; e.WheelColor = n[6];
            e.WheelType = n[7]; e.Tint = n[8]; e.Livery = n[9]; e.PlateStyle = n[10];
            return e;
        }

        /// <summary>Tách chuỗi mod "loai:chiso,..." (bỏ qua phần sai).</summary>
        public static List<KeyValuePair<int, int>> ParseMods(string s)
        {
            var l = new List<KeyValuePair<int, int>>();
            if (string.IsNullOrEmpty(s)) return l;
            foreach (string part in s.Split(','))
            {
                int c = part.IndexOf(':');
                if (c <= 0) continue;
                if (int.TryParse(part.Substring(0, c), NumberStyles.Integer, CultureInfo.InvariantCulture, out int t)
                    && int.TryParse(part.Substring(c + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && t >= 0 && v >= 0)
                    l.Add(new KeyValuePair<int, int>(t, v));
            }
            return l;
        }

        public static List<int> ParseInts(string s)
        {
            var l = new List<int>();
            if (string.IsNullOrEmpty(s)) return l;
            foreach (string part in s.Split(','))
                if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)) l.Add(v);
            return l;
        }
    }
}
