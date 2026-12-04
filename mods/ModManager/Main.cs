using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.UI;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Elements;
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
            ("RealisticWanted", "Truy na: nhan chung, ho so, vung do, camera, 6 sao"),
            ("SmartPolice", "Canh sat: chot chan, dai dinh, bo dam"),
            ("StoreRobbery", "Cuop cua hang"),
            ("VehicleTheft", "Trom xe kieu GTA 6: Slim Jim, sao chep chia, CarScan, xuong dang ky / ban xe"),
            ("QuickMask", "Deo / thao mat na nhanh"),
            ("LivelyNPC", "NPC song dong"),
            ("WildAnimals", "Thu hoang"),
            ("HuntingFishing", "San ban & cau ca"),
            ("CarryInteract", "Vac nguoi, cuop vi, ngoi thup"),
            ("WeaponSystem", "Quan ly vu khi"),
            ("TrunkInventory", "Kho do cop xe"),
            ("Economy", "Vi tien & ngan hang"),
            ("Business", "Kinh doanh (cua hang, nha hang, bar, cho thue, xuong xe)"),
            ("BankRobbery", "Cuop ngan hang Fleeca"),
            ("Pets", "Thu cung cho / meo"),
            ("Backpack", "Tui deo, vong tui do, nhat / vut do"),
            ("Valuables", "Do quy, cho den, cuop Vangelico, dot nhap nha"),
            ("Focus", "Ky nang tap trung: cham thoi gian, doc the gioi, ban lien tiep"),
            ("XeOm", "Xe om cong nghe (app Grab)"),
            ("Social", "Mang xa hoi (app MXH)"),
            ("Jobs", "Phi vu ngau nhien (app Phi vu)"),
            ("SmartPhone", "Dien thoai"),
            ("LeonidaHud", "HUD kieu GTA 6 (sao, sung, vong sung, radio)"),
            ("Trainer", "Menu trainer"),
            ("PerfMonitor", "Do hieu nang"),
            ("WeaponLimit", "(cu) Gioi han vu khi"),
        };

        /// <summary>Nhóm module theo chủ đề để menu gọn, dễ tìm.</summary>
        private static readonly (string Group, string[] Modules)[] Groups =
        {
            ("Canh sat & toi pham", new[] { "RealisticWanted", "SmartPolice", "StoreRobbery", "BankRobbery", "Valuables", "VehicleTheft", "QuickMask", "Jobs" }),
            ("Kinh te & kinh doanh", new[] { "Economy", "Business", "XeOm", "HuntingFishing" }),
            ("The gioi song dong", new[] { "LivelyNPC", "WildAnimals", "Pets", "Social" }),
            ("Nhan vat & do dac", new[] { "Focus", "WeaponSystem", "TrunkInventory", "Backpack", "CarryInteract", "WeaponLimit" }),
            ("Tien ich", new[] { "LeonidaHud", "SmartPhone", "Trainer", "PerfMonitor" }),
        };

        /// <summary>Phím tắt của từng mod (bảng tra nhanh trong menu).</summary>
        private static readonly (string Mod, string Keys)[] KeyHelp =
        {
            ("Bo mod (menu nay)", "F8"),
            ("Tap trung", "Giu X - ngam ke dich de danh dau - ban de ban lien tiep"),
            ("Dien thoai", "F2 mo - mui ten - Enter - Backspace"),
            ("Mang xa hoi", "Home quay clip doc / ket thuc live - app MXH: live, reels"),
            ("Doanh nghiep", "F9 trung tam dieu khien - E tai co so"),
            ("Trainer", "F3"),
            ("HUD Leonida", "Giu TAB vong sung - giu Q radio (trong xe) - Delete bat/tat"),
            ("Truy na", "H giu de dau hang"),
            ("Mat na", "O bam: deo/thao - giu O: vong phu kien - Shift+O doi"),
            ("Trom xe", "N dap kinh - M cay khoa"),
            ("Vac / tuong tac", "J vac - K cuop - L bat quy - Ctrl ngoi thup - vac nguoi toi cop xe: E > CAT XAC"),
            ("San ban & cau ca", "E lot da - U cau ca - B coi goi thu - I tui do"),
            ("Kho do", "E sau duoi xe / G tu do o nha: keo tha chuot - T bao duong vu khi"),
            ("Tui deo", "Bam I: tui dang luoi (keo tha) - giu I: vong tui do - F7 deo/doi tui"),
            ("Do quy", "E luc soat (chia sung / xac) - app Cho den - E dap tu kinh"),
            ("Ngan hang", "E o ATM - app Ngan hang (F2)"),
            ("Xe om", "F6 bat app - Y nhan / N bo cuoc"),
            ("Thu cung", "F5 ra lenh - E vuot ve"),
            ("NPC", "Y noi chuyen"),
            ("Phi vu", "app Phi vu (hoac End)"),
            ("Cuop ngan hang", "chia sung trong Fleeca - giu E o quay / ket"),
            ("Hieu nang", "F10 bang do - F11 benchmark"),
        };

        private static readonly (string Key, string Desc)[] KnownFeatures =
        {
            ("WeaponSystem.Durability", "Do ben vu khi"),
            ("WeaponSystem.Jamming", "Ket sung"),
            ("WeaponSystem.Recoil", "Do giat"),
            ("WeaponSystem.SwitchDelay", "Tre khi doi vu khi"),
            ("WeaponSystem.WeaponOnBack", "Sung dai deo sau lung"),
            ("TrunkInventory.LoseItemsOnDestroy", "Mat do khi xe bi pha huy"),
        };

        private static readonly string[] Presets = { "Potato", "Low", "Balanced", "High" };
        private static readonly int[] FpsTargets = { 30, 45, 60, 75, 90, 120, 144 };

        private readonly string _iniPath;
        private readonly Keys _menuKey;
        private readonly ObjectPool _pool = new ObjectPool();
        private readonly NativeMenu _main, _modules, _features, _perf, _keys;
        private bool _pendingReload;

        public Main()
        {
            _iniPath = Path.Combine(BaseDirectory, "GtaMods.ini");
            _menuKey = Settings.GetValue("Keys", "Menu", Keys.F8);

            _main = Styled("Trung tam bo mod");
            _modules = Styled("Mod dang cai");
            _features = Styled("Cach choi");
            _perf = Styled("Hieu nang");
            _keys = Styled("Phim tat");
            foreach (NativeMenu m in new[] { _main, _modules, _features, _perf, _keys }) _pool.Add(m);
            foreach (NativeMenu m in new[] { _modules, _features, _perf, _keys }) { m.Parent = _main; m.Shown += (s, e) => Rebuild(); }
            _main.Shown += (s, e) => Rebuild();

            Tick += OnTick;
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
        }

        private static readonly Color Brand = Color.FromArgb(255, 92, 40, 140);

        private static NativeMenu Styled(string subtitle) => new NativeMenu("GTA Mods", subtitle)
        {
            Banner = new ScaledRectangle(PointF.Empty, SizeF.Empty) { Color = Brand },
            MaxItems = 12,
        };

        private void Go(NativeMenu target)
        {
            _pool.HideAll();
            target.Visible = true;
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _menuKey) return;
            if (_pool.AreAnyVisible) _pool.HideAll();
            else Go(_main);
        }

        private void OnTick(object sender, EventArgs e) => _pool.Process();

        // ------------------------------------------------------------------ dựng menu từ file hiện tại

        private void Rebuild()
        {
            ScriptSettings cfg = ScriptSettings.Load(_iniPath);
            Dictionary<string, bool> installed = Perf.Installed;
            int running = 0, total = 0;
            foreach (var kv in installed) { total++; if (kv.Value && !Perf.IsRuntimeDisabled(kv.Key)) running++; }

            // ---- trang chủ
            int mi = _main.SelectedIndex;
            _main.Clear();
            _main.Name = $"{running}/{total} mod dang chay - Preset {Perf.Preset}";
            if (_pendingReload)
            {
                var pending = new NativeItem("~o~Co thay doi chua ap dung~s~", "Nhan Insert de tai lai toan bo script va ap dung.") { AltTitle = "Insert" };
                _main.Add(pending);
            }
            AddLink(_main, "Mod dang cai", "Bat / tat tung mod theo nhom. Tat co hieu luc ngay.", _modules, $"{running}/{total}");
            AddLink(_main, "Cach choi", "Do kho truy na va cac tinh nang ben trong mod.", _features, cfg.GetValue("Gameplay", "WantedDifficulty", "Normal"));
            AddLink(_main, "Hieu nang", "Preset, tu giam tai, FPS muc tieu.", _perf, $"{Perf.Preset}");
            AddLink(_main, "Phim tat", "Bang tra nhanh phim cua tung mod.", _keys);
            _main.Add(new NativeSeparatorItem("He thong"));
            var selfTest = new NativeItem("Tu kiem tra bo mod",
                "Kiem tra mod nao dang chay, thu vien nap dung chua, cac mod co ket noi voi nhau khong. Ghi bao cao ra scripts\\GtaMods-selftest.txt de gui cho nguoi lam mod.");
            selfTest.Activated += (s, e) => SelfTest.Run(BaseDirectory);
            _main.Add(selfTest);
            var uninstall = new NativeItem("Chuan bi go mod an toan",
                "Tat WeaponSystem / TrunkInventory / Economy, rut het tien ngan hang, tra moi vu khi / dan / tien trong cop xe & tu do ve nhan vat. Sau do LUU GAME roi go mod. Nhan 2 lan de xac nhan.");
            uninstall.Activated += (s, e) => PrepareUninstall();
            _main.Add(uninstall);
            if (_main.Items.Count > 0) _main.SelectedIndex = Math.Max(0, Math.Min(_main.Items.Count - 1, mi));

            // ---- module theo nhóm
            int mo = _modules.SelectedIndex;
            _modules.Clear();
            foreach (var (group, mods) in Groups)
            {
                _modules.Add(new NativeSeparatorItem(group));
                foreach (string name in mods)
                {
                    string desc = Array.Find(KnownModules, k => k.Name == name).Desc ?? name;
                    bool enabledInFile = cfg.GetValue("Modules", name, true);
                    bool loaded = installed.TryGetValue(name, out bool on);
                    bool live = loaded && on && !Perf.IsRuntimeDisabled(name);
                    var item = new NativeCheckboxItem(loaded ? name : $"~c~{name}~s~", $"{desc}. " + (!loaded ? $"Chua cai ({name}.dll khong co trong scripts)." : live ? "Dang chay." : "Da tat."), enabledInFile)
                    {
                        AltTitle = !loaded ? "~c~chua cai~s~" : live ? "~g~dang chay~s~" : "~o~da tat~s~",
                        Enabled = loaded,
                    };
                    string module = name;
                    item.CheckboxChanged += (s, e) => { ToggleModule(module, item.Checked, loaded); Rebuild(); };
                    _modules.Add(item);
                }
            }
            if (_modules.Items.Count > 0) _modules.SelectedIndex = Math.Max(0, Math.Min(_modules.Items.Count - 1, mo));

            // ---- phím tắt
            _keys.Clear();
            foreach (var (mod, keys) in KeyHelp) _keys.Add(new NativeItem(mod, keys) { AltTitle = keys.Length > 26 ? keys.Substring(0, 26) + "..." : keys });

            _features.Clear();
            _features.Add(new NativeSeparatorItem("Tinh nang vu khi & do dac"));
            foreach (var (key, desc) in KnownFeatures)
            {
                var item = new NativeCheckboxItem(desc, $"{key} (nhan Insert de ap dung)", cfg.GetValue("Features", key, true));
                string k = key;
                item.CheckboxChanged += (s, e) => { IniEditor.Set(_iniPath, "Features", k, item.Checked ? "true" : "false"); NeedReload(); };
                _features.Add(item);
            }

            string diff = cfg.GetValue("Gameplay", "WantedDifficulty", "Normal");
            string[] diffs = { "Easy", "Normal", "Hard" };
            var diffItem = new NativeListItem<string>("Do kho truy na", "Easy: it ai bao canh sat / Normal / Hard: ai thay cung bao (nhan Insert de ap dung)", diffs)
            {
                SelectedIndex = Math.Max(0, Array.FindIndex(diffs, x => x.Equals(diff, StringComparison.OrdinalIgnoreCase)))
            };
            diffItem.ItemChanged += (s, e) => { IniEditor.Set(_iniPath, "Gameplay", "WantedDifficulty", diffItem.SelectedItem); NeedReload(); };
            _features.Add(new NativeSeparatorItem("Canh sat"));
            _features.Add(diffItem);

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

        private void AddLink(NativeMenu m, string title, string desc, NativeMenu target, string alt = "")
        {
            var item = new NativeItem(title, desc) { AltTitle = alt + "  >" };
            item.Activated += (s, e) => Go(target);
            m.Add(item);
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

        private int _confirmUntil;

        /// <summary>
        /// Trả mọi thứ mod đang giữ (tiền ngân hàng, vũ khí / đạn / tiền trong cốp & tủ) về dữ liệu gốc của game,
        /// để người chơi lưu game rồi gỡ mod mà không mất gì.
        /// </summary>
        private void PrepareUninstall()
        {
            if (Game.GameTime > _confirmUntil)
            {
                _confirmUntil = Game.GameTime + 6000;
                Notification.Show("~o~Nhan lan nua trong 6 giay de xac nhan~s~ chuan bi go mod.");
                return;
            }
            _confirmUntil = 0;

            // 1) Dừng các mod giữ đồ để chúng không cất lại vũ khí / tiền
            string[] holders = { "WeaponSystem", "TrunkInventory", "WeaponLimit" };
            foreach (string m in holders)
            {
                Perf.SetRuntimeDisabled(m, true);
                IniEditor.Set(_iniPath, "Modules", m, "false");
            }
            Wait(300); // cho các mod kịp dừng ở tick kế tiếp

            // 2) Rút hết tiền ngân hàng về ví rồi dừng Economy
            int? bank = ModBus.WithdrawAllBank();
            Perf.SetRuntimeDisabled("Economy", true);
            IniEditor.Set(_iniPath, "Modules", "Economy", "false");

            // 2b) Gom tiền trong két mọi cơ sở kinh doanh (mod Business) về ví
            int? business = ModBus.CollectAllBusinessCash();

            // 3) Trả vũ khí, đạn, tiền trong mọi cốp xe / tủ ở nhà về nhân vật
            GtaMods.Core.SafeUninstall.Result r = GtaMods.Core.SafeUninstall.ReturnAllToPlayer();

            Notification.Show($"~g~Da tra ve nhan vat:~s~ {r.Weapons} vu khi, {r.Ammo} vien dan, ${r.Cash + (bank ?? 0):N0} tien" +
                              (bank.HasValue ? $" (gom ${bank.Value:N0} tu ngan hang)" : "") +
                              (business.HasValue ? $"~n~Tien trong ket cac co so kinh doanh: ${business.Value:N0}. Co so kinh doanh se mat khi go mod." : ""));
            if (r.LootLeft > 0)
                Notification.Show($"~o~Con {r.LootLeft} mon (thit, da, ca...)~s~ khong co trong game goc - hay ban truoc khi go mod.");
            Notification.Show("~b~Buoc tiep:~s~ LUU GAME, roi go cac DLL. Lap lai cho tung nhan vat (Michael / Franklin / Trevor).");
            Rebuild();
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
                lines = IniText.SetValue(lines, section, key, value);
                // Ghi an toàn: ghi file tạm rồi thay thế -> crash giữa chừng không làm hỏng GtaMods.ini
                string tmp = path + ".tmp";
                File.WriteAllLines(tmp, lines);
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                Notification.Show($"~r~Khong ghi duoc GtaMods.ini:~s~ {ex.Message}");
            }
        }
    }
}
