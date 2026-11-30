using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using GTA;
using GTA.UI;
using GtaMods.Core;
using CoreInv = GtaMods.Core.Inventory;

namespace HuntingFishing
{
    internal enum ItemKind { Meat, Pelt, Fish }

    /// <summary>Một món đồ săn / câu (thịt, da, cá) – là một ItemStack trong kho đồ chung của GtaMods.Core.</summary>
    internal sealed class Item
    {
        public ItemKind Kind;
        public string Name;
        public int Value;
        public float Kg;
        public ItemStack Stack;      // khi đã nằm trong kho
        public Container Source;     // kho đang chứa

        public static string IdOf(ItemKind k) => k == ItemKind.Meat ? CoreInv.MeatId : k == ItemKind.Pelt ? CoreInv.PeltId : CoreInv.FishId;

        public static bool TryKind(string id, out ItemKind kind)
        {
            kind = ItemKind.Fish;
            if (id == CoreInv.MeatId) { kind = ItemKind.Meat; return true; }
            if (id == CoreInv.PeltId) { kind = ItemKind.Pelt; return true; }
            return id == CoreInv.FishId;
        }
    }

    /// <summary>
    /// Túi đồ săn / câu nay nằm trong KHO ĐỒ CHUNG (GtaMods.Core): kho trên người tính bằng kg, chung giới hạn
    /// với vũ khí (WeaponSystem), cất được vào cốp xe / khoang thuyền (TrunkInventory).
    /// Món quá nặng để mang (cá ngừ, cá kiếm...) tự cho vào cốp xe / khoang thuyền vừa dùng nếu ở gần.
    /// </summary>
    internal sealed class LootBag
    {
        private readonly float _carryKg, _vehicleRange;
        private readonly string _oldDataPath;
        private readonly List<Item> _buffer = new List<Item>();

        public LootBag(string baseDir, float carryKgFallback, float vehicleRange)
        {
            _carryKg = carryKgFallback;
            _vehicleRange = vehicleRange;
            _oldDataPath = Path.Combine(baseDir, "HuntingFishing.data.ini");
        }

        /// <summary>Kho trên người: của WeaponSystem nếu có cài (cùng giới hạn kg), ngược lại tự tạo cùng định danh.</summary>
        public Container Bag =>
            WeaponRules.PlayerContainer?.Invoke() ?? CoreInv.Get(CoreInv.PlayerContainerId(Character.Current), _carryKg, true);

        public string WeightText => $"{Bag.Weight:0.0}/{Bag.MaxWeight:0} kg";

        /// <summary>Đồ săn / câu trong một kho (list tái sử dụng - không giữ lại).</summary>
        public List<Item> ItemsIn(Container c)
        {
            _buffer.Clear();
            if (c == null) return _buffer;
            foreach (ItemStack s in c.Items)
            {
                if (!Item.TryKind(s.Id, out ItemKind kind)) continue;
                _buffer.Add(new Item
                {
                    Kind = kind, Name = CoreInv.DisplayName(s), Value = CoreInv.ValueOf(s),
                    Kg = CoreInv.StackWeight(s), Stack = s, Source = c
                });
            }
            return _buffer;
        }

        public List<Item> Items => ItemsIn(Bag);

        /// <summary>Kho của xe / thuyền người chơi vừa dùng nếu ở gần (null nếu không có).</summary>
        public Container NearbyVehicleStorage(float range, out string name)
        {
            name = null;
            Ped p = Game.Player.Character;
            Vehicle v = p.CurrentVehicle ?? p.LastVehicle;
            if (v == null || !v.Exists() || !Trunks.HasTrunk(v) || v.Position.DistanceTo(p.Position) > range) return null;
            name = Trunks.StorageName(v);
            return Trunks.ContainerFor(v);
        }

        /// <summary>Cất món đồ: vào người nếu vừa, không thì cốp xe / khoang thuyền gần. Trả về nơi cất, null nếu không đâu chứa nổi.</summary>
        public string Store(Item it)
        {
            var probe = new ItemStack { Id = Item.IdOf(it.Kind), Quantity = 1 };
            probe.SetFloat("kg", it.Kg);

            Container dest = null;
            string where = null;
            Container bag = Bag;
            if (bag.CanFitStack(probe)) { dest = bag; where = "tui"; }
            else
            {
                Container veh = NearbyVehicleStorage(_vehicleRange, out string vname);
                if (veh != null && veh.CanFitStack(probe)) { dest = veh; where = vname; }
            }
            if (dest == null) return null;

            CoreInv.Add(dest, probe.Id, 1, new Dictionary<string, string>
            {
                ["name"] = it.Name,
                ["value"] = it.Value.ToString(CultureInfo.InvariantCulture),
                ["kg"] = it.Kg.ToString("0.##", CultureInfo.InvariantCulture),
            });
            return where;
        }

        /// <summary>Bán các món thỏa điều kiện từ các kho cho trước; trả về tổng tiền.</summary>
        public int Sell(IEnumerable<Container> sources, Func<Item, bool> filter)
        {
            int total = 0;
            foreach (Container c in sources)
            {
                if (c == null) continue;
                var sell = new List<Item>(ItemsIn(c));
                foreach (Item i in sell)
                {
                    if (!filter(i)) continue;
                    total += i.Value;
                    CoreInv.RemoveStack(c, i.Stack);
                }
            }
            return total;
        }

        // ------------------------------------------------------------------ chuyển dữ liệu túi cũ

        /// <summary>Chuyển túi đồ cũ (HuntingFishing.data.ini) của nhân vật hiện tại sang kho chung, mỗi nhân vật một lần.</summary>
        public void MigrateCurrentCharacter()
        {
            string who = Character.Current;
            string flag = "HuntingFishing." + who;
            if (SaveManager.Get("Migration", flag, "") == "done") return;
            SaveManager.Set("Migration", flag, "done");
            if (!File.Exists(_oldDataPath)) return;

            try
            {
                ScriptSettings old = ScriptSettings.Load(_oldDataPath);
                string raw = old.GetValue(who, "Items", "");
                int moved = 0;
                Container bag = Bag;
                foreach (string part in raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] p = part.Split('|');
                    if (p.Length < 3 || !int.TryParse(p[0], out int k) || !int.TryParse(p[2], out int value)) continue;
                    var kind = (ItemKind)k;
                    float kg = kind == ItemKind.Meat ? 3f : kind == ItemKind.Pelt ? 2f : FishKgFromName(p[1]);
                    // Đồ cũ được thêm thẳng vào người (kể cả khi quá nặng) để không mất đồ
                    CoreInv.Add(bag, Item.IdOf(kind), 1, new Dictionary<string, string>
                    {
                        ["name"] = p[1], ["value"] = value.ToString(CultureInfo.InvariantCulture),
                        ["kg"] = kg.ToString("0.##", CultureInfo.InvariantCulture),
                    });
                    moved++;
                }
                if (moved > 0)
                    Notification.Show($"~g~Da chuyen {moved} mon~s~ tu tui san/cau cu sang kho do chung." +
                                      (bag.Weight > bag.MaxWeight ? "~n~~o~Ban dang mang qua nang - hay ban bot hoac cat vao cop xe." : ""));
            }
            catch (Exception ex)
            {
                CoreLog.Write("HuntingFishing", "Chuyen tui cu that bai: " + ex.Message);
            }
        }

        private static float FishKgFromName(string name)
        {
            Match m = Regex.Match(name, @"(\d+(?:[.,]\d+)?)\s*kg");
            return m.Success && float.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float kg) ? kg : 1f;
        }
    }
}
