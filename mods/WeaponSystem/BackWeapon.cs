using GTA;
using GTA.Math;
using GTA.Native;
using GtaMods.Core;
using GtaMods.Shared;

namespace WeaponSystem
{
    /// <summary>
    /// Súng dài đeo sau lưng kiểu GTA 6: vũ khí CHÍNH đang mang mà không cầm trên tay thì hiện trên lưng.
    /// Chỉ một vật thể (tạo bằng CREATE_WEAPON_OBJECT, cùng màu sơn với súng thật), xóa khi cầm súng đó,
    /// ngồi xe, chết, cutscene / nhiệm vụ, hoặc máy đang tải nặng. Tắt bằng [Visual] WeaponOnBack=false.
    /// </summary>
    public partial class Main
    {
        private const int SpineBone = 24818; // SKEL_Spine3

        private readonly bool _backOn;
        private readonly Vector3 _backPos, _backRot;
        private readonly float _backBagShift;
        private int _backHandle, _backHash, _nextBack;

        private void TickBackWeapon(Ped player, bool force)
        {
            if (!_backOn || (!force && !ModUtil.Every(ref _nextBack, 400))) return;
            uint want = WantedBackWeapon(player);
            if (_backHandle != 0 && !Function.Call<bool>(Hash.DOES_ENTITY_EXIST, _backHandle)) { _backHandle = 0; _backHash = 0; }
            if (want == (uint)_backHash && (want == 0 || _backHandle != 0)) return;

            RemoveBackWeapon();
            if (want == 0) return;
            if (!Function.Call<bool>(Hash.HAS_WEAPON_ASSET_LOADED, want))
            {
                Function.Call(Hash.REQUEST_WEAPON_ASSET, want, 31, 0);
                return; // thử lại lần sau
            }
            Vector3 p = player.Position;
            int obj = Function.Call<int>(Hash.CREATE_WEAPON_OBJECT, want, 0, p.X, p.Y, p.Z - 5f, true, 1f, 0);
            if (obj == 0) return;
            Function.Call(Hash.SET_WEAPON_OBJECT_TINT_INDEX, obj, Function.Call<int>(Hash.GET_PED_WEAPON_TINT_INDEX, player, want));
            Function.Call(Hash.SET_ENTITY_COLLISION, obj, false, false);
            int bone = Function.Call<int>(Hash.GET_PED_BONE_INDEX, player, SpineBone);
            float y = _backPos.Y + (Carry.BonusKg > 0f ? _backBagShift : 0f); // đang đeo túi: đẩy súng ra ngoài túi
            Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, obj, player, bone, _backPos.X, y, _backPos.Z, _backRot.X, _backRot.Y, _backRot.Z,
                false, false, false, false, 2, true);
            _backHandle = obj;
            _backHash = (int)want;
        }

        /// <summary>Vũ khí chính đầu tiên đang mang nhưng không cầm trên tay (0 = không hiện gì).</summary>
        private uint WantedBackWeapon(Ped player)
        {
            if (_player == null || player.IsDead || player.IsInVehicle() || !player.IsVisible || ModUtil.ShouldPause() || !Perf.CosmeticAllowed) return 0;
            uint held = (uint)player.Weapons.Current.Hash;
            foreach (ItemStack s in _player.Items)
            {
                if (!Inventory.IsWeaponItem(s.Id, out uint h) || h == held) continue;
                if (ClassOf(h).Slot != Slot.Primary || !player.Weapons.HasWeapon((WeaponHash)h)) continue;
                return h;
            }
            return 0;
        }

        private void RemoveBackWeapon()
        {
            if (_backHandle != 0 && Function.Call<bool>(Hash.DOES_ENTITY_EXIST, _backHandle))
            {
                Entity e = Entity.FromHandle(_backHandle);
                e?.Delete();
            }
            _backHandle = 0;
            _backHash = 0;
        }
    }
}
