using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using EvoV.AI;
using EvoV.Banking;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.Fishing;
using EvoV.GameBridge;
using EvoV.Interiors;
using EvoV.Inventory;
using EvoV.Persistence;
using EvoV.Phone;
using EvoV.Sandbox;
using EvoV.Shops;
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
    public sealed partial class EvoVScript : Script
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
        private readonly SurvivalNeedsModule _survivalNeedsModule;
        private readonly InventoryService _inventoryService;
        private readonly RespawnManager _respawnManager;
        private readonly PedCashPickupModule _cashPickupModule;
        private readonly NpcBrainModule _npcBrainModule;
        private readonly NpcCarryModule _npcCarryModule;
        private readonly NpcLootModule _npcLootModule;
        private readonly NpcInteractionModule _npcInteractionModule;
        private readonly InteriorModule _interiorModule;
        private readonly StashModule _stashModule;
        private readonly PropertyModule _propertyModule;
        private readonly ShopModule _shopModule;
        private readonly FishingModule _fishingModule;
        private readonly PhoneModule _phoneModule;
        private readonly BankingModule _bankingModule;
        private readonly PlayerWeaponAnimModule _playerWeaponAnimModule;
        private readonly ObjectPool _pool;
        private readonly CreatorCameraController _cameraController;
        private readonly CharacterCreatorMenu _creatorMenu;
        private readonly SurvivalHud _survivalHud;
        private readonly EvoVMainMenu _mainMenu;
        private readonly DevDoorLockRegistry _devDoorLocks = new DevDoorLockRegistry();
        private readonly Stopwatch _sessionStopwatch;

        private bool _isSandboxActive;
        private bool _isAborting;
        private bool _recoveredStartupCashBackup;
        private Action _pendingPostMenuAction;
        private string _cachedToggleKeyRaw;
        private Keys _cachedToggleKey = Keys.F7;
        private string _cachedRestrainKeyRaw;
        private Keys _cachedRestrainKey = Keys.T;
        private string _cachedInventoryKeyRaw;
        private Keys _cachedInventoryKey = Keys.I;
        private string _cachedPhoneKeyRaw;
        private Keys _cachedPhoneKey = Keys.P;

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
            _cachedToggleKey = ParseKey(_config.ToggleMenuKey, Keys.F7);
            _cachedRestrainKeyRaw = _config.RestrainKey;
            _cachedRestrainKey = ParseKey(_config.RestrainKey, Keys.T);
            _cachedInventoryKeyRaw = _config.InventoryToggleKey;
            _cachedInventoryKey = ParseKey(_config.InventoryToggleKey, Keys.I);
            _cachedPhoneKeyRaw = _config.PhoneToggleKey;
            _cachedPhoneKey = ParseKey(_config.PhoneToggleKey, Keys.P);

            _profileStore = new ProfileStore(profilesDir, _logger);
            _storySnapshot = new StorySnapshot();
            WalletIsolationService.DefaultStatStore = () => NativeStatStore.Instance;

            _walletService = new WalletIsolationService(new StoryCashBackupStore(cashBackupPath, _logger), _logger);
            _survivalState = new SurvivalStateService(_profileStore, _config, _logger, _walletService);
            var inventoryStore = new InventoryStore(profilesDir, _logger);
            var itemCatalog = new ItemDefCatalog(storageRoot, _logger);
            _inventoryService = new InventoryService(
                inventoryStore,
                itemCatalog,
                _survivalState,
                _config,
                _logger,
                isBlocked: () => (_creatorMenu != null && _creatorMenu.IsOpen) || (_mainMenu != null && _mainMenu.IsOpen) || (_shopModule != null && _shopModule.IsOpen) || (_fishingModule != null && _fishingModule.IsActive) || (_stashModule != null && _stashModule.IsOpen) || (_npcCarryModule != null && (_npcCarryModule.IsCarrying || _npcCarryModule.IsMenuOpen || _npcCarryModule.IsPostActionGraceActive)),
                walletService: _walletService,
                isExternalHudBlocked: () => (_npcLootModule != null && _npcLootModule.IsOpen) || (_shopModule != null && _shopModule.IsOpen) || (_fishingModule != null && _fishingModule.IsReeling) || (_stashModule != null && _stashModule.IsOpen),
                isExternalProgressActive: () => _npcLootModule != null && _npcLootModule.IsSearching);
            _walletService.BindCashBridge(
                () => _inventoryService.GetCashTotal(),
                (delta, reason) => _inventoryService.ApplyCashDelta(delta, reason));

            _scheduler = new TickScheduler((name, ex) =>
                _logger.Error("Scheduler:" + name, $"Module tick failed ({BuildDiagnosticContext()}).", ex));

            _appearanceService = new AppearanceService(_logger);
            var storyIsolation = new StoryIsolationModule(
                _config,
                _logger,
                allowNaturalWanted: () => _npcBrainModule != null && _npcBrainModule.ShouldAllowNaturalWanted(),
                isProtectedBlipHandle: blipHandle =>
                    (_npcBrainModule != null && _npcBrainModule.IsProtectedBlipHandle(blipHandle)) ||
                    (_npcInteractionModule != null && _npcInteractionModule.IsProtectedBlipHandle(blipHandle)) ||
                    (_interiorModule != null && _interiorModule.IsProtectedBlipHandle(blipHandle)) ||
                    (_shopModule != null && _shopModule.IsProtectedBlipHandle(blipHandle)) ||
                    (_fishingModule != null && _fishingModule.IsProtectedBlipHandle(blipHandle)));
            var worldDensity = new WorldDensityModule(_config, _logger);
            _respawnManager = new RespawnManager(_survivalState, _appearanceService, _logger, () => _inventoryService);
            _cashPickupModule = new PedCashPickupModule(_survivalState, _walletService, _logger);
            _npcBrainModule = new NpcBrainModule(
                _config,
                _survivalState,
                _cashPickupModule,
                isCreatorOpen: () => _creatorMenu != null && _creatorMenu.IsOpen,
                isMenuOpen: () => _mainMenu != null && _mainMenu.IsOpen,
                _logger);

            _scheduler.Register(storyIsolation);
            _scheduler.Register(worldDensity);
            _scheduler.Register(_respawnManager);
            _scheduler.Register(_survivalState);

            _survivalNeedsModule = new SurvivalNeedsModule(
                _config,
                _survivalState,
                isBlocked: () =>
                    (_creatorMenu != null && _creatorMenu.IsOpen) ||
                    (_mainMenu != null && _mainMenu.IsOpen) ||
                    Game.IsPaused,
                _logger);
            _scheduler.Register(_survivalNeedsModule);

            _scheduler.Register(_cashPickupModule);
            _scheduler.Register(_npcBrainModule);

            _npcCarryModule = new NpcCarryModule(
                _config,
                _npcBrainModule.Registry,
                isMenuOpen: () => _mainMenu != null && _mainMenu.IsOpen,
                isCreatorOpen: () => _creatorMenu != null && _creatorMenu.IsOpen,
                _logger,
                isExternalUiBlocked: () =>
                    (_inventoryService != null && _inventoryService.IsOpen) ||
                    (_npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching)) ||
                    (_interiorModule != null && (_interiorModule.IsTransitioning || _interiorModule.IsUnitPickerOpen)) ||
                    (_shopModule != null && _shopModule.IsOpen) ||
                    (_fishingModule != null && _fishingModule.IsActive) ||
                    (_stashModule != null && _stashModule.IsOpen) ||
                    (_phoneModule != null && _phoneModule.IsOpen) ||
                    (_bankingModule != null && _bankingModule.IsOpen) ||
                    (_npcInteractionModule != null && _npcInteractionModule.IsOpen));
            _scheduler.Register(_npcCarryModule);

            _npcLootModule = new NpcLootModule(
                _npcBrainModule.Registry,
                _inventoryService,
                itemCatalog,
                _npcBrainModule,
                isMenuOpen: () => _mainMenu != null && _mainMenu.IsOpen,
                isCreatorOpen: () => _creatorMenu != null && _creatorMenu.IsOpen,
                isCarrying: () => _npcCarryModule != null && _npcCarryModule.IsCarrying,
                logger: _logger,
                deferSurrenderedPromptToInteraction: true);
            _scheduler.Register(_npcLootModule);

            _interiorModule = new InteriorModule(
                _config,
                isBlocked: () =>
                    (_creatorMenu != null && _creatorMenu.IsOpen) ||
                    (_mainMenu != null && _mainMenu.IsOpen) ||
                    (_inventoryService != null && _inventoryService.IsOpen) ||
                    (_npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching)) ||
                    (_shopModule != null && _shopModule.IsOpen) ||
                    (_stashModule != null && _stashModule.IsOpen),
                logger: _logger,
                getPropertyAccess: id => _propertyModule != null ? _propertyModule.GetAccessStatus(id) : PropertyAccessStatus.Locked,
                onExitedInterior: id => _propertyModule?.HandleInteriorExited(id),
                onActiveInteriorChanged: id =>
                {
                    CharacterProfile activeProfile = _survivalState?.ActiveProfile;
                    if (activeProfile != null)
                    {
                        activeProfile.ActiveInteriorId = id ?? string.Empty;
                        _survivalState.ForceAutoSave("interior-state");
                    }
                },
                isProtectedPed: handle =>
                    (_npcInteractionModule != null && _npcInteractionModule.IsProtectedCompanion(handle)) ||
                    (_npcBrainModule != null && _npcBrainModule.IsPedProtectedInSafehouse(handle)),
                getFollowingCompanionHandles: () => _npcInteractionModule != null
                    ? _npcInteractionModule.GetFollowingCompanionHandles()
                    : Array.Empty<int>());
            _scheduler.Register(_interiorModule);

            var stashStore = new StashStore(profilesDir, _logger);
            _stashModule = new StashModule(
                _interiorModule,
                _inventoryService,
                itemCatalog,
                _survivalState,
                stashStore,
                isBlocked: () =>
                    (_creatorMenu != null && _creatorMenu.IsOpen) ||
                    (_mainMenu != null && _mainMenu.IsOpen) ||
                    (_inventoryService != null && _inventoryService.IsOpen) ||
                    (_npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching)) ||
                    (_interiorModule != null && (_interiorModule.IsTransitioning || _interiorModule.IsUnitPickerOpen)) ||
                    (_shopModule != null && _shopModule.IsOpen) ||
                    (_fishingModule != null && _fishingModule.IsActive) ||
                    (_phoneModule != null && _phoneModule.IsOpen),
                logger: _logger,
                getPropertyAccess: id => _propertyModule != null ? _propertyModule.GetAccessStatus(id) : PropertyAccessStatus.Locked);
            _scheduler.Register(_stashModule);

            var propertyStore = new PropertyStore(profilesDir, _logger);
            _propertyModule = new PropertyModule(
                propertyStore,
                _survivalState,
                _inventoryService,
                _interiorModule,
                _stashModule,
                phoneServiceProvider: () => _phoneModule?.Service,
                logger: _logger);
            _scheduler.Register(_propertyModule);

            var shopRobberyStore = new ShopRobberyStore(profilesDir, _logger);
            var shopBusinessStore = new ShopBusinessStore(profilesDir, _logger);
            _shopModule = new ShopModule(
                _inventoryService,
                itemCatalog,
                _survivalState,
                shopRobberyStore,
                isBlocked: () =>
                    (_creatorMenu != null && _creatorMenu.IsOpen) ||
                    (_mainMenu != null && _mainMenu.IsOpen) ||
                    (_inventoryService != null && _inventoryService.IsOpen) ||
                    (_npcCarryModule != null && (_npcCarryModule.IsCarrying || _npcCarryModule.IsMenuOpen)) ||
                    (_npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching)) ||
                    (_interiorModule != null && (_interiorModule.IsTransitioning || _interiorModule.IsUnitPickerOpen)) ||
                    (_stashModule != null && _stashModule.IsOpen),
                onReportRobberyAlarm: (nowMs, storePos, lethal) =>
                    _npcBrainModule?.ReportStoreRobberyAlarm(nowMs, storePos, lethal),
                logger: _logger,
                storageRoot: storageRoot,
                onDepositBankWage: (amount, txTitle) =>
                {
                    CharacterProfile profile = _survivalState?.ActiveProfile;
                    if (profile == null || amount <= 0)
                    {
                        return false;
                    }

                    long next = (long)Math.Max(0, profile.BankBalance) + amount;
                    profile.BankBalance = (int)Math.Min(int.MaxValue, next);
                    _survivalState.ForceAutoSave("cashier-shift-wage");
                    if (_phoneModule?.Service != null && !string.IsNullOrWhiteSpace(txTitle))
                    {
                        _phoneModule.Service.RecordTransaction(txTitle, amount, isBankAccount: true);
                    }

                    return true;
                },
                devDoorLocks: _devDoorLocks,
                onRecordBankTransaction: (txTitle, delta) =>
                {
                    if (_phoneModule?.Service != null && !string.IsNullOrWhiteSpace(txTitle))
                    {
                        _phoneModule.Service.RecordTransaction(txTitle, delta, isBankAccount: true);
                    }
                },
                businessStore: shopBusinessStore,
                phoneServiceProvider: () => _phoneModule?.Service,
                registerNpcIdentity: (pedHandle, overrideName, overrideOccupation) =>
                    _npcInteractionModule != null
                        ? _npcInteractionModule.RegisterOrResolvePedIdentity(pedHandle, overrideName, overrideOccupation)
                        : overrideName,
                unregisterNpcIdentity: pedHandle => _npcInteractionModule?.UnregisterPedIdentity(pedHandle));
            _scheduler.Register(_shopModule);

            var fishingStatsStore = new FishingStatsStore(profilesDir, _logger);
            _fishingModule = new FishingModule(
                _inventoryService,
                itemCatalog,
                _survivalState,
                fishingStatsStore,
                isBlocked: () =>
                    (_creatorMenu != null && _creatorMenu.IsOpen) ||
                    (_mainMenu != null && _mainMenu.IsOpen) ||
                    (_inventoryService != null && _inventoryService.IsOpen) ||
                    (_npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching)) ||
                    (_interiorModule != null && (_interiorModule.IsTransitioning || _interiorModule.IsUnitPickerOpen)) ||
                    (_shopModule != null && _shopModule.IsOpen) ||
                    (_stashModule != null && _stashModule.IsOpen),
                onReportIllegalSale: (nowMs, pos, lethal) =>
                    _npcBrainModule?.ReportStoreRobberyAlarm(nowMs, pos, lethal),
                logger: _logger,
                storageRoot: storageRoot,
                onRecordBankTransaction: (txTitle, delta) =>
                {
                    if (_phoneModule?.Service != null && !string.IsNullOrWhiteSpace(txTitle))
                    {
                        _phoneModule.Service.RecordTransaction(txTitle, delta, isBankAccount: true);
                    }
                });
            _scheduler.Register(_fishingModule);

            var phoneStore = new PhoneStore(profilesDir, _logger);
            _phoneModule = new PhoneModule(
                _config,
                _survivalState,
                phoneStore,
                isBlocked: () =>
                    (_creatorMenu != null && _creatorMenu.IsOpen) ||
                    (_mainMenu != null && _mainMenu.IsOpen) ||
                    (_inventoryService != null && _inventoryService.IsOpen) ||
                    (_npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching)) ||
                    (_interiorModule != null && (_interiorModule.IsTransitioning || _interiorModule.IsUnitPickerOpen)) ||
                    (_shopModule != null && _shopModule.IsOpen) ||
                    (_fishingModule != null && _fishingModule.IsActive) ||
                    (_stashModule != null && _stashModule.IsOpen) ||
                    (_bankingModule != null && _bankingModule.IsOpen),
                logger: _logger,
                propertyModuleProvider: () => _propertyModule,
                hasPhoneProvider: () => _inventoryService != null && _inventoryService.Inventory.GetTotalAmount("phone") > 0,
                storageRoot: storageRoot,
                shopBusinessServiceProvider: () => _shopModule?.BusinessService,
                openBusinessRemotePortalHandler: storeId => _shopModule != null && _shopModule.TryOpenRemotePortal(storeId));
            _scheduler.Register(_phoneModule);

            var bankingStore = new BankingStore(profilesDir, _logger);
            _bankingModule = new BankingModule(
                bankingStore,
                _survivalState,
                _inventoryService,
                _phoneModule,
                isBlocked: () =>
                    (_creatorMenu != null && _creatorMenu.IsOpen) ||
                    (_mainMenu != null && _mainMenu.IsOpen) ||
                    (_inventoryService != null && _inventoryService.IsOpen) ||
                    (_npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching)) ||
                    (_interiorModule != null && (_interiorModule.IsTransitioning || _interiorModule.IsUnitPickerOpen)) ||
                    (_shopModule != null && _shopModule.IsOpen) ||
                    (_fishingModule != null && _fishingModule.IsActive) ||
                    (_stashModule != null && _stashModule.IsOpen) ||
                    (_phoneModule != null && _phoneModule.IsOpen),
                logger: _logger);
            _scheduler.Register(_bankingModule);

            _npcInteractionModule = new NpcInteractionModule(
                _config,
                _npcBrainModule.Registry,
                _inventoryService,
                isBlocked: () =>
                    (_creatorMenu != null && _creatorMenu.IsOpen) ||
                    (_mainMenu != null && _mainMenu.IsOpen) ||
                    (_inventoryService != null && _inventoryService.IsOpen) ||
                    (_npcCarryModule != null && (_npcCarryModule.IsCarrying || _npcCarryModule.IsMenuOpen || _npcCarryModule.IsPostActionGraceActive)) ||
                    (_npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching)) ||
                    (_interiorModule != null && (_interiorModule.IsTransitioning || _interiorModule.IsUnitPickerOpen)) ||
                    (_shopModule != null && _shopModule.IsOpen) ||
                    (_fishingModule != null && _fishingModule.IsActive) ||
                    (_stashModule != null && _stashModule.IsOpen) ||
                    (_phoneModule != null && _phoneModule.IsOpen) ||
                    (_bankingModule != null && _bankingModule.IsOpen),
                hasHigherPriorityPrompt: () =>
                    !string.IsNullOrEmpty(_npcBrainModule?.CurrentContextPrompt) ||
                    (_npcCarryModule != null && _npcCarryModule.HasActivePrompt) ||
                    (_stashModule != null && _stashModule.HasActivePrompt) ||
                    (_interiorModule != null && _interiorModule.HasActivePrompt) ||
                    (_bankingModule != null && _bankingModule.HasActivePrompt) ||
                    (_shopModule != null && _shopModule.HasActivePrompt) ||
                    (_fishingModule != null && _fishingModule.HasActivePrompt),
                logger: _logger,
                phoneService: _phoneModule?.Service,
                checkPedHasPhone: ped => _npcLootModule == null || _npcLootModule.EnsurePedLootAndCheckHasPhone(ped),
                isLooting: () => _npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching),
                tryBeginFrisk: (playerPed, targetPed, nowMs) => _npcLootModule != null && _npcLootModule.TryBeginSearchPed(playerPed, targetPed, nowMs),
                getPlayerBankBalance: () => _survivalState?.ActiveProfile != null ? Math.Max(0, _survivalState.ActiveProfile.BankBalance) : 0,
                applyPlayerBankDelta: (delta, txTitle) =>
                {
                    CharacterProfile profile = _survivalState?.ActiveProfile;
                    if (!_isSandboxActive || profile == null || delta == 0)
                    {
                        return false;
                    }

                    long next = (long)Math.Max(0, profile.BankBalance) + delta;
                    if (next < 0L)
                    {
                        return false;
                    }

                    profile.BankBalance = (int)Math.Min(int.MaxValue, next);
                    _survivalState.ForceAutoSave("npc-trade-bank");
                    if (_phoneModule?.Service != null && !string.IsNullOrWhiteSpace(txTitle))
                    {
                        _phoneModule.Service.RecordTransaction(txTitle, delta, isBankAccount: true);
                    }

                    return true;
                },
                isInsidePlayerSafehouse: () =>
                {
                    if (_interiorModule == null || !_interiorModule.IsInsideInterior || _interiorModule.ActiveInterior == null || _propertyModule?.Service == null)
                    {
                        return false;
                    }

                    PropertyAccessStatus access = _propertyModule.Service.GetAccessStatus(_interiorModule.ActiveInterior.Id);
                    return access == PropertyAccessStatus.Owned || access == PropertyAccessStatus.Rented;
                },
                onIntimateRestCompleted: () =>
                {
                    CharacterProfile profile = _survivalState?.ActiveProfile;
                    if (!_isSandboxActive || profile == null)
                    {
                        return;
                    }

                    profile.Energy = Math.Min(100f, profile.Energy + NpcRelationshipEvaluator.IntimacyEnergyRestore);
                    profile.Health = Math.Min(200, profile.Health + NpcRelationshipEvaluator.IntimacyHealthRestore);
                    Ped playerPed = Game.Player?.Character;
                    if (playerPed != null && playerPed.Exists() && !playerPed.IsDead)
                    {
                        playerPed.Health = Math.Min(playerPed.MaxHealth, playerPed.Health + NpcRelationshipEvaluator.IntimacyHealthRestore);
                    }

                    _survivalState.ForceAutoSave("npc-intimate-rest");
                },
                tryToggleRestrain: () => _npcBrainModule?.ToggleRestrain(),
                tryToggleCarry: () => _npcCarryModule?.ToggleCarry(),
                isPedStoredInTrunk: handle => _npcCarryModule != null && _npcCarryModule.IsPedStoredInTrunk(handle),
                zoneHeatTracker: _npcBrainModule?.ZoneHeat,
                reportExtortionCrime: (nowMs, pos, victimHandle, zone, armed) =>
                    _npcBrainModule?.ReportExtortionOrHoldupCrime(nowMs, pos, victimHandle, zone, armed, updateGlobalCooldown: true),
                reportVictimPoliceCall: (nowMs, victimHandle, pos, zone) =>
                    _npcBrainModule?.ReportVictimPoliceCall(nowMs, victimHandle, pos, zone));
            if (_phoneModule != null)
            {
                _phoneModule.NpcContactCallHandler = _npcInteractionModule.TrySummonContact;
                _phoneModule.NpcContactPhoneChatHandler = _npcInteractionModule.HandlePhoneCallChatAsync;
                _phoneModule.NpcContactSmsHandler = _npcInteractionModule.HandlePhoneSmsAsync;
                _phoneModule.NpcContactOutcomeHandler = _npcInteractionModule.ApplyRemoteContactOutcome;
            _npcBrainModule.TryConsumeRestraintItem = () =>
            {
                if (_inventoryService == null) return null;
                string item = NpcRestrainSpec.SelectRestraintItem(
                    _inventoryService.Inventory.GetTotalAmount(NpcRestrainSpec.HandcuffsItemName),
                    _inventoryService.Inventory.GetTotalAmount(NpcRestrainSpec.RopeItemName));
                if (string.IsNullOrEmpty(item)) return null;
                if (!_inventoryService.Inventory.TryRemoveAmount(item, 1)) return null;
                _inventoryService.SaveNow("npc-restrain");
                return item;
            };
            _npcBrainModule.TryReturnRestraintItem = itemName =>
            {
                if (_inventoryService == null || string.IsNullOrEmpty(itemName)) return false;
                if (!_inventoryService.AddItem(itemName, 1)) return false;
                _inventoryService.SaveNow("npc-unrestrain");
                return true;
            };
            }
            _scheduler.Register(_npcInteractionModule);

            _playerWeaponAnimModule = new PlayerWeaponAnimModule(
                _logger,
                isPlayerBusy: IsPlayerBusyForWeaponAnims);
            _scheduler.Register(_playerWeaponAnimModule);
            _scheduler.Register(_inventoryService);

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
                onRequestNewCharacter: () => QueuePostMenuAction(HandleNewCharacterRequest),
                deleteInventory: profileId =>
                {
                    _inventoryService.DeleteProfile(profileId);
                    _stashModule.DeleteProfile(profileId);
                    _propertyModule.DeleteProfile(profileId);
                    _bankingModule.DeleteProfile(profileId);
                    _phoneModule.DeleteProfile(profileId);
                    _fishingModule.DeleteProfile(profileId);
                    _shopModule.DeleteProfile(profileId);
                },
                devAddCash: HandleDevAddCash,
                devResetCash: HandleDevResetCash,
                devAddBank: HandleDevAddBank,
                devGiveItem: HandleDevGiveItem,
                devGiveWeapon: HandleDevGiveWeapon,
                devRefillVitals: HandleDevRefillVitals,
                devClearInventory: HandleDevClearInventory,
                onDevModeChanged: HandleDevModeChanged,
                devDoorLocks: _devDoorLocks);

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

                string contextPrompt = null;
                if (_isSandboxActive && !_creatorMenu.IsOpen && !_mainMenu.IsOpen)
                {
                    contextPrompt = !string.IsNullOrEmpty(_npcBrainModule.CurrentContextPrompt)
                        ? _npcBrainModule.CurrentContextPrompt
                        : (!string.IsNullOrEmpty(_stashModule?.CurrentContextPrompt)
                            ? _stashModule.CurrentContextPrompt
                            : (!string.IsNullOrEmpty(_interiorModule.CurrentContextPrompt)
                                ? _interiorModule.CurrentContextPrompt
                                : (!string.IsNullOrEmpty(_bankingModule?.CurrentContextPrompt)
                                    ? _bankingModule.CurrentContextPrompt
                                    : (!string.IsNullOrEmpty(_shopModule?.CurrentContextPrompt)
                                        ? _shopModule.CurrentContextPrompt
                                        : (!string.IsNullOrEmpty(_fishingModule?.CurrentContextPrompt)
                                            ? _fishingModule.CurrentContextPrompt
                                            : _npcInteractionModule?.CurrentContextPrompt)))));
                }

                bool suppressStatusBars =
                    _creatorMenu.IsOpen ||
                    _mainMenu.IsOpen ||
                    (_inventoryService != null && _inventoryService.IsOpen) ||
                    (_npcLootModule != null && _npcLootModule.IsOpen) ||
                    (_stashModule != null && _stashModule.IsOpen) ||
                    (_bankingModule != null && _bankingModule.IsOpen) ||
                    (_shopModule != null && _shopModule.IsOpen) ||
                    (_fishingModule != null && _fishingModule.IsReeling);

                bool drawDebugOverlay = _config != null && _config.ShowDebugOverlay && !GTA.UI.Screen.IsFadedOut;
                _survivalHud.Draw(
                    _isSandboxActive,
                    _survivalState.ActiveProfile,
                    _config,
                    drawDebugOverlay ? _scheduler.GetDiagnostics() : null,
                    drawDebugOverlay ? _logger.GetRecentEntries(RecentOverlayLogCount) : null,
                    _isSandboxActive ? _npcBrainModule.CurrentStatusSnapshot : null,
                    contextPrompt,
                    suppressStatusBars);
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
                Keys restrainKey = GetRestrainKey();
                Keys inventoryKey = GetInventoryKey();
                Keys phoneKey = GetPhoneKey();

                if (inventoryKey == toggleKey)
                {
                    // Never shadow menu key; fall back to the documented default unless it is also toggleKey.
                    inventoryKey = Keys.I != toggleKey ? Keys.I : Keys.None;
                }

                if (restrainKey == toggleKey || restrainKey == inventoryKey)
                {
                    restrainKey = Keys.T != toggleKey ? Keys.T : Keys.None;
                }

                if (phoneKey == toggleKey || phoneKey == inventoryKey || phoneKey == restrainKey)
                {
                    phoneKey = Keys.P != toggleKey ? Keys.P : Keys.None;
                }

                // While typing free-text AI chat to an NPC or SMS/phone chat, capture all keyboard input
                // (including Esc to cancel typing) before global Esc or any EvoV hotkey (F7/I/P/G/T/1-5) can fire.
                if (_isSandboxActive && _npcInteractionModule != null && _npcInteractionModule.IsTypingChat)
                {
                    if (e.KeyCode == Keys.Escape)
                    {
                        EvoVNatives.DisableControlAction(0, (int)GTA.Control.FrontendPauseAlternate, true);
                    }

                    _npcInteractionModule.HandleKeyDown(e.KeyCode, e.Shift);
                    return;
                }

                if (_isSandboxActive && _phoneModule != null && _phoneModule.IsTypingInput)
                {
                    if (e.KeyCode == Keys.Escape)
                    {
                        EvoVNatives.DisableControlAction(0, (int)GTA.Control.FrontendPauseAlternate, true);
                    }

                    _phoneModule.HandleKeyDown(e.KeyCode, e.Shift);
                    return;
                }

                // Esc fallback: close whichever EvoV window is open before the game can
                // consume the key for its pause menu. Checked before toggle/action keys
                // so Esc always closes active windows first.
                if (e.KeyCode == Keys.Escape)
                {
                    bool handled = false;
                    if (_inventoryService != null && _inventoryService.IsOpen)
                    {
                        _inventoryService.Close();
                        handled = true;
                    }
                    else if (_inventoryService != null && _inventoryService.IsUsingItem)
                    {
                        _inventoryService.CancelActiveItemAction();
                        handled = true;
                    }

                    if (_npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching))
                    {
                        _npcLootModule.CloseFromKeybind();
                        handled = true;
                    }

                    if (_shopModule != null && _shopModule.IsOpen)
                    {
                        _shopModule.CloseFromKeybind();
                        handled = true;
                    }

                    if (_stashModule != null && _stashModule.IsOpen)
                    {
                        _stashModule.CloseFromKeybind();
                        handled = true;
                    }

                    if (_bankingModule != null && _bankingModule.IsOpen)
                    {
                        _bankingModule.CloseUi();
                        handled = true;
                    }

                    if (_npcInteractionModule != null && _npcInteractionModule.IsOpen)
                    {
                        _npcInteractionModule.CloseFromKeybind();
                        handled = true;
                    }

                    if (_npcCarryModule != null && _npcCarryModule.IsMenuOpen)
                    {
                        _npcCarryModule.CloseMenuFromKeybind();
                        handled = true;
                    }

                    if (_interiorModule != null && _interiorModule.IsUnitPickerOpen)
                    {
                        _interiorModule.CloseUnitPicker();
                        handled = true;
                    }

                    if (_phoneModule != null && _phoneModule.IsOpen)
                    {
                        _phoneModule.HandleKeyDown(Keys.Escape);
                        handled = true;
                    }

                    if (_mainMenu != null && _mainMenu.IsOpen)
                    {
                        _mainMenu.HandleEscape();
                        handled = true;
                    }

                    if (handled)
                    {
                        // The key is still down: keep the pause-alternate control disabled
                        // for this frame so the held Esc cannot open the game pause menu.
                        EvoVNatives.DisableControlAction(0, (int)GTA.Control.FrontendPauseAlternate, true);
                        return;
                    }
                }

                // Always let the menu toggle key win over action/hotbar binds so the user
                // can never be locked out of opening EvoV.
                if (e.KeyCode == toggleKey)
                {
                    if (_cameraController.IsOpen && !_creatorMenu.IsOpen)
                    {
                        _cameraController.Close();
                    }

                    _mainMenu.ToggleVisible();
                    _logger.Debug(ComponentName, $"F7 toggle handled ({BuildDiagnosticContext()}).");
                    return;
                }

                if (_isSandboxActive && _bankingModule != null && _bankingModule.IsOpen)
                {
                    if (_bankingModule.HandleKeyDown(e.KeyCode))
                    {
                        return;
                    }
                }

                if (inventoryKey != Keys.None && e.KeyCode == inventoryKey)
                {
                    if (_isSandboxActive
                        && !_creatorMenu.IsOpen
                        && !_mainMenu.IsOpen
                        && (_shopModule == null || !_shopModule.IsOpen)
                        && (_fishingModule == null || !_fishingModule.IsActive)
                        && (_stashModule == null || !_stashModule.IsOpen)
                        && (_bankingModule == null || !_bankingModule.IsOpen)
                        && (_interiorModule == null || !_interiorModule.IsUnitPickerOpen)
                        && (_npcInteractionModule == null || !_npcInteractionModule.IsOpen)
                        && (_npcLootModule == null || (!_npcLootModule.IsOpen && !_npcLootModule.IsSearching))
                        && (_npcCarryModule == null || (!_npcCarryModule.IsCarrying && !_npcCarryModule.IsMenuOpen)))
                    {
                        _phoneModule?.CloseFromKeybind();
                        _inventoryService?.Toggle();
                    }

                    return;
                }

                if (_isSandboxActive && _phoneModule != null && _phoneModule.IsOpen)
                {
                    if (phoneKey != Keys.None && e.KeyCode == phoneKey)
                    {
                        _phoneModule.ToggleFromKeybind();
                        return;
                    }

                    if (_phoneModule.HandleKeyDown(e.KeyCode, e.Shift))
                    {
                        return;
                    }
                }

                if (phoneKey != Keys.None && e.KeyCode == phoneKey)
                {
                    if (_isSandboxActive && (_bankingModule == null || !_bankingModule.IsOpen) && (_interiorModule == null || !_interiorModule.IsUnitPickerOpen))
                    {
                        _phoneModule?.ToggleFromKeybind();
                    }

                    return;
                }

                if (_isSandboxActive && _interiorModule != null && _interiorModule.IsUnitPickerOpen)
                {
                    if (_interiorModule.HandleKeyDown(e.KeyCode))
                    {
                        return;
                    }
                }

                if (_isSandboxActive && _npcInteractionModule != null && _npcInteractionModule.IsOpen)
                {
                    if (_npcInteractionModule.HandleKeyDown(e.KeyCode))
                    {
                        return;
                    }
                }

                if (_isSandboxActive
                    && !_creatorMenu.IsOpen
                    && !_mainMenu.IsOpen
                    && (_inventoryService == null || !_inventoryService.IsOpen)
                    && (_stashModule == null || !_stashModule.IsOpen)
                    && (_shopModule == null || !_shopModule.IsOpen)
                    && (_bankingModule == null || !_bankingModule.IsOpen)
                    && (_fishingModule == null || !_fishingModule.IsActive)
                    && (_npcInteractionModule == null || !_npcInteractionModule.IsOpen)
                    && (_npcCarryModule == null || (!_npcCarryModule.IsCarrying && !_npcCarryModule.IsMenuOpen && !_npcCarryModule.IsPostActionGraceActive))
                    && (_interiorModule == null || !_interiorModule.IsUnitPickerOpen))
                {
                    if (_npcInteractionModule != null && _npcInteractionModule.TryHandleVehicleTriggerKey(e.KeyCode))
                    {
                        return;
                    }

                    if (e.KeyCode == Keys.Tab && (_npcLootModule == null || !_npcLootModule.IsOpen))
                    {
                        _inventoryService?.TriggerHotbarPeek();
                        return;
                    }

                    switch (e.KeyCode)
                    {
                        case Keys.D1:
                        case Keys.NumPad1:
                            _inventoryService?.UseHotbar(0);
                            return;
                        case Keys.D2:
                        case Keys.NumPad2:
                            _inventoryService?.UseHotbar(1);
                            return;
                        case Keys.D3:
                        case Keys.NumPad3:
                            _inventoryService?.UseHotbar(2);
                            return;
                        case Keys.D4:
                        case Keys.NumPad4:
                            _inventoryService?.UseHotbar(3);
                            return;
                        case Keys.D5:
                        case Keys.NumPad5:
                            _inventoryService?.UseHotbar(4);
                            return;
                    }
                }

                if (restrainKey != Keys.None && e.KeyCode == restrainKey)
                {
                    if (_isSandboxActive
                        && !_creatorMenu.IsOpen
                        && !_mainMenu.IsOpen
                        && (_inventoryService == null || !_inventoryService.IsOpen)
                        && (_npcLootModule == null || (!_npcLootModule.IsOpen && !_npcLootModule.IsSearching))
                        && (_shopModule == null || !_shopModule.IsOpen)
                        && (_stashModule == null || !_stashModule.IsOpen)
                        && (_bankingModule == null || !_bankingModule.IsOpen)
                        && (_phoneModule == null || !_phoneModule.IsOpen)
                        && (_fishingModule == null || !_fishingModule.IsActive)
                        && (_interiorModule == null || !_interiorModule.IsUnitPickerOpen)
                        && (_npcInteractionModule == null || !_npcInteractionModule.IsOpen)
                        && (_npcCarryModule == null || (!_npcCarryModule.IsCarrying && !_npcCarryModule.IsMenuOpen)))
                    {
                        _npcBrainModule?.ToggleRestrain();
                    }

                    return;
                }

                if (_isSandboxActive && _config.DevModeEnabled && e.KeyCode == Keys.L)
                {
                    if (!_creatorMenu.IsOpen
                        && !_mainMenu.IsOpen
                        && (_inventoryService == null || !_inventoryService.IsOpen)
                        && (_npcLootModule == null || (!_npcLootModule.IsOpen && !_npcLootModule.IsSearching))
                        && (_shopModule == null || !_shopModule.IsOpen)
                        && (_stashModule == null || !_stashModule.IsOpen)
                        && (_bankingModule == null || !_bankingModule.IsOpen)
                        && (_phoneModule == null || !_phoneModule.IsOpen)
                        && (_fishingModule == null || !_fishingModule.IsActive)
                        && (_interiorModule == null || !_interiorModule.IsUnitPickerOpen)
                        && (_npcInteractionModule == null || !_npcInteractionModule.IsOpen)
                        && (_npcCarryModule == null || !_npcCarryModule.IsMenuOpen))
                    {
                        _mainMenu?.DevToggleNearestDoorLock();
                    }

                    return;
                }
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
            Tick -= OnTick;
            KeyDown -= OnKeyDown;
            Aborted -= OnAborted;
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

            if (!_isSandboxActive)
            {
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
                    _npcCarryModule?.OnSandboxExit();
                }
                catch (Exception ex)
                {
                    _logger.Error(ComponentName, "Error cleaning up NpcCarryModule during abort.", ex);
                }
            }

            try
            {
                _npcInteractionModule?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error cleaning up NpcInteractionModule during abort.", ex);
            }

            try
            {
                _bankingModule?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error cleaning up BankingModule during abort.", ex);
            }

            try
            {
                _propertyModule?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error cleaning up PropertyModule during abort.", ex);
            }

            try
            {
                _stashModule?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error cleaning up StashModule during abort.", ex);
            }

            try
            {
                _interiorModule?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error cleaning up InteriorModule during abort.", ex);
            }

            try
            {
                _shopModule?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error cleaning up ShopModule during abort.", ex);
            }

            try
            {
                _fishingModule?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error cleaning up FishingModule during abort.", ex);
            }

            try
            {
                _phoneModule?.Dispose();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error cleaning up PhoneModule during abort.", ex);
            }

            try
            {
                _survivalNeedsModule?.ResetRuntimeOverrides();
                _survivalHud?.RestoreNativeMinimapBars();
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

            try
            {
                EvoVUiCanvas.ClearStaticCaches();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error clearing static UI caches during abort.", ex);
            }

            _logger.Info(ComponentName, "EvoV script aborted cleanly.");
        }








        private void QueuePostMenuAction(Action action)
        {
            _pendingPostMenuAction = action;
        }

        private bool HandleDevAddCash(int delta)
        {
            if (!_isSandboxActive || _inventoryService == null || delta == 0)
            {
                return false;
            }

            _inventoryService.ApplyCashDelta(delta, "dev-menu");
            _survivalState?.ForceAutoSave("dev-cash");
            return true;
        }

        private bool HandleDevResetCash()
        {
            if (!_isSandboxActive || _inventoryService == null)
            {
                return false;
            }

            int current = _inventoryService.GetCashTotal();
            if (current > 0)
            {
                _inventoryService.ApplyCashDelta(-current, "dev-reset-cash");
            }

            _survivalState?.ForceAutoSave("dev-reset-cash");
            return true;
        }

        private bool HandleDevAddBank(int delta)
        {
            CharacterProfile profile = _survivalState?.ActiveProfile;
            if (!_isSandboxActive || profile == null || delta == 0)
            {
                return false;
            }

            long next = (long)profile.BankBalance + delta;
            profile.BankBalance = (int)Math.Max(0L, Math.Min(int.MaxValue, next));
            _survivalState.ForceAutoSave("dev-bank");
            return true;
        }

        private bool HandleDevGiveItem(string itemName, int amount)
        {
            if (!_isSandboxActive || _inventoryService == null || string.IsNullOrWhiteSpace(itemName) || amount <= 0)
            {
                return false;
            }

            bool added = _inventoryService.AddItem(itemName, amount);
            if (added)
            {
                _inventoryService.SaveNow("dev-give-item");
            }

            return added;
        }

        private bool HandleDevGiveWeapon(string weaponName, string ammoName, int ammoAmount)
        {
            if (!_isSandboxActive || _inventoryService == null || string.IsNullOrWhiteSpace(weaponName))
            {
                return false;
            }

            bool addedWeapon = _inventoryService.AddItem(weaponName, 1);
            if (!addedWeapon)
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(ammoName) && ammoAmount > 0)
            {
                _inventoryService.AddItem(ammoName, ammoAmount);
            }

            _inventoryService.SaveNow("dev-give-weapon");
            return true;
        }

        private bool HandleDevRefillVitals()
        {
            CharacterProfile profile = _survivalState?.ActiveProfile;
            if (!_isSandboxActive || profile == null)
            {
                return false;
            }

            profile.Health = 200;
            profile.Armor = 100;
            profile.Hunger = 100f;
            profile.Thirst = 100f;
            profile.Energy = 100f;

            Ped ped = Game.Player?.Character;
            if (ped != null && ped.Exists() && ped.IsAlive)
            {
                ped.Health = ped.MaxHealth > 0 ? ped.MaxHealth : 200;
                ped.Armor = 100;
            }

            _survivalState.ForceAutoSave("dev-refill-vitals");
            return true;
        }

        private bool HandleDevClearInventory()
        {
            if (!_isSandboxActive || _inventoryService == null)
            {
                return false;
            }

            _inventoryService.HolsterActiveWeapon();
            _inventoryService.Inventory.Items.Clear();
            _inventoryService.SyncCashMirror();
            _inventoryService.SaveNow("dev-clear-inventory");
            _survivalState?.ForceAutoSave("dev-clear-inventory");
            return true;
        }

        private void HandleDevModeChanged(bool enabled)
        {
            if (_isSandboxActive)
            {
                _survivalNeedsModule?.SyncDevModeImmediate();
                _inventoryService?.SyncDevModeInventory(enabled);
            }

            if (enabled)
            {
                EvoVToast.Post("~g~Dev Mode AKTIF:~s~ Kebal, bebas lapar/haus, semua item tak terbatas, [L] kunci/buka pintu.", false);
            }
            else
            {
                EvoVToast.Post("~y~Dev Mode NONAKTIF:~s~ Status normal & tas asli dipulihkan.", false);
            }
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

        /// <summary>
        /// Guard for the player weapon animation module: animation tasks are only touched
        /// when the player is not busy with a state whose tasks must not be interrupted
        /// (vehicle, swimming, climbing, ragdoll, carrying a body, menus open).
        /// Combat is deliberately NOT a busy state here: with a weapon drawn the player
        /// is in combat by definition, so an IsInCombat/IsInMeleeCombat check would block
        /// the draw and aim-hold animations exactly when they should run.
        /// </summary>
        private bool IsPlayerBusyForWeaponAnims()
        {
            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return true;
            }

            try
            {
                // Carrying a body: scan tracked NPCs for one attached to the player. The
                // NpcCarryModule owns its state; the registry flag is the read-only signal.
                if (_npcBrainModule != null && IsPlayerCarryingTrackedBody(ped))
                {
                    return true;
                }

                return ped.IsInVehicle() ||
                       ped.IsSwimming ||
                       ped.IsSwimmingUnderWater ||
                       ped.IsClimbing ||
                       ped.IsRagdoll ||
                       (_creatorMenu != null && _creatorMenu.IsOpen) ||
                       (_mainMenu != null && _mainMenu.IsOpen) ||
                       (_npcLootModule != null && (_npcLootModule.IsOpen || _npcLootModule.IsSearching)) ||
                       (_stashModule != null && _stashModule.IsOpen) ||
                       (_shopModule != null && _shopModule.IsOpen) ||
                       (_bankingModule != null && _bankingModule.IsOpen) ||
                       (_npcInteractionModule != null && _npcInteractionModule.IsOpen) ||
                       (_fishingModule != null && _fishingModule.IsActive) ||
                       (_phoneModule != null && _phoneModule.IsOpen) ||
                       (_inventoryService != null && _inventoryService.IsUsingItem) ||
                       (_interiorModule != null && (_interiorModule.IsTransitioning || _interiorModule.IsUnitPickerOpen));
            }
            catch
            {
                // If the busy probe fails, treat the player as busy so no task is touched.
                return true;
            }
        }

        /// <summary>
        /// True when any tracked NPC is flagged as carried and physically attached to the
        /// player (registry flag + entity attach check; read-only on both sides).
        /// </summary>
        private bool IsPlayerCarryingTrackedBody(Ped player)
        {
            foreach (KeyValuePair<int, NpcTrackedState> entry in _npcBrainModule.Registry.States)
            {
                if (!entry.Value.IsBeingCarried)
                {
                    continue;
                }

                if (EvoVNatives.IsEntityAttachedToEntity(entry.Key, player.Handle))
                {
                    return true;
                }
            }

            return false;
        }

        private string BuildDiagnosticContext()
        {            string profileId = _survivalState?.ActiveProfile?.Id ?? "none";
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
