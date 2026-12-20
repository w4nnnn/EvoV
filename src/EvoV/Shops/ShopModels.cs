using System;
using System.Collections.Generic;
using EvoV.Inventory;

namespace EvoV.Shops
{
    /// <summary>
    /// Retail chain brand for convenience stores across San Andreas.
    /// </summary>
    public enum ShopBrand
    {
        Store247 = 0,
        LtdGasoline = 1,
        RobsLiquor = 2
    }

    /// <summary>
    /// Filter tabs displayed in the convenience store UI.
    /// </summary>
    public enum ShopCategory
    {
        All = 0,
        FoodAndDrink = 1,
        Medical = 2,
        Utility = 3
    }

    /// <summary>
    /// Reason a shop purchase attempt was rejected before or during execution.
    /// </summary>
    public enum ShopPurchaseFailure
    {
        None = 0,
        InvalidOffer = 1,
        InvalidQuantity = 2,
        UnknownItem = 3,
        InsufficientCash = 4,
        InventoryFull = 5,
        CashDebitFailed = 6,
        ItemAddFailed = 7
    }

    /// <summary>
    /// Pure-C# hysteresis rules for streaming store clerk NPCs near the player.
    /// </summary>
    public static class ShopClerkPolicy
    {
        public const string DefaultClerkModelName = "mp_m_shopkeep_01";
        public const float SpawnRadiusMeters = 35f;
        public const float DespawnRadiusMeters = 48f;
        public const float SpawnRadiusSq = SpawnRadiusMeters * SpawnRadiusMeters;
        public const float DespawnRadiusSq = DespawnRadiusMeters * DespawnRadiusMeters;

        public static bool ShouldClerkBeSpawned(bool currentlySpawned, float distanceSquared)
        {
            if (float.IsNaN(distanceSquared) || float.IsInfinity(distanceSquared) || distanceSquared < 0f)
            {
                return false;
            }

            return currentlySpawned
                ? distanceSquared <= DespawnRadiusSq
                : distanceSquared <= SpawnRadiusSq;
        }
    }

    /// <summary>
    /// Immutable descriptor for one convenience store counter and cashier NPC position.
    /// </summary>
    public sealed class ShopLocation
    {
        public const int DefaultStoreBlipSprite = 52;
        public const int BlipColor247 = 2;       // Green
        public const int BlipColorLtd = 5;       // Yellow
        public const int BlipColorRobs = 3;      // Blue
        public const float DefaultInteractRadius = 2.6f;

        public ShopLocation(
            string id,
            string name,
            string area,
            ShopBrand brand,
            float counterX,
            float counterY,
            float counterZ,
            float clerkX,
            float clerkY,
            float clerkZ,
            float clerkHeading,
            float interactRadius = DefaultInteractRadius,
            int blipSprite = DefaultStoreBlipSprite,
            int? blipColor = null,
            bool blipShortRange = true)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Area = area ?? string.Empty;
            Brand = brand;
            CounterX = counterX;
            CounterY = counterY;
            CounterZ = counterZ;
            ClerkX = clerkX;
            ClerkY = clerkY;
            ClerkZ = clerkZ;
            ClerkHeading = clerkHeading;
            InteractRadius = interactRadius > 0f ? interactRadius : DefaultInteractRadius;
            BlipSprite = blipSprite;
            BlipColor = blipColor ?? DefaultColorForBrand(brand);
            BlipShortRange = blipShortRange;
        }

        public string Id { get; }

        public string Name { get; }

        public string Area { get; }

        public ShopBrand Brand { get; }

        public float CounterX { get; }

        public float CounterY { get; }

        public float CounterZ { get; }

        public float ClerkX { get; }

        public float ClerkY { get; }

        public float ClerkZ { get; }

        public float ClerkHeading { get; }

        public float InteractRadius { get; }

        public int BlipSprite { get; }

        public int BlipColor { get; }

        public bool BlipShortRange { get; }

        public static int DefaultColorForBrand(ShopBrand brand)
        {
            switch (brand)
            {
                case ShopBrand.LtdGasoline: return BlipColorLtd;
                case ShopBrand.RobsLiquor: return BlipColorRobs;
                default: return BlipColor247;
            }
        }

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(Id)
                && !string.IsNullOrWhiteSpace(Name)
                && InteractRadius > 0f
                && IsFinite(CounterX) && IsFinite(CounterY) && IsFinite(CounterZ)
                && IsFinite(ClerkX) && IsFinite(ClerkY) && IsFinite(ClerkZ)
                && IsFinite(ClerkHeading);
        }

        public float DistanceSquaredTo(float x, float y, float z)
        {
            float dx = x - CounterX;
            float dy = y - CounterY;
            float dz = z - CounterZ;
            return dx * dx + dy * dy + dz * dz;
        }

        public float ClerkDistanceSquaredTo(float x, float y, float z)
        {
            float dx = x - ClerkX;
            float dy = y - ClerkY;
            float dz = z - ClerkZ;
            return dx * dx + dy * dy + dz * dz;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }

    /// <summary>
    /// One item sold at a convenience store counter.
    /// </summary>
    public sealed class ShopOffer
    {
        public ShopOffer(string itemName, int price, ShopCategory category, int maxPerPurchase = 10)
        {
            ItemName = itemName ?? string.Empty;
            Price = price;
            Category = category;
            MaxPerPurchase = maxPerPurchase > 0 ? maxPerPurchase : 1;
        }

        public string ItemName { get; }

        public int Price { get; }

        public ShopCategory Category { get; }

        public int MaxPerPurchase { get; }

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(ItemName) && Price > 0 && MaxPerPurchase > 0;
        }
    }

    /// <summary>
    /// Result of validating or executing a shop purchase.
    /// </summary>
    public sealed class ShopPurchaseResult
    {
        private ShopPurchaseResult(
            bool success,
            ShopPurchaseFailure failure,
            int totalCost,
            int quantity,
            ItemDef itemDef,
            string message)
        {
            Success = success;
            Failure = failure;
            TotalCost = totalCost;
            Quantity = quantity;
            ItemDef = itemDef;
            Message = message ?? string.Empty;
        }

        public bool Success { get; }

        public ShopPurchaseFailure Failure { get; }

        public int TotalCost { get; }

        public int Quantity { get; }

        public ItemDef ItemDef { get; }

        public string Message { get; }

        public static ShopPurchaseResult Ok(ItemDef def, int quantity, int totalCost)
        {
            string label = def?.Label ?? "Item";
            string msg = $"Berhasil membeli {quantity}x {label} (-${totalCost:N0})";
            return new ShopPurchaseResult(true, ShopPurchaseFailure.None, totalCost, quantity, def, msg);
        }

        public static ShopPurchaseResult Fail(ShopPurchaseFailure failure, string message, int totalCost = 0, int quantity = 0, ItemDef def = null)
        {
            return new ShopPurchaseResult(false, failure, totalCost, quantity, def, message);
        }
    }

    /// <summary>
    /// Static catalog of GTA V 24/7 Supermarket, LTD Gasoline, and Rob's Liquor locations
    /// plus purchasable convenience-store items. Pure C# so unit tests verify all entries.
    /// </summary>
    public static class ShopCatalog
    {
        public static readonly IReadOnlyList<ShopLocation> DefaultLocations = new List<ShopLocation>
        {
            // 24/7 Supermarket (9 cabang)
            new ShopLocation("247_innocence", "24/7 Innocence Blvd", "Strawberry", ShopBrand.Store247,
                25.74f, -1346.84f, 29.50f, 24.47f, -1346.62f, 28.50f, 271.66f),
            new ShopLocation("247_clinton", "24/7 Clinton Ave", "Downtown Vinewood", ShopBrand.Store247,
                373.88f, 326.89f, 103.57f, 372.66f, 326.98f, 102.57f, 253.73f),
            new ShopLocation("247_ineseno", "24/7 Ineseno Rd", "Banham Canyon", ShopBrand.Store247,
                -3039.54f, 585.86f, 7.91f, -3039.54f, 584.38f, 6.91f, 17.27f),
            new ShopLocation("247_barbareno", "24/7 Barbareno Rd", "Chumash", ShopBrand.Store247,
                -3242.97f, 1001.33f, 12.83f, -3242.97f, 1000.01f, 11.83f, 357.57f),
            new ShopLocation("247_tataviam", "24/7 Palomino Fwy", "Tataviam Mountains", ShopBrand.Store247,
                2556.65f, 382.16f, 108.62f, 2556.65f, 380.84f, 107.62f, 356.67f),
            new ShopLocation("247_senora_fwy", "24/7 Senora Fwy", "Grand Senora Desert", ShopBrand.Store247,
                2678.09f, 3280.67f, 55.24f, 2677.47f, 3279.76f, 54.24f, 335.08f),
            new ShopLocation("247_route68", "24/7 Route 68", "Harmony", ShopBrand.Store247,
                547.43f, 2671.71f, 42.16f, 549.13f, 2670.85f, 41.16f, 99.39f),
            new ShopLocation("247_sandy", "24/7 Alhambra Dr", "Sandy Shores", ShopBrand.Store247,
                1961.46f, 3740.67f, 32.34f, 1959.82f, 3740.48f, 31.34f, 301.57f),
            new ShopLocation("247_chiliad", "24/7 Great Ocean Hwy", "Mount Chiliad", ShopBrand.Store247,
                1729.22f, 6414.13f, 35.04f, 1728.07f, 6415.63f, 34.04f, 242.95f),

            // LTD Gasoline (5 cabang)
            new ShopLocation("ltd_grove", "LTD Gasoline Grove St", "Davis", ShopBrand.LtdGasoline,
                -48.52f, -1757.51f, 29.42f, -47.02f, -1758.23f, 28.42f, 45.05f),
            new ShopLocation("ltd_littleseoul", "LTD Gasoline Ginger St", "Little Seoul", ShopBrand.LtdGasoline,
                -707.50f, -914.26f, 19.22f, -706.06f, -913.97f, 18.22f, 88.04f),
            new ShopLocation("ltd_mirrorpark", "LTD Gasoline Mirror Park", "Mirror Park", ShopBrand.LtdGasoline,
                1163.37f, -323.80f, 69.21f, 1164.71f, -322.94f, 68.21f, 101.72f),
            new ShopLocation("ltd_richman", "LTD Gasoline North Rockford", "Richman Glen", ShopBrand.LtdGasoline,
                -1820.52f, 792.52f, 138.11f, -1820.02f, 794.03f, 137.11f, 135.45f),
            new ShopLocation("ltd_grapeseed", "LTD Gasoline Grapeseed", "Grapeseed", ShopBrand.LtdGasoline,
                1698.39f, 4924.40f, 42.06f, 1697.87f, 4922.96f, 41.06f, 324.71f),

            // Rob's Liquor (5 cabang)
            new ShopLocation("robs_vespucci", "Rob's Liquor San Andreas Ave", "Vespucci Canals", ShopBrand.RobsLiquor,
                -1222.91f, -906.98f, 12.33f, -1221.58f, -908.15f, 11.33f, 35.49f),
            new ShopLocation("robs_murrieta", "Rob's Liquor El Rancho Blvd", "Murrieta Heights", ShopBrand.RobsLiquor,
                1135.81f, -982.28f, 46.42f, 1134.20f, -982.91f, 45.42f, 277.24f),
            new ShopLocation("robs_morningwood", "Rob's Liquor Prosperity St", "Morningwood", ShopBrand.RobsLiquor,
                -1487.55f, -379.11f, 40.16f, -1486.59f, -377.68f, 39.16f, 139.51f),
            new ShopLocation("robs_banham", "Rob's Liquor Great Ocean Hwy", "Banham Canyon", ShopBrand.RobsLiquor,
                -2968.24f, 390.91f, 15.04f, -2966.39f, 391.42f, 14.04f, 87.48f),
            new ShopLocation("robs_harmony", "Rob's Liquor Route 68", "Harmony", ShopBrand.RobsLiquor,
                1166.02f, 2708.93f, 38.16f, 1165.89f, 2710.80f, 37.16f, 179.82f)
        };

        public static readonly IReadOnlyList<ShopOffer> Default247Offers = new List<ShopOffer>
        {
            // Makanan & Minuman
            new ShopOffer("water", 5, ShopCategory.FoodAndDrink, maxPerPurchase: 10),
            new ShopOffer("snack", 8, ShopCategory.FoodAndDrink, maxPerPurchase: 10),
            new ShopOffer("coffee", 10, ShopCategory.FoodAndDrink, maxPerPurchase: 10),
            new ShopOffer("energy_drink", 15, ShopCategory.FoodAndDrink, maxPerPurchase: 10),
            new ShopOffer("burger", 18, ShopCategory.FoodAndDrink, maxPerPurchase: 10),

            // Medis
            new ShopOffer("bandage", 35, ShopCategory.Medical, maxPerPurchase: 10),
            new ShopOffer("painkillers", 60, ShopCategory.Medical, maxPerPurchase: 5),
            new ShopOffer("medkit", 180, ShopCategory.Medical, maxPerPurchase: 3),

            // Perlengkapan
            new ShopOffer("flashlight", 95, ShopCategory.Utility, maxPerPurchase: 1),
            new ShopOffer("jerrycan", 75, ShopCategory.Utility, maxPerPurchase: 2),
            new ShopOffer("repair_kit", 150, ShopCategory.Utility, maxPerPurchase: 3),
            new ShopOffer("radio", 220, ShopCategory.Utility, maxPerPurchase: 2),
            new ShopOffer("phone", 350, ShopCategory.Utility, maxPerPurchase: 1)
        };

        public static string BrandBlipName(ShopBrand brand)
        {
            switch (brand)
            {
                case ShopBrand.LtdGasoline: return "LTD Gasoline";
                case ShopBrand.RobsLiquor: return "Rob's Liquor";
                default: return "24/7 Supermarket";
            }
        }

        public static ShopLocation FindStoreInRange(
            float x,
            float y,
            float z,
            IReadOnlyList<ShopLocation> locations = null)
        {
            IReadOnlyList<ShopLocation> list = locations ?? DefaultLocations;
            ShopLocation nearest = null;
            float nearestDistSq = float.MaxValue;

            for (int i = 0; i < list.Count; i++)
            {
                ShopLocation loc = list[i];
                if (loc == null || !loc.IsValid())
                {
                    continue;
                }

                float radiusSq = loc.InteractRadius * loc.InteractRadius;
                float distSq = loc.DistanceSquaredTo(x, y, z);
                if (distSq <= radiusSq && distSq < nearestDistSq)
                {
                    nearest = loc;
                    nearestDistSq = distSq;
                }
            }

            return nearest;
        }

        public static List<ShopOffer> FilterByCategory(
            ShopCategory category,
            IReadOnlyList<ShopOffer> offers = null)
        {
            IReadOnlyList<ShopOffer> list = offers ?? Default247Offers;
            var result = new List<ShopOffer>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                ShopOffer offer = list[i];
                if (offer == null || !offer.IsValid())
                {
                    continue;
                }

                if (category == ShopCategory.All || offer.Category == category)
                {
                    result.Add(offer);
                }
            }

            return result;
        }

        public static string CategoryLabel(ShopCategory category)
        {
            switch (category)
            {
                case ShopCategory.FoodAndDrink: return "MAKANAN";
                case ShopCategory.Medical: return "MEDIS";
                case ShopCategory.Utility: return "ALAT";
                default: return "SEMUA";
            }
        }
    }

    /// <summary>
    /// Pure-C# purchase validation and atomic execution (check capacity &amp; cash before
    /// debiting, with automatic refund if item insertion fails).
    /// </summary>
    public static class ShopPurchaseEvaluator
    {
        public static ShopPurchaseResult Validate(
            InventoryData inventory,
            ItemDef itemDef,
            ShopOffer offer,
            int quantity,
            int availableCash)
        {
            if (offer == null || !offer.IsValid())
            {
                return ShopPurchaseResult.Fail(ShopPurchaseFailure.InvalidOffer, "Item tidak valid.");
            }

            if (itemDef == null || string.IsNullOrWhiteSpace(itemDef.Name))
            {
                return ShopPurchaseResult.Fail(ShopPurchaseFailure.UnknownItem, "Definisi item tidak ditemukan.");
            }

            if (quantity <= 0 || quantity > offer.MaxPerPurchase)
            {
                return ShopPurchaseResult.Fail(
                    ShopPurchaseFailure.InvalidQuantity,
                    $"Jumlah pembelian harus antara 1 dan {offer.MaxPerPurchase}.",
                    quantity: quantity,
                    def: itemDef);
            }

            long totalCostLong = (long)offer.Price * quantity;
            if (totalCostLong <= 0 || totalCostLong > int.MaxValue)
            {
                return ShopPurchaseResult.Fail(ShopPurchaseFailure.InvalidQuantity, "Total harga tidak valid.", def: itemDef);
            }

            int totalCost = (int)totalCostLong;
            if (availableCash < totalCost)
            {
                return ShopPurchaseResult.Fail(
                    ShopPurchaseFailure.InsufficientCash,
                    $"Uang tunai tidak cukup (butuh ${totalCost:N0}).",
                    totalCost: totalCost,
                    quantity: quantity,
                    def: itemDef);
            }

            if (inventory == null || !inventory.CanAdd(itemDef, quantity))
            {
                return ShopPurchaseResult.Fail(
                    ShopPurchaseFailure.InventoryFull,
                    "Tas penuh atau melebihi batas berat.",
                    totalCost: totalCost,
                    quantity: quantity,
                    def: itemDef);
            }

            return ShopPurchaseResult.Ok(itemDef, quantity, totalCost);
        }

        public static ShopPurchaseResult Execute(
            InventoryData inventory,
            ItemDef itemDef,
            ShopOffer offer,
            int quantity,
            Func<int> getAvailableCash,
            Func<int, string, bool> applyCashDelta,
            Func<string, int, bool> addItem)
        {
            int availableCash = getAvailableCash != null ? getAvailableCash() : 0;
            ShopPurchaseResult validation = Validate(inventory, itemDef, offer, quantity, availableCash);
            if (!validation.Success)
            {
                return validation;
            }

            int totalCost = validation.TotalCost;
            if (applyCashDelta == null || !applyCashDelta(-totalCost, "shop-buy:" + itemDef.Name))
            {
                return ShopPurchaseResult.Fail(
                    ShopPurchaseFailure.CashDebitFailed,
                    "Gagal memotong uang tunai.",
                    totalCost: totalCost,
                    quantity: quantity,
                    def: itemDef);
            }

            if (addItem == null || !addItem(itemDef.Name, quantity))
            {
                // Roll back the cash deduction if adding the item unexpectedly failed.
                applyCashDelta(totalCost, "shop-refund:" + itemDef.Name);
                return ShopPurchaseResult.Fail(
                    ShopPurchaseFailure.ItemAddFailed,
                    "Gagal memasukkan item ke tas. Uang dikembalikan.",
                    totalCost: totalCost,
                    quantity: quantity,
                    def: itemDef);
            }

            return ShopPurchaseResult.Ok(itemDef, quantity, totalCost);
        }
    }
}
