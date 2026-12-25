using System;
using System.Collections.Generic;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.UI;
using GTA;
using GTA.Math;
using Control = GTA.Control;

namespace EvoV.AI
{
    /// <summary>
    /// Phase 3 body-carry module. Picks up, carries, and places surrendered, wounded, or dead
    /// NPCs via a unified world-anchored [E] contextual menu (Drop / Put in Trunk / Put in
    /// Passenger Seat / Open-Close Trunk), plus [X] quick drop and standalone trunk access.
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

        // Trunk stow pose offset relative to vehicle root / boot cavity
        private const int TrunkDoorIndex = 5;
        private static readonly Vector3 TrunkStowRotation = new Vector3(90f, 0f, 90f);
        private const float VehicleScanRadiusMeters = 7.5f;
        private const long PostActionGraceMs = 450L;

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

        private sealed class TrunkStoredBody
        {
            public int VehicleHandle;
            public int PedHandle;
            public int PedModelHash;
            public bool WasDead;
            public bool TempResurrected;
            public Vector3 LocalOffset;
        }

        private sealed class PendingDoorClose
        {
            public int VehicleHandle;
            public int DoorIndex;
            public long CloseAtMs;
        }

        private readonly EvoVConfig _config;
        private readonly NpcRegistry _registry;
        private readonly Func<bool> _isMenuOpen;
        private readonly Func<bool> _isCreatorOpen;
        private readonly Func<bool> _isExternalUiBlocked;
        private readonly EvoVLogger _logger;
        private readonly NpcCarryMenuUi _carryMenuUi = new NpcCarryMenuUi();

        private readonly Dictionary<string, bool> _dictExistence =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, TrunkStoredBody> _trunkBodiesByVehicle =
            new Dictionary<int, TrunkStoredBody>();
        private readonly List<int> _pruneVehBuffer = new List<int>(4);
        private readonly List<PendingDoorClose> _pendingDoorCloses = new List<PendingDoorClose>(4);

        private int _carriedHandle;
        private int _carriedModelHash;
        private CarryPose _pose = CarryPose.None;
        private bool _wasDeadAtPickup;
        private bool _tempResurrected;
        private bool _loadStartPending;
        private bool _loadFailed;
        private bool _loadFailureLogged;
        private bool _diagLogged;
        private long _lastNowMs;
        private long _lastDiagMs;
        private long _carryActiveSinceMs;
        private long _postActionGraceUntilMs;
        private bool _wasDropXDown;
        private bool _wasOpenEDown;
        private readonly CarryLoadTracker _loadTracker = new CarryLoadTracker();

        private const long TrunkProbeIntervalMs = 200L;

        // Contextual vehicle menu state
        private bool _menuOpenedForTrunkOnly;
        private int _menuTargetVehicleHandle;
        private VehicleSeat _menuTargetPassengerSeat = VehicleSeat.None;
        private Vector3 _menuAnchorWorldPos;
        private bool _hasNearbyTrunkPrompt;
        private long _lastTrunkProbeMs;
        private int _cachedTrunkVehHandle;
        private Vector3 _cachedTrunkAnchorPos;

        public NpcCarryModule(
            EvoVConfig config,
            NpcRegistry registry,
            Func<bool> isMenuOpen,
            Func<bool> isCreatorOpen,
            EvoVLogger logger,
            Func<bool> isExternalUiBlocked = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _isMenuOpen = isMenuOpen;
            _isCreatorOpen = isCreatorOpen;
            _isExternalUiBlocked = isExternalUiBlocked;
            _logger = logger;
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public bool IsCarrying => _carriedHandle != 0 || _loadStartPending;

        public bool IsMenuOpen => _carryMenuUi.IsOpen;

        public void CloseMenuFromKeybind()
        {
            _carryMenuUi.Close();
        }

        public bool HasActivePrompt => IsCarrying || _carryMenuUi.IsOpen || _hasNearbyTrunkPrompt;

        public bool IsPostActionGraceActive => _lastNowMs < _postActionGraceUntilMs;

        public bool IsPedStoredInTrunk(int pedHandle)
        {
            if (pedHandle == 0 || _trunkBodiesByVehicle.Count == 0)
            {
                return false;
            }

            foreach (KeyValuePair<int, TrunkStoredBody> kv in _trunkBodiesByVehicle)
            {
                if (kv.Value.PedHandle == pedHandle)
                {
                    return true;
                }
            }

            return false;
        }

        public void OnSandboxEnter()
        {
            ForceDrop();
            ClearAllTrunkBodies();
            _carryMenuUi.Close();
            _pendingDoorCloses.Clear();
            _dictExistence.Clear();
            _hasNearbyTrunkPrompt = false;
            _lastTrunkProbeMs = 0L;
            _cachedTrunkVehHandle = 0;
            _postActionGraceUntilMs = 0L;
            ResetLoadState();
        }

        private void ResetLoadState()
        {
            _loadStartPending = false;
            _loadFailed = false;
            _loadFailureLogged = false;
            _carryActiveSinceMs = 0L;
            _loadTracker.Reset();
        }

        public void OnSandboxExit()
        {
            ForceDrop();
            ClearAllTrunkBodies();
            _carryMenuUi.Close();
            _pendingDoorCloses.Clear();
            _hasNearbyTrunkPrompt = false;
            _lastTrunkProbeMs = 0L;
            _cachedTrunkVehHandle = 0;
        }

        /// <summary>
        /// Handles a carry request (typically triggered from the unified NPC [E] menu).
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
                    if (_loadStartPending)
                    {
                        return;
                    }

                    Drop(player, _lastNowMs);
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
            _lastNowMs = nowMs;
            _hasNearbyTrunkPrompt = false;

            try
            {
                TickPendingDoorCloses(nowMs);
                MaintainTrunkBodies();

                Ped player = Game.Player?.Character;
                bool playerExists = player != null && player.Exists();
                bool playerDead = !playerExists || player.IsDead || (Game.Player != null && Game.Player.IsDead);
                bool playerInVehicle = playerExists && player.IsInVehicle();
                bool playerRagdoll = playerExists && player.IsRagdoll;
                bool playerInWater = playerExists && (player.IsInWater || player.IsSwimming || player.IsSwimmingUnderWater);

                if (_carriedHandle == 0)
                {
                    UpdateStandaloneTrunkInteraction(player, playerExists, playerDead, playerInVehicle, playerRagdoll, playerInWater, nowMs);
                    return;
                }

                if (NpcCarryEvaluator.ShouldAutoDrop(
                        playerExists,
                        playerDead,
                        playerInVehicle,
                        playerRagdoll,
                        playerInWater))
                {
                    _carryMenuUi.Close();
                    ForceDrop();
                    return;
                }

                Ped body = ResolveBody();
                if (body == null)
                {
                    _carryMenuUi.Close();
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
                    WaitForAnimationLoad(nowMs, player, body);
                    return;
                }

                if (HasAnimLoadFailed())
                {
                    _carryMenuUi.Close();
                    Drop(player, nowMs);
                    return;
                }

                if (!EvoVNatives.IsEntityAttached(body.Handle) ||
                    !EvoVNatives.IsEntityAttachedToEntity(body.Handle, player.Handle))
                {
                    ApplyAttachment(body, player);
                }

                PlayPoseAnimations(player, body);
                LogCarryAnimDiagnostics(player, body, nowMs);

                if (IsBlockingUiOpen())
                {
                    if (_carryMenuUi.IsOpen)
                    {
                        _carryMenuUi.Close();
                    }

                    return;
                }

                if (_carryActiveSinceMs <= 0L)
                {
                    _carryActiveSinceMs = nowMs;
                    _wasDropXDown = Game.IsKeyPressed(Keys.X);
                    _wasOpenEDown = Game.IsKeyPressed(Keys.E);
                }

                // Quick drop with [X] anytime while carrying (even if menu is open)
                bool dropXDown = Game.IsKeyPressed(Keys.X);
                bool canAcceptAction = (nowMs - _carryActiveSinceMs) >= 350L;
                if (canAcceptAction && dropXDown && !_wasDropXDown)
                {
                    _wasDropXDown = true;
                    _carryMenuUi.Close();
                    Drop(player, nowMs);
                    return;
                }

                _wasDropXDown = dropXDown;

                // Evaluate closest vehicle access point strictly within 1.2m
                Vehicle nearbyVeh = FindNearbyVehicleAccess(
                    player,
                    out CarryVehicleTargetKind closestTarget,
                    out VehicleSeat freePassengerSeat,
                    out Vector3 vehicleAnchorPos);

                bool trunkIsOpen = nearbyVeh != null && IsTrunkOpen(nearbyVeh.Handle);
                bool trunkHasBody = nearbyVeh != null && _trunkBodiesByVehicle.ContainsKey(nearbyVeh.Handle);

                if (_carryMenuUi.IsOpen && !_menuOpenedForTrunkOnly)
                {
                    // Keep the vehicle target that was active when opening if the player hasn't walked away (> 2.2m)
                    Vehicle effectiveVeh = nearbyVeh;
                    VehicleSeat effectiveSeat = freePassengerSeat;
                    if (effectiveVeh == null && _menuTargetVehicleHandle != 0)
                    {
                        var lockedVeh = Entity.FromHandle(_menuTargetVehicleHandle) as Vehicle;
                        if (lockedVeh != null && lockedVeh.Exists() && !lockedVeh.IsDead &&
                            Vector3.Distance(player.Position, lockedVeh.Position) <= 5.0f)
                        {
                            effectiveVeh = lockedVeh;
                            effectiveSeat = _menuTargetPassengerSeat;
                        }
                    }

                    if (nearbyVeh != null && closestTarget != CarryVehicleTargetKind.None)
                    {
                        CarryActionOption[] liveOptions = NpcCarryEvaluator.BuildCarryMenuOptions(
                            closestTarget,
                            trunkIsOpen,
                            trunkHasBody);
                        if (liveOptions.Length <= 1)
                        {
                            _carryMenuUi.Close();
                            return;
                        }

                        string badge = FormatVehicleLabel(nearbyVeh);
                        _menuTargetVehicleHandle = nearbyVeh.Handle;
                        _menuTargetPassengerSeat = freePassengerSeat;
                        _menuAnchorWorldPos = vehicleAnchorPos;
                        _carryMenuUi.UpdateOptions("TUBUH", badge, liveOptions);
                    }
                    else if (effectiveVeh == null)
                    {
                        _carryMenuUi.Close();
                        return;
                    }

                    _carryMenuUi.UpdateAndDraw(_menuAnchorWorldPos, nowMs, out CarryActionType chosen, out bool cancelled);
                    _wasOpenEDown = Game.IsKeyPressed(Keys.E);

                    if (cancelled)
                    {
                        _postActionGraceUntilMs = nowMs + 220L;
                        return;
                    }

                    if (chosen != CarryActionType.None)
                    {
                        ExecuteCarryAction(chosen, player, body, effectiveVeh, effectiveSeat, nowMs);
                    }

                    return;
                }

                // Single contextual [E] prompt while carrying (1 option -> direct execute, 2+ -> 3D menu)
                CarryActionOption[] availableOptions = NpcCarryEvaluator.BuildCarryMenuOptions(
                    closestTarget,
                    trunkIsOpen,
                    trunkHasBody);

                string promptTitle;
                WorldPromptTone tone;
                Vector3 promptPos;

                if (availableOptions.Length == 1)
                {
                    promptTitle = availableOptions[0].Title;
                    tone = availableOptions[0].IsWarning ? WorldPromptTone.Warning : WorldPromptTone.Primary;
                    promptPos = player.Position + new Vector3(0f, 0f, 1.05f);
                }
                else if (closestTarget == CarryVehicleTargetKind.Trunk && nearbyVeh != null)
                {
                    promptTitle = "Bagasi";
                    tone = trunkHasBody ? WorldPromptTone.Warning : WorldPromptTone.Primary;
                    promptPos = vehicleAnchorPos;
                }
                else if (closestTarget == CarryVehicleTargetKind.PassengerSeat && nearbyVeh != null)
                {
                    promptTitle = "Kursi";
                    tone = WorldPromptTone.Primary;
                    promptPos = vehicleAnchorPos;
                }
                else
                {
                    promptTitle = "Tubuh";
                    tone = WorldPromptTone.Warning;
                    promptPos = player.Position + new Vector3(0f, 0f, 1.05f);
                }

                WorldPromptUi.TryDrawAtWorldPos(
                    promptPos,
                    "E",
                    promptTitle,
                    string.Empty,
                    tone);

                EvoVNatives.DisableControlAction(0, (int)Control.Context, true);
                bool openENow = Game.IsKeyPressed(Keys.E);
                bool openETriggered = (openENow && !_wasOpenEDown) ||
                                      EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Context);
                _wasOpenEDown = openENow;

                if (canAcceptAction && openETriggered && availableOptions.Length > 0)
                {
                    if (availableOptions.Length == 1)
                    {
                        ExecuteCarryAction(availableOptions[0].Action, player, body, nearbyVeh, freePassengerSeat, nowMs);
                        _logger?.Debug(ModuleName, $"Direct-executed single carry option ({availableOptions[0].Action}).");
                    }
                    else
                    {
                        string badge = nearbyVeh != null && closestTarget != CarryVehicleTargetKind.None
                            ? FormatVehicleLabel(nearbyVeh)
                            : string.Empty;

                        _menuOpenedForTrunkOnly = false;
                        _menuTargetVehicleHandle = nearbyVeh != null ? nearbyVeh.Handle : 0;
                        _menuTargetPassengerSeat = freePassengerSeat;
                        _menuAnchorWorldPos = promptPos;
                        _carryMenuUi.Open("TUBUH", badge, availableOptions, nowMs);
                        _logger?.Debug(ModuleName, $"Opened carry menu (target={closestTarget}, options={availableOptions.Length}).");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Carry tick failed.", ex);
                _carryMenuUi.Close();
                ForceDrop();
            }
        }

        private void UpdateStandaloneTrunkInteraction(
            Ped player,
            bool playerExists,
            bool playerDead,
            bool playerInVehicle,
            bool playerRagdoll,
            bool playerInWater,
            long nowMs)
        {
            if (!playerExists || playerDead || playerInVehicle || playerRagdoll || playerInWater ||
                IsBlockingUiOpen() || IsExternalUiBlocked())
            {
                _cachedTrunkVehHandle = 0;
                if (_carryMenuUi.IsOpen)
                {
                    _carryMenuUi.Close();
                }

                return;
            }

            Vehicle trunkVeh = null;
            Vector3 trunkAnchorPos = Vector3.Zero;
            bool shouldProbe = _carryMenuUi.IsOpen || _lastTrunkProbeMs == 0L || (nowMs - _lastTrunkProbeMs >= TrunkProbeIntervalMs);
            if (shouldProbe)
            {
                _lastTrunkProbeMs = nowMs;
                Vehicle found = FindNearbyVehicleAccess(
                    player,
                    out CarryVehicleTargetKind closestTarget,
                    out VehicleSeat _,
                    out Vector3 anchorPos);
                if (found != null && closestTarget == CarryVehicleTargetKind.Trunk)
                {
                    trunkVeh = found;
                    trunkAnchorPos = anchorPos;
                    _cachedTrunkVehHandle = found.Handle;
                    _cachedTrunkAnchorPos = anchorPos;
                }
                else
                {
                    _cachedTrunkVehHandle = 0;
                }
            }
            else if (_cachedTrunkVehHandle != 0)
            {
                var cached = Entity.FromHandle(_cachedTrunkVehHandle) as Vehicle;
                if (cached != null && cached.Exists() && !cached.IsDead)
                {
                    trunkVeh = cached;
                    trunkAnchorPos = _cachedTrunkAnchorPos;
                }
                else
                {
                    _cachedTrunkVehHandle = 0;
                }
            }

            if (trunkVeh == null)
            {
                if (_carryMenuUi.IsOpen && _menuOpenedForTrunkOnly)
                {
                    _carryMenuUi.Close();
                }

                return;
            }

            _hasNearbyTrunkPrompt = true;
            bool trunkIsOpen = IsTrunkOpen(trunkVeh.Handle);
            bool trunkHasBody = _trunkBodiesByVehicle.ContainsKey(trunkVeh.Handle);
            string vehLabel = FormatVehicleLabel(trunkVeh);
            CarryActionOption[] trunkOptions = NpcCarryEvaluator.BuildTrunkMenuOptions(trunkIsOpen, trunkHasBody);

            if (_carryMenuUi.IsOpen && _menuOpenedForTrunkOnly)
            {
                if (trunkOptions.Length <= 1)
                {
                    _carryMenuUi.Close();
                    return;
                }

                _carryMenuUi.UpdateOptions("BAGASI", vehLabel, trunkOptions);
                _carryMenuUi.UpdateAndDraw(trunkAnchorPos, nowMs, out CarryActionType chosen, out bool cancelled);

                if (cancelled)
                {
                    _postActionGraceUntilMs = nowMs + 220L;
                    return;
                }

                if (chosen == CarryActionType.ToggleTrunk)
                {
                    ToggleVehicleTrunk(trunkVeh.Handle);
                    _postActionGraceUntilMs = nowMs + PostActionGraceMs;
                }
                else if (chosen == CarryActionType.TakeFromTrunk)
                {
                    TakeBodyFromTrunk(player, trunkVeh, nowMs);
                }

                return;
            }

            if (nowMs < _postActionGraceUntilMs)
            {
                return;
            }

            string promptTitle = trunkOptions.Length == 1
                ? trunkOptions[0].Title
                : "Bagasi";
            WorldPromptUi.TryDrawAtWorldPos(
                trunkAnchorPos,
                "E",
                promptTitle,
                string.Empty,
                trunkHasBody ? WorldPromptTone.Warning : WorldPromptTone.Primary);

            EvoVNatives.DisableControlAction(0, (int)Control.Context, true);
            bool openENow = Game.IsKeyPressed(Keys.E);
            bool openETriggered = (openENow && !_wasOpenEDown) ||
                                  EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Context);
            _wasOpenEDown = openENow;

            if (openETriggered && trunkOptions.Length > 0)
            {
                if (trunkOptions.Length == 1)
                {
                    if (trunkOptions[0].Action == CarryActionType.ToggleTrunk)
                    {
                        ToggleVehicleTrunk(trunkVeh.Handle);
                        _postActionGraceUntilMs = nowMs + PostActionGraceMs;
                    }
                    else if (trunkOptions[0].Action == CarryActionType.TakeFromTrunk)
                    {
                        TakeBodyFromTrunk(player, trunkVeh, nowMs);
                    }

                    _logger?.Debug(ModuleName, $"Direct-executed single trunk option ({trunkOptions[0].Action}) for vehicle {trunkVeh.Handle}.");
                }
                else
                {
                    _menuOpenedForTrunkOnly = true;
                    _menuTargetVehicleHandle = trunkVeh.Handle;
                    _menuTargetPassengerSeat = VehicleSeat.None;
                    _menuAnchorWorldPos = trunkAnchorPos;
                    _carryMenuUi.Open("BAGASI", vehLabel, trunkOptions, nowMs);
                    _logger?.Debug(ModuleName, $"Opened trunk menu for vehicle {trunkVeh.Handle} (hasBody={trunkHasBody}, open={trunkIsOpen}).");
                }
            }
        }

        private void ExecuteCarryAction(
            CarryActionType action,
            Ped player,
            Ped body,
            Vehicle nearbyVeh,
            VehicleSeat freePassengerSeat,
            long nowMs)
        {
            switch (action)
            {
                case CarryActionType.DropBody:
                    Drop(player, nowMs);
                    break;

                case CarryActionType.PutInTrunk:
                    if (nearbyVeh != null && nearbyVeh.Exists() && !_trunkBodiesByVehicle.ContainsKey(nearbyVeh.Handle))
                    {
                        PutBodyInTrunk(player, body, nearbyVeh, nowMs);
                    }
                    break;

                case CarryActionType.PutInPassengerSeat:
                    if (nearbyVeh != null && nearbyVeh.Exists() && freePassengerSeat != VehicleSeat.None)
                    {
                        PutBodyInPassengerSeat(player, body, nearbyVeh, freePassengerSeat, nowMs);
                    }
                    break;

                case CarryActionType.ToggleTrunk:
                    if (nearbyVeh != null && nearbyVeh.Exists())
                    {
                        ToggleVehicleTrunk(nearbyVeh.Handle);
                        _postActionGraceUntilMs = nowMs + 250L;
                    }
                    break;
            }
        }

        private void PutBodyInTrunk(Ped player, Ped body, Vehicle vehicle, long nowMs)
        {
            if (player == null || !player.Exists() || body == null || !body.Exists() || vehicle == null || !vehicle.Exists())
            {
                return;
            }

            int carriedHandle = _carriedHandle;
            int carriedModelHash = _carriedModelHash;
            bool wasDead = _wasDeadAtPickup;
            bool tempResurrected = _tempResurrected;
            bool storedSuccessfully = false;

            try
            {
                EvoVNatives.SetVehicleDoorOpen(vehicle.Handle, TrunkDoorIndex, false, false);

                EvoVNatives.StopAnimTask(player.Handle, ShoulderCarrierDict, ShoulderCarrierClip, -4.0f);
                EvoVNatives.ClearPedSecondaryTask(player.Handle);
                EvoVNatives.ClearPedTasksImmediately(player.Handle);

                // Stop the dangling firemans_carry clip so limbs do not hang down beneath the bumper.
                EvoVNatives.StopAnimTask(body.Handle, ShoulderCarriedDict, ShoulderCarriedClip, -4.0f);
                EvoVNatives.ClearPedSecondaryTask(body.Handle);
                EvoVNatives.ClearPedTasksImmediately(body.Handle);
                EvoVNatives.DetachEntity(body.Handle, false, false);
                EvoVNatives.SetEntityCollision(body.Handle, false, true);
                EvoVNatives.SetPedCanRagdoll(body.Handle, false);
                EvoVNatives.SetBlockingOfNonTemporaryEvents(body.Handle, true);

                Vector3 localOffset = ComputeTrunkStowLocalOffset(vehicle);
                EvoVNatives.AttachEntityToEntity(
                    body.Handle,
                    vehicle.Handle,
                    0,
                    localOffset,
                    TrunkStowRotation,
                    useBasicAttachIfPed: true,
                    attachOffsetIsRelative: true);

                body.IsVisible = IsTrunkOpen(vehicle.Handle);

                _trunkBodiesByVehicle[vehicle.Handle] = new TrunkStoredBody
                {
                    VehicleHandle = vehicle.Handle,
                    PedHandle = body.Handle,
                    PedModelHash = carriedModelHash,
                    WasDead = wasDead,
                    TempResurrected = tempResurrected,
                    LocalOffset = localOffset
                };
                storedSuccessfully = true;

                ScheduleDoorClose(vehicle.Handle, TrunkDoorIndex, nowMs + 750L);
                GTA.UI.Notification.PostTicker("~g~EvoV:~s~ Tubuh dimasukkan ke bagasi.", false);
                _logger?.Debug(ModuleName, $"Stowed ped {body.Handle} into trunk of vehicle {vehicle.Handle}.");
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Failed to stow body in trunk.", ex);
            }
            finally
            {
                // Keep registry IsBeingCarried pinned while stowed so AI/loot/interaction ignore the body.
                if (carriedHandle != 0 && !storedSuccessfully)
                {
                    _registry.SetBeingCarried(carriedHandle, false);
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

        private void TakeBodyFromTrunk(Ped player, Vehicle vehicle, long nowMs)
        {
            if (player == null || !player.Exists() || vehicle == null || !vehicle.Exists())
            {
                return;
            }

            if (!_trunkBodiesByVehicle.TryGetValue(vehicle.Handle, out TrunkStoredBody stored))
            {
                return;
            }

            _trunkBodiesByVehicle.Remove(vehicle.Handle);
            EvoVNatives.SetVehicleDoorOpen(vehicle.Handle, TrunkDoorIndex, false, false);
            ScheduleDoorClose(vehicle.Handle, TrunkDoorIndex, nowMs + 750L);

            var body = Entity.FromHandle(stored.PedHandle) as Ped;
            if (body == null || !body.Exists() ||
                !NpcCarryEvaluator.MatchesCarriedBody(true, stored.PedModelHash, body.Model.Hash))
            {
                if (stored.PedHandle != 0)
                {
                    _registry.SetBeingCarried(stored.PedHandle, false);
                }

                _postActionGraceUntilMs = nowMs + PostActionGraceMs;
                return;
            }

            body.IsVisible = true;
            EvoVNatives.DetachEntity(body.Handle, false, false);
            Vector3 behindPos = player.Position + player.ForwardVector * 0.4f;
            EvoVNatives.SetEntityCoordsNoOffset(body.Handle, behindPos.X, behindPos.Y, behindPos.Z);

            // Preserve original death/resurrection tracking while transitioning back to shoulder carry
            StartCarry(player, body, CarryPose.Shoulder, forceWasDead: stored.WasDead, alreadyTempResurrected: stored.TempResurrected);
            _postActionGraceUntilMs = nowMs + PostActionGraceMs;
            _logger?.Debug(ModuleName, $"Removed ped {body.Handle} from trunk of vehicle {vehicle.Handle}.");
        }

        private void PutBodyInPassengerSeat(Ped player, Ped body, Vehicle vehicle, VehicleSeat seat, long nowMs)
        {
            if (player == null || !player.Exists() || body == null || !body.Exists() || vehicle == null || !vehicle.Exists())
            {
                return;
            }

            int carriedHandle = _carriedHandle;
            int doorIndex = MapSeatToDoorIndex(seat);

            try
            {
                if (doorIndex >= 0)
                {
                    EvoVNatives.SetVehicleDoorOpen(vehicle.Handle, doorIndex, false, false);
                }

                EvoVNatives.StopAnimTask(player.Handle, ShoulderCarrierDict, ShoulderCarrierClip, -4.0f);
                EvoVNatives.ClearPedSecondaryTask(player.Handle);
                EvoVNatives.ClearPedTasksImmediately(player.Handle);

                EvoVNatives.StopAnimTask(body.Handle, ShoulderCarriedDict, ShoulderCarriedClip, -4.0f);
                EvoVNatives.ClearPedSecondaryTask(body.Handle);
                EvoVNatives.DetachEntity(body.Handle, false, false);
                EvoVNatives.SetEntityCollision(body.Handle, true, true);
                EvoVNatives.SetPedCanRagdoll(body.Handle, true);
                EvoVNatives.ClearPedTasksImmediately(body.Handle);

                // Seat the ped while still playable (temp-resurrected if dead), then restore death if needed.
                EvoVNatives.SetPedIntoVehicle(body.Handle, vehicle.Handle, (int)seat);
                EvoVNatives.SetBlockingOfNonTemporaryEvents(body.Handle, true);

                if (_tempResurrected || _wasDeadAtPickup)
                {
                    body.IsInvincible = false;
                    EvoVNatives.SetEntityHealth(body.Handle, 0);
                }
                else
                {
                    bool isRestrained = _registry.TryGetState(body.Handle, out NpcTrackedState st) &&
                                        st.CurrentState == NpcBehaviorState.Restrained;
                    if (isRestrained)
                    {
                        EvoVNatives.SetEnableHandcuffs(body.Handle, true);
                    }
                }

                if (doorIndex >= 0)
                {
                    ScheduleDoorClose(vehicle.Handle, doorIndex, nowMs + 650L);
                }

                GTA.UI.Notification.PostTicker("~g~EvoV:~s~ Tubuh dimasukkan ke kursi penumpang.", false);
                _logger?.Debug(ModuleName, $"Placed ped {body.Handle} into passenger seat {seat} of vehicle {vehicle.Handle}.");
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Failed to place body in passenger seat.", ex);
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
                _postActionGraceUntilMs = nowMs + PostActionGraceMs;
                ResetLoadState();
            }
        }

        private void ToggleVehicleTrunk(int vehicleHandle)
        {
            if (vehicleHandle == 0 || !EvoVNatives.DoesEntityExist(vehicleHandle))
            {
                return;
            }

            if (IsTrunkOpen(vehicleHandle))
            {
                EvoVNatives.SetVehicleDoorShut(vehicleHandle, TrunkDoorIndex, false);
                _logger?.Debug(ModuleName, $"Closed trunk of vehicle {vehicleHandle}.");
            }
            else
            {
                EvoVNatives.SetVehicleDoorOpen(vehicleHandle, TrunkDoorIndex, false, false);
                _logger?.Debug(ModuleName, $"Opened trunk of vehicle {vehicleHandle}.");
            }
        }

        private static bool IsTrunkOpen(int vehicleHandle)
        {
            return vehicleHandle != 0 && EvoVNatives.GetVehicleDoorAngleRatio(vehicleHandle, TrunkDoorIndex) > 0.1f;
        }

        private void ScheduleDoorClose(int vehicleHandle, int doorIndex, long closeAtMs)
        {
            for (int i = 0; i < _pendingDoorCloses.Count; i++)
            {
                if (_pendingDoorCloses[i].VehicleHandle == vehicleHandle &&
                    _pendingDoorCloses[i].DoorIndex == doorIndex)
                {
                    _pendingDoorCloses[i].CloseAtMs = closeAtMs;
                    return;
                }
            }

            _pendingDoorCloses.Add(new PendingDoorClose
            {
                VehicleHandle = vehicleHandle,
                DoorIndex = doorIndex,
                CloseAtMs = closeAtMs
            });
        }

        private void TickPendingDoorCloses(long nowMs)
        {
            for (int i = _pendingDoorCloses.Count - 1; i >= 0; i--)
            {
                PendingDoorClose item = _pendingDoorCloses[i];
                if (nowMs < item.CloseAtMs)
                {
                    continue;
                }

                if (item.VehicleHandle != 0 && EvoVNatives.DoesEntityExist(item.VehicleHandle))
                {
                    EvoVNatives.SetVehicleDoorShut(item.VehicleHandle, item.DoorIndex, false);
                }

                _pendingDoorCloses.RemoveAt(i);
            }
        }

        private void MaintainTrunkBodies()
        {
            if (_trunkBodiesByVehicle.Count == 0)
            {
                return;
            }

            _pruneVehBuffer.Clear();
            foreach (KeyValuePair<int, TrunkStoredBody> kv in _trunkBodiesByVehicle)
            {
                TrunkStoredBody stored = kv.Value;
                var veh = Entity.FromHandle(stored.VehicleHandle) as Vehicle;
                var body = Entity.FromHandle(stored.PedHandle) as Ped;

                if (veh == null || !veh.Exists() || veh.IsDead ||
                    body == null || !body.Exists() ||
                    !NpcCarryEvaluator.MatchesCarriedBody(true, stored.PedModelHash, body.Model.Hash))
                {
                    ReleaseTrunkBodyEntity(body, stored);

                    if (stored.PedHandle != 0)
                    {
                        _registry.SetBeingCarried(stored.PedHandle, false);
                    }

                    _pruneVehBuffer.Add(kv.Key);
                    continue;
                }

                if (!EvoVNatives.IsEntityAttachedToEntity(body.Handle, veh.Handle))
                {
                    EvoVNatives.AttachEntityToEntity(
                        body.Handle,
                        veh.Handle,
                        0,
                        stored.LocalOffset,
                        TrunkStowRotation,
                        useBasicAttachIfPed: true,
                        attachOffsetIsRelative: true);
                    EvoVNatives.SetEntityCollision(body.Handle, false, true);
                }

                // Hide the body completely while the trunk lid is closed so limbs never clip through the bumper.
                bool trunkOpen = IsTrunkOpen(veh.Handle);
                if (body.IsVisible != trunkOpen)
                {
                    body.IsVisible = trunkOpen;
                }
            }

            for (int i = 0; i < _pruneVehBuffer.Count; i++)
            {
                _trunkBodiesByVehicle.Remove(_pruneVehBuffer[i]);
            }
        }

        private void ClearAllTrunkBodies()
        {
            foreach (KeyValuePair<int, TrunkStoredBody> kv in _trunkBodiesByVehicle)
            {
                TrunkStoredBody stored = kv.Value;
                if (stored.PedHandle != 0)
                {
                    _registry.SetBeingCarried(stored.PedHandle, false);
                }

                var body = Entity.FromHandle(stored.PedHandle) as Ped;
                ReleaseTrunkBodyEntity(body, stored);
            }

            _trunkBodiesByVehicle.Clear();
        }

        private static void ReleaseTrunkBodyEntity(Ped body, TrunkStoredBody stored)
        {
            if (body == null || !body.Exists())
            {
                return;
            }

            body.IsVisible = true;
            EvoVNatives.DetachEntity(body.Handle, true, false);
            EvoVNatives.SetEntityCollision(body.Handle, true, true);
            EvoVNatives.SetPedCanRagdoll(body.Handle, true);
            EvoVNatives.SetEntityAsMissionEntity(body.Handle, false, false);

            if (stored.TempResurrected || stored.WasDead)
            {
                body.IsInvincible = false;
                EvoVNatives.SetEntityHealth(body.Handle, 0);
            }
        }

        private Vehicle FindNearbyVehicleAccess(
            Ped player,
            out CarryVehicleTargetKind closestTarget,
            out VehicleSeat freePassengerSeat,
            out Vector3 anchorWorldPos)
        {
            closestTarget = CarryVehicleTargetKind.None;
            freePassengerSeat = VehicleSeat.None;
            anchorWorldPos = Vector3.Zero;

            if (player == null || !player.Exists())
            {
                return null;
            }

            Vehicle[] vehicles = World.GetNearbyVehicles(player, VehicleScanRadiusMeters);
            if (vehicles == null || vehicles.Length == 0)
            {
                return null;
            }

            Vector3 playerPos = player.Position;
            Vehicle bestVehicle = null;
            float bestOverallDist = NpcCarryEvaluator.VehicleAccessRangeMeters + 0.001f;

            for (int i = 0; i < vehicles.Length; i++)
            {
                Vehicle veh = vehicles[i];
                if (veh == null || !veh.Exists() || veh.IsDead)
                {
                    continue;
                }

                // Skip locked vehicles (lock status 2 = locked, 3 = locked for player, 10 = locked no enter)
                int lockStatus = EvoVNatives.GetVehicleDoorLockStatus(veh.Handle);
                if (lockStatus == 2 || lockStatus == 3 || lockStatus == 10)
                {
                    continue;
                }

                // 1) Evaluate trunk access point (must have boot bone and not be a bike/bicycle/quad)
                bool hasValidTrunk = false;
                float trunkDist = float.MaxValue;
                Vector3 trunkPoint = Vector3.Zero;

                if (!veh.Model.IsBike && !veh.Model.IsBicycle && !veh.Model.IsQuadBike &&
                    !veh.Model.IsBoat && !veh.Model.IsHelicopter && !veh.Model.IsPlane)
                {
                    int bootBone = EvoVNatives.GetEntityBoneIndexByName(veh.Handle, "boot");
                    if (bootBone >= 0)
                    {
                        hasValidTrunk = true;
                        Vector3 bootPos = EvoVNatives.GetWorldPositionOfEntityBone(veh.Handle, bootBone);
                        Vector3 rearEdge = ComputeTrunkRearEdgeWorldPos(veh);
                        float dBoot = HorizontalDistance(playerPos, bootPos);
                        float dRear = HorizontalDistance(playerPos, rearEdge);
                        if (dRear < dBoot)
                        {
                            trunkDist = dRear;
                            trunkPoint = rearEdge + new Vector3(0f, 0f, 0.35f);
                        }
                        else
                        {
                            trunkDist = dBoot;
                            trunkPoint = bootPos + new Vector3(0f, 0f, 0.25f);
                        }
                    }
                }

                // 2) Evaluate closest free passenger door access point
                bool hasValidPassenger = false;
                float passengerDist = float.MaxValue;
                VehicleSeat bestSeatForVeh = VehicleSeat.None;
                Vector3 passengerPoint = Vector3.Zero;

                TryCheckPassengerSeat(veh, playerPos, VehicleSeat.Passenger, "door_pside_f", "seat_pside_f", new Vector3(0.95f, 0.25f, 0.2f), ref hasValidPassenger, ref passengerDist, ref bestSeatForVeh, ref passengerPoint);
                TryCheckPassengerSeat(veh, playerPos, VehicleSeat.LeftRear, "door_dside_r", "seat_dside_r", new Vector3(-0.95f, -0.75f, 0.2f), ref hasValidPassenger, ref passengerDist, ref bestSeatForVeh, ref passengerPoint);
                TryCheckPassengerSeat(veh, playerPos, VehicleSeat.RightRear, "door_pside_r", "seat_pside_r", new Vector3(0.95f, -0.75f, 0.2f), ref hasValidPassenger, ref passengerDist, ref bestSeatForVeh, ref passengerPoint);

                CarryVehicleTargetKind vehChoice = NpcCarryEvaluator.ResolveClosestVehicleTarget(
                    hasValidTrunk,
                    trunkDist,
                    hasValidPassenger,
                    passengerDist,
                    NpcCarryEvaluator.VehicleAccessRangeMeters);

                if (vehChoice == CarryVehicleTargetKind.None)
                {
                    continue;
                }

                float chosenDist = vehChoice == CarryVehicleTargetKind.Trunk ? trunkDist : passengerDist;
                if (chosenDist < bestOverallDist)
                {
                    bestOverallDist = chosenDist;
                    bestVehicle = veh;
                    closestTarget = vehChoice;
                    freePassengerSeat = vehChoice == CarryVehicleTargetKind.PassengerSeat ? bestSeatForVeh : VehicleSeat.None;
                    anchorWorldPos = vehChoice == CarryVehicleTargetKind.Trunk ? trunkPoint : passengerPoint;
                }
            }

            return bestVehicle;
        }

        private static void TryCheckPassengerSeat(
            Vehicle veh,
            Vector3 playerPos,
            VehicleSeat seat,
            string doorBoneName,
            string seatBoneName,
            Vector3 fallbackLocalOffset,
            ref bool hasValidPassenger,
            ref float bestDist,
            ref VehicleSeat bestSeat,
            ref Vector3 bestPoint)
        {
            if (!veh.IsSeatFree(seat))
            {
                return;
            }

            int boneIdx = EvoVNatives.GetEntityBoneIndexByName(veh.Handle, doorBoneName);
            if (boneIdx < 0)
            {
                boneIdx = EvoVNatives.GetEntityBoneIndexByName(veh.Handle, seatBoneName);
            }

            Vector3 point = boneIdx >= 0
                ? EvoVNatives.GetWorldPositionOfEntityBone(veh.Handle, boneIdx)
                : veh.GetOffsetPosition(fallbackLocalOffset);

            // Only accept seats that actually exist on this vehicle (rear seats on 2-door coupes have no bone)
            if (boneIdx < 0 && seat != VehicleSeat.Passenger)
            {
                return;
            }

            float dist = HorizontalDistance(playerPos, point);
            if (dist < bestDist)
            {
                hasValidPassenger = true;
                bestDist = dist;
                bestSeat = seat;
                bestPoint = point + new Vector3(0f, 0f, 0.35f);
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            float dz = a.Z - b.Z;
            if (Math.Abs(dz) > 1.5f)
            {
                return float.MaxValue;
            }

            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static Vector3 ComputeTrunkRearEdgeWorldPos(Vehicle veh)
        {
            try
            {
                (Vector3 rearBottomLeft, Vector3 _) = veh.Model.Dimensions;
                float rearY = rearBottomLeft.Y < -0.5f ? rearBottomLeft.Y : -2.1f;
                return veh.GetOffsetPosition(new Vector3(0f, rearY, 0.25f));
            }
            catch
            {
                return veh.GetOffsetPosition(new Vector3(0f, -2.1f, 0.25f));
            }
        }

        private static Vector3 ComputeTrunkStowLocalOffset(Vehicle veh)
        {
            try
            {
                (Vector3 rearBottomLeft, Vector3 _) = veh.Model.Dimensions;
                float stowY = rearBottomLeft.Y < -0.9f ? rearBottomLeft.Y + 0.78f : -1.45f;
                return new Vector3(0f, stowY, 0.40f);
            }
            catch
            {
                return new Vector3(0f, -1.45f, 0.40f);
            }
        }

        private static int MapSeatToDoorIndex(VehicleSeat seat)
        {
            switch (seat)
            {
                case VehicleSeat.Passenger:
                    return 1; // FrontRight
                case VehicleSeat.LeftRear:
                    return 2; // BackLeft
                case VehicleSeat.RightRear:
                    return 3; // BackRight
                default:
                    return -1;
            }
        }

        private static string FormatVehicleLabel(Vehicle veh)
        {
            if (veh == null || !veh.Exists())
            {
                return "KENDARAAN";
            }

            try
            {
                string name = veh.LocalizedName;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name.ToUpperInvariant();
                }

                return veh.DisplayName ?? "KENDARAAN";
            }
            catch
            {
                return "KENDARAAN";
            }
        }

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
