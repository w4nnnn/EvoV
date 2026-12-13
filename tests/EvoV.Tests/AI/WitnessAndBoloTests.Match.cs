using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed partial class WitnessAndBoloTests
    {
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
        public void WitnessGraceWindow_CompletesToInvestigating_OrCancelsOnIntimidateDeath()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var witness = new WitnessCandidate(pedHandle: 301, x: 18f, y: 20f, z: 30f, isAlive: true, isCop: false, hasClearLos: true, distanceToCrimeMeters: 8f, isIntimidatedOrBroken: false);

            // 1. Report -> Witness enters 3.0s timer; interrupts when player intimidates within 10m (IsIntimidatedOrBroken)
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            Assert.Equal(301, engine.ActiveWitnessPedHandle);

            var brokenWitness = new WitnessCandidate(301, 18f, 20f, 30f, isAlive: true, isCop: false, hasClearLos: true, distanceToCrimeMeters: 8f, isIntimidatedOrBroken: true);
            engine.Update(3000, isCreatorOpen: false, enableWanted: true, vanillaWantedLevel: 0, 12f, 20f, 30f, true, app, brokenWitness, Array.Empty<CopLosObservation>());
            Assert.Equal(0, engine.ActiveWitnessPedHandle);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);

            // 2. Escaping > 55m away no longer cancels the report (witness keeps counting down)
            engine.ReportCrime(4000, CrimeEventKind.Assault, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            Assert.Equal(301, engine.ActiveWitnessPedHandle);
            engine.Update(6000, false, true, 0, 90f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(301, engine.ActiveWitnessPedHandle);
            Assert.InRange(engine.WitnessRemainingSeconds, 0.9f, 1.1f);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);

            // 3. A dead witness still cancels the report
            var deadWitness = new WitnessCandidate(301, 18f, 20f, 30f, isAlive: false, isCop: false, hasClearLos: true, distanceToCrimeMeters: 8f, isIntimidatedOrBroken: false);
            engine.Update(7000, false, true, 0, 90f, 20f, 30f, false, app, deadWitness, Array.Empty<CopLosObservation>());
            Assert.Equal(0, engine.ActiveWitnessPedHandle);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);

            // 4. New report completes after 3.0s -> transitions to Investigating (90.0s)
            engine.ReportCrime(10000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            engine.Update(11500, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(301, engine.ActiveWitnessPedHandle);
            Assert.InRange(engine.WitnessRemainingSeconds, 1.4f, 1.6f);
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);

            engine.Update(13100, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(0, engine.ActiveWitnessPedHandle);
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
            Assert.InRange(engine.InvestigationRemainingSeconds, 89.9f, 90.0f);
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

            engine.Update(3000, false, enableWanted: false, 0, 12f, 0f, 0f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(401, engine.ActiveWitnessPedHandle);

            engine.Update(4100, false, enableWanted: false, 0, 12f, 0f, 0f, false, app, witness, Array.Empty<CopLosObservation>());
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
        public void Murder_ReportWithNearbyCop_EntersWitnessTimerNotHotPursuit()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance();
            var cop = new WitnessCandidate(501, 12f, 0f, 0f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 12f, isIntimidatedOrBroken: false);
            var witness = MakeWitness(502, 10f);

            engine.ReportCrime(1000, CrimeEventKind.Murder, 0f, 0f, 0f, app, new[] { cop, witness }, enableWanted: true);

            // The cop does not short-circuit a murder: it registers the civilian witness and
            // waits for the witness/grace -> investigating -> searching -> identification chain.
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.Equal(502, engine.ActiveWitnessPedHandle);
            Assert.False(engine.ShouldAllowVanillaWanted(true));

            engine.Update(9000, false, true, 0, 0f, 0f, 0f, false, app, default, Array.Empty<CopLosObservation>(), currentWitnessStates: WitnessStates(502));

            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
            Assert.False(engine.ShouldAllowVanillaWanted(true));
        }

        [Fact]
        public void Murder_CopOnlyWitness_EntersWitnessChain()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance();
            var cop = new WitnessCandidate(511, 8f, 0f, 0f, isAlive: true, isCop: true, hasClearLos: true, distanceToCrimeMeters: 8f, isIntimidatedOrBroken: false);

            engine.ReportCrime(1000, CrimeEventKind.Murder, 0f, 0f, 0f, app, new[] { cop }, enableWanted: true);

            // Police knowledge enters the witness chain for murder instead of being skipped.
            Assert.Equal(BoloPhase.Idle, engine.CurrentBoloPhase);
            Assert.Equal(511, engine.ActiveWitnessPedHandle);
            Assert.False(engine.ShouldAllowVanillaWanted(true));

            engine.Update(9000, false, true, 0, 0f, 0f, 0f, false, app, default, Array.Empty<CopLosObservation>(), currentWitnessStates: WitnessStates(511));

            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
        }

        [Theory]
        [InlineData(true, 910, 910, true)]
        [InlineData(true, 911, 910, false)]
        [InlineData(true, 0, 910, false)]
        [InlineData(false, 910, 910, false)]
        public void IsPedKilledByPlayer_RequiresDeathSourceMatch(
            bool isDead,
            int sourceOfDeathHandle,
            int playerHandle,
            bool expected)
        {
            Assert.Equal(
                expected,
                CrimeWitnessAndBoloEngine.IsPedKilledByPlayer(isDead, sourceOfDeathHandle, playerHandle));
        }

        [Fact]
        public void EvaluateAppearanceMatch_EnforcesMaskOutfitVehicleAndCloseRangeRules()
        {
            SuspectAppearanceSnapshot maskedFoot = MakeFootAppearance(mask: 14, top: 20, hat: 3);
            SuspectAppearanceSnapshot maskRemoved = MakeFootAppearance(mask: 0, top: 20, hat: 3);
            SuspectAppearanceSnapshot twoItemsChanged = MakeFootAppearance(mask: 0, top: 88, hat: 9);

            // Foot crime: removing the mask is still recognised up close (<= 20m) from the
            // remaining clothing, but evades the BOLO beyond close range.
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(maskedFoot, maskedFoot, 18f, playerHoldingFirearm: false));
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(maskedFoot, maskRemoved, 8f, playerHoldingFirearm: false));
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(maskedFoot, maskRemoved, 20f, playerHoldingFirearm: false));
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(maskedFoot, maskRemoved, 21f, playerHoldingFirearm: false));

            // Foot crime without mask: >= 2 outfit/prop changes evades BOLO; 1 change still matches
            SuspectAppearanceSnapshot unmaskedFoot = MakeFootAppearance(mask: 0, top: 20, hat: 3);
            SuspectAppearanceSnapshot oneItemChanged = MakeFootAppearance(mask: 0, top: 88, hat: 3);
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(unmaskedFoot, oneItemChanged, 18f, playerHoldingFirearm: false));
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(unmaskedFoot, twoItemsChanged, 18f, playerHoldingFirearm: false));

            // Vehicle crime: same vehicle matches even if mask removed
            SuspectAppearanceSnapshot carBolo = MakeVehicleAppearance(vehicleHandle: 700, mask: 14, top: 20, hat: 3);
            SuspectAppearanceSnapshot sameCarNoMask = MakeVehicleAppearance(vehicleHandle: 700, mask: 0, top: 20, hat: 3);
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(carBolo, sameCarNoMask, 24f, playerHoldingFirearm: false));

            // Switched vehicle + unchanged clothes: evades > 20m, recognized at <= 20m!
            SuspectAppearanceSnapshot otherCarSameClothes = MakeVehicleAppearance(vehicleHandle: 888, mask: 14, top: 20, hat: 3);
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(carBolo, otherCarSameClothes, 25.0f, playerHoldingFirearm: false));
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(carBolo, otherCarSameClothes, 15.0f, playerHoldingFirearm: false));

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
            Assert.InRange(engine.InvestigationRemainingSeconds, 89.9f, 90.0f);

            // Advance 10s outside Creator -> 80s left
            engine.Update(18100, isCreatorOpen: false, true, 0, 12f, 0f, 0f, false, firstOutfit, w1, Array.Empty<CopLosObservation>());
            Assert.InRange(engine.InvestigationRemainingSeconds, 79.9f, 80.1f);

            // Advance 20s WHILE Creator is open -> still ~80s left!
            engine.Update(38100, isCreatorOpen: true, true, 0, 402f, -996f, -99f, false, firstOutfit, w1, Array.Empty<CopLosObservation>());
            Assert.InRange(engine.InvestigationRemainingSeconds, 79.9f, 80.1f);

            // New witness completes report with new outfit -> updates BOLO & resets 90s timer
            SuspectAppearanceSnapshot secondOutfit = MakeFootAppearance(top: 55, hat: 8);
            var w2 = new WitnessCandidate(602, 200f, 100f, 30f, true, false, true, 12f, false);
            engine.ReportCrime(39000, CrimeEventKind.Extortion, 210f, 105f, 30f, secondOutfit, new[] { w2 }, true);
            engine.Update(46100, isCreatorOpen: false, true, 0, 212f, 105f, 30f, false, secondOutfit, w2, Array.Empty<CopLosObservation>());

            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
            Assert.Equal(55, engine.ActiveBolo.TopDrawable);
            Assert.Equal(210f, engine.LkpX, 1);
            Assert.InRange(engine.InvestigationRemainingSeconds, 89.9f, 90.0f);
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

            var cop1 = new[] { new CopLosObservation(pedHandle: 901, distanceToPlayerMeters: 30f, hasClearLosToPlayer: true) };

            // First sighting by cop 901 notifies once
            BoloTickResult tick1 = engine.Update(8300, false, true, 0, 12f, 0f, 0f, false, unmasked, default, cop1);
            Assert.True(tick1.PoliceDidNotRecognizeThisTick);

            // Repeated 200ms ticks with same cop 901 do NOT spam
            BoloTickResult tick2 = engine.Update(8500, false, true, 0, 12f, 0f, 0f, false, unmasked, default, cop1);
            Assert.False(tick2.PoliceDidNotRecognizeThisTick);
        }

        [Fact]
        public void InvestigationExpired_TrueOnlyOnTimeout_NotOnWantedDisable()
        {
            // Timeout path: witness completes -> Investigating -> 90s elapse -> expired.
            var engine = new CrimeWitnessAndBoloEngine();
            SuspectAppearanceSnapshot app = MakeFootAppearance(mask: 12);
            var witness = new WitnessCandidate(pedHandle: 301, x: 18f, y: 20f, z: 30f, isAlive: true, isCop: false, hasClearLos: true, distanceToCrimeMeters: 8f, isIntimidatedOrBroken: false);
            engine.ReportCrime(1000, CrimeEventKind.Extortion, 10f, 20f, 30f, app, new[] { witness }, enableWanted: true);
            engine.Update(17100, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);

            var timedOut = engine.Update(107200, false, true, 0, 22f, 20f, 30f, false, app, witness, Array.Empty<CopLosObservation>());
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
        public void EvaluateAppearanceMatch_FastEscalation_WidensDistanceAndThreshold()
        {
            SuspectAppearanceSnapshot bolo = MakeFootAppearance(mask: 12, top: 15, pants: 21);
            SuspectAppearanceSnapshot oneChanged = MakeFootAppearance(mask: 12, top: 77, pants: 21);

            // 140 m: normal accepts (cap 150); 170 m: normal rejects, fast accepts (cap 195).
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(bolo, oneChanged, 140f, false));
            Assert.False(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(bolo, oneChanged, 170f, false));
            Assert.True(CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(bolo, oneChanged, 170f, false, fastEscalation: true));
        }
    }
}
