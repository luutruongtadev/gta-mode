using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Screen = GTA.UI.Screen;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace RealisticWanted
{
    /// <summary>
    /// Hệ thống truy nã "thực tế":
    ///  1. Gây án KHÔNG bị truy nã ngay - phải có nhân chứng gọi 911 (hoặc cảnh sát tận mắt thấy).
    ///  2. Nhân chứng mô tả đặc điểm (trang phục + xe). Đeo mặt nạ -> giảm 1 sao, khó bị nhận diện.
    ///  3. Khi cảnh sát mất dấu (sao xám), đổi xe hoặc thay đồ -> cắt đuôi hoàn toàn.
    ///  4. Thoát truy nã nhưng cảnh sát vẫn giữ HỒ SƠ (mặt, đồ, xe, vũ khí, đồng phạm) và vùng đỏ trên bản đồ
    ///     tới 1-10 ngày trong game; xem ProfileSystem.cs. Camera an ninh, truy nã 6 sao cũng ở đó.
    ///  5. Giữ phím để đầu hàng: bị bắt, nộp phạt, thả ở đồn cảnh sát gần nhất.
    /// </summary>
    public partial class Main : Script
    {
        private enum State { Clean, Wanted }

        private static readonly Vector3[] PoliceStations =
        {
            new Vector3(432.1f, -981.7f, 30.7f),    // Mission Row
            new Vector3(-1095.4f, -835.4f, 19.0f),  // Vespucci
            new Vector3(638.5f, 1.8f, 82.8f),       // Vinewood
            new Vector3(-561.5f, -132.6f, 38.0f),   // Rockford Hills
            new Vector3(360.9f, -1584.7f, 29.3f),   // Davis
            new Vector3(1855.6f, 3683.4f, 34.3f),   // Sandy Shores
            new Vector3(-448.6f, 6012.4f, 31.7f),   // Paleto Bay
        };

        // Cấu hình
        private readonly bool _disableOnMission;
        private readonly bool _showHud, _profileHudFull, _profileHudOff;
        private readonly int _disguiseLoseMs;
        private readonly Keys _surrenderKey;
        private readonly int _surrenderMaxStars;
        private readonly int _finePerStar;

        private readonly CrimeDetector _detector = new CrimeDetector();
        private readonly WitnessSystem _witnesses;

        private State _state = State.Clean;
        private bool _passthrough;            // đang làm nhiệm vụ -> trả lại hệ thống gốc

        // Nhận diện
        private Appearance _description;      // mô tả cảnh sát đang có trong lúc truy nã
        private int _disguisedSince;          // thời điểm bắt đầu "khác mô tả" trong lúc sao xám

        // Đầu hàng
        private bool _surrendering;
        private int _copCloseSince;
        private Ped _arrestingCop;

        private readonly TextElement _hud;

        public Main()
        {
            _disableOnMission = Settings.GetValue("General", "DisableDuringMissions", true);
            _showHud = Settings.GetValue("General", "ShowHud", true);
            _profileHudFull = Settings.GetValue("General", "ProfileHud", "Compact").Equals("Full", StringComparison.OrdinalIgnoreCase);
            _profileHudOff = Settings.GetValue("General", "ProfileHud", "Compact").Equals("Off", StringComparison.OrdinalIgnoreCase);

            // Độ khó: GtaMods.ini [Gameplay] WantedDifficulty (chỉnh trong menu F8) > RealisticWanted.ini [Difficulty] Level
            string level = GtaMods.Shared.Perf.Config("Gameplay", "WantedDifficulty", Settings.GetValue("Difficulty", "Level", "Normal"));
            //                         bán kính  gọi từ   gọi tới  dọa bỏ gọi  % báo tội nhỏ  phải nhìn thẳng
            var (radius, cMin, cMax, intim, minor, strict) =
                level.Equals("Easy", StringComparison.OrdinalIgnoreCase) ? (20f, 12000, 20000, 90, 20, true)
              : level.Equals("Hard", StringComparison.OrdinalIgnoreCase) ? (45f, 5000, 9000, 70, 100, false)
              : (30f, 8000, 14000, 80, 35, true);
            _witnesses = new WitnessSystem(radius, cMin, cMax, intim, minor, strict);

            _disguiseLoseMs = Settings.GetValue("Identity", "DisguiseLoseTime", 6000);

            _surrenderKey = Settings.GetValue("Surrender", "Key", Keys.H);
            _surrenderMaxStars = Settings.GetValue("Surrender", "MaxStars", 3);
            _finePerStar = Settings.GetValue("Surrender", "FinePerStar", 1000);

            _hud = new TextElement("", new PointF(Screen.Width - 20f, 260f), 0.32f, Color.White, GTA.UI.Font.ChaletLondon, Alignment.Right)
            {
                Shadow = true,
                Outline = true
            };

            InitProfile();
            _detector.Crime += (type, pos, victim) =>
            {
                OnAnyCrime(type, pos);
                if (_state == State.Clean)
                    _witnesses.OnCrime(CrimeInfo.Name(type), CrimeInfo.Stars(type),
                        type == CrimeType.Murder || type == CrimeType.CopKilled, pos, victim);
            };

            // Nhận báo án từ các mod khác (cướp cửa hàng, cướp người đi đường...)
            GtaMods.Shared.ModBus.RegisterCrimeHandler(OnExternalCrime);
            _witnesses.Reported += OnReported;

            Tick += GtaMods.Shared.Perf.Wrap(this, "RealisticWanted", OnTick);
            Aborted += OnAborted;
        }

        // ------------------------------------------------------------------ vòng lặp chính

        private void OnTick(object sender, EventArgs e)
        {
            Ped player = Game.Player.Character;

            EnsureCharacter();

            if (_disableOnMission && Util.IsOnMission())
            {
                if (!_passthrough) EnterPassthrough();
                return;
            }
            if (_passthrough) _passthrough = false;

            if (player.IsDead || Function.Call<bool>(Hash.IS_PLAYER_BEING_ARRESTED, Game.Player, true))
            {
                // Chết: cảnh sát vẫn giữ hồ sơ. Bị bắt (kiểu gốc): coi như đã chịu tội -> xóa hồ sơ.
                if (player.IsDead) { if (_state == State.Wanted) ProfileOnEscaped(false, quiet: true); }
                else ClearProfile();
                ResetAll();
                return;
            }

            // Luôn quét để đánh dấu các vụ án đã xử lý (kể cả lúc đang bị truy nã),
            // nhưng chỉ chuyển cho nhân chứng khi đang "sạch" (xem đăng ký event ở constructor)
            _detector.Update();

            switch (_state)
            {
                case State.Clean: TickClean(player); break;
                case State.Wanted: TickWanted(player); break;
            }

            if (_showHud) DrawHud();
        }

        private void TickClean(Ped player)
        {
            // Tắt truy nã gốc: chỉ bị truy nã khi có người báo
            Util.SetMaxWanted(0);
            if (Game.Player.WantedLevel > 0) Game.Player.WantedLevel = 0;

            _witnesses.Update();
            PublishFocusHints();

            // Hồ sơ truy nã còn hiệu lực: vùng đỏ, mức nghi ngờ khi gặp cảnh sát
            TickProfileClean(player);
        }

        // Chế độ Tập trung (mod Focus): đánh dấu người đang gọi 911
        private readonly System.Collections.Generic.List<GtaMods.Core.FocusHint> _hints = new System.Collections.Generic.List<GtaMods.Core.FocusHint>();
        private int _nextHints;

        private void PublishFocusHints()
        {
            if (!GtaMods.Core.FocusHints.Active || !ModUtil.Every(ref _nextHints, 300)) return;
            _hints.Clear();
            foreach (Witness w in _witnesses.Active)
                if (w.Ped != null && w.Ped.Exists() && !w.Ped.IsDead)
                    _hints.Add(new GtaMods.Core.FocusHint { Entity = w.Ped, Kind = GtaMods.Core.HintKind.Witness, Label = w.Intimidated ? "Da bi doa" : "DANG GOI 911" });
            GtaMods.Core.FocusHints.Publish("RealisticWanted", _hints);
        }

                private void TickWanted(Ped player)
        {
            Util.SetMaxWanted(5);

            if (Game.Player.WantedLevel == 0)
            {
                // Thoát được truy nã theo cách bình thường -> vẫn bị nhớ mặt một thời gian
                OnEscaped();
                return;
            }

            TickProfileWanted(player);
            UpdateDisguise(player);
            UpdateSurrender(player);
        }

        // ------------------------------------------------------------------ báo án / truy nã

        private void OnReported(Incident inc, bool byCop)
        {
            Ped player = Game.Player.Character;
            int stars = inc.FinalStars;

            // Đang có hồ sơ truy nã -> lý lịch xấu, thêm 1 sao
            if (ProfileActive && !inc.Masked) stars = Math.Min(5, stars + 1);

            _description = inc.Masked ? null : Appearance.Capture(player);
            _disguisedSince = 0;

            StartWanted(stars, inc.Position);
            ProfileOnReported(inc.Position, stars, !inc.Masked);

            string crimes = string.Join(", ", inc.Crimes.Distinct());
            string who = byCop ? "~b~Canh sat~s~ chung kien" : "~y~Nhan chung~s~ da goi 911";
            string desc = _description == null ? "~g~Khong ro mat (deo mat na)" : "Da co ~r~dac diem nhan dang~s~ cua ban";
            Notification.Show($"{who}: {crimes}~n~{desc}");
            GtaMods.Shared.ModBus.SocialEvent("crime", crimes, stars, inc.Position, !inc.Masked); // clip lên mạng xã hội
        }

        private void OnExternalCrime(string reason, int stars, Vector3 position, bool immediate)
        {
            if (_passthrough) return;
            CctvOnCrime(reason, position, stars);

            if (!immediate)
            {
                if (_state == State.Clean) _witnesses.OnCrime(reason, stars, false, position, null);
                return;
            }

            // Báo động: cảnh sát biết ngay
            if (_state == State.Wanted)
            {
                if (Game.Player.WantedLevel < stars) Game.Player.WantedLevel = stars;
                return;
            }
            var inc = new Incident { Position = position, Stars = stars, Masked = Appearance.IsMasked(Game.Player.Character) };
            inc.Crimes.Add(reason);
            _witnesses.Clear();
            OnReported(inc, false);
        }

        private void StartWanted(int stars, Vector3 center)
        {
            Util.SetMaxWanted(5);
            Game.Player.WantedLevel = stars;
            Game.Player.WantedCenterPosition = center;
            Function.Call(Hash.SET_PLAYER_WANTED_LEVEL_NOW, Game.Player, false);
            _state = State.Wanted;
            HideZone();
        }

        private void OnEscaped()
        {
            StopSurrender();
            _state = State.Clean;
            Util.SetMaxWanted(0);
            ProfileOnEscaped(false, quiet: false);
        }

        // ------------------------------------------------------------------ nhận diện / cắt đuôi

        private int _nextDisguiseCheck;

        private void UpdateDisguise(Ped player)
        {
            if (_description == null) return;
            if (!GtaMods.Shared.ModUtil.Every(ref _nextDisguiseCheck, 500)) return; // không cần kiểm tra mỗi frame

            bool lost = Util.StarsGreyedOut();
            bool differs = !_description.Matches(Appearance.Capture(player));

            if (lost && differs)
            {
                if (_disguisedSince == 0) _disguisedSince = Game.GameTime;
                else if (Game.GameTime - _disguisedSince >= _disguiseLoseMs)
                {
                    Game.Player.WantedLevel = 0;
                    _description = null;
                    _state = State.Clean;
                    Util.SetMaxWanted(0);
                    Notification.Show("~g~Canh sat mat dau!~s~ Dac diem cua ban khong con khop mo ta.");
                    ProfileOnEscaped(true, quiet: true);
                }
            }
            else _disguisedSince = 0;
        }

        // ------------------------------------------------------------------ đầu hàng

        private void UpdateSurrender(Ped player)
        {
            bool canSurrender = Game.Player.WantedLevel <= _surrenderMaxStars && !player.IsInVehicle()
                                && !player.IsRagdoll && !player.IsSwimming;
            bool holding = Game.IsKeyPressed(_surrenderKey);

            if (!canSurrender || !holding)
            {
                if (_surrendering) StopSurrender();
                return;
            }

            if (!_surrendering) StartSurrender(player);

            // Không cho bắn/ngắm khi đang giơ tay
            Game.DisableControlThisFrame(GTA.Control.Attack);
            Game.DisableControlThisFrame(GTA.Control.Aim);
            Game.DisableControlThisFrame(GTA.Control.MoveUpDown);
            Game.DisableControlThisFrame(GTA.Control.MoveLeftRight);

            // Cảnh sát gần nhất đi tới bắt
            if (_arrestingCop == null || !_arrestingCop.Exists() || _arrestingCop.IsDead)
            {
                _arrestingCop = World.GetNearbyPeds(player, 60f)
                    .Where(p => p != null && p.Exists() && !p.IsDead && Util.IsCop(p) && !p.IsInVehicle())
                    .OrderBy(p => p.Position.DistanceTo(player.Position))
                    .FirstOrDefault();

                if (_arrestingCop == null)
                    _arrestingCop = World.GetNearbyPeds(player, 60f)
                        .Where(p => p != null && p.Exists() && !p.IsDead && Util.IsCop(p))
                        .OrderBy(p => p.Position.DistanceTo(player.Position))
                        .FirstOrDefault();

                if (_arrestingCop != null)
                {
                    _arrestingCop.Task.ClearAll();
                    if (_arrestingCop.IsInVehicle()) _arrestingCop.Task.LeaveVehicle();
                    _arrestingCop.Task.GoTo(player);
                }
                _copCloseSince = 0;
            }

            if (_arrestingCop != null && _arrestingCop.Position.DistanceTo(player.Position) < 3f)
            {
                if (_copCloseSince == 0)
                {
                    _copCloseSince = Game.GameTime;
                    _arrestingCop.Task.AimAt(player, 3000);
                }
                else if (Game.GameTime - _copCloseSince > 2500) Arrest(player);
            }
        }

        private void StartSurrender(Ped player)
        {
            _surrendering = true;
            _arrestingCop = null;
            _copCloseSince = 0;
            Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, Game.Player, true); // không nổ súng vào người đầu hàng
            player.Weapons.Select(WeaponHash.Unarmed, true);

            const string dict = "missminuteman_1ig_2";
            if (Util.RequestAnimDict(dict))
                player.Task.PlayAnimation(dict, "handsup_base", 8f, -1, AnimationFlags.Loop | AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
            else
                player.Task.HandsUp(-1);
        }

        private void StopSurrender()
        {
            if (!_surrendering) return;
            _surrendering = false;
            Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, Game.Player, false);
            Game.Player.Character.Task.ClearAll();
            if (_arrestingCop != null && _arrestingCop.Exists()) _arrestingCop.Task.ClearAll();
            _arrestingCop = null;
        }

        private void Arrest(Ped player)
        {
            int stars = Game.Player.WantedLevel;
            int fine = Math.Min(Game.Player.Money, stars * _finePerStar);

            StopSurrender();
            Screen.FadeOut(800);
            Wait(1000);

            Game.Player.WantedLevel = 0;
            Game.Player.Money -= fine;
            Vector3 station = PoliceStations.OrderBy(s => s.DistanceTo(player.Position)).First();
            player.Position = station;
            player.Task.ClearAllImmediately();
            Game.Player.WantedLevel = 0;

            _state = State.Clean;
            _description = null;
            Util.SetMaxWanted(0);
            ClearProfile(); // đã chịu phạt -> xóa hồ sơ

            Wait(500);
            Screen.FadeIn(800);
            Notification.Show($"~b~Bi bat giu.~s~ Nop phat ~r~${fine}~s~ va duoc bao lanh.");
        }

        // ------------------------------------------------------------------ HUD

        private string BuildHudText()
        {
            string text = null;
            int callIn = _witnesses.NextCallIn();

            if (_state == State.Clean && callIn >= 0)
            {
                text = $"~y~{_witnesses.Active.Count} nhan chung dang goi 911~s~~n~Chia sung de doa hoac chay khoi khu vuc";
            }
            else if (_state == State.Clean && ProfileActive && !_profileHudOff)
            {
                text = ProfileHudText();
            }
            else if (_state == State.Wanted)
            {
                if (_surrendering) text = "~b~Dang dau hang...~s~ cho canh sat toi";
                else if (_description == null) text = "~g~Canh sat khong ro mat ban";
                else if (Util.StarsGreyedOut())
                {
                    text = _disguisedSince > 0
                        ? "~g~Dang cat duoi..."
                        : "~o~Mat dau~s~ - doi xe hoac thay do de cat duoi";
                }
                else text = "~r~Canh sat co dac diem nhan dang cua ban";

                if (!_surrendering && Game.Player.WantedLevel <= _surrenderMaxStars && !Game.Player.Character.IsInVehicle())
                    text += $"~n~Giu ~b~{_surrenderKey}~s~ de dau hang";
                if (_sixStar) text = "~r~6 SAO - QUAN DOI DA VAO CUOC~s~~n~" + text;
            }

            return text;
        }

        private string _hudText;
        private int _nextHudBuild;

        private void DrawHud()
        {
            // Dựng chuỗi 5 lần/giây (tránh cấp phát mỗi frame), vẽ mỗi frame
            if (ModUtil.Every(ref _nextHudBuild, 200))
            {
                _hudText = BuildHudText();
                if (_hudText != null) _hud.Caption = _hudText;
            }
            if (_hudText == null) return;
            _hud.Draw();
            DrawProgressBars();
        }

        /// <summary>Tiến độ dạng thanh (thay cho đếm giây bằng chữ): cuộc gọi 911 của nhân chứng, cắt đuôi khi mất dấu.</summary>
        private void DrawProgressBars()
        {
            if (_state == State.Clean)
            {
                float call = _witnesses.NextCallProgress();
                if (call >= 0f) ProgressUI.Bar("NHAN CHUNG GOI 911", call, CallColor);
            }
            else if (_state == State.Wanted && !_surrendering && _description != null && _disguisedSince > 0 && Util.StarsGreyedOut())
                ProgressUI.Bar("DANG CAT DUOI", (Game.GameTime - _disguisedSince) / (float)Math.Max(1, _disguiseLoseMs), LoseColor);
        }

        private static readonly System.Drawing.Color CallColor = System.Drawing.Color.FromArgb(255, 240, 200, 60),
            LoseColor = System.Drawing.Color.FromArgb(255, 90, 210, 120);

        // ------------------------------------------------------------------ tiện ích

        private void EnterPassthrough()
        {
            _passthrough = true;
            if (_state == State.Wanted) ProfileOnEscaped(false, quiet: true);
            ResetAll();
            HideZone();
            Util.SetMaxWanted(5); // nhiệm vụ cốt truyện dùng truy nã gốc
        }

        private void ResetAll()
        {
            StopSurrender();
            _witnesses.Clear();
            _state = State.Clean;
            _description = null;
            _disguisedSince = 0;
            ExitSixStar();
        }

        private void OnAborted(object sender, EventArgs e)
        {
            GtaMods.Shared.ModBus.Unregister("crime");
            ResetAll();
            SaveProfile();
            GtaMods.Core.SaveManager.Flush();
            HideZone();
            Util.SetMaxWanted(5);
        }
    }
}
