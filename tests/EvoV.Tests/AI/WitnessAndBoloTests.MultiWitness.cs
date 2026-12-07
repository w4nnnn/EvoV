using System;
using System.Collections.Generic;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed partial class WitnessAndBoloTests
    {
        private static WitnessCandidate MakeWitness(int handle, float distance, bool broken = false, bool alive = true)
        {
            return new WitnessCandidate(
                pedHandle: handle,
                x: distance,
                y: 0f,
                z: 0f,
                isAlive: alive,
                isCop: false,
                hasClearLos: true,
                distanceToCrimeMeters: distance,
                isIntimidatedOrBroken: broken);
        }

        private static List<WitnessCandidate> WitnessStates(params int[] handles)
        {
            var list = new List<WitnessCandidate>(handles.Length);
            for (int i = 0; i < handles.Length; i++)
            {
                list.Add(MakeWitness(handles[i], 5f));
            }

            return list;
        }

        [Fact]
        public void ReportCrime_RegistersUpToFiveNearestParallelWitnesses_AndDropsOnlyInvalidOnes()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance();

            var candidates = new[]
            {
                MakeWitness(1, 10f),
                MakeWitness(2, 12f),
                MakeWitness(3, 14f),
                MakeWitness(4, 16f),
                MakeWitness(5, 18f),
                MakeWitness(6, 20f)
            };

            engine.ReportCrime(1000, CrimeEventKind.Assault, 0f, 0f, 0f, app, candidates, enableWanted: true);

            Assert.Equal(CrimeWitnessAndBoloEngine.MaxParallelWitnesses, engine.ActiveWitnessCount);
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, engine.ActiveWitnessPedHandles);

            // One witness disappears from the world scan, another is intimidated: the rest survive.
            var states = new List<WitnessCandidate>
            {
                MakeWitness(2, 5f),
                MakeWitness(3, 5f, broken: true),
                MakeWitness(4, 5f),
                MakeWitness(5, 5f)
            };
            engine.Update(2000, false, true, 0, 0f, 0f, 0f, false, app, default, Array.Empty<CopLosObservation>(), currentWitnessStates: states);

            Assert.Equal(3, engine.ActiveWitnessCount);
            Assert.Equal(new[] { 2, 4, 5 }, engine.ActiveWitnessPedHandles);

            // Fastest witness (all share the timer here) completes -> Investigating, list cleared.
            engine.Update(9000, false, true, 0, 0f, 0f, 0f, false, app, default, Array.Empty<CopLosObservation>(), currentWitnessStates: states);

            Assert.Equal(0, engine.ActiveWitnessCount);
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
        }

        [Fact]
        public void RegisterDirectWitness_AddsFleeAndPostSurrenderVictims_AndSilencingOneKeepsOthers()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance();

            engine.RegisterDirectWitness(1000, 11, CrimeEventKind.Extortion, 3f, 0f, 0f, app, enableWanted: true);
            engine.RegisterDirectWitness(1000, 12, CrimeEventKind.Extortion, 4f, 0f, 0f, app, enableWanted: true);
            engine.RegisterDirectWitness(1000, 13, CrimeEventKind.Extortion, 5f, 0f, 0f, app, enableWanted: true);

            Assert.Equal(3, engine.ActiveWitnessCount);
            Assert.Equal(new[] { 11, 12, 13 }, engine.ActiveWitnessPedHandles);
            Assert.InRange(engine.WitnessRemainingSeconds, 2.9f, 3.0f);

            // Silencing the single reporting witness does not cancel the other two.
            var states = new List<WitnessCandidate>
            {
                MakeWitness(11, 5f, broken: true),
                MakeWitness(12, 5f),
                MakeWitness(13, 5f)
            };
            engine.Update(2000, false, true, 0, 0f, 0f, 0f, false, app, default, Array.Empty<CopLosObservation>(), currentWitnessStates: states);

            Assert.Equal(2, engine.ActiveWitnessCount);
            Assert.Equal(new[] { 12, 13 }, engine.ActiveWitnessPedHandles);
        }

        [Fact]
        public void IsWithinVisionCone_InVehicleUsesWiderCone()
        {
            // Target almost directly to the side: dot ~= -0.1.
            const float sideX = 0f;
            const float sideY = 10f;
            const float distance = 10f;

            Assert.False(BoloPatrolPlanner.IsWithinVisionCone(
                forwardX: 1f,
                forwardY: 0f,
                toTargetX: sideX,
                toTargetY: sideY,
                distanceMeters: distance));

            Assert.True(BoloPatrolPlanner.IsWithinVisionCone(
                forwardX: 1f,
                forwardY: 0f,
                toTargetX: sideX,
                toTargetY: sideY,
                distanceMeters: distance,
                minDot: BoloPatrolPlanner.InVehicleWitnessMinVisionConeDot));
        }

        [Fact]
        public void Investigating_HeavyCrimeReport_EscalatesToHotPursuit()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var witness = MakeWitness(301, 8f);

            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            engine.Update(4100, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);

            // Gunfire while still Investigating escalates straight to a pursuit.
            engine.ReportCrime(5000, CrimeEventKind.Gunfire, 40f, 50f, 30f, app, new[] { witness }, enableWanted: true);
            BoloTickResult result = engine.Update(8100, false, true, 0, 42f, 50f, 30f, false, app, witness, Array.Empty<CopLosObservation>());

            Assert.Equal(BoloPhase.HotPursuit, engine.CurrentBoloPhase);
            Assert.True(result.TriggerHotPursuitThisTick);
            Assert.Equal(40f, engine.LastSeenX, 1);
            Assert.Equal(50f, engine.LastSeenY, 1);
        }

        [Fact]
        public void Investigating_ThirdLightReport_EscalatesToHotPursuit()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance();
            var witness = MakeWitness(301, 8f);

            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            engine.Update(4100, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);

            // Second light report keeps investigating.
            engine.ReportCrime(5000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            engine.Update(8100, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);

            // Third light report in a row escalates.
            engine.ReportCrime(9000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            engine.Update(12100, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.HotPursuit, engine.CurrentBoloPhase);
        }

        [Fact]
        public void Investigating_Timeout_ActivatesDpoAtLastKnownPosition()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var witness = MakeWitness(301, 8f);

            engine.ReportCrime(1000, CrimeEventKind.Extortion, 40f, 50f, 30f, app, new[] { witness }, enableWanted: true);
            engine.Update(4100, false, true, 0, 42f, 50f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
            Assert.NotNull(engine.ActiveBolo);

            BoloTickResult timedOut = engine.Update(95100, false, true, 0, 42f, 50f, 30f, false, app, witness, Array.Empty<CopLosObservation>());

            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.True(timedOut.InvestigationExpired);
            Assert.True(timedOut.DpoActivatedThisTick);
            Assert.NotNull(engine.ActiveDpo);
            Assert.Equal(40f, engine.ActiveDpo.LastSeenX, 1);
            Assert.Equal(50f, engine.ActiveDpo.LastSeenY, 1);
            Assert.Equal(40f, engine.LastSeenX, 1);
            Assert.Equal(50f, engine.LastSeenY, 1);
        }
    }
}
