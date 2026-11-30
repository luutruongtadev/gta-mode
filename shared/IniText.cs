using System;
using System.Collections.Generic;

namespace GtaMods.Shared
{
    /// <summary>
    /// Sửa một khóa trong nội dung file .ini mà giữ nguyên mọi dòng khác (kể cả chú thích).
    /// Thuần C# (không gọi hàm GTA) -> có test tự động trong tests/.
    /// </summary>
    internal static class IniText
    {
        public static List<string> SetValue(IList<string> input, string section, string key, string value)
        {
            var lines = new List<string>(input);
            int sectionStart = -1, sectionEnd = lines.Count;
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (!t.StartsWith("[") || !t.EndsWith("]")) continue;
                if (sectionStart >= 0) { sectionEnd = i; break; }
                if (t.Substring(1, t.Length - 2).Trim().Equals(section, StringComparison.OrdinalIgnoreCase)) sectionStart = i;
            }

            if (sectionStart < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Trim() != "") lines.Add("");
                lines.Add($"[{section}]");
                lines.Add($"{key}={value}");
                return lines;
            }

            int found = -1, lastContent = sectionStart;
            for (int i = sectionStart + 1; i < sectionEnd; i++)
            {
                string t = lines[i].Trim();
                if (t != "") lastContent = i;
                if (t.StartsWith(";") || t.StartsWith("#")) continue;
                int eq = t.IndexOf('=');
                if (eq > 0 && t.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) { found = i; break; }
            }
            if (found >= 0) lines[found] = $"{key}={value}";
            else lines.Insert(lastContent + 1, $"{key}={value}");
            return lines;
        }
    }
}
