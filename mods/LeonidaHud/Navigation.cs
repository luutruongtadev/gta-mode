using System;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;

namespace LeonidaHud
{
    // Banner rẽ khi lái và nhắc lên xe. (Thẻ xe, tên đường, xăng đã bỏ: dùng HUD gốc của game.)
    public partial class Main
    {
        private int _nextNav, _nextPrompt;
        private string _turnText = "", _turnDist = "";
        private string _turnIcon = "";
        private Vehicle _promptVehicle;
        private Vector3 _promptDoor;
        // Dùng lại giữa các lần gọi native (không cấp phát mỗi frame)
        private readonly OutputArgument _outA = new OutputArgument(), _outB = new OutputArgument(), _outC = new OutputArgument();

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
