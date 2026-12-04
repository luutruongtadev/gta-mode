using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace StoreRobbery
{
    /// <summary>
    /// Cướp cửa hàng thực tế:
    ///  - Chĩa súng vào thu ngân để bắt đầu. Phải giữ súng chĩa vào họ để họ tiếp tục bỏ tiền vào túi.
    ///  - Lơ là quá lâu: thu ngân có thể bấm chuông báo động hoặc rút shotgun dưới quầy.
    ///  - Có tỉ lệ thu ngân đã bấm "báo động im lặng" ngay từ đầu -> cảnh sát tới sau vài chục giây.
    ///  - Khách trong tiệm sợ hãi, ngồi thụp xuống; họ là nhân chứng (nếu cài RealisticWanted).
    ///  - Mỗi cửa hàng phải chờ một thời gian mới cướp lại được.
    /// </summary>
    public class Main : Script
    {
        private enum Phase { None, Robbing, Done }

        private sealed class Store
        {
            public string Name;
            public Vector3 Counter;
            public int MinCash, MaxCash;
            public int CooldownUntil;
        }

        private static readonly string[] ClerkModels = { "mp_m_shopkeep_01", "s_m_m_linecook", "s_f_y_shop_low", "s_f_y_shop_mid" };

        // Vị trí quầy thu ngân (xấp xỉ) của các cửa hàng 24/7, LTD, Rob's Liquor
        private readonly List<Store> _stores = new List<Store>
        {
            S("24/7 Strawberry", 24.4f, -1345.6f, 29.5f), S("24/7 Banham Canyon", -3040.7f, 583.9f, 7.9f),
            S("24/7 Chumash", -3243.9f, 999.9f, 12.8f), S("24/7 Paleto", 1728.6f, 6417.1f, 35.0f),
            S("24/7 Grapeseed", 1697.2f, 4923.4f, 42.1f), S("24/7 Senora Fwy", 2678.0f, 3279.4f, 55.2f),
            S("24/7 Harmony", 549.0f, 2671.4f, 42.2f), S("24/7 Sandy Shores", 1959.9f, 3740.0f, 32.3f),
            S("24/7 Vinewood", 372.8f, 328.1f, 103.6f), S("24/7 Tataviam", 2557.2f, 380.8f, 108.6f),
            S("LTD Davis", -47.5f, -1758.7f, 29.4f), S("LTD Mirror Park", 1164.9f, -323.6f, 69.2f),
            S("LTD Little Seoul", -706.1f, -913.5f, 19.2f), S("LTD Richman Glen", -1820.0f, 794.2f, 138.1f),
            S("Rob's Liquor El Rancho", 1134.2f, -982.5f, 46.4f, 600, 1800), S("Rob's Liquor Vespucci", -1222.0f, -908.3f, 12.3f, 600, 1800),
            S("Rob's Liquor Morningwood", -1486.2f, -378.0f, 40.2f, 600, 1800), S("Rob's Liquor Chumash", -2966.4f, 391.6f, 15.0f, 600, 1800),
            S("Rob's Liquor Route 68", 1165.9f, 2710.8f, 38.2f, 600, 1800),
        };

        private static Store S(string name, float x, float y, float z, int min = 1000, int max = 3500) =>
            new Store { Name = name, Counter = new Vector3(x, y, z), MinCash = min, MaxCash = max };

        private const string HoldupDict = "mp_am_hold_up";
        private const string HoldupAnim = "holdup_victim_20s";

        private readonly int _robTimeMs, _cooldownMs, _nerveTimeMs, _silentAlarmChance, _fightBackChance;

        private Phase _phase;
        private Store _store;
        private Ped _clerk;
        private int _progressMs, _lastTick, _notAimingSince, _silentAlarmAt;
        private static readonly Color RobColor = Color.FromArgb(255, 90, 210, 120);
        private bool _alarmed;
        private readonly List<Ped> _customers = new List<Ped>();
        private readonly TextElement _hud;

        public Main()
        {
            _robTimeMs = Settings.GetValue("Robbery", "RobTimeSeconds", 20) * 1000;
            _cooldownMs = Settings.GetValue("Robbery", "StoreCooldownMinutes", 15) * 60_000;
            _nerveTimeMs = Settings.GetValue("Robbery", "NerveTimeMs", 2500);
            _silentAlarmChance = Settings.GetValue("Robbery", "SilentAlarmChance", 25);
            _fightBackChance = Settings.GetValue("Robbery", "FightBackChance", 30);

            _hud = new TextElement("", new PointF(GTA.UI.Screen.Width / 2f, GTA.UI.Screen.Height - 120f), 0.45f,
                Color.White, GTA.UI.Font.ChaletLondon, Alignment.Center) { Shadow = true, Outline = true };

            Tick += Perf.Wrap(this, "StoreRobbery", OnTick);
            Aborted += (s, e) => Release();
        }

        private void OnTick(object sender, EventArgs e)
        {
            int now = Game.GameTime;
            int dt = _lastTick == 0 ? 0 : Math.Min(100, now - _lastTick);
            _lastTick = now;

            Ped player = ModUtil.PlayerPed;
            if (player.IsDead) { Release(); return; }

            switch (_phase)
            {
                case Phase.None:
                    // Chỉ xét cướp khi đang ở gần một cửa hàng (kiểm tra mỗi 500ms) -> ngoài phố gần như 0 chi phí
                    if (ModUtil.Every(ref _nextStoreCheck, 500)) _nearStore = NearestStore(player.Position, 40f);
                    if (_nearStore != null && !ModUtil.ShouldPause()) TryStart(player);
                    break;
                case Phase.Robbing: UpdateRobbery(player, dt); break;
            }
        }

        // ------------------------------------------------------------------ bắt đầu

        private readonly OutputArgument _aimArg = new OutputArgument();

        private Ped AimTarget()
        {
            Entity e = Game.Player.TargetedEntity;
            if (e is Ped p1) return p1;
            OutputArgument arg = _aimArg;
            if (Function.Call<bool>(Hash.GET_ENTITY_PLAYER_IS_FREE_AIMING_AT, Game.Player, arg))
            {
                Entity free = arg.GetResult<Entity>();
                if (free is Ped p2) return p2;
            }
            return null;
        }

        private static readonly int[] ClerkHashes = ClerkModels.Select(Game.GenerateHash).ToArray();
        private Store _nearStore;
        private int _nextStoreCheck;

        private Store NearestStore(Vector3 pos, float maxDist)
        {
            Store best = null;
            float bestD = maxDist;
            for (int i = 0; i < _stores.Count; i++)
            {
                float d = _stores[i].Counter.DistanceTo(pos);
                if (d < bestD) { bestD = d; best = _stores[i]; }
            }
            return best;
        }

        private void TryStart(Ped player)
        {
            if (player.IsInVehicle() || player.Weapons.Current.Hash == WeaponHash.Unarmed) return;
            if (!Game.Player.IsAiming) return;

            Ped target = AimTarget();
            if (!ModUtil.IsAlive(target) || target.IsPlayer) return;
            if (target.Position.DistanceTo(player.Position) > 10f) return;

            Store store = _nearStore;
            bool nearCounter = store.Counter.DistanceTo(target.Position) < 6f;
            bool clerkModel = Array.IndexOf(ClerkHashes, target.Model.Hash) >= 0;
            if (!nearCounter && !(clerkModel && store.Counter.DistanceTo(target.Position) < 25f)) return;

            // Cửa hàng của chính người chơi (mod Business) -> không cướp
            if (ModBus.IsOwnedBusinessAt(store.Counter))
            {
                ModUtil.HelpText("Day la cua hang cua ban. Thu ngan dang chao ong chu.");
                return;
            }

            if (Game.GameTime < store.CooldownUntil)
            {
                ModUtil.HelpText("Cua hang nay vua bi cuop, ket sat dang trong.");
                return;
            }

            Begin(store, target, player);
        }

        private void Begin(Store store, Ped clerk, Ped player)
        {
            _phase = Phase.Robbing;
            _store = store;
            _clerk = clerk;
            _progressMs = 0;
            _notAimingSince = 0;
            _alarmed = false;
            _silentAlarmAt = ModUtil.Rng.Next(100) < _silentAlarmChance ? Game.GameTime + ModUtil.Rng.Next(3000, 8000) : 0;

            clerk.IsPersistent = true;
            clerk.BlockPermanentEvents = true;
            clerk.Task.ClearAllImmediately();
            clerk.Task.TurnTo(player);
            ModUtil.Speak(clerk, "GENERIC_FRIGHTENED_HIGH");
            PlayClerkAnim();

            // Khách trong tiệm
            _customers.Clear();
            foreach (Ped p in World.GetNearbyPeds(player, 15f))
            {
                if (!ModUtil.IsAlive(p) || p == clerk || p == player || !p.IsHuman) continue;
                p.IsPersistent = true;
                p.Task.ClearAll();
                p.Task.Cower(-1);
                _customers.Add(p);
            }

            // Hành vi cướp bị nhìn thấy -> nhân chứng (RealisticWanted)
            ModBus.ReportCrime("Cuop cua hang", 2, store.Counter, false);
            Notification.Show($"~r~Dang cuop~s~ {store.Name}~n~Giu sung chia vao thu ngan!");
            ModBus.SocialEvent("robbery", "Cuop " + store.Name, 2, store.Counter, !ModUtil.PlayerMasked());
        }

        private void PlayClerkAnim()
        {
            if (ModUtil.RequestAnimDict(HoldupDict))
                _clerk.Task.PlayAnimation(HoldupDict, HoldupAnim, 4f, -1, AnimationFlags.StayInEndFrame);
            else
                _clerk.Task.HandsUp(-1);
        }

        // ------------------------------------------------------------------ trong lúc cướp

        private void UpdateRobbery(Ped player, int dt)
        {
            if (!ModUtil.IsAlive(_clerk))
            {
                Notification.Show("~r~Thu ngan da chet~s~ - khong ai mo ket cho ban.");
                Finish(false);
                return;
            }
            if (player.Position.DistanceTo(_store.Counter) > 30f)
            {
                Notification.Show("~o~Bo chay giua chung~s~ - khong lay duoc gi.");
                Finish(false);
                return;
            }

            int now = Game.GameTime;

            if (_silentAlarmAt > 0 && now >= _silentAlarmAt && !_alarmed)
            {
                _alarmed = true;
                ModBus.ReportCrime("Bao dong cuop cua hang", 2, _store.Counter, true);
            }

            bool aiming = Game.Player.IsAiming && player.Position.DistanceTo(_clerk.Position) < 12f &&
                          (AimTarget() == _clerk || ModUtil.CanSee(player, _clerk));

            if (aiming)
            {
                _notAimingSince = 0;
                _progressMs += dt;
                if (!ModUtil.IsPlayingAnim(_clerk, HoldupDict, HoldupAnim) && _progressMs < _robTimeMs) PlayClerkAnim();
            }
            else
            {
                if (_notAimingSince == 0) _notAimingSince = now;
                else if (now - _notAimingSince > _nerveTimeMs)
                {
                    ClerkReacts(player);
                    return;
                }
            }

            if (aiming) ProgressUI.Bar("THU NGAN DANG BO TIEN VAO TUI", _progressMs / (float)_robTimeMs, RobColor);
            else
            {
                _hud.Caption = "~o~Chia sung vao thu ngan!~s~ Ho dang lien tuc lien nhin ban...";
                _hud.Draw();
            }

            if (_progressMs >= _robTimeMs) Payout(player);
        }

        private void ClerkReacts(Ped player)
        {
            int roll = ModUtil.Rng.Next(100);
            if (roll < _fightBackChance)
            {
                _clerk.Task.ClearAllImmediately();
                _clerk.Weapons.Give(WeaponHash.PumpShotgun, 30, true, true);
                _clerk.BlockPermanentEvents = false;
                _clerk.Task.FightAgainst(player);
                ModUtil.Speak(_clerk, "GENERIC_INSULT_HIGH");
                Notification.Show("~r~Thu ngan rut shotgun duoi quay!");
            }
            else
            {
                _clerk.Task.ClearAll();
                _clerk.Task.Cower(-1);
                Notification.Show("~r~Thu ngan da bam chuong bao dong!");
                if (!_alarmed) ModBus.ReportCrime("Bao dong cuop cua hang", 2, _store.Counter, true);
                _alarmed = true;
            }
            Finish(false, keepClerkTask: true);
        }

        private void Payout(Ped player)
        {
            int cash = ModUtil.Rng.Next(_store.MinCash, _store.MaxCash + 1);
            Game.Player.Money += cash;
            Notification.Show($"~g~Lay duoc ${cash:N0}~s~ tu {_store.Name}.~n~Mau roi khoi day!");

            _clerk.Task.ClearAll();
            _clerk.Task.Cower(-1);
            Finish(true);
        }

        private void Finish(bool success, bool keepClerkTask = false)
        {
            if (_store != null && success) _store.CooldownUntil = Game.GameTime + _cooldownMs;
            if (_store != null && !success) _store.CooldownUntil = Game.GameTime + _cooldownMs / 3;
            Release(keepClerkTask);
        }

        private void Release(bool keepClerkTask = true)
        {
            if (_clerk != null && _clerk.Exists())
            {
                _clerk.BlockPermanentEvents = false;
                if (!keepClerkTask) _clerk.Task.ClearAll();
                _clerk.MarkAsNoLongerNeeded();
            }
            foreach (Ped p in _customers)
            {
                if (p == null || !p.Exists()) continue;
                if (p.IsAlive) p.Task.ReactAndFlee(ModUtil.PlayerPed);
                p.MarkAsNoLongerNeeded();
            }
            _customers.Clear();
            _clerk = null;
            _store = null;
            _phase = Phase.None;
        }
    }
}
