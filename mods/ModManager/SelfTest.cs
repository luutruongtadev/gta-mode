using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GTA;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace ModManager
{
    /// <summary>
    /// Tự kiểm tra trong game những điều không thể kiểm tra ngoài game:
    /// mod nào đang chạy, thư viện dùng chung có bị nạp trùng không, kho đồ chung có thật sự chia sẻ giữa các DLL,
    /// các mod có kết nối được với nhau qua ModBus không. Ghi báo cáo ra scripts\GtaMods-selftest.txt.
    /// Chỉ ĐỌC trạng thái, không thay đổi gì trong game.
    /// </summary>
    internal static class SelfTest
    {
        public static void Run(string baseDir)
        {
            var sb = new StringBuilder();
            int ok = 0, warn = 0, fail = 0;
            void Ok(string m) { ok++; sb.AppendLine("[OK]    " + m); }
            void Warn(string m) { warn++; sb.AppendLine("[CANH BAO] " + m); }
            void Fail(string m) { fail++; sb.AppendLine("[LOI]   " + m); }

            sb.AppendLine($"GtaMods tu kiem tra - {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Phien ban game: {Safe(() => Game.Version.ToString())}   Nhan vat: {Safe(() => Character.Current)}");
            sb.AppendLine($"Preset: {Perf.Preset}   Muc tai: {Perf.Level}   Frame TB: {Perf.AvgFrameMs:0.0} ms   Script mod: {Perf.TotalScriptMs():0.00} ms/frame");
            sb.AppendLine($"NPC do mod tao: {Perf.TotalSpawned}/{Perf.SpawnBudget}");
            sb.AppendLine();

            // 1) Module
            sb.AppendLine("== Module ==");
            var installed = Perf.Installed;
            if (installed.Count == 0) Fail("Khong co module nao dang ky - cac mod chua chay hoac bi loi khi khoi dong (xem ScriptHookVDotNet.log)");
            foreach (var kv in installed.OrderBy(k => k.Key))
            {
                double ms = Perf.ScriptTimes.TryGetValue(kv.Key, out double t) ? t : 0;
                if (kv.Value && !Perf.IsRuntimeDisabled(kv.Key)) Ok($"{kv.Key} dang chay ({ms:0.000} ms/frame)");
                else Warn($"{kv.Key} dang TAT (tat trong GtaMods.ini / F8, hoac tu tat vi loi - xem GtaMods.log)");
            }

            // 2) Thư viện dùng chung không bị nạp trùng (nạp trùng -> mỗi mod có kho đồ riêng, dữ liệu lệch nhau)
            sb.AppendLine();
            sb.AppendLine("== Thu vien dung chung ==");
            var asms = AppDomain.CurrentDomain.GetAssemblies();
            foreach (string lib in new[] { "GtaMods.Core", "LemonUI.SHVDN3" })
            {
                int n = asms.Count(a => a.GetName().Name == lib);
                if (n == 1) Ok($"{lib} nap 1 lan");
                else if (n == 0) Warn($"{lib} chua duoc nap (thieu {lib}.dll trong scripts?)");
                else Fail($"{lib} bi nap {n} lan - du lieu giua cac mod se khong dong bo");
            }

            // Kho đồ chung có thật sự chia sẻ: WeaponSystem đăng ký PlayerContainer trong Core, ModManager đọc lại được
            if (installed.TryGetValue("WeaponSystem", out bool ws) && ws)
            {
                Container c = WeaponRules.PlayerContainer?.Invoke();
                if (c != null) Ok($"Kho do chung duoc chia se giua cac DLL (kho nguoi choi: {c.Items.Count} mon, {c.Weight:0.0}/{c.MaxWeight:0} kg)");
                else Fail("WeaponSystem dang chay nhung kho do chung KHONG chia se duoc giua cac DLL");
            }
            else Warn("Khong cai / tat WeaponSystem - bo qua kiem tra kho do chung");

            // 3) Kết nối giữa các mod
            sb.AppendLine();
            sb.AppendLine("== Ket noi giua cac mod ==");
            Link("RealisticWanted", installed, ModBus.RealisticWantedInstalled, "nhan bao an tu cac mod khac", Ok, Warn, Fail);
            Link("Economy", installed, ModBus.BankBalance.HasValue, $"ngan hang (so du ${ModBus.BankBalance ?? 0:N0})", Ok, Warn, Fail);
            Link("WildAnimals", installed, ModBus.WildAnimalsInstalled, "sinh thu cho coi goi thu", Ok, Warn, Fail);
            Link("VehicleTheft", installed, ModBus.HasFlag("VehicleTheft"), "co bao cho RealisticWanted", Ok, Warn, Fail);
            Link("TrunkInventory", installed, ModBus.HasFlag("TrunkInventory"), "co bao", Ok, Warn, Fail);

            // 4) File
            sb.AppendLine();
            sb.AppendLine("== File ==");
            if (File.Exists(Path.Combine(baseDir, "GtaMods.ini"))) Ok("Co GtaMods.ini");
            else Warn("Khong co GtaMods.ini - dang dung mac dinh Balanced (van chay binh thuong)");
            if (File.Exists(Path.Combine(baseDir, "WeaponLimit.dll"))) Warn("Con WeaponLimit.dll (cu) - nen xoa, da thay bang WeaponSystem");
            if (File.Exists(Path.Combine(baseDir, "GtaMods.log"))) Warn("Co GtaMods.log - mot so mod da gap loi, gui file nay cho nguoi lam mod");
            else Ok("Chua co loi nao duoc ghi (khong co GtaMods.log)");

            sb.AppendLine();
            sb.AppendLine($"KET QUA: {ok} dat, {warn} canh bao, {fail} loi");

            try
            {
                string path = Path.Combine(baseDir, "GtaMods-selftest.txt");
                File.WriteAllText(path, sb.ToString());
            }
            catch (Exception ex) { sb.AppendLine("Khong ghi duoc bao cao: " + ex.Message); }

            try
            {
                Notification.Show($"~b~Tu kiem tra:~s~ ~g~{ok} dat~s~, ~o~{warn} canh bao~s~, ~r~{fail} loi~s~.~n~Bao cao: scripts\\GtaMods-selftest.txt");
            }
            catch { /* bỏ qua: báo cáo đã ghi ra file */ }
        }

        private static void Link(string mod, Dictionary<string, bool> installed, bool linked, string what,
                                 Action<string> ok, Action<string> warn, Action<string> fail)
        {
            bool running = installed.TryGetValue(mod, out bool r) && r;
            if (!running) { warn($"{mod}: khong cai / dang tat"); return; }
            if (linked) ok($"{mod}: {what}");
            else fail($"{mod} dang chay nhung chua ket noi ({what})");
        }

        private static string Safe(Func<string> f)
        {
            try { return f(); } catch (Exception ex) { return "? (" + ex.GetType().Name + ")"; }
        }
    }
}
