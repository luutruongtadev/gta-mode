using System;
using System.Globalization;

namespace LeonidaHud
{
    /// <summary>Luật thuần của HUD (không gọi hàm GTA - có test): khoảng cách, tốc độ, nhấp nháy, hướng đi, vòng chọn.</summary>
    internal static class HudRules
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Khoảng cách: "350 m", "1.2 km" (hoặc "900 ft", "1.4 mi" khi imperial).</summary>
        public static string Distance(float meters, bool imperial)
        {
            if (meters < 0f) meters = 0f;
            if (imperial)
            {
                float feet = meters * 3.28084f;
                if (feet < 1000f) return ((int)(feet / 10f) * 10).ToString(Inv) + " ft";
                return (meters / 1609.344f).ToString("0.0", Inv) + " mi";
            }
            if (meters < 1000f) return ((int)(meters / 10f) * 10).ToString(Inv) + " m";
            return (meters / 1000f).ToString("0.0", Inv) + " km";
        }

        /// <summary>Tốc độ từ m/s sang km/h hoặc mph (làm tròn).</summary>
        public static int Speed(float metersPerSecond, bool imperial) =>
            (int)Math.Round(Math.Max(0f, metersPerSecond) * (imperial ? 2.236936f : 3.6f));

        /// <summary>Nhấp nháy 2 lần / giây (sao truy nã khi cảnh sát mất dấu).</summary>
        public static bool Blink(int timeMs) => (timeMs / 250) % 2 == 0;

        // ------------------------------------------------------------------ thông báo BuckUp

        /// <summary>Độ hiện của thông báo (0..255): hiện dần 200ms đầu, mờ dần 400ms cuối, hết giờ = 0.</summary>
        public static int ToastAlpha(int elapsedMs, int durationMs)
        {
            if (elapsedMs < 0 || elapsedMs >= durationMs) return 0;
            if (elapsedMs < 200) return 255 * elapsedMs / 200;
            int left = durationMs - elapsedMs;
            return left < 400 ? 255 * left / 400 : 255;
        }

        /// <summary>Độ trượt vào từ mép phải (1 = còn ngoài màn hình, 0 = đúng chỗ), êm dần trong 250ms.</summary>
        public static float ToastSlide(int elapsedMs)
        {
            if (elapsedMs <= 0) return 1f;
            if (elapsedMs >= 250) return 0f;
            float t = 1f - elapsedMs / 250f;
            return t * t;
        }

        /// <summary>Tách "số tiền|nội dung" do Economy gửi. Sai định dạng thì trả false.</summary>
        public static bool ParseTx(string s, out int amount, out string label)
        {
            amount = 0; label = "";
            if (string.IsNullOrEmpty(s)) return false;
            int bar = s.IndexOf('|');
            if (bar <= 0 || !int.TryParse(s.Substring(0, bar), NumberStyles.Integer, Inv, out amount) || amount == 0) return false;
            label = s.Substring(bar + 1);
            return true;
        }

        /// <summary>"+$1,500" / "-$20".</summary>
        public static string Money(int amount) => (amount >= 0 ? "+$" : "-$") + Math.Abs((long)amount).ToString("N0", Inv);

        // ------------------------------------------------------------------ chỉ đường

        /// <summary>Góc lệch (-180..180) giữa hướng đang nhìn và hướng tới đích (độ, GTA: 0 = Bắc, tăng ngược chiều kim đồng hồ).</summary>
        public static float RelativeBearing(float fromX, float fromY, float toX, float toY, float headingDeg)
        {
            double target = Math.Atan2(-(toX - fromX), toY - fromY) * 180.0 / Math.PI; // cùng quy ước heading của GTA
            double d = target - headingDeg;
            while (d > 180.0) d -= 360.0;
            while (d < -180.0) d += 360.0;
            return (float)d;
        }

        /// <summary>Lời chỉ hướng theo góc lệch (dương = bên trái theo quy ước GTA).</summary>
        public static string DirectionText(float relative)
        {
            float a = Math.Abs(relative);
            if (a <= 20f) return "Di thang";
            if (a >= 150f) return "Quay dau";
            bool left = relative > 0f;
            if (a <= 60f) return left ? "Cheo ben trai" : "Cheo ben phai";
            return left ? "Re trai" : "Re phai";
        }

        /// <summary>
        /// Lời chỉ dẫn theo mã hướng của GENERATE_DIRECTIONS_TO_COORD (theo tài liệu native cộng đồng, chưa kiểm chứng trong game).
        /// </summary>
        public static string TurnText(int code)
        {
            switch (code)
            {
                case 0: return "Da toi noi";
                case 1: return "Dang tinh lai duong";
                case 2: return "Di theo tuyen duong";
                case 3: return "Giu ben trai";
                case 4: return "Re trai";
                case 5: return "Re phai";
                case 6: return "Giu ben phai";
                case 7: return "Di thang";
                case 8: return "Vao duong cao toc";
                case 9: return "Ra khoi cao toc";
                default: return "";
            }
        }

        public static string TurnIcon(int code)
        {
            switch (code)
            {
                case 3: case 4: return "arrow_left";
                case 5: case 6: return "arrow_right";
                case 0: return "waypoint";
                default: return "arrow_up";
            }
        }

        /// <summary>Mã nào có "sau X mét" (rẽ / giữ làn / đi thẳng / vào-ra cao tốc).</summary>
        public static bool TurnHasDistance(int code) => code >= 3 && code <= 9;

        /// <summary>Ô được chọn theo hướng con trỏ (0 = phía trên, theo chiều kim đồng hồ), -1 nếu ở gần tâm.</summary>
        public static int WheelSector(float dx, float dy, int count, float deadZone)
        {
            if (count <= 0 || Math.Sqrt(dx * dx + dy * dy) < deadZone) return -1;
            double ang = Math.Atan2(dy, dx) * 180.0 / Math.PI + 90.0;
            if (ang < 0) ang += 360.0;
            return (int)Math.Round(ang / (360.0 / count)) % count;
        }
    }
}
