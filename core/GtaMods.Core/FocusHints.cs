using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;

namespace GtaMods.Core
{
    public enum HintKind { Witness, Cop, Enemy, Rich, Camera, Loot, Target }

    /// <summary>Một điểm đáng chú ý cho chế độ Tập trung (mod Focus).</summary>
    public sealed class FocusHint
    {
        public Vector3 Pos;
        public string Label;
        public HintKind Kind;
        public Entity Entity;   // nếu gắn với NPC / vật thể: vị trí lấy theo thực thể
    }

    /// <summary>
    /// Các mod báo điểm đáng chú ý (nhân chứng đang gọi 911, tủ kính, két sắt...) để mod Focus đánh dấu khi bạn tập trung.
    /// Không cài Focus thì danh sách chỉ nằm đó, không tốn gì.
    /// </summary>
    public static class FocusHints
    {
        private static readonly Dictionary<string, List<FocusHint>> ByOwner = new Dictionary<string, List<FocusHint>>();

        /// <summary>Mod Focus đang bật tập trung (các mod có thể bỏ qua việc cập nhật gợi ý khi không cần).</summary>
        public static bool Active { get; set; }

        public static void Publish(string owner, List<FocusHint> hints) => ByOwner[owner] = hints;

        public static void Clear(string owner) => ByOwner.Remove(owner);

        public static IEnumerable<FocusHint> All()
        {
            foreach (var kv in ByOwner) foreach (FocusHint h in kv.Value) yield return h;
        }
    }

    /// <summary>Phân loại NPC / vật thể dùng chung giữa các mod.</summary>
    public static class WorldTypes
    {
        private static HashSet<int> _rich, _cctv;

        private static readonly string[] RichNames =
        {
            "a_m_y_bevhills_01", "a_m_y_bevhills_02", "a_f_y_bevhills_01", "a_f_y_bevhills_02", "a_f_y_bevhills_03", "a_f_y_bevhills_04",
            "a_m_m_bevhills_01", "a_m_m_bevhills_02", "a_f_m_bevhills_01", "a_f_m_bevhills_02", "a_m_y_business_01", "a_m_y_business_02",
            "a_m_y_business_03", "a_f_y_business_01", "a_f_y_business_02", "a_f_y_business_03", "a_f_y_business_04", "a_m_m_business_01",
            "a_m_y_golfer_01", "a_f_y_golfer_01", "a_m_m_golfer_01", "a_m_y_vinewood_01", "a_m_y_vinewood_02", "a_m_y_vinewood_03",
            "a_f_y_vinewood_01", "a_f_y_vinewood_02", "a_f_y_vinewood_03", "a_f_y_vinewood_04", "a_m_m_tennis_01", "a_f_y_tennis_01",
        };

        public static readonly string[] CctvNames =
        {
            "prop_cctv_cam_01a", "prop_cctv_cam_01b", "prop_cctv_cam_02a", "prop_cctv_cam_03a", "prop_cctv_cam_04a",
            "prop_cctv_cam_04b", "prop_cctv_cam_04c", "prop_cctv_cam_05a", "prop_cctv_cam_06a", "prop_cctv_cam_07a",
            "prop_cctv_pole_01a", "prop_cctv_pole_02", "prop_cctv_pole_03", "prop_cctv_pole_04", "p_cctv_s",
        };

        private static HashSet<int> Hashes(string[] names)
        {
            var h = new HashSet<int>();
            foreach (string n in names) h.Add(Game.GenerateHash(n));
            return h;
        }

        /// <summary>Người ăn mặc sang (Vinewood, doanh nhân, golf, tennis) - mang đồ giá trị.</summary>
        public static bool IsRich(Ped p) => p != null && (_rich ?? (_rich = Hashes(RichNames))).Contains(p.Model.Hash);

        public static bool IsCctv(Prop p) => p != null && (_cctv ?? (_cctv = Hashes(CctvNames))).Contains(p.Model.Hash);
    }
}
