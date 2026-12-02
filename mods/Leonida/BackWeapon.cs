using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GtaMods.Core;
using GtaMods.Shared;

namespace Leonida
{
    /// <summary>
    /// Súng dài đeo sau lưng (bản độc lập trong gói Leonida, không cần WeaponSystem):
    /// súng dài (tiểu liên, súng trường, shotgun, bắn tỉa, súng máy, hạng nặng) đang có mà không cầm trên tay thì hiện trên lưng.
    /// Một vật thể duy nhất, cùng màu sơn với súng thật; xóa khi cầm súng đó, ngồi xe, chết, cutscene / nhiệm vụ, máy tải nặng.
    /// Có mod WeaponSystem riêng thì nhường cho WeaponSystem (không hiện hai khẩu).
    /// </summary>
    public class BackWeapon : Script
    {
        private const string ModName = "Leonida.BackWeapon";
        private const int SpineBone = 24818; // SKEL_Spine3
        private static readonly string[] LongGroups = { "GROUP_RIFLE", "GROUP_SMG", "GROUP_SHOTGUN", "GROUP_SNIPER", "GROUP_MG", "GROUP_HEAVY" };

        private readonly bool _on;
        private readonly Vector3 _pos, _rot;
        private readonly float _bagShift;
        private uint[] _longGuns; // dựng một lần ở tick đầu (cần native)
        private int _handle, _hash, _next;

        public BackWeapon()
        {
            _on = Settings.GetValue("Visual", "WeaponOnBack", true);
            _pos = new Vector3(Settings.GetValue("Visual", "BackX", 0.075f), Settings.GetValue("Visual", "BackY", -0.15f), Settings.GetValue("Visual", "BackZ", -0.02f));
            _rot = new Vector3(Settings.GetValue("Visual", "BackRotX", 0f), Settings.GetValue("Visual", "BackRotY", 165f), Settings.GetValue("Visual", "BackRotZ", 0f));
            _bagShift = Settings.GetValue("Visual", "BackShiftWithBag", -0.1f);
            WarnDuplicates();
            if (!_on) return;
            Tick += Perf.Wrap(this, ModName, OnTick);
            Aborted += (s, e) => Remove();
        }

        private static readonly string[] Separate = { "Backpack.dll", "TrunkInventory.dll", "CarryInteract.dll", "VehicleTheft.dll" };

        /// <summary>Gói Leonida đã chứa các mod này: còn bản DLL riêng trong scripts\ thì chạy hai lần -> báo để xóa.</summary>
        private void WarnDuplicates()
        {
            string found = null;
            foreach (string f in Separate)
                if (System.IO.File.Exists(System.IO.Path.Combine(BaseDirectory, f))) found = found == null ? f : found + ", " + f;
            if (found != null)
                GTA.UI.Notification.Show("~o~Leonida:~s~ da gom san tui / cop xe / vac nguoi. Xoa ban rieng khoi scripts\\: " + found);
        }

        private void BuildList()
        {
            var groups = new HashSet<uint>();
            foreach (string g in LongGroups) groups.Add((uint)Game.GenerateHash(g));
            var list = new List<uint>();
            foreach (WeaponHash w in Enum.GetValues(typeof(WeaponHash)))
            {
                uint h = (uint)w;
                if (groups.Contains(Function.Call<uint>(Hash.GET_WEAPONTYPE_GROUP, h)) && !list.Contains(h)) list.Add(h);
            }
            _longGuns = list.ToArray();
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!ModUtil.Every(ref _next, 400)) return;
            if (_longGuns == null) BuildList();
            Ped player = ModUtil.PlayerPed;
            uint want = Wanted(player);
            if (_handle != 0 && !Function.Call<bool>(Hash.DOES_ENTITY_EXIST, _handle)) { _handle = 0; _hash = 0; }
            if (want == (uint)_hash && (want == 0 || _handle != 0)) return;

            Remove();
            if (want == 0) return;
            if (!Function.Call<bool>(Hash.HAS_WEAPON_ASSET_LOADED, want)) { Function.Call(Hash.REQUEST_WEAPON_ASSET, want, 31, 0); return; }
            Vector3 p = player.Position;
            int obj = Function.Call<int>(Hash.CREATE_WEAPON_OBJECT, want, 0, p.X, p.Y, p.Z - 5f, true, 1f, 0);
            if (obj == 0) return;
            Function.Call(Hash.SET_WEAPON_OBJECT_TINT_INDEX, obj, Function.Call<int>(Hash.GET_PED_WEAPON_TINT_INDEX, player, want));
            Function.Call(Hash.SET_ENTITY_COLLISION, obj, false, false);
            int bone = Function.Call<int>(Hash.GET_PED_BONE_INDEX, player, SpineBone);
            float y = _pos.Y + (Carry.BonusKg > 0f ? _bagShift : 0f); // đang đeo túi: đẩy súng ra ngoài túi
            Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, obj, player, bone, _pos.X, y, _pos.Z, _rot.X, _rot.Y, _rot.Z, false, false, false, false, 2, true);
            _handle = obj;
            _hash = (int)want;
        }

        /// <summary>Súng dài đầu tiên đang có nhưng không cầm (0 = không hiện).</summary>
        private uint Wanted(Ped player)
        {
            if (ModBus.HasFlag("WeaponSystem")) return 0; // WeaponSystem riêng đã lo súng sau lưng
            if (player == null || !player.Exists() || player.IsDead || player.IsInVehicle() || !player.IsVisible || ModUtil.ShouldPause() || !Perf.CosmeticAllowed) return 0;
            uint held = (uint)player.Weapons.Current.Hash;
            foreach (uint h in _longGuns)
                if (h != held && Function.Call<bool>(Hash.HAS_PED_GOT_WEAPON, player, h, false)) return h;
            return 0;
        }

        private void Remove()
        {
            if (_handle != 0 && Function.Call<bool>(Hash.DOES_ENTITY_EXIST, _handle)) Entity.FromHandle(_handle)?.Delete();
            _handle = 0;
            _hash = 0;
        }
    }
}
