using System;
using System.Globalization;

namespace LeonidaHud
{
    /// <summary>Luật thuần của HUD (không gọi hàm GTA - có test): định dạng tiền, khoảng cách, tốc độ, độ mờ, xăng, hướng đi.</summary>
    internal static class HudRules
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>"$1,234,567" (luôn dấu phẩy, không phụ thuộc ngôn ngữ Windows).</summary>
        public static string Money(long amount) =>
            (amount < 0 ? "-$" : "$") + Math.Abs(amount).ToString("N0", Inv);

        /// <summary>"+$500" / "-$200".</summary>
        public static string Delta(long delta) =>
            (delta < 0 ? "-$" : "+$") + Math.Abs(delta).ToString("N0", Inv);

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

        /// <summary>Độ hiện của popup: hiện rõ trong showMs, mờ dần trong fadeMs cuối, sau đó 0.</summary>
        public static int PopupAlpha(int elapsedMs, int showMs, int fadeMs)
        {
            if (elapsedMs < 0 || elapsedMs >= showMs) return 0;
            int left = showMs - elapsedMs;
            if (fadeMs <= 0 || left >= fadeMs) return 255;
            return Math.Max(0, Math.Min(255, left * 255 / fadeMs));
        }

        /// <summary>Nhấp nháy 2 lần / giây (sao truy nã khi cảnh sát mất dấu).</summary>
        public static bool Blink(int timeMs) => (timeMs / 250) % 2 == 0;

        /// <summary>Tỉ lệ 0..1 (an toàn khi max = 0).</summary>
        public static float Ratio(float value, float max) => max <= 0f ? 0f : Math.Max(0f, Math.Min(1f, value / max));

        // ------------------------------------------------------------------ xăng

        /// <summary>
        /// Lượng xăng sau dt giây. Tốn theo ga (throttle 0..1) và tốc độ; nổ máy đứng yên tốn 8%.
        /// burnPerMinute = lít / phút khi chạy hết ga.
        /// </summary>
        public static float Burn(float liters, float throttle, float speedMs, float dtSec, float burnPerMinute)
        {
            throttle = Math.Max(0f, Math.Min(1f, Math.Abs(throttle)));
            float load = 0.08f + 0.72f * throttle + 0.2f * Math.Min(1f, speedMs / 40f);
            float used = burnPerMinute / 60f * dtSec * load;
            return Math.Max(0f, liters - used);
        }

        /// <summary>Số lít đổ được: không vượt bình, không vượt số tiền đang có.</summary>
        public static float RefuelAmount(float liters, float tank, float wanted, long money, float pricePerLiter)
        {
            float room = Math.Max(0f, tank - liters);
            float amount = Math.Min(room, Math.Max(0f, wanted));
            if (pricePerLiter > 0f) amount = Math.Min(amount, Math.Max(0f, money / pricePerLiter));
            return amount;
        }

        /// <summary>Tiền phải trả (làm tròn lên, tối thiểu $1 nếu có đổ).</summary>
        public static int FuelCost(float liters, float pricePerLiter)
        {
            if (liters <= 0f || pricePerLiter <= 0f) return 0;
            return Math.Max(1, (int)Math.Ceiling(liters * pricePerLiter - 0.0001f));
        }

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

    /// <summary>
    /// GTA V chỉ có một số tiền. HUD tự chia thành ví (tiền mặt) và ngân hàng:
    /// tiền vào nhỏ hơn BankFrom vào ví, lớn hơn (tiền nhiệm vụ, bán hàng) vào ngân hàng; ví vượt WalletCap thì phần dư sang ngân hàng;
    /// tiêu tiền thì trừ ví trước rồi tới ngân hàng. Tổng luôn bằng tiền thật của game.
    /// </summary>
    internal sealed class WalletModel
    {
        public long Wallet { get; private set; }
        public long Bank { get; private set; }
        public long Total => Wallet + Bank;

        public void Set(long wallet, long bank) { Wallet = Math.Max(0, wallet); Bank = Math.Max(0, bank); }

        /// <summary>Đồng bộ với tiền thật của game. Trả về số tiền thay đổi (0 nếu không đổi).</summary>
        public long Sync(long gameMoney, long walletCap, long bankFrom)
        {
            long delta = gameMoney - Total;
            if (delta == 0) return 0;
            if (delta > 0)
            {
                if (delta >= bankFrom) Bank += delta; else Wallet += delta;
            }
            else
            {
                long spend = -delta;
                long fromWallet = Math.Min(Wallet, spend);
                Wallet -= fromWallet;
                Bank = Math.Max(0, Bank - (spend - fromWallet));
            }
            if (walletCap > 0 && Wallet > walletCap) { Bank += Wallet - walletCap; Wallet = walletCap; }
            if (Total != gameMoney) { Wallet = Math.Max(0, gameMoney - Bank); if (Total != gameMoney) { Bank = 0; Wallet = Math.Max(0, gameMoney); } }
            return delta;
        }

        /// <summary>Lần đầu (chưa có dữ liệu lưu): ví nhận tối đa walletStart, phần còn lại ở ngân hàng.</summary>
        public void Start(long gameMoney, long walletStart)
        {
            gameMoney = Math.Max(0, gameMoney);
            Wallet = Math.Min(gameMoney, Math.Max(0, walletStart));
            Bank = gameMoney - Wallet;
        }
    }
}
