namespace EvoV.AI
{
    /// <summary>
    /// Pure-C# tuning values for the DPO last-seen sector patrol. Kept outside the game module
    /// so the requested search sizes are unit-testable.
    /// </summary>
    public static class DpoPatrolTuning
    {
        /// <summary>Radius of the ring the recruited patrol cars drive around the last-seen point.</summary>
        public const float PatrolRadiusMeters = 500f;

        /// <summary>Radius of the DPO search-area blip drawn on the map.</summary>
        public const float BlipRadiusMeters = 500f;

        /// <summary>Number of patrol cars that split the ring into equal sectors.</summary>
        public const int MaxPatrolUnits = 3;

        /// <summary>Radius within which existing police cars are recruited.</summary>
        public const float RecruitRadiusMeters = 500f;

        /// <summary>Waypoints each car visits inside its own sector.</summary>
        public const int WaypointsPerSector = 4;

        /// <summary>
        /// A DPO record is only dropped when a cop is close enough for a positive face ID.
        /// Far sightings never clear it, so the 5-minute search survives long-range LOS.
        /// </summary>
        public const float PositiveIdMeters = 20f;
    }
}
