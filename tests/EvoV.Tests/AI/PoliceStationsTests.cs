using System;
using System.Collections.Generic;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class PoliceStationsTests
    {
        [Fact]
        public void FindNearest_ReturnsMissionRow_ForDowntownCoordinates()
        {
            PoliceStation station = PoliceStations.FindNearest(300f, -600f, 30f);
            Assert.Equal("mission-row", station.Id);
        }

        [Fact]
        public void FindNearest_ReturnsPaleto_ForNorthWestCoordinates()
        {
            PoliceStation station = PoliceStations.FindNearest(-240f, 6320f, 32f);
            Assert.Equal("paleto-bay", station.Id);
        }

        [Fact]
        public void FindNearest_ReturnsDefault_ForNonFiniteInput()
        {
            Assert.Same(PoliceStations.Default, PoliceStations.FindNearest(float.NaN, 0f, 0f));
            Assert.Same(PoliceStations.Default, PoliceStations.FindNearest(0f, float.PositiveInfinity, 0f));
        }

        [Fact]
        public void All_IsNonEmpty_AndHasUniqueIds()
        {
            Assert.NotEmpty(PoliceStations.All);
            var seen = new HashSet<string>();
            foreach (PoliceStation station in PoliceStations.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(station.Id));
                Assert.True(seen.Add(station.Id), $"duplicate station id: {station.Id}");
            }
        }
    }
}
