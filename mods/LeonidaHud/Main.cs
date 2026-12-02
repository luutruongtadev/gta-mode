using System;
using System.Drawing;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace LeonidaHud
{
    /// <summary>
    /// LeonidaHud - giao diện phong cách GTA 6 (code và icon tự làm, không dùng của mod khác).
    ///  - Radar: khung viền gọn + lớp phủ màu pastel (mặc định tắt, dùng texture game).
    ///  - Sao truy nã: quầng đỏ nhấp nháy khi bị đuổi, sao trắng nhấp nháy khi đang trốn; icon nhận diện (mặt, xe, trang phục, vũ khí).
    ///  - Súng + đạn. Vòng đổi súng (giữ TAB) có icon theo nhóm. Vòng radio (giữ Q trong xe).
    ///  - Banner rẽ khi lái. Nhắc lên xe ở cửa tài xế.
    ///  - Thông báo giao dịch BuckUp (Economy) kiểu GTA 6.
    /// Tiền, thẻ xe, tên đường dùng HUD gốc của game (mod không vẽ). Không tạo NPC. Ẩn phần HUD gốc trùng chức năng.
    /// </summary>
    public partial class Main : Script
    {
        private const string ModName = "LeonidaHud";

        private readonly Keys _toggleKey;
        private readonly bool _hideVanilla, _imperial;
        private readonly Color _accent, _text = Color.FromArgb(245, 250, 248, 255), _dim = Color.FromArgb(175, 215, 210, 230);
        private readonly bool _modWanted, _modStatus, _modWeapon, _modRadar, _modNav, _modWheel, _modRadio, _modPrompt, _modBuck, _modBuckBalance;

        // Radar
        private readonly bool _radarFilter, _radarFrame, _showFrame;
        private readonly Color _radarColor;
        private readonly float _radarOffX, _radarOffY, _radarW, _radarH;
        private float _rLeft, _rTop, _rWidth, _rHeight; // vùng radar (0..1), tính lại mỗi frame theo vùng an toàn

        private readonly float _navShowWithin;
        private bool _visible = true;
        private int _now;

        public Main()
        {
            Icons.Init(BaseDirectory);
            _toggleKey = Settings.GetValue("Keys", "Toggle", Keys.Delete);

            Draw.Scale = Settings.GetValue("General", "UIScale", 1f);
            Draw.Budget = Settings.GetValue("General", "DrawBudget", 700);
            _imperial = Settings.GetValue("General", "Units", "metric").Equals("imperial", StringComparison.OrdinalIgnoreCase);
            _hideVanilla = Settings.GetValue("General", "HideVanilla", true);
            _accent = Color.FromArgb(255, Clamp255(Settings.GetValue("General", "AccentR", 255)),
                Clamp255(Settings.GetValue("General", "AccentG", 105)), Clamp255(Settings.GetValue("General", "AccentB", 180)));

            _modWanted = Settings.GetValue("Modules", "Wanted", true);
            _modStatus = Settings.GetValue("Modules", "StatusIcons", true);
            _modWeapon = Settings.GetValue("Modules", "Ammunition", true);
            _modRadar = Settings.GetValue("Modules", "Radar", false);
            _modNav = Settings.GetValue("Modules", "Navigation", true);
            _modWheel = Settings.GetValue("Modules", "WeaponWheel", true);
            _modRadio = Settings.GetValue("Modules", "Radio", true);
            _modPrompt = Settings.GetValue("Modules", "EnterPrompt", true);
            _modBuck = Settings.GetValue("Modules", "BuckUpToast", true);
            _modBuckBalance = Settings.GetValue("Modules", "BuckUpBalance", true);
            _navShowWithin = Math.Max(30f, Math.Min(1000f, Settings.GetValue("Navigation", "ShowWithin", 150f)));

            _radarFilter = Settings.GetValue("Radar", "Filter", false);
            _radarFrame = Settings.GetValue("Radar", "Frame", false);
            _radarColor = Color.FromArgb(
                Clamp255(Settings.GetValue("Radar", "FilterAlpha", 70)),
                Clamp255(Settings.GetValue("Radar", "FilterR", 255)),
                Clamp255(Settings.GetValue("Radar", "FilterG", 170)),
                Clamp255(Settings.GetValue("Radar", "FilterB", 215)));
            _radarOffX = Settings.GetValue("Radar", "OffsetX", 0f) / 1920f;
            _radarOffY = Settings.GetValue("Radar", "OffsetY", 0f) / 1080f;
            _radarW = Settings.GetValue("Radar", "Width", 0f) / 1920f;
            _radarH = Settings.GetValue("Radar", "Height", 0f) / 1080f;
            _showFrame = Settings.GetValue("Radar", "ShowBoundingBox", false);

            InitWheels();
            SetBuckFlag();
            DetectConflicts();

            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(ModName, OnKeyDown);
            Aborted += (s, e) => { ModBus.SetFlag("LeonidaHud.BuckToast", false); ModBus.SetFlag("LeonidaHud.BuckBalance", false); CloseWheels(); Function.Call(Hash.SET_TIME_SCALE, 1f); };
        }

        /// <summary>
        /// Mod HUD khác cùng giữ phím TAB / Q (vd. ViceInterface) -> hai vòng chọn tranh nhau, game kẹt chậm thời gian.
        /// Phát hiện thì tắt vòng súng / radio của mod này và báo người chơi.
        /// </summary>
        private void DetectConflicts()
        {
            for (int i = 0; i < ConflictDlls.Length; i++)
            {
                string path = System.IO.Path.Combine(BaseDirectory, ConflictDlls[i]);
                if (!System.IO.File.Exists(path)) continue;
                _wheelBroken = true;
                Notification.Show("~y~LeonidaHud:~s~ phat hien " + ConflictDlls[i] + " - tat vong sung / radio cua LeonidaHud de tranh xung dot. Nen go mod do.");
                return;
            }
        }

        private static readonly string[] ConflictDlls = { "ViceInterface.dll" };

        private static int Clamp255(int v) => v < 0 ? 0 : v > 255 ? 255 : v;

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _toggleKey) return;
            _visible = !_visible;
            SetBuckFlag();
            Notification.Show(_visible ? "LeonidaHud: ~g~bat" : "LeonidaHud: ~r~tat (dung HUD goc)");
        }

        private void OnTick(object sender, EventArgs e)
        {
            _now = Game.GameTime;
            Ped me = Game.Player.Character;
            if (me == null || !me.Exists()) return;
            EnsureNormalTime();
            PollBuckUp();

            bool hidden = !_visible
                || Function.Call<bool>(Hash.IS_PAUSE_MENU_ACTIVE)
                || Function.Call<bool>(Hash.IS_HUD_HIDDEN)
                || Function.Call<bool>(Hash.IS_CUTSCENE_ACTIVE)
                || Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS)
                || Cutscene.IsPlaying;
            if (hidden) { CloseWheels(); return; }

            Draw.BeginFrame();
            ComputeRadar();
            if (_hideVanilla) HideVanilla();

            if (UpdateWheelsSafe(me)) return; // vòng chọn đang mở: chỉ vẽ vòng

            if (_modRadar) DrawRadar();
            float right = 1f - SafeMargin() - Draw.W(0.012f);
            float y = SafeMargin() + 0.02f;
            if (_modWanted) DrawWanted(me, right, y);
            if (_modWeapon) DrawWeapon(me, right);
            if (_modBuckBalance) DrawBuckBalance(right);
            if (_modBuck) DrawToasts();

            float stack = _rTop - 0.012f; // các thẻ xếp chồng phía trên radar
            Vehicle veh = me.CurrentVehicle;
            bool driving = veh != null && veh.Exists() && veh.Driver == me;
            if (_modNav && driving) DrawNavigation(me, stack);
            if (_modPrompt && veh == null) DrawEnterPrompt(me);
        }

        private float SafeMargin() => 0.5f * Math.Abs(Function.Call<float>(Hash.GET_SAFE_ZONE_SIZE) - 1f);

        private void HideVanilla()
        {
            if (_modWanted) Hud.HideComponentThisFrame(HudComponent.WantedStars);
            if (_modBuckBalance && ModBus.BankBalance.HasValue)
            {
                // Có số dư BuckUp thì ẩn tiền mặt HUD gốc để không chồng lên nhau
                Hud.HideComponentThisFrame(HudComponent.Cash);
                Hud.HideComponentThisFrame(HudComponent.CashChange);
            }
            if (_modWeapon) Hud.HideComponentThisFrame(HudComponent.WeaponIcon);
        }

        /// <summary>
        /// Vị trí radar mặc định: rộng 1/(4·tỉ lệ màn hình), cao 1/5.674, cách mép theo vùng an toàn (Cài đặt → Hiển thị).
        /// Căn lại bằng [Radar] OffsetX/OffsetY/Width/Height (pixel ở 1080p), bật ShowBoundingBox để thấy khung.
        /// </summary>
        private void ComputeRadar()
        {
            float margin = SafeMargin();
            _rWidth = _radarW > 0f ? _radarW : 1f / (4f * Draw.Aspect);
            _rHeight = _radarH > 0f ? _radarH : 1f / 5.674f;
            _rLeft = margin + _radarOffX;
            _rTop = 1f - margin - _rHeight + _radarOffY;
        }

        private void DrawRadar()
        {
            if (Function.Call<bool>(Hash.IS_RADAR_HIDDEN)) return;
            if (_radarFilter) Draw.Box(_rLeft, _rTop, _rWidth, _rHeight, _radarColor);
            if (_radarFrame || _showFrame)
            {
                Color f = _showFrame ? Color.FromArgb(255, 0, 255, 0) : Color.FromArgb(200, 255, 255, 255);
                const float t = 0.002f;
                float tw = Draw.W(t);
                Draw.Box(_rLeft - tw, _rTop - t, _rWidth + tw * 2f, t, f);
                Draw.Box(_rLeft - tw, _rTop + _rHeight, _rWidth + tw * 2f, t, f);
                Draw.Box(_rLeft - tw, _rTop, tw, _rHeight, f);
                Draw.Box(_rLeft + _rWidth, _rTop, tw, _rHeight, f);
            }
        }

        /// <summary>Thẻ nền tối bán trong suốt + vạch màu nhấn bên trái.</summary>
        private void Card(float left, float top, float w, float h, int alpha)
        {
            Draw.Box(left, top, w, h, Color.FromArgb(165 * alpha / 255, 14, 10, 24));
            Draw.Box(left, top, Draw.W(0.0035f), h, Draw.Fade(_accent, alpha));
        }
    }
}
