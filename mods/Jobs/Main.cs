using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace Jobs
{
    /// <summary>
    /// Phi vụ ngẫu nhiên: thỉnh thoảng có tin nhắn mời làm phi vụ (nhận trong ứng dụng "Phi vu" của điện thoại F2,
    /// hoặc phím End nếu không cài SmartPhone).
    ///  - Cướp xe chở tiền: chặn xe chở tiền đang chạy, hạ bảo vệ, giữ E ở đuôi xe lấy túi tiền (đếm khi đã an toàn).
    ///  - Trộm xe theo đơn: lấy đúng mẫu xe đang đỗ, giao tới điểm hẹn; xe càng nguyên vẹn càng nhiều tiền.
    ///  - Đòi nợ: tìm con nợ, chĩa súng hoặc đánh cho tới khi chịu trả; giết con nợ = thất bại.
    /// Mỗi phi vụ tối đa 3 NPC, chỉ khi đã nhận phi vụ.
    /// </summary>
    public class Main : Script
    {
        private const string ModName = "Jobs";
        private const string Boss = "Ong trum";

        private enum Stage { Idle, Offered, Active }

        private readonly Random _rng = new Random();
        private readonly Keys _acceptKey;
        private readonly TextElement _hud;

        private Stage _stage;
        private JobType _type;
        private int _nextOffer, _offerExpire, _deadline, _nextUpdate, _lastTick;
        private string _orderModel;
        private Vector3 _dropoff;
        private Vehicle _vehicle;
        private readonly List<Ped> _npcs = new List<Ped>();
        private Blip _blip;
        private int _debt, _bagsLeft, _stoppedSince;
        private float _aimedSec;
        private bool _alarmed, _guardsOut;
        private string _objective = "";
        private int _safeSince, _nextBagCheck;

        private string _character;
        private int _done;
        private long _earned;

        public Main()
        {
            _acceptKey = Settings.GetValue("Keys", "AcceptWithoutPhone", Keys.End);
            _hud = new TextElement("", new PointF(GTA.UI.Screen.Width / 2f, 60f), 0.42f, Color.White, GTA.UI.Font.ChaletLondon, Alignment.Center)
            { Outline = true, Shadow = true };
            _nextOffer = Game.GameTime + 120_000;
            CashBags.EnsureDef();

            ModBus.RegisterPhoneApp("jobs", "Phi vu", unchecked((int)0xFF8B0000), PhoneItems);
            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(ModName, (s, e) => { if (e.KeyCode == _acceptKey && _stage == Stage.Offered) Accept(); });
            Aborted += (s, e) => { ModBus.UnregisterPhoneApp("jobs"); Cleanup(true); SaveStats(); SaveManager.Flush(); };
        }

        // ------------------------------------------------------------------ thống kê

        private void EnsureCharacter()
        {
            string who = Character.Current;
            if (who == _character) return;
            SaveStats();
            _character = who;
            string[] f = SaveManager.Get(ModName, who, "0|0").Split('|');
            int.TryParse(f[0], out _done);
            long.TryParse(f.Length > 1 ? f[1] : "0", out _earned);
        }

        private void SaveStats()
        {
            if (_character == null) return;
            SaveManager.Set(ModName, _character, _done.ToString(CultureInfo.InvariantCulture) + "|" + _earned.ToString(CultureInfo.InvariantCulture));
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            int now = Game.GameTime;
            float dt = _lastTick == 0 ? 0f : Math.Min(0.1f, (now - _lastTick) / 1000f);
            _lastTick = now;
            EnsureCharacter();
            Ped player = ModUtil.PlayerPed;

            if (_stage == Stage.Active)
            {
                if (player.IsDead) { Fail("Ban da gap nan."); return; }
                if (ModUtil.ShouldPause()) { Fail("Phi vu bi huy (nhiem vu cot truyen)."); return; }
                if (now > _deadline) { Fail("Het gio."); return; }
                Tracking(player, dt);
                if (ModUtil.Every(ref _nextUpdate, 250)) UpdateJob(player, now);
                int left = (_deadline - now) / 1000;
                _hud.Caption = $"~r~PHI VU~s~ {_objective}  ~c~({left / 60}:{left % 60:00})";
                _hud.Draw();
                return;
            }

            // Túi tiền (xe chở tiền): chết / bị bắt thì mất; an toàn 10 giây thì đếm thành tiền mặt
            if (player.IsDead || Function.Call<bool>(Hash.IS_PLAYER_BEING_ARRESTED, Game.Player, true))
            {
                if (CashBags.LoseAll()) Notification.Show("~r~Ban da mat het tui tien.");
                _safeSince = 0;
                return;
            }
            if (ModUtil.Every(ref _nextBagCheck, 1000))
            {
                if (Game.Player.WantedLevel == 0 && CashBags.HasAny())
                {
                    if (_safeSince == 0) _safeSince = now;
                    else if (now - _safeSince > 10_000)
                    {
                        int total = CashBags.ConvertAll();
                        _safeSince = 0;
                        if (total > 0) Notification.Show($"~g~An toan!~s~ Dem duoc ~g~${total:N0}~s~ tien mat.");
                    }
                }
                else _safeSince = 0;
            }

            if (ModUtil.ShouldPause()) return;
            if (_stage == Stage.Offered && now > _offerExpire) { _stage = Stage.Idle; ModBus.PhoneMessage(Boss, "Thoi, tao tim nguoi khac."); }
            if (_stage == Stage.Idle && now >= _nextOffer && Game.Player.WantedLevel == 0) MakeOffer();
            SaveManager.Tick();
        }

        // ------------------------------------------------------------------ lời mời

        private void MakeOffer()
        {
            _nextOffer = Game.GameTime + JobRules.OfferIntervalMs(_rng);
            _type = JobRules.PickType(_rng);
            _orderModel = JobRules.OrderModels[_rng.Next(JobRules.OrderModels.Length)];
            _debt = JobRules.DebtAmount(_rng);
            _stage = Stage.Offered;
            _offerExpire = Game.GameTime + JobRules.OfferValidMs;
            bool phone = ModBus.PhoneApps.Count > 0;
            ModBus.PhoneMessage(Boss, OfferText() + (phone ? " Mo app Phi vu (F2) de nhan." : $" Bam {_acceptKey} de nhan."));
        }

        private string OfferText() => _type == JobType.ArmoredVan ? "Co xe cho tien sap chay qua khu may. Chan no lai, lay tien."
            : _type == JobType.CarOrder ? $"Khach can mot chiec {_orderModel.ToUpper()}, nguyen ven cang tot."
            : $"Co thang no tao ${_debt:N0}. Di doi ve, may duoc mot nua.";

        private List<Tuple<string, string, Action>> PhoneItems()
        {
            EnsureCharacter();
            var l = new List<Tuple<string, string, Action>>();
            if (_stage == Stage.Offered)
            {
                l.Add(Tuple.Create(TypeName(_type), OfferText(), (Action)null));
                l.Add(Tuple.Create("Nhan phi vu", $"Con {(_offerExpire - Game.GameTime) / 1000}s de tra loi", (Action)Accept));
                l.Add(Tuple.Create("Tu choi", "", (Action)(() => { _stage = Stage.Idle; ModBus.PhoneMessage(Boss, "Lan sau dung tu choi tao."); })));
            }
            else if (_stage == Stage.Active)
            {
                l.Add(Tuple.Create(TypeName(_type), _objective, (Action)null));
                l.Add(Tuple.Create("Huy phi vu", "Ong trum se khong vui", (Action)(() => Fail("Ban da huy phi vu."))));
            }
            else l.Add(Tuple.Create("Chua co viec", "Cho tin nhan tu ong trum (5-10 phut mot lan)", (Action)null));
            l.Add(Tuple.Create("Thanh tich", $"{_done} phi vu thanh cong - ${_earned:N0}", (Action)null));
            return l;
        }

        private static string TypeName(JobType t) => t == JobType.ArmoredVan ? "Cuop xe cho tien" : t == JobType.CarOrder ? "Trom xe theo don" : "Doi no";

        // ------------------------------------------------------------------ bắt đầu

        private void Accept()
        {
            if (_stage != Stage.Offered) return;
            Ped player = ModUtil.PlayerPed;
            bool ok = _type == JobType.ArmoredVan ? StartVan(player) : _type == JobType.CarOrder ? StartCarOrder(player) : StartDebt(player);
            if (!ok) { _stage = Stage.Idle; ModBus.PhoneMessage(Boss, "Ke hoach thay doi, de lan sau."); return; }
            _stage = Stage.Active;
            _deadline = Game.GameTime + JobRules.TimeLimitSec(_type) * 1000;
            _alarmed = _guardsOut = false;
            _aimedSec = 0;
            _stoppedSince = 0;
            ModBus.PhoneMessage(Boss, "Tot. Lam di.");
        }

        private bool StartVan(Ped player)
        {
            if (!ModUtil.TryGetRoadNode(player.Position + RandomDir() * 450f, out Vector3 node, out float heading)) return false;
            _vehicle = ModUtil.SpawnVehicle("stockade", node, heading);
            if (_vehicle == null) return false;
            _vehicle.IsPersistent = true;
            for (int i = 0; i < 2; i++)
            {
                if (!Perf.TryReserveSpawn(1, essential: true)) break;
                Ped guard = _vehicle.CreatePedOnSeat(i == 0 ? VehicleSeat.Driver : VehicleSeat.Passenger, new Model("s_m_m_security_01"));
                if (guard == null) continue;
                guard.IsPersistent = true;
                guard.Weapons.Give(WeaponHash.Pistol, 120, true, true);
                _npcs.Add(guard);
            }
            if (_npcs.Count > 0) _npcs[0].Task.CruiseWithVehicle(_vehicle, 14f, DrivingStyle.Normal);
            _bagsLeft = JobRules.VanBags(_rng);
            Track(_vehicle, BlipColor.Red, "Xe cho tien");
            _objective = "Chan xe cho tien lai";
            Perf.SetSpawned(ModName, _npcs.Count);
            return true;
        }

        private bool StartCarOrder(Ped player)
        {
            if (!ModUtil.TryGetRoadNode(player.Position + RandomDir() * 600f, out Vector3 node, out float heading)) return false;
            Vector3 park = World.GetNextPositionOnStreet(node, true);
            _vehicle = ModUtil.SpawnVehicle(_orderModel, park == Vector3.Zero ? node : park, heading);
            if (_vehicle == null) return false;
            _vehicle.IsPersistent = true;
            _vehicle.PlaceOnGround();
            if (!ModUtil.TryGetRoadNode(_vehicle.Position + RandomDir() * 1400f, out _dropoff, out _)) _dropoff = player.Position;
            Track(_vehicle, BlipColor.Yellow, "Xe can lay");
            _objective = $"Lay chiec {_orderModel.ToUpper()}";
            return true;
        }

        private bool StartDebt(Ped player)
        {
            if (!ModUtil.TryGetRoadNode(player.Position + RandomDir() * 500f, out Vector3 node, out _)) return false;
            Vector3 walk = World.GetNextPositionOnSidewalk(node);
            if (!Perf.TryReserveSpawn(1, essential: true)) return false;
            Ped debtor = ModUtil.SpawnPed(_rng.Next(2) == 0 ? "a_m_m_skater_01" : "a_m_y_downtown_01", walk == Vector3.Zero ? node : walk, 0f);
            if (debtor == null) return false;
            debtor.IsPersistent = true;
            debtor.Task.StartScenario("WORLD_HUMAN_SMOKING", 0f);
            _npcs.Add(debtor);
            Track(debtor, BlipColor.Orange, "Con no");
            _objective = $"Tim con no (${_debt:N0})";
            Perf.SetSpawned(ModName, 1);
            return true;
        }

        private Vector3 RandomDir()
        {
            double a = _rng.NextDouble() * Math.PI * 2;
            return new Vector3((float)Math.Cos(a), (float)Math.Sin(a), 0f);
        }

        private void Track(Entity e, BlipColor c, string name)
        {
            if (_blip != null && _blip.Exists()) _blip.Delete();
            _blip = e.AddBlip();
            _blip.Color = c;
            _blip.ShowRoute = true;
            _blip.Name = name;
        }

        private void TrackPoint(Vector3 p, string name)
        {
            if (_blip != null && _blip.Exists()) _blip.Delete();
            _blip = World.CreateBlip(p);
            _blip.Color = BlipColor.Yellow;
            _blip.ShowRoute = true;
            _blip.Name = name;
        }

        // ------------------------------------------------------------------ đang làm

        private void Tracking(Ped player, float dt)
        {
            if (_type == JobType.DebtCollect && _npcs.Count > 0 && ModUtil.IsAlive(_npcs[0]))
            {
                Ped debtor = _npcs[0];
                bool aiming = Game.Player.IsAiming && Game.Player.TargetedEntity == debtor;
                _aimedSec = aiming ? _aimedSec + dt : Math.Max(0, _aimedSec - dt);
            }
        }

        private void UpdateJob(Ped player, int now)
        {
            switch (_type)
            {
                case JobType.ArmoredVan: UpdateVan(player, now); break;
                case JobType.CarOrder: UpdateCarOrder(player); break;
                default: UpdateDebt(player); break;
            }
        }

        private void UpdateVan(Ped player, int now)
        {
            if (_vehicle == null || !_vehicle.Exists()) { Fail("Mat dau xe cho tien."); return; }

            // Đụng tới xe -> báo động
            if (!_alarmed && (_vehicle.HasBeenDamagedBy(player) || (player.CurrentVehicle != null && _vehicle.HasBeenDamagedBy(player.CurrentVehicle))))
            {
                _alarmed = true;
                ModBus.ReportCrime("Cuop xe cho tien", 3, _vehicle.Position, true);
                ModBus.SocialEvent("heist", "Cuop xe cho tien", 3, _vehicle.Position, !ModUtil.PlayerMasked());
            }

            bool stopped = _vehicle.Speed < 0.5f;
            _stoppedSince = stopped ? (_stoppedSince == 0 ? now : _stoppedSince) : 0;
            bool driverGone = _npcs.Count == 0 || !ModUtil.IsAlive(_npcs[0]) || !_npcs[0].IsInVehicle(_vehicle);
            bool halted = (stopped && now - _stoppedSince > 3000 && _alarmed) || driverGone || _vehicle.IsDead;

            if (halted && !_guardsOut)
            {
                _guardsOut = true;
                foreach (Ped g in _npcs)
                    if (ModUtil.IsAlive(g)) { g.Task.LeaveVehicle(); g.Task.FightAgainst(player); }
                _objective = "Mo cua sau xe (giu E o duoi xe)";
                if (_blip != null) _blip.ShowRoute = false;
            }
            if (!_guardsOut) return;

            Vector3 rear = _vehicle.Position - _vehicle.ForwardVector * 3.6f;
            if (player.IsInVehicle() || player.Position.DistanceTo(rear) > 2.2f) return;
            if (_bagsLeft <= 0) { Succeed(0, "Da vet sach xe cho tien. Chay di, tien se duoc dem khi an toan."); return; }

            ModUtil.HelpText($"Giu ~INPUT_CONTEXT~ lay tui tien ({_bagsLeft} tui)");
            if (!Game.IsControlPressed(GTA.Control.Context)) return;
            int end = Game.GameTime + 4000;
            while (Game.GameTime < end)
            {
                if (!Game.IsControlPressed(GTA.Control.Context) || player.IsDead || player.Position.DistanceTo(rear) > 2.5f) return;
                ModUtil.HelpText($"Dang lay tien... {(end - Game.GameTime) / 1000f:0.0}s");
                Yield();
            }
            if (CashBags.Add(JobRules.VanBagValue(_rng), out string err)) { _bagsLeft--; Notification.Show($"~g~+1 tui tien~s~ ({_bagsLeft} con lai)."); }
            else { Notification.Show("~r~" + err); _bagsLeft = 0; }
        }

        private void UpdateCarOrder(Ped player)
        {
            if (_vehicle == null || !_vehicle.Exists() || _vehicle.IsDead) { Fail("Xe da bi pha huy."); return; }
            if (player.CurrentVehicle == _vehicle && _objective.StartsWith("Lay"))
            {
                TrackPoint(_dropoff, "Diem giao xe");
                _objective = "Giao xe toi diem hen";
            }
            if (player.CurrentVehicle != _vehicle || _vehicle.Position.DistanceTo(_dropoff) > 10f || _vehicle.Speed > 1f) return;
            if (Game.Player.WantedLevel > 0) { ModUtil.HelpText("Cat duoi canh sat truoc da!"); return; }

            int pay = JobRules.CarOrderPay(ClassValue(_vehicle), _vehicle.BodyHealth, _vehicle.EngineHealth);
            GTA.UI.Screen.FadeOut(400);
            Wait(450);
            player.Task.WarpOutOfVehicle(_vehicle);
            Wait(100);
            _vehicle.Delete();
            _vehicle = null;
            GTA.UI.Screen.FadeIn(400);
            Game.Player.Money += pay;
            Succeed(pay, $"Xe dep day. ${pay:N0} cho may.");
        }

        private void UpdateDebt(Ped player)
        {
            if (_npcs.Count == 0 || _npcs[0] == null || !_npcs[0].Exists()) { Fail("Con no da tron mat."); return; }
            Ped debtor = _npcs[0];
            if (debtor.IsDead) { Fail("Nguoi chet thi khong tra no duoc!"); return; }

            float dist = debtor.Position.DistanceTo(player.Position);
            if (dist < 12f && _objective.StartsWith("Tim"))
            {
                _objective = "Ep con no tra tien (chia sung / danh)";
                ModUtil.Speak(debtor, "GENERIC_FRIGHTENED_MED");
                if (_rng.Next(100) < 30) { debtor.Task.ClearAll(); debtor.Task.ReactAndFlee(player); _objective = "Con no bo chay - duoi theo!"; }
            }
            if (dist > 200f) { Fail("Con no da tron mat."); return; }

            float hp = debtor.MaxHealth > 0 ? (float)debtor.Health / debtor.MaxHealth : 1f;
            if (dist < 10f && JobRules.DebtorPays(_aimedSec, hp))
            {
                debtor.Task.ClearAll();
                debtor.Task.HandsUp(3000);
                ModUtil.Speak(debtor, "GENERIC_FRIGHTENED_HIGH");
                ModBus.ReportCrime("Doi no bang vu luc", 1, debtor.Position, false);
                int cut = JobRules.DebtCut(_debt);
                Game.Player.Money += cut;
                // Có mod Valuables: con nợ nộp thêm đồng hồ / nhẫn (rơi xuống đất để nhặt)
                GtaMods.Core.WorldItems.SpawnLoot?.Invoke("debtor", debtor.Position + debtor.ForwardVector * 0.6f);
                Succeed(cut, $"Doi duoc ${_debt:N0}. Phan cua may ${cut:N0}.");
            }
        }

        private static int ClassValue(Vehicle v)
        {
            switch (v.ClassType)
            {
                case VehicleClass.Super: return 15000;
                case VehicleClass.Sports: return 9000;
                case VehicleClass.SportsClassics: return 9000;
                case VehicleClass.Coupes: return 6000;
                case VehicleClass.SUVs: return 6000;
                case VehicleClass.Muscle: return 5000;
                case VehicleClass.Sedans: return 4000;
                default: return 3000;
            }
        }

        // ------------------------------------------------------------------ kết thúc

        private void Succeed(int earned, string message)
        {
            _done++;
            _earned += earned;
            SaveStats();
            ModBus.PhoneMessage(Boss, message);
            Cleanup(false);
        }

        private void Fail(string reason)
        {
            ModBus.PhoneMessage(Boss, "That bai: " + reason);
            Cleanup(false);
        }

        private void Cleanup(bool hard)
        {
            _stage = Stage.Idle;
            if (_blip != null && _blip.Exists()) _blip.Delete();
            _blip = null;
            foreach (Ped p in _npcs)
            {
                if (p == null || !p.Exists()) continue;
                if (hard && !p.IsOnScreen) p.Delete(); else p.MarkAsNoLongerNeeded();
            }
            _npcs.Clear();
            if (_vehicle != null && _vehicle.Exists())
            {
                if (hard && !_vehicle.IsOnScreen) _vehicle.Delete(); else _vehicle.MarkAsNoLongerNeeded();
            }
            _vehicle = null;
            _objective = "";
            Perf.SetSpawned(ModName, 0);
        }
    }
}
