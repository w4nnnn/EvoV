using System;
using System.Collections.Generic;
using System.Linq;
using EvoV.Sandbox;
using Xunit;

namespace EvoV.Tests.Sandbox
{
    public class SandboxIsolationTests
    {
        [Theory]
        [InlineData("main", false)]
        [InlineData("main_persistent", false)]
        [InlineData("startup", false)]
        [InlineData("freemode", false)]
        [InlineData("mission_triggerer_a", true)]
        [InlineData("clothes_shop_sp", true)]
        [InlineData("gunclub_shop", true)]
        [InlineData("cellphone_controller", true)]
        public void IsSafeToTerminate_ProtectsCoreScriptsAndAllowsStoryScripts(string scriptName, bool expectedSafe)
        {
            Assert.Equal(expectedSafe, StoryScriptCatalog.IsSafeToTerminate(scriptName));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("MAIN")]
        [InlineData("Main_Persistent")]
        [InlineData(" startup ")]
        [InlineData("FREEMODE")]
        [InlineData("respawn_controller")]
        [InlineData("shop_controller")]
        [InlineData("selector")]
        [InlineData("player_controller")]
        public void IsSafeToTerminate_RejectsNullEmptyCaseVariantsAndCriticalControllers(string scriptName)
        {
            Assert.False(StoryScriptCatalog.IsSafeToTerminate(scriptName));
        }

        [Fact]
        public void StoryScriptCatalog_HasNoOverlapBetweenProtectedAndTerminatedScripts()
        {
            Assert.NotEmpty(StoryScriptCatalog.ProtectedCoreScripts);
            Assert.NotEmpty(StoryScriptCatalog.TerminatedStoryScripts);

            var protectedSet = new HashSet<string>(StoryScriptCatalog.ProtectedCoreScripts, StringComparer.OrdinalIgnoreCase);
            var seenTerminated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string script in StoryScriptCatalog.TerminatedStoryScripts)
            {
                Assert.False(string.IsNullOrWhiteSpace(script));
                Assert.DoesNotContain(script, protectedSet);
                Assert.True(StoryScriptCatalog.IsSafeToTerminate(script));
                Assert.True(seenTerminated.Add(script), $"Duplicate script in TerminatedStoryScripts: {script}");
            }

            foreach (string coreScript in StoryScriptCatalog.ProtectedCoreScripts)
            {
                Assert.False(string.IsNullOrWhiteSpace(coreScript));
                Assert.False(StoryScriptCatalog.IsSafeToTerminate(coreScript));
            }
        }

        [Theory]
        [InlineData(6, true)]    // Player
        [InlineData(7, true)]    // North
        [InlineData(8, true)]    // Waypoint
        [InlineData(61, false)]  // Hospital (vanilla suppressed; EvoV MLO pharmacies protected by handle)
        [InlineData(162, true)]  // PointOfInterest
        [InlineData(185, true)]  // PlayerPositon
        [InlineData(425, true)]  // PlayerNoColor
        [InlineData(73, false)]  // Clothes
        [InlineData(110, false)] // AmmuNation
        [InlineData(78, false)]  // Michael
        [InlineData(66, false)]  // StrangersAndFreaks
        public void IsProtectedBlipSprite_ProtectsPlayerHospitalNorthAndWaypointBlips(int spriteId, bool expectedProtected)
        {
            Assert.Equal(expectedProtected, StoryScriptCatalog.IsProtectedBlipSprite(spriteId));
        }

        [Fact]
        public void StoryScriptCatalog_SuppressedBlipsAreDistinctAndNeverProtected()
        {
            Assert.NotEmpty(StoryScriptCatalog.ProtectedBlipSprites);
            Assert.NotEmpty(StoryScriptCatalog.SuppressedBlipSprites);

            var protectedBlips = new HashSet<int>(StoryScriptCatalog.ProtectedBlipSprites);
            var seenSuppressed = new HashSet<int>();

            foreach (int spriteId in StoryScriptCatalog.SuppressedBlipSprites)
            {
                Assert.DoesNotContain(spriteId, protectedBlips);
                Assert.False(StoryScriptCatalog.IsProtectedBlipSprite(spriteId));
                Assert.True(seenSuppressed.Add(spriteId), $"Duplicate blip sprite in SuppressedBlipSprites: {spriteId}");
            }
        }

        [Fact]
        public void StoryScriptCatalog_UsesVerifiedBlipSpriteValuesForLamarDAndBennys()
        {
            Assert.Contains(445, StoryScriptCatalog.SuppressedBlipSprites); // LamarD
            Assert.Contains(446, StoryScriptCatalog.SuppressedBlipSprites); // Bennys
            Assert.DoesNotContain(426, StoryScriptCatalog.SuppressedBlipSprites); // GunCar
            Assert.DoesNotContain(427, StoryScriptCatalog.SuppressedBlipSprites); // Speedboat
        }

        [Theory]
        [InlineData(36)]  // CableCar
        [InlineData(225)] // PersonalVehicleCar
        [InlineData(226)] // PersonalVehicleBike
        [InlineData(314)] // RaceAir
        [InlineData(435)] // StuntRace
        public void StoryScriptCatalog_DoesNotProtectWorldActivityOrVehicleBlips(int spriteId)
        {
            Assert.False(StoryScriptCatalog.IsProtectedBlipSprite(spriteId));
        }

        [Theory]
        [InlineData(-0.5f, 0.0f)]
        [InlineData(0.65f, 0.65f)]
        [InlineData(2.5f, 1.0f)]
        [InlineData(float.NaN, 0.7f)]
        public void ClampDensity_BoundsMultiplierToValidRange(float input, float expected)
        {
            Assert.Equal(expected, WorldDensityModule.ClampDensity(input), 3);
        }

        [Theory]
        [InlineData(0.0f, 0.0f)]
        [InlineData(1.0f, 1.0f)]
        [InlineData(float.PositiveInfinity, 0.7f)]
        [InlineData(float.NegativeInfinity, 0.7f)]
        public void ClampDensity_HandlesBoundariesAndInfinities(float input, float expected)
        {
            Assert.Equal(expected, WorldDensityModule.ClampDensity(input), 3);
        }
    }
}
