using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using EvoV.Core;
using EvoV.UI;
using Xunit;

namespace EvoV.Tests.UI
{
    public class SurvivalStatusHudLayoutTests
    {
        [Theory]
        [InlineData(200, 200, 1.0f)]
        [InlineData(150, 200, 0.5f)]
        [InlineData(100, 200, 0.0f)]
        [InlineData(50, 200, 0.0f)]
        [InlineData(250, 200, 1.0f)]
        [InlineData(200, 300, 0.5f)]
        [InlineData(150, 0, 0.5f)]
        public void NormalizeHealth_MapsGtaPedHealthToZeroOneRange(int health, int maxHealth, float expected)
        {
            Assert.Equal(expected, SurvivalHudSnapshot.NormalizeHealth(health, maxHealth), 3);
        }

        [Theory]
        [InlineData(0f, 0f)]
        [InlineData(50f, 0.5f)]
        [InlineData(100f, 1.0f)]
        [InlineData(-25f, 0f)]
        [InlineData(150f, 1.0f)]
        [InlineData(float.NaN, 0f)]
        [InlineData(float.PositiveInfinity, 0f)]
        public void NormalizePercent_ClampsAndSanitizesValues(float value, float expected)
        {
            Assert.Equal(expected, SurvivalHudSnapshot.NormalizePercent(value), 3);
        }

        [Theory]
        [InlineData(16f / 9f, 28f, 1052f)]
        [InlineData(4f / 3f, 24f, 1040f)]
        [InlineData(21f / 9f, 36f, 1050f)]
        [InlineData(float.NaN, float.NaN, float.NaN)]
        public void ComputeLayout_PlacesFiveNonOverlappingBarsRightOfMinimapInsideScreen(
            float aspectRatio,
            float safeLeftX,
            float safeBottomY)
        {
            SurvivalStatusHudLayout layout = SurvivalStatusHudLayout.Compute(safeLeftX, safeBottomY, aspectRatio);

            float expectedScreenW = (float.IsNaN(aspectRatio) || aspectRatio < 1f)
                ? 1080f * (16f / 9f)
                : 1080f * aspectRatio;

            Assert.True(layout.HealthBar.X >= SurvivalStatusHudLayout.MinimapWidthPx);
            Assert.True(layout.HealthBar.X + layout.HealthBar.W <= expectedScreenW);
            Assert.True(layout.HealthBar.Y >= 0f);
            Assert.True(layout.EnergyBar.Y + layout.EnergyBar.H <= 1080f);

            // Strict top-to-bottom ordering with positive gaps and no overlap.
            Assert.True(layout.HealthBar.Y + layout.HealthBar.H < layout.ArmorBar.Y);
            Assert.True(layout.ArmorBar.Y + layout.ArmorBar.H < layout.HungerBar.Y);
            Assert.True(layout.HungerBar.Y + layout.HungerBar.H < layout.ThirstBar.Y);
            Assert.True(layout.ThirstBar.Y + layout.ThirstBar.H < layout.EnergyBar.Y);

            if (!float.IsNaN(safeBottomY))
            {
                Assert.Equal(safeBottomY - SurvivalStatusHudLayout.BottomOffsetPx, layout.EnergyBar.Y + layout.EnergyBar.H, 2);
            }
        }

        [Fact]
        public void CharacterProfile_LegacyJsonWithoutNeedsFields_DefaultsNeedsToFull()
        {
            const string legacyJson = "{\"Id\":\"p1\",\"Name\":\"Nomad\",\"Cash\":501,\"Health\":185,\"Armor\":40}";
            var serializer = new DataContractJsonSerializer(typeof(CharacterProfile));
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(legacyJson)))
            {
                var profile = (CharacterProfile)serializer.ReadObject(ms);
                Assert.NotNull(profile);
                Assert.Equal(185, profile.Health);
                Assert.Equal(40, profile.Armor);
                Assert.Equal(100f, profile.Hunger);
                Assert.Equal(100f, profile.Thirst);
                Assert.Equal(100f, profile.Energy);
            }
        }
    }
}
