using System;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace Social
{
    /// <summary>
    /// Nổi tiếng ngoài đời thật:
    ///  - Từ 2.000 người theo dõi: thỉnh thoảng có fan nhận ra bạn, đi tới chào, xin chụp ảnh (E) -> đèn flash,
    ///    tiếng chụp, fan đăng ảnh "gặp idol" lên MXH, bạn thêm người theo dõi.
    ///  - Tai tiếng từ 50 (clip phạm tội lộ mặt) mà không đeo mặt nạ: người lạ nhận ra bạn, đứng xa rút điện thoại
    ///    GỌI CẢNH SÁT (10 giây). Chĩa súng dọa thì họ bỏ chạy; để yên thì cảnh sát được báo vị trí.
    /// Mượn NPC có sẵn, mỗi lần tối đa 1 người.
    /// </summary>
    public partial class Main
    {
        private enum FanState { Approach, Waiting, Selfie, Calling }

        private Ped _fan;
        private bool _fanSnitch;
        private FanState _fanState;
        private int _fanUntil, _nextFanCheck, _nextFanLogic, _flashUntil;

        private void MaybeFan()
        {
            if (_fan != null || Game.GameTime < _nextFanCheck) return;
            _nextFanCheck = Game.GameTime + 30000;
            Ped player = Game.Player.Character;
            if (player.IsInVehicle() || Game.Player.WantedLevel > 0 || player.IsInCombat || _recording || _live || ModUtil.IsOnMission()) return;

            bool masked = ModUtil.PlayerMasked();
            bool snitch = _rng.NextDouble() < FanRules.SnitchChance(_infamy, masked);
            if (!snitch && (masked || _rng.NextDouble() >= FanRules.FanChance(_followers))) return;

            foreach (Ped p in SharedScan.Peds(35f))
            {
                if (!Borrowable(p, player, snitch ? 12f : 8f, 35f) || !ModUtil.CanSee(p, player)) continue;
                _fan = p;
                _fanSnitch = snitch;
                p.IsPersistent = true;
                p.BlockPermanentEvents = true;
                p.Task.ClearAll();
                if (snitch)
                {
                    _fanState = FanState.Calling;
                    _fanUntil = Game.GameTime + 10000;
                    p.Task.StartScenario("WORLD_HUMAN_STAND_MOBILE", (player.Position - p.Position).ToHeading());
                    ModUtil.Speak(p, "GENERIC_SHOCKED_HIGH");
                    Notification.Show("~o~Co nguoi nhan ra ban tu clip tren MXH~s~ va dang goi canh sat! Chia sung de ho so ma bo chay, hoac chuon nhanh.");
                }
                else
                {
                    _fanState = FanState.Approach;
                    _fanUntil = Game.GameTime + 20000;
                    Function.Call(Hash.TASK_GO_TO_ENTITY, p, player, -1, 1.6f, 1.6f, 0f, 0);
                }
                return;
            }
        }

        private void UpdateFan()
        {
            Ped player = Game.Player.Character;
            if (!ModUtil.IsAlive(_fan)) { ReleaseFan(false); return; }
            float d = _fan.Position.DistanceTo(player.Position);

            if (_fanState == FanState.Waiting && d < 2.6f && !player.IsInVehicle())
            {
                ModUtil.HelpText("~INPUT_CONTEXT~ Chup anh cung fan");
                if (Game.IsControlJustPressed(GTA.Control.Context)) TakeSelfie();
            }

            if (!ModUtil.Every(ref _nextFanLogic, 250)) return;
            PublishHints();

            if (_fanSnitch)
            {
                Entity aimed = PlayerArmed(player) ? Game.Player.TargetedEntity : null;
                if (aimed != null && aimed.Handle == _fan.Handle)
                {
                    ModUtil.Speak(_fan, "GENERIC_FRIGHTENED_HIGH");
                    _fan.BlockPermanentEvents = false;
                    _fan.Task.ReactAndFlee(player);
                    Notification.Show("~g~Nguoi do so qua cup may bo chay.~s~");
                    ReleaseFan(false);
                    return;
                }
                if (d > 120f) { ReleaseFan(true); return; }
                if (Game.GameTime >= _fanUntil)
                {
                    ModBus.ReportCrime("Nguoi dan nhan ra toi pham tren MXH", 1, player.Position, true);
                    Notification.Show("~r~Canh sat da nhan tin bao~s~ - ho biet ban dang o day.");
                    ReleaseFan(true);
                }
                return;
            }

            if (d > 60f || player.IsInVehicle() || Game.Player.WantedLevel > 0) { ReleaseFan(true); return; }
            switch (_fanState)
            {
                case FanState.Approach:
                    if (d < 2.2f)
                    {
                        _fanState = FanState.Waiting;
                        _fanUntil = Game.GameTime + 15000;
                        _fan.Task.ClearAll();
                        _fan.Task.LookAt(player, 15000);
                        _fan.Heading = (player.Position - _fan.Position).ToHeading();
                        ModUtil.Speak(_fan, "GENERIC_HI");
                        Notification.Show($"~p~Fan:~s~ \"Ban la @{MyHandle} tren MXH dung khong? Chup chung mot tam nhe!\"");
                    }
                    else if (Game.GameTime >= _fanUntil) ReleaseFan(true);
                    break;
                case FanState.Waiting:
                    if (Game.GameTime >= _fanUntil) { ModUtil.Speak(_fan, "GENERIC_BYE"); ReleaseFan(true); }
                    break;
                case FanState.Selfie:
                    if (Game.GameTime >= _fanUntil) FinishSelfie();
                    break;
            }
        }

        /// <summary>Đèn flash điện thoại khi chụp ảnh (vẽ vài frame).</summary>
        private void DrawFlash()
        {
            Ped player = Game.Player.Character;
            Vector3 f = player.Position + player.ForwardVector * 1.2f + new Vector3(0, 0, 1.2f);
            Function.Call(Hash.DRAW_LIGHT_WITH_RANGE, f.X, f.Y, f.Z, 255, 255, 255, 6f, 30f);
        }

        private void TakeSelfie()
        {
            Ped player = Game.Player.Character;
            _fanState = FanState.Selfie;
            _fanUntil = Game.GameTime + 3000;
            player.Heading = (_fan.Position - player.Position).ToHeading();
            _fan.Task.ClearAll();
            _fan.Task.StartScenario("WORLD_HUMAN_TOURIST_MOBILE", (player.Position - _fan.Position).ToHeading());
            if (ModUtil.RequestAnimDict("mp_player_int_upperpeace_sign", 300))
                player.Task.PlayAnimation("mp_player_int_upperpeace_sign", "mp_player_int_peace_sign", 4f, 2500, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
        }

        private void FinishSelfie()
        {
            EnsureCharacter();
            _flashUntil = Game.GameTime + 180;
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Camera_Shoot", "Phone_Soundset_Franklin", true);
            long gain = FanRules.SelfieFollowers(_followers, _rng);
            _followers += gain;
            Vector3 at = Game.Player.Character.Position;
            AddPost(new Post { Author = Handles[_rng.Next(Handles.Length)], Text = $"Gap @{MyHandle} ngoai doi o {Zone()}, than thien ghe!!", Kind = PostKind.Ambient,
                               Intensity = 1, X = at.X, Y = at.Y, Z = at.Z, Likes = 5 });
            Save();
            ModUtil.Speak(_fan, "GENERIC_THANKS");
            Notification.Show($"~p~Fan~s~ dang anh chup chung len MXH: +{gain} nguoi theo doi.");
            ReleaseFan(true);
        }

        private void ReleaseFan(bool wander)
        {
            if (_fan != null && _fan.Exists())
            {
                _fan.BlockPermanentEvents = false;
                if (wander && !_fan.IsDead) { _fan.Task.ClearAll(); _fan.Task.WanderAround(); }
                _fan.IsPersistent = false;
                _fan.MarkAsNoLongerNeeded();
            }
            _fan = null;
            PublishHints();
        }

        private void CleanupFans() => ReleaseFan(true);
    }
}
