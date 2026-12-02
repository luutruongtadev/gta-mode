using System;
using System.Drawing;
using System.IO;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Menus;

namespace Economy
{
    /// <summary>
    /// Kinh tế &amp; ví tiền:
    ///  - Tiền hiển thị góc màn hình = TIỀN MẶT trong ví. Tiền còn lại nằm trong NGÂN HÀNG (lưu ra file).
    ///  - Mua đồ trong game chỉ trừ tiền mặt -> phải ra ATM rút tiền. Rút tiền mất phí nhỏ.
    ///  - Chết: rơi một phần tiền mặt tại chỗ (quay lại nhặt trong vài phút).
    ///  - Mỗi ngày trong game: trả chi phí sinh hoạt, nhận lãi ngân hàng.
    ///  - Mang nhiều tiền mặt đi khu nguy hiểm ban đêm dễ bị trấn lột.
    ///
    /// LƯU Ý: trước khi gỡ mod, hãy rút hết tiền ngân hàng ra ví, nếu không số tiền đó chỉ còn trong file.
    /// </summary>
    public partial class Main : Script
    {
        private static readonly string[] AtmModels = { "prop_atm_01", "prop_atm_02", "prop_atm_03", "prop_fleeca_atm" };
        private static readonly string[] DangerZones = { "DAVIS", "STRAW", "RANCHO", "CHAMH", "CYPRE", "EBURO", "SANDY", "STAB" };
        private static readonly int[] Amounts = { 100, 500, 1000, 5000, 10000, 50000 };

        private readonly string _dataPath;
        private ScriptSettings _data;

        private readonly int _withdrawFee, _livingCost, _keepCashFirstRun, _deathDropPercent, _muggerThreshold;
        private readonly float _interestPercent;
        private readonly bool _showBankHud, _hideCashHud;

        private string _character;
        private int _bank;
        private int _lastDay = -1;

        private readonly ObjectPool _pool = new ObjectPool();
        private NativeMenu _atmMenu;
        private NativeItem _balanceItem;
        private readonly TextElement _hud;

        private bool _wasDead;
        private Prop _droppedBag;
        private Blip _droppedBlip;
        private int _droppedAmount, _droppedExpire;
        private int _nextMuggerCheck;

        public Main()
        {
            _withdrawFee = Settings.GetValue("Bank", "WithdrawFee", 5);
            _interestPercent = Settings.GetValue("Bank", "InterestPercentPerDay", 0.1f);
            _livingCost = Settings.GetValue("Bank", "LivingCostPerDay", 150);
            _keepCashFirstRun = Settings.GetValue("Bank", "CashToKeepOnFirstRun", 500);
            _deathDropPercent = Settings.GetValue("Wallet", "DeathDropPercent", 50);
            _muggerThreshold = Settings.GetValue("Wallet", "MuggerCashThreshold", 5000);
            _showBankHud = Settings.GetValue("General", "ShowBankHud", true);
            _hideCashHud = Settings.GetValue("General", "HideCashHud", true);

            _dataPath = Path.Combine(BaseDirectory, "Economy.data.ini");
            _data = ScriptSettings.Load(_dataPath);

            // Một dòng duy nhất góc phải: số dư tài khoản BuckUp (màu xanh của app)
            _hud = new TextElement("", new PointF(GTA.UI.Screen.Width - 18f, 40f), 0.5f, Color.FromArgb(240, 29, 185, 84),
                GTA.UI.Font.Pricedown, Alignment.Right) { Outline = true };

            BuildAtmMenu();
            ModBus.RegisterBank(() => _bank);
            ModBus.RegisterWithdrawAll(WithdrawAllForUninstall);
            ModBus.RegisterBankOps(PayFromBank, DepositFromMod);
            _mobileWithdraw = Settings.GetValue("Phone", "MobileWithdraw", true);
            _mobileFeePercent = Settings.GetValue("Phone", "MobileFeePercent", 2f);
            _atmBlips = Settings.GetValue("General", "AtmBlips", true);
            InitBuckUp();

            Tick += Perf.Wrap(this, "Economy", OnTick);
            KeyDown += Perf.WrapKey("Economy", OnKeyDown);
            Aborted += (s, e) => { Save(); ModBus.Unregister("bank"); ShutdownBuckUp(); RemoveDroppedBag(); ClearAtmBlips(); };
        }

        // ------------------------------------------------------------------ dữ liệu

        private string CharacterKey()
        {
            int hash = ModUtil.PlayerPed.Model.Hash;
            if (hash == Game.GenerateHash("player_zero")) return "Michael";
            if (hash == Game.GenerateHash("player_one")) return "Franklin";
            if (hash == Game.GenerateHash("player_two")) return "Trevor";
            return "Other";
        }

        private void LoadCharacter()
        {
            _character = CharacterKey();
            bool known = _data.GetValue(_character, "Initialized", false);
            if (!known)
            {
                // Lần đầu: chuyển tiền thừa vào ngân hàng, giữ lại ít tiền mặt
                int cash = Game.Player.Money;
                int toBank = Math.Max(0, cash - _keepCashFirstRun);
                Game.Player.Money -= toBank;
                _bank = toBank;
                _data.SetValue(_character, "Initialized", true);
                Save();
                Notification.Show($"~g~Tai khoan BuckUp da mo.~s~~n~${toBank:N0} da vao BuckUp. Dung ATM hoac app BuckUp de rut tien mat.");
            }
            else _bank = _data.GetValue(_character, "Bank", 0);
            LoadBuckUp();
        }

        private void Save()
        {
            if (_character == null) return;
            _data.SetValue(_character, "Bank", _bank);
            SaveBuckUp();
            _data.Save();
        }

        // ------------------------------------------------------------------ ATM

        private void BuildAtmMenu()
        {
            _atmMenu = new NativeMenu("ATM", "BuckUp");
            _pool.Add(_atmMenu);

            _balanceItem = new NativeItem("So du", "So du tai khoan BuckUp");
            _atmMenu.Add(_balanceItem);

            var withdraw = new NativeListItem<string>("Rut tien", $"Phi rut: ${_withdrawFee}", Amounts.Select(a => $"${a:N0}").Concat(new[] { "Tat ca" }).ToArray());
            withdraw.Activated += (s, e) => Withdraw(withdraw.SelectedIndex < Amounts.Length ? Amounts[withdraw.SelectedIndex] : int.MaxValue);
            _atmMenu.Add(withdraw);

            var deposit = new NativeListItem<string>("Gui tien", "Mien phi", Amounts.Select(a => $"${a:N0}").Concat(new[] { "Tat ca" }).ToArray());
            deposit.Activated += (s, e) => Deposit(deposit.SelectedIndex < Amounts.Length ? Amounts[deposit.SelectedIndex] : int.MaxValue);
            _atmMenu.Add(deposit);

            _atmMenu.Shown += (s, e) => RefreshBalance();
        }

        private void RefreshBalance()
        {
            _balanceItem.AltTitle = $"${_bank:N0}";
        }

        /// <summary>Gỡ mod an toàn: trả toàn bộ tiền ngân hàng của nhân vật hiện tại về ví (không mất phí).</summary>
        private int WithdrawAllForUninstall()
        {
            if (CharacterKey() == "Other") return 0;
            if (_character == null || _character != CharacterKey()) LoadCharacter();
            int amount = _bank + _savings;
            _bank = 0;
            _savings = 0;
            Game.Player.Money += amount;
            Save();
            return amount;
        }

        /// <summary>Mod khác trả tiền bằng tài khoản ngân hàng (mua cơ sở kinh doanh...).</summary>
        private bool PayFromBank(int amount)
        {
            if (CharacterKey() == "Other" || amount < 0) return false;
            if (_character != CharacterKey()) LoadCharacter();
            if (_bank < amount) return false;
            _bank -= amount;
            Log(-amount, "Thanh toan");
            Save();
            return true;
        }

        /// <summary>Mod khác nạp tiền vào tài khoản (chuyển khoản từ két cơ sở kinh doanh...).</summary>
        private void DepositFromMod(int amount)
        {
            if (CharacterKey() == "Other" || amount <= 0) return;
            if (_character != CharacterKey()) LoadCharacter();
            _bank += amount;
            NotifyIncoming(amount);
            Save();
        }

        private void Withdraw(int amount)
        {
            int max = Math.Max(0, _bank - _withdrawFee);
            amount = Math.Min(amount, max);
            if (amount <= 0) { Notification.Show("~r~So du khong du"); return; }
            _bank -= amount + _withdrawFee;
            Game.Player.Money += amount;
            Log(-(amount + _withdrawFee), "Rut tien ATM");
            Save();
            RefreshBalance();
            Say($"Da rut ~g~${amount:N0}~s~ (phi ${_withdrawFee})");
        }

        private void Deposit(int amount)
        {
            amount = Math.Min(amount, Game.Player.Money);
            if (amount <= 0) { Notification.Show("~r~Khong co tien mat"); return; }
            Game.Player.Money -= amount;
            _bank += amount;
            Log(amount, "Nap tien mat ATM");
            Save();
            RefreshBalance();
            Say($"Da nap ~g~${amount:N0}~s~ vao BuckUp");
        }

        // ------------------------------------------------------------------ app Ngân hàng & tìm ATM

        private bool _mobileWithdraw, _atmBlips;
        private float _mobileFeePercent;
        private readonly System.Collections.Generic.Dictionary<int, Blip> _atmBlipMap = new System.Collections.Generic.Dictionary<int, Blip>();
        private int _nextAtmScan;
        private Blip _atmRoute;

        private int MobileFee(int amount) => BuckRules.Fee(amount, _mobileFeePercent, 10);

        private void MobileWithdraw(int amount)
        {
            int fee = MobileFee(amount);
            if (_bank < amount + fee) { Notification.Show("~r~So du khong du."); return; }
            _bank -= amount + fee;
            Game.Player.Money += amount;
            Log(-(amount + fee), "Rut qua app");
            Save();
            Say($"Da rut ~g~${amount:N0}~s~ qua app (phi ${fee}).");
        }

        private void FindNearestAtm()
        {
            Ped player = ModUtil.PlayerPed;
            Prop nearest = World.GetNearbyProps(player.Position, 500f, AtmModelList)
                .OrderBy(p => p.Position.DistanceTo(player.Position)).FirstOrDefault();
            if (nearest == null) { Notification.Show("~o~Khong thay ATM trong 500m.~s~ Thu vao khu pho, tram xang, cua hang."); return; }
            if (_atmRoute != null && _atmRoute.Exists()) _atmRoute.Delete();
            _atmRoute = World.CreateBlip(nearest.Position);
            _atmRoute.Sprite = (BlipSprite)108; // biểu tượng ngân hàng ($)
            _atmRoute.Color = BlipColor.Green;
            _atmRoute.ShowRoute = true;
            _atmRoute.Name = "ATM gan nhat";
            Notification.Show($"ATM gan nhat cach {nearest.Position.DistanceTo(player.Position):0}m - da chi duong.");
        }

        /// <summary>Dò ATM quanh người chơi mỗi 5 giây và gắn biểu tượng $ (gần thì hiện, xa thì gỡ).</summary>
        private void ScanAtms(Ped player)
        {
            if (!_atmBlips) return;
            float radius = Perf.Radius(150f);
            var seen = new System.Collections.Generic.HashSet<int>();
            foreach (Prop atm in World.GetNearbyProps(player.Position, radius, AtmModelList))
            {
                seen.Add(atm.Handle);
                if (_atmBlipMap.ContainsKey(atm.Handle) || _atmBlipMap.Count >= 30) continue;
                Blip b = World.CreateBlip(atm.Position);
                b.Sprite = (BlipSprite)108;
                b.Color = BlipColor.Green;
                b.Scale = 0.6f;
                b.IsShortRange = true;
                b.Name = "ATM";
                _atmBlipMap[atm.Handle] = b;
            }
            foreach (int h in _atmBlipMap.Keys.Where(h => !seen.Contains(h)).ToList())
            {
                if (_atmBlipMap[h].Exists()) _atmBlipMap[h].Delete();
                _atmBlipMap.Remove(h);
            }
            // Tới nơi thì bỏ đường chỉ dẫn
            if (_atmRoute != null && _atmRoute.Exists() && _atmRoute.Position.DistanceTo(player.Position) < 5f) { _atmRoute.Delete(); _atmRoute = null; }
        }

        private void ClearAtmBlips()
        {
            foreach (Blip b in _atmBlipMap.Values) if (b.Exists()) b.Delete();
            _atmBlipMap.Clear();
            if (_atmRoute != null && _atmRoute.Exists()) _atmRoute.Delete();
        }

        private static readonly Model[] AtmModelList = AtmModels.Select(m => new Model(m)).ToArray(); // tạo một lần
        private bool _nearAtm;
        private int _hudBank = int.MinValue;
        private int _nextAtmCheck, _nextSlowUpdate;

        private bool NearbyAtm(Ped player)
        {
            // Quét prop ATM mỗi 250ms thay vì mỗi frame
            if (ModUtil.Every(ref _nextAtmCheck, 250))
                _nearAtm = !player.IsInVehicle() && World.GetNearbyProps(player.Position, 1.6f, AtmModelList).Length > 0;
            return _nearAtm;
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            TickIFruitApp(); // ô app iFruit: phải chạy mỗi frame, trước mọi lệnh return
            Ped player = ModUtil.PlayerPed;
            // Chỉ quản lý tiền cho 3 nhân vật chính (bỏ qua Director Mode, biến thành thú...)
            if (CharacterKey() == "Other") return;
            if (_character != CharacterKey())
            {
                if (_character != null) Save();
                LoadCharacter();
            }

            _pool.Process();
            TickIFruit();

            bool atm = NearbyAtm(player);
            if (!_atmMenu.Visible && atm)
            {
                ModUtil.HelpText("Nhan ~INPUT_CONTEXT~ de dung ATM");
                if (Game.IsControlJustPressed(GTA.Control.Context)) _atmMenu.Visible = true;
            }
            if (_atmMenu.Visible && !atm) _atmMenu.Visible = false;

            HandleDeath(player);
            if (ModUtil.Every(ref _nextSlowUpdate, 250))
            {
                HandleDroppedBag(player);
                if (ModUtil.Every(ref _nextAtmScan, 5000)) ScanAtms(player);
                HandleNewDay();
                if (!ModUtil.ShouldPause() && Perf.AmbientAllowed) HandleMuggers(player);
            }

            if (_hideCashHud)
            {
                // Ẩn tiền mặt của HUD gốc (và số +/- khi tiền đổi): chỉ còn dòng BuckUp. Tiền mặt xem trong app BuckUp.
                Hud.HideComponentThisFrame(HudComponent.Cash);
                Hud.HideComponentThisFrame(HudComponent.MpCash);
                Hud.HideComponentThisFrame(HudComponent.CashChange);
            }
            if (_showBankHud && !ModBus.HasFlag("LeonidaHud.BuckBalance") && !Function.Call<bool>(Hash.IS_HUD_HIDDEN))
            {
                if (_bank != _hudBank) { _hudBank = _bank; _hud.Caption = $"BuckUp ${_bank:N0}"; } // chỉ dựng chuỗi khi số dư đổi
                _hud.Draw();
            }
        }

        private void HandleDeath(Ped player)
        {
            bool dead = player.IsDead;
            if (dead && !_wasDead && _deathDropPercent > 0)
            {
                int drop = Game.Player.Money * _deathDropPercent / 100;
                if (drop > 0)
                {
                    Game.Player.Money -= drop;
                    RemoveDroppedBag();
                    _droppedBag = ModUtil.SpawnProp("prop_money_bag_01", player.Position + new Vector3(0, 0, 0.2f));
                    if (_droppedBag != null)
                    {
                        _droppedBag.IsPersistent = true;
                        Function.Call<bool>(Hash.PLACE_OBJECT_ON_GROUND_PROPERLY, _droppedBag);
                        _droppedBlip = _droppedBag.AddBlip();
                        _droppedBlip.Color = BlipColor.Green;
                        _droppedBlip.Name = "Tien bi roi";
                        _droppedAmount = drop;
                        _droppedExpire = Game.GameTime + 5 * 60_000;
                    }
                }
            }
            if (!dead && _wasDead && _droppedAmount > 0)
                Notification.Show($"~r~Ban da lam roi ${_droppedAmount:N0} tien mat~s~ noi ban nga xuong. Quay lai nhat trong 5 phut!");
            _wasDead = dead;
        }

        private void HandleDroppedBag(Ped player)
        {
            if (_droppedBag == null) return;
            if (!_droppedBag.Exists() || Game.GameTime > _droppedExpire)
            {
                RemoveDroppedBag();
                return;
            }
            if (!player.IsDead && player.Position.DistanceTo(_droppedBag.Position) < 1.8f)
            {
                Game.Player.Money += _droppedAmount;
                Notification.Show($"~g~Da nhat lai ${_droppedAmount:N0}");
                RemoveDroppedBag();
            }
        }

        private void RemoveDroppedBag()
        {
            if (_droppedBlip != null && _droppedBlip.Exists()) _droppedBlip.Delete();
            if (_droppedBag != null && _droppedBag.Exists()) _droppedBag.Delete();
            _droppedBag = null;
            _droppedBlip = null;
            _droppedAmount = 0;
        }

        private void HandleNewDay()
        {
            int day = World.CurrentDate.DayOfYear;
            if (_lastDay == -1) { _lastDay = day; return; }
            if (day == _lastDay) return;
            _lastDay = day;

            // Chỉ tiền TIẾT KIỆM có lãi (tài khoản chính dùng để thanh toán, không lãi)
            int interest = BuckRules.DailyInterest(_savings, _interestPercent);
            _savings += interest;
            if (interest > 0) Log(interest, "Lai tiet kiem");

            int cost = _livingCost;
            int fromBank = Math.Min(cost, _bank);
            _bank -= fromBank;
            int fromCash = Math.Min(cost - fromBank, Game.Player.Money);
            Game.Player.Money -= fromCash;
            if (fromBank > 0) Log(-fromBank, "Chi phi sinh hoat");
            Save();

            Notification.Show($"~b~Ngay moi~s~~n~Lai tiet kiem: ~g~+${interest:N0}~s~~n~Chi phi sinh hoat: ~r~-${cost:N0}");
        }

        private void HandleMuggers(Ped player)
        {
            if (Game.GameTime < _nextMuggerCheck) return;
            _nextMuggerCheck = Game.GameTime + 120_000;

            if (player.IsInVehicle() || !ModUtil.IsNight() || Game.Player.Money < _muggerThreshold) return;
            if (!DangerZones.Contains(ModUtil.ZoneAt(player.Position)) || ModUtil.Rng.Next(100) >= 30) return;

            Vector3 pos = ModUtil.RandomGroundPoint(player.Position, 25f, 35f);
            if (pos == Vector3.Zero) return;
            string[] models = { "a_m_y_methhead_01", "g_m_y_mexgoon_01", "g_m_y_ballaorig_01" };
            if (!Perf.TryReserveSpawn(1)) return;
            Ped mugger = ModUtil.SpawnPed(models[ModUtil.Rng.Next(models.Length)], pos);
            if (mugger == null) return;

            mugger.Weapons.Give(WeaponHash.Knife, 1, true, true);
            mugger.Task.FightAgainst(player);
            mugger.MarkAsNoLongerNeeded();
            ModUtil.Speak(mugger, "GENERIC_INSULT_HIGH");
            Notification.Show("~r~Co ke nham vao vi tien cua ban!");
        }
    }
}
