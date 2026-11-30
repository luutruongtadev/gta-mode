using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GtaMods.Core
{
    /// <summary>
    /// Mã hóa / giải mã kho đồ khi lưu file (thuần C#, không gọi hàm GTA -> có test tự động).
    /// Định dạng một kho: id*sốlượng{khoá=giátrị,khoá=giátrị};id*sốlượng;...
    /// Ký tự đặc biệt trong id / khoá / giá trị được mã hóa kiểu %XX để không phá cấu trúc.
    /// </summary>
    public static class InventoryCodec
    {
        public static string Serialize(IList<ItemStack> items)
        {
            var sb = new StringBuilder();
            foreach (ItemStack s in items)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(Escape(s.Id)).Append('*').Append(s.Quantity.ToString(CultureInfo.InvariantCulture));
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
            return sb.ToString();
        }

        /// <summary>Giải mã; mục hỏng bị bỏ qua (báo qua onError) để không mất cả kho.</summary>
        public static List<ItemStack> Parse(string raw, Action<string> onError = null)
        {
            var list = new List<ItemStack>();
            if (string.IsNullOrEmpty(raw)) return list;
            foreach (string part in raw.Split(';'))
            {
                if (part.Length == 0) continue;
                try
                {
                    string head = part, data = null;
                    int brace = part.IndexOf('{');
                    if (brace >= 0) { head = part.Substring(0, brace); data = part.Substring(brace + 1).TrimEnd('}'); }
                    string[] hq = head.Split('*');
                    if (hq.Length != 2) throw new FormatException("thieu so luong: " + part);
                    var s = new ItemStack { Id = Unescape(hq[0]), Quantity = int.Parse(hq[1], NumberStyles.Integer, CultureInfo.InvariantCulture) };
                    if (data != null)
                        foreach (string kv in data.Split(','))
                        {
                            int eq = kv.IndexOf('=');
                            if (eq > 0) s.Data[Unescape(kv.Substring(0, eq))] = Unescape(kv.Substring(eq + 1));
                        }
                    if (s.Quantity > 0 && s.Id.Length > 0) list.Add(s);
                }
                catch (Exception ex)
                {
                    onError?.Invoke(ex.Message);
                }
            }
            return list;
        }

        public static string Escape(string s) => s.Replace("%", "%25").Replace(";", "%3B").Replace("*", "%2A").Replace("{", "%7B")
            .Replace("}", "%7D").Replace(",", "%2C").Replace("=", "%3D");

        public static string Unescape(string s)
        {
            // Giải mã một lượt từ trái sang phải (tránh giải mã hai lần các chuỗi như "%253B")
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '%' && i + 2 < s.Length &&
                    int.TryParse(s.Substring(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                {
                    sb.Append((char)code);
                    i += 2;
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        /// <summary>Liệt kê các khoá trong một mục [section] của nội dung file .ini (bỏ qua giá trị rỗng, chú thích).</summary>
        public static List<string> ParseSectionKeys(IEnumerable<string> lines, string section)
        {
            var keys = new List<string>();
            bool inSection = false;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    inSection = line.Substring(1, line.Length - 2).Equals(section, StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inSection || line.StartsWith(";") || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq > 0 && line.Substring(eq + 1).Trim().Length > 0) keys.Add(line.Substring(0, eq).Trim());
            }
            return keys;
        }
    }
}
