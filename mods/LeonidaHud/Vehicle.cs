using System;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;

namespace LeonidaHud
{
    // Thẻ xe, thông tin khi lái (khoảng cách tới điểm đến + tên đường), banner rẽ, nhắc lên xe.
    public partial class Main
    {
        private int _cardVehicle, _nextDrive, _nextNav, _nextPrompt;
        private string _makeText = "", _modelText = "", _streetText = "", _distText = "", _turnText = "", _turnDist = "";
        private string _turnIcon = "";
        private Vehicle _promptVehicle;
        private Vector3 _promptDoor;
        // Dùng lại giữa các lần gọi native (không cấp phát mỗi frame)
        private readonly OutputArgument _outA = new OutputArgument(), _outB = new OutputArgument(), _outC = new OutputArgument();

        private float DrawVehicle(Vehicle veh, float bottom)
        {
            if (veh.Handle != _cardVehicle)
            {
                _cardVehicle = veh.Handle;
                string make = Function.Call<string>(Hash.GET_MAKE_NAME_FROM_VEHICLE_MODEL, veh.Model.Hash);
                _makeText = string.IsNullOrEmpty(make) || make == "CARNOTFOUND" ? "" : Game.GetLocalizedString(make).ToUpperInvariant();
                _modelText = veh.LocalizedName ?? "";
            }
            const float h = 0.062f;
            float top = bottom - h, left = _rLeft, w = _rWidth;
            Card(left, top, w, h, 255);
            float tx = left + Draw.W(0.012f);
            if (_makeText.Length > 0) Draw.Text(_makeText, tx, top + 0.006f, 0.3f, _dim);
            Draw.Text(_modelText, tx, top + (_makeText.Length > 0 ? 0.022f : 0.014f), 0.48f, _text);

            // Hai đồng hồ tròn: máy và xăng
            float g = 0.042f, gy = top + h / 2f;
            float engine = HudRules.Ratio(veh.EngineHealth, 1000f);
            float gx2 = left + w - Draw.W(g * 0.7f), gx1 = gx2 - Draw.W(g * 1.15f);
            GaugeIcon(gx1, gy, g, engine, "engine", engine < 0.35f);
            if (_modFuel && TryGetFuel(veh, out float fuelRatio)) GaugeIcon(gx2, gy, g, fuelRatio, "fuel", fuelRatio < 0.15f);
            else if (_modFuel) GaugeIcon(gx2, gy, g, 1f, "fuel", false);
            return top - 0.008f;
        }

        private void GaugeIcon(float x, float y, float size, float ratio, string icon, bool warn)
        {
            Color c = warn ? (HudRules.Blink(_now) ? _red : Color.FromArgb(255, 150, 40, 50)) : _accent;
            Icons.Draw("circle", x, y, size * 0.92f, Color.FromArgb(170, 10, 8, 18));
            Icons.Ring(ratio, x, y, size, c);
            Icons.Draw(icon, x, y, size * 0.45f, warn ? c : _text);
        }

        /// <summary>Khi lái: tên đường (dưới thẻ xe) và khoảng cách tới điểm đánh dấu.</summary>
        private void DrawDriveInfo(Ped me)
        {
            if (_now >= _nextDrive)
            {
                _nextDrive = _now + 500;
                Vector3 p = me.Position;
                string street = World.GetStreetName(p);
                string zone = World.GetZoneLocalizedName(p);
                _streetText = string.IsNullOrEmpty(street) ? zone : street + (string.IsNullOrEmpty(zone) ? "" : "  |  " + zone);
                _distText = Game.IsWaypointActive ? HudRules.Distance(p.DistanceTo2D(World.WaypointPosition), _imperial) : "";
            }
            float x = _rLeft + _rWidth + Draw.W(0.012f), y = 1f - SafeMargin() - 0.032f;
            Draw.Text(_streetText, x, y, 0.4f, _text);
            if (_distText.Length > 0)
            {
                Icons.Draw("waypoint", x + Draw.W(0.009f), y - 0.016f, 0.02f, _accent);
                Draw.Text(_distText, x + Draw.W(0.022f), y - 0.03f, 0.4f, _text);
            }
        }

        /// <summary>
        /// Banner rẽ (GENERATE_DIRECTIONS_TO_COORD). Mã hướng theo tài liệu native cộng đồng - chưa kiểm chứng trong game:
        /// 0 tới nơi, 1 tính lại đường, 2 theo tuyến, 3 giữ trái, 4 rẽ trái, 5 rẽ phải, 6 giữ phải, 7 đi thẳng, 8 vào cao tốc, 9 ra cao tốc.
        /// </summary>
        private float DrawNavigation(Ped me, float bottom)
        {
            if (!Game.IsWaypointActive) return bottom;
            if (_now >= _nextNav)
            {
                _nextNav = _now + 400;
                Vector3 wp = World.WaypointPosition;
                Function.Call<int>(Hash.GENERATE_DIRECTIONS_TO_COORD, wp.X, wp.Y, wp.Z, true, _outA, _outB, _outC);
                int code = _outA.GetResult<int>();
                float meters = _outC.GetResult<float>();
                _turnText = HudRules.TurnText(code);
                _turnIcon = HudRules.TurnIcon(code);
                _turnDist = meters > 1f && HudRules.TurnHasDistance(code) ? HudRules.Distance(meters, _imperial) : "";
                if (meters > _navShowWithin && HudRules.TurnHasDistance(code)) _turnText = "";
            }
            if (_turnText.Length == 0) return bottom;
            const float h = 0.05f;
            float top = bottom - h;
            Card(_rLeft, top, _rWidth, h, 255);
            Icons.Draw(_turnIcon, _rLeft + Draw.W(0.03f), top + h / 2f, 0.032f, _accent);
            float tx = _rLeft + Draw.W(0.055f);
            if (_turnDist.Length > 0) Draw.Text(_turnDist, tx, top + 0.004f, 0.42f, _text);
            Draw.Text(_turnText, tx, top + (_turnDist.Length > 0 ? 0.024f : 0.012f), 0.36f, _dim);
            return top - 0.008f;
        }

        /// <summary>Nhắc "F Len xe" ở cửa tài xế khi đứng gần xe.</summary>
        private void DrawEnterPrompt(Ped me)
        {
            if (_now >= _nextPrompt)
            {
                _nextPrompt = _now + 200;
                _promptVehicle = null;
                if (!me.IsInCombat && !me.IsRagdoll && !me.IsSwimming && Game.Player.WantedLevel < 3)
                {
                    Vehicle v = World.GetClosestVehicle(me.Position, 4f);
                    if (v != null && v.Exists() && !v.IsDead && v.Speed < 1f && (v.Driver == null || !v.Driver.Exists()))
                    {
                        int bone = Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, v, "door_dside_f");
                        if (bone >= 0)
                        {
                            Vector3 door = Function.Call<Vector3>(Hash.GET_WORLD_POSITION_OF_ENTITY_BONE, v, bone);
                            if (door.DistanceTo(me.Position) < 2.0f) { _promptVehicle = v; _promptDoor = door; }
                        }
                    }
                }
            }
            if (_promptVehicle == null) return;
            if (!Function.Call<bool>(Hash.GET_SCREEN_COORD_FROM_WORLD_COORD, _promptDoor.X, _promptDoor.Y, _promptDoor.Z + 0.4f, _outA, _outB)) return;
            float x = _outA.GetResult<float>(), y = _outB.GetResult<float>();
            KeyBubble(x, y, "F", "Len xe");
        }

        /// <summary>Bong bóng phím: [F] Len xe.</summary>
        private void KeyBubble(float x, float y, string key, string label)
        {
            float k = 0.032f;
            Icons.Draw("circle", x, y, k, Color.FromArgb(220, 255, 255, 255));
            Draw.Text(key, x, y - 0.014f, 0.42f, Color.FromArgb(255, 20, 16, 30), Draw.Align.Center, 4, false);
            Draw.Text(label, x + Draw.W(k * 0.75f), y - 0.014f, 0.42f, _text);
        }
    }
}
