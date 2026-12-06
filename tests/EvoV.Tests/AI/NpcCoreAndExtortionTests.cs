using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class NpcCoreAndExtortionTests
    {
        [Fact]
        public void NpcRegistry_EnforcesPriority_EdgeTriggeredDispatch_AndPrunesDistantMissingPeds()
        {
            var registry = new NpcRegistry();
            var obs1 = new[]
            {
                new NpcObservation(101, 10f, 0f, 0f, false, false, false, false, 4, 30, "DOWNT")
            };

            registry.BeginScanFrame(1000, obs1, 0f, 0f, 0f);
            Assert.True(registry.TryGetState(101, out NpcTrackedState state));
            Assert.Equal(NpcBehaviorState.Idle, state.CurrentState);
            Assert.False(registry.NeedsTaskDispatch(101, out _));

            // Higher-priority Fleeing accepted and triggers single dispatch.
            Assert.True(registry.RequestStateTransition(101, NpcBehaviorState.Fleeing, 1000, 5000));
            Assert.True(registry.NeedsTaskDispatch(101, out NpcBehaviorState dispatchState));
            Assert.Equal(NpcBehaviorState.Fleeing, dispatchState);
            registry.MarkTaskDispatched(101, 1000);
            Assert.False(registry.NeedsTaskDispatch(101, out _));

            // Escalating to Surrendered succeeds; attempting lower-priority Fleeing afterwards is rejected.
            Assert.True(registry.RequestStateTransition(101, NpcBehaviorState.Surrendered, 1200, 9000));
            Assert.True(registry.NeedsTaskDispatch(101, out dispatchState));
            Assert.Equal(NpcBehaviorState.Surrendered, dispatchState);
            registry.MarkTaskDispatched(101, 1200);

            Assert.False(registry.RequestStateTransition(101, NpcBehaviorState.Fleeing, 1400, 5000));
            Assert.True(registry.TryGetState(101, out state));
            Assert.Equal(NpcBehaviorState.Surrendered, state.CurrentState);

            // Once expired, lower-priority transition succeeds.
            Assert.True(registry.RequestStateTransition(101, NpcBehaviorState.Fleeing, 10500, 5000));
            Assert.True(registry.TryGetState(101, out state));
            Assert.Equal(NpcBehaviorState.Fleeing, state.CurrentState);

            // Player moves > 65m away while ped 101 is absent from scan -> pruned.
            registry.BeginScanFrame(10800, Array.Empty<NpcObservation>(), 80f, 0f, 0f);
            Assert.False(registry.TryGetState(101, out _));
        }

        [Theory]
        [InlineData("ROCKF", 4, 90, false, NpcSocioTier.High, 140, 360)]
        [InlineData("VINE", 4, 95, false, NpcSocioTier.High, 140, 360)]
        [InlineData("SANDY", 4, 20, false, NpcSocioTier.Low, 18, 55)]
        [InlineData("PALETO", 4, 15, false, NpcSocioTier.Low, 18, 55)]
        [InlineData("DOWNT", 4, 45, false, NpcSocioTier.Mid, 55, 130)]
        [InlineData("DOWNT", 4, 45, true, NpcSocioTier.HostileGang, 90, 220)]
        public void NpcProfileClassifier_And_ExtortionEvaluator_ScaleCashDropBySocioTier(
            string zoneCode,
            int pedType,
            int pedMoney,
            bool isGangOrSecurity,
            NpcSocioTier expectedTier,
            int minDrop,
            int maxDrop)
        {
            NpcSocioTier tier = NpcProfileClassifier.ClassifySocioTier(zoneCode, pedType, pedMoney, isGangOrSecurity);
            Assert.Equal(expectedTier, tier);

            for (int seed = 1; seed <= 40; seed++)
            {
                var target = new NpcTrackedState
                {
                    PedHandle = 500 + seed,
                    SocioTier = tier,
                    HasBeenExtorted = false
                };

                ExtortionResolution res = NpcExtortionEvaluator.EvaluateExtortion(
                    target,
                    tier,
                    playerHasFirearm: true,
                    hasNearbyAlliesOrCops: false,
                    seed: seed);

                Assert.True(res.IsEligible);
                if (res.Reaction == ExtortionReaction.Surrender)
                {
                    Assert.InRange(res.DropAmount, minDrop, maxDrop);
                }
                else
                {
                    Assert.Equal(0, res.DropAmount);
                }
            }
        }

        [Fact]
        public void NpcExtortionEvaluator_WeightsArmedVsUnarmed_AndRejectsAlreadyExtortedTargets()
        {
            int gangUnarmedNonSurrenders = 0;
            int civArmedSurrenders = 0;

            for (int seed = 1; seed <= 100; seed++)
            {
                var gangTarget = new NpcTrackedState
                {
                    PedHandle = 1000 + seed,
                    SocioTier = NpcSocioTier.HostileGang,
                    HasWeapon = true
                };
                ExtortionResolution gangRes = NpcExtortionEvaluator.EvaluateExtortion(
                    gangTarget, NpcSocioTier.HostileGang, playerHasFirearm: false, hasNearbyAlliesOrCops: false, seed: seed);
                if (gangRes.Reaction != ExtortionReaction.Surrender)
                {
                    gangUnarmedNonSurrenders++;
                }

                var civTarget = new NpcTrackedState
                {
                    PedHandle = 2000 + seed,
                    SocioTier = NpcSocioTier.Mid,
                    HasWeapon = false
                };
                ExtortionResolution civRes = NpcExtortionEvaluator.EvaluateExtortion(
                    civTarget, NpcSocioTier.Mid, playerHasFirearm: true, hasNearbyAlliesOrCops: false, seed: seed);
                if (civRes.Reaction == ExtortionReaction.Surrender)
                {
                    civArmedSurrenders++;
                }
            }

            Assert.True(gangUnarmedNonSurrenders >= 85);
            Assert.True(civArmedSurrenders >= 65);

            var extorted = new NpcTrackedState
            {
                PedHandle = 3001,
                SocioTier = NpcSocioTier.High,
                HasBeenExtorted = true
            };
            ExtortionResolution blocked = NpcExtortionEvaluator.EvaluateExtortion(
                extorted, NpcSocioTier.High, playerHasFirearm: true, hasNearbyAlliesOrCops: false, seed: 42);
            Assert.False(blocked.IsEligible);
            Assert.Equal(0, blocked.DropAmount);
        }
    }
}
