using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public class NpcRestrainTests
    {
        [Fact]
        public void RestrainSpec_MatchesExpectedAnimationSpecs()
        {
            Assert.Equal("mp_arrest_paired", NpcRestrainSpec.PlayerCuffAnimDict);
            Assert.Equal("cop_p2_back_right", NpcRestrainSpec.PlayerCuffAnimClip);
            Assert.Equal("mp_arresting", NpcRestrainSpec.NpcRestrainedAnimDict);
            Assert.Equal("idle", NpcRestrainSpec.NpcRestrainedAnimClip);
            Assert.Equal(49, NpcRestrainSpec.NpcRestrainedAnimFlag);
            Assert.Equal("mp_arresting", NpcRestrainSpec.PlayerUncuffAnimDict);
            Assert.Equal("a_uncuff", NpcRestrainSpec.PlayerUncuffAnimClip);
        }

        [Fact]
        public void EvaluateAction_AllowsRestrainOnSurrenderedOrWoundedAndUnrestrainOnRestrained()
        {
            var surrendered = new NpcTrackedState { CurrentState = NpcBehaviorState.Surrendered };
            var wounded = new NpcTrackedState { CurrentState = NpcBehaviorState.Fleeing, IsWounded = true };
            var restrained = new NpcTrackedState { CurrentState = NpcBehaviorState.Restrained };
            var idle = new NpcTrackedState { CurrentState = NpcBehaviorState.Idle };

            Assert.Equal(RestrainAction.Restrain, NpcRestrainSpec.EvaluateAction(surrendered, 1.5f));
            Assert.Equal(RestrainAction.Restrain, NpcRestrainSpec.EvaluateAction(wounded, 1.5f));
            Assert.Equal(RestrainAction.Unrestrain, NpcRestrainSpec.EvaluateAction(restrained, 1.5f));
            Assert.Equal(RestrainAction.None, NpcRestrainSpec.EvaluateAction(idle, 1.5f));
        }

        [Fact]
        public void EvaluateAction_RejectsCarriedDeadCopOrOutOfRange()
        {
            var carriedRestrained = new NpcTrackedState
            {
                CurrentState = NpcBehaviorState.Restrained,
                IsBeingCarried = true
            };
            var deadSurrendered = new NpcTrackedState
            {
                CurrentState = NpcBehaviorState.Surrendered,
                IsDeadOrInjured = true
            };
            var copSurrendered = new NpcTrackedState
            {
                CurrentState = NpcBehaviorState.Surrendered,
                IsCop = true
            };
            var farSurrendered = new NpcTrackedState
            {
                CurrentState = NpcBehaviorState.Surrendered
            };

            Assert.Equal(RestrainAction.None, NpcRestrainSpec.EvaluateAction(carriedRestrained, 1.0f));
            Assert.Equal(RestrainAction.None, NpcRestrainSpec.EvaluateAction(deadSurrendered, 1.0f));
            Assert.Equal(RestrainAction.None, NpcRestrainSpec.EvaluateAction(copSurrendered, 1.0f));
            Assert.Equal(RestrainAction.None, NpcRestrainSpec.EvaluateAction(farSurrendered, NpcRestrainSpec.RestrainInteractRangeMeters + 0.2f));
        }

        [Fact]
        public void NpcRegistry_RestrainedIgnoresSurrenderLockNeverExpiresAndBlocksOverrides()
        {
            var registry = new NpcRegistry();
            var alive = new[]
            {
                new NpcObservation(901, 1f, 0f, 0f, false, false, false, true, 4, 50, "DOWNT")
            };

            registry.BeginScanFrame(1000, alive, 0f, 0f, 0f);
            Assert.True(registry.RequestStateTransition(901, NpcBehaviorState.Surrendered, 1000, 30000));
            Assert.True(registry.TryGetState(901, out NpcTrackedState state));
            state.SurrenderLockedUntilMs = 31000;
            state.PendingPostSurrenderReport = true;

            // Transitioning from locked Surrendered -> Restrained must succeed and clear surrender timers.
            Assert.True(registry.RequestStateTransition(901, NpcBehaviorState.Restrained, 2000, 0, forceOverride: true));
            Assert.Equal(NpcBehaviorState.Restrained, state.CurrentState);
            Assert.Equal(0L, state.SurrenderLockedUntilMs);
            Assert.Equal(0L, state.StateExpiresAtMs);
            Assert.False(state.PendingPostSurrenderReport);

            // Must not expire to Idle even far in the future.
            registry.BeginScanFrame(900000, alive, 0f, 0f, 0f);
            Assert.Equal(NpcBehaviorState.Restrained, state.CurrentState);

            // Must reject all non-Restrained transitions even with forceOverride: true.
            Assert.False(registry.RequestStateTransition(901, NpcBehaviorState.Idle, 900100, 0, forceOverride: true));
            Assert.False(registry.RequestStateTransition(901, NpcBehaviorState.Fleeing, 900100, 15000, forceOverride: true));
            Assert.False(registry.RequestStateTransition(901, NpcBehaviorState.Combat, 900100, 15000, forceOverride: true));
            Assert.False(registry.RequestStateTransition(901, NpcBehaviorState.ReportingCrime, 900100, 8000, forceOverride: true));
            Assert.False(registry.RequestStateTransition(901, NpcBehaviorState.Surrendered, 900100, 15000, forceOverride: true));
            Assert.Equal(NpcBehaviorState.Restrained, state.CurrentState);
        }

        [Fact]
        public void NpcRegistry_ReleaseRestraintTransitionsToFleeingAndDeathClearsRestrained()
        {
            var registry = new NpcRegistry();
            var alive = new[]
            {
                new NpcObservation(902, 1f, 0f, 0f, false, false, false, false, 4, 20, "DOWNT"),
                new NpcObservation(903, 2f, 0f, 0f, false, false, false, false, 4, 20, "DOWNT")
            };

            registry.BeginScanFrame(1000, alive, 0f, 0f, 0f);
            Assert.False(registry.ReleaseRestraint(902, NpcBehaviorState.Fleeing, 1000, 25000));

            Assert.True(registry.RequestStateTransition(902, NpcBehaviorState.Restrained, 1000, 0, forceOverride: true));
            Assert.True(registry.ReleaseRestraint(902, NpcBehaviorState.Fleeing, 2000, 25000));
            Assert.True(registry.TryGetState(902, out NpcTrackedState released));
            Assert.Equal(NpcBehaviorState.Fleeing, released.CurrentState);
            Assert.Equal(27000L, released.StateExpiresAtMs);
            Assert.True(registry.NeedsTaskDispatch(902, out NpcBehaviorState dispatchState));
            Assert.Equal(NpcBehaviorState.Fleeing, dispatchState);

            // Death clears Restrained on 903.
            Assert.True(registry.RequestStateTransition(903, NpcBehaviorState.Restrained, 1000, 0, forceOverride: true));
            var dead903 = new[]
            {
                new NpcObservation(903, 2f, 0f, 0f, true, false, false, false, 4, 20, "DOWNT", isDead: true)
            };
            registry.BeginScanFrame(3000, dead903, 0f, 0f, 0f);
            Assert.True(registry.TryGetState(903, out NpcTrackedState deadState));
            Assert.Equal(NpcBehaviorState.Idle, deadState.CurrentState);
        }
    }
}
