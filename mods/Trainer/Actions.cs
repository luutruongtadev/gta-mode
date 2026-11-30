using System;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;

namespace Trainer
{
    /// <summary>Các hành động bấm-một-lần của trainer.</summary>
    internal static class Actions
    {
        private static readonly Random Rng = new Random();

        private static Ped Player => Game.Player.Character;

        // ---------------------------------------------------------------- nhân vật

        public static void Heal()
        {
            Player.Health = Player.MaxHealth;
            Player.Armor = 100;
            Player.ClearBloodDamage();
            Notification.Show("~g~Da hoi day mau & giap");
        }

        public static void AddMoney(int amount)
        {
            Game.Player.Money += amount;
            Notification.Show($"~g~+${amount:N0}");
        }

        public static void SetWanted(int stars)
        {
            Function.Call(Hash.SET_MAX_WANTED_LEVEL, 5);
            Game.Player.WantedLevel = stars;
            Function.Call(Hash.SET_PLAYER_WANTED_LEVEL_NOW, Game.Player, false);
        }

        // ---------------------------------------------------------------- xe

        public static Vehicle SpawnVehicle(string modelName, bool warpIn, bool maxUpgrade)
        {
            var model = new Model(modelName);
            if (!model.IsInCdImage || !model.IsVehicle)
            {
                Notification.Show($"~r~Khong co xe: {modelName}");
                return null;
            }
            if (!model.Request(2000))
            {
                Notification.Show("~r~Tai model that bai");
                return null;
            }

            Vehicle old = Player.CurrentVehicle;
            Vector3 pos = Player.Position + Player.ForwardVector * (warpIn ? 0f : 6f);
            float heading = Player.Heading;

            Vehicle v = World.CreateVehicle(model, pos + new Vector3(0, 0, warpIn ? 1f : 0f), heading);
            model.MarkAsNoLongerNeeded();
            if (v == null) return null;

            v.PlaceOnGround();
            v.IsPersistent = false;
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, v, true, true, false);

            if (warpIn)
            {
                // An toàn: chỉ xóa xe cũ nếu là xe bình thường (không phải xe cá nhân / xe nhiệm vụ)
                if (old != null && old.Exists())
                {
                    if (IsSafeToDelete(old)) old.Delete();
                    else Player.Task.WarpOutOfVehicle(old);
                }
                Player.SetIntoVehicle(v, VehicleSeat.Driver);
            }
            if (maxUpgrade) MaxUpgrade(v);

            Notification.Show($"Da spawn ~b~{v.DisplayName}");
            return v;
        }

        public static Vehicle CurrentVehicle(bool notify = true)
        {
            Vehicle v = Player.CurrentVehicle;
            if ((v == null || !v.Exists()) && notify) Notification.Show("~r~Ban khong o trong xe");
            return v != null && v.Exists() ? v : null;
        }

        public static void RepairVehicle()
        {
            Vehicle v = CurrentVehicle();
            if (v == null) return;
            v.Repair();
            v.Wash();
            Notification.Show("~g~Da sua & rua xe");
        }

        public static void MaxUpgrade(Vehicle v)
        {
            if (v == null) return;
            v.Mods.InstallModKit();
            foreach (VehicleModType type in Enum.GetValues(typeof(VehicleModType)))
            {
                VehicleMod mod = v.Mods[type];
                if (mod.Count > 0) mod.Index = mod.Count - 1;
            }
            v.Mods[VehicleToggleModType.Turbo].IsInstalled = true;
            v.Mods[VehicleToggleModType.XenonHeadlights].IsInstalled = true;
            v.Mods.WindowTint = VehicleWindowTint.PureBlack;
            v.CanTiresBurst = false;
        }

        /// <summary>Xe có được phép xóa không: không phải xe nhiệm vụ / xe giữ lại, không phải xe cá nhân (có biểu tượng).</summary>
        private static bool IsSafeToDelete(Vehicle v) =>
            !Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY, v) &&
            (v.AttachedBlip == null || !v.AttachedBlip.Exists()) &&
            !Function.Call<bool>(Hash.GET_MISSION_FLAG);

        public static void FlipVehicle()
        {
            Vehicle v = CurrentVehicle();
            if (v == null) return;
            v.Rotation = new Vector3(0, 0, v.Rotation.Z);
            v.PlaceOnGround();
        }

        public static void RandomColor()
        {
            Vehicle v = CurrentVehicle();
            if (v == null) return;
            var colors = (VehicleColor[])Enum.GetValues(typeof(VehicleColor));
            v.Mods.PrimaryColor = colors[Rng.Next(colors.Length)];
            v.Mods.SecondaryColor = colors[Rng.Next(colors.Length)];
        }

        public static void DeleteVehicle()
        {
            Vehicle v = CurrentVehicle();
            if (v == null) return;
            Player.Task.WarpOutOfVehicle(v);
            if (!IsSafeToDelete(v))
            {
                Notification.Show("~o~Day la xe ca nhan / xe nhiem vu~s~ - khong xoa de tranh hong game.");
                return;
            }
            v.Delete();
        }

        // ---------------------------------------------------------------- vũ khí

        public static void GiveAllWeapons()
        {
            foreach (WeaponHash w in Enum.GetValues(typeof(WeaponHash)))
            {
                if (w == WeaponHash.Unarmed) continue;
                if (!Function.Call<bool>(Hash.IS_WEAPON_VALID, (uint)w)) continue;
                Weapon weapon = Player.Weapons.Give(w, 9999, false, true);
                if (weapon != null) weapon.Ammo = weapon.MaxAmmo;
            }
            Notification.Show("~g~Da nhan tat ca vu khi");
        }

        public static void RemoveAllWeapons()
        {
            Player.Weapons.RemoveAll();
            Notification.Show("Da xoa tat ca vu khi");
        }

        // ---------------------------------------------------------------- thế giới

        public static void SetHour(int hour)
        {
            World.CurrentTimeOfDay = new TimeSpan(hour, 0, 0);
        }

        public static void SetWeather(Weather weather)
        {
            World.TransitionToWeather(weather, 3f);
        }

        public static void ClearArea()
        {
            Function.Call(Hash.CLEAR_AREA, Player.Position.X, Player.Position.Y, Player.Position.Z, 100f, true, false, false, false);
            Notification.Show("Da don dep khu vuc");
        }

        // ---------------------------------------------------------------- dịch chuyển

        public static void TeleportToWaypoint()
        {
            if (!Game.IsWaypointActive)
            {
                Notification.Show("~r~Chua dat diem den tren ban do");
                return;
            }
            Vector3 wp = World.WaypointPosition;
            Teleport(new Vector3(wp.X, wp.Y, 0f), findGround: true);
        }

        public static void Teleport(Vector3 pos, bool findGround = false)
        {
            Entity e = (Entity)CurrentVehicle(false) ?? Player;

            if (!findGround)
            {
                e.Position = pos;
                return;
            }

            // Map ở xa chưa được tải -> thử từ trên cao xuống tới khi tìm thấy mặt đất
            for (float z = 950f; z >= 0f; z -= 50f)
            {
                e.Position = new Vector3(pos.X, pos.Y, z);
                Function.Call(Hash.REQUEST_COLLISION_AT_COORD, pos.X, pos.Y, z);
                Script.Wait(50);

                float ground = World.GetGroundHeight(new Vector3(pos.X, pos.Y, z));
                if (ground > 0f)
                {
                    e.Position = new Vector3(pos.X, pos.Y, ground + 1f);
                    return;
                }
            }
            e.Position = new Vector3(pos.X, pos.Y, 200f); // có thể là biển
        }
    }
}
