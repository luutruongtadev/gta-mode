using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using GTA;
using GTA.Native;
using GTA.UI;

namespace GtaMods.Shared
{
    /// <summary>
    /// Hình của vật phẩm trong kho đồ (lưới / vòng túi đồ), thay cho chữ cái đầu. Thứ tự thử:
    ///  1. Ảnh CÓ SẴN trong game (DRAW_SPRITE từ bộ texture của game, không chép ảnh vào repo): ảnh súng, tiền.
    ///     Kiểm tra lúc chạy bằng GET_TEXTURE_RESOLUTION: tên sai / bản game không có thì tự bỏ qua.
    ///  2. Icon PNG trong scripts\GtaModsItems\ (bộ icon tự vẽ: tools/icons/make_item_icons.py). Thay file cùng tên bằng ảnh khác cũng được.
    ///  3. Không có gì: trả false, mod vẽ chữ cái như cũ.
    /// Mỗi vật phẩm phân giải MỘT lần rồi nhớ kết quả; mỗi frame chỉ tra từ điển và vẽ (không cấp phát).
    /// </summary>
    internal static class ItemIcons
    {
        private const string Folder = "GtaModsItems";
        private const int DictTimeoutMs = 3000;

        // Bộ texture súng của game (dùng ở cửa hàng súng). Thử lần lượt từng bộ cho tới khi có ảnh.
        private static readonly string[] WeaponDicts = { "mpweaponsgang0", "mpweaponsgang1", "mpweaponscommon", "mpweaponsunusual" };
        private static readonly string[] CashDicts = { "mpinventory" };

        // Tên súng → tên ảnh trong game (theo tên model của súng)
        private static readonly string[] WeaponTextures =
        {
            "WEAPON_PISTOL", "w_pi_pistol", "WEAPON_COMBATPISTOL", "w_pi_combatpistol", "WEAPON_APPISTOL", "w_pi_appistol",
            "WEAPON_PISTOL50", "w_pi_pistol50", "WEAPON_SNSPISTOL", "w_pi_sns_pistol", "WEAPON_HEAVYPISTOL", "w_pi_heavypistol",
            "WEAPON_VINTAGEPISTOL", "w_pi_vintage_pistol", "WEAPON_STUNGUN", "w_pi_stungun", "WEAPON_FLAREGUN", "w_pi_flaregun",
            "WEAPON_MICROSMG", "w_sb_microsmg", "WEAPON_SMG", "w_sb_smg", "WEAPON_ASSAULTSMG", "w_sb_assaultsmg",
            "WEAPON_GUSENBERG", "w_sb_gusenberg", "WEAPON_ASSAULTRIFLE", "w_ar_assaultrifle", "WEAPON_CARBINERIFLE", "w_ar_carbinerifle",
            "WEAPON_ADVANCEDRIFLE", "w_ar_advancedrifle", "WEAPON_SPECIALCARBINE", "w_ar_specialcarbine", "WEAPON_BULLPUPRIFLE", "w_ar_bullpuprifle",
            "WEAPON_MG", "w_mg_mg", "WEAPON_COMBATMG", "w_mg_combatmg", "WEAPON_PUMPSHOTGUN", "w_sg_pumpshotgun",
            "WEAPON_SAWNOFFSHOTGUN", "w_sg_sawnoff", "WEAPON_ASSAULTSHOTGUN", "w_sg_assaultshotgun", "WEAPON_BULLPUPSHOTGUN", "w_sg_bullpupshotgun",
            "WEAPON_HEAVYSHOTGUN", "w_sg_heavyshotgun", "WEAPON_SNIPERRIFLE", "w_sr_sniperrifle", "WEAPON_HEAVYSNIPER", "w_sr_heavysniper",
            "WEAPON_MARKSMANRIFLE", "w_sr_marksmanrifle", "WEAPON_RPG", "w_lr_rpg", "WEAPON_GRENADELAUNCHER", "w_lr_grenadelauncher",
            "WEAPON_MINIGUN", "w_mg_minigun", "WEAPON_GRENADE", "w_ex_grenadefrag", "WEAPON_SMOKEGRENADE", "w_ex_grenadesmoke",
            "WEAPON_MOLOTOV", "w_ex_molotov", "WEAPON_STICKYBOMB", "w_ex_pe", "WEAPON_KNIFE", "w_me_knife", "WEAPON_BAT", "w_me_bat",
            "WEAPON_CROWBAR", "w_me_crowbar", "WEAPON_HAMMER", "w_me_hammer", "WEAPON_NIGHTSTICK", "w_me_nightstick",
            "WEAPON_GOLFCLUB", "w_me_gclub", "WEAPON_BOTTLE", "w_me_bottle", "WEAPON_DAGGER", "w_me_dagger",
        };

        private sealed class Visual
        {
            public string[] Dicts;      // bộ texture game cần thử (null = không có ảnh game)
            public string Texture;
            public int DictIndex, RequestedAt = -1;
            public string GameDict;     // != null: đã có ảnh game
            public float Ratio = 1f;    // rộng / cao của ảnh game
            public string Png;          // tên file PNG dự phòng
            public CustomSprite Sprite;
            public bool PngTried, Done;
        }

        private static readonly Dictionary<string, Visual> Cache = new Dictionary<string, Visual>();
        private static Dictionary<uint, string> _weaponTex;
        private static string _dir;
        private static readonly int[] GroupHashes = new int[8];
        private static readonly string[] GroupIcons = { "w_pistol", "w_smg", "w_rifle", "w_rifle", "w_shotgun", "w_sniper", "w_heavy", "w_thrown" };
        private static readonly string[] GroupNames = { "GROUP_PISTOL", "GROUP_SMG", "GROUP_RIFLE", "GROUP_MG", "GROUP_SHOTGUN", "GROUP_SNIPER", "GROUP_HEAVY", "GROUP_THROWN" };

        /// <summary>Vẽ hình vật phẩm cao <paramref name="h"/> (theo chiều cao màn hình) tại tâm (x, y), rộng tối đa <paramref name="maxW"/>.
        /// Trả về false nếu chưa / không có hình (mod tự vẽ chữ thay thế).</summary>
        public static bool Draw(string itemId, float x, float y, float h, float maxW, int alpha, float aspect)
        {
            if (string.IsNullOrEmpty(itemId) || alpha <= 0) return false;
            if (!Cache.TryGetValue(itemId, out Visual v)) { v = Resolve(itemId); Cache[itemId] = v; }

            if (!v.Done) Step(v);
            if (v.GameDict != null)
            {
                float w = h * v.Ratio / aspect, hh = h;
                if (w > maxW) { hh = h * maxW / w; w = maxW; }
                Function.Call(Hash.DRAW_SPRITE, v.GameDict, v.Texture, x, y, w, hh, 0f, 255, 255, 255, alpha, false);
                return true;
            }
            if (v.Sprite != null)
            {
                float w = h / aspect;
                v.Sprite.Position = new PointF(x * Screen.Width, y * Screen.Height);
                v.Sprite.Size = new SizeF(w * Screen.Width, h * Screen.Height);
                v.Sprite.Color = Color.FromArgb(alpha, 255, 255, 255);
                v.Sprite.Draw();
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ phân giải (một lần mỗi vật phẩm)

        private static Visual Resolve(string id)
        {
            var v = new Visual();
            if (id.StartsWith("weapon:", StringComparison.Ordinal)
                && uint.TryParse(id.Substring(7), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out uint hash))
            {
                if (WeaponTextureMap().TryGetValue(hash, out string tex)) { v.Dicts = WeaponDicts; v.Texture = tex; }
                v.Png = WeaponGroupIcon(hash);
            }
            else if (id == "cash" || id.StartsWith("loot:cashbag", StringComparison.Ordinal)) { v.Dicts = CashDicts; v.Texture = "mp_specitem_cash"; v.Png = "cash"; }
            else if (id.StartsWith("val:", StringComparison.Ordinal)) v.Png = "valuable";
            else if (id == "loot:meat") v.Png = "meat";
            else if (id == "loot:pelt") v.Png = "pelt";
            else if (id == "loot:fish") v.Png = "fish";
            else if (id.StartsWith("bag:", StringComparison.Ordinal)) v.Png = "bag";
            else if (id.StartsWith("ammo:", StringComparison.Ordinal)) v.Png = "ammo";
            else if (id == "tool:slimjim") v.Png = "slimjim";
            else if (id == "tool:keycloner") v.Png = "keycloner";
            else v.Png = "box";
            return v;
        }

        /// <summary>Thử ảnh game (chờ bộ texture nạp tối đa 3s mỗi bộ), không được thì sang PNG.</summary>
        private static void Step(Visual v)
        {
            if (v.Dicts != null && v.DictIndex < v.Dicts.Length)
            {
                string dict = v.Dicts[v.DictIndex];
                int now = Game.GameTime;
                if (v.RequestedAt < 0) { v.RequestedAt = now; Function.Call(Hash.REQUEST_STREAMED_TEXTURE_DICT, dict, false); }
                if (Function.Call<bool>(Hash.HAS_STREAMED_TEXTURE_DICT_LOADED, dict))
                {
                    Vector3Like r = Resolution(dict, v.Texture);
                    if (r.X > 4f && r.Y > 4f)
                    {
                        v.GameDict = dict;
                        v.Ratio = r.X / r.Y;
                        v.Done = true;
                        return;
                    }
                    NextDict(v);
                }
                else if (now - v.RequestedAt > DictTimeoutMs) NextDict(v);
                if (v.DictIndex < v.Dicts.Length) { TryPng(v); return; } // trong lúc chờ: hiện PNG trước
            }
            TryPng(v);
            v.Done = true;
        }

        private static void NextDict(Visual v)
        {
            v.DictIndex++;
            v.RequestedAt = -1;
        }

        private struct Vector3Like { public float X, Y; }

        private static Vector3Like Resolution(string dict, string tex)
        {
            GTA.Math.Vector3 r = Function.Call<GTA.Math.Vector3>(Hash.GET_TEXTURE_RESOLUTION, dict, tex);
            return new Vector3Like { X = r.X, Y = r.Y };
        }

        private static void TryPng(Visual v)
        {
            if (v.PngTried || v.Png == null) return;
            v.PngTried = true;
            try
            {
                if (_dir == null) _dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Folder);
                string path = Path.Combine(_dir, v.Png + ".png");
                if (File.Exists(path)) v.Sprite = new CustomSprite(path, new SizeF(16f, 16f), PointF.Empty, Color.White, 0f, true);
            }
            catch { v.Sprite = null; }
        }

        private static Dictionary<uint, string> WeaponTextureMap()
        {
            if (_weaponTex != null) return _weaponTex;
            _weaponTex = new Dictionary<uint, string>();
            for (int i = 0; i + 1 < WeaponTextures.Length; i += 2)
                _weaponTex[(uint)Game.GenerateHash(WeaponTextures[i])] = WeaponTextures[i + 1];
            for (int i = 0; i < GroupNames.Length; i++) GroupHashes[i] = Game.GenerateHash(GroupNames[i]);
            return _weaponTex;
        }

        private static string WeaponGroupIcon(uint hash)
        {
            WeaponTextureMap();
            int group = Function.Call<int>(Hash.GET_WEAPONTYPE_GROUP, unchecked((int)hash));
            for (int i = 0; i < GroupHashes.Length; i++)
                if (GroupHashes[i] == group) return GroupIcons[i];
            return "w_melee";
        }
    }
}
