using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Menus;

namespace WeaponLimit
{
    /// <summary>
    /// Giới hạn vũ khí &amp; cốp xe:
    ///  - Trên người chỉ mang được: N súng dài, M súng ngắn, 1 vũ khí cận chiến, 1 loại lựu đạn/ném.
    ///  - Phần còn lại cất trong CỐP XE (đứng sau xe, nhấn E) hoặc TỦ ĐỒ Ở NHÀ.
    ///  - Nhặt/mua quá giới hạn: tự cất vào cốp xe gần nhất (nếu có), không thì gửi về tủ đồ ở nhà.
    ///  - Cốp xe lưu theo biển số -> xe cá nhân giữ đồ qua các lần chơi.
    /// </summary>
    public class Main : Script
    {
        private enum Slot { Long, Short, Melee, Thrown, Free }

        private sealed class StoredWeapon
        {
            public WeaponHash Hash;
            public int Ammo;
            public string Serialize() => $"{(uint)Hash}:{Ammo}";
            public static StoredWeapon Parse(string s)
            {
                string[] p = s.Split(':');
                return new StoredWeapon { Hash = (WeaponHash)uint.Parse(p[0]), Ammo = int.Parse(p[1]) };
            }
        }

        private static readonly (string Name, Vector3 Pos)[] Homes =
        {
            ("Nha Michael", new Vector3(-811.3f, 175.1f, 76.7f)),
            ("Nha Franklin (Vinewood Hills)", new Vector3(9.3f, 528.6f, 170.6f)),
            ("Nha Franklin (Strawberry)", new Vector3(-17.1f, -1438.9f, 31.1f)),
            ("Trailer Trevor (Sandy Shores)", new Vector3(1973.1f, 3818.4f, 33.4f)),
            ("Can ho Trevor (Vespucci)", new Vector3(-1150.7f, -1520.7f, 10.6f)),
        };

        private readonly Dictionary<Slot, int> _limits;
        private readonly string _dataPath;
        private readonly ScriptSettings _data;

        private readonly ObjectPool _pool = new ObjectPool();
        private NativeMenu _menu;
        private string _storageKey;       // khóa của kho đang mở (cốp xe hoặc nhà)
        private string _storageName;
        private Vehicle _openVehicle;
        private Vector3 _storagePos;
        private int _nextCheck;

        public Main()
        {
            _limits = new Dictionary<Slot, int>
            {
                [Slot.Long] = Settings.GetValue("Limits", "LongGuns", 1),
                [Slot.Short] = Settings.GetValue("Limits", "Handguns", 2),
                [Slot.Melee] = Settings.GetValue("Limits", "Melee", 1),
                [Slot.Thrown] = Settings.GetValue("Limits", "Throwables", 1),
            };
            _dataPath = Path.Combine(BaseDirectory, "WeaponLimit.data.ini");
            _data = ScriptSettings.Load(_dataPath);

            _menu = new NativeMenu("Kho vu khi", "");
            _pool.Add(_menu);
            _menu.Closed += (s, e) => CloseStorage();

            Tick += OnTick;
            Aborted += (s, e) => CloseStorage();
        }

        // ------------------------------------------------------------------ phân loại

        private static Slot SlotOf(WeaponHash hash)
        {
            if (hash == WeaponHash.Unarmed) return Slot.Free;
            uint group = Function.Call<uint>(Hash.GET_WEAPONTYPE_GROUP, (uint)hash);
            if (group == (uint)Game.GenerateHash("GROUP_PISTOL") || group == (uint)Game.GenerateHash("GROUP_STUNGUN")) return Slot.Short;
            if (group == (uint)Game.GenerateHash("GROUP_MELEE")) return Slot.Melee;
            if (group == (uint)Game.GenerateHash("GROUP_THROWN")) return Slot.Thrown;
            if (group == (uint)Game.GenerateHash("GROUP_SMG") || group == (uint)Game.GenerateHash("GROUP_RIFLE") ||
                group == (uint)Game.GenerateHash("GROUP_MG") || group == (uint)Game.GenerateHash("GROUP_SHOTGUN") ||
                group == (uint)Game.GenerateHash("GROUP_SNIPER") || group == (uint)Game.GenerateHash("GROUP_HEAVY")) return Slot.Long;
            return Slot.Free; // dù, bình cứu hỏa, can xăng...
        }

        private static string SlotName(Slot s) =>
            s == Slot.Long ? "sung dai" : s == Slot.Short ? "sung ngan" : s == Slot.Melee ? "can chien" : s == Slot.Thrown ? "vu khi nem" : "khac";

        private static string WeaponName(WeaponHash h) => Game.GetLocalizedString(Weapon.GetDisplayNameFromHash(h));

        private static List<WeaponHash> CarriedWeapons(Ped ped)
        {
            var list = new List<WeaponHash>();
            foreach (WeaponHash h in Enum.GetValues(typeof(WeaponHash)))
                if (h != WeaponHash.Unarmed && ped.Weapons.HasWeapon(h)) list.Add(h);
            return list.Distinct().ToList();
        }

        private int CountIn(Ped ped, Slot slot) => CarriedWeapons(ped).Count(h => SlotOf(h) == slot);

        // ------------------------------------------------------------------ dữ liệu kho

        private static string VehicleKey(Vehicle v) => $"Trunk_{v.Model.Hash}_{v.Mods.LicensePlate.Trim()}";

        private string HomeKey()
        {
            int hash = ModUtil.PlayerPed.Model.Hash;
            string who = hash == Game.GenerateHash("player_zero") ? "Michael"
                       : hash == Game.GenerateHash("player_one") ? "Franklin"
                       : hash == Game.GenerateHash("player_two") ? "Trevor" : "Other";
            return "Home_" + who;
        }

        private List<StoredWeapon> Load(string key)
        {
            string raw = _data.GetValue(key, "Weapons", "");
            return raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(StoredWeapon.Parse).ToList();
        }

        private void SaveStorage(string key, List<StoredWeapon> items)
        {
            _data.SetValue(key, "Weapons", string.Join(";", items.Select(i => i.Serialize())));
            _data.Save();
        }

        private void StoreWeapon(Ped player, WeaponHash hash, string key)
        {
            Weapon w = player.Weapons[hash];
            int ammo = w != null ? w.Ammo : 0;
            var items = Load(key);
            items.Add(new StoredWeapon { Hash = hash, Ammo = ammo });
            SaveStorage(key, items);
            player.Weapons.Remove(hash);
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            _pool.Process();
            Ped player = ModUtil.PlayerPed;
            if (player.IsDead) { if (_menu.Visible) _menu.Visible = false; return; }

            if (_menu.Visible)
            {
                if (player.Position.DistanceTo(_storagePos) > 3.5f || player.IsInVehicle()) _menu.Visible = false;
                return;
            }

            if (!player.IsInVehicle())
            {
                Vehicle trunkCar = VehicleWithTrunkNear(player);
                if (trunkCar != null)
                {
                    ModUtil.HelpText("Nhan ~INPUT_CONTEXT~ de mo cop xe");
                    if (Game.IsControlJustPressed(GTA.Control.Context)) OpenTrunk(trunkCar);
                }
                else
                {
                    var home = Homes.FirstOrDefault(h => h.Pos.DistanceTo(player.Position) < 2.5f);
                    if (home.Name != null)
                    {
                        ModUtil.HelpText("Nhan ~INPUT_CONTEXT~ de mo tu vu khi");
                        if (Game.IsControlJustPressed(GTA.Control.Context)) OpenStorage(HomeKey(), home.Name, home.Pos, null);
                    }
                }
            }

            // Không can thiệp khi đang làm nhiệm vụ (nhiệm vụ có thể phát vũ khí bắt buộc)
            if (Game.GameTime >= _nextCheck && !ModUtil.IsOnMission())
            {
                _nextCheck = Game.GameTime + 500;
                EnforceLimits(player);
            }
        }

        private static Vehicle VehicleWithTrunkNear(Ped player)
        {
            foreach (Vehicle v in World.GetNearbyVehicles(player, 6f))
            {
                if (!v.IsDriveable || v.Model.IsBike || v.Model.IsBicycle || v.Model.IsHelicopter || v.Model.IsPlane || v.Model.IsBoat) continue;
                if (!v.Doors.Contains(VehicleDoorIndex.Trunk)) continue;
                int bone = Function.Call<int>(Hash.GET_ENTITY_BONE_INDEX_BY_NAME, v, "boot");
                Vector3 trunkPos = bone != -1
                    ? Function.Call<Vector3>(Hash.GET_WORLD_POSITION_OF_ENTITY_BONE, v, bone)
                    : v.Position - v.ForwardVector * (v.Model.Dimensions.frontTopRight.Y + 0.5f);
                if (trunkPos.DistanceTo(player.Position) < 1.6f) return v;
            }
            return null;
        }

        // ------------------------------------------------------------------ giới hạn

        private void EnforceLimits(Ped player)
        {
            foreach (var kv in _limits)
            {
                Slot slot = kv.Key;
                List<WeaponHash> inSlot = CarriedWeapons(player).Where(h => SlotOf(h) == slot).ToList();
                if (inSlot.Count <= kv.Value) continue;

                // Giữ lại vũ khí đang cầm, cất bớt những cái khác
                WeaponHash current = player.Weapons.Current.Hash;
                var toStore = inSlot.Where(h => h != current).Take(inSlot.Count - kv.Value).ToList();
                if (toStore.Count == 0) continue;

                Vehicle near = player.LastVehicle;
                bool useTrunk = near != null && near.Exists() && near.Position.DistanceTo(player.Position) < 50f &&
                                near.Doors.Contains(VehicleDoorIndex.Trunk);
                string key = useTrunk ? VehicleKey(near) : HomeKey();

                foreach (WeaponHash h in toStore) StoreWeapon(player, h, key);
                string names = string.Join(", ", toStore.Select(WeaponName));
                Notification.Show(useTrunk
                    ? $"~o~Toi da {kv.Value} {SlotName(slot)}.~s~ Da cat {names} vao cop {near.LocalizedName}."
                    : $"~o~Toi da {kv.Value} {SlotName(slot)}.~s~ Mang khong noi, da gui {names} ve tu do o nha.");
            }
        }

        // ------------------------------------------------------------------ kho

        private void OpenTrunk(Vehicle v)
        {
            if (v.LockStatus != VehicleLockStatus.Unlocked && v.LockStatus != VehicleLockStatus.None && v != ModUtil.PlayerPed.LastVehicle)
            {
                Notification.Show("~r~Xe bi khoa.");
                return;
            }
            v.Doors[VehicleDoorIndex.Trunk].Open(false, false);
            OpenStorage(VehicleKey(v), $"Cop {v.LocalizedName}", ModUtil.PlayerPed.Position, v);
        }

        private void OpenStorage(string key, string name, Vector3 pos, Vehicle vehicle)
        {
            _storageKey = key;
            _storageName = name;
            _storagePos = pos;
            _openVehicle = vehicle;
            RebuildMenu();
            _menu.Visible = true;
        }

        private void RebuildMenu()
        {
            Ped player = ModUtil.PlayerPed;
            _menu.Clear();
            _menu.Name = _storageName;

            _menu.Add(new NativeSeparatorItem("Tren nguoi - Enter de cat"));
            foreach (WeaponHash h in CarriedWeapons(player).Where(h => SlotOf(h) != Slot.Free))
            {
                WeaponHash hash = h;
                var item = new NativeItem(WeaponName(hash), $"Loai: {SlotName(SlotOf(hash))}");
                item.AltTitle = $"{player.Weapons[hash]?.Ammo ?? 0} vien";
                item.Activated += (s, e) => { StoreWeapon(player, hash, _storageKey); RebuildMenu(); };
                _menu.Add(item);
            }

            List<StoredWeapon> stored = Load(_storageKey);
            _menu.Add(new NativeSeparatorItem($"Trong kho ({stored.Count}) - Enter de lay"));
            for (int i = 0; i < stored.Count; i++)
            {
                int index = i;
                StoredWeapon w = stored[i];
                Slot slot = SlotOf(w.Hash);
                int used = CountIn(player, slot);
                bool full = _limits.TryGetValue(slot, out int max) && used >= max;
                var item = new NativeItem(WeaponName(w.Hash), full ? $"~r~Da mang du {max} {SlotName(slot)}. Cat bot truoc." : $"Loai: {SlotName(slot)}")
                {
                    AltTitle = $"{w.Ammo} vien",
                    Enabled = !full
                };
                item.Activated += (s, e) => TakeWeapon(index);
                _menu.Add(item);
            }
        }

        private void TakeWeapon(int index)
        {
            Ped player = ModUtil.PlayerPed;
            List<StoredWeapon> stored = Load(_storageKey);
            if (index >= stored.Count) return;
            StoredWeapon w = stored[index];
            if (player.Weapons.HasWeapon(w.Hash)) { Notification.Show("Ban da co vu khi nay."); return; }

            stored.RemoveAt(index);
            SaveStorage(_storageKey, stored);
            Weapon given = player.Weapons.Give(w.Hash, 0, true, true);
            if (given != null) given.Ammo = Math.Max(w.Ammo, 0);
            RebuildMenu();
        }

        private void CloseStorage()
        {
            if (_openVehicle != null && _openVehicle.Exists()) _openVehicle.Doors[VehicleDoorIndex.Trunk].Close(false);
            _openVehicle = null;
        }
    }
}
