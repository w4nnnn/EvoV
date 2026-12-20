using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    /// <summary>
    /// Pure-C# witness crime reporting and GTA 6-style BOLO appearance/vehicle matcher.
    /// </summary>
    public sealed partial class CrimeWitnessAndBoloEngine
    {
        public const float WitnessTimerSeconds = 3.0f;
        public const float InvestigationDurationSeconds = 90.0f;
        public const float CloseRangeDriverCheckMeters = 20.0f;
        public const float GeneralBoloLosMeters = 150.0f;
        public const float OpenWeaponImmediateIdMeters = 18.0f;
        public const float MaxWitnessSightMeters = 32.0f;
        public const float MaxGunfireAudibleMeters = 18.0f;
        public const int MaxParallelWitnesses = 5;
        public const float SearchingDurationSeconds = 50.0f;
        public const long DpoPatrolDurationMs = 300000;
        public const double DpoNpcReportChance = 0.08;

        private const long WitnessTimerMs = 3000;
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

        private sealed class ActiveWitness
        {
            public int PedHandle;
            public long RemainingMs;
            public SuspectAppearanceSnapshot PendingBolo;
            public float CrimeX;
            public float CrimeY;
            public float CrimeZ;
            public CrimeEventKind CrimeKind;
        }

        private readonly List<ActiveWitness> _activeWitnesses = new List<ActiveWitness>(MaxParallelWitnesses);
        private readonly List<int> _activeWitnessHandlesView = new List<int>(MaxParallelWitnesses);
        private readonly List<WitnessCandidate> _witnessCandidateBuffer = new List<WitnessCandidate>(16);

        private long _lastUpdateMs;
        private long _investigationRemainingMs;
        private long _hotPursuitStartedMs;
        private long _searchingRemainingMs;
        private long _dpoPatrolUntilMs;
        private bool _sawPositiveVanillaWanted;
        private bool _pendingImmediateHotPursuitTrigger;
        private int _pendingWantedLevel = 1;
        private int _investigationReportCount;

        private SuspectAppearanceSnapshot _pendingWitnessBolo;
        private float _pendingCrimeX;
        private float _pendingCrimeY;
        private float _pendingCrimeZ;
        private CrimeEventKind _pendingCrimeKind;

        public BoloPhase CurrentBoloPhase { get; private set; }
        public int ActiveWitnessPedHandle
        {
            get
            {
                int handle = 0;
                long bestMs = long.MaxValue;
                for (int i = 0; i < _activeWitnesses.Count; i++)
                {
                    ActiveWitness w = _activeWitnesses[i];
                    if (w.RemainingMs < bestMs)
                    {
                        bestMs = w.RemainingMs;
                        handle = w.PedHandle;
                    }
                }

                return handle;
            }
        }
        public IReadOnlyList<int> ActiveWitnessPedHandles
        {
            get
            {
                _activeWitnessHandlesView.Clear();
                for (int i = 0; i < _activeWitnesses.Count; i++)
                {
                    _activeWitnessHandlesView.Add(_activeWitnesses[i].PedHandle);
                }

                return _activeWitnessHandlesView;
            }
        }
        public int ActiveWitnessCount => _activeWitnesses.Count;
        public float WitnessRemainingSeconds
        {
            get
            {
                long bestMs = long.MaxValue;
                for (int i = 0; i < _activeWitnesses.Count; i++)
                {
                    if (_activeWitnesses[i].RemainingMs < bestMs)
                    {
                        bestMs = _activeWitnesses[i].RemainingMs;
                    }
                }

                return bestMs == long.MaxValue ? 0f : Math.Max(0f, bestMs / 1000f);
            }
        }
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

        private static bool TryResolveWitnessState(
            int pedHandle,
            IReadOnlyList<WitnessCandidate> list,
            WitnessCandidate single,
            out WitnessCandidate state)
        {
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].PedHandle == pedHandle)
                    {
                        state = list[i];
                        return true;
                    }
                }

                state = default;
                return false;
            }

            if (single.PedHandle > 0 && single.PedHandle == pedHandle)
            {
                state = single;
                return true;
            }

            // Single-state callers (world scan) cannot report a missing ped: only death and
            // intimidation invalidate a witness there.
            state = single;
            return true;
        }

        public bool ShouldAllowVanillaWanted(bool enableWanted)
        {
            return enableWanted && CurrentBoloPhase == BoloPhase.HotPursuit;
        }

        public void NotifyCreatorOpenTick(long nowMs)
        {
            _lastUpdateMs = nowMs;
        }

        /// <summary>
        /// True when a dead ped's source of death is the player. Uses the death source, not
        /// the broader "was ever damaged by" record, to avoid misattributing an earlier hit.
        /// </summary>
        public static bool IsPedKilledByPlayer(bool isDead, int sourceOfDeathHandle, int playerHandle)
        {
            return isDead && sourceOfDeathHandle != 0 && sourceOfDeathHandle == playerHandle;
        }

        /// <summary>
        /// Wanted stars for an identified crime. Murder matches a shooting: two stars.
        /// </summary>
        private static int GetCrimeWantedLevel(CrimeEventKind kind)
        {
            return kind == CrimeEventKind.Gunfire || kind == CrimeEventKind.Murder ? 2 : 1;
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

            // Murder must go through the witness -> investigating -> searching -> identification
            // chain even when a cop is watching; only the report-time cop shortcut is skipped.
            if (enableWanted && kind != CrimeEventKind.Murder)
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
                        _activeWitnesses.Clear();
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
                        _pendingWantedLevel = GetCrimeWantedLevel(kind);
                        return;
                    }
                }
            }

            int capacity = MaxParallelWitnesses - _activeWitnesses.Count;
            if (capacity <= 0)
            {
                return;
            }

            _witnessCandidateBuffer.Clear();
            for (int i = 0; i < candidates.Count; i++)
            {
                WitnessCandidate c = candidates[i];
                if (c.PedHandle == 0 || !c.IsAlive || c.IsIntimidatedOrBroken)
                {
                    continue;
                }

                // Cops are normally police shortcuts, not witnesses. A murder is different:
                // police knowledge must enter the same grace/investigating chain.
                if (c.IsCop && kind != CrimeEventKind.Murder)
                {
                    continue;
                }

                bool canNotice = (c.HasClearLos && c.DistanceToCrimeMeters <= MaxWitnessSightMeters) ||
                                 (kind == CrimeEventKind.Gunfire && c.DistanceToCrimeMeters <= MaxGunfireAudibleMeters);
                if (!canNotice || FindActiveWitnessIndex(c.PedHandle) >= 0)
                {
                    continue;
                }

                _witnessCandidateBuffer.Add(c);
            }

            _witnessCandidateBuffer.Sort((a, b) => a.DistanceToCrimeMeters.CompareTo(b.DistanceToCrimeMeters));
            int added = 0;
            for (int i = 0; i < _witnessCandidateBuffer.Count && added < capacity; i++)
            {
                AddActiveWitness(_witnessCandidateBuffer[i].PedHandle, kind, crimeX, crimeY, crimeZ, suspect);
                added++;
            }

            if (added > 0)
            {
                _lastUpdateMs = nowMs;
            }
        }

        /// <summary>
        /// Registers a known victim/fleeing ped as a direct witness, bypassing the vision-cone scan.
        /// </summary>
        public void RegisterDirectWitness(
            long nowMs,
            int pedHandle,
            CrimeEventKind kind,
            float crimeX,
            float crimeY,
            float crimeZ,
            SuspectAppearanceSnapshot suspect,
            bool enableWanted)
        {
            if (pedHandle == 0 || FindActiveWitnessIndex(pedHandle) >= 0 ||
                _activeWitnesses.Count >= MaxParallelWitnesses)
            {
                return;
            }

            AddActiveWitness(pedHandle, kind, crimeX, crimeY, crimeZ, suspect);
            _lastUpdateMs = nowMs;
        }

        /// <summary>
        /// Triggers a store silent-alarm / robbery dispatch directly into the BOLO
        /// investigation pipeline even when no bystander witness is standing outside.
        /// Lethal escalation activates fast escalation and a 2-star pending wanted level.
        /// </summary>
        public void ReportStoreAlarm(
            long nowMs,
            float crimeX,
            float crimeY,
            float crimeZ,
            SuspectAppearanceSnapshot suspect,
            bool lethalEscalation,
            bool enableWanted)
        {
            if (!enableWanted)
            {
                return;
            }

            ActiveBolo = suspect ?? ActiveBolo;
            LkpX = crimeX;
            LkpY = crimeY;
            LkpZ = crimeZ;
            LastSeenX = crimeX;
            LastSeenY = crimeY;
            LastSeenZ = crimeZ;
            InitLastSeenMotion(nowMs, suspect != null && suspect.WasInVehicle);
            _lastUpdateMs = nowMs;

            int wantedTarget = lethalEscalation ? 2 : 1;
            if (wantedTarget > _pendingWantedLevel)
            {
                _pendingWantedLevel = wantedTarget;
            }

            if (lethalEscalation)
            {
                FastEscalationActive = true;
            }

            if (CurrentBoloPhase == BoloPhase.HotPursuit)
            {
                return;
            }

            CurrentBoloPhase = BoloPhase.Investigating;
            _investigationRemainingMs = Math.Max(_investigationRemainingMs, InvestigationDurationMs);
            _investigationReportCount++;
        }

        private int FindActiveWitnessIndex(int pedHandle)
        {
            for (int i = 0; i < _activeWitnesses.Count; i++)
            {
                if (_activeWitnesses[i].PedHandle == pedHandle)
                {
                    return i;
                }
            }

            return -1;
        }

        private void AddActiveWitness(
            int pedHandle,
            CrimeEventKind kind,
            float crimeX,
            float crimeY,
            float crimeZ,
            SuspectAppearanceSnapshot suspect)
        {
            _activeWitnesses.Add(new ActiveWitness
            {
                PedHandle = pedHandle,
                RemainingMs = WitnessTimerMs,
                PendingBolo = suspect,
                CrimeX = crimeX,
                CrimeY = crimeY,
                CrimeZ = crimeZ,
                CrimeKind = kind
            });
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
            float fallbackDirY = 0f,
            IReadOnlyList<WitnessCandidate> currentWitnessStates = null)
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

            if (_activeWitnesses.Count > 0)
            {
                for (int i = _activeWitnesses.Count - 1; i >= 0; i--)
                {
                    ActiveWitness w = _activeWitnesses[i];
                    bool observed = TryResolveWitnessState(w.PedHandle, currentWitnessStates, currentWitnessState, out WitnessCandidate state);
                    // Escaping far away no longer cancels the report; only death, loss of the
                    // ped from the world scan, or intimidation.
                    if (!observed || !state.IsAlive || state.IsIntimidatedOrBroken)
                    {
                        _activeWitnesses.RemoveAt(i);
                    }
                }

                if (_activeWitnesses.Count > 0 && !isCreatorOpen)
                {
                    for (int i = 0; i < _activeWitnesses.Count; i++)
                    {
                        _activeWitnesses[i].RemainingMs -= deltaMs;
                    }

                    int completedIndex = -1;
                    long lowestMs = long.MaxValue;
                    for (int i = 0; i < _activeWitnesses.Count; i++)
                    {
                        if (_activeWitnesses[i].RemainingMs <= 0 && _activeWitnesses[i].RemainingMs < lowestMs)
                        {
                            lowestMs = _activeWitnesses[i].RemainingMs;
                            completedIndex = i;
                        }
                    }

                    if (completedIndex >= 0)
                    {
                        ActiveWitness completed = _activeWitnesses[completedIndex];
                        _pendingWitnessBolo = completed.PendingBolo;
                        _pendingCrimeX = completed.CrimeX;
                        _pendingCrimeY = completed.CrimeY;
                        _pendingCrimeZ = completed.CrimeZ;
                        _pendingCrimeKind = completed.CrimeKind;
                        CompleteActiveWitness(nowMs, enableWanted);
                        startedOrRefreshedInvestigationThisTick = enableWanted;
                    }
                }
            }

            if (!enableWanted && (CurrentBoloPhase != BoloPhase.Idle || ActiveDpo != null))
            {
                _activeWitnesses.Clear();
                CurrentBoloPhase = BoloPhase.Idle;
                ActiveBolo = null;
                _investigationRemainingMs = 0;
                _investigationReportCount = 0;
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

                currentMatchesForHud = EvaluateBoloCopSightings(
                    nowMs,
                    playerX,
                    playerY,
                    playerZ,
                    isCreatorOpen,
                    playerHoldingFirearm,
                    currentAppearance,
                    nearbyCops,
                    trackMissedCops: true,
                    ref triggerHotPursuit,
                    ref desiredWanted,
                    ref copMissed);

                if (CurrentBoloPhase == BoloPhase.Investigating && _investigationRemainingMs <= 0)
                {
                    // A failed investigation hands the case to a persistent DPO patrol at the
                    // last known position instead of silently going idle.
                    SuspectAppearanceSnapshot expiredBolo = ActiveBolo;
                    LastSeenX = LkpX;
                    LastSeenY = LkpY;
                    LastSeenZ = LkpZ;
                    CurrentBoloPhase = BoloPhase.Idle;
                    ActiveBolo = null;
                    FastEscalationActive = false;
                    _investigationReportCount = 0;
                    clearUnits = true;
                    investigationExpired = true;
                    if (expiredBolo != null)
                    {
                        ActiveDpo = new DpoBulletin(expiredBolo, LkpX, LkpY, LkpZ, nowMs, isActive: true);
                        _dpoPatrolUntilMs = nowMs + DpoPatrolDurationMs;
                        dpoActivated = true;
                    }
                }
            }
            else if (CurrentBoloPhase == BoloPhase.Searching)
            {
                if (!isCreatorOpen)
                {
                    _searchingRemainingMs = Math.Max(0L, _searchingRemainingMs - deltaMs);
                }

                currentMatchesForHud = EvaluateBoloCopSightings(
                    nowMs,
                    playerX,
                    playerY,
                    playerZ,
                    isCreatorOpen,
                    playerHoldingFirearm,
                    currentAppearance,
                    nearbyCops,
                    trackMissedCops: false,
                    ref triggerHotPursuit,
                    ref desiredWanted,
                    ref copMissed);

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
                    _investigationReportCount = 0;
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
                _activeWitnesses.Count > 0,
                WitnessRemainingSeconds,
                InvestigationRemainingSeconds,
                currentMatchesForHud,
                _activeWitnesses.Count);

            return new BoloTickResult(triggerHotPursuit, desiredWanted, clearUnits, copMissed, investigationExpired, dpoActivated, dpoCleared, status);
        }

        private bool EvaluateBoloCopSightings(
            long nowMs,
            float playerX,
            float playerY,
            float playerZ,
            bool isCreatorOpen,
            bool playerHoldingFirearm,
            SuspectAppearanceSnapshot currentAppearance,
            IReadOnlyList<CopLosObservation> nearbyCops,
            bool trackMissedCops,
            ref bool triggerHotPursuit,
            ref int desiredWanted,
            ref bool copMissed)
        {
            bool currentMatchesForHud = ActiveBolo != null && EvaluateAppearanceMatch(
                ActiveBolo,
                currentAppearance,
                GeneralBoloLosMeters,
                playerHoldingFirearm);

            if (nearbyCops == null || ActiveBolo == null || isCreatorOpen)
            {
                return currentMatchesForHud;
            }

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
                    desiredWanted = GetCrimeWantedLevel(_pendingCrimeKind);
                    break;
                }

                if (trackMissedCops && _notifiedMissedCopHandles.Add(cop.PedHandle))
                {
                    copMissed = true;
                }
            }

            return currentMatchesForHud;
        }
    }
}
