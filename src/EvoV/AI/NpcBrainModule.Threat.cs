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
        public const long ProximityViewCooldownMs = 2500;
        public const string ProximityViewPrompt = "Warga memperhatikanmu";

        private readonly Dictionary<int, long> _proximityViewLastMs = new Dictionary<int, long>(16);
        private readonly Dictionary<int, long> _threatIntimidateCooldowns = new Dictionary<int, long>(16);
        private readonly Random _reactionRollRandom = new Random();

        /// <summary>
        /// Pure cooldown check for the proximity view reaction: a ped reacts once per approach
        /// and does not loop while the player stands next to them.
        /// </summary>
        public static bool ShouldPlayProximityView(long lastViewMs, long nowMs, long cooldownMs)
        {
            return lastViewMs == 0 || nowMs - lastViewMs >= cooldownMs;
        }

        /// <summary>
        /// Proximity view reaction: nearby NPCs with clear LOS turn to the player, startle
        /// briefly and play a scared line once per approach. No roll, no kneel, no E press.
        /// </summary>
        private void HandleProximityViewReaction(long nowMs, Ped playerPed, Vector3 playerPos)
        {
            if (!_config.EnableWeaponIntimidation || ThirdEyeTargetingModule.IsInteractionUiOpen)
            {
                return;
            }

            try
            {
                float radius = _config.ProximityViewRadiusMeters;
                int traceType = playerPed.IsInVehicle() ? LosFlagsInVehicle : LosFlagsOnFoot;
                bool promptShown = false;

                for (int i = 0; i < _scanBuffer.Count; i++)
                {
                    NpcObservation obs = _scanBuffer[i];
                    if (obs.PedHandle == 0 || obs.IsCop || obs.IsDeadOrInjured)
                    {
                        continue;
                    }

                    if (!_registry.TryGetState(obs.PedHandle, out NpcTrackedState state) ||
                        state.IsBeingCarried ||
                        state.CurrentState == NpcBehaviorState.Surrendered)
                    {
                        continue;
                    }

                    if (!_pedByHandleBuffer.TryGetValue(obs.PedHandle, out Ped ped) ||
                        ped == null || !ped.Exists() || ped.IsPlayer || ped.IsInVehicle())
                    {
                        continue;
                    }

                    float distance = Vector3.Distance(playerPos, ped.Position);
                    if (distance > radius)
                    {
                        continue;
                    }

                    if (!EvoVNatives.HasEntityClearLosToEntity(playerPed.Handle, obs.PedHandle, traceType))
                    {
                        continue;
                    }

                    long lastViewMs = _proximityViewLastMs.TryGetValue(obs.PedHandle, out long stored)
                        ? stored
                        : 0L;
                    if (!ShouldPlayProximityView(lastViewMs, nowMs, ProximityViewCooldownMs))
                    {
                        continue;
                    }

                    _proximityViewLastMs[obs.PedHandle] = nowMs;
                    PlayStartleReaction(playerPed, ped);
                    if (!promptShown)
                    {
                        CurrentContextPrompt = ProximityViewPrompt;
                        promptShown = true;
                    }
                }

                if (!promptShown && CurrentContextPrompt == ProximityViewPrompt)
                {
                    CurrentContextPrompt = string.Empty;
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "Proximity view reaction failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Public third-eye entry: runs the hold-up reaction roll (startle + notice +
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
