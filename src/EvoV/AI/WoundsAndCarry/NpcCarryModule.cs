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
    public sealed partial class NpcCarryModule : IEvoVModule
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
    }
}
