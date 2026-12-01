using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace Social
{
    /// <summary>
    /// Bạn tự quay / phát trực tiếp (kiểu GTA 6 - "quay clip đăng mạng"):
    ///  - QUAY CLIP (phím Home hoặc app MXH): nhân vật cầm điện thoại, màn hình thành khung dọc 9:16, chấm REC, đồng hồ.
    ///    Làm gì hay thì clip "hot": phóng nhanh, bay xe, cảnh sát đuổi, bắn nhau, đâm xe, view đẹp (biển Vinewood,
    ///    cầu tàu Del Perro, núi Chiliad...), hoàng hôn, siêu xe. Dừng quay -> clip tự có caption + hashtag, mức hot 1-5.
    ///    Clip có cảnh sát đuổi mà lộ mặt = tự tố mình (tai tiếng tăng).
    ///  - LIVE: góc phải có số người xem, khung chat chạy liên tục phản ứng theo việc bạn làm, người xem donate tiền thật.
    ///    Đứng yên lâu thì người xem chán và bỏ đi. Kết thúc live: nhận tiền donate + người theo dõi mới.
    /// </summary>
    public partial class Main
    {
        private static readonly (string Name, Vector3 Pos, float Radius)[] Landmarks =
        {
            ("bang Vinewood", new Vector3(711f, 1198f, 348f), 160f),
            ("cau tau Del Perro", new Vector3(-1660f, -1035f, 13f), 120f),
            ("bai bien Vespucci", new Vector3(-1380f, -1400f, 4f), 180f),
            ("dinh Chiliad", new Vector3(501f, 5604f, 797f), 200f),
            ("dai thien van", new Vector3(-425f, 1123f, 325f), 120f),
            ("toa Maze Bank", new Vector3(-75f, -819f, 326f), 120f),
            ("san bay LSIA", new Vector3(-1037f, -2738f, 20f), 300f),
            ("dap Land Act", new Vector3(1660f, -40f, 170f), 150f),
            ("cang Los Santos", new Vector3(1000f, -3100f, 6f), 250f),
        };

        private bool _recording, _live;
        private ClipScore _clip;
        private Prop _phone;
        private int _lastSample, _nextSecond, _nextChat, _nextAnim;
        private float _prevKmh;
        private readonly List<(string Text, int Until)> _popups = new List<(string, int)>();

        // Live
        private int _viewers, _peak, _donations, _liveStartGame;
        private float _hype;
        private readonly List<(string User, string Text, bool Gift)> _chat = new List<(string, string, bool)>();

        // Theo dõi bay xe (chạy cả khi không quay - để NPC quay pha bay)
        private float _airTime;
        private int _lastStuntClip, _fastSince;

        // ------------------------------------------------------------------ bắt đầu / kết thúc

        private void StartRecording()
        {
            if (_live || _recording || ModUtil.PlayerPed.IsDead) return;
            _recording = true;
            BeginCapture();
            Notification.Show($"~r~REC~s~ Dang quay clip doc. Lam gi do that hay! Nhan ~b~{_recordKey}~s~ de dung va dang.");
        }

        private void StartLive()
        {
            if (_recording) StopRecording(false);
            if (_live || ModUtil.PlayerPed.IsDead) return;
            EnsureCharacter();
            _live = true;
            BeginCapture();
            _viewers = 3 + (int)Math.Min(50, _followers / 200);
            _peak = _viewers;
            _donations = 0;
            _hype = 0.35f;
            _liveStartGame = Game.GameTime;
            _chat.Clear();
            AddChat(ChatRules.User(_rng), "vao live roi moi nguoi oi", false);
            Notification.Show($"~r~LIVE~s~ Dang phat truc tiep. Nhan ~b~{_recordKey}~s~ de ket thuc.");
        }

        private void BeginCapture()
        {
            _clip = new ClipScore();
            _lastSample = Game.GameTime;
            _nextSecond = Game.GameTime + 1000;
            _popups.Clear();
            _prevKmh = 0f;
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Camera_Shoot", "Phone_Soundset_Franklin", true);
            TakeOutPhone();
        }

        private void StopRecording(bool post)
        {
            if (_live) { StopLive(); return; }
            if (!_recording) return;
            _recording = false;
            PutAwayPhone();
            if (!post) return;

            int intensity = ClipRules.Intensity(_clip);
            if (intensity == 0) { Notification.Show("Clip qua ngan (duoi 5 giay) - da bo."); return; }
            EnsureCharacter();
            bool face = !ModUtil.PlayerMasked();
            Vector3 at = Game.Player.Character.Position;
            string caption = ClipRules.Caption(_clip, Zone());
            AddPost(new Post { Author = "ban", Text = caption, Kind = PostKind.Mine, Intensity = intensity, X = at.X, Y = at.Y, Z = at.Z });
            if (ClipRules.SelfIncriminating(_clip, face))
            {
                _infamy = SocialSim.AddInfamy(_infamy, intensity, true);
                ModBus.Infamy = _infamy;
                Notification.Show("~r~Clip co canh sat dang duoi ban va lo mat!~s~ Tai tieng tang - canh sat de nhan ra ban hon.");
            }
            Save();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Text_Arrive_Tone", "Phone_SoundSet_Default", true);
            Notification.Show($"~g~Da dang clip~s~ (do hot {intensity}/5): {caption}");
        }

        private void StopLive()
        {
            if (!_live) return;
            _live = false;
            PutAwayPhone();
            EnsureCharacter();
            float minutes = (Game.GameTime - _liveStartGame) / 60000f;
            long gained = LiveRules.FollowersGained(_peak, minutes);
            _followers += gained;
            if (_donations > 0) Game.Player.Money += _donations;
            if (minutes >= 1f)
            {
                Vector3 at = Game.Player.Character.Position;
                AddPost(new Post { Author = "ban", Text = $"Vua live xong! Cam on {SocialSim.FormatCount(_peak)} nguoi da xem", Kind = PostKind.Mine,
                                   Intensity = _peak > 2000 ? 3 : _peak > 300 ? 2 : 1, X = at.X, Y = at.Y, Z = at.Z });
            }
            Save();
            Notification.Show($"~r~LIVE~s~ ket thuc: {minutes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} phut, dong nguoi xem nhat {SocialSim.FormatCount(_peak)}, donate ~g~${_donations:N0}~s~, +{gained} nguoi theo doi.");
        }

        // ------------------------------------------------------------------ cầm điện thoại

        private void TakeOutPhone()
        {
            Ped p = Game.Player.Character;
            if (p.IsInVehicle()) return; // trong xe: quay kiểu camera hành trình, không cầm máy
            if (_phone == null || !_phone.Exists())
            {
                _phone = ModUtil.SpawnProp("prop_npc_phone_02", p.Position);
                if (_phone != null)
                {
                    int bone = Function.Call<int>(Hash.GET_PED_BONE_INDEX, p, 28422);
                    Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, _phone, p, bone, 0f, 0f, 0f, 0f, 0f, 0f, true, true, false, false, 2, true);
                }
            }
            if (ModUtil.RequestAnimDict("cellphone@", 300))
                p.Task.PlayAnimation("cellphone@", "cellphone_text_read_base", 4f, -1, AnimationFlags.Loop | AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
        }

        private void PutAwayPhone()
        {
            if (_phone != null && _phone.Exists()) _phone.Delete();
            _phone = null;
            Ped p = Game.Player.Character;
            if (p.Exists() && ModUtil.IsPlayingAnim(p, "cellphone@", "cellphone_text_read_base"))
                Function.Call(Hash.STOP_ANIM_TASK, p, "cellphone@", "cellphone_text_read_base", 2f);
        }

        // ------------------------------------------------------------------ mỗi frame

        private void UpdateRecorder()
        {
            Ped p = Game.Player.Character;
            if (p.IsDead) { StopRecording(false); return; }
            int now = Game.GameTime;
            float dt = Math.Min(0.5f, (now - _lastSample) / 1000f);
            _lastSample = now;
            _clip.Seconds += dt;

            if (p.IsShooting && _rng.Next(4) == 0) AddMoment(Social.Moment.Shooting, 0f, null);

            if (now >= _nextSecond)
            {
                _nextSecond = now + 1000;
                SampleSecond(p);
            }

            // Cầm máy: vào xe thì cất, xuống xe thì cầm lại; bị ngắt động tác (ngắm bắn...) thì cầm lại sau 2 giây
            if (now >= _nextAnim)
            {
                _nextAnim = now + 2000;
                if (p.IsInVehicle()) { if (_phone != null && _phone.Exists()) { _phone.Delete(); _phone = null; } }
                else if (!p.IsAiming && !p.IsShooting && !p.IsRagdoll && !ModUtil.IsPlayingAnim(p, "cellphone@", "cellphone_text_read_base")) TakeOutPhone();
            }

            if (_live) UpdateLive(dt);
            else if (_clip.Seconds >= ClipRules.MaxSeconds) { StopRecording(true); return; }

            DrawCapture();
        }

        private void SampleSecond(Ped p)
        {
            Vehicle v = p.CurrentVehicle;
            float kmh = v != null && v.Exists() ? v.Speed * 3.6f : 0f;
            if (kmh >= 150f) AddMoment(Social.Moment.Speed, kmh, kmh >= 180f ? $"Toc do {kmh:0}km/h" : null);
            if (_prevKmh - kmh > 45f) AddMoment(Social.Moment.Crash, 0f, "Tai nan!");
            _prevKmh = kmh;
            if (v != null && v.Exists() && v.ClassType == VehicleClass.Super) AddMoment(Social.Moment.Supercar, 0f, "Sieu xe");
            int stars = Game.Player.WantedLevel;
            if (stars > 0) AddMoment(Social.Moment.Wanted, stars, stars >= 3 ? $"Canh sat {stars} sao" : null);
            if (p.IsSwimming) AddMoment(Social.Moment.Swim, 0f, null);
            if (p.Position.Z > 200f) AddMoment(Social.Moment.Height, 0f, null);
            int h = World.CurrentTimeOfDay.Hours;
            if (h == 18 || h == 19 || h == 6) AddMoment(Social.Moment.GoldenHour, 0f, "Gio vang");
            if (_clip.Landmark == null)
                foreach (var lm in Landmarks)
                    if (p.Position.DistanceTo(lm.Pos) < lm.Radius) { _clip.Landmark = lm.Name; AddMoment(Social.Moment.Landmark, 0f, "View " + lm.Name); break; }
        }

        private void AddMoment(Moment m, float amount, string popup)
        {
            if (_clip == null) return;
            float pts = ClipRules.Add(_clip, m, amount);
            if (_live) _hype = LiveRules.StepHype(_hype, 0f, pts);
            if (pts > 0f && popup != null)
            {
                _popups.Insert(0, ("+ " + popup, Game.GameTime + 2500));
                if (_popups.Count > 3) _popups.RemoveAt(3);
            }
        }

        // ------------------------------------------------------------------ bay xe / tốc độ (cả khi không quay)

        /// <summary>Gọi mỗi frame khi đang trong xe: đo thời gian bay; chạm đất thì tính pha bay.</summary>
        private void TrackAir()
        {
            Ped p = Game.Player.Character;
            Vehicle v = p.CurrentVehicle;
            if (v == null || !v.Exists() || v.IsAircraft) { _airTime = 0f; return; }
            if (v.IsInAir) { _airTime += Game.LastFrameTime; return; }
            if (_airTime <= 0f) return;
            float air = _airTime;
            _airTime = 0f;
            if (air < 1f) return;
            if (_recording || _live) AddMoment(Social.Moment.Air, air, "Bay " + air.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s");
            if (_stuntsOn && air >= 2.5f && Game.GameTime - _lastStuntClip > 90000)
            {
                _lastStuntClip = Game.GameTime;
                OnSocialEvent("stunt", "Pha bay xe " + air.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " giay", air >= 4f ? 3 : 2, v.Position, false);
            }
        }

        /// <summary>Mỗi 2 giây: phóng trên 200km/h giữa phố đông người -> có người quay lại.</summary>
        private void CheckStunts()
        {
            Vehicle v = Game.Player.Character.CurrentVehicle;
            if (v == null || !v.Exists() || v.IsAircraft || v.Speed * 3.6f < 200f) { _fastSince = 0; return; }
            if (_fastSince == 0) { _fastSince = Game.GameTime; return; }
            if (Game.GameTime - _fastSince < 4000 || Game.GameTime - _lastStuntClip < 180000) return;
            if (SharedScan.Peds(40f).Count < 4) return;
            _lastStuntClip = Game.GameTime;
            OnSocialEvent("stunt", $"Xe phong {v.Speed * 3.6f:0}km/h giua pho", 2, v.Position, false);
        }

        // ------------------------------------------------------------------ live

        private void UpdateLive(float dt)
        {
            _hype = LiveRules.StepHype(_hype, dt, 0f);
            int target = LiveRules.TargetViewers(_followers, _hype);
            if (Game.GameTime >= _nextChat)
            {
                _viewers = LiveRules.StepViewers(_viewers, target, 1f, _rng);
                _peak = Math.Max(_peak, _viewers);
                _nextChat = Game.GameTime + Math.Max(500, 3000 - Math.Min(2500, _viewers * 2)) + _rng.Next(800);
                if (_viewers > 0) AddChat(ChatRules.User(_rng), ChatRules.Line(Context(), _rng), false);

                if (_rng.NextDouble() < LiveRules.DonateChance(_viewers, _hype, 2f))
                {
                    int amount = LiveRules.DonateAmount(_rng, _hype);
                    _donations += amount;
                    AddChat(ChatRules.User(_rng), $"da tang ${amount}!", true);
                    Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PICK_UP", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                }
            }
        }

        private ChatCtx Context()
        {
            Ped p = Game.Player.Character;
            ChatCtx c = ChatCtx.None;
            Vehicle v = p.CurrentVehicle;
            if (v != null && v.Exists() && v.Speed * 3.6f > 120f) c |= ChatCtx.Fast;
            if (v != null && v.Exists() && v.IsInAir) c |= ChatCtx.Air;
            if (Game.Player.WantedLevel > 0) c |= ChatCtx.Wanted;
            if (p.IsShooting || p.IsInCombat) c |= ChatCtx.Shooting;
            if (p.IsSwimming) c |= ChatCtx.Water;
            if (ModUtil.IsNight()) c |= ChatCtx.Night;
            if (_hype < 0.12f) c |= ChatCtx.Idle;
            return c;
        }

        private void AddChat(string user, string text, bool gift)
        {
            _chat.Add((user, text, gift));
            if (_chat.Count > 7) _chat.RemoveAt(0);
        }

        // ------------------------------------------------------------------ vẽ

        private void DrawCapture()
        {
            int now = Game.GameTime;
            bool blink = (now / 500) % 2 == 0;
            if (_recording)
            {
                float fw = Hud.VerticalFrameWidth();
                float left = 0.5f - fw / 2f, right = 0.5f + fw / 2f;
                Hud.VerticalBars(150);
                // viền khung
                Hud.Rect(left, 0.5f, 0.002f, 1f, 255, 255, 255, 120);
                Hud.Rect(right, 0.5f, 0.002f, 1f, 255, 255, 255, 120);
                if (blink) Hud.Rect(left + 0.018f, 0.052f, 0.008f, 0.014f, 230, 30, 30, 255);
                int secs = (int)_clip.Seconds;
                Hud.Text($"REC  {secs / 60:00}:{secs % 60:00}", left + 0.026f, 0.035f, 0.38f, 255, 255, 255, 240);
                int stars = ClipRules.Intensity(_clip);
                Hud.Text("Do hot " + new string('|', Math.Max(1, stars) * 2) + new string('.', 10 - Math.Max(1, stars) * 2), right - 0.012f, 0.035f, 0.34f,
                         255, stars >= 4 ? 90 : 200, 90, 230, Hud.Align.Right, 0f, right - 0.012f);
                // thanh thời lượng 60s
                float frac = Math.Min(1f, _clip.Seconds / ClipRules.MaxSeconds);
                Hud.Rect(0.5f, 0.965f, fw - 0.02f, 0.006f, 0, 0, 0, 150);
                Hud.Rect(left + 0.01f + (fw - 0.02f) * frac / 2f, 0.965f, (fw - 0.02f) * frac, 0.006f, 230, 40, 60, 230);
                Hud.Text($"{_recordKey}: dung & dang", 0.5f, 0.925f, 0.3f, 220, 220, 220, 200, Hud.Align.Center);
                DrawPopups(right - 0.012f, Hud.Align.Right, right - 0.012f);
                return;
            }

            // LIVE: huy hiệu + người xem góc phải, chat góc trái dưới
            Hud.Rect(0.885f, 0.06f, 0.05f, 0.032f, 220, 20, 60, 240);
            Hud.Text("LIVE", 0.885f, 0.044f, 0.4f, 255, 255, 255, 255, Hud.Align.Center);
            Hud.Rect(0.948f, 0.06f, 0.07f, 0.032f, 0, 0, 0, 160);
            Hud.Text(SocialSim.FormatCount(_viewers) + " xem", 0.948f, 0.046f, 0.34f, 255, 255, 255, 240, Hud.Align.Center);
            Hud.Text($"Donate ${_donations:N0}", 0.98f, 0.085f, 0.32f, 120, 230, 140, 230, Hud.Align.Right, 0f, 0.98f);
            // thanh hype
            Hud.Rect(0.94f, 0.125f, 0.08f, 0.006f, 0, 0, 0, 150);
            Hud.Rect(0.90f + 0.08f * _hype / 2f, 0.125f, 0.08f * _hype, 0.006f, 255, 120 + (int)(100 * (1 - _hype)), 60, 230);
            Hud.Text(_hype < 0.12f ? "Nguoi xem dang chan..." : _hype > 0.7f ? "Live dang bung no!" : "Hype", 0.98f, 0.132f, 0.28f, 230, 230, 230, 200, Hud.Align.Right, 0f, 0.98f);

            float y = 0.62f;
            Hud.Rect(0.15f, 0.72f, 0.27f, 0.235f, 0, 0, 0, 110);
            for (int i = 0; i < _chat.Count; i++, y += 0.031f)
            {
                var c = _chat[i];
                if (c.Gift) Hud.Text($"@{c.User} {c.Text}", 0.022f, y, 0.31f, 255, 210, 80, 255, Hud.Align.Left, 0f, 0.28f);
                else Hud.Text($"~c~@{c.User}~s~ {c.Text}", 0.022f, y, 0.31f, 255, 255, 255, 235, Hud.Align.Left, 0f, 0.28f);
            }
            Hud.Text($"{_recordKey}: ket thuc live", 0.022f, 0.845f, 0.28f, 210, 210, 210, 190);
            DrawPopups(0.98f, Hud.Align.Right, 0.98f);
        }

        private void DrawPopups(float x, Hud.Align align, float wrapEnd)
        {
            int now = Game.GameTime;
            float y = 0.17f;
            for (int i = 0; i < _popups.Count; i++)
            {
                if (now > _popups[i].Until) continue;
                Hud.Text(_popups[i].Text, x, y, 0.4f, 255, 230, 90, 240, align, 0f, wrapEnd);
                y += 0.038f;
            }
        }

        private void CleanupRecorder()
        {
            _recording = _live = false;
            PutAwayPhone();
        }
    }
}
