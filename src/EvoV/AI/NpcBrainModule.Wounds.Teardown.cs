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
            int expectedModelHash = 0;
            _woundedAppliedHandles.TryGetValue(handle, out expectedModelHash);
            _woundedAppliedHandles.Remove(handle);

            var ped = handle != 0 ? Entity.FromHandle(handle) as Ped : null;
            bool exists = ped != null && ped.Exists();
            int currentModelHash = exists ? ped.Model.Hash : 0;

            if (!NpcWoundEvaluator.MatchesWoundedPed(exists, expectedModelHash, currentModelHash))
            {
                _scaledNpcBaseMaxHealth.Remove(handle);
                if (!exists)
                {
                    // The ped despawned; clear stale model flags but never touch a recycled handle.
                    ClearWoundFlags(state);
                }

                return;
            }

            ClearWoundFlags(state);

            try
            {
                EvoVNatives.ResetPedMovementClipset(handle, 0f);
                EvoVNatives.SetPedMoveRateOverride(handle, 1f);
                EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, false);
                EvoVNatives.SetPedSuffersCriticalHits(handle, true);
                EvoVNatives.SetPedDiesWhenInjured(handle, true);

                if (baseMaxHealth < 1 && _scaledNpcBaseMaxHealth.TryGetValue(handle, out int storedBase))
                {
                    baseMaxHealth = storedBase;
                }

                RestoreMaxHealth(handle, baseMaxHealth);

                if (!ped.IsDead && ped.Health < 1)
                {
                    EvoVNatives.SetEntityHealth(handle, 1);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "NPC wound teardown failed: " + ex.Message);
            }
        }

        private void ClearWoundFlags(NpcTrackedState state)
        {
            if (state == null)
            {
                return;
            }

            state.IsWounded = false;
            state.WoundedAtMs = 0;
            state.SurrenderLockedUntilMs = 0;
            state.LastHealthSeen = 0;
            state.LastDamageBone = 0;
            if (state.CurrentState == NpcBehaviorState.Fleeing)
            {
                _registry.ClearStateToIdle(state.PedHandle);
            }
        }

        private void TeardownWoundedPedsNoLongerTracked()
        {
            if (_woundedAppliedHandles.Count == 0)
            {
                return;
            }

            _woundTeardownBuffer.Clear();
            foreach (int handle in _woundedAppliedHandles.Keys)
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
            foreach (int handle in _woundedAppliedHandles.Keys)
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
