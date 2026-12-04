using System.Drawing;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace VehicleTheft
{
    /// <summary>
    /// "Nút phụ" trong xưởng độ xe THẬT của game (Los Santos Customs), không sửa file nào của game:
    ///  - Mod nhận ra bạn đang ở menu độ xe gốc (script "carmod_shell" đang chạy + camera của xưởng đang bật + đang ngồi trong xe).
    ///  - Góc trên màn hình hiện "K: Dang ky / Ban xe". Bấm K: mod ĐÓNG menu gốc (dừng script xưởng của game trong phiên chơi,
    ///    trả lại camera / HUD / điều khiển), rồi mở menu của mod ngay tại chỗ: màu sơn, gỡ định vị, đăng ký, đổi biển, bán xe.
    ///  - Rời menu mod: xe được đưa ra đường trước xưởng. Muốn độ xe tiếp thì chạy vào lại, game tự mở menu gốc.
    ///  - Script xưởng của game chỉ bị dừng khi bạn bấm K; game tự chạy lại nó khi bạn vào xưởng lần sau.
    /// Chưa test trong game: nếu dừng script gốc gây lỗi (kẹt camera / kẹt cửa) thì tắt bằng [Registry] LsCustomsButton=false.
    /// </summary>
    public partial class Main
    {
        private const string LscScript = "carmod_shell";
        private bool _lscOn;
        private Keys _lscKey = Keys.K;
        private int _lscHash, _lscPressedAt = -100000, _nextLscCheck;
        private bool _lscActive;
        private TextElement _lscHint;

        private void InitLscHook()
        {
            _lscOn = Settings.GetValue("Registry", "LsCustomsButton", true);
            _lscKey = Settings.GetValue("Registry", "LsCustomsKey", Keys.K);
            _lscHash = Game.GenerateHash(LscScript);
            _lscHint = new TextElement("~b~" + _lscKey + "~s~: Dang ky / Ban xe / Go dinh vi (mod)", new PointF(GTA.UI.Screen.Width / 2f, 40f), 0.42f,
                Color.White, GTA.UI.Font.ChaletLondon, Alignment.Center) { Outline = true, Shadow = true };
        }

        private bool LscScriptRunning() =>
            Function.Call<int>(Hash.GET_NUMBER_OF_THREADS_RUNNING_THE_SCRIPT_WITH_THIS_HASH, _lscHash) > 0;

        /// <summary>Trả về true nếu đang ở menu độ xe gốc (đã xử lý xong frame này).</summary>
        private bool TickLscHook(Ped player, int now)
        {
            if (!_lscOn) return false;
            if (now >= _nextLscCheck)
            {
                _nextLscCheck = now + 250;
                Vehicle v = player.CurrentVehicle;
                _lscActive = v != null && v.Driver == player && LscScriptRunning()
                             && Function.Call<int>(Hash.GET_RENDERING_CAM) != -1; // camera của menu xưởng đang bật
            }
            if (!_lscActive) return false;

            _lscHint.Draw();
            if (now - _lscPressedAt < 400)
            {
                _lscPressedAt = -100000;
                BeginLscSession(player, player.CurrentVehicle);
            }
            return true;
        }

        /// <summary>Đóng menu gốc (dừng script xưởng), dọn camera / HUD / điều khiển game để lại.</summary>
        private void SuppressLscScript()
        {
            if (!LscScriptRunning()) return;
            Function.Call(Hash.TERMINATE_ALL_SCRIPTS_WITH_THIS_NAME, LscScript);
            Function.Call(Hash.RENDER_SCRIPT_CAMS, false, false, 0, true, false, 0);
            if (_gCam != null && _gCam.Exists()) World.RenderingCamera = _gCam; // giữ camera của mod nếu đang mở menu mod
            Function.Call(Hash.SET_PLAYER_CONTROL, Game.Player, true, 0);
            Function.Call(Hash.DISPLAY_RADAR, true);
            Function.Call(Hash.DISPLAY_HUD, true);
        }

        private void BeginLscSession(Ped player, Vehicle v)
        {
            if (!ModUtil.IsAlive(v)) return;
            // Kiểm tra trước khi đóng menu gốc: không nhận thì để nguyên menu của game
            string why = ShopRefusal(player, v);
            if (why != null) { Notification.Show("~o~Khong dang ky / ban duoc:~s~ " + why + "."); return; }
            FadeOut();
            SuppressLscScript();

            // Điểm ra: đường gần xưởng nhất (xe sẽ ra đây khi rời menu mod)
            Vector3 exit = v.Position + v.ForwardVector * 12f;
            float exitHeading = v.Heading;
            if (ModUtil.TryGetRoadNode(v.Position, out Vector3 node, out float h) && node.DistanceTo(v.Position) < 120f)
            {
                exit = node;
                exitHeading = h;
            }
            var shop = new Shop
            {
                Name = "Dang ky / Ban xe",
                Pos = v.Position,
                Heading = v.Heading,
                HasExit = true,
                Exit = exit,
                ExitHeading = exitHeading,
            };
            _gShop = shop;
            _gCar = v;
            _gEntry = EntryOf(v);
            _gSt = _gEntry == null ? Decide(v) : null;
            _gLeaving = false;
            OutputArgument a = new OutputArgument(), b = new OutputArgument();
            Function.Call(Hash.GET_VEHICLE_COLOURS, v, a, b);
            _origP = a.GetResult<int>();
            _origS = b.GetResult<int>();
            _paintP = _paintS = 0;

            v.Velocity = Vector3.Zero;
            v.IsPositionFrozen = true;
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, false, true, true);
            Vector3 camPos = v.Position + v.ForwardVector * 4.5f + v.RightVector * 2.2f + new Vector3(0f, 0f, 1.2f);
            _gCam = World.CreateCamera(camPos, Vector3.Zero, 55f);
            _gCam.PointAt(v);
            World.RenderingCamera = _gCam;

            _gState = GState.Menu;
            BuildGarageMenu();
            FadeIn();
        }
    }
}
