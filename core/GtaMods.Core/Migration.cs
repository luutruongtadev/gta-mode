using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GTA.UI;

namespace GtaMods.Core
{
    /// <summary>
    /// Chuyển dữ liệu từ mod WeaponLimit cũ (scripts\WeaponLimit.data.ini) sang Inventory chung, chạy MỘT lần.
    /// Cốp: [Trunk_&lt;modelHash&gt;_&lt;biensố&gt;] Weapons=hash:dan;...  -> kho "trunk:&lt;VehicleId&gt;"
    /// Tủ:  [Home_&lt;nhanvat&gt;] -> kho "home:&lt;nhanvat&gt;"
    /// </summary>
    public static class Migration
    {
        private static bool _ran;

        public static void RunOnce()
        {
            if (_ran) return;
            _ran = true;
            if (SaveManager.Get("Migration", "WeaponLimit", "") == "done") return;

            string dir = Path.GetDirectoryName(typeof(Migration).Assembly.Location) ?? ".";
            string path = Path.Combine(dir, "WeaponLimit.data.ini");
            if (!File.Exists(path)) { SaveManager.Set("Migration", "WeaponLimit", "done"); return; }

            int moved = 0;
            try
            {
                string section = null;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("[") && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2); continue; }
                    if (section == null || !line.StartsWith("Weapons=", StringComparison.OrdinalIgnoreCase)) continue;

                    string containerId = MapSection(section, out float capacity);
                    if (containerId == null) continue;
                    Container c = Inventory.Get(containerId, capacity, true);

                    foreach (string part in line.Substring(8).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string[] p = part.Split(':');
                        if (p.Length < 2 || !uint.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint hash)) continue;
                        int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ammo);
                        WeaponCatalog.Ensure(hash);
                        Inventory.Add(c, Inventory.WeaponItemId(hash), 1, new Dictionary<string, string> { ["dur"] = "100" });
                        uint ammoType = WeaponCatalog.AmmoTypeOf(hash);
                        if (ammoType != 0 && ammo > 0) Inventory.Add(c, Inventory.AmmoItemId(ammoType), ammo);
                        moved++;
                    }
                }
                SaveManager.Set("Migration", "WeaponLimit", "done");
                SaveManager.Flush();
                if (moved > 0) Notification.Show($"~g~Da chuyen {moved} vu khi~s~ tu WeaponLimit sang he thong kho moi. Co the go WeaponLimit.");
            }
            catch (Exception ex)
            {
                CoreLog.Write("Migration", "Chuyen du lieu WeaponLimit that bai: " + ex);
            }
        }

        private static string MapSection(string section, out float capacity)
        {
            capacity = 0f;
            if (section.StartsWith("Home_"))
            {
                capacity = Trunks.HomeCapacityKg;
                return Inventory.HomeContainerId(section.Substring(5));
            }
            if (section.StartsWith("Trunk_"))
            {
                // Trunk_<modelHash int>_<biển số>
                string rest = section.Substring(6);
                int us = rest.IndexOf('_');
                if (us <= 0 || !int.TryParse(rest.Substring(0, us), NumberStyles.Integer, CultureInfo.InvariantCulture, out int model)) return null;
                string plate = rest.Substring(us + 1).Trim().Replace(' ', '_');
                capacity = 1000f; // sức chứa thật được đặt lại khi mở cốp
                return Inventory.TrunkContainerId($"{(uint)model:X8}_{plate}");
            }
            return null;
        }
    }
}
