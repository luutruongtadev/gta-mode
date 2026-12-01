using System;
using System.Collections.Generic;
using System.Globalization;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace Valuables
{
    /// <summary>
    /// Cướp tiệm trang sức Vangelico (Rockford Hills):
    ///  - Vào tiệm, cầm vũ khí, đứng cạnh tủ kính nhấn E: đập kính (động tác + mảnh kính vỡ), trang sức rơi ra trên mặt tủ -> nhặt bằng E.
    ///  - Tủ đầu tiên vỡ: chuông báo động hú, nhân viên và khách ngồi thụp, nhân chứng / camera; 25 giây sau cảnh sát biết (3 sao).
    ///  - Lúc bình thường (không cướp): nói chuyện với nhân viên để BÁN trang sức sạch (tiệm vàng trả 90%).
    ///  - Cướp xong phải chờ 2 ngày trong game tiệm mới nhập hàng lại. Tọa độ tủ kính là ước lượng.
    /// </summary>
    public partial class Main
    {
        private readonly Place _vangelico = new Place { Id = "vangelico", Name = "Tiem trang suc Vangelico", Pos = new Vector3(-622.3f, -231.0f, 38.06f) };

        // Tủ kính (ước lượng theo bố cục trong tiệm)
        private static readonly Vector3[] Cases =
        {
            new Vector3(-626.83f, -235.35f, 37.6f), new Vector3(-625.81f, -234.70f, 37.6f), new Vector3(-626.95f, -233.14f, 37.6f),
            new Vector3(-628.00f, -233.86f, 37.6f), new Vector3(-625.70f, -237.80f, 37.6f), new Vector3(-626.70f, -238.58f, 37.6f),
            new Vector3(-624.55f, -231.06f, 37.6f), new Vector3(-623.13f, -232.94f, 37.6f), new Vector3(-620.29f, -234.44f, 37.6f),
            new Vector3(-619.15f, -233.66f, 37.6f), new Vector3(-617.63f, -230.58f, 37.6f), new Vector3(-618.33f, -229.55f, 37.6f),
            new Vector3(-619.70f, -230.33f, 37.6f), new Vector3(-620.95f, -228.60f, 37.6f), new Vector3(-619.79f, -227.60f, 37.6f),
            new Vector3(-620.42f, -226.60f, 37.6f), new Vector3(-623.94f, -227.18f, 37.6f), new Vector3(-624.91f, -227.87f, 37.6f),
        };

        private readonly bool[] _smashed = new bool[Cases.Length];
        private bool _heistActive, _alarmOn;
        private int _alarmReportAt, _smashAt = -1, _smashCase = -1;
        private long _heistCooldown;
        private Ped _clerk;
        private readonly List<Ped> _shoppers = new List<Ped>();
        private int _nextHeistScan;

        private void InitHeist()
        {
            long.TryParse(SaveManager.Get(Section, "heist", "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out _heistCooldown);
        }

        private bool HeistOpen => GameMinute() >= _heistCooldown;

        private void UpdateHeist(Ped player)
        {
            float dist = _vangelico.Pos.DistanceTo(player.Position);

            // Nhân viên + khách khi bạn tới gần
            if (ModUtil.Every(ref _nextHeistScan, 1000))
            {
                if (dist < 45f && !ModUtil.IsAlive(_clerk) && !_heistActive && Perf.TryReserveSpawn(1))
                {
                    _clerk = ModUtil.SpawnPed("u_f_y_jewelass_01", new Vector3(-623.4f, -229.6f, 38.06f), 120f);
                    if (_clerk != null) { _clerk.IsPersistent = true; _clerk.BlockPermanentEvents = true; _clerk.Task.StartScenario("WORLD_HUMAN_STAND_IMPATIENT", 120f); }
                    if (HeistOpen && Perf.CosmeticAllowed)
                        foreach (Vector3 p in new[] { new Vector3(-626.0f, -236.5f, 38.06f), new Vector3(-619.5f, -231.5f, 38.06f) })
                        {
                            if (!Perf.TryReserveSpawn(1)) break;
                            Ped s = ModUtil.SpawnPed(_shoppers.Count == 0 ? "a_f_y_bevhills_01" : "a_m_y_bevhills_01", p, 0f);
                            if (s == null) continue;
                            s.IsPersistent = true;
                            s.Task.StartScenario("WORLD_HUMAN_WINDOW_SHOP_BROWSE", 0f);
                            _shoppers.Add(s);
                        }
                }
                if (dist > 90f && !_heistActive && (_clerk != null || _shoppers.Count > 0)) CleanupHeistPeds();
            }

            // Đập tủ: rơi trang sức sau khi tay chạm kính
            if (_smashCase >= 0 && Game.GameTime >= _smashAt)
            {
                Vector3 c = Cases[_smashCase];
                SmashEffect(c);
                foreach (string id in ValuableRules.Loot("case", Rng)) Drop(id, c + new Vector3(0, 0, 0.95f), hot: true);
                _smashCase = -1;
            }

            if (_alarmOn && _alarmReportAt > 0 && Game.GameTime >= _alarmReportAt)
            {
                _alarmReportAt = 0;
                ModBus.ReportCrime("Bao dong cuop tiem trang suc", 3, _vangelico.Pos, true);
            }

            // Rời tiệm sau khi cướp: tắt chuông, đóng cửa 2 ngày
            if (_heistActive && dist > 90f) EndHeist();
        }

        private bool HeistInteraction(Ped player)
        {
            if (player.IsInVehicle() || _vangelico.Pos.DistanceTo(player.Position) > 14f) return false;
            bool armed = player.Weapons.Current.Hash != WeaponHash.Unarmed;

            if (armed && HeistOpen && _smashCase < 0)
            {
                int best = -1;
                float bestDist = 1.3f;
                for (int i = 0; i < Cases.Length; i++)
                {
                    if (_smashed[i]) continue;
                    float d = new Vector2(Cases[i].X - player.Position.X, Cases[i].Y - player.Position.Y).Length();
                    if (d < bestDist) { bestDist = d; best = i; }
                }
                if (best >= 0)
                {
                    ModUtil.HelpText("~INPUT_CONTEXT~ Dap tu kinh");
                    if (Game.IsControlJustPressed(GTA.Control.Context)) Smash(player, best);
                    return true;
                }
            }

            if (!_heistActive && ModUtil.IsAlive(_clerk) && _clerk.Position.DistanceTo(player.Position) < 2.5f)
            {
                ModUtil.HelpText(armed ? "Cat vu khi di neu muon ban trang suc." : "~INPUT_CONTEXT~ Ban trang suc cho tiem vang (chi do sach)");
                if (!armed && Game.IsControlJustPressed(GTA.Control.Context)) OpenSell(Buyer.Jeweler, _vangelico.Name, _clerk);
                return true;
            }
            if (!HeistOpen && armed && !_heistActive) { ModUtil.HelpText("Tu kinh trong tron - tiem chua nhap hang lai."); return true; }
            return false;
        }

        private void Smash(Ped player, int i)
        {
            _smashed[i] = true;
            player.Heading = (Cases[i] - player.Position).ToHeading();
            if (ModUtil.RequestAnimDict("missheist_jewel", 500))
                player.Task.PlayAnimation("missheist_jewel", "smash_case", 8f, 1800, AnimationFlags.None);
            _smashCase = i;
            _smashAt = Game.GameTime + 800;
            if (!_heistActive) StartHeist();
        }

        private static void SmashEffect(Vector3 c)
        {
            Function.Call(Hash.REQUEST_NAMED_PTFX_ASSET, "scr_jewelheist");
            if (Function.Call<bool>(Hash.HAS_NAMED_PTFX_ASSET_LOADED, "scr_jewelheist"))
            {
                Function.Call(Hash.USE_PARTICLE_FX_ASSET, "scr_jewelheist");
                Function.Call(Hash.START_PARTICLE_FX_NON_LOOPED_AT_COORD, "scr_jewel_cab_smash", c.X, c.Y, c.Z + 1f, 0f, 0f, 0f, 1f, false, false, false);
            }
            Function.Call(Hash.PLAY_SOUND_FROM_COORD, -1, "Glass_Smash", c.X, c.Y, c.Z + 1f, 0, false, 0, false);
        }

        private void StartHeist()
        {
            _heistActive = true;
            _alarmOn = true;
            Function.Call(Hash.PREPARE_ALARM, "JEWEL_STORE_HEIST_ALARMS");
            Function.Call(Hash.START_ALARM, "JEWEL_STORE_HEIST_ALARMS", false);
            _alarmReportAt = Game.GameTime + 25000;
            if (ModUtil.IsAlive(_clerk)) { _clerk.Task.ClearAll(); _clerk.Task.HandsUp(-1); ModUtil.Speak(_clerk, "GENERIC_FRIGHTENED_HIGH"); }
            foreach (Ped s in _shoppers) if (ModUtil.IsAlive(s)) { s.Task.ClearAll(); s.Task.Cower(-1); }
            ModBus.ReportCrime("Cuop tiem trang suc", 3, _vangelico.Pos, false);
            ModBus.SocialEvent("heist", "Cuop tiem trang suc Vangelico", 4, _vangelico.Pos, !ModUtil.PlayerMasked());
            Notification.Show("~r~Bao dong da keu!~s~ Canh sat se toi sau khoang 25 giay. Dap nhanh, nhat do, chay!");
        }

        private void EndHeist()
        {
            _heistActive = false;
            if (_alarmOn) Function.Call(Hash.STOP_ALARM, "JEWEL_STORE_HEIST_ALARMS", true);
            _alarmOn = false;
            _alarmReportAt = 0;
            for (int i = 0; i < _smashed.Length; i++) _smashed[i] = false;
            _heistCooldown = GameMinute() + 2 * 1440;
            SaveManager.Set(Section, "heist", _heistCooldown.ToString(CultureInfo.InvariantCulture));
            CleanupHeistPeds();
        }

        private void CleanupHeistPeds()
        {
            Release(_clerk);
            _clerk = null;
            foreach (Ped s in _shoppers) Release(s);
            _shoppers.Clear();
        }

        private void CleanupHeist()
        {
            if (_alarmOn) Function.Call(Hash.STOP_ALARM, "JEWEL_STORE_HEIST_ALARMS", true);
            _alarmOn = false;
            CleanupHeistPeds();
        }
    }
}
