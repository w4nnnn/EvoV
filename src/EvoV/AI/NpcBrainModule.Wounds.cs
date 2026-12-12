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
        private bool _injuredClipsetRequested;

        /// <summary>
        /// Applies the configured max-health multiplier to non-cop ambient NPCs the first
        /// time they appear in the registry. Cops are deliberately left untouched so the
        /// police/pursuit balance stays identical to Phase 1.
        /// </summary>
        private void ApplyNpcHealthScaling()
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

                    int baseMax = ped.MaxHealth;
                    if (baseMax < 1)
                    {
                        continue;
                    }

                    state.BaseMaxHealth = baseMax;
                    int targetMax = (int)Math.Round(baseMax * (double)multiplier);
                    if (targetMax <= baseMax)
                    {
                        continue;
                    }

                    EvoVNatives.SetPedMaxHealth(handle, targetMax);
                    EvoVNatives.SetEntityHealth(handle, targetMax);
                    _scaledNpcBaseMaxHealth[handle] = baseMax;
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "NPC health scaling failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Per-tick wounded detection, visual state and surrender lock maintenance.
        /// </summary>
        private void UpdateWoundedNpcs(long nowMs, Ped playerPed, Vector3 playerPos)
        {
            try
            {
                RestoreScaledPedsNoLongerTracked();
                EnsureInjuredClipsetRequested();

                foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
                {
                    NpcTrackedState state = pair.Value;
                    int handle = pair.Key;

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
            if (!state.IsWounded &&
                (healthDropped || newLimbBone || (firstSeen && safeFraction <= floor)) &&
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
                if (!NpcWoundEvaluator.ShouldStayWounded(safeFraction, floor))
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

            int maxHealth = Math.Max(1, ped.MaxHealth);
            int floorHealth = (int)Math.Ceiling(maxHealth * _config.WoundedHealthFraction);
            if (floorHealth < 1)
            {
                floorHealth = 1;
            }

            if (floorHealth > maxHealth)
            {
                floorHealth = maxHealth;
            }

            EvoVNatives.SetEntityHealth(handle, floorHealth);
            EvoVNatives.SetPedSuffersCriticalHits(handle, false);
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

            if (targetHealth > ped.Health)
            {
                EvoVNatives.SetEntityHealth(handle, targetHealth);
            }

            if (EvoVNatives.HasAnimSetLoaded(InjuredMovementClipset))
            {
                EvoVNatives.SetPedMovementClipset(handle, InjuredMovementClipset, 0.2f);
            }
        }

        private void ExitWounded(NpcTrackedState state, Ped ped)
        {
            int handle = state.PedHandle;
            state.IsWounded = false;
            state.WoundedAtMs = 0;
            state.SurrenderLockedUntilMs = 0;

            EvoVNatives.ResetPedMovementClipset(handle, 0f);
            EvoVNatives.SetPedMoveRateOverride(handle, 1f);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, false);
            EvoVNatives.SetPedSuffersCriticalHits(handle, true);
            RestoreMaxHealth(handle, state.BaseMaxHealth);

            if (state.CurrentState == NpcBehaviorState.Fleeing)
            {
                _registry.ClearStateToIdle(handle);
            }
        }

        private void ClearWoundedOnDeath(NpcTrackedState state, int handle)
        {
            state.IsWounded = false;
            state.WoundedAtMs = 0;
            state.SurrenderLockedUntilMs = 0;
            state.LastHealthSeen = 0;
            _scaledNpcBaseMaxHealth.Remove(handle);
        }

        private void RestoreMaxHealth(int handle, int baseMaxHealth)
        {
            _scaledNpcBaseMaxHealth.Remove(handle);
            if (handle == 0 || baseMaxHealth < 1)
            {
                return;
            }

            try
            {
                EvoVNatives.SetPedMaxHealth(handle, baseMaxHealth);
                var ped = Entity.FromHandle(handle) as Ped;
                if (ped != null && ped.Exists() && !ped.IsDead && ped.Health > baseMaxHealth)
                {
                    EvoVNatives.SetEntityHealth(handle, baseMaxHealth);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "NPC max-health restore failed: " + ex.Message);
            }
        }

        private void RestoreScaledPedsNoLongerTracked()
        {
            if (_scaledNpcBaseMaxHealth.Count == 0)
            {
                return;
            }

            _scaledRestoreBuffer.Clear();
            foreach (KeyValuePair<int, int> pair in _scaledNpcBaseMaxHealth)
            {
                if (!_registry.States.ContainsKey(pair.Key))
                {
                    _scaledRestoreBuffer.Add(pair.Key);
                }
            }

            for (int i = 0; i < _scaledRestoreBuffer.Count; i++)
            {
                int handle = _scaledRestoreBuffer[i];
                if (_scaledNpcBaseMaxHealth.TryGetValue(handle, out int baseMax))
                {
                    RestoreMaxHealth(handle, baseMax);
                }
            }
        }

        private readonly List<int> _scaledRestoreBuffer = new List<int>(16);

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

        /// <summary>
        /// Clears surrender locks when the player dies or respawns so stale locks never
        /// linger on peds after the threat is gone.
        /// </summary>
        private void ResetSurrenderLocksForPlayerDeath()
        {
            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                pair.Value.SurrenderLockedUntilMs = 0;
            }
        }

        /// <summary>
        /// Restores scaled NPC health and clears wound/lock fields when the module resets.
        /// </summary>
        private void ResetWoundRuntimeState()
        {
            _scaledRestoreBuffer.Clear();
            foreach (KeyValuePair<int, int> pair in _scaledNpcBaseMaxHealth)
            {
                _scaledRestoreBuffer.Add(pair.Key);
            }

            for (int i = 0; i < _scaledRestoreBuffer.Count; i++)
            {
                int handle = _scaledRestoreBuffer[i];
                if (_scaledNpcBaseMaxHealth.TryGetValue(handle, out int baseMax))
                {
                    RestoreMaxHealth(handle, baseMax);
                }
            }

            _scaledNpcBaseMaxHealth.Clear();
            _injuredClipsetRequested = false;

            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                NpcTrackedState state = pair.Value;
                state.IsWounded = false;
                state.WoundedAtMs = 0;
                state.SurrenderLockedUntilMs = 0;
                state.LastDamageBone = 0;
                state.LastHealthSeen = 0;
            }
        }
    }
}
