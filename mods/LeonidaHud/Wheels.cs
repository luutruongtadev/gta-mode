using System;
using System.Collections.Generic;
using System.Drawing;
using GTA;
using GTA.Native;

namespace LeonidaHud
{
    // Vòng đổi súng (giữ TAB) và chọn đài radio (giữ Q trong xe).
    public partial class Main
    {
        private const int CtrlWeaponWheel = 37, CtrlRadioWheel = 85, CtrlLookX = 1, CtrlLookY = 2;
        private const int CtrlNext = 14, CtrlPrev = 15, CtrlScrollUp = 241, CtrlScrollDown = 242;

        private static readonly string[] CategoryName = { "Tay / Can chien", "Sung ngan", "Tieu lien", "Shotgun", "Sung truong", "Ban tia", "Hang nang", "Vu khi nem" };
        private static readonly string[] CategoryIcon = { "w_unarmed", "w_pistol", "w_smg", "w_shotgun", "w_rifle", "w_sniper", "w_heavy", "w_thrown" };

        private WeaponHash[] _allWeapons;
        private readonly List<WeaponHash>[] _cat = new List<WeaponHash>[8];
        private readonly int[] _catPick = new int[8];
        private readonly List<string> _stationNames = new List<string>();
        private readonly List<int> _stationIndex = new List<int>();
        private float _wheelTimeScale, _cx, _cy;
        private bool _weaponOpen, _radioOpen, _slowed, _wheelBroken;
        private int _wheelErrors, _watchUntil, _forced;
        private bool _tabWasDown, _slowWarned;
        private int _wheelSel, _radioSel;
        private string _selName = "", _selAmmo = "";

        private void InitWheels()
        {
            _wheelTimeScale = Math.Max(0.05f, Math.Min(1f, Settings.GetValue("Input", "WheelTimeScale", 0.25f)));
            _allWeapons = (WeaponHash[])Enum.GetValues(typeof(WeaponHash));
            for (int i = 0; i < 8; i++) _cat[i] = new List<WeaponHash>();
        }

        private static int CategoryOf(WeaponHash h)
        {
            switch ((WeaponGroup)Function.Call<uint>(Hash.GET_WEAPONTYPE_GROUP, (uint)h))
            {
                case WeaponGroup.Unarmed: case WeaponGroup.Melee: return 0;
                case WeaponGroup.Pistol: case WeaponGroup.Stungun: return 1;
                case WeaponGroup.SMG: case WeaponGroup.MG: return 2;
                case WeaponGroup.Shotgun: return 3;
                case WeaponGroup.AssaultRifle: return 4;
                case WeaponGroup.Sniper: return 5;
                case WeaponGroup.Heavy: return 6;
                case WeaponGroup.Thrown: case WeaponGroup.PetrolCan: case WeaponGroup.FireExtinguisher: return 7;
                default: return -1;
            }
        }

        /// <summary>Chậm thời gian khi mở vòng (WheelTimeScale = 1.0 thì không chậm). Luôn trả lại tốc độ thường khi đóng.</summary>
        private void SetSlow(bool on)
        {
            if (on && _wheelTimeScale < 0.999f) { Function.Call(Hash.SET_TIME_SCALE, _wheelTimeScale); _slowed = true; }
            else if (!on && _slowed) { Function.Call(Hash.SET_TIME_SCALE, 1f); _slowed = false; }
        }

        /// <summary>
        /// Chốt an toàn chống kẹt chậm thời gian sau khi bấm TAB / Q:
        ///  - mod này không mở vòng nào mà vẫn đang chậm -> trả về bình thường;
        ///  - trong 3 giây sau khi nhả TAB / Q, nếu thời gian của game vẫn chậm (do vòng gốc hoặc mod khác bị kẹt)
        ///    thì ép về 1.0 (trừ khi Michael / Franklin đang dùng kỹ năng đặc biệt).
        /// </summary>
        private void EnsureNormalTime()
        {
            if (_slowed && !_weaponOpen && !_radioOpen) SetSlow(false);

            bool down = Game.IsKeyPressed(System.Windows.Forms.Keys.Tab) || Game.IsKeyPressed(System.Windows.Forms.Keys.Q)
                        || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, CtrlWeaponWheel);
            if (_tabWasDown && !down) _watchUntil = _now + 3000;
            _tabWasDown = down;
            if (down || _weaponOpen || _radioOpen || _now > _watchUntil) return;
            if (Function.Call<bool>(Hash.IS_SPECIAL_ABILITY_ACTIVE, Game.Player, 0)) return;
            if (Game.TimeScale >= 0.99f) return;
            Function.Call(Hash.SET_TIME_SCALE, 1f);
            if (++_forced > 60 && !_slowWarned)
            {
                // có script khác liên tục làm chậm lại -> báo cho người chơi
                _slowWarned = true;
                GTA.UI.Notification.Show("~y~LeonidaHud:~s~ co mod khac dang lam cham thoi gian sau khi bam TAB / Q. Kiem tra va go mod HUD / vong sung khac (vd. ViceInterface.dll).");
            }
        }

        /// <summary>Gọi vòng chọn có bắt lỗi: lỗi thì đóng vòng, trả tốc độ thời gian; lỗi 3 lần thì tắt vòng (dùng vòng gốc của game).</summary>
        private bool UpdateWheelsSafe(Ped me)
        {
            if (_wheelBroken) return false;
            try { return UpdateWheels(me); }
            catch (Exception ex)
            {
                _weaponOpen = _radioOpen = false;
                SetSlow(false);
                if (++_wheelErrors >= 3)
                {
                    _wheelBroken = true;
                    GTA.UI.Notification.Show("~r~LeonidaHud:~s~ vong chon gap loi, da tat (dung vong goc). Loi: " + ex.GetType().Name + " - " + ex.Message);
                }
                return false;
            }
        }

        private static bool KeyboardInput() => Game.LastInputMethod == InputMethod.MouseAndKeyboard;

        /// <summary>Xử lý hai vòng chọn. Trả về true nếu một vòng đang mở (khi đó chỉ vẽ vòng).</summary>
        private bool UpdateWheels(Ped me)
        {
            bool inVeh = me.IsInVehicle();
            if (_modWheel && !_radioOpen)
            {
                Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, CtrlWeaponWheel, true);
                GTA.UI.Hud.HideComponentThisFrame(GTA.UI.HudComponent.WeaponWheel);
                GTA.UI.Hud.HideComponentThisFrame(GTA.UI.HudComponent.WeaponWheelStats);
                bool held = Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, CtrlWeaponWheel) && !me.IsDead && !Game.IsControlPressed(GTA.Control.Aim)
                            && (!KeyboardInput() || Game.IsKeyPressed(System.Windows.Forms.Keys.Tab));
                if (held && !_weaponOpen) OpenWeaponWheel(me);
                else if (!held && _weaponOpen) CloseWeaponWheel(me, true);
                if (_weaponOpen) { DrawWeaponWheel(me); return true; }
            }
            if (_modRadio && inVeh && !_weaponOpen)
            {
                Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, CtrlRadioWheel, true);
                GTA.UI.Hud.HideComponentThisFrame((GTA.UI.HudComponent)16);
                bool held = Function.Call<bool>(Hash.IS_DISABLED_CONTROL_PRESSED, 0, CtrlRadioWheel)
                            && (!KeyboardInput() || Game.IsKeyPressed(System.Windows.Forms.Keys.Q));
                if (held && !_radioOpen) OpenRadio();
                else if (!held && _radioOpen) CloseRadio(me, true);
                if (_radioOpen) { DrawRadio(); return true; }
            }
            else if (_radioOpen) CloseRadio(me, false);
            return false;
        }

        private void CloseWheels()
        {
            SetSlow(false);
            if (_weaponOpen) CloseWeaponWheel(Game.Player.Character, false);
            if (_radioOpen) CloseRadio(Game.Player.Character, false);
        }

        private void DisableLook()
        {
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, CtrlLookX, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, CtrlLookY, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 24, true);  // bắn
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 25, true);  // ngắm
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, CtrlNext, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, CtrlPrev, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 16, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 17, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 81, true);  // radio kế tiếp trong xe
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 82, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 99, true);  // đổi súng trong xe
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 100, true);
        }

        /// <summary>Con trỏ ảo theo chuột / cần phải, trả về ô đang chỉ (-1 nếu ở tâm).</summary>
        private int PointerSector(int count)
        {
            float nx = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, CtrlLookX);
            float ny = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, CtrlLookY);
            _cx = Math.Max(-1f, Math.Min(1f, _cx + nx * 3f));
            _cy = Math.Max(-1f, Math.Min(1f, _cy + ny * 3f));
            return HudRules.WheelSector(_cx, _cy, count, 0.45f);
        }

        private static int ScrollDelta()
        {
            if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, CtrlScrollUp) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 16)) return -1;
            if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, CtrlScrollDown) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 17)) return 1;
            return 0;
        }

        private static void Sound(string name) => Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, name, "HUD_FRONTEND_DEFAULT_SOUNDSET", true);

        // ------------------------------------------------------------------ vòng đổi súng

        private void OpenWeaponWheel(Ped me)
        {
            for (int i = 0; i < 8; i++) { _cat[i].Clear(); _catPick[i] = 0; }
            WeaponHash cur = me.Weapons.Current != null ? me.Weapons.Current.Hash : WeaponHash.Unarmed;
            for (int i = 0; i < _allWeapons.Length; i++)
            {
                WeaponHash h = _allWeapons[i];
                if (h != WeaponHash.Unarmed && !me.Weapons.HasWeapon(h)) continue;
                int c = CategoryOf(h);
                if (c < 0 || _cat[c].Contains(h)) continue;
                if (h == cur) _catPick[c] = _cat[c].Count;
                _cat[c].Add(h);
            }
            _wheelSel = Math.Max(0, CategoryOf(cur));
            _cx = _cy = 0f;
            _weaponOpen = true;
            SetSlow(true);
            RefreshWheelText(me);
            Sound("SELECT");
        }

        private void CloseWeaponWheel(Ped me, bool equip)
        {
            _weaponOpen = false;
            SetSlow(false);
            if (!equip || me == null || !me.Exists()) return;
            List<WeaponHash> list = _cat[_wheelSel];
            if (list.Count == 0) return;
            WeaponHash h = list[_catPick[_wheelSel] % list.Count];
            if (me.Weapons.Current == null || me.Weapons.Current.Hash != h) me.Weapons.Select(h, true);
        }

        private void RefreshWheelText(Ped me)
        {
            List<WeaponHash> list = _cat[_wheelSel];
            if (list.Count == 0) { _selName = "(Trong)"; _selAmmo = ""; return; }
            WeaponHash h = list[_catPick[_wheelSel] % list.Count];
            _selName = Game.GetLocalizedString(Weapon.GetDisplayNameFromHash(h));
            if (string.IsNullOrEmpty(_selName)) _selName = h.ToString();
            int c = CategoryOf(h);
            if (c == 0 && h == WeaponHash.Unarmed) _selAmmo = "";
            else if (c == 0) _selAmmo = "";
            else
            {
                Weapon w = me.Weapons[h];
                _selAmmo = w != null ? (w.AmmoInClip + " / " + Math.Max(0, w.Ammo - w.AmmoInClip)) : "";
            }
        }

        private void DrawWeaponWheel(Ped me)
        {
            DisableLook();
            int sec = PointerSector(8);
            if (sec >= 0 && sec != _wheelSel) { _wheelSel = sec; RefreshWheelText(me); Sound("NAV_LEFT_RIGHT"); }
            int d = ScrollDelta();
            if (d != 0 && _cat[_wheelSel].Count > 1)
            {
                _catPick[_wheelSel] = (_catPick[_wheelSel] + d + _cat[_wheelSel].Count) % _cat[_wheelSel].Count;
                RefreshWheelText(me);
                Sound("NAV_UP_DOWN");
            }

            Draw.Rect(0.5f, 0.5f, 1f, 1f, Color.FromArgb(110, 10, 6, 20));
            const float r = 0.27f, slot = 0.1f;
            for (int i = 0; i < 8; i++)
            {
                double a = (-90.0 + i * 45.0) * Math.PI / 180.0;
                float x = 0.5f + Draw.W((float)Math.Cos(a) * r), y = 0.5f + (float)Math.Sin(a) * r;
                bool sel = i == _wheelSel, has = _cat[i].Count > 0;
                Icons.Draw("circle", x, y, slot * (sel ? 1.12f : 1f), sel ? _accent : Color.FromArgb(185, 22, 16, 34));
                Icons.Draw(CategoryIcon[i], x, y, slot * 0.6f, has ? (sel ? Color.FromArgb(255, 25, 15, 35) : _text) : Color.FromArgb(90, 255, 255, 255));
                if (_cat[i].Count > 1) Draw.Text(_cat[i].Count.ToString(), x + Draw.W(slot * 0.38f), y - slot * 0.5f, 0.3f, _text, Draw.Align.Center);
            }
            Icons.Draw("circle", 0.5f, 0.5f, 0.2f, Color.FromArgb(215, 14, 10, 24));
            Draw.Text(CategoryName[_wheelSel], 0.5f, 0.45f, 0.3f, _accent, Draw.Align.Center);
            Draw.Text(_selName, 0.5f, 0.475f, 0.42f, _text, Draw.Align.Center);
            if (_selAmmo.Length > 0) Draw.Text(_selAmmo, 0.5f, 0.51f, 0.38f, _dim, Draw.Align.Center);
            if (_cat[_wheelSel].Count > 1)
                Draw.Text((_catPick[_wheelSel] % _cat[_wheelSel].Count + 1) + " / " + _cat[_wheelSel].Count + "  (cuon chuot)", 0.5f, 0.54f, 0.28f, _dim, Draw.Align.Center);
        }

        // ------------------------------------------------------------------ chọn đài radio

        private void OpenRadio()
        {
            _stationNames.Clear();
            _stationIndex.Clear();
            _stationNames.Add("Tat radio");
            _stationIndex.Add(-1);
            int n = Function.Call<int>(Hash.GET_NUM_UNLOCKED_RADIO_STATIONS);
            for (int i = 0; i < n && i < 40; i++)
            {
                string label = Function.Call<string>(Hash.GET_RADIO_STATION_NAME, i);
                if (string.IsNullOrEmpty(label)) continue;
                string name = Game.GetLocalizedString(label);
                _stationNames.Add(string.IsNullOrEmpty(name) ? label : name);
                _stationIndex.Add(i);
            }
            int cur = Function.Call<int>(Hash.GET_PLAYER_RADIO_STATION_INDEX);
            _radioSel = Math.Max(0, _stationIndex.IndexOf(cur >= 255 ? -1 : cur));
            _cx = _cy = 0f;
            _radioOpen = true;
            SetSlow(true);
            Sound("SELECT");
        }

        private void CloseRadio(Ped me, bool tune)
        {
            _radioOpen = false;
            SetSlow(false);
            if (!tune || _radioSel < 0 || _radioSel >= _stationIndex.Count) return;
            Vehicle v = me?.CurrentVehicle;
            int idx = _stationIndex[_radioSel];
            if (idx < 0) { if (v != null) Function.Call(Hash.SET_VEH_RADIO_STATION, v, "OFF"); }
            else Function.Call(Hash.SET_RADIO_TO_STATION_INDEX, idx);
        }

        /// <summary>Dải đài radio ở giữa phía trên: rê chuột trái / phải hoặc cuộn để chọn, thả Q để chuyển.</summary>
        private void DrawRadio()
        {
            DisableLook();
            int count = _stationNames.Count;
            float nx = Function.Call<float>(Hash.GET_DISABLED_CONTROL_NORMAL, 0, CtrlLookX);
            _cx += nx * 4f;
            int step = 0;
            if (_cx > 1f) { step = 1; _cx = 0f; } else if (_cx < -1f) { step = -1; _cx = 0f; }
            if (step == 0) step = ScrollDelta();
            if (step != 0 && count > 0) { _radioSel = (_radioSel + step + count) % count; Sound("NAV_LEFT_RIGHT"); }

            float top = SafeMargin() + 0.05f, cardH = 0.09f, cardW = Draw.W(0.13f);
            Draw.Rect(0.5f, top + cardH / 2f, 1f, cardH + 0.06f, Color.FromArgb(120, 10, 6, 20));
            for (int k = -3; k <= 3; k++)
            {
                if (count == 0) break;
                int i = ((_radioSel + k) % count + count) % count;
                float x = 0.5f + k * (cardW + Draw.W(0.01f));
                bool sel = k == 0;
                int alpha = sel ? 255 : 160 - Math.Abs(k) * 30;
                float h = sel ? cardH : cardH * 0.82f;
                Draw.Box(x - cardW / 2f, top + (cardH - h) / 2f, cardW, h, sel ? Color.FromArgb(235, _accent.R, _accent.G, _accent.B) : Color.FromArgb(alpha, 22, 16, 34));
                Icons.Draw("radio", x, top + cardH * 0.35f, 0.03f, sel ? Color.FromArgb(255, 25, 15, 35) : Color.FromArgb(alpha, 255, 255, 255));
                Draw.Text(_stationNames[i], x, top + cardH * 0.55f, sel ? 0.34f : 0.28f, sel ? Color.FromArgb(255, 25, 15, 35) : Color.FromArgb(alpha, 240, 240, 250), Draw.Align.Center, 4, !sel);
            }
            Draw.Text("Re chuot / cuon de chon - tha Q de chuyen dai", 0.5f, top + cardH + 0.02f, 0.3f, _dim, Draw.Align.Center);
        }
    }
}
