using System;
using System.Collections.Generic;
using EvoV.GameBridge;
using GTA;

namespace EvoV.AI
{
    public sealed partial class NpcBrainModule
    {
        private bool _surrenderAnimDictRequested;
        private bool _playerRobberyAnimDictRequested;
        private readonly Dictionary<int, long> _surrenderKneelLastMs = new Dictionary<int, long>(16);
        private readonly Dictionary<int, long> _postSurrenderFleeAtMs = new Dictionary<int, long>(16);
        private readonly List<int> _postSurrenderFleeDoneBuffer = new List<int>(16);

        /// <summary>
        /// Keeps the surrender presentation alive: re-fires the kneel anim while the lock is
        /// active, plays the get-up anim once when the lock releases, and transitions the NPC
        /// into Fleeing once the get-up finishes so they do not freeze in place.
        /// </summary>
        private void UpdateSurrenderPresentation(long nowMs)
        {
            try
            {
                EnsureSurrenderAnimDictRequested();

                foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
                {
                    NpcTrackedState state = pair.Value;
                    int handle = pair.Key;

                    if (state.IsBeingCarried || state.IsPlayerCompanion || state.CurrentState == NpcBehaviorState.Restrained)
                    {
                        _surrenderKneelLastMs.Remove(handle);
                        _postSurrenderFleeAtMs.Remove(handle);
                        continue;
                    }

                    if (!_pedByHandleBuffer.TryGetValue(handle, out Ped ped) ||
                        ped == null || !ped.Exists())
                    {
                        _surrenderKneelLastMs.Remove(handle);
                        _postSurrenderFleeAtMs.Remove(handle);
                        continue;
                    }

                    if (ped.IsDead)
                    {
                        _surrenderKneelLastMs.Remove(handle);
                        _postSurrenderFleeAtMs.Remove(handle);
                        continue;
                    }

                    bool locked = state.CurrentState == NpcBehaviorState.Surrendered &&
                                  state.IsSurrenderLocked(nowMs);
                    if (locked)
                    {
                        _postSurrenderFleeAtMs.Remove(handle);
                        TryPlaySurrenderKneel(handle, nowMs, ped);
                    }
                    else if (_surrenderKneelLastMs.ContainsKey(handle))
                    {
                        // Play the get-up anim when surrender ends naturally (Idle or
                        // unlocked Surrendered), then flee once the get-up completes.
                        // Never overwrite an already active Fleeing/Combat/Reporting task.
                        if (state.CurrentState == NpcBehaviorState.Idle ||
                            state.CurrentState == NpcBehaviorState.Surrendered)
                        {
                            TryPlaySurrenderGetup(handle, ped);
                            _postSurrenderFleeAtMs[handle] = nowMs + NpcSurrenderAnimSpec.SurrenderGetupDurationMs;
                        }

                        _surrenderKneelLastMs.Remove(handle);
                    }
                }

                if (_postSurrenderFleeAtMs.Count > 0)
                {
                    _postSurrenderFleeDoneBuffer.Clear();
                    foreach (KeyValuePair<int, long> pair in _postSurrenderFleeAtMs)
                    {
                        int handle = pair.Key;
                        if (!_registry.TryGetState(handle, out NpcTrackedState state) ||
                            state.IsBeingCarried ||
                            state.IsPlayerCompanion ||
                            state.IsDeadOrInjured ||
                            state.IsSurrenderLocked(nowMs) ||
                            state.CurrentState == NpcBehaviorState.Fleeing ||
                            state.CurrentState == NpcBehaviorState.Combat ||
                            state.CurrentState == NpcBehaviorState.ReportingCrime ||
                            state.CurrentState == NpcBehaviorState.Restrained ||
                            !_pedByHandleBuffer.TryGetValue(handle, out Ped ped) ||
                            ped == null || !ped.Exists() || ped.IsDead)
                        {
                            _postSurrenderFleeDoneBuffer.Add(handle);
                            continue;
                        }

                        if (nowMs >= pair.Value)
                        {
                            _registry.RequestStateTransition(
                                handle,
                                NpcBehaviorState.Fleeing,
                                nowMs,
                                ThreatFleeDurationMs,
                                forceOverride: true);
                            _postSurrenderFleeDoneBuffer.Add(handle);
                        }
                    }

                    for (int i = 0; i < _postSurrenderFleeDoneBuffer.Count; i++)
                    {
                        _postSurrenderFleeAtMs.Remove(_postSurrenderFleeDoneBuffer[i]);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "Surrender presentation update failed: " + ex.Message);
            }
        }

        private void EnsureSurrenderAnimDictRequested()
        {
            if (_surrenderAnimDictRequested)
            {
                return;
            }

            _surrenderAnimDictRequested = true;
            if (EvoVNatives.DoesAnimDictExist(NpcSurrenderAnimSpec.SurrenderAnimDict))
            {
                EvoVNatives.RequestAnimDict(NpcSurrenderAnimSpec.SurrenderAnimDict);
            }
        }

        private bool TryPlaySurrenderKneel(int handle, long nowMs, Ped ped)
        {
            if (!EvoVNatives.HasAnimDictLoaded(NpcSurrenderAnimSpec.SurrenderAnimDict))
            {
                return false;
            }

            bool isPlaying = EvoVNatives.IsEntityPlayingAnim(
                handle,
                NpcSurrenderAnimSpec.SurrenderAnimDict,
                NpcSurrenderAnimSpec.SurrenderKneelAnim,
                NpcSurrenderAnimSpec.SurrenderKneelAnimFlag);
            long lastMs = _surrenderKneelLastMs.TryGetValue(handle, out long stored)
                ? stored
                : 0L;
            if (!NpcWoundEvaluator.ShouldRefireSurrenderAnim(
                    isPlaying,
                    lastMs,
                    nowMs,
                    NpcSurrenderAnimSpec.SurrenderKneelWatchdogMs))
            {
                return true;
            }

            EvoVNatives.TaskPlayAnim(
                handle,
                NpcSurrenderAnimSpec.SurrenderAnimDict,
                NpcSurrenderAnimSpec.SurrenderKneelAnim,
                NpcSurrenderAnimSpec.SurrenderAnimBlend,
                NpcSurrenderAnimSpec.SurrenderKneelBlendOut,
                durationMs: -1,
                flag: NpcSurrenderAnimSpec.SurrenderKneelAnimFlag);
            _surrenderKneelLastMs[handle] = nowMs;
            return true;
        }

        private void TryPlaySurrenderGetup(int handle, Ped ped)
        {
            if (!EvoVNatives.HasAnimDictLoaded(NpcSurrenderAnimSpec.SurrenderAnimDict))
            {
                return;
            }

            bool isPlaying = EvoVNatives.IsEntityPlayingAnim(
                handle,
                NpcSurrenderAnimSpec.SurrenderAnimDict,
                NpcSurrenderAnimSpec.SurrenderGetupAnim,
                NpcSurrenderAnimSpec.SurrenderGetupAnimFlag);
            if (isPlaying)
            {
                return;
            }

            EvoVNatives.TaskPlayAnim(
                handle,
                NpcSurrenderAnimSpec.SurrenderAnimDict,
                NpcSurrenderAnimSpec.SurrenderGetupAnim,
                NpcSurrenderAnimSpec.SurrenderAnimBlend,
                NpcSurrenderAnimSpec.SurrenderGetupBlendOut,
                NpcSurrenderAnimSpec.SurrenderGetupDurationMs,
                NpcSurrenderAnimSpec.SurrenderGetupAnimFlag);
        }

        /// <summary>
        /// Plays the short player cash-grab animation with an upper-body flag so movement is
        /// not locked (intentional deviation from the full-body xt-robnpcs lock).
        /// </summary>
        private void PlayPlayerRobberyAnim(Ped playerPed)
        {
            if (playerPed == null || !playerPed.Exists())
            {
                return;
            }

            if (!_playerRobberyAnimDictRequested)
            {
                _playerRobberyAnimDictRequested = true;
                if (EvoVNatives.DoesAnimDictExist(NpcSurrenderAnimSpec.SurrenderAnimDict))
                {
                    EvoVNatives.RequestAnimDict(NpcSurrenderAnimSpec.SurrenderAnimDict);
                }
            }

            if (!EvoVNatives.HasAnimDictLoaded(NpcSurrenderAnimSpec.SurrenderAnimDict))
            {
                return;
            }

            EvoVNatives.TaskPlayAnim(
                playerPed.Handle,
                NpcSurrenderAnimSpec.SurrenderAnimDict,
                NpcSurrenderAnimSpec.PlayerRobberyAnim,
                NpcSurrenderAnimSpec.SurrenderAnimBlend,
                NpcSurrenderAnimSpec.SurrenderAnimBlend,
                NpcSurrenderAnimSpec.PlayerRobberyAnimDurationMs,
                NpcSurrenderAnimSpec.PlayerRobberyAnimFlag);
        }

        private void ResetSurrenderPresentation()
        {
            _surrenderKneelLastMs.Clear();
            _postSurrenderFleeAtMs.Clear();
            _postSurrenderFleeDoneBuffer.Clear();
            _surrenderAnimDictRequested = false;
            _playerRobberyAnimDictRequested = false;
        }
    }
}
