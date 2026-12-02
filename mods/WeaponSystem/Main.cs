using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace WeaponSystem
{
    /// <summary>
    /// Quản lý vũ khí (đặc tả 5.1), dùng Inventory chung của GtaMods.Core:
    ///  - Giới hạn mang theo theo nhóm: CHÍNH (súng dài) / PHỤ (súng ngắn) / CẬN CHIẾN / NÉM, và tổng trọng lượng.
    ///  - Mỗi vũ khí là một vật phẩm có trọng lượng, độ bền riêng; đạn là vật phẩm theo loại đạn.
    ///  - Vũ khí nhặt / mua vượt giới hạn: tự cất vào cốp chiếc xe vừa đi (nếu gần) hoặc tủ ở nhà.
    ///  - Độ bền giảm theo số viên bắn; súng xuống cấp dễ KẸT; bảo dưỡng ở cốp xe / nhà (tốn tiền).
    ///  - Độ giật (đẩy camera) và tốc độ đổi vũ khí (khóa bắn ngắn sau khi đổi) theo nhóm, chỉnh được.
    ///  - Mang quá nặng: không chạy nước rút được.
    /// </summary>
    public partial class Main : Script
    {
        private const string ModName = "WeaponSystem";

        internal enum Slot { Primary, Secondary, Melee, Thrown, Free }

        private sealed class ClassInfo
        {
            public Slot Slot;
            public float Weight, AmmoWeight, Wear, Recoil;
            public int SwitchMs, MaintainCost;
        }

        // ---------------------------------------------------------------- bảng nhóm vũ khí

        private static readonly uint GPistol = (uint)Game.GenerateHash("GROUP_PISTOL"), GStun = (uint)Game.GenerateHash("GROUP_STUNGUN"),
            GMelee = (uint)Game.GenerateHash("GROUP_MELEE"), GThrown = (uint)Game.GenerateHash("GROUP_THROWN"),
            GSmg = (uint)Game.GenerateHash("GROUP_SMG"), GRifle = (uint)Game.GenerateHash("GROUP_RIFLE"), GMg = (uint)Game.GenerateHash("GROUP_MG"),
            GShotgun = (uint)Game.GenerateHash("GROUP_SHOTGUN"), GSniper = (uint)Game.GenerateHash("GROUP_SNIPER"), GHeavy = (uint)Game.GenerateHash("GROUP_HEAVY");

        //                                                         slot             kg    kg/vien  hao/vien do giat  doi(ms) bao duong($)
        private static readonly ClassInfo CPistol = new ClassInfo { Slot = Slot.Secondary, Weight = 1.2f, AmmoWeight = 0.012f, Wear = 0.05f, Recoil = 0.6f, SwitchMs = 250, MaintainCost = 50 };
        private static readonly ClassInfo CSmg = new ClassInfo { Slot = Slot.Primary, Weight = 3.0f, AmmoWeight = 0.012f, Wear = 0.03f, Recoil = 0.35f, SwitchMs = 400, MaintainCost = 100 };
        private static readonly ClassInfo CRifle = new ClassInfo { Slot = Slot.Primary, Weight = 4.0f, AmmoWeight = 0.015f, Wear = 0.035f, Recoil = 0.45f, SwitchMs = 550, MaintainCost = 150 };
        private static readonly ClassInfo CShotgun = new ClassInfo { Slot = Slot.Primary, Weight = 4.0f, AmmoWeight = 0.04f, Wear = 0.15f, Recoil = 1.6f, SwitchMs = 550, MaintainCost = 120 };
        private static readonly ClassInfo CMg = new ClassInfo { Slot = Slot.Primary, Weight = 9.0f, AmmoWeight = 0.015f, Wear = 0.025f, Recoil = 0.5f, SwitchMs = 900, MaintainCost = 250 };
        private static readonly ClassInfo CSniper = new ClassInfo { Slot = Slot.Primary, Weight = 7.0f, AmmoWeight = 0.05f, Wear = 0.25f, Recoil = 2.2f, SwitchMs = 800, MaintainCost = 200 };
        private static readonly ClassInfo CHeavy = new ClassInfo { Slot = Slot.Primary, Weight = 12.0f, AmmoWeight = 1.0f, Wear = 0.4f, Recoil = 3.0f, SwitchMs = 1000, MaintainCost = 300 };
        private static readonly ClassInfo CMelee = new ClassInfo { Slot = Slot.Melee, Weight = 1.0f, SwitchMs = 150 };
        private static readonly ClassInfo CThrown = new ClassInfo { Slot = Slot.Thrown, Weight = 0.1f, AmmoWeight = 0.4f, SwitchMs = 300 };
        private static readonly ClassInfo CFree = new ClassInfo { Slot = Slot.Free, Weight = 2.0f, AmmoWeight = 0.01f, SwitchMs = 200 };

        private static readonly WeaponHash[] AllWeapons = ((WeaponHash[])Enum.GetValues(typeof(WeaponHash)))
            .Where(h => h != WeaponHash.Unarmed).Distinct().ToArray();

        private static readonly Dictionary<uint, ClassInfo> ClassCache = new Dictionary<uint, ClassInfo>();

        private static ClassInfo ClassOf(uint hash)
        {
            if (ClassCache.TryGetValue(hash, out ClassInfo c)) return c;
            uint g = Function.Call<uint>(Hash.GET_WEAPONTYPE_GROUP, hash);
            c = g == GPistol || g == GStun ? CPistol : g == GSmg ? CSmg : g == GRifle ? CRifle : g == GShotgun ? CShotgun
              : g == GMg ? CMg : g == GSniper ? CSniper : g == GHeavy ? CHeavy : g == GMelee ? CMelee : g == GThrown ? CThrown : CFree;
            ClassCache[hash] = c;
            return c;
        }

        private static bool UsesAmmoDurability(ClassInfo c) => c.Slot == Slot.Primary || c.Slot == Slot.Secondary;

        // ---------------------------------------------------------------- cấu hình

        private readonly Dictionary<Slot, int> _limits;
        private readonly float _carryKg, _wearMult, _jamMaxChance, _recoilMult, _switchMult, _overflowRange;
        private readonly bool _durability, _jamming, _recoil, _switchDelay;
        private readonly Keys _maintainKey;

        // ---------------------------------------------------------------- trạng thái

        private string _character;
        private Container _player;
        private readonly HashSet<uint> _gameWeapons = new HashSet<uint>();
        private readonly List<string> _overflowMsgs = new List<string>();
        private readonly Dictionary<ItemStack, int> _missingCount = new Dictionary<ItemStack, int>();

        private uint _currentHash;
        private ItemStack _currentItem;
        private ClassInfo _currentClass;
        private int _lastClip = -1;
        private readonly OutputArgument _clipArg = new OutputArgument(); // dùng lại mỗi frame, không cấp phát mới
        private int _blockFireUntil;
        private bool _durDirty;
        private int _nextSync;
        private int _hudDur = -1;
        private readonly TextElement _hud;

        public Main()
        {
            _limits = new Dictionary<Slot, int>
            {
                [Slot.Primary] = Settings.GetValue("Limits", "Primary", 1),
                [Slot.Secondary] = Settings.GetValue("Limits", "Secondary", 2),
                [Slot.Melee] = Settings.GetValue("Limits", "Melee", 1),
                [Slot.Thrown] = Settings.GetValue("Limits", "Thrown", 2),
            };
            _carryKg = Settings.GetValue("Limits", "CarryWeightKg", 30f);
            _overflowRange = Settings.GetValue("Limits", "OverflowVehicleRange", 50f);

            _durability = Features.Feature(ModName, "Durability") && Settings.GetValue("Durability", "Enabled", true);
            _wearMult = Settings.GetValue("Durability", "WearMultiplier", 1f);
            _jamming = Features.Feature(ModName, "Jamming") && Settings.GetValue("Durability", "Jamming", true);
            _jamMaxChance = Settings.GetValue("Durability", "JamMaxChancePercent", 4f);
            _recoil = Features.Feature(ModName, "Recoil") && Settings.GetValue("Handling", "Recoil", true);
            _recoilMult = Settings.GetValue("Handling", "RecoilMultiplier", 1f);
            _switchDelay = Features.Feature(ModName, "SwitchDelay") && Settings.GetValue("Handling", "SwitchDelay", true);
            _switchMult = Settings.GetValue("Handling", "SwitchDelayMultiplier", 1f);
            _maintainKey = Settings.GetValue("Keys", "Maintain", Keys.T);
            _backOn = Features.Feature(ModName, "WeaponOnBack") && Settings.GetValue("Visual", "WeaponOnBack", true);
            _backPos = new GTA.Math.Vector3(Settings.GetValue("Visual", "BackX", 0.075f), Settings.GetValue("Visual", "BackY", -0.15f), Settings.GetValue("Visual", "BackZ", -0.02f));
            _backRot = new GTA.Math.Vector3(Settings.GetValue("Visual", "BackRotX", 0f), Settings.GetValue("Visual", "BackRotY", 165f), Settings.GetValue("Visual", "BackRotZ", 0f));
            _backBagShift = Settings.GetValue("Visual", "BackShiftWithBag", -0.1f);

            _hud = new TextElement("", new PointF(GTA.UI.Screen.Width - 20f, GTA.UI.Screen.Height - 150f), 0.38f, Color.White,
                GTA.UI.Font.ChaletLondon, Alignment.Right) { Outline = true };

            WeaponRules.CanCarry = CanCarry;
            WeaponRules.PlayerContainer = () => _player;
            ModBus.SetFlag(ModName, true);

            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) =>
            {
                RemoveBackWeapon();
                WeaponRules.CanCarry = null;
                WeaponRules.PlayerContainer = null;
                ModBus.SetFlag(ModName, false);
                if (_durDirty && _player != null) Inventory.Changed(_player);
                SaveManager.Flush();
            };
        }

        // ---------------------------------------------------------------- luật mang vũ khí

        private string CanCarry(uint hash)
        {
            if (_player == null) return null;
            ClassInfo c = ClassOf(hash);
            if (_limits.TryGetValue(c.Slot, out int max))
            {
                int used = 0;
                foreach (ItemStack s in _player.Items)
                    if (Inventory.IsWeaponItem(s.Id, out uint h) && ClassOf(h).Slot == c.Slot) used++;
                if (used >= max) return $"Da mang du {max} vu khi {SlotName(c.Slot)}";
            }
            if (!_player.CanFit(Inventory.WeaponItemId(hash), 1)) return $"Qua nang (toi da {_carryKg:0} kg)";
            return null;
        }

        internal static string SlotName(Slot s) =>
            s == Slot.Primary ? "chinh" : s == Slot.Secondary ? "phu" : s == Slot.Melee ? "can chien" : s == Slot.Thrown ? "nem" : "khac";

        // ---------------------------------------------------------------- vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            Ped player = ModUtil.PlayerPed;
            if (player.IsDead) { if (_backHandle != 0) RemoveBackWeapon(); return; }
            EnsureCharacter();
            if (ModUtil.ShouldPause()) { if (_backHandle != 0) RemoveBackWeapon(); return; } // không đụng vũ khí nhiệm vụ / cutscene

            // Đồng bộ kho <-> game theo chu kỳ (1s, giãn ra khi tải cao)
            if (ModUtil.Every(ref _nextSync, 1000))
            {
                Sync(player);
                if (_durDirty) { _durDirty = false; Inventory.Changed(_player); }
                SaveManager.Tick();
            }

            // Mang quá nặng -> không chạy nước rút
            if (_player.Weight > _player.MaxWeight) Game.DisableControlThisFrame(GTA.Control.Sprint);

            uint before = _currentHash;
            PerFrameWeapon(player);
            TickBackWeapon(player, _currentHash != before); // đổi súng: cập nhật súng sau lưng ngay
        }

        private void EnsureCharacter()
        {
            string who = Character.Current;
            if (who == _character && _player != null) return;
            if (_player != null && _durDirty) { Inventory.Changed(_player); _durDirty = false; }
            _character = who;
            _player = Inventory.Get(Inventory.PlayerContainerId(who), _carryKg, true);
            _currentItem = null;
            _currentHash = 0;
            _missingCount.Clear();
            Migration.RunOnce();
        }

        // ---------------------------------------------------------------- đồng bộ kho <-> game

        private void Sync(Ped player)
        {
            _gameWeapons.Clear();
            for (int i = 0; i < AllWeapons.Length; i++)
                if (player.Weapons.HasWeapon(AllWeapons[i])) _gameWeapons.Add((uint)AllWeapons[i]);

            // 1) Vũ khí game có mà kho chưa có -> vừa nhặt / mua
            _overflowMsgs.Clear();
            foreach (uint hash in _gameWeapons)
            {
                string id = Inventory.WeaponItemId(hash);
                if (_player.Find(id) != null) continue;
                RegisterDefs(player, hash);

                string reason = CanCarry(hash);
                if (reason == null)
                {
                    Inventory.Add(_player, id, 1, new Dictionary<string, string> { ["dur"] = "100" });
                    continue;
                }
                Overflow(player, hash, reason);
            }

            // Gộp thông báo (lần đầu cài mod có thể cất nhiều vũ khí cùng lúc)
            if (_overflowMsgs.Count == 1) Notification.Show(_overflowMsgs[0]);
            else if (_overflowMsgs.Count > 1)
                Notification.Show($"~o~Mang khong het vu khi.~s~ Da cat {_overflowMsgs.Count} vu khi vao cop xe / tu do o nha (xem bang cach mo cop / tu).");

            // 2) Vũ khí kho có mà game không còn (2 lần liên tiếp) -> game đã lấy đi
            for (int i = _player.Items.Count - 1; i >= 0; i--)
            {
                ItemStack s = _player.Items[i];
                if (!Inventory.IsWeaponItem(s.Id, out uint h)) continue;
                if (_gameWeapons.Contains(h)) { _missingCount.Remove(s); continue; }
                int n = _missingCount.TryGetValue(s, out int m) ? m + 1 : 1;
                _missingCount[s] = n;
                if (n >= 2) { Inventory.RemoveStack(_player, s); _missingCount.Remove(s); }
            }

            // 3) Đạn: số lượng thật nằm trong game, kho phản ánh lại để tính trọng lượng
            foreach (uint hash in _gameWeapons)
            {
                uint ammoType = Function.Call<uint>(Hash.GET_PED_AMMO_TYPE_FROM_WEAPON, player, hash);
                if (ammoType == 0) continue;
                int game = Function.Call<int>(Hash.GET_PED_AMMO_BY_TYPE, player, ammoType);
                string aid = Inventory.AmmoItemId(ammoType);
                if (_player.Count(aid) != game) Inventory.SetCount(_player, aid, Math.Max(0, game));
            }
        }

        // Tên & trọng lượng vật phẩm lấy từ danh mục chung của Core (TrunkInventory dùng cùng định nghĩa)
        private static void RegisterDefs(Ped player, uint hash) => WeaponCatalog.Ensure(hash);

        private void Overflow(Ped player, uint hash, string reason)
        {
            Vehicle near = player.LastVehicle;
            Container dest = null;
            string where;
            if (near != null && near.Exists() && Trunks.HasTrunk(near) && near.Position.DistanceTo(player.Position) < _overflowRange)
            {
                Container trunk = Trunks.ContainerFor(near);
                if (trunk.CanFit(Inventory.WeaponItemId(hash), 1)) dest = trunk;
            }
            if (dest != null) where = $"cop {near.LocalizedName}";
            else { dest = Trunks.HomeContainer(); where = "tu do o nha"; }

            Inventory.Add(dest, Inventory.WeaponItemId(hash), 1, new Dictionary<string, string> { ["dur"] = "100" });
            player.Weapons.Remove((WeaponHash)hash);
            EventBus.Publish(new WeaponMoved { WeaponHash = hash, From = _player.Id, To = dest.Id });
            _overflowMsgs.Add($"~o~{reason}.~s~ Da cat {Inventory.NameOf(Inventory.WeaponItemId(hash))} vao {where}.");
        }

        // ---------------------------------------------------------------- mỗi frame: đổi súng, độ bền, kẹt, độ giật

        private void PerFrameWeapon(Ped player)
        {
            if (player.IsInVehicle()) { _lastClip = -1; return; }

            uint hash = (uint)player.Weapons.Current.Hash;
            int now = Game.GameTime;

            if (hash != _currentHash)
            {
                _currentHash = hash;
                _currentClass = ClassOf(hash);
                _currentItem = hash == (uint)WeaponHash.Unarmed ? null : _player.Find(Inventory.WeaponItemId(hash));
                _lastClip = -1;
                _hudDur = -1;
                if (_switchDelay && hash != (uint)WeaponHash.Unarmed)
                    _blockFireUntil = Math.Max(_blockFireUntil, now + (int)(_currentClass.SwitchMs * _switchMult));
            }

            if (now < _blockFireUntil)
            {
                Game.DisableControlThisFrame(GTA.Control.Attack);
                Game.DisableControlThisFrame(GTA.Control.Attack2);
            }

            if (_currentItem == null || !UsesAmmoDurability(_currentClass)) return;
            float dur = _currentItem.GetFloat("dur", 100f);

            // Súng hỏng hẳn: không bắn được tới khi bảo dưỡng
            if (_durability && dur <= 0f)
            {
                Game.DisableControlThisFrame(GTA.Control.Attack);
                Game.DisableControlThisFrame(GTA.Control.Attack2);
            }

            // Đếm phát bắn bằng số đạn trong băng (chính xác hơn IsShooting với súng tự động)
            Function.Call<bool>(Hash.GET_AMMO_IN_CLIP, player, hash, _clipArg);
            int clip = _clipArg.GetResult<int>();
            int shots = _lastClip >= 0 && clip < _lastClip && player.IsShooting ? _lastClip - clip : 0;
            _lastClip = clip;

            if (shots > 0) OnShots(player, shots, ref dur);

            if (Game.Player.IsAiming && _durability) DrawDurability(dur);
        }

        private void OnShots(Ped player, int shots, ref float dur)
        {
            if (_durability)
            {
                dur = Math.Max(0f, dur - _currentClass.Wear * _wearMult * shots);
                _currentItem.SetFloat("dur", dur);
                _durDirty = true;
            }

            if (_recoil && _recoilMult > 0f)
            {
                float worn = 1f + (100f - dur) / 200f; // súng mòn giật mạnh hơn tới 50%
                float pitch = Function.Call<float>(Hash.GET_GAMEPLAY_CAM_RELATIVE_PITCH);
                Function.Call(Hash.SET_GAMEPLAY_CAM_RELATIVE_PITCH, pitch + _currentClass.Recoil * _recoilMult * worn * shots, 1f);
            }

            if (_jamming && _durability && dur < 60f)
            {
                float chance = dur <= 0f ? 100f : (60f - dur) / 60f * _jamMaxChance * shots;
                if (ModUtil.Rng.NextDouble() * 100.0 < chance) Jam(player);
            }
        }

        private void Jam(Ped player)
        {
            _blockFireUntil = Game.GameTime + 1800;
            Function.Call(Hash.MAKE_PED_RELOAD, player); // thao tác lên đạn lại
            Notification.Show("~r~Ket sung!~s~ Dang xu ly... (bao duong de giam ket)");
        }

        private void DrawDurability(float dur)
        {
            int d = (int)dur;
            if (d != _hudDur)
            {
                _hudDur = d;
                string color = d >= 60 ? "~g~" : d >= 30 ? "~y~" : "~r~";
                _hud.Caption = $"Do ben {color}{d}%~s~  |  Tai {_player.Weight:0.0}/{_player.MaxWeight:0} kg";
            }
            _hud.Draw();
        }

        // ---------------------------------------------------------------- bảo dưỡng

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _maintainKey || !_durability) return;
            Ped player = ModUtil.PlayerPed;
            if (player.IsDead || player.IsInVehicle() || ModUtil.ShouldPause()) return;
            if (_currentItem == null || !UsesAmmoDurability(_currentClass))
            {
                Notification.Show("Cam khau sung can bao duong tren tay.");
                return;
            }
            if (!AtWorkbench(player))
            {
                Notification.Show("~o~Can dung o cop xe hoac o nha~s~ (noi co dung cu) de bao duong.");
                return;
            }
            float dur = _currentItem.GetFloat("dur", 100f);
            if (dur >= 99f) { Notification.Show("Sung con tot, khong can bao duong."); return; }

            int cost = (int)(_currentClass.MaintainCost * (100f - dur) / 100f) + 10;
            if (Game.Player.Money < cost) { Notification.Show($"~r~Can ${cost} de mua vat tu bao duong."); return; }

            // 4 giây thao tác, không bắn/ngắm; bị gián đoạn thì hủy
            int end = Game.GameTime + 4000;
            while (Game.GameTime < end)
            {
                Game.DisableControlThisFrame(GTA.Control.Attack);
                Game.DisableControlThisFrame(GTA.Control.Aim);
                Game.DisableControlThisFrame(GTA.Control.Sprint);
                if (player.IsDead || player.IsRagdoll || player.IsInVehicle() || (uint)player.Weapons.Current.Hash != _currentHash)
                {
                    Notification.Show("Bao duong bi gian doan.");
                    return;
                }
                ModUtil.HelpText($"Dang bao duong vu khi... {(end - Game.GameTime) / 1000f:0.0}s");
                Yield();
            }

            Game.Player.Money -= cost;
            _currentItem.SetFloat("dur", 100f);
            Inventory.Changed(_player);
            _hudDur = -1;
            Notification.Show($"~g~Da bao duong~s~ {Inventory.NameOf(_currentItem.Id)} (-${cost}).");
        }

        private static bool AtWorkbench(Ped player)
        {
            foreach (var h in Trunks.Homes)
                if (h.Pos.DistanceTo(player.Position) < 4f) return true;
            foreach (Vehicle v in SharedScan.Vehicles(6f))
                if (Trunks.HasTrunk(v) && Trunks.TrunkPosition(v).DistanceTo(player.Position) < 2f) return true;
            return false;
        }
    }
}
