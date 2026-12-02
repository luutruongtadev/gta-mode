using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using GTA;
using GTA.Native;

namespace GtaMods.Shared
{
    /// <summary>Một món trong lưới (mod tự dựng từ kho đồ / vũ khí trên người / đồ dưới đất).</summary>
    internal sealed class GridEntry
    {
        public string Label = "", Sub = "", Icon = "?";
        public string ItemId { get; set; } // mã vật phẩm: có thì vẽ hình (ItemIcons), không có / chưa có hình thì vẽ chữ Icon
        public Color Color = Color.FromArgb(255, 70, 80, 100);
        public int Quantity = 1;
        public bool Splittable { get; set; }  // xếp chồng: Shift = kéo một nửa, Ctrl = kéo 1
        public int Slot = -1;         // ô đã lưu (người chơi tự sắp xếp), -1 = tự xếp
        public object Tag { get; set; }
        internal int Cell = -1;
    }

    /// <summary>Một bảng ô lưới: "Trên người", "Cốp xe", "Mặt đất"...</summary>
    internal sealed class GridPanel
    {
        public string Title = "", Info = "";
        public float Fill = -1f;      // thanh sức chứa 0..1 (âm = không vẽ)
        public int Columns = 5, MinSlots = 30;
        public bool Ground { get; set; } // thả ra ngoài cửa sổ = thả vào bảng này (vứt ra đường)
        public int QuickTarget = -1;  // chuột phải / Space: chuyển nhanh sang bảng này
        public readonly List<GridEntry> Entries = new List<GridEntry>();
        internal int CellCount, Scroll;
        internal GridEntry[] Cells = new GridEntry[0];
        internal float Left, Top;
    }

    /// <summary>
    /// Giao diện kho đồ dạng ô lưới, KÉO THẢ bằng chuột (kiểu game sinh tồn):
    ///  - Giữ chuột trái trên một món, kéo sang bảng khác rồi thả. Kéo ra NGOÀI cửa sổ = vứt xuống đường (nếu có bảng Mặt đất).
    ///  - Thả vào ô khác trong cùng bảng = tự sắp xếp (đổi chỗ hai món). Vị trí được mod lưu lại.
    ///  - Shift khi thả = một nửa chồng, Ctrl = 1 cái. Chuột phải = chuyển nhanh. Lăn chuột = cuộn bảng.
    ///  - Không có chuột: mũi tên chọn ô (sang trái / phải hết hàng thì qua bảng bên cạnh), Enter nhấc / đặt, Space chuyển nhanh.
    ///  - Backspace / Esc đóng. Dùng chuột + bàn phím (chưa hỗ trợ tay cầm).
    /// Mod chủ gọi Update() mỗi frame; chuyển đồ thật do mod xử lý trong OnMove rồi dựng lại bảng trong Refresh.
    /// </summary>
    internal sealed class GridUI
    {
        private const string OpenKey = "GtaMods.GridOpen";
        private const int VisibleRows = 6;
        private const float CellW = 0.036f, GapX = 0.004f, PanelGap = 0.03f, HeaderH = 0.075f;

        public string Title = "KHO DO";
        public readonly List<GridPanel> Panels = new List<GridPanel>();

        /// <summary>(món, từ bảng, tới bảng, ô đích hoặc -1, số lượng) -> true nếu đã chuyển.</summary>
        public Func<GridEntry, int, int, int, int, bool> OnMove { get; set; }
        /// <summary>Lưu ô cho một món (tự sắp xếp trong cùng bảng).</summary>
        public Action<GridEntry, int> SetSlot { get; set; }
        /// <summary>Dựng lại toàn bộ các bảng từ dữ liệu thật.</summary>
        public Action Refresh { get; set; }
        public Action Closed { get; set; }

        public bool Visible { get; private set; }

        /// <summary>Đang có lưới nào mở (của mod bất kỳ) không - tránh mở chồng hai cửa sổ.</summary>
        /// Lưu thời điểm frame gần nhất (nhịp tim) thay vì cờ true/false: mod lỗi / bị dừng giữa chừng thì sau 0,5 giây tự hết "đang mở".
        public static bool AnyOpen => AppDomain.CurrentDomain.GetData(OpenKey) is int t && t != 0 && Game.GameTime - t < 500;

        private GridEntry _drag;
        private int _dragFrom = -1, _pressPanel = -1, _pressCell = -1, _selPanel, _selCell, _heldPanel = -1;
        private GridEntry _held;      // nhấc bằng bàn phím
        private float _pressX, _pressY, _cellH, _aspect;
        private bool _usingMouse = true;
        private string _toast;
        private int _toastUntil;

        public void Open()
        {
            if (Visible || AnyOpen) return;
            Visible = true;
            AppDomain.CurrentDomain.SetData(OpenKey, Game.GameTime);
            _drag = _held = null;
            _selPanel = 0; _selCell = 0;
            DoRefresh();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
        }

        public void Close()
        {
            if (!Visible) return;
            Visible = false;
            _drag = _held = null;
            AppDomain.CurrentDomain.SetData(OpenKey, 0);
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            Closed?.Invoke();
        }

        /// <summary>Hiện một dòng thông báo ngắn ngay trên cửa sổ (vd. "Qua nang").</summary>
        public void Toast(string text) { _toast = text; _toastUntil = Game.GameTime + 2500; }

        /// <summary>Xếp các món vào ô (gọi sau khi mod dựng lại Entries).</summary>
        public void Layout()
        {
            foreach (GridPanel p in Panels)
            {
                int maxSlot = -1;
                var saved = new List<int>(p.Entries.Count);
                foreach (GridEntry e in p.Entries) { saved.Add(e.Slot); if (e.Slot > maxSlot) maxSlot = e.Slot; }
                p.CellCount = GridLayout.CellCount(p.Entries.Count, Math.Min(maxSlot, 199), p.Columns, p.MinSlots);
                int[] cells = GridLayout.Assign(saved, p.CellCount);
                p.Cells = new GridEntry[p.CellCount];
                for (int i = 0; i < cells.Length; i++)
                {
                    p.Entries[i].Cell = cells[i];
                    if (cells[i] >= 0) p.Cells[cells[i]] = p.Entries[i];
                }
                int rows = p.CellCount / p.Columns;
                p.Scroll = Math.Max(0, Math.Min(p.Scroll, rows - VisibleRows));
            }
            if (_selPanel >= Panels.Count) _selPanel = 0;
        }

        // ------------------------------------------------------------------ mỗi frame

        public void Update()
        {
            if (!Visible) return;
            if (Panels.Count == 0) { Close(); return; }
            AppDomain.CurrentDomain.SetData(OpenKey, Game.GameTime);
            Game.DisableAllControlsThisFrame();
            Function.Call((Hash)0xAAE7CE1D63167423); // SET_MOUSE_CURSOR_THIS_FRAME
            Function.Call(Hash.HIDE_HUD_AND_RADAR_THIS_FRAME);
            _aspect = Function.Call<float>(Hash.GET_ASPECT_RATIO, false);
            if (_aspect < 0.5f) _aspect = 16f / 9f;
            _cellH = CellW * _aspect;
            PlacePanels();

            float mx = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, 239);
            float my = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, 240);
            HitTest(mx, my, out int hp, out int hc);

            bool back = KeyJust(Keys.Back), esc = KeyJust(Keys.Escape);
            if (back || esc || Just(238) && _drag == null && hp < 0)
            {
                if (_held != null || _drag != null) _held = _drag = null;
                else { Close(); return; }
            }

            HandleKeyboard();
            HandleMouse(mx, my, hp, hc);
            if (!Visible) return;

            Function.Call((Hash)0x8DB8CFFD58B62552, _drag != null ? 5 : hp >= 0 && Cell(hp, hc) != null ? 4 : 1); // SET_MOUSE_CURSOR_STYLE
            Draw(mx, my, hp, hc);
        }

        private readonly Dictionary<Keys, bool> _keyWas = new Dictionary<Keys, bool>();

        /// <summary>Phím vừa nhấn trong frame này (mỗi phím chỉ hỏi một lần mỗi frame).</summary>
        private bool KeyJust(Keys k)
        {
            bool now = Game.IsKeyPressed(k);
            _keyWas.TryGetValue(k, out bool was);
            _keyWas[k] = now;
            return now && !was;
        }

        private void DoRefresh()
        {
            Refresh?.Invoke();
            Layout();
        }

        private static bool Just(int control) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, control);
        private static bool JustUp(int control) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_RELEASED, 0, control);
        private static bool Down(int control) => Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, control);

        private GridEntry Cell(int panel, int cell)
        {
            if (panel < 0 || panel >= Panels.Count) return null;
            GridPanel p = Panels[panel];
            return cell >= 0 && cell < p.Cells.Length ? p.Cells[cell] : null;
        }

        private void PlacePanels()
        {
            float total = 0f;
            foreach (GridPanel p in Panels) total += PanelWidth(p);
            total += PanelGap * (Panels.Count - 1);
            float x = 0.5f - total / 2f;
            float top = 0.5f - (HeaderH + VisibleRows * (_cellH + GapX * _aspect)) / 2f + 0.02f;
            foreach (GridPanel p in Panels)
            {
                p.Left = x;
                p.Top = top + HeaderH;
                x += PanelWidth(p) + PanelGap;
            }
        }

        private static float PanelWidth(GridPanel p) => p.Columns * CellW + (p.Columns - 1) * GapX;

        private void HitTest(float mx, float my, out int panel, out int cell)
        {
            panel = cell = -1;
            float gapY = GapX * _aspect;
            for (int i = 0; i < Panels.Count; i++)
            {
                GridPanel p = Panels[i];
                float w = PanelWidth(p), h = VisibleRows * (_cellH + gapY);
                if (mx < p.Left - 0.01f || mx > p.Left + w + 0.01f || my < p.Top - HeaderH || my > p.Top + h + 0.01f) continue;
                panel = i;
                int c = GridLayout.HitCell(mx, my, p.Left, p.Top, CellW, _cellH, GapX, gapY, p.Columns, VisibleRows, p.Scroll);
                cell = c < p.CellCount ? c : -1;
                return;
            }
        }

        private int Amount(GridEntry e) =>
            GridLayout.Amount(e.Quantity, e.Splittable, Game.IsKeyPressed(Keys.ShiftKey), Game.IsKeyPressed(Keys.ControlKey));

        /// <summary>Thả món vào bảng / ô. Cùng bảng = sắp xếp; khác bảng = chuyển đồ (mod xử lý).</summary>
        private void DropTo(GridEntry e, int from, int to, int cell)
        {
            if (e == null || to < 0) return;
            if (to == from)
            {
                if (cell < 0 || cell == e.Cell) return;
                GridEntry other = Cell(to, cell);
                if (other != null) SetSlot?.Invoke(other, e.Cell);
                SetSlot?.Invoke(e, cell);
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "NAV_LEFT_RIGHT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }
            else
            {
                int targetCell = cell >= 0 && Cell(to, cell) == null ? cell : -1;
                bool ok = OnMove != null && OnMove(e, from, to, targetCell, Amount(e));
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, ok ? "SELECT" : "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }
            DoRefresh();
        }

        private void HandleMouse(float mx, float my, int hp, int hc)
        {
            // Lăn chuột: cuộn bảng dưới con trỏ
            if (hp >= 0)
            {
                GridPanel p = Panels[hp];
                int rows = p.CellCount / p.Columns;
                if (Just(241)) p.Scroll = Math.Max(0, p.Scroll - 1);
                if (Just(242)) p.Scroll = Math.Min(Math.Max(0, rows - VisibleRows), p.Scroll + 1);
            }

            if (Just(237))
            {
                _usingMouse = true;
                _pressPanel = hp; _pressCell = hc; _pressX = mx; _pressY = my;
            }
            // Bắt đầu kéo khi chuột đã di đi một chút
            if (_drag == null && _pressPanel >= 0 && Down(237) && (Math.Abs(mx - _pressX) > 0.006f || Math.Abs(my - _pressY) > 0.008f))
            {
                _drag = Cell(_pressPanel, _pressCell);
                _dragFrom = _pressPanel;
                if (_drag != null) Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }
            if (JustUp(237))
            {
                if (_drag != null)
                {
                    int to = hp;
                    if (to < 0) to = Panels.FindIndex(p => p.Ground); // ngoài cửa sổ = vứt ra đường
                    GridEntry d = _drag; int from = _dragFrom;
                    _drag = null;
                    DropTo(d, from, to, hc);
                }
                else if (hp >= 0 && hc >= 0) { _selPanel = hp; _selCell = hc; }
                _pressPanel = -1;
            }

            // Chuột phải: chuyển nhanh sang bảng mặc định
            if (Just(238) && _drag == null && hp >= 0)
            {
                GridEntry e = Cell(hp, hc);
                int qt = Panels[hp].QuickTarget;
                if (e != null && qt >= 0 && qt < Panels.Count) DropTo(e, hp, qt, -1);
            }
        }

        private void HandleKeyboard()
        {
            GridPanel p = Panels[_selPanel];
            int cols = p.Columns;
            bool moved = false;
            if (KeyJust(Keys.Up)) { _selCell -= cols; moved = true; }      // FrontendUp
            if (KeyJust(Keys.Down)) { _selCell += cols; moved = true; }      // FrontendDown
            if (KeyJust(Keys.Left))                                          // FrontendLeft
            {
                if (_selCell % cols == 0 && _selPanel > 0) { int row = _selCell / cols; _selPanel--; _selCell = row * Panels[_selPanel].Columns + Panels[_selPanel].Columns - 1; }
                else _selCell--;
                moved = true;
            }
            if (KeyJust(Keys.Right))                                          // FrontendRight
            {
                if (_selCell % cols == cols - 1 && _selPanel < Panels.Count - 1) { int row = _selCell / cols; _selPanel++; _selCell = row * Panels[_selPanel].Columns; }
                else _selCell++;
                moved = true;
            }
            if (moved)
            {
                _usingMouse = false;
                p = Panels[_selPanel];
                _selCell = Math.Max(0, Math.Min(p.CellCount - 1, _selCell));
                int row = _selCell / p.Columns;
                if (row < p.Scroll) p.Scroll = row;
                if (row >= p.Scroll + VisibleRows) p.Scroll = row - VisibleRows + 1;
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }

            if (KeyJust(Keys.Return)) // Enter: nhấc / đặt
            {
                _usingMouse = false;
                if (_held == null)
                {
                    _held = Cell(_selPanel, _selCell);
                    _heldPanel = _selPanel;
                    if (_held != null) Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                }
                else
                {
                    GridEntry h = _held; _held = null;
                    DropTo(h, _heldPanel, _selPanel, _selCell);
                }
            }
            if (KeyJust(Keys.Space) && _held == null) // Space: chuyển nhanh
            {
                GridEntry e = Cell(_selPanel, _selCell);
                int qt = Panels[_selPanel].QuickTarget;
                if (e != null && qt >= 0 && qt < Panels.Count) DropTo(e, _selPanel, qt, -1);
            }
        }

        // ------------------------------------------------------------------ vẽ

        private static readonly Color Bg = Color.FromArgb(215, 12, 14, 20), CellBg = Color.FromArgb(200, 32, 36, 46), CellHover = Color.FromArgb(230, 60, 66, 82);

        private void Draw(float mx, float my, int hp, int hc)
        {
            float gapY = GapX * _aspect;
            float gridH = VisibleRows * (_cellH + gapY);
            float first = Panels[0].Left, last = Panels[Panels.Count - 1].Left + PanelWidth(Panels[Panels.Count - 1]);
            float top = Panels[0].Top - HeaderH;
            // nền tối toàn màn hình + khung
            Rect(0.5f, 0.5f, 1f, 1f, Color.FromArgb(120, 0, 0, 0));
            Rect((first + last) / 2f, top + (HeaderH + gridH) / 2f - 0.02f, last - first + 0.04f, HeaderH + gridH + 0.09f, Bg);
            Text(Title, (first + last) / 2f, top - 0.055f, 0.55f, Color.White, true);

            for (int i = 0; i < Panels.Count; i++)
            {
                GridPanel p = Panels[i];
                float w = PanelWidth(p);
                bool target = _drag != null && hp == i && i != _dragFrom || _drag != null && hp < 0 && p.Ground;
                Rect(p.Left + w / 2f, p.Top - HeaderH / 2f, w, HeaderH - 0.006f, target ? Color.FromArgb(220, 40, 110, 60) : Color.FromArgb(200, 28, 30, 40));
                Text(p.Title, p.Left + 0.004f, p.Top - HeaderH + 0.004f, 0.38f, Color.White, false);
                Text(p.Info, p.Left + 0.004f, p.Top - HeaderH + 0.032f, 0.27f, Color.FromArgb(220, 190, 190, 200), false);
                if (p.Fill >= 0f)
                {
                    float f = Math.Min(1f, p.Fill);
                    Rect(p.Left + w / 2f, p.Top - 0.012f, w, 0.005f, Color.FromArgb(200, 0, 0, 0));
                    Color fc = f > 0.9f ? Color.FromArgb(230, 220, 60, 60) : f > 0.7f ? Color.FromArgb(230, 230, 170, 50) : Color.FromArgb(230, 80, 190, 110);
                    Rect(p.Left + w * f / 2f, p.Top - 0.012f, w * f, 0.005f, fc);
                }

                for (int r = 0; r < VisibleRows; r++)
                    for (int c = 0; c < p.Columns; c++)
                    {
                        int idx = (r + p.Scroll) * p.Columns + c;
                        if (idx >= p.CellCount) continue;
                        float cx = p.Left + c * (CellW + GapX) + CellW / 2f, cy = p.Top + r * (_cellH + gapY) + _cellH / 2f;
                        bool hover = _usingMouse ? hp == i && hc == idx : _selPanel == i && _selCell == idx;
                        Rect(cx, cy, CellW, _cellH, hover ? CellHover : CellBg);
                        if (hover) Outline(cx, cy, CellW, _cellH, _held != null ? Color.FromArgb(255, 240, 200, 60) : Color.FromArgb(255, 230, 230, 240));
                        GridEntry e = p.Cells[idx];
                        if (e == null || e == _drag) continue;
                        DrawEntry(e, cx, cy, e == _held ? 120 : 255);
                    }

                // thanh cuộn
                int rows = p.CellCount / p.Columns;
                if (rows > VisibleRows)
                {
                    float sx = p.Left + w + 0.006f, frac = (float)VisibleRows / rows;
                    Rect(sx, p.Top + gridH / 2f, 0.003f, gridH, Color.FromArgb(120, 255, 255, 255));
                    Rect(sx, p.Top + gridH * (p.Scroll / (float)rows) + gridH * frac / 2f, 0.003f, gridH * frac, Color.FromArgb(230, 255, 255, 255));
                }
                if (p.Ground && p.Entries.Count == 0)
                    Text("Keo do ra day (hoac ra ngoai cua so) de vut xuong duong", p.Left + w / 2f, p.Top + gridH / 2f - 0.02f, 0.3f, Color.FromArgb(200, 200, 200, 200), true, w - 0.01f);
            }

            // món đang kéo đi theo chuột
            if (_drag != null)
            {
                DrawEntry(_drag, mx, my, 210);
                int amt = Amount(_drag);
                if (amt != _drag.Quantity) Text($"x{amt}", mx + CellW / 2f, my - _cellH / 2f - 0.025f, 0.32f, Color.FromArgb(255, 255, 220, 80), true);
                if (hp < 0) Text(Panels.Exists(p => p.Ground) ? "Tha ra de vut xuong duong" : "Tha vao mot bang", mx, my + _cellH / 2f + 0.005f, 0.3f, Color.FromArgb(255, 255, 200, 90), true);
            }
            else
            {
                GridEntry tip = _usingMouse ? Cell(hp, hc) : Cell(_selPanel, _selCell);
                if (tip != null) Tooltip(tip, _usingMouse ? mx : Panels[_selPanel].Left + PanelWidth(Panels[_selPanel]) / 2f, _usingMouse ? my : top + HeaderH + gridH + 0.03f);
            }

            float footY = top + HeaderH + gridH + 0.02f;
            Text("Keo tha chuot trai - Shift: mot nua, Ctrl: 1 cai - Chuot phai: chuyen nhanh - Mui ten + Enter: nhac / dat - Backspace: dong",
                 (first + last) / 2f, footY + 0.025f, 0.27f, Color.FromArgb(220, 200, 200, 210), true, last - first);
            if (_toast != null && Game.GameTime < _toastUntil) Text(_toast, (first + last) / 2f, footY - 0.005f, 0.34f, Color.FromArgb(255, 255, 120, 100), true);
        }

        private void DrawEntry(GridEntry e, float cx, float cy, int alpha)
        {
            Rect(cx, cy, CellW * 0.88f, _cellH * 0.88f, Color.FromArgb(alpha * e.Color.A / 255, e.Color.R, e.Color.G, e.Color.B));
            if (!ItemIcons.Draw(e.ItemId, cx, cy - _cellH * 0.06f, _cellH * 0.62f, CellW * 0.8f, alpha, _aspect))
                Text(e.Icon, cx, cy - _cellH * 0.32f, 0.42f, Color.FromArgb(alpha, 255, 255, 255), true);
            if (e.Quantity > 1) Text(e.Quantity >= 10000 ? (e.Quantity / 1000) + "k" : "x" + e.Quantity, cx + CellW * 0.42f, cy + _cellH * 0.12f, 0.24f, Color.FromArgb(alpha, 255, 240, 160), false, 0f, true);
        }

        private void Tooltip(GridEntry e, float x, float y)
        {
            float w = 0.16f;
            float tx = Math.Min(x + 0.015f, 0.99f - w), ty = Math.Min(y + 0.02f, 0.9f);
            Rect(tx + w / 2f, ty + 0.03f, w, 0.065f, Color.FromArgb(235, 8, 8, 12));
            Text(e.Label, tx + 0.005f, ty, 0.33f, Color.White, false, 0f, false, tx + w - 0.005f);
            Text(e.Sub, tx + 0.005f, ty + 0.028f, 0.26f, Color.FromArgb(230, 190, 200, 210), false, 0f, false, tx + w - 0.005f);
        }

        private static void Rect(float x, float y, float w, float h, Color c) =>
            Function.Call(Hash.DRAW_RECT, x, y, w, h, (int)c.R, (int)c.G, (int)c.B, (int)c.A, false);

        private void Outline(float x, float y, float w, float h, Color c)
        {
            float t = 0.0015f, ty = t * _aspect;
            Rect(x, y - h / 2f, w, ty, c); Rect(x, y + h / 2f, w, ty, c);
            Rect(x - w / 2f, y, t, h, c); Rect(x + w / 2f, y, t, h, c);
        }

        private static void Text(string s, float x, float y, float scale, Color c, bool centre, float wrapWidth = 0f, bool right = false, float wrapEnd = 0f)
        {
            if (string.IsNullOrEmpty(s)) return;
            Function.Call(Hash.SET_TEXT_FONT, 4);
            Function.Call(Hash.SET_TEXT_SCALE, scale, scale);
            Function.Call(Hash.SET_TEXT_COLOUR, (int)c.R, (int)c.G, (int)c.B, (int)c.A);
            Function.Call(Hash.SET_TEXT_CENTRE, centre);
            Function.Call(Hash.SET_TEXT_DROPSHADOW, 1, 0, 0, 0, 200);
            if (right) { Function.Call(Hash.SET_TEXT_RIGHT_JUSTIFY, true); Function.Call(Hash.SET_TEXT_WRAP, 0f, x); }
            else if (wrapWidth > 0) Function.Call(Hash.SET_TEXT_WRAP, x - wrapWidth / 2f, x + wrapWidth / 2f);
            else if (wrapEnd > 0) Function.Call(Hash.SET_TEXT_WRAP, x, wrapEnd);
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, s);
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y, 0);
        }
    }
}
