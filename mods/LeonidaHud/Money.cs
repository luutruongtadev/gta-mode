using System;
using System.Drawing;
using System.IO;
using GTA;
using GtaMods.Shared;

namespace LeonidaHud
{
    // Khối tiền: ví + ngân hàng (góc trên phải), báo tiền thay đổi vài giây.
    public partial class Main
    {
        private readonly WalletModel _wallet = new WalletModel();
        private ScriptSettings _data;
        private long _walletCap, _bankFrom, _walletStart;
        private int _moneyShownAt = -100000, _deltaAt = -100000, _nextMoneyCheck, _saveAt;
        private long _lastDelta;
        private int _character;
        private string _walletText = "", _bankText = "", _deltaText = "";
        private bool _dirty;

        private void InitMoney()
        {
            _walletCap = Settings.GetValue("Money", "WalletCap", 20000);
            _bankFrom = Settings.GetValue("Money", "BankDepositFrom", 2500);
            _walletStart = Settings.GetValue("Money", "WalletStart", 1000);
            _data = ScriptSettings.Load(Path.Combine(BaseDirectory, "LeonidaHud.data.ini"));
        }

        private void LoadCharacter(int model, long gameMoney)
        {
            _character = model;
            string key = "C" + ((uint)model).ToString();
            long w = _data.GetValue("Money", key + "_Wallet", -1L), b = _data.GetValue("Money", key + "_Bank", -1L);
            if (ModBus.BankBalance is int eco) _wallet.Set(gameMoney, eco); // có mod Economy: dùng số dư thật
            else if (w < 0 || b < 0) _wallet.Start(gameMoney, _walletStart);
            else
            {
                _wallet.Set(w, b);
                _wallet.Sync(gameMoney, _walletCap, _bankFrom); // tiền đổi khi mod không chạy -> dồn vào ví / ngân hàng theo luật
            }
            _dirty = true;
            RefreshMoneyText();
        }

        private void UpdateMoney()
        {
            if (_now < _nextMoneyCheck) return;
            _nextMoneyCheck = _now + 100;
            int model = Game.Player.Character.Model.Hash;
            long money = Game.Player.Money;
            if (model != _character) { SaveMoney(true); LoadCharacter(model, money); return; }

            long delta;
            if (ModBus.BankBalance is int bank)
            {
                // Có mod Economy: ví = tiền trong game, ngân hàng = số dư của Economy
                delta = money + bank - _wallet.Total;
                if (money != _wallet.Wallet || bank != _wallet.Bank) _wallet.Set(money, bank);
            }
            else
            {
                delta = _wallet.Sync(money, _walletCap, _bankFrom);
                if (delta != 0) { _dirty = true; if (_saveAt == 0) _saveAt = _now + 10000; }
            }
            if (delta != 0)
            {
                _lastDelta = delta;
                _deltaText = HudRules.Delta(delta);
                _deltaAt = _moneyShownAt = _now;
                RefreshMoneyText();
            }
            if (_saveAt != 0 && _now >= _saveAt) SaveMoney(false);
        }

        private void RefreshMoneyText()
        {
            _walletText = HudRules.Money(_wallet.Wallet);
            _bankText = HudRules.Money(_wallet.Bank);
        }

        private void SaveMoney(bool force)
        {
            _ = force;
            _saveAt = 0;
            if (!_dirty || _character == 0 || ModBus.BankBalance != null) return;
            try
            {
                string key = "C" + ((uint)_character).ToString();
                _data.SetValue("Money", key + "_Wallet", _wallet.Wallet);
                _data.SetValue("Money", key + "_Bank", _wallet.Bank);
                _data.Save();
                _dirty = false;
            }
            catch (Exception) { /* lỗi ghi file: thử lại lần sau */ }
        }

        /// <summary>Vẽ khối tiền, trả về y phía dưới để xếp phần tiếp theo.</summary>
        private float DrawMoney(float right, float y)
        {
            if (Game.IsKeyPressed(_moneyKey)) _moneyShownAt = _now;
            int alpha = _alwaysMoney ? 255 : HudRules.PopupAlpha(_now - _moneyShownAt, _popupMs, 600);
            if (alpha == 0) return y;

            const float ic = 0.03f, row = 0.04f;
            Color txt = Draw.Fade(_text, alpha);
            // Ví
            Icons.Draw("circle", right - Draw.W(ic / 2f), y + ic / 2f, ic, Draw.Fade(Color.FromArgb(255, 110, 215, 120), alpha));
            Icons.Ring(HudRules.Ratio(_wallet.Wallet, _walletCap), right - Draw.W(ic / 2f), y + ic / 2f, ic * 1.25f, Draw.Fade(Color.White, alpha));
            Icons.Draw("wallet", right - Draw.W(ic / 2f), y + ic / 2f, ic * 0.55f, Draw.Fade(Color.FromArgb(255, 20, 40, 25), alpha));
            Draw.Text(_walletText, right - Draw.W(ic * 1.35f), y - 0.004f, 0.55f, txt, Draw.Align.Right);
            y += row;
            // Ngân hàng
            Icons.Draw("circle", right - Draw.W(ic / 2f), y + ic / 2f, ic, Draw.Fade(Color.FromArgb(255, 170, 120, 245), alpha));
            Icons.Draw("bank", right - Draw.W(ic / 2f), y + ic / 2f, ic * 0.55f, Draw.Fade(Color.FromArgb(255, 30, 20, 50), alpha));
            Draw.Text(_bankText, right - Draw.W(ic * 1.35f), y - 0.004f, 0.55f, txt, Draw.Align.Right);
            y += row;
            // Tiền vừa thay đổi
            int da = HudRules.PopupAlpha(_now - _deltaAt, _popupMs, 600);
            if (da > 0)
            {
                Draw.Text(_deltaText, right - Draw.W(ic * 1.35f), y - 0.006f, 0.48f, Draw.Fade(_lastDelta >= 0 ? _green : _red, da), Draw.Align.Right);
                y += 0.032f;
            }
            return y + 0.006f;
        }
    }
}
