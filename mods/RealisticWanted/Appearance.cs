using System.Linq;
using GTA;
using GTA.Native;

namespace RealisticWanted
{
    /// <summary>
    /// "Đặc điểm nhận dạng" mà nhân chứng/cảnh sát mô tả: trang phục, mũ/kính, xe đang đi.
    /// </summary>
    internal sealed class Appearance
    {
        // Thành phần quần áo quan trọng khi mô tả: 1 mặt nạ, 3 thân trên, 4 quần, 6 giày, 8 áo trong, 11 áo ngoài
        private static readonly int[] Components = { 1, 3, 4, 6, 8, 11 };
        private static readonly int[] Props = { 0, 1 }; // 0 mũ, 1 kính

        public int[] Outfit { get; private set; }
        public int VehicleHandle { get; private set; }
        public int VehicleModel { get; private set; }
        public int PlayerModel { get; private set; }

        public static Appearance Capture(Ped ped)
        {
            var a = new Appearance
            {
                PlayerModel = ped.Model.Hash,
                Outfit = Components
                    .SelectMany(c => new[]
                    {
                        Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, ped, c),
                        Function.Call<int>(Hash.GET_PED_TEXTURE_VARIATION, ped, c)
                    })
                    .Concat(Props.Select(p => Function.Call<int>(Hash.GET_PED_PROP_INDEX, ped, p)))
                    .ToArray()
            };

            Vehicle v = ped.CurrentVehicle;
            if (v != null && v.Exists())
            {
                a.VehicleHandle = v.Handle;
                a.VehicleModel = v.Model.Hash;
            }
            return a;
        }

        /// <summary>Đang đeo mặt nạ (component 1 khác 0) thì nhân chứng không tả được mặt.</summary>
        public static bool IsMasked(Ped ped)
        {
            return Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, ped, 1) > 0;
        }

        public bool SameOutfit(Appearance other)
        {
            return other != null && PlayerModel == other.PlayerModel && Outfit.SequenceEqual(other.Outfit);
        }

        public bool SameVehicle(Appearance other)
        {
            return other != null && VehicleHandle != 0 && VehicleHandle == other.VehicleHandle;
        }

        /// <summary>Cảnh sát còn khớp được bạn với mô tả không (cùng đồ, hoặc cùng chiếc xe).</summary>
        public bool Matches(Appearance current)
        {
            if (current == null) return false;
            if (VehicleHandle != 0 && current.VehicleHandle != 0)
                return SameVehicle(current);          // đang trong xe: cảnh sát nhìn xe
            return SameOutfit(current);               // đi bộ: cảnh sát nhìn quần áo
        }
    }
}
