using System.Collections.Generic;
using GTA;
using GTA.Native;

namespace GtaMods.Core
{
    /// <summary>Đăng ký định nghĩa vật phẩm cho vũ khí & loại đạn của nó (tên, trọng lượng theo nhóm).</summary>
    public static class WeaponCatalog
    {
        private static readonly HashSet<uint> Done = new HashSet<uint>();

        public static void Ensure(uint weaponHash)
        {
            if (!Done.Add(weaponHash)) return;
            uint g = Function.Call<uint>(Hash.GET_WEAPONTYPE_GROUP, weaponHash);
            float w, aw;
            string group;
            if (g == H("GROUP_PISTOL") || g == H("GROUP_STUNGUN")) { w = 1.2f; aw = 0.012f; group = "sung ngan"; }
            else if (g == H("GROUP_SMG")) { w = 3f; aw = 0.012f; group = "tieu lien"; }
            else if (g == H("GROUP_RIFLE")) { w = 4f; aw = 0.015f; group = "sung truong"; }
            else if (g == H("GROUP_SHOTGUN")) { w = 4f; aw = 0.04f; group = "shotgun"; }
            else if (g == H("GROUP_MG")) { w = 9f; aw = 0.015f; group = "sung may"; }
            else if (g == H("GROUP_SNIPER")) { w = 7f; aw = 0.05f; group = "ban tia"; }
            else if (g == H("GROUP_HEAVY")) { w = 12f; aw = 1f; group = "hang nang"; }
            else if (g == H("GROUP_MELEE")) { w = 1f; aw = 0f; group = "can chien"; }
            else if (g == H("GROUP_THROWN")) { w = 0.1f; aw = 0.4f; group = "vu khi nem"; }
            else { w = 2f; aw = 0.01f; group = "khac"; }

            string name = Game.GetLocalizedString(Weapon.GetDisplayNameFromHash((WeaponHash)weaponHash));
            if (string.IsNullOrEmpty(name) || name == "NULL") name = "Vu khi " + weaponHash;
            uint ammoType = Function.Call<uint>(Hash.GET_PED_AMMO_TYPE_FROM_WEAPON, Game.Player.Character, weaponHash);
            Inventory.EnsureWeaponDefs(weaponHash, name, w, ammoType, $"Dan {group}", aw);
        }

        public static uint AmmoTypeOf(uint weaponHash) =>
            Function.Call<uint>(Hash.GET_PED_AMMO_TYPE_FROM_WEAPON, Game.Player.Character, weaponHash);

        private static uint H(string s) => (uint)Game.GenerateHash(s);
    }
}
