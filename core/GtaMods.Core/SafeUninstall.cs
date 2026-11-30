using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Native;

namespace GtaMods.Core
{
    /// <summary>
    /// Chuẩn bị gỡ mod an toàn: trả MỌI đồ đang nằm trong kho của mod (cốp xe, tủ ở nhà, kho trên người)
    /// về cho nhân vật hiện tại dưới dạng dữ liệu gốc của game: vũ khí, đạn, tiền mặt.
    /// Sau đó người chơi lưu game -> save game có đủ đồ, gỡ mod không mất gì.
    /// Vật phẩm không có trong game gốc (thịt, da, cá...) không trả được -> báo lại để bán trước.
    /// </summary>
    public static class SafeUninstall
    {
        public sealed class Result
        {
            public int Weapons, Ammo, Cash, LootLeft, Containers;
        }

        public static Result ReturnAllToPlayer()
        {
            var r = new Result();
            Ped player = Game.Player.Character;
            SaveManager.Flush();

            foreach (string id in PersistedContainerIds())
            {
                // Tủ / kho của nhân vật khác: để lại, chuyển sang nhân vật đó rồi làm lại
                if ((id.StartsWith("home:") || id.StartsWith("player:")) && !id.EndsWith(":" + Character.Current)) continue;

                Container c = Inventory.Get(id, float.MaxValue, true);
                r.Containers++;
                for (int i = c.Items.Count - 1; i >= 0; i--)
                {
                    ItemStack s = c.Items[i];
                    if (Inventory.IsWeaponItem(s.Id, out uint wh))
                    {
                        if (!player.Weapons.HasWeapon((WeaponHash)wh)) player.Weapons.Give((WeaponHash)wh, 0, false, false);
                        if (!id.StartsWith("player:")) r.Weapons++;
                        Inventory.RemoveStack(c, s);
                    }
                    else if (Inventory.IsAmmoItem(s.Id, out uint at))
                    {
                        // Đạn trong kho người chơi chỉ là bản phản ánh của game -> không cộng lại lần nữa
                        if (!id.StartsWith("player:"))
                        {
                            int have = Function.Call<int>(Hash.GET_PED_AMMO_BY_TYPE, player, at);
                            Function.Call(Hash.SET_PED_AMMO_BY_TYPE, player, at, have + s.Quantity);
                            r.Ammo += s.Quantity;
                        }
                        Inventory.RemoveStack(c, s);
                    }
                    else if (s.Id == Inventory.CashId)
                    {
                        Game.Player.Money += s.Quantity;
                        r.Cash += s.Quantity;
                        Inventory.RemoveStack(c, s);
                    }
                    else if (s.Id == "loot:cashbag")
                    {
                        // Túi tiền cướp ngân hàng chưa đếm -> đổi thành tiền mặt
                        int v = Inventory.ValueOf(s);
                        Game.Player.Money += v;
                        r.Cash += v;
                        Inventory.RemoveStack(c, s);
                    }
                    else r.LootLeft += s.Quantity;
                }
            }
            SaveManager.Flush();
            return r;
        }

        /// <summary>Đọc danh sách kho đã lưu trong scripts\GtaMods.save.ini (mục [Inventory]).</summary>
        public static List<string> PersistedContainerIds()
        {
            var ids = new List<string>();
            string dir = Path.GetDirectoryName(typeof(SafeUninstall).Assembly.Location) ?? ".";
            string path = Path.Combine(dir, "GtaMods.save.ini");
            if (!File.Exists(path)) return ids;
            ids.AddRange(InventoryCodec.ParseSectionKeys(File.ReadAllLines(path), "Inventory"));
            return ids;
        }
    }
}
