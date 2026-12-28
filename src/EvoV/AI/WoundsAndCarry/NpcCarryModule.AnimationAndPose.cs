using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.UI;
using GTA;
using GTA.Math;
using Control = GTA.Control;

namespace EvoV.AI
{
    public sealed partial class NpcCarryModule
    {
        private void WaitForAnimationLoad(long nowMs, Ped player, Ped body)
        {
            GetPoseAnimationSet(
                out string carrierDict,
                out string carrierClip,
                out string carriedDict,
                out string carriedClip);

            if (EnsureDict(carrierDict, carrierClip) &&
                EvoVNatives.HasAnimDictLoaded(carrierDict))
            {
                _loadTracker.MarkLoaded(carrierDict);
            }

            if (EnsureDict(carriedDict, carriedClip) &&
                EvoVNatives.HasAnimDictLoaded(carriedDict))
            {
                _loadTracker.MarkLoaded(carriedDict);
            }

            if (_loadTracker.AllLoaded)
            {
                _loadStartPending = false;
                _loadFailed = false;
                _logger?.Debug(
                    ModuleName,
                    $"Carry anim dictionaries loaded: '{carrierDict}'=loaded, '{carriedDict}'=loaded.");

                EnsureDeadBodyPlayableForCarry(body);
                ApplyAttachment(body, player);
                PlayPoseAnimations(player, body);
                return;
            }

            if (_loadTracker.HasExpired(nowMs))
            {
                _loadStartPending = false;
                _loadFailed = true;
                if (!_loadFailureLogged)
                {
                    _loadFailureLogged = true;
                    foreach (string dict in _loadTracker.GetUnloadedDicts())
                    {
                        _logger?.Warn(
                            ModuleName,
                            $"Carry anim dictionary '{dict}' did not load within {AnimLoadTimeoutMs} ms; dropping body.");
                    }
                }

                EvoVToast.Post("~r~EvoV: Body animation failed to load.", false);
                Drop(player, nowMs);
            }
        }

        private bool HasAnimLoadFailed()
        {
            return _loadFailed;
        }

        private void LogCarryAnimDiagnostics(Ped player, Ped body, long nowMs)
        {
            if (_diagLogged || !HasLoggedThresholdElapsed(nowMs))
            {
                return;
            }

            _diagLogged = true;
            GetPoseAnimationSet(
                out string carrierDict,
                out string carrierClip,
                out string carriedDict,
                out string carriedClip);

            bool carrierPlaying = EvoVNatives.IsEntityPlayingAnim(
                player.Handle,
                carrierDict,
                carrierClip,
                AnimPlayingFlag);
            bool bodyPlaying = EvoVNatives.IsEntityPlayingAnim(
                body.Handle,
                carriedDict,
                carriedClip,
                AnimPlayingFlag);

            _logger?.Debug(
                ModuleName,
                $"Carry anim diagnostic: carrier '{carrierDict}/{carrierClip}' playing={carrierPlaying}, " +
                $"body '{carriedDict}/{carriedClip}' playing={bodyPlaying}.");
        }

        private bool HasLoggedThresholdElapsed(long nowMs)
        {
            return nowMs - _lastDiagMs >= DiagLogIntervalMs;
        }

        private bool IsBlockingUiOpen()
        {
            return (_isMenuOpen != null && _isMenuOpen()) ||
                   (_isCreatorOpen != null && _isCreatorOpen());
        }

        private bool IsExternalUiBlocked()
        {
            return _isExternalUiBlocked != null && _isExternalUiBlocked();
        }

        private Ped FindBestCarryTarget(Ped player, out CarryPose bestPose)
        {
            bestPose = CarryPose.None;
            float maxDistance = ClampDistance(_config.CarryDistanceMeters);

            Ped[] nearby = World.GetNearbyPeds(player, maxDistance);
            if (nearby == null)
            {
                return null;
            }

            Ped best = null;
            float bestDistance = maxDistance + 0.001f;
            bool playerDriving = player.IsInVehicle();

            for (int i = 0; i < nearby.Length; i++)
            {
                Ped candidate = nearby[i];
                if (candidate == null || !candidate.Exists() || candidate.IsPlayer || !candidate.IsHuman)
                {
                    continue;
                }

                int handle = candidate.Handle;
                bool isDead = candidate.IsDead;
                bool isAlive = !isDead;
                bool isWounded = false;
                bool isSurrendered = false;
                bool isRestrained = false;
                bool isBeingCarried = false;
                bool isCop = false;

                if (_registry.TryGetState(handle, out NpcTrackedState state))
                {
                    isWounded = state.IsWounded;
                    isSurrendered = state.CurrentState == NpcBehaviorState.Surrendered;
                    isRestrained = state.CurrentState == NpcBehaviorState.Restrained;
                    isBeingCarried = state.IsBeingCarried;
                    isCop = state.IsCop;
                }

                CarryPose pose = NpcCarryEvaluator.ChoosePose(
                    isAlive,
                    isWounded,
                    isSurrendered,
                    isDead,
                    isCop,
                    isRestrained);
                float distance = Vector3.Distance(player.Position, candidate.Position);

                bool eligible = NpcCarryEvaluator.CanCarry(
                    pedExists: true,
                    isPlayerDriving: playerDriving,
                    alreadyCarrying: _carriedHandle != 0,
                    isBeingCarried: isBeingCarried,
                    isInVehicle: candidate.IsInVehicle(),
                    distanceMeters: distance,
                    hasValidPose: pose != CarryPose.None,
                    maxDistanceMeters: maxDistance,
                    isCop: isCop && !isDead);

                if (!eligible || distance >= bestDistance)
                {
                    continue;
                }

                best = candidate;
                bestDistance = distance;
                bestPose = pose;
            }

            return best;
        }

        private void StartCarry(
            Ped player,
            Ped target,
            CarryPose pose,
            bool? forceWasDead = null,
            bool alreadyTempResurrected = false)
        {
            if (!target.Exists() || target.IsInVehicle())
            {
                return;
            }

            long nowMs = _lastNowMs;
            int handle = target.Handle;
            EvoVNatives.ClearPedTasksImmediately(handle);
            EvoVNatives.SetEntityAsMissionEntity(handle, true, true);
            EvoVNatives.SetEntityCollision(handle, false, true);
            EvoVNatives.SetPedCanRagdoll(handle, false);

            _carriedHandle = handle;
            _carriedModelHash = target.Model.Hash;
            _pose = pose;
            _wasDeadAtPickup = forceWasDead ?? target.IsDead;
            _tempResurrected = alreadyTempResurrected;
            _registry.SetBeingCarried(handle, true);

            GetPoseAnimationSet(
                out string carrierDict,
                out string carrierClip,
                out string carriedDict,
                out string carriedClip);
            _loadTracker.Begin(nowMs, AnimLoadTimeoutMs, new[] { carrierDict, carriedDict });
            EnsureDict(carrierDict, carrierClip);
            EnsureDict(carriedDict, carriedClip);
            _loadStartPending = true;
            _loadFailed = false;
            _loadFailureLogged = false;
            _diagLogged = false;
            _lastDiagMs = nowMs;
            _carryActiveSinceMs = 0L;

            _logger?.Debug(ModuleName, $"Started {pose} carry for ped {handle}; waiting for anim dictionaries.");
        }

        private void EnsureDeadBodyPlayableForCarry(Ped body)
        {
            if (!_wasDeadAtPickup || _tempResurrected || !body.IsDead)
            {
                return;
            }

            Vector3 pos = body.Position;
            EvoVNatives.SetEntityCoordsNoOffset(body.Handle, pos.X, pos.Y, pos.Z);
            EvoVNatives.ResurrectPed(body.Handle);
            if (body.IsDead)
            {
                EvoVNatives.ReviveInjuredPed(body.Handle);
            }

            EvoVNatives.SetEntityCoordsNoOffset(body.Handle, pos.X, pos.Y, pos.Z);
            EvoVNatives.ClearPedTasksImmediately(body.Handle);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(body.Handle, true);
            body.IsInvincible = true;
            _tempResurrected = true;
        }

        private void ApplyAttachment(Ped body, Ped player)
        {
            EvoVNatives.AttachEntityToEntity(
                body.Handle,
                player.Handle,
                ShoulderAttachBoneIndex,
                ShoulderOffset,
                ShoulderRotation,
                useBasicAttachIfPed: true,
                attachOffsetIsRelative: true);

            EvoVNatives.SetEntityCollision(body.Handle, false, true);
            EvoVNatives.SetPedCanRagdoll(body.Handle, false);
            ReFireCarriedAnimation(body);
        }

        private void ReFireCarriedAnimation(Ped body)
        {
            GetPoseAnimationSet(
                out string _,
                out string _,
                out string carriedDict,
                out string carriedClip);

            if (!EvoVNatives.HasAnimDictLoaded(carriedDict) ||
                EvoVNatives.IsEntityPlayingAnim(
                    body.Handle,
                    carriedDict,
                    carriedClip,
                    NpcCarryAnimFlags.CarriedAnimFlags))
            {
                return;
            }

            body.Task.PlayAnimation(
                carriedDict,
                carriedClip,
                AnimBlendIn,
                AnimBlendOut,
                AnimDurationMs,
                (AnimationFlags)NpcCarryAnimFlags.CarriedAnimFlags,
                AnimPlaybackRate);
        }

        private void PlayPoseAnimations(Ped player, Ped body)
        {
            GetPoseAnimationSet(
                out string carrierDict,
                out string carrierClip,
                out string carriedDict,
                out string carriedClip);

            bool carrierOk = EnsureDict(carrierDict, carrierClip);
            bool carriedOk = EnsureDict(carriedDict, carriedClip);

            if (carrierOk &&
                EvoVNatives.HasAnimDictLoaded(carrierDict) &&
                !EvoVNatives.IsEntityPlayingAnim(
                    player.Handle,
                    carrierDict,
                    carrierClip,
                    AnimPlayingFlag))
            {
                player.Task.PlayAnimation(
                    carrierDict,
                    carrierClip,
                    AnimBlendIn,
                    AnimBlendOut,
                    AnimDurationMs,
                    (AnimationFlags)NpcCarryAnimFlags.CarrierAnimFlags,
                    AnimPlaybackRate);
            }

            if (carriedOk &&
                EvoVNatives.HasAnimDictLoaded(carriedDict) &&
                !EvoVNatives.IsEntityPlayingAnim(
                    body.Handle,
                    carriedDict,
                    carriedClip,
                    AnimPlayingFlag))
            {
                body.Task.PlayAnimation(
                    carriedDict,
                    carriedClip,
                    AnimBlendIn,
                    AnimBlendOut,
                    AnimDurationMs,
                    (AnimationFlags)NpcCarryAnimFlags.CarriedAnimFlags,
                    AnimPlaybackRate);
            }
        }

        private static void GetPoseAnimationSet(
            out string carrierDict,
            out string carrierClip,
            out string carriedDict,
            out string carriedClip)
        {
            carrierDict = ShoulderCarrierDict;
            carrierClip = ShoulderCarrierClip;
            carriedDict = ShoulderCarriedDict;
            carriedClip = ShoulderCarriedClip;
        }

        private bool EnsureDict(string dict, string clip)
        {
            if (string.IsNullOrEmpty(dict))
            {
                return false;
            }

            if (_dictExistence.TryGetValue(dict, out bool existsInCache))
            {
                return existsInCache;
            }

            bool exists = EvoVNatives.DoesAnimDictExist(dict);
            if (!exists)
            {
                _dictExistence[dict] = false;
                _logger?.Warn(
                    ModuleName,
                    $"Animation dictionary '{dict}' (clip '{clip}') is unavailable; carrying attach-only.");
                return false;
            }

            if (!EvoVNatives.HasAnimDictLoaded(dict))
            {
                EvoVNatives.RequestAnimDict(dict);
            }

            return true;
        }

        private void Drop(Ped player, long nowMs)
        {
            Ped body = ResolveBody();
            int carriedHandle = _carriedHandle;

            try
            {
                if (player != null && player.Exists())
                {
                    EvoVNatives.StopAnimTask(player.Handle, ShoulderCarrierDict, ShoulderCarrierClip, -4.0f);
                    EvoVNatives.ClearPedSecondaryTask(player.Handle);
                }

                if (body != null)
                {
                    EvoVNatives.StopAnimTask(body.Handle, ShoulderCarriedDict, ShoulderCarriedClip, -4.0f);
                    EvoVNatives.ClearPedSecondaryTask(body.Handle);
                    EvoVNatives.DetachEntity(body.Handle, true, false);
                    EvoVNatives.SetEntityCollision(body.Handle, true, true);
                    EvoVNatives.SetPedCanRagdoll(body.Handle, true);
                    EvoVNatives.ClearPedTasksImmediately(body.Handle);

                    if (_tempResurrected)
                    {
                        body.IsInvincible = false;
                        EvoVNatives.SetBlockingOfNonTemporaryEvents(body.Handle, false);
                        EvoVNatives.SetEntityHealth(body.Handle, 0);
                    }

                    bool isAliveRestrained = !body.IsDead &&
                        _registry.TryGetState(body.Handle, out NpcTrackedState droppedState) &&
                        droppedState.CurrentState == NpcBehaviorState.Restrained;

                    if (isAliveRestrained)
                    {
                        EvoVNatives.SetEnableHandcuffs(body.Handle, true);
                        EvoVNatives.SetBlockingOfNonTemporaryEvents(body.Handle, true);
                        EvoVNatives.TaskStandStill(body.Handle, -1);
                        if (EnsureDict(NpcRestrainSpec.NpcRestrainedAnimDict, NpcRestrainSpec.NpcRestrainedAnimClip) &&
                            EvoVNatives.HasAnimDictLoaded(NpcRestrainSpec.NpcRestrainedAnimDict))
                        {
                            EvoVNatives.TaskPlayAnim(
                                body.Handle,
                                NpcRestrainSpec.NpcRestrainedAnimDict,
                                NpcRestrainSpec.NpcRestrainedAnimClip,
                                NpcRestrainSpec.RestrainedAnimBlendIn,
                                NpcRestrainSpec.RestrainedAnimBlendOut,
                                durationMs: -1,
                                flag: NpcRestrainSpec.NpcRestrainedAnimFlag);
                        }
                    }
                    else if (!body.IsDead)
                    {
                        EvoVNatives.SetPedToRagdoll(body.Handle, 2000, 3000, 0, false, false, false);
                    }
                    else if (_registry.TryGetState(body.Handle, out NpcTrackedState deadState) &&
                             deadState.CurrentState == NpcBehaviorState.Restrained)
                    {
                        EvoVNatives.SetEnableHandcuffs(body.Handle, false);
                        _registry.ClearStateToIdle(body.Handle);
                    }

                    EvoVNatives.SetEntityAsMissionEntity(body.Handle, false, false);
                }

                if (player != null && player.Exists())
                {
                    EvoVNatives.ClearPedTasksImmediately(player.Handle);
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Carry drop failed.", ex);
            }
            finally
            {
                if (carriedHandle != 0)
                {
                    _registry.SetBeingCarried(carriedHandle, false);
                    _logger?.Debug(ModuleName, $"Dropped carried ped {carriedHandle}.");
                }

                _carriedHandle = 0;
                _carriedModelHash = 0;
                _pose = CarryPose.None;
                _wasDeadAtPickup = false;
                _tempResurrected = false;
                _postActionGraceUntilMs = nowMs + PostActionGraceMs;
                ResetLoadState();
            }
        }

        public void ForceDrop()
        {
            if (_carriedHandle == 0)
            {
                return;
            }

            Drop(Game.Player?.Character, _lastNowMs);
        }

        private void ReleaseRegistryFlag()
        {
            if (_carriedHandle != 0)
            {
                _registry.SetBeingCarried(_carriedHandle, false);
            }
        }

        private Ped ResolveBody()
        {
            if (_carriedHandle == 0)
            {
                return null;
            }

            var body = Entity.FromHandle(_carriedHandle) as Ped;
            if (body == null || !body.Exists())
            {
                return null;
            }

            if (!NpcCarryEvaluator.MatchesCarriedBody(true, _carriedModelHash, body.Model.Hash))
            {
                return null;
            }

            return body;
        }

        private static float ClampDistance(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0.5f)
            {
                return 1.8f;
            }

            return value > 5f ? 5f : value;
        }
    }
}
