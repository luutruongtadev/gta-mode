using System;
using System.Collections.Generic;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace LeonidaHud
{
    // Hệ thống xăng: xe tiêu xăng khi chạy, icon can xăng ở cây xăng, menu cây xăng (E đổ đầy / sửa xe có cảnh quay).
    public partial class Main
    {
        // Tọa độ gần đúng các cây xăng (dữ liệu bản đồ). Đứng gần cột bơm mới đổ được, nên lệch vài mét cũng không sao.
        private static readonly Vector3[] KnownStations =
        {
            new Vector3(49.4f, 2778.8f, 58.0f), new Vector3(263.9f, 2606.5f, 45.0f), new Vector3(1039.9f, 2671.1f, 39.6f),
            new Vector3(1207.3f, 2660.2f, 37.9f), new Vector3(2539.7f, 2594.2f, 37.9f), new Vector3(2679.9f, 3263.9f, 55.2f),
            new Vector3(2005.1f, 3773.9f, 32.4f), new Vector3(1687.2f, 4929.4f, 42.1f), new Vector3(1701.3f, 6416.0f, 32.8f),
            new Vector3(179.9f, 6602.8f, 31.9f), new Vector3(-94.5f, 6419.6f, 31.5f), new Vector3(-2555.0f, 2334.4f, 33.1f),
            new Vector3(-1800.4f, 803.7f, 138.7f), new Vector3(-1437.6f, -276.7f, 46.2f), new Vector3(-2096.2f, -320.3f, 13.2f),
            new Vector3(-724.6f, -935.2f, 19.2f), new Vector3(-526.0f, -1211.0f, 18.2f), new Vector3(-70.2f, -1761.8f, 29.5f),
            new Vector3(265.6f, -1261.3f, 29.3f), new Vector3(819.7f, -1028.8f, 26.4f), new Vector3(1208.9f, -1402.6f, 35.2f),
            new Vector3(1181.4f, -330.8f, 69.3f), new Vector3(620.8f, 269.1f, 103.1f), new Vector3(2581.3f, 362.0f, 108.5f),
            new Vector3(176.6f, -1562.0f, 29.3f), new Vector3(-319.3f, -1471.7f, 30.5f), new Vector3(1784.3f, 3330.6f, 41.3f),
        };
        private static readonly string[] PumpModels =
            { "prop_gas_pump_1a", "prop_gas_pump_1b", "prop_gas_pump_1c", "prop_gas_pump_1d", "prop_gas_pump_old2", "prop_gas_pump_old3", "prop_vintage_pump" };

        private sealed class FuelState { public float Liters; public float Tank; }

        private readonly Dictionary<int, FuelState> _fuel = new Dictionary<int, FuelState>();
        private readonly List<int> _fuelPurge = new List<int>();
        private readonly List<Blip> _stationBlips = new List<Blip>();
        private Model[] _pumps;
        private float _burnPerMinute, _tankDefault, _price, _navShowWithin;
        private int _repairPrice, _nextFuelTick, _nextPurge, _nextPump, _lastFuelTime, _menuIndex, _stallAt;
        private bool _blips, _nearPump, _cinematic;
        private Vehicle _pumpVehicle;

        private void InitFuel()
        {
            _burnPerMinute = Math.Max(0.1f, Settings.GetValue("Fuel", "BurnPerMinute", 2.5f));
            _tankDefault = Math.Max(5f, Settings.GetValue("Fuel", "TankLiters", 60f));
            _price = Math.Max(0f, Settings.GetValue("Fuel", "PricePerLiter", 3f));
            _repairPrice = Math.Max(0, Settings.GetValue("Fuel", "RepairPrice", 500));
            _blips = Settings.GetValue("Fuel", "StationBlips", true);
            _cinematic = Settings.GetValue("Fuel", "RepairCamera", true);
            _navShowWithin = Math.Max(30f, Math.Min(1000f, Settings.GetValue("Navigation", "ShowWithin", 150f)));
            _pumps = new Model[PumpModels.Length];
            for (int i = 0; i < PumpModels.Length; i++) _pumps[i] = new Model(PumpModels[i]);
            if (_modFuel && _blips) CreateStationBlips();
        }

        private void CreateStationBlips()
        {
            for (int i = 0; i < KnownStations.Length; i++)
            {
                Blip b = World.CreateBlip(KnownStations[i]);
                b.Sprite = BlipSprite.JerryCan;
                b.Color = BlipColor.Pink;
                b.Scale = 0.75f;
                b.IsShortRange = true;
                b.Name = "Cay xang";
                _stationBlips.Add(b);
            }
        }

        private void RemoveStationBlips()
        {
            for (int i = 0; i < _stationBlips.Count; i++) if (_stationBlips[i] != null && _stationBlips[i].Exists()) _stationBlips[i].Delete();
            _stationBlips.Clear();
        }

        private static bool UsesFuel(Vehicle v) =>
            v.Model.IsCar || v.Model.IsBike || v.Model.IsQuadBike;

        private FuelState FuelOf(Vehicle v)
        {
            if (_fuel.TryGetValue(v.Handle, out FuelState f)) return f;
            f = new FuelState { Tank = v.Model.IsBike ? _tankDefault * 0.35f : _tankDefault };
            f.Liters = f.Tank * (0.35f + (float)ModUtil.Rng.NextDouble() * 0.6f); // xe mới gặp: 35-95% bình
            _fuel[v.Handle] = f;
            return f;
        }

        private bool TryGetFuel(Vehicle v, out float ratio)
        {
            ratio = 1f;
            if (!UsesFuel(v)) return false;
            FuelState f = FuelOf(v);
            ratio = HudRules.Ratio(f.Liters, f.Tank);
            return true;
        }

        private void UpdateFuel(Ped me)
        {
            if (_now < _nextFuelTick) return;
            int dtMs = _lastFuelTime == 0 ? 0 : _now - _lastFuelTime;
            _nextFuelTick = _now + 250;
            _lastFuelTime = _now;

            if (_now >= _nextPurge)
            {
                _nextPurge = _now + 30000;
                _fuelPurge.Clear();
                foreach (KeyValuePair<int, FuelState> kv in _fuel)
                    if (!Function.Call<bool>(Hash.DOES_ENTITY_EXIST, kv.Key)) _fuelPurge.Add(kv.Key);
                for (int i = 0; i < _fuelPurge.Count; i++) _fuel.Remove(_fuelPurge[i]);
            }

            Vehicle v = me.CurrentVehicle;
            UpdatePump(me, v);
            if (v == null || !v.Exists() || v.Driver != me || !UsesFuel(v)) return;
            if (ModUtil.ShouldPause()) return; // nhiệm vụ: không tiêu xăng, không chết máy
            FuelState f = FuelOf(v);
            if (v.IsEngineRunning && dtMs > 0 && dtMs < 2000)
            {
                float throttle = Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, 71); // ga
                f.Liters = HudRules.Burn(f.Liters, throttle, v.Speed, dtMs / 1000f, _burnPerMinute);
            }
            if (f.Liters <= 0f)
            {
                if (v.IsEngineRunning) Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, false, true, true);
                if (_now >= _stallAt) { _stallAt = _now + 8000; Notification.Show("~r~Het xang!~s~ Day xe toi cay xang (icon can xang tren ban do)."); }
            }
        }

        /// <summary>Có đứng gần cột bơm không (quét vật thể quanh người 1 lần / 0.75s, chỉ khi đi chậm).</summary>
        private void UpdatePump(Ped me, Vehicle v)
        {
            if (_now < _nextPump) return;
            _nextPump = _now + 750;
            _nearPump = false;
            _pumpVehicle = null;
            Vehicle target = v ?? me.LastVehicle;
            if (target == null || !target.Exists() || target.IsDead || !UsesFuel(target)) return;
            if (target.Speed > 2f || target.Position.DistanceTo(me.Position) > 7f) return;
            Prop[] near = World.GetNearbyProps(target.Position, 6.5f, _pumps);
            if (near.Length == 0) return;
            _nearPump = true;
            _pumpVehicle = target;
        }

        /// <summary>Menu cây xăng: mũi tên lên / xuống chọn, E xác nhận.</summary>
        private void DrawStationMenu(Ped me)
        {
            if (!_nearPump || _pumpVehicle == null || !_pumpVehicle.Exists()) return;
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 172, true); // mũi tên lên (khỏi mở điện thoại)
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, 173, true);
            if (Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 172) || Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, 173))
                _menuIndex = 1 - _menuIndex;

            FuelState f = FuelOf(_pumpVehicle);
            float liters = HudRules.RefuelAmount(f.Liters, f.Tank, f.Tank, Game.Player.Money, _price);
            int cost = HudRules.FuelCost(liters, _price);
            bool damaged = _pumpVehicle.EngineHealth < 999f || _pumpVehicle.BodyHealth < 999f;

            float w = Draw.W(0.32f), h = 0.135f, left = 0.5f - w / 2f, top = 0.7f;
            Card(left, top, w, h, 255);
            Draw.Text("CAY XANG", left + Draw.W(0.02f), top + 0.008f, 0.34f, _accent);
            Draw.Text("Xang " + (int)(HudRules.Ratio(f.Liters, f.Tank) * 100f) + "%", left + w - Draw.W(0.02f), top + 0.008f, 0.34f, _dim, Draw.Align.Right);
            string opt0 = liters < 0.5f ? "Binh da day" : "Do day binh  (" + HudRules.Money(cost) + ")";
            string opt1 = damaged ? "Sua xe  (" + HudRules.Money(_repairPrice) + ")" : "Xe khong hu hong";
            MenuRow(left, top + 0.038f, w, opt0, _menuIndex == 0);
            MenuRow(left, top + 0.078f, w, opt1, _menuIndex == 1);
            Draw.Text("Len / Xuong: chon    E: xac nhan", 0.5f, top + h + 0.006f, 0.3f, _dim, Draw.Align.Center);

            if (!Game.IsControlJustPressed(GTA.Control.Context)) return;
            if (_menuIndex == 0)
            {
                if (liters < 0.5f) return;
                if (Game.Player.Money < cost) { Notification.Show("~r~Khong du tien do xang."); return; }
                Game.Player.Money -= cost;
                f.Liters = Math.Min(f.Tank, f.Liters + liters);
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET", true);
                Notification.Show("Da do " + liters.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " lit xang  ~g~-" + HudRules.Money(cost));
            }
            else if (damaged)
            {
                if (Game.Player.Money < _repairPrice) { Notification.Show("~r~Khong du tien sua xe."); return; }
                Game.Player.Money -= _repairPrice;
                RepairWithCamera(_pumpVehicle);
            }
        }

        private void MenuRow(float left, float top, float w, string text, bool selected)
        {
            float h = 0.034f;
            if (selected) Draw.Box(left + Draw.W(0.01f), top, w - Draw.W(0.02f), h, Color.FromArgb(200, _accent.R, _accent.G, _accent.B));
            Draw.Text(text, left + Draw.W(0.02f), top + 0.004f, 0.38f, selected ? Color.FromArgb(255, 20, 14, 28) : _text, Draw.Align.Left, 4, !selected);
        }

        /// <summary>Sửa xe: máy quay vút lên trời rồi hạ xuống (cutscene script, bấm SPACE bỏ qua), xe được sửa giữa cảnh.</summary>
        private void RepairWithCamera(Vehicle v)
        {
            Action fix = () =>
            {
                if (!v.Exists()) return;
                v.Repair();
                Function.Call(Hash.SET_VEHICLE_DEFORMATION_FIXED, v);
                v.EngineHealth = 1000f;
                v.BodyHealth = 1000f;
            };
            Vector3 c = v.Position;
            if (_cinematic && Cutscene.CanPlay())
            {
                var shots = new List<Shot>
                {
                    new Shot { From = Cutscene.Orbit(c, v.Heading + 120f, 6f, 1.5f), To = Cutscene.Orbit(c, v.Heading + 160f, 10f, 40f), LookAt = c, Duration = 2200, Fov = 50f },
                    new Shot { From = Cutscene.Orbit(c, v.Heading + 160f, 10f, 40f), To = Cutscene.Orbit(c, v.Heading + 220f, 7f, 2f), LookAt = c, Duration = 2200, Fov = 50f, OnStart = fix, Subtitle = "Xe da duoc sua" },
                };
                if (Cutscene.Play(shots)) return;
            }
            fix();
            Notification.Show("~g~Xe da duoc sua.");
        }
    }
}
