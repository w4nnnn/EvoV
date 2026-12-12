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
        private const float WoundedHealthFraction = 0.5f;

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

                // A target that already surrendered/retaliated through cash extortion keeps that
                // outcome; the threat tick must not replace a pending cash-drop with a bare surrender.
                // Wounded or already-surrendered NPCs still need the sticky surrender lock below.
                if (state.HasBeenExtorted &&
                    state.CurrentState != NpcBehaviorState.Surrendered &&
                    !state.IsWounded)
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
                bool isWounded = state.IsWounded ||
                                 targetPed.IsInjured ||
                                 targetPed.Health <= targetPed.MaxHealth * WoundedHealthFraction;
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
            state.LastThreatResponseMs = nowMs;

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

        private void ApplyThreatResponse(long nowMs, NpcTrackedState state, ThreatResponse response)
        {
            switch (response)
            {
                case ThreatResponse.Surrender:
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
                        forceOverride: false);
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
