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
    /// NPC on the configured key. Shoulder carry handles live NPCs; dead bodies are dragged.
    /// </summary>
    public sealed class NpcCarryModule : IEvoVModule
    {
        private const string ModuleName = "NpcCarry";

        // Shoulder carry: target attached to the carrier SKEL_Spine3 (upper chest) bone with a
        // fireman-carry pose. Offsets are re-authored for the spine attach and still need
        // in-game tuning.
        private static readonly Vector3 ShoulderOffset = new Vector3(0.27f, 0.15f, 0.25f);
        private static readonly Vector3 ShoulderRotation = new Vector3(0.5f, 0.5f, 180f);

        // Drag carry: attach the body to the carrier pelvis (SKEL_Pelvis bone tag 11816) and
        // offset it behind/below the player. Values are a derived approximation; there is no
        // in-game reference clip for this combination, so they are documented as untuned.
        private const int DragAttachBoneTag = 11816; // SKEL_Pelvis
        private const int ShoulderAttachBoneTag = 24818; // SKEL_Spine3 (0x60F2)
        private static readonly Vector3 DragOffset = new Vector3(0.0f, 0.45f, -0.55f);
        private static readonly Vector3 DragRotation = new Vector3(0f, 0f, 0f);

        // Animation dictionaries (game content, not natives). Verified by existence check at runtime.
        private const string ShoulderCarrierDict = "missfinale_c2mcs_1";
        private const string ShoulderCarrierClip = "fin_c2_mcs_1_camman";
        private const string ShoulderCarriedDict = "nm";
        private const string ShoulderCarriedClip = "firemans_carry";
        private const string DragCarrierDict = "combat@drag_ped@";
        private const string DragCarrierClip = "injured_drag_plyr";
        private const string DragCarriedDict = "combat@drag_ped@";
        private const string DragCarriedClip = "injured_drag_ped";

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

        public void OnSandboxEnter()
        {
            // Entering a new sandbox must never inherit a stale attach from a previous session.
            ForceDrop();
            _dictExistence.Clear();
            _loadTracker.Reset();
            _loadStartPending = false;
            _loadFailed = false;
            _loadFailureLogged = false;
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

        /// <summary>
        /// Public third-eye entry: carries a specific ped (third-eye [Gendong] option).
        /// A carry already in progress is dropped first so the option always resolves the
        /// targeted NPC. No-ops when carry is disabled, a menu is open, the player cannot
        /// carry, or the ped has no valid carry pose.
        /// </summary>
        public void CarryPed(int pedHandle)
        {
            try
            {
                if (!_config.EnableBodyCarry || pedHandle == 0)
                {
                    return;
                }

                if (IsBlockingUiOpen())
                {
                    return;
                }

                Ped player = Game.Player?.Character;
                if (player == null || !player.Exists() || player.IsDead || player.IsInVehicle())
                {
                    return;
                }

                Ped target = Entity.FromHandle(pedHandle) as Ped;
                if (target == null || !target.Exists() || target.IsPlayer)
                {
                    return;
                }

                if (_carriedHandle != 0 || _loadStartPending)
                {
                    if (_loadStartPending)
                    {
                        return;
                    }

                    Drop(player);
                }

                if (_registry.IsBeingCarried(pedHandle))
                {
                    return;
                }

                bool isWounded = false;
                bool isSurrendered = false;
                bool isCop = false;
                if (_registry.TryGetState(pedHandle, out NpcTrackedState state))
                {
                    isWounded = state.IsWounded;
                    isSurrendered = state.CurrentState == NpcBehaviorState.Surrendered;
                    isCop = state.IsCop;
                }

                CarryPose pose = NpcCarryEvaluator.ChoosePose(
                    !target.IsDead,
                    isWounded,
                    isSurrendered,
                    target.IsDead,
                    isCop);
                if (pose == CarryPose.None || target.IsInVehicle())
                {
                    return;
                }

                float maxDistance = ClampDistance(_config.CarryDistanceMeters);
                if (Vector3.Distance(player.Position, target.Position) > maxDistance)
                {
                    return;
                }

                StartCarry(player, target, pose);
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Third-eye carry failed.", ex);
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
                if (player == null || !player.Exists() || player.IsDead ||
                    (Game.Player != null && Game.Player.IsDead) ||
                    player.IsInVehicle())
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
                bool isBeingCarried = false;
                bool isCop = false;

                if (_registry.TryGetState(handle, out NpcTrackedState state))
                {
                    isWounded = state.IsWounded;
                    isSurrendered = state.CurrentState == NpcBehaviorState.Surrendered;
                    isBeingCarried = state.IsBeingCarried;
                    isCop = state.IsCop;
                }

                CarryPose pose = NpcCarryEvaluator.ChoosePose(isAlive, isWounded, isSurrendered, isDead, isCop);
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

        private void ApplyAttachment(Ped body, Ped player)
        {
            if (_pose == CarryPose.Drag)
            {
                int boneIndex = EvoVNatives.GetPedBoneIndex(player.Handle, DragAttachBoneTag);
                if (boneIndex < 0)
                {
                    boneIndex = 0;
                }

                EvoVNatives.AttachEntityToEntity(body.Handle, player.Handle, boneIndex, DragOffset, DragRotation);
            }
            else
            {
                // SKEL_Spine3 (24818) is the upper-chest bone; attaching to the root (0) put the
                // body at hip level behind the player. Bone index resolved from the carrier.
                int spineIndex = EvoVNatives.GetPedBoneIndex(player.Handle, ShoulderAttachBoneTag);
                if (spineIndex < 0)
                {
                    spineIndex = 0;
                }

                EvoVNatives.AttachEntityToEntity(
                    body.Handle,
                    player.Handle,
                    spineIndex,
                    ShoulderOffset,
                    ShoulderRotation);
            }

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

        private void GetPoseAnimationSet(
            out string carrierDict,
            out string carrierClip,
            out string carriedDict,
            out string carriedClip)
        {
            if (_pose == CarryPose.Drag)
            {
                carrierDict = DragCarrierDict;
                carrierClip = DragCarrierClip;
                carriedDict = DragCarriedDict;
                carriedClip = DragCarriedClip;
            }
            else
            {
                carrierDict = ShoulderCarrierDict;
                carrierClip = ShoulderCarrierClip;
                carriedDict = ShoulderCarriedDict;
                carriedClip = ShoulderCarriedClip;
            }
        }

        private bool EnsureDict(string dict, string clip)
        {
            if (string.IsNullOrEmpty(dict))
            {
                return false;
            }

            if (_dictExistence.TryGetValue(dict, out bool knownMissing))
            {
                // Only a negative verdict is cached: a dictionary that does not exist at all is
                // never probed again, but a known-positive one is re-checked for load each call.
                return !knownMissing;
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
                    EvoVNatives.ClearPedSecondaryTask(player.Handle);
                }

                if (body != null)
                {
                    EvoVNatives.ClearPedSecondaryTask(body.Handle);
                    EvoVNatives.DetachEntity(body.Handle, true, false);
                    EvoVNatives.SetEntityCollision(body.Handle, true, true);
                    EvoVNatives.SetPedCanRagdoll(body.Handle, true);
                    EvoVNatives.ClearPedTasksImmediately(body.Handle);

                    if (!body.IsDead)
                    {
                        EvoVNatives.SetPedToRagdoll(body.Handle, 2000, 3000, 0, false, false, false);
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
