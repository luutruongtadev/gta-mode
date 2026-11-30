using System;
using System.Collections.Generic;
using System.Windows.Forms;
using GTA;
using GtaMods.Shared;
using GTA.Math;
using GTA.UI;

namespace HelloWorld
{
    /// <summary>
    /// Mod mẫu: spawn xe, bật/tắt bất tử, hồi máu + xoá truy nã.
    /// </summary>
    public class Main : Script
    {
        private readonly Keys _spawnKey;
        private readonly Keys _godKey;
        private readonly Keys _healKey;
        private readonly string _vehicleModel;

        private readonly List<Vehicle> _spawned = new List<Vehicle>();
        private bool _godMode;

        public Main()
        {
            _spawnKey = Settings.GetValue("Keys", "SpawnVehicle", Keys.F5);
            _godKey = Settings.GetValue("Keys", "ToggleGodMode", Keys.F6);
            _healKey = Settings.GetValue("Keys", "HealAndClearWanted", Keys.F7);
            _vehicleModel = Settings.GetValue("Vehicle", "Model", "adder");

            Tick += OnTick;
            KeyDown += Perf.WrapKey(GetType().Namespace, OnKeyDown);
            Aborted += OnAborted;
        }

        private void OnTick(object sender, EventArgs e)
        {
            Ped player = Game.Player.Character;
            if (_godMode && player.IsInvincible == false)
                player.IsInvincible = true;
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == _spawnKey) SpawnVehicle();
            else if (e.KeyCode == _godKey) ToggleGodMode();
            else if (e.KeyCode == _healKey) HealAndClearWanted();
        }

        private void SpawnVehicle()
        {
            var model = new Model(_vehicleModel);
            if (!model.IsInCdImage || !model.IsVehicle)
            {
                Notification.Show($"~r~Model khong hop le: {_vehicleModel}");
                return;
            }
            if (!model.Request(1000))
            {
                Notification.Show("~r~Khong tai duoc model xe");
                return;
            }

            Ped player = Game.Player.Character;
            Vector3 pos = player.Position + player.ForwardVector * 5f;
            Vehicle vehicle = World.CreateVehicle(model, pos, player.Heading + 90f);
            model.MarkAsNoLongerNeeded();

            if (vehicle == null) return;
            vehicle.PlaceOnGround();
            _spawned.Add(vehicle);
            Notification.Show($"Da spawn ~b~{_vehicleModel}");
        }

        private void ToggleGodMode()
        {
            _godMode = !_godMode;
            Game.Player.Character.IsInvincible = _godMode;
            Notification.Show($"Bat tu: {(_godMode ? "~g~BAT" : "~r~TAT")}");
        }

        private void HealAndClearWanted()
        {
            Ped player = Game.Player.Character;
            player.Health = player.MaxHealth;
            player.Armor = 100;
            Game.Player.WantedLevel = 0;
            Notification.Show("~g~Da hoi mau & xoa truy na");
        }

        private void OnAborted(object sender, EventArgs e)
        {
            Game.Player.Character.IsInvincible = false;
            foreach (Vehicle v in _spawned)
                if (v != null && v.Exists()) v.MarkAsNoLongerNeeded();
            _spawned.Clear();
        }
    }
}
