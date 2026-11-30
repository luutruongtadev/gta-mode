using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Menus;

namespace SmartPhone
{
    /// <summary>
    /// Điện thoại kiểu mới (mặc định phím F2):
    ///  - Gọi taxi thật: xe tới đón, chở tới waypoint, tính tiền theo quãng đường, có thể bỏ qua chuyến đi.
    ///  - Gọi đồng bọn: 1-3 người theo bạn và chiến đấu cùng.
    ///  - Gọi xe cá nhân: đưa chiếc xe vừa đi tới gần bạn.
    ///  - Việc làm: giao hàng có giới hạn thời gian.
    ///  - Ngân hàng (cần mod Economy), bản đồ cửa hàng (cho mod StoreRobbery), giờ &amp; thời tiết.
    /// </summary>
    public class Main : Script
    {
        private enum TaxiState { None, Coming, Waiting, Riding, Arrived }

        private static readonly Vector3[] Stores =
        {
            new Vector3(24.4f, -1345.6f, 29.5f), new Vector3(-3040.7f, 583.9f, 7.9f), new Vector3(-3243.9f, 999.9f, 12.8f),
            new Vector3(1728.6f, 6417.1f, 35.0f), new Vector3(1697.2f, 4923.4f, 42.1f), new Vector3(2678.0f, 3279.4f, 55.2f),
            new Vector3(549.0f, 2671.4f, 42.2f), new Vector3(1959.9f, 3740.0f, 32.3f), new Vector3(372.8f, 328.1f, 103.6f),
            new Vector3(2557.2f, 380.8f, 108.6f), new Vector3(-47.5f, -1758.7f, 29.4f), new Vector3(1164.9f, -323.6f, 69.2f),
            new Vector3(-706.1f, -913.5f, 19.2f), new Vector3(-1820.0f, 794.2f, 138.1f), new Vector3(1134.2f, -982.5f, 46.4f),
            new Vector3(-1222.0f, -908.3f, 12.3f), new Vector3(-1486.2f, -378.0f, 40.2f), new Vector3(-2966.4f, 391.6f, 15.0f),
            new Vector3(1165.9f, 2710.8f, 38.2f),
        };

        private readonly Keys _phoneKey;
        private readonly float _taxiBaseFare, _taxiPerKm;
        private readonly int _crewCost, _maxCrew;

        private readonly ObjectPool _pool = new ObjectPool();
        private readonly NativeMenu _phone;
        private NativeItem _bankItem, _infoItem;
        private Prop _phoneProp;
        private readonly TextElement _hud;

        // Taxi
        private TaxiState _taxiState;
        private Vehicle _taxi;
        private Ped _taxiDriver;
        private Blip _taxiBlip;
        private Vector3 _rideStart, _rideDest;

        // Đồng bọn
        private readonly List<Ped> _crew = new List<Ped>();
        private int _nextCrewUpdate, _nextJobHud;

        // Giao hàng
        private bool _jobActive;
        private Vector3 _jobDest;
        private Blip _jobBlip;
        private int _jobDeadline, _jobReward;

        // Bản đồ cửa hàng
        private readonly List<Blip> _storeBlips = new List<Blip>();

        public Main()
        {
            _phoneKey = Settings.GetValue("General", "PhoneKey", Keys.F2);
            _taxiBaseFare = Settings.GetValue("Taxi", "BaseFare", 20f);
            _taxiPerKm = Settings.GetValue("Taxi", "PricePerKm", 40f);
            _crewCost = Settings.GetValue("Crew", "CostPerMember", 500);
            // Không vượt giới hạn đồng đội chung của preset hiệu năng (Balanced: 2)
            _maxCrew = Math.Min(Settings.GetValue("Crew", "MaxMembers", 2), GtaMods.Shared.Perf.MaxCrew);

            _phone = new NativeMenu("Dien thoai", "iFruit");
            _pool.Add(_phone);
            BuildMenu();

            _hud = new TextElement("", new PointF(GTA.UI.Screen.Width / 2f, 40f), 0.45f, Color.White,
                GTA.UI.Font.ChaletLondon, Alignment.Center) { Outline = true, Shadow = true };

            Tick += GtaMods.Shared.Perf.Wrap(this, "SmartPhone", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) => { PutAway(); EndTaxi(true); DismissCrew(); EndJob(null); ToggleStoreMap(false); };
        }

        // ------------------------------------------------------------------ menu

        private void BuildMenu()
        {
            _infoItem = new NativeItem("Gio & thoi tiet", "");
            _phone.Add(_infoItem);

            AddApp("Goi taxi", "Taxi toi don. Dat waypoint truoc de chon diem den.", CallTaxi);
            AddApp("Huy taxi", "", () => { EndTaxi(false); Notification.Show("Da huy taxi."); });
            AddApp($"Goi dong bon (${_crewCost}/nguoi)", $"Toi da {_maxCrew} nguoi di theo ban", CallCrew);
            AddApp("Giai tan dong bon", "", DismissCrew);
            AddApp("Goi xe ca nhan", "Dua chiec xe ban vua di toi gan day", DeliverLastVehicle);
            AddApp("Viec lam: giao hang", "Giao goi hang toi dia chi trong thoi gian gioi han", StartJob);
            AddApp("Huy viec dang lam", "", () => EndJob("~o~Da huy viec."));

            var storeMap = new NativeCheckboxItem("Ban do cua hang", "Hien cac cua hang 24/7, LTD, Rob's Liquor tren ban do", false);
            storeMap.CheckboxChanged += (s, e) => ToggleStoreMap(storeMap.Checked);
            _phone.Add(storeMap);

            _bankItem = new NativeItem("Ngan hang", "Can cai mod Economy");
            _phone.Add(_bankItem);

            _phone.Shown += (s, e) => RefreshInfo();
        }

        private void AddApp(string title, string desc, Action action)
        {
            var item = new NativeItem(title, desc);
            item.Activated += (s, e) => { _phone.Visible = false; action(); };
            _phone.Add(item);
        }

        private void RefreshInfo()
        {
            TimeSpan t = World.CurrentTimeOfDay;
            _infoItem.AltTitle = $"{t.Hours:00}:{t.Minutes:00} - {World.Weather}";
            int? bank = ModBus.BankBalance;
            _bankItem.AltTitle = bank.HasValue ? $"${bank.Value:N0}" : "--";
            _bankItem.Description = bank.HasValue ? "So du tai khoan" : "Can cai mod Economy de dung ngan hang";
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _phoneKey) return;
            if (_phone.Visible) { _phone.Visible = false; return; }
            if (ModUtil.PlayerPed.IsDead) return;
            _phone.Visible = true;
            TakeOut();
        }

        private void TakeOut()
        {
            Ped player = ModUtil.PlayerPed;
            if (_phoneProp != null && _phoneProp.Exists()) return;
            _phoneProp = ModUtil.SpawnProp("prop_npc_phone_02", player.Position);
            if (_phoneProp != null)
            {
                int bone = Function.Call<int>(Hash.GET_PED_BONE_INDEX, player, 28422);
                Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, _phoneProp, player, bone, 0f, 0f, 0f, 0f, 0f, 0f, true, true, false, false, 2, true);
            }
            if (!player.IsInVehicle() && ModUtil.RequestAnimDict("cellphone@"))
                player.Task.PlayAnimation("cellphone@", "cellphone_text_read_base", 4f, -1,
                    AnimationFlags.Loop | AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
        }

        private void PutAway()
        {
            if (_phoneProp == null) return;
            if (_phoneProp.Exists()) _phoneProp.Delete();
            _phoneProp = null;
            Ped player = ModUtil.PlayerPed;
            if (ModUtil.IsPlayingAnim(player, "cellphone@", "cellphone_text_read_base")) player.Task.ClearAll();
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            _pool.Process();
            if (!_pool.AreAnyVisible && _phoneProp != null) PutAway();

            Ped player = ModUtil.PlayerPed;
            if (player.IsDead)
            {
                EndTaxi(false);
                EndJob("~r~That bai: ban da gap nan.");
                return;
            }

            UpdateTaxi(player);
            if (_crew.Count > 0 && ModUtil.Every(ref _nextCrewUpdate, 500)) UpdateCrew();
            UpdateJob(player);
        }

        // ------------------------------------------------------------------ taxi

        private void CallTaxi()
        {
            if (_taxiState != TaxiState.None) { Notification.Show("Taxi dang tren duong toi."); return; }
            Ped player = ModUtil.PlayerPed;

            Vector3 spawnNear = ModUtil.RandomGroundPoint(player.Position, 110f, 160f);
            if (spawnNear == Vector3.Zero) spawnNear = player.Position + player.ForwardVector * -130f;
            if (!ModUtil.TryGetRoadNode(spawnNear, out Vector3 node, out float heading)) { Notification.Show("~r~Khong co duong cho taxi toi."); return; }

            _taxi = ModUtil.SpawnVehicle("taxi", node, heading);
            if (_taxi == null) return;
            _taxi.IsPersistent = true;
            _taxiDriver = _taxi.CreatePedOnSeat(VehicleSeat.Driver, new Model("a_m_y_stlat_01"));
            _taxiDriver.IsPersistent = true;
            _taxiDriver.BlockPermanentEvents = true;
            _taxiBlip = _taxi.AddBlip();
            _taxiBlip.Sprite = BlipSprite.PersonalVehicleCar;
            _taxiBlip.Color = BlipColor.Yellow;
            _taxiBlip.Name = "Taxi";

            ModUtil.TryGetRoadNode(player.Position, out Vector3 pickup, out _);
            _taxiDriver.Task.DriveTo(_taxi, pickup, 8f, 18f, DrivingStyle.Normal);
            _taxiState = TaxiState.Coming;
            ReportSpawned();
            Notification.Show("~y~Downtown Cab Co.~s~ Taxi dang toi don ban.");
        }

        private void UpdateTaxi(Ped player)
        {
            if (_taxiState == TaxiState.None) return;
            if (!ModUtil.IsAlive(_taxi) || !ModUtil.IsAlive(_taxiDriver) || !_taxi.IsDriveable)
            {
                Notification.Show("~r~Chuyen taxi da bi huy.");
                EndTaxi(false);
                return;
            }

            float dist = _taxi.Position.DistanceTo(player.Position);
            switch (_taxiState)
            {
                case TaxiState.Coming:
                    if (dist < 15f)
                    {
                        _taxiDriver.Task.ClearAll();
                        _taxi.SoundHorn(800);
                        _taxiState = TaxiState.Waiting;
                    }
                    break;

                case TaxiState.Waiting:
                    if (player.CurrentVehicle == _taxi)
                    {
                        if (!Game.IsWaypointActive) { ModUtil.HelpText("Dat ~y~waypoint~s~ tren ban do de chon diem den."); break; }
                        _rideStart = player.Position;
                        _rideDest = World.WaypointPosition;
                        ModUtil.TryGetRoadNode(_rideDest, out Vector3 destNode, out _);
                        _rideDest = destNode;
                        _taxiDriver.Task.DriveTo(_taxi, _rideDest, 10f, 22f, DrivingStyle.Normal);
                        _taxiState = TaxiState.Riding;
                        Notification.Show("Tai xe: \"Ngoi yen nhe, toi dua ban toi noi.\"");
                    }
                    else if (dist < 10f && !player.IsInVehicle())
                    {
                        ModUtil.HelpText("Nhan ~INPUT_CONTEXT~ de len taxi");
                        if (Game.IsControlJustPressed(GTA.Control.Context))
                            player.Task.EnterVehicle(_taxi, _taxi.IsSeatFree(VehicleSeat.RightRear) ? VehicleSeat.RightRear : VehicleSeat.LeftRear);
                    }
                    else if (dist > 150f) { Notification.Show("Taxi da bo di vi khong thay ban."); EndTaxi(false); }
                    break;

                case TaxiState.Riding:
                    if (player.CurrentVehicle != _taxi) { Notification.Show("Ban da xuong xe giua duong."); ChargeFare(player); EndTaxi(false); break; }
                    ModUtil.HelpText("Nhan ~INPUT_CONTEXT~ de bo qua chuyen di");
                    if (Game.IsControlJustPressed(GTA.Control.Context)) SkipRide();
                    if (_taxi.Position.DistanceTo(_rideDest) < 25f)
                    {
                        _taxiDriver.Task.ClearAll();
                        Function.Call(Hash.TASK_VEHICLE_TEMP_ACTION, _taxiDriver, _taxi, 1, 3000); // phanh lại
                        ChargeFare(player);
                        _taxiState = TaxiState.Arrived;
                    }
                    break;

                case TaxiState.Arrived:
                    if (player.CurrentVehicle != _taxi) EndTaxi(false);
                    break;
            }
        }

        private void SkipRide()
        {
            GTA.UI.Screen.FadeOut(600);
            Wait(700);
            float heading = 0f;
            ModUtil.TryGetRoadNode(_rideDest, out Vector3 node, out heading);
            _taxi.Position = node;
            _taxi.Heading = heading;
            _taxi.PlaceOnGround();
            _taxiDriver.Task.ClearAll();
            Wait(500);
            GTA.UI.Screen.FadeIn(600);
        }

        private void ChargeFare(Ped player)
        {
            float km = _rideStart.DistanceTo(player.Position) / 1000f;
            int fare = (int)(_taxiBaseFare + km * _taxiPerKm);
            int paid = Math.Min(fare, Game.Player.Money);
            Game.Player.Money -= paid;
            Notification.Show(paid < fare
                ? $"~r~Ban khong du tien!~s~ Tra duoc ${paid}/{fare}. Tai xe chui ban."
                : $"Cuoc taxi: ~g~${fare}~s~ ({km:0.0} km)");
        }

        private void EndTaxi(bool delete)
        {
            if (_taxiBlip != null && _taxiBlip.Exists()) _taxiBlip.Delete();
            if (ModUtil.IsAlive(_taxiDriver))
            {
                _taxiDriver.BlockPermanentEvents = false;
                if (ModUtil.IsAlive(_taxi) && !delete) _taxiDriver.Task.CruiseWithVehicle(_taxi, 15f, DrivingStyle.Normal);
            }
            foreach (Entity e in new Entity[] { _taxiDriver, _taxi })
            {
                if (e == null || !e.Exists()) continue;
                if (delete) e.Delete(); else e.MarkAsNoLongerNeeded();
            }
            _taxi = null;
            _taxiDriver = null;
            _taxiBlip = null;
            _taxiState = TaxiState.None;
            ReportSpawned();
        }

        // ------------------------------------------------------------------ đồng bọn

        private void CallCrew()
        {
            Ped player = ModUtil.PlayerPed;
            _crew.RemoveAll(p => !ModUtil.IsAlive(p));
            if (_crew.Count >= _maxCrew) { Notification.Show("Da du nguoi."); return; }
            if (Game.Player.Money < _crewCost) { Notification.Show($"~r~Can ${_crewCost} tien mat."); return; }

            int hash = player.Model.Hash;
            string model = hash == Game.GenerateHash("player_one") ? "g_m_y_famca_01"
                         : hash == Game.GenerateHash("player_two") ? "g_m_y_lost_01"
                         : "s_m_m_highsec_01";

            Vector3 pos = ModUtil.RandomGroundPoint(player.Position, 25f, 40f);
            if (pos == Vector3.Zero) pos = player.Position + player.RightVector * 3f;
            Ped p = ModUtil.SpawnPed(model, pos);
            if (p == null) return;

            Game.Player.Money -= _crewCost;
            p.IsPersistent = true;
            p.Weapons.Give(WeaponHash.CarbineRifle, 500, true, true);
            p.Weapons.Give(WeaponHash.Pistol, 200, false, true);
            p.Armor = 100;
            p.Accuracy = 45;
            player.PedGroup.Add(p, false);
            p.RelationshipGroup = player.RelationshipGroup;
            Function.Call(Hash.SET_PED_COMBAT_ABILITY, p, 2);
            Blip b = p.AddBlip();
            b.Color = BlipColor.Blue;
            b.Scale = 0.7f;
            b.Name = "Dong bon";
            _crew.Add(p);
            ReportSpawned();
            Notification.Show($"~b~Dong bon~s~ dang toi ({_crew.Count}/{_maxCrew}).");
        }

        private void ReportSpawned() =>
            Perf.SetSpawned("SmartPhone", _crew.Count + (_taxiDriver != null ? 1 : 0));

        private void UpdateCrew()
        {
            for (int i = _crew.Count - 1; i >= 0; i--)
            {
                Ped p = _crew[i];
                if (p == null || !p.Exists() || p.IsDead)
                {
                    if (p != null && p.Exists())
                    {
                        if (p.AttachedBlip != null && p.AttachedBlip.Exists()) p.AttachedBlip.Delete();
                        p.MarkAsNoLongerNeeded();
                    }
                    _crew.RemoveAt(i);
                    ReportSpawned();
                }
            }
        }

        private void DismissCrew()
        {
            foreach (Ped p in _crew)
            {
                if (p == null || !p.Exists()) continue;
                if (p.AttachedBlip != null && p.AttachedBlip.Exists()) p.AttachedBlip.Delete();
                p.LeaveGroup();
                if (p.IsAlive) p.Task.WanderAround();
                p.MarkAsNoLongerNeeded();
            }
            if (_crew.Count > 0) Notification.Show("Dong bon da giai tan.");
            _crew.Clear();
            ReportSpawned();
        }

        // ------------------------------------------------------------------ xe cá nhân

        private void DeliverLastVehicle()
        {
            Ped player = ModUtil.PlayerPed;
            Vehicle v = player.LastVehicle;
            if (!ModUtil.IsAlive(v) || v == player.CurrentVehicle) { Notification.Show("~r~Khong co xe nao de goi."); return; }
            if (!ModUtil.TryGetRoadNode(player.Position + player.ForwardVector * 15f, out Vector3 node, out float heading))
            { Notification.Show("~r~Khong co duong gan day."); return; }

            if (v.Position.DistanceTo(player.Position) < 40f) { Notification.Show("Xe cua ban o ngay gan day."); return; }
            v.Position = node;
            v.Heading = heading;
            v.PlaceOnGround();
            v.Repair();
            Blip b = v.AttachedBlip ?? v.AddBlip();
            b.Sprite = BlipSprite.PersonalVehicleCar;
            b.Color = BlipColor.Blue;
            Notification.Show($"~b~{v.LocalizedName}~s~ da duoc dua toi.");
        }

        // ------------------------------------------------------------------ giao hàng

        private void StartJob()
        {
            if (_jobActive) { Notification.Show("Ban dang co viec roi."); return; }
            Ped player = ModUtil.PlayerPed;

            for (int attempt = 0; attempt < 10; attempt++)
            {
                double a = ModUtil.Rng.NextDouble() * Math.PI * 2;
                float d = 800f + (float)ModUtil.Rng.NextDouble() * 1700f;
                Vector3 guess = player.Position + new Vector3((float)Math.Cos(a) * d, (float)Math.Sin(a) * d, 0);
                if (!ModUtil.TryGetRoadNode(guess, out Vector3 node, out _)) continue;
                float dist = node.DistanceTo(player.Position);
                if (dist < 600f) continue;

                _jobDest = node;
                _jobDeadline = Game.GameTime + (int)(dist / 14f * 1000f) + 30_000;
                _jobReward = (int)(dist * 0.6f) + 150;
                _jobBlip = World.CreateBlip(node);
                _jobBlip.Sprite = BlipSprite.Package;
                _jobBlip.Color = BlipColor.Yellow;
                _jobBlip.ShowRoute = true;
                _jobBlip.Name = "Diem giao hang";
                _jobActive = true;
                Notification.Show($"~y~Viec moi:~s~ giao hang toi {World.GetZoneLocalizedName(node)} ({dist / 1000f:0.0} km).~n~Thuong ~g~${_jobReward}");
                return;
            }
            Notification.Show("~r~Khong tim duoc dia chi giao hang. Thu lai.");
        }

        private void UpdateJob(Ped player)
        {
            if (!_jobActive) return;
            int left = _jobDeadline - Game.GameTime;
            if (left <= 0) { EndJob("~r~Giao hang that bai:~s~ qua gio."); return; }

            if (ModUtil.Every(ref _nextJobHud, 250))
                _hud.Caption = $"Giao hang: ~y~{left / 60000}:{left / 1000 % 60:00}~s~ - {player.Position.DistanceTo(_jobDest) / 1000f:0.00} km";
            _hud.Draw();

            if (player.Position.DistanceTo(_jobDest) < 12f && (player.CurrentVehicle == null || player.CurrentVehicle.Speed < 3f))
            {
                int bonus = left / 1000;
                Game.Player.Money += _jobReward + bonus;
                EndJob($"~g~Giao hang thanh cong!~s~ +${_jobReward} (thuong nhanh ${bonus})");
            }
        }

        private void EndJob(string message)
        {
            if (!_jobActive) return;
            _jobActive = false;
            if (_jobBlip != null && _jobBlip.Exists()) _jobBlip.Delete();
            _jobBlip = null;
            if (message != null) Notification.Show(message);
        }

        // ------------------------------------------------------------------ bản đồ cửa hàng

        private void ToggleStoreMap(bool on)
        {
            foreach (Blip b in _storeBlips) if (b.Exists()) b.Delete();
            _storeBlips.Clear();
            if (!on) return;
            foreach (Vector3 s in Stores)
            {
                Blip b = World.CreateBlip(s);
                b.Sprite = BlipSprite.Store;
                b.Color = BlipColor.Green;
                b.Scale = 0.75f;
                b.IsShortRange = true;
                b.Name = "Cua hang";
                _storeBlips.Add(b);
            }
        }
    }
}
