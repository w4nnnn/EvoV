using System;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    /// <summary>
    /// Phase 3 body-carry module. Picks up, carries and drops a surrendered, wounded or dead
    /// NPC on the configured key using a unified fireman-style shoulder carry.
    /// </summary>
    public sealed class NpcCarryModule : IEvoVModule
    {
        private const string ModuleName = "NpcCarry";

        // Shoulder carry: attach target to the carrier root (SKEL_ROOT = 0) with relative offset
        // and basic ped attach enabled so all three rotation axes apply cleanly without inheriting
        // spine bone roll that twists the carried ped sideways.
        private const int ShoulderAttachBoneIndex = 0;
        private static readonly Vector3 ShoulderOffset = new Vector3(0.27f, 0.15f, 0.63f);
        private static readonly Vector3 ShoulderRotation = new Vector3(0.5f, 0.5f, 180f);

        // Animation dictionaries (game content, not natives). Verified by existence check at runtime.
        private const string ShoulderCarrierDict = "missfinale_c2mcs_1";
        private const string ShoulderCarrierClip = "fin_c2_mcs_1_camman";
        private const string ShoulderCarriedDict = "nm";
        private const string ShoulderCarriedClip = "firemans_carry";

        private const float AnimBlendIn = 8.0f;
        private const float AnimBlendOut = -8.0f;
        private const int AnimDurationMs = 100000;
        private const float AnimPlaybackRate = 0f;
        private const int AnimPlayingFlag = 3;
        private const int AnimLoadTimeoutMs = 2000;
        private const int DiagLogIntervalMs = 1000;

        private readonly EvoVConfig _config;
        private readonly NpcRegistry _registry;
        private readonly Func<bool> _isMenuOpen;
        private readonly Func<bool> _isCreatorOpen;
        private readonly EvoVLogger _logger;

        private readonly System.Collections.Generic.Dictionary<string, bool> _dictExistence =
            new System.Collections.Generic.Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        private int _carriedHandle;
        private int _carriedModelHash;
        private CarryPose _pose = CarryPose.None;
        private bool _wasDeadAtPickup;
        private bool _tempResurrected;
        private bool _loadStartPending;
        private bool _loadFailed;
        private bool _loadFailureLogged;
        private bool _diagLogged;
        private long _lastDiagMs;
        private readonly CarryLoadTracker _loadTracker = new CarryLoadTracker();

        public NpcCarryModule(
            EvoVConfig config,
            NpcRegistry registry,
            Func<bool> isMenuOpen,
            Func<bool> isCreatorOpen,
            EvoVLogger logger)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _isMenuOpen = isMenuOpen;
            _isCreatorOpen = isCreatorOpen;
            _logger = logger;
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public bool IsCarrying => _carriedHandle != 0 || _loadStartPending;

        public void OnSandboxEnter()
        {
            // Entering a new sandbox must never inherit a stale attach from a previous session.
            ForceDrop();
            _dictExistence.Clear();
            ResetLoadState();
        }

        private void ResetLoadState()
        {
            _loadStartPending = false;
            _loadFailed = false;
            _loadFailureLogged = false;
            _loadTracker.Reset();
        }

        public void OnSandboxExit()
        {
            ForceDrop();
        }

        /// <summary>
        /// Handles a carry-key press. Callers already filtered the key; menu guards are
        /// re-checked here so a menu opening mid-tick can never start a carry.
        /// </summary>
        public void ToggleCarry()
        {
            try
            {
                if (!_config.EnableBodyCarry)
                {
                    return;
                }

                if (IsBlockingUiOpen())
                {
                    return;
                }

                Ped player = Game.Player?.Character;
                if (player == null || !player.Exists() || player.IsDead)
                {
                    return;
                }

                if (_carriedHandle != 0 || _loadStartPending)
                {
                    // While the animation dictionaries stream, a second press would either
                    // re-trigger a half-started carry or drop nothing; ignore it instead.
                    if (_loadStartPending)
                    {
                        return;
                    }

                    Drop(player);
                    return;
                }

                Ped target = FindBestCarryTarget(player, out CarryPose pose);
                if (target == null)
                {
                    return;
                }

                StartCarry(player, target, pose);
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Carry toggle failed.", ex);
            }
        }

        public void Update(long nowMs)
        {
            if (_carriedHandle == 0)
            {
                return;
            }

            try
            {
                Ped player = Game.Player?.Character;
                bool playerExists = player != null && player.Exists();
                bool playerDead = !playerExists || player.IsDead || (Game.Player != null && Game.Player.IsDead);
                bool playerInVehicle = playerExists && player.IsInVehicle();
                bool playerRagdoll = playerExists && player.IsRagdoll;
                bool playerInWater = playerExists && (player.IsInWater || player.IsSwimming || player.IsSwimmingUnderWater);

                if (NpcCarryEvaluator.ShouldAutoDrop(
                        playerExists,
                        playerDead,
                        playerInVehicle,
                        playerRagdoll,
                        playerInWater))
                {
                    ForceDrop();
                    return;
                }

                Ped body = ResolveBody();
                if (body == null)
                {
                    // Body despawned or its handle was recycled; clear local state safely.
                    ReleaseRegistryFlag();
                    _carriedHandle = 0;
                    _carriedModelHash = 0;
                    _pose = CarryPose.None;
                    _wasDeadAtPickup = false;
                    _tempResurrected = false;
                    ResetLoadState();
                    return;
                }

                if (_loadStartPending)
                {
                    // Streaming dictionaries: wait across ticks, do not attach yet.
                    WaitForAnimationLoad(nowMs, player, body);
                    return;
                }

                if (HasAnimLoadFailed())
                {
                    // Attach-only carry leaves a stiff frozen body; drop cleanly instead.
                    Drop(player);
                    return;
                }

                if (!EvoVNatives.IsEntityAttached(body.Handle) ||
                    !EvoVNatives.IsEntityAttachedToEntity(body.Handle, player.Handle))
                {
                    ApplyAttachment(body, player);
                }

                // Reference-faithful retry: re-fire TASK_PLAY_ANIM only when
                // IS_ENTITY_PLAYING_ANIM(..., 3) reports the clip is no longer running.
                PlayPoseAnimations(player, body);
                LogCarryAnimDiagnostics(player, body, nowMs);
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Carry tick failed.", ex);
                ForceDrop();
            }
        }

        /// <summary>
        /// Waits across ticks for both dictionaries to stream. Attaches only after the pair is
        /// ready; on timeout drops cleanly instead of carrying a frozen body.
        /// </summary>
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

                GTA.UI.Notification.PostTicker("~r~EvoV: Body animation failed to load.", false);
                Drop(player);
            }
            // Still streaming: no attach yet, so the body never floats as a stiff mannequin.
        }

        private bool HasAnimLoadFailed()
        {
            return _loadFailed;
        }

        /// <summary>
        /// Logs whether both carry clips are actually playing, at most once per carry attempt.
        /// </summary>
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

        private void StartCarry(Ped player, Ped target, CarryPose pose)
        {
            if (!target.Exists() || target.IsInVehicle())
            {
                return;
            }

            long nowMs = Game.GameTime;
            int handle = target.Handle;
            EvoVNatives.ClearPedTasksImmediately(handle);
            EvoVNatives.SetEntityAsMissionEntity(handle, true, true);
            EvoVNatives.SetEntityCollision(handle, false, true);
            EvoVNatives.SetPedCanRagdoll(handle, false);

            _carriedHandle = handle;
            _carriedModelHash = target.Model.Hash;
            _pose = pose;
            _wasDeadAtPickup = target.IsDead;
            _tempResurrected = false;
            _registry.SetBeingCarried(handle, true);

            // Request both dictionaries now and wait across ticks (bounded). The attach only
            // happens once the pair is loaded, so the body never floats in a stiff pose.
            GetPoseAnimationSet(
                out string carrierDict,
                out string carrierClip,
                out string carriedDict,
                out string carriedClip);
            _loadTracker.Begin(Game.GameTime, AnimLoadTimeoutMs, new[] { carrierDict, carriedDict });
            EnsureDict(carrierDict, carrierClip);
            EnsureDict(carriedDict, carriedClip);
            _loadStartPending = true;
            _loadFailed = false;
            _loadFailureLogged = false;
            _diagLogged = false;
            _lastDiagMs = nowMs;

            _logger?.Debug(ModuleName, $"Started {pose} carry for ped {handle}; waiting for anim dictionaries.");
        }

        private void EnsureDeadBodyPlayableForCarry(Ped body)
        {
            if (!_wasDeadAtPickup || _tempResurrected || !body.IsDead)
            {
                return;
            }

            // Dead peds cannot play scripted TASK_PLAY_ANIM clips cleanly in GTA V; temporarily
            // resurrect at their current coordinates with AI/damage disabled, then restore death
            // on drop. Setting coordinates prevents RESURRECT_PED from dropping them through ground.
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

            // Re-assert kinematic-free collision state after every attach refresh.
            EvoVNatives.SetEntityCollision(body.Handle, false, true);
            EvoVNatives.SetPedCanRagdoll(body.Handle, false);

            // The attach can reset the ped's task pipeline: re-fire the carried clip once
            // immediately so the body does not go stiff for a tick or more.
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

            // Reference-faithful: re-fire only when the clip is not playing, with the same
            // blend/duration/rate for both actors.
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
                // Only a negative verdict is cached: a dictionary that does not exist at all is
                // never probed again, but a known-positive one is re-checked for load each call.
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

        private void Drop(Ped player)
        {
            Ped body = ResolveBody();
            int carriedHandle = _carriedHandle;

            try
            {
                // Reference-faithful drop: clear secondary tasks on both actors, detach with
                // collision disabled, then re-enable collision and ragdoll.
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
                        // Restore standing restrained posture immediately after dropping.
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

                    // Release the mission-entity pin so the body can be reclaimed by the world
                    // cleanup instead of persisting for the whole session. Dead bodies are not
                    // explicitly deleted: another script may still own the corpse.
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
                }

                _carriedHandle = 0;
                _carriedModelHash = 0;
                _pose = CarryPose.None;
                _wasDeadAtPickup = false;
                _tempResurrected = false;
                ResetLoadState();
            }
        }

        /// <summary>
        /// Drops any attached body immediately. Safe to call outside the scheduler tick, at
        /// module abort, sandbox exit or a profile switch.
        /// </summary>
        public void ForceDrop()
        {
            if (_carriedHandle == 0)
            {
                return;
            }

            Drop(Game.Player?.Character);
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

            // A recycled handle can resolve to a different ped; only act on the original model.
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
