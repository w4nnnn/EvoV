using System;
using System.Collections.Generic;
using EvoV.GameBridge;
using GTA;
using GTA.Math;
using GTA.UI;
using EvoV.UI;

namespace EvoV.AI
{
    public sealed partial class NpcBrainModule
    {
        private const int ThreatSurrenderDurationMs = 15000;
        private const int ThreatFleeDurationMs = 25000;
        private const int ThreatCombatDurationMs = 9000;
        private const long ThreatWitnessGraceMs = 1200;
        private const long SurrenderEscalateToFleeAfterMs = 6000;
        private const long ThreatIntimidateCooldownMs = 1000;
        public const int StartleHandsUpMs = 1500;
        public const string StartleSpeechName = "GENERIC_CURSE_MED";
        public const string StartleSpeechParam = "SPEECH_PARAMS_FORCE";

        /// <summary>Fear stays pinned this long after the last aimed-at frame, in ms.</summary>
        public const long AimThreatHoldMs = 5000;

        /// <summary>Hands-up reissue cadence while the fear window is live, in ms.</summary>
        public const long AimThreatReissueMs = 1000;

        /// <summary>Margin before hands-up task expiry at which a reissue is allowed, in ms.</summary>
        public const long HandsUpReissueMarginMs = 250;

        private readonly Dictionary<int, long> _threatIntimidateCooldowns = new Dictionary<int, long>(16);
        private readonly Dictionary<int, long> _aimThreatUntilMs = new Dictionary<int, long>(16);
        private readonly Dictionary<int, long> _aimThreatLastReissueMs = new Dictionary<int, long>(16);
        private readonly List<int> _aimThreatStaleBuffer = new List<int>(16);
        private readonly Random _reactionRollRandom = new Random();

        /// <summary>Grace after the player stops aiming before the threat latch resets, in ms.</summary>
        private const long ThreatPhaseResetGraceMs = 1000;

        /// <summary>
        /// Aim-threat reaction: while the player free-aims (right click) and the crosshair
        /// rests on a tracked civilian, the NPC plays the startle exactly once (turn +
        /// hands-up, ~<see cref="StartleHandsUpMs"/>), then a single hold-up roll latches
        /// the outcome. Continued aiming never re-rolls; the latch resets only after the
        /// player stops aiming for <see cref="ThreatPhaseResetGraceMs"/> past the sticky
        /// fear window and the ped is back to Idle.
        /// </summary>
        private void HandleAimThreatReaction(long nowMs, Ped playerPed)
        {
            if (!_config.EnableWeaponIntimidation)
            {
                return;
            }

            try
            {
                int playerId = Game.Player.Handle;
                bool aiming = EvoVNatives.IsPlayerFreeAiming(playerId);
                if (aiming &&
                    EvoVNatives.TryGetEntityPlayerIsFreeAimingAt(playerId, out int aimedHandle) &&
                    IsAimThreatCandidate(aimedHandle))
                {
                    _aimThreatUntilMs[aimedHandle] = nowMs + AimThreatHoldMs;
                    ThreatenPed(aimedHandle, nowMs);
                }

                // Sticky fear: advance the startle -> roll sequence and reissue hands-up
                // only while the window is live. Drop the entry once it expires or the ped
                // moved on to a state that owns its own pose.
                _aimThreatStaleBuffer.Clear();
                foreach (KeyValuePair<int, long> pair in _aimThreatUntilMs)
                {
                    int handle = pair.Key;
                    if (nowMs >= pair.Value ||
                        !_pedByHandleBuffer.TryGetValue(handle, out Ped ped) ||
                        ped == null || !ped.Exists() || ped.IsDead ||
                        !_registry.TryGetState(handle, out NpcTrackedState state) ||
                        state.IsBeingCarried ||
                        state.IsPlayerCompanion ||
                        state.CurrentState != NpcBehaviorState.Idle)
                    {
                        _aimThreatStaleBuffer.Add(handle);
                        continue;
                    }

                    // Startled phase: hold the pose, then fire the single outcome roll.
                    if (state.ThreatPhase == ThreatPhase.Startled)
                    {
                        if (nowMs - state.ThreatStartledAtMs >= StartleHandsUpMs)
                        {
                            RollThreatOutcome(handle, state, nowMs, playerPed);
                        }
                    }
                    // Resolved: outcome latched, no re-roll while aim holds. The surrender
                    // escalation runs from ResetThreatLatchesAfterAimRelease.
                    // Phase None: keep the fear pose alive while the sticky window runs.
                    else
                    {
                        long lastReissueMs = _aimThreatLastReissueMs.TryGetValue(handle, out long stored)
                            ? stored
                            : 0L;
                        // Only reissue when the current hands-up task is about to expire; a
                        // mid-task reissue restarts the animation from frame 0.
                        if (nowMs - lastReissueMs >= AimThreatReissueMs &&
                            nowMs >= state.HandsUpTaskActiveUntilMs - HandsUpReissueMarginMs)
                        {
                            EvoVNatives.TaskHandsUp(
                                handle,
                                StartleHandsUpMs,
                                playerPed.Handle,
                                StartleHandsUpMs);
                            _aimThreatLastReissueMs[handle] = nowMs;
                            state.HandsUpTaskActiveUntilMs = nowMs + StartleHandsUpMs;
                        }
                    }
                }

                for (int i = 0; i < _aimThreatStaleBuffer.Count; i++)
                {
                    _aimThreatUntilMs.Remove(_aimThreatStaleBuffer[i]);
                    _aimThreatLastReissueMs.Remove(_aimThreatStaleBuffer[i]);
                }

                if (_threatIntimidateCooldowns.Count > 0)
                {
                    _aimThreatStaleBuffer.Clear();
                    foreach (KeyValuePair<int, long> pair in _threatIntimidateCooldowns)
                    {
                        if (nowMs >= pair.Value)
                        {
                            _aimThreatStaleBuffer.Add(pair.Key);
                        }
                    }

                    for (int i = 0; i < _aimThreatStaleBuffer.Count; i++)
                    {
                        _threatIntimidateCooldowns.Remove(_aimThreatStaleBuffer[i]);
                    }
                }

                ResetThreatLatchesAfterAimRelease(nowMs);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "Aim threat reaction failed: " + ex.Message);
            }
        }

        /// <summary>
        /// One-shot outcome roll: classifies the player's weapon, rolls the reaction and
        /// applies it. Called exactly once per aim engagement, after the startle pose
        /// completes. Flee/combat transitions clear stale hands-up/turn tasks first so the
        /// new task starts from a clean task stack.
        /// </summary>
        private void RollThreatOutcome(int handle, NpcTrackedState state, long nowMs, Ped playerPed)
        {
            state.ThreatPhase = ThreatPhase.Resolved;

            Weapon currentWeapon = playerPed.Weapons.Current;
            WeaponThreat threat = NpcThreatEvaluator.Classify(currentWeapon.Group);
            bool previouslyRobbed = state.HasBeenExtorted ||
                state.CashDroppedForExtortion ||
                NpcThreatEvaluator.IsRobberyLatchActive(state.RecentRobberyUntilMs, nowMs);
            int zoneHeat = _zoneHeat.GetZoneHeat(state.ZoneCode, nowMs);
            NpcReactionRollOutcome outcome = NpcReactionRoll.Roll(
                state.SocioTier,
                threat,
                wounded: false,
                previouslyRobbed: previouslyRobbed,
                _reactionRollRandom,
                zoneHeatLevel: zoneHeat);
            ThreatResponse response = outcome == NpcReactionRollOutcome.Surrender
                ? ThreatResponse.Surrender
                : outcome == NpcReactionRollOutcome.Flee
                    ? ThreatResponse.Flee
                    : ThreatResponse.Combat;

            if (response == ThreatResponse.Surrender)
            {
                state.ThreatSurrenderedAtMs = nowMs;
                ApplySurrenderLock(nowMs, state, _config.SurrenderLockSeconds);
            }
            else
            {
                // Flee/combat: drop the startle turn + hands-up tasks so the flee/combat
                // task is the only thing on the stack.
                EvoVNatives.ClearPedTasks(handle);
                state.HandsUpTaskActiveUntilMs = 0;
            }

            ApplyThreatResponse(nowMs, state, response);

            // Sync aim-threat holdup with Zone Heat, crowd panic, and Witness/BOLO system
            if (threat >= WeaponThreat.Melee)
            {
                ReportExtortionOrHoldupCrime(
                    nowMs,
                    new Vector3(state.X, state.Y, state.Z),
                    handle,
                    state.ZoneCode,
                    isArmedFirearm: threat >= WeaponThreat.Pistol,
                    updateGlobalCooldown: false);
            }
        }

        /// <summary>
        /// Resets the threat latch for peds whose aim window expired and whose state fell
        /// back to Idle, so a fresh aim can run the reaction sequence again. Also runs the
        /// one-shot surrender -> flee escalation while the aim stays on a surrendered ped.
        /// </summary>
        private void ResetThreatLatchesAfterAimRelease(long nowMs)
        {
            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                NpcTrackedState state = pair.Value;
                int handle = pair.Key;
                if (state.ThreatPhase == ThreatPhase.None)
                {
                    continue;
                }

                if (state.CurrentState == NpcBehaviorState.Idle)
                {
                    // Aim window gone and ped back to Idle: latch can reset after the grace.
                    if (!_aimThreatUntilMs.ContainsKey(handle) &&
                        state.ThreatPhaseResetAtMs == 0)
                    {
                        state.ThreatPhaseResetAtMs = nowMs + ThreatPhaseResetGraceMs;
                    }

                    if (state.ThreatPhaseResetAtMs > 0 && nowMs >= state.ThreatPhaseResetAtMs)
                    {
                        state.ThreatPhase = ThreatPhase.None;
                        state.ThreatPhaseResetAtMs = 0;
                        state.ThreatSurrenderEscalated = false;
                        state.ThreatNoticeUntilMs = 0;
                    }
                }
                else
                {
                    state.ThreatPhaseResetAtMs = 0;
                }

                // One-shot escalation: aim still held on a surrendered ped past the
                // escalate threshold. Fires once, then the outcome is final for the aim.
                if (state.ThreatPhase == ThreatPhase.Resolved &&
                    state.CurrentState == NpcBehaviorState.Surrendered &&
                    !state.ThreatSurrenderEscalated &&
                    !state.IsBeingSearched(nowMs) &&
                    _aimThreatUntilMs.ContainsKey(handle) &&
                    state.ThreatSurrenderedAtMs > 0 &&
                    nowMs - state.ThreatSurrenderedAtMs >= SurrenderEscalateToFleeAfterMs)
                {
                    state.ThreatSurrenderEscalated = true;
                    EvoVNatives.ClearPedTasks(handle);
                    // Release the surrender lock so the flee transition is accepted, and
                    // drop the kneel entry so the get-up anim does not overwrite fleeing.
                    state.SurrenderLockedUntilMs = 0;
                    state.HandsUpTaskActiveUntilMs = 0;
                    _surrenderKneelLastMs.Remove(handle);
                    ApplyThreatResponse(nowMs, state, ThreatResponse.Flee);
                }
            }
        }

        /// <summary>
        /// Eligibility for the aim-threat trigger: a tracked, alive, non-cop, non-carried
        /// civilian on foot. Wounded peds pass: <see cref="ThreatenPed"/> routes them to the
        /// wounded surrender lock. State gating beyond this lives in the sticky-fear loop.
        /// </summary>
        private bool IsAimThreatCandidate(int handle)
        {
            if (handle == 0 ||
                (_isExternalManagedPed != null && _isExternalManagedPed(handle)) ||
                !_registry.TryGetState(handle, out NpcTrackedState state) ||
                state.IsCop ||
                state.IsGangOrSecurity ||
                state.IsBeingCarried ||
                state.IsPlayerCompanion ||
                state.CurrentState == NpcBehaviorState.Restrained)
            {
                return false;
            }

            return _pedByHandleBuffer.TryGetValue(handle, out Ped ped) &&
                   ped != null && ped.Exists() && !ped.IsDead &&
                   !ped.IsPlayer && !ped.IsInVehicle();
        }

        /// <summary>
        /// Aim-threat entry: plays the startle once (turn + hands-up + scared line), latches
        /// the phase to Startled, and queues the single outcome roll to fire after the
        /// startle completes (driven from <see cref="HandleAimThreatReaction"/>). Wounded
        /// peds take the wounded lock. Once the phase is Resolved, this is a no-op for the
        /// current aim engagement.
        /// </summary>
        public void ThreatenPed(int handle, long nowMs)
        {
            if (handle == 0 || !_registry.TryGetState(handle, out NpcTrackedState state))
            {
                return;
            }

            if (!_pedByHandleBuffer.TryGetValue(handle, out Ped ped) ||
                ped == null || !ped.Exists() || ped.IsDead)
            {
                return;
            }

            if (state.IsCop || state.IsGangOrSecurity || state.IsBeingCarried || state.IsPlayerCompanion ||
                (_isExternalManagedPed != null && _isExternalManagedPed(handle)) ||
                state.CurrentState == NpcBehaviorState.Restrained ||
                state.CurrentState == NpcBehaviorState.Surrendered)
            {
                return;
            }

            if (NpcThreatEvaluator.IsRobberyLatchActive(state.RecentRobberyUntilMs, nowMs))
            {
                return;
            }

            Ped playerPed = Game.Player?.Character;
            if (playerPed == null || !playerPed.Exists())
            {
                return;
            }

            if (state.IsWounded)
            {
                ApplyWoundedSurrenderLock(nowMs, state);
                return;
            }

            // Outcome already latched for this engagement: never re-roll while aim holds.
            if (state.ThreatPhase != ThreatPhase.None)
            {
                return;
            }

            if (_threatIntimidateCooldowns.TryGetValue(handle, out long cooldownUntil) &&
                nowMs < cooldownUntil)
            {
                return;
            }

            // First frame of the engagement: startle only, no roll yet.
            state.ThreatPhase = ThreatPhase.Startled;
            state.ThreatStartledAtMs = nowMs;
            state.ThreatPhaseResetAtMs = 0;
            state.ThreatSurrenderEscalated = false;
            _threatIntimidateCooldowns[handle] = nowMs + ThreatIntimidateCooldownMs;
            PlayStartleReaction(playerPed, ped);
        }

        /// <summary>
        /// Immediate visible/audio startle on aim: turn to the player, short hands-up, and a
        /// scared ambient line. The delayed roll then replaces this pose with the outcome.
        /// </summary>
        private void PlayStartleReaction(Ped playerPed, Ped targetPed)
        {
            EvoVNatives.TaskTurnPedToFaceEntity(
                targetPed.Handle,
                playerPed.Handle,
                StartleHandsUpMs);
            EvoVNatives.TaskHandsUp(
                targetPed.Handle,
                StartleHandsUpMs,
                playerPed.Handle,
                StartleHandsUpMs);
            if (_registry.TryGetState(targetPed.Handle, out NpcTrackedState startleState))
            {
                startleState.HandsUpTaskActiveUntilMs = Game.GameTime + StartleHandsUpMs;
            }
            EvoVNatives.PlayPedAmbientSpeechNative(
                targetPed.Handle,
                StartleSpeechName,
                StartleSpeechParam);
        }

        /// <summary>
        /// Applies a surrender lock so the kneel watchdog can hold the pose. Wounded peds use
        /// the separate wounded lock duration.
        /// </summary>
        private void ApplySurrenderLock(long nowMs, NpcTrackedState state, int lockSeconds)
        {
            int seconds = lockSeconds < 3 ? 3 : lockSeconds;
            state.SurrenderLockedUntilMs = nowMs + seconds * 1000L;
        }

        /// <summary>
        /// Pins an aimed-at wounded/surrendered NPC to Surrendered and refreshes the sticky
        /// lock. The hands-up task is reissued once per second so ambient task churn cannot
        /// pull the ped out of the surrender pose.
        /// </summary>
        private void ApplyWoundedSurrenderLock(long nowMs, NpcTrackedState state)
        {
            long lockMs = Math.Max(1000L, _config.WoundedSurrenderLockSeconds * 1000L);
            state.SurrenderLockedUntilMs = nowMs + lockMs;
            if (IsActiveWitness(state.PedHandle))
            {
                state.PendingPostSurrenderReport = false;
            }

            _registry.RequestStateTransition(
                state.PedHandle,
                NpcBehaviorState.Surrendered,
                nowMs,
                ThreatSurrenderDurationMs,
                forceOverride: true);
            TryPlaySurrenderKneel(state.PedHandle, nowMs, null);

            if (nowMs - state.LastDispatchedAtMs > 1000)
            {
                state.TaskDispatched = false;
            }

            SilenceActiveWitness(state, nowMs);
        }

        private void ApplyThreatResponse(long nowMs, NpcTrackedState state, ThreatResponse response, bool forceOverride = false)
        {
            if (response == ThreatResponse.Ignore)
            {
                return;
            }


            switch (response)
            {
                case ThreatResponse.Surrender:
                    if (IsActiveWitness(state.PedHandle))
                    {
                        state.PendingPostSurrenderReport = false;
                    }
                    _registry.RequestStateTransition(
                        state.PedHandle,
                        NpcBehaviorState.Surrendered,
                        nowMs,
                        ThreatSurrenderDurationMs,
                        forceOverride: false);
                    ApplySurrenderLock(nowMs, state, _config.SurrenderLockSeconds);
                    TryPlaySurrenderKneel(state.PedHandle, nowMs, null);
                    SilenceActiveWitness(state, nowMs);
                    break;

                case ThreatResponse.Flee:
                    _registry.RequestStateTransition(
                        state.PedHandle,
                        NpcBehaviorState.Fleeing,
                        nowMs,
                        ThreatFleeDurationMs,
                        forceOverride: forceOverride);
                    break;

                case ThreatResponse.Combat:
                    _registry.RequestStateTransition(
                        state.PedHandle,
                        NpcBehaviorState.Combat,
                        nowMs,
                        ThreatCombatDurationMs,
                        forceOverride: false);
                    break;
            }
        }

        /// <summary>
        /// A witness that surrenders to a drawn weapon stops its pending report, matching the
        /// old "intimidate witness" outcome without requiring a keypress.
        /// </summary>
        private void SilenceActiveWitness(NpcTrackedState state, long nowMs)
        {
            if (!IsActiveWitness(state.PedHandle))
            {
                return;
            }

            state.IsSilencedWitness = true;
            state.PendingPostSurrenderReport = false;
            state.HasBeenExtorted = true;
            state.WitnessIntimidateGraceUntilMs = nowMs + ThreatWitnessGraceMs;
            EvoVToast.Post("~g~EvoV: Witness intimidated!", false);
        }
    }
}
