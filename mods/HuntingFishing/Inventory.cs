using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GTA;
using GtaMods.Shared;

namespace HuntingFishing
{
    internal enum ItemKind { Meat, Pelt, Fish }

    internal sealed class Item
    {
        public ItemKind Kind;
        public string Name;
        public int Value;

        public string Serialize() => $"{(int)Kind}|{Name.Replace("|", "/").Replace(";", ",")}|{Value}";

        public static Item Parse(string s)
        {
            string[] p = s.Split('|');
            return new Item { Kind = (ItemKind)int.Parse(p[0]), Name = p[1], Value = int.Parse(p[2], CultureInfo.InvariantCulture) };
        }
    }

    /// <summary>Túi đồ săn/câu, lưu theo nhân vật vào scripts\HuntingFishing.data.ini.</summary>
    internal sealed class Inventory
    {
        private readonly ScriptSettings _data;
        private readonly int _maxItems;
        private string _character;
        private List<Item> _items = new List<Item>();

        public Inventory(string baseDir, int maxItems)
        {
            _data = ScriptSettings.Load(Path.Combine(baseDir, "HuntingFishing.data.ini"));
            _maxItems = maxItems;
        }

        public IReadOnlyList<Item> Items => _items;
        public int Count => _items.Count;
        public int Max => _maxItems;
        public bool Full => _items.Count >= _maxItems;

        public void EnsureCharacter()
        {
            int hash = ModUtil.PlayerPed.Model.Hash;
            string who = hash == Game.GenerateHash("player_zero") ? "Michael"
                       : hash == Game.GenerateHash("player_one") ? "Franklin"
                       : hash == Game.GenerateHash("player_two") ? "Trevor" : "Other";
            if (who == _character) return;
            _character = who;
            string raw = _data.GetValue(_character, "Items", "");
            _items = raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(Item.Parse).ToList();
        }

        /// <summary>Thêm đồ; trả về số món thêm được (túi có thể đầy).</summary>
        public int Add(IEnumerable<Item> items)
        {
            int added = 0;
            foreach (Item i in items)
            {
                if (Full) break;
                _items.Add(i);
                added++;
            }
            Save();
            return added;
        }

        public int Sell(Func<Item, bool> filter)
        {
            int total = _items.Where(filter).Sum(i => i.Value);
            _items.RemoveAll(i => filter(i));
            Save();
            return total;
        }

        private void Save()
        {
            if (_character == null) return;
            _data.SetValue(_character, "Items", string.Join(";", _items.Select(i => i.Serialize())));
            _data.Save();
        }
    }
}
