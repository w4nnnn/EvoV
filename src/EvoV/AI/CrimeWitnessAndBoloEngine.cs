using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    /// <summary>
    /// Pure-C# witness crime reporting and GTA 6-style BOLO appearance/vehicle matcher.
    /// </summary>
    public sealed partial class CrimeWitnessAndBoloEngine
    {
        public const float WitnessTimerSeconds = 7.0f;
        public const float InvestigationDurationSeconds = 90.0f;
        public const float CloseRangeDriverCheckMeters = 10.0f;
        public const float GeneralBoloLosMeters = 150.0f;
        public const float OpenWeaponImmediateIdMeters = 18.0f;
        public const float MaxWitnessCancelEscapeMeters = 55.0f;
        public const float MaxWitnessSightMeters = 32.0f;
        public const float MaxGunfireAudibleMeters = 18.0f;
        public const float SearchingDurationSeconds = 50.0f;
        public const long DpoPatrolDurationMs = 300000;
        public const double DpoNpcReportChance = 0.08;

        private const long WitnessTimerMs = 7000;
        private const long InvestigationDurationMs = 90000;
        private const long HotPursuitStarGraceMs = 2000;
        private const long SearchingDurationMs = 50000;
        private const long MaxTickDeltaMs = 120000;

        private const float MinTrackedEscapeSpeedMps = 1.2f;
        private const float MaxTrackedEscapeSpeedMps = 45.0f;
        private const float TeleportSpikeSpeedMps = 60.0f;
        private const float VectorEmaAlpha = 0.6f;
        private const long MinVelocitySampleMs = 100;
        private const long MaxVelocitySampleMs = 3000;
        private const float FallbackFootSpeedMps = 3.5f;
        private const float FallbackVehicleSpeedMps = 14.0f;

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
        public float LastSeenDirX { get; private set; }
        public float LastSeenDirY { get; private set; }
        public float LastSeenSpeedMps { get; private set; }
        public bool LastSeenInVehicle { get; private set; }
        public long LastSeenUpdatedMs { get; private set; }

        private void InitLastSeenMotion(long nowMs, bool inVehicle)
        {
            LastSeenDirX = 0f;
            LastSeenDirY = 0f;
            LastSeenSpeedMps = 0f;
            LastSeenInVehicle = inVehicle;
            LastSeenUpdatedMs = nowMs;
        }

        private void ClearLastSeenMotion()
        {
            LastSeenDirX = 0f;
            LastSeenDirY = 0f;
            LastSeenSpeedMps = 0f;
            LastSeenInVehicle = false;
            LastSeenUpdatedMs = 0L;
        }

        private void UpdateLastSeenFromSighting(
            long nowMs,
            float newX,
            float newY,
            float newZ,
            bool playerInVehicle,
            float fallbackDirX,
            float fallbackDirY)
        {
            float prevX = LastSeenX;
            float prevY = LastSeenY;
            long prevUpdatedMs = LastSeenUpdatedMs;
            LastSeenX = newX;
            LastSeenY = newY;
            LastSeenZ = newZ;

            long dtMs = prevUpdatedMs > 0 && nowMs >= prevUpdatedMs ? nowMs - prevUpdatedMs : 0L;
            float dx = newX - prevX;
            float dy = newY - prevY;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            float instSpeed = dtMs > 0 ? dist / (dtMs / 1000f) : 0f;

            bool sampleValid = prevUpdatedMs > 0 && dtMs >= MinVelocitySampleMs && dtMs <= MaxVelocitySampleMs;
            if (sampleValid && instSpeed <= TeleportSpikeSpeedMps)
            {
                if (instSpeed >= MinTrackedEscapeSpeedMps && dist > 0.01f)
                {
                    float nx = dx / dist;
                    float ny = dy / dist;
                    if (LastSeenDirX != 0f || LastSeenDirY != 0f)
                    {
                        nx = LastSeenDirX * (1f - VectorEmaAlpha) + nx * VectorEmaAlpha;
                        ny = LastSeenDirY * (1f - VectorEmaAlpha) + ny * VectorEmaAlpha;
                        float len = (float)Math.Sqrt(nx * nx + ny * ny);
                        if (len > 0.01f)
                        {
                            nx /= len;
                            ny /= len;
                        }
                    }

                    LastSeenDirX = nx;
                    LastSeenDirY = ny;
                }

                LastSeenSpeedMps = Math.Min(instSpeed, MaxTrackedEscapeSpeedMps);
            }

            if ((LastSeenDirX == 0f && LastSeenDirY == 0f) &&
                (dtMs < MinVelocitySampleMs || prevUpdatedMs <= 0))
            {
                float fallbackLen = (float)Math.Sqrt(fallbackDirX * fallbackDirX + fallbackDirY * fallbackDirY);
                if (fallbackLen > 0.5f)
                {
                    LastSeenDirX = fallbackDirX / fallbackLen;
                    LastSeenDirY = fallbackDirY / fallbackLen;
                    LastSeenSpeedMps = playerInVehicle ? FallbackVehicleSpeedMps : FallbackFootSpeedMps;
                }
            }

            LastSeenInVehicle = playerInVehicle;
            LastSeenUpdatedMs = nowMs;
        }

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
                        InitLastSeenMotion(nowMs, suspect.WasInVehicle);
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
            float? policeSpottedZ = null,
            bool playerInVehicle = false,
            float fallbackDirX = 0f,
            float fallbackDirY = 0f)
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
                ClearLastSeenMotion();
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
                            InitLastSeenMotion(nowMs, currentAppearance.WasInVehicle);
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
                            InitLastSeenMotion(nowMs, currentAppearance.WasInVehicle);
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
                    ClearLastSeenMotion();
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
                            UpdateLastSeenFromSighting(nowMs, policeSpottedX.Value, policeSpottedY.Value, policeSpottedZ.Value,
                                playerInVehicle, fallbackDirX, fallbackDirY);
                        }
                        else
                        {
                            UpdateLastSeenFromSighting(nowMs, playerX, playerY, playerZ,
                                playerInVehicle, fallbackDirX, fallbackDirY);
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
                        ClearLastSeenMotion();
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
                            InitLastSeenMotion(nowMs, currentAppearance.WasInVehicle);
                            FastEscalationActive = false;
                            ActiveDpo = null;
                            _dpoPatrolUntilMs = 0;
                            triggerHotPursuit = true;
                            desiredWanted = playerHoldingFirearm ? 2 : 1;
                            break;
                        }

                        if (CurrentBoloPhase == BoloPhase.Idle &&
                            cop.DistanceToPlayerMeters <= DpoPatrolTuning.PositiveIdMeters &&
                            ActiveDpo.ShouldClear(currentAppearance, cop.DistanceToPlayerMeters, playerHoldingFirearm))
                        {
                            // Close enough for a positive ID and it's not them: drop the record.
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



    }
}
