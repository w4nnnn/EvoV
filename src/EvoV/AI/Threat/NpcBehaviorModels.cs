using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    public enum NpcBehaviorState
    {
        Idle = 0,
        PoliceInvestigating = 1,
        Fleeing = 2,
        Combat = 3,
        ReportingCrime = 4,
        Surrendered = 5,
        Restrained = 6
    }

    /// <summary>
    /// Latched phase of the aim-threat (hold-up) reaction for one ped. Guarantees the
    /// sequence startle -> one outcome roll is issued exactly once per aim engagement:
    /// the startle plays first (turn + hands-up, no roll), then a single roll latches the
    /// outcome so continued aiming cannot re-roll and flip the ped between states.
    /// </summary>
    public enum ThreatPhase
    {
        None = 0,
        /// <summary>Startle animation in progress; the outcome roll is pending.</summary>
        Startled = 1,
        /// <summary>Outcome (surrender/flee/combat) latched; no further rolls while aim holds.</summary>
        Resolved = 2
    }

    public enum NpcSocioTier
    {
        Low = 0,
        Mid = 1,
        High = 2,
        HostileGang = 3
    }

    public enum ExtortionReaction
    {
        Surrender = 0,
        Flee = 1,
        Retaliate = 2
    }

    public readonly struct NpcObservation
    {
        public NpcObservation(
            int pedHandle,
            float x,
            float y,
            float z,
            bool isDeadOrInjured,
            bool isCop,
            bool isGangOrSecurity,
            bool hasWeapon,
            int pedType,
            int pedMoney,
            string zoneCode,
            bool isDead = false)
        {
            PedHandle = pedHandle;
            X = x;
            Y = y;
            Z = z;
            IsDeadOrInjured = isDeadOrInjured;
            IsDead = isDead;
            IsCop = isCop;
            IsGangOrSecurity = isGangOrSecurity;
            HasWeapon = hasWeapon;
            PedType = pedType;
            PedMoney = pedMoney;
            ZoneCode = zoneCode ?? string.Empty;
        }

        public int PedHandle { get; }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public bool IsDeadOrInjured { get; }
        public bool IsDead { get; }
        public bool IsCop { get; }
        public bool IsGangOrSecurity { get; }
        public bool HasWeapon { get; }
        public int PedType { get; }
        public int PedMoney { get; }
        public string ZoneCode { get; }
    }

    public sealed class NpcTrackedState
    {
        public int PedHandle { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public bool IsDeadOrInjured { get; set; }
        public bool IsCop { get; set; }
        public bool IsGangOrSecurity { get; set; }
        public bool HasWeapon { get; set; }
        public int PedType { get; set; }
        public int PedMoney { get; set; }
        public string ZoneCode { get; set; } = string.Empty;
        public NpcSocioTier SocioTier { get; set; }
        public NpcBehaviorState CurrentState { get; set; }
        public long StateExpiresAtMs { get; set; }
        public bool TaskDispatched { get; set; }
        public long LastDispatchedAtMs { get; set; }
        public bool HasBeenExtorted { get; set; }
        public bool IsSilencedWitness { get; set; }
        public bool PendingPostSurrenderReport { get; set; }
        public bool HasPhone { get; set; } = true;
        public bool CanCallPolice => IsCop || HasPhone;
        public long WitnessIntimidateGraceUntilMs { get; set; }
        public bool CashDroppedForExtortion { get; set; }
        public int PendingExtortionDropAmount { get; set; }
        public long SurrenderedAtMs { get; set; }
        public long LastSeenMs { get; set; }
        public long ThreatNoticeUntilMs { get; set; }

        /// <summary>Latched aim-threat phase (see <see cref="ThreatPhase"/>).</summary>
        public ThreatPhase ThreatPhase { get; set; }

        /// <summary>Timestamp (ms) when the aim-threat startle began; drives the roll after StartleHandsUpMs.</summary>
        public long ThreatStartledAtMs { get; set; }

        /// <summary>
        /// Timestamp (ms) after which an aim-release resets the threat latch back to None,
        /// letting a fresh aim re-run the reaction once.
        /// </summary>
        public long ThreatPhaseResetAtMs { get; set; }

        /// <summary>True once a surrender has escalated to flee for this aim engagement (one-shot).</summary>
        public bool ThreatSurrenderEscalated { get; set; }

        /// <summary>Timestamp (ms) when the surrender outcome latched; drives one-shot escalation to flee.</summary>
        public long ThreatSurrenderedAtMs { get; set; }
        public long RecentRobberyUntilMs { get; set; }
        public bool IsWounded { get; set; }
        public long WoundedAtMs { get; set; }
        public int LastDamageBone { get; set; }
        public int LastHealthSeen { get; set; }
        public long SurrenderLockedUntilMs { get; set; }

        /// <summary>Timestamp (ms) until which the player is actively frisking/looting this ped.</summary>
        public long BeingSearchedUntilMs { get; set; }

        /// <summary>True while the player is actively searching/looting this ped.</summary>
        public bool IsBeingSearched(long nowMs) => BeingSearchedUntilMs > nowMs;
        public bool HealthScaled { get; set; }
        public int BaseMaxHealth { get; set; }

        /// <summary>
        /// Timestamp (ms) until which the currently issued hands-up task is expected to
        /// stay active. Used to avoid restarting the animation mid-loop.
        /// </summary>
        public long HandsUpTaskActiveUntilMs { get; set; }

        /// <summary>
        /// True while a player is carrying this NPC. Carried NPCs are excluded from brain
        /// task dispatch, wound upkeep, threat reactions and witness/crime dispatch.
        /// </summary>
        public bool IsBeingCarried { get; set; }

        /// <summary>
        /// True while this NPC is actively recruited as a player companion via NpcInteractionModule.
        /// Companions are excluded from aim-threat fear, witness reporting, and flee dispatch so
        /// fear state never accumulates and leaks when the companion is dismissed.
        /// </summary>
        public bool IsPlayerCompanion { get; set; }

        /// <summary>
        /// True while the NPC must remain surrendered because the player is still aiming at it.
        /// </summary>
        public bool IsSurrenderLocked(long nowMs)
        {
            return SurrenderLockedUntilMs > nowMs;
        }
    }

    /// <summary>
    /// Centralized single-scan NPC registry enforcing strict behavioral state priority and edge-triggered dispatch.
    /// </summary>
    public sealed class NpcRegistry
    {
        public const float PruneDistanceMeters = 65f;
        private const float PruneDistanceSq = PruneDistanceMeters * PruneDistanceMeters;
        private const long MissingPruneGraceMs = 10000;

        /// <summary>
        /// Zone-name lookup injected by the brain module (a string-returning native).
        /// Null in tests; a missing resolver just leaves the zone empty.
        /// </summary>
        public static Func<float, float, float, string> ZoneResolver { get; set; }

        private readonly Dictionary<int, NpcTrackedState> _states = new Dictionary<int, NpcTrackedState>(64);
        private readonly HashSet<int> _seenHandlesThisFrame = new HashSet<int>();
        private readonly List<int> _pruneBuffer = new List<int>(16);

        public IReadOnlyDictionary<int, NpcTrackedState> States => _states;

        public NpcTrackedState EnsureTracked(
            int pedHandle,
            float x,
            float y,
            float z,
            bool isCop,
            bool isGangOrSecurity,
            long nowMs)
        {
            if (pedHandle == 0)
            {
                return null;
            }

            if (!_states.TryGetValue(pedHandle, out NpcTrackedState entry))
            {
                entry = new NpcTrackedState
                {
                    PedHandle = pedHandle,
                    X = SanitizeCoord(x),
                    Y = SanitizeCoord(y),
                    Z = SanitizeCoord(z),
                    IsCop = isCop,
                    IsGangOrSecurity = isGangOrSecurity,
                    SocioTier = NpcSocioTier.Mid,
                    CurrentState = NpcBehaviorState.Idle,
                    LastSeenMs = nowMs
                };
                _states[pedHandle] = entry;
            }

            return entry;
        }

        public void BeginScanFrame(
            long nowMs,
            IReadOnlyList<NpcObservation> observations,
            float playerX,
            float playerY,
            float playerZ)
        {
            _seenHandlesThisFrame.Clear();
            float safePx = SanitizeCoord(playerX);
            float safePy = SanitizeCoord(playerY);
            float safePz = SanitizeCoord(playerZ);

            if (observations != null)
            {
                for (int i = 0; i < observations.Count; i++)
                {
                    NpcObservation obs = observations[i];
                    if (obs.PedHandle == 0)
                    {
                        continue;
                    }

                    _seenHandlesThisFrame.Add(obs.PedHandle);

                    if (!_states.TryGetValue(obs.PedHandle, out NpcTrackedState entry))
                    {
                        // Zone lookup is a string-returning native: only pay it once per NPC,
                        // when the socio-tier classification actually consumes it. The resolver
                        // is injected by the brain module; tests pass a stub.
                        string zone = obs.ZoneCode ?? string.Empty;
                        if (zone.Length == 0 && ZoneResolver != null)
                        {
                            zone = ZoneResolver(obs.X, obs.Y, obs.Z);
                        }
                        entry = new NpcTrackedState
                        {
                            PedHandle = obs.PedHandle,
                            SocioTier = NpcProfileClassifier.ClassifySocioTier(
                                zone,
                                obs.PedType,
                                obs.PedMoney,
                                obs.IsGangOrSecurity),
                            CurrentState = NpcBehaviorState.Idle
                        };
                        _states[obs.PedHandle] = entry;
                    }

                    entry.X = SanitizeCoord(obs.X);
                    entry.Y = SanitizeCoord(obs.Y);
                    entry.Z = SanitizeCoord(obs.Z);
                    entry.IsDeadOrInjured = obs.IsDeadOrInjured;
                    if (obs.IsDead)
                    {
                        // A dead ped is no longer carried through the registry: the carry module
                        // owns the body by handle and the flag would otherwise pin stale state.
                        entry.IsBeingCarried = false;
                        if (entry.CurrentState == NpcBehaviorState.Restrained ||
                            entry.CurrentState == NpcBehaviorState.Fleeing ||
                            entry.CurrentState == NpcBehaviorState.Combat)
                        {
                            entry.CurrentState = NpcBehaviorState.Idle;
                            entry.StateExpiresAtMs = 0;
                            entry.TaskDispatched = false;
                        }
                    }

                    entry.IsCop = obs.IsCop;
                    entry.IsGangOrSecurity = obs.IsGangOrSecurity;
                    entry.HasWeapon = obs.HasWeapon;
                    entry.PedType = obs.PedType;
                    entry.PedMoney = Math.Max(0, obs.PedMoney);
                    entry.ZoneCode = obs.ZoneCode ?? entry.ZoneCode ?? string.Empty;
                    entry.LastSeenMs = nowMs;

                    ExpireStateIfElapsed(entry, nowMs);
                }
            }

            _pruneBuffer.Clear();
            foreach (KeyValuePair<int, NpcTrackedState> pair in _states)
            {
                if (_seenHandlesThisFrame.Contains(pair.Key))
                {
                    continue;
                }

                NpcTrackedState st = pair.Value;
                ExpireStateIfElapsed(st, nowMs);

                float dx = st.X - safePx;
                float dy = st.Y - safePy;
                float dz = st.Z - safePz;
                float distSq = (dx * dx) + (dy * dy) + (dz * dz);

                if (distSq > PruneDistanceSq || st.IsDeadOrInjured || (nowMs - st.LastSeenMs) > MissingPruneGraceMs)
                {
                    _pruneBuffer.Add(pair.Key);
                }
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                _states.Remove(_pruneBuffer[i]);
            }
        }

        public bool TryGetState(int pedHandle, out NpcTrackedState state)
        {
            return _states.TryGetValue(pedHandle, out state);
        }

        /// <summary>
        /// Marks or clears the carry flag for a tracked NPC. No-ops when the ped is not tracked.
        /// </summary>
        public void SetBeingCarried(int pedHandle, bool isBeingCarried)
        {
            if (_states.TryGetValue(pedHandle, out NpcTrackedState state))
            {
                state.IsBeingCarried = isBeingCarried;
            }
        }

        /// <summary>
        /// Returns true when the NPC is tracked and currently carried by a player.
        /// </summary>
        public bool IsBeingCarried(int pedHandle)
        {
            return _states.TryGetValue(pedHandle, out NpcTrackedState state) && state.IsBeingCarried;
        }

        /// <summary>
        /// Marks or clears the companion flag for a tracked NPC and wipes any latched
        /// fear, threat, surrender, or witness state so fear never leaks before or after dismissal.
        /// </summary>
        public void SetPlayerCompanion(int pedHandle, bool isCompanion)
        {
            if (_states.TryGetValue(pedHandle, out NpcTrackedState state))
            {
                state.IsPlayerCompanion = isCompanion;
                ClearFearAndThreatState(pedHandle);
            }
        }

        public bool IsPlayerCompanion(int pedHandle)
        {
            return _states.TryGetValue(pedHandle, out NpcTrackedState state) && state.IsPlayerCompanion;
        }

        public void ClearFearAndThreatState(int pedHandle)
        {
            if (!_states.TryGetValue(pedHandle, out NpcTrackedState state))
            {
                return;
            }

            if (state.CurrentState == NpcBehaviorState.Fleeing ||
                state.CurrentState == NpcBehaviorState.Surrendered ||
                state.CurrentState == NpcBehaviorState.ReportingCrime)
            {
                state.CurrentState = NpcBehaviorState.Idle;
            }

            state.StateExpiresAtMs = 0;
            state.TaskDispatched = false;
            state.ThreatPhase = ThreatPhase.None;
            state.ThreatStartledAtMs = 0;
            state.ThreatPhaseResetAtMs = 0;
            state.ThreatSurrenderEscalated = false;
            state.ThreatSurrenderedAtMs = 0;
            state.ThreatNoticeUntilMs = 0;
            state.SurrenderLockedUntilMs = 0;
            state.PendingPostSurrenderReport = false;
            state.HandsUpTaskActiveUntilMs = 0;
            state.HasBeenExtorted = false;
        }

        public bool RequestStateTransition(
            int pedHandle,
            NpcBehaviorState desiredState,
            long nowMs,
            long durationMs,
            bool forceOverride = false)
        {
            if (!_states.TryGetValue(pedHandle, out NpcTrackedState state))
            {
                return false;
            }

            if (state.IsPlayerCompanion &&
                (desiredState == NpcBehaviorState.Fleeing ||
                 desiredState == NpcBehaviorState.Surrendered ||
                 desiredState == NpcBehaviorState.ReportingCrime))
            {
                return false;
            }

            ExpireStateIfElapsed(state, nowMs);

            // A restrained NPC stays restrained until explicitly released (ReleaseRestraint)
            // or dead; ambient, wound, surrender, or crime transitions must never override it.
            if (state.CurrentState == NpcBehaviorState.Restrained &&
                desiredState != NpcBehaviorState.Restrained)
            {
                return false;
            }

            // A surrender lock keeps an aimed-at NPC on its hands-up state even when an
            // ambient or hotel-priority task tries to force a lower-priority transition,
            // except when escalating to Restrained.
            if (state.IsSurrenderLocked(nowMs) &&
                desiredState != NpcBehaviorState.Surrendered &&
                desiredState != NpcBehaviorState.Restrained)
            {
                return false;
            }

            // A wounded NPC never re-enters combat, even when ambient gang/crime logic
            // force-overrides the state ladder.
            if (state.IsWounded && desiredState == NpcBehaviorState.Combat)
            {
                return false;
            }

            if (!forceOverride && (int)desiredState < (int)state.CurrentState)
            {
                return false;
            }

            long safeDuration = Math.Max(0L, durationMs);
            if (state.CurrentState != desiredState)
            {
                state.CurrentState = desiredState;
                state.TaskDispatched = false;
                if (desiredState == NpcBehaviorState.Surrendered)
                {
                    state.SurrenderedAtMs = nowMs;
                }
            }

            if (desiredState == NpcBehaviorState.Restrained)
            {
                state.SurrenderLockedUntilMs = 0;
                state.PendingPostSurrenderReport = false;
                state.HandsUpTaskActiveUntilMs = 0;
                state.StateExpiresAtMs = 0;
            }
            else
            {
                state.StateExpiresAtMs = safeDuration > 0 ? nowMs + safeDuration : 0;
            }

            return true;
        }

        /// <summary>
        /// Explicitly releases a restrained NPC into <paramref name="nextState"/> (typically
        /// <see cref="NpcBehaviorState.Fleeing"/>). Returns false when the ped is not tracked
        /// or not currently restrained.
        /// </summary>
        public bool ReleaseRestraint(
            int pedHandle,
            NpcBehaviorState nextState,
            long nowMs,
            long durationMs)
        {
            if (!_states.TryGetValue(pedHandle, out NpcTrackedState state) ||
                state.CurrentState != NpcBehaviorState.Restrained)
            {
                return false;
            }

            long safeDuration = Math.Max(0L, durationMs);
            state.CurrentState = nextState;
            state.StateExpiresAtMs = safeDuration > 0 ? nowMs + safeDuration : 0;
            state.TaskDispatched = false;
            state.SurrenderLockedUntilMs = 0;
            state.HandsUpTaskActiveUntilMs = 0;
            state.ThreatPhase = ThreatPhase.None;
            state.ThreatSurrenderEscalated = false;
            return true;
        }

        public bool NeedsTaskDispatch(int pedHandle, out NpcBehaviorState state)
        {
            if (_states.TryGetValue(pedHandle, out NpcTrackedState entry) &&
                !entry.TaskDispatched &&
                !entry.IsBeingCarried &&
                !entry.IsPlayerCompanion &&
                entry.CurrentState != NpcBehaviorState.Idle)
            {
                state = entry.CurrentState;
                return true;
            }

            state = NpcBehaviorState.Idle;
            return false;
        }

        public void MarkTaskDispatched(int pedHandle, long nowMs)
        {
            if (_states.TryGetValue(pedHandle, out NpcTrackedState entry))
            {
                entry.TaskDispatched = true;
                entry.LastDispatchedAtMs = nowMs;
            }
        }

        public void ClearStateToIdle(int pedHandle)
        {
            if (_states.TryGetValue(pedHandle, out NpcTrackedState entry))
            {
                entry.CurrentState = NpcBehaviorState.Idle;
                entry.StateExpiresAtMs = 0;
                entry.TaskDispatched = false;
            }
        }

        public void Reset()
        {
            _states.Clear();
            _seenHandlesThisFrame.Clear();
            _pruneBuffer.Clear();
        }

        private static void ExpireStateIfElapsed(NpcTrackedState state, long nowMs)
        {
            if (state.CurrentState == NpcBehaviorState.Restrained || state.IsSurrenderLocked(nowMs))
            {
                return;
            }

            if (state.CurrentState != NpcBehaviorState.Idle &&
                state.StateExpiresAtMs > 0 &&
                nowMs >= state.StateExpiresAtMs)
            {
                state.CurrentState = NpcBehaviorState.Idle;
                state.StateExpiresAtMs = 0;
                state.TaskDispatched = false;
                // A new reaction must be possible once the ped is back to Idle.
                state.ThreatPhase = ThreatPhase.None;
                state.ThreatSurrenderEscalated = false;
            }
        }

        private static float SanitizeCoord(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        }
    }
}
