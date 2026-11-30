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

namespace XeOm
{
    /// <summary>
    /// Xe ôm công nghệ:
    ///  - F6 bật / tắt ứng dụng (phải ngồi trên xe máy; không có xe thì thuê Faggio $30).
    ///  - Có cuốc mới: Y nhận, N bỏ qua. Chở khách (NPC ngồi sau) hoặc giao đồ ăn (lấy ở quán, đưa tận tay khách).
    ///  - Cước theo km, giờ cao điểm giá cao; chấm sao theo cách lái (đâm xe, chạy ẩu, trễ giờ); 5 sao có tiền boa.
    ///  - Bị truy nã -> khách hủy. Té xe -> khách bỏ đi. Thống kê lưu theo nhân vật.
    /// Tối đa 1 NPC (khách hoặc người nhận đồ), chỉ khi đang có cuốc.
    /// </summary>
    public class Main : Script
    {
        private const string ModName = "XeOm";

        private static readonly string[] PassengerModels =
        {
            "a_m_y_business_01", "a_f_y_business_02", "a_m_y_hipster_02", "a_f_y_hipster_01", "a_m_y_genstreet_01",
            "a_f_y_genhot_01", "a_m_m_skater_01", "a_f_y_tourist_02", "a_m_y_vinewood_02", "a_f_m_eastsa_02",
        };

        private enum Stage { Offline, Waiting, Offered, ToPickup, Boarding, ToDropoff, ToRestaurant, ToCustomer }

        private readonly Keys _appKey, _acceptKey, _declineKey;
        private readonly Random _rng = new Random();
        private readonly TextElement _hud;

        private Stage _stage = Stage.Offline;
        private JobKind _kind;
        private Vector3 _pickup, _dropoff;
        private float _km;
        private int _fare, _deadline, _nextRequest, _offerExpire, _lastTick, _nextCheck, _jobStart;
        private Ped _client;
        private Blip _blip;
        private int _crashes;
        private float _recklessSec, _lastSpeed;

        // Thống kê (lưu)
        private string _character;
        private int _trips, _todayEarn;
        private long _ratingSum, _totalEarn;

        public Main()
        {
            _appKey = Settings.GetValue("Keys", "App", Keys.F6);
            _acceptKey = Settings.GetValue("Keys", "Accept", Keys.Y);
            _declineKey = Settings.GetValue("Keys", "Decline", Keys.N);
            _hud = new TextElement("", new PointF(GTA.UI.Screen.Width - 20f, 200f), 0.36f, Color.White,
                GTA.UI.Font.ChaletLondon, Alignment.Right) { Outline = true };

            // Ứng dụng Grab trong điện thoại F2 (mod SmartPhone)
            ModBus.RegisterPhoneApp("grab", "Grab", unchecked((int)0xFF00B14F), PhoneItems);

            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(ModName, OnKeyDown);
            Aborted += (s, e) => { ModBus.UnregisterPhoneApp("grab"); EndJob(null, false); GoOffline(); SaveStats(); SaveManager.Flush(); };
        }

        // ------------------------------------------------------------------ thống kê

        private void EnsureCharacter()
        {
            string who = Character.Current;
            if (who == _character) return;
            SaveStats();
            _character = who;
            string[] f = SaveManager.Get(ModName, who, "0|0|0").Split('|');
            int.TryParse(f[0], out _trips);
            long.TryParse(f.Length > 1 ? f[1] : "0", out _ratingSum);
            long.TryParse(f.Length > 2 ? f[2] : "0", out _totalEarn);
        }

        private void SaveStats()
        {
            if (_character == null) return;
            SaveManager.Set(ModName, _character, string.Join("|", _trips.ToString(CultureInfo.InvariantCulture),
                _ratingSum.ToString(CultureInfo.InvariantCulture), _totalEarn.ToString(CultureInfo.InvariantCulture)));
        }

        private float AvgRating => XeOmRules.Average(_ratingSum, _trips);

        // ------------------------------------------------------------------ phím

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            Ped player = ModUtil.PlayerPed;
            if (e.KeyCode == _appKey)
            {
                if (_stage == Stage.Offline) GoOnline(player);
                else { EndJob("Da tat ung dung.", false); GoOffline(); }
            }
            else if (_stage == Stage.Offered && e.KeyCode == _acceptKey) AcceptJob();
            else if (_stage == Stage.Offered && e.KeyCode == _declineKey) { _stage = Stage.Waiting; ScheduleNext(); Notification.Show("Da bo qua cuoc."); }
        }

        private static bool OnBike(Ped p) => p.IsInVehicle() && p.CurrentVehicle.ClassType == VehicleClass.Motorcycles;

        private void GoOnline(Ped player)
        {
            EnsureCharacter();
            if (ModUtil.ShouldPause()) return;
            if (!OnBike(player))
            {
                // Thuê Faggio
                if (player.IsInVehicle()) { Notification.Show("~o~Can xe may~s~ de chay xe om."); return; }
                if (Game.Player.Money < 30) { Notification.Show("~r~Khong du $30 thue xe."); return; }
                if (!ModUtil.TryGetRoadNode(player.Position + player.ForwardVector * 4f, out Vector3 node, out float heading)) node = player.Position + player.RightVector * 2f;
                Vehicle bike = ModUtil.SpawnVehicle("faggio", node, heading);
                if (bike == null) return;
                bike.PlaceOnGround();
                Game.Player.Money -= 30;
                player.SetIntoVehicle(bike, VehicleSeat.Driver);
                Notification.Show("Da thue xe ~b~Faggio~s~ ($30).");
            }
            _stage = Stage.Waiting;
            _todayEarn = 0;
            ScheduleNext();
            Notification.Show($"~g~XE OM: ONLINE~s~~n~Danh gia {AvgRating:0.0}* sau {_trips} chuyen. Cho cuoc...");
        }

        private List<Tuple<string, string, Action>> PhoneItems()
        {
            EnsureCharacter();
            var l = new List<Tuple<string, string, Action>>();
            bool online = _stage != Stage.Offline;
            l.Add(Tuple.Create(online ? "Tat ung dung" : "Bat ung dung (nhan cuoc)",
                online ? "Dang online" : "Can ngoi tren xe may, khong co xe thi thue Faggio $30",
                (Action)(() => { if (online) { EndJob("Da tat ung dung.", false); GoOffline(); } else GoOnline(ModUtil.PlayerPed); })));
            if (_stage == Stage.Offered)
            {
                l.Add(Tuple.Create($"Nhan cuoc ${_fare}", $"{(_kind == JobKind.Ride ? "Cho khach" : "Giao do an")} {_km:0.0} km", (Action)AcceptJob));
                l.Add(Tuple.Create("Bo qua cuoc", "", (Action)(() => { _stage = Stage.Waiting; ScheduleNext(); })));
            }
            l.Add(Tuple.Create("Danh gia", $"{AvgRating:0.0} sao sau {_trips} chuyen", (Action)null));
            l.Add(Tuple.Create("Thu nhap", $"Ca nay ${_todayEarn:N0} - tong ${_totalEarn:N0}", (Action)null));
            l.Add(Tuple.Create("Gia cuoc hien tai", $"x{XeOmRules.Surge(World.CurrentTimeOfDay.Hours):0.0} (cao diem 7-9h, 11-13h, 17-19h)", (Action)null));
            return l;
        }

        private void GoOffline()
        {
            if (_stage == Stage.Offline) return;
            _stage = Stage.Offline;
            SaveStats();
            if (_todayEarn > 0) Notification.Show($"Ket thuc ca: thu nhap ~g~${_todayEarn:N0}~s~.");
        }

        private void ScheduleNext() => _nextRequest = Game.GameTime + XeOmRules.RequestIntervalMs(World.CurrentTimeOfDay.Hours, AvgRating, _rng);

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            if (_stage == Stage.Offline) return;
            int now = Game.GameTime;
            float dt = _lastTick == 0 ? 0f : Math.Min(0.1f, (now - _lastTick) / 1000f);
            _lastTick = now;
            Ped player = ModUtil.PlayerPed;

            if (player.IsDead || ModUtil.ShouldPause()) { EndJob("~r~Cuoc bi huy.", false); GoOffline(); return; }
            if (Game.Player.WantedLevel > 0 && _stage != Stage.Waiting && _stage != Stage.Offered)
            {
                EndJob("~r~Khach so qua, huy cuoc!~s~ (dang bi truy na)", false);
                return;
            }

            TrackDriving(player, dt);
            if (ModUtil.Every(ref _nextCheck, 250)) UpdateJob(player, now);
            DrawHud(now);
        }

        private void TrackDriving(Ped player, float dt)
        {
            bool carrying = _stage == Stage.ToDropoff || _stage == Stage.ToCustomer;
            Vehicle v = player.CurrentVehicle;
            if (!carrying || v == null) { _lastSpeed = 0; return; }
            float speed = v.Speed;
            if (_lastSpeed - speed > 6f && Function.Call<bool>(Hash.HAS_ENTITY_COLLIDED_WITH_ANYTHING, v))
            {
                _crashes++;
                if (_kind == JobKind.Ride && ModUtil.IsAlive(_client)) ModUtil.Speak(_client, "GENERIC_CURSE_MED");
            }
            if (speed > 33f) _recklessSec += dt; // > ~120 km/h
            _lastSpeed = speed;
        }

        private void UpdateJob(Ped player, int now)
        {
            switch (_stage)
            {
                case Stage.Waiting:
                    if (now >= _nextRequest && Game.Player.WantedLevel == 0 && OnBike(player)) OfferJob(player);
                    break;

                case Stage.Offered:
                    if (now > _offerExpire) { _stage = Stage.Waiting; ScheduleNext(); Notification.Show("Cuoc da het han."); }
                    break;

                case Stage.ToPickup:
                    if (!ModUtil.IsAlive(_client)) { EndJob("~r~Khach da huy cuoc.", false); break; }
                    if (Stopped(player) && player.Position.DistanceTo(_client.Position) < 8f)
                    {
                        _client.Task.ClearAll();
                        _client.Task.EnterVehicle(player.CurrentVehicle, VehicleSeat.Passenger, 10000, 2f);
                        _stage = Stage.Boarding;
                        _jobStart = now;
                    }
                    break;

                case Stage.Boarding:
                    if (!ModUtil.IsAlive(_client)) { EndJob("~r~Khach da huy cuoc.", false); break; }
                    if (_client.IsInVehicle(player.CurrentVehicle))
                    {
                        SetRoute(_dropoff, "Diem den");
                        _deadline = now + XeOmRules.AllowedSeconds(_km) * 1000;
                        _stage = Stage.ToDropoff;
                        ModUtil.Speak(_client, "GENERIC_HI");
                    }
                    else if (now - _jobStart > 15000) { EndJob("~o~Khach khong len xe duoc, huy cuoc.", false); }
                    break;

                case Stage.ToDropoff:
                    if (!ModUtil.IsAlive(_client) || !_client.IsInVehicle()) { EndJob("~r~Khach bi te xuong xe - bo di, khong tra tien!", false); break; }
                    if (Stopped(player) && player.Position.DistanceTo(_dropoff) < 20f)
                    {
                        _client.Task.LeaveVehicle();
                        Finish(now);
                    }
                    break;

                case Stage.ToRestaurant:
                    if (Stopped(player) && player.Position.DistanceTo(_pickup) < 12f)
                    {
                        Notification.Show("Dang lay do an...");
                        Wait(2500);
                        SpawnClient(_dropoff, waiting: true);
                        SetRoute(_dropoff, "Khach dat do an");
                        _deadline = Game.GameTime + XeOmRules.AllowedSeconds(_km) * 1000;
                        _stage = Stage.ToCustomer;
                    }
                    break;

                case Stage.ToCustomer:
                    if (player.Position.DistanceTo(_dropoff) < 15f && !player.IsInVehicle())
                    {
                        ModUtil.HelpText("~INPUT_CONTEXT~ Giao do an cho khach");
                        if (Game.IsControlPressed(GTA.Control.Context)) Finish(now);
                    }
                    else if (player.Position.DistanceTo(_dropoff) < 25f && player.IsInVehicle())
                        ModUtil.HelpText("Xuong xe de giao do an tan tay.");
                    break;
            }
        }

        private static bool Stopped(Ped p) => p.IsInVehicle() && p.CurrentVehicle.Speed < 1.5f;

        // ------------------------------------------------------------------ cuốc xe

        private void OfferJob(Ped player)
        {
            _kind = _rng.Next(100) < 70 ? JobKind.Ride : JobKind.Food;
            if (!RandomSidewalk(player.Position, 200f, 700f, out _pickup) ||
                !RandomSidewalk(_pickup, 800f, 2500f, out _dropoff)) { ScheduleNext(); return; }

            _km = _pickup.DistanceTo(_dropoff) / 1000f;
            _fare = XeOmRules.Fare(_kind, _km, World.CurrentTimeOfDay.Hours);
            _stage = Stage.Offered;
            _offerExpire = Game.GameTime + 12000;
            float toPickup = player.Position.DistanceTo(_pickup) / 1000f;
            string surge = XeOmRules.Surge(World.CurrentTimeOfDay.Hours) > 1f ? " ~y~(gio cao diem)~s~" : "";
            ModBus.PhoneMessage("Grab", _kind == JobKind.Ride
                ? $"~b~CUOC MOI - CHO KHACH~s~{surge}~n~Don cach {toPickup:0.0} km, di {_km:0.0} km~n~Cuoc ~g~${_fare}~s~. ~b~{_acceptKey}~s~ nhan / ~b~{_declineKey}~s~ bo"
                : $"~b~CUOC MOI - GIAO DO AN~s~{surge}~n~Quan cach {toPickup:0.0} km, giao {_km:0.0} km~n~Cuoc ~g~${_fare}~s~. ~b~{_acceptKey}~s~ nhan / ~b~{_declineKey}~s~ bo");
        }

        private void AcceptJob()
        {
            _crashes = 0;
            _recklessSec = 0;
            if (_kind == JobKind.Ride)
            {
                SpawnClient(_pickup, waiting: true);
                if (_client == null) { _stage = Stage.Waiting; ScheduleNext(); return; }
                SetRoute(_pickup, "Khach dang cho");
                _stage = Stage.ToPickup;
            }
            else
            {
                SetRoute(_pickup, "Quan an");
                _stage = Stage.ToRestaurant;
            }
            Notification.Show("Da nhan cuoc. Di theo duong chi dan tren ban do.");
        }

        private void SpawnClient(Vector3 at, bool waiting)
        {
            if (!Perf.TryReserveSpawn(1, essential: true)) return;
            _client = ModUtil.SpawnPed(PassengerModels[_rng.Next(PassengerModels.Length)], at, (float)_rng.NextDouble() * 360f);
            if (_client == null) return;
            _client.IsPersistent = true;
            _client.BlockPermanentEvents = true;
            if (waiting) _client.Task.StartScenario("WORLD_HUMAN_STAND_MOBILE", _client.Heading);
            Perf.SetSpawned(ModName, 1);
        }

        private void Finish(int now)
        {
            int lateSec = Math.Max(0, (now - _deadline) / 1000);
            int stars = XeOmRules.Rating(_crashes, _recklessSec, lateSec);
            int tip = XeOmRules.Tip(stars, _fare);
            int total = _fare + tip;

            // Chở khách: khách trả tiền mặt. Giao đồ ăn: app trả vào tài khoản (nếu có Economy), không thì tiền mặt.
            if (_kind == JobKind.Food && ModBus.DepositToBank(total)) { }
            else Game.Player.Money += total;

            _trips++;
            _ratingSum += stars;
            _totalEarn += total;
            _todayEarn += total;
            SaveStats();
            if (ModUtil.IsAlive(_client)) ModUtil.Speak(_client, stars >= 4 ? "GENERIC_THANKS" : "GENERIC_CURSE_MED");

            string reasons = (_crashes > 0 ? $" va cham {_crashes} lan," : "") + (_recklessSec > 3 ? " chay au," : "") + (lateSec > 0 ? $" tre {lateSec}s," : "");
            Notification.Show($"~g~Hoan thanh!~s~ +${_fare}" + (tip > 0 ? $" + boa ${tip}" : "") + $"~n~Danh gia: ~y~{new string('*', stars)}~s~{(reasons.Length > 0 ? " (" + reasons.TrimEnd(',') + " )" : "")}");
            EndJob(null, true);
        }

        private void EndJob(string message, bool done)
        {
            if (_blip != null && _blip.Exists()) _blip.Delete();
            _blip = null;
            if (_client != null && _client.Exists())
            {
                _client.BlockPermanentEvents = false;
                if (_client.IsAlive && !_client.IsInVehicle()) _client.Task.WanderAround();
                _client.MarkAsNoLongerNeeded();
            }
            _client = null;
            Perf.SetSpawned(ModName, 0);
            if (message != null) Notification.Show(message);
            if (_stage != Stage.Offline) { _stage = Stage.Waiting; ScheduleNext(); }
        }

        private void SetRoute(Vector3 to, string name)
        {
            if (_blip != null && _blip.Exists()) _blip.Delete();
            _blip = World.CreateBlip(to);
            _blip.Color = BlipColor.Yellow;
            _blip.ShowRoute = true;
            _blip.Name = name;
        }

        private bool RandomSidewalk(Vector3 from, float min, float max, out Vector3 point)
        {
            for (int i = 0; i < 8; i++)
            {
                double a = _rng.NextDouble() * Math.PI * 2;
                float d = min + (float)_rng.NextDouble() * (max - min);
                Vector3 guess = from + new Vector3((float)Math.Cos(a) * d, (float)Math.Sin(a) * d, 0f);
                if (!ModUtil.TryGetRoadNode(guess, out Vector3 node, out _)) continue;
                Vector3 walk = World.GetNextPositionOnSidewalk(node);
                point = walk == Vector3.Zero ? node : walk;
                float dist = point.DistanceTo(from);
                if (dist >= min * 0.7f && dist <= max * 1.3f) return true;
            }
            point = Vector3.Zero;
            return false;
        }

        // ------------------------------------------------------------------ HUD

        private int _hudNext;

        private void DrawHud(int now)
        {
            if (ModUtil.Every(ref _hudNext, 250))
            {
                string state;
                switch (_stage)
                {
                    case Stage.Waiting: state = "Dang cho cuoc..."; break;
                    case Stage.Offered: state = $"Cuoc moi! {_acceptKey} nhan / {_declineKey} bo"; break;
                    case Stage.ToPickup: state = "Toi don khach"; break;
                    case Stage.Boarding: state = "Khach dang len xe..."; break;
                    case Stage.ToRestaurant: state = "Toi quan lay do an"; break;
                    default:
                        int left = (_deadline - now) / 1000;
                        state = (_stage == Stage.ToDropoff ? "Cho khach toi noi" : "Giao do an") + $" - {(left >= 0 ? $"con {left / 60}:{left % 60:00}" : $"~r~tre {-left}s~s~")}";
                        break;
                }
                _hud.Caption = $"~g~XE OM ONLINE~s~  {AvgRating:0.0}*  ({_trips} chuyen)~n~Hom nay ${_todayEarn:N0}~n~{state}";
            }
            _hud.Draw();
        }
    }
}
