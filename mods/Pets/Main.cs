using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;
using LemonUI;
using LemonUI.Menus;
using CoreInv = GtaMods.Core.Inventory;

namespace Pets
{
    /// <summary>
    /// Thú cưng (chó / mèo):
    ///  - Gặp chó, mèo ngoài đường: E để vuốt ve, F5 -> cho ăn. Đủ thân (50) thì nhận nuôi được.
    ///  - F5: đi theo / ngồi chờ / tấn công mục tiêu đang ngắm / về nhà / gọi tới / cho ăn / vuốt ve.
    ///  - Thú cưng tự lao vào kẻ đang đánh bạn. Đói theo ngày; cho ăn thịt / cá trong kho đồ chung.
    ///  - Thân thiết càng cao càng nghe lời. Chết thì hôm sau bác sĩ thú y cứu về (tốn tiền).
    ///  - Lên xe: thú cưng "lên xe theo" (tạm ẩn), xuống xe thì xuất hiện bên cạnh.
    /// Tối đa 1 thú cưng; được tính vào ngân sách NPC chung. Không nhận nuôi Chop (chó cốt truyện của Franklin).
    /// </summary>
    public class Main : Script
    {
        private const string ModName = "Pets";

        private readonly Keys _menuKey;
        private readonly ObjectPool _pool = new ObjectPool();
        private readonly NativeMenu _menu;
        private readonly Random _rng = new Random();

        private string _character;
        private Pet _pet;
        private Ped _ped;
        private bool _hiddenInCar;
        private int _nextCheck, _nextDefend, _lastPetting;
        private readonly Dictionary<int, int> _strayTrust = new Dictionary<int, int>();
        private Ped _nearStray;

        public Main()
        {
            _menuKey = Settings.GetValue("Keys", "Menu", Keys.F5);
            _menu = new NativeMenu("Thu cung", "");
            _pool.Add(_menu);

            ModBus.RegisterPhoneApp("pets", "Thu cung", unchecked((int)0xFFD2691E), PhoneItems);

            Tick += Perf.Wrap(this, ModName, OnTick);
            KeyDown += Perf.WrapKey(ModName, OnKeyDown);
            Aborted += (s, e) => { ModBus.UnregisterPhoneApp("pets"); Save(); SaveManager.Flush(); Despawn(); };
        }

        // ------------------------------------------------------------------ dữ liệu

        private void EnsureCharacter()
        {
            string who = Character.Current;
            if (who == _character) return;
            Save();
            Despawn();
            _character = who;
            _pet = PetSim.Parse(SaveManager.Get(ModName, who, ""));
        }

        private void Save()
        {
            if (_character == null) return;
            SaveManager.Set(ModName, _character, _pet == null ? "" : PetSim.Serialize(_pet));
        }

        private int Today() => (int)(World.CurrentDate.Date - new DateTime(2000, 1, 1)).TotalDays;

        // ------------------------------------------------------------------ vòng lặp

        private void OnTick(object sender, EventArgs e)
        {
            _pool.Process();
            EnsureCharacter();
            Ped player = ModUtil.PlayerPed;
            if (ModUtil.ShouldPause() || player.IsDead) return;

            if (ModUtil.Every(ref _nextCheck, 500))
            {
                DailyUpdate();
                ManageEntity(player);
                FindStray(player);
                SaveManager.Tick();
            }
            if (_ped != null && ModUtil.Every(ref _nextDefend, 1000)) Defend(player);

            if (_pool.AreAnyVisible || player.IsInVehicle()) return;

            // E: vuốt ve thú cưng của mình hoặc chó mèo ngoài đường
            if (ModUtil.IsAlive(_ped) && _ped.Position.DistanceTo(player.Position) < 2f)
            {
                ModUtil.HelpText($"~INPUT_CONTEXT~ Vuot ve {_pet.Name}  ·  ~b~{_menuKey}~s~ ra lenh");
                if (Game.IsControlJustPressed(GTA.Control.Context)) PetAnimal(_ped, own: true);
            }
            else if (_nearStray != null && _nearStray.Exists())
            {
                int trust = _strayTrust.TryGetValue(_nearStray.Handle, out int t) ? t : 0;
                ModUtil.HelpText(trust >= PetSim.AdoptTrust
                    ? $"No da quen ban! ~b~{_menuKey}~s~: nhan nuoi"
                    : $"~INPUT_CONTEXT~ Vuot ve (than thiet {trust}/{PetSim.AdoptTrust})  ·  ~b~{_menuKey}~s~: cho an");
                if (Game.IsControlJustPressed(GTA.Control.Context)) PetAnimal(_nearStray, own: false);
            }
        }

        private void DailyUpdate()
        {
            if (_pet == null) return;
            int today = Today();
            if (_pet.LastDay < 0) { _pet.LastDay = today; Save(); return; }
            if (today <= _pet.LastDay) return;

            int days = Math.Min(7, today - _pet.LastDay);
            if (_pet.Dead)
            {
                // Bác sĩ thú y cứu về sau một ngày
                int bill = Math.Min(PetSim.VetBill, Game.Player.Money);
                Game.Player.Money -= bill;
                _pet.Dead = false;
                _pet.Hunger = 50;
                _pet.Mode = PetMode.Home;
                Notification.Show($"~b~Bac si thu y:~s~ {_pet.Name} da khoe lai (vien phi ${bill}). F5 -> Goi toi de dua ve.");
            }
            else for (int i = 0; i < days; i++) PetSim.DayStep(_pet);
            _pet.LastDay = today;
            if (_pet.Hunger >= 70) Notification.Show($"~o~{_pet.Name} dang doi!~s~ F5 -> Cho an (can thit / ca trong tui).");
            Save();
        }

        // ------------------------------------------------------------------ xuất hiện / ẩn

        private void ManageEntity(Ped player)
        {
            if (_pet == null || _pet.Dead || _pet.Mode == PetMode.Home) { Despawn(); return; }

            if (_ped != null && _ped.Exists() && _ped.IsDead)
            {
                _pet.Dead = true;
                Save();
                Notification.Show($"~r~{_pet.Name} da bi thuong nang!~s~ Bac si thu y se cuu ve vao ngay mai.");
                Despawn();
                return;
            }

            // Lên xe: tạm ẩn; xuống xe: xuất hiện bên cạnh
            if (player.IsInVehicle())
            {
                if (ModUtil.IsAlive(_ped) && _pet.Mode == PetMode.Follow && _ped.Position.DistanceTo(player.Position) < 8f)
                {
                    Despawn();
                    _hiddenInCar = true;
                }
                return;
            }

            if (!ModUtil.IsAlive(_ped) && (_pet.Mode == PetMode.Follow || _hiddenInCar)) Spawn(player.Position - player.ForwardVector * 1.5f);
            _hiddenInCar = false;

            // Lạc quá xa khi đang đi theo -> chạy về
            if (ModUtil.IsAlive(_ped) && _pet.Mode == PetMode.Follow && _ped.Position.DistanceTo(player.Position) > 60f && !_ped.IsOnScreen)
                _ped.Position = player.Position - player.ForwardVector * 2f;
        }

        private void Spawn(Vector3 pos)
        {
            if (!Perf.TryReserveSpawn(1, essential: true)) return;
            float z = World.GetGroundHeight(pos + new Vector3(0, 0, 1.5f));
            if (z > 0) pos.Z = z;
            _ped = ModUtil.SpawnPed(_pet.Model, pos, ModUtil.PlayerPed.Heading);
            if (_ped == null) return;
            MakeCompanion(_ped);
            Perf.SetSpawned(ModName, 1);
        }

        private void MakeCompanion(Ped p)
        {
            Ped player = ModUtil.PlayerPed;
            p.IsPersistent = true;
            p.RelationshipGroup = player.RelationshipGroup;
            p.BlockPermanentEvents = false;
            p.CanRagdoll = true;
            if (_pet.Mode == PetMode.Follow && !player.PedGroup.Contains(p)) player.PedGroup.Add(p, false);
            Blip b = p.AttachedBlip ?? p.AddBlip();
            b.Color = BlipColor.Blue;
            b.Scale = 0.6f;
            b.Name = _pet.Name;
        }

        private void Despawn()
        {
            if (_ped != null && _ped.Exists())
            {
                if (_ped.AttachedBlip != null && _ped.AttachedBlip.Exists()) _ped.AttachedBlip.Delete();
                _ped.LeaveGroup();
                _ped.Delete();
            }
            _ped = null;
            Perf.SetSpawned(ModName, 0);
        }

        // ------------------------------------------------------------------ bảo vệ chủ

        private void Defend(Ped player)
        {
            if (!ModUtil.IsAlive(_ped) || _pet.Mode != PetMode.Follow || _ped.IsInCombat) return;
            foreach (Ped p in SharedScan.Peds(25f))
            {
                if (!ModUtil.IsAlive(p) || p == _ped || p.IsPlayer) continue;
                if (!Function.Call<bool>(Hash.IS_PED_IN_COMBAT, p, player)) continue;
                _ped.Task.FightAgainst(p);
                return;
            }
        }

        // ------------------------------------------------------------------ chó mèo ngoài đường

        private void FindStray(Ped player)
        {
            _nearStray = null;
            if (player.IsInVehicle()) return;
            foreach (Ped p in SharedScan.Peds(2.5f))
            {
                if (!ModUtil.IsAlive(p) || p == _ped || p.IsHuman) continue;
                if (!IsAdoptable(p.Model.Hash)) continue;
                if (p.Position.DistanceTo(player.Position) > 2.5f) continue;
                _nearStray = p;
                return;
            }
        }

        private static bool IsAdoptable(int hash)
        {
            if (hash == Game.GenerateHash(PetSim.CatModel)) return true;
            foreach (string m in PetSim.DogModels) if (Game.GenerateHash(m) == hash) return true;
            return false; // không gồm a_c_chop (chó cốt truyện)
        }

        private static string ModelName(int hash)
        {
            if (hash == Game.GenerateHash(PetSim.CatModel)) return PetSim.CatModel;
            foreach (string m in PetSim.DogModels) if (Game.GenerateHash(m) == hash) return m;
            return PetSim.DogModels[0];
        }

        private void PetAnimal(Ped animal, bool own)
        {
            if (Game.GameTime - _lastPetting < 3000) return;
            _lastPetting = Game.GameTime;
            Ped player = ModUtil.PlayerPed;
            player.Task.TurnTo(animal, 800);
            animal.Task.TurnTo(player, 800);
            const string dict = "creatures@rottweiler@tricks@";
            if (ModUtil.RequestAnimDict(dict))
            {
                player.Task.PlayAnimation(dict, "petting_franklin", 4f, 3000, AnimationFlags.None);
                if (animal.Model.Hash == Game.GenerateHash("a_c_rottweiler"))
                    animal.Task.PlayAnimation(dict, "petting_chop", 4f, 3000, AnimationFlags.None);
            }
            if (own)
            {
                PetSim.Petting(_pet);
                Save();
                Notification.Show($"{_pet.Name} vui ve. Than thiet {_pet.Affection}/100.");
            }
            else
            {
                int t = Math.Min(100, (_strayTrust.TryGetValue(animal.Handle, out int v) ? v : 0) + 25);
                _strayTrust[animal.Handle] = t;
                animal.Task.ClearAll();
                animal.Task.StandStill(5000);
                if (_strayTrust.Count > 100) _strayTrust.Clear();
            }
        }

        // ------------------------------------------------------------------ menu F5

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _menuKey) return;
            if (_pool.AreAnyVisible) { _pool.HideAll(); return; }
            if (ModUtil.ShouldPause()) return;
            EnsureCharacter();
            BuildMenu();
            _menu.Visible = true;
        }

        private Container Bag() => WeaponRules.PlayerContainer?.Invoke() ?? CoreInv.TryGetLoaded(CoreInv.PlayerContainerId(Character.Current));

        private ItemStack FindFood()
        {
            Container bag = Bag();
            return bag?.Items.FirstOrDefault(i => i.Id == CoreInv.MeatId || i.Id == CoreInv.FishId);
        }

        private void BuildMenu()
        {
            _menu.Clear();
            Ped player = ModUtil.PlayerPed;

            // Chó mèo ngoài đường đang đứng gần
            if (_nearStray != null && _nearStray.Exists())
            {
                int trust = _strayTrust.TryGetValue(_nearStray.Handle, out int t) ? t : 0;
                Ped stray = _nearStray;
                _menu.Add(new NativeSeparatorItem("Thu dung gan ban"));
                var feed = new NativeItem("Cho an", "Dung 1 mon thit / ca trong tui. Than thiet +50.") { Enabled = FindFood() != null };
                feed.Activated += (o, a) =>
                {
                    ItemStack food = FindFood();
                    if (food == null) return;
                    CoreInv.RemoveStack(Bag(), food);
                    _strayTrust[stray.Handle] = Math.Min(100, trust + 50);
                    stray.Task.StandStill(5000);
                    Notification.Show("No an ngon lanh va vay duoi.");
                    _menu.Visible = false;
                };
                _menu.Add(feed);
                var adopt = new NativeItem("Nhan nuoi", trust >= PetSim.AdoptTrust ? "Thanh thu cung cua ban." : $"Can than thiet {PetSim.AdoptTrust} (hien {trust}). Vuot ve hoac cho an.")
                { Enabled = trust >= PetSim.AdoptTrust };
                adopt.Activated += (o, a) => Adopt(stray);
                _menu.Add(adopt);
            }

            if (_pet == null)
            {
                _menu.Name = "Chua co thu cung";
                _menu.Add(new NativeItem("Cach nhan nuoi", "Tim cho / meo ngoai duong (khu dan cu, cong vien), vuot ve (E) hoac cho an (F5) toi khi than thiet 50."));
                return;
            }

            _menu.Name = $"{_pet.Name} - than {_pet.Affection} - doi {_pet.Hunger}";
            if (_pet.Dead) { _menu.Add(new NativeItem($"{_pet.Name} dang o bac si thu y", "Se ve vao ngay mai.")); return; }

            AddCmd("Di theo", "Theo ban, tu bao ve ban", () =>
            {
                _pet.Mode = PetMode.Follow;
                if (ModUtil.IsAlive(_ped)) { _ped.Task.ClearAll(); MakeCompanion(_ped); }
            });
            AddCmd("Ngoi cho o day", "Dung yen tai cho", () =>
            {
                _pet.Mode = PetMode.Stay;
                if (ModUtil.IsAlive(_ped)) { _ped.LeaveGroup(); _ped.Task.ClearAll(); _ped.Task.StandStill(-1); }
            });
            AddCmd("Tan cong muc tieu dang ngam", "Ngam vao ai do roi chon", () =>
            {
                Ped target = Game.Player.TargetedEntity as Ped;
                if (!ModUtil.IsAlive(target) || !ModUtil.IsAlive(_ped)) { Notification.Show("Hay ngam vao muc tieu truoc."); return; }
                _ped.Task.FightAgainst(target);
            });
            AddCmd("Goi toi", "Xuat hien / chay toi canh ban", () =>
            {
                _pet.Mode = PetMode.Follow;
                if (!ModUtil.IsAlive(_ped)) Spawn(player.Position - player.ForwardVector * 1.5f);
                else { _ped.Position = player.Position - player.ForwardVector * 1.5f; MakeCompanion(_ped); }
            }, needObey: false);
            AddCmd("Ve nha", "An di (van giu ho so)", () => { _pet.Mode = PetMode.Home; Despawn(); }, needObey: false);

            var feedPet = new NativeItem("Cho an", "Dung 1 mon thit / ca trong tui (san ban / cau ca).") { Enabled = FindFood() != null, AltTitle = $"doi {_pet.Hunger}" };
            feedPet.Activated += (o, a) =>
            {
                ItemStack food = FindFood();
                if (food == null) return;
                float kg = CoreInv.StackWeight(food);
                CoreInv.RemoveStack(Bag(), food);
                PetSim.Feed(_pet, kg);
                Save();
                Notification.Show($"{_pet.Name} an no. Doi {_pet.Hunger}, than {_pet.Affection}.");
                _menu.Visible = false;
            };
            _menu.Add(feedPet);

            var release = new NativeItem("Tha di", "Khong nuoi nua (mat ho so).");
            release.Activated += (o, a) =>
            {
                if (ModUtil.IsAlive(_ped)) { _ped.LeaveGroup(); _ped.Task.WanderAround(); _ped.MarkAsNoLongerNeeded(); _ped = null; }
                _pet = null;
                Save();
                Perf.SetSpawned(ModName, 0);
                _menu.Visible = false;
            };
            _menu.Add(release);
        }

        /// <summary>Ứng dụng "Thu cung" trong điện thoại F2.</summary>
        private List<Tuple<string, string, Action>> PhoneItems()
        {
            EnsureCharacter();
            var l = new List<Tuple<string, string, Action>>();
            if (_pet == null)
            {
                l.Add(Tuple.Create("Chua co thu cung", "Vuot ve (E) / cho an (F5) cho meo ngoai duong toi than 50 roi nhan nuoi", (Action)null));
                return l;
            }
            l.Add(Tuple.Create(_pet.Name, _pet.Dead ? "Dang o bac si thu y" : $"Than thiet {_pet.Affection}/100 - doi {_pet.Hunger}/100", (Action)null));
            if (_pet.Dead) return l;
            Ped player = ModUtil.PlayerPed;
            l.Add(Tuple.Create("Goi toi", "Xuat hien / chay toi canh ban", (Action)(() =>
            {
                _pet.Mode = PetMode.Follow;
                if (!ModUtil.IsAlive(_ped)) Spawn(player.Position - player.ForwardVector * 1.5f);
                else { _ped.Position = player.Position - player.ForwardVector * 1.5f; MakeCompanion(_ped); }
                Save();
            })));
            l.Add(Tuple.Create("Di theo", "Theo ban, tu bao ve ban", (Action)(() =>
            {
                if (!Obeys()) return;
                _pet.Mode = PetMode.Follow;
                if (ModUtil.IsAlive(_ped)) { _ped.Task.ClearAll(); MakeCompanion(_ped); }
                Save();
            })));
            l.Add(Tuple.Create("Ngoi cho o day", "Dung yen tai cho", (Action)(() =>
            {
                if (!Obeys()) return;
                _pet.Mode = PetMode.Stay;
                if (ModUtil.IsAlive(_ped)) { _ped.LeaveGroup(); _ped.Task.ClearAll(); _ped.Task.StandStill(-1); }
                Save();
            })));
            l.Add(Tuple.Create("Ve nha", "An di (van giu ho so)", (Action)(() => { _pet.Mode = PetMode.Home; Despawn(); Save(); })));
            return l;
        }

        private bool Obeys()
        {
            if (_rng.NextDouble() <= PetSim.ObeyChance(_pet)) return true;
            Notification.Show($"~o~{_pet.Name} khong nghe loi.~s~ (Than thiet thap hoac dang doi)");
            return false;
        }

        private void AddCmd(string title, string desc, Action act, bool needObey = true)
        {
            var item = new NativeItem(title, desc);
            item.Activated += (o, a) =>
            {
                _menu.Visible = false;
                if (needObey && _rng.NextDouble() > PetSim.ObeyChance(_pet))
                {
                    Notification.Show($"~o~{_pet.Name} khong nghe loi.~s~ (Than thiet thap hoac dang doi)");
                    return;
                }
                act();
                Save();
            };
            _menu.Add(item);
        }

        private void Adopt(Ped stray)
        {
            if (!ModUtil.IsAlive(stray)) return;
            if (_pet != null && !_pet.Dead) { Despawn(); Notification.Show($"{_pet.Name} da duoc gui cho nguoi quen nuoi."); }
            _pet = new Pet { Name = PetSim.RandomName(_rng), Model = ModelName(stray.Model.Hash), Affection = 60, Hunger = 30, LastDay = Today() };
            _ped = stray;
            _ped.Task.ClearAll();
            MakeCompanion(_ped);
            Perf.SetSpawned(ModName, 1);
            Save();
            _menu.Visible = false;
            Notification.Show($"~g~Ban da nhan nuoi {_pet.Name}!~s~ Nhan ~b~{_menuKey}~s~ de ra lenh.");
        }
    }
}
