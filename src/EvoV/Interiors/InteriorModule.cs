using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;
using GTA.Math;

namespace EvoV.Interiors
{
    /// <summary>
    /// Data-driven interior controller managing exterior blips, door interaction prompts,
    /// non-blocking screen-fade door teleports, IPL/entity-set activation, and safe cleanup.
    /// </summary>
    public sealed class InteriorModule : IEvoVModule, IDisposable
    {
        private const string ModuleName = "Interiors";
        private const int PlayerControlGroup = 0;

        private readonly EvoVConfig _config;
        private readonly Func<bool> _isBlocked;
        private readonly EvoVLogger _logger;
        private readonly IReadOnlyList<InteriorSpec> _catalog;
        private readonly InteriorTransitionStateMachine _stateMachine = new InteriorTransitionStateMachine();
        private readonly HashSet<int> _blipHandles = new HashSet<int>();
        private readonly List<string> _loadedIpls = new List<string>();

        private bool _sandboxActive;
        private bool _blipsCreated;
        private bool _mpMapActivated;
        private int _pinnedInteriorId;
        private bool _playerFrozenByTransition;

        public InteriorModule(
            EvoVConfig config,
            Func<bool> isBlocked = null,
            EvoVLogger logger = null,
            IReadOnlyList<InteriorSpec> catalog = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _isBlocked = isBlocked;
            _logger = logger;
            _catalog = catalog ?? InteriorCatalog.All;
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public string CurrentContextPrompt { get; private set; } = string.Empty;

        public bool IsTransitioning => _stateMachine.IsTransitioning;

        public bool IsInsideInterior => _stateMachine.IsInsideInterior;

        public InteriorSpec ActiveInterior => _stateMachine.ActiveInterior;

        /// <summary>
        /// Returns true when <paramref name="blipHandle"/> belongs to an exterior interior marker
        /// so <see cref="Sandbox.StoryIsolationModule"/> does not hide it.
        /// </summary>
        public bool IsProtectedBlipHandle(int blipHandle)
        {
            return blipHandle != 0 && _blipHandles.Contains(blipHandle);
        }

        public void OnSandboxEnter()
        {
            _sandboxActive = true;
            CurrentContextPrompt = string.Empty;
            SyncBlips();
            _logger?.Info(ModuleName, $"InteriorModule activated (Enabled={_config.EnableInteriors}, Blips={_blipHandles.Count}).");
        }

        public void OnSandboxExit()
        {
            _sandboxActive = false;
            CurrentContextPrompt = string.Empty;
            RecoverAndReset(clearActiveInterior: true, reason: "sandbox-exit");
            RemoveAllBlips();
            _logger?.Info(ModuleName, "InteriorModule released.");
        }

        public void Dispose()
        {
            _sandboxActive = false;
            CurrentContextPrompt = string.Empty;
            RecoverAndReset(clearActiveInterior: true, reason: "dispose");
            RemoveAllBlips();
        }

        public void Update(long nowMs)
        {
            if (!_sandboxActive)
            {
                return;
            }

            if (!_config.EnableInteriors)
            {
                CurrentContextPrompt = string.Empty;
                if (_blipsCreated)
                {
                    RemoveAllBlips();
                }

                if (_stateMachine.IsTransitioning)
                {
                    RecoverAndReset(clearActiveInterior: false, reason: "config-disabled");
                }

                return;
            }

            SyncBlips();

            Ped playerPed = Game.Player?.Character;
            if (playerPed == null || !playerPed.Exists() || playerPed.IsDead || Game.Player.IsDead)
            {
                CurrentContextPrompt = string.Empty;
                if (_stateMachine.IsTransitioning || _stateMachine.IsInsideInterior)
                {
                    RecoverAndReset(clearActiveInterior: true, reason: "player-dead-or-invalid");
                }

                return;
            }

            if (_stateMachine.IsTransitioning)
            {
                CurrentContextPrompt = string.Empty;
                UpdateActiveTransition(playerPed, nowMs);
                return;
            }

            if (_isBlocked != null && _isBlocked())
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            UpdateDoorInteraction(playerPed, nowMs);
        }

        private void UpdateDoorInteraction(Ped playerPed, long nowMs)
        {
            Vector3 pos = playerPed.Position;

            if (_stateMachine.IsInsideInterior)
            {
                InteriorSpec active = _stateMachine.ActiveInterior;
                if (InteriorCatalog.IsWithinExitRange(active, pos.X, pos.Y, pos.Z))
                {
                    CurrentContextPrompt = "Press E to exit " + active.Name;
                    EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                    if (!_stateMachine.IsInCooldown(nowMs) &&
                        EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                    {
                        if (_stateMachine.TryBeginExit(nowMs))
                        {
                            BeginFadeOut();
                            _logger?.Debug(ModuleName, $"Starting exit transition from '{active.Id}'.");
                        }
                    }

                    return;
                }

                CurrentContextPrompt = string.Empty;
                return;
            }

            InteriorSpec nearby = InteriorCatalog.FindExteriorDoorInRange(pos.X, pos.Y, pos.Z, _catalog);
            if (nearby == null)
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            if (playerPed.IsInVehicle())
            {
                CurrentContextPrompt = "Exit vehicle to enter " + nearby.Name;
                return;
            }

            CurrentContextPrompt = "Press E to enter " + nearby.Name;
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
            if (!_stateMachine.IsInCooldown(nowMs) &&
                EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
            {
                if (_stateMachine.TryBeginEnter(nearby, nowMs))
                {
                    BeginFadeOut();
                    _logger?.Debug(ModuleName, $"Starting enter transition into '{nearby.Id}'.");
                }
            }
        }

        private void UpdateActiveTransition(Ped playerPed, long nowMs)
        {
            try
            {
                // Suppress E and movement/combat inputs while fading & streaming.
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);

                bool isFadedOut = EvoVNatives.IsScreenFadedOut();
                bool isFadingIn = EvoVNatives.IsScreenFadingIn();
                bool isTargetReady = EvaluateTargetStreamingReady(playerPed);

                InteriorTransitionAction action = _stateMachine.Step(nowMs, isFadedOut, isFadingIn, isTargetReady);
                switch (action)
                {
                    case InteriorTransitionAction.PrepareAndTeleportToInterior:
                        PrepareAndTeleportToInterior(playerPed, _stateMachine.TargetInterior);
                        break;

                    case InteriorTransitionAction.TeleportToExterior:
                        TeleportToExterior(playerPed, _stateMachine.TargetInterior);
                        break;

                    case InteriorTransitionAction.PollTargetStreaming:
                        RequestStreamingForCurrentTarget();
                        break;

                    case InteriorTransitionAction.FinishLoadAndFadeIn:
                        FinishLoadAndFadeIn(playerPed);
                        break;

                    case InteriorTransitionAction.Completed:
                        _logger?.Debug(ModuleName, $"Interior transition completed (Inside={_stateMachine.IsInsideInterior}).");
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Error during interior transition; recovering screen fade and player state.", ex);
                RecoverAndReset(clearActiveInterior: false, reason: "exception");
            }
        }

        private bool EvaluateTargetStreamingReady(Ped playerPed)
        {
            if (_stateMachine.Phase != InteriorTransitionPhase.LoadingTarget)
            {
                return false;
            }

            bool collisionReady = EvoVNatives.HasCollisionLoadedAroundEntity(playerPed.Handle);
            if (_stateMachine.Direction == InteriorTransitionDirection.Entering)
            {
                bool interiorReady = _pinnedInteriorId <= 0 || EvoVNatives.IsInteriorReady(_pinnedInteriorId);
                return interiorReady && collisionReady;
            }

            return collisionReady;
        }

        private void PrepareAndTeleportToInterior(Ped playerPed, InteriorSpec spec)
        {
            if (spec == null)
            {
                RecoverAndReset(clearActiveInterior: false, reason: "null-spec");
                return;
            }

            if (spec.RequiresMpMap)
            {
                EnsureMpMapEnabled();
            }

            LoadRequiredIpls(spec);

            int interiorId = EvoVNatives.GetInteriorAtCoords(
                spec.InteriorPosition.X,
                spec.InteriorPosition.Y,
                spec.InteriorPosition.Z);

            if (!EvoVNatives.IsValidInterior(interiorId) && !_mpMapActivated)
            {
                EnsureMpMapEnabled();
                interiorId = EvoVNatives.GetInteriorAtCoords(
                    spec.InteriorPosition.X,
                    spec.InteriorPosition.Y,
                    spec.InteriorPosition.Z);
            }

            if (EvoVNatives.IsValidInterior(interiorId))
            {
                UnpinCurrentInterior();
                _pinnedInteriorId = interiorId;
                EvoVNatives.PinInteriorInMemory(interiorId);
                ApplyEntitySets(interiorId, spec);
                EvoVNatives.RefreshInterior(interiorId);
            }
            else
            {
                _logger?.Warn(ModuleName, $"Interior '{spec.Id}' returned invalid handle ({interiorId}); proceeding with collision load.");
            }

            EvoVNatives.RequestCollisionAtCoord(
                spec.InteriorSpawnPosition.X,
                spec.InteriorSpawnPosition.Y,
                spec.InteriorSpawnPosition.Z);
            EvoVNatives.LoadScene(
                spec.InteriorSpawnPosition.X,
                spec.InteriorSpawnPosition.Y,
                spec.InteriorSpawnPosition.Z);

            SetPlayerFrozen(playerPed, true);
            EvoVNatives.ClearPedTasksImmediately(playerPed.Handle);
            EvoVNatives.SetEntityCoordsNoOffset(
                playerPed.Handle,
                spec.InteriorSpawnPosition.X,
                spec.InteriorSpawnPosition.Y,
                spec.InteriorSpawnPosition.Z);
            EvoVNatives.SetEntityHeading(playerPed.Handle, spec.InteriorSpawnHeading);
        }

        private void TeleportToExterior(Ped playerPed, InteriorSpec spec)
        {
            if (spec == null)
            {
                RecoverAndReset(clearActiveInterior: true, reason: "null-exit-spec");
                return;
            }

            EvoVNatives.RequestCollisionAtCoord(
                spec.ExteriorEntryPosition.X,
                spec.ExteriorEntryPosition.Y,
                spec.ExteriorEntryPosition.Z);
            EvoVNatives.LoadScene(
                spec.ExteriorEntryPosition.X,
                spec.ExteriorEntryPosition.Y,
                spec.ExteriorEntryPosition.Z);

            SetPlayerFrozen(playerPed, true);
            EvoVNatives.ClearPedTasksImmediately(playerPed.Handle);
            EvoVNatives.SetEntityCoordsNoOffset(
                playerPed.Handle,
                spec.ExteriorEntryPosition.X,
                spec.ExteriorEntryPosition.Y,
                spec.ExteriorEntryPosition.Z);
            EvoVNatives.SetEntityHeading(playerPed.Handle, spec.ExteriorExitHeading);
        }

        private void RequestStreamingForCurrentTarget()
        {
            InteriorSpec spec = _stateMachine.TargetInterior;
            if (spec == null)
            {
                return;
            }

            InteriorPoint3 point = _stateMachine.Direction == InteriorTransitionDirection.Entering
                ? spec.InteriorSpawnPosition
                : spec.ExteriorEntryPosition;
            EvoVNatives.RequestCollisionAtCoord(point.X, point.Y, point.Z);
        }

        private void FinishLoadAndFadeIn(Ped playerPed)
        {
            SetPlayerFrozen(playerPed, false);

            if (_stateMachine.Direction == InteriorTransitionDirection.Exiting)
            {
                UnpinCurrentInterior();
            }

            EvoVNatives.DoScreenFadeIn(InteriorTransitionStateMachine.DefaultFadeDurationMs);
        }

        private void BeginFadeOut()
        {
            EvoVNatives.DoScreenFadeOut(InteriorTransitionStateMachine.DefaultFadeDurationMs);
        }

        private void EnsureMpMapEnabled()
        {
            if (_mpMapActivated)
            {
                return;
            }

            EvoVNatives.OnEnterMp();
            EvoVNatives.SetInstancePriorityMode(1);
            _mpMapActivated = true;
            _logger?.Info(ModuleName, "Activated MP map instance priority for GTAO interior streaming.");
        }

        private void LoadRequiredIpls(InteriorSpec spec)
        {
            IReadOnlyList<string> ipls = spec.RequiredIpls;
            if (ipls == null || ipls.Count == 0)
            {
                return;
            }

            for (int i = 0; i < ipls.Count; i++)
            {
                string ipl = ipls[i];
                if (string.IsNullOrWhiteSpace(ipl))
                {
                    continue;
                }

                if (!EvoVNatives.IsIplActive(ipl))
                {
                    EvoVNatives.RequestIpl(ipl);
                }

                if (!_loadedIpls.Contains(ipl))
                {
                    _loadedIpls.Add(ipl);
                }
            }
        }

        private static void ApplyEntitySets(int interiorId, InteriorSpec spec)
        {
            IReadOnlyList<string> disabled = spec.DisabledEntitySets;
            if (disabled != null)
            {
                for (int i = 0; i < disabled.Count; i++)
                {
                    string setName = disabled[i];
                    if (!string.IsNullOrWhiteSpace(setName) && EvoVNatives.IsInteriorEntitySetActive(interiorId, setName))
                    {
                        EvoVNatives.DeactivateInteriorEntitySet(interiorId, setName);
                    }
                }
            }

            IReadOnlyList<InteriorEntitySetOption> defaults = spec.DefaultEntitySets;
            if (defaults != null)
            {
                for (int i = 0; i < defaults.Count; i++)
                {
                    InteriorEntitySetOption option = defaults[i];
                    if (option == null || string.IsNullOrWhiteSpace(option.Name))
                    {
                        continue;
                    }

                    if (!EvoVNatives.IsInteriorEntitySetActive(interiorId, option.Name))
                    {
                        EvoVNatives.ActivateInteriorEntitySet(interiorId, option.Name);
                    }

                    if (option.TintIndex.HasValue)
                    {
                        EvoVNatives.SetInteriorEntitySetTintIndex(interiorId, option.Name, option.TintIndex.Value);
                    }
                }
            }
        }

        private void SetPlayerFrozen(Ped playerPed, bool frozen)
        {
            if (playerPed != null && playerPed.Exists())
            {
                EvoVNatives.FreezeEntityPosition(playerPed.Handle, frozen);
            }

            _playerFrozenByTransition = frozen;
        }

        private void UnpinCurrentInterior()
        {
            if (_pinnedInteriorId <= 0)
            {
                return;
            }

            try
            {
                EvoVNatives.UnpinInterior(_pinnedInteriorId);
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, $"Failed unpinning interior {_pinnedInteriorId}.", ex);
            }
            finally
            {
                _pinnedInteriorId = 0;
            }
        }

        private void RecoverAndReset(bool clearActiveInterior, string reason)
        {
            bool isFadedOut = false;
            bool isFadingOut = false;
            try
            {
                isFadedOut = EvoVNatives.IsScreenFadedOut();
                isFadingOut = EvoVNatives.IsScreenFadingOut();
            }
            catch
            {
                // Ignore native probe errors during script abort.
            }

            bool needsFadeIn = _stateMachine.ForceAbort(clearActiveInterior, isFadedOut, isFadingOut);

            if (_playerFrozenByTransition)
            {
                try
                {
                    Ped ped = Game.Player?.Character;
                    SetPlayerFrozen(ped, false);
                }
                catch
                {
                    _playerFrozenByTransition = false;
                }
            }

            if (clearActiveInterior)
            {
                UnpinCurrentInterior();
            }

            if (needsFadeIn)
            {
                try
                {
                    EvoVNatives.DoScreenFadeIn(InteriorTransitionStateMachine.DefaultFadeDurationMs);
                    _logger?.Warn(ModuleName, $"Recovered screen fade-in during interior reset (reason={reason}).");
                }
                catch (Exception ex)
                {
                    _logger?.Error(ModuleName, $"Failed recovering screen fade-in (reason={reason}).", ex);
                }
            }
        }

        private void SyncBlips()
        {
            bool shouldShowBlips = _config.EnableInteriors && _config.ShowInteriorBlips;
            if (shouldShowBlips && !_blipsCreated)
            {
                CreateBlips();
            }
            else if (!shouldShowBlips && _blipsCreated)
            {
                RemoveAllBlips();
            }
        }

        private void CreateBlips()
        {
            RemoveAllBlips();

            for (int i = 0; i < _catalog.Count; i++)
            {
                InteriorSpec spec = _catalog[i];
                if (spec == null || !spec.IsValid())
                {
                    continue;
                }

                int blip = EvoVNatives.AddBlipForCoord(
                    spec.ExteriorEntryPosition.X,
                    spec.ExteriorEntryPosition.Y,
                    spec.ExteriorEntryPosition.Z);
                if (blip == 0)
                {
                    continue;
                }

                EvoVNatives.SetBlipSprite(blip, spec.BlipSprite);
                EvoVNatives.SetBlipColour(blip, spec.BlipColor);
                EvoVNatives.SetBlipScale(blip, 0.85f);
                EvoVNatives.SetBlipAsShortRange(blip, spec.BlipShortRange);
                EvoVNatives.SetBlipName(blip, spec.Name);
                _blipHandles.Add(blip);
            }

            _blipsCreated = true;
        }

        private void RemoveAllBlips()
        {
            if (_blipHandles.Count > 0)
            {
                foreach (int blip in _blipHandles)
                {
                    try
                    {
                        if (EvoVNatives.DoesBlipExist(blip))
                        {
                            EvoVNatives.RemoveBlip(blip);
                        }
                    }
                    catch
                    {
                        // Ignore cleanup errors during abort.
                    }
                }

                _blipHandles.Clear();
            }

            _blipsCreated = false;
        }
    }
}
