using System;
using System.Windows.Forms;
using GTA;
using GTA.UI;
using GtaMods.Shared;

namespace ModTemplate
{
    /// <summary>
    /// Điểm vào của mod. ScriptHookVDotNet tự khởi tạo mọi class kế thừa Script.
    /// </summary>
    public class Main : Script
    {
        private readonly Keys _toggleKey;
        private bool _enabled;
        private int _nextUpdate;

        public Main()
        {
            // Đọc scripts/ModTemplate.ini (nếu có)
            _toggleKey = Settings.GetValue("General", "ToggleKey", Keys.F9);

            // Bọc tick: đo thời gian xử lý, bắt lỗi, bật/tắt qua GtaMods.ini [Modules]
            Tick += Perf.Wrap(this, "ModTemplate", OnTick);
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += OnAborted;
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!_enabled || ModUtil.ShouldPause()) return;

            // Chỉ đặt ở đây thứ cần phản hồi tức thời (phím, vẽ HUD).
            // Logic còn lại chạy theo chu kỳ, tự giãn ra khi game chịu tải:
            if (ModUtil.Every(ref _nextUpdate, 500))
            {
                // Dùng SharedScan.Peds(bán kính) thay vì World.GetNearbyPeds; không dùng LINQ ở đây.
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _toggleKey) return;
            _enabled = !_enabled;
            Notification.Show($"ModTemplate: {(_enabled ? "~g~BAT" : "~r~TAT")}");
        }

        private void OnAborted(object sender, EventArgs e)
        {
            // Dọn dẹp khi script bị reload/unload (xoá entity đã spawn, v.v.)
        }
    }
}
