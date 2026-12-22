using System;
using System.Collections.Generic;
using EvoV.Interiors;
using Xunit;

namespace EvoV.Tests.Interiors
{
    public class InteriorSystemTests
    {
        [Fact]
        public void InteriorCatalog_ContainsValidLowEndApartmentTestEntry()
        {
            Assert.NotEmpty(InteriorCatalog.All);

            InteriorSpec apt = InteriorCatalog.FindById(InteriorCatalog.LowEndApartmentId);
            Assert.NotNull(apt);
            Assert.Same(InteriorCatalog.DefaultTestApartment, apt);
            Assert.True(apt.IsValid());
            Assert.Equal(InteriorEntryMode.Teleport, apt.EntryMode);
            Assert.Equal(InteriorCategory.Safehouse, apt.Category);
            Assert.Equal(261.4586f, apt.InteriorPosition.X, 3);
            Assert.Equal(-998.8196f, apt.InteriorPosition.Y, 3);
            Assert.Equal(-99.00863f, apt.InteriorPosition.Z, 3);
            Assert.NotEmpty(apt.DisabledEntitySets);
            Assert.Contains("Studio_Lo_Strip_A", apt.DisabledEntitySets);
            Assert.Contains("Studio_Lo_Booze_A", apt.DisabledEntitySets);
            Assert.Contains("Studio_Lo_Smoke_A", apt.DisabledEntitySets);
        }

        [Fact]
        public void InteriorCatalog_AllEntriesAreValidWithUniqueIds()
        {
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (InteriorSpec spec in InteriorCatalog.All)
            {
                Assert.NotNull(spec);
                Assert.True(spec.IsValid(), $"Interior '{spec.Id}' should be valid.");
                Assert.True(seenIds.Add(spec.Id), $"Duplicate interior ID '{spec.Id}'.");
            }
        }

        [Fact]
        public void InteriorCatalog_ContainsAllPublicWalkInAndTeleportInteriors()
        {
            string[] expectedWalkInIds =
            {
                InteriorCatalog.SimeonDealershipId,
                InteriorCatalog.VangelicoJewelStoreId,
                InteriorCatalog.FibLobbyId,
                InteriorCatalog.LifeinvaderLobbyId,
                InteriorCatalog.LesterFactoryId,
                InteriorCatalog.CluckinBellFarmsId,
                InteriorCatalog.ONeilRanchFarmhouseId,
                InteriorCatalog.LostMcSafehouseId,
                InteriorCatalog.MaxRendaShopId,
                InteriorCatalog.VanillaUnicornStripClubId
            };

            foreach (string id in expectedWalkInIds)
            {
                InteriorSpec spec = InteriorCatalog.FindById(id);
                Assert.NotNull(spec);
                Assert.Equal(InteriorEntryMode.WalkIn, spec.EntryMode);
                Assert.Equal(InteriorCategory.Public, spec.Category);
                Assert.False(spec.RequiresMpMap, $"Walk-in interior '{id}' must not trigger global ON_ENTER_MP.");
                Assert.True(spec.HasIplRules || spec.HasEntitySetRules, $"Walk-in interior '{id}' must define IPL or entity-set rules.");
            }

            string[] expectedDoorSystemIds =
            {
                InteriorCatalog.SimeonDealershipId,
                InteriorCatalog.VangelicoJewelStoreId,
                InteriorCatalog.FibLobbyId,
                InteriorCatalog.LifeinvaderLobbyId,
                InteriorCatalog.LesterFactoryId,
                InteriorCatalog.CluckinBellFarmsId,
                InteriorCatalog.VanillaUnicornStripClubId
            };

            foreach (string id in expectedDoorSystemIds)
            {
                InteriorSpec spec = InteriorCatalog.FindById(id);
                Assert.NotNull(spec);
                Assert.NotEmpty(spec.UnlockedDoorSystemHashes);
                Assert.True(spec.HasDoorUnlockRules);
            }

            IReadOnlyList<InteriorSpec> walkIns = InteriorCatalog.GetByEntryMode(InteriorEntryMode.WalkIn);
            Assert.Equal(21, walkIns.Count); // 10 public walk-ins + 9 Ammu-Nation + 2 Gun Clubs

            IReadOnlyList<InteriorSpec> publicSpecs = InteriorCatalog.GetByCategory(InteriorCategory.Public);
            Assert.Equal(21, publicSpecs.Count); // 21 walk-ins
        }

        [Fact]
        public void InteriorCatalog_SimeonAndLester_DefineExpectedEntitySetRules()
        {
            InteriorSpec simeon = InteriorCatalog.FindById(InteriorCatalog.SimeonDealershipId);
            Assert.NotNull(simeon);
            Assert.Contains("shr_int", simeon.RequiredIpls);
            Assert.Contains(simeon.DefaultEntitySets, e => e.Name == "csr_beforeMission");
            Assert.Contains(simeon.DefaultEntitySets, e => e.Name == "shutter_open");
            Assert.Contains("shutter_closed", simeon.DisabledEntitySets);

            InteriorSpec lester = InteriorCatalog.FindById(InteriorCatalog.LesterFactoryId);
            Assert.NotNull(lester);
            Assert.Contains("id2_14_during_door", lester.RequiredIpls);
            Assert.Contains("id2_14_during1", lester.RequiredIpls);
            Assert.Contains("V_53_Agency_Blueprint", lester.DisabledEntitySets);
            Assert.Contains("v_53_agency _overalls", lester.DisabledEntitySets);
        }

        [Fact]
        public void InteriorCatalog_FindById_HandlesMissingAndCaseInsensitiveIds()
        {
            Assert.Null(InteriorCatalog.FindById(null));
            Assert.Null(InteriorCatalog.FindById("   "));
            Assert.Null(InteriorCatalog.FindById("non_existent_interior"));

            InteriorSpec found = InteriorCatalog.FindById(InteriorCatalog.LowEndApartmentId.ToUpperInvariant());
            Assert.NotNull(found);
            Assert.Equal(InteriorCatalog.LowEndApartmentId, found.Id);
        }

        [Fact]
        public void InteriorCatalog_DoorRangeChecks_MatchExteriorAndExitPointsAndIgnoreWalkIns()
        {
            InteriorSpec apt = InteriorCatalog.DefaultTestApartment;

            InteriorSpec nearExterior = InteriorCatalog.FindExteriorDoorInRange(
                apt.ExteriorEntryPosition.X + 0.5f,
                apt.ExteriorEntryPosition.Y,
                apt.ExteriorEntryPosition.Z);
            Assert.Same(apt, nearExterior);

            InteriorSpec farExterior = InteriorCatalog.FindExteriorDoorInRange(
                apt.ExteriorEntryPosition.X + 10f,
                apt.ExteriorEntryPosition.Y,
                apt.ExteriorEntryPosition.Z);
            Assert.Null(farExterior);

            // Standing directly on a Walk-In interior coordinate must not trigger teleport door prompt
            InteriorSpec simeon = InteriorCatalog.FindById(InteriorCatalog.SimeonDealershipId);
            Assert.Null(InteriorCatalog.FindExteriorDoorInRange(
                simeon.ExteriorEntryPosition.X,
                simeon.ExteriorEntryPosition.Y,
                simeon.ExteriorEntryPosition.Z));

            Assert.True(InteriorCatalog.IsWithinExitRange(
                apt,
                apt.InteriorExitPosition.X,
                apt.InteriorExitPosition.Y + 0.5f,
                apt.InteriorExitPosition.Z));

            Assert.False(InteriorCatalog.IsWithinExitRange(
                apt,
                apt.InteriorSpawnPosition.X,
                apt.InteriorSpawnPosition.Y,
                apt.InteriorSpawnPosition.Z));
        }

        [Fact]
        public void InteriorSpec_IsValid_RejectsEmptyMetadataOrNonFiniteCoordinates()
        {
            var validPoint = new InteriorPoint3(1f, 2f, 3f);
            var invalidPoint = new InteriorPoint3(float.NaN, 2f, 3f);

            var missingId = new InteriorSpec("", "Test", InteriorEntryMode.Teleport, validPoint, 0f, validPoint, validPoint, 0f, validPoint);
            var nanCoord = new InteriorSpec("test_id", "Test", InteriorEntryMode.Teleport, invalidPoint, 0f, validPoint, validPoint, 0f, validPoint);

            Assert.False(missingId.IsValid());
            Assert.False(nanCoord.IsValid());
        }

        [Fact]
        public void WalkInInteriorTracker_TracksIplsAndProximityEntitySetSyncWithHysteresis()
        {
            var tracker = new WalkInInteriorTracker();
            InteriorSpec simeon = InteriorCatalog.FindById(InteriorCatalog.SimeonDealershipId);
            Assert.NotNull(simeon);

            // IPL tracking
            Assert.False(tracker.IplsApplied);
            tracker.RecordIplRemoved("rc12b_default");
            tracker.RecordIplRequested("rc12b_hospitalinterior");
            tracker.MarkIplsApplied();
            Assert.True(tracker.IplsApplied);
            Assert.Contains("rc12b_default", tracker.RemovedIpls);
            Assert.Contains("rc12b_hospitalinterior", tracker.RequestedIpls);

            // Throttling
            Assert.True(tracker.ShouldRunProximitySync(1000));
            tracker.MarkProximitySyncRan(1000);
            Assert.False(tracker.ShouldRunProximitySync(1500));
            Assert.True(tracker.ShouldRunProximitySync(2000));

            // Inside radius -> needs apply until marked synced
            Assert.True(tracker.EvaluateProximityEntitySetSync(
                simeon,
                simeon.InteriorPosition.X + 10f,
                simeon.InteriorPosition.Y,
                simeon.InteriorPosition.Z,
                out bool within));
            Assert.True(within);
            Assert.True(tracker.NeedsEntitySetApply(simeon.Id, 7170));

            tracker.MarkEntitySetSynced(simeon.Id, 7170);
            Assert.False(tracker.NeedsEntitySetApply(simeon.Id, 7170));

            // Different interior handle -> needs re-apply
            Assert.True(tracker.NeedsEntitySetApply(simeon.Id, 7171));
            tracker.MarkEntitySetSynced(simeon.Id, 7170);

            // Slightly outside activation radius but within hysteresis -> keeps synced cache
            float hysteresisEdge = simeon.WalkInActivationRadiusMeters + 10f;
            Assert.False(tracker.EvaluateProximityEntitySetSync(
                simeon,
                simeon.InteriorPosition.X + hysteresisEdge,
                simeon.InteriorPosition.Y,
                simeon.InteriorPosition.Z,
                out within));
            Assert.False(within);
            Assert.False(tracker.NeedsEntitySetApply(simeon.Id, 7170));

            // Far outside activation radius + hysteresis -> clears cache so next visit re-syncs
            float farDistance = simeon.WalkInActivationRadiusMeters + WalkInInteriorTracker.ExitHysteresisMeters + 10f;
            Assert.False(tracker.EvaluateProximityEntitySetSync(
                simeon,
                simeon.InteriorPosition.X + farDistance,
                simeon.InteriorPosition.Y,
                simeon.InteriorPosition.Z,
                out within));
            Assert.True(tracker.NeedsEntitySetApply(simeon.Id, 7170));

            // Reset clears all state
            tracker.Reset();
            Assert.False(tracker.IplsApplied);
            Assert.Empty(tracker.RequestedIpls);
            Assert.Empty(tracker.RemovedIpls);
            Assert.Equal(0, tracker.SyncedEntitySetCount);
        }

        [Fact]
        public void WalkInInteriorTracker_DoorUnlockThrottlingAndRangeCheck_WorksAsExpected()
        {
            var tracker = new WalkInInteriorTracker();
            InteriorSpec simeon = InteriorCatalog.FindById(InteriorCatalog.SimeonDealershipId);
            InteriorSpec farmhouse = InteriorCatalog.FindById(InteriorCatalog.ONeilRanchFarmhouseId);
            Assert.NotNull(simeon);
            Assert.NotNull(farmhouse);

            Assert.True(tracker.ShouldRunDoorUnlock(1000));
            tracker.MarkDoorUnlockRan(1000);
            Assert.False(tracker.ShouldRunDoorUnlock(1500));
            Assert.True(tracker.ShouldRunDoorUnlock(1750));

            Assert.True(tracker.IsWithinDoorUnlockRange(
                simeon,
                simeon.InteriorPosition.X + 10f,
                simeon.InteriorPosition.Y,
                simeon.InteriorPosition.Z));

            Assert.False(tracker.IsWithinDoorUnlockRange(
                simeon,
                simeon.InteriorPosition.X + simeon.DoorUnlockRadiusMeters + 20f,
                simeon.InteriorPosition.Y,
                simeon.InteriorPosition.Z));

            // Interiors without door rules are excluded from door unlock sweep
            Assert.False(tracker.IsWithinDoorUnlockRange(
                farmhouse,
                farmhouse.InteriorPosition.X,
                farmhouse.InteriorPosition.Y,
                farmhouse.InteriorPosition.Z));

            // Verify critical fake/shut IPL removals from InteriorsV reference
            Assert.Contains("fakeint", simeon.RemovedIpls);
            Assert.Contains("fakeint_lod", simeon.RemovedIpls);
            Assert.Contains("facelobbyfake", InteriorCatalog.FindById(InteriorCatalog.LifeinvaderLobbyId).RemovedIpls);
            Assert.Contains("bh1_16_doors_shut", InteriorCatalog.FindById(InteriorCatalog.MaxRendaShopId).RemovedIpls);
        }

        [Fact]
        public void TransitionStateMachine_EnterAndExitFlow_CompletesCleanlyAndPreventsSpam()
        {
            var sm = new InteriorTransitionStateMachine();
            InteriorSpec apt = InteriorCatalog.DefaultTestApartment;

            Assert.False(sm.IsTransitioning);
            Assert.False(sm.IsInsideInterior);
            Assert.False(sm.TryBeginExit(1000));

            // Start entering
            Assert.True(sm.TryBeginEnter(apt, 1000));
            Assert.True(sm.IsTransitioning);
            Assert.Equal(InteriorTransitionPhase.FadingOut, sm.Phase);
            Assert.Equal(InteriorTransitionDirection.Entering, sm.Direction);

            // Spam prevented while transitioning
            Assert.False(sm.TryBeginEnter(apt, 1100));
            Assert.False(sm.TryBeginExit(1100));

            // Still fading out
            Assert.Equal(InteriorTransitionAction.None, sm.Step(1200, isScreenFadedOut: false, isScreenFadingIn: false, isTargetReady: false));
            Assert.Equal(InteriorTransitionPhase.FadingOut, sm.Phase);

            // Fade-out complete -> prepare & teleport
            Assert.Equal(InteriorTransitionAction.PrepareAndTeleportToInterior, sm.Step(1450, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: false));
            Assert.Equal(InteriorTransitionPhase.LoadingTarget, sm.Phase);

            // Waiting for interior/collision ready
            Assert.Equal(InteriorTransitionAction.PollTargetStreaming, sm.Step(1600, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: false));

            // Target ready -> finish load & fade in
            Assert.Equal(InteriorTransitionAction.FinishLoadAndFadeIn, sm.Step(1750, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: true));
            Assert.Equal(InteriorTransitionPhase.FadingIn, sm.Phase);
            Assert.Same(apt, sm.ActiveInterior);

            // Still fading in
            Assert.Equal(InteriorTransitionAction.None, sm.Step(1900, isScreenFadedOut: false, isScreenFadingIn: true, isTargetReady: true));

            // Fade in complete -> Idle
            Assert.Equal(InteriorTransitionAction.Completed, sm.Step(2200, isScreenFadedOut: false, isScreenFadingIn: false, isTargetReady: true));
            Assert.False(sm.IsTransitioning);
            Assert.True(sm.IsInsideInterior);

            // Cooldown prevents immediate re-trigger
            Assert.True(sm.IsInCooldown(2500));
            Assert.False(sm.TryBeginExit(2500));

            // After cooldown -> exit flow
            long exitStart = 2200 + InteriorTransitionStateMachine.TransitionCooldownMs;
            Assert.True(sm.TryBeginExit(exitStart));
            Assert.Equal(InteriorTransitionDirection.Exiting, sm.Direction);
            Assert.Equal(InteriorTransitionAction.TeleportToExterior, sm.Step(exitStart + 450, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: false));
            Assert.Equal(InteriorTransitionAction.FinishLoadAndFadeIn, sm.Step(exitStart + 600, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: true));
            Assert.Null(sm.ActiveInterior);
            Assert.Equal(InteriorTransitionAction.Completed, sm.Step(exitStart + 1050, isScreenFadedOut: false, isScreenFadingIn: false, isTargetReady: true));
            Assert.False(sm.IsInsideInterior);
        }

        [Fact]
        public void TransitionStateMachine_TimeoutsGuaranteeCompletionEvenIfFlagsNeverFlip()
        {
            var sm = new InteriorTransitionStateMachine();
            InteriorSpec apt = InteriorCatalog.DefaultTestApartment;

            Assert.True(sm.TryBeginEnter(apt, 1000));

            // Fade out timeout
            long t1 = 1000 + InteriorTransitionStateMachine.FadeOutTimeoutMs;
            Assert.Equal(InteriorTransitionAction.PrepareAndTeleportToInterior, sm.Step(t1, isScreenFadedOut: false, isScreenFadingIn: false, isTargetReady: false));

            // Enter load timeout
            long t2 = t1 + InteriorTransitionStateMachine.EnterLoadTimeoutMs;
            Assert.Equal(InteriorTransitionAction.FinishLoadAndFadeIn, sm.Step(t2, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: false));

            // Fade in timeout
            long t3 = t2 + InteriorTransitionStateMachine.FadeInTimeoutMs;
            Assert.Equal(InteriorTransitionAction.Completed, sm.Step(t3, isScreenFadedOut: true, isScreenFadingIn: true, isTargetReady: false));
            Assert.Equal(InteriorTransitionPhase.Idle, sm.Phase);
        }

        [Fact]
        public void TransitionStateMachine_ForceAbort_SignalsFadeInRecoveryWhenStuckOrTransitioning()
        {
            var sm = new InteriorTransitionStateMachine();
            InteriorSpec apt = InteriorCatalog.DefaultTestApartment;

            // Idle and clear screen -> no fade-in recovery needed
            Assert.False(sm.ForceAbort(clearActiveInterior: false, isScreenFadedOut: false, isScreenFadingOut: false));

            // Transitioning -> must request recovery fade-in and reset to Idle
            Assert.True(sm.TryBeginEnter(apt, 1000));
            Assert.True(sm.ForceAbort(clearActiveInterior: true, isScreenFadedOut: false, isScreenFadingOut: true));
            Assert.Equal(InteriorTransitionPhase.Idle, sm.Phase);
            Assert.Null(sm.ActiveInterior);

            // Idle but screen faded out externally -> still signals recovery fade-in
            Assert.True(sm.ForceAbort(clearActiveInterior: false, isScreenFadedOut: true, isScreenFadingOut: false));
        }

        [Fact]
        public void TransitionStateMachine_RejectsWalkInModeForTeleportFlow()
        {
            var sm = new InteriorTransitionStateMachine();
            var pt = new InteriorPoint3(10f, 20f, 30f);
            var walkInSpec = new InteriorSpec("walkin_shop", "Walk-In Shop", InteriorEntryMode.WalkIn, pt, 0f, pt, pt, 0f, pt);

            Assert.False(sm.TryBeginEnter(walkInSpec, 1000));
            Assert.Equal(InteriorTransitionPhase.Idle, sm.Phase);
        }
    }
}
