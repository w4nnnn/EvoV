using System;
using EvoV.Core;
using EvoV.Inventory;
using EvoV.Minigames;

namespace EvoV.Fishing
{
    public enum FishingUpgradeKind
    {
        Rod = 0,
        Line = 1,
        Hook = 2,
        Bobber = 3
    }

    public enum FishingBaitKind
    {
        BasicWorm = 0,
        Shrimp = 1,
        ChumLure = 2
    }

    /// <summary>
    /// Computed effective modifiers for one cast, combining persistent Rod, Line, Hook, and Bobber
    /// upgrade levels (1..3) with the active consumable Bait.
    /// </summary>
    public readonly struct FishingEffectiveStats
    {
        public FishingEffectiveStats(
            int rodLevel,
            int lineLevel,
            int hookLevel,
            int bobberLevel,
            FishingBaitKind bait,
            float zoneWidthBonusDeg,
            float progressGainMult,
            float progressLossMult,
            float tensionGainMult,
            float tensionCoolMult,
            float zoneSpeedMult,
            long biteWindowBonusMs,
            float weightBias01,
            bool hasBitePreview,
            float waitTimeMult,
            float rareWeightMult,
            float illegalWeightMult)
        {
            RodLevel = rodLevel;
            LineLevel = lineLevel;
            HookLevel = hookLevel;
            BobberLevel = bobberLevel;
            Bait = bait;
            ZoneWidthBonusDeg = zoneWidthBonusDeg;
            ProgressGainMult = progressGainMult;
            ProgressLossMult = progressLossMult;
            TensionGainMult = tensionGainMult;
            TensionCoolMult = tensionCoolMult;
            ZoneSpeedMult = zoneSpeedMult;
            BiteWindowBonusMs = biteWindowBonusMs;
            WeightBias01 = weightBias01;
            HasBitePreview = hasBitePreview;
            WaitTimeMult = waitTimeMult;
            RareWeightMult = rareWeightMult;
            IllegalWeightMult = illegalWeightMult;
        }

        public int RodLevel { get; }
        public int LineLevel { get; }
        public int HookLevel { get; }
        public int BobberLevel { get; }
        public FishingBaitKind Bait { get; }

        public float ZoneWidthBonusDeg { get; }
        public float ProgressGainMult { get; }
        public float ProgressLossMult { get; }
        public float TensionGainMult { get; }
        public float TensionCoolMult { get; }
        public float ZoneSpeedMult { get; }
        public long BiteWindowBonusMs { get; }
        public float WeightBias01 { get; }
        public bool HasBitePreview { get; }
        public float WaitTimeMult { get; }
        public float RareWeightMult { get; }
        public float IllegalWeightMult { get; }

        public TensionRingModifiers ToTensionRingModifiers()
        {
            return new TensionRingModifiers(
                progressGainMult: ProgressGainMult,
                progressLossMult: ProgressLossMult,
                tensionGainMult: TensionGainMult,
                tensionCoolMult: TensionCoolMult,
                zoneSpeedMult: ZoneSpeedMult);
        }

        public string FormatCompactRigSummary()
        {
            return $"Rod {RodLevel} • Line {LineLevel} • Hook {HookLevel} • Bobber {BobberLevel} • Umpan: {FishingUpgradeCatalog.BaitLabel(Bait)}";
        }
    }

    public static class FishingUpgradeCatalog
    {
        public const int MinLevel = 1;
        public const int MaxLevel = 3;

        public const string ItemBaitWorm = "fishing_bait";
        public const string ItemBaitShrimp = "fishing_bait_shrimp";
        public const string ItemBaitChum = "fishing_bait_chum";

        public const int PriceBaitWormPack5 = 75;
        public const int PriceBaitShrimpPack5 = 200;
        public const int PriceBaitChumPack5 = 425;

        public static int ClampLevel(int level)
        {
            if (level < MinLevel) return MinLevel;
            if (level > MaxLevel) return MaxLevel;
            return level;
        }

        public static string BaitItemName(FishingBaitKind bait)
        {
            switch (bait)
            {
                case FishingBaitKind.Shrimp: return ItemBaitShrimp;
                case FishingBaitKind.ChumLure: return ItemBaitChum;
                default: return ItemBaitWorm;
            }
        }

        public static string BaitLabel(FishingBaitKind bait)
        {
            switch (bait)
            {
                case FishingBaitKind.Shrimp: return "Shrimp Bait";
                case FishingBaitKind.ChumLure: return "Chum Lure";
                default: return "Basic Worm";
            }
        }

        /// <summary>
        /// Picks the highest-tier bait available in <paramref name="inventory"/> (Chum &gt; Shrimp &gt; Basic Worm).
        /// </summary>
        public static bool TrySelectBestBait(InventoryData inventory, out FishingBaitKind bait)
        {
            bait = FishingBaitKind.BasicWorm;
            if (inventory == null)
            {
                return false;
            }

            if (inventory.GetTotalAmount(ItemBaitChum) > 0)
            {
                bait = FishingBaitKind.ChumLure;
                return true;
            }

            if (inventory.GetTotalAmount(ItemBaitShrimp) > 0)
            {
                bait = FishingBaitKind.Shrimp;
                return true;
            }

            if (inventory.GetTotalAmount(ItemBaitWorm) > 0)
            {
                bait = FishingBaitKind.BasicWorm;
                return true;
            }

            return false;
        }

        public static string UpgradeDisplayName(FishingUpgradeKind kind)
        {
            switch (kind)
            {
                case FishingUpgradeKind.Rod: return "Pancingan (Rod)";
                case FishingUpgradeKind.Line: return "Benang (Line)";
                case FishingUpgradeKind.Hook: return "Kail (Hook)";
                default: return "Pelampung (Bobber)";
            }
        }

        public static string TierName(FishingUpgradeKind kind, int level)
        {
            int lv = ClampLevel(level);
            switch (kind)
            {
                case FishingUpgradeKind.Rod:
                    return lv == 1 ? "Fiberglass Rod" : (lv == 2 ? "Carbon Sport Rod" : "Deep-Sea Pro Rod");
                case FishingUpgradeKind.Line:
                    return lv == 1 ? "Nylon Line" : (lv == 2 ? "Fluorocarbon Line" : "Braided PE Line");
                case FishingUpgradeKind.Hook:
                    return lv == 1 ? "Standard Hook" : (lv == 2 ? "Barbed Steel Hook" : "Trophy Circle Hook");
                default:
                    return lv == 1 ? "Cork Bobber" : (lv == 2 ? "Weighted Drift Bobber" : "LED Sonar Bobber");
            }
        }

        public static string TierBonusDescription(FishingUpgradeKind kind, int targetLevel)
        {
            int lv = ClampLevel(targetLevel);
            switch (kind)
            {
                case FishingUpgradeKind.Rod:
                    return lv == 2 ? "Zona +6°, progres tarik +15%" : "Zona +12°, progres tarik +28%";
                case FishingUpgradeKind.Line:
                    return lv == 2 ? "Tensi -20%, pendinginan +15%" : "Tensi -38%, pendinginan +30%";
                case FishingUpgradeKind.Hook:
                    return lv == 2 ? "Slip -25%, ikan lebih berat" : "Slip -45%, peluang trophy tinggi";
                default:
                    return lv == 2 ? "Bite +0.5s, gerak ikan -12%" : "Bite +0.9s, gerak -22%, sinyal sonar Rare/Ilegal";
            }
        }

        /// <summary>
        /// Cost to upgrade from <paramref name="currentLevel"/> to <c>currentLevel + 1</c>.
        /// Returns 0 if already at <see cref="MaxLevel"/>.
        /// </summary>
        public static int GetUpgradeCost(FishingUpgradeKind kind, int currentLevel)
        {
            int lv = ClampLevel(currentLevel);
            if (lv >= MaxLevel)
            {
                return 0;
            }

            bool toLv2 = lv == 1;
            switch (kind)
            {
                case FishingUpgradeKind.Rod: return toLv2 ? 650 : 1800;
                case FishingUpgradeKind.Line: return toLv2 ? 500 : 1450;
                case FishingUpgradeKind.Hook: return toLv2 ? 450 : 1300;
                default: return toLv2 ? 550 : 1600;
            }
        }

        public static FishingEffectiveStats ComputeStats(FishingPersistenceData stats, FishingBaitKind bait)
        {
            int rod = ClampLevel(stats?.RodLevel ?? 1);
            int line = ClampLevel(stats?.LineLevel ?? 1);
            int hook = ClampLevel(stats?.HookLevel ?? 1);
            int bobber = ClampLevel(stats?.BobberLevel ?? 1);

            float zoneBonus = rod == 1 ? 0f : (rod == 2 ? 6f : 12f);
            float progressGain = rod == 1 ? 1.0f : (rod == 2 ? 1.15f : 1.28f);

            float tensionGain = line == 1 ? 1.0f : (line == 2 ? 0.80f : 0.62f);
            float tensionCool = line == 1 ? 1.0f : (line == 2 ? 1.15f : 1.30f);

            float progressLoss = hook == 1 ? 1.0f : (hook == 2 ? 0.75f : 0.55f);
            float weightBias = hook == 1 ? 0.0f : (hook == 2 ? 0.25f : 0.50f);

            long biteBonus = bobber == 1 ? 0 : (bobber == 2 ? 500 : 900);
            float zoneSpeed = bobber == 1 ? 1.0f : (bobber == 2 ? 0.88f : 0.78f);
            bool bitePreview = bobber >= 3;

            float waitMult;
            float rareMult;
            float illegalMult;
            switch (bait)
            {
                case FishingBaitKind.Shrimp:
                    waitMult = 0.80f;
                    rareMult = 1.65f;
                    illegalMult = 1.15f;
                    break;
                case FishingBaitKind.ChumLure:
                    waitMult = 0.72f;
                    rareMult = 1.35f;
                    illegalMult = 2.60f;
                    break;
                default:
                    waitMult = 1.0f;
                    rareMult = 1.0f;
                    illegalMult = 1.0f;
                    break;
            }

            return new FishingEffectiveStats(
                rod,
                line,
                hook,
                bobber,
                bait,
                zoneBonus,
                progressGain,
                progressLoss,
                tensionGain,
                tensionCool,
                zoneSpeed,
                biteBonus,
                weightBias,
                bitePreview,
                waitMult,
                rareMult,
                illegalMult);
        }
    }
}
