using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using GTA;
using GTA.UI;
using GtaMods.Shared;

namespace PerfMonitor
{
    /// <summary>
    /// Debug / benchmark cho cả bộ mod:
    ///  - [F10] bảng hiệu năng: FPS, frame time trung bình, 1% low, mức tải (Normal/Stressed/Critical),
    ///    preset, thời gian xử lý từng mod (ms/frame), NPC do mod tạo / ngân sách, bộ nhớ managed.
    ///  - [F11] benchmark 60s -> ghi báo cáo ra scripts\GtaMods-benchmark-*.txt
    ///  - [Shift+F11] benchmark ĐỐI CHỨNG: nửa đầu tạm dừng mọi mod, nửa sau bật lại -> tính % FPS giảm do mod.
    /// Chỉ đo được mod trong repo này (các DLL khác không được tính).
    /// </summary>
    public class Main : Script
    {
        private const int RingSize = 1000;

        private readonly Keys _overlayKey, _benchKey;
        private readonly int _benchMs;

        // Thống kê frame time liên tục (vòng 1000 frame) cho overlay
        private readonly float[] _ring = new float[RingSize];
        private int _ringPos, _ringCount;

        private bool _overlay;
        private readonly TextElement _text;
        private int _nextRefresh;

        // Benchmark
        private bool _benching, _abMode;
        private int _benchStart;
        private readonly List<float> _samplesA = new List<float>(20000), _samplesB = new List<float>(20000);
        private readonly Dictionary<string, double> _modMsSum = new Dictionary<string, double>();
        private int _modSamples, _maxSpawned;
        private long _memStart;

        public Main()
        {
            _overlayKey = Settings.GetValue("Keys", "Overlay", Keys.F10);
            _benchKey = Settings.GetValue("Keys", "Benchmark", Keys.F11);
            _benchMs = Settings.GetValue("Benchmark", "DurationSeconds", 60) * 1000;

            _text = new TextElement("", new PointF(12f, 120f), 0.3f, Color.White, GTA.UI.Font.ChaletLondon) { Outline = true };

            Tick += Perf.Wrap(this, "PerfMonitor", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += (s, e) => Perf.Suspended = false;
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == _overlayKey) _overlay = !_overlay;
            else if (e.KeyCode == _benchKey && !_benching) StartBenchmark(e.Shift);
        }

        private void OnTick(object sender, EventArgs e)
        {
            float ft = Game.LastFrameTime * 1000f;
            if (ft > 0f && ft < 1000f)
            {
                _ring[_ringPos] = ft;
                _ringPos = (_ringPos + 1) % RingSize;
                if (_ringCount < RingSize) _ringCount++;
            }

            if (_benching) TickBenchmark(ft);

            if (!_overlay) return;
            if (Game.GameTime >= _nextRefresh)
            {
                _nextRefresh = Game.GameTime + 500; // dựng chuỗi 2 lần/giây, vẽ mỗi frame
                _text.Caption = BuildOverlay();
            }
            _text.Draw();
        }

        // ------------------------------------------------------------------ overlay

        private string BuildOverlay()
        {
            float avg = 0f;
            for (int i = 0; i < _ringCount; i++) avg += _ring[i];
            avg = _ringCount > 0 ? avg / _ringCount : 0f;
            float low1 = OnePercentLowFps(_ring, _ringCount);

            var sb = new StringBuilder(512);
            sb.Append($"~b~GtaMods PerfMonitor~s~  preset {Perf.Preset}  tai {LevelText(Perf.Level)}~n~");
            sb.Append($"FPS {(avg > 0 ? 1000f / avg : 0):0}  frame {avg:0.0}ms  1% low {low1:0} FPS~n~");
            sb.Append($"Script mod: ~y~{Perf.TotalScriptMs():0.00}ms~s~/frame  NPC mod tao: {Perf.TotalSpawned}/{Perf.SpawnBudget}~n~");
            sb.Append($"Bo nho managed: {GC.GetTotalMemory(false) / 1048576.0:0.0} MB{(_benching ? "  ~r~[DANG BENCHMARK]" : "")}~n~");
            foreach (var kv in Perf.ScriptTimes.OrderByDescending(k => k.Value).Take(8))
                sb.Append($"  {kv.Key}: {kv.Value:0.000}ms~n~");
            return sb.ToString();
        }

        private static string LevelText(LoadLevel l) =>
            l == LoadLevel.Normal ? "~g~Normal~s~" : l == LoadLevel.Stressed ? "~o~Stressed~s~" : "~r~Critical~s~";

        private static float OnePercentLowFps(float[] frames, int count)
        {
            if (count < 50) return 0f;
            var copy = new float[count];
            Array.Copy(frames, copy, count);
            Array.Sort(copy);
            int n = Math.Max(1, count / 100);
            float worst = 0f;
            for (int i = count - n; i < count; i++) worst += copy[i];
            return 1000f / (worst / n);
        }

        // ------------------------------------------------------------------ benchmark

        private void StartBenchmark(bool ab)
        {
            _benching = true;
            _abMode = ab;
            _benchStart = Game.GameTime;
            _samplesA.Clear();
            _samplesB.Clear();
            _modMsSum.Clear();
            _modSamples = 0;
            _maxSpawned = 0;
            _memStart = GC.GetTotalMemory(false);
            if (ab) Perf.Suspended = true;
            Notification.Show(ab
                ? $"~b~Benchmark doi chung~s~ {_benchMs / 1000}s: nua dau TAM DUNG moi mod, nua sau BAT. Hay dung yen, khong bi truy na."
                : $"~b~Benchmark~s~ {_benchMs / 1000}s bat dau. Choi/di chuyen nhu binh thuong.");
        }

        private void TickBenchmark(float ft)
        {
            int elapsed = Game.GameTime - _benchStart;
            bool secondHalf = _abMode && elapsed >= _benchMs / 2;
            if (_abMode && secondHalf && Perf.Suspended)
            {
                Perf.Suspended = false;
                Notification.Show("Benchmark: da BAT lai cac mod.");
            }

            // Bỏ 2 giây đầu mỗi nửa để ổn định
            int halfStart = secondHalf ? _benchMs / 2 : 0;
            if (elapsed - halfStart > 2000 && ft > 0f && ft < 1000f)
                (secondHalf || !_abMode ? _samplesB : _samplesA).Add(ft);

            if (!_abMode || secondHalf)
            {
                foreach (var kv in Perf.ScriptTimes)
                    _modMsSum[kv.Key] = (_modMsSum.TryGetValue(kv.Key, out double v) ? v : 0) + kv.Value;
                _modSamples++;
                _maxSpawned = Math.Max(_maxSpawned, Perf.TotalSpawned);
            }

            if (elapsed >= _benchMs) FinishBenchmark();
        }

        private void FinishBenchmark()
        {
            _benching = false;
            Perf.Suspended = false;

            var sb = new StringBuilder();
            sb.AppendLine($"GtaMods benchmark - {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"Preset: {Perf.Preset}   Muc tai cuoi: {Perf.Level}   Thoi luong: {_benchMs / 1000}s   Che do: {(_abMode ? "doi chung A/B" : "thuong")}");
            sb.AppendLine();

            string summary;
            if (_abMode)
            {
                Stats(_samplesA, out float fpsA, out float lowA, out float ftA);
                Stats(_samplesB, out float fpsB, out float lowB, out float ftB);
                float drop = fpsA > 0 ? (fpsA - fpsB) / fpsA * 100f : 0f;
                sb.AppendLine($"A - TAM DUNG mod : FPS TB {fpsA:0.0}  1% low {lowA:0.0}  frame {ftA:0.00}ms  ({_samplesA.Count} frame)");
                sb.AppendLine($"B - BAT mod      : FPS TB {fpsB:0.0}  1% low {lowB:0.0}  frame {ftB:0.00}ms  ({_samplesB.Count} frame)");
                sb.AppendLine($"FPS giam do mod  : {drop:0.0}%   (muc tieu <= 5% ly tuong, <= 10% chap nhan)");
                sb.AppendLine("Luu y: A va B do lien tiep tai cung cho, nhung canh vat/NPC xung quanh van thay doi -> sai so vai %. Nen do 2-3 lan.");
                summary = $"FPS giam {drop:0.0}% ({fpsA:0} -> {fpsB:0})";
            }
            else
            {
                Stats(_samplesB, out float fps, out float low, out float ft);
                sb.AppendLine($"FPS TB {fps:0.0}   1% low {low:0.0}   frame TB {ft:0.00}ms   ({_samplesB.Count} frame)");
                summary = $"FPS TB {fps:0}, 1% low {low:0}";
            }

            sb.AppendLine();
            sb.AppendLine("Thoi gian xu ly trung binh moi mod (ms/frame, EMA):");
            if (_modSamples > 0)
                foreach (var kv in _modMsSum.OrderByDescending(k => k.Value))
                    sb.AppendLine($"  {kv.Key,-16} {kv.Value / _modSamples:0.0000}");
            sb.AppendLine($"NPC do mod tao (toi da trong luc do): {_maxSpawned} / ngan sach {Perf.SpawnBudget}");
            long memEnd = GC.GetTotalMemory(false);
            sb.AppendLine($"Bo nho managed: {_memStart / 1048576.0:0.0} MB -> {memEnd / 1048576.0:0.0} MB (GC co the dao dong; tang deu qua nhieu lan do moi dang ngo leak)");

            try
            {
                string path = Path.Combine(BaseDirectory, $"GtaMods-benchmark-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
                File.WriteAllText(path, sb.ToString());
                Notification.Show($"~g~Benchmark xong:~s~ {summary}~n~Bao cao: scripts\\{Path.GetFileName(path)}");
            }
            catch (Exception ex)
            {
                Notification.Show($"~r~Khong ghi duoc bao cao:~s~ {ex.Message}");
            }
        }

        private static void Stats(List<float> s, out float fps, out float low1, out float avgFt)
        {
            fps = low1 = avgFt = 0f;
            if (s.Count == 0) return;
            double sum = 0;
            for (int i = 0; i < s.Count; i++) sum += s[i];
            avgFt = (float)(sum / s.Count);
            fps = 1000f / avgFt;
            low1 = OnePercentLowFps(s.ToArray(), s.Count);
        }
    }
}
