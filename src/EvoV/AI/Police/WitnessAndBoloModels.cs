namespace EvoV.AI
{
    public enum CrimeEventKind
    {
        Extortion = 0,
        Gunfire = 1,
        VehicleTheft = 2,
        Assault = 3,
        VehicularAssault = 4,
        Murder = 5,
        BodyLooting = 6
    }

    public enum BoloPhase
    {
        Idle = 0,
        Investigating = 1,
        HotPursuit = 2,
        Searching = 3
    }

    public enum PatrolCarPhase
    {
        Approaching = 0,
        Exiting = 1,
        SweepingOnFoot = 2,
        Departing = 3
    }

    public enum ApproachOutcome
    {
        KeepDriving = 0,
        ArrivedAtCenter = 1,
        StalledFar = 2
    }

    public sealed class SuspectAppearanceSnapshot
    {
        public SuspectAppearanceSnapshot(
            uint modelHash,
            int maskDrawable,
            int topDrawable,
            int topTexture,
            int pantsDrawable,
            int pantsTexture,
            int hatProp,
            int glassesProp,
            bool wasInVehicle,
            int vehicleHandle,
            uint vehicleModelHash,
            int vehiclePrimaryColor,
            string vehiclePlate)
        {
            ModelHash = modelHash;
            MaskDrawable = maskDrawable;
            TopDrawable = topDrawable;
            TopTexture = topTexture;
            PantsDrawable = pantsDrawable;
            PantsTexture = pantsTexture;
            HatProp = hatProp;
            GlassesProp = glassesProp;
            WasInVehicle = wasInVehicle;
            VehicleHandle = vehicleHandle;
            VehicleModelHash = vehicleModelHash;
            VehiclePrimaryColor = vehiclePrimaryColor;
            VehiclePlate = vehiclePlate ?? string.Empty;
        }

        public uint ModelHash { get; }
        public int MaskDrawable { get; }
        public int TopDrawable { get; }
        public int TopTexture { get; }
        public int PantsDrawable { get; }
        public int PantsTexture { get; }
        public int HatProp { get; }
        public int GlassesProp { get; }
        public bool WasInVehicle { get; }
        public int VehicleHandle { get; }
        public uint VehicleModelHash { get; }
        public int VehiclePrimaryColor { get; }
        public string VehiclePlate { get; }
    }

    public readonly struct WitnessCandidate
    {
        public WitnessCandidate(
            int pedHandle,
            float x,
            float y,
            float z,
            bool isAlive,
            bool isCop,
            bool hasClearLos,
            float distanceToCrimeMeters,
            bool isIntimidatedOrBroken)
        {
            PedHandle = pedHandle;
            X = x;
            Y = y;
            Z = z;
            IsAlive = isAlive;
            IsCop = isCop;
            HasClearLos = hasClearLos;
            DistanceToCrimeMeters = distanceToCrimeMeters;
            IsIntimidatedOrBroken = isIntimidatedOrBroken;
        }

        public int PedHandle { get; }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public bool IsAlive { get; }
        public bool IsCop { get; }
        public bool HasClearLos { get; }
        public float DistanceToCrimeMeters { get; }
        public bool IsIntimidatedOrBroken { get; }
    }

    public readonly struct CopLosObservation
    {
        public CopLosObservation(int pedHandle, float distanceToPlayerMeters, bool hasClearLosToPlayer)
        {
            PedHandle = pedHandle;
            DistanceToPlayerMeters = distanceToPlayerMeters;
            HasClearLosToPlayer = hasClearLosToPlayer;
        }

        public int PedHandle { get; }
        public float DistanceToPlayerMeters { get; }
        public bool HasClearLosToPlayer { get; }
    }

    public sealed class WitnessStatusSnapshot
    {
        public static readonly WitnessStatusSnapshot Empty = new WitnessStatusSnapshot(
            BoloPhase.Idle,
            hasActiveWitness: false,
            witnessRemainingSeconds: 0f,
            investigationRemainingSeconds: 0f,
            currentAppearanceMatchesBolo: false);

        public WitnessStatusSnapshot(
            BoloPhase phase,
            bool hasActiveWitness,
            float witnessRemainingSeconds,
            float investigationRemainingSeconds,
            bool currentAppearanceMatchesBolo,
            int activeWitnessCount = 0)
        {
            Phase = phase;
            HasActiveWitness = hasActiveWitness;
            WitnessRemainingSeconds = witnessRemainingSeconds;
            InvestigationRemainingSeconds = investigationRemainingSeconds;
            CurrentAppearanceMatchesBolo = currentAppearanceMatchesBolo;
            ActiveWitnessCount = activeWitnessCount;
        }

        public BoloPhase Phase { get; }
        public bool HasActiveWitness { get; }
        public float WitnessRemainingSeconds { get; }
        public int ActiveWitnessCount { get; }
        public float InvestigationRemainingSeconds { get; }
        public bool CurrentAppearanceMatchesBolo { get; }
    }

    public sealed class BoloTickResult
    {
        public BoloTickResult(
            bool triggerHotPursuitThisTick,
            int desiredInitialWantedLevel,
            bool shouldClearEvoVSearchUnits,
            bool policeDidNotRecognizeThisTick,
            bool investigationExpired,
            bool dpoActivatedThisTick,
            bool dpoClearedThisTick,
            WitnessStatusSnapshot status)
        {
            TriggerHotPursuitThisTick = triggerHotPursuitThisTick;
            DesiredInitialWantedLevel = desiredInitialWantedLevel;
            ShouldClearEvoVSearchUnits = shouldClearEvoVSearchUnits;
            PoliceDidNotRecognizeThisTick = policeDidNotRecognizeThisTick;
            InvestigationExpired = investigationExpired;
            DpoActivatedThisTick = dpoActivatedThisTick;
            DpoClearedThisTick = dpoClearedThisTick;
            Status = status;
        }

        public bool TriggerHotPursuitThisTick { get; }
        public int DesiredInitialWantedLevel { get; }
        public bool ShouldClearEvoVSearchUnits { get; }
        public bool PoliceDidNotRecognizeThisTick { get; }
        public bool InvestigationExpired { get; }
        public bool DpoActivatedThisTick { get; }
        public bool DpoClearedThisTick { get; }
        public WitnessStatusSnapshot Status { get; }
    }

    /// <summary>
    /// Persistent DPO (Daftar Pencarian Orang) / DPKendaraan record. Survives while
    /// <see cref="BoloPhase"/> returns to Idle; matched/cleared via the appearance matcher.
    /// </summary>
    public sealed class DpoBulletin
    {
        public DpoBulletin(
            SuspectAppearanceSnapshot snapshot,
            float lastSeenX,
            float lastSeenY,
            float lastSeenZ,
            long activatedMs,
            bool isActive)
        {
            Snapshot = snapshot;
            LastSeenX = lastSeenX;
            LastSeenY = lastSeenY;
            LastSeenZ = lastSeenZ;
            ActivatedMs = activatedMs;
            IsActive = isActive;
        }

        public SuspectAppearanceSnapshot Snapshot { get; }
        public float LastSeenX { get; }
        public float LastSeenY { get; }
        public float LastSeenZ { get; }
        public long ActivatedMs { get; }
        public bool IsActive { get; private set; }

        internal void Deactivate()
        {
            IsActive = false;
        }

        public static bool RollNpcReport(System.Random random, double chance)
        {
            return random != null && chance > 0.0 && random.NextDouble() < chance;
        }

        public bool TryMatch(
            SuspectAppearanceSnapshot currentAppearance,
            float distanceToCopMeters,
            bool playerHoldingFirearm)
        {
            return CrimeWitnessAndBoloEngine.EvaluateAppearanceMatch(
                Snapshot,
                currentAppearance,
                distanceToCopMeters,
                playerHoldingFirearm);
        }

        public bool ShouldClear(
            SuspectAppearanceSnapshot currentAppearance,
            float distanceToCopMeters,
            bool playerHoldingFirearm)
        {
            return !TryMatch(currentAppearance, distanceToCopMeters, playerHoldingFirearm);
        }
    }
}
