using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using EvoV.Core;
using EvoV.Inventory;

namespace EvoV.Fishing
{
    public enum FishingZoneKind
    {
        Freshwater = 0,
        Coastal = 1,
        DeepSea = 2
    }

    public enum FishingFishTier
    {
        Common = 0,
        Uncommon = 1,
        Rare = 2,
        Illegal = 3
    }

    public enum FishingPhase
    {
        Idle = 0,
        CastingWaiting = 1,
        BiteWindow = 2,
        Reeling = 3
    }

    public enum FishingBuyerKind
    {
        LegalMarket = 0,
        IllegalFence = 1
    }

    public sealed class FishSpeciesDef
    {
        public FishSpeciesDef(
            string itemName,
            string label,
            FishingFishTier tier,
            bool isIllegal,
            int sellPrice,
            float difficulty01,
            float zoneWidthDeg,
            long reelTimeLimitMs,
            float minWeightKg,
            float maxWeightKg,
            int freshwaterWeight,
            int coastalWeight,
            int deepSeaWeight)
        {
            ItemName = itemName ?? string.Empty;
            Label = label ?? string.Empty;
            Tier = tier;
            IsIllegal = isIllegal;
            SellPrice = sellPrice;
            Difficulty01 = EvoVMath.ClampFloat(difficulty01, 0f, 1f);
            ZoneWidthDeg = zoneWidthDeg;
            ReelTimeLimitMs = reelTimeLimitMs;
            MinWeightKg = minWeightKg;
            MaxWeightKg = maxWeightKg;
            FreshwaterWeight = freshwaterWeight;
            CoastalWeight = coastalWeight;
            DeepSeaWeight = deepSeaWeight;
        }

        public string ItemName { get; }
        public string Label { get; }
        public FishingFishTier Tier { get; }
        public bool IsIllegal { get; }
        public int SellPrice { get; }
        public float Difficulty01 { get; }
        public float ZoneWidthDeg { get; }
        public long ReelTimeLimitMs { get; }
        public float MinWeightKg { get; }
        public float MaxWeightKg { get; }
        public int FreshwaterWeight { get; }
        public int CoastalWeight { get; }
        public int DeepSeaWeight { get; }

        public int WeightForZone(FishingZoneKind zone)
        {
            switch (zone)
            {
                case FishingZoneKind.Freshwater: return FreshwaterWeight;
                case FishingZoneKind.DeepSea: return DeepSeaWeight;
                default: return CoastalWeight;
            }
        }
    }

    public sealed class FishingSpotDef
    {
        public FishingSpotDef(
            string id,
            string name,
            FishingZoneKind zone,
            float x,
            float y,
            float z,
            float radius = 26f,
            int blipSprite = 68,
            int blipColor = 3)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Zone = zone;
            X = x;
            Y = y;
            Z = z;
            Radius = radius > 0f ? radius : 20f;
            BlipSprite = blipSprite;
            BlipColor = blipColor;
        }

        public string Id { get; }
        public string Name { get; }
        public FishingZoneKind Zone { get; }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public float Radius { get; }
        public int BlipSprite { get; }
        public int BlipColor { get; }

        public float DistanceSquaredTo(float px, float py, float pz)
        {
            float dx = px - X;
            float dy = py - Y;
            float dz = pz - Z;
            return dx * dx + dy * dy + dz * dz;
        }
    }

    public sealed class FishBuyerDef
    {
        public FishBuyerDef(
            string id,
            string name,
            FishingBuyerKind kind,
            float x,
            float y,
            float z,
            float interactRadius,
            int blipSprite,
            int blipColor,
            float policeAlertChance01 = 0f)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Kind = kind;
            X = x;
            Y = y;
            Z = z;
            InteractRadius = interactRadius > 0f ? interactRadius : 3f;
            BlipSprite = blipSprite;
            BlipColor = blipColor;
            PoliceAlertChance01 = EvoVMath.ClampFloat(policeAlertChance01, 0f, 1f);
        }

        public string Id { get; }
        public string Name { get; }
        public FishingBuyerKind Kind { get; }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public float InteractRadius { get; }
        public int BlipSprite { get; }
        public int BlipColor { get; }
        public float PoliceAlertChance01 { get; }

        public float DistanceSquaredTo(float px, float py, float pz)
        {
            float dx = px - X;
            float dy = py - Y;
            float dz = pz - Z;
            return dx * dx + dy * dy + dz * dz;
        }
    }

    public sealed class FishingCatchRoll
    {
        public FishingCatchRoll(FishSpeciesDef species, float weightKg)
        {
            Species = species ?? throw new ArgumentNullException(nameof(species));
            WeightKg = weightKg;
        }

        public FishSpeciesDef Species { get; }
        public float WeightKg { get; }
    }

    public sealed class FishingSaleResult
    {
        public FishingSaleResult(
            bool success,
            int fishSoldCount,
            int totalPayout,
            bool isDirtyMoney,
            string summary)
        {
            Success = success;
            FishSoldCount = fishSoldCount;
            TotalPayout = totalPayout;
            IsDirtyMoney = isDirtyMoney;
            Summary = summary ?? string.Empty;
        }

        public bool Success { get; }
        public int FishSoldCount { get; }
        public int TotalPayout { get; }
        public bool IsDirtyMoney { get; }
        public string Summary { get; }
    }

    /// <summary>
    /// Static pure-C# catalog for Fishing Tahap 1: gear item names, legal &amp; illegal fish species,
    /// recommended map spots, legal Fish Market, and illegal Black Market Fish Fence.
    /// </summary>
    public static class FishingCatalog
    {
        public const string ItemFishingRod = "fishing_rod";
        public const string ItemFishingBait = "fishing_bait";
        public const string ItemDirtyMoney = "dirty_money";

        public static readonly IReadOnlyList<FishSpeciesDef> Species = new List<FishSpeciesDef>
        {
            // Legal fish (sell at Fish Market -> clean cash)
            new FishSpeciesDef("fish_mackerel", "Mackerel", FishingFishTier.Common, false, 45, 0.22f, 44f, 24000, 0.4f, 1.4f,
                freshwaterWeight: 35, coastalWeight: 40, deepSeaWeight: 18),
            new FishSpeciesDef("fish_bass", "Largemouth Bass", FishingFishTier.Common, false, 75, 0.34f, 40f, 24000, 0.8f, 3.2f,
                freshwaterWeight: 40, coastalWeight: 24, deepSeaWeight: 12),
            new FishSpeciesDef("fish_salmon", "Pacific Salmon", FishingFishTier.Uncommon, false, 140, 0.50f, 34f, 26000, 1.8f, 6.5f,
                freshwaterWeight: 20, coastalWeight: 18, deepSeaWeight: 22),
            new FishSpeciesDef("fish_tuna", "Bluefin Tuna", FishingFishTier.Rare, false, 280, 0.68f, 30f, 28000, 5.0f, 22.0f,
                freshwaterWeight: 5, coastalWeight: 7, deepSeaWeight: 20),

            // Illegal / protected fish (sell at Black Market Fence -> dirty_money + police alert risk)
            new FishSpeciesDef("fish_stingray", "Protected Stingray", FishingFishTier.Illegal, true, 480, 0.78f, 28f, 28000, 4.5f, 15.0f,
                freshwaterWeight: 0, coastalWeight: 8, deepSeaWeight: 18),
            new FishSpeciesDef("fish_tiger_shark", "Juvenile Tiger Shark", FishingFishTier.Illegal, true, 950, 0.90f, 24f, 30000, 18.0f, 55.0f,
                freshwaterWeight: 0, coastalWeight: 3, deepSeaWeight: 10)
        };

        public static readonly IReadOnlyList<FishingSpotDef> DefaultSpots = new List<FishingSpotDef>
        {
            new FishingSpotDef("del_perro_pier", "Del Perro Pier", FishingZoneKind.Coastal, -1850.5f, -1248.8f, 8.6f, 32f),
            new FishingSpotDef("vespucci_beach", "Vespucci Beach Shore", FishingZoneKind.Coastal, -1612.0f, -1128.0f, 1.6f, 35f),
            new FishingSpotDef("alamo_sea_south", "Alamo Sea Shore", FishingZoneKind.Freshwater, 1301.2f, 4226.4f, 33.9f, 38f),
            new FishingSpotDef("paleto_cove", "Paleto Cove Pier", FishingZoneKind.DeepSea, -1594.5f, 5202.8f, 4.3f, 32f),
            new FishingSpotDef("zancudo_river", "Zancudo River Bank", FishingZoneKind.Freshwater, -1520.0f, 2610.0f, 2.8f, 35f)
        };

        public static readonly IReadOnlyList<FishBuyerDef> DefaultBuyers = new List<FishBuyerDef>
        {
            // Legal Fish Market on Del Perro Pier entrance
            new FishBuyerDef(
                "fish_market_del_perro",
                "Del Perro Fish Market",
                FishingBuyerKind.LegalMarket,
                -1816.8f, -1193.5f, 14.3f,
                interactRadius: 3.4f,
                blipSprite: 356,
                blipColor: 3,
                policeAlertChance01: 0f),

            // Legal Fish Market near Alamo Sea (North Chumash / Grapeseed dock)
            new FishBuyerDef(
                "fish_market_alamo",
                "Alamo Sea Fish Stand",
                FishingBuyerKind.LegalMarket,
                1332.8f, 4325.2f, 38.0f,
                interactRadius: 3.4f,
                blipSprite: 356,
                blipColor: 3,
                policeAlertChance01: 0f),

            // Illegal Black Market Fish Fence at Elysian Island Smuggler Pier
            new FishBuyerDef(
                "black_market_elysian",
                "Smuggler Fish Fence (Ilegal)",
                FishingBuyerKind.IllegalFence,
                -191.6f, -2648.5f, 6.0f,
                interactRadius: 3.5f,
                blipSprite: 310,
                blipColor: 1,
                policeAlertChance01: 0.30f),

            // Illegal Black Market Fish Fence at Paleto Bay Boat Shed
            new FishBuyerDef(
                "black_market_paleto",
                "Paleto Cove Fence (Ilegal)",
                FishingBuyerKind.IllegalFence,
                -1607.2f, 5256.8f, 3.9f,
                interactRadius: 3.5f,
                blipSprite: 310,
                blipColor: 1,
                policeAlertChance01: 0.25f)
        };

        public static FishSpeciesDef FindSpecies(string itemName)
        {
            if (string.IsNullOrWhiteSpace(itemName))
            {
                return null;
            }

            for (int i = 0; i < Species.Count; i++)
            {
                if (string.Equals(Species[i].ItemName, itemName, StringComparison.OrdinalIgnoreCase))
                {
                    return Species[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Infers the fishing zone from a spot match or general San Andreas geography.
        /// </summary>
        public static FishingZoneKind ResolveZone(float x, float y, float z, out FishingSpotDef matchedSpot)
        {
            matchedSpot = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < DefaultSpots.Count; i++)
            {
                FishingSpotDef spot = DefaultSpots[i];
                float dSq = spot.DistanceSquaredTo(x, y, z);
                if (dSq <= spot.Radius * spot.Radius && dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    matchedSpot = spot;
                }
            }

            if (matchedSpot != null)
            {
                return matchedSpot.Zone;
            }

            // Alamo Sea & inland rivers sit well above sea level (z > 12m) or deep inland.
            if (z > 10f || (x > -1100f && x < 2300f && y > 1000f && y < 4800f))
            {
                return FishingZoneKind.Freshwater;
            }

            // Far outer ocean / northern coast -> DeepSea.
            if (y > 4900f || x < -2300f || x > 3100f || y < -2900f)
            {
                return FishingZoneKind.DeepSea;
            }

            return FishingZoneKind.Coastal;
        }

        public static FishBuyerDef FindBuyerInRange(float x, float y, float z)
        {
            FishBuyerDef best = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < DefaultBuyers.Count; i++)
            {
                FishBuyerDef buyer = DefaultBuyers[i];
                float dSq = buyer.DistanceSquaredTo(x, y, z);
                if (dSq <= buyer.InteractRadius * buyer.InteractRadius && dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = buyer;
                }
            }

            return best;
        }

        public static string ZoneDisplayName(FishingZoneKind zone)
        {
            switch (zone)
            {
                case FishingZoneKind.Freshwater: return "Air Tawar";
                case FishingZoneKind.DeepSea: return "Laut Dalam";
                default: return "Pesisir";
            }
        }
    }

    public static class FishingLootTable
    {
        public static FishingCatchRoll RollCatch(FishingZoneKind zone, Random rng)
        {
            return RollCatch(zone, rng, stats: null);
        }

        public static FishingCatchRoll RollCatch(FishingZoneKind zone, Random rng, FishingEffectiveStats? stats)
        {
            Random r = rng ?? new Random();
            float rareMult = stats.HasValue ? stats.Value.RareWeightMult : 1f;
            float illegalMult = stats.HasValue ? stats.Value.IllegalWeightMult : 1f;
            float weightBias = stats.HasValue ? stats.Value.WeightBias01 : 0f;

            float totalWeight = 0f;
            float[] weights = new float[FishingCatalog.Species.Count];
            for (int i = 0; i < FishingCatalog.Species.Count; i++)
            {
                FishSpeciesDef sp = FishingCatalog.Species[i];
                float w = Math.Max(0, sp.WeightForZone(zone));
                if (w > 0f)
                {
                    if (sp.IsIllegal)
                    {
                        w *= illegalMult;
                    }
                    else if (sp.Tier == FishingFishTier.Uncommon || sp.Tier == FishingFishTier.Rare)
                    {
                        w *= rareMult;
                    }
                }

                weights[i] = w;
                totalWeight += w;
            }

            FishSpeciesDef picked = FishingCatalog.Species[0];
            if (totalWeight > 0f)
            {
                double roll = r.NextDouble() * totalWeight;
                double accum = 0.0;
                for (int i = 0; i < FishingCatalog.Species.Count; i++)
                {
                    if (weights[i] <= 0f)
                    {
                        continue;
                    }

                    accum += weights[i];
                    if (roll < accum)
                    {
                        picked = FishingCatalog.Species[i];
                        break;
                    }
                }
            }

            // Hook upgrade biases weight roll toward upper trophy end of [MinWeightKg..MaxWeightKg].
            double u = r.NextDouble();
            if (weightBias > 0.001f)
            {
                u = u + (1.0 - u) * weightBias;
            }

            float weightKg = picked.MinWeightKg + (float)u * Math.Max(0.1f, picked.MaxWeightKg - picked.MinWeightKg);
            weightKg = (float)Math.Round(weightKg, 2);
            return new FishingCatchRoll(picked, weightKg);
        }
    }

    /// <summary>
    /// Pure-C# state machine managing the cast -> wait -> bite reaction -> reel lifecycle.
    /// </summary>
    public sealed class FishingSessionState
    {
        public const long MinWaitMs = 4200;
        public const long MaxWaitMs = 8800;
        public const long DefaultBiteWindowMs = 1750;

        private readonly Random _rng;

        public FishingSessionState(Random rng = null)
        {
            _rng = rng ?? new Random();
        }

        public FishingPhase Phase { get; private set; } = FishingPhase.Idle;

        public FishingZoneKind Zone { get; private set; } = FishingZoneKind.Coastal;

        public FishingCatchRoll PendingCatch { get; private set; }

        public FishingEffectiveStats ActiveStats { get; private set; }

        public long WaitRemainingMs { get; private set; }

        public long BiteRemainingMs { get; private set; }

        public long BiteWindowTotalMs { get; private set; } = DefaultBiteWindowMs;

        public bool IsActive => Phase != FishingPhase.Idle;

        public void BeginCast(
            FishingZoneKind zone,
            long? fixedWaitMs = null,
            long? fixedBiteWindowMs = null,
            FishingEffectiveStats? gearStats = null)
        {
            Zone = zone;
            ActiveStats = gearStats ?? FishingUpgradeCatalog.ComputeStats(null, FishingBaitKind.BasicWorm);
            PendingCatch = FishingLootTable.RollCatch(zone, _rng, ActiveStats);

            long rawWait = fixedWaitMs.HasValue && fixedWaitMs.Value > 0
                ? fixedWaitMs.Value
                : _rng.Next((int)MinWaitMs, (int)MaxWaitMs + 1);
            WaitRemainingMs = fixedWaitMs.HasValue
                ? rawWait
                : Math.Max(1800, (long)Math.Round(rawWait * ActiveStats.WaitTimeMult));

            BiteWindowTotalMs = fixedBiteWindowMs.HasValue && fixedBiteWindowMs.Value > 200
                ? fixedBiteWindowMs.Value
                : DefaultBiteWindowMs + ActiveStats.BiteWindowBonusMs;
            BiteRemainingMs = BiteWindowTotalMs;
            Phase = FishingPhase.CastingWaiting;
        }

        /// <summary>
        /// Advances waiting/bite timers. Returns true on the exact tick a bite begins or expires.
        /// </summary>
        public bool Step(long dtMs, out bool biteJustStarted, out bool biteExpired)
        {
            biteJustStarted = false;
            biteExpired = false;
            if (dtMs <= 0)
            {
                return false;
            }

            if (Phase == FishingPhase.CastingWaiting)
            {
                WaitRemainingMs = Math.Max(0, WaitRemainingMs - dtMs);
                if (WaitRemainingMs <= 0)
                {
                    Phase = FishingPhase.BiteWindow;
                    BiteRemainingMs = BiteWindowTotalMs;
                    biteJustStarted = true;
                    return true;
                }
            }
            else if (Phase == FishingPhase.BiteWindow)
            {
                BiteRemainingMs = Math.Max(0, BiteRemainingMs - dtMs);
                if (BiteRemainingMs <= 0)
                {
                    Reset();
                    biteExpired = true;
                    return true;
                }
            }

            return false;
        }

        public bool TryHookBite()
        {
            if (Phase != FishingPhase.BiteWindow || PendingCatch == null)
            {
                return false;
            }

            Phase = FishingPhase.Reeling;
            return true;
        }

        public void Reset()
        {
            Phase = FishingPhase.Idle;
            PendingCatch = null;
            WaitRemainingMs = 0;
            BiteRemainingMs = 0;
        }
    }

    public static class FishingSaleCalculator
    {
        public static void PreviewSale(InventoryData inventory, FishingBuyerKind buyerKind, out int fishCount, out int totalPayout)
        {
            fishCount = 0;
            totalPayout = 0;
            if (inventory == null)
            {
                return;
            }

            bool wantIllegal = buyerKind == FishingBuyerKind.IllegalFence;
            for (int i = 0; i < FishingCatalog.Species.Count; i++)
            {
                FishSpeciesDef sp = FishingCatalog.Species[i];
                if (sp.IsIllegal != wantIllegal)
                {
                    continue;
                }

                int qty = inventory.GetTotalAmount(sp.ItemName);
                if (qty > 0)
                {
                    fishCount += qty;
                    totalPayout += qty * sp.SellPrice;
                }
            }
        }

        public static FishingSaleResult ExecuteSale(InventoryData inventory, FishingBuyerKind buyerKind)
        {
            if (inventory == null)
            {
                return new FishingSaleResult(false, 0, 0, buyerKind == FishingBuyerKind.IllegalFence, "Inventory tidak tersedia.");
            }

            bool wantIllegal = buyerKind == FishingBuyerKind.IllegalFence;
            int totalSold = 0;
            int totalPayout = 0;

            for (int i = 0; i < FishingCatalog.Species.Count; i++)
            {
                FishSpeciesDef sp = FishingCatalog.Species[i];
                if (sp.IsIllegal != wantIllegal)
                {
                    continue;
                }

                int qty = inventory.GetTotalAmount(sp.ItemName);
                if (qty <= 0)
                {
                    continue;
                }

                if (inventory.TryRemoveAmount(sp.ItemName, qty))
                {
                    totalSold += qty;
                    totalPayout += qty * sp.SellPrice;
                }
            }

            if (totalSold <= 0 || totalPayout <= 0)
            {
                string emptyMsg = wantIllegal
                    ? "Kamu tidak membawa ikan ilegal untuk dijual."
                    : "Kamu tidak membawa ikan legal untuk dijual.";
                return new FishingSaleResult(false, 0, 0, wantIllegal, emptyMsg);
            }

            string currencyLabel = wantIllegal ? "Dirty Money" : "Cash";
            string msg = $"Terjual {totalSold} ikan (+${totalPayout:N0} {currencyLabel}).";
            return new FishingSaleResult(true, totalSold, totalPayout, wantIllegal, msg);
        }
    }

    [DataContract]
    public sealed class FishingPersistenceData
    {
        [DataMember]
        public int TotalCaught { get; set; }

        [DataMember]
        public int LegalCaught { get; set; }

        [DataMember]
        public int IllegalCaught { get; set; }

        [DataMember]
        public int TotalLegalEarned { get; set; }

        [DataMember]
        public int TotalIllegalEarned { get; set; }

        [DataMember]
        public float HeaviestCatchKg { get; set; }

        [DataMember]
        public string HeaviestCatchName { get; set; } = string.Empty;

        [DataMember]
        public int RodLevel { get; set; } = FishingUpgradeCatalog.MinLevel;

        [DataMember]
        public int LineLevel { get; set; } = FishingUpgradeCatalog.MinLevel;

        [DataMember]
        public int HookLevel { get; set; } = FishingUpgradeCatalog.MinLevel;

        [DataMember]
        public int BobberLevel { get; set; } = FishingUpgradeCatalog.MinLevel;

        public int GetUpgradeLevel(FishingUpgradeKind kind)
        {
            switch (kind)
            {
                case FishingUpgradeKind.Rod: return FishingUpgradeCatalog.ClampLevel(RodLevel);
                case FishingUpgradeKind.Line: return FishingUpgradeCatalog.ClampLevel(LineLevel);
                case FishingUpgradeKind.Hook: return FishingUpgradeCatalog.ClampLevel(HookLevel);
                default: return FishingUpgradeCatalog.ClampLevel(BobberLevel);
            }
        }

        public void SetUpgradeLevel(FishingUpgradeKind kind, int level)
        {
            int clamped = FishingUpgradeCatalog.ClampLevel(level);
            switch (kind)
            {
                case FishingUpgradeKind.Rod: RodLevel = clamped; break;
                case FishingUpgradeKind.Line: LineLevel = clamped; break;
                case FishingUpgradeKind.Hook: HookLevel = clamped; break;
                default: BobberLevel = clamped; break;
            }
        }

        public void EnsureValidUpgradeLevels()
        {
            RodLevel = FishingUpgradeCatalog.ClampLevel(RodLevel);
            LineLevel = FishingUpgradeCatalog.ClampLevel(LineLevel);
            HookLevel = FishingUpgradeCatalog.ClampLevel(HookLevel);
            BobberLevel = FishingUpgradeCatalog.ClampLevel(BobberLevel);
        }

        public void RecordCatch(FishingCatchRoll roll)
        {
            if (roll?.Species == null)
            {
                return;
            }

            TotalCaught++;
            if (roll.Species.IsIllegal)
            {
                IllegalCaught++;
            }
            else
            {
                LegalCaught++;
            }

            if (roll.WeightKg > HeaviestCatchKg)
            {
                HeaviestCatchKg = roll.WeightKg;
                HeaviestCatchName = roll.Species.Label;
            }
        }

        public void RecordSale(int payout, bool isIllegal)
        {
            if (payout <= 0)
            {
                return;
            }

            if (isIllegal)
            {
                TotalIllegalEarned += payout;
            }
            else
            {
                TotalLegalEarned += payout;
            }
        }
    }
}
