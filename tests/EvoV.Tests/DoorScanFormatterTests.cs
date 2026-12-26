using System.Collections.Generic;
using EvoV.Diagnostics;
using Xunit;

namespace EvoV.Tests
{
    public sealed class DoorScanFormatterTests
    {
        [Theory]
        [InlineData(1.10f, 0.12f, 2.20f, true)]   // Standard single door
        [InlineData(0.10f, 1.45f, 2.40f, true)]   // Rotated door leaf (depth > width)
        [InlineData(2.60f, 0.25f, 3.10f, true)]   // Wide sliding / commercial door
        [InlineData(0.35f, 0.35f, 0.40f, false)]  // Small table / clutter prop
        [InlineData(1.20f, 1.10f, 2.10f, false)]  // Thick cabinet / vending machine
        [InlineData(0.80f, 0.15f, 0.90f, false)]  // Too short (fence / sign)
        [InlineData(float.NaN, 0.12f, 2.20f, false)]
        public void IsLikelyDoor_ClassifiesDimensionsAccurately(
            float width, float depth, float height, bool expected)
        {
            Assert.Equal(expected, DoorScanFormatter.IsLikelyDoor(width, depth, height));
        }

        [Fact]
        public void FormatHashHex_ConvertsNegativeSignedIntToUnsignedHex()
        {
            Assert.Equal("0x9B7E5A1F", DoorScanFormatter.FormatHashHex(unchecked((int)0x9B7E5A1F)));
            Assert.Equal("0x0000002A", DoorScanFormatter.FormatHashHex(42));
        }

        [Fact]
        public void SelectTopCandidates_PrioritizesAimedThenLikelyDoorThenDistance()
        {
            var closeClutter = new DoorScanCandidate(100, 0f, 0f, 0f, 0f, 0.5f, 0.3f, 0.3f, 0.4f, 0, isAimed: false);
            var farDoor = new DoorScanCandidate(200, 1f, 2f, 3f, 90f, 3.2f, 1.1f, 0.12f, 2.2f, 12, isAimed: false);
            var nearDoor = new DoorScanCandidate(300, 1f, 2f, 3f, 90f, 1.8f, 1.1f, 0.12f, 2.2f, 12, isAimed: false);
            var aimedProp = new DoorScanCandidate(400, 4f, 5f, 6f, 180f, 4.5f, 0.5f, 0.5f, 1.0f, 12, isAimed: true);

            var sorted = DoorScanFormatter.SelectTopCandidates(
                new List<DoorScanCandidate> { closeClutter, farDoor, nearDoor, aimedProp },
                maxCount: 3);

            Assert.Equal(3, sorted.Count);
            Assert.Equal(400, sorted[0].ModelHash); // Aimed first
            Assert.Equal(300, sorted[1].ModelHash); // Closer likely door second
            Assert.Equal(200, sorted[2].ModelHash); // Farther likely door third
        }

        [Fact]
        public void FormatLogLines_IncludesHeaderDetailsAndJsonForDoors()
        {
            int hash = unchecked((int)0x9B7E5A1F);
            var door = new DoorScanCandidate(hash, 123.4567f, -456.7890f, 29.1234f, 90.0f, 1.42f, 1.10f, 0.12f, 2.20f, 12345, isAimed: true);

            var lines = DoorScanFormatter.FormatLogLines(122.0f, -456.0f, 29.0f, 12345, new[] { door }, totalFound: 3);

            Assert.Equal(3, lines.Count);
            Assert.Contains("[DoorScan] Player=(122.0000f, -456.0000f, 29.0000f) InteriorId=12345 Found=3 Showing=1", lines[0]);
            Assert.Contains("[AIM|DOOR]", lines[1]);
            Assert.Contains("0x9B7E5A1F", lines[1]);
            Assert.Contains("\"modelHash\": " + hash, lines[2]);
            Assert.Contains("\"hashHex\": \"0x9B7E5A1F\"", lines[2]);
            Assert.Contains("\"x\": 123.4567", lines[2]);
        }

        [Fact]
        public void FormatShortSummary_HandlesEmptyAndMultipleCandidates()
        {
            Assert.Null(DoorScanFormatter.FormatShortSummary(new List<DoorScanCandidate>(), 0));

            int hash = unchecked((int)0x9B7E5A1F);
            var door = new DoorScanCandidate(hash, 0f, 0f, 0f, 0f, 1.4f, 1.1f, 0.12f, 2.2f, 0, isAimed: false);
            string summary = DoorScanFormatter.FormatShortSummary(new[] { door }, totalFound: 4);

            Assert.NotNull(summary);
            Assert.Contains("[DOOR]", summary);
            Assert.Contains("0x9B7E5A1F", summary);
            Assert.Contains("1.4m", summary);
            Assert.Contains("(+3 di log)", summary);
        }
    }
}
