using GTA;
using GTA.Math;
using GTA.Native;

namespace RealisticWanted
{
    internal static class Util
    {
        // GET_PED_TYPE: 6 = cop, 27 = SWAT, 29 = army
        public static bool IsCop(Ped ped)
        {
            if (ped == null || !ped.Exists()) return false;
            int type = Function.Call<int>(Hash.GET_PED_TYPE, ped);
            return type == 6 || type == 27 || type == 29;
        }

        /// <summary>Ped có nhìn thấy (đối mặt + không bị che) entity không.</summary>
        public static bool CanSee(Ped viewer, Entity target)
        {
            return Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY_IN_FRONT, viewer, target);
        }

        public static bool HasLineOfSight(Entity a, Entity b)
        {
            return Function.Call<bool>(Hash.HAS_ENTITY_CLEAR_LOS_TO_ENTITY, a, b, 17);
        }

        public static bool IsOnMission()
        {
            return Function.Call<bool>(Hash.GET_MISSION_FLAG);
        }

        public static bool StarsGreyedOut()
        {
            return Function.Call<bool>(Hash.ARE_PLAYER_STARS_GREYED_OUT, Game.Player);
        }

        public static void SetMaxWanted(int level)
        {
            Function.Call(Hash.SET_MAX_WANTED_LEVEL, level);
        }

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

        public static string FormatTime(int ms)
        {
            int s = System.Math.Max(0, ms / 1000);
            return $"{s / 60}:{s % 60:00}";
        }

        public static float Dist(Vector3 a, Vector3 b) => a.DistanceTo(b);
    }
}
