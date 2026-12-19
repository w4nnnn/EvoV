using System;
using EvoV.AI;
using GTA;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class NpcReactionRollTests
    {
        private static readonly NpcSocioTier[] Tiers =
        {
            NpcSocioTier.Low,
            NpcSocioTier.Mid,
            NpcSocioTier.High,
            NpcSocioTier.HostileGang
        };

        private static readonly WeaponThreat[] Threats =
        {
            WeaponThreat.Unarmed,
            WeaponThreat.Melee,
            WeaponThreat.Pistol,
            WeaponThreat.Submachine,
            WeaponThreat.LongGun
        };

        [Theory]
        [InlineData(NpcSocioTier.Low, WeaponThreat.Unarmed, false, false)]
        [InlineData(NpcSocioTier.Low, WeaponThreat.Melee, false, false)]
        [InlineData(NpcSocioTier.Low, WeaponThreat.Pistol, false, false)]
        [InlineData(NpcSocioTier.Low, WeaponThreat.LongGun, false, false)]
        [InlineData(NpcSocioTier.Mid, WeaponThreat.Pistol, false, true)]
        [InlineData(NpcSocioTier.High, WeaponThreat.Melee, false, false)]
        [InlineData(NpcSocioTier.High, WeaponThreat.Submachine, false, true)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.LongGun, false, false)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.Pistol, true, false)]
        [InlineData(NpcSocioTier.Mid, WeaponThreat.LongGun, true, true)]
        public void GetWeights_KeepsEachProbabilityInsideUnitInterval(
            NpcSocioTier tier,
            WeaponThreat threat,
            bool wounded,
            bool previouslyRobbed)
        {
            NpcReactionWeights weights = NpcReactionRoll.GetWeights(tier, threat, wounded, previouslyRobbed);

            Assert.InRange(weights.Surrender, 0.0, 1.0);
            Assert.InRange(weights.Flee, 0.0, 1.0);
            Assert.InRange(weights.Combat, 0.0, 1.0);
            Assert.Equal(1.0, weights.Surrender + weights.Flee + weights.Combat, 12);
        }

        [Fact]
        public void Wounded_NeverRollsCombat()
        {
            NpcReactionWeights weights = NpcReactionRoll.GetWeights(
                NpcSocioTier.HostileGang,
                WeaponThreat.LongGun,
                wounded: true,
                previouslyRobbed: false);

            Assert.Equal(0.90, weights.Surrender, 12);
            Assert.Equal(0.10, weights.Flee, 12);
            Assert.Equal(0.0, weights.Combat, 12);

            var rng = new Random(7);
            for (int i = 0; i < 500; i++)
            {
                Assert.NotEqual(
                    NpcReactionRollOutcome.Combat,
                    NpcReactionRoll.Roll(
                        NpcSocioTier.HostileGang,
                        WeaponThreat.LongGun,
                        wounded: true,
                        previouslyRobbed: false,
                        rng));
            }
        }

        [Fact]
        public void AllThreeOutcomes_AreReachableSomewhere()
        {
            var seen = new System.Collections.Generic.HashSet<NpcReactionRollOutcome>();

            foreach (NpcSocioTier tier in Tiers)
            {
                foreach (WeaponThreat threat in Threats)
                {
                    var rng = new Random(1234);
                    for (int i = 0; i < 200; i++)
                    {
                        seen.Add(NpcReactionRoll.Roll(tier, threat, false, false, rng));
                    }
                }
            }

            Assert.Contains(NpcReactionRollOutcome.Surrender, seen);
            Assert.Contains(NpcReactionRollOutcome.Flee, seen);
            Assert.Contains(NpcReactionRollOutcome.Combat, seen);
        }

        [Fact]
        public void LowTier_SurrendersMoreThanHighTier()
        {
            NpcReactionWeights low = NpcReactionRoll.GetWeights(
                NpcSocioTier.Low, WeaponThreat.Pistol, false, false);
            NpcReactionWeights high = NpcReactionRoll.GetWeights(
                NpcSocioTier.High, WeaponThreat.Pistol, false, false);

            Assert.True(low.Surrender > high.Surrender);
            Assert.True(high.Flee + high.Combat > low.Flee + low.Combat);
        }

        [Fact]
        public void LongGun_SurrendersMoreThanPistol()
        {
            NpcReactionWeights pistol = NpcReactionRoll.GetWeights(
                NpcSocioTier.Mid, WeaponThreat.Pistol, false, false);
            NpcReactionWeights longGun = NpcReactionRoll.GetWeights(
                NpcSocioTier.Mid, WeaponThreat.LongGun, false, false);

            Assert.True(longGun.Surrender > pistol.Surrender);
        }

        [Fact]
        public void PreviouslyRobbed_IncreasesFleeOrCombat()
        {
            NpcReactionWeights clean = NpcReactionRoll.GetWeights(
                NpcSocioTier.Low, WeaponThreat.Pistol, false, false);
            NpcReactionWeights robbed = NpcReactionRoll.GetWeights(
                NpcSocioTier.Low, WeaponThreat.Pistol, false, true);

            Assert.True(robbed.Flee + robbed.Combat > clean.Flee + clean.Combat);
            Assert.True(robbed.Surrender < clean.Surrender);
        }

        [Fact]
        public void Roll_IsDeterministicForSameSeed()
        {
            var first = new Random(99);
            var second = new Random(99);

            for (int i = 0; i < 50; i++)
            {
                Assert.Equal(
                    NpcReactionRoll.Roll(NpcSocioTier.High, WeaponThreat.Melee, false, true, first),
                    NpcReactionRoll.Roll(NpcSocioTier.High, WeaponThreat.Melee, false, true, second));
            }
        }

        [Theory]
        [InlineData(20000L, 19999L, true)]
        [InlineData(20000L, 20000L, false)]
        [InlineData(0L, 5000L, false)]
        public void RobberyLatch_IsTimeWindowed(long recentUntilMs, long nowMs, bool expected)
        {
            Assert.Equal(
                expected,
                NpcThreatEvaluator.IsRobberyLatchActive(recentUntilMs, nowMs));
        }

        [Theory]
        [InlineData(true, 0L, 500L, 500L, false)]
        [InlineData(false, 0L, 500L, 500L, true)]
        [InlineData(false, 0L, 400L, 500L, false)]
        [InlineData(true, 400L, 900L, 500L, false)]
        public void ShouldRefireSurrenderAnim_OnlyWhenNotPlaying(
            bool isPlaying,
            long lastMs,
            long nowMs,
            long watchdogMs,
            bool expected)
        {
            Assert.Equal(
                expected,
                NpcWoundEvaluator.ShouldRefireSurrenderAnim(isPlaying, lastMs, nowMs, watchdogMs));
        }

        [Theory]
        [InlineData(0L, 1000L, true, 0L, ThreatTriggerAction.StartNotice)]
        [InlineData(1500L, 1000L, false, 1000L, ThreatTriggerAction.AwaitNotice)]
        [InlineData(500L, 1000L, false, 0L, ThreatTriggerAction.Roll)]
        [InlineData(1500L, 1000L, true, 2000L, ThreatTriggerAction.OnCooldown)]
        [InlineData(0L, 1000L, false, 0L, ThreatTriggerAction.OnCooldown)]
        public void ResolveThreatTrigger_RunsRollWithoutSecondPress(
            long noticeUntilMs,
            long nowMs,
            bool eQueued,
            long cooldownUntilMs,
            ThreatTriggerAction expected)
        {
            Assert.Equal(
                expected,
                ThreatTriggerEvaluator.ResolveThreatTrigger(noticeUntilMs, nowMs, eQueued, cooldownUntilMs));
        }

        [Fact]
        public void SurrenderPresentation_UsesDocumentedFlagsAndDurations()
        {
            Assert.Equal("random@shop_robbery", NpcSurrenderAnimSpec.SurrenderAnimDict);
            Assert.Equal("kneel_loop_p", NpcSurrenderAnimSpec.SurrenderKneelAnim);
            Assert.Equal("kneel_getup_p", NpcSurrenderAnimSpec.SurrenderGetupAnim);
            Assert.Equal(1, NpcSurrenderAnimSpec.SurrenderKneelAnimFlag);
            Assert.Equal(0, NpcSurrenderAnimSpec.SurrenderGetupAnimFlag);
            Assert.Equal(500L, NpcSurrenderAnimSpec.SurrenderKneelWatchdogMs);
            Assert.Equal(2200, NpcSurrenderAnimSpec.SurrenderGetupDurationMs);
            Assert.Equal(0f, NpcSurrenderAnimSpec.SurrenderKneelBlendOut);
            Assert.Equal(2.0f, NpcSurrenderAnimSpec.SurrenderGetupBlendOut);

            Assert.Equal("robbery_action_b", NpcSurrenderAnimSpec.PlayerRobberyAnim);
            Assert.Equal(49, NpcSurrenderAnimSpec.PlayerRobberyAnimFlag);
            Assert.Equal(3000, NpcSurrenderAnimSpec.PlayerRobberyAnimDurationMs);
        }

        [Fact]
        public void RobberyLatch_ExpiryClearsStateFlag()
        {
            var state = new NpcTrackedState
            {
                RecentRobberyUntilMs = 10 * 60 * 1000L
            };

            Assert.True(NpcThreatEvaluator.IsRobberyLatchActive(state.RecentRobberyUntilMs, 10 * 60 * 1000L - 1));
            Assert.False(NpcThreatEvaluator.IsRobberyLatchActive(state.RecentRobberyUntilMs, 10 * 60 * 1000L));
        }
    }
}
