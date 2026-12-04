using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace HuntingFishing
{
    /// <summary>
    /// Săn bắn: hạ thú -> lại gần nhấn E để lột da, lấy thịt.
    /// Chất lượng da phụ thuộc vũ khí và phát bắn: súng trường/bắn tỉa + headshot = hoàn hảo; nổ/xe cán = hỏng.
    /// Còi gọi thú: dụ thú tới gần (nếu cài WildAnimals thì WildAnimals sinh thú, ngược lại mod tự sinh).
    /// </summary>
    internal sealed class Hunting
    {
        private sealed class Species
        {
            public string Name;
            public int Meat;       // giá thịt
            public int Pelt;       // giá da hoàn hảo (0 = không có da)
            public bool Livestock; // gia súc của người ta -> giết là phạm tội
            public float MeatKg = 3f, PeltKg = 2f;
        }

        private static readonly Dictionary<string, Species> Table = new Dictionary<string, Species>
        {
            ["a_c_deer"] = new Species { Name = "Huou", Meat = 120, Pelt = 300, MeatKg = 4, PeltKg = 3 },
            ["a_c_boar"] = new Species { Name = "Lon rung", Meat = 100, Pelt = 250, MeatKg = 4, PeltKg = 3 },
            ["a_c_mtlion"] = new Species { Name = "Bao su tu", Meat = 60, Pelt = 1200, MeatKg = 3, PeltKg = 4 },
            ["a_c_panther"] = new Species { Name = "Bao den", Meat = 60, Pelt = 2000, MeatKg = 3, PeltKg = 4 },
            ["a_c_coyote"] = new Species { Name = "Soi dong co", Meat = 40, Pelt = 250, MeatKg = 2, PeltKg = 1.5f },
            ["a_c_rabbit_01"] = new Species { Name = "Tho", Meat = 20, Pelt = 90, MeatKg = 1, PeltKg = 0.5f },
            ["a_c_rabbit_02"] = new Species { Name = "Tho", Meat = 20, Pelt = 90, MeatKg = 1, PeltKg = 0.5f },
            ["a_c_chickenhawk"] = new Species { Name = "Dieu hau", Meat = 15, Pelt = 120, MeatKg = 0.5f, PeltKg = 0.3f },
            ["a_c_cormorant"] = new Species { Name = "Chim coc", Meat = 15, Pelt = 80, MeatKg = 0.5f, PeltKg = 0.3f },
            ["a_c_crow"] = new Species { Name = "Qua", Meat = 5, Pelt = 20, MeatKg = 0.3f, PeltKg = 0.2f },
            ["a_c_pigeon"] = new Species { Name = "Bo cau", Meat = 8, Pelt = 0, MeatKg = 0.3f },
            ["a_c_seagull"] = new Species { Name = "Mong bien", Meat = 5, Pelt = 15, MeatKg = 0.3f, PeltKg = 0.2f },
            ["a_c_sharktiger"] = new Species { Name = "Ca map ho", Meat = 400, Pelt = 0, MeatKg = 10 },
            ["a_c_sharkhammer"] = new Species { Name = "Ca map dau bua", Meat = 350, Pelt = 0, MeatKg = 10 },
            ["a_c_cow"] = new Species { Name = "Bo", Meat = 200, Pelt = 150, Livestock = true, MeatKg = 8, PeltKg = 4 },
            ["a_c_pig"] = new Species { Name = "Lon nha", Meat = 150, Pelt = 0, Livestock = true, MeatKg = 5 },
            ["a_c_hen"] = new Species { Name = "Ga", Meat = 30, Pelt = 0, Livestock = true, MeatKg = 1 },
        };

        private static readonly string[] QualityNames = { "~r~Hong", "~o~Kem", "~y~Tot", "~g~Hoan hao" };
        private static readonly float[] QualityMult = { 0f, 0.35f, 0.65f, 1f };

        private static readonly Dictionary<string, string> WildZones = new Dictionary<string, string>
        {
            ["MTCHIL"] = "forest", ["MTGORDO"] = "forest", ["MTJOSE"] = "forest", ["CMSW"] = "forest", ["PALFOR"] = "forest",
            ["CANNY"] = "forest", ["TONGVAH"] = "forest", ["TONGVAV"] = "forest", ["TATAMO"] = "forest", ["PALHIGH"] = "forest",
            ["SANCHIA"] = "forest", ["CHIL"] = "forest", ["NCHU"] = "forest", ["GREATC"] = "forest", ["BRADP"] = "forest", ["CCREAK"] = "forest",
            ["DESRT"] = "desert", ["GRAPES"] = "desert", ["HARMO"] = "desert", ["RTRAK"] = "desert", ["ZQ_UAR"] = "desert",
            ["LAGO"] = "swamp", ["ZANCUDO"] = "swamp", ["ALAMO"] = "swamp", ["ISHEIST"] = "island",
        };

        private readonly LootBag _inv;
        private readonly bool _requireKnife;
        private readonly int _callCooldownMs;
        private readonly HashSet<int> _skinned = new HashSet<int>();
        private readonly List<(Ped ped, Blip blip, int blipUntil, bool own)> _called = new List<(Ped, Blip, int, bool)>();
        private int _nextCall;

        public Hunting(LootBag inv, bool requireKnife, int callCooldownMs)
        {
            _inv = inv;
            _requireKnife = requireKnife;
            _callCooldownMs = callCooldownMs;
        }

        // ------------------------------------------------------------------ lột da

        // Cache: tìm xác thú mỗi 250ms; mỗi frame chỉ hiện gợi ý & bắt phím
        private Ped _carcass;
        private Species _carcassSpecies;
        private int _carcassQuality;
        private string _carcassHelp;
        private int _nextSearch, _nextCalledUpdate;

        public void Update()
        {
            if (_called.Count > 0 && ModUtil.Every(ref _nextCalledUpdate, 500)) UpdateCalled();

            Ped player = ModUtil.PlayerPed;
            if (player.IsInVehicle() || player.IsDead) { _carcass = null; return; }

            if (ModUtil.Every(ref _nextSearch, 250)) FindCarcass(player);
            if (_carcass == null || !_carcass.Exists()) return;

            Ped carcass = _carcass;
            Species sp = _carcassSpecies;
            int quality = _carcassQuality;

            ModUtil.HelpText(_carcassHelp);
            if (!Game.IsControlJustPressed(GTA.Control.Context)) return;

            bool hasKnife = player.Weapons.HasWeapon(WeaponHash.Knife) || player.Weapons.HasWeapon(WeaponHash.SwitchBlade) ||
                            player.Weapons.HasWeapon(WeaponHash.Machete);
            if (_requireKnife && !hasKnife) { Notification.Show("~r~Can co dao (Knife/Machete) de lot da."); return; }

            if (!Skin(player, carcass, hasKnife ? 3000 : 6000)) return;

            if (_skinned.Count > 500) _skinned.Clear();   // giới hạn bộ nhớ
            _skinned.Add(carcass.Handle);
            _carcass = null;
            var items = new List<Item>();
            int meat = quality == 0 ? sp.Meat / 2 : sp.Meat;
            items.Add(new Item { Kind = ItemKind.Meat, Name = $"Thit {sp.Name}", Value = meat, Kg = sp.MeatKg });
            if (sp.Pelt > 0 && quality > 0)
                items.Add(new Item { Kind = ItemKind.Pelt, Name = $"Da {sp.Name} ({StripColor(QualityNames[quality])})",
                                     Value = (int)(sp.Pelt * QualityMult[quality]), Kg = sp.PeltKg });

            // Cất vào kho đồ chung: người -> cốp xe / khoang thuyền gần; không đâu vừa thì bỏ lại
            var lines = new List<string>();
            bool lost = false;
            foreach (Item it in items)
            {
                string where = _inv.Store(it);
                if (where == null) { lost = true; continue; }
                lines.Add($"{it.Name} ~g~${it.Value}~s~" + (where == "tui" ? "" : $" ~b~-> {where}~s~"));
            }
            Notification.Show((lines.Count > 0 ? "Thu duoc: " + string.Join(", ", lines) : "~r~Khong mang theo duoc gi.") +
                              (lost ? "~n~~r~Qua nang, phai bo lai mot phan.~s~ Hay ban bot / cat vao cop xe." : "") +
                              $"~n~Dang mang {_inv.WeightText}");

            if (sp.Livestock) ModBus.ReportCrime("Giet gia suc", 1, carcass.Position, false);
            carcass.Delete();
        }

        private void FindCarcass(Ped player)
        {
            Ped found = null;
            Vector3 pos = player.Position;
            foreach (Ped p in SharedScan.Peds(2.5f))
            {
                if (!p.Exists() || !p.IsDead || p.IsHuman || _skinned.Contains(p.Handle)) continue;
                if (!ModelKeys.ContainsKey(p.Model.Hash) || p.Position.DistanceTo(pos) > 2.5f) continue;
                found = p;
                break;
            }
            if (found == _carcass) return;
            _carcass = found;
            if (found == null) return;

            _carcassSpecies = Table[ModelName(found)];
            bool byPlayer = KilledByPlayer(found, out bool roadkill);
            _carcassQuality = byPlayer ? Quality(found, roadkill) : 1;
            _carcassHelp = $"Nhan ~INPUT_CONTEXT~ de lot da {_carcassSpecies.Name} (chat luong: {QualityNames[_carcassQuality]}~s~)";
        }

        private static string StripColor(string s) => s.Length > 3 && s[0] == '~' ? s.Substring(3) : s;

        private static Dictionary<int, string> _modelKeys;

        /// <summary>hash model -> tên model, tính một lần.</summary>
        private static Dictionary<int, string> ModelKeys
        {
            get
            {
                if (_modelKeys != null) return _modelKeys;
                _modelKeys = new Dictionary<int, string>();
                foreach (string key in Table.Keys) _modelKeys[Game.GenerateHash(key)] = key;
                return _modelKeys;
            }
        }

        private static string ModelName(Ped p) => ModelKeys.TryGetValue(p.Model.Hash, out string k) ? k : "";

        private static bool KilledByPlayer(Ped carcass, out bool roadkill)
        {
            Ped player = ModUtil.PlayerPed;
            int src = Function.Call<int>(Hash.GET_PED_SOURCE_OF_DEATH, carcass);
            Vehicle last = player.LastVehicle;
            roadkill = last != null && src == last.Handle;
            return src == player.Handle || roadkill;
        }

        private static int Quality(Ped carcass, bool roadkill)
        {
            if (roadkill) return 0;
            uint cause = Function.Call<uint>(Hash.GET_PED_CAUSE_OF_DEATH, carcass);
            uint group = Function.Call<uint>(Hash.GET_WEAPONTYPE_GROUP, cause);

            var bone = new OutputArgument();
            bool headshot = Function.Call<bool>(Hash.GET_PED_LAST_DAMAGE_BONE, carcass, bone) && bone.GetResult<int>() == 31086;

            if (group == (uint)Game.GenerateHash("GROUP_SNIPER") || group == (uint)Game.GenerateHash("GROUP_RIFLE"))
                return headshot ? 3 : 2;
            if (group == (uint)Game.GenerateHash("GROUP_PISTOL"))
                return headshot ? 2 : 1;
            if (cause == (uint)WeaponHash.Knife || cause == (uint)WeaponHash.SwitchBlade || cause == (uint)WeaponHash.Machete)
                return 2;
            if (group == (uint)Game.GenerateHash("GROUP_HEAVY") || group == (uint)Game.GenerateHash("GROUP_THROWN") ||
                cause == (uint)Game.GenerateHash("WEAPON_EXPLOSION") || cause == (uint)Game.GenerateHash("WEAPON_FIRE") ||
                cause == (uint)Game.GenerateHash("WEAPON_RUN_OVER_BY_CAR") || cause == (uint)Game.GenerateHash("WEAPON_RAMMED_BY_CAR"))
                return 0;
            return 1; // shotgun, tiểu liên, súng máy, đánh tay...
        }

        private static bool Skin(Ped player, Ped carcass, int durationMs)
        {
            const string dict = "amb@medic@standing@tendtodead@idle_a";
            player.Task.TurnTo(carcass, 600);
            Script.Wait(600);
            if (ModUtil.RequestAnimDict(dict))
                player.Task.PlayAnimation(dict, "idle_a", 4f, durationMs, AnimationFlags.Loop);

            int end = Game.GameTime + durationMs;
            while (Game.GameTime < end)
            {
                Game.DisableAllControlsThisFrame();
                Game.EnableControlThisFrame(GTA.Control.LookLeftRight);
                Game.EnableControlThisFrame(GTA.Control.LookUpDown);
                if (player.IsDead || !carcass.Exists() || player.Position.DistanceTo(carcass.Position) > 3f)
                {
                    player.Task.ClearAll();
                    return false;
                }
                ProgressUI.Bar("DANG LOT DA", 1f - (end - Game.GameTime) / (float)Math.Max(1, durationMs));
                Script.Yield();
            }
            player.Task.ClearAll();
            return true;
        }

        // ------------------------------------------------------------------ còi gọi thú

        public void UseCall()
        {
            Ped player = ModUtil.PlayerPed;
            if (player.IsInVehicle()) return;
            if (Game.GameTime < _nextCall)
            {
                Notification.Show($"Coi goi thu can nghi them {(_nextCall - Game.GameTime) / 1000}s.");
                return;
            }
            if (!WildZones.TryGetValue(ModUtil.ZoneAt(player.Position), out string biome))
            {
                Notification.Show("~o~O day khong co thu hoang.~s~ Hay len nui, vao rung, sa mac hoac dam lay.");
                return;
            }
            _nextCall = Game.GameTime + _callCooldownMs;

            string model = PickAnimal(biome);
            Vector3 pos = ModUtil.RandomGroundPoint(player.Position, 70f, 100f);
            if (pos == Vector3.Zero) { Notification.Show("Khong co tieng dap lai..."); return; }

            Ped animal = ModBus.RequestAnimal(model, pos);   // ưu tiên để WildAnimals sinh & quản lý
            bool own = false;
            if (animal == null)
            {
                animal = ModUtil.SpawnPed(model, pos, (float)ModUtil.Rng.NextDouble() * 360f);
                own = true;
                if (animal == null) return;
                animal.IsPersistent = true;
            }

            // Thú bị dụ đi về phía tiếng còi
            Vector3 lure = player.Position + (pos - player.Position).Normalized * 25f;
            animal.Task.GoTo(lure);

            Blip blip = animal.AddBlip();
            blip.Color = BlipColor.Yellow;
            blip.Scale = 0.6f;
            blip.Name = "Dau vet thu";
            _called.Add((animal, blip, Game.GameTime + 20_000, own));
            ReportOwnSpawned();

            ModUtil.Speak(player, "GENERIC_HI");
            Notification.Show(ModBus.WildAnimalsInstalled
                ? "Ban thoi coi goi thu... ~y~co tieng dong trong bui ram.~s~"
                : "Ban thoi coi goi thu... ~y~co tieng dong trong bui ram.~s~~n~(Cai them WildAnimals de thu hoang co hanh vi day du)");
        }

        private static string PickAnimal(string biome)
        {
            int r = ModUtil.Rng.Next(100);
            switch (biome)
            {
                case "forest": return r < 55 ? "a_c_deer" : r < 80 ? "a_c_boar" : r < 92 ? "a_c_mtlion" : "a_c_coyote";
                case "desert": return r < 50 ? "a_c_coyote" : r < 85 ? "a_c_rabbit_01" : "a_c_mtlion";
                case "swamp": return r < 60 ? "a_c_boar" : r < 85 ? "a_c_deer" : "a_c_cormorant";
                case "island": return r < 70 ? "a_c_panther" : "a_c_boar";
                default: return "a_c_deer";
            }
        }

        private void UpdateCalled()
        {
            Ped player = ModUtil.PlayerPed;
            for (int i = _called.Count - 1; i >= 0; i--)
            {
                var c = _called[i];
                bool gone = c.ped == null || !c.ped.Exists();
                if (!gone && c.blip != null && c.blip.Exists() && (Game.GameTime > c.blipUntil || c.ped.IsDead)) c.blip.Delete();

                bool far = !gone && c.ped.Position.DistanceTo(player.Position) > 200f;
                if (gone || far || (Game.GameTime > c.blipUntil && !c.own))
                {
                    if (c.blip != null && c.blip.Exists()) c.blip.Delete();
                    if (!gone && c.own)
                    {
                        if (far && !c.ped.IsOnScreen) c.ped.Delete(); else c.ped.MarkAsNoLongerNeeded();
                    }
                    _called.RemoveAt(i);
                    ReportOwnSpawned();
                }
            }
        }

        private void ReportOwnSpawned()
        {
            int n = 0;
            for (int i = 0; i < _called.Count; i++) if (_called[i].own) n++;
            Perf.SetSpawned("HuntingFishing", n);
        }

        public void Cleanup()
        {
            foreach (var c in _called)
            {
                if (c.blip != null && c.blip.Exists()) c.blip.Delete();
                if (c.own && c.ped != null && c.ped.Exists()) c.ped.MarkAsNoLongerNeeded();
            }
            _called.Clear();
        }
    }
}
