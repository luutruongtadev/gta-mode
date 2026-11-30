using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GTA;
using GTA.Native;

namespace GtaMods.Core
{
    public enum ItemCategory { Weapon, Ammo, Cash, Loot, Misc }

    /// <summary>Định nghĩa vật phẩm (đăng ký một lần, dùng chung mọi module).</summary>
    public sealed class ItemDef
    {
        public string Id;
        public string Name;
        public ItemCategory Category;
        public float Weight;        // kg mỗi đơn vị
        public bool Stackable;
    }

    /// <summary>Một chồng vật phẩm. Vật phẩm không xếp chồng (vũ khí) có Quantity = 1 và dữ liệu riêng (độ bền...).</summary>
    public sealed class ItemStack
    {
        public string Id;
        public int Quantity;
        public readonly Dictionary<string, string> Data = new Dictionary<string, string>();

        public float GetFloat(string key, float fallback) =>
            Data.TryGetValue(key, out string v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : fallback;

        public void SetFloat(string key, float value) => Data[key] = value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>Kho đồ: túi người chơi, cốp xe, tủ ở nhà... Giới hạn bằng trọng lượng.</summary>
    public sealed class Container
    {
        public string Id;
        public float MaxWeight;
        public bool Persistent;           // có lưu ra file không
        public int LastUsed;
        public readonly List<ItemStack> Items = new List<ItemStack>();

        public float Weight
        {
            get
            {
                float w = 0f;
                for (int i = 0; i < Items.Count; i++) w += Inventory.StackWeight(Items[i]);
                return w;
            }
        }

        public int Count(string id)
        {
            int n = 0;
            for (int i = 0; i < Items.Count; i++) if (Items[i].Id == id) n += Items[i].Quantity;
            return n;
        }

        public ItemStack Find(string id)
        {
            for (int i = 0; i < Items.Count; i++) if (Items[i].Id == id) return Items[i];
            return null;
        }

        public bool CanFit(string id, int qty) => Weight + Inventory.WeightOf(id) * qty <= MaxWeight + 0.001f;

        /// <summary>Chồng vật phẩm (có thể có trọng lượng riêng, ví dụ con cá 3.2kg) có nhét vừa không.</summary>
        public bool CanFitStack(ItemStack s) => Weight + Inventory.StackWeight(s) <= MaxWeight + 0.001f;

        /// <summary>Số lượng tối đa của vật phẩm còn nhét vừa.</summary>
        public int MaxFit(string id)
        {
            float w = Inventory.WeightOf(id);
            if (w <= 0f) return int.MaxValue;
            return Math.Max(0, (int)((MaxWeight - Weight + 0.001f) / w));
        }
    }

    /// <summary>
    /// Inventory Manager dùng chung. Mọi module thao tác qua đây -> không có kho đồ trùng lặp.
    /// Kho bền vững được lưu qua SaveManager (debounce), kho tạm (xe ngẫu nhiên) chỉ ở RAM.
    /// </summary>
    public static class Inventory
    {
        private const string Section = "Inventory";
        private const int MaxPersistentTrunks = 50;

        private static readonly Dictionary<string, ItemDef> Defs = new Dictionary<string, ItemDef>();
        private static readonly Dictionary<string, Container> Containers = new Dictionary<string, Container>();

        // ---------------------------------------------------------------- định nghĩa

        public static void Register(ItemDef def) => Defs[def.Id] = def;

        public static ItemDef Def(string id) => Defs.TryGetValue(id, out ItemDef d) ? d : null;

        public static float WeightOf(string id) => Defs.TryGetValue(id, out ItemDef d) ? d.Weight : 0.5f;

        public static string NameOf(string id) => Defs.TryGetValue(id, out ItemDef d) ? d.Name : id;

        /// <summary>Trọng lượng một chồng: dùng Data["kg"] (trọng lượng riêng mỗi đơn vị) nếu có, ngược lại theo định nghĩa.</summary>
        public static float StackWeight(ItemStack s)
        {
            float per = s.Data.Count > 0 && s.Data.ContainsKey("kg") ? s.GetFloat("kg", WeightOf(s.Id)) : WeightOf(s.Id);
            return per * s.Quantity;
        }

        /// <summary>Tên hiển thị: Data["name"] (ví dụ "Ca hong 3.2kg") nếu có, ngược lại tên trong định nghĩa.</summary>
        public static string DisplayName(ItemStack s) =>
            s.Data.TryGetValue("name", out string n) && !string.IsNullOrEmpty(n) ? n : NameOf(s.Id);

        /// <summary>Giá trị (tiền) ghi trên vật phẩm, 0 nếu không có.</summary>
        public static int ValueOf(ItemStack s) => (int)s.GetFloat("value", 0f);

        // ---------------------------------------------------------------- kho

        /// <summary>Lấy (hoặc tạo) kho. Kho bền vững được nạp từ file lần đầu.</summary>
        public static Container Get(string id, float maxWeight, bool persistent)
        {
            if (Containers.TryGetValue(id, out Container c))
            {
                c.MaxWeight = maxWeight;
                if (persistent && !c.Persistent) { c.Persistent = true; Save(c); }
                c.LastUsed = Game.GameTime;
                return c;
            }
            c = new Container { Id = id, MaxWeight = maxWeight, Persistent = persistent, LastUsed = Game.GameTime };
            Load(c);
            if (!c.Persistent && c.Items.Count > 0) c.Persistent = true; // có dữ liệu cũ trong file
            Containers[id] = c;
            return c;
        }

        /// <summary>Kho đã nạp trong RAM (không tạo mới).</summary>
        public static Container TryGetLoaded(string id) => Containers.TryGetValue(id, out Container c) ? c : null;

        /// <summary>Đặt số lượng tuyệt đối của vật phẩm xếp chồng (dùng khi đồng bộ đạn với game).</summary>
        public static void SetCount(Container c, string id, int qty)
        {
            int cur = c.Count(id);
            if (qty > cur) Add(c, id, qty - cur);
            else if (qty < cur) Remove(c, id, cur - qty);
        }

        public static string PlayerContainerId(string character) => "player:" + character;
        public static string HomeContainerId(string character) => "home:" + character;
        public static string TrunkContainerId(string vehicleId) => "trunk:" + vehicleId;

        public static bool Exists(string id) => Containers.ContainsKey(id) || SaveManager.Get(Section, id, "") != "";

        /// <summary>Xóa sạch kho (ví dụ xe bị phá hủy).</summary>
        public static void Delete(string id)
        {
            Containers.Remove(id);
            SaveManager.Set(Section, id, "");
            EventBus.Publish(new InventoryChanged { ContainerId = id });
        }

        // ---------------------------------------------------------------- thao tác

        public static ItemStack Add(Container c, string id, int qty, Dictionary<string, string> data = null)
        {
            if (qty <= 0) return null;
            ItemDef def = Def(id);
            ItemStack stack = null;
            if (def == null || def.Stackable)
            {
                stack = c.Find(id);
                if (stack != null) stack.Quantity += qty;
            }
            if (stack == null)
            {
                stack = new ItemStack { Id = id, Quantity = def == null || def.Stackable ? qty : 1 };
                if (data != null) foreach (var kv in data) stack.Data[kv.Key] = kv.Value;
                c.Items.Add(stack);
                // vật phẩm không xếp chồng: mỗi đơn vị một chồng riêng
                for (int i = 1; def != null && !def.Stackable && i < qty; i++) c.Items.Add(new ItemStack { Id = id, Quantity = 1 });
            }
            Changed(c);
            return stack;
        }

        /// <summary>Bớt số lượng; trả về số thực sự đã bớt.</summary>
        public static int Remove(Container c, string id, int qty)
        {
            int removed = 0;
            for (int i = c.Items.Count - 1; i >= 0 && removed < qty; i--)
            {
                ItemStack s = c.Items[i];
                if (s.Id != id) continue;
                int take = Math.Min(s.Quantity, qty - removed);
                s.Quantity -= take;
                removed += take;
                if (s.Quantity <= 0) c.Items.RemoveAt(i);
            }
            if (removed > 0) Changed(c);
            return removed;
        }

        public static bool RemoveStack(Container c, ItemStack s)
        {
            bool ok = c.Items.Remove(s);
            if (ok) Changed(c);
            return ok;
        }

        /// <summary>Chuyển một chồng (vật phẩm không xếp chồng) sang kho khác, giữ nguyên dữ liệu riêng.</summary>
        public static bool MoveStack(Container from, Container to, ItemStack s)
        {
            if (!to.CanFitStack(s) || !from.Items.Remove(s)) return false;
            to.Items.Add(s);
            Changed(from);
            Changed(to);
            return true;
        }

        /// <summary>Chuyển vật phẩm xếp chồng; trả về số lượng đã chuyển (bị giới hạn bởi trọng lượng).</summary>
        public static int Move(Container from, Container to, string id, int qty)
        {
            qty = Math.Min(qty, Math.Min(from.Count(id), to.MaxFit(id)));
            if (qty <= 0) return 0;
            Remove(from, id, qty);
            Add(to, id, qty);
            return qty;
        }

        public static void Changed(Container c)
        {
            c.LastUsed = Game.GameTime;
            if (c.Persistent) Save(c);
            EventBus.Publish(new InventoryChanged { ContainerId = c.Id });
        }

        // ---------------------------------------------------------------- lưu / nạp
        // Định dạng: id*qty{k=v,k=v};id*qty;...

        private static void Save(Container c)
        {
            var sb = new StringBuilder();
            foreach (ItemStack s in c.Items)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(Escape(s.Id)).Append('*').Append(s.Quantity);
                if (s.Data.Count > 0)
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (var kv in s.Data)
                    {
                        if (!first) sb.Append(',');
                        sb.Append(Escape(kv.Key)).Append('=').Append(Escape(kv.Value));
                        first = false;
                    }
                    sb.Append('}');
                }
            }
            SaveManager.Set(Section, c.Id, sb.ToString());
            EnforceTrunkCap();
        }

        private static void Load(Container c)
        {
            string raw = SaveManager.Get(Section, c.Id, "");
            if (string.IsNullOrEmpty(raw)) return;
            foreach (string part in raw.Split(';'))
            {
                try
                {
                    string head = part, data = null;
                    int brace = part.IndexOf('{');
                    if (brace >= 0) { head = part.Substring(0, brace); data = part.Substring(brace + 1).TrimEnd('}'); }
                    string[] hq = head.Split('*');
                    var s = new ItemStack { Id = Unescape(hq[0]), Quantity = int.Parse(hq[1], CultureInfo.InvariantCulture) };
                    if (data != null)
                        foreach (string kv in data.Split(','))
                        {
                            int eq = kv.IndexOf('=');
                            if (eq > 0) s.Data[Unescape(kv.Substring(0, eq))] = Unescape(kv.Substring(eq + 1));
                        }
                    if (s.Quantity > 0) c.Items.Add(s);
                }
                catch (Exception ex)
                {
                    CoreLog.Write("Inventory", $"Bo qua muc hong trong kho {c.Id}: {ex.Message}");
                }
            }
        }

        /// <summary>Giữ tối đa N cốp xe bền vững trong RAM: bỏ bớt cốp lâu không dùng khỏi bộ nhớ (vẫn còn trong file).</summary>
        private static void EnforceTrunkCap()
        {
            int trunks = 0;
            foreach (var kv in Containers) if (kv.Key.StartsWith("trunk:")) trunks++;
            if (trunks <= MaxPersistentTrunks) return;
            string oldest = null;
            int oldestTime = int.MaxValue;
            foreach (var kv in Containers)
                if (kv.Key.StartsWith("trunk:") && kv.Value.LastUsed < oldestTime) { oldest = kv.Key; oldestTime = kv.Value.LastUsed; }
            if (oldest != null) Containers.Remove(oldest);
        }

        private static string Escape(string s) => s.Replace("%", "%25").Replace(";", "%3B").Replace("*", "%2A").Replace("{", "%7B")
            .Replace("}", "%7D").Replace(",", "%2C").Replace("=", "%3D");

        private static string Unescape(string s) => s.Replace("%3D", "=").Replace("%2C", ",").Replace("%7D", "}").Replace("%7B", "{")
            .Replace("%2A", "*").Replace("%3B", ";").Replace("%25", "%");

        // ---------------------------------------------------------------- vật phẩm chuẩn

        public const string CashId = "cash";
        public const string MeatId = "loot:meat";
        public const string PeltId = "loot:pelt";
        public const string FishId = "loot:fish";

        public static string WeaponItemId(uint weaponHash) => "weapon:" + weaponHash.ToString(CultureInfo.InvariantCulture);
        public static string AmmoItemId(uint ammoTypeHash) => "ammo:" + ammoTypeHash.ToString(CultureInfo.InvariantCulture);

        public static bool IsWeaponItem(string id, out uint hash)
        {
            hash = 0;
            return id.StartsWith("weapon:") && uint.TryParse(id.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out hash);
        }

        public static bool IsAmmoItem(string id, out uint hash)
        {
            hash = 0;
            return id.StartsWith("ammo:") && uint.TryParse(id.Substring(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out hash);
        }

        static Inventory()
        {
            Register(new ItemDef { Id = CashId, Name = "Tien mat ($)", Category = ItemCategory.Cash, Weight = 0.0001f, Stackable = true });
            // Chiến lợi phẩm săn bắn / câu cá: mỗi món một chồng riêng (tên, giá trị, kg trong Data)
            Register(new ItemDef { Id = MeatId, Name = "Thit", Category = ItemCategory.Loot, Weight = 3f, Stackable = false });
            Register(new ItemDef { Id = PeltId, Name = "Da thu", Category = ItemCategory.Loot, Weight = 2f, Stackable = false });
            Register(new ItemDef { Id = FishId, Name = "Ca", Category = ItemCategory.Loot, Weight = 1f, Stackable = false });
        }

        /// <summary>Đăng ký (một lần) định nghĩa cho vũ khí và loại đạn của nó.</summary>
        public static void EnsureWeaponDefs(uint weaponHash, string name, float weight, uint ammoType, string ammoName, float ammoWeight)
        {
            string wid = WeaponItemId(weaponHash);
            if (!Defs.ContainsKey(wid)) Register(new ItemDef { Id = wid, Name = name, Category = ItemCategory.Weapon, Weight = weight, Stackable = false });
            if (ammoType == 0) return;
            string aid = AmmoItemId(ammoType);
            if (!Defs.ContainsKey(aid)) Register(new ItemDef { Id = aid, Name = ammoName, Category = ItemCategory.Ammo, Weight = ammoWeight, Stackable = true });
        }
    }

    /// <summary>
    /// Luật mang vũ khí do module quản lý vũ khí đăng ký (giới hạn chính/phụ/cận chiến...).
    /// Không có module đó thì chỉ giới hạn bằng trọng lượng.
    /// </summary>
    public static class WeaponRules
    {
        /// <summary>(hash vũ khí) -> null nếu được phép mang thêm, ngược lại là lý do từ chối.</summary>
        public static Func<uint, string> CanCarry;

        /// <summary>Kho đồ trên người của nhân vật hiện tại (do module vũ khí cung cấp).</summary>
        public static Func<Container> PlayerContainer;

        public static string Check(uint weaponHash) => CanCarry?.Invoke(weaponHash);
    }
}
