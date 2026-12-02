using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace GtaMods.Shared
{
    /// <summary>
    /// Kênh liên lạc giữa các mod trong repo. ScriptHookVDotNet nạp mọi script vào CÙNG một AppDomain,
    /// nên các mod trao đổi qua AppDomain.SetData/GetData mà không cần tham chiếu DLL của nhau.
    /// Mod nào không được cài thì các hàm ở đây tự rơi về hành vi mặc định -> mỗi mod chạy độc lập được.
    /// File này được biên dịch thẳng vào từng mod (xem &lt;Compile Include&gt; trong .csproj).
    /// </summary>
    internal static class ModBus
    {
        private const string CrimeKey = "GtaMods.RealisticWanted.Crime";
        private const string BankKey = "GtaMods.Economy.Bank";
        private const string AnimalKey = "GtaMods.WildAnimals.Spawn";

        // ---------------------------------------------------------------- tội phạm

        /// <summary>(lý do, số sao, vị trí, báo ngay?) -> RealisticWanted xử lý.</summary>
        public delegate void CrimeHandler(string reason, int stars, Vector3 position, bool immediate);

        public static void RegisterCrimeHandler(CrimeHandler handler) => AppDomain.CurrentDomain.SetData(CrimeKey, handler);

        public static bool RealisticWantedInstalled => AppDomain.CurrentDomain.GetData(CrimeKey) is CrimeHandler;

        /// <summary>
        /// Báo một tội do mod gây ra.
        /// immediate = false: có người chứng kiến (RealisticWanted sẽ cho nhân chứng gọi 911).
        /// immediate = true : báo động / cảnh sát biết ngay.
        /// Không cài RealisticWanted: chỉ khi immediate mới đặt mức truy nã gốc của game.
        /// </summary>
        public static void ReportCrime(string reason, int stars, Vector3 position, bool immediate)
        {
            if (AppDomain.CurrentDomain.GetData(CrimeKey) is CrimeHandler handler)
            {
                handler(reason, stars, position, immediate);
                return;
            }
            if (!immediate) return;
            if (Game.Player.WantedLevel >= stars) return;
            Function.Call(Hash.SET_MAX_WANTED_LEVEL, 5);
            Game.Player.WantedLevel = stars;
            Function.Call(Hash.SET_PLAYER_WANTED_LEVEL_NOW, Game.Player, false);
        }

        // ---------------------------------------------------------------- ngân hàng (mod Economy)

        public static void RegisterBank(Func<int> getBalance) => AppDomain.CurrentDomain.SetData(BankKey, getBalance);

        private const string WithdrawAllKey = "GtaMods.Economy.WithdrawAll";

        /// <summary>Economy đăng ký: rút toàn bộ tiền ngân hàng của nhân vật hiện tại về ví, trả về số tiền đã rút.</summary>
        public static void RegisterWithdrawAll(Func<int> withdrawAll) => AppDomain.CurrentDomain.SetData(WithdrawAllKey, withdrawAll);

        /// <summary>Rút hết tiền ngân hàng về ví (null nếu chưa cài Economy).</summary>
        public static int? WithdrawAllBank() => AppDomain.CurrentDomain.GetData(WithdrawAllKey) is Func<int> f ? f() : (int?)null;

        private const string BankPayKey = "GtaMods.Economy.Pay";
        private const string BankDepositKey = "GtaMods.Economy.Deposit";

        /// <summary>Economy đăng ký: trừ tiền ngân hàng (true nếu đủ) và nạp tiền vào ngân hàng.</summary>
        public static void RegisterBankOps(Func<int, bool> tryPay, Action<int> deposit)
        {
            AppDomain.CurrentDomain.SetData(BankPayKey, tryPay);
            AppDomain.CurrentDomain.SetData(BankDepositKey, deposit);
        }

        /// <summary>Trả bằng tiền ngân hàng. null = chưa cài Economy; false = không đủ tiền.</summary>
        public static bool? TryPayFromBank(int amount) =>
            AppDomain.CurrentDomain.GetData(BankPayKey) is Func<int, bool> f ? f(amount) : (bool?)null;

        /// <summary>Nạp tiền vào ngân hàng. false nếu chưa cài Economy.</summary>
        public static bool DepositToBank(int amount)
        {
            if (!(AppDomain.CurrentDomain.GetData(BankDepositKey) is Action<int> f)) return false;
            f(amount);
            return true;
        }

        // ---------------------------------------------------------------- kinh doanh (mod Business)

        private const string OwnedAtKey = "GtaMods.Business.OwnedAt";
        private const string CollectAllKey = "GtaMods.Business.CollectAll";

        /// <summary>Business đăng ký: vị trí này có phải cơ sở của người chơi không (StoreRobbery dùng để không tự cướp).</summary>
        public static void RegisterOwnedCheck(Func<Vector3, bool> check) => AppDomain.CurrentDomain.SetData(OwnedAtKey, check);

        public static bool IsOwnedBusinessAt(Vector3 pos) =>
            AppDomain.CurrentDomain.GetData(OwnedAtKey) is Func<Vector3, bool> f && f(pos);

        /// <summary>Business đăng ký: gom hết tiền trong két mọi cơ sở về ví (dùng khi gỡ mod an toàn).</summary>
        public static void RegisterBusinessCollectAll(Func<int> collect) => AppDomain.CurrentDomain.SetData(CollectAllKey, collect);

        public static int? CollectAllBusinessCash() =>
            AppDomain.CurrentDomain.GetData(CollectAllKey) is Func<int> f ? f() : (int?)null;

        /// <summary>Số dư ngân hàng nếu đã cài mod Economy, ngược lại null.</summary>
        public static int? BankBalance => AppDomain.CurrentDomain.GetData(BankKey) is Func<int> f ? f() : (int?)null;

        // ---------------------------------------------------------------- thú hoang (mod WildAnimals)

        /// <summary>(model, vị trí) -> con thú do WildAnimals sinh ra và quản lý (hành vi, dọn dẹp).</summary>
        public static void RegisterAnimalSpawner(Func<string, Vector3, Ped> spawner) => AppDomain.CurrentDomain.SetData(AnimalKey, spawner);

        public static bool WildAnimalsInstalled => AppDomain.CurrentDomain.GetData(AnimalKey) is Func<string, Vector3, Ped>;

        /// <summary>Nhờ WildAnimals sinh thú. Trả về null nếu chưa cài WildAnimals hoặc sinh thất bại.</summary>
        public static Ped RequestAnimal(string model, Vector3 position) =>
            AppDomain.CurrentDomain.GetData(AnimalKey) is Func<string, Vector3, Ped> f ? f(model, position) : null;

        // ---------------------------------------------------------------- điện thoại (SmartPhone)
        // Ứng dụng của mod khác: id -> (tên, màu ARGB, hàm trả danh sách mục (tiêu đề, mô tả, hành động)).
        // Chỉ dùng kiểu của mscorlib nên chia sẻ được giữa các DLL.

        private const string PhoneAppsKey = "GtaMods.Phone.Apps";
        private const string PhoneInboxKey = "GtaMods.Phone.Inbox";

        public static Dictionary<string, Tuple<string, int, Func<List<Tuple<string, string, Action>>>>> PhoneApps
        {
            get
            {
                if (!(AppDomain.CurrentDomain.GetData(PhoneAppsKey) is Dictionary<string, Tuple<string, int, Func<List<Tuple<string, string, Action>>>>> d))
                {
                    d = new Dictionary<string, Tuple<string, int, Func<List<Tuple<string, string, Action>>>>>();
                    AppDomain.CurrentDomain.SetData(PhoneAppsKey, d);
                }
                return d;
            }
        }

        /// <summary>Đăng ký một ứng dụng vào điện thoại F2 (mod SmartPhone). Không cài SmartPhone thì không có tác dụng.</summary>
        public static void RegisterPhoneApp(string id, string title, int argbColor, Func<List<Tuple<string, string, Action>>> items) =>
            PhoneApps[id] = Tuple.Create(title, argbColor, items);

        public static void UnregisterPhoneApp(string id) => PhoneApps.Remove(id);

        /// <summary>Hộp thư điện thoại: (thời gian game ms, người gửi, nội dung). Tối đa 30 tin.</summary>
        public static List<Tuple<int, string, string>> PhoneInbox
        {
            get
            {
                if (!(AppDomain.CurrentDomain.GetData(PhoneInboxKey) is List<Tuple<int, string, string>> l))
                {
                    l = new List<Tuple<int, string, string>>();
                    AppDomain.CurrentDomain.SetData(PhoneInboxKey, l);
                }
                return l;
            }
        }

        /// <summary>Gửi tin nhắn vào điện thoại (và hiện thông báo trên màn hình).</summary>
        public static void PhoneMessage(string from, string text)
        {
            var inbox = PhoneInbox;
            inbox.Insert(0, Tuple.Create(Game.GameTime, from, text));
            if (inbox.Count > 30) inbox.RemoveAt(inbox.Count - 1);
            try { GTA.UI.Notification.Show($"~b~{from}:~s~ {text}"); } catch { /* bỏ qua */ }
        }

        // ---------------------------------------------------------------- tự vệ

        private const string AttackersKey = "GtaMods.Attackers";

        private static HashSet<int> Attackers
        {
            get
            {
                if (!(AppDomain.CurrentDomain.GetData(AttackersKey) is HashSet<int> set))
                {
                    set = new HashSet<int>();
                    AppDomain.CurrentDomain.SetData(AttackersKey, set);
                }
                return set;
            }
        }

        /// <summary>
        /// Đánh dấu NPC do mod tạo ra đang tấn công / cướp (kẻ cướp, kẻ gây rối...). Người chơi chống trả
        /// (bắn, đánh, hạ gục) những NPC này thì RealisticWanted coi là tự vệ, không báo tội.
        /// </summary>
        public static void MarkAttacker(Ped ped)
        {
            if (ped == null || !ped.Exists()) return;
            HashSet<int> set = Attackers;
            if (set.Count > 32) set.Clear();
            set.Add(ped.Handle);
        }

        public static void UnmarkAttacker(Ped ped) { if (ped != null) Attackers.Remove(ped.Handle); }

        public static bool IsAttacker(int handle) => AppDomain.CurrentDomain.GetData(AttackersKey) is HashSet<int> set && set.Contains(handle);

        /// <summary>Có kẻ tấn công còn sống trong bán kính không (để coi việc nổ súng là tự vệ).</summary>
        public static bool AttackerNear(Vector3 pos, float radius)
        {
            if (!(AppDomain.CurrentDomain.GetData(AttackersKey) is HashSet<int> set) || set.Count == 0) return false;
            foreach (int h in set)
            {
                Entity e = Entity.FromHandle(h);
                if (e != null && e.Exists() && !e.IsDead && e.Position.DistanceTo(pos) < radius) return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- mạng xã hội (mod Social)

        private const string SocialKey = "GtaMods.Social.Event";
        private const string InfamyKey = "GtaMods.Social.Infamy";

        /// <summary>Social đăng ký: (loại, mô tả, mức độ 1-5, vị trí, có bị nhận mặt không) -> có thể thành clip lan truyền.</summary>
        public static void RegisterSocialHandler(Action<string, string, int, Vector3, bool> handler) => AppDomain.CurrentDomain.SetData(SocialKey, handler);

        /// <summary>Báo một sự kiện đáng chú ý cho mạng xã hội. Không cài Social thì bỏ qua.</summary>
        public static void SocialEvent(string kind, string text, int intensity, Vector3 pos, bool faceVisible)
        {
            if (AppDomain.CurrentDomain.GetData(SocialKey) is Action<string, string, int, Vector3, bool> h)
            {
                try { h(kind, text, intensity, pos, faceVisible); } catch { /* không để lỗi lan sang mod gọi */ }
            }
        }

        /// <summary>Độ "nổi tiếng xấu" 0-100 (clip phạm tội lộ mặt lan truyền). RealisticWanted dùng để nhận diện từ xa hơn.</summary>
        public static int Infamy
        {
            get => AppDomain.CurrentDomain.GetData(InfamyKey) is int v ? v : 0;
            set => AppDomain.CurrentDomain.SetData(InfamyKey, value);
        }

        // ---------------------------------------------------------------- cờ "mod X đang chạy"

        /// <summary>Đánh dấu một mod đang chạy, để mod khác điều chỉnh hành vi (tránh xử lý trùng).</summary>
        /// <summary>Hành động có tên do một mod đăng ký, mod khác gọi được (vd. "Backpack.Toggle" đeo / tháo túi).</summary>
        public static void RegisterAction(string name, Action action) => AppDomain.CurrentDomain.SetData("GtaMods.Action." + name, action);

        public static bool HasAction(string name) => AppDomain.CurrentDomain.GetData("GtaMods.Action." + name) is Action;

        public static bool InvokeAction(string name)
        {
            if (!(AppDomain.CurrentDomain.GetData("GtaMods.Action." + name) is Action a)) return false;
            a();
            return true;
        }

        /// <summary>Hàm có tên trả về giá trị (vd. "Carry.Release" trả về handle người đang vác). Chỉ dùng kiểu của mscorlib.</summary>
        public static void RegisterFunc<T>(string name, Func<T> func) => AppDomain.CurrentDomain.SetData("GtaMods.Func." + name, func);

        public static void RegisterFunc<TArg, T>(string name, Func<TArg, T> func) => AppDomain.CurrentDomain.SetData("GtaMods.Func." + name, func);

        public static void UnregisterFunc(string name) => AppDomain.CurrentDomain.SetData("GtaMods.Func." + name, null);

        /// <summary>Gọi hàm có tên; mod đăng ký chưa được cài thì trả về fallback.</summary>
        public static T CallFunc<T>(string name, T fallback) =>
            AppDomain.CurrentDomain.GetData("GtaMods.Func." + name) is Func<T> f ? f() : fallback;

        public static T CallFunc<TArg, T>(string name, TArg arg, T fallback) =>
            AppDomain.CurrentDomain.GetData("GtaMods.Func." + name) is Func<TArg, T> f ? f(arg) : fallback;

        public static void SetFlag(string modName, bool on) => AppDomain.CurrentDomain.SetData("GtaMods.Flag." + modName, on ? (object)true : null);

        public static bool HasFlag(string modName) => AppDomain.CurrentDomain.GetData("GtaMods.Flag." + modName) is bool b && b;

        public static void Unregister(string which)
        {
            string key = which == "crime" ? CrimeKey : which == "animal" ? AnimalKey : BankKey;
            AppDomain.CurrentDomain.SetData(key, null);
        }
    }
}
