using System;
using GTA;
using GTA.Math;
using GTA.UI;
using GtaMods.Core;
using GtaMods.Shared;

namespace VehicleTheft
{
    /// <summary>
    /// Dụng cụ trộm xe, nằm trong kho đồ trên người (GtaMods.Core.Inventory, chung với túi đeo):
    ///  - Slim Jim: mở xe thường / tầm trung, yên lặng, qua mini-game. Trượt tay có thể gãy.
    ///  - Máy sao chép chìa: giữ E ở cửa (hoặc ngồi ghế lái) → mở khóa và nổ máy luôn. Dùng mãi, chỉ cần 1 cái.
    /// Mua tại tiệm kim khí YouTool (Grand Senora, có biểu tượng trên bản đồ) hoặc đặt online trong app CarScan (đắt hơn, giao sau 1 phút).
    /// </summary>
    public partial class Main
    {
        internal const string ToolSlimJim = "tool:slimjim", ToolCloner = "tool:keycloner";
        private const int MaxSlimJims = 3;

        private int _priceSlim, _priceCloner, _onlineFeePct, _orderDelayMs, _slimBreakChance;
        private float _carryKg;
        private Vector3 _shopPos;
        private Blip _shopBlip;

        // Đơn đặt online đang chờ giao (đã trả tiền)
        private int _orderSlim, _orderCloner, _orderArrive;

        private readonly WorldPrompt _shopWp = new WorldPrompt();
        private bool _shopOpen;

        private void InitTools()
        {
            Inventory.Register(new ItemDef { Id = ToolSlimJim, Name = "Slim Jim", Category = ItemCategory.Misc, Weight = 0.3f, Stackable = true });
            Inventory.Register(new ItemDef { Id = ToolCloner, Name = "May sao chep chia", Category = ItemCategory.Misc, Weight = 0.6f, Stackable = true });

            _priceSlim = Settings.GetValue("Tools", "SlimJimPrice", 250);
            _priceCloner = Settings.GetValue("Tools", "KeyClonerPrice", 4500);
            _onlineFeePct = Settings.GetValue("Tools", "OnlineFeePercent", 25);
            _orderDelayMs = Math.Max(5, Settings.GetValue("Tools", "OnlineDeliverySeconds", 60)) * 1000;
            _slimBreakChance = Settings.GetValue("Tools", "SlimJimBreakChance", 30);
            _carryKg = Settings.GetValue("Inventory", "CarryWeightKgWithoutWeaponSystem", 30f);
            _shopPos = new Vector3(Settings.GetValue("Tools", "ShopX", 2747.6f), Settings.GetValue("Tools", "ShopY", 3473.1f),
                Settings.GetValue("Tools", "ShopZ", 55.67f));

            if (Settings.GetValue("Tools", "ShopBlip", true))
            {
                _shopBlip = World.CreateBlip(_shopPos);
                _shopBlip.Sprite = BlipSprite.Repair;
                _shopBlip.Color = BlipColor.Purple;
                _shopBlip.IsShortRange = true;
                _shopBlip.Name = "Tiem kim khi (do nghe trom xe)";
            }
            _shopWp.Accent = System.Drawing.Color.FromArgb(255, 170, 110, 255);
        }

        private void ShutdownTools()
        {
            if (_shopBlip != null && _shopBlip.Exists()) _shopBlip.Delete();
            // Đơn đã trả tiền mà chưa giao: giao luôn để không mất tiền
            try { if (_orderSlim > 0 || _orderCloner > 0) Deliver(); }
            catch { /* đang tắt script */ }
        }

        // ------------------------------------------------------------------ kho đồ

        private Container PlayerBag() =>
            WeaponRules.PlayerContainer?.Invoke()
            ?? Inventory.TryGetLoaded(Inventory.PlayerContainerId(Character.Current))
            ?? Inventory.Get(Inventory.PlayerContainerId(Character.Current), _carryKg, true);

        private int ToolCount(string id)
        {
            try { return PlayerBag().Count(id); }
            catch { return 0; }
        }

        private bool HasTool(string id) => ToolCount(id) > 0;

        private void BreakSlimJim()
        {
            Inventory.Remove(PlayerBag(), ToolSlimJim, 1);
            Notification.Show("~o~Slim Jim bi gay.~s~ Con " + ToolCount(ToolSlimJim) + " cai.");
        }

        /// <summary>Trả tiền: ưu tiên tài khoản BuckUp (Economy), không có / không đủ thì tiền mặt.</summary>
        private static bool Pay(int amount)
        {
            if (amount <= 0) return true;
            if (ModBus.TryPayFromBank(amount) == true) return true;
            if (Game.Player.Money < amount) return false;
            Game.Player.Money -= amount;
            return true;
        }

        private int OnlinePrice(int price) => price + price * Math.Max(0, _onlineFeePct) / 100;

        /// <summary>Lý do không mua được (null = mua được).</summary>
        private string CannotBuy(string id)
        {
            int owned = ToolCount(id) + (id == ToolSlimJim ? _orderSlim : _orderCloner);
            if (id == ToolCloner && owned >= 1) return "Da co may sao chep chia";
            if (id == ToolSlimJim && owned >= MaxSlimJims) return $"Toi da {MaxSlimJims} Slim Jim";
            if (!PlayerBag().CanFit(id, 1)) return "Tui day";
            return null;
        }

        private void Buy(string id, bool online)
        {
            string why = CannotBuy(id);
            if (why != null) { Notification.Show("~o~" + why); return; }
            int price = id == ToolSlimJim ? _priceSlim : _priceCloner;
            if (online) price = OnlinePrice(price);
            if (!Pay(price)) { Notification.Show($"~r~Khong du tien~s~ (can ${price:N0})."); return; }
            string name = Inventory.NameOf(id);
            if (online)
            {
                if (id == ToolSlimJim) _orderSlim++; else _orderCloner++;
                _orderArrive = Game.GameTime + _orderDelayMs;
                Notification.Show($"Da dat {name} (${price:N0}). Giao toi ban sau {_orderDelayMs / 1000} giay.");
            }
            else
            {
                Inventory.Add(PlayerBag(), id, 1);
                Notification.Show($"~g~Da mua {name}~s~ (${price:N0}).");
            }
        }

        private void Deliver()
        {
            Container bag = PlayerBag();
            if (_orderSlim > 0) Inventory.Add(bag, ToolSlimJim, _orderSlim);
            if (_orderCloner > 0) Inventory.Add(bag, ToolCloner, _orderCloner);
            _orderSlim = _orderCloner = 0;
        }

        // ------------------------------------------------------------------ vòng lặp: giao hàng + tiệm kim khí

        private void TickTools(Ped player)
        {
            if ((_orderSlim > 0 || _orderCloner > 0) && Game.GameTime >= _orderArrive && !player.IsInVehicle())
            {
                Deliver();
                Notification.Show("~g~Hang da giao:~s~ do nghe nam trong tui cua ban.");
            }
            TickShop(player);
        }

        private void TickShop(Ped player)
        {
            float d = player.Position.DistanceTo(_shopPos);
            if (d > 2.2f || player.IsInVehicle()) { _shopOpen = false; return; }
            if (!_shopOpen)
            {
                _shopOpen = true;
                BuildShop();
                _shopWp.SelectFirst();
            }
            BlockListKeys();
            int mv = WorldPrompt.ReadMove();
            if (mv != 0) _shopWp.Move(mv);
            if (Game.IsControlJustPressed(GTA.Control.Context))
            {
                int keep = _shopWp.Selected;
                Buy(keep == 1 ? ToolSlimJim : ToolCloner, false);
                BuildShop();
                _shopWp.Selected = keep;
            }
            _shopWp.Draw(_shopPos + new Vector3(0f, 0f, 1.0f), PromptRules.DistanceAlpha(d, 1.4f, 2.2f));
        }

        private void BuildShop()
        {
            _shopWp.Clear();
            _shopWp.Add("YOUTOOL", null, true);
            _shopWp.Add("SLIM JIM", CannotBuy(ToolSlimJim)?.ToUpperInvariant() ?? $"${_priceSlim:N0} · DANG CO {ToolCount(ToolSlimJim)}",
                false, CannotBuy(ToolSlimJim) != null);
            _shopWp.Add("MAY SAO CHEP CHIA", CannotBuy(ToolCloner)?.ToUpperInvariant() ?? $"${_priceCloner:N0}",
                false, CannotBuy(ToolCloner) != null);
        }

        /// <summary>Chặn phím mũi tên mở điện thoại / đổi súng khi đang chọn trong chữ thao tác.</summary>
        private static void BlockListKeys()
        {
            Game.DisableControlThisFrame(GTA.Control.Phone);
            Game.DisableControlThisFrame(GTA.Control.PhoneUp);
            Game.DisableControlThisFrame(GTA.Control.PhoneDown);
            Game.DisableControlThisFrame(GTA.Control.WeaponWheelNext);
            Game.DisableControlThisFrame(GTA.Control.WeaponWheelPrev);
            Game.DisableControlThisFrame(GTA.Control.SelectNextWeapon);
            Game.DisableControlThisFrame(GTA.Control.SelectPrevWeapon);
        }
    }
}
