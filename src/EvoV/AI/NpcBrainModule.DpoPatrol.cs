namespace EvoV.AI
{
    public sealed partial class NpcBrainModule
    {
        private enum DpoPatrolPhase
        {
            Patrolling = 0,
            Departing = 1
        }

        /// <summary>
        /// One police car assigned to the DPO last-seen sector patrol. Distinct from the single
        /// investigation <see cref="PatrolCarUnit"/> so pursuit/investigation state is untouched.
        /// </summary>
        private sealed class DpoPatrolUnit
        {
            public int CarHandle;
            public int DriverHandle;
            public int PassengerHandle;
            public bool IsRecruited;
            public int SectorIndex;
            public DpoPatrolPhase Phase;
            public int WaypointIndex;
            public float TargetX;
            public float TargetY;
            public long LastDispatchedMs;
            public float DespawnX;
            public float DespawnY;
            public long LastTickMs;
        }
    }
}