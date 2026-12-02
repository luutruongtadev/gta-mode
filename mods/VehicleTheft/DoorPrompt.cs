using System;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace VehicleTheft
{
    /// <summary>
    /// Chữ thao tác tại cửa lái xe khóa (giống cốp xe): SLIM JIM / SAO CHEP CHIA / DAP KINH.
    ///  - Lên / xuống (mũi tên, lăn chuột) để chọn, E để làm.
    ///  - SLIM JIM: mini-game thanh canh thời gian, bấm E khi con trỏ nằm trong vùng xanh. Trượt tay: hú còi (nếu xe có báo động), có thể gãy Slim Jim.
    ///  - SAO CHEP CHIA: giữ E vài giây (xe xịn lâu hơn) → mở khóa, vào xe nổ máy luôn.
    ///  - DAP KINH: như phím N.
    /// Chỉ hiện khi đứng gần cửa lái hơn cốp, để không đè chữ của cốp xe (TrunkInventory đọc cờ "VehicleTheft.DoorPrompt").
    /// </summary>
    public partial class Main
    {
        private enum DoorState { None, Prompt, SlimGame }
        private const int ActSlim = 1, ActClone = 2, ActSmash = 3;
        private const string PickDict = "anim@amb@clubhouse@tutorial@bkr_tut_ig3@", PickAnim = "machinic_loop_mechandplayer";

        private readonly WorldPrompt _doorWp = new WorldPrompt();
        private readonly int[] _doorActs = new int[WorldPrompt.MaxLines];
        private DoorState _doorState;
        private Vehicle _doorCar;
        private CarState _doorSt;
        private bool _doorFlag;
        private int _cloneStart = -1;

        // Mini-game Slim Jim
        private float _miniSpeed, _miniZoneBase;
        private int _miniTimeoutMs;
        private int _slimStart, _slimBegan, _slimHits, _slimNeed;
        private float _zoneCenter, _zoneWidth;

        private bool DoorBusy => _doorState == DoorState.SlimGame || _cloneStart >= 0;

        private void InitDoorPrompt()
        {
            _miniSpeed = Settings.GetValue("MiniGame", "CursorSweepsPerSecond", 0.9f);
            _miniZoneBase = Settings.GetValue("MiniGame", "GreenZoneWidth", 0.22f);
            _miniTimeoutMs = Math.Max(5, Settings.GetValue("MiniGame", "TimeoutSeconds", 20)) * 1000;
            _doorWp.Accent = Color.FromArgb(255, 170, 110, 255);
        }

        private void ShutdownDoorPrompt()
        {
            SetDoorFlag(false);
            CancelDoorAction();
        }

        private void SetDoorFlag(bool on)
        {
            if (_doorFlag == on) return;
            _doorFlag = on;
            ModBus.SetFlag("VehicleTheft.DoorPrompt", on);
        }

        private static Vector3 DoorPos(Vehicle v)
        {
            int bone = Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, v, "door_dside_f");
            // Xương cửa nằm ở bản lề: lùi về phía tay nắm một chút
            return bone != -1
                ? Function.Call<Vector3>(Hash.GET_WORLD_POSITION_OF_ENTITY_BONE, v, bone) - v.ForwardVector * 0.45f - v.RightVector * 0.25f
                : v.Position - v.RightVector * 1.1f;
        }

        /// <summary>Trả về true nếu đang hiện chữ thao tác / mini-game (khi đó không hiện dòng nhắc N / M cũ).</summary>
        private bool TickDoorPrompt(Ped player, Vehicle lockedCar, CarState st)
        {
            if (_doorState == DoorState.SlimGame) { UpdateSlimGame(player); return true; }
            if (lockedCar == null) { HideDoorPrompt(); return false; }

            Vector3 door = DoorPos(lockedCar);
            float d = player.Position.DistanceTo(door);
            if (d > 1.6f || d >= player.Position.DistanceTo(Trunks.TrunkPosition(lockedCar)) || player.IsRagdoll)
            {
                HideDoorPrompt();
                return false;
            }

            if (_doorState != DoorState.Prompt || _doorCar != lockedCar)
            {
                _doorState = DoorState.Prompt;
                _doorCar = lockedCar;
                _doorSt = st;
                BuildDoorPrompt();
                _doorWp.SelectFirst();
            }
            SetDoorFlag(true);
            BlockListKeys();

            int mv = WorldPrompt.ReadMove();
            if (mv != 0 && _cloneStart < 0) _doorWp.Move(mv);

            int act = _doorWp.Count > 0 ? _doorActs[_doorWp.Selected] : 0;
            bool usable = _doorWp.Count > 0 && !_doorWp.Disabled[_doorWp.Selected];
            _doorWp.Hold = -1f;

            if (act == ActClone && usable && Game.IsControlPressed(GTA.Control.Context))
            {
                if (_cloneStart < 0)
                {
                    _cloneStart = Game.GameTime;
                    player.Heading = (lockedCar.Position - player.Position).ToHeading();
                    if (ModUtil.RequestAnimDict(PickDict, 300)) player.Task.PlayAnimation(PickDict, PickAnim, 4f, -1, AnimationFlags.Loop);
                }
                Game.DisableControlThisFrame(GTA.Control.MoveLeftRight);
                Game.DisableControlThisFrame(GTA.Control.MoveUpDown);
                Game.DisableControlThisFrame(GTA.Control.Sprint);
                Game.DisableControlThisFrame(GTA.Control.Jump);
                float p = PromptRules.HoldProgress(Game.GameTime - _cloneStart, TheftRules.CopierMs(st.Tier));
                _doorWp.Hold = p;
                if (p >= 1f)
                {
                    StopPickAnim(player);
                    _cloneStart = -1;
                    Unlock(lockedCar, st, true);
                    HideDoorPrompt();
                    player.Task.EnterVehicle(lockedCar, VehicleSeat.Driver);
                    Notification.Show("~g~Da sao chep chia.~s~ Vao xe la no may.");
                    return true;
                }
            }
            else if (_cloneStart >= 0)
            {
                _cloneStart = -1;
                StopPickAnim(player);
            }
            else if (usable && Game.IsControlJustPressed(GTA.Control.Context))
            {
                if (act == ActSlim) { StartSlimGame(player, lockedCar, st); return true; }
                if (act == ActSmash) { HideDoorPrompt(); Smash(player, lockedCar, st); return true; }
            }

            _doorWp.Draw(door + new Vector3(0f, 0f, 0.55f), PromptRules.DistanceAlpha(d, 1.1f, 1.6f));
            return true;
        }

        private void BuildDoorPrompt()
        {
            _doorWp.Clear();
            CarState st = _doorSt;
            _doorWp.Add("XE KHOA · " + TheftRules.TierName(st.Tier).ToUpperInvariant(), null, true);

            int slims = ToolCount(ToolSlimJim);
            string slimSub = !TheftRules.SlimJimWorks(st.Tier) ? "KHOA DIEN TU - KHONG DUNG DUOC"
                : slims == 0 ? "CHUA CO - MUA O YOUTOOL / CARSCAN" : "BAM E · CON " + slims;
            AddDoorAct("SLIM JIM", slimSub, ActSlim, !TheftRules.SlimJimWorks(st.Tier) || slims == 0);

            bool cloner = HasTool(ToolCloner);
            AddDoorAct("SAO CHEP CHIA", cloner ? "GIU E · NO MAY LUON" : "CHUA CO MAY SAO CHEP", ActClone, !cloner);
            AddDoorAct("DAP KINH", st.Alarm ? "ON AO · CO BAO DONG" : "ON AO", ActSmash, false);
        }

        private void AddDoorAct(string label, string sub, int act, bool disabled)
        {
            int i = _doorWp.Add(label, sub, false, disabled);
            if (i >= 0) _doorActs[i] = act;
        }

        private void HideDoorPrompt()
        {
            if (_doorState == DoorState.SlimGame) return;
            if (_cloneStart >= 0) { _cloneStart = -1; StopPickAnim(ModUtil.PlayerPed); }
            _doorState = DoorState.None;
            _doorCar = null;
            SetDoorFlag(false);
        }

        private void CancelDoorAction()
        {
            bool busy = DoorBusy;
            _cloneStart = -1;
            _doorState = DoorState.None;
            _doorCar = null;
            if (busy) StopPickAnim(ModUtil.PlayerPed);
        }

        private static void StopPickAnim(Ped player)
        {
            if (ModUtil.IsPlayingAnim(player, PickDict, PickAnim)) player.Task.ClearAll();
        }

        // ------------------------------------------------------------------ mini-game Slim Jim

        private void StartSlimGame(Ped player, Vehicle v, CarState st)
        {
            _doorState = DoorState.SlimGame;
            _doorCar = v;
            _doorSt = st;
            _slimHits = 0;
            _slimNeed = Math.Max(1, TheftRules.SlimJimHits(st.Tier));
            _slimBegan = Game.GameTime;
            NewZone();
            player.Heading = (v.Position - player.Position).ToHeading();
            if (ModUtil.RequestAnimDict(PickDict, 300)) player.Task.PlayAnimation(PickDict, PickAnim, 4f, -1, AnimationFlags.Loop);
        }

        private void NewZone()
        {
            // Chữ chỉ dựng lại khi số lần trúng đổi (không dựng chuỗi mỗi frame)
            _hud.Caption = $"SLIM JIM  ~p~{_slimHits}/{_slimNeed}~s~   Bam E khi vach trang trong vung xanh · Backspace: bo";
            _zoneWidth = TheftRules.ZoneWidth(_miniZoneBase, _doorSt.Tier);
            _zoneCenter = TheftRules.ZoneCenter(ModUtil.Rng.NextDouble(), _zoneWidth);
            _slimStart = Game.GameTime + ModUtil.Rng.Next(0, 400); // lệch pha để không học thuộc nhịp
        }

        private void UpdateSlimGame(Ped player)
        {
            Vehicle v = _doorCar;
            bool lost = v == null || !v.Exists() || player.IsDead || player.IsRagdoll || player.IsInVehicle()
                        || player.Position.DistanceTo(v.Position) > 4f;
            Game.DisableAllControlsThisFrame();
            Game.EnableControlThisFrame(GTA.Control.LookLeftRight);
            Game.EnableControlThisFrame(GTA.Control.LookUpDown);

            if (lost || WorldPrompt.ReadBack() || Game.GameTime - _slimBegan > _miniTimeoutMs)
            {
                EndSlimGame(player);
                Notification.Show(lost ? "Da bo Slim Jim." : "Da bo Slim Jim (het gio / huy).");
                return;
            }

            float cursor = TheftRules.CursorPos(Game.GameTime - _slimStart, _miniSpeed);
            if (WorldPrompt.JustPressed(GTA.Control.Context))
            {
                if (TheftRules.InZone(cursor, _zoneCenter, _zoneWidth))
                {
                    _slimHits++;
                    Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "PIN_BUTTON", "ATM_SOUNDS", true);
                    if (_slimHits >= _slimNeed)
                    {
                        CarState st = _doorSt;
                        EndSlimGame(player);
                        Unlock(v, st, false);
                        player.Task.EnterVehicle(v, VehicleSeat.Driver);
                        Notification.Show("~g~Mo khoa bang Slim Jim.~s~ Vao xe con phai cau dien.");
                        return;
                    }
                    NewZone();
                }
                else
                {
                    CarState st = _doorSt;
                    EndSlimGame(player);
                    FailNoise(v, st, "Trom xe");
                    if (ModUtil.Rng.Next(100) < _slimBreakChance) BreakSlimJim();
                    Notification.Show(st.Alarm ? "~r~Truot tay! Coi bao dong hu.~s~" : "~o~Truot tay!~s~ Thu lai di.");
                    return;
                }
            }
            DrawSlimBar(cursor);
        }

        private void EndSlimGame(Ped player)
        {
            _doorState = DoorState.None;
            _doorCar = null;
            StopPickAnim(player);
            SetDoorFlag(false);
        }

        private void DrawSlimBar(float cursor)
        {
            const float cx = 0.5f, cy = 0.80f, w = 0.30f, h = 0.020f;
            float left = cx - w / 2f;
            Rect(cx, cy, w + 0.006f, h + 0.010f, Color.FromArgb(190, 10, 8, 18));
            Rect(cx, cy, w, h, Color.FromArgb(200, 60, 56, 70));
            Rect(left + _zoneCenter * w, cy, _zoneWidth * w, h, Color.FromArgb(230, 60, 200, 110));
            Rect(left + cursor * w, cy, 0.004f, h + 0.012f, Color.White);
            _hud.Draw();
        }

        private static void Rect(float x, float y, float w, float h, Color c) =>
            Function.Call(Hash.DRAW_RECT, x, y, w, h, (int)c.R, (int)c.G, (int)c.B, (int)c.A, false);
    }
}
