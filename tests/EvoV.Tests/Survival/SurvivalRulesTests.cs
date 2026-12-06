using System;
using System.Collections.Generic;
using EvoV.Core;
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
    }
}
