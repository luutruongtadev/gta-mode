using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace SmartPhone
{
    /// <summary>
    /// Điện thoại tự vẽ (F2), giao diện kiểu điện thoại hiện đại:
    ///  - Thanh trạng thái (giờ, sóng, pin), màn hình chính có đồng hồ lớn, ngày, khu vực, thẻ ví / ngân hàng,
    ///    lưới ứng dụng 4 cột với chấm báo tin mới.
    ///  - Trong ứng dụng: thanh tiêu đề màu theo app, danh sách dạng thẻ, mục chạy được có dấu ">", tiêu đề nhóm, thanh cuộn.
    /// Ứng dụng có sẵn + ứng dụng do mod khác đăng ký qua ModBus.RegisterPhoneApp (Grab, MXH, Phi vụ, Kinh doanh, Túi đồ...).
    /// Điều khiển: mũi tên chọn, Enter mở / chạy, Backspace quay lại, F2 cất điện thoại.
    /// Phần tử vẽ được tạo sẵn một lần (không cấp phát mỗi frame); chỉ vẽ khi điện thoại đang mở.
    /// </summary>
    public partial class Main
    {
        private sealed class App
        {
            public string Id, Title;
            public Color Color;
            public Func<List<Tuple<string, string, Action>>> Items;
        }

        // Kích thước (toạ độ ảo 1280 x 720 của ScriptHookVDotNet)
        private const float W = 250f, H = 480f, Tile = 46f, Gap = 12f, Row = 46f, Bar = 24f;
        private const int Cols = 4, VisibleRows = 7, MaxTiles = 16;

        private static readonly Color[] Wallpapers =
        {
            Color.FromArgb(255, 18, 32, 58), Color.FromArgb(255, 44, 18, 58), Color.FromArgb(255, 14, 52, 40),
            Color.FromArgb(255, 60, 30, 18), Color.FromArgb(255, 25, 25, 28),
        };
        private static readonly string[] Days = { "CN", "T2", "T3", "T4", "T5", "T6", "T7" };

        private bool _open;
        private App _current;                  // null = màn hình chính
        private int _sel, _scroll, _seenInbox, _wallpaper;
        private readonly List<App> _apps = new List<App>();
        private List<Tuple<string, string, Action>> _items = new List<Tuple<string, string, Action>>();
        private bool _dirty = true;
        private float _x, _y;

        // Phần tử vẽ dựng sẵn
        private ContainerElement _frame, _screen, _shade, _notch, _header, _homeBar, _card, _scrollTrack, _scrollThumb, _rowAccent;
        private readonly ContainerElement[] _signal = new ContainerElement[4], _battery = new ContainerElement[3], _outline = new ContainerElement[4];
        private TextElement _clock, _bigClock, _date, _zone, _wallet, _bank, _headerText, _back, _hint, _empty;
        private readonly ContainerElement[] _tileBg = new ContainerElement[MaxTiles], _tileShine = new ContainerElement[MaxTiles], _tileDot = new ContainerElement[MaxTiles];
        private readonly TextElement[] _tileIcon = new TextElement[MaxTiles], _tileLabel = new TextElement[MaxTiles], _tileCount = new TextElement[MaxTiles];
        private readonly ContainerElement[] _rowBg = new ContainerElement[VisibleRows];
        private readonly TextElement[] _rowTitle = new TextElement[VisibleRows], _rowSub = new TextElement[VisibleRows], _rowArrow = new TextElement[VisibleRows];
        private readonly bool[] _rowSection = new bool[VisibleRows];
        private int _nextClock;

        private static ContainerElement Rect(float x, float y, float w, float h, Color c) => new ContainerElement(new PointF(x, y), new SizeF(w, h), c);

        private void InitPhone()
        {
            _wallpaper = Math.Max(0, Math.Min(Wallpapers.Length - 1, Settings.GetValue("Phone", "Wallpaper", 0)));
            _x = GTA.UI.Screen.Width - W - 40f;
            _y = GTA.UI.Screen.Height - H - 26f;

            _frame = Rect(_x - 7, _y - 7, W + 14, H + 14, Color.FromArgb(255, 10, 10, 12));
            _screen = Rect(_x, _y, W, H, Wallpapers[_wallpaper]);
            _shade = Rect(_x, _y + H * 0.45f, W, H * 0.55f, Color.FromArgb(90, 0, 0, 0));      // giả lập chuyển màu
            _notch = Rect(_x + W / 2 - 34, _y, 68, 14, Color.FromArgb(255, 10, 10, 12));
            _header = Rect(_x, _y + Bar, W, 40, Color.Gray);
            _homeBar = Rect(_x + W / 2 - 42, _y + H - 10, 84, 4, Color.FromArgb(220, 255, 255, 255));
            _card = Rect(_x + 12, _y + 118, W - 24, 40, Color.FromArgb(70, 255, 255, 255));
            _scrollTrack = Rect(_x + W - 5, _y + Bar + 46, 2, VisibleRows * Row, Color.FromArgb(50, 255, 255, 255));
            _scrollThumb = Rect(_x + W - 5, 0, 2, 20, Color.FromArgb(200, 255, 255, 255));
            _rowAccent = Rect(_x + 8, 0, 3, Row - 6, Color.White);
            for (int i = 0; i < 4; i++)
                _signal[i] = Rect(_x + W - 52 + i * 5, _y + 15 - (i + 1) * 2.5f, 3, (i + 1) * 2.5f, Color.FromArgb(i < 3 ? 255 : 110, 255, 255, 255));
            _battery[0] = Rect(_x + W - 28, _y + 6, 18, 9, Color.FromArgb(200, 255, 255, 255));   // vỏ pin
            _battery[1] = Rect(_x + W - 27, _y + 7, 16, 7, Color.FromArgb(255, 10, 10, 12));
            _battery[2] = Rect(_x + W - 26, _y + 8, 11, 5, Color.FromArgb(255, 90, 220, 110));     // mức pin
            for (int i = 0; i < 4; i++) _outline[i] = Rect(0, 0, 1, 1, Color.White);

            _clock = Text(new PointF(_x + 14, _y + 4), 0.3f, Alignment.Left);
            _bigClock = Text(new PointF(_x + W / 2, _y + 34), 1.15f, Alignment.Center);
            _bigClock.Font = GTA.UI.Font.ChaletComprimeCologne;
            _date = Text(new PointF(_x + W / 2, _y + 84), 0.3f, Alignment.Center);
            _zone = Text(new PointF(_x + W / 2, _y + 100), 0.25f, Alignment.Center);
            _zone.Color = Color.FromArgb(200, 220, 220, 220);
            _wallet = Text(new PointF(_x + 22, _y + 126), 0.3f, Alignment.Left);
            _bank = Text(new PointF(_x + W - 22, _y + 126), 0.3f, Alignment.Right);
            _back = Text(new PointF(_x + 12, _y + Bar + 6), 0.5f, Alignment.Left);
            _back.Caption = "<";
            _headerText = Text(new PointF(_x + 32, _y + Bar + 8), 0.44f, Alignment.Left);
            _hint = Text(new PointF(_x + W / 2, _y + H - 26), 0.22f, Alignment.Center);
            _hint.Color = Color.FromArgb(190, 220, 220, 220);
            _empty = Text(new PointF(_x + W / 2, _y + 160), 0.3f, Alignment.Center);

            for (int i = 0; i < MaxTiles; i++)
            {
                _tileBg[i] = Rect(0, 0, Tile, Tile, Color.Gray);
                _tileShine[i] = Rect(0, 0, Tile, Tile / 2, Color.FromArgb(40, 255, 255, 255));
                _tileDot[i] = Rect(0, 0, 14, 14, Color.FromArgb(255, 230, 50, 50));
                _tileIcon[i] = Text(PointF.Empty, 0.5f, Alignment.Center);
                _tileLabel[i] = Text(PointF.Empty, 0.22f, Alignment.Center);
                _tileCount[i] = Text(PointF.Empty, 0.22f, Alignment.Center);
            }
            for (int i = 0; i < VisibleRows; i++)
            {
                _rowBg[i] = Rect(_x + 8, 0, W - 18, Row - 6, Color.FromArgb(80, 0, 0, 0));
                _rowTitle[i] = Text(PointF.Empty, 0.3f, Alignment.Left);
                _rowSub[i] = Text(PointF.Empty, 0.235f, Alignment.Left);
                _rowSub[i].Color = Color.FromArgb(210, 200, 200, 200);
                _rowArrow[i] = Text(PointF.Empty, 0.32f, Alignment.Right);
                _rowArrow[i].Color = Color.FromArgb(180, 255, 255, 255);
            }
        }

        private static TextElement Text(PointF p, float scale, Alignment a) =>
            new TextElement("", p, scale, Color.White, GTA.UI.Font.ChaletLondon, a) { Outline = false, Shadow = true };

        // ------------------------------------------------------------------ danh sách ứng dụng

        private void BuildApps()
        {
            _apps.Clear();
            Add("msg", "Tin nhan", Color.FromArgb(255, 46, 160, 67), InboxItems);
            Add("taxi", "Taxi", Color.FromArgb(255, 230, 180, 30), TaxiItems);
            Add("crew", "Dong bon", Color.FromArgb(255, 180, 50, 50), CrewItems);
            Add("car", "Xe ca nhan", Color.FromArgb(255, 60, 120, 200), CarItems);
            Add("work", "Viec lam", Color.FromArgb(255, 150, 90, 40), WorkItems);
            Add("map", "Ban do", Color.FromArgb(255, 40, 150, 150), MapItems);

            // Ứng dụng của mod khác (Grab, Mạng xã hội, Phi vụ, Kinh doanh, Ngân hàng, Thú cưng, Túi đồ...)
            foreach (var kv in ModBus.PhoneApps)
                Add(kv.Key, kv.Value.Item1, Color.FromArgb(kv.Value.Item2), kv.Value.Item3);
            if (!ModBus.PhoneApps.ContainsKey("bank")) Add("bank", "Ngan hang", Color.FromArgb(255, 20, 110, 80), BankItems);

            Add("settings", "Cai dat", Color.FromArgb(255, 90, 90, 100), SettingsItems);
            if (_apps.Count > MaxTiles) _apps.RemoveRange(MaxTiles, _apps.Count - MaxTiles);
        }

        private void Add(string id, string title, Color c, Func<List<Tuple<string, string, Action>>> items) =>
            _apps.Add(new App { Id = id, Title = title, Color = c, Items = items });

        private static Tuple<string, string, Action> I(string title, string sub, Action act = null) => Tuple.Create(title, sub, act);

        // ------------------------------------------------------------------ mở / đóng / điều khiển

        private void OpenPhone()
        {
            if (ModUtil.PlayerPed.IsDead) return;
            BuildApps();
            _open = true;
            _current = null;
            _sel = 0;
            _scroll = 0;
            _dirty = true;
            TakeOut();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Pull_Out", "Phone_SoundSet_Default", true);
        }

        /// <summary>Mở điện thoại F2 và vào thẳng app theo id. Không có app đó thì trả false.</summary>
        private bool OpenAppById(string id)
        {
            if (ModUtil.PlayerPed.IsDead) return false;
            if (!_open) OpenPhone(); else BuildApps();
            if (!_open) return false;
            for (int i = 0; i < _apps.Count; i++)
                if (_apps[i].Id == id) { _sel = i; OpenApp(_apps[i]); return true; }
            return true;
        }

        private void ClosePhone()
        {
            _open = false;
            PutAway();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Put_Away", "Phone_SoundSet_Default", true);
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == _phoneKey) { if (_open) ClosePhone(); else OpenPhone(); return; }
            if (!_open) return;

            int count = _current == null ? _apps.Count : _items.Count;
            switch (e.KeyCode)
            {
                case Keys.Up: _sel = _current == null ? Math.Max(0, _sel - Cols) : Math.Max(0, _sel - 1); break;
                case Keys.Down: _sel = _current == null ? Math.Min(count - 1, _sel + Cols) : Math.Min(count - 1, _sel + 1); break;
                case Keys.Left: if (_current == null) _sel = Math.Max(0, _sel - 1); break;
                case Keys.Right: if (_current == null) _sel = Math.Min(count - 1, _sel + 1); break;
                case Keys.Back:
                    if (_current == null) ClosePhone();
                    else { int back = _apps.IndexOf(_current); _current = null; _sel = Math.Max(0, back); }
                    break;
                case Keys.Return:
                    if (_current == null) { if (_sel < _apps.Count) OpenApp(_apps[_sel]); }
                    else if (_sel < _items.Count && _items[_sel].Item3 != null)
                    {
                        Action act = _items[_sel].Item3;
                        string firstBefore = _items.Count > 0 ? _items[0].Item1 : null;
                        int countBefore = _items.Count;
                        act();
                        if (_open && _current != null)
                        {
                            RefreshItems();
                            // App tự chuyển trang (vd. BuckUp: Gui tien -> danh sách) thì chọn lại dòng đầu
                            string firstAfter = _items.Count > 0 ? _items[0].Item1 : null;
                            if (firstAfter != firstBefore || _items.Count != countBefore) { _sel = 0; _scroll = 0; }
                        }
                    }
                    break;
                default: return;
            }
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, e.KeyCode == Keys.Return ? "Menu_Accept" : e.KeyCode == Keys.Back ? "Menu_Back" : "Menu_Navigate",
                "Phone_SoundSet_Default", true);
            if (_current != null)
            {
                if (_sel < _scroll) _scroll = _sel;
                if (_sel >= _scroll + VisibleRows) _scroll = _sel - VisibleRows + 1;
            }
            _dirty = true;
        }

        private void OpenApp(App app)
        {
            _current = app;
            _sel = 0;
            _scroll = 0;
            if (app.Id == "msg") _seenInbox = ModBus.PhoneInbox.Count;
            RefreshItems();
        }

        private void RefreshItems()
        {
            try { _items = _current.Items() ?? new List<Tuple<string, string, Action>>(); }
            catch (Exception ex) { _items = new List<Tuple<string, string, Action>> { I("Loi ung dung", ex.GetType().Name) }; }
            if (_sel >= _items.Count) _sel = Math.Max(0, _items.Count - 1);
            _dirty = true;
        }

        // ------------------------------------------------------------------ vẽ

        private void UpdatePhone()
        {
            if (!_open) return;
            if (ModUtil.PlayerPed.IsDead || ModUtil.ShouldPause()) { ClosePhone(); return; }

            // Chặn điện thoại gốc / bắn / ngắm trong lúc dùng
            Game.DisableControlThisFrame(GTA.Control.Phone);
            Game.DisableControlThisFrame(GTA.Control.Attack);
            Game.DisableControlThisFrame(GTA.Control.Aim);
            Game.DisableControlThisFrame(GTA.Control.SelectWeapon);
            Game.DisableControlThisFrame(GTA.Control.FrontendPause);
            Game.DisableControlThisFrame(GTA.Control.FrontendPauseAlternate);

            if (ModUtil.Every(ref _nextClock, 1000)) _dirty = true;
            if (_dirty) Layout();

            _frame.Draw();
            _screen.Draw();
            _shade.Draw();

            if (_current == null)
            {
                _bigClock.Draw();
                _date.Draw();
                _zone.Draw();
                _card.Draw();
                _wallet.Draw();
                _bank.Draw();
                for (int i = 0; i < _apps.Count; i++)
                {
                    _tileBg[i].Draw();
                    _tileShine[i].Draw();
                    _tileIcon[i].Draw();
                    _tileLabel[i].Draw();
                    if (_tileCount[i].Caption.Length > 0) { _tileDot[i].Draw(); _tileCount[i].Draw(); }
                }
                if (_sel < _apps.Count) foreach (ContainerElement o in _outline) o.Draw();
            }
            else
            {
                _header.Draw();
                _back.Draw();
                _headerText.Draw();
                if (_items.Count == 0) _empty.Draw();
                for (int r = 0; r < VisibleRows; r++)
                {
                    int idx = _scroll + r;
                    if (idx >= _items.Count) break;
                    if (!_rowSection[r]) _rowBg[r].Draw();
                    if (idx == _sel && !_rowSection[r]) { _rowAccent.Position = new PointF(_x + 8, RowY(r)); _rowAccent.Draw(); }
                    _rowTitle[r].Draw();
                    _rowSub[r].Draw();
                    _rowArrow[r].Draw();
                }
                if (_items.Count > VisibleRows) { _scrollTrack.Draw(); _scrollThumb.Draw(); }
            }

            // Thanh trạng thái vẽ sau cùng (đè lên nền)
            _notch.Draw();
            _clock.Draw();
            foreach (ContainerElement b in _signal) b.Draw();
            foreach (ContainerElement b in _battery) b.Draw();
            _hint.Draw();
            _homeBar.Draw();
        }

        private float RowY(int r) => _y + Bar + 46 + r * Row;

        /// <summary>Cập nhật vị trí / chữ khi nội dung đổi (không phải mỗi frame).</summary>
        private void Layout()
        {
            _dirty = false;
            _screen.Color = Wallpapers[_wallpaper];
            TimeSpan t = World.CurrentTimeOfDay;
            DateTime d = World.CurrentDate;
            _clock.Caption = $"{t.Hours:00}:{t.Minutes:00}";
            int unread = Math.Max(0, ModBus.PhoneInbox.Count - _seenInbox);

            if (_current == null)
            {
                _bigClock.Caption = $"{t.Hours:00}:{t.Minutes:00}";
                _date.Caption = $"{Days[(int)d.DayOfWeek]}, {d.Day:00}/{d.Month:00}";
                _zone.Caption = World.GetZoneLocalizedName(ModUtil.PlayerPed.Position);
                int? bank = ModBus.BankBalance;
                _wallet.Caption = $"Vi  ~g~${Game.Player.Money:N0}";
                _bank.Caption = bank.HasValue ? $"NH  ~g~${bank.Value:N0}" : "";

                float gridW = Cols * Tile + (Cols - 1) * Gap;
                float left = _x + (W - gridW) / 2f, top = _y + 176f;
                for (int i = 0; i < _apps.Count; i++)
                {
                    float tx = left + (i % Cols) * (Tile + Gap), ty = top + (i / Cols) * (Tile + 22f);
                    bool sel = i == _sel;
                    _tileBg[i].Position = new PointF(tx, ty);
                    _tileBg[i].Color = sel ? Lighten(_apps[i].Color) : _apps[i].Color;
                    _tileShine[i].Position = new PointF(tx, ty);
                    _tileIcon[i].Position = new PointF(tx + Tile / 2, ty + 10);
                    _tileIcon[i].Caption = Abbrev(_apps[i].Title);
                    _tileLabel[i].Position = new PointF(tx + Tile / 2, ty + Tile + 4);
                    _tileLabel[i].Caption = Fit(_apps[i].Title, 10);
                    _tileLabel[i].Color = sel ? Color.FromArgb(255, 255, 220, 90) : Color.White;
                    string count = _apps[i].Id == "msg" && unread > 0 ? (unread > 9 ? "9+" : unread.ToString()) : "";
                    _tileCount[i].Caption = count;
                    _tileDot[i].Position = new PointF(tx + Tile - 9, ty - 5);
                    _tileCount[i].Position = new PointF(tx + Tile - 2, ty - 5);
                    if (sel)
                    {
                        _outline[0].Position = new PointF(tx - 3, ty - 3); _outline[0].Size = new SizeF(Tile + 6, 2);
                        _outline[1].Position = new PointF(tx - 3, ty + Tile + 1); _outline[1].Size = new SizeF(Tile + 6, 2);
                        _outline[2].Position = new PointF(tx - 3, ty - 3); _outline[2].Size = new SizeF(2, Tile + 6);
                        _outline[3].Position = new PointF(tx + Tile + 1, ty - 3); _outline[3].Size = new SizeF(2, Tile + 6);
                    }
                }
                _hint.Caption = "Mui ten: chon   Enter: mo   F2: cat";
            }
            else
            {
                _header.Color = _current.Color;
                _headerText.Caption = _current.Title;
                _rowAccent.Color = Lighten(_current.Color);
                _empty.Caption = "(Trong)";
                for (int r = 0; r < VisibleRows; r++)
                {
                    int idx = _scroll + r;
                    if (idx >= _items.Count) break;
                    var it = _items[idx];
                    string title = it.Item1 ?? "";
                    bool section = title.StartsWith("---");
                    _rowSection[r] = section;
                    float y = RowY(r);
                    _rowBg[r].Position = new PointF(_x + 8, y);
                    _rowBg[r].Color = idx == _sel ? Color.FromArgb(150, 0, 0, 0) : Color.FromArgb(80, 0, 0, 0);
                    if (section)
                    {
                        _rowTitle[r].Position = new PointF(_x + 14, y + 16);
                        _rowTitle[r].Caption = "~c~" + title.Trim('-', ' ').ToUpperInvariant();
                        _rowTitle[r].Scale = 0.26f;
                        _rowSub[r].Caption = "";
                        _rowArrow[r].Caption = "";
                        continue;
                    }
                    _rowTitle[r].Scale = 0.3f;
                    _rowTitle[r].Position = new PointF(_x + 18, y + 3);
                    _rowTitle[r].Caption = Fit(title, 28);
                    _rowSub[r].Position = new PointF(_x + 18, y + 21);
                    _rowSub[r].Caption = Fit(it.Item2 ?? "", 40);
                    _rowArrow[r].Position = new PointF(_x + W - 16, y + 10);
                    _rowArrow[r].Caption = it.Item3 != null ? ">" : "";
                }
                if (_items.Count > VisibleRows)
                {
                    float track = VisibleRows * Row;
                    float thumb = Math.Max(16f, track * VisibleRows / _items.Count);
                    float pos = (track - thumb) * _scroll / Math.Max(1, _items.Count - VisibleRows);
                    _scrollThumb.Position = new PointF(_x + W - 5, RowY(0) + pos);
                    _scrollThumb.Size = new SizeF(2, thumb);
                }
                _hint.Caption = (_items.Count > VisibleRows ? $"{_sel + 1}/{_items.Count}    " : "") + "Enter: chon   Backspace: quay lai";
            }
        }

        private static Color Lighten(Color c) => Color.FromArgb(255, Math.Min(255, c.R + 45), Math.Min(255, c.G + 45), Math.Min(255, c.B + 45));

        private static string Abbrev(string title)
        {
            string[] w = title.Split(' ');
            return w.Length >= 2 ? (w[0].Substring(0, 1) + w[1].Substring(0, 1)).ToUpper() : title.Substring(0, Math.Min(2, title.Length)).ToUpper();
        }

        private static string Fit(string s, int max) => s.Length <= max ? s : s.Substring(0, max - 2) + "..";

        // ------------------------------------------------------------------ ứng dụng có sẵn

        private List<Tuple<string, string, Action>> InboxItems()
        {
            var list = new List<Tuple<string, string, Action>>();
            foreach (var m in ModBus.PhoneInbox)
            {
                int mins = Math.Max(0, (Game.GameTime - m.Item1) / 60000);
                list.Add(I(m.Item2, $"{(mins == 0 ? "vua xong" : mins + " phut truoc")}: {m.Item3}", () => GTA.UI.Notification.Show($"~b~{m.Item2}:~s~ {m.Item3}")));
            }
            return list;
        }

        private List<Tuple<string, string, Action>> TaxiItems() => new List<Tuple<string, string, Action>>
        {
            I("Goi taxi", _taxiState == TaxiState.None ? "Taxi toi don. Dat waypoint de chon diem den." : "Taxi dang hoat dong", () => { ClosePhone(); CallTaxi(); }),
            I("Huy taxi", "", () => { EndTaxi(false); GTA.UI.Notification.Show("Da huy taxi."); }),
            I("Gia cuoc", $"${_taxiBaseFare:0} + ${_taxiPerKm:0}/km"),
        };

        private List<Tuple<string, string, Action>> CrewItems() => new List<Tuple<string, string, Action>>
        {
            I($"Goi dong bon (${_crewCost})", $"Dang co {_crew.Count}/{_maxCrew}", () => { ClosePhone(); CallCrew(); }),
            I("Giai tan dong bon", "", DismissCrew),
        };

        private List<Tuple<string, string, Action>> CarItems() => new List<Tuple<string, string, Action>>
        {
            I("Goi xe ca nhan", "Dua chiec xe ban vua di toi gan va sua lai", () => { ClosePhone(); DeliverLastVehicle(); }),
        };

        private List<Tuple<string, string, Action>> WorkItems() => new List<Tuple<string, string, Action>>
        {
            I("Nhan viec giao hang", _jobActive ? "Dang co viec" : "Giao goi hang co gioi han thoi gian", () => { ClosePhone(); StartJob(); }),
            I("Huy viec dang lam", "", () => EndJob("~o~Da huy viec.")),
        };

        private bool _storeMapOn;

        private List<Tuple<string, string, Action>> MapItems() => new List<Tuple<string, string, Action>>
        {
            I(_storeMapOn ? "An ban do cua hang" : "Hien ban do cua hang", "Cua hang 24/7, LTD, Rob's Liquor", () => { _storeMapOn = !_storeMapOn; ToggleStoreMap(_storeMapOn); }),
        };

        private List<Tuple<string, string, Action>> BankItems()
        {
            int? bank = ModBus.BankBalance;
            return new List<Tuple<string, string, Action>>
            {
                I("Tien mat", $"${Game.Player.Money:N0}"),
                I("Tai khoan ngan hang", bank.HasValue ? $"${bank.Value:N0}" : "Can cai mod Economy"),
            };
        }

        private List<Tuple<string, string, Action>> SettingsItems() => new List<Tuple<string, string, Action>>
        {
            I("Doi hinh nen", $"Mau {_wallpaper + 1}/{Wallpapers.Length}", () =>
            {
                _wallpaper = (_wallpaper + 1) % Wallpapers.Length;
                Settings.SetValue("Phone", "Wallpaper", _wallpaper);
                Settings.Save();
                _dirty = true;
            }),
            I("Phim mo dien thoai", _phoneKey.ToString()),
        };
    }
}
