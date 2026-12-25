using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public class NpcCarryEvaluatorTests
    {
        [Theory]
        [InlineData(true, false, true, false, CarryPose.Shoulder)]  // live + surrendered
        [InlineData(true, true, false, false, CarryPose.Shoulder)]  // live + wounded
        [InlineData(true, true, true, false, CarryPose.Shoulder)]   // live + wounded + surrendered
        [InlineData(false, false, false, true, CarryPose.Shoulder)] // dead (unified shoulder carry)
        [InlineData(false, true, false, true, CarryPose.Shoulder)]  // dead dominates stale wound flag
        [InlineData(false, false, true, true, CarryPose.Shoulder)]  // dead dominates stale surrender flag
        [InlineData(true, false, false, false, CarryPose.None)]     // live but neither surrendered nor wounded
        [InlineData(false, false, false, false, CarryPose.None)]    // not alive and not dead
        [InlineData(true, true, true, true, CarryPose.None)]        // contradictory alive + dead
        public void ChoosePose_ReturnsExpectedPose(
            bool isAlive,
            bool isWounded,
            bool isSurrendered,
            bool isDead,
            CarryPose expected)
        {
            Assert.Equal(
                expected,
                NpcCarryEvaluator.ChoosePose(isAlive, isWounded, isSurrendered, isDead));
        }

        [Fact]
        public void CanCarry_AcceptsFullyEligiblePed()
        {
            Assert.True(NpcCarryEvaluator.CanCarry(
                pedExists: true,
                isPlayerDriving: false,
                alreadyCarrying: false,
                isBeingCarried: false,
                isInVehicle: false,
                distanceMeters: 1.0f,
                hasValidPose: true,
                maxDistanceMeters: 1.8f));
        }

        [Theory]
        [InlineData(false, false, false, false, false, 1.0f, true, 1.8f)]   // ped missing
        [InlineData(true, true, false, false, false, 1.0f, true, 1.8f)]     // player driving
        [InlineData(true, false, true, false, false, 1.0f, true, 1.8f)]     // already carrying
        [InlineData(true, false, false, true, false, 1.0f, true, 1.8f)]     // already being carried
        [InlineData(true, false, false, false, true, 1.0f, true, 1.8f)]     // target in vehicle
        [InlineData(true, false, false, false, false, 1.0f, false, 1.8f)]   // no valid pose
        public void CanCarry_RejectsEachIneligibleFlag(
            bool pedExists,
            bool isPlayerDriving,
            bool alreadyCarrying,
            bool isBeingCarried,
            bool isInVehicle,
            float distanceMeters,
            bool hasValidPose,
            float maxDistanceMeters)
        {
            Assert.False(NpcCarryEvaluator.CanCarry(
                pedExists,
                isPlayerDriving,
                alreadyCarrying,
                isBeingCarried,
                isInVehicle,
                distanceMeters,
                hasValidPose,
                maxDistanceMeters));
        }

        [Theory]
        [InlineData(1.79f, true)]
        [InlineData(1.8f, true)]    // inclusive boundary
        [InlineData(1.81f, false)]
        [InlineData(-0.1f, false)]  // invalid negative distance
        [InlineData(float.NaN, false)]
        [InlineData(float.PositiveInfinity, false)]
        public void CanCarry_EnforcesDistanceBoundary(float distanceMeters, bool expected)
        {
            Assert.Equal(
                expected,
                NpcCarryEvaluator.CanCarry(
                    pedExists: true,
                    isPlayerDriving: false,
                    alreadyCarrying: false,
                    isBeingCarried: false,
                    isInVehicle: false,
                    distanceMeters: distanceMeters,
                    hasValidPose: true,
                    maxDistanceMeters: 1.8f));
        }

        [Fact]
        public void CanCarry_RejectsNonPositiveMaxDistance()
        {
            Assert.False(NpcCarryEvaluator.CanCarry(
                pedExists: true,
                isPlayerDriving: false,
                alreadyCarrying: false,
                isBeingCarried: false,
                isInVehicle: false,
                distanceMeters: 0.5f,
                hasValidPose: true,
                maxDistanceMeters: 0f));
        }

        [Fact]
        public void ChoosePose_RejectsLiveCopEvenWhenSurrendered()
        {
            Assert.Equal(
                CarryPose.None,
                NpcCarryEvaluator.ChoosePose(true, false, true, false, isCop: true));
        }

        [Fact]
        public void ChoosePose_AllowsDeadCopToBeShouldered()
        {
            Assert.Equal(
                CarryPose.Shoulder,
                NpcCarryEvaluator.ChoosePose(false, false, false, true, isCop: true));
        }

        [Fact]
        public void CanCarry_RejectsActiveCop()
        {
            Assert.False(NpcCarryEvaluator.CanCarry(
                pedExists: true,
                isPlayerDriving: false,
                alreadyCarrying: false,
                isBeingCarried: false,
                isInVehicle: false,
                distanceMeters: 1.0f,
                hasValidPose: true,
                maxDistanceMeters: 1.8f,
                isCop: true));
        }

        [Theory]
        [InlineData(true, 12345, 12345, true)]   // same model still carried
        [InlineData(true, 12345, 99999, false)]  // handle recycled to another model
        [InlineData(false, 12345, 12345, false)] // ped despawned
        public void MatchesCarriedBody_DetectsRecycledHandles(
            bool exists,
            int expectedModelHash,
            int currentModelHash,
            bool expected)
        {
            Assert.Equal(
                expected,
                NpcCarryEvaluator.MatchesCarriedBody(exists, expectedModelHash, currentModelHash));
        }

        [Fact]
        public void NpcRegistry_BeingCarriedSuppressesTaskDispatchUntilCleared()
        {
            var registry = new NpcRegistry();
            var observations = new[]
            {
                new NpcObservation(701, 1f, 0f, 0f, false, false, false, false, 4, 10, "DOWNT")
            };

            registry.BeginScanFrame(1000, observations, 0f, 0f, 0f);
            Assert.True(
                registry.RequestStateTransition(
                    701,
                    NpcBehaviorState.Surrendered,
                    1000,
                    9000,
                    forceOverride: true));

            // Fresh state needs a task before carry begins.
            Assert.True(registry.NeedsTaskDispatch(701, out NpcBehaviorState pending));
            Assert.Equal(NpcBehaviorState.Surrendered, pending);

            registry.SetBeingCarried(701, true);
            Assert.True(registry.IsBeingCarried(701));
            Assert.False(registry.NeedsTaskDispatch(701, out _));

            registry.SetBeingCarried(701, false);
            Assert.False(registry.IsBeingCarried(701));
            Assert.True(registry.NeedsTaskDispatch(701, out _));
        }

        [Fact]
        public void NpcRegistry_BeingCarriedIsClearedWhenPedDiesOrIsPruned()
        {
            var registry = new NpcRegistry();
            var alive = new[]
            {
                new NpcObservation(801, 1f, 0f, 0f, false, false, false, false, 4, 10, "DOWNT")
            };
            registry.BeginScanFrame(1000, alive, 0f, 0f, 0f);
            registry.SetBeingCarried(801, true);
            Assert.True(registry.IsBeingCarried(801));

            // A dead observation clears the flag and then prunes the tracked entry.
            var dead = new[]
            {
                new NpcObservation(801, 1f, 0f, 0f, true, false, false, false, 4, 10, "DOWNT", isDead: true)
            };
            registry.BeginScanFrame(1200, dead, 0f, 0f, 0f);

            // A dead observation clears the carry flag; the tracked entry may persist until
            // the next unseen scan, but it must no longer report as carried.
            Assert.True(registry.TryGetState(801, out NpcTrackedState deadState));
            Assert.False(deadState.IsBeingCarried);
            Assert.False(registry.IsBeingCarried(801));
        }

        [Fact]
        public void ChoosePose_AllowsLiveRestrainedCivilianAndRejectsLiveRestrainedCop()
        {
            Assert.Equal(
                CarryPose.Shoulder,
                NpcCarryEvaluator.ChoosePose(
                    isAlive: true,
                    isWounded: false,
                    isSurrendered: false,
                    isDead: false,
                    isCop: false,
                    isRestrained: true));

            Assert.Equal(
                CarryPose.None,
                NpcCarryEvaluator.ChoosePose(
                    isAlive: true,
                    isWounded: false,
                    isSurrendered: false,
                    isDead: false,
                    isCop: true,
                    isRestrained: true));
        }

        [Theory]
        [InlineData(true, false, false, false, false, false)]  // normal walking
        [InlineData(false, false, false, false, false, true)]  // player missing
        [InlineData(true, true, false, false, false, true)]    // player dead
        [InlineData(true, false, true, false, false, true)]    // player entered vehicle
        [InlineData(true, false, false, true, false, true)]    // player ragdolled
        [InlineData(true, false, false, false, true, true)]    // player entered water
        public void ShouldAutoDrop_TriggersOnInvalidDeadVehicleRagdollOrWater(
            bool playerExists,
            bool playerIsDead,
            bool playerInVehicle,
            bool playerIsRagdoll,
            bool playerInWater,
            bool expected)
        {
            Assert.Equal(
                expected,
                NpcCarryEvaluator.ShouldAutoDrop(
                    playerExists,
                    playerIsDead,
                    playerInVehicle,
                    playerIsRagdoll,
                    playerInWater));
        }

        [Theory]
        [InlineData(true, 1.3f, true, 1.4f, CarryVehicleTargetKind.None)]           // both > 1.2m
        [InlineData(true, 0.8f, true, 1.1f, CarryVehicleTargetKind.Trunk)]          // trunk closer within 1.2m
        [InlineData(true, 1.1f, true, 0.7f, CarryVehicleTargetKind.PassengerSeat)]  // passenger door closer within 1.2m
        [InlineData(false, 0.5f, true, 1.0f, CarryVehicleTargetKind.PassengerSeat)] // no trunk, passenger valid
        [InlineData(true, 1.2f, false, 0.4f, CarryVehicleTargetKind.Trunk)]         // boundary 1.2m trunk valid
        [InlineData(true, 1.21f, false, 0.4f, CarryVehicleTargetKind.None)]         // just beyond 1.2m rejected
        public void ResolveClosestVehicleTarget_Enforces1Point2MeterMutuallyExclusiveRule(
            bool hasTrunk,
            float trunkDist,
            bool hasPassenger,
            float passengerDist,
            CarryVehicleTargetKind expected)
        {
            Assert.Equal(
                expected,
                NpcCarryEvaluator.ResolveClosestVehicleTarget(hasTrunk, trunkDist, hasPassenger, passengerDist));
        }

        [Fact]
        public void BuildCarryMenuOptions_IsMutuallyExclusiveBetweenTrunkAndPassengerSeat()
        {
            CarryActionOption[] noneOpts = NpcCarryEvaluator.BuildCarryMenuOptions(CarryVehicleTargetKind.None, false, false);
            Assert.Single(noneOpts);
            Assert.Equal(CarryActionType.DropBody, noneOpts[0].Action);
            Assert.Equal("Turunkan", noneOpts[0].Title);

            CarryActionOption[] trunkOpts = NpcCarryEvaluator.BuildCarryMenuOptions(CarryVehicleTargetKind.Trunk, trunkIsOpen: false, trunkHasBody: false);
            Assert.Equal(3, trunkOpts.Length);
            Assert.Equal(CarryActionType.DropBody, trunkOpts[0].Action);
            Assert.Equal(CarryActionType.PutInTrunk, trunkOpts[1].Action);
            Assert.Equal("Ke Bagasi", trunkOpts[1].Title);
            Assert.Equal(CarryActionType.ToggleTrunk, trunkOpts[2].Action);
            Assert.Equal("Buka Bagasi", trunkOpts[2].Title);

            CarryActionOption[] passengerOpts = NpcCarryEvaluator.BuildCarryMenuOptions(CarryVehicleTargetKind.PassengerSeat, trunkIsOpen: false, trunkHasBody: false);
            Assert.Equal(2, passengerOpts.Length);
            Assert.Equal(CarryActionType.DropBody, passengerOpts[0].Action);
            Assert.Equal(CarryActionType.PutInPassengerSeat, passengerOpts[1].Action);
            Assert.Equal("Ke Kursi", passengerOpts[1].Title);
        }

        [Fact]
        public void BuildTrunkMenuOptions_IncludesTakeFromTrunkOnlyWhenOccupied()
        {
            CarryActionOption[] emptyClosed = NpcCarryEvaluator.BuildTrunkMenuOptions(trunkIsOpen: false, trunkHasBody: false);
            Assert.Single(emptyClosed);
            Assert.Equal(CarryActionType.ToggleTrunk, emptyClosed[0].Action);
            Assert.Equal("Buka Bagasi", emptyClosed[0].Title);

            CarryActionOption[] occupiedOpen = NpcCarryEvaluator.BuildTrunkMenuOptions(trunkIsOpen: true, trunkHasBody: true);
            Assert.Equal(2, occupiedOpen.Length);
            Assert.Equal(CarryActionType.TakeFromTrunk, occupiedOpen[0].Action);
            Assert.Equal("Keluarkan", occupiedOpen[0].Title);
            Assert.Equal(CarryActionType.ToggleTrunk, occupiedOpen[1].Action);
            Assert.Equal("Tutup Bagasi", occupiedOpen[1].Title);
        }
    }
}
