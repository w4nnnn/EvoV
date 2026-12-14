using System;
using System.Collections.Generic;
using EvoV.GameBridge;
using GTA;
using GTA.Math;
using GTA.UI;

namespace EvoV.AI
{
    public sealed partial class NpcBrainModule
    {
        private const long ThreatReevaluateMs = 1000;
        private const int ThreatSurrenderDurationMs = 8000;
        private const int ThreatFleeDurationMs = 6000;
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

        /// <summary>
        /// Aim-threat reaction: while the player free-aims (right click) and the crosshair
        /// rests on a tracked civilian, the NPC is frightened via the existing startle and
        /// hold-up roll. The fear state is sticky for <see cref="AimThreatHoldMs"/> since the
        /// last aimed-at frame and refreshes while the aim keeps resting on the ped.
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
                if (EvoVNatives.IsPlayerFreeAiming(playerId) &&
                    EvoVNatives.TryGetEntityPlayerIsFreeAimingAt(playerId, out int aimedHandle) &&
                    IsAimThreatCandidate(aimedHandle))
                {
                    _aimThreatUntilMs[aimedHandle] = nowMs + AimThreatHoldMs;
                    ThreatenPed(aimedHandle, nowMs);
                }

                // Sticky fear: reissue hands-up while the window is live, drop the entry
                // once it expires or the ped moved on to a state that owns its own pose.
                _aimThreatStaleBuffer.Clear();
                foreach (KeyValuePair<int, long> pair in _aimThreatUntilMs)
                {
                    int handle = pair.Key;
                    if (nowMs >= pair.Value ||
                        !_pedByHandleBuffer.TryGetValue(handle, out Ped ped) ||
                        ped == null || !ped.Exists() || ped.IsDead ||
                        !_registry.TryGetState(handle, out NpcTrackedState state) ||
                        state.IsBeingCarried ||
                        state.CurrentState != NpcBehaviorState.Idle)
                    {
                        _aimThreatStaleBuffer.Add(handle);
                        continue;
                    }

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

                for (int i = 0; i < _aimThreatStaleBuffer.Count; i++)
                {
                    _aimThreatUntilMs.Remove(_aimThreatStaleBuffer[i]);
                    _aimThreatLastReissueMs.Remove(_aimThreatStaleBuffer[i]);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "Aim threat reaction failed: " + ex.Message);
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
                !_registry.TryGetState(handle, out NpcTrackedState state) ||
                state.IsCop ||
                state.IsBeingCarried)
            {
                return false;
            }

            return _pedByHandleBuffer.TryGetValue(handle, out Ped ped) &&
                   ped != null && ped.Exists() && !ped.IsDead &&
                   !ped.IsPlayer && !ped.IsInVehicle();
        }

        /// <summary>
        /// Aim-threat entry: runs the hold-up reaction roll (startle + notice +
        /// surrender/flee/combat) on a specific ped. Wounded peds take the wounded lock.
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

            if (state.IsCop || state.IsBeingCarried)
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

            if (_threatIntimidateCooldowns.TryGetValue(handle, out long cooldownUntil) &&
                nowMs < cooldownUntil)
            {
                return;
            }

            if (state.ThreatNoticeUntilMs > nowMs)
            {
                return;
            }

            if (state.ThreatNoticeUntilMs == 0)
            {
                state.ThreatNoticeUntilMs = nowMs + ThreatIntimidateCooldownMs;
                _threatIntimidateCooldowns[handle] = nowMs + ThreatIntimidateCooldownMs;
                PlayStartleReaction(playerPed, ped);
                return;
            }

            state.ThreatNoticeUntilMs = 0;
            _threatIntimidateCooldowns[handle] = nowMs + ThreatIntimidateCooldownMs;

            Weapon currentWeapon = playerPed.Weapons.Current;
            WeaponThreat threat = NpcThreatEvaluator.Classify(currentWeapon.Group);
            NpcReactionRollOutcome outcome = NpcReactionRoll.Roll(
                state.SocioTier,
                threat,
                wounded: false,
                previouslyRobbed: false,
                _reactionRollRandom);
            ThreatResponse response = outcome == NpcReactionRollOutcome.Surrender
                ? ThreatResponse.Surrender
                : outcome == NpcReactionRollOutcome.Flee
                    ? ThreatResponse.Flee
                    : ThreatResponse.Combat;

            if (response == ThreatResponse.Surrender)
            {
                ApplySurrenderLock(nowMs, state, _config.SurrenderLockSeconds);
            }

            ApplyThreatResponse(nowMs, state, response);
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
            Notification.PostTicker("~g~EvoV: Witness intimidated!", false);
        }
    }
}
