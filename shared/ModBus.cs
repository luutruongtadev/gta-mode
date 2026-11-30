using System;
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

        /// <summary>Số dư ngân hàng nếu đã cài mod Economy, ngược lại null.</summary>
        public static int? BankBalance => AppDomain.CurrentDomain.GetData(BankKey) is Func<int> f ? f() : (int?)null;

        // ---------------------------------------------------------------- thú hoang (mod WildAnimals)

        /// <summary>(model, vị trí) -> con thú do WildAnimals sinh ra và quản lý (hành vi, dọn dẹp).</summary>
        public static void RegisterAnimalSpawner(Func<string, Vector3, Ped> spawner) => AppDomain.CurrentDomain.SetData(AnimalKey, spawner);

        public static bool WildAnimalsInstalled => AppDomain.CurrentDomain.GetData(AnimalKey) is Func<string, Vector3, Ped>;

        /// <summary>Nhờ WildAnimals sinh thú. Trả về null nếu chưa cài WildAnimals hoặc sinh thất bại.</summary>
        public static Ped RequestAnimal(string model, Vector3 position) =>
            AppDomain.CurrentDomain.GetData(AnimalKey) is Func<string, Vector3, Ped> f ? f(model, position) : null;

        // ---------------------------------------------------------------- cờ "mod X đang chạy"

        /// <summary>Đánh dấu một mod đang chạy, để mod khác điều chỉnh hành vi (tránh xử lý trùng).</summary>
        public static void SetFlag(string modName, bool on) => AppDomain.CurrentDomain.SetData("GtaMods.Flag." + modName, on ? (object)true : null);

        public static bool HasFlag(string modName) => AppDomain.CurrentDomain.GetData("GtaMods.Flag." + modName) is bool b && b;

        public static void Unregister(string which)
        {
            string key = which == "crime" ? CrimeKey : which == "animal" ? AnimalKey : BankKey;
            AppDomain.CurrentDomain.SetData(key, null);
        }
    }
}
