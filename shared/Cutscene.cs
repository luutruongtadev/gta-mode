using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace GtaMods.Shared
{
    /// <summary>Một cảnh quay: máy quay đi từ From tới To (hoặc đứng yên), nhìn vào LookAt / LookAtEntity.</summary>
    internal sealed class Shot
    {
        public Vector3 From { get; set; }
        public Vector3 To { get; set; }
        public Vector3 LookAt { get; set; }
        public Entity LookAtEntity { get; set; }
        public int Duration { get; set; } = 3000;
        public float Fov { get; set; } = 45f;
        public string Subtitle { get; set; }
        /// <summary>Chạy khi bắt đầu cảnh (ra lệnh cho NPC, phát câu nói...).</summary>
        public Action OnStart { get; set; }
    }

    /// <summary>
    /// Cutscene dựng bằng script (không phải cutscene gốc của game, không đụng file game):
    /// máy quay đặt sẵn / lia chậm, viền phim đen, ẩn HUD, khóa điều khiển, phụ đề.
    /// Bấm SPACE để bỏ qua. Trong lúc chiếu, ModUtil.ShouldPause() = true để các mod khác tạm dừng.
    /// Hàm Play chặn (chờ tới khi xong) -> chỉ gọi từ tick của script.
    /// </summary>
    internal static class Cutscene
    {
        private const string Key = "GtaMods.CutscenePlaying";

        public static bool IsPlaying => AppDomain.CurrentDomain.GetData(Key) is bool b && b;

        /// <summary>Có nên chiếu bây giờ không: không đang bị truy nã / đánh nhau / làm nhiệm vụ / ở trong menu.</summary>
        public static bool CanPlay()
        {
            Ped p = Game.Player.Character;
            return !IsPlaying && p.Exists() && !p.IsDead && Game.Player.WantedLevel == 0 && !p.IsInCombat && !p.IsShooting &&
                   !p.IsRagdoll && !p.IsSwimming && !Function.Call<bool>(Hash.GET_MISSION_FLAG) &&
                   !Function.Call<bool>(Hash.IS_CUTSCENE_ACTIVE) && !Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS) &&
                   !Function.Call<bool>(Hash.IS_PAUSE_MENU_ACTIVE);
        }

        /// <summary>Chiếu các cảnh. Trả về false nếu người chơi bỏ qua hoặc bị gián đoạn.</summary>
        public static bool Play(IList<Shot> shots)
        {
            if (shots == null || shots.Count == 0 || !CanPlay()) return false;
            Ped player = Game.Player.Character;
            var cams = new List<int>();
            bool completed = true, invincible = player.IsInvincible;
            AppDomain.CurrentDomain.SetData(Key, true);
            try
            {
                Game.Player.CanControlCharacter = false;
                player.IsInvincible = true;
                FadeOut(350);

                for (int i = 0; i < shots.Count && completed; i++)
                {
                    Shot s = shots[i];
                    try { s.OnStart?.Invoke(); } catch { /* cảnh lỗi thì vẫn chiếu tiếp */ }

                    int camA = CreateCam(s.From, s.Fov);
                    cams.Add(camA);
                    Aim(camA, s);
                    if (s.To != Vector3.Zero)
                    {
                        int camB = CreateCam(s.To, s.Fov);
                        cams.Add(camB);
                        Aim(camB, s);
                        Function.Call(Hash.SET_CAM_ACTIVE, camA, true);
                        Function.Call(Hash.SET_CAM_ACTIVE_WITH_INTERP, camB, camA, s.Duration, 1, 1);
                    }
                    else Function.Call(Hash.SET_CAM_ACTIVE, camA, true);
                    Function.Call(Hash.RENDER_SCRIPT_CAMS, true, false, 0, true, false, 0);
                    // Tải map quanh máy quay (máy quay có thể ở xa người chơi)
                    Function.Call(Hash.SET_FOCUS_POS_AND_VEL, s.From.X, s.From.Y, s.From.Z, 0f, 0f, 0f);

                    if (i == 0) FadeIn(400);
                    if (!string.IsNullOrEmpty(s.Subtitle)) GTA.UI.Screen.ShowSubtitle(s.Subtitle, s.Duration);

                    int end = Game.GameTime + s.Duration;
                    while (Game.GameTime < end)
                    {
                        DrawFrame();
                        if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, (int)Control.Jump)) { completed = false; break; }
                        if (player.IsDead || Game.Player.WantedLevel > 0) { completed = false; break; }
                        Script.Yield();
                    }
                }
                FadeOut(350);
            }
            finally
            {
                Function.Call(Hash.RENDER_SCRIPT_CAMS, false, false, 0, true, false, 0);
                foreach (int c in cams) Function.Call(Hash.DESTROY_CAM, c, false);
                Function.Call(Hash.CLEAR_FOCUS);
                GTA.UI.Screen.ShowSubtitle("", 1);
                Game.Player.CanControlCharacter = true;
                if (player.Exists()) player.IsInvincible = invincible;
                AppDomain.CurrentDomain.SetData(Key, false);
                FadeIn(400);
            }
            return completed;
        }

        private static int CreateCam(Vector3 pos, float fov)
        {
            int cam = Function.Call<int>(Hash.CREATE_CAM, "DEFAULT_SCRIPTED_CAMERA", false);
            Function.Call(Hash.SET_CAM_COORD, cam, pos.X, pos.Y, pos.Z);
            Function.Call(Hash.SET_CAM_FOV, cam, fov);
            return cam;
        }

        private static void Aim(int cam, Shot s)
        {
            if (s.LookAtEntity != null && s.LookAtEntity.Exists())
                Function.Call(Hash.POINT_CAM_AT_ENTITY, cam, s.LookAtEntity, 0f, 0f, 0.5f, true);
            else
                Function.Call(Hash.POINT_CAM_AT_COORD, cam, s.LookAt.X, s.LookAt.Y, s.LookAt.Z);
        }

        private static void DrawFrame()
        {
            Game.DisableAllControlsThisFrame();
            Function.Call(Hash.HIDE_HUD_AND_RADAR_THIS_FRAME);
            // Viền phim đen trên / dưới
            Function.Call(Hash.DRAW_RECT, 0.5f, 0.05f, 1f, 0.1f, 0, 0, 0, 255, false);
            Function.Call(Hash.DRAW_RECT, 0.5f, 0.95f, 1f, 0.1f, 0, 0, 0, 255, false);
            Function.Call(Hash.SET_TEXT_FONT, 4);
            Function.Call(Hash.SET_TEXT_SCALE, 0.3f, 0.3f);
            Function.Call(Hash.SET_TEXT_COLOUR, 200, 200, 200, 200);
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, "SPACE: bo qua");
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, 0.9f, 0.955f, 0);
        }

        private static void FadeOut(int ms)
        {
            Function.Call(Hash.DO_SCREEN_FADE_OUT, ms);
            int end = Game.GameTime + ms + 100;
            while (Game.GameTime < end) { DrawFrame(); Script.Yield(); }
        }

        private static void FadeIn(int ms) => Function.Call(Hash.DO_SCREEN_FADE_IN, ms);

        // ---------------------------------------------------------------- tiện ích dựng cảnh

        /// <summary>Vị trí máy quay quanh một điểm: góc (độ), khoảng cách, độ cao.</summary>
        public static Vector3 Orbit(Vector3 center, float angleDeg, float distance, float height)
        {
            double a = angleDeg * Math.PI / 180.0;
            return new Vector3(center.X + (float)Math.Cos(a) * distance, center.Y + (float)Math.Sin(a) * distance, center.Z + height);
        }
    }
}
