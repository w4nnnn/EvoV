using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Interiors;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.Overlay;
using EvoV.Persistence;
using EvoV.Phone;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    /// <summary>
    /// Manages all 20 convenience stores (24/7 Supermarket, LTD Gasoline, Rob's Liquor,
    /// Ace Liquor): protected brand map blips, proximity-streamed cashier NPCs, shopping UI,
    /// armed holdup robbery loop (Tahap 1), back-room safe cracking minigame (Tahap 2),
    /// per-profile persistent cooldowns, dirty-money payouts, and BOLO police alarm hooks.
    /// </summary>
    public sealed partial class ShopModule : IEvoVModule, IDisposable
    {
        private const string ModuleName = "Shops";
        private const int PlayerControlGroup = 0;
        private const int CivilianPedType = 4;
        private const long CombatSuppressAfterCloseMs = 400;
        private const long ClerkSyncIntervalMs = 500;
        private const long BlipSyncIntervalMs = 2000;
        private const long BusinessAutoSaveIntervalMs = 30000L;
        private const int BlipColorOwnedBusiness = 46;
        private const int BlipColorLeasedBusiness = 3;
        private const float MaxOpenDistanceSq = 6.0f * 6.0f;
        private const float RobberyTriggerRadiusMeters = 7.5f;
        private const float RobberyAbandonDistanceSq = 18.0f * 18.0f;
        private const float CashRegisterProbeRadiusMeters = 4.5f;
        private const float CashRegisterInteractRadiusMeters = 1.60f;
        private const float HospitalCounterInteractRadiusMeters = 1.85f;
        private const float CashRegisterMaxVerticalDeltaMeters = 1.60f;
        private const long CashRegisterProbeIntervalMs = 250L;

        private const uint MloPharmacyMonitorModelHash = 0x876DEB81u;

        private static readonly string[] CashRegisterModelNames =
        {
            "prop_till_01",
            "prop_till_02",
            "prop_till_03",
            "p_till_01_s"
        };

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly SurvivalStateService _survivalState;
        private readonly ShopRobberyStore _robberyStore;
        private readonly ShopBusinessStore _businessStore;
        private readonly Func<PhoneService> _phoneServiceProvider;
        private readonly Func<bool> _isBlocked;
        private readonly Action<long, Vector3, bool> _onReportRobberyAlarm;
        private readonly EvoVLogger _logger;
        private readonly IReadOnlyList<ShopLocation> _locations;
        private readonly Dictionary<string, int> _blipByStoreId = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<int> _blipHandles = new HashSet<int>();
        private readonly Dictionary<string, bool> _blipCooldownVisual = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly Dictionary<string, ShopBusinessStatus> _blipBusinessVisual = new Dictionary<string, ShopBusinessStatus>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _clerkHandles = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly ShopUi _ui;
        private readonly StashUi _warehouseStashUi;
        private readonly SafeDialMinigameUi _safeDialUi;
        private readonly CircleClickMinigameUi _registerMinigameUi;
        private readonly MinigamePedAnimator _pedAnimator;
        private readonly ShopShiftController _shiftController;
        private readonly ShopRegisterMenuUi _registerMenuUi = new ShopRegisterMenuUi();
        private readonly ShopSafeMenuUi _safeMenuUi = new ShopSafeMenuUi();
        private readonly ShopBusinessService _businessService = new ShopBusinessService();
        private readonly ShopBusinessUi _businessUi = new ShopBusinessUi();
        private readonly ShopBusinessMissionController _missionController;
        private readonly ShopBusinessCustomerController _customerController;
        private readonly List<ShopBusinessTickEvent> _businessTickEvents = new List<ShopBusinessTickEvent>(4);
        private readonly EvoVUiCanvas _robberyHud = new EvoVUiCanvas();
        private readonly Random _rng = new Random();
        private readonly DevDoorLockRegistry _devDoorLocks;
        private readonly Action<string, int> _onRecordBankTransaction;
        private readonly Func<int, string, string, string> _registerNpcIdentity;
        private readonly Action<int> _unregisterNpcIdentity;

        private ShopRobberyPersistenceData _robberyState = new ShopRobberyPersistenceData();
        private string _boundProfileId;
        private ActiveRobberySession _activeRobbery;

        private bool _isShopUiOpen;
        private bool _isWarehouseOpen;
        private bool _returnToBusinessUiOnWarehouseClose;
        private bool _blipsCreated;
        private ShopLocation _activeStore;
        private ShopLocation _activeWarehouseStore;
        private StashContainerData _activeWarehouseStash;
        private ShopLocation _activeSafeStore;
        private uint _clerkModelHash;
        private bool _clerkModelRequested;
        private uint _hospitalClerkModelHash;
        private bool _hospitalClerkModelRequested;
        private readonly Dictionary<string, uint> _clerkSpawnedModelHashes = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _clerkSpawnedStaffIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<uint> _requestedStaffModels = new HashSet<uint>();
        private long _nextClerkSyncMs;
        private long _nextBlipSyncMs;
        private long _nextBusinessSaveMs;
        private long _combatSuppressUntilMs;
        private long _lastNowMs;
        private long _lastHandsUpRefreshMs;
        private bool _wasPlayerShootingPrev;
        private bool _robberyRegisterPayoutBlocked;
        private uint[] _tillModelHashes;
        private string _cachedTillStoreId;
        private Vector3 _cachedTillPos;
        private bool _hasCachedTill;
        private long _lastTillProbeMs;

        public ShopModule(
            InventoryService inventory,
            ItemDefCatalog catalog,
            SurvivalStateService survivalState,
            ShopRobberyStore robberyStore,
            Func<bool> isBlocked = null,
            Action<long, Vector3, bool> onReportRobberyAlarm = null,
            EvoVLogger logger = null,
            IReadOnlyList<ShopLocation> locations = null,
            string storageRoot = null,
            Func<int, string, bool> onDepositBankWage = null,
            DevDoorLockRegistry devDoorLocks = null,
            Action<string, int> onRecordBankTransaction = null,
            ShopBusinessStore businessStore = null,
            Func<PhoneService> phoneServiceProvider = null,
            Func<int, string, string, string> registerNpcIdentity = null,
            Action<int> unregisterNpcIdentity = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _survivalState = survivalState;
            _robberyStore = robberyStore;
            _businessStore = businessStore;
            _phoneServiceProvider = phoneServiceProvider;
            _isBlocked = isBlocked;
            _onReportRobberyAlarm = onReportRobberyAlarm;
            _logger = logger;
            _locations = locations ?? ShopCatalog.AllLocationsWithMlo;
            _devDoorLocks = devDoorLocks;
            _onRecordBankTransaction = onRecordBankTransaction;
            _registerNpcIdentity = registerNpcIdentity;
            _unregisterNpcIdentity = unregisterNpcIdentity;

            _safeDialUi = new SafeDialMinigameUi(storageRoot);
            _registerMinigameUi = new CircleClickMinigameUi(storageRoot);
            _pedAnimator = new MinigamePedAnimator(_logger);
            _shiftController = new ShopShiftController(
                _inventory,
                _catalog,
                onDepositBankWage,
                _logger,
                registerNpcIdentity,
                unregisterNpcIdentity);
            _missionController = new ShopBusinessMissionController(_logger);
            _customerController = new ShopBusinessCustomerController(_logger);

            _ui = new ShopUi(
                _inventory,
                _catalog,
                isBlocked: () => _isBlocked != null && _isBlocked(),
                onPurchase: HandlePurchase,
                onClose: CloseShopUi,
                getBankBalance: GetBankBalance,
                logger: _logger,
                getItemStock: (store, itemName) => store != null ? _businessService.GetItemStock(store.Id, store.Brand, itemName, out _) : int.MaxValue,
                getItemCapacity: (store, itemName) =>
                {
                    if (store == null) return 0;
                    _businessService.GetItemStock(store.Id, store.Brand, itemName, out int cap);
                    return cap;
                });

            _warehouseStashUi = new StashUi(
                _inventory,
                _catalog,
                getStash: () => _activeWarehouseStash,
                isBlocked: () => _isBlocked != null && _isBlocked(),
                onTransferStashToPlayer: HandleWarehouseStashToPlayer,
                onTransferPlayerToStash: HandleWarehousePlayerToStash,
                onMoveStashSlot: HandleWarehouseMoveSlot,
                onTakeAll: HandleWarehouseTakeAll,
                onClose: () => CloseWarehouseStash(allowReturnToBusiness: true),
                logger: _logger);
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public ShopBusinessService BusinessService => _businessService;

        public void DeleteProfile(string profileId)
        {
            _robberyStore?.Delete(profileId);
            _businessStore?.Delete(profileId);
        }

        public bool IsModalOverlayOpen => _isShopUiOpen || _isWarehouseOpen || _businessUi.IsOpen || _safeDialUi.IsActive || _registerMinigameUi.IsActive || _shiftController.IsCheckoutUiOpen || _shiftController.IsSummaryUiOpen;

        public bool IsOpen => IsModalOverlayOpen || _registerMenuUi.IsOpen || _safeMenuUi.IsOpen;

        public bool IsShiftActive => _shiftController.IsShiftActive;

        public OverlayCashierShiftHud CurrentCashierShiftHud =>
            _shiftController.IsShiftActive && !_shiftController.IsCheckoutUiOpen && !_shiftController.IsSummaryUiOpen
                ? _shiftController.CurrentShiftHud
                : default;

        public bool IsRobberyActive => _activeRobbery != null;

        public string CurrentContextPrompt { get; private set; } = string.Empty;

        public bool HasActivePrompt { get; private set; }

        public bool IsProtectedBlipHandle(int blipHandle)
        {
            return blipHandle != 0
                && (_blipHandles.Contains(blipHandle) || (_missionController != null && _missionController.IsProtectedBlipHandle(blipHandle)));
        }

        public void OnSandboxEnter()
        {
            CloseAllUi();
            _shiftController.EndShift("sandbox-enter", payWages: false);
            _missionController.Reset();
            _customerController.Reset();
            _activeRobbery = null;
            _robberyRegisterPayoutBlocked = false;
            CurrentContextPrompt = string.Empty;
            _nextClerkSyncMs = 0;
            _nextBlipSyncMs = 0;
            _nextBusinessSaveMs = 0;

            _boundProfileId = _survivalState?.ActiveProfile?.Id;
            _robberyState = (_robberyStore != null && !string.IsNullOrWhiteSpace(_boundProfileId))
                ? _robberyStore.Load(_boundProfileId)
                : new ShopRobberyPersistenceData();

            if (_businessStore != null && !string.IsNullOrWhiteSpace(_boundProfileId))
            {
                _businessService.Load(_businessStore.Load(_boundProfileId));
            }
            else
            {
                _businessService.Reset();
            }

            CreateBlips();
        }

        public void OnSandboxExit()
        {
            CloseAllUi();
            _shiftController.EndShift("sandbox-exit", payWages: true);
            _missionController.Reset(ApplyBankDelta);
            _customerController.Reset();
            _pedAnimator.Stop(Game.Player?.Character);
            _activeRobbery = null;
            _robberyRegisterPayoutBlocked = false;
            CurrentContextPrompt = string.Empty;
            SaveRobberyState();
            SaveBusinessState(force: true);
            _businessService.Reset();
            _boundProfileId = null;
            RemoveAllClerks();
            RemoveAllBlips();
        }

        public void Dispose()
        {
            CloseAllUi();
            _shiftController.Dispose();
            _missionController.Dispose();
            _customerController.Dispose();
            _pedAnimator.Dispose();
            _activeRobbery = null;
            CurrentContextPrompt = string.Empty;
            RemoveAllClerks();
            RemoveAllBlips();
        }

        public void CloseFromKeybind()
        {
            CloseAllUi();
        }

        public void Update(long nowMs)
        {
            long dtMs = _lastNowMs > 0 && nowMs >= _lastNowMs ? Math.Min(100, nowMs - _lastNowMs) : 16;
            _lastNowMs = nowMs;
            HasActivePrompt = false;

            if (!_blipsCreated)
            {
                CreateBlips();
            }

            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (nowMs >= _nextBlipSyncMs)
            {
                _nextBlipSyncMs = nowMs + BlipSyncIntervalMs;
                SyncBlipCooldownVisuals(nowUnix);
            }

            Ped playerPed = Game.Player?.Character;
            if (playerPed == null || !playerPed.Exists() || playerPed.IsDead)
            {
                CurrentContextPrompt = string.Empty;
                CloseAllUi();
                _shiftController.EndShift("player-dead", payWages: true);
                _missionController.CancelRestockMission("pemain pingsan", showToast: true);
                _pedAnimator.Stop(playerPed);
                _activeRobbery = null;
                return;
            }

            Vector3 playerPos = playerPed.Position;
            int inGameHour = EvoVNatives.GetClockHours();

            // Advance retail store operations (discrete customer transactions, live on-site NPC shoppers,
            // lease timers, and dynamic operational events) during active play.
            if (!Game.IsPaused && dtMs > 0)
            {
                _businessTickEvents.Clear();
                _customerController.Update(
                    nowMs,
                    inGameHour,
                    playerPos,
                    _locations,
                    _businessService,
                    suppressed: _shiftController.IsShiftActive || _activeRobbery != null,
                    outEvents: _businessTickEvents);

                _businessService.AdvanceActivePlayTime(
                    dtMs,
                    _businessTickEvents,
                    _rng,
                    inGameHour: inGameHour,
                    liveVisualStoreId: _customerController.ActiveStoreId,
                    debitBankForPayroll: (cost, txTitle) => ApplyBankDelta(-cost, txTitle),
                    resolveItemDef: name => _catalog != null && _catalog.TryGet(name, out ItemDef def) ? def : null);

                if (_businessTickEvents.Count > 0)
                {
                    HandleBusinessTickEvents(nowUnix);
                }

                if (_businessService.IsDirty && nowMs >= _nextBusinessSaveMs)
                {
                    _nextBusinessSaveMs = nowMs + BusinessAutoSaveIntervalMs;
                    SaveBusinessState(force: false);
                }
            }

            if (nowMs >= _nextClerkSyncMs)
            {
                _nextClerkSyncMs = nowMs + ClerkSyncIntervalMs;
                SyncNearbyClerks(playerPos);
                SyncMloDoorLocks(playerPos);
            }

            // Handle active Safe Dial Ring minigame (Tahap 2).
            if (_safeDialUi.IsActive)
            {
                CurrentContextPrompt = string.Empty;
                if ((_isBlocked != null && _isBlocked()) || playerPed.IsInVehicle() || playerPed.IsRagdoll)
                {
                    CloseSafeDialUi(playerPed);
                    return;
                }

                _pedAnimator.Maintain(playerPed, MinigameAnimKind.SafeCrack);
                MinigameStatus status = _safeDialUi.UpdateAndDraw(nowMs);
                if (status != MinigameStatus.Active)
                {
                    HandleSafeDialFinished(status, nowMs, nowUnix, playerPed, playerPos);
                }

                return;
            }

            // Handle active Cash Register Circle Click / Lockpick Ring minigame (Tahap 1 manual force).
            if (_registerMinigameUi.IsActive)
            {
                CurrentContextPrompt = string.Empty;
                if ((_isBlocked != null && _isBlocked()) || playerPed.IsInVehicle() || playerPed.IsRagdoll || _activeRobbery == null)
                {
                    CloseRegisterMinigameUi(playerPed);
                    return;
                }

                _pedAnimator.Maintain(playerPed, MinigameAnimKind.RegisterForce);
                MinigameStatus status = _registerMinigameUi.UpdateAndDraw(nowMs);
                if (status != MinigameStatus.Active)
                {
                    HandleRegisterMinigameFinished(status, nowMs, nowUnix, playerPed, playerPos);
                }

                return;
            }

            // Handle active Shop buying UI.
            if (_isShopUiOpen)
            {
                CurrentContextPrompt = string.Empty;
                if ((_isBlocked != null && _isBlocked())
                    || playerPed.IsInVehicle()
                    || (_activeStore != null && _activeStore.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > MaxOpenDistanceSq))
                {
                    CloseShopUi();
                    return;
                }

                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                _ui.UpdateAndDraw(nowMs);
                return;
            }

            // Handle active Store Warehouse Stash UI.
            if (_isWarehouseOpen)
            {
                CurrentContextPrompt = string.Empty;
                ShopLocation whStore = _activeWarehouseStore;
                bool tooFarFromCounter = whStore == null || whStore.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > MaxOpenDistanceSq;
                bool tooFarFromSafe = whStore == null || whStore.SafeDistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > MaxOpenDistanceSq;
                if ((_isBlocked != null && _isBlocked())
                    || playerPed.IsInVehicle()
                    || _activeWarehouseStash == null
                    || Game.IsPaused
                    || (tooFarFromCounter && tooFarFromSafe))
                {
                    CloseWarehouseStash();
                    return;
                }

                _warehouseStashUi.UpdateAndDraw(nowMs);
                return;
            }

            // Handle active Retail Store Business UI.
            if (_businessUi.IsOpen)
            {
                CurrentContextPrompt = string.Empty;
                ShopLocation bizStore = _businessUi.ActiveStore;
                bool isRemotePortal = _businessUi.IsRemotePortal;
                bool tooFarFromCounter = !isRemotePortal && (bizStore == null || bizStore.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > MaxOpenDistanceSq);
                bool tooFarFromSafe = !isRemotePortal && (bizStore == null || bizStore.SafeDistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > MaxOpenDistanceSq);
                if ((_isBlocked != null && _isBlocked())
                    || (!isRemotePortal && playerPed.IsInVehicle())
                    || (!isRemotePortal && tooFarFromCounter && tooFarFromSafe))
                {
                    CloseBusinessUi();
                    return;
                }

                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                _businessUi.UpdateAndDraw(
                    _businessService,
                    _missionController.ActiveMission,
                    _catalog,
                    GetBankBalance(),
                    inGameHour,
                    _catalog?.CatalogPath,
                    nowMs,
                    out ShopBusinessUiAction bizAction,
                    out List<ShopItemStockEntry> bizRestockCart,
                    out bool bizClosed,
                    _missionController.ActiveCourierDelivery);
                if (bizClosed)
                {
                    _combatSuppressUntilMs = nowMs + CombatSuppressAfterCloseMs;
                    EvoVUiCanvas.SuppressCombatControls();
                }
                else if (bizAction != ShopBusinessUiAction.None && bizStore != null)
                {
                    HandleBusinessUiAction(bizStore, bizAction, bizRestockCart, nowMs, nowUnix);
                }

                return;
            }

            // Handle active unified [E] Cash Register Action Menu (Opsi A).
            if (_registerMenuUi.IsOpen)
            {
                CurrentContextPrompt = string.Empty;
                ShopLocation menuStore = _registerMenuUi.ActiveStore;
                if ((_isBlocked != null && _isBlocked())
                    || playerPed.IsInVehicle()
                    || menuStore == null
                    || menuStore.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > (4.0f * 4.0f))
                {
                    _registerMenuUi.Close();
                    return;
                }

                Vector3 anchor = ResolveCounterPromptAnchor(menuStore, nowMs, out _, out _);
                _registerMenuUi.UpdateAndDraw(anchor, nowMs, out ShopRegisterAction chosen, out _);
                if (chosen == ShopRegisterAction.OpenShop)
                {
                    OpenShopUi(menuStore);
                }
                else if (chosen == ShopRegisterAction.StartCashierShift)
                {
                    bool alreadyBehind = ShopShiftSession.IsBehindCounter(menuStore, playerPos.X, playerPos.Y, playerPos.Z);
                    DismissClerkForShift(menuStore);
                    _shiftController.StartShift(menuStore, playerPed, nowMs, positionBehindCounter: !alreadyBehind);
                }
                else if (chosen == ShopRegisterAction.ManageBusiness)
                {
                    _businessUi.Open(menuStore, nowMs);
                }

                return;
            }

            // Handle active unified [E] Backroom Safe Action Menu (1) Kelola Bisnis, 2) Buka Gudang.
            if (_safeMenuUi.IsOpen)
            {
                CurrentContextPrompt = string.Empty;
                ShopLocation safeStore = _safeMenuUi.ActiveStore;
                if ((_isBlocked != null && _isBlocked())
                    || playerPed.IsInVehicle()
                    || safeStore == null
                    || safeStore.SafeDistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > (4.0f * 4.0f))
                {
                    _safeMenuUi.Close();
                    return;
                }

                Vector3 safeAnchor = new Vector3(safeStore.SafeX, safeStore.SafeY, safeStore.SafeZ + 0.90f);
                _safeMenuUi.UpdateAndDraw(safeAnchor, nowMs, out ShopSafeAction chosenSafe, out _);
                if (chosenSafe == ShopSafeAction.ManageBusiness)
                {
                    _businessUi.Open(safeStore, nowMs);
                }
                else if (chosenSafe == ShopSafeAction.OpenWarehouse)
                {
                    OpenWarehouseStash(safeStore, returnToBusinessUi: false);
                }

                return;
            }

            if (EvoVUiCanvas.SuppressCombatDuringGrace(ref _combatSuppressUntilMs, nowMs))
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            if (_isBlocked != null && _isBlocked())
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            // Handle active Tahap 1 Cashier Shift or End-of-Shift Summary Report.
            if (_shiftController.IsShiftActive || _shiftController.IsSummaryUiOpen)
            {
                CurrentContextPrompt = string.Empty;
                ShopLocation shiftStore = FindLocationById(_shiftController.ActiveStoreId);
                Vector3 shiftAnchor = shiftStore != null
                    ? ResolveCounterPromptAnchor(shiftStore, nowMs, out _, out _)
                    : playerPos;
                _shiftController.Update(nowMs, playerPed, playerPos, shiftAnchor, out bool shiftHasPrompt);
                HasActivePrompt = shiftHasPrompt;
                return;
            }

            // Update Tahap 2 self-restock cargo mission & dynamic operational store events.
            _missionController.Update(
                nowMs,
                playerPed,
                playerPos,
                _businessService,
                FindLocationById,
                GetBankBalance,
                ApplyBankDelta,
                () => SaveBusinessState(force: true),
                suppressHud: IsOpen || _shiftController.IsShiftActive || _activeRobbery != null,
                out bool missionHasPrompt);
            if (missionHasPrompt)
            {
                HasActivePrompt = true;
                return;
            }

            // Update or start robbery session (Tahap 1 & 2).
            UpdateRobberyAndInteractions(nowMs, dtMs, nowUnix, playerPed, playerPos);
        }

        private void OpenShopUi(ShopLocation store)
        {
            _activeStore = store;
            _isShopUiOpen = true;
            CurrentContextPrompt = string.Empty;
            _ui.OpenForStore(store);
            _logger?.Debug(ModuleName, $"Opened shop UI at '{store.Id}'.");
        }

        private void CloseShopUi()
        {
            if (!_isShopUiOpen)
            {
                return;
            }

            _isShopUiOpen = false;
            _activeStore = null;
            _ui.NotifyOverlayClosed();
            _ui.ResetInputState();
            _combatSuppressUntilMs = _lastNowMs + CombatSuppressAfterCloseMs;
            EvoVUiCanvas.SuppressCombatControls();
            _inventory.SaveNow("shop-close");
        }

        private void CloseAllUi()
        {
            CloseShopUi();
            CloseWarehouseStash(allowReturnToBusiness: false);
            CloseBusinessUi();
            CloseSafeDialUi();
            CloseRegisterMinigameUi();
            _registerMenuUi.Close();
            _safeMenuUi.Close();
            _shiftController.CloseCheckoutUi();
        }

        private ShopLocation FindLocationById(string storeId)
        {
            if (string.IsNullOrWhiteSpace(storeId))
            {
                return null;
            }

            for (int i = 0; i < _locations.Count; i++)
            {
                if (_locations[i] != null && string.Equals(_locations[i].Id, storeId, StringComparison.Ordinal))
                {
                    return _locations[i];
                }
            }

            return null;
        }

        private int GetBankBalance()
        {
            CharacterProfile profile = _survivalState?.ActiveProfile;
            return profile != null ? Math.Max(0, profile.BankBalance) : 0;
        }

        private bool ApplyBankDelta(int delta, string txTitle)
        {
            return _survivalState != null
                && _survivalState.TryApplyBankDelta(delta, "shop-bank-tx", _onRecordBankTransaction, txTitle);
        }

        private ShopPurchaseResult HandlePurchase(ShopOffer offer, int quantity, ShopPaymentMethod paymentMethod)
        {
            if (offer == null)
            {
                return ShopPurchaseResult.Fail(ShopPurchaseFailure.InvalidOffer, "Item tidak valid.");
            }

            _catalog.TryGet(offer.ItemName, out ItemDef def);
            bool useTransfer = paymentMethod == ShopPaymentMethod.BankTransfer;
            string storeName = _activeStore?.Name ?? "Toko";
            string itemLabel = def?.Label ?? offer.ItemName;

            if (_activeStore != null)
            {
                int availStock = _businessService.GetItemStock(_activeStore.Id, _activeStore.Brand, offer.ItemName, out _);
                if (availStock < quantity)
                {
                    string stockMsg = availStock <= 0
                        ? $"Stok {itemLabel} sedang habis."
                        : $"Stok {itemLabel} hanya tersisa {availStock}.";
                    return ShopPurchaseResult.Fail(ShopPurchaseFailure.OutOfStock, stockMsg);
                }
            }

            ShopPurchaseResult result = ShopPurchaseEvaluator.Execute(
                _inventory.Inventory,
                def,
                offer,
                quantity,
                getAvailableCash: useTransfer
                    ? (Func<int>)GetBankBalance
                    : () => _inventory.GetCashTotal(),
                applyCashDelta: useTransfer
                    ? (Func<int, string, bool>)((delta, reason) =>
                        ApplyBankDelta(delta, delta < 0 ? $"Belanja {storeName} ({quantity}x {itemLabel})" : $"Refund {storeName}"))
                    : (delta, reason) => _inventory.ApplyCashDelta(delta, reason),
                addItem: (itemName, amount) => _inventory.AddItem(itemName, amount),
                paymentMethod: paymentMethod);

            if (result.Success)
            {
                if (_activeStore != null)
                {
                    _businessService.TryConsumeItemStockForPlayerPurchase(
                        _activeStore.Id,
                        _activeStore.Brand,
                        offer.ItemName,
                        result.Quantity,
                        result.TotalCost,
                        _businessTickEvents);
                    if (_businessService.IsPlayerManaged(_activeStore.Id))
                    {
                        SaveBusinessState(force: true);
                    }
                }

                _inventory.SaveNow(useTransfer ? "shop-buy-bank" : "shop-buy");
                string methodSuffix = useTransfer ? " Transfer" : string.Empty;
                _inventory.NotifyItemToast(
                    result.ItemDef,
                    ItemToastKind.Received,
                    "+BELI",
                    $"{result.Quantity}x (-${result.TotalCost:N0}{methodSuffix})");
                _logger?.Info(
                    ModuleName,
                    $"Purchased {result.Quantity}x '{result.ItemDef.Name}' for ${result.TotalCost} ({paymentMethod}) at '{_activeStore?.Id ?? "shop"}'.");
            }

            return result;
        }

        private static bool IsLocationAvailable(ShopLocation loc)
        {
            if (loc == null || !loc.IsValid())
            {
                return false;
            }

            if (!loc.RequiresInteriorLoaded)
            {
                return true;
            }

            return EvoVNatives.GetInteriorAtCoords(loc.CounterX, loc.CounterY, loc.CounterZ) != 0;
        }

    }
}
