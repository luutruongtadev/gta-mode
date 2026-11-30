using System;
using System.Windows.Forms;
using GTA;
using GtaMods.Shared;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace Trainer
{
    /// <summary>
    /// Menu trainer dùng LemonUI. Mở bằng phím trong Trainer.ini (mặc định F3).
    /// </summary>
    public class Main : Script
    {
        private static readonly string[] Vehicles =
        {
            "adder", "zentorno", "t20", "turismor", "entityxf", "osiris", "kuruma", "sultan", "elegy2",
            "banshee", "comet2", "dominator", "bati", "akuma", "hakuchou", "sanchez", "police", "police3",
            "fbi", "riot", "insurgent", "rhino", "buzzard", "frogger", "maverick", "lazer", "hydra",
            "luxor", "dinghy", "jetmax", "seashark", "bus", "phantom", "dump", "bmx"
        };

        private static readonly (string Name, Vector3 Pos)[] Locations =
        {
            ("Nha Michael", new Vector3(-813.6f, 179.5f, 72.2f)),
            ("Nha Franklin", new Vector3(7.9f, 548.1f, 175.9f)),
            ("Trailer cua Trevor", new Vector3(1982.1f, 3815.8f, 32.3f)),
            ("San bay LS", new Vector3(-1336.0f, -3044.0f, 13.9f)),
            ("Nui Chiliad", new Vector3(501.9f, 5604.0f, 797.9f)),
            ("Bai bien Vespucci", new Vector3(-1388.0f, -1279.0f, 4.3f)),
            ("Maze Bank Tower", new Vector3(-75.0f, -818.0f, 326.2f)),
            ("Fort Zancudo", new Vector3(-2047.0f, 3132.0f, 32.8f)),
            ("San bay Sandy Shores", new Vector3(1747.0f, 3273.0f, 41.1f)),
            ("Paleto Bay", new Vector3(-275.5f, 6635.8f, 7.4f)),
            ("Dai thien van", new Vector3(-425.5f, 1123.6f, 325.9f)),
        };

        private readonly ObjectPool _pool = new ObjectPool();
        private readonly NativeMenu _main;
        private readonly Keys _menuKey;

        // Trạng thái các tùy chọn bật/tắt (áp dụng mỗi frame trong OnTick)
        private bool _godMode, _neverWanted, _infStamina, _superJump, _fastRun, _invisible;
        private bool _vehGod, _vehBoost, _spawnInside = true, _spawnUpgraded;
        private bool _infAmmo, _explosiveAmmo, _fireAmmo, _explosiveMelee;
        private bool _freezeTime, _noTraffic, _slowMo;

        public Main()
        {
            _menuKey = Settings.GetValue("General", "MenuKey", Keys.F3);

            _main = new NativeMenu("Trainer", "Menu chinh");
            _pool.Add(_main);

            BuildPlayerMenu();
            BuildVehicleMenu();
            BuildWeaponMenu();
            BuildWorldMenu();
            BuildTeleportMenu();

            Tick += GtaMods.Shared.Perf.Wrap(this, "Trainer", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) => ResetToggles();
        }

        // ------------------------------------------------------------------ helpers dựng menu

        private NativeMenu Sub(string title, string description)
        {
            var menu = new NativeMenu("Trainer", title);
            _pool.Add(menu);
            NativeSubmenuItem item = _main.AddSubMenu(menu);
            item.Title = title;
            item.Description = description;
            return menu;
        }

        private static void Button(NativeMenu menu, string title, string description, Action action)
        {
            var item = new NativeItem(title, description);
            item.Activated += (s, e) => action();
            menu.Add(item);
        }

        private static void Toggle(NativeMenu menu, string title, string description, bool initial, Action<bool> onChange)
        {
            var item = new NativeCheckboxItem(title, description, initial);
            item.CheckboxChanged += (s, e) => onChange(item.Checked);
            menu.Add(item);
        }

        private static void Choice<T>(NativeMenu menu, string title, string description, T[] values, Action<T> onPick)
        {
            var item = new NativeListItem<T>(title, description, values);
            item.Activated += (s, e) => onPick(item.SelectedItem);
            menu.Add(item);
        }

        // ------------------------------------------------------------------ các menu

        private void BuildPlayerMenu()
        {
            NativeMenu m = Sub("Nhan vat", "Mau, tien, truy na, kha nang dac biet");
            Toggle(m, "Bat tu", "Khong mat mau", _godMode, v => { _godMode = v; if (!v) Game.Player.Character.IsInvincible = false; });
            Toggle(m, "Khong bao gio bi truy na", "Luon giu 0 sao", _neverWanted, v => _neverWanted = v);
            Toggle(m, "The luc vo han", "Chay/boi khong met", _infStamina, v => _infStamina = v);
            Toggle(m, "Sieu nhay", "Nhay rat cao", _superJump, v => _superJump = v);
            Toggle(m, "Chay nhanh", "Toc do chay/boi x1.5", _fastRun, v => { _fastRun = v; SetRunSpeed(v); });
            Toggle(m, "Tang hinh", "Nguoi khac khong thay ban", _invisible, v => { _invisible = v; Game.Player.Character.IsVisible = !v; });
            Button(m, "Hoi mau & giap", "", Actions.Heal);
            Choice(m, "Them tien", "Enter de nhan", new[] { 10_000, 100_000, 1_000_000, 10_000_000 }, Actions.AddMoney);
            Choice(m, "Dat muc truy na", "Enter de ap dung", new[] { 0, 1, 2, 3, 4, 5 }, Actions.SetWanted);
        }

        private void BuildVehicleMenu()
        {
            NativeMenu m = Sub("Xe", "Spawn, sua, nang cap xe");
            Choice(m, "Spawn xe", "Chon xe roi Enter", Vehicles, name => Actions.SpawnVehicle(name, _spawnInside, _spawnUpgraded));
            Button(m, "Spawn theo ten...", "Nhap ten model xe bat ky", () =>
            {
                string name = Game.GetUserInput(WindowTitle.EnterMessage20, "", 20);
                if (!string.IsNullOrWhiteSpace(name)) Actions.SpawnVehicle(name.Trim(), _spawnInside, _spawnUpgraded);
            });
            Toggle(m, "Spawn ngoi luon vao xe", "", _spawnInside, v => _spawnInside = v);
            Toggle(m, "Spawn da nang cap toi da", "", _spawnUpgraded, v => _spawnUpgraded = v);
            Toggle(m, "Xe bat tu", "Xe dang lai khong bi hong", _vehGod, v => _vehGod = v);
            Toggle(m, "Tang toc (Shift)", "Giu Shift khi lai de tang toc", _vehBoost, v => _vehBoost = v);
            Button(m, "Sua & rua xe", "", Actions.RepairVehicle);
            Button(m, "Nang cap toi da", "Do full tat ca bo phan", () => Actions.MaxUpgrade(Actions.CurrentVehicle()));
            Button(m, "Lat xe lai", "", Actions.FlipVehicle);
            Button(m, "Doi mau ngau nhien", "", Actions.RandomColor);
            Button(m, "Xoa xe dang lai", "", Actions.DeleteVehicle);
        }

        private void BuildWeaponMenu()
        {
            NativeMenu m = Sub("Vu khi", "Vu khi va dan");
            Button(m, "Nhan tat ca vu khi", "", Actions.GiveAllWeapons);
            Button(m, "Xoa tat ca vu khi", "", Actions.RemoveAllWeapons);
            Toggle(m, "Dan vo han", "Khong can nap dan", _infAmmo, v =>
            {
                _infAmmo = v;
                Function.Call(Hash.SET_PED_INFINITE_AMMO_CLIP, Game.Player.Character, v);
            });
            Toggle(m, "Dan no", "", _explosiveAmmo, v => _explosiveAmmo = v);
            Toggle(m, "Dan lua", "", _fireAmmo, v => _fireAmmo = v);
            Toggle(m, "Dam no", "Dam tay gay no", _explosiveMelee, v => _explosiveMelee = v);
        }

        private void BuildWorldMenu()
        {
            NativeMenu m = Sub("The gioi", "Thoi gian, thoi tiet, giao thong");
            var hours = new int[24];
            for (int i = 0; i < 24; i++) hours[i] = i;
            Choice(m, "Gio", "Enter de dat gio", hours, Actions.SetHour);
            Toggle(m, "Dong bang thoi gian", "", _freezeTime, v => { _freezeTime = v; Function.Call(Hash.PAUSE_CLOCK, v); });
            Choice(m, "Thoi tiet", "Enter de doi", (Weather[])Enum.GetValues(typeof(Weather)), Actions.SetWeather);
            Toggle(m, "Khong xe & nguoi di duong", "", _noTraffic, v => _noTraffic = v);
            Toggle(m, "Slow motion", "", _slowMo, v => { _slowMo = v; Game.TimeScale = v ? 0.4f : 1f; });
            Button(m, "Don dep khu vuc", "Xoa xe, nguoi, dan quanh ban", Actions.ClearArea);
        }

        private void BuildTeleportMenu()
        {
            NativeMenu m = Sub("Dich chuyen", "Toi diem den hoac dia diem co san");
            Button(m, "Toi diem den (waypoint)", "Dat diem den tren ban do truoc", Actions.TeleportToWaypoint);
            foreach (var (name, pos) in Locations)
            {
                Vector3 p = pos;
                Button(m, name, "", () => Actions.Teleport(p));
            }
        }

        // ------------------------------------------------------------------ vòng lặp

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _menuKey) return;
            if (_pool.AreAnyVisible) _pool.HideAll();
            else _main.Visible = true;
        }

        private void OnTick(object sender, EventArgs e)
        {
            _pool.Process();

            Player player = Game.Player;
            Ped ped = player.Character;

            if (_godMode) ped.IsInvincible = true;
            if (_neverWanted && player.WantedLevel > 0) player.WantedLevel = 0;
            if (_infStamina) Function.Call(Hash.RESTORE_PLAYER_STAMINA, player, 1f);
            if (_superJump) Function.Call(Hash.SET_SUPER_JUMP_THIS_FRAME, player);
            if (_invisible && ped.IsVisible) ped.IsVisible = false;

            if (_explosiveAmmo) Function.Call(Hash.SET_EXPLOSIVE_AMMO_THIS_FRAME, player);
            if (_fireAmmo) Function.Call(Hash.SET_FIRE_AMMO_THIS_FRAME, player);
            if (_explosiveMelee) Function.Call(Hash.SET_EXPLOSIVE_MELEE_THIS_FRAME, player);

            if (_noTraffic)
            {
                Function.Call(Hash.SET_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, 0f);
                Function.Call(Hash.SET_RANDOM_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, 0f);
                Function.Call(Hash.SET_PARKED_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, 0f);
                Function.Call(Hash.SET_PED_DENSITY_MULTIPLIER_THIS_FRAME, 0f);
                Function.Call(Hash.SET_SCENARIO_PED_DENSITY_MULTIPLIER_THIS_FRAME, 0f, 0f);
            }

            Vehicle veh = ped.CurrentVehicle;
            if (veh != null && veh.Exists())
            {
                if (_vehGod)
                {
                    veh.IsInvincible = true;
                    veh.CanTiresBurst = false;
                    if (veh.EngineHealth < 1000f) veh.Repair();
                }
                if (_vehBoost && veh.Driver == ped && Game.IsKeyPressed(Keys.ShiftKey))
                    veh.ApplyForceRelative(new Vector3(0f, 0.6f, 0f));
            }
        }

        private static void SetRunSpeed(bool fast)
        {
            float mult = fast ? 1.49f : 1f; // 1.49 là giới hạn của game
            Function.Call(Hash.SET_RUN_SPRINT_MULTIPLIER_FOR_PLAYER, Game.Player, mult);
            Function.Call(Hash.SET_SWIM_MULTIPLIER_FOR_PLAYER, Game.Player, mult);
        }

        private void ResetToggles()
        {
            Ped ped = Game.Player.Character;
            ped.IsInvincible = false;
            ped.IsVisible = true;
            SetRunSpeed(false);
            Function.Call(Hash.SET_PED_INFINITE_AMMO_CLIP, ped, false);
            Function.Call(Hash.PAUSE_CLOCK, false);
            Game.TimeScale = 1f;
        }
    }
}
