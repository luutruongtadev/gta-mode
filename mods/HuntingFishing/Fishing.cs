using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GtaMods.Shared;

namespace HuntingFishing
{
    /// <summary>
    /// Câu cá: đứng ở bờ/cầu tàu/trên thuyền nhìn ra nước, nhấn phím câu.
    /// Chờ cá cắn -> nhấn nhanh để giật cần -> giữ phím để kéo, nhả để chùng dây:
    /// giữ độ căng trong vùng xanh tới khi kéo được cá lên. Căng quá -> đứt dây; chùng quá lâu -> cá thoát.
    /// Loài cá phụ thuộc nước ngọt / biển gần bờ / biển sâu, và giờ trong ngày.
    /// </summary>
    internal sealed class Fishing
    {
        private enum State { Idle, Waiting, Bite, Reeling }

        private sealed class Fish
        {
            public string Name;
            public float MinKg, MaxKg;
            public int PricePerKg;
            public float Strength; // 0..1
            public int Weight;
            public bool NightBonus;
        }

        private static readonly Fish[] Fresh =
        {
            new Fish { Name = "Ca chep", MinKg = 1, MaxKg = 6, PricePerKg = 8, Strength = 0.4f, Weight = 45 },
            new Fish { Name = "Ca ro", MinKg = 0.5f, MaxKg = 3, PricePerKg = 15, Strength = 0.6f, Weight = 30 },
            new Fish { Name = "Ca tre", MinKg = 2, MaxKg = 15, PricePerKg = 10, Strength = 0.8f, Weight = 15, NightBonus = true },
            new Fish { Name = "Ca hoi", MinKg = 1, MaxKg = 4, PricePerKg = 20, Strength = 0.7f, Weight = 10 },
            new Fish { Name = "Chiec ung cu", MinKg = 0.5f, MaxKg = 1, PricePerKg = 0, Strength = 0.2f, Weight = 6 },
        };

        private static readonly Fish[] Sea =
        {
            new Fish { Name = "Ca thu", MinKg = 0.5f, MaxKg = 2, PricePerKg = 12, Strength = 0.5f, Weight = 45 },
            new Fish { Name = "Ca hong", MinKg = 1, MaxKg = 8, PricePerKg = 22, Strength = 0.7f, Weight = 25 },
            new Fish { Name = "Ca bon", MinKg = 1, MaxKg = 5, PricePerKg = 18, Strength = 0.5f, Weight = 15 },
            new Fish { Name = "Ca vuoc bien", MinKg = 2, MaxKg = 10, PricePerKg = 20, Strength = 0.8f, Weight = 10, NightBonus = true },
            new Fish { Name = "Chiec ung cu", MinKg = 0.5f, MaxKg = 1, PricePerKg = 0, Strength = 0.2f, Weight = 5 },
        };

        private static readonly Fish[] DeepSea = Sea.Concat(new[]
        {
            new Fish { Name = "Ca ngu", MinKg = 20, MaxKg = 120, PricePerKg = 15, Strength = 1f, Weight = 18 },
            new Fish { Name = "Ca kiem", MinKg = 30, MaxKg = 150, PricePerKg = 18, Strength = 1f, Weight = 6 },
        }).ToArray();

        private static readonly string[] FreshZones = { "ALAMO", "LAGO", "ZANCUDO", "GALFISH", "TONGVAV", "CANNY", "MTJOSE", "LACT", "LDAM" }; // LACT/LDAM: hồ chứa & đập Land Act

        private const string Scenario = "WORLD_HUMAN_STAND_FISHING";

        private readonly LootBag _inv;
        private readonly Keys _key;

        private State _state;
        private Fish[] _pool;
        private Fish _fish;
        private float _kg;
        private int _biteAt, _biteDeadline, _slackSince, _nextJerk;
        private float _tension, _progress;
        private int _lastTick;

        private readonly ContainerElement _barBg, _barZone, _barMarker, _progBg, _progFill;
        private readonly TextElement _label;

        public Fishing(LootBag inv, Keys key)
        {
            _inv = inv;
            _key = key;
            var origin = new PointF(GTA.UI.Screen.Width / 2f - 150f, GTA.UI.Screen.Height - 140f);
            _barBg = new ContainerElement(origin, new SizeF(300f, 16f), Color.FromArgb(170, 0, 0, 0));
            _barZone = new ContainerElement(new PointF(origin.X + 300f * 0.3f, origin.Y), new SizeF(300f * 0.5f, 16f), Color.FromArgb(140, 60, 200, 80));
            _barMarker = new ContainerElement(origin, new SizeF(4f, 22f), Color.White);
            _progBg = new ContainerElement(new PointF(origin.X, origin.Y + 26f), new SizeF(300f, 8f), Color.FromArgb(170, 0, 0, 0));
            _progFill = new ContainerElement(new PointF(origin.X, origin.Y + 26f), new SizeF(0f, 8f), Color.FromArgb(220, 90, 170, 255));
            _label = new TextElement("", new PointF(GTA.UI.Screen.Width / 2f, origin.Y - 34f), 0.42f, Color.White,
                GTA.UI.Font.ChaletLondon, Alignment.Center) { Outline = true };
        }

        public bool Active => _state != State.Idle;

        // ------------------------------------------------------------------ bắt đầu / phím

        public void OnKey()
        {
            switch (_state)
            {
                case State.Idle: TryCast(); break;
                case State.Waiting: Stop("Ban thu can."); break;
                case State.Bite: Hook(); break;
            }
        }

        private void TryCast()
        {
            Ped player = ModUtil.PlayerPed;
            if (player.IsInVehicle() || player.IsSwimming || player.IsDead) return;
            if (!WaterAhead(player, out bool deep)) { Notification.Show("~o~Hay dung o bo, cau tau hoac tren thuyen, nhin ra mat nuoc."); return; }

            bool fresh = FreshZones.Contains(ModUtil.ZoneAt(player.Position));
            _pool = fresh ? Fresh : deep ? DeepSea : Sea;

            player.Task.StartScenario(Scenario, player.Heading);
            _state = State.Waiting;
            _biteAt = Game.GameTime + ModUtil.Rng.Next(6000, ModUtil.IsNight() ? 16000 : 25000);
            Notification.Show($"Dang cau {(fresh ? "nuoc ngot" : deep ? "bien sau" : "bien gan bo")}... Nhan ~b~{_key}~s~ de thu can.");
        }

        private static bool WaterAhead(Ped player, out bool deep)
        {
            deep = false;
            foreach (float d in new[] { 4f, 7f, 10f })
            {
                Vector3 p = player.Position + player.ForwardVector * d;
                var h = new OutputArgument();
                if (!Function.Call<bool>(Hash.GET_WATER_HEIGHT_NO_WAVES, p.X, p.Y, p.Z + 2f, h)) continue;
                float water = h.GetResult<float>();
                if (water > player.Position.Z + 0.5f) continue;              // đang đứng dưới nước
                float ground = World.GetGroundHeight(new Vector3(p.X, p.Y, water + 1f));
                if (ground > water) continue;                                // đất cao hơn mặt nước
                deep = ground == 0f || water - ground > 20f;
                return true;
            }
            return false;
        }

        private void Hook()
        {
            int total = _pool.Sum(f => f.Weight * (f.NightBonus && ModUtil.IsNight() ? 3 : 1));
            int roll = ModUtil.Rng.Next(total);
            foreach (Fish f in _pool)
            {
                roll -= f.Weight * (f.NightBonus && ModUtil.IsNight() ? 3 : 1);
                if (roll < 0) { _fish = f; break; }
            }
            _fish = _fish ?? _pool[0];
            _kg = _fish.MinKg + (float)ModUtil.Rng.NextDouble() * (_fish.MaxKg - _fish.MinKg);
            _tension = 45f;
            _progress = 0f;
            _slackSince = 0;
            _nextJerk = Game.GameTime + 800;
            _state = State.Reeling;
        }

        // ------------------------------------------------------------------ cập nhật

        public void Update()
        {
            int now = Game.GameTime;
            float dt = _lastTick == 0 ? 0f : Math.Min(0.1f, (now - _lastTick) / 1000f);
            _lastTick = now;
            if (_state == State.Idle) return;

            Ped player = ModUtil.PlayerPed;
            if (player.IsDead || player.IsInVehicle() || player.IsSwimming || player.IsRagdoll) { Stop(null); return; }

            switch (_state)
            {
                case State.Waiting:
                    if (now >= _biteAt)
                    {
                        _state = State.Bite;
                        _biteDeadline = now + 1300;
                        Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Hit", "RESPAWN_SOUNDSET", true);
                    }
                    break;

                case State.Bite:
                    ModUtil.HelpText($"~r~CA CAN CAU!~s~ Nhan ~b~{_key}~s~ ngay!");
                    if (now > _biteDeadline) Stop("~o~Cham tay qua, ca da nha moi.");
                    break;

                case State.Reeling:
                    Reel(now, dt);
                    break;
            }
        }

        private void Reel(int now, float dt)
        {
            Game.DisableControlThisFrame(GTA.Control.Attack);
            bool holding = Game.IsKeyPressed(_key);
            float s = _fish.Strength;

            _tension += holding ? (30f + s * 25f) * dt : -40f * dt;
            if (now >= _nextJerk)
            {
                _tension += s * ModUtil.Rng.Next(8, 22);         // cá giật dây
                _nextJerk = now + ModUtil.Rng.Next(600, 1600);
            }
            _tension = Math.Max(0f, _tension);

            bool inZone = _tension >= 30f && _tension <= 80f;
            if (inZone && holding) _progress += (22f - s * 10f) * dt;
            else if (!inZone) _progress = Math.Max(0f, _progress - 4f * dt);

            if (_tension >= 100f) { Stop($"~r~Dut day!~s~ {_fish.Name} da thoat."); return; }
            if (_tension <= 0.5f)
            {
                if (_slackSince == 0) _slackSince = now;
                else if (now - _slackSince > 1800) { Stop($"~o~Day chung qua lau,~s~ {_fish.Name} da thoat."); return; }
            }
            else _slackSince = 0;

            if (_progress >= 100f) { Catch(); return; }

            // Vẽ thanh căng dây + tiến độ
            _barBg.Draw();
            _barZone.Draw();
            _barMarker.Position = new PointF(_barBg.Position.X + 300f * Math.Min(_tension, 100f) / 100f - 2f, _barBg.Position.Y - 3f);
            _barMarker.Color = inZone ? Color.White : Color.OrangeRed;
            _barMarker.Draw();
            _progBg.Draw();
            _progFill.Size = new SizeF(300f * _progress / 100f, 8f);
            _progFill.Draw();
            _label.Caption = $"Giu ~b~{_key}~s~ de keo, nha de chung day - giu kim trong vung xanh";
            _label.Draw();
        }

        private void Catch()
        {
            int value = (int)Math.Round(_kg * _fish.PricePerKg);
            string name = _fish.PricePerKg == 0 ? _fish.Name : $"{_fish.Name} {_kg:0.0}kg";
            if (_fish.PricePerKg == 0)
            {
                Stop($"Ban keo len... ~o~{_fish.Name}~s~. Xui qua!");
                return;
            }
            string where = _inv.Store(new Item { Kind = ItemKind.Fish, Name = name, Value = value, Kg = _kg });
            if (where == null)
                Stop($"~g~Cau duoc {name}!~s~ Nhung ~r~qua nang de mang~s~ ({_inv.WeightText}) va khong co cop xe / thuyen gan -> phai tha ca.");
            else
                Stop($"~g~Cau duoc {name}!~s~ Gia tri ~g~${value}~s~ -> {(where == "tui" ? $"tui ({_inv.WeightText})" : where)}");
            if (where != null && _kg >= 30f) ModBus.SocialEvent("catch", $"Ai do vua cau duoc {name}", 2, ModUtil.PlayerPed.Position, false);
        }

        public void Stop(string message)
        {
            if (_state == State.Idle) return;
            _state = State.Idle;
            _fish = null;
            Ped player = ModUtil.PlayerPed;
            if (player.Exists() && !player.IsDead && !player.IsInVehicle()) player.Task.ClearAll();
            if (message != null) Notification.Show(message);
        }
    }
}
