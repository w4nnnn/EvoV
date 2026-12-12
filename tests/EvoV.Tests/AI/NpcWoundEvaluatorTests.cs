using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class NpcWoundEvaluatorTests
    {
        [Theory]
        [InlineData(NpcWoundEvaluator.SkelLThigh)]
        [InlineData(NpcWoundEvaluator.SkelRThigh)]
        [InlineData(NpcWoundEvaluator.SkelLCalf)]
        [InlineData(NpcWoundEvaluator.SkelRCalf)]
        [InlineData(NpcWoundEvaluator.SkelLFoot)]
        [InlineData(NpcWoundEvaluator.SkelRFoot)]
        [InlineData(NpcWoundEvaluator.SkelLUpperArm)]
        [InlineData(NpcWoundEvaluator.SkelRUpperArm)]
        [InlineData(NpcWoundEvaluator.SkelLForearm)]
        [InlineData(NpcWoundEvaluator.SkelRForearm)]
        [InlineData(NpcWoundEvaluator.SkelLHand)]
        [InlineData(NpcWoundEvaluator.SkelRHand)]
        public void IsLimbBone_RecognizesLegAndArmBones(int boneTag)
        {
            Assert.True(NpcWoundEvaluator.IsLimbBone(boneTag));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(31086)] // SKEL_Head
        [InlineData(24818)] // SKEL_Pelvis
        [InlineData(-1)]
        public void IsLimbBone_RejectsTorsoHeadAndUnknownBones(int boneTag)
        {
            Assert.False(NpcWoundEvaluator.IsLimbBone(boneTag));
        }

        [Theory]
        [InlineData(true, false, 0.5f, 0, false, false)]
        [InlineData(true, false, 0.05f, 0, false, true)]
        [InlineData(true, false, 0.1f, 0, false, true)]
        [InlineData(true, false, 0.5f, NpcWoundEvaluator.SkelLThigh, false, true)]
        [InlineData(true, false, 0.9f, NpcWoundEvaluator.SkelRForearm, false, true)]
        [InlineData(true, false, 0.5f, 31086, false, false)]
        [InlineData(true, false, 0.9f, 0, false, false)]
        [InlineData(false, false, 0.05f, NpcWoundEvaluator.SkelLThigh, false, false)]
        [InlineData(true, true, 0.05f, NpcWoundEvaluator.SkelLThigh, false, false)]
        [InlineData(true, false, 0.05f, NpcWoundEvaluator.SkelLThigh, true, false)]
        public void ShouldBecomeWounded_FollowsDecisionMatrix(
            bool alive,
            bool isCop,
            float healthFraction,
            int lastDamageBone,
            bool alreadyWounded,
            bool expected)
        {
            Assert.Equal(
                expected,
                NpcWoundEvaluator.ShouldBecomeWounded(
                    alive,
                    isCop,
                    healthFraction,
                    lastDamageBone,
                    alreadyWounded,
                    woundedHealthFloor: 0.1f));
        }

        [Fact]
        public void ShouldBecomeWounded_AlreadyWoundedIsIdempotent()
        {
            Assert.False(
                NpcWoundEvaluator.ShouldBecomeWounded(
                    alive: true,
                    isCop: false,
                    healthFraction: 0.01f,
                    lastDamageBone: NpcWoundEvaluator.SkelLCalf,
                    alreadyWounded: true,
                    woundedHealthFloor: 0.1f));
        }

        [Theory]
        [InlineData(0.0f, true)]
        [InlineData(0.1f, true)]
        [InlineData(0.1001f, false)]
        [InlineData(0.9f, false)]
        public void ShouldStayWounded_ReleasesAboveFloor(float healthFraction, bool expected)
        {
            Assert.Equal(expected, NpcWoundEvaluator.ShouldStayWounded(healthFraction, 0.1f));
        }

        [Theory]
        [InlineData(5f, 200f, 20f)]
        [InlineData(0.2f, 200f, 20f)]
        [InlineData(30f, 200f, 30f)]
        [InlineData(500f, 200f, 200f)]
        [InlineData(0f, 0f, 1f)]
        [InlineData(0f, -5f, 1f)]
        [InlineData(-20f, 200f, 20f)]
        public void ClampWoundedHealth_RespectsFloorAndMax(float current, float max, float expected)
        {
            Assert.Equal(
                expected,
                NpcWoundEvaluator.ClampWoundedHealth(current, max, 0.1f));
        }

        [Theory]
        [InlineData(0f, 0f)]
        [InlineData(0f, 200f)]
        [InlineData(-100f, 150f)]
        [InlineData(1f, 1f)]
        public void ClampWoundedHealth_NeverReturnsAtOrBelowHalf(float current, float max)
        {
            float result = NpcWoundEvaluator.ClampWoundedHealth(current, max, 0.1f);
            Assert.True(result > 0.5f);
        }

        [Fact]
        public void NpcRegistry_WoundedNpcRejectsCombatEvenWhenForced()
        {
            var registry = new NpcRegistry();
            var observations = new[]
            {
                new NpcObservation(301, 5f, 0f, 0f, false, false, true, true, 4, 20, "DOWNT")
            };
            registry.BeginScanFrame(1000, observations, 0f, 0f, 0f);

            Assert.True(registry.TryGetState(301, out NpcTrackedState state));
            state.IsWounded = true;

            Assert.False(
                registry.RequestStateTransition(
                    301,
                    NpcBehaviorState.Combat,
                    1000,
                    9000,
                    forceOverride: true));

            state.IsWounded = false;
            Assert.True(
                registry.RequestStateTransition(
                    301,
                    NpcBehaviorState.Combat,
                    1000,
                    9000,
                    forceOverride: true));
        }

        [Fact]
        public void NpcRegistry_SurrenderLockHoldsAgainstOverridesAndExpiry()
        {
            var registry = new NpcRegistry();
            var observations = new[]
            {
                new NpcObservation(401, 5f, 0f, 0f, false, false, false, false, 4, 20, "DOWNT")
            };
            registry.BeginScanFrame(1000, observations, 0f, 0f, 0f);

            Assert.True(registry.TryGetState(401, out NpcTrackedState state));
            state.IsWounded = true;
            state.SurrenderLockedUntilMs = 21000;

            Assert.True(
                registry.RequestStateTransition(
                    401,
                    NpcBehaviorState.Surrendered,
                    1000,
                    9000,
                    forceOverride: true));
            registry.MarkTaskDispatched(401, 1000);
            Assert.False(registry.NeedsTaskDispatch(401, out _));

            // Lock keeps the NPC surrendered past its normal 9 s state expiry.
            registry.BeginScanFrame(12000, observations, 0f, 0f, 0f);
            Assert.True(registry.TryGetState(401, out state));
            Assert.Equal(NpcBehaviorState.Surrendered, state.CurrentState);
            Assert.True(state.IsSurrenderLocked(12000));

            // Any lower-priority transition is rejected, even when force-overridden.
            Assert.False(
                registry.RequestStateTransition(
                    401,
                    NpcBehaviorState.Fleeing,
                    12000,
                    6000,
                    forceOverride: true));

            // Once the lock lapses, the normal expiry ladder applies again.
            registry.BeginScanFrame(22000, observations, 0f, 0f, 0f);
            Assert.True(registry.TryGetState(401, out state));
            Assert.Equal(NpcBehaviorState.Idle, state.CurrentState);
            Assert.True(
                registry.RequestStateTransition(
                    401,
                    NpcBehaviorState.Fleeing,
                    22000,
                    6000));
        }
    }
}
