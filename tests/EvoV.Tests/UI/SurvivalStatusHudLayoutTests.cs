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

        [Theory]
        [InlineData(1000f, 1.0f)]
        [InlineData(500f, 0.5f)]
        [InlineData(0f, 0.0f)]
        [InlineData(-250f, 0.0f)]
        [InlineData(float.NaN, 0.0f)]
        public void NormalizeEngineHealth_MapsGtaEngineHealthToZeroOne(float engineHealth, float expected)
        {
            Assert.Equal(expected, VehicleHudSnapshot.NormalizeEngineHealth(engineHealth), 3);
        }

        [Theory]
        [InlineData(65f, 65f, 1.0f)]
        [InlineData(32.5f, 65f, 0.5f)]
        [InlineData(0f, 65f, 0.0f)]
        [InlineData(100f, 100f, 1.0f)]
        [InlineData(float.NaN, 65f, 0.0f)]
        public void NormalizeFuel_MapsFuelAgainstCapacity(float fuel, float capacity, float expected)
        {
            Assert.Equal(expected, VehicleHudSnapshot.NormalizeFuel(fuel, capacity), 3);
        }

        [Theory]
        [InlineData(0f, "N")]
        [InlineData(45f, "NW")]
        [InlineData(90f, "W")]
        [InlineData(135f, "SW")]
        [InlineData(180f, "S")]
        [InlineData(225f, "SE")]
        [InlineData(270f, "E")]
        [InlineData(315f, "NE")]
        [InlineData(359f, "N")]
        public void FormatCompassHeading_MapsGtaCounterClockwiseAngles(float heading, string expected)
        {
            Assert.Equal(expected, VehicleHudSnapshot.FormatCompassHeading(heading));
        }

        [Theory]
        [InlineData(0, 0f, "N")]
        [InlineData(0, 5f, "R")]
        [InlineData(3, 25f, "3")]
        public void FormatGearLabel_FormatsNeutralReverseAndForwardGears(int gear, float speedMps, string expected)
        {
            Assert.Equal(expected, VehicleHudSnapshot.FormatGearLabel(gear, speedMps));
        }
    }
}
