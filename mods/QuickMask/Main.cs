using System;
using System.IO;
using System.Windows.Forms;
using GTA;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace QuickMask
{
    /// <summary>
    /// Đeo / tháo mặt nạ nhanh:
    ///  - [O] đeo hoặc tháo mặt nạ (có animation, cả khi đang lái xe).
    ///  - [Shift + O] đổi sang mặt nạ khác.
    ///  - Mặt nạ mua ở cửa hàng được tự nhớ làm mặt nạ yêu thích.
    ///  - Kết hợp RealisticWanted: gây án khi đeo mặt nạ -> nhân chứng không tả được mặt (giảm 1 sao,
    ///    không bị nhận diện). Đang bị truy nã mà tháo mặt nạ lúc cảnh sát mất dấu -> tính là đổi diện mạo, dễ cắt đuôi.
    ///  - Đeo mặt nạ nơi công cộng: cảnh sát đứng gần sẽ yêu cầu tháo ra; không nghe là bị truy nã.
    /// </summary>
    public class Main : Script
    {
        private const int MaskComponent = 1;

        private readonly Keys _key;
        private readonly bool _copsSuspicious;
        private readonly int _warnSeconds;
        private readonly ScriptSettings _data;

        private string _character;
        private int _favDrawable, _favTexture;
        private int _nextCheck, _warnedAt, _copCooldownUntil;
        private Ped _warningCop;

        public Main()
        {
            _key = Settings.GetValue("Keys", "ToggleMask", Keys.O);
            _copsSuspicious = Settings.GetValue("Police", "CopsSuspicious", true);
            _warnSeconds = Settings.GetValue("Police", "SecondsToComply", 6);
            _data = ScriptSettings.Load(Path.Combine(BaseDirectory, "QuickMask.data.ini"));

            Tick += GtaMods.Shared.Perf.Wrap(this, "QuickMask", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
        }

        // ------------------------------------------------------------------ dữ liệu

        private static string CharacterKey(Ped p)
        {
            int h = p.Model.Hash;
            if (h == Game.GenerateHash("player_zero")) return "Michael";
            if (h == Game.GenerateHash("player_one")) return "Franklin";
            if (h == Game.GenerateHash("player_two")) return "Trevor";
            return "Other";
        }

        private void EnsureCharacter(Ped player)
        {
            string who = CharacterKey(player);
            if (who == _character) return;
            _character = who;
            _favDrawable = _data.GetValue(who, "Drawable", 0);
            _favTexture = _data.GetValue(who, "Texture", 0);
        }

        private void SaveFavourite(int drawable, int texture)
        {
            _favDrawable = drawable;
            _favTexture = texture;
            _data.SetValue(_character, "Drawable", drawable);
            _data.SetValue(_character, "Texture", texture);
            _data.Save();
        }

        private static int CurrentMask(Ped p) => Function.Call<int>(Hash.GET_PED_DRAWABLE_VARIATION, p, MaskComponent);
        private static int CurrentMaskTexture(Ped p) => Function.Call<int>(Hash.GET_PED_TEXTURE_VARIATION, p, MaskComponent);

        private static bool IsValid(Ped p, int drawable, int texture) =>
            Function.Call<bool>(Hash.IS_PED_COMPONENT_VARIATION_VALID, p, MaskComponent, drawable, texture);

        private static int NextMask(Ped p, int after)
        {
            int count = Function.Call<int>(Hash.GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS, p, MaskComponent);
            for (int i = 1; i <= count; i++)
            {
                int d = (after + i) % count;
                if (d != 0 && IsValid(p, d, 0)) return d;
            }
            return 0;
        }

        // ------------------------------------------------------------------ đeo / tháo

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _key) return;
            Ped player = ModUtil.PlayerPed;
            if (player.IsDead || player.IsRagdoll || player.IsSwimming) return;
            EnsureCharacter(player);

            int current = CurrentMask(player);
            if (e.Shift)
            {
                int next = NextMask(player, current > 0 ? current : _favDrawable);
                if (next == 0) { Notification.Show("~r~Nhan vat nay khong co mat na."); return; }
                PlayMaskAnim(player);
                SetMask(player, next, 0);
                SaveFavourite(next, 0);
                return;
            }

            if (current > 0)
            {
                PlayMaskAnim(player);
                SetMask(player, 0, 0);
                Notification.Show("Da thao mat na.");
                return;
            }

            int drawable = _favDrawable, texture = _favTexture;
            if (drawable <= 0 || !IsValid(player, drawable, texture)) { drawable = NextMask(player, 0); texture = 0; }
            if (drawable == 0) { Notification.Show("~r~Nhan vat nay khong co mat na."); return; }

            PlayMaskAnim(player);
            SetMask(player, drawable, texture);
            SaveFavourite(drawable, texture);
            Notification.Show(ModBus.RealisticWantedInstalled
                ? "Da deo mat na. ~g~Nhan chung se khong ta duoc mat ban."
                : "Da deo mat na.");
        }

        private static void SetMask(Ped p, int drawable, int texture) =>
            Function.Call(Hash.SET_PED_COMPONENT_VARIATION, p, MaskComponent, drawable, texture, 0);

        private void PlayMaskAnim(Ped player)
        {
            string dict = player.IsInVehicle() ? "mp_masks@standard_car@ds@" : "mp_masks@on_foot";
            if (!ModUtil.RequestAnimDict(dict)) return;
            player.Task.PlayAnimation(dict, "put_on_mask", 8f, 900, AnimationFlags.UpperBodyOnly | AnimationFlags.Secondary);
            Wait(550); // đổi mặt nạ đúng lúc tay đưa lên mặt
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            if (Game.GameTime < _nextCheck) return;
            _nextCheck = Game.GameTime + 500;

            Ped player = ModUtil.PlayerPed;
            if (player.IsDead) { _warningCop = null; return; }
            EnsureCharacter(player);

            // Mặt nạ mua ở cửa hàng -> nhớ làm yêu thích
            int current = CurrentMask(player);
            if (current > 0 && (current != _favDrawable || CurrentMaskTexture(player) != _favTexture))
                SaveFavourite(current, CurrentMaskTexture(player));

            if (_copsSuspicious) CheckCops(player, current > 0);
        }

        private void CheckCops(Ped player, bool masked)
        {
            if (!masked || Game.Player.WantedLevel > 0 || ModUtil.IsOnMission())
            {
                if (_warningCop != null && !masked) Notification.Show("~g~Canh sat: \"Tot. Di di.\"");
                _warningCop = null;
                return;
            }

            if (_warningCop == null)
            {
                if (Game.GameTime < _copCooldownUntil) return;
                foreach (Ped cop in World.GetNearbyPeds(player, 15f))
                {
                    if (!ModUtil.IsAlive(cop) || !ModUtil.IsCop(cop) || !ModUtil.CanSee(cop, player)) continue;
                    _warningCop = cop;
                    _warnedAt = Game.GameTime;
                    ModUtil.Speak(cop, "GENERIC_INSULT_MED");
                    Notification.Show($"~b~Canh sat:~s~ \"Nay! Thao mat na ra!\"~n~Bam ~b~{_key}~s~ trong {_warnSeconds} giay.");
                    return;
                }
                return;
            }

            bool copStillHere = ModUtil.IsAlive(_warningCop) && _warningCop.Position.DistanceTo(player.Position) < 30f;
            if (!copStillHere) { _warningCop = null; return; }

            if (Game.GameTime - _warnedAt > _warnSeconds * 1000)
            {
                _warningCop = null;
                _copCooldownUntil = Game.GameTime + 60_000;
                ModBus.ReportCrime("Deo mat na, chong lenh canh sat", 1, player.Position, true);
            }
        }
    }
}
