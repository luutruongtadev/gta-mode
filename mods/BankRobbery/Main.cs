using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;
using CoreInv = GtaMods.Core.Inventory;

namespace BankRobbery
{
    /// <summary>
    /// Cướp ngân hàng Fleeca (bản giản lược, dùng nội thất có sẵn):
    ///  1. Chĩa súng trong ngân hàng -> khống chế con tin (thanh kiểm soát; lơ là -> có người bấm báo động).
    ///  2. Tiền quầy: giữ E 4 giây.  3. Khoan két: giữ E ~60 giây (giữ tiến độ), khoan quá 15 giây chắc chắn báo động.
    ///  4. Túi tiền có trọng lượng (kho đồ chung). Thoát truy nã + ra xa mới đếm thành tiền mặt; chết / bị bắt -> mất túi.
    ///  5. Mỗi chi nhánh 3 ngày trong game mới cướp lại được.
    /// Chỉ hoạt động khi ở gần ngân hàng; không xóa vật thể game (cửa két được xoay rồi trả về chỗ cũ).
    /// </summary>
    public class Main : Script
    {
        private const string ModName = "BankRobbery";
        private const string BagId = "loot:cashbag";
        private const string VaultDoorModel = "v_ilev_gb_vauldr";

        private enum Phase { None, Holdup, Escape }

        private readonly BankDef[] _banks;
        private readonly string _sitesPath;
        private readonly Keys _placeKey;
        private readonly int _drillSec, _silentAlarmChance;
        private readonly Random _rng = new Random();

        private Phase _phase;
        private BankDef _bank;
        private readonly List<Ped> _hostages = new List<Ped>();
        private float _control = 100f, _drilled;
        private bool _alarm, _counterTaken, _vaultOpen, _vaultTouched;
        private int _vaultBagsLeft, _silentAlarmAt, _lastTick, _nextBankCheck, _escapeSafeSince;
        private BankDef _nearBank;
        private Prop _vaultDoor;
        private float _vaultDoorHeading;
        private readonly TextElement _hud;

        public Main()
        {
            _drillSec = Settings.GetValue("Robbery", "DrillSeconds", 60);
            _silentAlarmChance = Settings.GetValue("Robbery", "SilentAlarmChance", 40);
            _placeKey = Settings.GetValue("Keys", "PlaceBank", Keys.PageUp);
            _sitesPath = Path.Combine(BaseDirectory, "BankRobbery.data.ini");
            _banks = BankRules.Defaults();
            LoadOverrides();

            CoreInv.Register(new ItemDef { Id = BagId, Name = "Tui tien (chua dem)", Category = ItemCategory.Loot, Weight = BankRules.BagKg, Stackable = false });

            _hud = new TextElement("", new PointF(GTA.UI.Screen.Width / 2f, GTA.UI.Screen.Height - 130f), 0.45f, Color.White,
                GTA.UI.Font.ChaletLondon, Alignment.Center) { Outline = true, Shadow = true };

            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(ModName, OnKeyDown);
            Aborted += (s, e) => { EndHoldup(); RestoreVaultDoor(); SaveManager.Flush(); };
        }

        // ------------------------------------------------------------------ vị trí

        private static Vector3 Counter(BankDef b) => new Vector3(b.CX, b.CY, b.CZ);
        private static Vector3 Vault(BankDef b) => new Vector3(b.VX, b.VY, b.VZ);

        private void LoadOverrides()
        {
            ScriptSettings ov = ScriptSettings.Load(_sitesPath);
            foreach (BankDef b in _banks)
            {
                if (TryParse(ov.GetValue("Counter", b.Id, ""), out Vector3 c)) { b.CX = c.X; b.CY = c.Y; b.CZ = c.Z; }
                if (TryParse(ov.GetValue("Vault", b.Id, ""), out Vector3 v)) { b.VX = v.X; b.VY = v.Y; b.VZ = v.Z; }
            }
        }

        private static bool TryParse(string s, out Vector3 v)
        {
            v = Vector3.Zero;
            string[] p = s.Split(',');
            if (p.Length != 3) return false;
            bool ok = float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                    & float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                    & float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z);
            v = new Vector3(x, y, z);
            return ok;
        }

        /// <summary>PageUp: đặt QUẦY của ngân hàng gần nhất tại chỗ đang đứng; Shift+PageUp: đặt CỬA KÉT.</summary>
        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _placeKey || _phase != Phase.None) return;
            Vector3 p = ModUtil.PlayerPed.Position;
            BankDef b = _banks.OrderBy(x => Counter(x).DistanceTo(p)).First();
            if (Counter(b).DistanceTo(p) > 60f) { Notification.Show("Hay dung ben trong ngan hang Fleeca can dat vi tri."); return; }
            string section = e.Shift ? "Vault" : "Counter";
            ScriptSettings ov = ScriptSettings.Load(_sitesPath);
            ov.SetValue(section, b.Id, string.Format(CultureInfo.InvariantCulture, "{0:0.0},{1:0.0},{2:0.0}", p.X, p.Y, p.Z));
            ov.Save();
            LoadOverrides();
            Notification.Show($"Da dat {(e.Shift ? "cua ket" : "quay")} cua {b.Name} tai day.");
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            int now = Game.GameTime;
            float dt = _lastTick == 0 ? 0f : Math.Min(0.1f, (now - _lastTick) / 1000f);
            _lastTick = now;
            Ped player = ModUtil.PlayerPed;

            if (player.IsDead || Function.Call<bool>(Hash.IS_PLAYER_BEING_ARRESTED, Game.Player, true))
            {
                if (LoseBags()) Notification.Show("~r~Ban da mat het tui tien.");
                EndHoldup();
                _phase = Phase.None;
                return;
            }
            if (ModUtil.ShouldPause()) return;

            if (_phase == Phase.None)
            {
                if (ModUtil.Every(ref _nextBankCheck, 1000))
                {
                    _nearBank = null;
                    foreach (BankDef b in _banks) if (Counter(b).DistanceTo(player.Position) < 40f) { _nearBank = b; break; }
                }
                if (_nearBank != null) TryStart(player);
                CheckBagConversion(player);
                return;
            }

            if (_phase == Phase.Holdup) UpdateHoldup(player, now, dt);
            else if (_phase == Phase.Escape) UpdateEscape(player);
            CheckBagConversion(player);
        }

        // ------------------------------------------------------------------ bắt đầu

        private int Today() => (int)(World.CurrentDate.Date - new DateTime(2000, 1, 1)).TotalDays;

        private void TryStart(Ped player)
        {
            if (player.IsInVehicle() || player.Weapons.Current.Hash == WeaponHash.Unarmed || !Game.Player.IsAiming) return;
            if (Counter(_nearBank).DistanceTo(player.Position) > 12f) return;

            int last = int.TryParse(SaveManager.Get(ModName, _nearBank.Id, "-1"), out int d) ? d : -1;
            if (!BankRules.CooldownOver(last, Today()))
            {
                ModUtil.HelpText("Ngan hang nay vua bi cuop, ket dang trong. Quay lai sau vai ngay.");
                return;
            }

            _bank = _nearBank;
            _phase = Phase.Holdup;
            _control = 100f;
            _drilled = 0f;
            _alarm = _counterTaken = _vaultOpen = _vaultTouched = false;
            _vaultBagsLeft = BankRules.VaultBagCount(_rng);
            _silentAlarmAt = _rng.Next(100) < _silentAlarmChance ? Game.GameTime + 20000 + _rng.Next(20000) : 0;
            SaveManager.Set(ModName, _bank.Id, Today().ToString(CultureInfo.InvariantCulture));

            // Khống chế mọi người trong ngân hàng (xin quyền điều khiển NPC để mod khác không ghi đè)
            _hostages.Clear();
            foreach (Ped p in SharedScan.Peds(16f))
            {
                if (!ModUtil.IsAlive(p) || p.IsPlayer || !p.IsHuman || ModUtil.IsCop(p)) continue;
                if (Counter(_bank).DistanceTo(p.Position) > 15f) continue;
                if (!NpcControl.TryAcquire(p, ModName, 50, 300_000)) continue;
                p.IsPersistent = true;
                p.BlockPermanentEvents = true;
                p.Task.ClearAll();
                if (_rng.Next(2) == 0) p.Task.HandsUp(-1); else p.Task.Cower(-1);
                _hostages.Add(p);
            }

            ModBus.ReportCrime("Cuop ngan hang", 3, Counter(_bank), false); // nhân chứng (nếu có RealisticWanted)
            Notification.Show($"~r~CUOP {_bank.Name.ToUpper()}!~s~~n~Giu sung khong che con tin. Quay: giu E. Ket: giu E de khoan.");
        }

        // ------------------------------------------------------------------ trong lúc cướp

        private void UpdateHoldup(Ped player, int now, float dt)
        {
            if (Counter(_bank).DistanceTo(player.Position) > 40f)
            {
                _phase = Phase.Escape;
                EndHoldup();
                Notification.Show("~y~Da roi ngan hang.~s~ Cat duoi canh sat roi ra xa de dem tien.");
                return;
            }

            // Kiểm soát con tin
            bool aiming = Game.Player.IsAiming && player.Weapons.Current.Hash != WeaponHash.Unarmed;
            _control = BankRules.ControlStep(_control, aiming || _hostages.Count == 0, dt);
            if (!_alarm && _hostages.Count > 0 && _rng.NextDouble() < BankRules.PanicChancePerSec(_control) * dt)
            {
                Ped runner = _hostages[_rng.Next(_hostages.Count)];
                if (ModUtil.IsAlive(runner)) { runner.BlockPermanentEvents = false; runner.Task.ReactAndFlee(player); }
                TriggerAlarm("Mot con tin chay ra bam bao dong!");
            }
            if (_silentAlarmAt > 0 && now >= _silentAlarmAt && !_alarm) TriggerAlarm(null);

            bool holdE = Game.IsControlPressed(GTA.Control.Context);
            string hud = $"Kiem soat con tin: {(_control >= 60 ? "~g~" : _control >= 30 ? "~y~" : "~r~")}{_control:0}%~s~";

            // Tiền quầy
            if (!_counterTaken && Counter(_bank).DistanceTo(player.Position) < 2.2f)
            {
                hud += "~n~Giu ~b~E~s~ de lay tien quay";
                if (holdE && HoldAction(4000, "DANG VET TIEN QUAY")) TakeBag(BankRules.CounterCash(_rng), "tien quay");
                _counterTaken |= _counterBagTaken;
            }

            // Két
            if (Vault(_bank).DistanceTo(player.Position) < 2.2f)
            {
                if (!_vaultOpen)
                {
                    hud += "~n~Giu ~b~E~s~ de khoan ket";
                    if (_drilled > 0f) ProgressUI.WorldRing(Vault(_bank) + new Vector3(0f, 0f, 0.6f), _drilled / _drillSec, ProgressUI.DefaultAccent, holdE ? "DANG KHOAN KET" : null);
                    if (holdE)
                    {
                        _vaultTouched = true;
                        Game.DisableControlThisFrame(GTA.Control.Attack);
                        _drilled += dt;
                        if (BankRules.DrillTriggersAlarm(_drilled) && !_alarm) TriggerAlarm("Tieng khoan kich hoat bao dong!");
                        if (_drilled >= _drillSec) OpenVault();
                    }
                }
                else if (_vaultBagsLeft > 0)
                {
                    hud += $"~n~Giu ~b~E~s~ de lay tui tien ({_vaultBagsLeft} tui con lai)";
                    if (holdE && HoldAction(5000, "DANG NHOI TIEN VAO TUI"))
                    {
                        if (TakeBag(BankRules.VaultBagValue(_rng), "tien trong ket")) _vaultBagsLeft--;
                    }
                }
                else hud += "~n~Ket da trong. Chay di!";
            }

            _hud.Caption = hud;
            _hud.Draw();
        }

        private bool _counterBagTaken;

        /// <summary>Giữ E trong khoảng thời gian; buông ra / bị bắn / rời chỗ thì hủy.</summary>
        private bool HoldAction(int ms, string text)
        {
            Ped player = ModUtil.PlayerPed;
            Vector3 start = player.Position;
            int end = Game.GameTime + ms;
            while (Game.GameTime < end)
            {
                if (!Game.IsControlPressed(GTA.Control.Context) || player.IsDead || player.IsRagdoll || player.Position.DistanceTo(start) > 1.5f) return false;
                Game.DisableControlThisFrame(GTA.Control.Attack);
                ProgressUI.Bar(text, 1f - (end - Game.GameTime) / (float)ms);
                Yield();
            }
            return true;
        }

        private bool TakeBag(int value, string what)
        {
            Container bag = WeaponRules.PlayerContainer?.Invoke() ?? CoreInv.Get(CoreInv.PlayerContainerId(Character.Current), 30f, true);
            var probe = new ItemStack { Id = BagId, Quantity = 1 };
            if (!bag.CanFitStack(probe))
            {
                Notification.Show($"~r~Qua nang!~s~ Dang mang {bag.Weight:0}/{bag.MaxWeight:0} kg. Bo bot do hoac cat vao cop xe.");
                return false;
            }
            CoreInv.Add(bag, BagId, 1, new Dictionary<string, string> { ["value"] = value.ToString(CultureInfo.InvariantCulture), ["name"] = $"Tui tien ${value:N0}" });
            if (what == "tien quay") _counterBagTaken = true;
            Notification.Show($"~g~+ Tui tien ${value:N0}~s~ ({what}). Dang mang {bag.Weight:0}/{bag.MaxWeight:0} kg.");
            return true;
        }

        private void TriggerAlarm(string message)
        {
            if (_alarm) return;
            _alarm = true;
            if (message != null) Notification.Show("~r~" + message);
            ModBus.ReportCrime("Bao dong cuop ngan hang", BankRules.AlarmStars(_vaultTouched), Counter(_bank), true);
            ModBus.SocialEvent("heist", "Cuop ngan hang " + _bank.Name, 5, Counter(_bank), !ModUtil.PlayerMasked());
        }

        private void OpenVault()
        {
            _vaultOpen = true;
            Prop door = World.GetNearbyProps(Vault(_bank), 6f, new Model(VaultDoorModel)).FirstOrDefault();
            if (door != null)
            {
                _vaultDoor = door;
                _vaultDoorHeading = door.Heading;
                door.Heading = _vaultDoorHeading - 100f; // xoay mở, sẽ trả về khi xong
            }
            Notification.Show("~g~Ket da mo!~s~ Lay tui tien roi chay.");
            // Có mod Valuables: thỏi vàng, kim cương nằm trong két (vật thể thật, nhặt bằng E)
            GtaMods.Core.WorldItems.SpawnLoot?.Invoke("vault", Vault(_bank));
        }

        private void RestoreVaultDoor()
        {
            if (_vaultDoor != null && _vaultDoor.Exists()) _vaultDoor.Heading = _vaultDoorHeading;
            _vaultDoor = null;
        }

        private void EndHoldup()
        {
            foreach (Ped p in _hostages)
            {
                if (p == null || !p.Exists()) continue;
                p.BlockPermanentEvents = false;
                if (p.IsAlive) p.Task.ReactAndFlee(ModUtil.PlayerPed);
                p.MarkAsNoLongerNeeded();
                NpcControl.Release(p, ModName);
            }
            _hostages.Clear();
            _counterBagTaken = false;
        }

        // ------------------------------------------------------------------ tẩu thoát & đếm tiền

        private void UpdateEscape(Ped player)
        {
            if (_bank != null && Counter(_bank).DistanceTo(player.Position) > 150f)
            {
                RestoreVaultDoor();
                _phase = Phase.None;
            }
        }

        /// <summary>Túi tiền thành tiền mặt khi đã thoát truy nã, ở xa mọi ngân hàng, liên tục 10 giây.</summary>
        private void CheckBagConversion(Ped player)
        {
            Container bag = WeaponRules.PlayerContainer?.Invoke() ?? CoreInv.TryGetLoaded(CoreInv.PlayerContainerId(Character.Current));
            if (bag == null || bag.Find(BagId) == null) { _escapeSafeSince = 0; return; }

            bool safe = Game.Player.WantedLevel == 0 && _phase != Phase.Holdup;
            foreach (BankDef b in _banks) if (Counter(b).DistanceTo(player.Position) < 150f) safe = false;
            if (!safe) { _escapeSafeSince = 0; return; }
            if (_escapeSafeSince == 0) { _escapeSafeSince = Game.GameTime; return; }
            if (Game.GameTime - _escapeSafeSince < 10_000) return;

            int total = 0;
            foreach (ItemStack s in bag.Items.Where(i => i.Id == BagId).ToList())
            {
                total += CoreInv.ValueOf(s);
                CoreInv.RemoveStack(bag, s);
            }
            Game.Player.Money += total;
            _escapeSafeSince = 0;
            Notification.Show($"~g~Thoat thanh cong!~s~ Dem duoc ~g~${total:N0}~s~ tien mat.");
        }

        private bool LoseBags()
        {
            Container bag = WeaponRules.PlayerContainer?.Invoke() ?? CoreInv.TryGetLoaded(CoreInv.PlayerContainerId(Character.Current));
            if (bag == null) return false;
            var bags = bag.Items.Where(i => i.Id == BagId).ToList();
            foreach (ItemStack s in bags) CoreInv.RemoveStack(bag, s);
            return bags.Count > 0;
        }
    }
}
