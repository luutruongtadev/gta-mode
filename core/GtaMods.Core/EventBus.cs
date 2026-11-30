using System;
using System.Collections.Generic;
using System.IO;

namespace GtaMods.Core
{
    /// <summary>
    /// Event Bus dùng chung giữa các module. Mỗi handler được cô lập: handler lỗi bị ghi log và tự gỡ
    /// sau nhiều lần lỗi, không làm hỏng module phát sự kiện hay các handler khác.
    /// Chạy đồng bộ trên game thread (ScriptHookVDotNet chạy mọi script trên cùng thread).
    /// </summary>
    public static class EventBus
    {
        private sealed class Sub
        {
            public string Owner;
            public Delegate Handler;
            public int Errors;
        }

        private static readonly Dictionary<Type, List<Sub>> Subs = new Dictionary<Type, List<Sub>>();

        public static void Subscribe<T>(string owner, Action<T> handler)
        {
            if (!Subs.TryGetValue(typeof(T), out List<Sub> list)) Subs[typeof(T)] = list = new List<Sub>();
            list.Add(new Sub { Owner = owner, Handler = handler });
        }

        /// <summary>Gỡ mọi handler của một module (gọi khi module bị unload/reload).</summary>
        public static void UnsubscribeAll(string owner)
        {
            foreach (List<Sub> list in Subs.Values) list.RemoveAll(s => s.Owner == owner);
        }

        public static void Publish<T>(T evt)
        {
            if (!Subs.TryGetValue(typeof(T), out List<Sub> list) || list.Count == 0) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (i >= list.Count) continue;
                Sub s = list[i];
                try
                {
                    ((Action<T>)s.Handler)(evt);
                }
                catch (Exception ex)
                {
                    s.Errors++;
                    CoreLog.Write(s.Owner, $"Loi xu ly su kien {typeof(T).Name}: {ex}");
                    if (s.Errors >= 10)
                    {
                        list.RemoveAt(i);
                        CoreLog.Write(s.Owner, $"Go handler {typeof(T).Name} vi loi lien tuc.");
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------ các sự kiện dùng chung

    /// <summary>Kho đồ thay đổi (thêm / bớt / chuyển).</summary>
    public sealed class InventoryChanged
    {
        public string ContainerId;
    }

    /// <summary>Một vũ khí được chuyển ra khỏi người chơi (vào cốp / tủ) hoặc ngược lại.</summary>
    public sealed class WeaponMoved
    {
        public uint WeaponHash;
        public string From, To;
    }

    /// <summary>Ghi log có giới hạn tần suất ra scripts\GtaMods.log.</summary>
    public static class CoreLog
    {
        private static readonly Dictionary<string, DateTime> Last = new Dictionary<string, DateTime>();

        public static void Write(string module, string message)
        {
            DateTime now = DateTime.Now;
            if (Last.TryGetValue(module + message.GetHashCode(), out DateTime t) && (now - t).TotalSeconds < 10) return;
            Last[module + message.GetHashCode()] = now;
            if (Last.Count > 200) Last.Clear();
            try
            {
                string dir = Path.GetDirectoryName(typeof(CoreLog).Assembly.Location) ?? ".";
                File.AppendAllText(Path.Combine(dir, "GtaMods.log"), $"[{now:yyyy-MM-dd HH:mm:ss}] [{module}] {message}{Environment.NewLine}");
            }
            catch { /* không để ghi log làm hỏng game */ }
        }
    }
}
