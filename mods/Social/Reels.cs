using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace Social
{
    /// <summary>
    /// Xem reels toàn màn hình (kiểu GTA 6 / TikTok):
    ///  - Khung dọc 9:16, viền đen hai bên. Bài nào có vị trí quay clip thì MÁY QUAY BAY TỚI ĐÚNG CHỖ ĐÓ
    ///    trong thế giới game và xoay chậm quanh hiện trường (thấy được nơi xảy ra vụ việc thật).
    ///  - Tên tài khoản, caption, lượt xem / thích, bình luận của người xem; clip có mặt bạn được gắn "CO MAT BAN".
    ///  - Lên / xuống (hoặc lăn chuột) để lướt, Backspace / Esc để thoát. Chỉ xem được khi không bị truy nã / đánh nhau.
    /// </summary>
    public partial class Main
    {
        private bool _reelsOpen, _reelsWasInvincible;
        private int _reelIdx, _reelCam, _reelShownAt;
        private float _reelAngle;
        private List<string> _reelComments = new List<string>();

        private void OpenReels(int index)
        {
            EnsureCharacter();
            Ped p = Game.Player.Character;
            if (_feed.Count == 0) { Notification.Show("Bang tin trong."); return; }
            if (_reelsOpen || Cutscene.IsPlaying) return;
            if (Game.Player.WantedLevel > 0 || p.IsInCombat || p.IsDead || (p.IsInVehicle() && p.CurrentVehicle.Speed > 3f && p.CurrentVehicle.Driver == p))
            {
                Notification.Show("Khong luot MXH luc nay duoc (dang bi truy na / dang lai xe / danh nhau).");
                return;
            }
            if (_recording || _live) StopRecording(true);
            _reelsOpen = true;
            _reelsWasInvincible = p.IsInvincible;
            p.IsInvincible = true;
            Game.Player.CanControlCharacter = false;
            ShowReel(Math.Max(0, Math.Min(_feed.Count - 1, index)));
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Pull_Out", "Phone_SoundSet_Default", true);
        }

        private void ShowReel(int idx)
        {
            _reelIdx = idx;
            _reelShownAt = Game.GameTime;
            _reelAngle = (float)(_rng.NextDouble() * 360.0);
            Post post = _feed[idx];
            _reelComments = ChatRules.Comments(post, 3);
            DestroyReelCam();
            if (_reelsCam && post.HasPlace)
            {
                Vector3 c = new Vector3(post.X, post.Y, post.Z);
                Vector3 at = Cutscene.Orbit(c, _reelAngle, 11f, 5f);
                _reelCam = Function.Call<int>(Hash.CREATE_CAM, "DEFAULT_SCRIPTED_CAMERA", false);
                Function.Call(Hash.SET_CAM_COORD, _reelCam, at.X, at.Y, at.Z);
                Function.Call(Hash.SET_CAM_FOV, _reelCam, 50f);
                Function.Call(Hash.POINT_CAM_AT_COORD, _reelCam, c.X, c.Y, c.Z + 1f);
                Function.Call(Hash.SET_CAM_ACTIVE, _reelCam, true);
                Function.Call(Hash.RENDER_SCRIPT_CAMS, true, false, 0, true, false, 0);
                Function.Call(Hash.SET_FOCUS_POS_AND_VEL, c.X, c.Y, c.Z, 0f, 0f, 0f); // tải map quanh nơi quay clip
            }
            else
            {
                Function.Call(Hash.RENDER_SCRIPT_CAMS, false, false, 0, true, false, 0);
                Function.Call(Hash.CLEAR_FOCUS);
            }
        }

        private void DestroyReelCam()
        {
            if (_reelCam == 0) return;
            Function.Call(Hash.SET_CAM_ACTIVE, _reelCam, false);
            Function.Call(Hash.DESTROY_CAM, _reelCam, false);
            _reelCam = 0;
        }

        private void UpdateReels()
        {
            Ped p = Game.Player.Character;
            if (p.IsDead || Game.Player.WantedLevel > 0 || ModUtil.IsOnMission() || _feed.Count == 0) { CloseReels(); return; }
            Game.DisableAllControlsThisFrame();
            Function.Call(Hash.HIDE_HUD_AND_RADAR_THIS_FRAME);

            if (Pressed(Control.FrontendCancel) || Pressed(Control.PhoneCancel)) { CloseReels(); return; }
            if (Pressed(Control.FrontendDown) || Pressed(Control.CursorScrollDown)) Swipe(1);
            else if (Pressed(Control.FrontendUp) || Pressed(Control.CursorScrollUp)) Swipe(-1);
            else if (Pressed(Control.FrontendAccept)) Like();

            Post post = _feed[Math.Min(_reelIdx, _feed.Count - 1)];
            if (_reelCam != 0)
            {
                _reelAngle += Game.LastFrameTime * 9f;
                Vector3 c = new Vector3(post.X, post.Y, post.Z);
                Vector3 at = Cutscene.Orbit(c, _reelAngle, 11f, 5f);
                Function.Call(Hash.SET_CAM_COORD, _reelCam, at.X, at.Y, at.Z);
                Function.Call(Hash.POINT_CAM_AT_COORD, _reelCam, c.X, c.Y, c.Z + 1f);
            }
            DrawReel(post);
        }

        private static bool Pressed(Control c) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, (int)c);

        private void Swipe(int dir)
        {
            int next = _reelIdx + dir;
            if (next < 0 || next >= _feed.Count) { Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET", true); return; }
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Menu_Navigate", "Phone_SoundSet_Default", true);
            ShowReel(next);
        }

        private void Like()
        {
            Post post = _feed[_reelIdx];
            if (post.Kind == PostKind.Mine) return;
            post.Likes++;
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Menu_Accept", "Phone_SoundSet_Default", true);
        }

        private void DrawReel(Post post)
        {
            float fw = Hud.VerticalFrameWidth();
            float left = 0.5f - fw / 2f, right = 0.5f + fw / 2f;
            Hud.VerticalBars(255);
            if (_reelCam == 0) Hud.Rect(0.5f, 0.5f, fw, 1f, 20, 20, 28, 235); // không có cảnh quay: nền tối

            // thanh trên
            Hud.Text("Dang theo doi   ~h~Danh cho ban~h~", 0.5f, 0.03f, 0.36f, 255, 255, 255, 240, Hud.Align.Center);
            Hud.Text($"{_reelIdx + 1}/{_feed.Count}", right - 0.01f, 0.03f, 0.3f, 220, 220, 220, 200, Hud.Align.Right, 0f, right - 0.01f);
            if (_reelCam == 0)
                Hud.Text(post.Kind == PostKind.Ambient ? "Bai viet" : "Clip cu - khong con hinh", 0.5f, 0.45f, 0.4f, 160, 160, 170, 220, Hud.Align.Center);

            // cột nút bên phải
            float bx = right - 0.028f;
            Hud.Text("Thich", bx, 0.48f, 0.3f, 255, 255, 255, 230, Hud.Align.Center);
            Hud.Text(SocialSim.FormatCount(post.Likes), bx, 0.505f, 0.32f, 255, 90, 120, 255, Hud.Align.Center);
            Hud.Text("Binh luan", bx, 0.56f, 0.28f, 255, 255, 255, 230, Hud.Align.Center);
            Hud.Text(SocialSim.FormatCount(Math.Max(3, post.Likes / 12)), bx, 0.585f, 0.32f, 255, 255, 255, 255, Hud.Align.Center);
            Hud.Text("Xem", bx, 0.64f, 0.28f, 255, 255, 255, 230, Hud.Align.Center);
            Hud.Text(SocialSim.FormatCount(post.Views), bx, 0.665f, 0.32f, 255, 255, 255, 255, Hud.Align.Center);

            // tác giả + caption + bình luận
            float tx = left + 0.012f, wrap = right - 0.06f;
            Hud.Rect(0.5f, 0.84f, fw, 0.3f, 0, 0, 0, 120);
            string author = post.Kind == PostKind.Mine ? "@" + MyHandle + " (ban)" : "@" + post.Author;
            Hud.Text("~h~" + author + "~h~  - " + Age(post.AgeMinutes), tx, 0.705f, 0.36f, 255, 255, 255, 255, Hud.Align.Left, tx, wrap);
            if (post.AboutPlayer)
            {
                Hud.Rect(tx + 0.04f, 0.755f, 0.08f, 0.026f, 200, 20, 40, 230);
                Hud.Text("CO MAT BAN", tx + 0.04f, 0.743f, 0.3f, 255, 255, 255, 255, Hud.Align.Center);
            }
            Hud.Text(post.Text, tx, post.AboutPlayer ? 0.775f : 0.745f, 0.33f, 240, 240, 240, 245, Hud.Align.Left, tx, wrap);
            float y = 0.875f;
            foreach (string cmt in _reelComments) { Hud.Text(cmt, tx, y, 0.28f, 200, 200, 210, 220, Hud.Align.Left, tx, wrap); y += 0.027f; }

            // thanh "đang phát" (8 giây một vòng) + gợi ý phím
            float frac = ((Game.GameTime - _reelShownAt) % 8000) / 8000f;
            Hud.Rect(0.5f, 0.997f, fw, 0.004f, 80, 80, 80, 200);
            Hud.Rect(left + fw * frac / 2f, 0.997f, fw * frac, 0.004f, 255, 255, 255, 230);
            Hud.Text("Len/Xuong: luot   Enter: thich   Backspace: thoat", 0.5f, 0.955f, 0.26f, 180, 180, 180, 200, Hud.Align.Center);
        }

        private void CloseReels()
        {
            if (!_reelsOpen) return;
            _reelsOpen = false;
            DestroyReelCam();
            Function.Call(Hash.RENDER_SCRIPT_CAMS, false, false, 0, true, false, 0);
            Function.Call(Hash.CLEAR_FOCUS);
            Ped p = Game.Player.Character;
            if (p.Exists()) p.IsInvincible = _reelsWasInvincible;
            Game.Player.CanControlCharacter = true;
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Put_Away", "Phone_SoundSet_Default", true);
            Save();
        }
    }
}
