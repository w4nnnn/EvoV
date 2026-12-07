using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed partial class WitnessAndBoloTests
    {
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
            engine.Update(56000, false, true, 0, 900f, 900f, 30f, false, app, default, Array.Empty<CopLosObservation>(),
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

            var timedOut = engine.Update(5000 + 51000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());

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
            engine.Update(56000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.NotNull(engine.ActiveDpo);

            var match = new[] { new CopLosObservation(pedHandle: 901, distanceToPlayerMeters: 15f, hasClearLosToPlayer: true) };
            var retrigger = engine.Update(57000, false, true, 0, 40f, 50f, 30f, false, app, default, match);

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
            engine.Update(56000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.NotNull(engine.ActiveDpo);
            Assert.True(engine.ActiveDpo.IsActive);

            // Just past the 5-minute patrol window: stands down but stays on file.
            engine.Update(56000 + 300001, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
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
            engine.Update(56000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.NotNull(engine.ActiveDpo);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);

            var cleared = engine.Update(57000, false, false, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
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
            engine.Update(56000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.NotNull(engine.ActiveDpo);

            // Player now looks different (>=2 changes) and is seen by a cop up close.
            SuspectAppearanceSnapshot changed = MakeFootAppearance(mask: 0, top: 88, hat: 9);
            var seen = new[] { new CopLosObservation(pedHandle: 902, distanceToPlayerMeters: 10f, hasClearLosToPlayer: true) };
            var cleared = engine.Update(57000, false, true, 0, 40f, 50f, 30f, false, changed, default, seen);

            Assert.Null(engine.ActiveDpo);
            Assert.True(cleared.DpoClearedThisTick);
        }

        [Fact]
        public void DpoActive_FarCopSighting_DoesNotClear_ButClosePositiveIdDoes()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12, top: 15);
            var cop = new WitnessCandidate(500, 12f, 20f, 30f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 5f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { cop }, enableWanted: true);
            engine.Update(1500, false, true, 1, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(5000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            engine.Update(56000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.NotNull(engine.ActiveDpo);

            // Different face seen from 100 m: too far for a positive ID, record survives.
            SuspectAppearanceSnapshot changed = MakeFootAppearance(mask: 0, top: 88, hat: 9);
            var farCop = new[] { new CopLosObservation(pedHandle: 903, distanceToPlayerMeters: 100f, hasClearLosToPlayer: true) };
            var far = engine.Update(57000, false, true, 0, 40f, 50f, 30f, false, changed, default, farCop);
            Assert.NotNull(engine.ActiveDpo);
            Assert.False(far.DpoClearedThisTick);

            // Same face up close (< 20 m): positive ID, record dropped.
            var nearCop = new[] { new CopLosObservation(pedHandle: 904, distanceToPlayerMeters: 10f, hasClearLosToPlayer: true) };
            var near = engine.Update(58000, false, true, 0, 40f, 50f, 30f, false, changed, default, nearCop);
            Assert.Null(engine.ActiveDpo);
            Assert.True(near.DpoClearedThisTick);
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
            engine.Update(56000, false, true, 0, 40f, 50f, 30f, false, app, default, Array.Empty<CopLosObservation>());
            Assert.NotNull(engine.ActiveDpo);
            Assert.False(engine.FastEscalationActive);

            // A new NPC witness report whose BOLO matches the DPO; force the roll to succeed.
            engine.RollOverride = () => 0.0;
            var npcWitness = new WitnessCandidate(700, 40f, 50f, 30f, isAlive: true, isCop: false, hasClearLos: true, distanceToCrimeMeters: 10f, isIntimidatedOrBroken: false);
            engine.ReportCrime(57000, CrimeEventKind.Extortion, 40f, 50f, 30f, app, new[] { npcWitness }, enableWanted: true);
            // Advance past the witness grace window -> Investigating with FastEscalation.
            engine.Update(64000, false, true, 0, 40f, 50f, 30f, false, app, npcWitness, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
            Assert.True(engine.FastEscalationActive);

            // A cop at 170 m (beyond the normal 150 m cap) recognizes because escalation widens the gate.
            var farCop = new[] { new CopLosObservation(pedHandle: 902, distanceToPlayerMeters: 170f, hasClearLosToPlayer: true) };
            var result = engine.Update(64100, false, true, 0, 40f, 50f, 30f, false, app, npcWitness, farCop);
            Assert.Equal(BoloPhase.HotPursuit, engine.CurrentBoloPhase);
            Assert.True(result.TriggerHotPursuitThisTick);
        }
    }
}
