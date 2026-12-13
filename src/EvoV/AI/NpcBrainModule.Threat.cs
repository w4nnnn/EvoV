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
        private const long ThreatSilenceAfterResponseMs = 4000;
        private const long SurrenderEscalateToFleeAfterMs = 6000;
        private const long ThreatIntimidateCooldownMs = 1000;
        public const int StartleHandsUpMs = 1500;
        public const string StartleSpeechName = "GENERIC_CURSE_MED";
        public const string StartleSpeechParam = "SPEECH_PARAMS_FORCE";

        private readonly Dictionary<int, long> _threatIntimidateCooldowns = new Dictionary<int, long>(16);
        private readonly Random _reactionRollRandom = new Random();

        /// <summary>
        /// Explicit E-key intimidation. A firearm applies the weapon/tier/distance matrix
        /// immediately; unarmed play keeps the extortion keypress flow. Aiming is never required.
        /// </summary>
        private void HandleWeaponThreat(long nowMs, Ped playerPed, int playerId, Vector3 playerPos)
        {
            if (!_config.EnableWeaponIntimidation)
            {
                return;
            }

            try
            {
                bool holdingFirearm = IsHoldingFirearm(playerPed);
                if (!FindClosestThreatTarget(
                        playerPed,
                        playerPos,
                        out int targetHandle,
                        out Ped targetPed,
                        out NpcTrackedState state,
                        out float distance))
                {
                    if (holdingFirearm)
                    {
                        CurrentContextPrompt = string.Empty;
                    }

                    return;
                }

                // A hands-up ped belongs to the extortion/cash-drop flow, even with a firearm.
                // Without E, surrendered peds remain eligible for the free-aim escalation.
                bool eQueued = _contextIntimidateQueued && holdingFirearm;
                bool previouslyRobbed = NpcThreatEvaluator.IsRobberyLatchActive(
                    state.RecentRobberyUntilMs,
                    nowMs);

                if (state.CurrentState == NpcBehaviorState.Surrendered)
                {
                    // Always robbable within the interaction radius, regardless of weapon
                    // or robbery latch.
                    CurrentContextPrompt = "[E] Rampas";
                    if (eQueued)
                    {
                        return;
                    }

                    HandleSurrenderEscalation(nowMs, playerPed, playerId, targetHandle, state);
                    return;
                }

                // A wounded ped must take the dedicated wounded lock, never the generic
                // 15 s surrender lock.
                if (state.IsWounded)
                {
                    CurrentContextPrompt = "[E] Threaten";
                    if (eQueued)
                    {
                        ApplyWoundedSurrenderLock(nowMs, state);
                    }

                    return;
                }

                if (previouslyRobbed)
                {
                    // A recently robbed ped cannot be re-rolled or re-extorted until the latch expires.
                    return;
                }

                if (holdingFirearm)
                {
                    CurrentContextPrompt = "[E] Threaten";
                }

                HandleSurrenderEscalation(nowMs, playerPed, playerId, targetHandle, state);

                if (!eQueued)
                {
                    return;
                }

                if (_threatIntimidateCooldowns.TryGetValue(targetHandle, out long cooldownUntil) &&
                    nowMs < cooldownUntil)
                {
                    return;
                }

                // 600-1000 ms notice window: the first press starts the notice; the reaction
                // rolls automatically when it elapses, so the player presses E once.
                if (state.ThreatNoticeUntilMs == 0)
                {
                    state.ThreatNoticeUntilMs = nowMs + ThreatIntimidateCooldownMs;
                    _threatIntimidateCooldowns[targetHandle] = nowMs + ThreatIntimidateCooldownMs;
                    PlayStartleReaction(playerPed, targetPed);
                    return;
                }

                if (state.ThreatNoticeUntilMs > nowMs)
                {
                    return;
                }

                state.ThreatNoticeUntilMs = 0;
                _threatIntimidateCooldowns[targetHandle] = nowMs + ThreatIntimidateCooldownMs;

                Weapon currentWeapon = playerPed.Weapons.Current;
                WeaponThreat threat = NpcThreatEvaluator.Classify(currentWeapon.Group);
                NpcReactionRollOutcome outcome = NpcReactionRoll.Roll(
                    state.SocioTier,
                    threat,
                    wounded: false,
                    previouslyRobbed,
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

                state.LastThreatResponseMs = nowMs;
                ApplyThreatResponse(nowMs, state, response);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "E-key intimidation failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Immediate visible/audio startle on E: turn to the player, short hands-up, and a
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
            EvoVNatives.PlayPedAmbientSpeechNative(
                targetPed.Handle,
                StartleSpeechName,
                StartleSpeechParam);
        }

        /// <summary>
        /// Finds the closest eligible on-foot NPC inside the interaction radius with clear LOS.
        /// Cops are excluded: the police module owns their behavior.
        /// </summary>
        private bool FindClosestThreatTarget(
            Ped playerPed,
            Vector3 playerPos,
            out int targetHandle,
            out Ped targetPed,
            out NpcTrackedState state,
            out float distance)
        {
            targetHandle = 0;
            targetPed = null;
            state = null;
            distance = -1f;

            int bestHandle = 0;
            float bestDistance = _config.ThreatRadiusMeters;
            Ped bestPed = null;
            NpcTrackedState bestState = null;
            int traceType = playerPed.IsInVehicle() ? LosFlagsInVehicle : LosFlagsOnFoot;

            for (int i = 0; i < _scanBuffer.Count; i++)
            {
                NpcObservation obs = _scanBuffer[i];
                if (obs.PedHandle == 0 || obs.IsCop || obs.IsDeadOrInjured)
                {
                    continue;
                }

                if (!_registry.TryGetState(obs.PedHandle, out NpcTrackedState candidateState) ||
                    candidateState.IsBeingCarried)
                {
                    continue;
                }

                if (!_pedByHandleBuffer.TryGetValue(obs.PedHandle, out Ped candidatePed) ||
                    candidatePed == null || !candidatePed.Exists() ||
                    candidatePed.IsPlayer || candidatePed.IsInVehicle())
                {
                    continue;
                }

                float candidateDistance = Vector3.Distance(playerPos, candidatePed.Position);
                if (candidateDistance > bestDistance)
                {
                    continue;
                }

                if (!EvoVNatives.HasEntityClearLosToEntity(
                        playerPed.Handle,
                        obs.PedHandle,
                        traceType))
                {
                    continue;
                }

                bestHandle = obs.PedHandle;
                bestPed = candidatePed;
                bestState = candidateState;
                bestDistance = candidateDistance;
            }

            if (bestHandle == 0)
            {
                return false;
            }

            targetHandle = bestHandle;
            targetPed = bestPed;
            state = bestState;
            distance = bestDistance;
            return true;
        }

        /// <summary>
        /// Free-aim is no longer the trigger, but it remains the escalation check: a ped that
        /// has stayed surrendered under a long-gun aim for the configured time breaks and flees.
        /// </summary>
        private void HandleSurrenderEscalation(
            long nowMs,
            Ped playerPed,
            int playerId,
            int targetHandle,
            NpcTrackedState state)
        {
            if (state.IsWounded || state.CurrentState != NpcBehaviorState.Surrendered)
            {
                return;
            }

            if (!EvoVNatives.IsPlayerFreeAiming(playerId) ||
                !EvoVNatives.TryGetEntityPlayerIsFreeAimingAt(playerId, out int aimedHandle) ||
                aimedHandle != targetHandle)
            {
                return;
            }

            if (nowMs - state.SurrenderedAtMs <= SurrenderEscalateToFleeAfterMs)
            {
                return;
            }

            Weapon escalateWeapon = playerPed.Weapons.Current;
            if (NpcThreatEvaluator.Classify(escalateWeapon.Group) != WeaponThreat.LongGun)
            {
                return;
            }

            state.ThreatSilencedUntilMs = nowMs + ThreatSilenceAfterResponseMs;
            state.LastThreatResponseMs = nowMs;
            // The 6 s escalation window sits inside the surrender lock, so the lock must be
            // released before the forced flee; otherwise the registry rejects the transition.
            state.SurrenderLockedUntilMs = 0;
            ApplyThreatResponse(nowMs, state, ThreatResponse.Flee, forceOverride: true);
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
            state.ThreatSilencedUntilMs = nowMs + ThreatSilenceAfterResponseMs;
            state.LastThreatResponseMs = nowMs;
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
            TryPlaySurrenderKneel(state.PedHandle, nowMs);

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

            state.ThreatSilencedUntilMs = nowMs + ThreatSilenceAfterResponseMs;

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
                    TryPlaySurrenderKneel(state.PedHandle, nowMs);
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
