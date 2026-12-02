using System;
using System.Collections.Generic;
using System.Text;

namespace Economy
{
    /// <summary>Một dòng lịch sử giao dịch của app BuckUp (số dương = tiền vào, âm = tiền ra).</summary>
    public struct BuckTx
    {
        public int Amount;
        public string Label;
        public string When;
    }

    /// <summary>
    /// Luật thuần của app BuckUp (không gọi hàm GTA) – để test tự động:
    /// lãi tiết kiệm, phí, lịch sử giao dịch (giới hạn số dòng) và mã hóa lịch sử để lưu file.
    /// </summary>
    public static class BuckRules
    {
        public const int MaxHistory = 30;
        private const char EntrySep = '^';
        private const char FieldSep = '|';

        /// <summary>Lãi một ngày cho số tiền tiết kiệm (làm tròn xuống, không âm).</summary>
        public static int DailyInterest(int savings, float percentPerDay)
        {
            if (savings <= 0 || percentPerDay <= 0f) return 0;
            return (int)(savings * (double)percentPerDay / 100.0);
        }

        /// <summary>Phí theo %, có mức tối thiểu; số tiền 0 thì không mất phí.</summary>
        public static int Fee(int amount, float percent, int minimum)
        {
            if (amount <= 0) return 0;
            int fee = (int)(amount * (double)percent / 100.0);
            return Math.Max(minimum, fee);
        }

        /// <summary>Thêm giao dịch mới lên đầu danh sách, cắt bớt dòng cũ khi vượt giới hạn.</summary>
        public static void Add(List<BuckTx> history, int amount, string label, string when, int max = MaxHistory)
        {
            if (amount == 0) return;
            history.Insert(0, new BuckTx { Amount = amount, Label = Clean(label), When = Clean(when) });
            if (history.Count > max) history.RemoveRange(max, history.Count - max);
        }

        /// <summary>Bỏ ký tự phân cách để chuỗi lưu file không bị vỡ.</summary>
        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
                if (c != EntrySep && c != FieldSep && c != '\r' && c != '\n' && c != '~') sb.Append(c);
            return sb.ToString();
        }

        public static string Encode(List<BuckTx> history)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < history.Count; i++)
            {
                if (i > 0) sb.Append(EntrySep);
                sb.Append(history[i].Amount).Append(FieldSep).Append(Clean(history[i].Label)).Append(FieldSep).Append(Clean(history[i].When));
            }
            return sb.ToString();
        }

        /// <summary>Đọc lịch sử từ file; dòng hỏng thì bỏ qua.</summary>
        public static List<BuckTx> Decode(string text, int max = MaxHistory)
        {
            var list = new List<BuckTx>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string entry in text.Split(EntrySep))
            {
                string[] f = entry.Split(FieldSep);
                if (f.Length < 2 || !int.TryParse(f[0], out int amount) || amount == 0) continue;
                list.Add(new BuckTx { Amount = amount, Label = f[1], When = f.Length > 2 ? f[2] : "" });
                if (list.Count >= max) break;
            }
            return list;
        }

        /// <summary>Chuỗi số tiền có dấu: "+$1,000" / "-$50".</summary>
        public static string Signed(int amount) =>
            (amount >= 0 ? "+$" : "-$") + Math.Abs((long)amount).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Số tiền chuyển hợp lệ: không vượt số dư (sau phí). Trả 0 nếu không đủ.</summary>
        public static int ClampTransfer(int amount, int balance, int fee)
        {
            if (amount <= 0 || balance <= fee) return 0;
            return Math.Min(amount, balance - fee);
        }
    }
}
