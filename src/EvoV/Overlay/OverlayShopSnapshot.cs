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

    /// <summary>
    /// Serializes live 24/7, Apotek, and Fishing Shop state into the shared <c>inventory_state</c>
    /// envelope so the existing asymmetric 58/42 3D Cockpit visor handles cursor projection and
    /// lifecycle with zero Rust/HLSL changes.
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
