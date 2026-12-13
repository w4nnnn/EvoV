using System;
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

        private int _threatAimHandle;

        /// <summary>
        /// Runs the automated weapon-intimidation tick: while the player free-aims at a nearby,
        /// visible, on-foot NPC, dwell for a short window and then apply the evaluated reaction.
        /// </summary>
        private void HandleWeaponThreat(long nowMs, Ped playerPed, int playerId, Vector3 playerPos)
        {
            if (!_config.EnableWeaponIntimidation)
            {
                ClearThreatDwell();
                return;
            }

            try
            {
                if (!EvoVNatives.IsPlayerFreeAiming(playerId) ||
                    !EvoVNatives.TryGetEntityPlayerIsFreeAimingAt(playerId, out int aimedHandle) ||
                    aimedHandle == 0)
                {
                    ClearThreatDwell();
                    return;
                }

                if (!_pedByHandleBuffer.TryGetValue(aimedHandle, out Ped targetPed) ||
                    targetPed == null ||
                    !targetPed.Exists() ||
                    targetPed.IsDead ||
                    targetPed.IsPlayer ||
                    targetPed.IsInVehicle() ||
                    !_registry.TryGetState(aimedHandle, out NpcTrackedState state) ||
                    state.IsBeingCarried)
                {
                    ClearThreatDwell();
                    return;
                }

                float distance = Vector3.Distance(playerPos, targetPed.Position);
                if (distance > _config.ThreatRadiusMeters)
                {
                    ClearThreatDwell();
                    return;
                }

                // Time-windowed suppression replaces the old permanent HasBeenExtorted latch.
                // A target that surrendered/retaliated through cash extortion is ignored only
                // for the suppression window; wounded or surrendered NPCs still get the lock.
                if (!state.IsWounded &&
                    state.CurrentState != NpcBehaviorState.Surrendered &&
                    NpcThreatEvaluator.IsThreatSuppressed(state.ThreatSilencedUntilMs, nowMs))
                {
                    ClearThreatDwell();
                    return;
                }

                int traceType = playerPed.IsInVehicle() ? LosFlagsInVehicle : LosFlagsOnFoot;
                if (!EvoVNatives.HasEntityClearLosToEntity(playerPed.Handle, aimedHandle, traceType))
                {
                    ClearThreatDwell();
                    return;
                }

                if (_threatAimHandle != aimedHandle)
                {
                    ClearThreatDwell();
                    _threatAimHandle = aimedHandle;
                    state.ThreatAimSinceMs = nowMs;
                }

                if (state.ThreatAimSinceMs <= 0)
                {
                    state.ThreatAimSinceMs = nowMs;
                }

                if (nowMs - state.ThreatAimSinceMs < _config.ThreatAimDwellMs)
                {
                    return;
                }

                // A surrendered NPC hands up first. Only a long, sustained aim with a long gun
                // escalates the outcome to fleeing.
                if (state.CurrentState == NpcBehaviorState.Surrendered && !state.IsWounded &&
                    nowMs - state.SurrenderedAtMs > SurrenderEscalateToFleeAfterMs)
                {
                    Weapon escalateWeapon = playerPed.Weapons.Current;
                    if (NpcThreatEvaluator.Classify(escalateWeapon.Group) == WeaponThreat.LongGun)
                    {
                        state.ThreatSilencedUntilMs = nowMs + ThreatSilenceAfterResponseMs;
                        state.LastThreatResponseMs = nowMs;
                        ApplyThreatResponse(nowMs, state, ThreatResponse.Flee, forceOverride: true);
                        return;
                    }
                }

                // Once a non-wounded ped has been escalated to fleeing, keep it fleeing while
                // the aim continues instead of bouncing back to hands-up on re-evaluation.
                if (!state.IsWounded && state.CurrentState == NpcBehaviorState.Fleeing)
                {
                    state.ThreatSilencedUntilMs = nowMs + ThreatSilenceAfterResponseMs;
                    return;
                }

                // Wounded or surrendered NPCs stay surrendered while the player keeps aiming.
                // The lock is refreshed every aim tick and survives ambient task overrides.
                if (state.IsWounded || state.CurrentState == NpcBehaviorState.Surrendered)
                {
                    ApplyWoundedSurrenderLock(nowMs, state);
                    return;
                }

                if (state.LastThreatResponseMs > 0 &&
                    nowMs - state.LastThreatResponseMs < ThreatReevaluateMs)
                {
                    return;
                }

                Weapon currentWeapon = playerPed.Weapons.Current;
                WeaponThreat threat = NpcThreatEvaluator.Classify(currentWeapon.Group);
                bool isWounded = state.IsWounded;
                ThreatResponse response = NpcThreatEvaluator.Decide(
                    state.SocioTier,
                    threat,
                    distance,
                    isWounded,
                    state.IsCop);

                state.LastThreatResponseMs = nowMs;
                if (response == ThreatResponse.Ignore)
                {
                    return;
                }

                ApplyThreatResponse(nowMs, state, response);
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "Weapon threat evaluation failed: " + ex.Message);
            }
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

        /// <summary>
        /// Clears the dwell clock for the previously aimed NPC and forgets the aim target.
        /// </summary>
        private void ClearThreatDwell()
        {
            if (_threatAimHandle != 0 &&
                _registry.TryGetState(_threatAimHandle, out NpcTrackedState state))
            {
                state.ThreatAimSinceMs = 0;
            }

            _threatAimHandle = 0;
        }
    }
}
