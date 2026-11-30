using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;

namespace GtaMods.Shared
{
    /// <summary>
    /// Quét NPC / xe quanh người chơi DÙNG CHUNG cho mọi mod.
    /// Mod đầu tiên cần dữ liệu sẽ quét (World.GetNearbyPeds) rồi công bố ảnh chụp vào AppDomain;
    /// các mod khác trong cùng khoảng thời gian dùng lại ảnh chụp đó thay vì tự quét.
    /// Ảnh chụp chỉ dùng kiểu của mscorlib + ScriptHookVDotNet nên chia sẻ được giữa các DLL.
    ///
    /// Kết quả trả về là List tái sử dụng (không cấp phát mới) - KHÔNG giữ lại sau frame hiện tại.
    /// Entity trong danh sách có thể đã bị xóa: luôn kiểm tra Exists() trước khi dùng.
    /// </summary>
    internal static class SharedScan
    {
        private const string PedKey = "GtaMods.Scan.Peds";
        private const string VehKey = "GtaMods.Scan.Vehicles";
        private const float MinScanRadius = 60f;

        private static readonly List<Ped> PedResult = new List<Ped>(64);
        private static readonly List<Vehicle> VehResult = new List<Vehicle>(32);

        /// <summary>Tuổi tối đa của ảnh chụp (ms), tự giãn ra khi game chịu tải.</summary>
        private static int MaxAge => Perf.Interval(300);

        public static List<Ped> Peds(float radius)
        {
            PedResult.Clear();
            Ped player = Game.Player.Character;
            Vector3 center = player.Position;

            var snap = AppDomain.CurrentDomain.GetData(PedKey) as Tuple<int, Vector3, float, Ped[], Vector3[]>;
            if (snap == null || Game.GameTime - snap.Item1 > MaxAge || snap.Item3 < radius || snap.Item2.DistanceToSquared(center) > 36f)
            {
                float r = Math.Max(radius, MinScanRadius);
                Ped[] peds = World.GetNearbyPeds(player, r);
                var pos = new Vector3[peds.Length];
                for (int i = 0; i < peds.Length; i++) pos[i] = peds[i].Position;
                snap = Tuple.Create(Game.GameTime, center, r, peds, pos);
                AppDomain.CurrentDomain.SetData(PedKey, snap);
            }

            float r2 = radius * radius;
            Ped[] all = snap.Item4;
            Vector3[] p = snap.Item5;
            for (int i = 0; i < all.Length; i++)
                if (p[i].DistanceToSquared(center) <= r2) PedResult.Add(all[i]);
            return PedResult;
        }

        public static List<Vehicle> Vehicles(float radius)
        {
            VehResult.Clear();
            Ped player = Game.Player.Character;
            Vector3 center = player.Position;

            var snap = AppDomain.CurrentDomain.GetData(VehKey) as Tuple<int, Vector3, float, Vehicle[], Vector3[]>;
            if (snap == null || Game.GameTime - snap.Item1 > MaxAge || snap.Item3 < radius || snap.Item2.DistanceToSquared(center) > 36f)
            {
                float r = Math.Max(radius, MinScanRadius);
                Vehicle[] vehs = World.GetNearbyVehicles(player, r);
                var pos = new Vector3[vehs.Length];
                for (int i = 0; i < vehs.Length; i++) pos[i] = vehs[i].Position;
                snap = Tuple.Create(Game.GameTime, center, r, vehs, pos);
                AppDomain.CurrentDomain.SetData(VehKey, snap);
            }

            float r2 = radius * radius;
            Vehicle[] all = snap.Item4;
            Vector3[] p = snap.Item5;
            for (int i = 0; i < all.Length; i++)
                if (p[i].DistanceToSquared(center) <= r2) VehResult.Add(all[i]);
            return VehResult;
        }
    }
}
