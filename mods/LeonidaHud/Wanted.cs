using System;
using System.Drawing;
using GTA;
using GTA.Native;
using GtaMods.Shared;

namespace LeonidaHud
{
    // Sao truy nã + icon nhận diện; súng & đạn.
    public partial class Main
    {
        private static readonly string[] StatusIcons = { "status_look", "status_vehicle", "status_outfit", "status_weapon" };
        private readonly bool[] _status = new bool[4];
        private int _nextStatus;
        private string _weaponName = "", _ammoText = "";
        private uint _lastWeapon;
        private int _lastClip = -1, _lastAmmo = -1, _nextWeapon;

        private void DrawWanted(Ped me, float right, float y)
        {
            int level = Game.Player.WantedLevel;
            if (level <= 0) return;
            bool hiding = Function.Call<bool>(Hash.ARE_PLAYER_STARS_GREYED_OUT, Game.Player);
            const float s = 0.03f;
            float step = Draw.W(s * 1.1f);
            float x = right - Draw.W(s / 2f);
            // quầng đỏ "đập" theo nhịp khi đang bị đuổi
            float pulse = 0.5f + 0.5f * (float)Math.Sin(_now / 160.0);
            for (int i = 0; i < 5; i++) // ô 0..4 từ trái sang, sao sáng dồn về bên phải
            {
                float cx = x - (4 - i) * step;
                bool on = i >= 5 - level;
                if (on && !hiding) Icons.Draw("glow", cx, y + s / 2f, s * 2.2f, Color.FromArgb((int)(90 + 120 * pulse), 255, 40, 60));
                Color c;
                if (!on) c = Color.FromArgb(120, 255, 255, 255);
                else if (hiding) c = HudRules.Blink(_now) ? Color.White : Color.FromArgb(90, 255, 255, 255);
                else c = Color.White;
                if (!Icons.Draw(on ? "star" : "star_empty", cx, y + s / 2f, s, c))
                    Draw.Rect(cx, y + s / 2f, Draw.W(s * 0.6f), s * 0.6f, c); // thiếu icon: vẽ ô vuông
            }

            if (!_modStatus) return;
            if (_now >= _nextStatus)
            {
                _nextStatus = _now + 250;
                _status[0] = !ModUtil.PlayerMasked();                       // mặt bị nhìn thấy
                _status[1] = me.IsInVehicle();                               // xe bị nhận diện
                _status[2] = true;                                           // trang phục đã bị mô tả
                _status[3] = Function.Call<bool>(Hash.IS_PED_ARMED, me, 6); // đang cầm vũ khí lộ ra
            }
            float iy = y + s + 0.02f, ic = 0.022f;
            for (int i = 0; i < 4; i++)
            {
                float cx = right - Draw.W(ic / 2f) - (3 - i) * Draw.W(ic * 1.45f);
                Icons.Draw("circle", cx, iy, ic * 1.25f, _status[i] ? Color.FromArgb(230, 215, 40, 55) : Color.FromArgb(150, 60, 60, 70));
                Icons.Draw(StatusIcons[i], cx, iy, ic * 0.7f, _status[i] ? Color.White : Color.FromArgb(160, 200, 200, 200));
            }
        }

        private void DrawWeapon(Ped me, float right)
        {
            if (_now >= _nextWeapon)
            {
                _nextWeapon = _now + 150;
                Weapon w = me.Weapons.Current;
                uint hash = w != null ? (uint)w.Hash : 0u;
                if (w == null || w.Hash == WeaponHash.Unarmed) { _weaponName = ""; _lastWeapon = 0; }
                else
                {
                    if (hash != _lastWeapon) { _lastWeapon = hash; _weaponName = w.LocalizedName ?? ""; _lastClip = -2; }
                    int clip = w.AmmoInClip, ammo = w.Ammo;
                    if (clip != _lastClip || ammo != _lastAmmo)
                    {
                        _lastClip = clip; _lastAmmo = ammo;
                        bool melee = w.Group == WeaponGroup.Melee;
                        _ammoText = melee ? "" : clip + "  /  " + Math.Max(0, ammo - clip);
                    }
                }
            }
            if (_weaponName.Length == 0) return;
            float bottom = 1f - SafeMargin() - 0.03f;
            Draw.Text(_ammoText, right, bottom - 0.045f, 0.6f, _text, Draw.Align.Right);
            Draw.Text(_weaponName, right, bottom - 0.002f, 0.38f, _dim, Draw.Align.Right);
        }
    }
}
