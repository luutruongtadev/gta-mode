using System;
using System.Collections.Generic;
using System.Text;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace RealisticWanted
{
    /// <summary>
    /// Hồ sơ truy nã dài hạn (tính toán thuần trong Profile.cs):
    ///  - Thoát truy nã -> vùng đỏ trên bản đồ + sao đỏ sẫm + mô tả. Hết hạn sau 1-10 ngày trong game.
    ///  - Trong vùng đỏ, cảnh sát nhìn thấy bạn -> mức nghi ngờ tăng (nhanh nếu còn cùng đồ / xe / súng).
    ///    Đầy -> truy nã lại với số sao cũ, hồ sơ cập nhật mô tả mới.
    ///  - Camera an ninh: gây án gần camera (hoặc cướp cửa hàng / ngân hàng) -> 45-90 giây sau cảnh sát
    ///    xem băng và có mô tả của bạn, kể cả khi không ai gọi 911.
    ///  - Mỗi nhân vật một hồ sơ riêng, lưu trong GtaMods.save.ini.
    ///  - 6 sao: đang 5 sao mà còn giết thêm cảnh sát -> quân đội vào cuộc.
    /// </summary>
    public partial class Main
    {
        private const string SaveSection = "RealisticWanted";

        private static readonly string[] CctvModelNames =
        {
            "prop_cctv_cam_01a", "prop_cctv_cam_01b", "prop_cctv_cam_02a", "prop_cctv_cam_03a", "prop_cctv_cam_04a",
            "prop_cctv_cam_04b", "prop_cctv_cam_04c", "prop_cctv_cam_05a", "prop_cctv_cam_06a", "prop_cctv_cam_07a",
            "prop_cctv_pole_01a", "prop_cctv_pole_02", "prop_cctv_pole_03", "prop_cctv_pole_04", "p_cctv_s",
        };
        private Model[] _cctvModels;

        // Cấu hình
        private bool _profileOn, _showZone, _cctvOn, _sixStarOn;
        private float _suspicionScale;
        private int _cctvMinMs, _cctvMaxMs, _sixStarKills, _maxSquads, _squadIntervalMs;

        // Hồ sơ của nhân vật hiện tại
        private string _character;
        private WantedProfile _profile;
        private Blip _zoneBlip;
        private float _suspicion;
        private int _nextProfileCheck, _nextLookRefresh, _nextExpiryCheck, _lastSuspicionTick, _nextWantedTrack, _nextFootageCheck;
        private CurrentLook _look;
        private int _peakStars;
        private Vector3 _lastSeen;
        private bool _suspicionWarned;

        // Camera an ninh: băng đang được xem lại
        private sealed class Footage { public int Due; public WantedProfile Data; public string Where; }
        private readonly List<Footage> _footage = new List<Footage>();
        private int _lastCctvCrime;

        // 6 sao
        private bool _sixStar;
        private int _copKillsAt5, _nextSquad, _armyGroup;
        private readonly List<Entity> _army = new List<Entity>();

        private void InitProfile()
        {
            _profileOn = Settings.GetValue("Profile", "Enabled", true);
            _showZone = Settings.GetValue("Profile", "ShowZone", true);
            ProfileRules.DurationScale = Math.Max(0.1f, Settings.GetValue("Profile", "DurationScale", 1f));
            ProfileRules.ZoneScale = Math.Max(0.2f, Settings.GetValue("Profile", "ZoneScale", 1f));
            _suspicionScale = Math.Max(0.1f, Settings.GetValue("Profile", "SuspicionSpeed", 1f));

            _cctvOn = Settings.GetValue("Cctv", "Enabled", true);
            _cctvMinMs = Settings.GetValue("Cctv", "ReviewSecondsMin", 45) * 1000;
            _cctvMaxMs = Math.Max(_cctvMinMs + 1000, Settings.GetValue("Cctv", "ReviewSecondsMax", 90) * 1000);

            _sixStarOn = Settings.GetValue("SixStar", "Enabled", true);
            _sixStarKills = Math.Max(1, Settings.GetValue("SixStar", "CopKillsAtFiveStars", 4));
            _maxSquads = Math.Max(0, Math.Min(3, Settings.GetValue("SixStar", "MaxArmySquads", 2)));
            _squadIntervalMs = Math.Max(20, Settings.GetValue("SixStar", "SquadIntervalSeconds", 60)) * 1000;

            _cctvModels = new Model[CctvModelNames.Length];
            for (int i = 0; i < CctvModelNames.Length; i++) _cctvModels[i] = new Model(CctvModelNames[i]);
        }

        private bool ProfileActive => _profileOn && _profile != null && !_profile.IsEmpty;

        private static long GameMinute() => (long)(World.CurrentDate - new DateTime(2000, 1, 1)).TotalMinutes;

        // ------------------------------------------------------------------ nhân vật / lưu

        private void EnsureCharacter()
        {
            string who = Character.Current;
            if (who == _character) return;

            // Đổi nhân vật khi đang bị truy nã: nhân vật cũ giữ hồ sơ, nhân vật mới không mang sao
            if (_character != null && _state == State.Wanted)
            {
                ProfileOnEscaped(false, quiet: true);
                Game.Player.WantedLevel = 0;
                ResetAll();
            }
            SaveProfile();
            _character = who;
            _profile = ProfileCodec.Parse(SaveManager.Get(SaveSection, who, ""));
            _suspicion = 0f;
            _footage.Clear();
            RefreshZone();
        }

        private void SaveProfile()
        {
            if (_character == null) return;
            SaveManager.Set(SaveSection, _character, _profile == null ? "" : ProfileCodec.Serialize(_profile));
        }

        private void ClearProfile()
        {
            if (_profile == null) return;
            _profile = null;
            _suspicion = 0f;
            HideZone();
            SaveProfile();
        }

        // ------------------------------------------------------------------ chụp đặc điểm hiện tại

        private CurrentLook CaptureLook(Ped player)
        {
            var look = new CurrentLook { Masked = Appearance.IsMasked(player), Outfit = Appearance.OutfitKey(player) };
            Vehicle v = player.CurrentVehicle;
            if (v != null && v.Exists())
            {
                look.VehicleModel = v.Model.Hash;
                look.Plate = v.Mods.LicensePlate;
                look.WithPassenger = v.PassengerCount > 0 || (v.Driver != null && v.Driver != player);
            }
            WeaponHash w = player.Weapons.Current.Hash;
            look.Weapon = w == WeaponHash.Unarmed ? 0 : (int)w;
            return look;
        }

        /// <summary>Hồ sơ mới từ những gì người chứng kiến / camera thấy lúc này.</summary>
        private WantedProfile Snapshot(Ped player, Vector3 pos, int stars, bool faceSeen, bool cctv)
        {
            CurrentLook look = CaptureLook(player);
            var p = new WantedProfile
            {
                Stars = stars, X = pos.X, Y = pos.Y, Z = pos.Z,
                FaceKnown = faceSeen && !look.Masked,
                Outfit = look.Outfit,
                Accomplice = look.WithPassenger,
                Cctv = cctv,
            };
            Vehicle v = player.CurrentVehicle;
            if (v != null && v.Exists())
            {
                p.VehicleModel = look.VehicleModel;
                p.Plate = look.Plate ?? "";
                p.VehicleText = v.LocalizedName;
            }
            if (look.Weapon != 0)
            {
                p.Weapon = look.Weapon;
                p.WeaponText = WeaponName(player);
            }
            return p;
        }

        private static string WeaponName(Ped player)
        {
            try { return player.Weapons.Current.LocalizedName; } catch { return "vu khi"; }
        }

        // ------------------------------------------------------------------ sự kiện truy nã

        private void ProfileOnReported(Vector3 pos, int stars, bool faceSeen)
        {
            if (!_profileOn) return;
            Ped player = Game.Player.Character;
            WantedProfile fresh = Snapshot(player, pos, stars, faceSeen, false);
            long now = GameMinute();
            if (_profile == null || ProfileRules.Expired(_profile, now)) { _profile = fresh; _profile.ExpireMinute = now + ProfileRules.DurationMinutes(stars); }
            else ProfileRules.Merge(_profile, fresh, now);
            _peakStars = Math.Max(_peakStars, stars);
            _lastSeen = pos;
            _copKillsAt5 = 0;
            SaveProfile();
        }

        /// <summary>Đang bị truy nã: ghi lại nơi bị thấy cuối, sao cao nhất, xe / súng / đồng phạm cảnh sát thấy.</summary>
        private void TickProfileWanted(Ped player)
        {
            int stars = Game.Player.WantedLevel;
            if (stars > _peakStars) _peakStars = stars;
            if (_sixStarOn) TickSixStar(player);
            if (_footage.Count > 0 && ModUtil.Every(ref _nextFootageCheck, 1000)) CheckFootage(player);
            if (!ModUtil.Every(ref _nextWantedTrack, 1000) || !_profileOn) return;

            if (!Util.StarsGreyedOut())
            {
                _lastSeen = player.Position;
                if (_profile != null)
                {
                    // Cảnh sát đang bám theo: cập nhật xe, súng, đồng phạm họ thấy
                    WantedProfile seen = Snapshot(player, _lastSeen, stars, false, false);
                    if (seen.VehicleModel != 0) { _profile.VehicleModel = seen.VehicleModel; _profile.Plate = seen.Plate; _profile.VehicleText = seen.VehicleText; }
                    if (seen.Weapon != 0 && player.IsShooting) { _profile.Weapon = seen.Weapon; _profile.WeaponText = seen.WeaponText; }
                    if (seen.Accomplice) _profile.Accomplice = true;
                }
            }
        }

        /// <summary>Thoát truy nã (cắt đuôi / ngụy trang / chết / đổi nhân vật): chốt hồ sơ, hiện vùng đỏ.</summary>
        private void ProfileOnEscaped(bool disguised, bool quiet)
        {
            int peak = _sixStar ? 6 : Math.Max(_peakStars, 1);
            ExitSixStar();
            _peakStars = 0;
            if (!_profileOn) return;

            long now = GameMinute();
            if (_profile == null) _profile = new WantedProfile();
            _profile.Stars = Math.Max(_profile.IsEmpty ? 0 : _profile.Stars, peak);
            Vector3 c = _lastSeen != Vector3.Zero ? _lastSeen : Game.Player.Character.Position;
            _profile.X = c.X; _profile.Y = c.Y; _profile.Z = c.Z;
            _profile.ExpireMinute = Math.Max(_profile.ExpireMinute, now + ProfileRules.DurationMinutes(_profile.Stars));
            _suspicion = 0f;
            _lastSeen = Vector3.Zero;
            SaveProfile();
            RefreshZone();

            if (!quiet || disguised)
                Notification.Show($"Da thoat truy na, nhung ~r~canh sat van giu ho so~s~ ({ProfileRules.FormatLeft(_profile.ExpireMinute - now)} trong game).~n~" +
                                  "Tranh ~r~vung do~s~ tren ban do. Doi do, doi xe, deo mat na de it bi nhan ra.");
        }

        // ------------------------------------------------------------------ đang "sạch": vùng đỏ & mức nghi ngờ

        private void TickProfileClean(Ped player)
        {
            if (_footage.Count > 0 && ModUtil.Every(ref _nextFootageCheck, 1000)) CheckFootage(player);
            if (!ProfileActive) return;

            if (ModUtil.Every(ref _nextExpiryCheck, 2000))
            {
                long now = GameMinute();
                if (ProfileRules.Expired(_profile, now))
                {
                    ClearProfile();
                    Notification.Show("~g~Ho so truy na cua ban da het han.~s~ Canh sat khong con tim ban.");
                    return;
                }
            }
            if (_zoneBlip == null) RefreshZone();

            if (!ModUtil.Every(ref _nextProfileCheck, 250)) return;
            int nowMs = Game.GameTime;
            float dt = _lastSuspicionTick == 0 ? 0.25f : Math.Min(1f, (nowMs - _lastSuspicionTick) / 1000f);
            _lastSuspicionTick = nowMs;

            if (nowMs >= _nextLookRefresh) { _nextLookRefresh = nowMs + 1000; _look = CaptureLook(player); }

            bool inZone = ProfileRules.InZone(_profile, player.Position.X, player.Position.Y);
            bool inVehicle = player.IsInVehicle();
            float best = 0f;
            bool vehicleOnly = !inZone && ProfileRules.VehicleMatches(_profile, _look) && inVehicle;
            if (inZone || vehicleOnly)
            {
                // Tai tiếng trên mạng xã hội (mod Social) -> nhận ra từ xa hơn (tới gấp đôi)
                float infamy = 1f + Math.Max(0, Math.Min(100, ModBus.Infamy)) / 100f;
                foreach (Ped cop in SharedScan.Peds(ProfileRules.VehicleRange * infamy))
                {
                    if (cop == null || !cop.Exists() || cop.IsDead || !Util.IsCop(cop)) continue;
                    if (!Util.CanSee(cop, player)) continue;
                    float dist = cop.Position.DistanceTo(player.Position) / infamy;
                    float rate = vehicleOnly
                        ? (dist <= ProfileRules.VehicleRange ? ProfileRules.VehicleRate * 0.5f : 0f) // ngoài vùng: chỉ biển số xe bị truy tìm
                        : ProfileRules.SuspicionRate(_profile, _look, dist, inVehicle);
                    if (rate > best) best = rate;
                }
            }

            if (best > 0f && !_suspicionWarned)
            {
                _suspicionWarned = true;
                Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Beep_Red", "DLC_HEIST_HACKING_SNAKE_SOUNDS", true);
            }
            if (_suspicion <= 0f) _suspicionWarned = false;

            if (ProfileRules.StepSuspicion(ref _suspicion, best * _suspicionScale, dt)) Reacquire(player);
        }

        private void Reacquire(Ped player)
        {
            int stars = Math.Min(5, _profile.Stars);
            _suspicion = 0f;
            Notification.Show("~r~Canh sat da nhan ra ban!~s~ Ho so truy na duoc kich hoat lai.");
            _description = Appearance.Capture(player);
            _disguisedSince = 0;
            _peakStars = _profile.Stars;
            StartWanted(stars, player.Position);
            if (_profile.Stars >= 6 && _sixStarOn) EnterSixStar();
            // Cập nhật mô tả mới (đồ / xe đang dùng)
            ProfileRules.Merge(_profile, Snapshot(player, player.Position, _profile.Stars, true, false), GameMinute());
            SaveProfile();
        }

        // ------------------------------------------------------------------ camera an ninh

        private void OnAnyCrime(CrimeType type, Vector3 pos)
        {
            if (_passthrough) return;
            if (type == CrimeType.CopKilled && _state == State.Wanted && Game.Player.WantedLevel >= 5) _copKillsAt5++;
            CctvOnCrime(CrimeInfo.Name(type), pos, CrimeInfo.Stars(type));
        }

        private void CctvOnCrime(string reason, Vector3 pos, int stars)
        {
            if (!_cctvOn || !_profileOn) return;
            if (Game.GameTime - _lastCctvCrime < 10000 || _footage.Count >= 3) return; // một vụ chỉ xem băng một lần
            Ped player = Game.Player.Character;

            bool knownCamera = reason != null && (reason.IndexOf("cua hang", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                  reason.IndexOf("ngan hang", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                  reason.IndexOf("trang suc", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                  reason.IndexOf("dot nhap", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                  reason.IndexOf("cam do", StringComparison.OrdinalIgnoreCase) >= 0);
            bool seen = knownCamera;
            if (!seen)
                foreach (Prop cam in World.GetNearbyProps(pos, 30f, _cctvModels))
                    if (cam != null && cam.Exists() && Util.HasLineOfSight(cam, player)) { seen = true; break; }
            if (!seen) return;

            _lastCctvCrime = Game.GameTime;
            _footage.Add(new Footage
            {
                Due = Game.GameTime + ModUtil.Rng.Next(_cctvMinMs, _cctvMaxMs),
                Data = Snapshot(player, pos, Math.Max(1, Math.Min(5, stars)), true, true),
                Where = World.GetZoneLocalizedName(pos),
            });
        }

        private void CheckFootage(Ped player)
        {
            for (int i = _footage.Count - 1; i >= 0; i--)
            {
                Footage f = _footage[i];
                if (Game.GameTime < f.Due) continue;
                _footage.RemoveAt(i);

                long now = GameMinute();
                if (_profile == null || ProfileRules.Expired(_profile, now))
                {
                    _profile = f.Data;
                    _profile.ExpireMinute = now + ProfileRules.DurationMinutes(_profile.Stars);
                }
                else ProfileRules.Merge(_profile, f.Data, now);
                SaveProfile();
                if (_state == State.Clean) RefreshZone();

                Notification.Show($"~r~Camera an ninh~s~ o {f.Where} da ghi hinh ban.~n~" +
                                  (f.Data.FaceKnown ? "Canh sat ~r~da thay ro mat~s~." : "Ban deo mat na - chi thay trang phuc.") +
                                  (f.Data.VehicleModel != 0 ? $" Xe {f.Data.VehicleText} [{f.Data.Plate.Trim()}]." : ""));
            }
        }

        // ------------------------------------------------------------------ 6 sao

        private void TickSixStar(Ped player)
        {
            if (!_sixStar)
            {
                if (Game.Player.WantedLevel >= 5 && _copKillsAt5 >= _sixStarKills) EnterSixStar();
                return;
            }
            if (Game.Player.WantedLevel < 5) Game.Player.WantedLevel = 5;

            // Dọn lính đã chết / ở quá xa
            for (int i = _army.Count - 1; i >= 0; i--)
            {
                Entity e = _army[i];
                if (e == null || !e.Exists() || e.IsDead || e.Position.DistanceTo(player.Position) > 500f)
                {
                    if (e != null && e.Exists()) e.MarkAsNoLongerNeeded();
                    _army.RemoveAt(i);
                }
            }
            Perf.SetSpawned("RealisticWanted", CountArmyPeds());

            if (Game.GameTime < _nextSquad || _maxSquads == 0) return;
            _nextSquad = Game.GameTime + Perf.Interval(_squadIntervalMs);
            if (_army.Count >= _maxSquads * 4 || !Perf.TryReserveSpawn(3)) return;
            SpawnSquad(player);
        }

        private int CountArmyPeds()
        {
            int n = 0;
            foreach (Entity e in _army) if (e is Ped) n++;
            return n;
        }

        private void EnterSixStar()
        {
            if (_sixStar) return;
            _sixStar = true;
            _peakStars = 6;
            _nextSquad = Game.GameTime + 5000;
            if (_armyGroup == 0) _armyGroup = Function.Call<int>(Hash.GET_HASH_KEY, "ARMY");
            int playerGroup = Game.Player.Character.RelationshipGroup.Hash;
            Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, 5, _armyGroup, playerGroup);
            Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, 5, playerGroup, _armyGroup);
            Function.Call(Hash.SET_DISPATCH_TIME_BETWEEN_SPAWN_ATTEMPTS_MULTIPLIER, 0.5f);
            Notification.Show("~r~6 SAO!~s~ Ban da giet qua nhieu canh sat. ~r~Quan doi~s~ duoc dieu toi.");
            ModBus.SocialEvent("crime", "Quan doi truy duoi toi pham nguy hiem", 5, Game.Player.Character.Position, !Appearance.IsMasked(Game.Player.Character));
        }

        private void ExitSixStar()
        {
            _copKillsAt5 = 0;
            if (!_sixStar && _army.Count == 0) return;
            _sixStar = false;
            foreach (Entity e in _army) if (e != null && e.Exists()) e.MarkAsNoLongerNeeded();
            _army.Clear();
            Perf.SetSpawned("RealisticWanted", 0);
            if (_armyGroup != 0)
            {
                int playerGroup = Game.Player.Character.RelationshipGroup.Hash;
                Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, 3, _armyGroup, playerGroup);
                Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, 3, playerGroup, _armyGroup);
            }
            Function.Call(Hash.SET_DISPATCH_TIME_BETWEEN_SPAWN_ATTEMPTS_MULTIPLIER, 1f);
        }

        private void SpawnSquad(Ped player)
        {
            Vector3 around = ModUtil.RandomGroundPoint(player.Position, 140f, 200f);
            if (around == Vector3.Zero || !ModUtil.TryGetRoadNode(around, out Vector3 node, out float heading)) return;
            if (node.DistanceTo(player.Position) < 80f) return; // không spawn ngay trước mặt

            Vehicle v = ModUtil.SpawnVehicle("crusader", node, heading);
            if (v == null) return;
            v.IsPersistent = true;
            _army.Add(v);
            for (int seat = -1; seat < 2; seat++)
            {
                Ped p = ModUtil.SpawnPed("s_m_y_marine_03", node + new Vector3(0, 0, 2f), heading);
                if (p == null) continue;
                p.IsPersistent = true;
                Function.Call(Hash.SET_PED_RELATIONSHIP_GROUP_HASH, p, _armyGroup);
                p.Weapons.Give(WeaponHash.CarbineRifle, 300, true, true);
                p.Armor = 100;
                p.SetIntoVehicle(v, (VehicleSeat)seat);
                p.Task.FightAgainst(player);
                _army.Add(p);
            }
        }

        // ------------------------------------------------------------------ bản đồ & HUD

        private void RefreshZone()
        {
            HideZone();
            if (!_showZone || !ProfileActive || _state != State.Clean || _passthrough) return;
            _zoneBlip = World.CreateBlip(new Vector3(_profile.X, _profile.Y, _profile.Z), ProfileRules.ZoneRadius(_profile.Stars));
            _zoneBlip.Color = BlipColor.Red;
            _zoneBlip.Alpha = 90;
            _zoneBlip.Name = "Vung canh sat truy tim";
        }

        private void HideZone()
        {
            if (_zoneBlip != null && _zoneBlip.Exists()) _zoneBlip.Delete();
            _zoneBlip = null;
        }

        private readonly StringBuilder _sb = new StringBuilder();

        private string ProfileHudText()
        {
            Ped player = Game.Player.Character;
            if (Game.GameTime >= _nextLookRefresh) { _nextLookRefresh = Game.GameTime + 1000; _look = CaptureLook(player); }
            _sb.Clear();
            // Sao đỏ sẫm: ~ws~ là biểu tượng sao truy nã trong font của game
            _sb.Append("~r~");
            for (int i = 0; i < _profile.Stars; i++) _sb.Append("~ws~");
            _sb.Append("~s~ Ho so truy na (").Append(ProfileRules.FormatLeft(_profile.ExpireMinute - GameMinute())).Append(')');
            bool inZone = ProfileRules.InZone(_profile, player.Position.X, player.Position.Y);
            // Gọn (mặc định): chỉ hiện đặc điểm nhận dạng khi cảnh sát đang để ý; một dòng ngắn khi ở trong vùng.
            // Mỗi đặc điểm một dòng để không thành một dòng chữ dài kéo ngang màn hình.
            if (_profileHudFull || _suspicion > 0.01f)
                _sb.Append("~n~").Append(ProfileRules.Describe(_profile, _look).Replace(" - ", "~n~"));
            if (_profileHudFull) _sb.Append("~n~").Append(inZone ? "~r~Ban dang o trong vung bi truy tim~s~" : "Ngoai vung do");
            else if (inZone) _sb.Append("~n~~r~Trong vung truy tim~s~");
            if (_suspicion > 0.01f)
            {
                int bars = (int)(_suspicion * 10f + 0.5f);
                _sb.Append("~n~~o~Canh sat dang de y~s~ [");
                for (int i = 0; i < 10; i++) _sb.Append(i < bars ? '|' : '.');
                _sb.Append("] - chay khoi tam nhin!");
            }
            return _sb.ToString();
        }
    }
}
