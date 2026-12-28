using System;
using System.Collections.Generic;

namespace EvoV.Shops
{
    public enum ShopOperationalEventKind
    {
        None = 0,
        EmergencySupply = 1,
        ThiefDisturbance = 2
    }

    public enum ShopRestockMissionStage
    {
        None = 0,
        PickupAtDepot = 1,
        DeliverToStore = 2
    }

    public enum ShopTrafficBand
    {
        Quiet = 0,
        Normal = 1,
        Peak = 2
    }

    /// <summary>
    /// Pure-C# time-of-day traffic schedule and discrete customer checkout math.
    /// Replaces arcade per-second dripping with realistic customer arrivals and basket variance.
    /// </summary>
    public static class ShopBusinessTraffic
    {
        public static ShopTrafficBand GetBandForHour(int inGameHour)
        {
            int h = ((inGameHour % 24) + 24) % 24;
            if (h <= 5)
            {
                return ShopTrafficBand.Quiet;
            }

            if ((h >= 7 && h <= 9) || (h >= 12 && h <= 13) || (h >= 17 && h <= 21))
            {
                return ShopTrafficBand.Peak;
            }

            return ShopTrafficBand.Normal;
        }

        public static string BandLabel(ShopTrafficBand band)
        {
            switch (band)
            {
                case ShopTrafficBand.Peak: return "JAM RAMAI";
                case ShopTrafficBand.Quiet: return "JAM SEPI";
                default: return "JAM NORMAL";
            }
        }

        public static double GetArrivalRateMultiplier(ShopTrafficBand band)
        {
            switch (band)
            {
                case ShopTrafficBand.Peak: return 1.55;
                case ShopTrafficBand.Quiet: return 0.38;
                default: return 1.00;
            }
        }

        public static double GetBasketSizeMultiplier(ShopTrafficBand band)
        {
            switch (band)
            {
                case ShopTrafficBand.Peak: return 1.20;
                case ShopTrafficBand.Quiet: return 0.78;
                default: return 1.00;
            }
        }

        public static int GetBaseTransactionsPerCycle(ShopBusinessTier tier)
        {
            switch (tier)
            {
                case ShopBusinessTier.Tier3Urban: return 120;
                case ShopBusinessTier.Tier2Suburban: return 105;
                default: return 90;
            }
        }

        public static int GetMaxAmbientShoppers(ShopBusinessTier tier, ShopTrafficBand band)
        {
            if (band == ShopTrafficBand.Quiet)
            {
                return 1;
            }

            if (band == ShopTrafficBand.Peak)
            {
                return tier == ShopBusinessTier.Tier3Urban ? 3 : 2;
            }

            return tier == ShopBusinessTier.Tier1Rural ? 1 : 2;
        }

        /// <summary>
        /// Computes a natural randomized delay (in real ms) until the next customer checkout,
        /// scaled by store cycle speed, time-of-day traffic band, and +/-35% organic jitter.
        /// </summary>
        public static long RollNextArrivalDelayMs(ShopBusinessSpec spec, int inGameHour, Random rng)
        {
            if (spec == null)
            {
                return 30000L;
            }

            ShopTrafficBand band = GetBandForHour(inGameHour);
            int baseTx = GetBaseTransactionsPerCycle(spec.Tier);
            double baseIntervalMs = spec.StockCycleMs / (double)baseTx;
            double rateMult = GetArrivalRateMultiplier(band);
            double adjustedMs = baseIntervalMs / rateMult;

            // Organic +/-35% interval jitter so arrivals never feel metronomic.
            double jitter = rng != null
                ? (0.65 + rng.NextDouble() * 0.70)
                : 1.0;

            long rolled = (long)Math.Round(adjustedMs * jitter);
            return Math.Max(6000L, Math.Min(300000L, rolled));
        }

        /// <summary>
        /// Computes a natural stock burn percent and dollar sale for one discrete customer checkout,
        /// incorporating time-of-day basket size and +/-40% organic purchase variance.
        /// </summary>
        public static void RollCustomerSale(
            ShopBusinessSpec spec,
            bool isOwned,
            int inGameHour,
            Random rng,
            out float stockBurnPercent,
            out int saleAmount)
        {
            if (spec == null)
            {
                stockBurnPercent = 0f;
                saleAmount = 0;
                return;
            }

            ShopTrafficBand band = GetBandForHour(inGameHour);
            int baseTx = GetBaseTransactionsPerCycle(spec.Tier);
            double baseStockBurn = 100.0 / baseTx;
            double basketMult = GetBasketSizeMultiplier(band);
            double variance = rng != null
                ? (0.60 + rng.NextDouble() * 0.85)
                : 1.0;

            double rawBurn = baseStockBurn * basketMult * variance;
            stockBurnPercent = (float)Math.Max(0.25, Math.Min(3.5, rawBurn));

            double effectiveCycleRev = spec.GetEffectiveRevenuePerCycle(isOwned);
            double rawDollars = (stockBurnPercent / 100.0) * effectiveCycleRev;
            saleAmount = Math.Max(8, (int)Math.Round(rawDollars));
        }
    }

    /// <summary>
    /// Static wholesale logistics depot where store owners/lessees can pick up
    /// discounted retail cargo using their own vehicle.
    /// </summary>
    public sealed class ShopDepotLocation
    {
        public ShopDepotLocation(
            string id,
            string name,
            string area,
            float x,
            float y,
            float z)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Area = area ?? string.Empty;
            X = x;
            Y = y;
            Z = z;
        }

        public string Id { get; }

        public string Name { get; }

        public string Area { get; }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }

        public float DistanceTo(float x, float y, float z)
        {
            float dx = x - X;
            float dy = y - Y;
            float dz = z - Z;
            return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(Id)
                && !string.IsNullOrWhiteSpace(Name)
                && !float.IsNaN(X) && !float.IsInfinity(X)
                && !float.IsNaN(Y) && !float.IsInfinity(Y)
                && !float.IsNaN(Z) && !float.IsInfinity(Z);
        }
    }

    /// <summary>
    /// Catalog of 6 wholesale supply depots spread across Los Santos and Blaine County.
    /// </summary>
    public static class ShopDepotCatalog
    {
        public const float IdealMinDistanceMeters = 900f;
        public const float IdealMaxDistanceMeters = 3800f;

        public static readonly IReadOnlyList<ShopDepotLocation> All = new List<ShopDepotLocation>
        {
            new ShopDepotLocation("depot_cypress",   "Gudang Grosir Cypress Flats", "Cypress Flats",  887.4f,  -2177.2f, 30.5f),
            new ShopDepotLocation("depot_lamesa",    "Pusat Distribusi La Mesa",    "La Mesa",        955.8f,  -1556.5f, 30.8f),
            new ShopDepotLocation("depot_elysian",   "Terminal Kargo Elysian",      "Elysian Island", 150.2f,  -3012.5f,  7.0f),
            new ShopDepotLocation("depot_harmony",   "Depot Logistik Harmony",      "Harmony",        1184.5f,  2639.2f, 37.8f),
            new ShopDepotLocation("depot_grapeseed", "Gudang Suplai Grapeseed",     "Grapeseed",      1708.2f,  4784.5f, 42.0f),
            new ShopDepotLocation("depot_paleto",    "Depot Kargo Paleto Bay",      "Paleto Bay",     -261.2f,  6226.4f, 31.5f)
        };

        /// <summary>
        /// Selects a wholesale depot with a realistic driving distance for the target store
        /// (preferring 0.9 km - 3.8 km so runs feel engaging without crossing the whole map).
        /// </summary>
        public static ShopDepotLocation SelectDepotForStore(ShopLocation store)
        {
            if (store == null || All.Count == 0)
            {
                return All.Count > 0 ? All[0] : null;
            }

            ShopDepotLocation bestIdeal = null;
            float bestIdealDist = float.MaxValue;
            ShopDepotLocation closestNonTrivial = null;
            float closestNonTrivialDist = float.MaxValue;
            ShopDepotLocation closestAny = All[0];
            float closestAnyDist = float.MaxValue;

            for (int i = 0; i < All.Count; i++)
            {
                ShopDepotLocation depot = All[i];
                float dist = depot.DistanceTo(store.CounterX, store.CounterY, store.CounterZ);

                if (dist < closestAnyDist)
                {
                    closestAnyDist = dist;
                    closestAny = depot;
                }

                if (dist >= 500f && dist < closestNonTrivialDist)
                {
                    closestNonTrivialDist = dist;
                    closestNonTrivial = depot;
                }

                if (dist >= IdealMinDistanceMeters && dist <= IdealMaxDistanceMeters && dist < bestIdealDist)
                {
                    bestIdealDist = dist;
                    bestIdeal = depot;
                }
            }

            return bestIdeal ?? closestNonTrivial ?? closestAny;
        }
    }

    /// <summary>
    /// Active dynamic operational event on one player-managed store.
    /// </summary>
    public sealed class ActiveShopOperationalEvent
    {
        public ActiveShopOperationalEvent(
            string storeId,
            ShopOperationalEventKind kind,
            long durationMs,
            int bonusReward,
            int thiefLossPercent = 25)
        {
            StoreId = storeId ?? string.Empty;
            Kind = kind;
            TotalDurationMs = Math.Max(1000L, durationMs);
            RemainingMs = TotalDurationMs;
            BonusReward = Math.Max(0, bonusReward);
            ThiefLossPercent = Math.Max(0, Math.Min(100, thiefLossPercent));
        }

        public string StoreId { get; }

        public ShopOperationalEventKind Kind { get; }

        public long TotalDurationMs { get; }

        public long RemainingMs { get; internal set; }

        public int BonusReward { get; }

        public int ThiefLossPercent { get; }

        public string ShortLabel => Kind == ShopOperationalEventKind.EmergencySupply
            ? "SUPLAI DARURAT"
            : (Kind == ShopOperationalEventKind.ThiefDisturbance ? "GANGGUAN PENCURI" : string.Empty);
    }

    /// <summary>
    /// Active player-driven self-restock cargo delivery mission using the player's own vehicle.
    /// </summary>
    public sealed class ActiveRestockMission
    {
        public ActiveRestockMission(
            string storeId,
            string storeName,
            ShopDepotLocation depot,
            int wholesaleCost,
            bool isEmergencyOrder,
            IReadOnlyList<ShopItemStockEntry> orderedItems = null)
        {
            StoreId = storeId ?? string.Empty;
            StoreName = storeName ?? storeId ?? string.Empty;
            Depot = depot;
            WholesaleCost = Math.Max(0, wholesaleCost);
            IsEmergencyOrder = isEmergencyOrder;
            OrderedItems = orderedItems;
            Stage = ShopRestockMissionStage.PickupAtDepot;
        }

        public string StoreId { get; }

        public string StoreName { get; }

        public ShopDepotLocation Depot { get; }

        public int WholesaleCost { get; }

        public bool IsEmergencyOrder { get; }

        public IReadOnlyList<ShopItemStockEntry> OrderedItems { get; }

        public ShopRestockMissionStage Stage { get; set; }

        public int CargoVehicleHandle { get; set; }
    }

    /// <summary>
    /// Pure-C# helper rules for Tahap 2 wholesale pricing, emergency bonuses,
    /// thief defense rewards, and operational event scheduling.
    /// </summary>
    public static class ShopBusinessEventRules
    {
        public const float SelfRestockDiscountFactor = 0.50f;
        public const float CourierDeliveryFeeRate = 0.15f;
        public const int MinCourierDeliveryFee = 50;
        public const int MinSelfRestockCost = 25;
        public const float SelfRestockMaxStockPercent = 96f;

        public static int ComputeCourierDeliveryFee(int goodsSubtotal)
        {
            if (goodsSubtotal <= 0)
            {
                return 0;
            }

            int percentageFee = (int)Math.Round(goodsSubtotal * CourierDeliveryFeeRate);
            return Math.Max(MinCourierDeliveryFee, percentageFee);
        }

        public const long FirstEventDelayMs = 8L * 60L * 1000L;       // 8 min real-time
        public const long MinEventIntervalMs = 15L * 60L * 1000L;     // 15 min real-time
        public const long MaxEventIntervalMs = 24L * 60L * 1000L;     // 24 min real-time
        public const long EmergencySupplyDurationMs = 8L * 60L * 1000L;
        public const long ThiefDisturbanceDurationMs = 6L * 60L * 1000L;

        public const float EmergencySelfDeliverBonusRate = 0.40f;
        public const float EmergencyCourierBonusRate = 0.25f;
        public const float EmergencyFailStockLossPercent = 10f;
        public const int ThiefFailSafeLossPercent = 25;

        public static int ComputeSelfRestockCost(ShopBusinessSpec spec, float currentStockPercent, bool isEmergencyOrder)
        {
            if (spec == null)
            {
                return 0;
            }

            int courierCost = spec.ComputeRestockCost(currentStockPercent);
            if (courierCost <= 0)
            {
                if (!isEmergencyOrder)
                {
                    return 0;
                }

                // Emergency extra supply batch even when store shelves are nearly full.
                return Math.Max(MinSelfRestockCost, (int)Math.Round(spec.RestockFullCost * 0.25));
            }

            int discounted = (int)Math.Round(courierCost * SelfRestockDiscountFactor);
            return Math.Max(MinSelfRestockCost, discounted);
        }

        public static int ComputeEmergencyBonus(ShopBusinessSpec spec, bool isOwned, bool selfDelivered)
        {
            if (spec == null)
            {
                return 0;
            }

            int baseCycleRev = spec.GetEffectiveRevenuePerCycle(isOwned);
            float rate = selfDelivered ? EmergencySelfDeliverBonusRate : EmergencyCourierBonusRate;
            return Math.Max(250, (int)Math.Round(baseCycleRev * rate));
        }

        public static int ComputeThiefDefenseReward(ShopBusinessSpec spec)
        {
            if (spec == null)
            {
                return 1200;
            }

            switch (spec.Tier)
            {
                case ShopBusinessTier.Tier3Urban: return 3000;
                case ShopBusinessTier.Tier2Suburban: return 2000;
                default: return 1200;
            }
        }

        public static string FormatCountdown(long remainingMs)
        {
            long totalSec = Math.Max(0L, (remainingMs + 999L) / 1000L);
            long mins = totalSec / 60L;
            long secs = totalSec % 60L;
            return $"{mins:00}:{secs:00}";
        }
    }

    public readonly struct ShopCourierDropoffPoint
    {
        public ShopCourierDropoffPoint(float x, float y, float z, float heading)
        {
            HasEntryPoint = false;
            EntryX = x;
            EntryY = y;
            EntryZ = z;
            X = x;
            Y = y;
            Z = z;
            Heading = heading;
        }

        public ShopCourierDropoffPoint(
            float entryX,
            float entryY,
            float entryZ,
            float parkX,
            float parkY,
            float parkZ,
            float parkHeading)
        {
            HasEntryPoint = true;
            EntryX = entryX;
            EntryY = entryY;
            EntryZ = entryZ;
            X = parkX;
            Y = parkY;
            Z = parkZ;
            Heading = parkHeading;
        }

        public bool HasEntryPoint { get; }

        public float EntryX { get; }

        public float EntryY { get; }

        public float EntryZ { get; }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }

        public float Heading { get; }
    }

    /// <summary>
    /// Optional hand-pinned 2-point (entry mouth -> parking slot) or single-point drop-off overrides
    /// for physical NPC courier deliveries. Stores not listed here automatically resolve the nearest
    /// store-side road curb.
    /// </summary>
    public static class ShopCourierDropoffCatalog
    {
        private static readonly Dictionary<string, ShopCourierDropoffPoint> Points =
            new Dictionary<string, ShopCourierDropoffPoint>(StringComparer.OrdinalIgnoreCase)
            {
                // 24/7 Innocence Blvd (Strawberry): lot entrance -> off-street loading spot
                ["247_innocence"] = new ShopCourierDropoffPoint(
                    17.2316f, -1359.2240f, 29.3358f,
                    15.3612f, -1348.6760f, 29.2930f,
                    359.8f),

                // 24/7 Clinton Ave (Downtown Vinewood): alley entrance -> off-street loading spot
                ["247_clinton"] = new ShopCourierDropoffPoint(
                    363.4409f, 318.5756f, 103.5693f,
                    366.1077f, 330.9854f, 103.5381f,
                    346.3f),

                // LTD Gasoline Grove St (Davis): forecourt entrance -> loading spot
                ["ltd_grove"] = new ShopCourierDropoffPoint(
                    -73.8540f, -1735.9300f, 29.2129f,
                    -59.1335f, -1745.9930f, 29.3472f,
                    233.5f),

                // Rob's Liquor San Andreas Ave (Vespucci Canals): lot entrance -> loading spot
                ["robs_vespucci"] = new ShopCourierDropoffPoint(
                    -1237.0440f, -904.6781f, 11.9939f,
                    -1228.4840f, -898.7575f, 12.2951f,
                    305.5f),

                // Rob's Liquor Prosperity St (Morningwood): roadside parking bay (1-point)
                ["robs_morningwood"] = new ShopCourierDropoffPoint(
                    -1505.5720f, -383.4634f, 40.7361f,
                    15.6f),

                // LTD Gasoline Lindsay Circus (Little Seoul): open forecourt loading spot (1-point)
                ["ltd_littleseoul"] = new ShopCourierDropoffPoint(
                    -707.6661f, -918.8782f, 19.0140f,
                    8.6f),

                // Rob's Liquor El Rancho Blvd (Murrieta Heights): curbside sidewalk spot (1-point)
                ["robs_murrieta"] = new ShopCourierDropoffPoint(
                    1143.8500f, -986.4357f, 45.9138f,
                    119.0f),

                // LTD Gasoline Mirror Park Blvd (Mirror Park): open forecourt loading spot (1-point)
                ["ltd_mirrorpark"] = new ShopCourierDropoffPoint(
                    1163.4420f, -328.3431f, 69.0594f,
                    18.3f),

                // 24/7 Palomino Fwy (Tataviam Mountains): open lot loading spot (1-point)
                ["247_tataviam"] = new ShopCourierDropoffPoint(
                    2565.3690f, 387.5311f, 108.4635f,
                    175.5f),

                // Rob's Liquor Great Ocean Hwy (Banham Canyon): lot entrance -> loading spot
                ["robs_banham"] = new ShopCourierDropoffPoint(
                    -2979.5910f, 388.0050f, 15.0065f,
                    -2975.8220f, 396.8961f, 15.0546f,
                    354.7f),

                // 24/7 Ineseno Rd (Banham Canyon): lot entrance -> loading spot
                ["247_ineseno"] = new ShopCourierDropoffPoint(
                    -3034.1180f, 602.1913f, 7.7522f,
                    -3043.3420f, 599.2562f, 7.5149f,
                    110.6f),

                // 24/7 Barbareno Rd (Chumash): lot entrance -> loading spot
                ["247_barbareno"] = new ShopCourierDropoffPoint(
                    -3232.8390f, 994.5502f, 12.4786f,
                    -3242.3120f, 993.2219f, 12.4496f,
                    96.4f),

                // LTD Gasoline North Rockford Dr (Richman Glen): open forecourt loading spot (1-point)
                ["ltd_richman"] = new ShopCourierDropoffPoint(
                    -1822.7080f, 783.5868f, 138.0220f,
                    49.8f),

                // 24/7 Route 68 (Harmony): lot entrance -> loading spot
                ["247_route68"] = new ShopCourierDropoffPoint(
                    535.0338f, 2680.2280f, 42.3290f,
                    548.5538f, 2677.7750f, 42.1122f,
                    270.6f),

                // Rob's Liquor Route 68 (Harmony): lot entrance -> loading spot
                ["robs_harmony"] = new ShopCourierDropoffPoint(
                    1169.2790f, 2689.5750f, 37.9263f,
                    1161.8700f, 2695.7790f, 37.8617f,
                    60.5f),

                // 24/7 Senora Fwy (Grand Senora Desert): lot entrance -> loading spot
                ["247_senora_fwy"] = new ShopCourierDropoffPoint(
                    2691.6840f, 3288.9820f, 55.2406f,
                    2683.5810f, 3293.1950f, 55.2406f,
                    63.6f),

                // 24/7 Niland Ave (Sandy Shores): lot entrance -> loading spot
                ["247_sandy"] = new ShopCourierDropoffPoint(
                    1977.5890f, 3736.5230f, 32.4150f,
                    1972.3570f, 3746.3130f, 32.2939f,
                    24.6f),

                // Ace Liquor Algonquin Blvd (Sandy Shores): lot entrance -> loading spot
                ["ace_sandy"] = new ShopCourierDropoffPoint(
                    1386.7230f, 3585.3230f, 34.9750f,
                    1384.8710f, 3597.4820f, 34.8952f,
                    359.4f),

                // LTD Gasoline Grapeseed Main St (Grapeseed): open forecourt loading spot (1-point)
                ["ltd_grapeseed"] = new ShopCourierDropoffPoint(
                    1700.6400f, 4938.3900f, 42.0782f,
                    214.1f),

                // 24/7 Great Ocean Hwy (Mount Chiliad): open lot loading spot (1-point)
                ["247_chiliad"] = new ShopCourierDropoffPoint(
                    1718.7150f, 6411.6480f, 33.7477f,
                    64.9f)
            };

        public static bool TryGet(string storeId, out ShopCourierDropoffPoint point)
        {
            if (string.IsNullOrWhiteSpace(storeId))
            {
                point = default;
                return false;
            }

            return Points.TryGetValue(storeId, out point);
        }
    }

    public enum ShopCourierDeliveryStage
    {
        Spawning = 0,
        EnRoute = 1,
        ParkingAndExiting = 2,
        WaitingForHandoff = 3,
        Departing = 4
    }

    /// <summary>
    /// Active physical NPC courier delivery run for a player-managed retail store.
    /// Paid upfront via Maze Bank; items only enter WarehouseStash once the player
    /// meets the courier at the store and confirms handoff.
    /// </summary>
    public sealed class ActiveCourierDelivery
    {
        public ActiveCourierDelivery(
            string storeId,
            string storeName,
            IReadOnlyList<ShopItemStockEntry> orderedItems,
            int totalUnits,
            int paidCost,
            float dropoffX,
            float dropoffY,
            float dropoffZ,
            long nowMs)
        {
            StoreId = storeId ?? string.Empty;
            StoreName = storeName ?? string.Empty;
            OrderedItems = orderedItems ?? Array.Empty<ShopItemStockEntry>();
            TotalUnits = Math.Max(0, totalUnits);
            PaidCost = Math.Max(0, paidCost);
            DropoffX = dropoffX;
            DropoffY = dropoffY;
            DropoffZ = dropoffZ;
            Stage = ShopCourierDeliveryStage.Spawning;
            StageEnteredMs = nowMs;
            LastProgressMs = nowMs;
            BestDistSq = float.MaxValue;
        }

        public string StoreId { get; }

        public string StoreName { get; }

        public IReadOnlyList<ShopItemStockEntry> OrderedItems { get; }

        public int TotalUnits { get; }

        public int PaidCost { get; }

        public float DropoffX { get; set; }

        public float DropoffY { get; set; }

        public float DropoffZ { get; set; }

        public float DropoffHeading { get; set; }

        public bool HasEntryWaypoint { get; set; }

        public float EntryX { get; set; }

        public float EntryY { get; set; }

        public float EntryZ { get; set; }

        public bool EntryReached { get; set; }

        public bool PullOverIssued { get; set; }

        public long PullOverIssuedMs { get; set; }

        public ShopCourierDeliveryStage Stage { get; set; }

        public int VehicleHandle { get; set; }

        public int DriverHandle { get; set; }

        public int BlipHandle { get; set; }

        public long StageEnteredMs { get; set; }

        public long LastProgressMs { get; set; }

        public long LastReissueMs { get; set; }

        public float BestDistSq { get; set; }

        public bool DepartExitIssued { get; set; }

        public long DepartExitIssuedMs { get; set; }

        public bool DepartDriveIssued { get; set; }
    }
}
