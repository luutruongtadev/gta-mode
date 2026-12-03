using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BilingualText
{
    /// <summary>
    /// Đọc / ghi file chữ .gxt2 của GTA V bản PC (little-endian):
    ///   "2TXG" | số mục N | N × (hash nhãn, vị trí chuỗi) | "2TXG" | độ dài file | các chuỗi UTF-8 kết thúc bằng byte 0.
    /// Vị trí chuỗi tính từ đầu file. Khi ghi, các mục được xếp theo hash tăng dần (game tìm nhãn bằng tìm kiếm nhị phân).
    /// Không phụ thuộc GTA → test tự động được.
    /// </summary>
    public static class Gxt2
    {
        private static readonly byte[] Magic = { (byte)'2', (byte)'T', (byte)'X', (byte)'G' };

        public static bool LooksLikeGxt2(byte[] data) =>
            data != null && data.Length >= 16 && data[0] == Magic[0] && data[1] == Magic[1] && data[2] == Magic[2] && data[3] == Magic[3];

        /// <summary>Đọc toàn bộ mục: hash nhãn → chuỗi. Ném InvalidDataException nếu file không đúng định dạng.</summary>
        public static Dictionary<uint, string> Read(byte[] data)
        {
            if (!LooksLikeGxt2(data)) throw new InvalidDataException("Khong phai file .gxt2 (thieu dau '2TXG').");
            uint count = BitConverter.ToUInt32(data, 4);
            long tableEnd = 8L + count * 8L;
            if (count > 1_000_000 || tableEnd + 8 > data.Length) throw new InvalidDataException("So muc trong file .gxt2 khong hop le.");
            if (data[tableEnd] != Magic[0] || data[tableEnd + 1] != Magic[1] || data[tableEnd + 2] != Magic[2] || data[tableEnd + 3] != Magic[3])
                throw new InvalidDataException("File .gxt2 thieu dau '2TXG' thu hai (dinh dang khac?).");

            var result = new Dictionary<uint, string>((int)count);
            for (int i = 0; i < count; i++)
            {
                int at = 8 + i * 8;
                uint hash = BitConverter.ToUInt32(data, at);
                int offset = (int)BitConverter.ToUInt32(data, at + 4);
                if (offset < tableEnd + 8 || offset >= data.Length) throw new InvalidDataException($"Vi tri chuoi sai o muc {i}.");
                int end = offset;
                while (end < data.Length && data[end] != 0) end++;
                result[hash] = Encoding.UTF8.GetString(data, offset, end - offset);
            }
            return result;
        }

        /// <summary>Ghi các mục thành file .gxt2 (xếp theo hash tăng dần).</summary>
        public static byte[] Write(IDictionary<uint, string> entries)
        {
            var hashes = new List<uint>(entries.Keys);
            hashes.Sort();
            int count = hashes.Count;
            int stringsStart = 8 + count * 8 + 8;

            var strings = new MemoryStream();
            var offsets = new int[count];
            for (int i = 0; i < count; i++)
            {
                offsets[i] = stringsStart + (int)strings.Length;
                byte[] b = Encoding.UTF8.GetBytes(entries[hashes[i]] ?? "");
                strings.Write(b, 0, b.Length);
                strings.WriteByte(0);
            }

            int total = stringsStart + (int)strings.Length;
            var ms = new MemoryStream(total);
            var w = new BinaryWriter(ms);
            w.Write(Magic);
            w.Write((uint)count);
            for (int i = 0; i < count; i++) { w.Write(hashes[i]); w.Write((uint)offsets[i]); }
            w.Write(Magic);
            w.Write((uint)total);
            strings.WriteTo(ms);
            w.Flush();
            return ms.ToArray();
        }

        /// <summary>Hash nhãn của GTA (Jenkins one-at-a-time trên chữ thường), dùng để tra nhãn theo tên.</summary>
        public static uint Joaat(string label)
        {
            uint h = 0;
            foreach (char ch in label.ToLowerInvariant())
            {
                h += (byte)ch;
                h += h << 10;
                h ^= h >> 6;
            }
            h += h << 3;
            h ^= h >> 11;
            h += h << 15;
            return h;
        }
    }
}
