using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace RealisticWanted
{
    internal enum CrimeType
    {
        Shooting,
        Assault,
        CarJacking,
        VehicleTheft,
        AssaultCop,
        Murder,
        CopKilled
    }

    internal static class CrimeInfo
    {
        public static int Stars(CrimeType t)
        {
            switch (t)
            {
                case CrimeType.Murder:
                case CrimeType.AssaultCop: return 2;
                case CrimeType.CopKilled: return 3;
                default: return 1;
            }
        }

        public static string Name(CrimeType t)
        {
            switch (t)
            {
                case CrimeType.Shooting: return "No sung";
                case CrimeType.Assault: return "Hanh hung";
                case CrimeType.CarJacking: return "Cuop xe";
                case CrimeType.VehicleTheft: return "Trom xe";
                case CrimeType.AssaultCop: return "Tan cong canh sat";
                case CrimeType.Murder: return "Giet nguoi";
                case CrimeType.CopKilled: return "Giet canh sat";
                default: return t.ToString();
            }
        }
    }

    /// <summary>
    /// Tự phát hiện tội của người chơi (vì truy nã gốc của game đã bị tắt cho tới khi có người báo).
    /// </summary>
    internal sealed class CrimeDetector
    {
        public delegate void CrimeHandler(CrimeType type, Vector3 position, Ped victim);
        public event CrimeHandler Crime;

        private readonly HashSet<int> _handledDead = new HashSet<int>();
        private readonly Dictionary<CrimeType, int> _cooldown = new Dictionary<CrimeType, int>();
        private int _nextScan;

        public void Update()
        {
            Ped player = Game.Player.Character;
            if (player.IsDead) return;
            int now = Game.GameTime;

            if (player.IsShooting) Raise(CrimeType.Shooting, player.Position, null, 2000);
            if (Function.Call<bool>(Hash.IS_PED_JACKING, player)) Raise(CrimeType.CarJacking, player.Position, null, 5000);
            // VehicleTheft tự báo tội khi đập kính/cạy khóa -> không tính việc chỉ thử mở cửa xe khóa
            if (!GtaMods.Shared.ModBus.HasFlag("VehicleTheft") &&
                Function.Call<bool>(Hash.IS_PED_TRYING_TO_ENTER_A_LOCKED_VEHICLE, player))
                Raise(CrimeType.VehicleTheft, player.Position, null, 5000);

            if (now < _nextScan) return;
            _nextScan = now + 200;

            Vehicle myVeh = player.CurrentVehicle ?? player.LastVehicle;
            foreach (Ped ped in World.GetNearbyPeds(player, 80f))
            {
                if (ped == null || !ped.Exists() || ped == player || !ped.IsHuman) continue;
                bool cop = Util.IsCop(ped);

                if (ped.IsDead)
                {
                    if (!_handledDead.Add(ped.Handle)) continue;
                    int src = Function.Call<int>(Hash.GET_PED_SOURCE_OF_DEATH, ped);
                    bool byPlayer = src == player.Handle || (myVeh != null && src == myVeh.Handle);
                    if (byPlayer) Raise(cop ? CrimeType.CopKilled : CrimeType.Murder, ped.Position, ped, 0);
                    continue;
                }

                if (ped.HasBeenDamagedBy(player) || (myVeh != null && ped.HasBeenDamagedBy(myVeh)))
                {
                    Function.Call(Hash.CLEAR_ENTITY_LAST_DAMAGE_ENTITY, ped);
                    Raise(cop ? CrimeType.AssaultCop : CrimeType.Assault, ped.Position, ped, 1000);
                }
            }

            if (_handledDead.Count > 500) _handledDead.Clear();
        }

        private void Raise(CrimeType type, Vector3 pos, Ped victim, int cooldownMs)
        {
            int now = Game.GameTime;
            if (_cooldown.TryGetValue(type, out int until) && now < until) return;
            _cooldown[type] = now + cooldownMs;
            Crime?.Invoke(type, pos, victim);
        }
    }
}
