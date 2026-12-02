using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using GTA;
using GTA.UI;

namespace GtaMods.Shared
{
    internal enum PerfPreset { Potato, Low, Balanced, High }
    internal enum LoadLevel { Normal = 0, Stressed = 1, Critical = 2 }

    /// <summary>
    /// Performance Manager dùng chung (biên dịch vào từng mod, dữ liệu chia sẻ qua AppDomain):
    ///  - Preset Potato/Low/Balanced/High đọc từ scripts\GtaMods.ini.
    ///  - Adaptive: theo dõi frame time trung bình (EMA) + tổng thời gian script của mọi mod,
    ///    tự chuyển Normal -> Stressed -> Critical với hysteresis & cooldown.
    ///  - Interval()/Radius() trả chu kỳ & bán kính đã điều chỉnh theo preset + tải.
    ///  - Ngân sách entity do mod tạo thêm, tính chung cho tất cả mod.
    ///  - Wrap(): bọc Tick của mod để đo thời gian, bắt lỗi, tự tắt module khi lỗi liên tục.
    /// Không cấp phát bộ nhớ trong đường chạy mỗi frame.
    /// </summary>
    internal static class Perf
    {
        private const string TimesKey = "GtaMods.Perf.Times";
        private const string SpawnKey = "GtaMods.Perf.Spawned";
        private const string SuspendKey = "GtaMods.Perf.Suspend";

        /// <summary>Tạm dừng MỌI mod (dùng cho benchmark đối chứng của PerfMonitor).</summary>
        public static bool Suspended
        {
            get => AppDomain.CurrentDomain.GetData(SuspendKey) is bool b && b;
            set => AppDomain.CurrentDomain.SetData(SuspendKey, value ? (object)true : null);
        }

        private static bool _loaded;
        private static ScriptSettings _cfg;
        private static bool _adaptive;
        private static float _targetFrameMs, _scriptBudgetMs;
        private static float _presetInterval, _presetRadius;
        private static int _presetSpawnBudget;

        public static PerfPreset Preset { get; private set; } = PerfPreset.Balanced;
        public static LoadLevel Level { get; private set; } = LoadLevel.Normal;
        public static int MaxCrew { get; private set; } = 2;
        public static int MaxAmbientEvents { get; private set; } = 2;
        public static int MaxAdvancedNpcs { get; private set; } = 12;
        public static int MaxSimpleNpcs { get; private set; } = 30;
        public static float SimulationRadius { get; private set; } = 75f;
        public static int MaxAdvancedVehicles { get; private set; } = 10;
        /// <summary>Chu kỳ cập nhật AI thông thường của preset (ms).</summary>
        public static int AiUpdateMs { get; private set; } = 500;

        private static void Set(int adv, int simple, float radius, int vehicles, int events, int spawn, int aiMs, int crew)
        {
            MaxAdvancedNpcs = adv; MaxSimpleNpcs = simple; SimulationRadius = radius; MaxAdvancedVehicles = vehicles;
            MaxAmbientEvents = events; _presetSpawnBudget = spawn; AiUpdateMs = aiMs; MaxCrew = crew;
        }

        // Theo dõi tải
        private static float _avgFrameMs = 16.7f;
        private static int _lastFrame = -1;
        private static int _pendingSince, _lastLevelChange;
        private static LoadLevel _pendingLevel;

        // ---------------------------------------------------------------- cấu hình

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            string dir = Path.GetDirectoryName(typeof(Perf).Assembly.Location) ?? ".";
            _cfg = ScriptSettings.Load(Path.Combine(dir, "GtaMods.ini"));

            Preset = _cfg.GetValue("Performance", "Preset", PerfPreset.Balanced);
            _adaptive = _cfg.GetValue("Performance", "Adaptive", true);
            _targetFrameMs = 1000f / Math.Max(20, _cfg.GetValue("Performance", "TargetFps", 60));
            _scriptBudgetMs = _cfg.GetValue("Performance", "ScriptBudgetMs", 2.0f);

            // Bảng cấu hình mặc định do chủ repo đề xuất (docs/CHECKLIST.md):
            //            NPC AI nâng cao / đơn giản / bán kính / xe nâng cao / sự kiện / NPC spawn thêm / chu kỳ AI
            //  Potato          4      /   8     /  30m   /    2      /   1    /      0         / 1500ms
            //  Low             8      /  15     /  50m   /    5      /   1    /      2         / 1000ms
            //  Balanced       12      /  30     /  75m   /   10      /   2    /      6         /  500ms
            //  High           20      /  50     / 120m   /   15      /   3    /     10         /  250ms
            switch (Preset)
            {
                case PerfPreset.Potato: Set(4, 8, 30f, 2, 1, 0, 1500, 1); break;
                case PerfPreset.Low: Set(8, 15, 50f, 5, 1, 2, 1000, 1); break;
                case PerfPreset.High: Set(20, 50, 120f, 15, 3, 10, 250, 3); break;
                default: Set(12, 30, 75f, 10, 2, 6, 500, 2); break;
            }

            // Ghi đè từng giới hạn nếu người dùng chỉ định trong GtaMods.ini [Limits]
            MaxAdvancedNpcs = _cfg.GetValue("Limits", "AdvancedAiNpcs", MaxAdvancedNpcs);
            MaxSimpleNpcs = _cfg.GetValue("Limits", "SimpleAiNpcs", MaxSimpleNpcs);
            SimulationRadius = _cfg.GetValue("Limits", "SimulationRadius", SimulationRadius);
            MaxAdvancedVehicles = _cfg.GetValue("Limits", "AdvancedVehicles", MaxAdvancedVehicles);
            MaxAmbientEvents = _cfg.GetValue("Limits", "MaxAmbientEvents", MaxAmbientEvents);
            _presetSpawnBudget = _cfg.GetValue("Limits", "ModSpawnedNpcs", _presetSpawnBudget);
            AiUpdateMs = _cfg.GetValue("Limits", "AiUpdateMs", AiUpdateMs);
            MaxCrew = _cfg.GetValue("Limits", "MaxCrew", MaxCrew);

            // Hệ số dùng cho Interval()/Radius(): mốc là Balanced (500ms, 75m)
            _presetInterval = AiUpdateMs / 500f;
            _presetRadius = SimulationRadius / 75f;
        }

        /// <summary>Đọc một giá trị trong GtaMods.ini (ví dụ [Gameplay] WantedDifficulty).</summary>
        public static string Config(string section, string key, string fallback)
        {
            EnsureLoaded();
            return _cfg.GetValue(section, key, fallback);
        }

        /// <summary>Module có được bật trong GtaMods.ini [Modules] không (mặc định bật).</summary>
        public static bool ModuleEnabled(string name)
        {
            EnsureLoaded();
            return _cfg.GetValue("Modules", name, true);
        }

        // ---------------------------------------------------------------- tải & điều chỉnh

        /// <summary>Gọi mỗi frame (Wrap tự gọi). Chỉ chạy một lần mỗi frame trong mỗi DLL.</summary>
        public static void Update()
        {
            EnsureLoaded();
            int frame = Game.FrameCount;
            if (frame == _lastFrame) return;
            _lastFrame = frame;

            float ft = Game.LastFrameTime * 1000f;
            if (ft > 0f && ft < 1000f) _avgFrameMs += (ft - _avgFrameMs) * 0.03f; // EMA ~ 30 frame
            if (!_adaptive) return;

            double script = TotalScriptMs();
            LoadLevel desired = LoadLevel.Normal;
            if (_avgFrameMs > _targetFrameMs * 1.6f || script > _scriptBudgetMs * 2) desired = LoadLevel.Critical;
            else if (_avgFrameMs > _targetFrameMs * 1.2f || script > _scriptBudgetMs) desired = LoadLevel.Stressed;

            int now = Game.GameTime;
            if (desired == Level) { _pendingSince = 0; return; }
            if (desired != _pendingLevel) { _pendingLevel = desired; _pendingSince = now; return; }

            // Hysteresis: tăng mức sau 3s liên tục, giảm mức sau 10s liên tục; tối thiểu 5s giữa 2 lần đổi
            int need = desired > Level ? 3000 : 10000;
            if (now - _pendingSince < need || now - _lastLevelChange < 5000) return;
            Level = desired > Level ? desired : Level - 1; // khôi phục từ từ từng nấc
            _lastLevelChange = now;
            _pendingSince = now;
        }

        public static float AvgFrameMs => _avgFrameMs;

        private static float LoadIntervalMult => Level == LoadLevel.Normal ? 1f : Level == LoadLevel.Stressed ? 1.75f : 3f;
        private static float LoadRadiusMult => Level == LoadLevel.Normal ? 1f : Level == LoadLevel.Stressed ? 0.8f : 0.6f;

        /// <summary>Chu kỳ cập nhật (ms) đã điều chỉnh theo preset và tải hiện tại.</summary>
        public static int Interval(int baseMs)
        {
            EnsureLoaded();
            return (int)(baseMs * _presetInterval * LoadIntervalMult);
        }

        /// <summary>Bán kính mô phỏng đã điều chỉnh theo preset và tải hiện tại.</summary>
        public static float Radius(float baseRadius)
        {
            EnsureLoaded();
            return baseRadius * _presetRadius * LoadRadiusMult;
        }

        /// <summary>Có được tạo sự kiện ngẫu nhiên / spawn môi trường mới không.</summary>
        public static bool AmbientAllowed
        {
            get { EnsureLoaded(); return Level != LoadLevel.Critical && Preset != PerfPreset.Potato; }
        }

        /// <summary>Module không quan trọng (trang trí) có nên chạy không.</summary>
        public static bool CosmeticAllowed => Level == LoadLevel.Normal || (Level == LoadLevel.Stressed && Preset == PerfPreset.High);

        // ---------------------------------------------------------------- ngân sách entity

        private static Dictionary<string, int> Spawned
        {
            get
            {
                if (!(AppDomain.CurrentDomain.GetData(SpawnKey) is Dictionary<string, int> d))
                {
                    d = new Dictionary<string, int>();
                    AppDomain.CurrentDomain.SetData(SpawnKey, d);
                }
                return d;
            }
        }

        public static int SpawnBudget
        {
            get { EnsureLoaded(); return Level == LoadLevel.Critical ? _presetSpawnBudget / 2 : _presetSpawnBudget; } // Potato = 0: không spawn thêm
        }

        public static int TotalSpawned
        {
            get { int t = 0; foreach (var kv in Spawned) t += kv.Value; return t; }
        }

        /// <summary>Mod báo số NPC nó đang giữ (gọi sau mỗi lần spawn / giải phóng).</summary>
        public static void SetSpawned(string mod, int count) => Spawned[mod] = count;

        /// <summary>
        /// Xin phép spawn thêm <paramref name="count"/> NPC. essential = do người chơi chủ động gọi
        /// (taxi, đồng bọn): luôn cho phép nhưng vẫn được tính vào tổng.
        /// </summary>
        public static bool TryReserveSpawn(int count, bool essential = false) =>
            essential || TotalSpawned + count <= SpawnBudget;

        // ---------------------------------------------------------------- đo thời gian & bắt lỗi

        public static Dictionary<string, double> ScriptTimes
        {
            get
            {
                if (!(AppDomain.CurrentDomain.GetData(TimesKey) is Dictionary<string, double> d))
                {
                    d = new Dictionary<string, double>();
                    AppDomain.CurrentDomain.SetData(TimesKey, d);
                }
                return d;
            }
        }

        public static double TotalScriptMs()
        {
            double t = 0;
            foreach (var kv in ScriptTimes) t += kv.Value;
            return t;
        }

        /// <summary>
        /// Bọc Tick: bỏ qua nếu module bị tắt trong GtaMods.ini, đo thời gian xử lý (EMA, ms/frame),
        /// bắt lỗi (ghi log có giới hạn) và tự tắt module nếu lỗi liên tục.
        /// </summary>
        // ---------------------------------------------------------------- bật / tắt khi đang chơi (ModManager)

        private const string RuntimeOffKey = "GtaMods.Runtime.Disabled";
        private const string InstalledKey = "GtaMods.Runtime.Installed";

        private static Dictionary<string, bool> SharedDict(string key)
        {
            if (!(AppDomain.CurrentDomain.GetData(key) is Dictionary<string, bool> d))
            {
                d = new Dictionary<string, bool>();
                AppDomain.CurrentDomain.SetData(key, d);
            }
            return d;
        }

        /// <summary>Yêu cầu tắt module ngay (module tự dừng hẳn và chạy phần dọn dẹp Aborted của nó).</summary>
        public static void SetRuntimeDisabled(string name, bool off) => SharedDict(RuntimeOffKey)[name] = off;

        public static bool IsRuntimeDisabled(string name) => SharedDict(RuntimeOffKey).TryGetValue(name, out bool off) && off;

        /// <summary>Các module đã được nạp: tên -> đang chạy hay không.</summary>
        public static Dictionary<string, bool> Installed => SharedDict(InstalledKey);

        public static EventHandler Wrap(string name, EventHandler handler) => Wrap(null, name, handler);

        /// <summary>
        /// Như Wrap(name, handler), kèm script sở hữu: khi bị tắt từ ModManager, script được Abort()
        /// để chạy phần dọn dẹp (xóa entity đã tạo, trả lại trạng thái gốc của game).
        /// </summary>
        public static EventHandler Wrap(Script owner, string name, EventHandler handler)
        {
            bool enabled = ModuleEnabled(name);
            Installed[name] = enabled;
            SetRuntimeDisabled(name, false);
            bool aborting = false;
            int errors = 0, errorWindowStart = 0, lastLog = -100000;
            bool disabled = false;
            Dictionary<string, double> times = ScriptTimes;
            times[name] = 0;
            double tickToMs = 1000.0 / Stopwatch.Frequency;

            return (s, e) =>
            {
                if (!enabled || disabled || aborting) return;
                if (IsRuntimeDisabled(name))
                {
                    aborting = true;
                    Installed[name] = false;
                    times[name] = 0;
                    if (owner != null)
                    {
                        try { owner.Abort(); }
                        catch (Exception ex) { Log(name, "Abort that bai: " + ex.Message); }
                    }
                    return;
                }
                Update();
                if (Suspended && name != "PerfMonitor") { times[name] = times[name] * 0.95; return; }
                long t0 = Stopwatch.GetTimestamp();
                int frame0 = Game.FrameCount;
                try
                {
                    handler(s, e);
                }
                catch (Exception ex)
                {
                    int now = Game.GameTime;
                    if (now - errorWindowStart > 60_000) { errorWindowStart = now; errors = 0; }
                    errors++;
                    if (now - lastLog > 10_000) { lastLog = now; Log(name, ex.ToString()); }
                    if (errors >= 20)
                    {
                        disabled = true;
                        Installed[name] = false;
                        Log(name, "Qua nhieu loi trong 60s -> tam tat module.");
                        // Báo lỗi không được phép tự gây lỗi (vd. ScriptHookVDotNet không tương thích phiên bản game)
                        try { Notification.Show($"~r~[{name}]~s~ gap loi lien tuc va da tam tat. Xem scripts\\GtaMods.log"); }
                        catch (Exception nex) { Log(name, "Khong hien duoc thong bao: " + nex.Message); }
                    }
                }
                // Handler đã chờ qua nhiều frame (cutscene, màn hình mờ đen...) -> không phải thời gian xử lý, bỏ qua mẫu đo
                if (Game.FrameCount != frame0) return;
                double ms = (Stopwatch.GetTimestamp() - t0) * tickToMs;
                times[name] = times[name] * 0.95 + ms * 0.05;
            };
        }

        /// <summary>
        /// Bọc xử lý phím (KeyDown): lỗi chỉ được ghi log, không để ScriptHookVDotNet dừng cả mod.
        /// Bỏ qua khi module bị tắt / đang tạm dừng toàn bộ (benchmark).
        /// </summary>
        public static System.Windows.Forms.KeyEventHandler WrapKey(string name, System.Windows.Forms.KeyEventHandler handler)
        {
            int lastLog = -100000;
            return (s, e) =>
            {
                if (IsRuntimeDisabled(name) || (Installed.TryGetValue(name, out bool running) && !running)) return;
                try { handler(s, e); }
                catch (Exception ex)
                {
                    if (Game.GameTime - lastLog > 10_000) { lastLog = Game.GameTime; Log(name, "Loi xu ly phim: " + ex); }
                }
            };
        }

        internal static void Log(string module, string message)
        {
            try
            {
                string dir = Path.GetDirectoryName(typeof(Perf).Assembly.Location) ?? ".";
                File.AppendAllText(Path.Combine(dir, "GtaMods.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{module}] {message}{Environment.NewLine}");
            }
            catch { /* không để lỗi ghi log làm hỏng game */ }
        }
    }
}
