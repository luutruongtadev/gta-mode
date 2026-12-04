using System;
using System.Collections.Generic;
using System.Linq;
using GTA;
using GTA.Math;

namespace RealisticWanted
{
    /// <summary>Một vụ việc chưa bị báo cảnh sát.</summary>
    internal sealed class Incident
    {
        public Vector3 Position;
        public int Stars;
        public int Kills;
        public bool Masked;
        public readonly List<string> Crimes = new List<string>();

        public int FinalStars
        {
            get
            {
                int s = Stars + (Kills >= 3 ? 1 : 0);
                if (Masked) s -= 1;
                return Math.Max(1, Math.Min(5, s));
            }
        }
    }

    internal sealed class Witness
    {
        public Ped Ped;
        public Blip Blip;
        public int CallStartAt, CallDoneAt;
        public bool Intimidated;
    }

    /// <summary>
    /// Nhân chứng thấy bạn gây án sẽ rút điện thoại gọi 911. Chỉ khi cuộc gọi hoàn tất mới bị truy nã.
    /// Bạn có thể ngăn bằng cách dọa (chĩa súng) hoặc ... xử lý nhân chứng (nhưng đó lại là tội mới).
    /// </summary>
    internal sealed class WitnessSystem
    {
        private readonly float _radius;
        private readonly int _callMin, _callMax, _intimidateChance;
        private readonly Random _rng = new Random();
        private readonly List<Witness> _witnesses = new List<Witness>();

        public Incident Current { get; private set; }
        public IReadOnlyList<Witness> Active => _witnesses;

        /// <summary>Gọi khi có người báo cảnh sát thành công (cảnh sát tận mắt thấy = báo ngay).</summary>
        public event Action<Incident, bool> Reported;

        private readonly int _minorReportChance;
        private readonly bool _strictSight;

        /// <param name="minorReportChance">% nhân chứng chịu gọi 911 với tội nhỏ (1 sao, không giết người).</param>
        /// <param name="strictSight">true: phải quay mặt nhìn thấy; false: đứng gần (&lt;12m) không bị che cũng tính.</param>
        public WitnessSystem(float radius, int callMin, int callMax, int intimidateChance, int minorReportChance, bool strictSight)
        {
            _radius = radius;
            _callMin = callMin;
            _callMax = Math.Max(callMin, callMax);
            _intimidateChance = intimidateChance;
            _minorReportChance = minorReportChance;
            _strictSight = strictSight;
        }

        public void OnCrime(string name, int stars, bool isKill, Vector3 pos, Ped victim)
        {
            Ped player = Game.Player.Character;

            if (Current == null)
                Current = new Incident { Position = pos, Masked = Appearance.IsMasked(player) };

            Current.Crimes.Add(name);
            Current.Stars = Math.Max(Current.Stars, stars);
            if (isKill) Current.Kills++;

            bool minor = stars <= 1 && !isKill;
            bool copSaw = false;
            foreach (Ped ped in GtaMods.Shared.SharedScan.Peds(_radius))
            {
                if (ped == null || !ped.Exists() || ped.IsDead || !ped.IsHuman || ped == player || ped == victim) continue;
                if (ped.IsInGroup && player.PedGroup != null && ped.PedGroup == player.PedGroup) continue;

                float d = ped.Position.DistanceTo(player.Position);
                bool sees = Util.CanSee(ped, player) || (!_strictSight && d < 12f && Util.HasLineOfSight(ped, player));
                if (!sees) continue;

                if (Util.IsCop(ped)) { copSaw = true; continue; }   // cảnh sát tận mắt thấy: luôn báo (giống game gốc)
                if (_witnesses.Any(w => w.Ped == ped)) continue;
                // Tội nhỏ: phần lớn người qua đường không muốn dính vào
                if (minor && _rng.Next(100) >= _minorReportChance) continue;

                AddWitness(ped, player);
            }

            // Nạn nhân còn sống cũng là nhân chứng
            if (victim != null && victim.Exists() && !victim.IsDead && !Util.IsCop(victim) &&
                _witnesses.All(w => w.Ped != victim) && (!minor || _rng.Next(100) < Math.Max(_minorReportChance, 50)))
                AddWitness(victim, player);

            if (copSaw) Report(true);
        }

        private void AddWitness(Ped ped, Ped player)
        {
            ped.IsPersistent = true;
            ped.Task.ClearAll();
            ped.Task.ReactAndFlee(player);

            Blip blip = ped.AddBlip();
            blip.Color = BlipColor.Yellow;
            blip.Scale = 0.6f;
            blip.Name = "Nhan chung";

            _witnesses.Add(new Witness
            {
                Ped = ped,
                Blip = blip,
                CallStartAt = Game.GameTime,
                CallDoneAt = Game.GameTime + _rng.Next(_callMin, _callMax)
            });
        }

        public void Update()
        {
            if (_witnesses.Count == 0)
            {
                // Gây án mà không ai thấy -> vụ việc chìm xuồng sau vài giây
                Current = null;
                return;
            }

            Ped player = Game.Player.Character;
            int now = Game.GameTime;

            for (int i = _witnesses.Count - 1; i >= 0; i--)
            {
                Witness w = _witnesses[i];
                if (w.Ped == null || !w.Ped.Exists() || w.Ped.IsDead)
                {
                    Remove(i);
                    continue;
                }

                // Bị chĩa súng -> có thể sợ quá bỏ điện thoại, giơ tay
                if (!w.Intimidated && Game.Player.IsTargeting(w.Ped))
                {
                    w.Intimidated = true;
                    if (_rng.Next(100) < _intimidateChance)
                    {
                        w.Ped.Task.ClearAll();
                        w.Ped.Task.HandsUp(4000);
                        GTA.UI.Notification.Show("~g~Nhan chung so hai, bo cuoc goi");
                        Remove(i);
                        continue;
                    }
                }

                // Nhân chứng đã chạy rất xa thì không mô tả được nữa
                if (w.Ped.Position.DistanceTo(player.Position) > 250f)
                {
                    Remove(i);
                    continue;
                }

                if (now >= w.CallDoneAt)
                {
                    Report(false);
                    return;
                }
            }
        }

        /// <summary>Thời gian còn lại của cuộc gọi sớm nhất (ms), -1 nếu không có.</summary>
        public int NextCallIn()
        {
            if (_witnesses.Count == 0) return -1;
            int min = int.MaxValue;
            for (int i = 0; i < _witnesses.Count; i++) if (_witnesses[i].CallDoneAt < min) min = _witnesses[i].CallDoneAt;
            return Math.Max(0, min - Game.GameTime);
        }

        /// <summary>Tiến độ 0..1 của cuộc gọi sắp xong nhất (-1 nếu không có ai đang gọi).</summary>
        public float NextCallProgress()
        {
            int best = -1;
            for (int i = 0; i < _witnesses.Count; i++)
                if (best < 0 || _witnesses[i].CallDoneAt < _witnesses[best].CallDoneAt) best = i;
            if (best < 0) return -1f;
            Witness w = _witnesses[best];
            int total = Math.Max(1, w.CallDoneAt - w.CallStartAt);
            return Math.Min(1f, Math.Max(0f, (Game.GameTime - w.CallStartAt) / (float)total));
        }

        private void Report(bool byCop)
        {
            Incident inc = Current;
            Clear();
            if (inc != null) Reported?.Invoke(inc, byCop);
        }

        private void Remove(int i)
        {
            Witness w = _witnesses[i];
            if (w.Blip != null && w.Blip.Exists()) w.Blip.Delete();
            if (w.Ped != null && w.Ped.Exists()) w.Ped.MarkAsNoLongerNeeded();
            _witnesses.RemoveAt(i);
        }

        public void Clear()
        {
            for (int i = _witnesses.Count - 1; i >= 0; i--) Remove(i);
            Current = null;
        }
    }
}
