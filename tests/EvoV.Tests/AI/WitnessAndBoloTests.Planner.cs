using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed partial class WitnessAndBoloTests
    {
        [Fact]
        public void BoloPatrolPlanner_GeneratesDistinctPerimeterWaypoints_AndAdvancesOnArrivalOrStall()
        {
            var wp0Unit0 = BoloPatrolPlanner.ComputePatrolWaypoint(100f, 200f, 30f, unitIndex: 0, waypointIndex: 0);
            var wp1Unit0 = BoloPatrolPlanner.ComputePatrolWaypoint(100f, 200f, 30f, unitIndex: 0, waypointIndex: 1);
            var wp2Unit0 = BoloPatrolPlanner.ComputePatrolWaypoint(100f, 200f, 30f, unitIndex: 0, waypointIndex: 2);
            var wp1Unit1 = BoloPatrolPlanner.ComputePatrolWaypoint(100f, 200f, 30f, unitIndex: 1, waypointIndex: 1);

            float dist0 = Distance2D(100f, 200f, wp0Unit0.X, wp0Unit0.Y);
            float dist1 = Distance2D(100f, 200f, wp1Unit0.X, wp1Unit0.Y);
            float dist1Unit1 = Distance2D(100f, 200f, wp1Unit1.X, wp1Unit1.Y);

            Assert.InRange(dist0, 0f, 3f);
            Assert.InRange(dist1, 28f, 47f);
            Assert.InRange(dist1Unit1, 28f, 47f);
            Assert.True(Distance2D(wp1Unit0.X, wp1Unit0.Y, wp2Unit0.X, wp2Unit0.Y) > 10f);
            Assert.True(Distance2D(wp1Unit0.X, wp1Unit0.Y, wp1Unit1.X, wp1Unit1.Y) > 10f);

            // Mid-walk (15m away, 2s elapsed) -> stay on current waypoint
            Assert.False(BoloPatrolPlanner.ShouldAdvanceWaypoint(wp1Unit0.X + 15f, wp1Unit0.Y, wp1Unit0.X, wp1Unit0.Y, lastDispatchedMs: 1000, nowMs: 3000));

            // Arrived (<= 6.5m) -> advance
            Assert.True(BoloPatrolPlanner.ShouldAdvanceWaypoint(wp1Unit0.X + 4f, wp1Unit0.Y, wp1Unit0.X, wp1Unit0.Y, lastDispatchedMs: 1000, nowMs: 3000));

            // Stalled (>= 8000ms) -> advance
            Assert.True(BoloPatrolPlanner.ShouldAdvanceWaypoint(wp1Unit0.X + 20f, wp1Unit0.Y, wp1Unit0.X, wp1Unit0.Y, lastDispatchedMs: 1000, nowMs: 9200));
        }

        [Fact]
        public void BoloPatrolPlanner_ArrivesAtScene_OnArrivalOrStall_AndDespawnsAfterDepart()
        {
            // Arrived: within 5m radius -> true
            Assert.True(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 5f, 0f, lastDispatchedMs: 1000, nowMs: 2000));
            // Outside 5m radius + not stalled -> false
            Assert.False(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 6f, 0f, lastDispatchedMs: 1000, nowMs: 2000));
            // Far + not stalled -> false
            Assert.False(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 50f, 0f, lastDispatchedMs: 1000, nowMs: 2000));
            // Far + stalled (>= ApproachStallMs) -> true
            Assert.True(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 50f, 0f, lastDispatchedMs: 1000, nowMs: 11001));
            // lastDispatchedMs <= 0 -> true (dispatch immediately)
            Assert.True(BoloPatrolPlanner.ShouldArriveAtScene(0f, 0f, 50f, 0f, lastDispatchedMs: 0, nowMs: 500));

            // Despawn: reached despawn -> true
            Assert.True(BoloPatrolPlanner.ShouldDespawnAfterDepart(0f, 0f, 5f, 0f, departedMs: 1000, nowMs: 2000));
            // Far + not stalled -> false
            Assert.False(BoloPatrolPlanner.ShouldDespawnAfterDepart(0f, 0f, 200f, 0f, departedMs: 1000, nowMs: 5000));
            // Far + stalled (>= DepartStallMs) -> true
            Assert.True(BoloPatrolPlanner.ShouldDespawnAfterDepart(0f, 0f, 200f, 0f, departedMs: 1000, nowMs: 13001));
        }

        [Fact]
        public void BoloPatrolPlanner_ShouldArriveAtSceneWithProgress_ResetsStallOnRealProgress_AndCapsAtMaxDuration()
        {
            float bestDistSq = -1f;
            long lastProgressMs = 0;

            // 78m away at t=1000: initializes tracking, does not arrive.
            Assert.False(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(78f, 0f, 0f, 0f, ref bestDistSq, ref lastProgressMs, startedMs: 1000, nowMs: 1000));
            // Making steady progress at t=11000 (30m away, >10s since start): still moving -> false.
            Assert.False(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(30f, 0f, 0f, 0f, ref bestDistSq, ref lastProgressMs, startedMs: 1000, nowMs: 11000));
            // Small 0.5m jitter at t=21001 (>=10s since lastProgressMs=11000): stalled -> true.
            Assert.True(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(29.5f, 0f, 0f, 0f, ref bestDistSq, ref lastProgressMs, startedMs: 1000, nowMs: 21001));

            // Continuous slow progress exceeding ApproachMaxDurationMs (30000ms) -> true.
            float best2 = -1f;
            long prog2 = 0;
            Assert.False(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(78f, 0f, 0f, 0f, ref best2, ref prog2, startedMs: 1000, nowMs: 1000));
            Assert.False(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(50f, 0f, 0f, 0f, ref best2, ref prog2, startedMs: 1000, nowMs: 16000));
            Assert.True(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(20f, 0f, 0f, 0f, ref best2, ref prog2, startedMs: 1000, nowMs: 31001));

            // Within 5m -> true immediately.
            float best3 = -1f;
            long prog3 = 0;
            Assert.True(BoloPatrolPlanner.ShouldArriveAtSceneWithProgress(4.5f, 0f, 0f, 0f, ref best3, ref prog3, startedMs: 1000, nowMs: 1200));
        }

        [Fact]
        public void BoloPatrolPlanner_DpoCarWaypoint_UsesLargerRadiusAndStallWindow()
        {
            var w0 = BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(100f, 200f, 30f, 225f, 0);
            Assert.InRange(Distance2D(100f, 200f, w0.X, w0.Y), 224f, 226f);

            // 15m from waypoint at 10s elapsed -> arrives (within 18m).
            Assert.True(BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint(w0.X + 15f, w0.Y, w0.X, w0.Y, lastDispatchedMs: 1000, nowMs: 11000));
            // 50m from waypoint at 10s elapsed -> keeps driving (stall window is 25s, not 8s).
            Assert.False(BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint(w0.X + 50f, w0.Y, w0.X, w0.Y, lastDispatchedMs: 1000, nowMs: 11000));
            // 50m from waypoint at 26s elapsed -> stalled, advances.
            Assert.True(BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint(w0.X + 50f, w0.Y, w0.X, w0.Y, lastDispatchedMs: 1000, nowMs: 26001));
        }

        [Fact]
        public void BoloPatrolPlanner_ResolveRelocatePhase_ReApproachesWhenDriverInCar()
        {
            // Pursuit-boarded unit (phase was Exiting or SweepingOnFoot, driver is back in car) -> re-approach.
            Assert.Equal(PatrolCarPhase.Approaching, BoloPatrolPlanner.ResolveRelocatePhase(PatrolCarPhase.SweepingOnFoot, driverInCar: true, passengerInCar: true));
            Assert.Equal(PatrolCarPhase.Approaching, BoloPatrolPlanner.ResolveRelocatePhase(PatrolCarPhase.Exiting, driverInCar: true, passengerInCar: false));

            // Only passenger seated while driver on foot -> finish exiting.
            Assert.Equal(PatrolCarPhase.Exiting, BoloPatrolPlanner.ResolveRelocatePhase(PatrolCarPhase.SweepingOnFoot, driverInCar: false, passengerInCar: true));

            // Both on foot -> stay on foot.
            Assert.Equal(PatrolCarPhase.SweepingOnFoot, BoloPatrolPlanner.ResolveRelocatePhase(PatrolCarPhase.SweepingOnFoot, driverInCar: false, passengerInCar: false));

            // Departing stays departing.
            Assert.Equal(PatrolCarPhase.Departing, BoloPatrolPlanner.ResolveRelocatePhase(PatrolCarPhase.Departing, driverInCar: true, passengerInCar: true));
        }

        [Fact]
        public void BoloPatrolPlanner_VisionCone_RejectsBehindAndWideSide_AllowsFrontAndClose()
        {
            // Facing +Y (0, 1): target directly ahead -> true
            Assert.True(BoloPatrolPlanner.IsWithinVisionCone(0f, 1f, 0f, 15f, 15f));
            // Facing +Y: target at 45 deg -> true (dot ~ 0.707 >= 0.50)
            Assert.True(BoloPatrolPlanner.IsWithinVisionCone(0f, 1f, 10f, 10f, 14.14f));
            // Facing +Y: target directly to the side (90 deg, 10m away) -> false
            Assert.False(BoloPatrolPlanner.IsWithinVisionCone(0f, 1f, 10f, 0f, 10f));
            // Facing +Y: target behind -> false
            Assert.False(BoloPatrolPlanner.IsWithinVisionCone(0f, 1f, 0f, -10f, 10f));
            // Very close (<= 3.5m) even behind -> true (proximity awareness)
            Assert.True(BoloPatrolPlanner.IsWithinVisionCone(0f, 1f, 0f, -3f, 3f));
        }

        [Fact]
        public void BoloPatrolPlanner_CopSightingStreak_RequiresSustainedLosAtRange_ImmediateUpClose()
        {
            long firstSeenMs = 0;

            // At 20m (far, unarmed): first tick starts timer, not confirmed yet
            Assert.False(BoloPatrolPlanner.UpdateCopSightingStreak(hasClearLos: true, distanceMeters: 20f, holdingFirearm: false, fastEscalation: false, ref firstSeenMs, nowMs: 1000));
            // 600ms later (< 900ms required at 20m) -> still false
            Assert.False(BoloPatrolPlanner.UpdateCopSightingStreak(hasClearLos: true, distanceMeters: 20f, holdingFirearm: false, fastEscalation: false, ref firstSeenMs, nowMs: 1600));
            // 900ms later -> confirmed!
            Assert.True(BoloPatrolPlanner.UpdateCopSightingStreak(hasClearLos: true, distanceMeters: 20f, holdingFirearm: false, fastEscalation: false, ref firstSeenMs, nowMs: 1900));

            // LOS breaks -> resets streak
            Assert.False(BoloPatrolPlanner.UpdateCopSightingStreak(hasClearLos: false, distanceMeters: 20f, holdingFirearm: false, fastEscalation: false, ref firstSeenMs, nowMs: 2100));
            Assert.Equal(0L, firstSeenMs);

            // Medium distance (12m): requires 600ms
            Assert.False(BoloPatrolPlanner.UpdateCopSightingStreak(hasClearLos: true, distanceMeters: 12f, holdingFirearm: false, fastEscalation: false, ref firstSeenMs, nowMs: 3000));
            Assert.True(BoloPatrolPlanner.UpdateCopSightingStreak(hasClearLos: true, distanceMeters: 12f, holdingFirearm: false, fastEscalation: false, ref firstSeenMs, nowMs: 3600));

            // Very close (<= 6m) or firearm <= 18m: immediate confirmation on first tick
            long closeSeenMs = 0;
            Assert.True(BoloPatrolPlanner.UpdateCopSightingStreak(hasClearLos: true, distanceMeters: 5.5f, holdingFirearm: false, fastEscalation: false, ref closeSeenMs, nowMs: 4000));
            long gunSeenMs = 0;
            Assert.True(BoloPatrolPlanner.UpdateCopSightingStreak(hasClearLos: true, distanceMeters: 15f, holdingFirearm: true, fastEscalation: false, ref gunSeenMs, nowMs: 5000));
        }

        [Fact]
        public void BoloPatrolPlanner_ShouldUseLivePursuitTracking_FalseWhenStarsGreyedOrZero()
        {
            Assert.True(BoloPatrolPlanner.ShouldUseLivePursuitTracking(vanillaWantedLevel: 1, starsGreyedOut: false));
            Assert.False(BoloPatrolPlanner.ShouldUseLivePursuitTracking(vanillaWantedLevel: 1, starsGreyedOut: true));
            Assert.False(BoloPatrolPlanner.ShouldUseLivePursuitTracking(vanillaWantedLevel: 0, starsGreyedOut: false));
        }

        [Fact]
        public void BoloPatrolPlanner_EvaluateApproach_OnlyArrivesNearCenter_SignalsStalledFarOutside()
        {
            float bestDistSq = -1f;
            long lastProgressMs = 0;

            // Within 5m -> ArrivedAtCenter immediately
            Assert.Equal(
                ApproachOutcome.ArrivedAtCenter,
                BoloPatrolPlanner.EvaluateApproach(4f, 0f, 0f, 0f, ref bestDistSq, ref lastProgressMs, startedMs: 1000, nowMs: 1200));

            // Stalled at 65m away (outside 60m radius) -> StalledFar, NEVER ArrivedAtCenter!
            float farBest = -1f;
            long farProg = 0;
            Assert.Equal(
                ApproachOutcome.KeepDriving,
                BoloPatrolPlanner.EvaluateApproach(65f, 0f, 0f, 0f, ref farBest, ref farProg, startedMs: 1000, nowMs: 1000));
            Assert.Equal(
                ApproachOutcome.StalledFar,
                BoloPatrolPlanner.EvaluateApproach(64.5f, 0f, 0f, 0f, ref farBest, ref farProg, startedMs: 1000, nowMs: 11001));

            // Stalled at 12m away (inside tight center fallback <= 15m) -> ArrivedAtCenter
            float nearBest = -1f;
            long nearProg = 0;
            Assert.Equal(
                ApproachOutcome.KeepDriving,
                BoloPatrolPlanner.EvaluateApproach(12f, 0f, 0f, 0f, ref nearBest, ref nearProg, startedMs: 1000, nowMs: 1000));
            Assert.Equal(
                ApproachOutcome.ArrivedAtCenter,
                BoloPatrolPlanner.EvaluateApproach(11.8f, 0f, 0f, 0f, ref nearBest, ref nearProg, startedMs: 1000, nowMs: 11001));
        }

        [Fact]
        public void BoloPatrolPlanner_EvaluateApproach_KeepsDrivingPastMaxDurationWhileProgressing_StallsOnlyWhenStopped()
        {
            // Progressing beyond ApproachMaxDurationMs (30000ms) from a far police station -> KeepDriving.
            float best = -1f;
            long prog = 0;
            Assert.Equal(
                ApproachOutcome.KeepDriving,
                BoloPatrolPlanner.EvaluateApproach(400f, 0f, 0f, 0f, ref best, ref prog, startedMs: 1000, nowMs: 45000));
            Assert.Equal(
                ApproachOutcome.KeepDriving,
                BoloPatrolPlanner.EvaluateApproach(100f, 0f, 0f, 0f, ref best, ref prog, startedMs: 1000, nowMs: 60000));
            Assert.Equal(
                ApproachOutcome.KeepDriving,
                BoloPatrolPlanner.EvaluateApproach(50f, 0f, 0f, 0f, ref best, ref prog, startedMs: 1000, nowMs: 100001));

            // Same far unit, but no distance progress for ApproachStallMs -> StalledFar.
            Assert.Equal(
                ApproachOutcome.StalledFar,
                BoloPatrolPlanner.EvaluateApproach(50f, 0f, 0f, 0f, ref best, ref prog, startedMs: 1000, nowMs: 100001 + BoloPatrolPlanner.ApproachStallMs));
        }

        [Fact]
        public void BoloPatrolPlanner_IsWithinArrivalRadius_IgnoresStall()
        {
            // Inside radius -> true regardless of time
            Assert.True(BoloPatrolPlanner.IsWithinArrivalRadius(0f, 0f, 5f, 0f));
            // Outside radius -> false (no stall fallback, unlike ShouldArriveAtScene)
            Assert.False(BoloPatrolPlanner.IsWithinArrivalRadius(0f, 0f, 50f, 0f));
            Assert.False(BoloPatrolPlanner.IsWithinArrivalRadius(0f, 0f, 9f, 0f));
        }

        [Fact]
        public void BoloPatrolPlanner_ComputeRadiusPatrolWaypoint_CirclesRadius()
        {
            var w0 = BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(100f, 200f, 30f, 45f, 0);
            var w2 = BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(100f, 200f, 30f, 45f, 2);

            Assert.InRange(Distance2D(100f, 200f, w0.X, w0.Y), 44f, 46f);
            Assert.InRange(Distance2D(100f, 200f, w2.X, w2.Y), 44f, 46f);
            Assert.True(Math.Abs(w0.X - w2.X) > 1f || Math.Abs(w0.Y - w2.Y) > 1f);
        }

        [Fact]
        public void BoloPatrolPlanner_ComputePredictedEvasionAnchor_ProjectsAndClampsCorrectly()
        {
            // Car heading east (unnormalized dir 3,0) at 20 m/s for 4s: effective=15 m/s -> 60m east
            PatrolWaypoint carAnchor = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                100f, 200f, 30f, dirX: 3f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f);
            Assert.InRange(carAnchor.X, 159.5f, 160.5f);
            Assert.InRange(carAnchor.Y, 199.9f, 200.1f);
            Assert.Equal(30f, carAnchor.Z);

            // Clamps elapsedSeconds < 0 to 0, and > 14s / max lead to MaxCarLeadMeters (160m)
            PatrolWaypoint negAnchor = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                100f, 200f, 30f, dirX: 1f, dirY: 0f, speedMps: 30f, inVehicle: true, elapsedSeconds: -5f);
            Assert.InRange(negAnchor.X, 99.9f, 100.1f);

            PatrolWaypoint maxCar = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                100f, 200f, 30f, dirX: 1f, dirY: 0f, speedMps: 40f, inVehicle: true, elapsedSeconds: 30f);
            Assert.InRange(maxCar.X, 259.5f, 260.5f);

            // Foot clamps max lead to MaxFootLeadMeters (45m)
            PatrolWaypoint maxFoot = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                0f, 0f, 10f, dirX: 0f, dirY: 1f, speedMps: 8f, inVehicle: false, elapsedSeconds: 20f);
            Assert.InRange(maxFoot.Y, 44.5f, 45.5f);

            // Stationary (0,0) returns lastSeen without NaN
            PatrolWaypoint still = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                10f, 20f, 30f, dirX: 0f, dirY: 0f, speedMps: 0f, inVehicle: false, elapsedSeconds: 5f);
            Assert.Equal(10f, still.X);
            Assert.Equal(20f, still.Y);
        }

        [Fact]
        public void BoloPatrolPlanner_ComputeEvasionSearchWaypoint_FansForwardOrSpiralsWhenStationary()
        {
            // Directed: wp0 equals anchor; wp1..wp4 spread forward and symmetrically left/right
            PatrolWaypoint anchor = BoloPatrolPlanner.ComputePredictedEvasionAnchor(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f);
            PatrolWaypoint wp0 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f, waypointIndex: 0);
            Assert.Equal(anchor.X, wp0.X);
            Assert.Equal(anchor.Y, wp0.Y);

            PatrolWaypoint wp2 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f, waypointIndex: 2); // +35 deg
            PatrolWaypoint wp3 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f, waypointIndex: 3); // -35 deg
            Assert.True(wp2.X > anchor.X);
            Assert.InRange(wp2.Y + wp3.Y, -0.1f, 0.1f);

            // Cycle 1 (wp 9) has wider spread than cycle 0 (wp 1)
            PatrolWaypoint wp1 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f, waypointIndex: 1);
            PatrolWaypoint wp9 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 1f, dirY: 0f, speedMps: 20f, inVehicle: true, elapsedSeconds: 4f, waypointIndex: 9);
            Assert.True(Distance2D(anchor.X, anchor.Y, wp9.X, wp9.Y) > Distance2D(anchor.X, anchor.Y, wp1.X, wp1.Y));

            // Stationary: spiral starts at inner ring (~18m car / ~10m foot) and expands on ring 1 (~35m / ~22m)
            PatrolWaypoint carRing0 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 0f, dirY: 0f, speedMps: 0f, inVehicle: true, elapsedSeconds: 5f, waypointIndex: 0);
            PatrolWaypoint carRing1 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 0f, dirY: 0f, speedMps: 0f, inVehicle: true, elapsedSeconds: 5f, waypointIndex: 6);
            Assert.InRange(Distance2D(0f, 0f, carRing0.X, carRing0.Y), 17.5f, 18.5f);
            Assert.InRange(Distance2D(0f, 0f, carRing1.X, carRing1.Y), 34.5f, 35.5f);

            PatrolWaypoint footRing0 = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                0f, 0f, 0f, dirX: 0f, dirY: 0f, speedMps: 0f, inVehicle: false, elapsedSeconds: 5f, waypointIndex: 0);
            Assert.InRange(Distance2D(0f, 0f, footRing0.X, footRing0.Y), 9.5f, 10.5f);
        }

        [Fact]
        public void BoloPatrolPlanner_EvaluateDpoCarStep_ReissuesOnEarlyStallAndAdvancesOnArrivalOrMaxStall()
        {
            float bestDistSq = -1f;
            long lastProgressMs = 0;

            // 1. Initial un-dispatched state -> AdvanceWaypoint and reset progress tracking
            Assert.Equal(DpoCarStepAction.AdvanceWaypoint,
                BoloPatrolPlanner.EvaluateDpoCarStep(0f, 0f, 100f, 0f, lastDispatchedMs: 0, ref bestDistSq, ref lastProgressMs, nowMs: 1000));
            Assert.Equal(-1f, bestDistSq);
            Assert.Equal(1000L, lastProgressMs);

            // 2. First check at 100m -> initializes bestDistSq, KeepDriving
            Assert.Equal(DpoCarStepAction.KeepDriving,
                BoloPatrolPlanner.EvaluateDpoCarStep(0f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 1200));

            // 3. Steady progress (moves 10m closer) -> KeepDriving and updates bestDistSq/lastProgressMs
            Assert.Equal(DpoCarStepAction.KeepDriving,
                BoloPatrolPlanner.EvaluateDpoCarStep(10f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 3000));
            Assert.Equal(3000L, lastProgressMs);

            // 4. Stalled (< 2.5m progress for >= 4500ms, still < 25s) -> ReissueTask & refreshes lastProgressMs
            Assert.Equal(DpoCarStepAction.ReissueTask,
                BoloPatrolPlanner.EvaluateDpoCarStep(11f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 7600));
            Assert.Equal(7600L, lastProgressMs);

            // 5. Immediately after reissue -> KeepDriving (does not spam ReissueTask)
            Assert.Equal(DpoCarStepAction.KeepDriving,
                BoloPatrolPlanner.EvaluateDpoCarStep(11f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 8000));

            // 6. Clock safety (nowMs < lastProgressMs) -> KeepDriving
            Assert.Equal(DpoCarStepAction.KeepDriving,
                BoloPatrolPlanner.EvaluateDpoCarStep(11f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 5000));

            // 7. Arrival within 18m -> AdvanceWaypoint
            Assert.Equal(DpoCarStepAction.AdvanceWaypoint,
                BoloPatrolPlanner.EvaluateDpoCarStep(85f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 9000));

            // 8. Total stall >= 25000ms -> AdvanceWaypoint
            Assert.Equal(DpoCarStepAction.AdvanceWaypoint,
                BoloPatrolPlanner.EvaluateDpoCarStep(50f, 0f, 100f, 0f, lastDispatchedMs: 1000, ref bestDistSq, ref lastProgressMs, nowMs: 26001));
        }
    }
}
