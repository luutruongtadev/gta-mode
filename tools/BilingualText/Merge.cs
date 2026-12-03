using System;
using System.Text;

namespace BilingualText
{
    /// <summary>Tùy chọn ghép song ngữ.</summary>
    public sealed class MergeOptions
    {
        /// <summary>Chỉ ghép câu tiếng Anh có ít nhất ngần này từ (bỏ qua tên, nhãn menu ngắn để khỏi tràn khung).</summary>
        public int MinWords = 3;
        /// <summary>Mã màu GTA cho dòng tiếng Việt ("c" = xám, "b" = xanh, "y" = vàng...). Rỗng = giữ màu chữ.</summary>
        public string VietColor = "c";
        /// <summary>true: tiếng Việt ở trên, tiếng Anh ở dưới.</summary>
        public bool VietFirst;
        /// <summary>Bỏ qua câu ghép dài hơn ngần này ký tự.</summary>
        public int MaxLength = 1000;
    }

    /// <summary>Luật ghép một câu tiếng Anh với bản dịch tiếng Việt (thuần, test được).</summary>
    public static class Merge
    {
        public const string NewLine = "~n~";

        /// <summary>Đếm từ thật (bỏ các mã ~x~ của GTA như ~y~, ~s~, ~INPUT_CONTEXT~, ~n~).</summary>
        public static int CountWords(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int words = 0;
            bool inWord = false, inToken = false;
            foreach (char c in text)
            {
                if (c == '~') { inToken = !inToken; inWord = false; continue; }
                if (inToken) continue;
                if (char.IsWhiteSpace(c)) { inWord = false; continue; }
                if (!inWord && char.IsLetterOrDigit(c)) { words++; inWord = true; }
            }
            return words;
        }

        /// <summary>Có nên ghép không: có bản dịch, khác bản gốc, câu đủ dài, chưa ghép trước đó, không quá dài.</summary>
        public static bool ShouldMerge(string en, string vi, MergeOptions o)
        {
            if (string.IsNullOrWhiteSpace(en) || string.IsNullOrWhiteSpace(vi)) return false;
            if (string.Equals(en.Trim(), vi.Trim(), StringComparison.Ordinal)) return false;
            if (vi.Contains(en)) return false; // đã là câu song ngữ (chạy công cụ hai lần)
            if (CountWords(en) < Math.Max(1, o.MinWords)) return false;
            return Combine(en, vi, o).Length <= o.MaxLength;
        }

        /// <summary>"English~n~~c~Tieng Viet~s~" (hoặc ngược lại nếu VietFirst).</summary>
        public static string Combine(string en, string vi, MergeOptions o)
        {
            string color = "~" + o.VietColor + "~";
            // Câu dịch có mã màu riêng (~y~...~s~): sau mỗi ~s~ quay lại màu của dòng tiếng Việt, không về trắng
            string viPart = string.IsNullOrEmpty(o.VietColor) ? vi : color + vi.Replace("~s~", "~s~" + color) + "~s~";
            var sb = new StringBuilder(en.Length + vi.Length + 12);
            if (o.VietFirst) sb.Append(viPart).Append(NewLine).Append(en);
            else sb.Append(en).Append(NewLine).Append(viPart);
            return sb.ToString();
        }

        /// <summary>Mã màu hợp lệ: rỗng hoặc 1 chữ cái thường.</summary>
        public static bool ValidColor(string c) => string.IsNullOrEmpty(c) || c.Length == 1 && c[0] >= 'a' && c[0] <= 'z';
    }
}
