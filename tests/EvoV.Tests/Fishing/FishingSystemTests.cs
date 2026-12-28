using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Fishing;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.Persistence;
using EvoV.Shops;
using Xunit;

namespace EvoV.Tests.Fishing
{
    public sealed class FishingSystemTests
    {
        [Fact]
        public void TensionRing_StayingInZone_CompletesCatch()
        {
            var game = new TensionRingMinigameState(new Random(42));
            game.Start(difficulty01: 0.2f, zoneWidthDeg: 48f, timeLimitMs: 25000, initialZoneCenterDeg: 90f, initialNeedleAngleDeg: 90f);

            Assert.Equal(MinigameStatus.Active, game.Status);

            for (int i = 0; i < 600 && game.Status == MinigameStatus.Active; i++)
            {
                // Steer needle toward zone center
                float diff = (game.ZoneCenterDeg - game.NeedleAngleDeg + 540f) % 360f - 180f;
                bool holdReel = diff >= 0f;
                game.Step(50, holdReel);
            }

            Assert.Equal(MinigameStatus.Succeeded, game.Status);
            Assert.True(game.CatchProgress01 >= 1f);
            Assert.True(game.LineTension01 < 1f);
        }

        [Fact]
        public void TensionRing_ForcingOutsideZone_SnapsLine()
        {
            var game = new TensionRingMinigameState(new Random(7));
            game.Start(difficulty01: 0.8f, zoneWidthDeg: 24f, timeLimitMs: 25000, initialZoneCenterDeg: 0f, initialNeedleAngleDeg: 180f);

            bool snappedEvent = false;
            for (int i = 0; i < 300 && game.Status == MinigameStatus.Active; i++)
            {
                // Intentionally hold reel continuously even far outside zone
                TensionRingStepEvents ev = game.Step(50, isReelingHeld: true);
                if (ev.LineSnapped)
                {
                    snappedEvent = true;
                }
            }

            Assert.Equal(MinigameStatus.Failed, game.Status);
            Assert.True(snappedEvent);
            Assert.True(game.LineTension01 >= 1f);
        }

        [Fact]
        public void TensionRing_Timeout_FailsWithTimeoutStatus()
        {
            var game = new TensionRingMinigameState(new Random(9));
            game.Start(difficulty01: 0.3f, zoneWidthDeg: 40f, timeLimitMs: 1500, initialZoneCenterDeg: 0f, initialNeedleAngleDeg: 0f);

            TensionRingStepEvents ev = game.Step(2000, isReelingHeld: false);
            Assert.Equal(MinigameStatus.FailedTimeout, game.Status);
            Assert.True(ev.TimedOut);
        }

        [Fact]
        public void FishingSessionState_WaitToBiteToHook_Lifecycle()
        {
            var session = new FishingSessionState(new Random(123));
            session.BeginCast(FishingZoneKind.Coastal, fixedWaitMs: 3000, fixedBiteWindowMs: 1500);

            Assert.Equal(FishingPhase.CastingWaiting, session.Phase);
            Assert.NotNull(session.PendingCatch);

            session.Step(2000, out bool biteStarted1, out bool biteExpired1);
            Assert.False(biteStarted1);
            Assert.False(biteExpired1);
            Assert.Equal(FishingPhase.CastingWaiting, session.Phase);

            session.Step(1000, out bool biteStarted2, out bool biteExpired2);
            Assert.True(biteStarted2);
            Assert.False(biteExpired2);
            Assert.Equal(FishingPhase.BiteWindow, session.Phase);

            Assert.True(session.TryHookBite());
            Assert.Equal(FishingPhase.Reeling, session.Phase);
        }

        [Fact]
        public void FishingSessionState_MissedBiteWindow_ResetsToIdle()
        {
            var session = new FishingSessionState(new Random(5));
            session.BeginCast(FishingZoneKind.Freshwater, fixedWaitMs: 1000, fixedBiteWindowMs: 1000);

            session.Step(1000, out bool started, out _);
            Assert.True(started);

            session.Step(1100, out _, out bool expired);
            Assert.True(expired);
            Assert.Equal(FishingPhase.Idle, session.Phase);
            Assert.False(session.TryHookBite());
        }

        [Fact]
        public void FishingLootTable_FreshwaterNeverRollsIllegal_DeepSeaCanRollIllegal()
        {
            var rng = new Random(2026);
            int deepSeaIllegal = 0;

            for (int i = 0; i < 400; i++)
            {
                FishingCatchRoll fresh = FishingLootTable.RollCatch(FishingZoneKind.Freshwater, rng);
                Assert.False(fresh.Species.IsIllegal);
                Assert.InRange(fresh.WeightKg, fresh.Species.MinWeightKg, fresh.Species.MaxWeightKg);

                FishingCatchRoll deep = FishingLootTable.RollCatch(FishingZoneKind.DeepSea, rng);
                if (deep.Species.IsIllegal)
                {
                    deepSeaIllegal++;
                }
            }

            Assert.True(deepSeaIllegal > 20, "DeepSea should produce illegal protected species.");
        }

        [Fact]
        public void FishingSaleCalculator_SeparatesLegalAndIllegalFish()
        {
            var defs = new Dictionary<string, ItemDef>(StringComparer.OrdinalIgnoreCase);
            foreach (FishSpeciesDef sp in FishingCatalog.Species)
            {
                defs[sp.ItemName] = new ItemDef { Name = sp.ItemName, Label = sp.Label, WeightGrams = 100f };
            }

            var inv = new InventoryData();
            Assert.True(inv.TryAddToSlot(defs["fish_mackerel"], 0, 2));     // 2 * 40 = 80
            Assert.True(inv.TryAddToSlot(defs["fish_salmon"], 1, 1));       // 1 * 145 = 145
            Assert.True(inv.TryAddToSlot(defs["fish_stingray"], 2, 1));     // illegal: 560
            Assert.True(inv.TryAddToSlot(defs["fish_tiger_shark"], 3, 1));  // illegal: 1150

            int expectedLegal = 2 * FishingCatalog.FindSpecies("fish_mackerel").SellPrice
                + FishingCatalog.FindSpecies("fish_salmon").SellPrice;
            int expectedIllegal = FishingCatalog.FindSpecies("fish_stingray").SellPrice
                + FishingCatalog.FindSpecies("fish_tiger_shark").SellPrice;

            // Legal market only buys legal fish
            FishingSaleResult legal = FishingSaleCalculator.ExecuteSale(inv, FishingBuyerKind.LegalMarket);
            Assert.True(legal.Success);
            Assert.False(legal.IsDirtyMoney);
            Assert.Equal(3, legal.FishSoldCount);
            Assert.Equal(expectedLegal, legal.TotalPayout);
            Assert.Equal(0, inv.GetTotalAmount("fish_mackerel"));
            Assert.Equal(0, inv.GetTotalAmount("fish_salmon"));
            Assert.Equal(1, inv.GetTotalAmount("fish_stingray"));
            Assert.Equal(1, inv.GetTotalAmount("fish_tiger_shark"));

            // Illegal fence only buys illegal fish for dirty_money
            FishingSaleResult illegal = FishingSaleCalculator.ExecuteSale(inv, FishingBuyerKind.IllegalFence);
            Assert.True(illegal.Success);
            Assert.True(illegal.IsDirtyMoney);
            Assert.Equal(2, illegal.FishSoldCount);
            Assert.Equal(expectedIllegal, illegal.TotalPayout);
            Assert.Equal(0, inv.GetTotalAmount("fish_stingray"));
            Assert.Equal(0, inv.GetTotalAmount("fish_tiger_shark"));
        }

        [Fact]
        public void FishingCatalog_AndShopOffers_IncludeRodAndBait()
        {
            bool hasRod = false;
            bool hasBait = false;
            foreach (ShopOffer offer in ShopCatalog.Default247Offers)
            {
                if (offer.ItemName == FishingCatalog.ItemFishingRod) hasRod = true;
                if (offer.ItemName == FishingCatalog.ItemFishingBait) hasBait = true;
            }

            Assert.True(hasRod);
            Assert.True(hasBait);
            Assert.True(FishingCatalog.DefaultSpots.Count >= 4);
            Assert.Contains(FishingCatalog.DefaultBuyers, b => b.Kind == FishingBuyerKind.LegalMarket);
            Assert.Contains(FishingCatalog.DefaultBuyers, b => b.Kind == FishingBuyerKind.IllegalFence);
        }

        [Fact]
        public void FishingStatsStore_RoundTripsAndIsIgnoredByProfileStore()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_fish_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var store = new FishingStatsStore(tempDir);
                var data = new FishingPersistenceData();
                data.RecordCatch(new FishingCatchRoll(FishingCatalog.FindSpecies("fish_tiger_shark"), 32.5f));
                data.RecordSale(950, isIllegal: true);
                store.Save("nomad", data);

                FishingPersistenceData loaded = store.Load("nomad");
                Assert.Equal(1, loaded.TotalCaught);
                Assert.Equal(1, loaded.IllegalCaught);
                Assert.Equal(950, loaded.TotalIllegalEarned);
                Assert.Equal(32.5f, loaded.HeaviestCatchKg);

                // Ensure ProfileStore ignores nomad.fishing.json sidecar
                var profileStore = new ProfileStore(tempDir);
                Assert.Empty(profileStore.ListProfiles());
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Fact]
        public void FishingStatsStore_SanitizesProfileIdsAndRejectsBlank()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_fish_sanitize_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var store = new FishingStatsStore(tempDir);
                Assert.Null(store.GetPath(""));
                Assert.Null(store.GetPath("   "));

                string traversalPath = store.GetPath("../../outside");
                Assert.Equal(Path.GetFullPath(tempDir), Path.GetFullPath(Path.GetDirectoryName(traversalPath)));
                Assert.Equal("outside.fishing.json", Path.GetFileName(traversalPath));

                string spacedPath = store.GetPath("My Hero");
                Assert.Equal("my-hero.fishing.json", Path.GetFileName(spacedPath));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Fact]
        public void FishingUpgrades_ComputeStats_AppliesAllFiveComponents()
        {
            var data = new FishingPersistenceData
            {
                RodLevel = 5,
                LineLevel = 5,
                HookLevel = 5,
                BobberLevel = 5
            };

            FishingEffectiveStats stats = FishingUpgradeCatalog.ComputeStats(data, FishingBaitKind.ChumLure);
            Assert.Equal(14f, stats.ZoneWidthBonusDeg);
            Assert.True(stats.ProgressGainMult >= 1.3f);
            Assert.True(stats.TensionGainMult <= 0.6f);
            Assert.True(stats.TensionCoolMult >= 1.3f);
            Assert.True(stats.ProgressLossMult <= 0.5f);
            Assert.Equal(1000, stats.BiteWindowBonusMs);
            Assert.True(stats.ZoneSpeedMult < 0.80f);
            Assert.True(stats.HasBitePreview);
            Assert.True(stats.HasTrophyPreview);
            Assert.Equal(1, stats.FakeNibbleReduction);
            Assert.Equal(0.75f, stats.ThrashTensionMult);
            Assert.True(stats.WaitTimeMult < 0.7f);
            Assert.True(stats.IllegalWeightMult > 3.0f);
        }

        [Fact]
        public void TensionRing_LineUpgrade_ReducesTensionBuildupSignificantly()
        {
            var baseGame = new TensionRingMinigameState(new Random(11));
            baseGame.Start(0.6f, 24f, 25000, 0f, 180f, TensionRingModifiers.Default);

            var upgradedStats = FishingUpgradeCatalog.ComputeStats(new FishingPersistenceData { LineLevel = 5 }, FishingBaitKind.BasicWorm);
            var upgradedGame = new TensionRingMinigameState(new Random(11));
            upgradedGame.Start(0.6f, 24f, 25000, 0f, 180f, upgradedStats.ToTensionRingModifiers());

            for (int i = 0; i < 20; i++)
            {
                baseGame.Step(50, isReelingHeld: true);
                upgradedGame.Step(50, isReelingHeld: true);
            }

            Assert.True(upgradedGame.LineTension01 < baseGame.LineTension01 * 0.75f);
        }

        [Fact]
        public void FishingLootTable_ChumLureIncreasesIllegalRate_AndHookIncreasesAverageWeight()
        {
            var baseStats = FishingUpgradeCatalog.ComputeStats(new FishingPersistenceData(), FishingBaitKind.BasicWorm);
            var chumHookStats = FishingUpgradeCatalog.ComputeStats(new FishingPersistenceData { HookLevel = 3 }, FishingBaitKind.ChumLure);

            var rng1 = new Random(99);
            var rng2 = new Random(99);
            int baseIllegal = 0;
            int chumIllegal = 0;
            double baseWeightSum = 0;
            double hookWeightSum = 0;

            for (int i = 0; i < 500; i++)
            {
                FishingCatchRoll r1 = FishingLootTable.RollCatch(FishingZoneKind.Coastal, rng1, baseStats);
                if (r1.Species.IsIllegal) baseIllegal++;
                baseWeightSum += (r1.WeightKg - r1.Species.MinWeightKg) / Math.Max(0.1f, r1.Species.MaxWeightKg - r1.Species.MinWeightKg);

                FishingCatchRoll r2 = FishingLootTable.RollCatch(FishingZoneKind.Coastal, rng2, chumHookStats);
                if (r2.Species.IsIllegal) chumIllegal++;
                hookWeightSum += (r2.WeightKg - r2.Species.MinWeightKg) / Math.Max(0.1f, r2.Species.MaxWeightKg - r2.Species.MinWeightKg);
            }

            Assert.True(chumIllegal > baseIllegal, $"Expected ChumLure illegal count ({chumIllegal}) > BasicWorm ({baseIllegal}).");
            Assert.True(hookWeightSum > baseWeightSum, "Hook Lv.3 should bias rolled catch weights higher.");
        }

        [Fact]
        public void FishingEnvironmentModifiers_AppliesGoldenHourNightRainAndHotspot()
        {
            FishingEnvironmentModifiers dawnRainHotspot = FishingEnvironmentModifiers.Compute(clockHour: 6, isRainingOrStorm: true, isHotspot: true);
            Assert.True(dawnRainHotspot.WaitTimeMult < 0.65f);
            Assert.True(dawnRainHotspot.RareWeightMult > 1.7f);
            Assert.True(dawnRainHotspot.WeightBiasBonus > 0.1f);
            Assert.Contains("Bonus Subuh", dawnRainHotspot.ActiveTags);
            Assert.Contains("Bonus Hujan", dawnRainHotspot.ActiveTags);
            Assert.Contains("Hotspot Aktif", dawnRainHotspot.ActiveTags);

            FishingEnvironmentModifiers night = FishingEnvironmentModifiers.Compute(clockHour: 23, isRainingOrStorm: false, isHotspot: false);
            Assert.True(night.IllegalWeightMult > 1.3f);
            Assert.Contains("Bonus Malam", night.ActiveTags);
        }

        [Fact]
        public void FishingTrophyAndPersonalBest_AddsFortyPercentSellBonus()
        {
            FishSpeciesDef salmon = FishingCatalog.FindSpecies("fish_salmon");
            Assert.NotNull(salmon);

            var regularRoll = new FishingCatchRoll(salmon, 3.0f);
            var trophyRoll = new FishingCatchRoll(salmon, 6.2f);
            Assert.False(regularRoll.IsTrophy);
            Assert.True(trophyRoll.IsTrophy);

            var stats = new FishingPersistenceData();
            stats.RecordCatch(regularRoll, out bool pb1);
            Assert.False(pb1);
            stats.RecordCatch(trophyRoll, out bool pb2);
            Assert.True(pb2);
            Assert.Equal(6.2f, stats.GetBestWeightKg("fish_salmon"));
            Assert.Equal(1, stats.GetTrophyCount("fish_salmon"));

            var inv = new InventoryData();
            inv.TryAddToSlot(new ItemDef { Name = salmon.ItemName, Label = salmon.Label, WeightGrams = 100f }, 0, 2);

            FishingSaleCalculator.PreviewSale(inv, FishingBuyerKind.LegalMarket, out int count, out int payout, stats);
            int expectedBonus = FishingSaleCalculator.GetTrophyUnitBonus(salmon);
            Assert.Equal(2, count);
            Assert.Equal(2 * salmon.SellPrice + expectedBonus, payout);

            FishingSaleResult sold = FishingSaleCalculator.ExecuteSale(inv, FishingBuyerKind.LegalMarket, stats);
            Assert.True(sold.Success);
            Assert.Equal(payout, sold.TotalPayout);
            Assert.Equal(0, stats.GetTrophyCount("fish_salmon"));
        }

        [Fact]
        public void ManualBaitSelection_DefaultsToCheapestAndCyclesOwnedBaits()
        {
            var worm = new ItemDef { Name = FishingUpgradeCatalog.ItemBaitWorm, WeightGrams = 25f };
            var chum = new ItemDef { Name = FishingUpgradeCatalog.ItemBaitChum, WeightGrams = 80f };

            var inv = new InventoryData();
            inv.TryAddToSlot(worm, 0, 3);
            inv.TryAddToSlot(chum, 1, 2);

            // Without manual preference, defaults to cheapest owned (Basic Worm) instead of burning Chum.
            Assert.True(FishingUpgradeCatalog.TryResolveSelectedBait(inv, null, out FishingBaitKind resolved));
            Assert.Equal(FishingBaitKind.BasicWorm, resolved);

            // Explicit manual preference is respected.
            Assert.True(FishingUpgradeCatalog.TryResolveSelectedBait(inv, FishingBaitKind.ChumLure, out FishingBaitKind manual));
            Assert.Equal(FishingBaitKind.ChumLure, manual);

            // Cycling skips unowned Shrimp and jumps directly to Chum.
            Assert.True(FishingUpgradeCatalog.TryCycleOwnedBait(inv, FishingBaitKind.BasicWorm, out FishingBaitKind cycled));
            Assert.Equal(FishingBaitKind.ChumLure, cycled);
        }

        [Fact]
        public void FishingSessionState_PrematureHook_CancelsWaitAndResets()
        {
            var session = new FishingSessionState(new Random(77));
            session.BeginCast(FishingZoneKind.Coastal, fixedWaitMs: 4000);
            Assert.Equal(FishingPhase.CastingWaiting, session.Phase);
            Assert.True(session.TryPrematureHook());
            Assert.Equal(FishingPhase.Idle, session.Phase);
        }

        [Fact]
        public void TensionRing_HighDifficultyTriggersThrashAndSpikesTensionWhenHeld()
        {
            var game = new TensionRingMinigameState(new Random(42));
            game.Start(difficulty01: 0.85f, zoneWidthDeg: 30f, timeLimitMs: 25000, initialZoneCenterDeg: 90f, initialNeedleAngleDeg: 90f);

            bool sawThrash = false;
            for (int i = 0; i < 300 && game.Status == MinigameStatus.Active; i++)
            {
                TensionRingStepEvents ev = game.Step(50, isReelingHeld: !game.IsThrashing && ((game.ZoneCenterDeg - game.NeedleAngleDeg + 540f) % 360f - 180f) >= 0f);
                if (ev.ThrashStarted || game.IsThrashing)
                {
                    sawThrash = true;
                    break;
                }
            }

            Assert.True(sawThrash, "High-difficulty fish should trigger at least one Thrash (Red Surge) burst.");
        }

        [Fact]
        public void ExpandedCatalog_Has20Fish7LootAnd5Baits()
        {
            int fishCount = 0;
            int lootCount = 0;
            for (int i = 0; i < FishingCatalog.Species.Count; i++)
            {
                if (FishingCatalog.Species[i].IsMysteryLoot) lootCount++;
                else fishCount++;
            }

            Assert.Equal(20, fishCount);
            Assert.Equal(7, lootCount);
            Assert.NotNull(FishingCatalog.FindSpecies("fish_hammerhead"));
            Assert.NotNull(FishingCatalog.FindSpecies("fish_marlin"));
            Assert.NotNull(FishingCatalog.FindSpecies("fish_sturgeon"));
            Assert.NotNull(FishingCatalog.FindSpecies("fish_loot_case"));

            FishingEffectiveStats glow = FishingUpgradeCatalog.ComputeStats(null, FishingBaitKind.GlowJig);
            Assert.True(glow.RareWeightMult >= 2.0f);
            Assert.Equal(1.0f, glow.IllegalWeightMult);

            FishingEffectiveStats dough = FishingUpgradeCatalog.ComputeStats(null, FishingBaitKind.SweetDough);
            Assert.True(dough.RareWeightMult > 1.3f);
            Assert.True(dough.IllegalWeightMult < 1.0f);
        }

        [Fact]
        public void FishingRebalance_SpecialistBaitsOutperformBasicWormInIntendedZones()
        {
            var worm = FishingUpgradeCatalog.ComputeStats(null, FishingBaitKind.BasicWorm);
            var dough = FishingUpgradeCatalog.ComputeStats(null, FishingBaitKind.SweetDough);
            var glow = FishingUpgradeCatalog.ComputeStats(null, FishingBaitKind.GlowJig);
            FishingEnvironmentModifiers night = FishingEnvironmentModifiers.Compute(23, false, false);

            var rng1 = new Random(77);
            var rng2 = new Random(77);
            int wormFreshRare = 0;
            int doughFreshRare = 0;
            int wormDeepRare = 0;
            int glowDeepRare = 0;

            for (int i = 0; i < 600; i++)
            {
                if (FishingLootTable.RollCatch(FishingZoneKind.Freshwater, rng1, worm).Species.Tier == FishingFishTier.Rare)
                    wormFreshRare++;
                if (FishingLootTable.RollCatch(FishingZoneKind.Freshwater, rng2, dough).Species.Tier == FishingFishTier.Rare)
                    doughFreshRare++;

                if (FishingLootTable.RollCatch(FishingZoneKind.DeepSea, rng1, worm, night).Species.Tier == FishingFishTier.Rare)
                    wormDeepRare++;
                if (FishingLootTable.RollCatch(FishingZoneKind.DeepSea, rng2, glow, night).Species.Tier == FishingFishTier.Rare)
                    glowDeepRare++;
            }

            Assert.True(doughFreshRare > wormFreshRare, $"Expected SweetDough Freshwater Rare ({doughFreshRare}) > BasicWorm ({wormFreshRare}).");
            Assert.True(glowDeepRare > wormDeepRare, $"Expected GlowJig DeepSea Night Rare ({glowDeepRare}) > BasicWorm ({wormDeepRare}).");
        }

        [Fact]
        public void FishingProgression_LineWeightRating_ZoneCurrent_AndSoftGuidance()
        {
            Assert.Equal(15f, FishingUpgradeCatalog.GetLineMaxWeightKg(1));
            Assert.Equal(35f, FishingUpgradeCatalog.GetLineMaxWeightKg(2));
            Assert.Equal(75f, FishingUpgradeCatalog.GetLineMaxWeightKg(3));
            Assert.Equal(120f, FishingUpgradeCatalog.GetLineMaxWeightKg(4));
            Assert.Equal(0f, FishingUpgradeCatalog.GetLineMaxWeightKg(5));

            // Shop caps & Dirty Money rules for Lv.4-5 contraband upgrades and Chum Lure bait
            Assert.Equal(3, FishingUpgradeCatalog.GetMaxLevelForShop(isIllegalFence: false));
            Assert.Equal(5, FishingUpgradeCatalog.GetMaxLevelForShop(isIllegalFence: true));
            Assert.False(FishingUpgradeCatalog.RequiresDirtyMoneyForUpgrade(1));
            Assert.False(FishingUpgradeCatalog.RequiresDirtyMoneyForUpgrade(2));
            Assert.True(FishingUpgradeCatalog.RequiresDirtyMoneyForUpgrade(3));
            Assert.True(FishingUpgradeCatalog.RequiresDirtyMoneyForUpgrade(4));
            Assert.False(FishingUpgradeCatalog.RequiresDirtyMoneyForBait(FishingUpgradeCatalog.ItemBaitWorm));
            Assert.False(FishingUpgradeCatalog.RequiresDirtyMoneyForBait(FishingUpgradeCatalog.ItemBaitDough));
            Assert.False(FishingUpgradeCatalog.RequiresDirtyMoneyForBait(FishingUpgradeCatalog.ItemBaitShrimp));
            Assert.False(FishingUpgradeCatalog.RequiresDirtyMoneyForBait(FishingUpgradeCatalog.ItemBaitGlow));
            Assert.True(FishingUpgradeCatalog.RequiresDirtyMoneyForBait(FishingUpgradeCatalog.ItemBaitChum));

            FishSpeciesDef marlin = FishingCatalog.FindSpecies("fish_marlin");
            Assert.NotNull(marlin);
            var heavyMarlin = new FishingCatchRoll(marlin, 135f);

            var lv1Stats = FishingUpgradeCatalog.ComputeStats(new FishingPersistenceData { RodLevel = 1, LineLevel = 1 }, FishingBaitKind.BasicWorm);
            var lv3Stats = FishingUpgradeCatalog.ComputeStats(new FishingPersistenceData { RodLevel = 3, LineLevel = 3 }, FishingBaitKind.BasicWorm);
            var lv5Stats = FishingUpgradeCatalog.ComputeStats(new FishingPersistenceData { RodLevel = 5, LineLevel = 5 }, FishingBaitKind.BasicWorm);

            TensionRingModifiers lv1Mods = FishingUpgradeCatalog.ComputeReelProfile(
                lv1Stats, FishingZoneKind.DeepSea, heavyMarlin,
                out float lv1Diff, out float lv1Width, out bool lv1Overload, out bool lv1Underleveled);
            TensionRingModifiers lv3Mods = FishingUpgradeCatalog.ComputeReelProfile(
                lv3Stats, FishingZoneKind.DeepSea, heavyMarlin,
                out float lv3Diff, out float lv3Width, out bool lv3Overload, out bool lv3Underleveled);
            TensionRingModifiers lv5Mods = FishingUpgradeCatalog.ComputeReelProfile(
                lv5Stats, FishingZoneKind.DeepSea, heavyMarlin,
                out float lv5Diff, out float lv5Width, out bool lv5Overload, out bool lv5Underleveled);

            Assert.True(lv1Overload);
            Assert.True(lv1Underleveled);
            Assert.True(lv3Overload);   // 135kg > 75kg Braided PE Lv.3 -> pushes player toward Fence Lv.4-5
            Assert.False(lv3Underleveled);
            Assert.False(lv5Overload);  // Kevlar Wire Lv.5 has unlimited weight capacity
            Assert.False(lv5Underleveled);
            Assert.True(lv1Mods.TensionGainMult > lv5Mods.TensionGainMult * 2.0f);
            Assert.True(lv1Mods.ProgressGainMult < lv5Mods.ProgressGainMult);
            Assert.True(lv1Diff > lv5Diff);
            Assert.True(lv1Width < lv5Width);
            Assert.Equal(0.75f, lv5Mods.ThrashTensionMult);

            // Soft guidance warnings
            var starter = new FishingPersistenceData { RodLevel = 1, LineLevel = 1 };
            var legalMax = new FishingPersistenceData { RodLevel = 3, LineLevel = 3 };
            Assert.Equal(string.Empty, FishingUpgradeCatalog.FormatZoneGearWarning(FishingZoneKind.Freshwater, starter));
            Assert.Contains("Lv.2", FishingUpgradeCatalog.FormatZoneGearWarning(FishingZoneKind.Coastal, starter));
            Assert.Contains("Lv.3", FishingUpgradeCatalog.FormatZoneGearWarning(FishingZoneKind.DeepSea, starter));
            Assert.Equal(string.Empty, FishingUpgradeCatalog.FormatZoneGearWarning(FishingZoneKind.DeepSea, legalMax));
        }

        [Fact]
        public void FishingProgression_DeepSeaRodReach_SlowsAndReducesRareForLv1()
        {
            var rod1 = FishingUpgradeCatalog.ComputeStats(new FishingPersistenceData { RodLevel = 1 }, FishingBaitKind.GlowJig);
            var rod3 = FishingUpgradeCatalog.ComputeStats(new FishingPersistenceData { RodLevel = 3 }, FishingBaitKind.GlowJig);

            var s1 = new FishingSessionState(new Random(42));
            var s3 = new FishingSessionState(new Random(42));
            long waitSum1 = 0;
            long waitSum3 = 0;
            int rareOrIll1 = 0;
            int rareOrIll3 = 0;

            for (int i = 0; i < 400; i++)
            {
                s1.BeginCast(FishingZoneKind.DeepSea, gearStats: rod1);
                waitSum1 += s1.WaitRemainingMs;
                if (s1.PendingCatch.Species.Tier == FishingFishTier.Rare || s1.PendingCatch.Species.IsIllegal)
                    rareOrIll1++;

                s3.BeginCast(FishingZoneKind.DeepSea, gearStats: rod3);
                waitSum3 += s3.WaitRemainingMs;
                if (s3.PendingCatch.Species.Tier == FishingFishTier.Rare || s3.PendingCatch.Species.IsIllegal)
                    rareOrIll3++;
            }

            Assert.True(waitSum1 > waitSum3, $"Expected DeepSea Rod Lv.1 wait ({waitSum1}) > Rod Lv.3 ({waitSum3}).");
            Assert.True(rareOrIll3 > rareOrIll1, $"Expected DeepSea Rod Lv.3 Rare/Illegal ({rareOrIll3}) > Rod Lv.1 ({rareOrIll1}).");
        }

        [Fact]
        public void FishingSale_ExecuteSale_RecordsSoldEntriesAndAllowsTrophyRollback()
        {
            FishSpeciesDef legalSpecies = FishingCatalog.FindSpecies("fish_salmon");
            var def = new ItemDef { Name = legalSpecies.ItemName, Label = legalSpecies.Label, WeightGrams = 100f };
            var inv = new InventoryData();
            Assert.True(inv.TryAddToSlot(def, 0, 2));

            var stats = new FishingPersistenceData();
            stats.RecordCatch(new FishingCatchRoll(legalSpecies, legalSpecies.MaxWeightKg));
            Assert.Equal(1, stats.GetTrophyCount(legalSpecies.ItemName));

            FishingSaleResult result = FishingSaleCalculator.ExecuteSale(inv, FishingBuyerKind.LegalMarket, stats);
            Assert.True(result.Success);
            Assert.Equal(2, result.FishSoldCount);
            Assert.Equal(0, inv.GetTotalAmount(legalSpecies.ItemName));
            Assert.Equal(0, stats.GetTrophyCount(legalSpecies.ItemName));
            Assert.Single(result.SoldEntries);
            Assert.Equal(legalSpecies.ItemName, result.SoldEntries[0].ItemName);
            Assert.Equal(2, result.SoldEntries[0].Quantity);
            Assert.Equal(1, result.SoldEntries[0].TrophyCount);

            // Simulate failed payout rollback
            for (int i = 0; i < result.SoldEntries.Count; i++)
            {
                FishingSoldSpeciesEntry entry = result.SoldEntries[i];
                Assert.True(inv.TryAddToSlot(def, i, entry.Quantity));
                stats.RestoreTrophies(entry.ItemName, entry.TrophyCount);
            }

            Assert.Equal(2, inv.GetTotalAmount(legalSpecies.ItemName));
            Assert.Equal(1, stats.GetTrophyCount(legalSpecies.ItemName));
        }
    }
}
