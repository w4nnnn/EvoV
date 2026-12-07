using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class DpoPatrolTuningTests
    {
        [Fact]
        public void SearchRadii_MatchRequestedFiveHundredMetres()
        {
            Assert.Equal(500f, DpoPatrolTuning.PatrolRadiusMeters);
            Assert.Equal(500f, DpoPatrolTuning.BlipRadiusMeters);
            Assert.Equal(500f, DpoPatrolTuning.RecruitRadiusMeters);
        }

        [Fact]
        public void SectorSplit_UsesThreeCarsWithFourWaypointsEach()
        {
            Assert.Equal(3, DpoPatrolTuning.MaxPatrolUnits);
            Assert.Equal(4, DpoPatrolTuning.WaypointsPerSector);
        }
    }
}
