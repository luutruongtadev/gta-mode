using System;
using System.Windows.Forms;
using GTA;
using GTA.UI;

namespace ModTemplate
{
    /// <summary>
    /// Điểm vào của mod. ScriptHookVDotNet tự khởi tạo mọi class kế thừa Script.
    /// </summary>
    public class Main : Script
    {
        private readonly Keys _toggleKey;
        private bool _enabled;

        public Main()
        {
            // Đọc scripts/ModTemplate.ini (nếu có)
            _toggleKey = Settings.GetValue("General", "ToggleKey", Keys.F9);

            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += OnAborted;
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (!_enabled) return;
            // Logic chạy mỗi frame đặt ở đây.
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != _toggleKey) return;
            _enabled = !_enabled;
            Notification.Show($"ModTemplate: {(_enabled ? "~g~BẬT" : "~r~TẮT")}");
        }

        private void OnAborted(object sender, EventArgs e)
        {
            // Dọn dẹp khi script bị reload/unload (xoá entity đã spawn, v.v.)
        }
    }
}
