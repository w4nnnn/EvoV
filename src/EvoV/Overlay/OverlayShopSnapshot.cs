using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EvoV.Inventory;

namespace EvoV.Overlay
{
    public sealed class OverlayRetailShopOffer
    {
        public string ItemName { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Category { get; set; } = "ALL";
        public string Icon { get; set; } = string.Empty;
        public int Price { get; set; }
        public float WeightGrams { get; set; }
        public int MaxPerPurchase { get; set; } = 20;
        public string Effects { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int Stock { get; set; } = -1;
        public int Capacity { get; set; }
    }

    public sealed class OverlayRetailShopDescriptor
    {
        public string StoreId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public bool IsPharmacy { get; set; }
        public string Notice { get; set; } = string.Empty;
        public bool NoticeIsError { get; set; }
        public IReadOnlyList<OverlayRetailShopOffer> Offers { get; set; }
    }

    public sealed class OverlayFishingFishEntry
    {
        public string ItemName { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Icon { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Tier { get; set; } = string.Empty;
        public bool IsIllegal { get; set; }
        public int Quantity { get; set; }
        public int UnitPrice { get; set; }
        public int TrophyCount { get; set; }
        public int TotalPayout { get; set; }
    }

    public sealed class OverlayFishingBaitEntry
    {
        public string ItemName { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Icon { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int UnitPrice { get; set; }
        public int OwnedQuantity { get; set; }
        public bool DirtyOnly { get; set; }
    }

    public sealed class OverlayFishingUpgradeEntry
    {
        public string Kind { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public int CurrentLevel { get; set; }
        public int ShopMaxLevel { get; set; }
        public int DisplayMaxLevel { get; set; }
        public bool IsMax { get; set; }
        public string TierName { get; set; } = string.Empty;
        public string NextTierName { get; set; } = string.Empty;
        public string CurrentBonus { get; set; } = string.Empty;
        public string NextBonus { get; set; } = string.Empty;
        public int Cost { get; set; }
        public bool DirtyOnly { get; set; }
    }

    public sealed class OverlayFishingShopDescriptor
    {
        public string BuyerName { get; set; } = string.Empty;
        public bool IsIllegalFence { get; set; }
        public int DirtyMoney { get; set; }
        public int TotalFishCount { get; set; }
        public int TotalFishPayout { get; set; }
        public string Notice { get; set; } = string.Empty;
        public bool NoticeIsError { get; set; }
        public IReadOnlyList<OverlayFishingFishEntry> Fish { get; set; }
        public IReadOnlyList<OverlayFishingBaitEntry> Baits { get; set; }
        public IReadOnlyList<OverlayFishingUpgradeEntry> Upgrades { get; set; }
    }

    public sealed class OverlayCashierCartItemEntry
    {
        public string ItemName { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Icon { get; set; } = string.Empty;
        public int Quantity { get; set; } = 1;
        public int Subtotal { get; set; }
        public string Barcode { get; set; } = string.Empty;
        public bool IsAgeRestricted { get; set; }
        public bool IsScanned { get; set; }
        public bool IsRejected { get; set; }
    }

    public sealed class OverlayCashierIdCardEntry
    {
        public string FullName { get; set; } = string.Empty;
        public string SerialNumber { get; set; } = string.Empty;
        public string DobDisplay { get; set; } = string.Empty;
        public string ExpiryDisplay { get; set; } = string.Empty;
        public int CurrentYear { get; set; }
    }

    public sealed class OverlayCashierCashBillEntry
    {
        public int Value { get; set; }
        public string SerialNumber { get; set; } = string.Empty;
        public bool IsCounterfeit { get; set; }
    }

    public sealed class OverlayCashierOrderDescriptor
    {
        public string Step { get; set; } = "scanning";
        public string PaymentMethod { get; set; } = "cash";
        public IReadOnlyList<OverlayCashierCartItemEntry> Items { get; set; }
        public int ActiveTotalPrice { get; set; }
        public int CashTendered { get; set; }
        public int ActiveExpectedChange { get; set; }
        public bool IsKeepTheChangeActive { get; set; }
        public int ActiveTipAmount { get; set; }
        public IReadOnlyList<OverlayCashierCashBillEntry> CashBills { get; set; }
        public IReadOnlyList<int> CashDrawerDenominations { get; set; }
        public OverlayCashierIdCardEntry IdCard { get; set; }
    }

    public sealed class OverlayCashierReportDescriptor
    {
        public string StoreName { get; set; } = string.Empty;
        public string EndReasonLabel { get; set; } = string.Empty;
        public string Grade { get; set; } = "-";
        public int CustomersServed { get; set; }
        public int AccurateCount { get; set; }
        public int AccuracyPercent { get; set; }
        public int BestStreak { get; set; }
        public string DurationDisplay { get; set; } = string.Empty;
        public int WagesEarned { get; set; }
        public string WageDestination { get; set; } = "-";
        public int TipsEarned { get; set; }
        public int TippedCustomersCount { get; set; }
        public string TipDestination { get; set; } = "-";
        public int TotalEarned { get; set; }
        public int IdChecksCorrect { get; set; }
        public int CounterfeitsCaught { get; set; }
    }

    public sealed class OverlayCashierShiftDescriptor
    {
        public string Mode { get; set; } = "checkout";
        public string StoreName { get; set; } = string.Empty;
        public bool IsNightShift { get; set; }
        public int NightBonus { get; set; }
        public int WagesEarned { get; set; }
        public int TipsEarned { get; set; }
        public int CustomersServed { get; set; }
        public int CurrentStreak { get; set; }
        public string Notice { get; set; } = string.Empty;
        public bool NoticeIsPositive { get; set; } = true;
        public OverlayCashierOrderDescriptor Order { get; set; }
        public OverlayCashierReportDescriptor Report { get; set; }
    }

    /// <summary>
    /// Serializes live 24/7, Apotek, Fishing Shop, and Cashier Shift state into the shared
    /// <c>inventory_state</c> envelope so the existing asymmetric 58/42 3D Cockpit visor handles
    /// cursor projection and lifecycle with zero Rust/HLSL changes.
    /// </summary>
    public static class OverlayShopSnapshot
    {
        public static string BuildRetailShopStateJson(
            InventoryData inventory,
            int cash,
            int bank,
            OverlayRetailShopDescriptor shop)
        {
            var sb = new StringBuilder(4096);
            AppendEnvelopePrefix(sb, inventory, cash, bank);

            sb.Append(",\"shop\":{\"storeId\":");
            OverlayHudSnapshot.AppendJsonString(sb, shop?.StoreId ?? string.Empty);
            sb.Append(",\"title\":");
            OverlayHudSnapshot.AppendJsonString(sb, shop?.Title ?? string.Empty);
            sb.Append(",\"isPharmacy\":").Append(shop != null && shop.IsPharmacy ? "true" : "false");
            sb.Append(",\"notice\":");
            OverlayHudSnapshot.AppendJsonString(sb, shop?.Notice ?? string.Empty);
            sb.Append(",\"noticeIsError\":").Append(shop != null && shop.NoticeIsError ? "true" : "false");
            sb.Append(",\"offers\":[");

            if (shop?.Offers != null)
            {
                for (int i = 0; i < shop.Offers.Count; i++)
                {
                    OverlayRetailShopOffer o = shop.Offers[i];
                    if (o == null) continue;
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"itemName\":");
                    OverlayHudSnapshot.AppendJsonString(sb, o.ItemName ?? string.Empty);
                    sb.Append(",\"label\":");
                    OverlayHudSnapshot.AppendJsonString(sb, o.Label ?? string.Empty);
                    sb.Append(",\"category\":");
                    OverlayHudSnapshot.AppendJsonString(sb, o.Category ?? "ALL");
                    sb.Append(",\"icon\":");
                    OverlayHudSnapshot.AppendJsonString(sb, o.Icon ?? string.Empty);
                    sb.Append(",\"price\":").Append(o.Price.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"weightGrams\":").Append(o.WeightGrams.ToString("0.#", CultureInfo.InvariantCulture));
                    sb.Append(",\"maxPerPurchase\":").Append(o.MaxPerPurchase.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"effects\":");
                    OverlayHudSnapshot.AppendJsonString(sb, o.Effects ?? string.Empty);
                    sb.Append(",\"description\":");
                    OverlayHudSnapshot.AppendJsonString(sb, o.Description ?? string.Empty);
                    sb.Append(",\"stock\":").Append(o.Stock.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"capacity\":").Append(o.Capacity.ToString(CultureInfo.InvariantCulture));
                    sb.Append('}');
                }
            }

            sb.Append("]}}");
            return sb.ToString();
        }

        public static string BuildFishingShopStateJson(
            InventoryData inventory,
            int cash,
            int bank,
            OverlayFishingShopDescriptor fishingShop)
        {
            var sb = new StringBuilder(6144);
            AppendEnvelopePrefix(sb, inventory, cash, bank);

            sb.Append(",\"fishingShop\":{\"buyerName\":");
            OverlayHudSnapshot.AppendJsonString(sb, fishingShop?.BuyerName ?? string.Empty);
            sb.Append(",\"isIllegalFence\":").Append(fishingShop != null && fishingShop.IsIllegalFence ? "true" : "false");
            sb.Append(",\"dirtyMoney\":").Append((fishingShop?.DirtyMoney ?? 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalFishCount\":").Append((fishingShop?.TotalFishCount ?? 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalFishPayout\":").Append((fishingShop?.TotalFishPayout ?? 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"notice\":");
            OverlayHudSnapshot.AppendJsonString(sb, fishingShop?.Notice ?? string.Empty);
            sb.Append(",\"noticeIsError\":").Append(fishingShop != null && fishingShop.NoticeIsError ? "true" : "false");

            sb.Append(",\"fish\":[");
            if (fishingShop?.Fish != null)
            {
                for (int i = 0; i < fishingShop.Fish.Count; i++)
                {
                    OverlayFishingFishEntry f = fishingShop.Fish[i];
                    if (f == null) continue;
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"itemName\":");
                    OverlayHudSnapshot.AppendJsonString(sb, f.ItemName ?? string.Empty);
                    sb.Append(",\"label\":");
                    OverlayHudSnapshot.AppendJsonString(sb, f.Label ?? string.Empty);
                    sb.Append(",\"icon\":");
                    OverlayHudSnapshot.AppendJsonString(sb, f.Icon ?? string.Empty);
                    sb.Append(",\"description\":");
                    OverlayHudSnapshot.AppendJsonString(sb, f.Description ?? string.Empty);
                    sb.Append(",\"tier\":");
                    OverlayHudSnapshot.AppendJsonString(sb, f.Tier ?? string.Empty);
                    sb.Append(",\"isIllegal\":").Append(f.IsIllegal ? "true" : "false");
                    sb.Append(",\"quantity\":").Append(f.Quantity.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"unitPrice\":").Append(f.UnitPrice.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"trophyCount\":").Append(f.TrophyCount.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"totalPayout\":").Append(f.TotalPayout.ToString(CultureInfo.InvariantCulture));
                    sb.Append('}');
                }
            }

            sb.Append("],\"baits\":[");
            if (fishingShop?.Baits != null)
            {
                for (int i = 0; i < fishingShop.Baits.Count; i++)
                {
                    OverlayFishingBaitEntry b = fishingShop.Baits[i];
                    if (b == null) continue;
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"itemName\":");
                    OverlayHudSnapshot.AppendJsonString(sb, b.ItemName ?? string.Empty);
                    sb.Append(",\"label\":");
                    OverlayHudSnapshot.AppendJsonString(sb, b.Label ?? string.Empty);
                    sb.Append(",\"icon\":");
                    OverlayHudSnapshot.AppendJsonString(sb, b.Icon ?? string.Empty);
                    sb.Append(",\"description\":");
                    OverlayHudSnapshot.AppendJsonString(sb, b.Description ?? string.Empty);
                    sb.Append(",\"unitPrice\":").Append(b.UnitPrice.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"ownedQuantity\":").Append(b.OwnedQuantity.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"dirtyOnly\":").Append(b.DirtyOnly ? "true" : "false");
                    sb.Append('}');
                }
            }

            sb.Append("],\"upgrades\":[");
            if (fishingShop?.Upgrades != null)
            {
                for (int i = 0; i < fishingShop.Upgrades.Count; i++)
                {
                    OverlayFishingUpgradeEntry u = fishingShop.Upgrades[i];
                    if (u == null) continue;
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"kind\":");
                    OverlayHudSnapshot.AppendJsonString(sb, u.Kind ?? string.Empty);
                    sb.Append(",\"displayName\":");
                    OverlayHudSnapshot.AppendJsonString(sb, u.DisplayName ?? string.Empty);
                    sb.Append(",\"currentLevel\":").Append(u.CurrentLevel.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"shopMaxLevel\":").Append(u.ShopMaxLevel.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"displayMaxLevel\":").Append(u.DisplayMaxLevel.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"isMax\":").Append(u.IsMax ? "true" : "false");
                    sb.Append(",\"tierName\":");
                    OverlayHudSnapshot.AppendJsonString(sb, u.TierName ?? string.Empty);
                    sb.Append(",\"nextTierName\":");
                    OverlayHudSnapshot.AppendJsonString(sb, u.NextTierName ?? string.Empty);
                    sb.Append(",\"currentBonus\":");
                    OverlayHudSnapshot.AppendJsonString(sb, u.CurrentBonus ?? string.Empty);
                    sb.Append(",\"nextBonus\":");
                    OverlayHudSnapshot.AppendJsonString(sb, u.NextBonus ?? string.Empty);
                    sb.Append(",\"cost\":").Append(u.Cost.ToString(CultureInfo.InvariantCulture));
                    sb.Append(",\"dirtyOnly\":").Append(u.DirtyOnly ? "true" : "false");
                    sb.Append('}');
                }
            }

            sb.Append("]}}");
            return sb.ToString();
        }

        public static string BuildCashierShiftStateJson(
            InventoryData inventory,
            int cash,
            int bank,
            OverlayCashierShiftDescriptor shift)
        {
            var sb = new StringBuilder(4096);
            AppendEnvelopePrefix(sb, inventory, cash, bank);

            sb.Append(",\"cashierShift\":{\"mode\":");
            OverlayHudSnapshot.AppendJsonString(sb, shift?.Mode ?? "checkout");
            sb.Append(",\"storeName\":");
            OverlayHudSnapshot.AppendJsonString(sb, shift?.StoreName ?? string.Empty);
            sb.Append(",\"isNightShift\":").Append(shift != null && shift.IsNightShift ? "true" : "false");
            sb.Append(",\"nightBonus\":").Append((shift?.NightBonus ?? 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"wagesEarned\":").Append((shift?.WagesEarned ?? 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"tipsEarned\":").Append((shift?.TipsEarned ?? 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"customersServed\":").Append((shift?.CustomersServed ?? 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"currentStreak\":").Append((shift?.CurrentStreak ?? 0).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"notice\":");
            OverlayHudSnapshot.AppendJsonString(sb, shift?.Notice ?? string.Empty);
            sb.Append(",\"noticeIsPositive\":").Append(shift == null || shift.NoticeIsPositive ? "true" : "false");

            if (shift?.Order != null)
            {
                OverlayCashierOrderDescriptor o = shift.Order;
                sb.Append(",\"order\":{\"step\":");
                OverlayHudSnapshot.AppendJsonString(sb, o.Step ?? "scanning");
                sb.Append(",\"paymentMethod\":");
                OverlayHudSnapshot.AppendJsonString(sb, o.PaymentMethod ?? "cash");
                sb.Append(",\"items\":[");
                if (o.Items != null)
                {
                    for (int i = 0; i < o.Items.Count; i++)
                    {
                        OverlayCashierCartItemEntry it = o.Items[i];
                        if (it == null) continue;
                        if (i > 0) sb.Append(',');
                        sb.Append("{\"itemName\":");
                        OverlayHudSnapshot.AppendJsonString(sb, it.ItemName ?? string.Empty);
                        sb.Append(",\"label\":");
                        OverlayHudSnapshot.AppendJsonString(sb, it.Label ?? string.Empty);
                        sb.Append(",\"icon\":");
                        OverlayHudSnapshot.AppendJsonString(sb, it.Icon ?? string.Empty);
                        sb.Append(",\"quantity\":").Append(it.Quantity.ToString(CultureInfo.InvariantCulture));
                        sb.Append(",\"subtotal\":").Append(it.Subtotal.ToString(CultureInfo.InvariantCulture));
                        sb.Append(",\"barcode\":");
                        OverlayHudSnapshot.AppendJsonString(sb, it.Barcode ?? string.Empty);
                        sb.Append(",\"isAgeRestricted\":").Append(it.IsAgeRestricted ? "true" : "false");
                        sb.Append(",\"isScanned\":").Append(it.IsScanned ? "true" : "false");
                        sb.Append(",\"isRejected\":").Append(it.IsRejected ? "true" : "false");
                        sb.Append('}');
                    }
                }

                sb.Append("],\"activeTotalPrice\":").Append(o.ActiveTotalPrice.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"cashTendered\":").Append(o.CashTendered.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"activeExpectedChange\":").Append(o.ActiveExpectedChange.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"isKeepTheChangeActive\":").Append(o.IsKeepTheChangeActive ? "true" : "false");
                sb.Append(",\"activeTipAmount\":").Append(o.ActiveTipAmount.ToString(CultureInfo.InvariantCulture));

                sb.Append(",\"cashBills\":[");
                if (o.CashBills != null)
                {
                    for (int i = 0; i < o.CashBills.Count; i++)
                    {
                        OverlayCashierCashBillEntry b = o.CashBills[i];
                        if (b == null) continue;
                        if (i > 0) sb.Append(',');
                        sb.Append("{\"value\":").Append(b.Value.ToString(CultureInfo.InvariantCulture));
                        sb.Append(",\"serialNumber\":");
                        OverlayHudSnapshot.AppendJsonString(sb, b.SerialNumber ?? string.Empty);
                        sb.Append(",\"isCounterfeit\":").Append(b.IsCounterfeit ? "true" : "false");
                        sb.Append('}');
                    }
                }

                sb.Append("],\"cashDrawerDenominations\":[");
                if (o.CashDrawerDenominations != null)
                {
                    for (int i = 0; i < o.CashDrawerDenominations.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append(o.CashDrawerDenominations[i].ToString(CultureInfo.InvariantCulture));
                    }
                }
                sb.Append(']');

                if (o.IdCard != null)
                {
                    sb.Append(",\"idCard\":{\"fullName\":");
                    OverlayHudSnapshot.AppendJsonString(sb, o.IdCard.FullName ?? string.Empty);
                    sb.Append(",\"serialNumber\":");
                    OverlayHudSnapshot.AppendJsonString(sb, o.IdCard.SerialNumber ?? string.Empty);
                    sb.Append(",\"dobDisplay\":");
                    OverlayHudSnapshot.AppendJsonString(sb, o.IdCard.DobDisplay ?? string.Empty);
                    sb.Append(",\"expiryDisplay\":");
                    OverlayHudSnapshot.AppendJsonString(sb, o.IdCard.ExpiryDisplay ?? string.Empty);
                    sb.Append(",\"currentYear\":").Append(o.IdCard.CurrentYear.ToString(CultureInfo.InvariantCulture));
                    sb.Append('}');
                }
                else
                {
                    sb.Append(",\"idCard\":null");
                }

                sb.Append('}');
            }
            else
            {
                sb.Append(",\"order\":null");
            }

            if (shift?.Report != null)
            {
                OverlayCashierReportDescriptor r = shift.Report;
                sb.Append(",\"report\":{\"storeName\":");
                OverlayHudSnapshot.AppendJsonString(sb, r.StoreName ?? string.Empty);
                sb.Append(",\"endReasonLabel\":");
                OverlayHudSnapshot.AppendJsonString(sb, r.EndReasonLabel ?? string.Empty);
                sb.Append(",\"grade\":");
                OverlayHudSnapshot.AppendJsonString(sb, r.Grade ?? "-");
                sb.Append(",\"customersServed\":").Append(r.CustomersServed.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"accurateCount\":").Append(r.AccurateCount.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"accuracyPercent\":").Append(r.AccuracyPercent.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"bestStreak\":").Append(r.BestStreak.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"durationDisplay\":");
                OverlayHudSnapshot.AppendJsonString(sb, r.DurationDisplay ?? string.Empty);
                sb.Append(",\"wagesEarned\":").Append(r.WagesEarned.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"wageDestination\":");
                OverlayHudSnapshot.AppendJsonString(sb, r.WageDestination ?? "-");
                sb.Append(",\"tipsEarned\":").Append(r.TipsEarned.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"tippedCustomersCount\":").Append(r.TippedCustomersCount.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"tipDestination\":");
                OverlayHudSnapshot.AppendJsonString(sb, r.TipDestination ?? "-");
                sb.Append(",\"totalEarned\":").Append(r.TotalEarned.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"idChecksCorrect\":").Append(r.IdChecksCorrect.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"counterfeitsCaught\":").Append(r.CounterfeitsCaught.ToString(CultureInfo.InvariantCulture));
                sb.Append('}');
            }
            else
            {
                sb.Append(",\"report\":null");
            }

            sb.Append("}}");
            return sb.ToString();
        }

        private static void AppendEnvelopePrefix(StringBuilder sb, InventoryData inventory, int cash, int bank)
        {
            int maxSlots = inventory != null ? inventory.EffectiveMaxSlots : InventoryData.MaxSlots;
            float totalWeight = inventory != null ? inventory.TotalWeightGrams() : 0f;
            float maxWeight = InventoryData.MaxWeightGrams;
            bool infinite = inventory != null && inventory.InfiniteMode;

            sb.Append("{\"type\":\"inventory_state\",\"sandbox\":true,\"interactiveOpen\":true");
            sb.Append(",\"maxSlots\":").Append(maxSlots.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"weightGrams\":").Append(totalWeight.ToString("0.#", CultureInfo.InvariantCulture));
            sb.Append(",\"maxWeightGrams\":").Append(maxWeight.ToString("0.#", CultureInfo.InvariantCulture));
            sb.Append(",\"infiniteMode\":").Append(infinite ? "true" : "false");
            sb.Append(",\"cash\":").Append(cash.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"bank\":").Append(bank.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"equippedSlot\":-1,\"hotbar\":[-1,-1,-1,-1,-1],\"items\":[]");
        }
    }
}
