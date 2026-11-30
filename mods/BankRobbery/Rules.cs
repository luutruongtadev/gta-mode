using System;

namespace BankRobbery
{
    /// <summary>Định nghĩa chi nhánh (tọa độ phổ biến, ước lượng - chỉnh được trong game bằng phím đặt vị trí).</summary>
    public sealed class BankDef
    {
        public string Id, Name;
        public float CX, CY, CZ;   // quầy giao dịch
        public float VX, VY, VZ;   // cửa két
    }

    /// <summary>Luật cướp ngân hàng - code thuần (không gọi hàm GTA), có test tự động.</summary>
    public static class BankRules
    {
        public static BankDef[] Defaults() => new[]
        {
            B("fleeca_legion", "Fleeca Legion Square", 149.4f, -1040.6f, 29.4f, 147.0f, -1045.0f, 29.4f),
            B("fleeca_alta", "Fleeca Hawick / Alta", 313.8f, -278.9f, 54.2f, 311.5f, -283.6f, 54.2f),
            B("fleeca_burton", "Fleeca Burton", -351.0f, -49.9f, 49.0f, -353.4f, -54.4f, 49.0f),
            B("fleeca_delperro", "Fleeca Del Perro", -1212.9f, -330.8f, 37.8f, -1210.8f, -336.0f, 37.8f),
            B("fleeca_ocean", "Fleeca Great Ocean Hwy", -2962.6f, 482.6f, 15.7f, -2957.6f, 481.2f, 15.7f),
            B("fleeca_route68", "Fleeca Route 68", 1175.0f, 2706.8f, 38.1f, 1176.1f, 2712.0f, 38.1f),
        };

        private static BankDef B(string id, string name, float cx, float cy, float cz, float vx, float vy, float vz) =>
            new BankDef { Id = id, Name = name, CX = cx, CY = cy, CZ = cz, VX = vx, VY = vy, VZ = vz };

        public const int CooldownDays = 3;
        public const float DrillAlarmAfterSec = 15f;

        /// <summary>Thanh kiểm soát con tin (0-100): giảm khi không chĩa súng, tăng khi chĩa súng.</summary>
        public static float ControlStep(float control, bool aiming, float dtSec) =>
            Math.Max(0f, Math.Min(100f, control + (aiming ? 12f : -5f) * dtSec));

        /// <summary>Khi kiểm soát dưới 30: mỗi giây có xác suất con tin bỏ chạy bấm báo động.</summary>
        public static double PanicChancePerSec(float control) => control >= 30f ? 0 : (30f - control) / 30f * 0.25;

        public static int CounterCash(Random rng) => 8000 + rng.Next(7001) / 100 * 100;

        public static int VaultBagValue(Random rng) => 15000 + rng.Next(15001) / 100 * 100;

        public static int VaultBagCount(Random rng) => 4 + rng.Next(3);

        public const float BagKg = 4f;

        public static bool DrillTriggersAlarm(float drilledSec) => drilledSec >= DrillAlarmAfterSec;

        public static bool CooldownOver(int lastRobbedDay, int today) => lastRobbedDay < 0 || today - lastRobbedDay >= CooldownDays;

        /// <summary>Số sao khi báo động: chỉ lấy tiền quầy 3 sao, đụng tới két 4 sao.</summary>
        public static int AlarmStars(bool vaultTouched) => vaultTouched ? 4 : 3;
    }
}
