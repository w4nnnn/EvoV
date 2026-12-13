using System;
using System.Collections.Generic;
using EvoV.GameBridge;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    public sealed partial class NpcBrainModule
    {
        private const string InjuredMovementClipset = "move_m@injured";
        private const float WoundTrackingRadiusMeters = 60f;
        private const float WoundedSurrenderReleaseMeters = 30f;
        private const float WoundedMoveRate = 0.9f;
        private const int WoundedRagdollTime1Ms = 1000;
        private const int WoundedRagdollTime2Ms = 1800;
        private const int WoundedRagdollType = 0;
        private const int WoundedFleeDurationMs = 20000;

        private readonly Dictionary<int, int> _scaledNpcBaseMaxHealth = new Dictionary<int, int>(64);
        private readonly Dictionary<int, int> _woundedAppliedHandles = new Dictionary<int, int>(16);
        private readonly List<int> _woundTeardownBuffer = new List<int>(16);
        private bool _injuredClipsetRequested;
        private bool _healthScalingRequested;

        /// <summary>
        /// Requests the throttled health-scaling pass. The actual work runs from the dedicated
        /// wound cadence so registry entry never forces per-frame native work.
        /// </summary>
        private void ApplyNpcHealthScaling()
        {
            _healthScalingRequested = true;
        }

        /// <summary>
        /// Scales non-cop ambient NPC max health once. The base max is stored before the first
        /// write so a re-scan can never compound the multiplier, and current health is scaled
        /// proportionally instead of being reset to full.
        /// </summary>
        private void RunNpcHealthScaling()
        {
            try
            {
                float multiplier = _config.NpcMaxHealthMultiplier;
                if (multiplier < 1f)
                {
                    multiplier = 1f;
                }
                else if (multiplier > 10f)
                {
                    multiplier = 10f;
                }

                foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
                {
                    NpcTrackedState state = pair.Value;
                    if (state.HealthScaled)
                    {
                        continue;
                    }

                    state.HealthScaled = true;
                    if (state.IsCop)
                    {
                        continue;
                    }

                    int handle = pair.Key;
                    if (!_pedByHandleBuffer.TryGetValue(handle, out Ped ped) ||
                        ped == null || !ped.Exists() || ped.IsDead)
                    {
                        continue;
                    }

                    if (!_scaledNpcBaseMaxHealth.TryGetValue(handle, out int baseMax))
                    {
                        baseMax = state.BaseMaxHealth > 0 ? state.BaseMaxHealth : ped.MaxHealth;
                        if (baseMax < 1)
                        {
                            continue;
                        }

                        state.BaseMaxHealth = baseMax;
                        _scaledNpcBaseMaxHealth[handle] = baseMax;
                    }
                    else
                    {
                        state.BaseMaxHealth = baseMax;
                    }

                    int targetMax = (int)Math.Round(baseMax * (double)multiplier);
                    if (targetMax <= baseMax || ped.MaxHealth >= targetMax)
                    {
                        // Already at (or above) the target: never re-derive from the scaled ped.
                        continue;
                    }

                    int scaledHealth = NpcWoundEvaluator.ScaleHealth(ped.Health, ped.MaxHealth, targetMax);
                    EvoVNatives.SetPedMaxHealth(handle, targetMax);
                    EvoVNatives.SetEntityHealth(handle, scaledHealth);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "NPC health scaling failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Per-scan wounded detection, visual state and surrender lock maintenance.
        /// Cadence is guaranteed by the caller's RunNpcTick scan gate; there is no
        /// second timer here.
        /// </summary>
        private void UpdateWoundedNpcs(long nowMs, Ped playerPed, Vector3 playerPos)
        {
            try
            {
                if (_healthScalingRequested)
                {
                    _healthScalingRequested = false;
                    RunNpcHealthScaling();
                }

                TeardownWoundedPedsNoLongerTracked();
                RestoreScaledPedsNoLongerTracked();
                EnsureInjuredClipsetRequested();

                foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
                {
                    NpcTrackedState state = pair.Value;
                    int handle = pair.Key;

                    if (state.ThreatSilencedUntilMs != 0 && state.ThreatSilencedUntilMs <= nowMs)
                    {
                        state.ThreatSilencedUntilMs = 0;
                    }

                    if (state.IsBeingCarried)
                    {
                        continue;
                    }

                    if (!_pedByHandleBuffer.TryGetValue(handle, out Ped ped) ||
                        ped == null || !ped.Exists())
                    {
                        continue;
                    }

                    if (ped.IsDead)
                    {
                        ClearWoundedOnDeath(state, handle);
                        continue;
                    }

                    float distance = Vector3.Distance(playerPos, ped.Position);
                    if (distance > WoundTrackingRadiusMeters)
                    {
                        state.SurrenderLockedUntilMs = 0;
                        continue;
                    }

                    // The surrender lock only holds while the player is close enough to keep
                    // the NPC covered; walking away releases it.
                    if (distance > WoundedSurrenderReleaseMeters)
                    {
                        state.SurrenderLockedUntilMs = 0;
                    }

                    UpdateSingleWoundedNpc(nowMs, playerPed, state, ped);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "Wounded NPC tick failed: " + ex.Message);
            }
        }

        private void UpdateSingleWoundedNpc(long nowMs, Ped playerPed, NpcTrackedState state, Ped ped)
        {
            int handle = state.PedHandle;
            int health = ped.Health;
            int maxHealth = ped.MaxHealth;
            int lastBone = EvoVNatives.GetPedLastDamageBone(handle);

            float safeFraction = maxHealth > 0 ? health / (float)maxHealth : 1f;
            float floor = _config.WoundedHealthFraction;

            bool firstSeen = state.LastHealthSeen <= 0;
            bool healthDropped = !firstSeen && health < state.LastHealthSeen;
            bool newLimbBone = lastBone != 0 && lastBone != state.LastDamageBone;

            bool justEntered = false;
            bool lowHealthDamageDrop = NpcWoundEvaluator.ShouldEnterWoundedOnHealthDrop(
                healthDropped,
                safeFraction,
                floor);
            if (!state.IsWounded &&
                (lowHealthDamageDrop || newLimbBone || (firstSeen && safeFraction <= floor)) &&
                NpcWoundEvaluator.ShouldBecomeWounded(
                    alive: true,
                    isCop: state.IsCop,
                    healthFraction: safeFraction,
                    lastDamageBone: lastBone,
                    alreadyWounded: false,
                    woundedHealthFloor: floor))
            {
                EnterWounded(nowMs, state, ped);
                justEntered = true;
            }

            if (state.IsWounded && !justEntered)
            {
                bool staysWounded = NpcWoundEvaluator.ShouldStayWounded(safeFraction, floor) ||
                                    NpcWoundEvaluator.IsLimbBone(state.LastDamageBone);
                if (!staysWounded)
                {
                    ExitWounded(state, ped);
                }
                else
                {
                    MaintainWounded(handle, ped, maxHealth);
                }
            }

            state.LastDamageBone = lastBone;
            state.LastHealthSeen = health;
        }

        private void EnterWounded(long nowMs, NpcTrackedState state, Ped ped)
        {
            int handle = state.PedHandle;
            state.IsWounded = true;
            state.WoundedAtMs = nowMs;
            _woundedAppliedHandles[handle] = ped.Model.Hash;

            EvoVNatives.SetPedDiesWhenInjured(handle, false);
            EvoVNatives.SetPedSuffersCriticalHits(handle, false);

            int maxHealth = Math.Max(1, ped.MaxHealth);
            int pinHealth = NpcWoundEvaluator.GetWoundedEntryHealth(
                ped.Health,
                maxHealth,
                _config.WoundedHealthFraction);

            // Set unconditionally: a leg-shot ped must land in the wounded window instead of
            // dying while waiting for the next pass to raise its health.
            EvoVNatives.SetEntityHealth(handle, pinHealth);

            EvoVNatives.SetPedMoveRateOverride(handle, WoundedMoveRate);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, true);
            TryApplyInjuredMovementClipset(handle);
            EvoVNatives.SetPedToRagdoll(
                handle,
                WoundedRagdollTime1Ms,
                WoundedRagdollTime2Ms,
                WoundedRagdollType,
                false,
                false,
                false);

            if (!state.IsSurrenderLocked(nowMs) && state.CurrentState != NpcBehaviorState.Surrendered)
            {
                _registry.RequestStateTransition(
                    handle,
                    NpcBehaviorState.Fleeing,
                    nowMs,
                    WoundedFleeDurationMs,
                    forceOverride: true);
            }
        }

        private void MaintainWounded(int handle, Ped ped, int maxHealth)
        {
            float clamped = NpcWoundEvaluator.ClampWoundedHealth(
                ped.Health,
                maxHealth,
                _config.WoundedHealthFraction);
            int targetHealth = (int)Math.Ceiling(clamped);
            if (targetHealth < 1)
            {
                targetHealth = 1;
            }

            // Re-arm every pass: later damage can re-zero health, and the die-on-injured
            // flag can be reset by other scripts, so both are refreshed unconditionally.
            if (targetHealth >= ped.Health)
            {
                EvoVNatives.SetEntityHealth(handle, targetHealth);
            }

            EvoVNatives.SetPedDiesWhenInjured(handle, false);
            EvoVNatives.SetPedSuffersCriticalHits(handle, false);

            if (EvoVNatives.HasAnimSetLoaded(InjuredMovementClipset))
            {
                EvoVNatives.SetPedMovementClipset(handle, InjuredMovementClipset, 0.2f);
            }
        }

        private void EnsureInjuredClipsetRequested()
        {
            if (_injuredClipsetRequested)
            {
                return;
            }

            _injuredClipsetRequested = true;
            EvoVNatives.RequestAnimSet(InjuredMovementClipset);
        }

        private void TryApplyInjuredMovementClipset(int handle)
        {
            if (EvoVNatives.HasAnimSetLoaded(InjuredMovementClipset))
            {
                EvoVNatives.SetPedMovementClipset(handle, InjuredMovementClipset, 0.2f);
            }
        }
    }
}
