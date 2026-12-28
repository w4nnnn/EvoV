using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Sandbox;
using EvoV.Survival;
using Xunit;

namespace EvoV.Tests.Survival
{
    public class SurvivalRulesTests
    {
        [Fact]
        public void FindNearestHospital_ReturnsClosestFacility()
        {
            HospitalLocation paleto = HospitalLocations.FindNearest(-240f, 6320f, 32f);
            HospitalLocation pillbox = HospitalLocations.FindNearest(300f, -580f, 43f);

            Assert.Equal("Paleto Bay Medical", paleto.Name);
            Assert.Equal("Pillbox Hill Medical", pillbox.Name);
        }

        [Fact]
        public void FindNearestHospital_ResolvesRegionalFacilitiesAndHandlesNonFiniteCoords()
        {
            HospitalLocation central = HospitalLocations.FindNearest(340f, -1400f, 32f);
            HospitalLocation mountZonah = HospitalLocations.FindNearest(-450f, -340f, 34f);
            HospitalLocation sandy = HospitalLocations.FindNearest(1840f, 3670f, 34f);
            HospitalLocation fallback = HospitalLocations.FindNearest(float.NaN, 0f, 0f);

            Assert.Equal("Central Los Santos Medical", central.Name);
            Assert.Equal("Mount Zonah Medical", mountZonah.Name);
            Assert.Equal("Sandy Shores Medical", sandy.Name);
            Assert.Equal(HospitalLocations.Default.Name, fallback.Name);
        }

        [Fact]
        public void HospitalLocations_AllFacilitiesHaveUniqueNamesAndFiniteCoords()
        {
            Assert.True(HospitalLocations.All.Count >= 5);

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (HospitalLocation hospital in HospitalLocations.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(hospital.Name));
                Assert.True(names.Add(hospital.Name), $"Duplicate hospital name: {hospital.Name}");
                Assert.False(float.IsNaN(hospital.X) || float.IsInfinity(hospital.X));
                Assert.False(float.IsNaN(hospital.Y) || float.IsInfinity(hospital.Y));
                Assert.False(float.IsNaN(hospital.Z) || float.IsInfinity(hospital.Z));
                Assert.False(float.IsNaN(hospital.Heading) || float.IsInfinity(hospital.Heading));
            }
        }

        [Fact]
        public void ApplyHardcorePenalty_WipesCashAndWeaponsWhilePreservingAppearance()
        {
            CharacterProfile profile = CharacterProfile.CreateNewHardcore("slot-1", "Nomad", CharacterGender.Female, SpawnPresets.Default);
            profile.Cash = 5400;
            profile.Armor = 75;
            profile.Health = 0;
            profile.Appearance.HairDrawable = 14;
            profile.Weapons.Add(new WeaponLoadoutEntry { WeaponHash = 0x1B06D571, Ammo = 48 });

            HospitalLocation hospital = HospitalLocations.FindNearest(300f, -580f, 43f);
            DeathPenaltyCalculator.ApplyHardcorePenalty(profile, hospital);

            Assert.Equal(0, profile.Cash);
            Assert.Empty(profile.Weapons);
            Assert.Equal(200, profile.Health);
            Assert.Equal(0, profile.Armor);
            Assert.Equal(hospital.X, profile.SpawnX);
            Assert.Equal(hospital.Y, profile.SpawnY);
            Assert.Equal(hospital.Z, profile.SpawnZ);
            Assert.Equal(hospital.Heading, profile.SpawnHeading);
            Assert.Equal(1, profile.Stats.Deaths);
            Assert.Equal(14, profile.Appearance.HairDrawable);
            Assert.Equal(CharacterGender.Female, profile.Gender);
            Assert.Equal("slot-1", profile.Id);
            Assert.Equal("Nomad", profile.Name);
        }

        [Fact]
        public void ApplyHardcorePenalty_HandlesNullCollectionsAndIncrementsDeaths()
        {
            CharacterProfile profile = CharacterProfile.CreateNewHardcore("slot-2", "Drifter", CharacterGender.Male, SpawnPresets.Default);
            profile.Weapons = null;
            profile.Stats.Deaths = 2;
            profile.Stats.PlayTimeSeconds = 420;

            DeathPenaltyCalculator.ApplyHardcorePenalty(profile, null);

            Assert.NotNull(profile.Weapons);
            Assert.Empty(profile.Weapons);
            Assert.Equal(3, profile.Stats.Deaths);
            Assert.Equal(420, profile.Stats.PlayTimeSeconds);
            Assert.Equal(HospitalLocations.Default.X, profile.SpawnX);

            profile.Stats = null;
            DeathPenaltyCalculator.ApplyHardcorePenalty(profile, HospitalLocations.Default);
            Assert.Null(profile.Stats);

            Assert.Throws<ArgumentNullException>(() => DeathPenaltyCalculator.ApplyHardcorePenalty(null, HospitalLocations.Default));
        }

        [Fact]
        public void WalletIsolationMath_TracksSingleActiveSlotAndPreventsOscillationOnStickyStat()
        {
            // Normal pickup when stat resets cleanly to 0 -> 18
            var pickup = WalletIsolationMath.ApplySingleSlotDelta(
                profileCash: 0,
                lastSyncedStatCash: 0,
                observedStatCash: 18);

            Assert.True(pickup.Changed);
            Assert.Equal(18, pickup.NewProfileCash);
            Assert.Equal(18, pickup.NewSyncedStatCash);

            // When stat write fails/reverts and readback calibrates lastSyncedStatCash to 328,
            // subsequent unchanged reads (328) must produce Changed=false (no $0 <-> $328 oscillation).
            var steadySticky = WalletIsolationMath.ApplySingleSlotDelta(
                profileCash: 0,
                lastSyncedStatCash: 328,
                observedStatCash: 328);

            Assert.False(steadySticky.Changed);
            Assert.Equal(0, steadySticky.NewProfileCash);

            // An NPC pickup of +$18 on top of sticky 328 (328 -> 346) still awards +$18 to profileCash (0 -> 18).
            var pickupOnSticky = WalletIsolationMath.ApplySingleSlotDelta(
                profileCash: 0,
                lastSyncedStatCash: 328,
                observedStatCash: 346);

            Assert.True(pickupOnSticky.Changed);
            Assert.Equal(18, pickupOnSticky.NewProfileCash);
            Assert.Equal(346, pickupOnSticky.NewSyncedStatCash);

            // Spending / clamp below zero
            var clampedZero = WalletIsolationMath.ApplySingleSlotDelta(10, 10, -20);
            Assert.True(clampedZero.Changed);
            Assert.Equal(0, clampedZero.NewProfileCash);
        }

        [Fact]
        public void WalletIsolationMath_ResolvesActiveSlotByStoryPedModelHash()
        {
            Assert.Equal(0, WalletIsolationMath.ResolveStorySlotIndex(225514697));           // Michael
            Assert.Equal(1, WalletIsolationMath.ResolveStorySlotIndex(unchecked((int)2602752943u))); // Franklin
            Assert.Equal(2, WalletIsolationMath.ResolveStorySlotIndex(unchecked((int)2608926626u))); // Trevor
            Assert.Equal(0, WalletIsolationMath.ResolveStorySlotIndex(0));                   // Fallback
        }

        [Fact]
        public void StoryCashBackupStore_RoundTripsAndDeletesBackup()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "evov-cash-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                string backupPath = System.IO.Path.Combine(tempDir, "story_cash_backup.json");
                var store = new EvoV.Persistence.StoryCashBackupStore(backupPath);
                var backup = new StoryCashBackup
                {
                    MichaelCash = 500000,
                    FranklinCash = 123456,
                    TrevorCash = 98765,
                    IsActive = true
                };

                store.Save(backup);
                StoryCashBackup loaded = store.Load();
                Assert.NotNull(loaded);
                Assert.Equal(500000, loaded.MichaelCash);
                Assert.Equal(123456, loaded.FranklinCash);
                Assert.Equal(98765, loaded.TrevorCash);
                Assert.True(loaded.IsActive);

                store.Delete();
                Assert.Null(store.Load());
            }
            finally
            {
                if (System.IO.Directory.Exists(tempDir))
                {
                    System.IO.Directory.Delete(tempDir, true);
                }
            }
        }

        [Fact]
        public void EvaluateMultiSlotDeltas_CapturesNpcPickupOnSp0WhenStartedFromFranklin()
        {
            var backup = new StoryCashBackup
            {
                MichaelCash = 7860,
                FranklinCash = 328,
                TrevorCash = 108654,
                ActiveSlotIndex = 1,
                IsActive = true
            };

            // Entered Sandbox from Franklin (slot 1), but freemode ped pickup lands in SP0 (slot 0)
            int[] baselines = { 0, 0, 0, 0 };
            int[] observed = { 18, 0, 0, 0 };
            bool[] available = { true, true, true, false };

            MultiSlotDeltaResult result = WalletIsolationMath.EvaluateMultiSlotDeltas(
                profileCash: 0,
                baselines: baselines,
                observed: observed,
                available: available,
                backup: backup);

            Assert.True(result.Changed);
            Assert.False(result.HadSuspiciousDelta);
            Assert.Equal(18, result.AcceptedDelta);
            Assert.Equal(18, result.NewProfileCash);
            Assert.Equal("SP0", WalletIsolationMath.FormatSlotNames(result.ChangedSlotMask));
        }

        [Fact]
        public void EvaluateMultiSlotDeltas_BlocksStoryBackupRevertAndKeepsOtherSafePickups()
        {
            var backup = new StoryCashBackup
            {
                MichaelCash = 7860,
                FranklinCash = 328,
                TrevorCash = 108654,
                ActiveSlotIndex = 1,
                IsActive = true
            };

            // Simulate SP0 reverting to Michael ($7860) and SP1 reverting to Franklin ($328) while MP0 gains $25
            int[] baselines = { 0, 0, 108654, 0 };
            int[] observed = { 7860, 328, 108654, 25 };
            bool[] available = { true, true, true, true };

            MultiSlotDeltaResult result = WalletIsolationMath.EvaluateMultiSlotDeltas(
                profileCash: 0,
                baselines: baselines,
                observed: observed,
                available: available,
                backup: backup);

            Assert.True(result.HadSuspiciousDelta);
            Assert.Equal(0, result.SuspiciousSlotIndex);
            Assert.Equal(7860, result.SuspiciousDelta);
            Assert.True(result.Changed);
            Assert.Equal(25, result.AcceptedDelta);
            Assert.Equal(25, result.NewProfileCash);
            Assert.Equal("MP0", WalletIsolationMath.FormatSlotNames(result.ChangedSlotMask));
        }

        [Fact]
        public void EvaluateMultiSlotDeltas_IgnoresUnwritableBaselineMatchingStoryCash()
        {
            var backup = new StoryCashBackup
            {
                MichaelCash = 7860,
                FranklinCash = 328,
                TrevorCash = 108654,
                ActiveSlotIndex = 1,
                IsActive = true
            };

            // SP0/SP2 stayed at Story values and were calibrated as baselines; pickup adds +$14 to SP0 -> 7874
            int[] baselines = { 7860, 0, 108654, 0 };
            int[] observed = { 7874, 0, 108654, 0 };
            bool[] available = { true, true, true, false };

            MultiSlotDeltaResult result = WalletIsolationMath.EvaluateMultiSlotDeltas(
                profileCash: 0,
                baselines: baselines,
                observed: observed,
                available: available,
                backup: backup);

            Assert.True(result.Changed);
            Assert.False(result.HadSuspiciousDelta);
            Assert.Equal(14, result.AcceptedDelta);
            Assert.Equal(14, result.NewProfileCash);
        }

        [Fact]
        public void EconomyService_CreditsAndClampsSafely()
        {
            CharacterProfile profile = CharacterProfile.CreateNewHardcore("slot-econ", "Nomad", CharacterGender.Male, SpawnPresets.Default);
            var economy = new EconomyService();

            Assert.Equal(0, economy.ApplyGameplayDelta(profile, 0, "noop"));
            Assert.Equal(25, economy.AddCash(profile, 25, "npc-pickup:SP0"));
            Assert.Equal(25, profile.Cash);
            Assert.Equal(0, economy.ApplyGameplayDelta(profile, -100, "fine"));
            Assert.Equal(0, profile.Cash);
        }

        [Fact]
        public void SandboxDriftGuardMath_RespectsFlagsModelMismatchAndCooldown()
        {
            uint expected = 0x705E61F2u; // mp_m_freemode_01
            uint franklin = 0x9B22DBAFu;

            Assert.False(SandboxDriftGuardMath.ShouldReapplyFreemodeModel(false, false, true, expected, franklin, 10000, -1));
            Assert.False(SandboxDriftGuardMath.ShouldReapplyFreemodeModel(true, true, true, expected, franklin, 10000, -1));
            Assert.False(SandboxDriftGuardMath.ShouldReapplyFreemodeModel(true, false, false, expected, franklin, 10000, -1));
            Assert.False(SandboxDriftGuardMath.ShouldReapplyFreemodeModel(true, false, true, expected, expected, 10000, -1));
            Assert.False(SandboxDriftGuardMath.ShouldReapplyFreemodeModel(true, false, true, expected, franklin, 12000, 10000, 5000));

            Assert.True(SandboxDriftGuardMath.ShouldReapplyFreemodeModel(true, false, true, expected, franklin, 10000, -1, 5000));
            Assert.True(SandboxDriftGuardMath.ShouldReapplyFreemodeModel(true, false, true, expected, franklin, 15000, 10000, 5000));
        }

        [Fact]
        public void PedCashPickupTracker_CreditsDroppedMoneyPropWhenCollectedNearPlayer()
        {
            var tracker = new PedCashPickupTracker();
            uint walletHash = PedCashPickupTracker.JoaatHash("prop_ld_wallet_01");

            // Tick 1: Baseline with pre-existing world prop (999) and alive NPC (101) carrying $24 at (10, 0, 0)
            CashPickupTickResult t1 = tracker.Update(
                1000, 0f, 0f, 0f, true,
                new[] { new PedCashObservation(101, 24, false, false, 10f, 0f, 0f) },
                new[] { new PickupPropObservation(999, walletHash, 0f, 0f, 0f) });
            Assert.Equal(0, t1.CollectedCash);

            // Tick 2: NPC defeated (dead) and drops new cash prop (501) at (10.5, 0, 0)
            CashPickupTickResult t2 = tracker.Update(
                1200, 5f, 0f, 0f, true,
                new[] { new PedCashObservation(101, 0, true, false, 10.5f, 0f, 0f) },
                new[]
                {
                    new PickupPropObservation(999, walletHash, 0f, 0f, 0f),
                    new PickupPropObservation(501, walletHash, 10.5f, 0f, 0f)
                });
            Assert.Equal(0, t2.CollectedCash);

            // Tick 3: Player walks onto (10.5, 0, 0) and GTA removes the pickup prop (501)
            CashPickupTickResult t3 = tracker.Update(
                1400, 10.2f, 0f, 0f, true,
                Array.Empty<PedCashObservation>(),
                new[] { new PickupPropObservation(999, walletHash, 0f, 0f, 0f) });
            Assert.Equal(24, t3.CollectedCash);

            // Tick 4: Pre-existing prop (999) vanishing later is ignored (not credited)
            CashPickupTickResult t4 = tracker.Update(
                1600, 0f, 0f, 0f, true,
                Array.Empty<PedCashObservation>(),
                Array.Empty<PickupPropObservation>());
            Assert.Equal(0, t4.CollectedCash);
        }

        [Fact]
        public void PedCashPickupTracker_ForceCollectsStuckGroundPickupAndSupportsCloseRangeFallback()
        {
            var tracker = new PedCashPickupTracker();
            uint cashPileHash = PedCashPickupTracker.JoaatHash("prop_cash_pile_01");

            // Setup stuck prop dropped by NPC 201 carrying $17
            tracker.Update(1000, 0f, 0f, 0f, true,
                new[] { new PedCashObservation(201, 17, false, true, 8f, 0f, 0f) },
                Array.Empty<PickupPropObservation>());

            tracker.Update(1200, 0f, 0f, 0f, true,
                new[] { new PedCashObservation(201, 0, true, true, 8f, 0f, 0f) },
                new[] { new PickupPropObservation(601, cashPileHash, 8f, 0f, 0f) });

            // Player stands directly over stuck pickup (601) at t=1400, still present at t=1700 -> force collect!
            CashPickupTickResult waitTick = tracker.Update(1400, 8f, 0.2f, 0f, true,
                Array.Empty<PedCashObservation>(),
                new[] { new PickupPropObservation(601, cashPileHash, 8f, 0f, 0f) });
            Assert.Equal(0, waitTick.CollectedCash);

            CashPickupTickResult forceTick = tracker.Update(1700, 8f, 0.2f, 0f, true,
                Array.Empty<PedCashObservation>(),
                new[] { new PickupPropObservation(601, cashPileHash, 8f, 0f, 0f) });
            Assert.Equal(17, forceTick.CollectedCash);
            Assert.Contains(601, forceTick.ForceDeletePropHandles);

            // Close-range melee knockout where cash vanishes before next tick (money goes 32 -> 0 within 3m)
            tracker.Update(2000, 20f, 0f, 0f, true,
                new[] { new PedCashObservation(202, 32, false, false, 21f, 0f, 0f) },
                Array.Empty<PickupPropObservation>());

            CashPickupTickResult waitSpawn = tracker.Update(2150, 21f, 0f, 0f, true,
                new[] { new PedCashObservation(202, 0, true, false, 21f, 0f, 0f) },
                Array.Empty<PickupPropObservation>());
            Assert.Equal(0, waitSpawn.CollectedCash);

            CashPickupTickResult closeRangeCredit = tracker.Update(2600, 21f, 0f, 0f, true,
                new[] { new PedCashObservation(202, 0, true, false, 21f, 0f, 0f) },
                Array.Empty<PickupPropObservation>());
            Assert.Equal(32, closeRangeCredit.CollectedCash);
        }

        [Fact]
        public void PedCashPickupTracker_RegisterExternalCashDrop_CollectsExactTierAmountWithoutDoubleCountingPed()
        {
            var tracker = new PedCashPickupTracker();
            uint cashModel = PedCashPickupTracker.JoaatHash("prop_cash_pile_01");

            // Prior tick observed ped 77 carrying $22 ambient pocket money.
            tracker.Update(900, 15f, 20f, 30f, true,
                new[] { new PedCashObservation(77, 22, false, false, 10f, 0f, 0f) },
                Array.Empty<PickupPropObservation>());

            // Extortion forces ped 77 to drop $215 and clears ped pocket money to 0.
            tracker.RegisterExternalCashDrop(nowMs: 1000, x: 10f, y: 20f, z: 30f, cashValue: 215, sourcePedHandle: 77);

            var pedsAfterExtortion = new[] { new PedCashObservation(77, 0, false, false, 10f, 0f, 0f) };
            var props = new[] { new PickupPropObservation(901, cashModel, 10.2f, 20.1f, 30f) };

            CashPickupTickResult matchTick = tracker.Update(1200, 15f, 20f, 30f, isPlayerAlive: true, pedsAfterExtortion, props);
            Assert.Equal(0, matchTick.CollectedCash);

            CashPickupTickResult collectTick = tracker.Update(1500, 10.3f, 20.1f, 30f, isPlayerAlive: true, pedsAfterExtortion, Array.Empty<PickupPropObservation>());
            Assert.Equal(215, collectTick.CollectedCash);

            // Subsequent death of already-extorted ped (currentMoney == 0) grants nothing extra.
            var deadPed = new[] { new PedCashObservation(77, 0, true, false, 10f, 0f, 0f) };
            CashPickupTickResult afterDeath = tracker.Update(1900, 10.3f, 20.1f, 30f, isPlayerAlive: true, deadPed, Array.Empty<PickupPropObservation>());
            Assert.Equal(0, afterDeath.CollectedCash);
        }

        [Fact]
        public void PedCashPickupTracker_PrunesClaimedPropHandle_SoRecycledHandleCreditsAgain()
        {
            var tracker = new PedCashPickupTracker();
            uint cashModel = PedCashPickupTracker.JoaatHash("prop_cash_pile_01");

            // Drop #1 uses prop handle 901 and is collected.
            tracker.RegisterExternalCashDrop(nowMs: 1000, x: 10f, y: 20f, z: 30f, cashValue: 100, sourcePedHandle: 1);
            tracker.Update(1100, 15f, 20f, 30f, true, Array.Empty<PedCashObservation>(),
                new[] { new PickupPropObservation(901, cashModel, 10f, 20f, 30f) });
            CashPickupTickResult firstCollect = tracker.Update(1300, 10.2f, 20f, 30f, true,
                Array.Empty<PedCashObservation>(), Array.Empty<PickupPropObservation>());
            Assert.Equal(100, firstCollect.CollectedCash);

            // Drop #2 reuses prop handle 901 (simulating GTA V handle recycling) and must still credit.
            tracker.RegisterExternalCashDrop(nowMs: 2000, x: 20f, y: 20f, z: 30f, cashValue: 250, sourcePedHandle: 2);
            tracker.Update(2100, 25f, 20f, 30f, true, Array.Empty<PedCashObservation>(),
                new[] { new PickupPropObservation(901, cashModel, 20f, 20f, 30f) });
            CashPickupTickResult secondCollect = tracker.Update(2300, 20.2f, 20f, 30f, true,
                Array.Empty<PedCashObservation>(), Array.Empty<PickupPropObservation>());
            Assert.Equal(250, secondCollect.CollectedCash);
        }

        [Fact]
        public void EconomyService_TryComputeNextBankBalance_EnforcesBounds()
        {
            Assert.True(EconomyService.TryComputeNextBankBalance(1000, 500, out int afterCredit));
            Assert.Equal(1500, afterCredit);

            Assert.True(EconomyService.TryComputeNextBankBalance(1000, -1000, out int afterExactDebit));
            Assert.Equal(0, afterExactDebit);

            Assert.False(EconomyService.TryComputeNextBankBalance(500, -501, out int afterUnderflow));
            Assert.Equal(500, afterUnderflow);

            Assert.False(EconomyService.TryComputeNextBankBalance(int.MaxValue - 10, 50, out int afterOverflow));
            Assert.Equal(int.MaxValue - 10, afterOverflow);
        }
    }
}
