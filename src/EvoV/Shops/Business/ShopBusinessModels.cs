using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using EvoV.Interiors;

namespace EvoV.Shops
{
    public enum ShopBusinessTier
    {
        Tier1Rural = 1,
        Tier2Suburban = 2,
        Tier3Urban = 3
    }

    public enum ShopBusinessStatus
    {
        Available = 0,
        Leased = 1,
        Owned = 2
    }

    public enum ShopBusinessTickEventKind
    {
        LowStock = 1,
        OutOfStock = 2,
        SafeFull = 3,
        LeaseReminder25 = 4,
        LeaseReminder10 = 5,
        LeaseExpired = 6,
        EmergencySupplyStarted = 7,
        ThiefDisturbanceStarted = 8,
        EmergencySupplyExpired = 9,
        ThiefDisturbanceExpired = 10,
        StaffPayrollUnpaid = 11,
        StaffResigned = 12,
        StaffTraumaLeaveStarted = 13,
        StaffTraumaLeaveEnded = 14,
        LogisticsRestockStarted = 15,
        LogisticsRestockCompleted = 16,
        LogisticsAutoRestockLowFunds = 17
    }

    public readonly struct ShopBusinessTickEvent
    {
        public ShopBusinessTickEvent(
            string storeId,
            ShopBusinessTickEventKind kind,
            int settledSafeCash = 0,
            string detailText = "")
        {
            StoreId = storeId ?? string.Empty;
            Kind = kind;
            SettledSafeCash = settledSafeCash;
            DetailText = detailText ?? string.Empty;
        }

        public string StoreId { get; }

        public ShopBusinessTickEventKind Kind { get; }

        public int SettledSafeCash { get; }

        public string DetailText { get; }
    }

    /// <summary>
    /// Static economic specification for one acquirable retail store.
    /// Higher buy price directly yields faster stock turnover (customer traffic),
    /// higher revenue per cycle, and larger backroom safe capacity.
    /// </summary>
    public sealed class ShopBusinessSpec
    {
        public const int DefaultLeaseDays = 7;
        public const long DefaultLeaseDurationMs = DefaultLeaseDays * PropertyLabels.InGameDayRealMs;
        public const int DefaultLeaseFranchiseCutPercent = 15;
        public const int MinRestockCost = 50;

        public ShopBusinessSpec(
            string storeId,
            ShopBusinessTier tier,
            int buyPrice,
            int weeklyLeasePrice,
            double stockCycleInGameDays,
            int grossRevenuePerCycle,
            int restockFullCost,
            int safeCapacity,
            int leaseFranchiseCutPercent = DefaultLeaseFranchiseCutPercent)
        {
            StoreId = storeId ?? string.Empty;
            Tier = tier;
            BuyPrice = buyPrice;
            WeeklyLeasePrice = weeklyLeasePrice;
            StockCycleInGameDays = stockCycleInGameDays;
            StockCycleMs = Math.Max(PropertyLabels.InGameHourRealMs, (long)Math.Round(stockCycleInGameDays * PropertyLabels.InGameDayRealMs));
            GrossRevenuePerCycle = grossRevenuePerCycle;
            RestockFullCost = restockFullCost;
            SafeCapacity = safeCapacity;
            LeaseFranchiseCutPercent = leaseFranchiseCutPercent;
        }

        public string StoreId { get; }

        public ShopBusinessTier Tier { get; }

        public int BuyPrice { get; }

        public int WeeklyLeasePrice { get; }

        public double StockCycleInGameDays { get; }

        public long StockCycleMs { get; }

        public int GrossRevenuePerCycle { get; }

        public int RestockFullCost { get; }

        public int SafeCapacity { get; }

        public int LeaseFranchiseCutPercent { get; }

        /// <summary>
        /// Discounted permanent purchase price when upgrading an active lease (50% of 1 week lease credited).
        /// </summary>
        public int UpgradeFromLeasePrice => Math.Max(WeeklyLeasePrice, BuyPrice - (WeeklyLeasePrice / 2));

        public int GetEffectiveRevenuePerCycle(bool isOwned)
        {
            if (isOwned || LeaseFranchiseCutPercent <= 0)
            {
                return GrossRevenuePerCycle;
            }

            double factor = Math.Max(0.0, 1.0 - (LeaseFranchiseCutPercent / 100.0));
            return (int)Math.Round(GrossRevenuePerCycle * factor);
        }

        public int GetEstimatedNetPerCycle(bool isOwned)
        {
            return Math.Max(0, GetEffectiveRevenuePerCycle(isOwned) - RestockFullCost);
        }

        public int ComputeRestockCost(float currentStockPercent)
        {
            float clamped = Math.Max(0f, Math.Min(100f, currentStockPercent));
            float missing = 100f - clamped;
            if (missing < 0.5f)
            {
                return 0;
            }

            int scaled = (int)Math.Round(RestockFullCost * (missing / 100.0));
            return Math.Max(MinRestockCost, Math.Min(RestockFullCost, scaled));
        }

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(StoreId)
                && BuyPrice > 0
                && WeeklyLeasePrice > 0
                && WeeklyLeasePrice < BuyPrice
                && StockCycleInGameDays > 0.1
                && StockCycleMs > 0
                && GrossRevenuePerCycle > RestockFullCost
                && RestockFullCost > 0
                && SafeCapacity >= GrossRevenuePerCycle;
        }
    }

    /// <summary>
    /// Static catalog mapping all 20 retail stores in <see cref="ShopCatalog.DefaultLocations"/>
    /// to price-scaled economic specs across 3 tiers (Rural, Suburban, Prime Urban).
    /// </summary>
    public static class ShopBusinessCatalog
    {
        public static readonly IReadOnlyList<ShopBusinessSpec> All = new List<ShopBusinessSpec>
        {
            // Tier 1: Pinggiran / Desa (7 toko) - Harga $35k-$54k, stok habis lambat (3.6-2.8 hari in-game)
            new ShopBusinessSpec("ace_sandy",      ShopBusinessTier.Tier1Rural,     35000,  4800, 3.60,  2400,  840, 10000),
            new ShopBusinessSpec("247_sandy",      ShopBusinessTier.Tier1Rural,     40000,  5500, 3.40,  2750,  960, 10500),
            new ShopBusinessSpec("247_chiliad",    ShopBusinessTier.Tier1Rural,     42000,  5800, 3.30,  2900, 1015, 11000),
            new ShopBusinessSpec("247_route68",    ShopBusinessTier.Tier1Rural,     44000,  6000, 3.20,  3050, 1070, 11000),
            new ShopBusinessSpec("robs_harmony",   ShopBusinessTier.Tier1Rural,     46000,  6300, 3.10,  3200, 1120, 11500),
            new ShopBusinessSpec("ltd_grapeseed",  ShopBusinessTier.Tier1Rural,     48000,  6600, 3.00,  3350, 1175, 12000),
            new ShopBusinessSpec("247_senora_fwy", ShopBusinessTier.Tier1Rural,     54000,  7400, 2.80,  3650, 1280, 12500),

            // Tier 2: Suburb / Jalur Utama (7 toko) - Harga $76k-$116k, stok habis sedang (2.3-1.8 hari in-game)
            new ShopBusinessSpec("247_tataviam",   ShopBusinessTier.Tier2Suburban,  76000, 10000, 2.30,  5000, 1750, 18000),
            new ShopBusinessSpec("ltd_grove",      ShopBusinessTier.Tier2Suburban,  82000, 10800, 2.20,  5400, 1890, 19000),
            new ShopBusinessSpec("robs_banham",    ShopBusinessTier.Tier2Suburban,  88000, 11600, 2.10,  5800, 2030, 20000),
            new ShopBusinessSpec("robs_murrieta",  ShopBusinessTier.Tier2Suburban,  94000, 12400, 2.00,  6200, 2170, 21000),
            new ShopBusinessSpec("247_ineseno",    ShopBusinessTier.Tier2Suburban, 102000, 13400, 1.92,  6700, 2345, 22000),
            new ShopBusinessSpec("247_barbareno",  ShopBusinessTier.Tier2Suburban, 108000, 14200, 1.85,  7100, 2485, 23000),
            new ShopBusinessSpec("ltd_richman",    ShopBusinessTier.Tier2Suburban, 116000, 15200, 1.78,  7600, 2660, 24000),

            // Tier 3: Pusat Kota / Ramai (6 toko) - Harga $142k-$220k, stok habis cepat (1.5-1.05 hari in-game)
            new ShopBusinessSpec("ltd_mirrorpark",   ShopBusinessTier.Tier3Urban,  142000, 18500, 1.50,  9300, 3255, 30000),
            new ShopBusinessSpec("robs_vespucci",    ShopBusinessTier.Tier3Urban,  156000, 20400, 1.40, 10200, 3570, 32000),
            new ShopBusinessSpec("ltd_littleseoul",  ShopBusinessTier.Tier3Urban,  168000, 22000, 1.32, 11000, 3850, 34000),
            new ShopBusinessSpec("robs_morningwood", ShopBusinessTier.Tier3Urban,  182000, 23800, 1.22, 11900, 4165, 36000),
            new ShopBusinessSpec("247_innocence",    ShopBusinessTier.Tier3Urban,  198000, 25800, 1.12, 13000, 4550, 39000),
            new ShopBusinessSpec("247_clinton",      ShopBusinessTier.Tier3Urban,  220000, 28600, 1.05, 14400, 5040, 42000)
        };

        private static readonly Dictionary<string, ShopBusinessSpec> ByStoreId = BuildLookup();

        private static Dictionary<string, ShopBusinessSpec> BuildLookup()
        {
            var map = new Dictionary<string, ShopBusinessSpec>(All.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < All.Count; i++)
            {
                ShopBusinessSpec spec = All[i];
                if (spec != null && !string.IsNullOrWhiteSpace(spec.StoreId))
                {
                    map[spec.StoreId] = spec;
                }
            }

            return map;
        }

        public static ShopBusinessSpec FindByStoreId(string storeId)
        {
            if (string.IsNullOrWhiteSpace(storeId))
            {
                return null;
            }

            return ByStoreId.TryGetValue(storeId, out ShopBusinessSpec spec) ? spec : null;
        }

        public static string TierLabel(ShopBusinessTier tier)
        {
            switch (tier)
            {
                case ShopBusinessTier.Tier3Urban: return "TIER 3 PUSAT KOTA";
                case ShopBusinessTier.Tier2Suburban: return "TIER 2 JALUR UTAMA";
                default: return "TIER 1 PINGGIRAN";
            }
        }

        public static string TierShortLabel(ShopBusinessTier tier)
        {
            switch (tier)
            {
                case ShopBusinessTier.Tier3Urban: return "T3 RAMAI";
                case ShopBusinessTier.Tier2Suburban: return "T2 SEDANG";
                default: return "T1 SANTAI";
            }
        }

        public static string StatusLabel(ShopBusinessStatus status)
        {
            switch (status)
            {
                case ShopBusinessStatus.Owned: return "MILIK PENUH";
                case ShopBusinessStatus.Leased: return "SEWA AKTIF";
                default: return "TERSEDIA";
            }
        }
    }

    [DataContract]
    public sealed class ShopItemStockEntry
    {
        public ShopItemStockEntry()
        {
        }

        public ShopItemStockEntry(string itemName, int quantity)
        {
            ItemName = itemName ?? string.Empty;
            Quantity = Math.Max(0, quantity);
        }

        [DataMember]
        public string ItemName { get; set; } = string.Empty;

        [DataMember]
        public int Quantity { get; set; }
    }

    /// <summary>
    /// Pure-C# per-item shelf capacity, wholesale restock pricing, and NPC demand weight catalog
    /// covering every retail convenience item and hospital pharmacy item.
    /// </summary>
    public static class ShopItemStockCatalog
    {
        private static readonly Dictionary<string, int> BaseRetailCapacities =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "water", 24 },
                { "snack", 24 },
                { "coffee", 20 },
                { "energy_drink", 20 },
                { "burger", 18 },
                { "bandage", 14 },
                { "fishing_bait", 24 },
                { "rope", 8 },
                { "jerrycan", 8 },
                { "flashlight", 6 },
                { "repair_kit", 6 },
                { "radio", 5 },
                { "fishing_rod", 4 },
                { "phone", 4 }
            };

        private static readonly Dictionary<string, float> RetailItemWeightsKg =
            new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
            {
                { "water", 0.50f },
                { "snack", 0.10f },
                { "coffee", 0.25f },
                { "energy_drink", 0.35f },
                { "burger", 0.30f },
                { "bandage", 0.06f },
                { "fishing_bait", 0.025f },
                { "rope", 0.25f },
                { "jerrycan", 4.50f },
                { "flashlight", 0.45f },
                { "repair_kit", 2.20f },
                { "radio", 0.35f },
                { "fishing_rod", 1.20f },
                { "phone", 0.20f }
            };

        private static readonly float BaseRetailTotalWeightKg = ComputeBaseRetailTotalWeightKg();

        private static float ComputeBaseRetailTotalWeightKg()
        {
            float total = 0f;
            foreach (KeyValuePair<string, int> kv in BaseRetailCapacities)
            {
                total += kv.Value * GetRetailItemWeightKg(kv.Key);
            }

            return Math.Max(1f, total);
        }

        private static readonly Dictionary<string, int> HospitalCapacities =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "bandage", 20 },
                { "painkillers", 15 },
                { "medkit", 10 }
            };

        public static float GetRetailItemWeightKg(string itemName)
        {
            if (!string.IsNullOrWhiteSpace(itemName) && RetailItemWeightsKg.TryGetValue(itemName, out float kg))
            {
                return kg;
            }

            return 0.50f;
        }

        public static double GetTierCapacityMultiplier(ShopBusinessTier tier)
        {
            switch (tier)
            {
                case ShopBusinessTier.Tier3Urban: return 1.50;
                case ShopBusinessTier.Tier2Suburban: return 1.25;
                default: return 1.00;
            }
        }

        /// <summary>
        /// Computes max shelf capacity for one retail item scaled proportionally against
        /// the store's warehouse weight limit (95% target headroom), guaranteeing that
        /// 100% full shelves never exceed <see cref="GetWarehouseMaxWeightKg"/>.
        /// </summary>
        public static int GetRetailCapacity(string itemName, ShopBusinessTier tier, float? maxWarehouseWeightKg = null)
        {
            int baseCap = !string.IsNullOrWhiteSpace(itemName) && BaseRetailCapacities.TryGetValue(itemName, out int c)
                ? c
                : 12;

            float warehouseLimitKg = maxWarehouseWeightKg.HasValue && maxWarehouseWeightKg.Value > 10f
                ? maxWarehouseWeightKg.Value
                : GetWarehouseMaxWeightKg(tier);

            double weightBudgetKg = warehouseLimitKg * 0.95;
            double warehouseScale = weightBudgetKg / BaseRetailTotalWeightKg;
            double desiredScale = Math.Min(GetTierCapacityMultiplier(tier) * 1.5, warehouseScale);

            if (desiredScale > warehouseScale)
            {
                desiredScale = warehouseScale;
            }

            return Math.Max(2, (int)Math.Floor(baseCap * desiredScale));
        }

        public static float GetTotalFullStockWeightKg(ShopBusinessTier tier, float? maxWarehouseWeightKg = null)
        {
            float sum = 0f;
            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            for (int i = 0; i < offers.Count; i++)
            {
                string name = offers[i].ItemName;
                sum += GetRetailCapacity(name, tier, maxWarehouseWeightKg) * GetRetailItemWeightKg(name);
            }

            return sum;
        }

        public static int GetCapacity(ShopBrand brand, string itemName, ShopBusinessTier tier = ShopBusinessTier.Tier1Rural)
        {
            if (brand == ShopBrand.HospitalPharmacy)
            {
                return !string.IsNullOrWhiteSpace(itemName) && HospitalCapacities.TryGetValue(itemName, out int hc)
                    ? hc
                    : 10;
            }

            return GetRetailCapacity(itemName, tier);
        }

        public static int GetTotalRetailCapacity(ShopBusinessTier tier)
        {
            int sum = 0;
            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            for (int i = 0; i < offers.Count; i++)
            {
                sum += GetRetailCapacity(offers[i].ItemName, tier);
            }

            return Math.Max(1, sum);
        }

        public static int GetUnitRestockCost(ShopOffer offer)
        {
            if (offer == null || offer.Price <= 0)
            {
                return 2;
            }

            return Math.Max(2, (int)Math.Round(offer.Price * 0.45));
        }

        public static int GetDemandWeight(ShopOffer offer)
        {
            if (offer == null)
            {
                return 1;
            }

            switch (offer.Category)
            {
                case ShopCategory.FoodAndDrink: return 5;
                case ShopCategory.Medical: return 2;
                default: return 1;
            }
        }

        public static ShopOffer FindRetailOffer(string itemName)
        {
            if (string.IsNullOrWhiteSpace(itemName))
            {
                return null;
            }

            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            for (int i = 0; i < offers.Count; i++)
            {
                if (string.Equals(offers[i].ItemName, itemName, StringComparison.OrdinalIgnoreCase))
                {
                    return offers[i];
                }
            }

            return null;
        }

        public static List<ShopItemStockEntry> BuildFullRetailStocks(ShopBusinessTier tier)
        {
            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            var list = new List<ShopItemStockEntry>(offers.Count);
            for (int i = 0; i < offers.Count; i++)
            {
                string name = offers[i].ItemName;
                list.Add(new ShopItemStockEntry(name, GetRetailCapacity(name, tier)));
            }

            return list;
        }

        public static List<ShopItemStockEntry> BuildRetailStocksFromPercent(ShopBusinessTier tier, float stockPercent)
        {
            float ratio = Math.Max(0f, Math.Min(1f, stockPercent / 100f));
            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            var list = new List<ShopItemStockEntry>(offers.Count);
            for (int i = 0; i < offers.Count; i++)
            {
                string name = offers[i].ItemName;
                int cap = GetRetailCapacity(name, tier);
                int qty = ratio <= 0.001f ? 0 : Math.Max(0, Math.Min(cap, (int)Math.Round(cap * ratio)));
                list.Add(new ShopItemStockEntry(name, qty));
            }

            return list;
        }

        /// <summary>
        /// Computes balanced store shelf fill percentage as the equal-weighted average of
        /// each retail item's individual fill ratio (qty / maxItemCap), preventing high-unit
        /// light items or low-unit heavy items from skewing the stock meter.
        /// </summary>
        public static float ComputeRetailStockPercent(IReadOnlyList<ShopItemStockEntry> entries, ShopBusinessTier tier, float? maxWarehouseWeightKg = null)
        {
            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            if (entries == null || entries.Count == 0 || offers.Count == 0)
            {
                return 0f;
            }

            var qtyMap = new Dictionary<string, int>(entries.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < entries.Count; i++)
            {
                ShopItemStockEntry entry = entries[i];
                if (entry != null && !string.IsNullOrWhiteSpace(entry.ItemName))
                {
                    qtyMap[entry.ItemName] = Math.Max(0, entry.Quantity);
                }
            }

            double ratioSum = 0.0;
            for (int i = 0; i < offers.Count; i++)
            {
                string name = offers[i].ItemName;
                int cap = GetRetailCapacity(name, tier, maxWarehouseWeightKg);
                int qty = qtyMap.TryGetValue(name, out int q) ? q : 0;
                double itemRatio = cap > 0 ? Math.Min(1.0, Math.Max(0.0, qty / (double)cap)) : 0.0;
                ratioSum += itemRatio;
            }

            return Math.Max(0f, Math.Min(100f, (float)((ratioSum / offers.Count) * 100.0)));
        }

        public static bool IsRetailCatalogItem(string itemName)
        {
            return FindRetailOffer(itemName) != null;
        }

        public static int GetWarehouseMaxSlots(ShopBusinessTier tier)
        {
            switch (tier)
            {
                case ShopBusinessTier.Tier3Urban: return 84;
                case ShopBusinessTier.Tier2Suburban: return 72;
                default: return 60;
            }
        }

        public static float GetWarehouseMaxWeightKg(ShopBusinessTier tier)
        {
            switch (tier)
            {
                case ShopBusinessTier.Tier3Urban: return 500f;
                case ShopBusinessTier.Tier2Suburban: return 400f;
                default: return 300f;
            }
        }
    }

    [DataContract]
    public sealed class ShopBusinessRecord
    {
        [DataMember]
        public string StoreId { get; set; } = string.Empty;

        [DataMember]
        public bool IsOwned { get; set; }

        [DataMember]
        public long RemainingLeaseMs { get; set; }

        [DataMember]
        public long TotalLeaseDurationMs { get; set; }

        [DataMember]
        public float StockPercent { get; set; }

        [DataMember]
        public List<ShopItemStockEntry> ItemStocks { get; set; } = new List<ShopItemStockEntry>();

        [DataMember]
        public StashContainerData WarehouseStash { get; set; }

        [DataMember]
        public int SafeCash { get; set; }

        [DataMember]
        public double AccumulatedSafeFraction { get; set; }

        [DataMember]
        public long LifetimeRevenue { get; set; }

        [DataMember]
        public long LifetimeRestockCost { get; set; }

        [DataMember]
        public bool SentLowStockAlert { get; set; }

        [DataMember]
        public bool SentOutOfStockAlert { get; set; }

        [DataMember]
        public bool SentSafeFullAlert { get; set; }

        [DataMember]
        public bool SentLeaseWarning25 { get; set; }

        [DataMember]
        public bool SentLeaseWarning10 { get; set; }

        [DataMember]
        public ShopStaffMember DayStaff { get; set; }

        [DataMember]
        public ShopStaffMember NightStaff { get; set; }

        [DataMember]
        public ShopStaffMember LogisticsStaff { get; set; }

        [DataMember]
        public bool AutoRestockEnabled { get; set; } = true;

        [DataMember]
        public long LogisticsTripRemainingMs { get; set; }

        [DataMember]
        public long LogisticsTripTotalMs { get; set; }

        [DataMember]
        public List<ShopItemStockEntry> PendingLogisticsCargo { get; set; } = new List<ShopItemStockEntry>();

        [DataMember]
        public int PendingLogisticsCost { get; set; }

        [DataMember]
        public bool PendingLogisticsWasAuto { get; set; }

        [DataMember]
        public long PayrollAccumMs { get; set; }

        [DataMember]
        public long LifetimeWagesPaid { get; set; }

        [DataMember]
        public long LifetimeLeaseAndBuyCost { get; set; }

        [DataMember]
        public long LifetimeTheftLoss { get; set; }

        [DataMember]
        public List<ShopStaffApplicant> Applicants { get; set; } = new List<ShopStaffApplicant>();

        [DataMember]
        public long ApplicantRefreshRemainingMs { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ItemStocks = new List<ShopItemStockEntry>();
            Applicants = new List<ShopStaffApplicant>();
            PendingLogisticsCargo = new List<ShopItemStockEntry>();
            AutoRestockEnabled = true;
        }

        public ShopBusinessStatus Status
        {
            get
            {
                if (IsOwned)
                {
                    return ShopBusinessStatus.Owned;
                }

                return RemainingLeaseMs > 0 ? ShopBusinessStatus.Leased : ShopBusinessStatus.Available;
            }
        }
    }

    [DataContract]
    public sealed class ProfileBusinessesData
    {
        public const int CurrentSchemaVersion = 1;

        [DataMember]
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        [DataMember]
        public List<ShopBusinessRecord> Stores { get; set; } = new List<ShopBusinessRecord>();

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Stores = new List<ShopBusinessRecord>();
        }
    }

    public readonly struct ShopBusinessFinancialSnapshot
    {
        public ShopBusinessFinancialSnapshot(
            bool isOwned,
            bool isLeased,
            double weightedStaffEfficiency,
            double stockCycleInGameDays,
            int estDailyGrossRevenue,
            int estDailyFranchiseCut,
            int estDailyEffectiveRevenue,
            int estDailyRestockCost,
            int estDailyCourierSurcharge,
            int dailyWages,
            int dailyLeaseAmortized,
            int estDailyOperatingNet,
            int estDailyNetProfit,
            double netMarginPercent,
            int estCycleGrossRevenue,
            int estCycleFranchiseCut,
            int estCycleRestockCost,
            int estCycleWages,
            int estCycleLease,
            int estCycleNetProfit,
            long lifetimeRevenue,
            long lifetimeRestockCost,
            long lifetimeWagesPaid,
            long lifetimeLeaseAndBuyCost,
            long lifetimeTheftLoss,
            long lifetimeOperatingExpenses,
            long lifetimeOperatingProfit,
            long lifetimeNetCashflow,
            double roiPercent)
        {
            IsOwned = isOwned;
            IsLeased = isLeased;
            WeightedStaffEfficiency = weightedStaffEfficiency;
            StockCycleInGameDays = stockCycleInGameDays;
            EstDailyGrossRevenue = estDailyGrossRevenue;
            EstDailyFranchiseCut = estDailyFranchiseCut;
            EstDailyEffectiveRevenue = estDailyEffectiveRevenue;
            EstDailyRestockCost = estDailyRestockCost;
            EstDailyCourierSurcharge = estDailyCourierSurcharge;
            DailyWages = dailyWages;
            DailyLeaseAmortized = dailyLeaseAmortized;
            EstDailyOperatingNet = estDailyOperatingNet;
            EstDailyNetProfit = estDailyNetProfit;
            NetMarginPercent = netMarginPercent;
            EstCycleGrossRevenue = estCycleGrossRevenue;
            EstCycleFranchiseCut = estCycleFranchiseCut;
            EstCycleRestockCost = estCycleRestockCost;
            EstCycleWages = estCycleWages;
            EstCycleLease = estCycleLease;
            EstCycleNetProfit = estCycleNetProfit;
            LifetimeRevenue = lifetimeRevenue;
            LifetimeRestockCost = lifetimeRestockCost;
            LifetimeWagesPaid = lifetimeWagesPaid;
            LifetimeLeaseAndBuyCost = lifetimeLeaseAndBuyCost;
            LifetimeTheftLoss = lifetimeTheftLoss;
            LifetimeOperatingExpenses = lifetimeOperatingExpenses;
            LifetimeOperatingProfit = lifetimeOperatingProfit;
            LifetimeNetCashflow = lifetimeNetCashflow;
            RoiPercent = roiPercent;
        }

        public bool IsOwned { get; }
        public bool IsLeased { get; }
        public double WeightedStaffEfficiency { get; }
        public double StockCycleInGameDays { get; }
        public int EstDailyGrossRevenue { get; }
        public int EstDailyFranchiseCut { get; }
        public int EstDailyEffectiveRevenue { get; }
        public int EstDailyRestockCost { get; }
        public int EstDailyCourierSurcharge { get; }
        public int DailyWages { get; }
        public int DailyLeaseAmortized { get; }
        public int EstDailyOperatingNet { get; }
        public int EstDailyNetProfit { get; }
        public double NetMarginPercent { get; }
        public int EstCycleGrossRevenue { get; }
        public int EstCycleFranchiseCut { get; }
        public int EstCycleRestockCost { get; }
        public int EstCycleWages { get; }
        public int EstCycleLease { get; }
        public int EstCycleNetProfit { get; }
        public long LifetimeRevenue { get; }
        public long LifetimeRestockCost { get; }
        public long LifetimeWagesPaid { get; }
        public long LifetimeLeaseAndBuyCost { get; }
        public long LifetimeTheftLoss { get; }
        public long LifetimeOperatingExpenses { get; }
        public long LifetimeOperatingProfit { get; }
        public long LifetimeNetCashflow { get; }
        public double RoiPercent { get; }
    }

    public readonly struct ShopTurfModifier
    {
        public double RevenueMultiplier { get; }
        public double ThiefRiskMultiplier { get; }
        public double ThiefLossMultiplier { get; }
        public string StatusLabel { get; }

        public ShopTurfModifier(
            double revenueMultiplier,
            double thiefRiskMultiplier,
            double thiefLossMultiplier,
            string statusLabel = null)
        {
            RevenueMultiplier = revenueMultiplier > 0.1 ? revenueMultiplier : 1.0;
            ThiefRiskMultiplier = thiefRiskMultiplier > 0.1 ? thiefRiskMultiplier : 1.0;
            ThiefLossMultiplier = thiefLossMultiplier > 0.1 ? thiefLossMultiplier : 1.0;
            StatusLabel = statusLabel ?? string.Empty;
        }

        public static ShopTurfModifier Neutral => new ShopTurfModifier(1.0, 1.0, 1.0, "Netral");
    }
}
