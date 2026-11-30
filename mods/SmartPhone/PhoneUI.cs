using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using GTA;
using GTA.UI;
using GtaMods.Shared;

namespace SmartPhone
{
    /// <summary>
    /// Điện thoại tự vẽ (F2): thanh trạng thái, lưới ứng dụng, màn hình danh sách, hộp thư.
    /// Ứng dụng có sẵn + ứng dụng do mod khác đăng ký qua ModBus.RegisterPhoneApp (Grab, Mạng xã hội, Phi vụ, Kinh doanh...).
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
        private const float W = 250f, H = 470f, Pad = 14f, Tile = 62f, Gap = 14f, Row = 44f;
        private const int Cols = 3, VisibleRows = 8, MaxTiles = 15;

        private static readonly Color[] Wallpapers =
        {
            Color.FromArgb(255, 18, 32, 58), Color.FromArgb(255, 44, 18, 58), Color.FromArgb(255, 14, 52, 40),
            Color.FromArgb(255, 60, 30, 18), Color.FromArgb(255, 25, 25, 28),
        };

        private bool _open;
        private App _current;                  // null = màn hình chính
        private int _sel, _scroll, _seenInbox, _wallpaper;
        private readonly List<App> _apps = new List<App>();
        private List<Tuple<string, string, Action>> _items = new List<Tuple<string, string, Action>>();
        private bool _dirty = true;
        private float _x, _y;

        // Phần tử vẽ dựng sẵn
        private ContainerElement _frame, _screen, _status, _header, _homeBar, _rowHighlight;
        private TextElement _clock, _badge, _headerText, _hint, _empty;
        private readonly ContainerElement[] _tileBg = new ContainerElement[MaxTiles], _tileSel = new ContainerElement[MaxTiles];
        private readonly TextElement[] _tileIcon = new TextElement[MaxTiles], _tileLabel = new TextElement[MaxTiles];
        private readonly TextElement[] _rowTitle = new TextElement[VisibleRows], _rowSub = new TextElement[VisibleRows];
        private int _nextClock;

        private void InitPhone()
        {
            _wallpaper = Math.Max(0, Math.Min(Wallpapers.Length - 1, Settings.GetValue("Phone", "Wallpaper", 0)));
            _x = GTA.UI.Screen.Width - W - 40f;
            _y = GTA.UI.Screen.Height - H - 30f;

            _frame = new ContainerElement(new PointF(_x - 8, _y - 8), new SizeF(W + 16, H + 16), Color.FromArgb(255, 12, 12, 14));
            _screen = new ContainerElement(new PointF(_x, _y), new SizeF(W, H), Wallpapers[_wallpaper]);
            _status = new ContainerElement(new PointF(_x, _y), new SizeF(W, 24), Color.FromArgb(120, 0, 0, 0));
            _header = new ContainerElement(new PointF(_x, _y + 24), new SizeF(W, 36), Color.Gray);
            _homeBar = new ContainerElement(new PointF(_x + W / 2 - 40, _y + H - 12), new SizeF(80, 4), Color.FromArgb(200, 255, 255, 255));
            _rowHighlight = new ContainerElement(new PointF(_x, 0), new SizeF(W, Row), Color.FromArgb(70, 255, 255, 255));
            _clock = Text(new PointF(_x + 10, _y + 3), 0.3f, Alignment.Left);
            _badge = Text(new PointF(_x + W - 10, _y + 3), 0.3f, Alignment.Right);
            _headerText = Text(new PointF(_x + 12, _y + 30), 0.42f, Alignment.Left);
            _hint = Text(new PointF(_x + W / 2, _y + H - 34), 0.24f, Alignment.Center);
            _hint.Color = Color.FromArgb(200, 220, 220, 220);
            _empty = Text(new PointF(_x + W / 2, _y + 140), 0.3f, Alignment.Center);

            for (int i = 0; i < MaxTiles; i++)
            {
                _tileSel[i] = new ContainerElement(PointF.Empty, new SizeF(Tile + 6, Tile + 6), Color.White);
                _tileBg[i] = new ContainerElement(PointF.Empty, new SizeF(Tile, Tile), Color.Gray);
                _tileIcon[i] = Text(PointF.Empty, 0.55f, Alignment.Center);
                _tileLabel[i] = Text(PointF.Empty, 0.24f, Alignment.Center);
            }
            for (int i = 0; i < VisibleRows; i++)
            {
                _rowTitle[i] = Text(PointF.Empty, 0.3f, Alignment.Left);
                _rowSub[i] = Text(PointF.Empty, 0.24f, Alignment.Left);
                _rowSub[i].Color = Color.FromArgb(210, 200, 200, 200);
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

            // Ứng dụng của mod khác (Grab, Mạng xã hội, Phi vụ, Kinh doanh, Ngân hàng, Thú cưng...)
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
        }

        private void ClosePhone()
        {
            _open = false;
            PutAway();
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
                        act();
                        if (_open && _current != null) RefreshItems();
                    }
                    break;
                default: return;
            }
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
            _status.Draw();
            _clock.Draw();
            _badge.Draw();

            if (_current == null)
            {
                for (int i = 0; i < _apps.Count; i++)
                {
                    if (i == _sel) _tileSel[i].Draw();
                    _tileBg[i].Draw();
                    _tileIcon[i].Draw();
                    _tileLabel[i].Draw();
                }
            }
            else
            {
                _header.Draw();
                _headerText.Draw();
                if (_items.Count == 0) _empty.Draw();
                for (int r = 0; r < VisibleRows; r++)
                {
                    int idx = _scroll + r;
                    if (idx >= _items.Count) break;
                    if (idx == _sel) { _rowHighlight.Position = new PointF(_x, RowY(r) - 3); _rowHighlight.Draw(); }
                    _rowTitle[r].Draw();
                    _rowSub[r].Draw();
                }
            }
            _hint.Draw();
            _homeBar.Draw();
        }

        private float RowY(int r) => _y + 64 + r * Row;

        /// <summary>Cập nhật vị trí / chữ khi nội dung đổi (không phải mỗi frame).</summary>
        private void Layout()
        {
            _dirty = false;
            _screen.Color = Wallpapers[_wallpaper];
            TimeSpan t = World.CurrentTimeOfDay;
            _clock.Caption = $"{t.Hours:00}:{t.Minutes:00}";
            int unread = Math.Max(0, ModBus.PhoneInbox.Count - _seenInbox);
            _badge.Caption = unread > 0 ? $"~g~{unread} tin moi" : $"${Game.Player.Money:N0}";

            if (_current == null)
            {
                float gridW = Cols * Tile + (Cols - 1) * Gap;
                float left = _x + (W - gridW) / 2f, top = _y + 44f;
                for (int i = 0; i < _apps.Count; i++)
                {
                    float tx = left + (i % Cols) * (Tile + Gap), ty = top + (i / Cols) * (Tile + Gap + 16f);
                    _tileSel[i].Position = new PointF(tx - 3, ty - 3);
                    _tileBg[i].Position = new PointF(tx, ty);
                    _tileBg[i].Color = _apps[i].Color;
                    _tileIcon[i].Position = new PointF(tx + Tile / 2, ty + 14);
                    _tileIcon[i].Caption = Abbrev(_apps[i].Title);
                    _tileLabel[i].Position = new PointF(tx + Tile / 2, ty + Tile + 1);
                    _tileLabel[i].Caption = _apps[i].Title;
                }
                _hint.Caption = "Mui ten: chon  ·  Enter: mo  ·  F2: cat";
            }
            else
            {
                _header.Color = _current.Color;
                _headerText.Caption = _current.Title;
                _empty.Caption = "(Trong)";
                for (int r = 0; r < VisibleRows; r++)
                {
                    int idx = _scroll + r;
                    if (idx >= _items.Count) break;
                    _rowTitle[r].Position = new PointF(_x + 12, RowY(r));
                    _rowTitle[r].Caption = Fit(_items[idx].Item1, 30);
                    _rowSub[r].Position = new PointF(_x + 12, RowY(r) + 19);
                    _rowSub[r].Caption = Fit(_items[idx].Item2 ?? "", 42);
                }
                _hint.Caption = (_items.Count > VisibleRows ? $"{_sel + 1}/{_items.Count}  ·  " : "") + "Enter: chon  ·  Backspace: quay lai";
            }
        }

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
