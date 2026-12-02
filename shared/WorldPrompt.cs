using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;

namespace GtaMods.Shared
{
    /// <summary>
    /// Chữ thao tác GẮN VÀO VẬT kiểu GTA 6: danh sách lựa chọn nổi ngay tại vị trí 3D (đuôi xe, ổ khóa...),
    /// ô phím [E] cạnh lựa chọn đang chọn, vòng chấm tiến độ khi phải GIỮ phím.
    /// Chỉ vẽ bằng DRAW_RECT + chữ của game (không cần texture). Không cấp phát khi vẽ: mảng cố định, chuỗi do mod gọi đặt sẵn.
    /// </summary>
    internal sealed class WorldPrompt
    {
        public const int MaxLines = 20;
        private const int RingDots = 24;

        public readonly string[] Labels = new string[MaxLines];
        public readonly string[] Subs = new string[MaxLines];   // chữ nhỏ bên phải (vd. "TRONG COP"), null = không có
        public readonly bool[] Headers = new bool[MaxLines];    // dòng tiêu đề nhóm, không chọn được
        public readonly bool[] Disabled = new bool[MaxLines];   // chọn được nhưng làm mờ (vd. vượt giới hạn)
        public int Count, Selected;
        public string Key = "E";
        public float Hold = -1f;                                 // 0..1 đang giữ phím; < 0 = không có vòng
        public Color Accent = Color.FromArgb(255, 255, 105, 180);

        private static readonly OutputArgument SxArg = new OutputArgument(), SyArg = new OutputArgument();

        public void Clear() { Count = 0; Selected = 0; Hold = -1f; }

        public int Add(string label, string sub = null, bool header = false, bool disabled = false)
        {
            if (Count >= MaxLines) return -1;
            Labels[Count] = label; Subs[Count] = sub; Headers[Count] = header; Disabled[Count] = disabled;
            return Count++;
        }

        /// <summary>Chọn dòng kế tiếp / trước, bỏ qua dòng tiêu đề.</summary>
        public void Move(int delta)
        {
            if (Count == 0) return;
            int i = Selected;
            for (int k = 0; k < Count; k++)
            {
                i = PromptRules.Step(i, delta, Count);
                if (!Headers[i]) { Selected = i; return; }
            }
        }

        /// <summary>Đặt lựa chọn vào dòng chọn được đầu tiên (gọi sau khi dựng danh sách).</summary>
        public void SelectFirst()
        {
            Selected = 0;
            if (Count > 0 && Headers[0]) Move(1);
        }

        /// <summary>Vẽ tại vị trí 3D. Trả về false nếu điểm nằm ngoài màn hình.</summary>
        public bool Draw(Vector3 world, int alpha)
        {
            if (Count == 0 || alpha <= 0) return false;
            if (!Function.Call<bool>(Hash.GET_SCREEN_COORD_FROM_WORLD_COORD, world.X, world.Y, world.Z, SxArg, SyArg)) return false;
            float x = SxArg.GetResult<float>(), y = SyArg.GetResult<float>();
            float aspect = Function.Call<float>(Hash.GET_ASPECT_RATIO, false);
            if (aspect < 0.5f) aspect = 16f / 9f;
            float wk = 1f / aspect; // đổi chiều cao màn hình sang chiều rộng để ô vuông là vuông

            const float line = 0.034f;
            float top = y - line * (Count - 1) * 0.5f;
            if (top < 0.05f) top = 0.05f;
            if (top + line * Count > 0.95f) top = 0.95f - line * Count;

            for (int i = 0; i < Count; i++)
            {
                float ly = top + line * i;
                bool sel = i == Selected && !Headers[i];
                if (Headers[i])
                {
                    Text(Labels[i], x - 0.012f * wk, ly - 0.011f, 0.30f, Color.FromArgb(alpha * 200 / 255, Accent), false);
                    continue;
                }
                int a = Disabled[i] ? alpha * 110 / 255 : sel ? alpha : alpha * 170 / 255;
                if (sel)
                {
                    // ô phím [E]: nền trắng, chữ tối, vòng chấm tiến độ khi giữ
                    float bs = 0.026f;
                    Rect(x - 0.012f * wk, ly, bs * wk, bs, Color.FromArgb(a * 235 / 255, 255, 255, 255));
                    Text(Key, x - 0.012f * wk, ly - 0.0135f, 0.36f, Color.FromArgb(a, 20, 16, 30), true, false);
                    if (Hold >= 0f) Ring(x - 0.012f * wk, ly, 0.024f, wk, Hold, a);
                }
                else Rect(x - 0.012f * wk, ly, 0.006f * wk, 0.006f, Color.FromArgb(a, 255, 255, 255));
                Text(Labels[i], x + 0.006f * wk, ly - 0.0145f, 0.42f, Color.FromArgb(a, 255, 255, 255), false);
                if (Subs[i] != null) Text(Subs[i], x + 0.006f * wk, ly + 0.002f, 0.26f, Color.FromArgb(a * 200 / 255, sel ? Accent : Color.White), false);
            }
            return true;
        }

        private void Ring(float cx, float cy, float r, float wk, float ratio, int alpha)
        {
            for (int i = 0; i < RingDots; i++)
            {
                PromptRules.DotPosition(i, RingDots, out float dx, out float dy);
                bool lit = PromptRules.DotLit(i, RingDots, ratio);
                Color c = lit ? Color.FromArgb(alpha, Accent) : Color.FromArgb(alpha * 90 / 255, 255, 255, 255);
                float s = lit ? 0.0042f : 0.0032f;
                Rect(cx + dx * r * wk, cy + dy * r, s * wk, s, c);
            }
        }

        private static void Rect(float x, float y, float w, float h, Color c) =>
            Function.Call(Hash.DRAW_RECT, x, y, w, h, (int)c.R, (int)c.G, (int)c.B, (int)c.A, false);

        private static void Text(string s, float x, float y, float size, Color c, bool center, bool shadow = true)
        {
            if (string.IsNullOrEmpty(s)) return;
            Function.Call(Hash.SET_TEXT_FONT, 4);
            Function.Call(Hash.SET_TEXT_SCALE, 0f, size);
            Function.Call(Hash.SET_TEXT_COLOUR, (int)c.R, (int)c.G, (int)c.B, (int)c.A);
            if (center) Function.Call(Hash.SET_TEXT_CENTRE, true);
            if (shadow) Function.Call(Hash.SET_TEXT_DROPSHADOW, 2, 0, 0, 0, 200);
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, s);
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y, 0);
        }

        // ------------------------------------------------------------------ điều khiển dùng chung

        /// <summary>Chặn các nút game trùng với điều khiển danh sách (bắn, ngắm, đổi súng, điện thoại, cuộn) trong frame này.</summary>
        public static void BlockGameControls()
        {
            Game.DisableControlThisFrame(GTA.Control.Attack);
            Game.DisableControlThisFrame(GTA.Control.Aim);
            Game.DisableControlThisFrame(GTA.Control.SelectWeapon);
            Game.DisableControlThisFrame(GTA.Control.WeaponWheelNext);
            Game.DisableControlThisFrame(GTA.Control.WeaponWheelPrev);
            Game.DisableControlThisFrame(GTA.Control.SelectNextWeapon);
            Game.DisableControlThisFrame(GTA.Control.SelectPrevWeapon);
            Game.DisableControlThisFrame(GTA.Control.Phone);
            Game.DisableControlThisFrame(GTA.Control.PhoneUp);
            Game.DisableControlThisFrame(GTA.Control.PhoneDown);
            Game.DisableControlThisFrame(GTA.Control.PhoneCancel);
            Game.DisableControlThisFrame(GTA.Control.FrontendPause);
            Game.DisableControlThisFrame(GTA.Control.FrontendPauseAlternate);
            Game.DisableControlThisFrame(GTA.Control.Cover);
            Game.DisableControlThisFrame(GTA.Control.Reload);
        }

        /// <summary>Nút vừa bấm, kể cả khi đã bị chặn trong frame này.</summary>
        public static bool JustPressed(GTA.Control c) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, (int)c);

        public static bool Held(GTA.Control c) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, (int)c);

        /// <summary>Lên / xuống bằng mũi tên hoặc lăn chuột (đọc cả khi nút đã bị chặn). Trả về -1, 0, +1.</summary>
        public static int ReadMove()
        {
            if (JustPressed(GTA.Control.PhoneUp) || JustPressed(GTA.Control.WeaponWheelPrev)) return -1;
            if (JustPressed(GTA.Control.PhoneDown) || JustPressed(GTA.Control.WeaponWheelNext)) return 1;
            return 0;
        }

        /// <summary>Thoát: Backspace / Esc / nút B (đã chặn menu tạm dừng của game trong frame này).</summary>
        public static bool ReadBack() =>
            JustPressed(GTA.Control.PhoneCancel) || JustPressed(GTA.Control.FrontendPause)
            || JustPressed(GTA.Control.FrontendPauseAlternate);
    }
}
