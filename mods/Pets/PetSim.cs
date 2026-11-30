using System;
using System.Globalization;

namespace Pets
{
    public enum PetMode { Follow, Stay, Home }

    /// <summary>Hồ sơ thú cưng (lưu ra file theo nhân vật).</summary>
    public sealed class Pet
    {
        public string Name, Model;
        public int Affection = 50;   // 0-100: thân thiết -> nghe lời
        public int Hunger = 20;      // 0-100: đói
        public bool Dead;
        public int LastDay = -1;
        public PetMode Mode = PetMode.Follow;
    }

    /// <summary>Luật thú cưng - code thuần, có test tự động.</summary>
    public static class PetSim
    {
        public static readonly string[] DogModels = { "a_c_husky", "a_c_retriever", "a_c_shepherd", "a_c_rottweiler", "a_c_pug", "a_c_poodle", "a_c_westy" };
        public const string CatModel = "a_c_cat_01";
        public const int AdoptTrust = 50;
        public const int VetBill = 500;

        private static readonly string[] Names = { "Lucky", "Milo", "Buddy", "Max", "Bella", "Coco", "Rocky", "Luna", "Toby", "Daisy", "Bo", "Mun", "Vang", "Ki", "Bin", "Na" };

        public static string RandomName(Random rng) => Names[rng.Next(Names.Length)];

        public static bool IsDog(string model) => Array.IndexOf(DogModels, model) >= 0;

        /// <summary>Qua một ngày: đói hơn; đói lâu thì bớt thân thiết.</summary>
        public static void DayStep(Pet p)
        {
            if (p.Dead) return;
            p.Hunger = Clamp(p.Hunger + 35);
            if (p.Hunger >= 70) p.Affection = Clamp(p.Affection - 8);
            else p.Affection = Clamp(p.Affection + 1);
        }

        /// <summary>Cho ăn kg thịt / cá: giảm đói, tăng thân thiết.</summary>
        public static void Feed(Pet p, float kg)
        {
            p.Hunger = Clamp(p.Hunger - (int)(kg * 20f));
            p.Affection = Clamp(p.Affection + 5);
        }

        public static void Petting(Pet p) => p.Affection = Clamp(p.Affection + 3);

        /// <summary>Xác suất nghe lệnh: thân thiết cao thì gần như luôn nghe; đói quá thì bướng.</summary>
        public static double ObeyChance(Pet p)
        {
            double c = 0.5 + p.Affection / 200.0;
            if (p.Hunger >= 80) c -= 0.2;
            return Math.Max(0.1, Math.Min(1.0, c));
        }

        public static string Serialize(Pet p) => string.Join("|", Esc(p.Name), Esc(p.Model), I(p.Affection), I(p.Hunger), p.Dead ? "1" : "0", I(p.LastDay), ((int)p.Mode).ToString(CultureInfo.InvariantCulture));

        public static Pet Parse(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string[] f = raw.Split('|');
            if (f.Length < 7) return null;
            return new Pet
            {
                Name = Unesc(f[0]), Model = Unesc(f[1]), Affection = Clamp(P(f[2])), Hunger = Clamp(P(f[3])), Dead = f[4] == "1",
                LastDay = P(f[5]), Mode = (PetMode)Math.Max(0, Math.Min(2, P(f[6]))),
            };
        }

        public static int Clamp(int v) => v < 0 ? 0 : v > 100 ? 100 : v;
        private static string I(int v) => v.ToString(CultureInfo.InvariantCulture);
        private static int P(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
        private static string Esc(string s) => (s ?? "").Replace("%", "%25").Replace("|", "%7C");
        private static string Unesc(string s) => s.Replace("%7C", "|").Replace("%25", "%");
    }
}
