using System;
using System.IO;
using EvoV.Gangs;
using EvoV.Persistence;
using Xunit;

namespace EvoV.Tests.Gangs
{
    public sealed class GangDiplomacyTests
    {
        private static string CreateTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "evov_gang_diplo_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        [Fact]
        public void GangDiplomacyEngine_StandingThresholdsBossNamesAndTributeCost_WorkAsExpected()
        {
            Assert.Equal(-100, GangDiplomacyEngine.ClampStanding(-250));
            Assert.Equal(100, GangDiplomacyEngine.ClampStanding(250));

            Assert.Equal(GangDiplomacyStatus.War, GangDiplomacyEngine.ComputeStatus(-60, false));
            Assert.Equal(GangDiplomacyStatus.Hostile, GangDiplomacyEngine.ComputeStatus(-35, false));
            Assert.Equal(GangDiplomacyStatus.Neutral, GangDiplomacyEngine.ComputeStatus(0, false));
            Assert.Equal(GangDiplomacyStatus.Truce, GangDiplomacyEngine.ComputeStatus(25, false));
            Assert.Equal(GangDiplomacyStatus.Truce, GangDiplomacyEngine.ComputeStatus(-5, true));
            Assert.Equal(GangDiplomacyStatus.Allied, GangDiplomacyEngine.ComputeStatus(65, false));

            Assert.Equal("Big Kev", GangDiplomacyEngine.GetBossName("ballas"));
            Assert.Equal("Wei Chen", GangDiplomacyEngine.GetBossName("triads"));

            int lowCost = GangDiplomacyEngine.ComputeTributeCost(-10, 1);
            int highCost = GangDiplomacyEngine.ComputeTributeCost(-80, 3);
            Assert.True(highCost > lowCost);
        }

        [Fact]
        public void GangDiplomacyEngine_EvaluateDiplomacyPulse_MatchesStandingBandsAndBuildsLlmContext()
        {
            string tempDir = CreateTempDir();
            try
            {
                var service = new GangService(new GangStore(tempDir));
                service.Load("slot_diplo_pulse");
                service.JoinFaction("families");

                var engine = new GangDiplomacyEngine();
                long nowUnix = 1_700_000_000;

                // Neutral -> OfferTruce
                GangDiplomacyEvent neutralEvt = engine.EvaluateDiplomacyPulse(service, "ballas", nowUnix);
                Assert.Equal(GangDiplomacyActionKind.OfferTruce, neutralEvt.ActionKind);
                Assert.Equal("Big Kev", neutralEvt.BossName);
                Assert.Contains("gencatan senjata", neutralEvt.SmsBody, StringComparison.OrdinalIgnoreCase);

                // Hostile (-40) -> DemandTribute
                service.AdjustDiplomacyStanding("ballas", -40, nowUnix, "Bentrokan jalanan");
                GangDiplomacyEvent hostileEvt = engine.EvaluateDiplomacyPulse(service, "ballas", nowUnix);
                Assert.Equal(GangDiplomacyActionKind.DemandTribute, hostileEvt.ActionKind);
                Assert.True(hostileEvt.TributeAmount >= GangDiplomacyEngine.BaseTributeCost);

                // War (-80) -> DeclareRaid
                service.AdjustDiplomacyStanding("ballas", -40, nowUnix, "Perebutan wilayah");
                GangDiplomacyEvent warEvt = engine.EvaluateDiplomacyPulse(service, "ballas", nowUnix);
                Assert.Equal(GangDiplomacyActionKind.DeclareRaid, warEvt.ActionKind);

                string ctx = GangDiplomacyEngine.BuildLlmPromptContext(service, "ballas", "Rebut Chamberlain Hills");
                Assert.Contains("Ballas", ctx);
                Assert.Contains("Big Kev", ctx);
                Assert.Contains("Rebut Chamberlain Hills", ctx);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GangService_TrySignTruce_PersistsProtectsFromRivalRaidAndBreaksOnHostility()
        {
            string tempDir = CreateTempDir();
            try
            {
                var store = new GangStore(tempDir);
                var service = new GangService(store);
                service.Load("slot_truce");
                service.JoinFaction("families");
                service.AddGangHeat(80);

                long nowUnix = 1_700_000_000;
                int bank = 5000;

                // Insufficient funds rejected
                GangOperationResult failTruce = service.TrySignTruce("ballas", nowUnix, 9000, (cost, _) => bank >= cost);
                Assert.False(failTruce.Success);
                Assert.False(service.IsTruceActive("ballas", nowUnix));

                // Sign truce with every rival faction -> passive raid AI finds no valid attacker
                foreach (GangDefinition f in service.GetBuiltinFactions())
                {
                    if (f.Id == "families") continue;
                    GangOperationResult ok = service.TrySignTruce(f.Id, nowUnix, 500, (cost, _) =>
                    {
                        if (bank < cost) return false;
                        bank -= cost;
                        return true;
                    }, truceDurationSeconds: 3600);
                    Assert.True(ok.Success);
                    Assert.True(service.IsTruceActive(f.Id, nowUnix + 60));
                }

                var rivalAi = new GangRivalAiEngine();
                GangRivalRaidDecision blockedByTruce = rivalAi.EvaluatePassiveRaid(service, nowUnix + 60, rollZeroToOne: 0.0);
                Assert.False(blockedByTruce.ShouldTriggerRaid);

                // Persistence round-trip
                service.Save();
                var reloaded = new GangService(store);
                reloaded.Load("slot_truce");
                Assert.True(reloaded.IsTruceActive("ballas", nowUnix + 60));

                // Breaking truce with heavy negative standing clears truce
                reloaded.AdjustDiplomacyStanding("ballas", -50, nowUnix + 120, "Langgar perjanjian");
                Assert.False(reloaded.IsTruceActive("ballas", nowUnix + 120));
                Assert.Equal(GangDiplomacyStatus.Hostile, reloaded.GetDiplomacyRecord("ballas").Status);

                // Reset heat & delete profile
                reloaded.ResetGangHeat(nowUnix + 200);
                Assert.Equal(0, reloaded.GangHeat);
                reloaded.DeleteProfile("slot_truce");
                Assert.False(File.Exists(Path.Combine(tempDir, "slot_truce.gangs.json")));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
