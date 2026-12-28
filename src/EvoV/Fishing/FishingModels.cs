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
            int deepSeaWeight,
            bool isMysteryLoot = false)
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
            IsMysteryLoot = isMysteryLoot;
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
        public bool IsMysteryLoot { get; }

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
        public const float TrophyThresholdFraction = 0.90f;
        public const float TrophySellBonusFraction = 0.40f;

        public FishingCatchRoll(FishSpeciesDef species, float weightKg)
        {
            Species = species ?? throw new ArgumentNullException(nameof(species));
            WeightKg = weightKg;

            float span = Math.Max(0.1f, species.MaxWeightKg - species.MinWeightKg);
            float norm = (weightKg - species.MinWeightKg) / span;
            IsTrophy = !species.IsMysteryLoot && norm >= TrophyThresholdFraction;
        }

        public FishSpeciesDef Species { get; }
        public float WeightKg { get; }
        public bool IsTrophy { get; }
    }

    public readonly struct FishingEnvironmentModifiers
    {
        public static readonly FishingEnvironmentModifiers Neutral = new FishingEnvironmentModifiers(1f, 1f, 1f, 0f, string.Empty, false);

        public FishingEnvironmentModifiers(
            float waitTimeMult,
            float rareWeightMult,
            float illegalWeightMult,
            float weightBiasBonus,
            string activeTags,
            bool isNight = false)
        {
            WaitTimeMult = waitTimeMult > 0.2f ? waitTimeMult : 1f;
            RareWeightMult = rareWeightMult > 0.2f ? rareWeightMult : 1f;
            IllegalWeightMult = illegalWeightMult > 0.2f ? illegalWeightMult : 1f;
            WeightBiasBonus = EvoVMath.ClampFloat(weightBiasBonus, 0f, 0.5f);
            ActiveTags = activeTags ?? string.Empty;
            IsNight = isNight;
        }

        public float WaitTimeMult { get; }
        public float RareWeightMult { get; }
        public float IllegalWeightMult { get; }
        public float WeightBiasBonus { get; }
        public string ActiveTags { get; }
        public bool IsNight { get; }

        public static FishingEnvironmentModifiers Compute(int clockHour, bool isRainingOrStorm, bool isHotspot)
        {
            float waitMult = 1f;
            float rareMult = 1f;
            float illegalMult = 1f;
            float weightBonus = 0f;
            string tags = string.Empty;
            bool isNight = false;

            if (clockHour >= 5 && clockHour <= 7)
            {
                waitMult *= 0.78f;
                tags = AppendTag(tags, "Bonus Subuh");
            }
            else if (clockHour >= 17 && clockHour <= 19)
            {
                waitMult *= 0.78f;
                tags = AppendTag(tags, "Bonus Senja");
            }
            else if (clockHour >= 21 || clockHour <= 4)
            {
                isNight = true;
                rareMult *= 1.30f;
                illegalMult *= 1.45f;
                tags = AppendTag(tags, "Bonus Malam");
            }

            if (isRainingOrStorm)
            {
                rareMult *= 1.25f;
                weightBonus += 0.14f;
                tags = AppendTag(tags, "Bonus Hujan");
            }

            if (isHotspot)
            {
                waitMult *= 0.75f;
                rareMult *= 1.50f;
                illegalMult *= 1.25f;
                tags = AppendTag(tags, "Hotspot Aktif");
            }

            return new FishingEnvironmentModifiers(waitMult, rareMult, illegalMult, weightBonus, tags, isNight);
        }

        private static string AppendTag(string existing, string tag)
        {
            return string.IsNullOrEmpty(existing) ? tag : existing + " • " + tag;
        }
    }

    public sealed class FishingSoldSpeciesEntry
    {
        public FishingSoldSpeciesEntry(string itemName, int quantity, int trophyCount)
        {
            ItemName = itemName ?? string.Empty;
            Quantity = Math.Max(0, quantity);
            TrophyCount = Math.Max(0, trophyCount);
        }

        public string ItemName { get; }
        public int Quantity { get; }
        public int TrophyCount { get; }
    }

    public sealed class FishingSaleResult
    {
        private static readonly IReadOnlyList<FishingSoldSpeciesEntry> EmptyEntries = new FishingSoldSpeciesEntry[0];

        public FishingSaleResult(
            bool success,
            int fishSoldCount,
            int totalPayout,
            bool isDirtyMoney,
            string summary,
            IReadOnlyList<FishingSoldSpeciesEntry> soldEntries = null)
        {
            Success = success;
            FishSoldCount = fishSoldCount;
            TotalPayout = totalPayout;
            IsDirtyMoney = isDirtyMoney;
            Summary = summary ?? string.Empty;
            SoldEntries = soldEntries ?? EmptyEntries;
        }

        public bool Success { get; }
        public int FishSoldCount { get; }
        public int TotalPayout { get; }
        public bool IsDirtyMoney { get; }
        public string Summary { get; }
        public IReadOnlyList<FishingSoldSpeciesEntry> SoldEntries { get; }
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
        public const string ItemSunkenChest = "fish_loot_chest";
        public const string ItemMessageBottle = "fish_loot_bottle";
        public const string ItemSmugglerCase = "fish_loot_case";

        public static readonly IReadOnlyList<FishSpeciesDef> Species = new List<FishSpeciesDef>
        {
            // Legal fish — Freshwater / Coastal / DeepSea identities (sell at Fish Market -> clean cash)
            new FishSpeciesDef("fish_mackerel", "Mackerel", FishingFishTier.Common, false, 40, 0.22f, 44f, 24000, 0.4f, 1.4f,
                freshwaterWeight: 26, coastalWeight: 36, deepSeaWeight: 24),
            new FishSpeciesDef("fish_trout", "Rainbow Trout", FishingFishTier.Common, false, 55, 0.28f, 42f, 24000, 0.6f, 2.8f,
                freshwaterWeight: 34, coastalWeight: 6, deepSeaWeight: 0),
            new FishSpeciesDef("fish_bass", "Largemouth Bass", FishingFishTier.Common, false, 75, 0.34f, 40f, 24000, 0.8f, 3.2f,
                freshwaterWeight: 30, coastalWeight: 18, deepSeaWeight: 12),
            new FishSpeciesDef("fish_catfish", "Channel Catfish", FishingFishTier.Uncommon, false, 125, 0.44f, 36f, 25000, 1.5f, 12.0f,
                freshwaterWeight: 24, coastalWeight: 4, deepSeaWeight: 0),
            new FishSpeciesDef("fish_snapper", "Red Snapper", FishingFishTier.Uncommon, false, 120, 0.46f, 35f, 25000, 1.0f, 5.5f,
                freshwaterWeight: 0, coastalWeight: 26, deepSeaWeight: 16),
            new FishSpeciesDef("fish_pike", "Northern Pike", FishingFishTier.Uncommon, false, 140, 0.48f, 34f, 25000, 2.0f, 10.5f,
                freshwaterWeight: 20, coastalWeight: 0, deepSeaWeight: 0),
            new FishSpeciesDef("fish_salmon", "Pacific Salmon", FishingFishTier.Uncommon, false, 145, 0.50f, 34f, 26000, 1.8f, 6.5f,
                freshwaterWeight: 14, coastalWeight: 16, deepSeaWeight: 18),
            new FishSpeciesDef("fish_crab", "King Crab", FishingFishTier.Uncommon, false, 155, 0.50f, 34f, 25000, 1.2f, 4.8f,
                freshwaterWeight: 0, coastalWeight: 22, deepSeaWeight: 10),
            new FishSpeciesDef("fish_mahimahi", "Mahi-Mahi", FishingFishTier.Uncommon, false, 200, 0.54f, 32f, 26000, 3.0f, 15.0f,
                freshwaterWeight: 0, coastalWeight: 10, deepSeaWeight: 28),
            new FishSpeciesDef("fish_carp", "Golden Carp", FishingFishTier.Rare, false, 230, 0.60f, 31f, 26000, 2.0f, 14.0f,
                freshwaterWeight: 10, coastalWeight: 0, deepSeaWeight: 0),
            new FishSpeciesDef("fish_octopus", "Pacific Octopus", FishingFishTier.Rare, false, 265, 0.64f, 30f, 27000, 2.5f, 11.0f,
                freshwaterWeight: 0, coastalWeight: 9, deepSeaWeight: 8),
            new FishSpeciesDef("fish_lobster", "Spiny Lobster", FishingFishTier.Rare, false, 275, 0.65f, 29f, 27000, 1.5f, 6.0f,
                freshwaterWeight: 0, coastalWeight: 10, deepSeaWeight: 6),
            new FishSpeciesDef("fish_tuna", "Bluefin Tuna", FishingFishTier.Rare, false, 325, 0.68f, 29f, 28000, 5.0f, 22.0f,
                freshwaterWeight: 2, coastalWeight: 5, deepSeaWeight: 12),
            new FishSpeciesDef("fish_swordfish", "Swordfish", FishingFishTier.Rare, false, 480, 0.74f, 27f, 28000, 18.0f, 95.0f,
                freshwaterWeight: 0, coastalWeight: 2, deepSeaWeight: 11),
            new FishSpeciesDef("fish_sturgeon", "Lake Sturgeon", FishingFishTier.Rare, false, 360, 0.76f, 26f, 28000, 14.0f, 68.0f,
                freshwaterWeight: 6, coastalWeight: 0, deepSeaWeight: 0),
            new FishSpeciesDef("fish_marlin", "Blue Marlin", FishingFishTier.Rare, false, 580, 0.80f, 25f, 29000, 35.0f, 160.0f,
                freshwaterWeight: 0, coastalWeight: 1, deepSeaWeight: 9),

            // Illegal / protected fish (sell at Black Market Fence -> dirty_money + police alert risk)
            new FishSpeciesDef("fish_stingray", "Protected Stingray", FishingFishTier.Illegal, true, 560, 0.78f, 26f, 28000, 4.5f, 15.0f,
                freshwaterWeight: 0, coastalWeight: 4, deepSeaWeight: 5),
            new FishSpeciesDef("fish_sea_turtle", "Protected Sea Turtle", FishingFishTier.Illegal, true, 680, 0.82f, 25f, 29000, 12.0f, 45.0f,
                freshwaterWeight: 0, coastalWeight: 3, deepSeaWeight: 4),
            new FishSpeciesDef("fish_tiger_shark", "Juvenile Tiger Shark", FishingFishTier.Illegal, true, 1150, 0.90f, 23f, 30000, 18.0f, 55.0f,
                freshwaterWeight: 0, coastalWeight: 2, deepSeaWeight: 4),
            new FishSpeciesDef("fish_hammerhead", "Hammerhead Shark", FishingFishTier.Illegal, true, 1550, 0.95f, 21f, 32000, 40.0f, 130.0f,
                freshwaterWeight: 0, coastalWeight: 0, deepSeaWeight: 2),

            // Mystery Loot / Sunken Junk & Treasure
            new FishSpeciesDef("fish_loot_boot", "Rusty Boot", FishingFishTier.Common, false, 15, 0.18f, 48f, 20000, 0.9f, 1.5f,
                freshwaterWeight: 5, coastalWeight: 4, deepSeaWeight: 2, isMysteryLoot: true),
            new FishSpeciesDef("fish_loot_bottle", "Message in a Bottle", FishingFishTier.Uncommon, false, 40, 0.25f, 44f, 22000, 0.4f, 0.6f,
                freshwaterWeight: 4, coastalWeight: 4, deepSeaWeight: 2, isMysteryLoot: true),
            new FishSpeciesDef("fish_loot_watch", "Waterlogged Watch", FishingFishTier.Rare, true, 340, 0.45f, 35f, 24000, 0.2f, 0.3f,
                freshwaterWeight: 0, coastalWeight: 2, deepSeaWeight: 2, isMysteryLoot: true),
            new FishSpeciesDef("fish_loot_pearl", "Black Pearl", FishingFishTier.Rare, false, 540, 0.56f, 32f, 26000, 0.05f, 0.12f,
                freshwaterWeight: 0, coastalWeight: 2, deepSeaWeight: 2, isMysteryLoot: true),
            new FishSpeciesDef("fish_loot_chest", "Sunken Chest", FishingFishTier.Illegal, true, 720, 0.64f, 29f, 27000, 6.0f, 12.0f,
                freshwaterWeight: 0, coastalWeight: 1, deepSeaWeight: 2, isMysteryLoot: true),
            new FishSpeciesDef("fish_loot_coin", "Sunken Gold Coin", FishingFishTier.Illegal, true, 920, 0.68f, 28f, 27000, 0.15f, 0.25f,
                freshwaterWeight: 0, coastalWeight: 1, deepSeaWeight: 2, isMysteryLoot: true),
            new FishSpeciesDef("fish_loot_case", "Smuggler's Waterproof Case", FishingFishTier.Illegal, true, 1100, 0.76f, 26f, 28000, 4.5f, 8.5f,
                freshwaterWeight: 0, coastalWeight: 0, deepSeaWeight: 2, isMysteryLoot: true)
        };

        public static readonly IReadOnlyList<FishingSpotDef> DefaultSpots = new List<FishingSpotDef>
        {
            new FishingSpotDef("del_perro_pier", "Del Perro Pier", FishingZoneKind.Coastal, -1850.5f, -1248.8f, 8.6f, 32f),
            new FishingSpotDef("vespucci_beach", "Vespucci Beach Shore", FishingZoneKind.Coastal, -1612.0f, -1128.0f, 1.6f, 35f),
            new FishingSpotDef("alamo_sea_south", "Alamo Sea Shore", FishingZoneKind.Freshwater, 1301.2f, 4226.4f, 33.9f, 38f),
            new FishingSpotDef("paleto_cove", "Paleto Cove Pier", FishingZoneKind.Coastal, -1594.5f, 5202.8f, 4.3f, 32f),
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
            return RollCatch(zone, rng, stats: null, env: null);
        }

        public static FishingCatchRoll RollCatch(
            FishingZoneKind zone,
            Random rng,
            FishingEffectiveStats? stats,
            FishingEnvironmentModifiers? env = null)
        {
            Random r = rng ?? EvoV.Core.SharedRng.Instance;
            FishingEnvironmentModifiers envMod = env ?? FishingEnvironmentModifiers.Neutral;
            float uncommonMult = stats.HasValue ? stats.Value.UncommonWeightMult : 1f;
            float rareMult = (stats.HasValue ? stats.Value.RareWeightMult : 1f) * envMod.RareWeightMult;
            float illegalMult = (stats.HasValue ? stats.Value.IllegalWeightMult : 1f) * envMod.IllegalWeightMult;
            float synergyWeightBonus = 0f;

            // Zone & time-of-day specialist bait synergies so every premium bait excels in its intended niche.
            if (stats.HasValue)
            {
                switch (stats.Value.Bait)
                {
                    case FishingBaitKind.SweetDough:
                        if (zone == FishingZoneKind.Freshwater)
                        {
                            rareMult *= 1.75f;
                            synergyWeightBonus += 0.08f;
                        }
                        break;
                    case FishingBaitKind.Shrimp:
                        if (zone == FishingZoneKind.Coastal)
                        {
                            rareMult *= 1.55f;
                            synergyWeightBonus += 0.05f;
                        }
                        break;
                    case FishingBaitKind.GlowJig:
                        if (zone == FishingZoneKind.DeepSea)
                        {
                            rareMult *= 1.60f;
                            synergyWeightBonus += 0.12f;
                        }
                        if (envMod.IsNight)
                        {
                            rareMult *= 1.35f;
                            synergyWeightBonus += 0.12f;
                        }
                        break;
                    case FishingBaitKind.ChumLure:
                        if (zone == FishingZoneKind.Coastal || zone == FishingZoneKind.DeepSea)
                        {
                            illegalMult *= 1.40f;
                            synergyWeightBonus += 0.05f;
                        }
                        break;
                }
            }

            // Deep-sea rod reach: short fiberglass rod (Lv.1) struggles to reach deep drop-offs.
            if (zone == FishingZoneKind.DeepSea && stats.HasValue)
            {
                if (stats.Value.RodLevel == 1)
                {
                    rareMult *= 0.75f;
                    illegalMult *= 0.75f;
                }
                else if (stats.Value.RodLevel == 2)
                {
                    rareMult *= 0.92f;
                    illegalMult *= 0.92f;
                }
            }

            float weightBias = EvoVMath.ClampFloat(
                (stats.HasValue ? stats.Value.WeightBias01 : 0f) + envMod.WeightBiasBonus + synergyWeightBonus,
                0f,
                0.75f);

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
                    else if (sp.Tier == FishingFishTier.Rare)
                    {
                        w *= rareMult;
                    }
                    else if (sp.Tier == FishingFishTier.Uncommon)
                    {
                        w *= uncommonMult;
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

            // Hook upgrade & storm weather bias weight roll toward upper trophy end of [MinWeightKg..MaxWeightKg].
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
    /// Pure-C# state machine managing the cast -> wait (with fake nibbles) -> bite reaction -> reel lifecycle.
    /// </summary>
    public sealed class FishingSessionState
    {
        public const long MinWaitMs = 4200;
        public const long MaxWaitMs = 8800;
        public const long DefaultBiteWindowMs = 1750;

        private readonly Random _rng;
        private long _nextNibbleAtRemainingMs;
        private int _nibblesRemaining;

        public FishingSessionState(Random rng = null)
        {
            _rng = rng ?? EvoV.Core.SharedRng.Instance;
        }

        public FishingPhase Phase { get; private set; } = FishingPhase.Idle;

        public FishingZoneKind Zone { get; private set; } = FishingZoneKind.Coastal;

        public FishingCatchRoll PendingCatch { get; private set; }

        public FishingEffectiveStats ActiveStats { get; private set; }

        public long WaitRemainingMs { get; private set; }

        public long BiteRemainingMs { get; private set; }

        public long BiteWindowTotalMs { get; private set; } = DefaultBiteWindowMs;

        public bool IsActive => Phase != FishingPhase.Idle;

        public static long BaseBiteWindowForTier(FishingFishTier tier)
        {
            switch (tier)
            {
                case FishingFishTier.Common: return 2300;
                case FishingFishTier.Uncommon: return 1900;
                case FishingFishTier.Rare: return 1600;
                default: return 1300; // Illegal
            }
        }

        public void BeginCast(
            FishingZoneKind zone,
            long? fixedWaitMs = null,
            long? fixedBiteWindowMs = null,
            FishingEffectiveStats? gearStats = null,
            FishingEnvironmentModifiers? env = null)
        {
            Zone = zone;
            ActiveStats = gearStats ?? FishingUpgradeCatalog.ComputeStats(null, FishingBaitKind.BasicWorm);
            FishingEnvironmentModifiers envMod = env ?? FishingEnvironmentModifiers.Neutral;
            PendingCatch = FishingLootTable.RollCatch(zone, _rng, ActiveStats, envMod);

            long rawWait = fixedWaitMs.HasValue && fixedWaitMs.Value > 0
                ? fixedWaitMs.Value
                : _rng.Next((int)MinWaitMs, (int)MaxWaitMs + 1);
            float rodDepthWaitMult = zone == FishingZoneKind.DeepSea
                ? (ActiveStats.RodLevel == 1 ? 1.20f : (ActiveStats.RodLevel == 2 ? 1.08f : 1.0f))
                : 1.0f;
            WaitRemainingMs = fixedWaitMs.HasValue
                ? rawWait
                : Math.Max(1800, (long)Math.Round(rawWait * ActiveStats.WaitTimeMult * envMod.WaitTimeMult * rodDepthWaitMult));

            long baseBite = PendingCatch?.Species != null
                ? BaseBiteWindowForTier(PendingCatch.Species.Tier)
                : DefaultBiteWindowMs;
            BiteWindowTotalMs = fixedBiteWindowMs.HasValue && fixedBiteWindowMs.Value > 200
                ? fixedBiteWindowMs.Value
                : baseBite + ActiveStats.BiteWindowBonusMs;
            BiteRemainingMs = BiteWindowTotalMs;

            // Schedule 1-2 fake nibbles during longer waits so players must wait for the real strike.
            // Bobber Lv.5 (Black-Ops Pulse) filters out 1 fake nibble.
            if (!fixedWaitMs.HasValue && WaitRemainingMs >= 3200)
            {
                int rawNibbles = WaitRemainingMs >= 5200 ? _rng.Next(1, 3) : 1;
                _nibblesRemaining = Math.Max(0, rawNibbles - ActiveStats.FakeNibbleReduction);
                _nextNibbleAtRemainingMs = _nibblesRemaining > 0
                    ? (long)(WaitRemainingMs * (0.45 + _rng.NextDouble() * 0.25))
                    : 0;
            }
            else
            {
                _nibblesRemaining = 0;
                _nextNibbleAtRemainingMs = 0;
            }

            Phase = FishingPhase.CastingWaiting;
        }

        /// <summary>
        /// Advances waiting/bite timers. Returns true on the exact tick a bite begins or expires.
        /// </summary>
        public bool Step(long dtMs, out bool biteJustStarted, out bool biteExpired)
        {
            return Step(dtMs, out biteJustStarted, out biteExpired, out _);
        }

        public bool Step(long dtMs, out bool biteJustStarted, out bool biteExpired, out bool nibbleJustHappened)
        {
            biteJustStarted = false;
            biteExpired = false;
            nibbleJustHappened = false;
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
                    _nibblesRemaining = 0;
                    biteJustStarted = true;
                    return true;
                }

                if (_nibblesRemaining > 0 && WaitRemainingMs <= _nextNibbleAtRemainingMs)
                {
                    nibbleJustHappened = true;
                    _nibblesRemaining--;
                    _nextNibbleAtRemainingMs = _nibblesRemaining > 0
                        ? Math.Max(900, (long)(WaitRemainingMs * 0.45))
                        : 0;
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

        /// <summary>
        /// Player struck too early during <see cref="FishingPhase.CastingWaiting"/> (e.g. fooled by a nibble).
        /// Spooks the fish and resets the session.
        /// </summary>
        public bool TryPrematureHook()
        {
            if (Phase != FishingPhase.CastingWaiting)
            {
                return false;
            }

            Reset();
            return true;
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
            _nibblesRemaining = 0;
            _nextNibbleAtRemainingMs = 0;
        }
    }

    public static class FishingSaleCalculator
    {
        public static int GetTrophyUnitBonus(FishSpeciesDef species)
        {
            if (species == null || species.IsMysteryLoot)
            {
                return 0;
            }

            return (int)Math.Round(species.SellPrice * FishingCatchRoll.TrophySellBonusFraction);
        }

        public static void PreviewSale(
            InventoryData inventory,
            FishingBuyerKind buyerKind,
            out int fishCount,
            out int totalPayout,
            FishingPersistenceData stats = null)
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
                    int trophies = stats != null ? Math.Min(qty, stats.GetTrophyCount(sp.ItemName)) : 0;
                    totalPayout += qty * sp.SellPrice + trophies * GetTrophyUnitBonus(sp);
                }
            }
        }

        public static FishingSaleResult ExecuteSale(
            InventoryData inventory,
            FishingBuyerKind buyerKind,
            FishingPersistenceData stats = null)
        {
            if (inventory == null)
            {
                return new FishingSaleResult(false, 0, 0, buyerKind == FishingBuyerKind.IllegalFence, "Inventory tidak tersedia.");
            }

            bool wantIllegal = buyerKind == FishingBuyerKind.IllegalFence;
            int totalSold = 0;
            int totalPayout = 0;
            int totalTrophiesSold = 0;
            var soldEntries = new List<FishingSoldSpeciesEntry>();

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
                    int trophies = stats != null ? stats.ConsumeTrophies(sp.ItemName, qty) : 0;
                    soldEntries.Add(new FishingSoldSpeciesEntry(sp.ItemName, qty, trophies));
                    totalSold += qty;
                    totalTrophiesSold += trophies;
                    totalPayout += qty * sp.SellPrice + trophies * GetTrophyUnitBonus(sp);
                }
            }

            if (totalSold <= 0 || totalPayout <= 0)
            {
                string emptyMsg = wantIllegal
                    ? "Kamu tidak membawa tangkapan ilegal untuk dijual."
                    : "Kamu tidak membawa tangkapan legal untuk dijual.";
                return new FishingSaleResult(false, 0, 0, wantIllegal, emptyMsg);
            }

            string currencyLabel = wantIllegal ? "Dirty Money" : "Cash";
            string trophyNote = totalTrophiesSold > 0 ? $" (termasuk {totalTrophiesSold} Trophy)" : string.Empty;
            string msg = $"Terjual {totalSold} tangkapan{trophyNote} (+${totalPayout:N0} {currencyLabel}).";
            return new FishingSaleResult(true, totalSold, totalPayout, wantIllegal, msg, soldEntries);
        }
    }

    [DataContract]
    public sealed class FishSpeciesRecord
    {
        [DataMember]
        public string ItemName { get; set; } = string.Empty;

        [DataMember]
        public float BestWeightKg { get; set; }

        [DataMember]
        public int TrophyCount { get; set; }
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

        [DataMember]
        public List<FishSpeciesRecord> SpeciesRecords { get; set; } = new List<FishSpeciesRecord>();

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
            if (SpeciesRecords == null)
            {
                SpeciesRecords = new List<FishSpeciesRecord>();
            }
        }

        public float GetBestWeightKg(string itemName)
        {
            FishSpeciesRecord rec = FindRecord(itemName);
            return rec != null ? rec.BestWeightKg : 0f;
        }

        public int GetTrophyCount(string itemName)
        {
            FishSpeciesRecord rec = FindRecord(itemName);
            return rec != null ? Math.Max(0, rec.TrophyCount) : 0;
        }

        public int ConsumeTrophies(string itemName, int maxCount)
        {
            if (maxCount <= 0)
            {
                return 0;
            }

            FishSpeciesRecord rec = FindRecord(itemName);
            if (rec == null || rec.TrophyCount <= 0)
            {
                return 0;
            }

            int used = Math.Min(rec.TrophyCount, maxCount);
            rec.TrophyCount -= used;
            return used;
        }

        public void RestoreTrophies(string itemName, int count)
        {
            if (count <= 0 || string.IsNullOrWhiteSpace(itemName))
            {
                return;
            }

            FishSpeciesRecord rec = GetOrCreateRecord(itemName);
            rec.TrophyCount = Math.Max(0, rec.TrophyCount) + count;
        }

        public void RecordCatch(FishingCatchRoll roll)
        {
            RecordCatch(roll, out _);
        }

        public void RecordCatch(FishingCatchRoll roll, out bool isNewPersonalBest)
        {
            isNewPersonalBest = false;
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

            if (!roll.Species.IsMysteryLoot)
            {
                FishSpeciesRecord rec = GetOrCreateRecord(roll.Species.ItemName);
                if (roll.WeightKg > rec.BestWeightKg)
                {
                    isNewPersonalBest = rec.BestWeightKg > 0f || roll.IsTrophy;
                    rec.BestWeightKg = roll.WeightKg;
                }

                if (roll.IsTrophy)
                {
                    rec.TrophyCount++;
                }
            }
        }

        private FishSpeciesRecord FindRecord(string itemName)
        {
            if (SpeciesRecords == null || string.IsNullOrWhiteSpace(itemName))
            {
                return null;
            }

            for (int i = 0; i < SpeciesRecords.Count; i++)
            {
                if (string.Equals(SpeciesRecords[i].ItemName, itemName, StringComparison.OrdinalIgnoreCase))
                {
                    return SpeciesRecords[i];
                }
            }

            return null;
        }

        private FishSpeciesRecord GetOrCreateRecord(string itemName)
        {
            if (SpeciesRecords == null)
            {
                SpeciesRecords = new List<FishSpeciesRecord>();
            }

            FishSpeciesRecord existing = FindRecord(itemName);
            if (existing != null)
            {
                return existing;
            }

            var created = new FishSpeciesRecord { ItemName = itemName };
            SpeciesRecords.Add(created);
            return created;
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
