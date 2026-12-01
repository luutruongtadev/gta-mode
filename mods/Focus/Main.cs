using System;
using System.Collections.Generic;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace Focus
{
    /// <summary>
    /// Kỹ năng Tập trung (giữ X):
    ///  - Thời gian chậm lại, màn hình đổi tông, hiệu ứng "focus" của game; thanh năng lượng cạn dần, nghỉ thì hồi.
    ///  - "Đọc" thế giới: dấu màu trên đầu nhân chứng đang nhìn bạn, cảnh sát (đỏ nếu đang thấy bạn), kẻ địch có vũ khí,
    ///    người ăn mặc sang, camera an ninh (kèm hướng quay), đồ rơi, tủ kính, két sắt, người đang gọi 911 (từ các mod khác).
    ///  - Đánh dấu mục tiêu: đang tập trung, ngắm vào kẻ địch ~0.35 giây để đánh dấu (2-4 người theo cấp).
    ///    Bóp cò (hoặc thả X) -> nhân vật bắn lần lượt từng mục tiêu.
    ///  - Lên cấp theo số lần dùng (tối đa 5): nhiều năng lượng hơn, chậm sâu hơn, thấy xa hơn, đánh dấu nhiều hơn.
    /// </summary>
    public class Main : Script
    {
        private const string ModName = "Focus";

        private readonly Keys _key;
        private readonly bool _marksOn, _senseOn, _effectsOn;
        private FocusState _st = new FocusState();
        private string _character;

        private bool _active, _keyHeld;
        private int _lastTick, _idleSince, _xpAccum, _nextSense, _hoverSince;
        private Ped _hoverPed;
        private readonly List<FocusHint> _seen = new List<FocusHint>();
        private readonly List<Ped> _marks = new List<Ped>();
        private readonly List<Ped> _execQueue = new List<Ped>();
        private readonly List<Ped> _execDone = new List<Ped>();
        private int _nextShot;

        public Main()
        {
            _key = Settings.GetValue("Keys", "Focus", Keys.X);
            _marksOn = Settings.GetValue("Focus", "MarkTargets", true);
            _senseOn = Settings.GetValue("Focus", "Sense", true);
            _effectsOn = Settings.GetValue("Focus", "ScreenEffects", true);
            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, (s, e) => { if (e.KeyCode == _key) _keyHeld = true; });
            KeyUp += Perf.WrapKey(GetType().Namespace, (s, e) => { if (e.KeyCode == _key) _keyHeld = false; });
            Aborted += (s, e) => { Stop(false); Save(); SaveManager.Flush(); };
        }

        // ------------------------------------------------------------------ dữ liệu

        private void EnsureCharacter()
        {
            string who = Character.Current;
            if (who == _character) return;
            Save();
            _character = who;
            _st = FocusRules.Parse(SaveManager.Get(ModName, who, ""));
        }

        private void Save()
        {
            if (_character != null) SaveManager.Set(ModName, _character, FocusRules.Serialize(_st));
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            EnsureCharacter();
            SaveManager.Tick();
            Ped player = ModUtil.PlayerPed;
            int now = Environment.TickCount;              // thời gian thật (không bị chậm theo game)
            float dt = _lastTick == 0 ? 0f : Math.Min(0.25f, (now - _lastTick) / 1000f);
            _lastTick = now;

            bool blocked = player.IsDead || ModUtil.ShouldPause() || Cutscene.IsPlaying;
            if (_execQueue.Count > 0) { RunExecution(player, now); return; }

            if (_active)
            {
                if (!_keyHeld || blocked || !FocusRules.Drain(_st, dt)) { Stop(true); return; }
                _xpAccum += (int)(dt * 1000f);
                if (_xpAccum >= 1000) { _xpAccum -= 1000; Gain(FocusRules.XpPerSecond); }
                if (_effectsOn) Function.Call(Hash.SET_TIME_SCALE, FocusRules.TimeScale(_st.Level));
                if (_senseOn) Sense(player, now);
                if (_marksOn) Mark(player, now);
                DrawBar(true);
            }
            else
            {
                if (_keyHeld && !blocked && _st.Energy >= FocusRules.MinToStart) Start();
                else
                {
                    FocusRules.Regen(_st, (now - _idleSince) / 1000f, dt);
                    if (_st.Energy < FocusRules.MaxEnergy(_st.Level) - 0.5f && !blocked) DrawBar(false);
                }
            }
        }

        private void Start()
        {
            _active = true;
            FocusHints.Active = true;
            _marks.Clear();
            _seen.Clear();
            _nextSense = 0;
            if (_effectsOn)
            {
                Function.Call(Hash.ANIMPOSTFX_PLAY, "FocusIn", 0, false);
                Function.Call(Hash.SET_TIMECYCLE_MODIFIER, "BulletTimeDark");
                Function.Call(Hash.SET_TIMECYCLE_MODIFIER_STRENGTH, 0.55f);
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "FocusIn", "HintCamSounds", true);
            }
        }

        /// <summary>Thoát tập trung. Nếu còn mục tiêu đã đánh dấu thì bắn lần lượt (vẫn giữ chậm thời gian).</summary>
        private void Stop(bool allowExecute)
        {
            if (allowExecute && _marks.Count > 0 && ModUtil.PlayerPed.Weapons.Current.Hash != WeaponHash.Unarmed)
            {
                _execQueue.Clear();
                _execQueue.AddRange(_marks);
                _marks.Clear();
                _nextShot = Environment.TickCount + 120;
                return;
            }
            _active = false;
            FocusHints.Active = false;
            _marks.Clear();
            _idleSince = Environment.TickCount;
            Function.Call(Hash.SET_TIME_SCALE, 1f);
            if (_effectsOn)
            {
                Function.Call(Hash.ANIMPOSTFX_STOP, "FocusIn");
                Function.Call(Hash.ANIMPOSTFX_PLAY, "FocusOut", 0, false);
                Function.Call(Hash.CLEAR_TIMECYCLE_MODIFIER);
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "FocusOut", "HintCamSounds", true);
            }
            Save();
        }

        private void Gain(int xp)
        {
            if (!FocusRules.AddXp(_st, xp)) return;
            Notification.Show($"~b~Tap trung len cap {_st.Level}!~s~ Nang luong {FocusRules.MaxEnergy(_st.Level):0}, cham x{FocusRules.TimeScale(_st.Level):0.00}, " +
                              $"thay xa {FocusRules.SenseRadius(_st.Level):0}m, danh dau {FocusRules.MaxMarks(_st.Level)} muc tieu.");
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "RANK_UP", "HUD_AWARDS", true);
        }

        // ------------------------------------------------------------------ "đọc" thế giới

        private void Sense(Ped player, int now)
        {
            if (now >= _nextSense)
            {
                _nextSense = now + 300;
                _seen.Clear();
                float r = FocusRules.SenseRadius(_st.Level);
                foreach (Ped p in SharedScan.Peds(r))
                {
                    if (p == null || !p.Exists() || p.IsDead || p == player || !p.IsHuman || _seen.Count >= 30) continue;
                    bool sees = Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY_IN_FRONT, p, player);
                    if (ModUtil.IsCop(p)) _seen.Add(new FocusHint { Entity = p, Kind = HintKind.Cop, Label = sees ? "Canh sat - THAY BAN" : "Canh sat" });
                    else if (p.IsInCombatAgainst(player) || (p.Weapons.Current.Hash != WeaponHash.Unarmed && p.IsInCombat))
                        _seen.Add(new FocusHint { Entity = p, Kind = HintKind.Enemy, Label = "Ke dich" });
                    else if (sees && p.Position.DistanceTo(player.Position) < 30f)
                        _seen.Add(new FocusHint { Entity = p, Kind = HintKind.Witness, Label = "Dang nhin ban" });
                    else if (WorldTypes.IsRich(p))
                        _seen.Add(new FocusHint { Entity = p, Kind = HintKind.Rich, Label = "Nguoi giau" });
                }
                foreach (Prop c in World.GetNearbyProps(player.Position, Math.Min(r, 50f)))
                    if (WorldTypes.IsCctv(c) && _seen.Count < 40) _seen.Add(new FocusHint { Entity = c, Kind = HintKind.Camera, Label = "Camera" });
                WorldItems.CopyTo(_seen, player.Position, r);
                foreach (FocusHint h in FocusHints.All())
                {
                    Vector3 pos = h.Entity != null && h.Entity.Exists() ? h.Entity.Position : h.Pos;
                    if (pos.DistanceTo(player.Position) < r) _seen.Add(h);
                }
            }

            foreach (FocusHint h in _seen)
            {
                Vector3 pos;
                if (h.Entity != null) { if (!h.Entity.Exists()) continue; pos = h.Entity.Position; }
                else pos = h.Pos;
                bool person = h.Entity is Ped;
                Vector3 top = pos + new Vector3(0, 0, person ? 1.15f : 0.6f);
                GetColor(h, out int cr, out int cg, out int cb);
                Function.Call(Hash.DRAW_MARKER, person ? 2 : 28, top.X, top.Y, top.Z, 0f, 0f, 0f, 180f, 0f, 0f,
                    person ? 0.22f : 0.18f, person ? 0.22f : 0.18f, person ? 0.22f : 0.18f, cr, cg, cb, 200, false, true, 2, false, null, null, false);
                if (h.Kind == HintKind.Camera && h.Entity != null)
                {
                    // Hướng camera nhìn
                    Vector3 f = h.Entity.ForwardVector;
                    Vector3 end = pos + f * 6f - new Vector3(0, 0, 1.5f);
                    Function.Call(Hash.DRAW_LINE, pos.X, pos.Y, pos.Z, end.X, end.Y, end.Z, cr, cg, cb, 200);
                }
                if (pos.DistanceTo(ModUtil.PlayerPed.Position) < 18f) Label(h.Label, top + new Vector3(0, 0, 0.25f), cr, cg, cb);
            }
        }

        private static void GetColor(FocusHint h, out int r, out int g, out int b)
        {
            switch (h.Kind)
            {
                case HintKind.Cop: r = h.Label.EndsWith("BAN") ? 255 : 70; g = h.Label.EndsWith("BAN") ? 60 : 140; b = h.Label.EndsWith("BAN") ? 60 : 255; return;
                case HintKind.Enemy: r = 230; g = 40; b = 40; return;
                case HintKind.Witness: r = 255; g = 220; b = 60; return;
                case HintKind.Rich: r = 90; g = 230; b = 120; return;
                case HintKind.Camera: r = 190; g = 90; b = 255; return;
                case HintKind.Loot: r = 255; g = 180; b = 40; return;
                default: r = 255; g = 255; b = 255; return;
            }
        }

        private static void Label(string text, Vector3 at, int r, int g, int b)
        {
            Function.Call(Hash.SET_DRAW_ORIGIN, at.X, at.Y, at.Z, 0);
            Function.Call(Hash.SET_TEXT_FONT, 4);
            Function.Call(Hash.SET_TEXT_SCALE, 0.28f, 0.28f);
            Function.Call(Hash.SET_TEXT_COLOUR, r, g, b, 230);
            Function.Call(Hash.SET_TEXT_CENTRE, true);
            Function.Call(Hash.SET_TEXT_OUTLINE);
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, text);
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, 0f, 0f, 0);
            Function.Call(Hash.CLEAR_DRAW_ORIGIN);
        }

        // ------------------------------------------------------------------ đánh dấu & bắn liên tiếp

        private void Mark(Ped player, int now)
        {
            // Dấu X đỏ trên mục tiêu đã đánh dấu
            for (int i = _marks.Count - 1; i >= 0; i--)
            {
                Ped m = _marks[i];
                if (m == null || !m.Exists() || m.IsDead) { _marks.RemoveAt(i); continue; }
                Vector3 head = m.Bones[Bone.SkelHead].Position + new Vector3(0, 0, 0.35f);
                Function.Call(Hash.DRAW_MARKER, 27, head.X, head.Y, head.Z - 0.3f, 0f, 0f, 0f, 0f, 0f, 0f, 0.35f, 0.35f, 0.35f, 230, 30, 30, 220, false, true, 2, false, null, null, false);
                Label("X " + (i + 1), head, 255, 60, 60);
            }

            if (!player.IsAiming || player.Weapons.Current.Hash == WeaponHash.Unarmed) { _hoverPed = null; return; }
            var outEnt = new OutputArgument();
            Ped aimed = null;
            if (Function.Call<bool>(Hash.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT, Game.Player, outEnt))
                aimed = outEnt.GetResult<Entity>() as Ped;
            if (aimed == null && Game.Player.TargetedEntity is Ped t) aimed = t;

            if (aimed == null || aimed.IsDead || _marks.Contains(aimed) || _marks.Count >= FocusRules.MaxMarks(_st.Level)) { _hoverPed = null; }
            else if (aimed != _hoverPed) { _hoverPed = aimed; _hoverSince = now; }
            else if (now - _hoverSince > 350)
            {
                _marks.Add(aimed);
                _hoverPed = null;
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Hit_1", "LONG_PLAYER_SWITCH_SOUNDS", true);
            }

            // Có mục tiêu: bóp cò = bắn liên tiếp (chặn phát bắn thường)
            if (_marks.Count > 0)
            {
                Game.DisableControlThisFrame(GTA.Control.Attack);
                if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 24)) Stop(true);
                ModUtil.HelpText($"Da danh dau {_marks.Count}/{FocusRules.MaxMarks(_st.Level)} muc tieu - ~INPUT_ATTACK~ de ban lien tiep");
            }
        }

        private void RunExecution(Ped player, int now)
        {
            if (_effectsOn) Function.Call(Hash.SET_TIME_SCALE, FocusRules.TimeScale(_st.Level));
            if (now < _nextShot) return;
            if (_execQueue.Count == 0) return;
            Ped t = _execQueue[0];
            _execQueue.RemoveAt(0);
            if (t != null && t.Exists() && !t.IsDead && !player.IsDead)
            {
                Vector3 head = t.Bones[Bone.SkelHead].Position;
                player.Heading = (t.Position - player.Position).ToHeading();
                Function.Call(Hash.SET_PED_SHOOTS_AT_COORD, player, head.X, head.Y, head.Z, true);
                _execDone.Add(t);
            }
            _nextShot = now + 220;
            if (_execQueue.Count == 0)
            {
                // Kết thúc: thoát tập trung, tính XP cho mục tiêu đã hạ
                int kills = 0;
                foreach (Ped p in _execDone) if (p != null && p.Exists() && p.IsDead) kills++;
                _execDone.Clear();
                if (kills > 0) Gain(kills * FocusRules.XpPerMarkedKill);
                Stop(false);
            }
        }

        // ------------------------------------------------------------------ thanh năng lượng

        private void DrawBar(bool active)
        {
            float max = FocusRules.MaxEnergy(_st.Level), frac = _st.Energy / max;
            const float x = 0.5f, y = 0.93f, w = 0.16f, h = 0.009f;
            Function.Call(Hash.DRAW_RECT, x, y, w + 0.004f, h + 0.006f, 0, 0, 0, 160, false);
            Function.Call(Hash.DRAW_RECT, x - w / 2f + w * frac / 2f, y, w * frac, h, active ? 120 : 90, active ? 200 : 150, 255, active ? 230 : 150, false);
            Function.Call(Hash.SET_TEXT_FONT, 4);
            Function.Call(Hash.SET_TEXT_SCALE, 0.3f, 0.3f);
            Function.Call(Hash.SET_TEXT_COLOUR, 220, 235, 255, active ? 230 : 160);
            Function.Call(Hash.SET_TEXT_CENTRE, true);
            Function.Call(Hash.SET_TEXT_DROPSHADOW, 1, 0, 0, 0, 200);
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_TEXT, "STRING");
            int next = _st.Level < FocusRules.MaxLevel ? FocusRules.LevelXp[_st.Level] : 0;
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, $"TAP TRUNG  Cap {_st.Level}" + (next > 0 ? $"  ({_st.Xp}/{next} XP)" : "  (toi da)"));
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_TEXT, x, y - 0.035f, 0);
        }
    }
}
