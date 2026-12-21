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
            Assert.True(inv.TryAddToSlot(defs["fish_mackerel"], 0, 2));     // 2 * 45 = 90
            Assert.True(inv.TryAddToSlot(defs["fish_salmon"], 1, 1));       // 1 * 140 = 140
            Assert.True(inv.TryAddToSlot(defs["fish_stingray"], 2, 1));     // illegal: 480
            Assert.True(inv.TryAddToSlot(defs["fish_tiger_shark"], 3, 1));  // illegal: 950

            // Legal market only buys legal fish
            FishingSaleResult legal = FishingSaleCalculator.ExecuteSale(inv, FishingBuyerKind.LegalMarket);
            Assert.True(legal.Success);
            Assert.False(legal.IsDirtyMoney);
            Assert.Equal(3, legal.FishSoldCount);
            Assert.Equal(230, legal.TotalPayout);
            Assert.Equal(0, inv.GetTotalAmount("fish_mackerel"));
            Assert.Equal(0, inv.GetTotalAmount("fish_salmon"));
            Assert.Equal(1, inv.GetTotalAmount("fish_stingray"));
            Assert.Equal(1, inv.GetTotalAmount("fish_tiger_shark"));

            // Illegal fence only buys illegal fish for dirty_money
            FishingSaleResult illegal = FishingSaleCalculator.ExecuteSale(inv, FishingBuyerKind.IllegalFence);
            Assert.True(illegal.Success);
            Assert.True(illegal.IsDirtyMoney);
            Assert.Equal(2, illegal.FishSoldCount);
            Assert.Equal(1430, illegal.TotalPayout);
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
        public void FishingUpgrades_ComputeStats_AppliesAllFiveComponents()
        {
            var data = new FishingPersistenceData
            {
                RodLevel = 3,
                LineLevel = 3,
                HookLevel = 3,
                BobberLevel = 3
            };

            FishingEffectiveStats stats = FishingUpgradeCatalog.ComputeStats(data, FishingBaitKind.ChumLure);
            Assert.Equal(12f, stats.ZoneWidthBonusDeg);
            Assert.True(stats.ProgressGainMult > 1.2f);
            Assert.True(stats.TensionGainMult < 0.7f);
            Assert.True(stats.TensionCoolMult > 1.2f);
            Assert.True(stats.ProgressLossMult < 0.6f);
            Assert.Equal(900, stats.BiteWindowBonusMs);
            Assert.True(stats.ZoneSpeedMult < 0.85f);
            Assert.True(stats.HasBitePreview);
            Assert.True(stats.WaitTimeMult < 0.8f);
            Assert.True(stats.IllegalWeightMult > 2.0f);
        }

        [Fact]
        public void FishingUpgrades_BestBaitSelection_PrioritizesChumThenShrimpThenWorm()
        {
            var worm = new ItemDef { Name = FishingUpgradeCatalog.ItemBaitWorm, WeightGrams = 25f };
            var shrimp = new ItemDef { Name = FishingUpgradeCatalog.ItemBaitShrimp, WeightGrams = 35f };
            var chum = new ItemDef { Name = FishingUpgradeCatalog.ItemBaitChum, WeightGrams = 80f };

            var inv = new InventoryData();
            Assert.False(FishingUpgradeCatalog.TrySelectBestBait(inv, out _));

            inv.TryAddToSlot(worm, 0, 2);
            Assert.True(FishingUpgradeCatalog.TrySelectBestBait(inv, out FishingBaitKind b1));
            Assert.Equal(FishingBaitKind.BasicWorm, b1);

            inv.TryAddToSlot(shrimp, 1, 1);
            Assert.True(FishingUpgradeCatalog.TrySelectBestBait(inv, out FishingBaitKind b2));
            Assert.Equal(FishingBaitKind.Shrimp, b2);

            inv.TryAddToSlot(chum, 2, 1);
            Assert.True(FishingUpgradeCatalog.TrySelectBestBait(inv, out FishingBaitKind b3));
            Assert.Equal(FishingBaitKind.ChumLure, b3);
        }

        [Fact]
        public void TensionRing_LineUpgrade_ReducesTensionBuildupSignificantly()
        {
            var baseGame = new TensionRingMinigameState(new Random(11));
            baseGame.Start(0.6f, 24f, 25000, 0f, 180f, TensionRingModifiers.Default);

            var upgradedStats = FishingUpgradeCatalog.ComputeStats(new FishingPersistenceData { LineLevel = 3 }, FishingBaitKind.BasicWorm);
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
    }
}
