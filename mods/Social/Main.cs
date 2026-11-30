using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using GtaMods.Core;
using GtaMods.Shared;

namespace Social
{
    /// <summary>
    /// Mạng xã hội giả lập (ứng dụng "MXH" trong điện thoại F2):
    ///  - Bạn gây chuyện (cướp, bị truy nã, tai nạn...) -> NPC quay clip, clip lan truyền, lượt xem tăng dần.
    ///    Lộ mặt (không đeo mặt nạ) -> "tai tiếng" tăng -> cảnh sát nhận ra bạn từ xa hơn (RealisticWanted).
    ///  - Bạn tự đăng bài (check-in, selfie, khoe xe, khoe chiến lợi phẩm) -> lượt thích -> người theo dõi.
    ///    Từ 1.000 người theo dõi: tiền tài trợ mỗi ngày.
    ///  - Bảng tin có thêm bài của NPC về thời tiết, giao thông, khu phố.
    /// Tính theo phút trong game, cập nhật mỗi 2 giây; không tạo NPC.
    /// </summary>
    public class Main : Script
    {
        private const string ModName = "Social";

        private static readonly string[] Handles =
        {
            "losantos_tintuc", "vinewood.girl", "chumsandy", "daily_lsc", "kaykay.vespucci", "trucker_mike", "mirrorpark.mom",
            "leo_motovlog", "camera_phuongtrang", "anon_8892", "sandyshores_live", "delperro.surf",
        };

        private readonly Random _rng = new Random();
        private string _character;
        private List<Post> _feed = new List<Post>();
        private long _followers;
        private int _infamy, _lastDay = -1, _lastMinuteStamp = -1, _lastPostMinute = -100000, _nextUpdate, _nextAmbient;
        private bool _announcedViral;

        public Main()
        {
            ModBus.RegisterSocialHandler(OnSocialEvent);
            ModBus.RegisterPhoneApp("social", "MXH", unchecked((int)0xFFE1306C), PhoneItems);

            Tick += Perf.Wrap(this, ModName, OnTick);
            Aborted += (s, e) => { ModBus.UnregisterPhoneApp("social"); ModBus.RegisterSocialHandler(null); Save(); SaveManager.Flush(); };
        }

        // ------------------------------------------------------------------ dữ liệu

        private void EnsureCharacter()
        {
            string who = Character.Current;
            if (who == _character) return;
            Save();
            _character = who;
            _feed = SocialSim.Parse(SaveManager.Get(ModName, who + ".feed", ""));
            long.TryParse(SaveManager.Get(ModName, who + ".followers", "0"), out _followers);
            int.TryParse(SaveManager.Get(ModName, who + ".infamy", "0"), out _infamy);
            int.TryParse(SaveManager.Get(ModName, who + ".day", "-1"), out _lastDay);
            ModBus.Infamy = _infamy;
        }

        private void Save()
        {
            if (_character == null) return;
            SaveManager.Set(ModName, _character + ".feed", SocialSim.Serialize(_feed));
            SaveManager.Set(ModName, _character + ".followers", _followers.ToString(CultureInfo.InvariantCulture));
            SaveManager.Set(ModName, _character + ".infamy", _infamy.ToString(CultureInfo.InvariantCulture));
            SaveManager.Set(ModName, _character + ".day", _lastDay.ToString(CultureInfo.InvariantCulture));
        }

        private static int GameMinute() => (int)(World.CurrentDate - new DateTime(2000, 1, 1)).TotalMinutes;
        private static int Today() => (int)(World.CurrentDate.Date - new DateTime(2000, 1, 1)).TotalDays;
        private static string Zone() => World.GetZoneLocalizedName(Game.Player.Character.Position);

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            if (!ModUtil.Every(ref _nextUpdate, 2000)) return;
            EnsureCharacter();
            SaveManager.Tick();
            if (ModUtil.ShouldPause()) return;

            int minute = GameMinute();
            if (_lastMinuteStamp < 0) _lastMinuteStamp = minute;
            int passed = Math.Max(0, Math.Min(600, minute - _lastMinuteStamp));
            _lastMinuteStamp = minute;

            if (passed > 0)
            {
                long likesBefore = _feed.Where(p => p.Kind == PostKind.Mine).Sum(p => p.Likes);
                foreach (Post p in _feed) SocialSim.Grow(p, passed, _followers, _rng);
                long likesAfter = _feed.Where(p => p.Kind == PostKind.Mine).Sum(p => p.Likes);
                _followers += SocialSim.FollowersFromLikes(likesAfter) - SocialSim.FollowersFromLikes(likesBefore);

                Post viral = _feed.FirstOrDefault(p => p.AboutPlayer && p.Views >= 10000);
                if (viral != null && !_announcedViral)
                {
                    _announcedViral = true;
                    ModBus.PhoneMessage("MXH", $"Clip co mat ban dang lan truyen ({SocialSim.FormatCount(viral.Views)} luot xem)! Canh sat de nhan ra ban hon.");
                }
            }

            // Ngày mới: tai tiếng nguội dần, nhận tiền tài trợ
            int today = Today();
            if (_lastDay < 0) _lastDay = today;
            if (today > _lastDay)
            {
                int days = Math.Min(7, today - _lastDay);
                _infamy = SocialSim.DecayInfamy(_infamy, days);
                int money = SocialSim.Sponsorship(_followers) * days;
                if (money > 0)
                {
                    if (!ModBus.DepositToBank(money)) Game.Player.Money += money;
                    ModBus.PhoneMessage("MXH", $"Nhan ${money:N0} tien tai tro ({SocialSim.FormatCount(_followers)} nguoi theo doi).");
                }
                _lastDay = today;
                _announcedViral = false;
            }
            ModBus.Infamy = _infamy;

            // Bài của NPC: thời tiết, giao thông, khu phố
            if (Game.GameTime >= _nextAmbient)
            {
                _nextAmbient = Game.GameTime + 120_000 + _rng.Next(180_000);
                AddPost(new Post { Author = Handles[_rng.Next(Handles.Length)], Text = AmbientText(), Kind = PostKind.Ambient });
            }
            Save();
        }

        private string AmbientText()
        {
            string z = Zone();
            int h = World.CurrentTimeOfDay.Hours;
            string[] pool =
            {
                $"Ket xe kinh khung o {z}, ai di thi tranh nhe",
                $"Troi hom nay o {z} dep qua",
                $"Ai biet quan an ngon gan {z} khong?",
                h >= 21 || h < 5 ? $"Dem nay {z} nao nhiet ghe" : $"Nang qua troi o {z}",
                $"Vua thay ai lai xe nhu dien o {z}",
                "Gia xang tang nua roi...",
                $"Cho nao o {z} cho thue nha re khong moi nguoi",
                Game.Player.WantedLevel > 0 ? $"Canh sat dang ruot duoi ai do o {z}, coi ve nguy hiem lam!" : $"Binh yen o {z}",
            };
            return pool[_rng.Next(pool.Length)];
        }

        private void AddPost(Post p)
        {
            _feed.Insert(0, p);
            SocialSim.Trim(_feed);
        }

        // ------------------------------------------------------------------ sự kiện từ mod khác

        private void OnSocialEvent(string kind, string text, int intensity, Vector3 pos, bool faceVisible)
        {
            EnsureCharacter();
            intensity = Math.Max(1, Math.Min(5, intensity));
            bool crime = kind == "crime" || kind == "robbery" || kind == "heist";
            string zone = World.GetZoneLocalizedName(pos);
            AddPost(new Post
            {
                Author = Handles[_rng.Next(Handles.Length)],
                Text = crime ? $"CLIP NONG: {text} o {zone}!!" + (faceVisible ? " Nhin ro mat luon" : " Ke gian deo mat na") : $"{text} o {zone}",
                Kind = PostKind.Viral,
                Intensity = intensity,
                AboutPlayer = crime && faceVisible,
            });
            if (crime) _infamy = SocialSim.AddInfamy(_infamy, intensity, faceVisible);
            ModBus.Infamy = _infamy;
        }

        // ------------------------------------------------------------------ ứng dụng MXH

        private List<Tuple<string, string, Action>> PhoneItems()
        {
            EnsureCharacter();
            var l = new List<Tuple<string, string, Action>>
            {
                Tuple.Create($"Ban: {SocialSim.FormatCount(_followers)} nguoi theo doi",
                    $"Tai tieng {_infamy}/100" + (SocialSim.Sponsorship(_followers) > 0 ? $" - tai tro ${SocialSim.Sponsorship(_followers)}/ngay" : " - tu 1k nguoi theo doi co tai tro"), (Action)null),
            };

            bool cooldown = GameMinute() - _lastPostMinute < 60;
            string cd = cooldown ? " (cho 1 gio trong game)" : "";
            l.Add(Tuple.Create("Dang: check-in", $"Tai {Zone()}{cd}", (Action)(() => MyPost($"Dang o {Zone()} ne moi nguoi!", 1))));
            l.Add(Tuple.Create("Dang: selfie", $"Anh tu suong{cd}", (Action)(() => MyPost("Selfie cuoi tuan, tha tim di", 2))));
            Vehicle v = Game.Player.Character.CurrentVehicle ?? Game.Player.Character.LastVehicle;
            if (v != null && v.Exists())
                l.Add(Tuple.Create("Dang: khoe xe", $"{v.LocalizedName}{cd}", (Action)(() => MyPost($"Xe moi ne: {v.LocalizedName}. Dep khong?", v.ClassType == VehicleClass.Super ? 3 : 2))));
            Container bag = WeaponRules.PlayerContainer?.Invoke() ?? GtaMods.Core.Inventory.TryGetLoaded(GtaMods.Core.Inventory.PlayerContainerId(Character.Current));
            ItemStack trophy = bag?.Items.Where(i => i.Id == GtaMods.Core.Inventory.FishId || i.Id == GtaMods.Core.Inventory.PeltId)
                                        .OrderByDescending(GtaMods.Core.Inventory.ValueOf).FirstOrDefault();
            if (trophy != null)
                l.Add(Tuple.Create("Dang: khoe chien loi pham", $"{GtaMods.Core.Inventory.DisplayName(trophy)}{cd}",
                    (Action)(() => MyPost($"Hom nay duoc {GtaMods.Core.Inventory.DisplayName(trophy)}! Ai choi khong", 2))));

            l.Add(Tuple.Create("--- Bang tin ---", "", (Action)null));
            foreach (Post p in _feed)
            {
                string who = p.Kind == PostKind.Mine ? "Ban" : "@" + p.Author;
                l.Add(Tuple.Create($"{who}: {p.Text}", $"{SocialSim.FormatCount(p.Views)} luot xem - {SocialSim.FormatCount(p.Likes)} thich - {Age(p.AgeMinutes)}", (Action)null));
            }
            return l;
        }

        private static string Age(int minutes) => minutes < 60 ? $"{minutes} phut" : minutes < 1440 ? $"{minutes / 60} gio" : $"{minutes / 1440} ngay";

        private void MyPost(string text, int intensity)
        {
            if (GameMinute() - _lastPostMinute < 60) { GTA.UI.Notification.Show("Vua dang bai roi, doi 1 gio trong game."); return; }
            _lastPostMinute = GameMinute();
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Camera_Shoot", "Phone_Soundset_Franklin", true);
            AddPost(new Post { Author = "ban", Text = text, Kind = PostKind.Mine, Intensity = intensity });
            Save();
            GTA.UI.Notification.Show("~g~Da dang bai!~s~ Luot thich se tang dan theo thoi gian.");
        }
    }
}
