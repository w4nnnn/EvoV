using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Gangs;
using EvoV.Interiors;
using EvoV.Persistence;
using EvoV.Shops;
using Xunit;

namespace EvoV.Tests.Gangs
{
    public sealed class GangPhase3Tests
    {
        private static string CreateTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "evov_gang_p3_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        [Fact]
        public void GangService_HeatManagement_ClampsDecaysPersistsAndScalesIncomePenalty()
        {
            string tempDir = CreateTempDir();
            try
            {
                var store = new GangStore(tempDir);
                var service = new GangService(store);
                service.Load("slot_heat");
                service.JoinFaction("families");

                Assert.Equal(0, service.GangHeat);
                Assert.Equal(1.0f, service.GetIncomeHeatPenalty(0), precision: 3);

                // Add heat & clamp at 100
                service.AddGangHeat(60);
                Assert.Equal(60, service.GangHeat);
                service.AddGangHeat(99);
                Assert.Equal(100, service.GangHeat);

                // Max gang heat (100) + max police heat (4) -> 0.65f floor
                Assert.Equal(0.65f, service.GetIncomeHeatPenalty(4), precision: 3);

                // Seed decay baseline then advance 3 intervals (1800s -> -15 heat)
                Assert.Equal(0, service.DecayGangHeat(10_000));
                int reduced = service.DecayGangHeat(10_000 + (GangService.HeatDecayIntervalSeconds * 3));
                Assert.Equal(15, reduced);
                Assert.Equal(85, service.GangHeat);

                // Persistence round-trip
                service.RecordRivalRaidTriggered(11_800);
                service.Save();

                var reloaded = new GangService(store);
                reloaded.Load("slot_heat");
                Assert.Equal(85, reloaded.GangHeat);
                Assert.Equal(11_800, reloaded.LastRivalRaidUnix);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangService_EvaluateShopTurfImpact_DistinguishesOwnedRivalAndNeutralStores()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_shop_turf");
                service.JoinFaction("families");

                // Owned turf store (chamberlain_hills -> 247_innocence)
                GangShopTurfImpact ownedImpact = service.EvaluateShopTurfImpact("247_innocence");
                Assert.Equal(GangShopTurfStatus.ProtectedByPlayerGang, ownedImpact.Status);
                Assert.Equal(GangService.OwnedTurfShopRevenueMultiplier, ownedImpact.RevenueMultiplier);
                Assert.Equal(GangService.OwnedTurfShopThiefRiskMultiplier, ownedImpact.ThiefRiskMultiplier);
                Assert.Equal(GangService.OwnedTurfShopThiefLossMultiplier, ownedImpact.ThiefLossMultiplier);

                // Rival turf store (harmony owned by lost_mc -> 247_route68)
                GangShopTurfImpact rivalImpact = service.EvaluateShopTurfImpact("247_route68");
                Assert.Equal(GangShopTurfStatus.ExtortedByRivalGang, rivalImpact.Status);
                Assert.Equal(GangService.RivalTurfShopRevenueMultiplier, rivalImpact.RevenueMultiplier);
                Assert.Equal(GangService.RivalTurfShopThiefRiskMultiplier, rivalImpact.ThiefRiskMultiplier);
                Assert.Equal(GangService.RivalTurfShopThiefLossMultiplier, rivalImpact.ThiefLossMultiplier);

                // Neutral turf store (vespucci -> robs_vespucci)
                GangShopTurfImpact neutralImpact = service.EvaluateShopTurfImpact("robs_vespucci");
                Assert.Equal(GangShopTurfStatus.Neutral, neutralImpact.Status);
                Assert.Equal(1.0, neutralImpact.RevenueMultiplier);
                Assert.Equal(1.0, neutralImpact.ThiefRiskMultiplier);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void ShopBusinessService_TurfModifierResolver_ScalesCustomerSaleRevenue()
        {
            const string storeId = "ltd_grove";

            int RunQuarterDayWithMultiplier(double revMult)
            {
                var biz = new ShopBusinessService
                {
                    TurfModifierResolver = _ => new ShopTurfModifier(revMult, 1.0, 1.0, "Test")
                };

                Assert.True(biz.TryBuyPermanent(storeId, 500000, (_, __) => true, out _));
                ShopBusinessRecord rec = biz.GetRecord(storeId);
                rec.DayStaff = new ShopStaffMember
                {
                    Id = "staff_day",
                    Name = "Budi",
                    PedModelName = ShopClerkPolicy.DefaultClerkModelName,
                    Tier = ShopStaffTier.Regular,
                    Trait = ShopStaffTrait.None,
                    Shift = ShopStaffShift.Day,
                    DailyWage = 200
                };

                biz.AdvanceActivePlayTime(
                    PropertyLabels.InGameDayRealMs / 4,
                    inGameHour: 12,
                    rng: new Random(42));
                return rec.SafeCash;
            }

            int neutralSale = RunQuarterDayWithMultiplier(1.0);
            int protectedSale = RunQuarterDayWithMultiplier(GangService.OwnedTurfShopRevenueMultiplier);
            int extortedSale = RunQuarterDayWithMultiplier(GangService.RivalTurfShopRevenueMultiplier);

            Assert.True(protectedSale > neutralSale, $"Expected protected ({protectedSale}) > neutral ({neutralSale})");
            Assert.True(extortedSale < neutralSale, $"Expected extorted ({extortedSale}) < neutral ({neutralSale})");
        }

        [Fact]
        public void GangRivalAiEngine_EvaluatePassiveRaid_RespectsHeatCooldownAndTargetsWeakestZone()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_raid");
                service.JoinFaction("families"); // Owns chamberlain_hills (Lv.2)
                service.SetZoneOwner("chamberlain_hills", "families", strengthLevel: 4);
                service.SetZoneOwner("vespucci", "families", strengthLevel: 1);

                var ai = new GangRivalAiEngine();
                long nowUnix = 1_700_000_000;

                // Low heat (< 25) -> never triggers
                service.AddGangHeat(10);
                GangRivalRaidDecision lowHeat = ai.EvaluatePassiveRaid(service, nowUnix, rollZeroToOne: 0.0);
                Assert.False(lowHeat.ShouldTriggerRaid);

                // High heat -> triggers on low roll and picks weakest zone (vespucci Lv.1)
                service.AddGangHeat(65); // total 75
                GangRivalRaidDecision triggered = ai.EvaluatePassiveRaid(service, nowUnix, rollZeroToOne: 0.05);
                Assert.True(triggered.ShouldTriggerRaid);
                Assert.Equal("vespucci", triggered.TargetZoneId);
                Assert.NotEqual("families", triggered.AttackerGangId);
                Assert.True(triggered.ComputedProbability > GangRivalAiEngine.BaseRaidProbability);

                // After raid recorded -> blocked during cooldown
                service.RecordRivalRaidTriggered(nowUnix);
                GangRivalRaidDecision onCooldown = ai.EvaluatePassiveRaid(service, nowUnix + 120, rollZeroToOne: 0.0);
                Assert.False(onCooldown.ShouldTriggerRaid);

                // After cooldown expires -> eligible again
                GangRivalRaidDecision afterCooldown = ai.EvaluatePassiveRaid(
                    service,
                    nowUnix + GangRivalAiEngine.DefaultRaidCooldownSeconds + 10,
                    rollZeroToOne: 0.01);
                Assert.True(afterCooldown.ShouldTriggerRaid);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangService_PoliceWantedMultiplier_ScalesWithOwnedTurfLevelAndStaysDefaultElsewhere()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_police_mult");

                // No gang -> always 1.0
                Assert.Equal(1.0f, service.GetPoliceWantedMultiplierForZone("chamberlain_hills"), precision: 3);

                service.JoinFaction("families"); // Owns chamberlain_hills at Lv.2
                Assert.Equal(0.65f, service.GetPoliceWantedMultiplierForZone("chamberlain_hills"), precision: 3);

                // Rival & neutral zones stay 1.0
                Assert.Equal(1.0f, service.GetPoliceWantedMultiplierForZone("grove_street"), precision: 3);
                Assert.Equal(1.0f, service.GetPoliceWantedMultiplierForZone("vespucci"), precision: 3);
                Assert.Equal(1.0f, service.GetPoliceWantedMultiplierForZone(string.Empty), precision: 3);

                // Level progression Lv.1 -> Lv.5
                service.SetZoneOwner("chamberlain_hills", "families", strengthLevel: 1);
                Assert.Equal(0.80f, service.GetPoliceWantedMultiplierForZone("chamberlain_hills"), precision: 3);
                service.SetZoneOwner("chamberlain_hills", "families", strengthLevel: 3);
                Assert.Equal(0.50f, service.GetPoliceWantedMultiplierForZone("chamberlain_hills"), precision: 3);
                service.SetZoneOwner("chamberlain_hills", "families", strengthLevel: 4);
                Assert.Equal(0.35f, service.GetPoliceWantedMultiplierForZone("chamberlain_hills"), precision: 3);
                service.SetZoneOwner("chamberlain_hills", "families", strengthLevel: 5);
                Assert.Equal(0.25f, service.GetPoliceWantedMultiplierForZone("chamberlain_hills"), precision: 3);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangService_EvaluateShopTurfImpact_ResolvesByCoordinatesFirstThenFallsBackToLinkedShop()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_shop_coords");
                service.JoinFaction("families"); // Owns chamberlain_hills, Ballas owns grove_street

                // Coordinate inside grove_street bounds even for an unlinked custom store id -> Ballas rival
                GangShopTurfImpact byCoord = service.EvaluateShopTurfImpact("unlinked_store", 95.0f, -1935.0f);
                Assert.Equal(GangShopTurfStatus.ExtortedByRivalGang, byCoord.Status);
                Assert.Equal("grove_street", byCoord.ZoneId);

                // Coordinate outside all zones but linked via LinkedShopIds (247_innocence -> chamberlain_hills) -> Families protected
                GangShopTurfImpact byFallback = service.EvaluateShopTurfImpact("247_innocence", 25.74f, -1346.84f);
                Assert.Equal(GangShopTurfStatus.ProtectedByPlayerGang, byFallback.Status);
                Assert.Equal("chamberlain_hills", byFallback.ZoneId);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
