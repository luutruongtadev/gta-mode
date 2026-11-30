using System;
using System.Globalization;
using System.Text;

namespace RealisticWanted
{
    // =====================================================================================
    // HỒ SƠ TRUY NÃ DÀI HẠN – code thuần (không gọi hàm GTA) -> có test tự động trong tests/.
    //  - Sau khi thoát truy nã, cảnh sát vẫn giữ hồ sơ: mặt, trang phục, xe (model + biển số),
    //    vũ khí đã dùng, có đồng phạm hay không, và một VÙNG ĐỎ quanh nơi bị thấy lần cuối.
    //  - Hồ sơ hết hạn theo NGÀY TRONG GAME (1 sao ~1 ngày ... 5 sao ~7 ngày, 6 sao ~10 ngày).
    //  - Gặp cảnh sát trong vùng đỏ: "mức nghi ngờ" tăng dần theo số đặc điểm còn khớp.
    //    Đầy thì bị truy nã lại với số sao cũ. Đổi đồ + đổi xe + đeo mặt nạ -> tăng rất chậm / không tăng.
    //  - Mỗi nhân vật (Michael / Franklin / Trevor / nhân vật khác) có hồ sơ riêng.
    // =====================================================================================

    public sealed class WantedProfile
    {
        public int Stars;                 // 1-6
        public float X, Y, Z;             // tâm vùng đỏ (nơi bị thấy lần cuối)
        public long ExpireMinute;         // phút trong game (tính từ 1/1/2000) thì hết hạn
        public bool FaceKnown;            // biết mặt (không đeo mặt nạ khi bị thấy / bị camera quay)
        public string Outfit = "";        // mã trang phục (chuỗi số), rỗng = không rõ
        public int VehicleModel;          // 0 = không rõ xe
        public string Plate = "";
        public string VehicleText = "";   // "Sultan xanh" - để hiện mô tả
        public int Weapon;                // hash vũ khí đã dùng (0 = không rõ)
        public string WeaponText = "";
        public bool Accomplice;           // có đồng phạm đi cùng xe
        public bool Cctv;                 // có hình từ camera an ninh

        public bool IsEmpty => Stars <= 0;
    }

    /// <summary>Đặc điểm hiện tại của người chơi (do Main đọc từ game rồi đưa vào).</summary>
    public struct CurrentLook
    {
        public bool Masked;
        public string Outfit;
        public int VehicleModel;
        public string Plate;
        public int Weapon;          // vũ khí đang cầm, 0 = tay không / cất đi
        public bool WithPassenger;  // đang trong xe có người khác
    }

    public static class ProfileRules
    {
        public const int MinutesPerDay = 1440;

        /// <summary>Hệ số chỉnh trong RealisticWanted.ini [Profile].</summary>
        public static float ZoneScale = 1f, DurationScale = 1f;

        /// <summary>Bán kính vùng đỏ theo số sao (m): 1 sao 450m ... 5 sao 1250m, 6 sao 1450m.</summary>
        public static float ZoneRadius(int stars) => stars <= 0 ? 0f : (250f + Clamp(stars, 1, 6) * 200f) * ZoneScale;

        /// <summary>Hồ sơ còn hiệu lực bao lâu (phút trong game).</summary>
        public static int DurationMinutes(int stars) => (int)(BaseDuration(stars) * DurationScale);

        private static int BaseDuration(int stars)
        {
            switch (Clamp(stars, 1, 6))
            {
                case 1: return 1 * MinutesPerDay;
                case 2: return 2 * MinutesPerDay;
                case 3: return 3 * MinutesPerDay;
                case 4: return 5 * MinutesPerDay;
                case 5: return 7 * MinutesPerDay;
                default: return 10 * MinutesPerDay;
            }
        }

        // Trọng số mỗi đặc điểm khớp: mức nghi ngờ tăng thêm mỗi giây (đầy = 1)
        public const float FaceRate = 0.10f;      // chỉ có mặt: ~10 giây bị nhìn rõ ở gần
        public const float OutfitRate = 0.30f;
        public const float VehicleRate = 0.45f;   // cùng model + cùng biển số
        public const float WeaponRate = 0.15f;
        public const float AccompliceRate = 0.12f;
        public const float DecayPerSecond = 0.12f;

        /// <summary>Tầm nhận ra mặt ngắn hơn tầm nhận ra xe / quần áo.</summary>
        public const float FaceRange = 15f, OutfitRange = 30f, VehicleRange = 45f;

        /// <summary>Mức nghi ngờ tăng thêm mỗi giây khi một cảnh sát nhìn thấy bạn ở khoảng cách dist.</summary>
        public static float SuspicionRate(WantedProfile p, CurrentLook now, float dist, bool inVehicle, bool cctvOnly = false)
        {
            if (p == null || p.IsEmpty) return 0f;
            float rate = 0f;
            int matches = 0;

            bool vehicleMatch = inVehicle && VehicleMatches(p, now);
            if (vehicleMatch && dist <= VehicleRange) { rate += VehicleRate; matches++; }

            // Trong xe: chỉ thấy rõ mặt / áo khi ở rất gần
            float personRange = inVehicle ? 10f : 1f;
            if (p.FaceKnown && !now.Masked && dist <= (inVehicle ? personRange : FaceRange)) { rate += FaceRate; matches++; }
            if (!string.IsNullOrEmpty(p.Outfit) && p.Outfit == now.Outfit && dist <= (inVehicle ? personRange : OutfitRange)) { rate += OutfitRate; matches++; }
            if (p.Weapon != 0 && now.Weapon == p.Weapon && !inVehicle && dist <= OutfitRange) { rate += WeaponRate; matches++; }
            if (p.Accomplice && inVehicle && now.WithPassenger && matches > 0) { rate += AccompliceRate; matches++; }

            // Khớp nhiều đặc điểm cùng lúc -> chắc chắn hơn
            if (matches >= 3) rate *= 1.3f;
            // Hồ sơ nặng thì cảnh sát chú ý hơn
            rate *= 1f + (Clamp(p.Stars, 1, 6) - 1) * 0.1f;
            return rate;
        }

        /// <summary>Đang đi đúng chiếc xe trong hồ sơ (cùng model + cùng biển số).</summary>
        public static bool VehicleMatches(WantedProfile p, CurrentLook now) =>
            p != null && p.VehicleModel != 0 && now.VehicleModel == p.VehicleModel && !string.IsNullOrEmpty(p.Plate) &&
            string.Equals(Norm(now.Plate), Norm(p.Plate), StringComparison.Ordinal);

        /// <summary>Cập nhật mức nghi ngờ sau dt giây. Trả về true nếu vừa đầy (bị nhận ra).</summary>
        public static bool StepSuspicion(ref float suspicion, float rate, float dt)
        {
            if (rate > 0f) suspicion += rate * dt;
            else suspicion -= DecayPerSecond * dt;
            if (suspicion < 0f) suspicion = 0f;
            if (suspicion >= 1f) { suspicion = 1f; return true; }
            return false;
        }

        public static bool InZone(WantedProfile p, float x, float y)
        {
            if (p == null || p.IsEmpty) return false;
            float dx = x - p.X, dy = y - p.Y, r = ZoneRadius(p.Stars);
            return dx * dx + dy * dy <= r * r;
        }

        public static bool Expired(WantedProfile p, long nowMinute) => p == null || p.IsEmpty || nowMinute >= p.ExpireMinute;

        /// <summary>Gộp vụ mới vào hồ sơ cũ: lấy số sao cao hơn, gia hạn, tâm vùng mới; đặc điểm mới ghi đè nếu có.</summary>
        public static void Merge(WantedProfile into, WantedProfile fresh, long nowMinute)
        {
            into.Stars = Math.Max(into.Stars, fresh.Stars);
            into.X = fresh.X; into.Y = fresh.Y; into.Z = fresh.Z;
            into.ExpireMinute = Math.Max(into.ExpireMinute, nowMinute + DurationMinutes(into.Stars));
            into.FaceKnown |= fresh.FaceKnown;
            if (!string.IsNullOrEmpty(fresh.Outfit)) into.Outfit = fresh.Outfit;
            if (fresh.VehicleModel != 0) { into.VehicleModel = fresh.VehicleModel; into.Plate = fresh.Plate; into.VehicleText = fresh.VehicleText; }
            if (fresh.Weapon != 0) { into.Weapon = fresh.Weapon; into.WeaponText = fresh.WeaponText; }
            into.Accomplice |= fresh.Accomplice;
            into.Cctv |= fresh.Cctv;
        }

        /// <summary>Dòng mô tả hiện dưới sao (chữ không dấu).</summary>
        public static string Describe(WantedProfile p, CurrentLook now)
        {
            if (p == null || p.IsEmpty) return "";
            var sb = new StringBuilder();
            void Add(string s) { if (sb.Length > 0) sb.Append(" - "); sb.Append(s); }
            Add(p.FaceKnown ? (now.Masked ? "Mat: da biet (dang che)" : "~r~Mat: da biet~s~") : "Mat: chua ro");
            if (!string.IsNullOrEmpty(p.Outfit)) Add(p.Outfit == now.Outfit ? "~r~Trang phuc khop~s~" : "Da doi do");
            if (p.VehicleModel != 0)
            {
                bool same = VehicleMatches(p, now);
                Add(same ? $"~r~Xe {p.VehicleText} [{p.Plate.Trim()}]~s~" : $"Xe {p.VehicleText} [{p.Plate.Trim()}]");
            }
            if (p.Weapon != 0) Add((now.Weapon == p.Weapon ? "~r~" : "") + "Sung: " + p.WeaponText + (now.Weapon == p.Weapon ? "~s~" : ""));
            if (p.Accomplice) Add("Co dong pham");
            if (p.Cctv) Add("Co hinh camera");
            return sb.ToString();
        }

        public static string FormatLeft(long minutes)
        {
            if (minutes <= 0) return "0p";
            long d = minutes / MinutesPerDay, h = minutes % MinutesPerDay / 60;
            return d > 0 ? $"{d} ngay {h} gio" : $"{h} gio {minutes % 60} phut";
        }

        private static string Norm(string s) => (s ?? "").Trim().ToUpperInvariant();
        public static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
    }

    // =====================================================================================
    // Lưu / đọc hồ sơ (thuần, có test).
    // =====================================================================================
    public static class ProfileCodec
    {
        public static string Serialize(WantedProfile p)
        {
            if (p == null || p.IsEmpty) return "";
            return string.Join("|",
                I(p.Stars), F(p.X), F(p.Y), F(p.Z), p.ExpireMinute.ToString(CultureInfo.InvariantCulture),
                p.FaceKnown ? "1" : "0", Esc(p.Outfit), I(p.VehicleModel), Esc(p.Plate), Esc(p.VehicleText),
                I(p.Weapon), Esc(p.WeaponText), p.Accomplice ? "1" : "0", p.Cctv ? "1" : "0");
        }

        public static WantedProfile Parse(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string[] f = raw.Split('|');
            if (f.Length < 14) return null;
            var p = new WantedProfile();
            if (!int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out p.Stars) || p.Stars <= 0) return null;
            p.Stars = ProfileRules.Clamp(p.Stars, 1, 6);
            p.X = PF(f[1]); p.Y = PF(f[2]); p.Z = PF(f[3]);
            long.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out p.ExpireMinute);
            p.FaceKnown = f[5] == "1";
            p.Outfit = Unesc(f[6]);
            p.VehicleModel = PI(f[7]);
            p.Plate = Unesc(f[8]);
            p.VehicleText = Unesc(f[9]);
            p.Weapon = PI(f[10]);
            p.WeaponText = Unesc(f[11]);
            p.Accomplice = f[12] == "1";
            p.Cctv = f[13] == "1";
            return p;
        }

        private static string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        private static string F(float v) => v.ToString("0.0", CultureInfo.InvariantCulture);
        private static int PI(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
        private static float PF(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0f;
        private static string Esc(string s) => (s ?? "").Replace("%", "%25").Replace("|", "%7C").Replace(";", "%3B").Replace("=", "%3D");
        private static string Unesc(string s) => s.Replace("%3D", "=").Replace("%3B", ";").Replace("%7C", "|").Replace("%25", "%");
    }
}
