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
        private bool _restrainAnimDictsRequested;
        private readonly Dictionary<int, int> _restrainedAppliedHandles = new Dictionary<int, int>(16);
        private readonly Dictionary<int, string> _restraintItemByHandle = new Dictionary<int, string>(16);

        public Func<string> TryConsumeRestraintItem { get; set; }

        public Func<string, bool> TryReturnRestraintItem { get; set; }
        private readonly Dictionary<int, long> _restrainedAnimLastMs = new Dictionary<int, long>(16);
        private readonly List<int> _restrainedTeardownBuffer = new List<int>(16);

        /// <summary>
        /// Handles a RestrainKey press: restrains the nearest surrendered/wounded NPC or
        /// releases the nearest restrained (non-carried) NPC within interaction range.
        /// </summary>
        public void ToggleRestrain()
        {
            try
            {
                if ((_isCreatorOpen != null && _isCreatorOpen()) ||
                    (_isMenuOpen != null && _isMenuOpen()))
                {
                    return;
                }

                Ped playerPed = Game.Player?.Character;
                if (playerPed == null || !playerPed.Exists() || playerPed.IsDead ||
                    (Game.Player != null && Game.Player.IsDead) ||
                    playerPed.IsInVehicle() || playerPed.IsRagdoll ||
                    playerPed.IsSwimming || playerPed.IsSwimmingUnderWater)
                {
                    return;
                }

                if (IsAnyTrackedNpcBeingCarried())
                {
                    return;
                }

                EnsureRestrainAnimDictsRequested();

                long nowMs = Game.GameTime;
                Vector3 playerPos = playerPed.Position;
                int bestHandle = 0;
                Ped bestPed = null;
                NpcTrackedState bestState = null;
                RestrainAction bestAction = RestrainAction.None;
                float bestDist = NpcRestrainSpec.RestrainInteractRangeMeters + 0.001f;

                foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
                {
                    NpcTrackedState state = pair.Value;
                    if (state == null)
                    {
                        continue;
                    }

                    var ped = Entity.FromHandle(pair.Key) as Ped;
                    if (ped == null || !ped.Exists() || ped.IsDead || ped.IsInVehicle())
                    {
                        continue;
                    }

                    float dist = Vector3.Distance(playerPos, ped.Position);
                    RestrainAction action = NpcRestrainSpec.EvaluateAction(state, dist);
                    if (action == RestrainAction.None || dist >= bestDist)
                    {
                        continue;
                    }

                    bestHandle = pair.Key;
                    bestPed = ped;
                    bestState = state;
                    bestAction = action;
                    bestDist = dist;
                }

                if (bestHandle == 0 || bestPed == null || bestState == null)
                {
                    return;
                }

                if (bestAction == RestrainAction.Restrain)
                {
                    ApplyRestraint(nowMs, playerPed, bestPed, bestState);
                }
                else if (bestAction == RestrainAction.Unrestrain)
                {
                    ReleaseRestraint(nowMs, playerPed, bestPed, bestState);
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Restrain toggle failed.", ex);
            }
        }

        /// <summary>
        /// Maintains the restrained standing handcuff pose for all live, non-carried restrained
        /// NPCs and cleans up handles that died or left the registry.
        /// </summary>
        private void UpdateRestrainedPresentation(long nowMs)
        {
            try
            {
                EnsureRestrainAnimDictsRequested();
                TeardownRestrainedPedsNoLongerTracked();

                foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
                {
                    NpcTrackedState state = pair.Value;
                    int handle = pair.Key;
                    if (state == null || state.CurrentState != NpcBehaviorState.Restrained)
                    {
                        continue;
                    }

                    if (state.IsBeingCarried)
                    {
                        _restrainedAnimLastMs.Remove(handle);
                        continue;
                    }

                    Ped ped = null;
                    if (!_pedByHandleBuffer.TryGetValue(handle, out ped) || ped == null || !ped.Exists())
                    {
                        ped = Entity.FromHandle(handle) as Ped;
                    }

                    if (ped == null || !ped.Exists() || ped.IsDead)
                    {
                        CleanupRestrainedPed(handle, state, ped);
                        continue;
                    }

                    MaintainRestrainedPose(handle, nowMs);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "Restrained presentation update failed: " + ex.Message);
            }
        }

        private void ApplyRestraint(long nowMs, Ped playerPed, Ped targetPed, NpcTrackedState state)
        {
            int handle = targetPed.Handle;
            string usedItem = null;
            if (TryConsumeRestraintItem != null)
            {
                usedItem = TryConsumeRestraintItem();
                if (string.IsNullOrEmpty(usedItem))
                {
                    Notification.PostTicker("~y~EvoV: Butuh Tali atau Handcuffs untuk mengikat NPC.", false);
                    return;
                }
            }

            // Player cuffing animation (short upper-body clip).
            if (EvoVNatives.HasAnimDictLoaded(NpcRestrainSpec.PlayerCuffAnimDict))
            {
                EvoVNatives.TaskPlayAnim(
                    playerPed.Handle,
                    NpcRestrainSpec.PlayerCuffAnimDict,
                    NpcRestrainSpec.PlayerCuffAnimClip,
                    NpcRestrainSpec.RestrainedAnimBlendIn,
                    NpcRestrainSpec.RestrainedAnimBlendOut,
                    NpcRestrainSpec.PlayerCuffAnimDurationMs,
                    NpcRestrainSpec.PlayerCuffAnimFlag);
            }

            // Transition NPC to standing restrained posture, disarmed and ignoring ambient events.
            EvoVNatives.ClearPedTasksImmediately(handle);
            EvoVNatives.SetEnableHandcuffs(handle, true);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, true);
            EvoVNatives.RemoveAllPedWeapons(handle, true);
            EvoVNatives.SetCurrentPedWeapon(handle, NpcRestrainSpec.WeaponUnarmedHash, true);
            EvoVNatives.TaskStandStill(handle, -1);

            if (EvoVNatives.HasAnimDictLoaded(NpcRestrainSpec.NpcRestrainedAnimDict))
            {
                EvoVNatives.TaskPlayAnim(
                    handle,
                    NpcRestrainSpec.NpcRestrainedAnimDict,
                    NpcRestrainSpec.NpcRestrainedAnimClip,
                    NpcRestrainSpec.RestrainedAnimBlendIn,
                    NpcRestrainSpec.RestrainedAnimBlendOut,
                    durationMs: -1,
                    flag: NpcRestrainSpec.NpcRestrainedAnimFlag);
                _restrainedAnimLastMs[handle] = nowMs;
            }
            else
            {
                _restrainedAnimLastMs.Remove(handle);
            }

            _surrenderKneelLastMs.Remove(handle);
            _postSurrenderFleeAtMs.Remove(handle);
            _restrainedAppliedHandles[handle] = targetPed.Model.Hash;
            if (!string.IsNullOrEmpty(usedItem))
            {
                _restraintItemByHandle[handle] = usedItem;
            }

            _registry.RequestStateTransition(
                handle,
                NpcBehaviorState.Restrained,
                nowMs,
                durationMs: 0,
                forceOverride: true);
            _registry.MarkTaskDispatched(handle, nowMs);

            string itemLabel = NpcRestrainSpec.FormatRestraintItemLabel(usedItem);
            Notification.PostTicker($"~g~EvoV: NPC diikat dengan {itemLabel}.", false);
        }

        private void ReleaseRestraint(long nowMs, Ped playerPed, Ped targetPed, NpcTrackedState state)
        {
            int handle = targetPed.Handle;

            if (EvoVNatives.HasAnimDictLoaded(NpcRestrainSpec.PlayerUncuffAnimDict))
            {
                EvoVNatives.TaskPlayAnim(
                    playerPed.Handle,
                    NpcRestrainSpec.PlayerUncuffAnimDict,
                    NpcRestrainSpec.PlayerUncuffAnimClip,
                    NpcRestrainSpec.RestrainedAnimBlendIn,
                    NpcRestrainSpec.RestrainedAnimBlendOut,
                    NpcRestrainSpec.PlayerUncuffAnimDurationMs,
                    NpcRestrainSpec.PlayerUncuffAnimFlag);
            }

            EvoVNatives.SetEnableHandcuffs(handle, false);
            EvoVNatives.StopAnimTask(
                handle,
                NpcRestrainSpec.NpcRestrainedAnimDict,
                NpcRestrainSpec.NpcRestrainedAnimClip,
                -4.0f);
            EvoVNatives.ClearPedSecondaryTask(handle);
            EvoVNatives.ClearPedTasks(handle);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, false);

            _restrainedAppliedHandles.Remove(handle);
            _restrainedAnimLastMs.Remove(handle);
            _restraintItemByHandle.TryGetValue(handle, out string returnedItem);
            _restraintItemByHandle.Remove(handle);

            _registry.ReleaseRestraint(
                handle,
                NpcBehaviorState.Fleeing,
                nowMs,
                ThreatFleeDurationMs);
            EvoVNatives.TaskSmartFleePed(handle, playerPed.Handle, 150f, -1);
            _registry.MarkTaskDispatched(handle, nowMs);

            if (!string.IsNullOrEmpty(returnedItem) && TryReturnRestraintItem != null)
            {
                string itemLabel = NpcRestrainSpec.FormatRestraintItemLabel(returnedItem);
                if (TryReturnRestraintItem(returnedItem))
                {
                    Notification.PostTicker($"~y~EvoV: Ikatan dilepas ({itemLabel} kembali ke tas).", false);
                }
                else
                {
                    Notification.PostTicker($"~y~EvoV: Ikatan dilepas, tapi tas penuh ({itemLabel} tidak muat).", false);
                }
            }
            else
            {
                Notification.PostTicker("~y~EvoV: Ikatan NPC dilepas.", false);
            }
        }

        private void MaintainRestrainedPose(int handle, long nowMs)
        {
            if (!EvoVNatives.HasAnimDictLoaded(NpcRestrainSpec.NpcRestrainedAnimDict))
            {
                return;
            }

            bool isPlaying = EvoVNatives.IsEntityPlayingAnim(
                handle,
                NpcRestrainSpec.NpcRestrainedAnimDict,
                NpcRestrainSpec.NpcRestrainedAnimClip,
                3);
            long lastMs = _restrainedAnimLastMs.TryGetValue(handle, out long stored) ? stored : 0L;
            if (!NpcWoundEvaluator.ShouldRefireSurrenderAnim(
                    isPlaying,
                    lastMs,
                    nowMs,
                    NpcRestrainSpec.RestrainedWatchdogMs))
            {
                return;
            }

            EvoVNatives.SetEnableHandcuffs(handle, true);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, true);
            EvoVNatives.TaskStandStill(handle, -1);
            EvoVNatives.TaskPlayAnim(
                handle,
                NpcRestrainSpec.NpcRestrainedAnimDict,
                NpcRestrainSpec.NpcRestrainedAnimClip,
                NpcRestrainSpec.RestrainedAnimBlendIn,
                NpcRestrainSpec.RestrainedAnimBlendOut,
                durationMs: -1,
                flag: NpcRestrainSpec.NpcRestrainedAnimFlag);
            _restrainedAnimLastMs[handle] = nowMs;
        }

        private void CleanupRestrainedPed(int handle, NpcTrackedState state, Ped ped)
        {
            int expectedModelHash = 0;
            _restrainedAppliedHandles.TryGetValue(handle, out expectedModelHash);
            _restrainedAppliedHandles.Remove(handle);
            _restrainedAnimLastMs.Remove(handle);
            _restraintItemByHandle.Remove(handle);

            if (ped != null && ped.Exists() &&
                (expectedModelHash == 0 || ped.Model.Hash == expectedModelHash))
            {
                try
                {
                    EvoVNatives.SetEnableHandcuffs(handle, false);
                    EvoVNatives.StopAnimTask(
                        handle,
                        NpcRestrainSpec.NpcRestrainedAnimDict,
                        NpcRestrainSpec.NpcRestrainedAnimClip,
                        -4.0f);
                    EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, false);
                }
                catch (Exception ex)
                {
                    _logger?.Debug(ModuleName, "Restrained ped cleanup failed: " + ex.Message);
                }
            }

            if (state != null && state.CurrentState == NpcBehaviorState.Restrained)
            {
                _registry.ClearStateToIdle(handle);
            }
        }

        private void TeardownRestrainedPedsNoLongerTracked()
        {
            if (_restrainedAppliedHandles.Count == 0)
            {
                return;
            }

            _restrainedTeardownBuffer.Clear();
            foreach (int handle in _restrainedAppliedHandles.Keys)
            {
                if (!_registry.TryGetState(handle, out NpcTrackedState st) ||
                    st.CurrentState != NpcBehaviorState.Restrained)
                {
                    _restrainedTeardownBuffer.Add(handle);
                }
            }

            for (int i = 0; i < _restrainedTeardownBuffer.Count; i++)
            {
                int handle = _restrainedTeardownBuffer[i];
                var ped = handle != 0 ? Entity.FromHandle(handle) as Ped : null;
                CleanupRestrainedPed(handle, null, ped);
            }
        }

        private bool IsAnyTrackedNpcBeingCarried()
        {
            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                if (pair.Value != null && pair.Value.IsBeingCarried)
                {
                    return true;
                }
            }

            return false;
        }

        private void EnsureRestrainAnimDictsRequested()
        {
            if (_restrainAnimDictsRequested)
            {
                return;
            }

            _restrainAnimDictsRequested = true;
            if (EvoVNatives.DoesAnimDictExist(NpcRestrainSpec.PlayerCuffAnimDict))
            {
                EvoVNatives.RequestAnimDict(NpcRestrainSpec.PlayerCuffAnimDict);
            }

            if (EvoVNatives.DoesAnimDictExist(NpcRestrainSpec.NpcRestrainedAnimDict))
            {
                EvoVNatives.RequestAnimDict(NpcRestrainSpec.NpcRestrainedAnimDict);
            }
        }

        private void ResetRestrainedPresentation()
        {
            _restrainedTeardownBuffer.Clear();
            foreach (int handle in _restrainedAppliedHandles.Keys)
            {
                _restrainedTeardownBuffer.Add(handle);
            }

            for (int i = 0; i < _restrainedTeardownBuffer.Count; i++)
            {
                int handle = _restrainedTeardownBuffer[i];
                var ped = handle != 0 ? Entity.FromHandle(handle) as Ped : null;
                _registry.TryGetState(handle, out NpcTrackedState state);
                CleanupRestrainedPed(handle, state, ped);
            }

            _restrainedAppliedHandles.Clear();
            _restrainedAnimLastMs.Clear();
            _restraintItemByHandle.Clear();
            _restrainedTeardownBuffer.Clear();
            _restrainAnimDictsRequested = false;
        }

        public bool IsPedProtectedInSafehouse(int handle)
        {
            if (handle == 0)
            {
                return false;
            }

            if (_registry.IsBeingCarried(handle) || _restrainedAppliedHandles.ContainsKey(handle))
            {
                return true;
            }

            return _registry.TryGetState(handle, out NpcTrackedState state) &&
                   state.CurrentState == NpcBehaviorState.Restrained;
        }
    }
}
