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

        /// <summary>
        /// Keeps the surrender presentation alive: re-fires the kneel anim while the lock is
        /// active and plays the get-up anim exactly once when the lock releases.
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

                    if (state.IsBeingCarried)
                    {
                        continue;
                    }

                    if (!_pedByHandleBuffer.TryGetValue(handle, out Ped ped) ||
                        ped == null || !ped.Exists())
                    {
                        _surrenderKneelLastMs.Remove(handle);
                        continue;
                    }

                    if (ped.IsDead)
                    {
                        _surrenderKneelLastMs.Remove(handle);
                        continue;
                    }

                    bool locked = state.CurrentState == NpcBehaviorState.Surrendered &&
                                  state.IsSurrenderLocked(nowMs);
                    if (locked)
                    {
                        TryPlaySurrenderKneel(handle, nowMs, ped);
                    }
                    else if (_surrenderKneelLastMs.ContainsKey(handle))
                    {
                        TryPlaySurrenderGetup(handle, ped);
                        _surrenderKneelLastMs.Remove(handle);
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
            _surrenderAnimDictRequested = false;
            _playerRobberyAnimDictRequested = false;
        }
    }
}
