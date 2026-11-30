using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Native;

namespace GtaMods.Core
{
    /// <summary>
    /// Save Manager: lưu dữ liệu vào scripts\GtaMods.save.ini.
    /// Ghi có "debounce": đánh dấu bẩn rồi chỉ ghi đĩa tối đa mỗi 15 giây (hoặc khi gọi Flush lúc unload),
    /// tránh I/O liên tục trên game thread.
    /// </summary>
    public static class SaveManager
    {
        private static ScriptSettings _file;
        private static bool _dirty;
        private static int _nextWrite;

        private static ScriptSettings File
        {
            get
            {
                if (_file != null) return _file;
                string dir = Path.GetDirectoryName(typeof(SaveManager).Assembly.Location) ?? ".";
                _file = ScriptSettings.Load(Path.Combine(dir, "GtaMods.save.ini"));
                return _file;
            }
        }

        public static string Get(string section, string key, string fallback = "") => File.GetValue(section, key, fallback);

        public static void Set(string section, string key, string value)
        {
            File.SetValue(section, key, value);
            _dirty = true;
        }

        /// <summary>Gọi định kỳ (module nào cũng được): ghi file nếu có thay đổi và đã quá hạn debounce.</summary>
        public static void Tick()
        {
            if (!_dirty || Game.GameTime < _nextWrite) return;
            Flush();
        }

        public static void Flush()
        {
            if (!_dirty) return;
            try
            {
                File.Save();
                _dirty = false;
                _nextWrite = Game.GameTime + 15_000;
            }
            catch (Exception ex)
            {
                CoreLog.Write("SaveManager", "Khong ghi duoc file luu: " + ex.Message);
                _nextWrite = Game.GameTime + 60_000;
            }
        }
    }

    /// <summary>
    /// Configuration / Module Manager: bật tắt module và từng tính năng qua scripts\GtaMods.ini
    /// ([Modules] TenModule=true, [Features] TenModule.TenTinhNang=true). Mặc định đều bật.
    /// </summary>
    public static class Features
    {
        private static ScriptSettings _cfg;

        private static ScriptSettings Cfg
        {
            get
            {
                if (_cfg != null) return _cfg;
                string dir = Path.GetDirectoryName(typeof(Features).Assembly.Location) ?? ".";
                _cfg = ScriptSettings.Load(Path.Combine(dir, "GtaMods.ini"));
                return _cfg;
            }
        }

        public static bool Module(string module) => Cfg.GetValue("Modules", module, true);

        public static bool Feature(string module, string feature, bool fallback = true) =>
            Cfg.GetValue("Features", module + "." + feature, fallback);
    }

    /// <summary>
    /// Quản lý quyền điều khiển NPC: module phải "mượn" NPC trước khi giao task, tránh nhiều module ghi đè
    /// task của nhau. Ưu tiên cao hơn được lấy quyền từ ưu tiên thấp hơn; quyền tự hết hạn.
    /// </summary>
    public static class NpcControl
    {
        private sealed class Lease
        {
            public string Owner;
            public int Priority;
            public int ExpiresAt;
        }

        private static readonly Dictionary<int, Lease> Leases = new Dictionary<int, Lease>();

        /// <summary>Xin quyền điều khiển NPC. Trả về true nếu được (hoặc đã sở hữu).</summary>
        public static bool TryAcquire(Ped ped, string owner, int priority, int durationMs)
        {
            if (ped == null || !ped.Exists()) return false;
            int now = Game.GameTime;
            if (Leases.TryGetValue(ped.Handle, out Lease l) && l.ExpiresAt > now && l.Owner != owner && l.Priority >= priority)
                return false;
            Leases[ped.Handle] = new Lease { Owner = owner, Priority = priority, ExpiresAt = now + durationMs };
            if (Leases.Count > 256) Prune(now);
            return true;
        }

        public static bool IsOwnedByOther(Ped ped, string owner) =>
            ped != null && Leases.TryGetValue(ped.Handle, out Lease l) && l.ExpiresAt > Game.GameTime && l.Owner != owner;

        public static void Release(Ped ped, string owner)
        {
            if (ped != null && Leases.TryGetValue(ped.Handle, out Lease l) && l.Owner == owner) Leases.Remove(ped.Handle);
        }

        public static void ReleaseAll(string owner)
        {
            var remove = new List<int>();
            foreach (var kv in Leases) if (kv.Value.Owner == owner) remove.Add(kv.Key);
            foreach (int h in remove) Leases.Remove(h);
        }

        private static void Prune(int now)
        {
            var remove = new List<int>();
            foreach (var kv in Leases) if (kv.Value.ExpiresAt <= now) remove.Add(kv.Key);
            foreach (int h in remove) Leases.Remove(h);
        }
    }

    /// <summary>
    /// Định danh xe bền vững: model + biển số (KHÔNG dùng entity handle, vì handle đổi mỗi lần xe được tạo lại).
    /// </summary>
    public static class VehicleId
    {
        public static string Of(Vehicle v) => $"{(uint)v.Model.Hash:X8}_{v.Mods.LicensePlate.Trim().Replace(' ', '_')}";

        /// <summary>Xe "quan trọng": xe cá nhân (có biểu tượng trên bản đồ) hoặc xe người chơi đang/vừa lái.</summary>
        public static bool IsImportant(Vehicle v)
        {
            if (v == null || !v.Exists()) return false;
            if (v.AttachedBlip != null && v.AttachedBlip.Exists()) return true;
            Ped p = Game.Player.Character;
            return v == p.CurrentVehicle || v == p.LastVehicle;
        }

        public static bool IsLockedForPlayer(Vehicle v)
        {
            VehicleLockStatus s = v.LockStatus;
            bool locked = s != VehicleLockStatus.None && s != VehicleLockStatus.Unlocked;
            return locked && !IsImportant(v);
        }
    }

    /// <summary>Nhân vật hiện tại (Michael / Franklin / Trevor / Other) - dùng làm khóa dữ liệu.</summary>
    public static class Character
    {
        private static int _michael, _franklin, _trevor; // hash model tính một lần (hàm này được gọi mỗi frame)
        public static string Current
        {
            get
            {
                if (_michael == 0)
                {
                    _michael = Game.GenerateHash("player_zero");
                    _franklin = Game.GenerateHash("player_one");
                    _trevor = Game.GenerateHash("player_two");
                }
                int h = Game.Player.Character.Model.Hash;
                if (h == _michael) return "Michael";
                if (h == _franklin) return "Franklin";
                if (h == _trevor) return "Trevor";
                return "Other";
            }
        }
    }
}
