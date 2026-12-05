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
    }
}
