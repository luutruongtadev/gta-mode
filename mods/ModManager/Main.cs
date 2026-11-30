using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.UI;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Menus;

namespace ModManager
{
    /// <summary>
    /// Menu bật / tắt bộ mod ngay trong game (mặc định F8), ghi lại vào scripts\GtaMods.ini:
    ///  - Tắt module: có hiệu lực NGAY (module tự dừng & dọn dẹp).
    ///  - Bật lại module, đổi preset hiệu năng, bật / tắt tính năng: lưu vào file, nhấn Insert (tải lại script) để áp dụng.
    /// Chỉ sửa đúng dòng cần đổi trong GtaMods.ini, giữ nguyên chú thích.
    /// </summary>
    public class Main : Script
    {
        private const string Self = "ModManager";

        private static readonly (string Name, string Desc)[] KnownModules =
        {
            ("RealisticWanted", "Truy na: nhan chung, nhan dien, dau hang"),
            ("SmartPolice", "Canh sat: chot chan, dai dinh, bo dam"),
            ("StoreRobbery", "Cuop cua hang"),
            ("VehicleTheft", "Khoa xe, dap kinh, cau dien"),
            ("QuickMask", "Deo / thao mat na nhanh"),
            ("LivelyNPC", "NPC song dong"),
            ("WildAnimals", "Thu hoang"),
            ("HuntingFishing", "San ban & cau ca"),
            ("CarryInteract", "Vac nguoi, cuop vi, ngoi thup"),
            ("WeaponSystem", "Quan ly vu khi"),
            ("TrunkInventory", "Kho do cop xe"),
            ("Economy", "Vi tien & ngan hang"),
            ("SmartPhone", "Dien thoai"),
            ("Trainer", "Menu trainer"),
            ("PerfMonitor", "Do hieu nang"),
            ("WeaponLimit", "(cu) Gioi han vu khi"),
        };

        private static readonly (string Key, string Desc)[] KnownFeatures =
        {
            ("WeaponSystem.Durability", "Do ben vu khi"),
            ("WeaponSystem.Jamming", "Ket sung"),
            ("WeaponSystem.Recoil", "Do giat"),
            ("WeaponSystem.SwitchDelay", "Tre khi doi vu khi"),
            ("TrunkInventory.LoseItemsOnDestroy", "Mat do khi xe bi pha huy"),
        };

        private static readonly string[] Presets = { "Potato", "Low", "Balanced", "High" };
        private static readonly int[] FpsTargets = { 30, 45, 60, 75, 90, 120, 144 };

        private readonly string _iniPath;
        private readonly Keys _menuKey;
        private readonly ObjectPool _pool = new ObjectPool();
        private readonly NativeMenu _main, _modules, _features, _perf;
        private bool _pendingReload;

        public Main()
        {
            _iniPath = Path.Combine(BaseDirectory, "GtaMods.ini");
            _menuKey = Settings.GetValue("Keys", "Menu", Keys.F8);

            _main = new NativeMenu("Bo mod", "Bat / tat trong game");
            _modules = new NativeMenu("Bo mod", "Module");
            _features = new NativeMenu("Bo mod", "Tinh nang");
            _perf = new NativeMenu("Bo mod", "Hieu nang");
            foreach (NativeMenu m in new[] { _main, _modules, _features, _perf }) _pool.Add(m);

            _main.AddSubMenu(_modules).Description = "Bat / tat tung mod. Tat co hieu luc ngay.";
            _main.AddSubMenu(_features).Description = "Bat / tat tung tinh nang ben trong mod (can Insert).";
            _main.AddSubMenu(_perf).Description = "Preset Potato / Low / Balanced / High, FPS muc tieu (can Insert).";
            var help = new NativeItem("Ap dung thay doi: nhan Insert", "Insert = tai lai toan bo script cua ScriptHookVDotNet. Can de bat lai module da tat, doi preset va tinh nang.");
            _main.Add(help);

            _main.Shown += (s, e) => Rebuild();

            Tick += OnTick;
            KeyDown += OnKeyDown;
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _menuKey) return;
            if (_pool.AreAnyVisible) _pool.HideAll();
            else _main.Visible = true;
        }

        private void OnTick(object sender, EventArgs e) => _pool.Process();

        // ------------------------------------------------------------------ dựng menu từ file hiện tại

        private void Rebuild()
        {
            ScriptSettings cfg = ScriptSettings.Load(_iniPath);
            Dictionary<string, bool> installed = Perf.Installed;

            _modules.Clear();
            foreach (var (name, desc) in KnownModules)
            {
                bool enabledInFile = cfg.GetValue("Modules", name, true);
                bool loaded = installed.TryGetValue(name, out bool running);
                string status = !loaded ? "~c~chua cai~s~" : running && !Perf.IsRuntimeDisabled(name) ? "~g~dang chay~s~" : "~o~da tat~s~";
                var item = new NativeCheckboxItem($"{name}", $"{desc}. Trang thai: {status}", enabledInFile)
                {
                    AltTitle = !loaded ? "chua cai" : running && !Perf.IsRuntimeDisabled(name) ? "dang chay" : "da tat"
                };
                string module = name;
                item.CheckboxChanged += (s, e) => ToggleModule(module, item.Checked, loaded);
                _modules.Add(item);
            }

            _features.Clear();
            foreach (var (key, desc) in KnownFeatures)
            {
                var item = new NativeCheckboxItem(desc, $"{key} (nhan Insert de ap dung)", cfg.GetValue("Features", key, true));
                string k = key;
                item.CheckboxChanged += (s, e) => { IniEditor.Set(_iniPath, "Features", k, item.Checked ? "true" : "false"); NeedReload(); };
                _features.Add(item);
            }

            _perf.Clear();
            string preset = cfg.GetValue("Performance", "Preset", "Balanced");
            var presetItem = new NativeListItem<string>("Preset", "Potato: rat nhe ... High: chi tiet nhat (nhan Insert de ap dung)", Presets)
            {
                SelectedIndex = Math.Max(0, Array.FindIndex(Presets, p => p.Equals(preset, StringComparison.OrdinalIgnoreCase)))
            };
            presetItem.ItemChanged += (s, e) => { IniEditor.Set(_iniPath, "Performance", "Preset", presetItem.SelectedItem); NeedReload(); };
            _perf.Add(presetItem);

            var adaptive = new NativeCheckboxItem("Tu giam tai khi game giat", "Adaptive (nhan Insert de ap dung)", cfg.GetValue("Performance", "Adaptive", true));
            adaptive.CheckboxChanged += (s, e) => { IniEditor.Set(_iniPath, "Performance", "Adaptive", adaptive.Checked ? "true" : "false"); NeedReload(); };
            _perf.Add(adaptive);

            int fps = cfg.GetValue("Performance", "TargetFps", 60);
            var fpsItem = new NativeListItem<int>("FPS muc tieu", "Muc FPS may ban dat duoc khi choi binh thuong (nhan Insert de ap dung)", FpsTargets)
            {
                SelectedIndex = Math.Max(0, Array.IndexOf(FpsTargets, FpsTargets.OrderBy(f => Math.Abs(f - fps)).First()))
            };
            fpsItem.ItemChanged += (s, e) => { IniEditor.Set(_iniPath, "Performance", "TargetFps", fpsItem.SelectedItem.ToString()); NeedReload(); };
            _perf.Add(fpsItem);

            _perf.Add(new NativeItem("Dang ap dung", $"Preset {Perf.Preset}, muc tai {Perf.Level}") { AltTitle = $"{Perf.Preset} / {Perf.Level}" });
        }

        private void ToggleModule(string name, bool on, bool loaded)
        {
            IniEditor.Set(_iniPath, "Modules", name, on ? "true" : "false");
            if (!on)
            {
                if (loaded) Perf.SetRuntimeDisabled(name, true); // tắt ngay, module tự dọn dẹp
                Notification.Show($"~o~Da tat {name}.");
            }
            else if (loaded)
            {
                Notification.Show($"Da bat {name} trong file. ~b~Nhan Insert~s~ de khoi dong lai module.");
                _pendingReload = true;
            }
            else Notification.Show($"{name} chua duoc cai (khong co {name}.dll trong scripts).");
        }

        private void NeedReload()
        {
            if (_pendingReload) return;
            _pendingReload = true;
            Notification.Show("Da luu. ~b~Nhan Insert~s~ de ap dung (tai lai script).");
        }
    }

    /// <summary>Sửa một khóa trong file .ini mà giữ nguyên các dòng khác (kể cả chú thích).</summary>
    internal static class IniEditor
    {
        public static void Set(string path, string section, string key, string value)
        {
            try
            {
                var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
                int sectionStart = -1, sectionEnd = lines.Count;
                for (int i = 0; i < lines.Count; i++)
                {
                    string t = lines[i].Trim();
                    if (!t.StartsWith("[") || !t.EndsWith("]")) continue;
                    if (sectionStart >= 0) { sectionEnd = i; break; }
                    if (t.Substring(1, t.Length - 2).Equals(section, StringComparison.OrdinalIgnoreCase)) sectionStart = i;
                }

                if (sectionStart < 0)
                {
                    if (lines.Count > 0 && lines[lines.Count - 1].Trim() != "") lines.Add("");
                    lines.Add($"[{section}]");
                    lines.Add($"{key}={value}");
                }
                else
                {
                    int found = -1, lastContent = sectionStart;
                    for (int i = sectionStart + 1; i < sectionEnd; i++)
                    {
                        string t = lines[i].Trim();
                        if (t != "") lastContent = i;
                        if (t.StartsWith(";") || t.StartsWith("#")) continue;
                        int eq = t.IndexOf('=');
                        if (eq > 0 && t.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) { found = i; break; }
                    }
                    if (found >= 0) lines[found] = $"{key}={value}";
                    else lines.Insert(lastContent + 1, $"{key}={value}");
                }
                File.WriteAllLines(path, lines);
            }
            catch (Exception ex)
            {
                Notification.Show($"~r~Khong ghi duoc GtaMods.ini:~s~ {ex.Message}");
            }
        }
    }
}
