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
            // Không dùng LINQ: hàm này được gọi định kỳ khi đang bị truy nã
            var outfit = new int[Components.Length * 2 + Props.Length];
            int k = 0;
            for (int i = 0; i < Components.Length; i++)
            {
                outfit[k++] = Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, ped, Components[i]);
                outfit[k++] = Function.Call<int>(Hash.GET_PED_TEXTURE_VARIATION, ped, Components[i]);
            }
            for (int i = 0; i < Props.Length; i++)
                outfit[k++] = Function.Call<int>(Hash.GET_PED_PROP_INDEX, ped, Props[i]);

            var a = new Appearance { PlayerModel = ped.Model.Hash, Outfit = outfit };

            Vehicle v = ped.CurrentVehicle;
            if (v != null && v.Exists())
            {
                a.VehicleHandle = v.Handle;
                a.VehicleModel = v.Model.Hash;
            }
            return a;
        }

        /// <summary>Mã trang phục để lưu vào hồ sơ (bỏ mặt nạ: thay / bỏ mặt nạ không tính là đổi đồ).</summary>
        public static string OutfitKey(Ped ped)
        {
            var sb = new System.Text.StringBuilder(64);
            sb.Append(ped.Model.Hash);
            for (int i = 0; i < Components.Length; i++)
            {
                if (Components[i] == 1) continue;
                sb.Append('.').Append(Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, ped, Components[i]))
                  .Append('-').Append(Function.Call<int>(Hash.GET_PED_TEXTURE_VARIATION, ped, Components[i]));
            }
            for (int i = 0; i < Props.Length; i++) sb.Append('.').Append(Function.Call<int>(Hash.GET_PED_PROP_INDEX, ped, Props[i]));
            return sb.ToString();
        }

        /// <summary>Đang đeo mặt nạ (component 1 khác 0) thì nhân chứng không tả được mặt.</summary>
        public static bool IsMasked(Ped ped)
        {
            // QuickMask đặt cờ khi đeo mặt nạ dạng vật thể (nhân vật cốt truyện không có mặt nạ trong bộ quần áo)
            return (ped == Game.Player.Character && GtaMods.Shared.ModBus.HasFlag("MaskWorn")) || Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, ped, 1) > 0;
        }

        public bool SameOutfit(Appearance other)
        {
            if (other == null || PlayerModel != other.PlayerModel || Outfit.Length != other.Outfit.Length) return false;
            for (int i = 0; i < Outfit.Length; i++)
                if (Outfit[i] != other.Outfit[i]) return false;
            return true;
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
