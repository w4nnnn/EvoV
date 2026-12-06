using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class WitnessAndBoloTests
    {
        private static SuspectAppearanceSnapshot MakeFootAppearance(
            int mask = 0,
            int top = 15,
            int pants = 21,
            int hat = -1,
            int glasses = -1,
            uint modelHash = 0x705E61F2u)
        {
            return new SuspectAppearanceSnapshot(
                modelHash: modelHash,
                maskDrawable: mask,
                topDrawable: top,
                topTexture: 0,
                pantsDrawable: pants,
                pantsTexture: 0,
                hatProp: hat,
                glassesProp: glasses,
                wasInVehicle: false,
                vehicleHandle: 0,
                vehicleModelHash: 0,
                vehiclePrimaryColor: 0,
                vehiclePlate: string.Empty);
        }

        private static SuspectAppearanceSnapshot MakeVehicleAppearance(
            int vehicleHandle,
            uint vehicleModel = 0x11223344u,
            int color = 5,
            string plate = "EVOV01",
            int mask = 0,
            int top = 15,
            int hat = -1)
        {
            return new SuspectAppearanceSnapshot(
                modelHash: 0x705E61F2u,
                maskDrawable: mask,
                topDrawable: top,
                topTexture: 0,
                pantsDrawable: 21,
                pantsTexture: 0,
                hatProp: hat,
                glassesProp: -1,
                wasInVehicle: true,
                vehicleHandle: vehicleHandle,
                vehicleModelHash: vehicleModel,
                vehiclePrimaryColor: color,
                vehiclePlate: plate);
        }

        [Fact]
        public void ReportCrime_WithNoWitnesses_LeavesBoloIdleAndSuppressesWanted()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance();

            engine.ReportCrime(1000, CrimeEventKind.Gunfire, 10f, 20f, 30f, app, Array.Empty<WitnessCandidate>(), enableWanted: true);

            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.Equal(0, engine.ActiveWitnessPedHandle);
            Assert.False(engine.ShouldAllowVanillaWanted(true));
        }

        [Fact]
        public void WitnessGraceWindow_CompletesToInvestigating_OrCancelsOnIntimidateEscapeOrDeath()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var witness = new WitnessCandidate(pedHandle: 301, x: 18f, y: 20f, z: 30f, isAlive: true, isCop: false, hasClearLos: true, distanceToCrimeMeters: 8f, isIntimidatedOrBroken: false);

            // 1. Report -> Witness enters 7.0s timer; interrupts when player intimidates within 10m (IsIntimidatedOrBroken)
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            Assert.Equal(301, engine.ActiveWitnessPedHandle);

            var brokenWitness = new WitnessCandidate(301, 18f, 20f, 30f, isAlive: true, isCop: false, hasClearLos: true, distanceToCrimeMeters: 8f, isIntimidatedOrBroken: true);
            engine.Update(3000, isCreatorOpen: false, enableWanted: true, vanillaWantedLevel: 0, 12f, 20f, 30f, true, app, brokenWitness, Array.Empty<CopLosObservation>());
            Assert.Equal(0, engine.ActiveWitnessPedHandle);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);

            // 2. New report interrupted when player runs > 55m away from witness
            engine.ReportCrime(4000, CrimeEventKind.Assault, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            Assert.Equal(301, engine.ActiveWitnessPedHandle);
            engine.Update(6000, false, true, 0, 90f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(0, engine.ActiveWitnessPedHandle);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);

            // 3. New report completes after 7.0s -> transitions to Investigating (45.0s)
            engine.ReportCrime(10000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            engine.Update(13500, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(301, engine.ActiveWitnessPedHandle);
            Assert.InRange(engine.WitnessRemainingSeconds, 3.4f, 3.6f);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);

            engine.Update(17100, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(0, engine.ActiveWitnessPedHandle);
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
            Assert.InRange(engine.InvestigationRemainingSeconds, 44.9f, 45.0f);
            Assert.NotNull(engine.ActiveBolo);
            Assert.False(engine.ShouldAllowVanillaWanted(true));
        }

        [Fact]
        public void EnableWantedFalse_StillRunsWitnessReportTimer_ButDoesNotStartPoliceBolo()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance();
            var witness = new WitnessCandidate(401, 15f, 0f, 0f, true, false, true, 10f, false);

            engine.ReportCrime(1000, CrimeEventKind.Extortion, 5f, 0f, 0f, app, new[] { witness }, enableWanted: false);
            Assert.Equal(401, engine.ActiveWitnessPedHandle);

            engine.Update(5000, false, enableWanted: false, 0, 12f, 0f, 0f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(401, engine.ActiveWitnessPedHandle);

            engine.Update(8100, false, enableWanted: false, 0, 12f, 0f, 0f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(0, engine.ActiveWitnessPedHandle);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.Null(engine.ActiveBolo);
            Assert.False(engine.ShouldAllowVanillaWanted(false));
        }

        [Fact]
        public void DirectCopWitness_SkipsWitnessTimerAndTriggersImmediateHotPursuit()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance();
            var cop = new WitnessCandidate(501, 12f, 0f, 0f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 12f, isIntimidatedOrBroken: false);

            engine.ReportCrime(1000, CrimeEventKind.Gunfire, 0f, 0f, 0f, app, new[] { cop }, enableWanted: true);

            Assert.Equal(BoloPhase.HotPursuit, engine.CurrentBoloPhase);
            Assert.Equal(0, engine.ActiveWitnessPedHandle);
            Assert.True(engine.ShouldAllowVanillaWanted(true));
        }

        [Fact]
        public void EvaluateAppearanceMatch_EnforcesMaskOutfitVehicleAndCloseRangeRules()
        {
            SuspectAppearanceSnapshot maskedFoot = MakeFootAppearance(mask: 14, top: 20, hat: 3);
            SuspectAppearanceSnapshot maskRemoved = MakeFootAppearance(mask: 0, top: 20, hat: 3);
            SuspectAppearanceSnapshot twoItemsChanged = MakeFootAppearance(mask: 0, top: 88, hat: 9);

            // Foot crime: removing mask evades BOLO even at close LOS when unarmed
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(maskedFoot, maskedFoot, 18f, playerHoldingFirearm: false));
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(maskedFoot, maskRemoved, 8f, playerHoldingFirearm: false));

            // Foot crime without mask: >= 2 outfit/prop changes evades BOLO; 1 change still matches
            SuspectAppearanceSnapshot unmaskedFoot = MakeFootAppearance(mask: 0, top: 20, hat: 3);
            SuspectAppearanceSnapshot oneItemChanged = MakeFootAppearance(mask: 0, top: 88, hat: 3);
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(unmaskedFoot, oneItemChanged, 18f, playerHoldingFirearm: false));
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(unmaskedFoot, twoItemsChanged, 18f, playerHoldingFirearm: false));

            // Vehicle crime: same vehicle matches even if mask removed
            SuspectAppearanceSnapshot carBolo = MakeVehicleAppearance(vehicleHandle: 700, mask: 14, top: 20, hat: 3);
            SuspectAppearanceSnapshot sameCarNoMask = MakeVehicleAppearance(vehicleHandle: 700, mask: 0, top: 20, hat: 3);
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(carBolo, sameCarNoMask, 24f, playerHoldingFirearm: false));

            // Switched vehicle + unchanged clothes: evades > 10m, recognized at <= 10m!
            SuspectAppearanceSnapshot otherCarSameClothes = MakeVehicleAppearance(vehicleHandle: 888, mask: 14, top: 20, hat: 3);
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(carBolo, otherCarSameClothes, 15.0f, playerHoldingFirearm: false));
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(carBolo, otherCarSameClothes, 8.5f, playerHoldingFirearm: false));

            // Switched vehicle + changed outfit/mask: evades even at <= 10m
            SuspectAppearanceSnapshot otherCarNewClothes = MakeVehicleAppearance(vehicleHandle: 888, mask: 0, top: 88, hat: 9);
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(carBolo, otherCarNewClothes, 8.5f, playerHoldingFirearm: false));

            // Holding open weapon within 18m always triggers Positive ID despite disguise
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(maskedFoot, twoItemsChanged, 16.0f, playerHoldingFirearm: true));
        }

        [Fact]
        public void Investigating_PausesDuringCreatorOpen_AndRefreshesOnNewWitnessReport()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot firstOutfit = MakeFootAppearance(top: 10, hat: 2);
            var w1 = new WitnessCandidate(601, 10f, 0f, 0f, true, false, true, 10f, false);

            engine.ReportCrime(1000, CrimeEventKind.Assault, 0f, 0f, 0f, firstOutfit, new[] { w1 }, true);
            engine.Update(8100, false, true, 0, 12f, 0f, 0f, false, firstOutfit, w1, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
            Assert.InRange(engine.InvestigationRemainingSeconds, 44.9f, 45.0f);

            // Advance 10s outside Creator -> 35s left
            engine.Update(18100, isCreatorOpen: false, true, 0, 12f, 0f, 0f, false, firstOutfit, w1, Array.Empty<CopLosObservation>());
            Assert.InRange(engine.InvestigationRemainingSeconds, 34.9f, 35.1f);

            // Advance 20s WHILE Creator is open -> still ~35s left!
            engine.Update(38100, isCreatorOpen: true, true, 0, 402f, -996f, -99f, false, firstOutfit, w1, Array.Empty<CopLosObservation>());
            Assert.InRange(engine.InvestigationRemainingSeconds, 34.9f, 35.1f);

            // New witness completes report with new outfit -> updates BOLO & resets 45s timer
            SuspectAppearanceSnapshot secondOutfit = MakeFootAppearance(top: 55, hat: 8);
            var w2 = new WitnessCandidate(602, 200f, 100f, 30f, true, false, true, 12f, false);
            engine.ReportCrime(39000, CrimeEventKind.Extortion, 210f, 105f, 30f, secondOutfit, new[] { w2 }, true);
            engine.Update(46100, isCreatorOpen: false, true, 0, 212f, 105f, 30f, false, secondOutfit, w2, Array.Empty<CopLosObservation>());

            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
            Assert.Equal(55, engine.ActiveBolo.TopDrawable);
            Assert.Equal(210f, engine.LkpX, 1);
            Assert.InRange(engine.InvestigationRemainingSeconds, 44.9f, 45.0f);
        }

        [Fact]
        public void EvaluateAppearanceMatch_RejectsNegativeAndInfiniteDistances()
        {
            SuspectAppearanceSnapshot app = MakeFootAppearance(top: 10);

            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(app, app, -1f, playerHoldingFirearm: true));
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(app, app, float.NegativeInfinity, playerHoldingFirearm: true));
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(app, app, float.PositiveInfinity, playerHoldingFirearm: true));
        }

        [Fact]
        public void Investigating_NotifiesDisguiseMissedOncePerCopPerCycle_WithoutSpammingEveryTick()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot masked = MakeFootAppearance(mask: 12);
            SuspectAppearanceSnapshot unmasked = MakeFootAppearance(mask: 0);
            var w = new WitnessCandidate(701, 10f, 0f, 0f, true, false, true, 10f, false);

            engine.ReportCrime(1000, CrimeEventKind.Extortion, 0f, 0f, 0f, masked, new[] { w }, true);
            engine.Update(8100, false, true, 0, 12f, 0f, 0f, false, masked, w, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);

            var cop1 = new[] { new CopLosObservation(pedHandle: 901, distanceToPlayerMeters: 15f, hasClearLosToPlayer: true) };

            // First sighting by cop 901 notifies once
            BoloTickResult tick1 = engine.Update(8300, false, true, 0, 12f, 0f, 0f, false, unmasked, default, cop1);
            Assert.True(tick1.PoliceDidNotRecognizeThisTick);

            // Repeated 200ms ticks with same cop 901 do NOT spam
            BoloTickResult tick2 = engine.Update(8500, false, true, 0, 12f, 0f, 0f, false, unmasked, default, cop1);
            Assert.False(tick2.PoliceDidNotRecognizeThisTick);
        }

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
        public void InvestigationExpired_TrueOnlyOnTimeout_NotOnWantedDisable()
        {
            // Timeout path: witness completes -> Investigating -> 45s elapse -> expired.
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var witness = new WitnessCandidate(pedHandle: 301, x: 18f, y: 20f, z: 30f, isAlive: true, isCop: false, hasClearLos: true, distanceToCrimeMeters: 8f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            engine.Update(17100, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);

            var timedOut = engine.Update(63100, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.True(timedOut.ShouldClearEvoVSearchUnits);
            Assert.True(timedOut.InvestigationExpired);

            // Wanted-disable path: clear units but NOT expired.
            var engine2 = new CrimeWitnessAndBoloEngine();
            engine2.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            engine2.Update(17100, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine2.CurrentBoloPhase);

            var disabled = engine2.Update(17200, false, enableWanted: false, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.True(disabled.ShouldClearEvoVSearchUnits);
            Assert.False(disabled.InvestigationExpired);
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
        public void BoloPatrolPlanner_IsWithinArrivalRadius_IgnoresStall()
        {
            // Inside radius -> true regardless of time
            Assert.True(BoloPatrolPlanner.IsWithinArrivalRadius(0f, 0f, 5f, 0f));
            // Outside radius -> false (no stall fallback, unlike ShouldArriveAtScene)
            Assert.False(BoloPatrolPlanner.IsWithinArrivalRadius(0f, 0f, 50f, 0f));
            Assert.False(BoloPatrolPlanner.IsWithinArrivalRadius(0f, 0f, 9f, 0f));
        }

        [Fact]
        public void DpoBulletin_RollNpcReport_RespectsChance()
        {
            Assert.True(DpoBulletin.RollNpcReport(new Random(1234), 1.0));
            Assert.False(DpoBulletin.RollNpcReport(new Random(1234), 0.0));
        }

        [Fact]
        public void DpoBulletin_ShouldClear_WhenAppearanceChangesEnough()
        {
            SuspectAppearanceSnapshot bolo = MakeFootAppearance(mask: 12, top: 15);
            var dpo = new DpoBulletin(bolo, 10f, 20f, 30f, activatedMs: 1000, isActive: true);

            Assert.False(dpo.ShouldClear(MakeFootAppearance(mask: 12, top: 15), 15f, false));
            Assert.True(dpo.ShouldClear(MakeFootAppearance(mask: 0, top: 88, hat: 9), 15f, false));
            Assert.Equal(10f, dpo.LastSeenX, 1);
        }

        [Fact]
        public void HotPursuit_Lost_TransitionsToSearching_PreservesBoloAndLastSeenLkp()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);
            Assert.Equal(BoloPhase.HotPursuit, engine.CurrentBoloPhase);

            // Wanted positive this tick -> records last-seen at (40,50,30).
            engine.Update(1500, false, true, 1, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            // Wanted decays to 0 -> Searching, LKP overwritten with last-seen, ActiveBolo preserved.
            var lost = engine.Update(5000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());

            Assert.Equal(BoloPhase.Searching, engine.CurrentBoloPhase);
            Assert.Equal(40f, engine.LkpX, 1);
            Assert.Equal(50f, engine.LkpY, 1);
            Assert.NotNull(engine.ActiveBolo);
            Assert.False(lost.DpoActivatedThisTick);
            Assert.False(lost.ShouldClearEvoVSearchUnits);
        }

        [Fact]
        public void HotPursuit_EvasionFreezesLastSeen_InsteadOfUsingEscapeLocation()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);

            // Police actively see player at (120, 240, 30) while wanted > 0.
            engine.Update(1500, false, true, 1, 125f, 245f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 120f, policeSpottedY: 240f, policeSpottedZ: 30f);

            // Stars grey out (police lost sight) and player flees to (900, 900, 30) before stars clear.
            engine.Update(3000, false, true, 1, 500f, 500f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: false, policeSpottedX: 500f, policeSpottedY: 500f, policeSpottedZ: 30f);

            // Even mid-HotPursuit while stars are greyed, engine.LastSeenX/Y stays frozen at (120, 240).
            Assert.Equal(120f, engine.LastSeenX, 1);
            Assert.Equal(240f, engine.LastSeenY, 1);

            // Stars clear at (900, 900, 30) -> Searching LKP must remain (120, 240, 30), NOT (900, 900, 30).
            engine.Update(5000, false, true, 0, 900f, 900f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: false);

            Assert.Equal(BoloPhase.Searching, engine.CurrentBoloPhase);
            Assert.Equal(120f, engine.LkpX, 1);
            Assert.Equal(240f, engine.LkpY, 1);

            // Searching times out -> DPO bulletin also records (120, 240, 30).
            engine.Update(31000, false, true, 0, 900f, 900f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: false);

            Assert.NotNull(engine.ActiveDpo);
            Assert.Equal(120f, engine.ActiveDpo.LastSeenX, 1);
            Assert.Equal(240f, engine.ActiveDpo.LastSeenY, 1);
        }

        [Fact]
        public void HotPursuit_IgnoresZeroSpottedCoord_AndFallsBackToPlayerPosWhenSeen()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);

            engine.Update(1500, false, true, 1, 75f, 85f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: true, policeSpottedX: 0f, policeSpottedY: 0f, policeSpottedZ: 0f);
            engine.Update(5000, false, true, 0, 400f, 400f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
                policeCurrentlySeePlayer: false);

            Assert.Equal(BoloPhase.Searching, engine.CurrentBoloPhase);
            Assert.Equal(75f, engine.LkpX, 1);
            Assert.Equal(85f, engine.LkpY, 1);
        }

        [Fact]
        public void Searching_Timeout_ActivatesDpo_AndClearsUnits()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);
            engine.Update(1500, false, true, 1, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(5000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Searching, engine.CurrentBoloPhase);

            var timedOut = engine.Update(5000 + 26000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());

            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.True(timedOut.DpoActivatedThisTick);
            Assert.NotNull(engine.ActiveDpo);
            Assert.True(engine.ActiveDpo.IsActive);
            Assert.Equal(40f, engine.ActiveDpo.LastSeenX, 1);
            Assert.True(timedOut.ShouldClearEvoVSearchUnits);
        }

        [Fact]
        public void DpoActive_CopSightingMatch_RetriggersHotPursuit()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);
            engine.Update(1500, false, true, 1, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(5000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(31000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.NotNull(engine.ActiveDpo);

            var match = new[] { new CopLosObservation(pedHandle: 901, distanceToPlayerMeters: 15f, hasClearLosToPlayer: true) };
            var retrigger = engine.Update(32000, false, true, 0, 40f, 50f, 30f, false, app, default, match);

            Assert.Equal(BoloPhase.HotPursuit, engine.CurrentBoloPhase);
            Assert.True(retrigger.TriggerHotPursuitThisTick);
            Assert.Null(engine.ActiveDpo);
        }

        [Fact]
        public void DpoActive_AfterFiveMinutes_DeactivatesButPersists()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12, top: 15);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);
            engine.Update(1500, false, true, 1, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(5000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(31000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.NotNull(engine.ActiveDpo);
            Assert.True(engine.ActiveDpo.IsActive);

            // Just past the 5-minute patrol window: stands down but stays on file.
            engine.Update(31000 + 300001, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.NotNull(engine.ActiveDpo);
            Assert.False(engine.ActiveDpo.IsActive);
        }

        [Fact]
        public void WantedDisabled_ClearsExistingDpo_EvenWhenIdle()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12, top: 15);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);
            engine.Update(1500, false, true, 1, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(5000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(31000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.NotNull(engine.ActiveDpo);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);

            var cleared = engine.Update(32000, false, false, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.Null(engine.ActiveDpo);
            Assert.True(cleared.DpoClearedThisTick);
        }

        [Fact]
        public void HotPursuit_LostWithoutPositiveWanted_BailsToIdle_NoDpo()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);
            Assert.Equal(BoloPhase.HotPursuit, engine.CurrentBoloPhase);

            // Wanted never goes positive; after the grace window this is a bail-out, not a search.
            engine.Update(1000 + 2500, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());

            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.Null(engine.ActiveDpo);

            // No DPO appears even after a long wait.
            engine.Update(40000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.Null(engine.ActiveDpo);
        }

        [Fact]
        public void DpoActive_AppearanceChanged_ClearsRecord()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12, top: 15);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);
            engine.Update(1500, false, true, 1, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(5000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(31000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.NotNull(engine.ActiveDpo);

            // Player now looks different (>=2 changes) and is seen by a cop up close.
            SuspectAppearanceSnapshot changed = MakeFootAppearance(mask: 0, top: 88, hat: 9);
            var seen = new[] { new CopLosObservation(pedHandle: 902, distanceToPlayerMeters: 10f, hasClearLosToPlayer: true) };
            var cleared = engine.Update(32000, false, true, 0, 40f, 50f, 30f, false, changed, default, seen);

            Assert.Null(engine.ActiveDpo);
            Assert.True(cleared.DpoClearedThisTick);
        }

        [Fact]
        public void EvaluateAppearanceMatch_FastEscalation_WidensDistanceAndThreshold()
        {
            SuspectAppearanceSnapshot bolo = MakeFootAppearance(mask: 12, top: 15, pants: 21);
            SuspectAppearanceSnapshot oneChanged = MakeFootAppearance(mask: 12, top: 77, pants: 21);

            // 48 m: normal accepts (cap 50); 55 m: normal rejects, fast accepts (cap 65).
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(bolo, oneChanged, 48f, false));
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(bolo, oneChanged, 55f, false));
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(bolo, oneChanged, 55f, false, fastEscalation: true));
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
        public void NpcReport_MatchingDpo_SetsFastEscalation_AndWidensCopRecognition()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12, top: 15);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);
            engine.Update(1500, false, true, 1, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(5000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(31000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.NotNull(engine.ActiveDpo);
            Assert.False(engine.FastEscalationActive);

            // A new NPC witness report whose BOLO matches the DPO; force the roll to succeed.
            engine.RollOverride = () => 0.0;
            var npcWitness = new WitnessCandidate(700, 40f, 50f, 30f, isAlive: true, isCop: false, hasClearLos: true, distanceToCrimeMeters: 10f, isIntimidatedOrBroken: false);
            engine.ReportCrime(32000, CrimeEventKind.Extortion, 40f, 50f, 30f, app, new[] { npcWitness }, enableWanted: true);
            // Advance past the witness grace window -> Investigating with FastEscalation.
            engine.Update(40000, false, true, 0, 40f, 50f, 30f, false, app, npcWitness, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
            Assert.True(engine.FastEscalationActive);

            // A cop at 55 m (beyond the normal 50 m cap) recognizes because escalation widens the gate.
            var farCop = new[] { new CopLosObservation(pedHandle: 902, distanceToPlayerMeters: 55f, hasClearLosToPlayer: true) };
            var result = engine.Update(40100, false, true, 0, 40f, 50f, 30f, false, app, npcWitness, farCop);
            Assert.Equal(BoloPhase.HotPursuit, engine.CurrentBoloPhase);
            Assert.True(result.TriggerHotPursuitThisTick);
        }

        private static float Distance2D(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx;
            float dy = ay - by;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
