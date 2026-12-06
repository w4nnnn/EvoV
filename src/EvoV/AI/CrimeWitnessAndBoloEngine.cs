using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    /// <summary>
    /// Pure-C# witness crime reporting and GTA 6-style BOLO appearance/vehicle matcher.
    /// </summary>
    public sealed class CrimeWitnessAndBoloEngine
    {
        public const float WitnessTimerSeconds = 7.0f;
        public const float InvestigationDurationSeconds = 45.0f;
        public const float CloseRangeDriverCheckMeters = 10.0f;
        public const float GeneralBoloLosMeters = 50.0f;
        public const float OpenWeaponImmediateIdMeters = 18.0f;
        public const float MaxWitnessCancelEscapeMeters = 55.0f;
        public const float MaxWitnessSightMeters = 32.0f;
        public const float MaxGunfireAudibleMeters = 18.0f;
        public const float SearchingDurationSeconds = 25.0f;
        public const long DpoPatrolDurationMs = 300000;
        public const double DpoNpcReportChance = 0.08;

        private const long WitnessTimerMs = 7000;
        private const long InvestigationDurationMs = 45000;
        private const long HotPursuitStarGraceMs = 2000;
        private const long SearchingDurationMs = 25000;
        private const long MaxTickDeltaMs = 120000;

        private readonly HashSet<int> _notifiedMissedCopHandles = new HashSet<int>();
        private readonly Random _rng = new Random();

        private long _lastUpdateMs;
        private long _witnessRemainingMs;
        private long _investigationRemainingMs;
        private long _hotPursuitStartedMs;
        private long _searchingRemainingMs;
        private long _dpoPatrolUntilMs;
        private bool _sawPositiveVanillaWanted;
        private bool _pendingImmediateHotPursuitTrigger;
        private int _pendingWantedLevel = 1;

        private SuspectAppearanceSnapshot _pendingWitnessBolo;
        private float _pendingCrimeX;
        private float _pendingCrimeY;
        private float _pendingCrimeZ;
        private CrimeEventKind _pendingCrimeKind;

        public BoloPhase CurrentBoloPhase { get; private set; }
        public int ActiveWitnessPedHandle { get; private set; }
        public float WitnessRemainingSeconds => Math.Max(0f, _witnessRemainingMs / 1000f);
        public float InvestigationRemainingSeconds => Math.Max(0f, _investigationRemainingMs / 1000f);
        public SuspectAppearanceSnapshot ActiveBolo { get; private set; }
        public DpoBulletin ActiveDpo { get; private set; }
        public bool FastEscalationActive { get; private set; }

        /// <summary>Test hook: overrides the NPC-report probability roll when non-null.</summary>
        internal Func<double> RollOverride { get; set; }
        public float LkpX { get; private set; }
        public float LkpY { get; private set; }
        public float LkpZ { get; private set; }
        public float LastSeenX { get; private set; }
        public float LastSeenY { get; private set; }
        public float LastSeenZ { get; private set; }

        public bool ShouldAllowVanillaWanted(bool enableWanted)
        {
            return enableWanted && CurrentBoloPhase == BoloPhase.HotPursuit;
        }

        public void NotifyCreatorOpenTick(long nowMs)
        {
            _lastUpdateMs = nowMs;
        }

        public void ReportCrime(
            long nowMs,
            CrimeEventKind kind,
            float crimeX,
            float crimeY,
            float crimeZ,
            SuspectAppearanceSnapshot suspect,
            IReadOnlyList<WitnessCandidate> candidates,
            bool enableWanted)
        {
            if (candidates == null || candidates.Count == 0)
            {
                return;
            }

            if (enableWanted)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    WitnessCandidate c = candidates[i];
                    if (c.PedHandle == 0 || !c.IsAlive || !c.IsCop)
                    {
                        continue;
                    }

                    bool copDetects = c.HasClearLos || (kind == CrimeEventKind.Gunfire && c.DistanceToCrimeMeters <= MaxGunfireAudibleMeters);
                    if (copDetects)
                    {
                        ActiveWitnessPedHandle = 0;
                        _witnessRemainingMs = 0;
                        ActiveBolo = suspect;
                        LkpX = crimeX;
                        LkpY = crimeY;
                        LkpZ = crimeZ;
                        LastSeenX = crimeX;
                        LastSeenY = crimeY;
                        LastSeenZ = crimeZ;
                        CurrentBoloPhase = BoloPhase.HotPursuit;
                        _hotPursuitStartedMs = nowMs;
                        _sawPositiveVanillaWanted = false;
                        FastEscalationActive = false;
                        ActiveDpo = null;
                        _dpoPatrolUntilMs = 0;
                        _pendingImmediateHotPursuitTrigger = true;
                        _pendingWantedLevel = kind == CrimeEventKind.Gunfire ? 2 : 1;
                        return;
                    }
                }
            }

            if (ActiveWitnessPedHandle != 0)
            {
                return;
            }

            WitnessCandidate bestWitness = default;
            bool found = false;
            float bestDist = float.MaxValue;

            for (int i = 0; i < candidates.Count; i++)
            {
                WitnessCandidate c = candidates[i];
                if (c.PedHandle == 0 || !c.IsAlive || c.IsCop || c.IsIntimidatedOrBroken)
                {
                    continue;
                }

                bool canNotice = (c.HasClearLos && c.DistanceToCrimeMeters <= MaxWitnessSightMeters) ||
                                 (kind == CrimeEventKind.Gunfire && c.DistanceToCrimeMeters <= MaxGunfireAudibleMeters);
                if (!canNotice)
                {
                    continue;
                }

                if (c.DistanceToCrimeMeters < bestDist)
                {
                    bestDist = c.DistanceToCrimeMeters;
                    bestWitness = c;
                    found = true;
                }
            }

            if (found)
            {
                ActiveWitnessPedHandle = bestWitness.PedHandle;
                _witnessRemainingMs = WitnessTimerMs;
                _pendingWitnessBolo = suspect;
                _pendingCrimeX = crimeX;
                _pendingCrimeY = crimeY;
                _pendingCrimeZ = crimeZ;
                _pendingCrimeKind = kind;
                _lastUpdateMs = nowMs;
            }
        }

        public BoloTickResult Update(
            long nowMs,
            bool isCreatorOpen,
            bool enableWanted,
            int vanillaWantedLevel,
            float playerX,
            float playerY,
            float playerZ,
            bool playerHoldingFirearm,
            SuspectAppearanceSnapshot currentAppearance,
            WitnessCandidate currentWitnessState,
            IReadOnlyList<CopLosObservation> nearbyCops,
            bool policeCurrentlySeePlayer = true,
            float? policeSpottedX = null,
            float? policeSpottedY = null,
            float? policeSpottedZ = null)
        {
            long deltaMs = _lastUpdateMs > 0 && nowMs >= _lastUpdateMs
                ? Math.Min(MaxTickDeltaMs, nowMs - _lastUpdateMs)
                : 0L;
            _lastUpdateMs = nowMs;

            bool triggerHotPursuit = false;
            int desiredWanted = _pendingWantedLevel;
            bool clearUnits = false;
            bool copMissed = false;
            bool investigationExpired = false;
            bool dpoActivated = false;
            bool dpoCleared = false;
            bool startedOrRefreshedInvestigationThisTick = false;

            if (ActiveWitnessPedHandle != 0)
            {
                bool witnessInvalid = currentWitnessState.PedHandle != ActiveWitnessPedHandle ||
                                      !currentWitnessState.IsAlive ||
                                      currentWitnessState.IsIntimidatedOrBroken ||
                                      DistanceSq(playerX, playerY, playerZ, currentWitnessState.X, currentWitnessState.Y, currentWitnessState.Z) >
                                      (MaxWitnessCancelEscapeMeters * MaxWitnessCancelEscapeMeters);

                if (witnessInvalid)
                {
                    CancelActiveWitness();
                }
                else if (!isCreatorOpen)
                {
                    _witnessRemainingMs -= deltaMs;
                    if (_witnessRemainingMs <= 0)
                    {
                        CompleteActiveWitness(nowMs, enableWanted);
                        startedOrRefreshedInvestigationThisTick = enableWanted;
                    }
                }
            }

            if (!enableWanted && (CurrentBoloPhase != BoloPhase.Idle || ActiveDpo != null))
            {
                CurrentBoloPhase = BoloPhase.Idle;
                ActiveBolo = null;
                _investigationRemainingMs = 0;
                _pendingImmediateHotPursuitTrigger = false;
                FastEscalationActive = false;
                if (ActiveDpo != null)
                {
                    ActiveDpo = null;
                    _dpoPatrolUntilMs = 0;
                    dpoCleared = true;
                }

                clearUnits = true;
            }

            bool currentMatchesForHud = false;
            if (CurrentBoloPhase == BoloPhase.Investigating)
            {
                if (!isCreatorOpen && !startedOrRefreshedInvestigationThisTick)
                {
                    _investigationRemainingMs = Math.Max(0L, _investigationRemainingMs - deltaMs);
                }

                currentMatchesForHud = ActiveBolo != null && EvaluateAppearanceMatch(
                    ActiveBolo,
                    currentAppearance,
                    GeneralBoloLosMeters,
                    playerHoldingFirearm);

                if (nearbyCops != null && ActiveBolo != null && !isCreatorOpen)
                {
                    float admitMeters = FastEscalationActive ? FastEscalationDistanceMeters : GeneralBoloLosMeters;
                    for (int i = 0; i < nearbyCops.Count; i++)
                    {
                        CopLosObservation cop = nearbyCops[i];
                        if (!cop.HasClearLosToPlayer || cop.DistanceToPlayerMeters > admitMeters)
                        {
                            continue;
                        }

                        if (EvaluateAppearanceMatch(ActiveBolo, currentAppearance, cop.DistanceToPlayerMeters, playerHoldingFirearm, FastEscalationActive))
                        {
                            CurrentBoloPhase = BoloPhase.HotPursuit;
                            _hotPursuitStartedMs = nowMs;
                            _sawPositiveVanillaWanted = false;
                            LastSeenX = playerX;
                            LastSeenY = playerY;
                            LastSeenZ = playerZ;
                            FastEscalationActive = false;
                            triggerHotPursuit = true;
                            desiredWanted = _pendingCrimeKind == CrimeEventKind.Gunfire ? 2 : 1;
                            break;
                        }

                        if (_notifiedMissedCopHandles.Add(cop.PedHandle))
                        {
                            copMissed = true;
                        }
                    }
                }

                if (CurrentBoloPhase == BoloPhase.Investigating && _investigationRemainingMs <= 0)
                {
                    CurrentBoloPhase = BoloPhase.Idle;
                    ActiveBolo = null;
                    FastEscalationActive = false;
                    clearUnits = true;
                    investigationExpired = true;
                }
            }
            else if (CurrentBoloPhase == BoloPhase.Searching)
            {
                if (!isCreatorOpen)
                {
                    _searchingRemainingMs = Math.Max(0L, _searchingRemainingMs - deltaMs);
                }

                currentMatchesForHud = ActiveBolo != null && EvaluateAppearanceMatch(
                    ActiveBolo,
                    currentAppearance,
                    GeneralBoloLosMeters,
                    playerHoldingFirearm);

                if (nearbyCops != null && ActiveBolo != null && !isCreatorOpen)
                {
                    float admitMeters = FastEscalationActive ? FastEscalationDistanceMeters : GeneralBoloLosMeters;
                    for (int i = 0; i < nearbyCops.Count; i++)
                    {
                        CopLosObservation cop = nearbyCops[i];
                        if (!cop.HasClearLosToPlayer || cop.DistanceToPlayerMeters > admitMeters)
                        {
                            continue;
                        }

                        if (EvaluateAppearanceMatch(ActiveBolo, currentAppearance, cop.DistanceToPlayerMeters, playerHoldingFirearm, FastEscalationActive))
                        {
                            CurrentBoloPhase = BoloPhase.HotPursuit;
                            _hotPursuitStartedMs = nowMs;
                            _sawPositiveVanillaWanted = false;
                            LastSeenX = playerX;
                            LastSeenY = playerY;
                            LastSeenZ = playerZ;
                            FastEscalationActive = false;
                            triggerHotPursuit = true;
                            desiredWanted = _pendingCrimeKind == CrimeEventKind.Gunfire ? 2 : 1;
                            break;
                        }
                    }
                }

                if (CurrentBoloPhase == BoloPhase.Searching && _searchingRemainingMs <= 0 && !isCreatorOpen)
                {
                    // Search failed: open a persistent DPO/DPK record at the last-seen position.
                    SuspectAppearanceSnapshot dpoSnapshot = ActiveBolo ?? currentAppearance;
                    CurrentBoloPhase = BoloPhase.Idle;
                    ActiveBolo = null;
                    FastEscalationActive = false;
                    clearUnits = true;
                    ActiveDpo = new DpoBulletin(dpoSnapshot, LastSeenX, LastSeenY, LastSeenZ, nowMs, isActive: true);
                    _dpoPatrolUntilMs = nowMs + DpoPatrolDurationMs;
                    dpoActivated = true;
                }
            }
            else if (CurrentBoloPhase == BoloPhase.HotPursuit)
            {
                if (_pendingImmediateHotPursuitTrigger)
                {
                    triggerHotPursuit = true;
                    _pendingImmediateHotPursuitTrigger = false;
                }

                if (vanillaWantedLevel > 0)
                {
                    _sawPositiveVanillaWanted = true;
                    if (policeCurrentlySeePlayer)
                    {
                        if (IsValidSpottedCoord(policeSpottedX, policeSpottedY, policeSpottedZ))
                        {
                            LastSeenX = policeSpottedX.Value;
                            LastSeenY = policeSpottedY.Value;
                            LastSeenZ = policeSpottedZ.Value;
                        }
                        else
                        {
                            LastSeenX = playerX;
                            LastSeenY = playerY;
                            LastSeenZ = playerZ;
                        }
                    }
                }
                else if (!isCreatorOpen)
                {
                    if (_sawPositiveVanillaWanted)
                    {
                        // Pursuit lost after a real chase: sweep the last-seen position before
                        // falling back to a persistent DPO/DPK record.
                        _searchingRemainingMs = SearchingDurationMs;
                        LkpX = LastSeenX;
                        LkpY = LastSeenY;
                        LkpZ = LastSeenZ;
                        CurrentBoloPhase = BoloPhase.Searching;
                    }
                    else if ((nowMs - _hotPursuitStartedMs) >= HotPursuitStarGraceMs)
                    {
                        // Wanted never went positive within the grace window (cheat, mod
                        // conflict, scripted wanted): this was not a real pursuit, so follow
                        // the Stage-1 bail-out path rather than opening a DPO record.
                        CurrentBoloPhase = BoloPhase.Idle;
                        ActiveBolo = null;
                        FastEscalationActive = false;
                        clearUnits = true;
                    }
                }
            }

            if (ActiveDpo != null)
            {
                if (ActiveDpo.IsActive && _dpoPatrolUntilMs > 0 && nowMs >= _dpoPatrolUntilMs)
                {
                    ActiveDpo.Deactivate();
                }

                if (nearbyCops != null && ActiveBolo == null && !isCreatorOpen)
                {
                    for (int i = 0; i < nearbyCops.Count; i++)
                    {
                        CopLosObservation cop = nearbyCops[i];
                        if (!cop.HasClearLosToPlayer || cop.DistanceToPlayerMeters > GeneralBoloLosMeters)
                        {
                            continue;
                        }

                        if (CurrentBoloPhase == BoloPhase.Idle &&
                            ActiveDpo.TryMatch(currentAppearance, cop.DistanceToPlayerMeters, playerHoldingFirearm))
                        {
                            // Cop sighting matches the standing record: re-trigger pursuit.
                            // The record is consumed by the live pursuit (E3a: re-trigger restarts the loop).
                            ActiveBolo = ActiveDpo.Snapshot;
                            CurrentBoloPhase = BoloPhase.HotPursuit;
                            _hotPursuitStartedMs = nowMs;
                            _sawPositiveVanillaWanted = false;
                            LastSeenX = playerX;
                            LastSeenY = playerY;
                            LastSeenZ = playerZ;
                            FastEscalationActive = false;
                            ActiveDpo = null;
                            _dpoPatrolUntilMs = 0;
                            triggerHotPursuit = true;
                            desiredWanted = playerHoldingFirearm ? 2 : 1;
                            break;
                        }

                        if (CurrentBoloPhase == BoloPhase.Idle &&
                            ActiveDpo.ShouldClear(currentAppearance, cop.DistanceToPlayerMeters, playerHoldingFirearm))
                        {
                            // That's not them after all: drop the record.
                            ActiveDpo = null;
                            _dpoPatrolUntilMs = 0;
                            dpoCleared = true;
                            break;
                        }
                    }
                }
            }

            var status = new WitnessStatusSnapshot(
                CurrentBoloPhase,
                ActiveWitnessPedHandle != 0,
                WitnessRemainingSeconds,
                InvestigationRemainingSeconds,
                currentMatchesForHud);

            return new BoloTickResult(triggerHotPursuit, desiredWanted, clearUnits, copMissed, investigationExpired, dpoActivated, dpoCleared, status);
        }

        public const float FastEscalationDistanceMeters = 65.0f;

        public static bool EvaluateAppearanceMatch(
            SuspectAppearanceSnapshot bolo,
            SuspectAppearanceSnapshot current,
            float distanceToCopMeters,
            bool playerHoldingFirearm)
        {
            return EvaluateAppearanceMatch(bolo, current, distanceToCopMeters, playerHoldingFirearm, fastEscalation: false);
        }

        public static bool EvaluateAppearanceMatch(
            SuspectAppearanceSnapshot bolo,
            SuspectAppearanceSnapshot current,
            float distanceToCopMeters,
            bool playerHoldingFirearm,
            bool fastEscalation)
        {
            float maxDistance = fastEscalation ? FastEscalationDistanceMeters : GeneralBoloLosMeters;
            int maxChanges = fastEscalation ? 3 : 2;

            if (bolo == null || current == null || float.IsNaN(distanceToCopMeters) || float.IsInfinity(distanceToCopMeters) || distanceToCopMeters < 0f || distanceToCopMeters > maxDistance)
            {
                return false;
            }

            if (playerHoldingFirearm && distanceToCopMeters <= OpenWeaponImmediateIdMeters)
            {
                return true;
            }

            if (bolo.WasInVehicle)
            {
                if (current.WasInVehicle)
                {
                    if (IsSameVehicle(bolo, current))
                    {
                        return true;
                    }

                    if (distanceToCopMeters > CloseRangeDriverCheckMeters)
                    {
                        return false;
                    }

                    return EvaluateClothingAndMaskMatch(bolo, current, maxChanges);
                }

                return EvaluateClothingAndMaskMatch(bolo, current, maxChanges);
            }

            return EvaluateClothingAndMaskMatch(bolo, current, maxChanges);
        }

        public void Reset()
        {
            _lastUpdateMs = 0;
            _witnessRemainingMs = 0;
            _investigationRemainingMs = 0;
            _hotPursuitStartedMs = 0;
            _searchingRemainingMs = 0;
            _dpoPatrolUntilMs = 0;
            LastSeenX = 0f;
            LastSeenY = 0f;
            LastSeenZ = 0f;
            _sawPositiveVanillaWanted = false;
            _pendingImmediateHotPursuitTrigger = false;
            _pendingWantedLevel = 1;
            _pendingWitnessBolo = null;
            ActiveWitnessPedHandle = 0;
            CurrentBoloPhase = BoloPhase.Idle;
            ActiveBolo = null;
            ActiveDpo = null;
            FastEscalationActive = false;
            _notifiedMissedCopHandles.Clear();
            LkpX = 0f;
            LkpY = 0f;
            LkpZ = 0f;
        }

        private void CancelActiveWitness()
        {
            ActiveWitnessPedHandle = 0;
            _witnessRemainingMs = 0;
            _pendingWitnessBolo = null;
        }

        private void CompleteActiveWitness(long nowMs, bool enableWanted)
        {
            ActiveWitnessPedHandle = 0;
            _witnessRemainingMs = 0;

            if (!enableWanted)
            {
                _pendingWitnessBolo = null;
                return;
            }

            ActiveBolo = _pendingWitnessBolo;
            LkpX = _pendingCrimeX;
            LkpY = _pendingCrimeY;
            LkpZ = _pendingCrimeZ;

            // If a persistent DPO/DPK exists and this new report matches it, a rare NPC tip
            // escalates the investigation (cops have prior info): wider recognition distance
            // and a looser change threshold.
            FastEscalationActive = false;
            if (ActiveDpo != null && ActiveDpo.TryMatch(_pendingWitnessBolo, GeneralBoloLosMeters, playerHoldingFirearm: false))
            {
                double roll = RollOverride != null ? RollOverride() : _rng.NextDouble();
                if (roll < DpoNpcReportChance)
                {
                    FastEscalationActive = true;
                }
            }

            _pendingWitnessBolo = null;
            _notifiedMissedCopHandles.Clear();
            _investigationRemainingMs = InvestigationDurationMs;
            CurrentBoloPhase = BoloPhase.Investigating;
            _lastUpdateMs = nowMs;
        }

        private static bool IsSameVehicle(SuspectAppearanceSnapshot bolo, SuspectAppearanceSnapshot current)
        {
            if (bolo.VehicleHandle != 0 && current.VehicleHandle != 0)
            {
                return bolo.VehicleHandle == current.VehicleHandle;
            }

            return bolo.VehicleModelHash != 0 &&
                   bolo.VehicleModelHash == current.VehicleModelHash &&
                   bolo.VehiclePrimaryColor == current.VehiclePrimaryColor &&
                   string.Equals(bolo.VehiclePlate, current.VehiclePlate, StringComparison.OrdinalIgnoreCase);
        }

        private static bool EvaluateClothingAndMaskMatch(SuspectAppearanceSnapshot bolo, SuspectAppearanceSnapshot current)
        {
            return EvaluateClothingAndMaskMatch(bolo, current, 2);
        }

        private static bool EvaluateClothingAndMaskMatch(SuspectAppearanceSnapshot bolo, SuspectAppearanceSnapshot current, int maxChanges)
        {
            if (bolo.MaskDrawable > 0 && current.MaskDrawable != bolo.MaskDrawable)
            {
                return false;
            }

            int changes = 0;
            if (bolo.ModelHash != current.ModelHash)
            {
                changes++;
            }

            if (bolo.TopDrawable != current.TopDrawable || bolo.TopTexture != current.TopTexture)
            {
                changes++;
            }

            if (bolo.PantsDrawable != current.PantsDrawable || bolo.PantsTexture != current.PantsTexture)
            {
                changes++;
            }

            if (bolo.HatProp != current.HatProp)
            {
                changes++;
            }

            if (bolo.GlassesProp != current.GlassesProp)
            {
                changes++;
            }

            if (bolo.MaskDrawable == 0 && current.MaskDrawable > 0)
            {
                changes++;
            }

            return changes < maxChanges;
        }

        private static bool IsValidSpottedCoord(float? x, float? y, float? z)
        {
            if (!x.HasValue || !y.HasValue || !z.HasValue)
            {
                return false;
            }

            float xv = x.Value;
            float yv = y.Value;
            float zv = z.Value;
            if (float.IsNaN(xv) || float.IsInfinity(xv) ||
                float.IsNaN(yv) || float.IsInfinity(yv) ||
                float.IsNaN(zv) || float.IsInfinity(zv))
            {
                return false;
            }

            return Math.Abs(xv) > 0.01f || Math.Abs(yv) > 0.01f || Math.Abs(zv) > 0.01f;
        }

        private static float DistanceSq(float ax, float ay, float az, float bx, float by, float bz)
        {
            float dx = ax - bx;
            float dy = ay - by;
            float dz = az - bz;
            return (dx * dx) + (dy * dy) + (dz * dz);
        }
    }

    public readonly struct PatrolWaypoint
    {
        public PatrolWaypoint(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public float X { get; }
        public float Y { get; }
        public float Z { get; }
    }

    /// <summary>
    /// Pure-C# LKP perimeter patrol planner rotating police units around active BOLO search areas.
    /// </summary>
    public static class BoloPatrolPlanner
    {
        public const float ArrivalRadiusMeters = 6.5f;
        public const long StallAdvanceMs = 8000;

        public static PatrolWaypoint ComputePatrolWaypoint(
            float lkpX,
            float lkpY,
            float lkpZ,
            int unitIndex,
            int waypointIndex)
        {
            int safeUnit = Math.Max(0, unitIndex);
            int safeStep = Math.Max(0, waypointIndex);

            if (safeStep == 0)
            {
                double initialAngle = safeUnit * Math.PI;
                const float initialRadius = 2.0f;
                return new PatrolWaypoint(
                    lkpX + (float)(Math.Cos(initialAngle) * initialRadius),
                    lkpY + (float)(Math.Sin(initialAngle) * initialRadius),
                    lkpZ);
            }

            float radius = 30.0f + ((safeUnit % 2) * 15.0f);
            double angle = (safeUnit * (Math.PI * 0.5)) + ((safeStep - 1) * (Math.PI / 3.0));
            return new PatrolWaypoint(
                lkpX + (float)(Math.Cos(angle) * radius),
                lkpY + (float)(Math.Sin(angle) * radius),
                lkpZ);
        }

        public static PatrolWaypoint ComputeRadiusPatrolWaypoint(
            float centerX,
            float centerY,
            float centerZ,
            float radius,
            int index)
        {
            int safeIndex = Math.Max(0, index);
            double angle = safeIndex * (Math.PI * 2.0 / 8.0);
            float safeRadius = radius <= 0f ? 45.0f : radius;
            return new PatrolWaypoint(
                centerX + (float)(Math.Cos(angle) * safeRadius),
                centerY + (float)(Math.Sin(angle) * safeRadius),
                centerZ);
        }

        public static bool ShouldAdvanceWaypoint(
            float copX,
            float copY,
            float targetX,
            float targetY,
            long lastDispatchedMs,
            long nowMs)
        {
            if (lastDispatchedMs <= 0 || (nowMs >= lastDispatchedMs && (nowMs - lastDispatchedMs) >= StallAdvanceMs))
            {
                return true;
            }

            float dx = copX - targetX;
            float dy = copY - targetY;
            return (dx * dx + dy * dy) <= (ArrivalRadiusMeters * ArrivalRadiusMeters);
        }

        public const float SceneArrivalRadiusMeters = 5.0f;
        public const float SceneStallCenterFallbackRadiusMeters = 15.0f;
        public const long ApproachStallMs = 10000;
        public const long ApproachMaxDurationMs = 30000;
        public const float ApproachProgressMinMeters = 2.0f;

        public const float DpoCarArrivalRadiusMeters = 18.0f;
        public const long DpoCarStallAdvanceMs = 25000;

        public const float DepartDespawnRadiusMeters = 8.0f;
        public const long DepartStallMs = 12000;

        public static bool ShouldAdvanceDpoCarWaypoint(
            float carX,
            float carY,
            float targetX,
            float targetY,
            long lastDispatchedMs,
            long nowMs)
        {
            if (lastDispatchedMs <= 0 || (nowMs >= lastDispatchedMs && (nowMs - lastDispatchedMs) >= DpoCarStallAdvanceMs))
            {
                return true;
            }

            float dx = carX - targetX;
            float dy = carY - targetY;
            return (dx * dx + dy * dy) <= (DpoCarArrivalRadiusMeters * DpoCarArrivalRadiusMeters);
        }

        public static bool ShouldArriveAtSceneWithProgress(
            float carX,
            float carY,
            float parkX,
            float parkY,
            ref float bestDistSq,
            ref long lastProgressMs,
            long startedMs,
            long nowMs)
        {
            return EvaluateApproachCore(
                carX,
                carY,
                parkX,
                parkY,
                ref bestDistSq,
                ref lastProgressMs,
                startedMs,
                nowMs,
                allowFarStallArrival: true) == ApproachOutcome.ArrivedAtCenter;
        }

        public static ApproachOutcome EvaluateApproach(
            float carX,
            float carY,
            float parkX,
            float parkY,
            ref float bestDistSq,
            ref long lastProgressMs,
            long startedMs,
            long nowMs)
        {
            return EvaluateApproachCore(
                carX,
                carY,
                parkX,
                parkY,
                ref bestDistSq,
                ref lastProgressMs,
                startedMs,
                nowMs,
                allowFarStallArrival: false);
        }

        private static ApproachOutcome EvaluateApproachCore(
            float carX,
            float carY,
            float parkX,
            float parkY,
            ref float bestDistSq,
            ref long lastProgressMs,
            long startedMs,
            long nowMs,
            bool allowFarStallArrival)
        {
            float dx = carX - parkX;
            float dy = carY - parkY;
            float distSq = (dx * dx) + (dy * dy);
            if (distSq <= (SceneArrivalRadiusMeters * SceneArrivalRadiusMeters))
            {
                return ApproachOutcome.ArrivedAtCenter;
            }

            if (lastProgressMs <= 0 || bestDistSq < 0f)
            {
                bestDistSq = distSq;
                lastProgressMs = nowMs;
                return ApproachOutcome.KeepDriving;
            }

            double bestDist = Math.Sqrt(bestDistSq);
            double curDist = Math.Sqrt(distSq);
            if ((bestDist - curDist) >= ApproachProgressMinMeters)
            {
                bestDistSq = distSq;
                lastProgressMs = nowMs;
            }

            bool maxElapsed = startedMs > 0 && nowMs >= startedMs && (nowMs - startedMs) >= ApproachMaxDurationMs;
            bool stalled = nowMs >= lastProgressMs && (nowMs - lastProgressMs) >= ApproachStallMs;
            if (!maxElapsed && !stalled)
            {
                return ApproachOutcome.KeepDriving;
            }

            if (allowFarStallArrival ||
                distSq <= (SceneStallCenterFallbackRadiusMeters * SceneStallCenterFallbackRadiusMeters))
            {
                return ApproachOutcome.ArrivedAtCenter;
            }

            return ApproachOutcome.StalledFar;
        }

        public static PatrolCarPhase ResolveRelocatePhase(PatrolCarPhase currentPhase, bool driverInCar, bool passengerInCar)
        {
            if (currentPhase == PatrolCarPhase.Departing)
            {
                return PatrolCarPhase.Departing;
            }

            if (currentPhase == PatrolCarPhase.Approaching || driverInCar)
            {
                return PatrolCarPhase.Approaching;
            }

            if (passengerInCar)
            {
                return PatrolCarPhase.Exiting;
            }

            return currentPhase;
        }

        public static bool IsWithinArrivalRadius(float carX, float carY, float parkX, float parkY)
        {
            float dx = carX - parkX;
            float dy = carY - parkY;
            return (dx * dx + dy * dy) <= (SceneArrivalRadiusMeters * SceneArrivalRadiusMeters);
        }

        public static bool ShouldArriveAtScene(
            float carX,
            float carY,
            float parkX,
            float parkY,
            long lastDispatchedMs,
            long nowMs)
        {
            if (lastDispatchedMs <= 0 || (nowMs >= lastDispatchedMs && (nowMs - lastDispatchedMs) >= ApproachStallMs))
            {
                return true;
            }

            float dx = carX - parkX;
            float dy = carY - parkY;
            return (dx * dx + dy * dy) <= (SceneArrivalRadiusMeters * SceneArrivalRadiusMeters);
        }

        public const float CloseProximityBypassMeters = 3.5f;
        public const float MinVisionConeDot = 0.50f;
        public const float ImmediateSightDistanceMeters = 6.0f;
        public const float MediumSightDistanceMeters = 16.0f;
        public const long MediumSightConfirmationMs = 600;
        public const long FarSightConfirmationMs = 900;

        public static bool IsWithinVisionCone(
            float forwardX,
            float forwardY,
            float toTargetX,
            float toTargetY,
            float distanceMeters)
        {
            if (distanceMeters <= CloseProximityBypassMeters)
            {
                return true;
            }

            float fwdLenSq = (forwardX * forwardX) + (forwardY * forwardY);
            float tgtLenSq = (toTargetX * toTargetX) + (toTargetY * toTargetY);
            if (fwdLenSq <= 1e-6f || tgtLenSq <= 1e-6f)
            {
                return false;
            }

            float invProd = 1.0f / (float)Math.Sqrt(fwdLenSq * tgtLenSq);
            float dot = ((forwardX * toTargetX) + (forwardY * toTargetY)) * invProd;
            return dot >= MinVisionConeDot;
        }

        public static bool UpdateCopSightingStreak(
            bool hasClearLos,
            float distanceMeters,
            bool holdingFirearm,
            bool fastEscalation,
            ref long firstSeenMs,
            long nowMs)
        {
            if (!hasClearLos)
            {
                firstSeenMs = 0;
                return false;
            }

            long requiredMs;
            if (distanceMeters <= ImmediateSightDistanceMeters ||
                (holdingFirearm && distanceMeters <= CrimeWitnessAndBoloEngine.OpenWeaponImmediateIdMeters))
            {
                requiredMs = 0;
            }
            else if (distanceMeters <= MediumSightDistanceMeters || fastEscalation)
            {
                requiredMs = MediumSightConfirmationMs;
            }
            else
            {
                requiredMs = FarSightConfirmationMs;
            }

            if (firstSeenMs <= 0)
            {
                firstSeenMs = nowMs;
            }

            return nowMs >= firstSeenMs && (nowMs - firstSeenMs) >= requiredMs;
        }

        public static bool ShouldUseLivePursuitTracking(int vanillaWantedLevel, bool starsGreyedOut)
        {
            return vanillaWantedLevel > 0 && !starsGreyedOut;
        }

        public static bool ShouldDespawnAfterDepart(
            float carX,
            float carY,
            float despawnX,
            float despawnY,
            long departedMs,
            long nowMs)
        {
            if (departedMs <= 0 || (nowMs >= departedMs && (nowMs - departedMs) >= DepartStallMs))
            {
                return true;
            }

            float dx = carX - despawnX;
            float dy = carY - despawnY;
            return (dx * dx + dy * dy) <= (DepartDespawnRadiusMeters * DepartDespawnRadiusMeters);
        }
    }
}
