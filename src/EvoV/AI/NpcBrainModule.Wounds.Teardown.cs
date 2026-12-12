using System;
using System.Collections.Generic;
using EvoV.GameBridge;
using GTA;

namespace EvoV.AI
{
    public sealed partial class NpcBrainModule
    {
        private void ExitWounded(NpcTrackedState state, Ped ped)
        {
            TeardownWoundedPed(state.PedHandle, state, state.BaseMaxHealth);
        }

        private void ClearWoundedOnDeath(NpcTrackedState state, int handle)
        {
            _woundedAppliedHandles.Remove(handle);
            state.IsWounded = false;
            state.WoundedAtMs = 0;
            state.SurrenderLockedUntilMs = 0;
            state.LastHealthSeen = 0;
            _scaledNpcBaseMaxHealth.Remove(handle);
        }

        /// <summary>
        /// Fully reverses every native wound side effect for a handle: movement clipset,
        /// move-rate override, blocking, critical hits, max health and wounded flags.
        /// </summary>
        private void TeardownWoundedPed(int handle, NpcTrackedState state, int baseMaxHealth)
        {
            _woundedAppliedHandles.Remove(handle);

            if (state != null)
            {
                state.IsWounded = false;
                state.WoundedAtMs = 0;
                state.SurrenderLockedUntilMs = 0;
                state.LastHealthSeen = 0;
                state.LastDamageBone = 0;
                if (state.CurrentState == NpcBehaviorState.Fleeing)
                {
                    _registry.ClearStateToIdle(handle);
                }
            }

            if (handle == 0)
            {
                return;
            }

            try
            {
                EvoVNatives.ResetPedMovementClipset(handle, 0f);
                EvoVNatives.SetPedMoveRateOverride(handle, 1f);
                EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, false);
                EvoVNatives.SetPedSuffersCriticalHits(handle, true);

                if (baseMaxHealth < 1 && _scaledNpcBaseMaxHealth.TryGetValue(handle, out int storedBase))
                {
                    baseMaxHealth = storedBase;
                }

                RestoreMaxHealth(handle, baseMaxHealth);

                var ped = Entity.FromHandle(handle) as Ped;
                if (ped != null && ped.Exists() && !ped.IsDead && ped.Health < 1)
                {
                    EvoVNatives.SetEntityHealth(handle, 1);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "NPC wound teardown failed: " + ex.Message);
            }
        }

        private void TeardownWoundedPedsNoLongerTracked()
        {
            if (_woundedAppliedHandles.Count == 0)
            {
                return;
            }

            _woundTeardownBuffer.Clear();
            foreach (int handle in _woundedAppliedHandles)
            {
                if (NpcWoundEvaluator.ShouldTeardownWounded(
                        woundsApplied: true,
                        stillTracked: _registry.States.ContainsKey(handle)))
                {
                    _woundTeardownBuffer.Add(handle);
                }
            }

            for (int i = 0; i < _woundTeardownBuffer.Count; i++)
            {
                int handle = _woundTeardownBuffer[i];
                int baseMax = _scaledNpcBaseMaxHealth.TryGetValue(handle, out int stored)
                    ? stored
                    : 0;
                TeardownWoundedPed(handle, null, baseMax);
            }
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

        private void ResetSurrenderLocksForPlayerDeath()
        {
            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                pair.Value.SurrenderLockedUntilMs = 0;
            }
        }

        /// <summary>
        /// Restores scaled NPC health and fully tears down wound native state when the module
        /// resets (sandbox enter/exit, player reset).
        /// </summary>
        private void ResetWoundRuntimeState()
        {
            _woundTeardownBuffer.Clear();
            foreach (int handle in _woundedAppliedHandles)
            {
                _woundTeardownBuffer.Add(handle);
            }

            for (int i = 0; i < _woundTeardownBuffer.Count; i++)
            {
                int handle = _woundTeardownBuffer[i];
                _registry.TryGetState(handle, out NpcTrackedState state);
                int baseMax = _scaledNpcBaseMaxHealth.TryGetValue(handle, out int stored)
                    ? stored
                    : (state != null ? state.BaseMaxHealth : 0);
                TeardownWoundedPed(handle, state, baseMax);
            }

            _woundedAppliedHandles.Clear();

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
            _healthScalingRequested = false;
            _lastWoundPassMs = 0;

            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                NpcTrackedState state = pair.Value;
                state.IsWounded = false;
                state.WoundedAtMs = 0;
                state.SurrenderLockedUntilMs = 0;
                state.LastDamageBone = 0;
                state.LastHealthSeen = 0;
                state.ThreatSilencedUntilMs = 0;
            }
        }
    }
}
