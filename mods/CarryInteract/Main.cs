using System;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace CarryInteract
{
    /// <summary>
    /// Mang vác &amp; tương tác:
    ///  - [J] Vác người (sống hoặc xác) lên vai. Gần xe: [J] đặt họ vào ghế xe. Ở chỗ khác: [J] thả xuống.
    ///  - Chĩa súng vào người đi đường: họ giơ tay. [K] cướp ví. [L] bắt quỳ xuống.
    ///  - [Ctrl] Ngồi thụp/đi khom (thay cho chế độ lén lút mặc định).
    /// </summary>
    public class Main : Script
    {
        private const string CarrierDict = "missfinale_c2mcs_1";
        private const string CarrierAnim = "fin_c2_mcs_1_camman";
        private const string CarriedDict = "nm";
        private const string CarriedAnim = "firemans_carry";
        private const string KneelDict = "random@arrests@busted";
        private const string KneelAnim = "idle_a";
        private const string CrouchClipset = "move_ped_crouched";

        private readonly Keys _carryKey, _robKey, _kneelKey, _crouchKey;
        private readonly bool _crouchEnabled;
        private readonly int _walletMin, _walletMax;

        private Ped _carried;
        private bool _carriedWasDead;
        private bool _crouched, _crouchKeyHeld;
        private Ped _victim;           // người đang bị chĩa súng
        private int _robCooldown;

        public Main()
        {
            _carryKey = Settings.GetValue("Keys", "Carry", Keys.J);
            _robKey = Settings.GetValue("Keys", "Rob", Keys.K);
            _kneelKey = Settings.GetValue("Keys", "Kneel", Keys.L);
            _crouchKey = Settings.GetValue("Keys", "Crouch", Keys.ControlKey);
            _crouchEnabled = Settings.GetValue("Crouch", "Enabled", true);
            _walletMin = Settings.GetValue("Rob", "WalletMin", 20);
            _walletMax = Settings.GetValue("Rob", "WalletMax", 400);

            // Cho mod khác (TrunkInventory: cất xác vào cốp) hỏi / nhận người đang vác
            ModBus.RegisterFunc("Carry.Handle", () => _carried != null && _carried.Exists() ? _carried.Handle : 0);
            ModBus.RegisterFunc("Carry.WasDead", () => _carriedWasDead);
            ModBus.RegisterFunc("Carry.Release", ReleaseForOtherMod);
            ModBus.RegisterFunc<int, bool>("Carry.PickUp", PickUpHandle);

            Tick += Perf.Wrap(this, "CarryInteract", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            KeyUp += (s, e) => { if (e.KeyCode == _crouchKey) _crouchKeyHeld = false; };
            Aborted += (s, e) =>
            {
                Drop(false); SetCrouch(false);
                ModBus.UnregisterFunc("Carry.Handle"); ModBus.UnregisterFunc("Carry.WasDead");
                ModBus.UnregisterFunc("Carry.Release"); ModBus.UnregisterFunc("Carry.PickUp");
            };
        }

        private void OnTick(object sender, EventArgs e)
        {
            Ped player = ModUtil.PlayerPed;
            if (player.IsDead || player.IsRagdoll || player.IsInVehicle())
            {
                if (_carried != null) Drop(false);
                if (_crouched) SetCrouch(false);
            }

            if (_crouchEnabled) Game.DisableControlThisFrame(GTA.Control.Duck);
            // Đang khom mà chạy nhanh (Shift) thì tự đứng dậy
            if (_crouched && Game.IsControlPressed(GTA.Control.Sprint)) SetCrouch(false);

            if (_carried != null) TickCarry(player);
            TickIntimidate(player);
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            Ped player = ModUtil.PlayerPed;
            if (player.IsDead || player.IsInVehicle()) return;

            if (e.KeyCode == _carryKey) OnCarryKey(player);
            else if (e.KeyCode == _robKey) Rob(player);
            else if (e.KeyCode == _kneelKey) Kneel();
            else if (_crouchEnabled && e.KeyCode == _crouchKey && _carried == null)
            {
                // Giữ Ctrl thì Windows gửi phím lặp liên tục -> chỉ tính lần bấm đầu, nếu không sẽ bật/tắt loạn
                if (_crouchKeyHeld) return;
                _crouchKeyHeld = true;
                SetCrouch(!_crouched);
            }
        }

        // ------------------------------------------------------------------ vác người

        private void OnCarryKey(Ped player)
        {
            if (_carried != null)
            {
                Vehicle veh = World.GetNearbyVehicles(player, 4f)
                    .Where(v => v.PassengerCapacity > 0)
                    .OrderBy(v => v.Position.DistanceTo(player.Position))
                    .FirstOrDefault();
                if (veh != null && TryPutInVehicle(veh)) return;
                Drop(true);
                return;
            }

            Ped target = World.GetNearbyPeds(player, 2.2f)
                .Where(p => p != null && p.Exists() && !p.IsPlayer && p.IsHuman && !p.IsInVehicle())
                .OrderBy(p => p.Position.DistanceTo(player.Position))
                .FirstOrDefault();
            if (target == null) { ModUtil.HelpText("Khong co ai gan de vac."); return; }

            bool canCarry = target.IsDead || target.IsRagdoll || target.Health < 150 || target == _victim ||
                            ModUtil.IsPlayingAnim(target, KneelDict, KneelAnim) || target.IsInGroup;
            if (!canCarry) { ModUtil.HelpText("Ho van khoe manh va chong cu. Hay de ho bi thuong, quy xuong, hoac la dong doi."); return; }

            PickUp(player, target);
        }

        private void PickUp(Ped player, Ped target)
        {
            if (!ModUtil.RequestAnimDict(CarrierDict) || !ModUtil.RequestAnimDict(CarriedDict)) return;

            _carriedWasDead = target.IsDead;
            if (_carriedWasDead) target.Resurrect(); // xác chết không chơi được animation -> "hồi sinh" tạm, thả ra sẽ chết lại

            target.IsPersistent = true;
            target.BlockPermanentEvents = true;
            target.CanRagdoll = false;
            target.IsInvincible = true;
            target.Task.ClearAllImmediately();
            if (_victim == target) _victim = null;

            Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, target, player, 0, 0.27f, 0.15f, 0.63f, 0.5f, 0.5f, 180f,
                false, false, false, false, 2, false);

            _carried = target;
            if (_crouched) SetCrouch(false);
            PlayCarryAnims(player);
            Notification.Show($"Dang vac {(_carriedWasDead ? "xac" : "nguoi")}.~n~~b~J~s~ gan xe: cho len xe · ~b~J~s~: tha xuong");
        }

        private void PlayCarryAnims(Ped player)
        {
            player.Task.PlayAnimation(CarrierDict, CarrierAnim, 8f, -1, AnimationFlags.Loop | AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
            _carried.Task.PlayAnimation(CarriedDict, CarriedAnim, 8f, -1, AnimationFlags.Loop);
        }

        private int _nextAnimCheck;

        private void TickCarry(Ped player)
        {
            if (_carried == null || !_carried.Exists()) { _carried = null; return; }

            Game.DisableControlThisFrame(GTA.Control.Sprint);
            Game.DisableControlThisFrame(GTA.Control.Jump);
            Game.DisableControlThisFrame(GTA.Control.Attack);
            Game.DisableControlThisFrame(GTA.Control.Aim);
            Game.DisableControlThisFrame(GTA.Control.Enter);

            // Kiểm tra animation mỗi 300ms (chỉ phát lại khi bị ngắt, không ghi đè liên tục)
            if (ModUtil.Every(ref _nextAnimCheck, 300) &&
                (!ModUtil.IsPlayingAnim(player, CarrierDict, CarrierAnim) || !ModUtil.IsPlayingAnim(_carried, CarriedDict, CarriedAnim)))
                PlayCarryAnims(player);
        }

        private bool TryPutInVehicle(Vehicle veh)
        {
            VehicleSeat[] seats = { VehicleSeat.LeftRear, VehicleSeat.RightRear, VehicleSeat.Passenger };
            VehicleSeat seat = seats.FirstOrDefault(s => veh.IsSeatFree(s));
            if (!veh.IsSeatFree(seat)) return false;

            Ped ped = _carried;
            Detach();
            ped.SetIntoVehicle(veh, seat);
            if (_carriedWasDead) ped.Kill();
            Notification.Show("Da dat vao xe.");
            return true;
        }

        /// <summary>Thả người đang vác cho mod khác xử lý (không giết lại xác - mod nhận tự làm). Trả về handle, 0 nếu không vác ai.</summary>
        private int ReleaseForOtherMod()
        {
            if (_carried == null || !_carried.Exists()) { _carried = null; return 0; }
            int handle = _carried.Handle;
            Detach();
            return handle;
        }

        /// <summary>Mod khác nhờ vác một người (vd. lấy xác ra khỏi cốp xe).</summary>
        private bool PickUpHandle(int handle)
        {
            Ped player = ModUtil.PlayerPed;
            if (_carried != null || player.IsDead || player.IsInVehicle()) return false;
            if (!(Entity.FromHandle(handle) is Ped target) || !target.Exists() || target.Position.DistanceTo(player.Position) > 4f) return false;
            PickUp(player, target);
            return _carried == target;
        }

        private void Drop(bool gently)
        {
            if (_carried == null) return;
            Ped ped = _carried;
            Detach();
            if (!ped.Exists()) return;
            if (_carriedWasDead) ped.Kill();
            else if (gently) ped.Task.ClearAll();
        }

        private void Detach()
        {
            Ped ped = _carried;
            _carried = null;
            ModUtil.PlayerPed.Task.ClearAll();
            if (ped == null || !ped.Exists()) return;
            ped.Detach();
            ped.Task.ClearAllImmediately();
            ped.IsInvincible = false;
            ped.CanRagdoll = true;
            ped.BlockPermanentEvents = false;
            ped.MarkAsNoLongerNeeded();
        }

        // ------------------------------------------------------------------ chĩa súng / cướp

        private readonly OutputArgument _aimArg = new OutputArgument(); // dùng lại mỗi frame khi ngắm

        private void TickIntimidate(Ped player)
        {
            if (_carried != null || player.Weapons.Current.Hash == WeaponHash.Unarmed || !Game.Player.IsAiming)
            {
                if (_victim != null && !Game.Player.IsAiming) ReleaseVictim(flee: true);
                return;
            }

            Ped target = Game.Player.TargetedEntity as Ped;
            if (target == null)
            {
                OutputArgument arg = _aimArg;
                if (Function.Call<bool>(Hash.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT, Game.Player, arg))
                    target = arg.GetResult<Entity>() as Ped;
            }
            if (!ModUtil.IsAlive(target) || target.IsPlayer || !target.IsHuman || ModUtil.IsCop(target) || target.IsInVehicle()) return;
            if (target.Position.DistanceTo(player.Position) > 10f) return;

            if (_victim != target)
            {
                ReleaseVictim(flee: false);
                _victim = target;
                _victim.IsPersistent = true;
                _victim.BlockPermanentEvents = true;
                _victim.Task.ClearAll();
                _victim.Task.HandsUp(-1);
                ModUtil.Speak(_victim, "GENERIC_FRIGHTENED_HIGH");
            }
            ModUtil.HelpText($"~b~{_robKey}~s~: cuop vi  ~b~{_kneelKey}~s~: bat quy xuong");
        }

        private void Rob(Ped player)
        {
            if (!ModUtil.IsAlive(_victim) || Game.GameTime < _robCooldown) return;
            _robCooldown = Game.GameTime + 1500;

            Ped victim = _victim;
            ModUtil.Speak(player, "GENERIC_INSULT_HIGH");
            Wait(800);
            if (!ModUtil.IsAlive(victim)) return;

            int cash = ModUtil.Rng.Next(_walletMin, _walletMax + 1);
            Game.Player.Money += cash;
            Notification.Show($"~g~Cuop duoc ${cash}");
            ModBus.ReportCrime("Cuop nguoi di duong", 1, victim.Position, false);

            ReleaseVictim(flee: true);
        }

        private void Kneel()
        {
            if (!ModUtil.IsAlive(_victim) || !ModUtil.RequestAnimDict(KneelDict)) return;
            _victim.Task.ClearAll();
            _victim.Task.PlayAnimation(KneelDict, KneelAnim, 4f, -1, AnimationFlags.Loop);
            ModBus.ReportCrime("De doa bang sung", 1, _victim.Position, false);
            // Người quỳ ở lại chỗ đó (không bỏ chạy) - có thể vác đi
            _victim.MarkAsNoLongerNeeded();
            _victim = null;
        }

        private void ReleaseVictim(bool flee)
        {
            if (_victim == null) return;
            if (_victim.Exists())
            {
                _victim.BlockPermanentEvents = false;
                if (flee && _victim.IsAlive) _victim.Task.ReactAndFlee(ModUtil.PlayerPed);
                _victim.MarkAsNoLongerNeeded();
            }
            _victim = null;
        }

        // ------------------------------------------------------------------ ngồi thụp

        private void SetCrouch(bool on)
        {
            Ped player = ModUtil.PlayerPed;
            _crouched = on;
            if (on)
            {
                Function.Call(Hash.REQUEST_ANIM_SET, CrouchClipset);
                int end = Game.GameTime + 1000;
                while (!Function.Call<bool>(Hash.HAS_ANIM_SET_LOADED, CrouchClipset) && Game.GameTime < end) Yield();
                Function.Call(Hash.SET_PED_MOVEMENT_CLIPSET, player, CrouchClipset, 0.25f);
            }
            else
            {
                Function.Call(Hash.RESET_PED_MOVEMENT_CLIPSET, player, 0.25f);
            }
        }
    }
}
