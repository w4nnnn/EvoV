using System;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class BoloSectorPatrolTests
    {
        private static float Distance2D(float ax, float ay, float bx, float by)
        {
            float dx = ax - bx;
            float dy = ay - by;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        [Fact]
        public void SectorWaypoints_LieOnRadius_AndStartAtSectorAngles()
        {
            PatrolWaypoint s0 = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, sectorIndex: 0, sectorCount: 3, waypointIndex: 0, waypointsPerSector: 4);
            PatrolWaypoint s1 = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, sectorIndex: 1, sectorCount: 3, waypointIndex: 0, waypointsPerSector: 4);
            PatrolWaypoint s2 = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, sectorIndex: 2, sectorCount: 3, waypointIndex: 0, waypointsPerSector: 4);

            Assert.InRange(Distance2D(0f, 0f, s0.X, s0.Y), 499f, 501f);
            Assert.InRange(Distance2D(0f, 0f, s1.X, s1.Y), 499f, 501f);
            Assert.InRange(Distance2D(0f, 0f, s2.X, s2.Y), 499f, 501f);

            // sector 0 -> 0deg (east), sector 1 -> 120deg, sector 2 -> 240deg
            Assert.InRange(s0.X, 499f, 501f);
            Assert.InRange(s0.Y, -1f, 1f);
            Assert.InRange(s1.X, -251f, -249f);
            Assert.InRange(s1.Y, 432f, 434f);
            Assert.InRange(s2.X, -251f, -249f);
            Assert.InRange(s2.Y, -434f, -432f);
        }

        [Fact]
        public void SectorWaypoints_AdvanceWithinSector_AndWrapAtSectorLength()
        {
            PatrolWaypoint first = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(100f, 200f, 30f, 500f, 0, 3, 0, 4);
            PatrolWaypoint second = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(100f, 200f, 30f, 500f, 0, 3, 1, 4);
            PatrolWaypoint wrapped = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(100f, 200f, 30f, 500f, 0, 3, 4, 4);

            Assert.True(Distance2D(first.X, first.Y, second.X, second.Y) > 100f);
            Assert.InRange(Distance2D(first.X, first.Y, wrapped.X, wrapped.Y), 0f, 0.5f);

            // sector 0's last step (3) must stay below sector 1's start angle (no overlap)
            PatrolWaypoint last0 = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, 0, 3, 3, 4);
            PatrolWaypoint first1 = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, 1, 3, 0, 4);
            float last0Angle = (float)Math.Atan2(last0.Y, last0.X);
            float first1Angle = (float)Math.Atan2(first1.Y, first1.X);
            Assert.True(last0Angle < first1Angle);
        }

        [Fact]
        public void SectorWaypoints_ClampNegativeAndOverflowInputs()
        {
            PatrolWaypoint negativeSector = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, -1, 3, -1, 4);
            PatrolWaypoint expected = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(0f, 0f, 0f, 500f, 2, 3, 3, 4);
            Assert.InRange(Distance2D(negativeSector.X, negativeSector.Y, expected.X, expected.Y), 0f, 0.5f);
        }
    }
}
