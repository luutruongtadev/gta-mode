using System;
using System.Collections.Generic;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;
using LemonUI.Menus;

namespace Economy
{
    /// <summary>
    /// App BuckUp trên điện thoại (F2) – ví điện tử kiểu ngân hàng di động:
    ///  - Số dư Tài khoản chính (thanh toán) + Tiết kiệm (chỉ tiết kiệm có lãi mỗi ngày, mod khác không trừ được).
    ///  - Lịch sử 30 giao dịch gần nhất (nạp/rút, thanh toán của mod khác, tiền nhận, chuyển khoản).
    ///  - Gửi / nhận tiền giữa Michael, Franklin, Trevor (tài khoản thật trong Economy.data.ini).
    ///  - Tìm ATM gần nhất, rút tiền qua app (có phí).
    /// Dữ liệu: Economy.data.ini, mục theo nhân vật, khóa "Savings" và "History".
    /// </summary>
    public partial class Main
    {
        private static readonly string[] Characters = { "Michael", "Franklin", "Trevor" };
        private static readonly int[] TransferAmounts = { 100, 500, 1000, 5000, 10000 };

        private int _savings;
        private List<BuckTx> _history = new List<BuckTx>();
        private float _transferFeePercent;
        private bool _notifyIncoming;
        private string _page = "home";

        // Điện thoại iFruit gốc: đang cầm thì bấm phím này để mở BuckUp
        private Keys _ifruitKey;
        private bool _ifruitHint, _ifruitUp;
        private NativeMenu _buckMenu; // dự phòng khi không cài SmartPhone

        // Ô app BuckUp trên màn hình chính iFruit (cần thư viện iFruit Jailbreak, không có thì bỏ qua)
        private IFruitBridge _ifruitApp;
        private readonly List<Action> _ifruitActions = new List<Action>();
        private readonly List<string> _ifruitTexts = new List<string>();
        private readonly List<bool> _ifruitEnabled = new List<bool>();

        // Giao dịch mới nhất cho LeonidaHud vẽ thông báo kiểu GTA 6
        private int _txSeq, _txAmount;
        private string _txLabel = "";

        private void InitBuckUp()
        {
            _transferFeePercent = Settings.GetValue("BuckUp", "TransferFeePercent", 0f);
            _notifyIncoming = Settings.GetValue("BuckUp", "NotifyIncoming", true);
            _ifruitKey = Settings.GetValue("BuckUp", "IFruitKey", Keys.B);
            _ifruitHint = Settings.GetValue("BuckUp", "IFruitHint", true);
            ModBus.RegisterPhoneApp("bank", "BuckUp", unchecked((int)0xFF1DB954), BankAppItems);
            ModBus.RegisterFunc("BuckUp.TxSeq", () => _txSeq);
            ModBus.RegisterFunc("BuckUp.Tx", () => _txAmount + "|" + _txLabel);
            if (Settings.GetValue("BuckUp", "IFruitHomeApp", true))
                _ifruitApp = new IFruitBridge("Economy", "BuckUp", Settings.GetValue("BuckUp", "IFruitAppIcon", "Save"),
                    IFruitAppOpened, IFruitAppSelect, IFruitAppBack);
            _buckMenu = new NativeMenu("BuckUp", "Vi dien tu");
            _buckMenu.BannerText.Color = System.Drawing.Color.White;
            _pool.Add(_buckMenu);
        }

        private void ShutdownBuckUp()
        {
            _ifruitApp?.Shutdown();
            ModBus.UnregisterPhoneApp("bank");
            ModBus.UnregisterFunc("BuckUp.TxSeq");
            ModBus.UnregisterFunc("BuckUp.Tx");
        }

        /// <summary>Thông báo giao dịch thành công. Có LeonidaHud thì để LeonidaHud vẽ kiểu GTA 6, không hiện thông báo thường.</summary>
        private static void Say(string text)
        {
            if (!ModBus.HasFlag("LeonidaHud.BuckToast")) Notification.Show(text);
        }

        // ------------------------------------------------------------------ iFruit (điện thoại gốc)

        private void TickIFruit()
        {
            _ifruitUp = Function.Call<bool>(Hash.CAN_PHONE_BE_SEEN_ON_SCREEN);
            // Đã có ô app trên màn hình chính thì không cần dòng nhắc phím B
            if (_ifruitUp && _ifruitHint && !_buckMenu.Visible && (_ifruitApp == null || !_ifruitApp.Active))
                ModUtil.HelpText($"Bam {_ifruitKey}: mo app ~g~BuckUp");
        }

        /// <summary>Chạy mỗi frame, kể cả khi đang là nhân vật khác (thư viện cần Update liên tục để điện thoại không bị kẹt).</summary>
        private void TickIFruitApp() => _ifruitApp?.Tick(Game.GameTime);

        private void IFruitAppOpened()
        {
            _page = "home";
            RebuildIFruitApp(false);
        }

        private void IFruitAppSelect(int row)
        {
            if (row < 0 || row >= _ifruitActions.Count || _ifruitActions[row] == null) return;
            int countBefore = _ifruitActions.Count;
            string pageBefore = _page;
            _ifruitActions[row]();
            // Cùng trang, cùng số dòng: giữ dòng đang chọn (vd. bấm chuyển tiền nhiều lần)
            RebuildIFruitApp(_page == pageBefore && _ifruitActions.Count == countBefore, row);
        }

        private void IFruitAppBack()
        {
            if (_page != "home") { _page = "home"; RebuildIFruitApp(false); }
            else _ifruitApp.Close();
        }

        private void RebuildIFruitApp(bool keep, int keepRow = 0)
        {
            _ifruitActions.Clear();
            _ifruitTexts.Clear();
            _ifruitEnabled.Clear();
            int first = -1;
            foreach (var it in BankAppItems())
            {
                bool action = it.Item3 != null;
                if (action && first < 0) first = _ifruitTexts.Count;
                _ifruitActions.Add(it.Item3);
                _ifruitTexts.Add(BuckRules.PhoneRow(it.Item1, it.Item2, action));
                _ifruitEnabled.Add(action);
            }
            string header = _character != null && CharacterKey() != "Other" ? "BuckUp - " + _character : "BuckUp";
            _ifruitApp.SetRows(_ifruitTexts, _ifruitEnabled, keep ? keepRow : Math.Max(0, first), header);
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _ifruitKey || !_ifruitUp || CharacterKey() == "Other") return;
            if (_ifruitApp != null && _ifruitApp.IsOpen) return; // đang ở trong ô app BuckUp của iFruit
            if (!Function.Call<bool>(Hash.CAN_PHONE_BE_SEEN_ON_SCREEN)) return;
            Function.Call(Hash.DESTROY_MOBILE_PHONE); // cất iFruit
            _ifruitUp = false;
            _page = "home";
            // Có SmartPhone: mở thẳng app BuckUp trong điện thoại F2. Không có: menu dự phòng.
            if (!ModBus.CallFunc("Phone.OpenApp", "bank", false)) OpenBuckMenu();
        }

        private void OpenBuckMenu()
        {
            RebuildBuckMenu();
            _buckMenu.Visible = true;
        }

        private void RebuildBuckMenu()
        {
            _buckMenu.Clear();
            foreach (var it in BankAppItems())
            {
                string title = it.Item1 ?? "";
                if (title.StartsWith("---")) { _buckMenu.Add(new NativeSeparatorItem(title.Trim('-', ' '))); continue; }
                var item = new NativeItem(title, it.Item2 ?? "");
                if (it.Item3 == null) item.Enabled = false;
                else
                {
                    Action act = it.Item3;
                    item.Activated += (s, e) =>
                    {
                        int keep = _buckMenu.SelectedIndex, countBefore = _buckMenu.Items.Count;
                        act();
                        RebuildBuckMenu();
                        // Cùng trang (số dòng không đổi) thì giữ dòng đang chọn, sang trang khác thì về đầu
                        if (_buckMenu.Items.Count == countBefore && keep < countBefore) _buckMenu.SelectedIndex = keep;
                    };
                }
                _buckMenu.Add(item);
            }
        }

        private void LoadBuckUp()
        {
            _savings = Math.Max(0, _data.GetValue(_character, "Savings", 0));
            _history = BuckRules.Decode(_data.GetValue(_character, "History", ""));
            _page = "home";
        }

        private void SaveBuckUp()
        {
            _data.SetValue(_character, "Savings", _savings);
            _data.SetValue(_character, "History", BuckRules.Encode(_history));
        }

        private static string Now()
        {
            DateTime d = World.CurrentDate;
            return $"{d.Day:00}/{d.Month:00} {d.Hour:00}:{d.Minute:00}";
        }

        private void Log(int amount, string label)
        {
            if (amount == 0) return;
            BuckRules.Add(_history, amount, label, Now());
            _txSeq++;
            _txAmount = amount;
            _txLabel = BuckRules.Clean(label);
        }

        private void EnsureCharacter()
        {
            if (CharacterKey() != "Other" && _character != CharacterKey()) LoadCharacter();
        }

        // ------------------------------------------------------------------ app

        private List<Tuple<string, string, Action>> BankAppItems()
        {
            EnsureCharacter();
            var l = new List<Tuple<string, string, Action>>();
            if (_character == null || CharacterKey() == "Other")
            {
                l.Add(Tuple.Create("BuckUp", "Chi dung duoc voi Michael, Franklin, Trevor", (Action)null));
                return l;
            }
            switch (_page)
            {
                case "send": SendPage(l); break;
                case "receive": ReceivePage(l); break;
                case "save": SavingsPage(l); break;
                case "history": HistoryPage(l); break;
                case "cash": CashPage(l); break;
                default: HomePage(l); break;
            }
            return l;
        }

        private static Tuple<string, string, Action> Row(string title, string sub, Action act = null) => Tuple.Create(title, sub, act);

        private Action Go(string page) => () => _page = page;

        private void BackRow(List<Tuple<string, string, Action>> l) => l.Add(Row("< Quay lai", "Ve man hinh chinh BuckUp", Go("home")));

        private void HomePage(List<Tuple<string, string, Action>> l)
        {
            l.Add(Row("--- " + _character, null));
            l.Add(Row("Tai khoan chinh", $"${_bank:N0}  (dung de thanh toan)"));
            l.Add(Row("Tiet kiem", $"${_savings:N0}  (lai {_interestPercent:0.##}%/ngay)"));
            l.Add(Row("Tien mat trong vi", $"${Game.Player.Money:N0}"));
            l.Add(Row("--- Chuc nang", null));
            l.Add(Row("Gui tien", "Chuyen cho Michael / Franklin / Trevor", Go("send")));
            l.Add(Row("Nhan tien", "Xin tien tu tai khoan nhan vat khac", Go("receive")));
            l.Add(Row("Tiet kiem", "Chuyen qua lai, an toan va co lai", Go("save")));
            l.Add(Row("Lich su", _history.Count == 0 ? "Chua co giao dich" : $"{_history.Count} giao dich gan nhat", Go("history")));
            l.Add(Row("Tien mat & ATM", "Tim ATM, rut tien qua app", Go("cash")));
            if (_history.Count > 0)
            {
                l.Add(Row("--- Gan day", null));
                for (int i = 0; i < _history.Count && i < 3; i++) TxRow(l, _history[i]);
            }
        }

        private void TxRow(List<Tuple<string, string, Action>> l, BuckTx t) =>
            l.Add(Row((t.Amount > 0 ? "~g~" : "~r~") + BuckRules.Signed(t.Amount) + "~s~  " + t.Label, t.When));

        private void HistoryPage(List<Tuple<string, string, Action>> l)
        {
            BackRow(l);
            l.Add(Row("--- Lich su giao dich", null));
            if (_history.Count == 0) l.Add(Row("Chua co giao dich", ""));
            foreach (var t in _history) TxRow(l, t);
        }

        private void SendPage(List<Tuple<string, string, Action>> l)
        {
            BackRow(l);
            l.Add(Row("Tai khoan chinh", $"${_bank:N0}"));
            foreach (string who in Characters)
            {
                if (who == _character) continue;
                l.Add(Row("--- Gui cho " + who, null));
                foreach (int amount in TransferAmounts)
                {
                    int fee = TransferFee(amount);
                    string to = who; int a = amount;
                    l.Add(Row($"Gui ${amount:N0}", fee > 0 ? $"Phi ${fee}" : "Mien phi", () => SendTo(to, a)));
                }
            }
        }

        private void ReceivePage(List<Tuple<string, string, Action>> l)
        {
            BackRow(l);
            foreach (string who in Characters)
            {
                if (who == _character) continue;
                int theirs = _data.GetValue(who, "Initialized", false) ? _data.GetValue(who, "Bank", 0) : 0;
                l.Add(Row("--- Xin tu " + who, null));
                l.Add(Row("So du cua " + who, $"${theirs:N0}"));
                foreach (int amount in TransferAmounts)
                {
                    string from = who; int a = amount;
                    l.Add(Row($"Xin ${amount:N0}", "Tien vao tai khoan chinh", () => RequestFrom(from, a)));
                }
            }
        }

        private void SavingsPage(List<Tuple<string, string, Action>> l)
        {
            BackRow(l);
            l.Add(Row("Tai khoan chinh", $"${_bank:N0}"));
            l.Add(Row("Tiet kiem", $"${_savings:N0}"));
            l.Add(Row("Lai moi ngay", $"~ ${BuckRules.DailyInterest(_savings, _interestPercent):N0}  ({_interestPercent:0.##}%)"));
            l.Add(Row("--- Gui vao tiet kiem", null));
            foreach (int amount in TransferAmounts)
            {
                int a = amount;
                l.Add(Row($"Gui ${amount:N0}", "Tu tai khoan chinh", () => MoveToSavings(a)));
            }
            l.Add(Row("Gui tat ca", "Toan bo tai khoan chinh", () => MoveToSavings(_bank)));
            l.Add(Row("--- Rut ve tai khoan chinh", null));
            foreach (int amount in TransferAmounts)
            {
                int a = amount;
                l.Add(Row($"Rut ${amount:N0}", "Ve tai khoan chinh", () => MoveFromSavings(a)));
            }
            l.Add(Row("Rut tat ca", "Toan bo tiet kiem", () => MoveFromSavings(_savings)));
        }

        private void CashPage(List<Tuple<string, string, Action>> l)
        {
            BackRow(l);
            l.Add(Row("Tien mat trong vi", $"${Game.Player.Money:N0}"));
            l.Add(Row("Tim ATM gan nhat", "Chi duong toi ATM gan nhat (500m) - nap tien mat tai ATM", (Action)FindNearestAtm));
            if (!_mobileWithdraw) return;
            l.Add(Row("--- Rut qua app", null));
            foreach (int amount in new[] { 500, 1000, 5000, 10000 })
            {
                int a = amount;
                l.Add(Row($"Rut ${amount:N0}", $"Phi ${MobileFee(amount)} - khong can toi ATM", () => MobileWithdraw(a)));
            }
        }

        // ------------------------------------------------------------------ giao dịch

        private int TransferFee(int amount) => _transferFeePercent <= 0f ? 0 : BuckRules.Fee(amount, _transferFeePercent, 1);

        private void SendTo(string who, int amount)
        {
            int fee = TransferFee(amount);
            if (_bank < amount + fee) { Notification.Show("~r~BuckUp: so du khong du."); return; }
            _bank -= amount + fee;
            int theirs = _data.GetValue(who, "Bank", 0);
            if (!_data.GetValue(who, "Initialized", false)) _data.SetValue(who, "Initialized", true);
            _data.SetValue(who, "Bank", theirs + amount);
            var theirHistory = BuckRules.Decode(_data.GetValue(who, "History", ""));
            BuckRules.Add(theirHistory, amount, "Nhan tu " + _character, Now());
            _data.SetValue(who, "History", BuckRules.Encode(theirHistory));
            Log(-(amount + fee), "Gui " + who);
            Save();
            Say($"~g~BuckUp~s~: da gui ${amount:N0} cho {who}" + (fee > 0 ? $" (phi ${fee})" : ""));
        }

        private void RequestFrom(string who, int amount)
        {
            int theirs = _data.GetValue(who, "Initialized", false) ? _data.GetValue(who, "Bank", 0) : 0;
            if (theirs < amount) { Notification.Show($"~r~BuckUp~s~: {who} khong du tien."); return; }
            _data.SetValue(who, "Bank", theirs - amount);
            var theirHistory = BuckRules.Decode(_data.GetValue(who, "History", ""));
            BuckRules.Add(theirHistory, -amount, "Gui " + _character, Now());
            _data.SetValue(who, "History", BuckRules.Encode(theirHistory));
            _bank += amount;
            Log(amount, "Nhan tu " + who);
            Save();
            ModBus.PhoneMessage(who, $"Da chuyen ${amount:N0} qua BuckUp roi do.");
            Say($"~g~BuckUp~s~: nhan ${amount:N0} tu {who}");
        }

        private void MoveToSavings(int amount)
        {
            amount = Math.Min(amount, _bank);
            if (amount <= 0) { Notification.Show("~r~BuckUp: tai khoan chinh het tien."); return; }
            _bank -= amount;
            _savings += amount;
            Log(-amount, "Chuyen vao tiet kiem");
            Save();
            Say($"~g~BuckUp~s~: +${amount:N0} vao tiet kiem");
        }

        private void MoveFromSavings(int amount)
        {
            amount = Math.Min(amount, _savings);
            if (amount <= 0) { Notification.Show("~r~BuckUp: tiet kiem trong."); return; }
            _savings -= amount;
            _bank += amount;
            Log(amount, "Rut tu tiet kiem");
            Save();
            Say($"~g~BuckUp~s~: ${amount:N0} ve tai khoan chinh");
        }

        /// <summary>Tiền từ mod khác (kinh doanh, giao đồ ăn, tài trợ MXH...) – ghi lịch sử và báo trên điện thoại.</summary>
        private void NotifyIncoming(int amount)
        {
            Log(amount, "Tien nhan");
            if (_notifyIncoming) ModBus.PhoneMessage("BuckUp", $"Ban vua nhan ${amount:N0} vao tai khoan chinh.");
        }
    }
}
