using System;
using System.Collections.Generic;
using System.Drawing;
using GTA;
using GTA.Native;

namespace GtaMods.Shared
{
    internal sealed class RadialItem
    {
        public string Title = "", Sub = "", Icon = "";
        public string ItemId { get; set; } // mã vật phẩm: có thì vẽ hình (ItemIcons) thay cho chữ Icon
        public Color Color = Color.FromArgb(255, 55, 60, 72);
        public bool Enabled = true;
        public object Tag { get; set; }
    }

    /// <summary>
    /// Menu tròn kiểu vòng đổi súng của GTA: giữ phím mở, rê chuột / cần analog / phím mũi tên để chọn, thả phím để chọn.
    /// Thời gian chậm lại trong lúc mở. Vẽ bằng native (không cấp phát mỗi frame ngoài chuỗi có sẵn).
    /// Chủ menu gọi Draw() mỗi frame khi Visible, Close(true) khi thả phím.
    /// </summary>
    internal sealed class RadialMenu
    {
        public string Title = "", Footer = "";
        public readonly List<RadialItem> Items = new List<RadialItem>();
        public int Selected = -1;
        public bool Visible { get; private set; }
        public Action<RadialItem> Confirmed { get; set; }
        public Color Accent = Color.FromArgb(255, 240, 190, 60);
        private float _cx, _cy;

        public RadialItem Current => Selected >= 0 && Selected < Items.Count ? Items[Selected] : null;

        public void Open()
        {
            Visible = true;
            _cx = _cy = 0f;
            Selected = Items.Count > 0 ? 0 : -1;
            Function.Call(Hash.SET_TIME_SCALE, 0.35f);
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
        }

        public void Close(bool confirm)
        {
            if (!Visible) return;
            Visible = false;
            Function.Call(Hash.SET_TIME_SCALE, 1f);
            RadialItem it = Current;
            if (confirm && it != null && it.Enabled)
            {
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                Confirmed?.Invoke(it);
            }
        }

        /// <summary>Phím mũi tên: trái / phải xoay lựa chọn.</summary>
        public void Step(int delta)
        {
            if (Items.Count == 0) return;
            Selected = ((Selected < 0 ? 0 : Selected) + delta + Items.Count) % Items.Count;
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "NAV_LEFT_RIGHT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
        }

        public void Draw()
        {
            if (!Visible) return;
            // Khóa camera / bắn / đổi súng trong lúc chọn
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 1, true);   // LookLeftRight
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 2, true);   // LookUpDown
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 24, true);  // Attack
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 25, true);  // Aim
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 37, true);  // SelectWeapon
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 14, true);  // WeaponWheelNext
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 15, true);  // WeaponWheelPrev
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 199, true); // FrontendPause
            Function.Call(Hash.HIDE_HUD_COMPONENT_THIS_FRAME, 19);    // vòng súng gốc
            Function.Call(Hash.HIDE_HUD_COMPONENT_THIS_FRAME, 20);

            int n = Items.Count;
            if (n > 0)
            {
                // Chuột / cần phải: cộng dồn thành con trỏ ảo, đủ xa tâm thì chọn theo góc
                float nx = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, 1);
                float ny = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, 2);
                _cx = Clamp(_cx + nx * 3f, -1f, 1f);
                _cy = Clamp(_cy + ny * 3f, -1f, 1f);
                if (Math.Sqrt(_cx * _cx + _cy * _cy) > 0.45)
                {
                    double ang = Math.Atan2(_cy, _cx) * 180.0 / Math.PI + 90.0; // 0 = phía trên, theo chiều kim đồng hồ
                    if (ang < 0) ang += 360.0;
                    int idx = (int)Math.Round(ang / (360.0 / n)) % n;
                    if (idx != Selected) { Selected = idx; Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "NAV_LEFT_RIGHT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true); }
                }
            }

            float aspect = Function.Call<float>(Hash.GET_ASPECT_RATIO, false);
            const float cx = 0.5f, cy = 0.5f, ry = 0.29f;
            float rx = ry / aspect;
            Rect(0.5f, 0.5f, 1f, 1f, Color.FromArgb(130, 0, 0, 0));

            // Ô trung tâm: thông tin mục đang chọn
            float pw = 0.2f / aspect * 1.6f, ph = 0.2f;
            Rect(cx, cy, pw + 0.004f, ph + 0.006f, Color.FromArgb(200, Accent.R, Accent.G, Accent.B));
            Rect(cx, cy, pw, ph, Color.FromArgb(235, 18, 18, 22));
            Text(Title, cx, cy - 0.085f, 0.3f, Color.FromArgb(200, 200, 200, 200), true, 0f);
            RadialItem cur = Current;
            if (cur != null)
            {
                Text(cur.Title, cx, cy - 0.045f, 0.42f, cur.Enabled ? Color.White : Color.Gray, true, 0f);
                Text(cur.Sub, cx, cy + 0.0f, 0.28f, Color.FromArgb(220, 210, 210, 210), true, pw * 0.9f);
            }
            else Text("(Trong)", cx, cy - 0.02f, 0.4f, Color.Gray, true, 0f);
            if (Footer.Length > 0) Text(Footer, cx, 0.9f, 0.3f, Color.FromArgb(220, 230, 230, 230), true, 0f);

            // Các mục xếp quanh vòng tròn
            float bw = 0.075f / aspect * 1.6f, bh = 0.075f;
            for (int i = 0; i < n; i++)
            {
                RadialItem it = Items[i];
                double a = (-90.0 + i * 360.0 / n) * Math.PI / 180.0;
                float x = cx + (float)Math.Cos(a) * rx, y = cy + (float)Math.Sin(a) * ry;
                bool sel = i == Selected;
                if (sel) Rect(x, y, bw + 0.008f, bh + 0.012f, Accent);
                Color c = it.Enabled ? it.Color : Color.FromArgb(200, 45, 45, 48);
                Rect(x, y, bw, bh, sel ? Color.FromArgb(255, Math.Min(255, c.R + 40), Math.Min(255, c.G + 40), Math.Min(255, c.B + 40)) : Color.FromArgb(225, c.R, c.G, c.B));
                if (!ItemIcons.Draw(it.ItemId, x, y, bh * 0.7f, bw * 0.85f, it.Enabled ? 255 : 120, aspect))
                    Text(it.Icon, x, y - 0.026f, 0.5f, it.Enabled ? Color.White : Color.Gray, true, 0f);
                Text(it.Title, x, y + bh / 2f + 0.004f, 0.26f, sel ? Accent : Color.White, true, 0f);
            }
        }

        private static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;

        private static void Rect(float x, float y, float w, float h, Color c) =>
            Function.Call(Hash.DRAW_RECT, x, y, w, h, (int)c.R, (int)c.G, (int)c.B, (int)c.A, false);

        private static void Text(string s, float x, float y, float scale, Color c, bool centre, float wrapWidth)
        {
            if (string.IsNullOrEmpty(s)) return;
            Function.Call(Hash.SET_TEXT_FONT, 4);
            Function.Call(Hash.SET_TEXT_SCALE, scale, scale);
            Function.Call(Hash.SET_TEXT_COLOUR, (int)c.R, (int)c.G, (int)c.B, (int)c.A);
            Function.Call(Hash.SET_TEXT_CENTRE, centre);
            Function.Call(Hash.SET_TEXT_DROPSHADOW, 1, 0, 0, 0, 200);
            if (wrapWidth > 0) Function.Call(Hash.SET_TEXT_WRAP, x - wrapWidth / 2f, x + wrapWidth / 2f);
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, s);
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y, 0);
        }
    }
}
