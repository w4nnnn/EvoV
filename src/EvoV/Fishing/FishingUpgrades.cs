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
        SweetDough = 1,
        Shrimp = 2,
        GlowJig = 3,
        ChumLure = 4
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
            float illegalWeightMult,
            float uncommonWeightMult = 1f,
            float thrashTensionMult = 1f,
            bool hasTrophyPreview = false,
            int fakeNibbleReduction = 0)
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
            UncommonWeightMult = uncommonWeightMult;
            RareWeightMult = rareWeightMult;
            IllegalWeightMult = illegalWeightMult;
            ThrashTensionMult = thrashTensionMult;
            HasTrophyPreview = hasTrophyPreview;
            FakeNibbleReduction = fakeNibbleReduction;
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
        public float UncommonWeightMult { get; }
        public float RareWeightMult { get; }
        public float IllegalWeightMult { get; }
        public float ThrashTensionMult { get; }
        public bool HasTrophyPreview { get; }
        public int FakeNibbleReduction { get; }

        public TensionRingModifiers ToTensionRingModifiers()
        {
            return new TensionRingModifiers(
                progressGainMult: ProgressGainMult,
                progressLossMult: ProgressLossMult,
                tensionGainMult: TensionGainMult,
                tensionCoolMult: TensionCoolMult,
                zoneSpeedMult: ZoneSpeedMult,
                thrashTensionMult: ThrashTensionMult);
        }

        public string FormatCompactRigSummary()
        {
            return $"Rod {RodLevel} • Line {LineLevel} • Hook {HookLevel} • Bobber {BobberLevel} • Umpan: {FishingUpgradeCatalog.BaitLabel(Bait)}";
        }
    }

    public static class FishingUpgradeCatalog
    {
        public const int MinLevel = 1;
        public const int MaxLegalLevel = 3;
        public const int MaxLevel = 5;

        public static int GetMaxLevelForShop(bool isIllegalFence)
        {
            return isIllegalFence ? MaxLevel : MaxLegalLevel;
        }

        /// <summary>
        /// Upgrades beyond <see cref="MaxLegalLevel"/> (Lv.4 and Lv.5) are contraband and strictly require Dirty Money.
        /// </summary>
        public static bool RequiresDirtyMoneyForUpgrade(int currentLevel)
        {
            return ClampLevel(currentLevel) + 1 > MaxLegalLevel;
        }

        /// <summary>
        /// Contraband bait (<see cref="ItemBaitChum"/>) can only be purchased using Dirty Money.
        /// </summary>
        public static bool RequiresDirtyMoneyForBait(string itemName)
        {
            return string.Equals(itemName, ItemBaitChum, StringComparison.OrdinalIgnoreCase);
        }

        public const string ItemBaitWorm = "fishing_bait";
        public const string ItemBaitDough = "fishing_bait_dough";
        public const string ItemBaitShrimp = "fishing_bait_shrimp";
        public const string ItemBaitGlow = "fishing_bait_glow";
        public const string ItemBaitChum = "fishing_bait_chum";

        public const int PriceBaitWormPack5 = 75;
        public const int PriceBaitDoughPack5 = 125;
        public const int PriceBaitShrimpPack5 = 200;
        public const int PriceBaitGlowPack5 = 300;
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
                case FishingBaitKind.SweetDough: return ItemBaitDough;
                case FishingBaitKind.Shrimp: return ItemBaitShrimp;
                case FishingBaitKind.GlowJig: return ItemBaitGlow;
                case FishingBaitKind.ChumLure: return ItemBaitChum;
                default: return ItemBaitWorm;
            }
        }

        public static string BaitLabel(FishingBaitKind bait)
        {
            switch (bait)
            {
                case FishingBaitKind.SweetDough: return "Sweet Dough";
                case FishingBaitKind.Shrimp: return "Shrimp Bait";
                case FishingBaitKind.GlowJig: return "Glow Jig";
                case FishingBaitKind.ChumLure: return "Chum Lure";
                default: return "Basic Worm";
            }
        }

        /// <summary>
        /// Picks the highest-tier bait available in <paramref name="inventory"/> (Chum &gt; Glow &gt; Shrimp &gt; Dough &gt; Basic Worm).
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

            if (inventory.GetTotalAmount(ItemBaitGlow) > 0)
            {
                bait = FishingBaitKind.GlowJig;
                return true;
            }

            if (inventory.GetTotalAmount(ItemBaitShrimp) > 0)
            {
                bait = FishingBaitKind.Shrimp;
                return true;
            }

            if (inventory.GetTotalAmount(ItemBaitDough) > 0)
            {
                bait = FishingBaitKind.SweetDough;
                return true;
            }

            if (inventory.GetTotalAmount(ItemBaitWorm) > 0)
            {
                bait = FishingBaitKind.BasicWorm;
                return true;
            }

            return false;
        }

        public static bool TryParseBaitItem(string itemName, out FishingBaitKind bait)
        {
            if (string.Equals(itemName, ItemBaitWorm, StringComparison.OrdinalIgnoreCase))
            {
                bait = FishingBaitKind.BasicWorm;
                return true;
            }

            if (string.Equals(itemName, ItemBaitDough, StringComparison.OrdinalIgnoreCase))
            {
                bait = FishingBaitKind.SweetDough;
                return true;
            }

            if (string.Equals(itemName, ItemBaitShrimp, StringComparison.OrdinalIgnoreCase))
            {
                bait = FishingBaitKind.Shrimp;
                return true;
            }

            if (string.Equals(itemName, ItemBaitGlow, StringComparison.OrdinalIgnoreCase))
            {
                bait = FishingBaitKind.GlowJig;
                return true;
            }

            if (string.Equals(itemName, ItemBaitChum, StringComparison.OrdinalIgnoreCase))
            {
                bait = FishingBaitKind.ChumLure;
                return true;
            }

            bait = FishingBaitKind.BasicWorm;
            return false;
        }

        /// <summary>
        /// Resolves the player's manually selected bait if still owned; otherwise falls back to the
        /// cheapest owned bait (Worm -&gt; Dough -&gt; Shrimp -&gt; Glow -&gt; Chum) so expensive baits are never burned unintentionally.
        /// </summary>
        public static bool TryResolveSelectedBait(InventoryData inventory, FishingBaitKind? preferred, out FishingBaitKind bait)
        {
            bait = FishingBaitKind.BasicWorm;
            if (inventory == null)
            {
                return false;
            }

            if (preferred.HasValue && inventory.GetTotalAmount(BaitItemName(preferred.Value)) > 0)
            {
                bait = preferred.Value;
                return true;
            }

            FishingBaitKind[] cheapestFirst =
            {
                FishingBaitKind.BasicWorm,
                FishingBaitKind.SweetDough,
                FishingBaitKind.Shrimp,
                FishingBaitKind.GlowJig,
                FishingBaitKind.ChumLure
            };
            for (int i = 0; i < cheapestFirst.Length; i++)
            {
                if (inventory.GetTotalAmount(BaitItemName(cheapestFirst[i])) > 0)
                {
                    bait = cheapestFirst[i];
                    return true;
                }
            }

            return false;
        }

        public static bool TryCycleOwnedBait(InventoryData inventory, FishingBaitKind current, out FishingBaitKind next)
        {
            next = current;
            if (inventory == null)
            {
                return false;
            }

            FishingBaitKind[] order =
            {
                FishingBaitKind.BasicWorm,
                FishingBaitKind.SweetDough,
                FishingBaitKind.Shrimp,
                FishingBaitKind.GlowJig,
                FishingBaitKind.ChumLure
            };
            int startIdx = (int)current;
            for (int step = 1; step <= order.Length; step++)
            {
                FishingBaitKind candidate = order[(startIdx + step) % order.Length];
                if (inventory.GetTotalAmount(BaitItemName(candidate)) > 0)
                {
                    next = candidate;
                    return next != current;
                }
            }

            return false;
        }

        public static int CountOwnedBaitTypes(InventoryData inventory)
        {
            if (inventory == null)
            {
                return 0;
            }

            int count = 0;
            if (inventory.GetTotalAmount(ItemBaitWorm) > 0) count++;
            if (inventory.GetTotalAmount(ItemBaitDough) > 0) count++;
            if (inventory.GetTotalAmount(ItemBaitShrimp) > 0) count++;
            if (inventory.GetTotalAmount(ItemBaitGlow) > 0) count++;
            if (inventory.GetTotalAmount(ItemBaitChum) > 0) count++;
            return count;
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
                    switch (lv)
                    {
                        case 1: return "Fiberglass Rod";
                        case 2: return "Carbon Sport Rod";
                        case 3: return "Deep-Sea Pro Rod";
                        case 4: return "Smuggler Carbon-Ti";
                        default: return "Apex Harpoon-Flex";
                    }
                case FishingUpgradeKind.Line:
                    switch (lv)
                    {
                        case 1: return "Nylon Line";
                        case 2: return "Fluorocarbon Line";
                        case 3: return "Braided PE Line";
                        case 4: return "Steel-Core Braid";
                        default: return "Kevlar Wire Line";
                    }
                case FishingUpgradeKind.Hook:
                    switch (lv)
                    {
                        case 1: return "Standard Hook";
                        case 2: return "Barbed Steel Hook";
                        case 3: return "Trophy Circle Hook";
                        case 4: return "Contraband Treble";
                        default: return "Apex Predator Gaff";
                    }
                default:
                    switch (lv)
                    {
                        case 1: return "Cork Bobber";
                        case 2: return "Weighted Drift Bobber";
                        case 3: return "LED Sonar Bobber";
                        case 4: return "Stealth Hydro-Sonar";
                        default: return "Black-Ops Pulse Buoy";
                    }
            }
        }

        public static string TierBonusDescription(FishingUpgradeKind kind, int targetLevel)
        {
            int lv = ClampLevel(targetLevel);
            switch (kind)
            {
                case FishingUpgradeKind.Rod:
                    switch (lv)
                    {
                        case 2: return "Zona +4°, progres +10%, siap Pesisir";
                        case 3: return "Zona +8°, progres +18%, siap Laut Dalam";
                        case 4: return "Zona +11°, progres +24%, redam Thrash -15%";
                        default: return "Zona +14°, progres +30%, redam Thrash -25%, Rare/Ilegal +10%";
                    }
                case FishingUpgradeKind.Line:
                    switch (lv)
                    {
                        case 2: return "Batas 35kg, tensi -14%, pendinginan +10%";
                        case 3: return "Batas 75kg, tensi -26%, pendinginan +20%";
                        case 4: return "Batas 120kg, tensi -34%, pendinginan +25%";
                        default: return "Tanpa batas berat, tensi -40%, pendinginan +35%";
                    }
                case FishingUpgradeKind.Hook:
                    switch (lv)
                    {
                        case 2: return "Slip -18%, ikan lebih berat";
                        case 3: return "Slip -32%, peluang trophy tinggi";
                        case 4: return "Slip -42%, bias berat +40% (trophy lebih sering)";
                        default: return "Slip -50%, bias berat +50%, peluang Predator/Harta +12%";
                    }
                default:
                    switch (lv)
                    {
                        case 2: return "Bite +0.35s, gerak ikan -8%";
                        case 3: return "Bite +0.65s, gerak -15%, sinyal sonar Rare/Ilegal";
                        case 4: return "Bite +0.85s, gerak -20%, tunggu -10%, sinyal Trophy";
                        default: return "Bite +1.0s, gerak -24%, tunggu -15%, kurangi 1 nibble palsu";
                    }
            }
        }

        /// <summary>
        /// Maximum safe fish weight (kg) before the line enters Overload during reeling.
        /// Returns 0 for unlimited capacity (Kevlar Wire Line Lv.5).
        /// </summary>
        public static float GetLineMaxWeightKg(int lineLevel)
        {
            int lv = ClampLevel(lineLevel);
            switch (lv)
            {
                case 1: return 15f;
                case 2: return 35f;
                case 3: return 75f;
                case 4: return 120f;
                default: return 0f;
            }
        }

        public static int GetRecommendedGearLevel(FishingZoneKind zone)
        {
            switch (zone)
            {
                case FishingZoneKind.DeepSea: return 3;
                case FishingZoneKind.Coastal: return 2;
                default: return 1;
            }
        }

        public static string FormatZoneGearWarning(FishingZoneKind zone, FishingPersistenceData stats)
        {
            int rec = GetRecommendedGearLevel(zone);
            if (rec <= 1)
            {
                return string.Empty;
            }

            int rod = ClampLevel(stats?.RodLevel ?? 1);
            int line = ClampLevel(stats?.LineLevel ?? 1);
            if (rod >= rec && line >= rec)
            {
                return string.Empty;
            }

            return zone == FishingZoneKind.DeepSea
                ? "Arus Deras • Disarankan Rod/Line Lv.3"
                : "Arus Pesisir • Disarankan Rod/Line Lv.2";
        }

        /// <summary>
        /// Computes full Tension Ring modifiers for a catch, layering gear stats, Trophy scaling,
        /// zone current difficulty (when Rod/Bobber is underleveled), and Line Weight Rating overload.
        /// </summary>
        public static TensionRingModifiers ComputeReelProfile(
            FishingEffectiveStats gear,
            FishingZoneKind zone,
            FishingCatchRoll catchRoll,
            out float effectiveDifficulty01,
            out float effectiveZoneWidthDeg,
            out bool isLineOverloaded,
            out bool isUnderleveledZone)
        {
            isLineOverloaded = false;
            isUnderleveledZone = false;

            float baseDiff = catchRoll?.Species?.Difficulty01 ?? 0.4f;
            float baseWidth = catchRoll?.Species?.ZoneWidthDeg ?? TensionRingMinigameState.DefaultZoneWidthDeg;
            effectiveDifficulty01 = baseDiff;
            effectiveZoneWidthDeg = baseWidth + gear.ZoneWidthBonusDeg;

            float progressGain = gear.ProgressGainMult;
            float progressLoss = gear.ProgressLossMult;
            float tensionGain = gear.TensionGainMult;
            float tensionCool = gear.TensionCoolMult;
            float zoneSpeed = gear.ZoneSpeedMult;

            // 1. Trophy fish pull harder: narrower sweet-spot, higher tension buildup, faster darts.
            if (catchRoll != null && catchRoll.IsTrophy)
            {
                effectiveZoneWidthDeg -= 4f;
                tensionGain *= 1.18f;
                zoneSpeed *= 1.12f;
            }

            // 2. Zone current difficulty: Coastal prefers Lv.2+, DeepSea prefers Lv.3.
            if (zone == FishingZoneKind.Coastal)
            {
                if (gear.RodLevel < 2)
                {
                    isUnderleveledZone = true;
                    zoneSpeed *= 1.12f;
                    progressGain *= 0.90f;
                    tensionGain *= 1.08f;
                    effectiveDifficulty01 += 0.03f;
                }
                else if (gear.BobberLevel < 2)
                {
                    zoneSpeed *= 1.06f;
                }
            }
            else if (zone == FishingZoneKind.DeepSea)
            {
                int rodGap = Math.Max(0, 3 - gear.RodLevel);
                if (rodGap >= 2)
                {
                    isUnderleveledZone = true;
                    zoneSpeed *= 1.24f;
                    progressGain *= 0.78f;
                    tensionGain *= 1.16f;
                    effectiveDifficulty01 += 0.08f;
                }
                else if (rodGap == 1)
                {
                    isUnderleveledZone = true;
                    zoneSpeed *= 1.12f;
                    progressGain *= 0.90f;
                    tensionGain *= 1.07f;
                    effectiveDifficulty01 += 0.04f;
                }
            }

            // 3. Line Weight Rating overload (Nylon 15kg / Fluorocarbon 45kg / Braided PE unlimited).
            float maxLineKg = GetLineMaxWeightKg(gear.LineLevel);
            if (maxLineKg > 0f && catchRoll != null && catchRoll.WeightKg > maxLineKg)
            {
                isLineOverloaded = true;
                float excessRatio = (catchRoll.WeightKg - maxLineKg) / maxLineKg;
                float severity01 = EvoVMath.ClampFloat(excessRatio / 1.5f, 0.20f, 1.0f);

                tensionGain *= 1.45f + 0.45f * severity01;
                tensionCool *= 1f - 0.30f * severity01;
                progressGain *= 1f - 0.35f * severity01;
                effectiveZoneWidthDeg -= 2f * severity01;
                effectiveDifficulty01 += 0.05f * severity01;
            }

            effectiveDifficulty01 = EvoVMath.ClampFloat(effectiveDifficulty01, 0.05f, 1.0f);
            effectiveZoneWidthDeg = EvoVMath.ClampFloat(
                effectiveZoneWidthDeg,
                TensionRingMinigameState.MinZoneWidthDeg,
                TensionRingMinigameState.MaxZoneWidthDeg);

            return new TensionRingModifiers(
                progressGainMult: progressGain,
                progressLossMult: progressLoss,
                tensionGainMult: tensionGain,
                tensionCoolMult: tensionCool,
                zoneSpeedMult: zoneSpeed,
                thrashTensionMult: gear.ThrashTensionMult);
        }

        /// <summary>
        /// Cost to upgrade from <paramref name="currentLevel"/> to <c>currentLevel + 1</c>.
        /// Returns 0 if already at <see cref="MaxLevel"/>.
        /// Lv.1-&gt;3 are Cash upgrades at Legal Fish Market; Lv.3-&gt;5 are Dirty Money upgrades at Illegal Fence.
        /// </summary>
        public static int GetUpgradeCost(FishingUpgradeKind kind, int currentLevel)
        {
            int lv = ClampLevel(currentLevel);
            if (lv >= MaxLevel)
            {
                return 0;
            }

            switch (kind)
            {
                case FishingUpgradeKind.Rod:
                    return lv == 1 ? 650 : (lv == 2 ? 1800 : (lv == 3 ? 3800 : 7500));
                case FishingUpgradeKind.Line:
                    return lv == 1 ? 500 : (lv == 2 ? 1450 : (lv == 3 ? 3200 : 6400));
                case FishingUpgradeKind.Hook:
                    return lv == 1 ? 450 : (lv == 2 ? 1300 : (lv == 3 ? 2800 : 5500));
                default:
                    return lv == 1 ? 550 : (lv == 2 ? 1600 : (lv == 3 ? 3400 : 6600));
            }
        }

        public static FishingEffectiveStats ComputeStats(FishingPersistenceData stats, FishingBaitKind bait)
        {
            int rod = ClampLevel(stats?.RodLevel ?? 1);
            int line = ClampLevel(stats?.LineLevel ?? 1);
            int hook = ClampLevel(stats?.HookLevel ?? 1);
            int bobber = ClampLevel(stats?.BobberLevel ?? 1);

            float zoneBonus = rod == 1 ? 0f : (rod == 2 ? 4f : (rod == 3 ? 8f : (rod == 4 ? 11f : 14f)));
            float progressGain = rod == 1 ? 1.0f : (rod == 2 ? 1.10f : (rod == 3 ? 1.18f : (rod == 4 ? 1.24f : 1.30f)));
            float thrashMult = rod <= 3 ? 1.0f : (rod == 4 ? 0.85f : 0.75f);

            float tensionGain = line == 1 ? 1.0f : (line == 2 ? 0.86f : (line == 3 ? 0.74f : (line == 4 ? 0.66f : 0.60f)));
            float tensionCool = line == 1 ? 1.0f : (line == 2 ? 1.10f : (line == 3 ? 1.20f : (line == 4 ? 1.25f : 1.35f)));

            float progressLoss = hook == 1 ? 1.0f : (hook == 2 ? 0.82f : (hook == 3 ? 0.68f : (hook == 4 ? 0.58f : 0.50f)));
            float weightBias = hook == 1 ? 0.0f : (hook == 2 ? 0.15f : (hook == 3 ? 0.30f : (hook == 4 ? 0.40f : 0.50f)));

            long biteBonus = bobber == 1 ? 0 : (bobber == 2 ? 350 : (bobber == 3 ? 650 : (bobber == 4 ? 850 : 1000)));
            float zoneSpeed = bobber == 1 ? 1.0f : (bobber == 2 ? 0.92f : (bobber == 3 ? 0.85f : (bobber == 4 ? 0.80f : 0.76f)));
            bool bitePreview = bobber >= 3;
            bool trophyPreview = bobber >= 4;
            float bobberWaitMult = bobber <= 3 ? 1.0f : (bobber == 4 ? 0.90f : 0.85f);
            int fakeNibbleReduction = bobber >= 5 ? 1 : 0;

            float waitMult;
            float uncommonMult;
            float rareMult;
            float illegalMult;
            switch (bait)
            {
                case FishingBaitKind.SweetDough:
                    waitMult = 0.88f;
                    uncommonMult = 1.15f;
                    rareMult = 1.60f;
                    illegalMult = 0.75f;
                    break;
                case FishingBaitKind.Shrimp:
                    waitMult = 0.80f;
                    uncommonMult = 1.20f;
                    rareMult = 1.95f;
                    illegalMult = 1.10f;
                    break;
                case FishingBaitKind.GlowJig:
                    waitMult = 0.78f;
                    uncommonMult = 1.00f;
                    rareMult = 2.65f;
                    illegalMult = 1.00f;
                    break;
                case FishingBaitKind.ChumLure:
                    waitMult = 0.72f;
                    uncommonMult = 0.90f;
                    rareMult = 1.35f;
                    illegalMult = 3.20f;
                    break;
                default:
                    waitMult = 1.0f;
                    uncommonMult = 1.0f;
                    rareMult = 1.0f;
                    illegalMult = 1.0f;
                    break;
            }

            waitMult *= bobberWaitMult;
            if (rod >= 5)
            {
                rareMult *= 1.10f;
                illegalMult *= 1.10f;
            }
            if (hook >= 5)
            {
                illegalMult *= 1.12f;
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
                illegalMult,
                uncommonMult,
                thrashMult,
                trophyPreview,
                fakeNibbleReduction);
        }
    }
}
