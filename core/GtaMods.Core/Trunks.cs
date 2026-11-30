using GTA;
using GTA.Math;
using GTA.Native;

namespace GtaMods.Core
{
    /// <summary>Thông tin cốp xe & tủ đồ ở nhà dùng chung (sức chứa, vị trí, kho tương ứng).</summary>
    public static class Trunks
    {
        /// <summary>Sức chứa cốp (kg) theo loại xe. 0 = không có cốp.</summary>
        public static float CapacityKg(Vehicle v)
        {
            switch (v.ClassType)
            {
                case VehicleClass.Super: return 20f;
                case VehicleClass.Sports: return 30f;
                case VehicleClass.SportsClassics: return 35f;
                case VehicleClass.Compacts: return 35f;
                case VehicleClass.Coupes: return 40f;
                case VehicleClass.Muscle: return 50f;
                case VehicleClass.Sedans: return 60f;
                case VehicleClass.Emergency: return 80f;
                case VehicleClass.SUVs: return 90f;
                case VehicleClass.OffRoad: return 120f;
                case VehicleClass.Service: return 150f;
                case VehicleClass.Vans: return 200f;
                case VehicleClass.Utility: return 200f;
                case VehicleClass.Industrial: return 250f;
                case VehicleClass.Commercial: return 300f;
                case VehicleClass.Boats: return 250f;  // khoang thuyền
                default: return 0f; // mô tô, xe đạp, thuyền, máy bay, trực thăng, quân sự, tàu
            }
        }

        public static bool IsBoat(Vehicle v) => v.ClassType == VehicleClass.Boats;

        /// <summary>Có kho chứa: xe có cửa cốp, hoặc thuyền (khoang thuyền, không có cửa).</summary>
        public static bool HasTrunk(Vehicle v) =>
            v != null && v.Exists() && !v.IsDead && CapacityKg(v) > 0f && (IsBoat(v) || v.Doors.Contains(VehicleDoorIndex.Trunk));

        /// <summary>Khoảng cách tối đa tới điểm mở kho (thuyền to nên rộng hơn).</summary>
        public static float AccessRadius(Vehicle v) => IsBoat(v) ? 4f : 1.6f;

        public static string StorageName(Vehicle v) => (IsBoat(v) ? "Khoang " : "Cop ") + v.LocalizedName;

        /// <summary>Kho cốp của xe. Xe quan trọng (xe cá nhân / xe đang lái) được lưu ra file.</summary>
        public static Container ContainerFor(Vehicle v) =>
            Inventory.Get(Inventory.TrunkContainerId(VehicleId.Of(v)), CapacityKg(v), VehicleId.IsImportant(v));

        /// <summary>Vị trí đứng sau đuôi xe (bone "boot" nếu có).</summary>
        public static Vector3 TrunkPosition(Vehicle v)
        {
            if (IsBoat(v)) return v.Position;
            int bone = Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, v, "boot");
            return bone != -1
                ? Function.Call<Vector3>(Hash.GET_WORLD_POSITION_OF_ENTITY_BONE, v, bone)
                : v.Position - v.ForwardVector * (v.Model.Dimensions.frontTopRight.Y + 0.5f);
        }

        public const float HomeCapacityKg = 1000f;

        public static readonly (string Name, Vector3 Pos)[] Homes =
        {
            ("Nha Michael", new Vector3(-811.3f, 175.1f, 76.7f)),
            ("Nha Franklin (Vinewood Hills)", new Vector3(9.3f, 528.6f, 170.6f)),
            ("Nha Franklin (Strawberry)", new Vector3(-17.1f, -1438.9f, 31.1f)),
            ("Trailer Trevor (Sandy Shores)", new Vector3(1973.1f, 3818.4f, 33.4f)),
            ("Can ho Trevor (Vespucci)", new Vector3(-1150.7f, -1520.7f, 10.6f)),
        };

        public static Container HomeContainer() => Inventory.Get(Inventory.HomeContainerId(Character.Current), HomeCapacityKg, true);
    }
}
