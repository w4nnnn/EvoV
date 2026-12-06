using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using EvoV.AI;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using EvoV.Sandbox;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;
using GTA.UI;
using LemonUI;

namespace EvoV
{
    /// <summary>
    /// Main SHVDNE script entrypoint wiring EvoV persistence, character creator, sandbox isolation, survival loop, and UI.
    /// </summary>
    public sealed class EvoVScript : Script
    {
        private const string ComponentName = "EvoVScript";
        private const int RecentOverlayLogCount = 5;
        private const float DistantTeleportFadeThreshold = 100f;
        private const int TransitionFadeMs = 350;
        private const int MaxCollisionWaitMs = 600;

        private readonly EvoVLogger _logger;
        private readonly ConfigStore _configStore;
        private readonly EvoVConfig _config;
        private readonly ProfileStore _profileStore;
        private readonly StorySnapshot _storySnapshot;
        private readonly TickScheduler _scheduler;
        private readonly AppearanceService _appearanceService;
        private readonly WalletIsolationService _walletService;
        private readonly SurvivalStateService _survivalState;
        private readonly NpcBrainModule _npcBrainModule;
        private readonly ObjectPool _pool;
        private readonly CreatorCameraController _cameraController;
        private readonly CharacterCreatorMenu _creatorMenu;
        private readonly SurvivalHud _survivalHud;
        private readonly EvoVMainMenu _mainMenu;
        private readonly Stopwatch _sessionStopwatch;

        private bool _isSandboxActive;
        private bool _isAborting;
        private bool _recoveredStartupCashBackup;
        private Action _pendingPostMenuAction;
        private string _cachedToggleKeyRaw;
        private Keys _cachedToggleKey = Keys.F7;

        public EvoVScript()
        {
            string storageRoot = StoragePathResolver.ResolveStorageRoot(
                AppDomain.CurrentDomain.BaseDirectory,
                typeof(EvoVScript).Assembly.Location);
            string logPath = Path.Combine(storageRoot, "logs", "evov.log");
            string configPath = Path.Combine(storageRoot, "config.json");
            string profilesDir = Path.Combine(storageRoot, "characters");
            string cashBackupPath = Path.Combine(storageRoot, "story_cash_backup.json");

            _logger = new EvoVLogger(
                logPath,
                () => _config != null && _config.EnableDebugLog,
                maxFileSizeKbProvider: () => _config?.MaxLogFileSizeKb ?? 1024);
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

            _configStore = new ConfigStore(configPath, _logger);
            _config = _configStore.LoadOrCreate();
            _cachedToggleKeyRaw = _config.ToggleMenuKey;
            _cachedToggleKey = ParseToggleMenuKey(_config.ToggleMenuKey);

            _profileStore = new ProfileStore(profilesDir, _logger);
            _storySnapshot = new StorySnapshot();

            _scheduler = new TickScheduler((name, ex) =>
                _logger.Error("Scheduler:" + name, $"Module tick failed ({BuildDiagnosticContext()}).", ex));

            _appearanceService = new AppearanceService(_logger);
            _walletService = new WalletIsolationService(new StoryCashBackupStore(cashBackupPath, _logger), _logger);
            var storyIsolation = new StoryIsolationModule(
                _config,
                _logger,
                allowNaturalWanted: () => _npcBrainModule != null && _npcBrainModule.ShouldAllowNaturalWanted(),
                isProtectedBlipHandle: blipHandle => _npcBrainModule != null && _npcBrainModule.IsProtectedBlipHandle(blipHandle));
            var worldDensity = new WorldDensityModule(_config, _logger);
            _survivalState = new SurvivalStateService(_profileStore, _config, _logger, _walletService);
            var respawnManager = new RespawnManager(_survivalState, _appearanceService, _logger);
            var cashPickupModule = new PedCashPickupModule(_survivalState, _walletService, _logger);
            _npcBrainModule = new NpcBrainModule(
                _config,
                _survivalState,
                cashPickupModule,
                isCreatorOpen: () => _creatorMenu != null && _creatorMenu.IsOpen,
                isMenuOpen: () => _mainMenu != null && _mainMenu.IsOpen,
                _logger);

            _scheduler.Register(storyIsolation);
            _scheduler.Register(worldDensity);
            _scheduler.Register(respawnManager);
            _scheduler.Register(_survivalState);
            _scheduler.Register(cashPickupModule);
            _scheduler.Register(_npcBrainModule);

            _pool = new ObjectPool();
            _cameraController = new CreatorCameraController(_logger);
            _creatorMenu = new CharacterCreatorMenu(_pool, _appearanceService, _profileStore, _cameraController, _logger);
            var driftGuard = new SandboxDriftGuardModule(
                _appearanceService,
                _survivalState,
                isSandboxActive: () => _isSandboxActive,
                isCreatorOpen: () => _creatorMenu.IsOpen,
                _logger);
            _scheduler.Register(driftGuard);
            _survivalHud = new SurvivalHud();
            _mainMenu = new EvoVMainMenu(
                _pool,
                _config,
                _configStore,
                _profileStore,
                _creatorMenu,
                _scheduler,
                _storySnapshot,
                _logger,
                isSandboxActive: () => _isSandboxActive,
                getActiveProfile: () => _survivalState.ActiveProfile,
                onEnterSandbox: () => QueuePostMenuAction(HandleEnterSandboxRequest),
                onExitSandbox: () => QueuePostMenuAction(() => ExitSandbox(skipAutoSave: false)),
                onActivateProfile: (profile, isNew) => QueuePostMenuAction(() => EnterSandbox(profile, isNew)),
                onOpenEditAppearance: HandleOpenEditAppearance,
                onBeforeNewCharacter: HandleBeforeNewCharacter,
                onCancelNewCharacter: HandleCancelNewCharacter,
                onRequestNewCharacter: () => QueuePostMenuAction(HandleNewCharacterRequest));

            _sessionStopwatch = Stopwatch.StartNew();

            Interval = 0;
            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += OnAborted;

            IReadOnlyList<CharacterProfile> existingProfiles = _profileStore.ListProfiles();
            _logger.Info(
                ComponentName,
                $"EvoV initialized (StorageRoot='{storageRoot}', ToggleKey={_cachedToggleKey}, Profiles={existingProfiles.Count}, DebugLog={_config.EnableDebugLog}).");
        }

        private void OnTick(object sender, EventArgs e)
        {
            try
            {
                if (!_recoveredStartupCashBackup && Game.Player?.Character != null && Game.Player.Character.Exists())
                {
                    _recoveredStartupCashBackup = true;
                    _walletService.RecoverPendingBackupIfPresent();
                }

                _pool.Process();
                _creatorMenu.Update();
                _mainMenu.Update();

                if (_pendingPostMenuAction != null)
                {
                    Action pending = _pendingPostMenuAction;
                    _pendingPostMenuAction = null;
                    pending();
                }

                // Pause sandbox module scheduling while creator preview ped is active so auto-save/respawn never touch it.
                if (_isSandboxActive)
                {
                    long nowMs = _sessionStopwatch.ElapsedMilliseconds;
                    if (_creatorMenu.IsOpen)
                    {
                        _npcBrainModule.NotifyCreatorPauseTick(nowMs);
                    }
                    else
                    {
                        _scheduler.Tick(nowMs);
                    }
                }

                _survivalHud.Draw(
                    _isSandboxActive,
                    _survivalState.ActiveProfile,
                    _config,
                    _scheduler.GetDiagnostics(),
                    _logger.GetRecentEntries(RecentOverlayLogCount),
                    _isSandboxActive ? _npcBrainModule.CurrentStatusSnapshot : null,
                    _isSandboxActive && !_creatorMenu.IsOpen && !_mainMenu.IsOpen ? _npcBrainModule.CurrentContextPrompt : null);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"OnTick failed ({BuildDiagnosticContext()}).", ex);
            }
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            try
            {
                Keys toggleKey = GetToggleMenuKey();
                if (e.KeyCode != toggleKey)
                {
                    return;
                }

                if (_cameraController.IsOpen && !_creatorMenu.IsOpen)
                {
                    _cameraController.Close();
                }

                _mainMenu.ToggleVisible();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"OnKeyDown failed ({BuildDiagnosticContext()}).", ex);
            }
        }

        private void OnAborted(object sender, EventArgs e)
        {
            _isAborting = true;
            bool wasCreatorOpen = _creatorMenu != null && _creatorMenu.IsOpen;
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;

            try
            {
                _creatorMenu.Dismiss(allowWait: false);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error dismissing CharacterCreatorMenu during abort.", ex);
            }

            try
            {
                _cameraController.Close();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error closing CreatorCameraController during abort.", ex);
            }

            try
            {
                _npcBrainModule?.OnSandboxExit();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error cleaning up NpcBrainModule during abort.", ex);
            }

            try
            {
                _pool.HideAll();
                _mainMenu.Close();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error hiding UI pool during abort.", ex);
            }

            try
            {
                Game.Player?.SetControlState(true);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error restoring player control state during abort.", ex);
            }

            try
            {
                if (_isSandboxActive)
                {
                    ExitSandbox(skipAutoSave: wasCreatorOpen);
                }
                else if (_storySnapshot.IsCaptured)
                {
                    RestoreStorySnapshot();
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"Error restoring world state during abort ({BuildDiagnosticContext()}).", ex);
            }

            _logger.Info(ComponentName, "EvoV script aborted cleanly.");
        }

        private void HandleNewCharacterRequest()
        {
            bool fadedOut = false;
            try
            {
                if (!_isAborting && IsRunning)
                {
                    GTA.UI.Screen.FadeOut(TransitionFadeMs);
                    Wait(TransitionFadeMs + 50);
                    fadedOut = true;
                }

                _mainMenu.BeginNewCharacterCreator();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"HandleNewCharacterRequest failed ({BuildDiagnosticContext()}).", ex);
                Notification.PostTicker("~r~EvoV: Failed to open Character Creator.", false);
            }
            finally
            {
                if (fadedOut && !GTA.UI.Screen.IsFadedIn && !GTA.UI.Screen.IsFadingIn)
                {
                    GTA.UI.Screen.FadeIn(TransitionFadeMs);
                }
            }
        }

        private void HandleEnterSandboxRequest()
        {
            try
            {
                CharacterProfile profile = ResolveInitialProfile();
                if (profile == null)
                {
                    Notification.PostTicker("~y~EvoV: No saved character profile found. Create a new character first.", false);
                    _mainMenu.Open();
                    return;
                }

                EnterSandbox(profile, isNewCharacter: false);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"HandleEnterSandboxRequest failed ({BuildDiagnosticContext()}).", ex);
                Notification.PostTicker("~r~EvoV: Failed to enter Sandbox mode.", false);
            }
        }

        private void HandleOpenEditAppearance(CharacterProfile active)
        {
            if (active == null)
            {
                return;
            }

            try
            {
                // Flush live gameplay state before entering creator preview so an abort never saves preview state.
                _survivalState.ForceAutoSave("pre-edit-appearance");

                _creatorMenu.OpenForEdit(
                    active,
                    updatedProfile =>
                    {
                        CharacterProfile target = updatedProfile ?? active;
                        if (!ReferenceEquals(_survivalState.ActiveProfile, target))
                        {
                            _survivalState.BindProfile(target);
                        }

                        _survivalState.ApplyLoadoutToPed();
                        _survivalState.ForceAutoSave("edit-appearance");
                        Notification.PostTicker("~g~EvoV: Character appearance updated.", false);
                    },
                    () =>
                    {
                        if (_isAborting)
                        {
                            return;
                        }

                        _survivalState.ApplyLoadoutToPed();
                        if (!_mainMenu.IsMenuReopenSuppressed)
                        {
                            _mainMenu.Open();
                        }
                    });
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"HandleOpenEditAppearance failed ({BuildDiagnosticContext()}).", ex);
                Notification.PostTicker("~r~EvoV: Failed to open character appearance editor.", false);
            }
        }

        private void HandleBeforeNewCharacter()
        {
            try
            {
                if (_isSandboxActive)
                {
                    _survivalState.ForceAutoSave("pre-new-character");
                    return;
                }

                if (!_storySnapshot.IsCaptured)
                {
                    CaptureStorySnapshot();
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"HandleBeforeNewCharacter failed ({BuildDiagnosticContext()}).", ex);
            }
        }

        private void HandleCancelNewCharacter()
        {
            if (_isAborting)
            {
                return;
            }

            try
            {
                if (_isSandboxActive)
                {
                    CharacterProfile active = _survivalState.ActiveProfile;
                    if (active != null)
                    {
                        if (_appearanceService.SwitchToFreemodeAndApply(active))
                        {
                            TeleportPedToProfileSpawn(active);
                            _survivalState.ApplyLoadoutToPed();
                        }
                        else
                        {
                            _logger.Warn(ComponentName, $"Failed to restore active Sandbox profile '{active.Id}' after cancelling creator.");
                        }
                    }

                    return;
                }

                if (_storySnapshot.IsCaptured)
                {
                    RestoreStorySnapshot();
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"HandleCancelNewCharacter failed ({BuildDiagnosticContext()}).", ex);
            }
        }

        private void EnterSandbox(CharacterProfile profile, bool isNewCharacter)
        {
            if (profile == null)
            {
                _logger.Warn(ComponentName, "EnterSandbox called with null profile.");
                return;
            }

            bool wasSandboxActive = _isSandboxActive;

            try
            {
                if (wasSandboxActive)
                {
                    // Avoid overwriting the previous profile with the temporary creator preview ped.
                    if (!isNewCharacter)
                    {
                        _survivalState.ForceAutoSave("switch-profile");
                    }
                }
                else if (!_storySnapshot.IsCaptured && !CaptureStorySnapshot())
                {
                    Notification.PostTicker("~r~EvoV: Unable to snapshot Story Mode player state.", false);
                    return;
                }

                bool didFadeOut = GTA.UI.Screen.IsFadedOut || GTA.UI.Screen.IsFadingOut;
                Ped currentPed = Game.Player?.Character;
                if (!didFadeOut && !_isAborting && IsRunning && currentPed != null && currentPed.Exists())
                {
                    float distSq = Vector3.DistanceSquared(
                        currentPed.Position,
                        new Vector3(profile.SpawnX, profile.SpawnY, profile.SpawnZ));
                    if (isNewCharacter || distSq > DistantTeleportFadeThreshold * DistantTeleportFadeThreshold)
                    {
                        GTA.UI.Screen.FadeOut(TransitionFadeMs);
                        Wait(TransitionFadeMs + 50);
                        didFadeOut = true;
                    }
                }

                if (!wasSandboxActive)
                {
                    _walletService.EnterSandboxWallet(profile.Cash, _storySnapshot.ModelHash);
                }

                if (!_appearanceService.SwitchToFreemodeAndApply(profile))
                {
                    if (didFadeOut && !GTA.UI.Screen.IsFadedIn)
                    {
                        GTA.UI.Screen.FadeIn(TransitionFadeMs);
                    }

                    _logger.Error(ComponentName, $"Failed to switch to freemode model for profile '{profile.Id}'.");
                    Notification.PostTicker("~r~EvoV: Failed to load freemode character model.", false);

                    if (!wasSandboxActive && _storySnapshot.IsCaptured)
                    {
                        RestoreStorySnapshot();
                    }

                    if (!wasSandboxActive)
                    {
                        _walletService.ExitSandboxWallet();
                    }

                    return;
                }

                TeleportPedToProfileSpawn(profile);
                if (didFadeOut)
                {
                    WaitForCollisionLoad(Game.Player?.Character, MaxCollisionWaitMs);
                    GTA.UI.Screen.FadeIn(TransitionFadeMs);
                }

                if (wasSandboxActive)
                {
                    _npcBrainModule?.OnSandboxExit();
                    EvoVNatives.ClearPlayerWantedLevel();
                    _npcBrainModule?.OnSandboxEnter();
                    _walletService.PushProfileCash(profile.Cash);
                }

                _survivalState.BindProfile(profile);
                _survivalState.ApplyLoadoutToPed();

                if (!wasSandboxActive)
                {
                    EvoVNatives.ClearPlayerWantedLevel();
                    _isSandboxActive = true;
                    _scheduler.NotifySandboxEnter();
                }

                PersistLastActiveProfileId(profile.Id);

                string action = wasSandboxActive
                    ? (isNewCharacter ? "Created and switched to" : "Switched to")
                    : "Entered Sandbox as";
                _logger.Info(ComponentName, $"{action} profile '{profile.Id}' ({profile.Name}, New={isNewCharacter}).");
                Notification.PostTicker($"~g~EvoV: {action} {profile.Name}.", false);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"EnterSandbox failed for profile '{profile.Id}' ({BuildDiagnosticContext()}).", ex);
                Notification.PostTicker("~r~EvoV: Error entering Sandbox mode. Check logs/evov.log.", false);

                if (!wasSandboxActive)
                {
                    _isSandboxActive = false;
                    if (_storySnapshot.IsCaptured)
                    {
                        RestoreStorySnapshot();
                    }

                    _walletService.ExitSandboxWallet();
                }
            }
        }

        private void ExitSandbox(bool skipAutoSave = false)
        {
            if (!_isSandboxActive)
            {
                if (_storySnapshot.IsCaptured)
                {
                    RestoreStorySnapshot();
                }

                return;
            }

            if (!skipAutoSave)
            {
                try
                {
                    _survivalState.ForceAutoSave("exit-sandbox");
                }
                catch (Exception ex)
                {
                    _logger.Error(ComponentName, $"Failed to flush auto-save while exiting Sandbox ({BuildDiagnosticContext()}).", ex);
                }
            }

            _isSandboxActive = false;

            try
            {
                _scheduler.NotifySandboxExit();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error notifying scheduler on Sandbox exit.", ex);
            }

            _survivalState.BindProfile(null);

            try
            {
                EvoVNatives.ClearPlayerWantedLevel();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error clearing wanted level on Sandbox exit.", ex);
            }

            RestoreStorySnapshot();

            try
            {
                _walletService.ExitSandboxWallet();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error restoring Story Mode cash on Sandbox exit.", ex);
            }

            if (!GTA.UI.Screen.IsFadedIn && !GTA.UI.Screen.IsFadingIn)
            {
                GTA.UI.Screen.FadeIn(250);
            }

            _logger.Info(ComponentName, "Exited Sandbox Mode and restored Story Mode.");
            Notification.PostTicker("~b~EvoV: Returned to Story Mode.", false);
        }

        private void QueuePostMenuAction(Action action)
        {
            _pendingPostMenuAction = action;
        }

        private void WaitForCollisionLoad(Ped ped, int timeoutMs)
        {
            if (ped == null || !ped.Exists() || !IsRunning || _isAborting)
            {
                return;
            }

            long start = _sessionStopwatch.ElapsedMilliseconds;
            while (IsRunning && !_isAborting && ped.Exists() && !EvoVNatives.HasCollisionLoadedAroundEntity(ped.Handle))
            {
                if (_sessionStopwatch.ElapsedMilliseconds - start >= timeoutMs)
                {
                    break;
                }

                Wait(50);
            }
        }

        private bool CaptureStorySnapshot()
        {
            if (_isSandboxActive || _storySnapshot.IsCaptured)
            {
                return _storySnapshot.IsCaptured;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                _logger.Warn(ComponentName, "Cannot capture StorySnapshot: player character ped does not exist.");
                return false;
            }

            Vector3 pos = ped.Position;
            _storySnapshot.Capture(
                ped.Model.Hash,
                pos.X,
                pos.Y,
                pos.Z,
                ped.Heading,
                ped.Health,
                ped.Armor);

            _logger.Info(
                ComponentName,
                $"Captured StorySnapshot (model=0x{_storySnapshot.ModelHash:X8}, pos=({_storySnapshot.X:F1}, {_storySnapshot.Y:F1}, {_storySnapshot.Z:F1}), hp={_storySnapshot.Health}, armor={_storySnapshot.Armor}).");
            return true;
        }

        private void RestoreStorySnapshot()
        {
            if (!_storySnapshot.IsCaptured)
            {
                return;
            }

            try
            {
                var snapshotModel = new Model(_storySnapshot.ModelHash);
                if (!snapshotModel.IsInCdImage || !snapshotModel.IsPed)
                {
                    _logger.Warn(ComponentName, $"StorySnapshot model 0x{_storySnapshot.ModelHash:X8} is invalid or missing from CD image.");
                }
                else if (_isAborting || !IsRunning)
                {
                    // Script.Yield()/Wait() throws outside an active script loop, so never call Model.Request(int) during abort.
                    if (snapshotModel.IsLoaded || EvoVNatives.HasModelLoaded(_storySnapshot.ModelHash))
                    {
                        int playerId = Game.Player != null ? Game.Player.Handle : EvoVNatives.GetPlayerId();
                        EvoVNatives.SetPlayerModel(playerId, _storySnapshot.ModelHash);
                        EvoVNatives.SetModelAsNoLongerNeeded(_storySnapshot.ModelHash);
                    }
                    else
                    {
                        EvoVNatives.RequestModel(_storySnapshot.ModelHash);
                        _logger.Warn(
                            ComponentName,
                            $"StorySnapshot model 0x{_storySnapshot.ModelHash:X8} was unloaded during abort; issued non-blocking REQUEST_MODEL without yielding.");
                    }
                }
                else if (Game.Player == null || !Game.Player.ChangeModel(snapshotModel))
                {
                    _logger.Warn(ComponentName, $"Game.Player.ChangeModel failed while restoring StorySnapshot model 0x{_storySnapshot.ModelHash:X8}.");
                }

                Ped ped = Game.Player?.Character;
                if (ped != null && ped.Exists())
                {
                    EvoVNatives.ClearPedTasksImmediately(ped.Handle);
                    EvoVNatives.RequestCollisionAtCoord(_storySnapshot.X, _storySnapshot.Y, _storySnapshot.Z);
                    EvoVNatives.SetEntityCoordsNoOffset(ped.Handle, _storySnapshot.X, _storySnapshot.Y, _storySnapshot.Z);
                    EvoVNatives.SetEntityHeading(ped.Handle, _storySnapshot.Heading);

                    if (_storySnapshot.Health > 0)
                    {
                        int targetMaxHealth = Math.Max(ped.MaxHealth, _storySnapshot.Health);
                        if (ped.MaxHealth < targetMaxHealth)
                        {
                            ped.MaxHealth = targetMaxHealth;
                        }

                        EvoVNatives.SetEntityHealth(ped.Handle, _storySnapshot.Health);
                    }

                    int maxArmor = Math.Max(0, Game.Player != null ? Game.Player.MaxArmor : 100);
                    int targetArmor = Math.Max(0, _storySnapshot.Armor);
                    if (maxArmor > 0 && targetArmor > maxArmor)
                    {
                        targetArmor = maxArmor;
                    }

                    ped.Armor = targetArmor;
                }
                else
                {
                    _logger.Warn(ComponentName, "Player character ped unavailable while restoring StorySnapshot position and vitals.");
                }

                _logger.Info(ComponentName, $"Restored StorySnapshot (model=0x{_storySnapshot.ModelHash:X8}).");
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"RestoreStorySnapshot failed ({BuildDiagnosticContext()}).", ex);
            }
            finally
            {
                _storySnapshot.Clear();
            }
        }

        private CharacterProfile ResolveInitialProfile()
        {
            if (!string.IsNullOrWhiteSpace(_config.LastActiveProfileId))
            {
                CharacterProfile last = _profileStore.LoadProfile(_config.LastActiveProfileId);
                if (last != null)
                {
                    return last;
                }
            }

            IReadOnlyList<CharacterProfile> profiles = _profileStore.ListProfiles();
            return profiles.Count > 0 ? profiles[0] : null;
        }

        private void PersistLastActiveProfileId(string profileId)
        {
            string safeId = profileId ?? string.Empty;
            if (string.Equals(_config.LastActiveProfileId, safeId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _config.LastActiveProfileId = safeId;
            try
            {
                _configStore.Save(_config);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Failed to persist LastActiveProfileId to config.json.", ex);
            }
        }

        private static void TeleportPedToProfileSpawn(CharacterProfile profile)
        {
            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return;
            }

            EvoVNatives.ClearPedTasksImmediately(ped.Handle);
            EvoVNatives.RequestCollisionAtCoord(profile.SpawnX, profile.SpawnY, profile.SpawnZ);
            EvoVNatives.SetEntityCoordsNoOffset(ped.Handle, profile.SpawnX, profile.SpawnY, profile.SpawnZ);
            EvoVNatives.SetEntityHeading(ped.Handle, profile.SpawnHeading);
        }

        private Keys GetToggleMenuKey()
        {
            string configured = _config?.ToggleMenuKey;
            if (!string.Equals(configured, _cachedToggleKeyRaw, StringComparison.Ordinal))
            {
                _cachedToggleKeyRaw = configured;
                _cachedToggleKey = ParseToggleMenuKey(configured);
            }

            return _cachedToggleKey;
        }

        private static Keys ParseToggleMenuKey(string rawKey)
        {
            if (!string.IsNullOrWhiteSpace(rawKey)
                && Enum.TryParse(rawKey.Trim(), ignoreCase: true, out Keys parsed)
                && parsed != Keys.None)
            {
                return parsed;
            }

            return Keys.F7;
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            try
            {
                string context = BuildDiagnosticContext();
                if (e.ExceptionObject is Exception ex)
                {
                    _logger.Error(ComponentName, $"Unhandled AppDomain exception (IsTerminating={e.IsTerminating}; {context}).", ex);
                }
                else
                {
                    _logger.Error(ComponentName, $"Unhandled AppDomain non-exception object: {e.ExceptionObject} (IsTerminating={e.IsTerminating}; {context}).");
                }
            }
            catch
            {
                // Never throw from an unhandled exception observer.
            }
        }

        private string BuildDiagnosticContext()
        {
            string profileId = _survivalState?.ActiveProfile?.Id ?? "none";
            bool creatorOpen = _creatorMenu != null && _creatorMenu.IsOpen;
            bool cameraOpen = _cameraController != null && _cameraController.IsOpen;
            bool snapshotCaptured = _storySnapshot != null && _storySnapshot.IsCaptured;

            string pedInfo = "Ped=unavailable";
            try
            {
                Ped ped = Game.Player?.Character;
                if (ped != null && ped.Exists())
                {
                    pedInfo = $"PedHandle={ped.Handle}, Model=0x{ped.Model.Hash:X8}, Alive={ped.IsAlive}";
                }
            }
            catch
            {
                pedInfo = "Ped=unreadable";
            }

            return $"Sandbox={_isSandboxActive}, Profile={profileId}, Snapshot={snapshotCaptured}, Creator={creatorOpen}, Camera={cameraOpen}, {pedInfo}";
        }
    }
}
