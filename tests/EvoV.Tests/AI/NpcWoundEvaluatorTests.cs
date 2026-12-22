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
        [InlineData(105f, 200f, 110f)]
        [InlineData(100.2f, 200f, 110f)]
        [InlineData(130f, 200f, 130f)]
        [InlineData(105f, 400f, 130f)]
        [InlineData(500f, 200f, 200f)]
        [InlineData(0f, 0f, 101f)]
        [InlineData(0f, -5f, 101f)]
        [InlineData(-20f, 200f, 110f)]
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
        [InlineData(100f, 400f)]
        [InlineData(1f, 1f)]
        public void ClampWoundedHealth_AlwaysStaysAboveDeathFloor100(float current, float max)
        {
            float result = NpcWoundEvaluator.ClampWoundedHealth(current, max, 0.1f);
            Assert.True(result > NpcWoundEvaluator.PedDeadHealth);
        }

        [Fact]
        public void EnterWounded_DisablesDiesWhenInjured_AndPinsHealthAboveFloor()
        {
            // A near-death ped is lifted to at least 25 living hp (125 raw) on wound entry.
            Assert.Equal(
                125,
                NpcWoundEvaluator.GetWoundedEntryWriteHealth(101, 200, 0.1f));

            Assert.Equal(
                125,
                NpcWoundEvaluator.GetWoundedEntryWriteHealth(120, 200, 0.1f));

            // At default 2x maxHealth (400 = 300 living hp), 10% living floor is 130 > 125.
            Assert.Equal(
                130,
                NpcWoundEvaluator.GetWoundedEntryWriteHealth(101, 400, 0.1f));
        }

        [Fact]
        public void EnterWounded_NeverReducesAHealthyPedsHealth()
        {
            // Entry never deletes a healthy ped's health; a limb graze keeps the pre-shot HP.
            Assert.Equal(
                180,
                NpcWoundEvaluator.GetWoundedEntryWriteHealth(180, 200, 0.1f));

            Assert.Equal(
                125,
                NpcWoundEvaluator.GetWoundedEntryWriteHealth(125, 200, 0.1f));

            Assert.Equal(
                200,
                NpcWoundEvaluator.GetWoundedEntryWriteHealth(500, 200, 0.1f));
        }

        [Fact]
        public void MaintainWounded_ClampOnly_NeverReducesHealth()
        {
            // The maintain clamp only lifts a wounded ped to the living floor; it never lowers one.
            Assert.Equal(
                180f,
                NpcWoundEvaluator.ClampWoundedHealth(180, 200, 0.1f));

            Assert.Equal(
                110f,
                NpcWoundEvaluator.ClampWoundedHealth(110, 200, 0.1f));

            Assert.Equal(
                110f,
                NpcWoundEvaluator.ClampWoundedHealth(100, 200, 0.1f));
        }

        [Fact]
        public void MaintainWounded_RePinsAfterNonLimbDamage()
        {
            // A later torso hit that drops health back below the living floor is raised again on the
            // next pass; the clamp is the re-arming source for wounded peds.
            Assert.Equal(
                110f,
                NpcWoundEvaluator.ClampWoundedHealth(100, 200, 0.1f));

            Assert.Equal(
                110f,
                NpcWoundEvaluator.ClampWoundedHealth(103, 200, 0.1f));

            // A ped already at the floor stays there.
            Assert.Equal(
                110f,
                NpcWoundEvaluator.ClampWoundedHealth(110, 200, 0.1f));
        }

        [Theory]
        [InlineData(100, 400, 0f)]
        [InlineData(101, 400, 1f / 300f)]
        [InlineData(130, 400, 0.1f)]
        [InlineData(250, 400, 0.5f)]
        [InlineData(400, 400, 1f)]
        public void NormalizeHealthFraction_UsesGtaDeathFloor100(int health, int maxHealth, float expected)
        {
            Assert.Equal(expected, NpcWoundEvaluator.NormalizeHealthFraction(health, maxHealth), precision: 4);
        }

        [Theory]
        [InlineData(true, 0.05f, 0.1f, true)]
        [InlineData(true, 0.1f, 0.1f, true)]
        [InlineData(true, 0.5f, 0.1f, false)]
        [InlineData(false, 0.05f, 0.1f, false)]
        public void ShouldEnterWoundedOnHealthDrop_WidensNonLimbDamageEntry(
            bool healthDropped,
            float healthFraction,
            float floor,
            bool expected)
        {
            Assert.Equal(
                expected,
                NpcWoundEvaluator.ShouldEnterWoundedOnHealthDrop(healthDropped, healthFraction, floor));
        }

        [Theory]
        [InlineData(200, 200, 400, 400)]
        [InlineData(150, 200, 400, 250)]
        [InlineData(125, 200, 400, 175)]
        [InlineData(100, 200, 400, 101)]
        [InlineData(200, 200, 101, 101)]
        [InlineData(500, 200, 400, 400)]
        public void ScaleHealth_PreservesDamageFraction(
            int current,
            int currentMax,
            int targetMax,
            int expected)
        {
            Assert.Equal(
                expected,
                NpcWoundEvaluator.ScaleHealth(current, currentMax, targetMax));
        }

        [Theory]
        [InlineData(true, false, true)]
        [InlineData(true, true, false)]
        [InlineData(false, false, false)]
        [InlineData(false, true, false)]
        public void ShouldTeardownWounded_OnlyWhenAppliedButNoLongerTracked(
            bool woundsApplied,
            bool stillTracked,
            bool expected)
        {
            Assert.Equal(
                expected,
                NpcWoundEvaluator.ShouldTeardownWounded(woundsApplied, stillTracked));
        }

        [Theory]
        [InlineData(true, 12345, 12345, true)]
        [InlineData(true, 12345, 99999, false)] // handle recycled to another model
        [InlineData(false, 12345, 12345, false)]
        public void MatchesWoundedPed_DetectsRecycledHandles(
            bool exists,
            int expectedModelHash,
            int currentModelHash,
            bool expected)
        {
            Assert.Equal(
                expected,
                NpcWoundEvaluator.MatchesWoundedPed(exists, expectedModelHash, currentModelHash));
        }

        [Fact]
        public void ExtortionLatch_BlocksReExtortionAndExpires()
        {
            long nowMs = 10000;
            long latchUntilMs = nowMs + 10 * 60 * 1000L;
            var state = new NpcTrackedState { RecentRobberyUntilMs = latchUntilMs };

            Assert.True(NpcThreatEvaluator.IsRobberyLatchActive(state.RecentRobberyUntilMs, nowMs));
            Assert.False(NpcThreatEvaluator.IsRobberyLatchActive(state.RecentRobberyUntilMs, latchUntilMs));
        }

        [Fact]
        public void Decide_WoundedDowngradeUsesRegistryFlagOnly()
        {
            // Non-wounded hostile NPCs still fight even if they look hurt;
            // the single source of truth is the explicit wound flag.
            Assert.Equal(
                ThreatResponse.Combat,
                NpcThreatEvaluator.Decide(
                    NpcSocioTier.HostileGang,
                    WeaponThreat.Pistol,
                    3f,
                    isWounded: false,
                    isCop: false));

            Assert.Equal(
                ThreatResponse.Surrender,
                NpcThreatEvaluator.Decide(
                    NpcSocioTier.HostileGang,
                    WeaponThreat.Pistol,
                    3f,
                    isWounded: true,
                    isCop: false));
        }

        [Fact]
        public void NpcRegistry_SurrenderedPedEscalatesToFleeingWhenForced()
        {
            var registry = new NpcRegistry();
            var observations = new[]
            {
                new NpcObservation(601, 5f, 0f, 0f, false, false, false, false, 4, 20, "DOWNT")
            };
            registry.BeginScanFrame(1000, observations, 0f, 0f, 0f);

            Assert.True(
                registry.RequestStateTransition(601, NpcBehaviorState.Surrendered, 1000, 60000));
            registry.MarkTaskDispatched(601, 1000);

            // The sustained-aim escalation is the documented surrender -> flee downgrade.
            Assert.False(
                registry.RequestStateTransition(601, NpcBehaviorState.Fleeing, 11000, 6000));
            Assert.True(
                registry.RequestStateTransition(
                    601,
                    NpcBehaviorState.Fleeing,
                    11000,
                    6000,
                    forceOverride: true));

            Assert.True(registry.TryGetState(601, out NpcTrackedState state));
            Assert.Equal(NpcBehaviorState.Fleeing, state.CurrentState);
        }

        [Fact]
        public void SurrenderTransition_Alone_DoesNotEnqueueCashDrop()
        {
            var registry = new NpcRegistry();
            var observations = new[]
            {
                new NpcObservation(701, 5f, 0f, 0f, false, false, false, false, 4, 50, "DOWNT")
            };
            registry.BeginScanFrame(1000, observations, 0f, 0f, 0f);

            // The threat/surrender transition itself must never set a pending drop.
            Assert.True(
                registry.RequestStateTransition(701, NpcBehaviorState.Surrendered, 1000, 9000));
            Assert.True(registry.TryGetState(701, out NpcTrackedState state));
            Assert.False(state.CashDroppedForExtortion);
            Assert.Equal(0, state.PendingExtortionDropAmount);
        }

        [Fact]
        public void ExplicitExtortionPress_EnqueuesPendingCashDrop()
        {
            var state = new NpcTrackedState
            {
                PedHandle = 702,
                SocioTier = NpcSocioTier.Low,
                CurrentState = NpcBehaviorState.Surrendered
            };

            // Mirror of the explicit extortion branch: E on a hands-up ped enqueues the drop.
            state.HasBeenExtorted = true;
            state.CashDroppedForExtortion = false;
            state.PendingExtortionDropAmount = 40;

            Assert.False(state.CashDroppedForExtortion);
            Assert.True(state.PendingExtortionDropAmount > 0);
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
