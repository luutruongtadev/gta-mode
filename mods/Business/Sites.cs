using System.Collections.Generic;

namespace Business
{
    /// <summary>
    /// Danh sách cơ sở mặc định. Tọa độ cửa hàng tiện lợi lấy từ quầy thu ngân (giống StoreRobbery).
    /// Tọa độ nhà hàng / bar / chung cư / xưởng là ƯỚC LƯỢNG – đặt lại ngay trong game bằng F9 -> "Dat lai vi tri"
    /// (lưu vào scripts\Business.data.ini, ghi đè mặc định).
    /// Tránh các tài sản game gốc đã cho mua (Los Santos Customs, Downtown Cab Co., Hen House, Yellow Jack, Tequi-la-la...).
    /// </summary>
    public static class Sites
    {
        private static SiteDef S(string id, string name, BizType t, float x, float y, float z, int price, int demand, bool poor = false) =>
            new SiteDef { Id = id, Name = name, Type = t, X = x, Y = y, Z = z, Price = price, BaseDemand = demand, PoorArea = poor };

        public static List<SiteDef> Defaults() => new List<SiteDef>
        {
            // ---- 1. Cửa hàng tiện lợi (19)
            S("store_strawberry", "24/7 Strawberry", BizType.Store, 24.4f, -1345.6f, 29.5f, 200000, 170, true),
            S("store_banham", "24/7 Banham Canyon", BizType.Store, -3040.7f, 583.9f, 7.9f, 180000, 110),
            S("store_chumash", "24/7 Chumash", BizType.Store, -3243.9f, 999.9f, 12.8f, 180000, 110),
            S("store_paleto", "24/7 Paleto", BizType.Store, 1728.6f, 6417.1f, 35.0f, 160000, 90),
            S("store_grapeseed", "24/7 Grapeseed", BizType.Store, 1697.2f, 4923.4f, 42.1f, 150000, 80),
            S("store_senora", "24/7 Senora Fwy", BizType.Store, 2678.0f, 3279.4f, 55.2f, 150000, 85),
            S("store_harmony", "24/7 Harmony", BizType.Store, 549.0f, 2671.4f, 42.2f, 150000, 80),
            S("store_sandy", "24/7 Sandy Shores", BizType.Store, 1959.9f, 3740.0f, 32.3f, 160000, 95, true),
            S("store_vinewood", "24/7 Vinewood", BizType.Store, 372.8f, 328.1f, 103.6f, 260000, 190),
            S("store_tataviam", "24/7 Tataviam", BizType.Store, 2557.2f, 380.8f, 108.6f, 170000, 100),
            S("ltd_davis", "LTD Davis", BizType.Store, -47.5f, -1758.7f, 29.4f, 260000, 180, true),
            S("ltd_mirror", "LTD Mirror Park", BizType.Store, 1164.9f, -323.6f, 69.2f, 300000, 170),
            S("ltd_seoul", "LTD Little Seoul", BizType.Store, -706.1f, -913.5f, 19.2f, 320000, 200),
            S("ltd_richman", "LTD Richman Glen", BizType.Store, -1820.0f, 794.2f, 138.1f, 280000, 130),
            S("liquor_rancho", "Rob's Liquor El Rancho", BizType.Store, 1134.2f, -982.5f, 46.4f, 150000, 120, true),
            S("liquor_vespucci", "Rob's Liquor Vespucci", BizType.Store, -1222.0f, -908.3f, 12.3f, 170000, 140),
            S("liquor_morning", "Rob's Liquor Morningwood", BizType.Store, -1486.2f, -378.0f, 40.2f, 170000, 130),
            S("liquor_chumash", "Rob's Liquor Chumash", BizType.Store, -2966.4f, 391.6f, 15.0f, 150000, 90),
            S("liquor_route68", "Rob's Liquor Route 68", BizType.Store, 1165.9f, 2710.8f, 38.2f, 140000, 70),

            // ---- 2. Nhà hàng (tọa độ ước lượng)
            S("rest_vespucci", "Quan an nhanh Vespucci", BizType.Restaurant, -1183.0f, -884.0f, 13.8f, 350000, 160),
            S("rest_vinewood", "Quan burger Vinewood", BizType.Restaurant, 91.0f, 292.0f, 110.2f, 380000, 170),
            S("rest_delperro", "Nha hang hai san Del Perro", BizType.Restaurant, -1840.0f, -1180.0f, 14.3f, 420000, 150),
            S("rest_paleto", "Quan ga ran Paleto", BizType.Restaurant, -146.0f, 6303.0f, 31.6f, 250000, 90),
            S("rest_sandy", "Quan an Sandy Shores", BizType.Restaurant, 1960.0f, 3830.0f, 32.0f, 220000, 80, true),

            // ---- 5. Bar / câu lạc bộ đêm (tọa độ ước lượng)
            S("bar_delperro", "Club Del Perro", BizType.Bar, -1388.0f, -586.0f, 30.2f, 450000, 350),
            S("bar_vinewood", "Bar Vinewood", BizType.Bar, 227.0f, 337.0f, 105.6f, 400000, 300),
            S("bar_mirror", "Bar Mirror Park", BizType.Bar, 1215.0f, -470.0f, 66.2f, 300000, 220),
            S("bar_paleto", "Quan ruou Paleto", BizType.Bar, -121.0f, 6395.0f, 31.5f, 200000, 140, true),

            // ---- 6. Cho thuê nhà (BaseDemand = số căn; tọa độ ước lượng)
            S("rent_canals", "Chung cu Vespucci Canals", BizType.Rental, -1040.0f, -1135.0f, 2.2f, 500000, 6),
            S("rent_grove", "Day nha Grove Street", BizType.Rental, -90.0f, -1810.0f, 26.9f, 300000, 5, true),
            S("rent_delperro", "Chung cu Del Perro", BizType.Rental, -1450.0f, -545.0f, 34.7f, 700000, 8),
            S("rent_sandy", "Nha tro Sandy Shores", BizType.Rental, 1900.0f, 3760.0f, 32.8f, 180000, 4, true),

            // ---- Xưởng xe ăn cắp (tọa độ ước lượng)
            S("chop_lamesa", "Xuong xe La Mesa", BizType.ChopShop, 725.0f, -1088.0f, 22.2f, 250000, 0, true),

            // ---- Chuỗi cung ứng (tọa độ ước lượng - đặt lại tại chỗ bằng F9 > Cong cu)
            S("farm_grapeseed", "Trang trai rau Grapeseed", BizType.Farm, 2130.0f, 4790.0f, 41.0f, 300000, 0),
            S("farm_sandy", "Trang trai Sandy Shores", BizType.Farm, 1580.0f, 3700.0f, 34.5f, 220000, 0, true),
            S("ranch_grapeseed", "Trai chan nuoi Grapeseed", BizType.Ranch, 1900.0f, 4920.0f, 48.0f, 350000, 0),
            S("ranch_paleto", "Trai ga Paleto", BizType.Ranch, -50.0f, 6330.0f, 31.4f, 300000, 0),
            S("factory_paleto", "Nha may che bien thit Paleto", BizType.Factory, -70.0f, 6250.0f, 31.1f, 500000, 0),
            S("plant_cypress", "Xuong banh & nuoc ep Cypress Flats", BizType.FoodPlant, 950.0f, -2120.0f, 30.5f, 420000, 0, true),
            S("warehouse_port", "Kho phan phoi cang Los Santos", BizType.Warehouse, 1010.0f, -3100.0f, 5.9f, 380000, 0),
        };

        public static string TypeName(BizType t)
        {
            switch (t)
            {
                case BizType.Store: return "Cua hang tien loi";
                case BizType.Restaurant: return "Nha hang";
                case BizType.Bar: return "Bar / club";
                case BizType.Rental: return "Cho thue nha";
                case BizType.ChopShop: return "Xuong xe an cap";
                case BizType.Farm: return "Trang trai";
                case BizType.Ranch: return "Trai chan nuoi";
                case BizType.Factory: return "Nha may che bien thit";
                case BizType.FoodPlant: return "Xuong banh & nuoc ep";
                default: return "Kho phan phoi";
            }
        }

        /// <summary>Chợ đầu mối: tự lái xe chở hàng tới đây bán thì được giá +10%.</summary>
        public static readonly float[] WholesaleMarket = { 1185.0f, -3240.0f, 6.0f };
    }
}
