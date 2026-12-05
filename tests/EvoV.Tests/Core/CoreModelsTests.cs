using EvoV.Core;
using Xunit;

namespace EvoV.Tests.Core
{
    public class CoreModelsTests
    {
        [Fact]
        public void CreateDefaultConfig_UsesExpectedHardcoreAndHardwareDefaults()
        {
            EvoVConfig config = EvoVConfig.CreateDefault();

            Assert.Equal("F7", config.ToggleMenuKey);
            Assert.Equal(30, config.AutoSaveIntervalSeconds);
            Assert.InRange(config.PedDensity, 0.5f, 1.0f);
            Assert.InRange(config.VehicleDensity, 0.5f, 1.0f);
            Assert.True(config.EnableWanted);
            Assert.False(config.EnableDebugLog);
            Assert.False(config.ShowDebugOverlay);
            Assert.Equal(1024, config.MaxLogFileSizeKb);
        }

        [Fact]
        public void CreateNewHardcoreProfile_StartsWithZeroCashAndNoWeapons()
        {
            SpawnPointPreset spawn = SpawnPresets.Default;
            CharacterProfile profile = CharacterProfile.CreateNewHardcore("slot-1", "Nomad", CharacterGender.Male, spawn);

            Assert.Equal("slot-1", profile.Id);
            Assert.Equal("Nomad", profile.Name);
            Assert.Equal(CharacterGender.Male, profile.Gender);
            Assert.Equal(0, profile.Cash);
            Assert.Empty(profile.Weapons);
            Assert.Equal(200, profile.Health);
            Assert.Equal(0, profile.Armor);
            Assert.Equal(spawn.X, profile.SpawnX);
            Assert.Equal(spawn.Y, profile.SpawnY);
            Assert.Equal(spawn.Z, profile.SpawnZ);
            Assert.Equal(20, profile.Appearance.MicroMorphs.Length);
            Assert.Equal(13, profile.Appearance.Overlays.Length);
            Assert.Equal(12, profile.Appearance.Components.Length);
            Assert.Equal(9, profile.Appearance.Props.Length);
        }

        [Fact]
        public void SpawnPresets_ProvidesMultipleValidStartingLocations()
        {
            Assert.True(SpawnPresets.All.Count >= 4);
            Assert.NotNull(SpawnPresets.Default);
        }
    }
}
