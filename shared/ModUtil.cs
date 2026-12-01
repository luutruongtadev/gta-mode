using System;
using GTA;
using GTA.Math;
using GTA.Native;

namespace GtaMods.Shared
{
    /// <summary>Hàm tiện ích dùng chung, biên dịch vào từng mod.</summary>
    internal static class ModUtil
    {
        public static readonly Random Rng = new Random();

        public static Ped PlayerPed => Game.Player.Character;

        // GET_PED_TYPE: 6 = cop, 27 = SWAT, 29 = army
        public static bool IsCop(Ped ped)
        {
            if (ped == null || !ped.Exists()) return false;
            int type = Function.Call<int>(Hash.GET_PED_TYPE, ped);
            return type == 6 || type == 27 || type == 29;
        }

        public static bool IsAlive(Entity e) => e != null && e.Exists() && !e.IsDead;

        /// <summary>Người chơi đang đeo mặt nạ (trang phục ô 1).</summary>
        public static bool PlayerMasked() => ModBus.HasFlag("MaskWorn") || Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, Game.Player.Character, 1) > 0;

        public static bool CanSee(Ped viewer, Entity target) =>
            Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY_IN_FRONT, viewer, target);

        public static bool IsOnMission() => Function.Call<bool>(Hash.GET_MISSION_FLAG);

        /// <summary>Tạm dừng module có nguy cơ xung đột: đang làm nhiệm vụ, xem cutscene (của game hoặc của bộ mod), hoặc đang đổi nhân vật.</summary>
        public static bool ShouldPause() =>
            Function.Call<bool>(Hash.GET_MISSION_FLAG) ||
            Function.Call<bool>(Hash.IS_CUTSCENE_ACTIVE) ||
            Function.Call<bool>(Hash.IS_PLAYER_SWITCH_IN_PROGRESS) ||
            Cutscene.IsPlaying;

        /// <summary>Hẹn giờ không cấp phát: trả true (và đặt lại hạn) khi đã tới lúc chạy, theo chu kỳ Perf.Interval.</summary>
        public static bool Every(ref int next, int baseMs)
        {
            int now = Game.GameTime;
            if (now < next) return false;
            next = now + Perf.Interval(baseMs);
            return true;
        }

        public static bool IsNight()
        {
            int h = World.CurrentTimeOfDay.Hours;
            return h >= 21 || h < 6;
        }

        /// <summary>Mã khu vực của game, ví dụ "MTCHIL", "DESRT", "DAVIS".</summary>
        public static string ZoneAt(Vector3 pos) =>
            Function.Call<string>(Hash.GET_NAME_OF_ZONE, pos.X, pos.Y, pos.Z);

        public static bool RequestAnimDict(string dict, int timeoutMs = 1000)
        {
            Function.Call(Hash.REQUEST_ANIM_DICT, dict);
            int end = Game.GameTime + timeoutMs;
            while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict))
            {
                if (Game.GameTime > end) return false;
                Script.Yield();
            }
            return true;
        }

        public static bool IsPlayingAnim(Ped ped, string dict, string name) =>
            Function.Call<bool>(Hash.IS_ENTITY_PLAYING_ANIM, ped, dict, name, 3);

        public static Ped SpawnPed(string modelName, Vector3 pos, float heading = 0f)
        {
            var model = new Model(modelName);
            if (!model.IsInCdImage || !model.Request(2000)) return null;
            Ped p = World.CreatePed(model, pos, heading);
            model.MarkAsNoLongerNeeded();
            return p;
        }

        public static Vehicle SpawnVehicle(string modelName, Vector3 pos, float heading = 0f)
        {
            var model = new Model(modelName);
            if (!model.IsInCdImage || !model.Request(2000)) return null;
            Vehicle v = World.CreateVehicle(model, pos, heading);
            model.MarkAsNoLongerNeeded();
            return v;
        }

        public static Prop SpawnProp(string modelName, Vector3 pos, bool dynamic = false)
        {
            var model = new Model(modelName);
            if (!model.IsInCdImage || !model.Request(2000)) return null;
            Prop p = World.CreateProp(model, pos, dynamic, false);
            model.MarkAsNoLongerNeeded();
            return p;
        }

        /// <summary>Điểm đường gần nhất (node xe chạy) quanh vị trí, kèm hướng đường.</summary>
        public static bool TryGetRoadNode(Vector3 near, out Vector3 node, out float heading)
        {
            var outPos = new OutputArgument();
            var outHeading = new OutputArgument();
            bool ok = Function.Call<bool>(Hash.GET_CLOSEST_VEHICLE_NODE_WITH_HEADING,
                near.X, near.Y, near.Z, outPos, outHeading, 1, 3f, 0);
            node = ok ? outPos.GetResult<Vector3>() : Vector3.Zero;
            heading = ok ? outHeading.GetResult<float>() : 0f;
            return ok;
        }

        /// <summary>Điểm ngẫu nhiên quanh tâm, đặt trên mặt đất (0 nếu chưa tải được map).</summary>
        public static Vector3 RandomGroundPoint(Vector3 center, float minDist, float maxDist)
        {
            double angle = Rng.NextDouble() * Math.PI * 2;
            float dist = minDist + (float)Rng.NextDouble() * (maxDist - minDist);
            var p = new Vector3(center.X + (float)Math.Cos(angle) * dist, center.Y + (float)Math.Sin(angle) * dist, center.Z + 50f);
            float z = World.GetGroundHeight(p);
            return z <= 0f ? Vector3.Zero : new Vector3(p.X, p.Y, z);
        }

        public static void Speak(Ped ped, string line) =>
            Function.Call(Hash.PLAY_PED_AMBIENT_SPEECH_NATIVE, ped, line, "SPEECH_PARAMS_FORCE_SHOUTED", 0);

        public static void HelpText(string text)
        {
            Function.Call(Hash.BEGIN_TEXT_COMMAND_DISPLAY_HELP, "STRING");
            Function.Call(Hash.ADD_TEXT_COMPONENT_SUBSTRING_PLAYER_NAME, text);
            Function.Call(Hash.END_TEXT_COMMAND_DISPLAY_HELP, 0, false, true, -1);
        }

        public static string CardinalDirection(float heading)
        {
            // Heading của GTA: 0 = Bắc, 90 = Tây
            string[] dirs = { "Bac", "Tay Bac", "Tay", "Tay Nam", "Nam", "Dong Nam", "Dong", "Dong Bac" };
            int i = (int)Math.Round(((heading % 360 + 360) % 360) / 45f) % 8;
            return dirs[i];
        }
    }
}
