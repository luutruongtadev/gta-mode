using System;
using System.Collections.Generic;

namespace GtaMods.Shared
{
    /// <summary>
    /// Xếp vật phẩm vào ô lưới (code thuần, không gọi hàm GTA - có test).
    /// Món nào có ô đã lưu (người chơi tự sắp xếp) thì nằm đúng ô đó; trùng ô / chưa có ô thì vào ô trống đầu tiên.
    /// </summary>
    internal static class GridLayout
    {
        /// <summary>Số ô của bảng: ít nhất minSlots, đủ chứa mọi món + 1 hàng trống, luôn tròn hàng.</summary>
        public static int CellCount(int entries, int maxSavedSlot, int columns, int minSlots)
        {
            columns = Math.Max(1, columns);
            int need = Math.Max(minSlots, Math.Max(maxSavedSlot + 1, entries + 1));
            int rows = (need + columns - 1) / columns;
            return rows * columns;
        }

        /// <summary>Trả về ô cho từng món (cùng thứ tự với savedSlots). savedSlots[i] &lt; 0 = chưa có ô.</summary>
        public static int[] Assign(IList<int> savedSlots, int cellCount)
        {
            var result = new int[savedSlots.Count];
            var used = new bool[cellCount];
            for (int i = 0; i < savedSlots.Count; i++)
            {
                int s = savedSlots[i];
                if (s >= 0 && s < cellCount && !used[s]) { used[s] = true; result[i] = s; }
                else result[i] = -1;
            }
            int next = 0;
            for (int i = 0; i < result.Length; i++)
            {
                if (result[i] >= 0) continue;
                while (next < cellCount && used[next]) next++;
                if (next >= cellCount) { result[i] = -1; continue; } // không đủ ô (không xảy ra nếu dùng CellCount)
                used[next] = true;
                result[i] = next;
            }
            return result;
        }

        /// <summary>Số lượng khi thả: bình thường cả chồng, Shift = một nửa (làm tròn lên), Ctrl = 1.</summary>
        public static int Amount(int quantity, bool splittable, bool half, bool one)
        {
            if (!splittable || quantity <= 1) return quantity;
            if (one) return 1;
            if (half) return (quantity + 1) / 2;
            return quantity;
        }

        /// <summary>Ô dưới con trỏ (theo hàng / cột trong vùng lưới), -1 nếu ở ngoài.</summary>
        public static int HitCell(float x, float y, float left, float top, float cellW, float cellH, float gapX, float gapY, int columns, int visibleRows, int scrollRows)
        {
            if (x < left || y < top) return -1;
            int col = (int)((x - left) / (cellW + gapX));
            int row = (int)((y - top) / (cellH + gapY));
            if (col >= columns || row >= visibleRows) return -1;
            float inX = x - left - col * (cellW + gapX), inY = y - top - row * (cellH + gapY);
            if (inX > cellW || inY > cellH) return -1; // rơi vào khe giữa hai ô
            return (row + scrollRows) * columns + col;
        }
    }
}
