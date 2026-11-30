using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;
using LemonUI.Menus;

namespace Business
{
    /// <summary>
    /// NPC thật cho hai ngành:
    ///  - Cho thuê nhà: tới tòa nhà (&lt; 50m) thì 1-2 người thuê hiện ra trước cửa (theo hồ sơ đã lưu); nói chuyện để
    ///    duyệt người xin thuê, thu nợ, dọa, sửa chữa, đuổi. Rời đi thì họ biến mất, hồ sơ vẫn còn.
    ///  - Xưởng xe: thợ cả + thợ phụ; đỗ xe trộm vào xưởng, xuống xe -> thợ cả tới kiểm tra và báo giá.
    /// Tối đa 4 NPC, xin ngân sách NPC chung (Perf); hết ngân sách / preset Potato -> chỉ dùng menu, không NPC.
    /// </summary>
    public partial class Main
    {
        private static readonly string[] TenantScenarios = { "WORLD_HUMAN_SMOKING", "WORLD_HUMAN_STAND_MOBILE", "WORLD_HUMAN_HANG_OUT_STREET" };

        private sealed class TenantNpc
        {
            public Ped Ped;
            public Tenant Tenant;
            public SiteDef Site;
        }

        private readonly List<TenantNpc> _tenantNpcs = new List<TenantNpc>();
        private SiteDef _tenantSite;
        private int _nextTenantUpdate;

        // ------------------------------------------------------------------ người thuê nhà

        private void UpdateTenants(Ped player)
        {
            if (!ModUtil.Every(ref _nextTenantUpdate, 500)) return;

            // Dọn NPC đã chết / biến mất
            for (int i = _tenantNpcs.Count - 1; i >= 0; i--)
                if (_tenantNpcs[i].Ped == null || !_tenantNpcs[i].Ped.Exists() || _tenantNpcs[i].Ped.IsDead) { Release(_tenantNpcs[i].Ped); _tenantNpcs.RemoveAt(i); }

            SiteDef near = null;
            if (TenantNpcs)
                foreach (SiteDef d in SitesList)
                    if (d.Type == BizType.Rental && Owned.ContainsKey(d.Id) && Pos(d).DistanceTo(player.Position) < 50f) { near = d; break; }

            if (near == null)
            {
                if (_tenantSite != null && Pos(_tenantSite).DistanceTo(player.Position) > 80f) DespawnTenants();
                return;
            }
            if (_tenantSite == near && _tenantNpcs.Count > 0) return;
            if (_tenantSite != near) DespawnTenants();
            _tenantSite = near;
            SpawnTenants(near, StateOf(near));
        }

        private void SpawnTenants(SiteDef d, BizState s)
        {
            // Ưu tiên: người xin thuê, người nợ tiền, người cần sửa chữa, rồi người bất kỳ
            var pick = new List<Tenant>();
            foreach (Tenant t in s.Tenants) if (t.Applicant && pick.Count < 2) pick.Add(t);
            foreach (Tenant t in s.Tenants) if (!pick.Contains(t) && (t.Debt > 0 || t.Repair) && pick.Count < 2) pick.Add(t);
            foreach (Tenant t in s.Tenants) if (!pick.Contains(t) && pick.Count < 2) pick.Add(t);

            Vector3 door = Pos(d);
            Vector3[] offsets = { new Vector3(2.5f, 1.5f, 0f), new Vector3(-2f, 2f, 0f) };
            for (int i = 0; i < pick.Count; i++)
            {
                if (!Perf.TryReserveSpawn(1)) break;
                Vector3 p = door + offsets[i];
                float z = World.GetGroundHeight(p + new Vector3(0, 0, 2f));
                if (z > 0) p.Z = z;
                Ped ped = ModUtil.SpawnPed(pick[i].Model, p, (float)Rng.NextDouble() * 360f);
                if (ped == null) continue;
                ped.IsPersistent = true;
                ped.Task.StartScenario(TenantScenarios[Rng.Next(TenantScenarios.Length)], ped.Heading);
                _tenantNpcs.Add(new TenantNpc { Ped = ped, Tenant = pick[i], Site = d });
                ReportSpawned();
            }
        }

        internal void DespawnTenants()
        {
            foreach (TenantNpc n in _tenantNpcs) Release(n.Ped);
            _tenantNpcs.Clear();
            _tenantSite = null;
            ReportSpawned();
        }

        private bool TenantInteraction(Ped player)
        {
            if (_tenantNpcs.Count == 0 || player.IsInVehicle()) return false;
            foreach (TenantNpc n in _tenantNpcs)
            {
                if (n.Ped == null || !n.Ped.Exists() || n.Ped.IsDead || n.Ped.Position.DistanceTo(player.Position) > 2.2f) continue;
                ModUtil.HelpText($"~INPUT_CONTEXT~ Noi chuyen voi {n.Tenant.Name}" + (n.Tenant.Applicant ? " (xin thue)" : n.Tenant.Debt > 0 ? $" (no ${n.Tenant.Debt})" : ""));
                if (Game.IsControlJustPressed(GTA.Control.Context)) OpenTenantMenu(n);
                return true;
            }
            return false;
        }

        private void OpenTenantMenu(TenantNpc n)
        {
            Tenant t = n.Tenant;
            BizState s = StateOf(n.Site);
            if (s == null) return;
            n.Ped.Task.ClearAll();
            n.Ped.Task.TurnTo(ModUtil.PlayerPed, 1500);
            ModUtil.Speak(n.Ped, "GENERIC_HI");

            Menu.Clear();
            Menu.BannerText.Text = "Nguoi thue";
            Menu.Name = t.Name;

            if (t.Applicant)
            {
                Menu.Add(new NativeItem("Ho so", $"Xin thue ${t.Rent}/tuan. {TenantImpression(t)}"));
                var yes = new NativeItem("Cho thue", "Nhan nguoi nay vao o.");
                yes.Activated += (o, e) => { AcceptApplicant(s, t); ModUtil.Speak(n.Ped, "GENERIC_THANKS"); Menu.Visible = false; };
                var no = new NativeItem("Tu choi", "");
                no.Activated += (o, e) => { s.Tenants.Remove(t); SaveAll(); Leave(n); Menu.Visible = false; };
                Menu.Add(yes);
                Menu.Add(no);
            }
            else
            {
                Menu.Add(new NativeItem("Ho so", $"${t.Rent}/tuan, da o {t.Days} ngay, hai long {t.Mood}/100. {TenantImpression(t)}"));
                if (t.Debt > 0)
                {
                    var collect = new NativeItem("Doi tien thue", $"Ho dang no ${t.Debt}.") { AltTitle = $"${t.Debt}" };
                    collect.Activated += (o, e) => CollectDebt(n, s, threatened: false);
                    Menu.Add(collect);

                    var threat = new NativeItem("Doa de doi no", "Can cam vu khi. Gan nhu chac chan thu duoc, nhung ho se ghet ban va de bo di; co nguoi thay se bao canh sat.");
                    threat.Activated += (o, e) => CollectDebt(n, s, threatened: true);
                    Menu.Add(threat);
                }
                if (t.Repair)
                {
                    int cost = 500 + t.RepairDays * 150;
                    var fix = new NativeItem("Sua chua cho ho", "Giu ho hai long, khong bo di.") { AltTitle = $"${cost}" };
                    fix.Activated += (o, e) =>
                    {
                        if (!Pay(cost, "sua chua")) return;
                        t.Repair = false; t.RepairDays = 0; t.Mood = Math.Min(100, t.Mood + 15);
                        SaveAll();
                        ModUtil.Speak(n.Ped, "GENERIC_THANKS");
                        Notification.Show($"~g~Da sua chua cho {t.Name}.");
                        Menu.Visible = false;
                    };
                    Menu.Add(fix);
                }
                var chat = new NativeItem("Hoi tham", "");
                chat.Activated += (o, e) =>
                {
                    string line = t.Repair ? "Ong chu oi, ong nuoc nha toi lai hong roi!"
                                : t.Debt > 0 ? "Tuan sau toi tra, that day..."
                                : t.Mood >= 70 ? "Nha o tot lam, cam on ong chu!" : "Cung tam on...";
                    ModUtil.Speak(n.Ped, t.Mood >= 50 ? "GENERIC_HOWS_IT_GOING" : "GENERIC_CURSE_MED");
                    Notification.Show($"~b~{t.Name}:~s~ \"{line}\"");
                    t.Mood = Math.Min(100, t.Mood + 1);
                    Menu.Visible = false;
                };
                Menu.Add(chat);

                var evict = new NativeItem("Duoi di", "Can ho trong ra cho nguoi moi. Nguoi dang buc boi co the danh lai.");
                evict.Activated += (o, e) =>
                {
                    s.Tenants.Remove(t);
                    SaveAll();
                    Menu.Visible = false;
                    if (t.Mood < 30 && t.Reliability < 40)
                    {
                        ModUtil.Speak(n.Ped, "GENERIC_INSULT_HIGH");
                        n.Ped.Task.FightAgainst(ModUtil.PlayerPed);
                        Notification.Show($"~r~{t.Name} noi dien!");
                    }
                    else { ModUtil.Speak(n.Ped, "GENERIC_CURSE_MED"); Leave(n); }
                };
                Menu.Add(evict);
            }
            Menu.Visible = true;
        }

        private void CollectDebt(TenantNpc n, BizState s, bool threatened)
        {
            Tenant t = n.Tenant;
            Ped player = ModUtil.PlayerPed;
            if (threatened)
            {
                if (player.Weapons.Current.Hash == WeaponHash.Unarmed) { Notification.Show("Can cam vu khi tren tay."); return; }
                n.Ped.Task.HandsUp(3000);
                ModUtil.Speak(n.Ped, "GENERIC_FRIGHTENED_HIGH");
                ModBus.ReportCrime("De doa nguoi thue nha", 1, n.Ped.Position, false);
            }
            int debt = t.Debt;
            if (Sim.TryCollectDebt(t, Rng, threatened))
            {
                Game.Player.Money += debt;
                t.Debt = 0;
                Notification.Show($"~g~{t.Name} tra ${debt}.");
                if (!threatened) ModUtil.Speak(n.Ped, "GENERIC_THANKS");
            }
            else
            {
                ModUtil.Speak(n.Ped, "GENERIC_CURSE_MED");
                Notification.Show($"~o~{t.Name}:~s~ \"Toi chua co tien, cho them vai ngay di!\"");
            }
            SaveAll();
            Menu.Visible = false;
        }

        private void Leave(TenantNpc n)
        {
            if (n.Ped == null || !n.Ped.Exists()) return;
            n.Ped.Task.ClearAll();
            n.Ped.Task.WanderAround();
            n.Ped.MarkAsNoLongerNeeded();
            _tenantNpcs.Remove(n);
            ReportSpawned();
        }

        // ------------------------------------------------------------------ xưởng xe ăn cắp

        private Ped _boss, _worker;
        private SiteDef _chopSite;
        private Vehicle _inspecting;
        private int _inspectStart, _nextChopUpdate;
        private bool _quoteReady;

        private void UpdateChopShop(Ped player)
        {
            if (!ModUtil.Every(ref _nextChopUpdate, 500)) return;

            SiteDef near = null;
            foreach (SiteDef d in SitesList)
                if (d.Type == BizType.ChopShop && Pos(d).DistanceTo(player.Position) < 70f) { near = d; break; }

            if (near == null)
            {
                if (_chopSite != null && Pos(_chopSite).DistanceTo(player.Position) > 90f) DespawnChopCrew();
                return;
            }
            _chopSite = near;
            if (!ChopNpcs) return;

            Vector3 c = Pos(near);
            if (!ModUtil.IsAlive(_boss) && Perf.TryReserveSpawn(1))
            {
                _boss = ModUtil.SpawnPed("s_m_y_xmech_02", c + new Vector3(3f, 3f, 0f), 0f);
                if (_boss != null) { _boss.IsPersistent = true; _boss.Task.StartScenario("WORLD_HUMAN_CLIPBOARD", 0f); }
                ReportSpawned();
            }
            if (!ModUtil.IsAlive(_worker) && Perf.TryReserveSpawn(1))
            {
                _worker = ModUtil.SpawnPed("s_m_y_xmech_01", c + new Vector3(-4f, 2f, 0f), 90f);
                if (_worker != null) { _worker.IsPersistent = true; _worker.Task.StartScenario("WORLD_HUMAN_WELDING", 90f); }
                ReportSpawned();
            }
        }

        internal void DespawnChopCrew()
        {
            Release(_boss);
            Release(_worker);
            _boss = _worker = null;
            _inspecting = null;
            _quoteReady = false;
            ReportSpawned();
        }

        private bool ChopInteraction(Ped player)
        {
            if (_chopSite == null || player.IsInVehicle()) return false;
            Vehicle v = player.LastVehicle;
            Vector3 c = Pos(_chopSite);
            bool carInBay = v != null && v.Exists() && !v.IsDead && v.Speed < 0.5f && v.Position.DistanceTo(c) < 9f &&
                            player.Position.DistanceTo(c) < 14f;
            if (!carInBay) { _inspecting = null; _quoteReady = false; return false; }

            // Không có thợ (tắt NPC / hết ngân sách): báo giá ngay
            if (!ModUtil.IsAlive(_boss))
            {
                ModUtil.HelpText("~INPUT_CONTEXT~ Ban xe nay cho xuong");
                if (Game.IsControlJustPressed(GTA.Control.Context)) OpenChopQuote(v);
                return true;
            }

            if (_inspecting != v)
            {
                _inspecting = v;
                _quoteReady = false;
                _inspectStart = Game.GameTime;
                _boss.Task.ClearAll();
                _boss.Task.GoTo(v.Position + v.RightVector * 2f);
                ModUtil.Speak(_boss, "GENERIC_HI");
            }

            if (!_quoteReady)
            {
                bool arrived = _boss.Position.DistanceTo(v.Position) < 3.5f || Game.GameTime - _inspectStart > 9000;
                if (arrived && Game.GameTime - _inspectStart > 2500)
                {
                    _quoteReady = true;
                    _boss.Task.TurnTo(v, 2000);
                }
                ModUtil.HelpText("Tho ca dang kiem tra xe...");
                return true;
            }

            ModUtil.HelpText("~INPUT_CONTEXT~ Nghe tho ca bao gia");
            if (Game.IsControlJustPressed(GTA.Control.Context)) OpenChopQuote(v);
            return true;
        }

        private static int ClassValue(Vehicle v)
        {
            switch (v.ClassType)
            {
                case VehicleClass.Super: return 12000;
                case VehicleClass.SportsClassics: return 8000;
                case VehicleClass.Sports: return 7000;
                case VehicleClass.Coupes: return 4000;
                case VehicleClass.SUVs: return 4000;
                case VehicleClass.Muscle: return 3500;
                case VehicleClass.OffRoad: return 3000;
                case VehicleClass.Sedans: return 2500;
                case VehicleClass.Motorcycles: return 2000;
                case VehicleClass.Vans: return 2000;
                case VehicleClass.Compacts: return 1500;
                default: return 1500;
            }
        }

        private void OpenChopQuote(Vehicle v)
        {
            BizState s = StateOf(_chopSite);
            bool owned = s != null;
            string refuse = null;
            if (Game.Player.WantedLevel > 0) refuse = "Canh sat dang theo duoi! Cat duoi truoc da.";
            else if ((v.AttachedBlip != null && v.AttachedBlip.Exists()) || Function.Call<bool>(Hash.IS_ENTITY_A_MISSION_ENTITY, v))
                refuse = "Xe nay de bi lan ra lam - xuong khong nhan.";
            else if (owned && s.ClosedDays > 0) refuse = $"Xuong dang tam dong cua ({s.ClosedDays} ngay).";
            else if ((owned ? s.Delivered : _unownedDelivered) >= Sim.DailyCarLimit(owned, owned ? s.Staff : 0))
                refuse = "Hom nay xuong het cho roi, mai quay lai.";
            if (refuse != null)
            {
                if (ModUtil.IsAlive(_boss)) ModUtil.Speak(_boss, "GENERIC_CURSE_MED");
                Notification.Show($"~o~Tho ca:~s~ \"{refuse}\"");
                return;
            }

            string contracts = owned ? s.Contracts : "";
            bool contract = false;
            foreach (string m in contracts.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                if (Game.GenerateHash(m) == v.Model.Hash) contract = true;

            int price = Sim.QuoteCar(ClassValue(v), v.BodyHealth, v.EngineHealth, contract, owned, owned && Perks.Has(s, Perk.Special));
            int condition = (int)(Math.Max(0f, Math.Min(1f, (Math.Max(0f, v.BodyHealth) + Math.Max(0f, v.EngineHealth)) / 2000f)) * 100);

            Menu.Clear();
            Menu.BannerText.Text = "Xuong xe";
            Menu.Name = _chopSite.Name + (owned ? " (cua ban)" : "");
            Menu.Add(new NativeItem(v.LocalizedName, $"Tinh trang {condition}%" + (contract ? ", DUNG DON DAT HANG (+50%)" : "") +
                                                      (owned ? "" : ". Chua mua xuong nen chi duoc 60% gia.")));
            var sell = new NativeItem("Ban xe", owned ? "Tien mat ngay. Do nong xuong se tang." : "Tien mat ngay.") { AltTitle = $"${price:N0}" };
            sell.Activated += (o, e) =>
            {
                Menu.Visible = false;
                GTA.UI.Screen.FadeOut(400);
                Wait(450);
                if (v.Exists()) v.Delete();
                Wait(200);
                GTA.UI.Screen.FadeIn(400);
                Game.Player.Money += price;
                if (owned)
                {
                    s.Heat = Math.Min(100, s.Heat + Sim.HeatForCar(ClassValue(v)));
                    s.Delivered++;
                    SaveAll();
                }
                else _unownedDelivered++;
                if (ModUtil.IsAlive(_boss)) ModUtil.Speak(_boss, "GENERIC_THANKS");
                Notification.Show($"~g~Ban xe duoc ${price:N0}.~s~" + (owned ? $" Do nong xuong: {s.Heat}/100." : ""));
                _inspecting = null;
                _quoteReady = false;
            };
            Menu.Add(sell);
            var no = new NativeItem("Thoi, giu xe lai", "");
            no.Activated += (o, e) => Menu.Visible = false;
            Menu.Add(no);
            Menu.Visible = true;
        }

        private int _unownedDelivered;

        // ------------------------------------------------------------------ tiện ích

        private static void Release(Ped p)
        {
            if (p == null || !p.Exists()) return;
            if (!p.IsOnScreen) p.Delete(); else p.MarkAsNoLongerNeeded();
        }

        private void ReportSpawned()
        {
            int n = 0;
            foreach (TenantNpc t in _tenantNpcs) if (t.Ped != null && t.Ped.Exists()) n++;
            if (_boss != null && _boss.Exists()) n++;
            if (_worker != null && _worker.Exists()) n++;
            n += SceneSpawnedCount();
            Perf.SetSpawned(ModName, n);
        }
    }
}
