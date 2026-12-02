using System;
using System.Drawing;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace Backpack
{
    /// <summary>
    /// Chỉnh vị trí túi ngay trong game (menu F7 → "Chinh vi tri tui"):
    ///  ↑ ↓ chọn trục, ← → đổi giá trị (giữ Shift: chỉnh tinh), R về mặc định, Enter lưu, Backspace hủy.
    /// Lưu riêng theo nhân vật + loại túi trong GtaMods.save.ini (mục BackpackFit) – vì Michael, Franklin, Trevor dáng người khác nhau.
    /// </summary>
    public partial class Main
    {
        private const string FitSection = "BackpackFit";
        private static readonly int[] FitBlockedControls = { 27, 172, 173, 174, 175, 176, 177, 199, 200, 45 }; // điện thoại, menu, nạp đạn (R)

        private bool _fitting;
        private int _fitField, _fitBag;
        private float[] _fit, _fitBefore;
        private TextElement[] _fitText;

        private static string FitKey(string character, int bagId) => character + ".Bag" + bagId;

        /// <summary>Vị trí gắn túi: đã chỉnh trong game (theo nhân vật) hoặc mặc định trong Backpack.ini.</summary>
        private float[] FitFor(BagType b) =>
            BagRules.ParseFit(SaveManager.Get(FitSection, FitKey(Character.Current, b.Id), "")) ?? BagRules.DefaultFit(b);

        private void AttachBag(Ped player, BagType b, float[] f)
        {
            Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, _prop, player, Function.Call<int>(Hash.GET_PED_BONE_INDEX, player, b.Bone),
                f[0], f[1], f[2], f[3], f[4], f[5], true, true, false, true, 1, true);
        }

        private void StartFit()
        {
            BagType b = BagRules.ById(_worn);
            if (b == null) { Notification.Show("~o~Chua deo tui."); return; }
            Ped player = ModUtil.PlayerPed;
            if (player.IsInVehicle()) { Notification.Show("~o~Xuong xe de chinh tui."); return; }
            _pool.HideAll();
            UpdateProp(player);
            if (_prop == null || !_prop.Exists()) { Notification.Show("~o~Khong hien duoc tui (tat ShowBagOnBody hoac thieu model)."); return; }
            _fitBag = b.Id;
            _fit = FitFor(b);
            _fitBefore = (float[])_fit.Clone();
            _fitField = 0;
            _fitting = true;
            if (_fitText == null)
            {
                _fitText = new TextElement[8];
                for (int i = 0; i < _fitText.Length; i++)
                    _fitText[i] = new TextElement("", new PointF(40f, 260f + i * 26f), 0.36f, Color.White, GTA.UI.Font.ChaletLondon) { Outline = true };
            }
        }

        private void EndFit(bool save)
        {
            if (!_fitting) return;
            _fitting = false;
            BagType b = BagRules.ById(_fitBag);
            if (b == null) return;
            if (save)
            {
                SaveManager.Set(FitSection, FitKey(Character.Current, b.Id), BagRules.FormatFit(_fit));
                SaveManager.Flush();
                Notification.Show($"~g~Da luu vi tri {b.Name}~s~ cho {Character.Current}.");
            }
            else if (_prop != null && _prop.Exists() && _propBag == b.Id) AttachBag(ModUtil.PlayerPed, b, _fitBefore);
        }

        /// <summary>Mỗi frame khi đang chỉnh: khóa phím trùng, vẽ bảng thông số. Trả true khi đang chỉnh.</summary>
        private bool TickFit(Ped player)
        {
            if (!_fitting) return false;
            if (player.IsDead || player.IsInVehicle() || _worn != _fitBag || _prop == null || !_prop.Exists()) { EndFit(false); return false; }
            foreach (int c in FitBlockedControls) Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, c, true);
            ModUtil.HelpText("Chinh tui: ~b~Len/Xuong~s~ chon truc  ~b~Trai/Phai~s~ doi (Shift: tinh)~n~~b~R~s~ mac dinh  ~b~Enter~s~ luu  ~b~Backspace~s~ huy");
            _fitText[0].Caption = "~y~VI TRI TUI~s~ - " + BagRules.ById(_fitBag).Name + " (" + Character.Current + ")";
            for (int i = 0; i < 6; i++)
                _fitText[i + 1].Caption = (i == _fitField ? "~g~> " : "   ") + BagRules.FitNames[i] + ": " +
                                          _fit[i].ToString(i < 3 ? "0.000" : "0", System.Globalization.CultureInfo.InvariantCulture) + (i < 3 ? " m" : " do");
            _fitText[7].Caption = "~c~Xoay camera ra sau lung de nhin ro";
            for (int i = 0; i < _fitText.Length; i++) _fitText[i].Draw();
            return true;
        }

        /// <summary>Phím khi đang chỉnh túi. Trả true nếu đã xử lý.</summary>
        private bool FitKeyDown(KeyEventArgs e)
        {
            if (!_fitting) return false;
            BagType b = BagRules.ById(_fitBag);
            switch (e.KeyCode)
            {
                case Keys.Up: _fitField = (_fitField + 5) % 6; break;
                case Keys.Down: _fitField = (_fitField + 1) % 6; break;
                case Keys.Left: BagRules.Nudge(_fit, _fitField, -1, e.Shift); break;
                case Keys.Right: BagRules.Nudge(_fit, _fitField, 1, e.Shift); break;
                case Keys.R: _fit = BagRules.DefaultFit(b); break;
                case Keys.Enter: EndFit(true); return true;
                case Keys.Back: case Keys.Escape: EndFit(false); return true;
                default: return true; // nuốt phím khác khi đang chỉnh
            }
            if (b != null && _prop != null && _prop.Exists()) AttachBag(ModUtil.PlayerPed, b, _fit);
            return true;
        }
    }
}
