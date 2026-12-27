using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.Persistence;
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
    public sealed class ShopModule : IEvoVModule, IDisposable
    {
        private const string ModuleName = "Shops";
        private const int PlayerControlGroup = 0;
        private const int CivilianPedType = 4;
        private const long CombatSuppressAfterCloseMs = 400;
        private const long ClerkSyncIntervalMs = 500;
        private const long BlipSyncIntervalMs = 2000;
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
        private readonly Func<bool> _isBlocked;
        private readonly Action<long, Vector3, bool> _onReportRobberyAlarm;
        private readonly EvoVLogger _logger;
        private readonly IReadOnlyList<ShopLocation> _locations;
        private readonly Dictionary<string, int> _blipByStoreId = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<int> _blipHandles = new HashSet<int>();
        private readonly Dictionary<string, bool> _blipCooldownVisual = new Dictionary<string, bool>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _clerkHandles = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly ShopUi _ui;
        private readonly SafeDialMinigameUi _safeDialUi;
        private readonly CircleClickMinigameUi _registerMinigameUi;
        private readonly MinigamePedAnimator _pedAnimator;
        private readonly ShopShiftController _shiftController;
        private readonly ShopRegisterMenuUi _registerMenuUi = new ShopRegisterMenuUi();
        private readonly EvoVUiCanvas _robberyHud = new EvoVUiCanvas();
        private readonly Random _rng = new Random();
        private readonly DevDoorLockRegistry _devDoorLocks;
        private readonly Action<string, int> _onRecordBankTransaction;

        private ShopRobberyPersistenceData _robberyState = new ShopRobberyPersistenceData();
        private string _boundProfileId;
        private ActiveRobberySession _activeRobbery;

        private bool _isShopUiOpen;
        private bool _blipsCreated;
        private ShopLocation _activeStore;
        private ShopLocation _activeSafeStore;
        private uint _clerkModelHash;
        private bool _clerkModelRequested;
        private uint _hospitalClerkModelHash;
        private bool _hospitalClerkModelRequested;
        private long _nextClerkSyncMs;
        private long _nextBlipSyncMs;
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
            Action<string, int> onRecordBankTransaction = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _survivalState = survivalState;
            _robberyStore = robberyStore;
            _isBlocked = isBlocked;
            _onReportRobberyAlarm = onReportRobberyAlarm;
            _logger = logger;
            _locations = locations ?? ShopCatalog.AllLocationsWithMlo;
            _devDoorLocks = devDoorLocks;
            _onRecordBankTransaction = onRecordBankTransaction;

            _safeDialUi = new SafeDialMinigameUi(storageRoot);
            _registerMinigameUi = new CircleClickMinigameUi(storageRoot);
            _pedAnimator = new MinigamePedAnimator(_logger);
            _shiftController = new ShopShiftController(_inventory, _catalog, onDepositBankWage, _logger);

            _ui = new ShopUi(
                _inventory,
                _catalog,
                isBlocked: () => _isBlocked != null && _isBlocked(),
                onPurchase: HandlePurchase,
                onClose: CloseShopUi,
                getBankBalance: GetBankBalance,
                logger: _logger);
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public void DeleteProfile(string profileId)
        {
            _robberyStore?.Delete(profileId);
        }

        public bool IsOpen => _isShopUiOpen || _safeDialUi.IsActive || _registerMinigameUi.IsActive || _shiftController.IsCheckoutUiOpen || _shiftController.IsSummaryUiOpen || _registerMenuUi.IsOpen;

        public bool IsShiftActive => _shiftController.IsShiftActive;

        public bool IsRobberyActive => _activeRobbery != null;

        public string CurrentContextPrompt { get; private set; } = string.Empty;

        public bool HasActivePrompt { get; private set; }

        public bool IsProtectedBlipHandle(int blipHandle)
        {
            return blipHandle != 0 && _blipHandles.Contains(blipHandle);
        }

        public void OnSandboxEnter()
        {
            CloseAllUi();
            _shiftController.EndShift("sandbox-enter", payWages: false);
            _activeRobbery = null;
            _robberyRegisterPayoutBlocked = false;
            CurrentContextPrompt = string.Empty;
            _nextClerkSyncMs = 0;
            _nextBlipSyncMs = 0;

            _boundProfileId = _survivalState?.ActiveProfile?.Id;
            _robberyState = (_robberyStore != null && !string.IsNullOrWhiteSpace(_boundProfileId))
                ? _robberyStore.Load(_boundProfileId)
                : new ShopRobberyPersistenceData();

            CreateBlips();
        }

        public void OnSandboxExit()
        {
            CloseAllUi();
            _shiftController.EndShift("sandbox-exit", payWages: true);
            _pedAnimator.Stop(Game.Player?.Character);
            _activeRobbery = null;
            _robberyRegisterPayoutBlocked = false;
            CurrentContextPrompt = string.Empty;
            SaveRobberyState();
            _boundProfileId = null;
            RemoveAllClerks();
            RemoveAllBlips();
        }

        public void Dispose()
        {
            CloseAllUi();
            _shiftController.Dispose();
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
                _pedAnimator.Stop(playerPed);
                _activeRobbery = null;
                return;
            }

            Vector3 playerPos = playerPed.Position;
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

            // Update or start robbery session (Tahap 1 & 2).
            UpdateRobberyAndInteractions(nowMs, dtMs, nowUnix, playerPed, playerPos);
        }

        private void UpdateRobberyAndInteractions(
            long nowMs,
            long dtMs,
            long nowUnix,
            Ped playerPed,
            Vector3 playerPos)
        {
            if (_activeRobbery != null)
            {
                UpdateActiveRobbery(nowMs, dtMs, nowUnix, playerPed, playerPos);
                return;
            }

            // Check if player is aiming a weapon inside a store to start a robbery.
            if (!playerPed.IsInVehicle() && IsPlayerHoldingWeapon(playerPed))
            {
                ShopLocation holdupStore = ShopCatalog.FindNearestStoreWithin(
                    playerPos.X,
                    playerPos.Y,
                    playerPos.Z,
                    RobberyTriggerRadiusMeters,
                    _locations);

                if (holdupStore != null && holdupStore.CanBeRobbed && !_robberyState.IsStoreOnCooldown(holdupStore.Id, nowUnix))
                {
                    bool aiming = IsPlayerAimingAtClerkOrCounter(playerPed, holdupStore);
                    if (aiming)
                    {
                        BeginRobbery(holdupStore, nowMs);
                        return;
                    }
                }
            }

            // Normal shopping interaction at the cash register (or hospital pharmacy counter).
            CurrentContextPrompt = string.Empty;
            HasActivePrompt = false;
            ShopLocation nearby = ShopCatalog.FindNearestStoreWithin(
                playerPos.X,
                playerPos.Y,
                playerPos.Z,
                CashRegisterProbeRadiusMeters,
                _locations);
            if (nearby == null || !IsLocationAvailable(nearby))
            {
                return;
            }

            Vector3 counterPos = ResolveCounterPromptAnchor(nearby, nowMs, out bool hasTillProp, out Vector3 tillWorldPos);
            bool isHospital = nearby.Brand == ShopBrand.HospitalPharmacy;
            bool canHostShift = ShopShiftSession.CanStoreHostCashierShift(nearby);
            bool behindCounter = canHostShift && ShopShiftSession.IsBehindCounter(nearby, playerPos.X, playerPos.Y, playerPos.Z);
            if (!behindCounter)
            {
                if (hasTillProp)
                {
                    float dx = playerPos.X - tillWorldPos.X;
                    float dy = playerPos.Y - tillWorldPos.Y;
                    float dz = Math.Abs(playerPos.Z - tillWorldPos.Z);
                    if (dx * dx + dy * dy > CashRegisterInteractRadiusMeters * CashRegisterInteractRadiusMeters ||
                        dz > CashRegisterMaxVerticalDeltaMeters)
                    {
                        return;
                    }
                }
                else if (nearby.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) >
                         HospitalCounterInteractRadiusMeters * HospitalCounterInteractRadiusMeters)
                {
                    return;
                }
            }
            if (playerPed.IsInVehicle())
            {
                HasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(counterPos, string.Empty, "Turun Kendaraan", nearby.Name, WorldPromptTone.Warning);
                return;
            }

            long remCooldown = nearby.CanBeRobbed
                ? _robberyState.GetRemainingCooldownSeconds(nearby.Id, nowUnix)
                : 0;
            if (remCooldown > 0)
            {
                long mins = (remCooldown + 59) / 60;
                HasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(counterPos, string.Empty, nearby.Name, $"Tutup ({mins} mnt)", WorldPromptTone.Warning);
                return;
            }

            HasActivePrompt = true;
            WorldPromptUi.TryDrawAtWorldPos(
                counterPos,
                "E",
                isHospital ? "Apotek" : (canHostShift ? "Kasir" : "Belanja"),
                string.Empty,
                WorldPromptTone.Primary);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
            if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
            {
                if (canHostShift)
                {
                    _registerMenuUi.Open(nearby, nowMs);
                }
                else
                {
                    OpenShopUi(nearby);
                }
            }
        }

        private void BeginRobbery(ShopLocation store, long nowMs)
        {
            _activeRobbery = new ActiveRobberySession(store, nowMs);
            _robberyRegisterPayoutBlocked = false;
            _lastHandsUpRefreshMs = 0;
            _wasPlayerShootingPrev = false;

            Ped clerk = GetLiveClerkPed(store.Id, out int clerkHandle);
            if (clerk != null)
            {
                EvoVNatives.TaskHandsUp(clerkHandle, 15000);
                _lastHandsUpRefreshMs = nowMs;
            }

            _logger?.Info(ModuleName, $"Store robbery started at '{store.Id}'.");
        }

        private void UpdateActiveRobbery(
            long nowMs,
            long dtMs,
            long nowUnix,
            Ped playerPed,
            Vector3 playerPos)
        {
            ShopLocation store = _activeRobbery.Store;

            // End session if player leaves the store vicinity.
            if (store.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > RobberyAbandonDistanceSq)
            {
                FinishRobberySession(nowUnix, "left-store");
                return;
            }

            Ped clerk = GetLiveClerkPed(store.Id, out int clerkHandle);
            bool clerkAlive = clerk != null && clerk.Exists() && !clerk.IsDead && !clerk.IsInjured;

            // Detect intimidation gunfire inside the store.
            bool isShooting = EvoVNatives.IsPedShooting(playerPed.Handle);
            if (isShooting && !_wasPlayerShootingPrev)
            {
                bool finishedByShot = _activeRobbery.NotifyIntimidationShot();
                if (finishedByShot)
                {
                    AwardRegisterDirtyMoney(nowUnix);
                }
            }
            _wasPlayerShootingPrev = isShooting;

            bool aiming = !playerPed.IsInVehicle()
                && IsPlayerHoldingWeapon(playerPed)
                && IsPlayerAimingAtClerkOrCounter(playerPed, store);

            // Check manual register forcing when clerk is dead/fleeing.
            bool nearCounter = store.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) <= (store.InteractRadius * store.InteractRadius);
            bool canForceRegister = !_activeRobbery.RegisterLooted
                && nearCounter
                && !playerPed.IsInVehicle()
                && (_activeRobbery.ClerkState == ClerkRobberyState.Incapacitated
                    || _activeRobbery.ClerkState == ClerkRobberyState.Fleeing);

            bool hasLockpick = _inventory.Inventory.GetTotalAmount("lockpick") > 0;
            if (canForceRegister)
            {
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                {
                    if (!hasLockpick)
                    {
                        EvoVToast.Post("~y~EvoV: Butuh Lockpick untuk membobol mesin kasir (cari dari loot gang).", false);
                        return;
                    }

                    if (!CanFitDirtyMoney(store.RegisterPayoutMax))
                    {
                        EvoVToast.Post("~y~EvoV: Tas penuh — tidak ada ruang untuk uang kotor kasir.", false);
                        return;
                    }

                    _registerMinigameUi.Open("KASIR " + store.Name, true, nowMs);
                    _pedAnimator.Maintain(playerPed, MinigameAnimKind.RegisterForce);
                    CurrentContextPrompt = string.Empty;
                    return;
                }
            }

            bool registerJustFinished = _activeRobbery.Step(
                dtMs,
                playerAimingAtClerkOrCounter: aiming,
                playerForcingRegister: false,
                playerHasLockpick: hasLockpick,
                clerkAlive: clerkAlive);

            if (registerJustFinished)
            {
                AwardRegisterDirtyMoney(nowUnix);
            }

            // Keep clerk animation aligned with state.
            if (clerkAlive && clerkHandle != 0)
            {
                if ((_activeRobbery.ClerkState == ClerkRobberyState.Intimidated
                     || _activeRobbery.ClerkState == ClerkRobberyState.Surrendered)
                    && nowMs - _lastHandsUpRefreshMs >= 6000)
                {
                    EvoVNatives.TaskHandsUp(clerkHandle, 12000);
                    _lastHandsUpRefreshMs = nowMs;
                }
                else if (_activeRobbery.ClerkState == ClerkRobberyState.Fleeing)
                {
                    EvoVNatives.FreezeEntityPosition(clerkHandle, false);
                    EvoVNatives.TaskSmartFleePed(clerkHandle, playerPed.Handle, 60f, -1);
                }
            }

            // Dispatch alarm to EvoV BOLO / police AI.
            if (_activeRobbery.ConsumeAlarmTrigger())
            {
                Vector3 storePos = new Vector3(store.CounterX, store.CounterY, store.CounterZ);
                _onReportRobberyAlarm?.Invoke(nowMs, storePos, _activeRobbery.LethalEscalation);
                _logger?.Info(
                    ModuleName,
                    $"Store alarm triggered at '{store.Id}' (Lethal={_activeRobbery.LethalEscalation}).");
            }

            // Check back-room safe interaction (Tahap 2).
            bool nearSafe = !_activeRobbery.SafeLooted
                && !playerPed.IsInVehicle()
                && store.SafeDistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) <= (store.SafeInteractRadius * store.SafeInteractRadius);

            CurrentContextPrompt = string.Empty;
            HasActivePrompt = false;
            if (nearSafe)
            {
                HasActivePrompt = true;
                Vector3 safePos = new Vector3(store.SafeX, store.SafeY, store.SafeZ + 0.85f);
                bool canFitSafeLoot = CanFitDirtyMoney(store.SafePayoutMax);
                if (canFitSafeLoot)
                {
                    WorldPromptUi.TryDrawAtWorldPos(safePos, "E", "Bobol Brankas", store.Name, WorldPromptTone.Warning);
                    EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                    if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                    {
                        _activeSafeStore = store;
                        _safeDialUi.Open("BOBOL BRANKAS  |  " + store.Name, store.SafeComboCount, nowMs);
                        _pedAnimator.Maintain(playerPed, MinigameAnimKind.SafeCrack);
                        HasActivePrompt = false;
                        return;
                    }
                }
                else
                {
                    WorldPromptUi.TryDrawAtWorldPos(safePos, string.Empty, "Tas Penuh", "Brankas", WorldPromptTone.Warning);
                }
            }
            else if (canForceRegister)
            {
                HasActivePrompt = true;
                Vector3 regPos = ResolveCounterPromptAnchor(store, nowMs, out _, out _);
                if (!hasLockpick)
                {
                    WorldPromptUi.TryDrawAtWorldPos(regPos, string.Empty, "Butuh Lockpick", "Mesin Kasir", WorldPromptTone.Warning);
                }
                else if (!CanFitDirtyMoney(store.RegisterPayoutMax))
                {
                    WorldPromptUi.TryDrawAtWorldPos(regPos, string.Empty, "Tas Penuh", "Mesin Kasir", WorldPromptTone.Warning);
                }
                else
                {
                    WorldPromptUi.TryDrawAtWorldPos(regPos, "E", "Bobol Kasir", "Lockpick", WorldPromptTone.Warning);
                }
            }

            DrawRobberyStatusHud();
        }

        private Vector3 ResolveCounterPromptAnchor(
            ShopLocation store,
            long nowMs,
            out bool hasTillProp,
            out Vector3 tillWorldPos)
        {
            bool isMloPharmacy = store != null && store.Brand == ShopBrand.HospitalPharmacy && store.RequiresInteriorLoaded;
            float promptZOffset = isMloPharmacy ? 0.42f : 0.35f;
            Vector3 fallback = store == null
                ? Vector3.Zero
                : new Vector3(store.CounterX, store.CounterY, store.CounterZ + (isMloPharmacy ? promptZOffset : 0.95f));
            hasTillProp = false;
            tillWorldPos = store == null ? Vector3.Zero : new Vector3(store.CounterX, store.CounterY, store.CounterZ);
            if (store == null || (store.Brand == ShopBrand.HospitalPharmacy && !isMloPharmacy))
            {
                return fallback;
            }

            if (string.Equals(_cachedTillStoreId, store.Id, StringComparison.Ordinal) &&
                nowMs - _lastTillProbeMs < CashRegisterProbeIntervalMs)
            {
                if (_hasCachedTill)
                {
                    hasTillProp = true;
                    tillWorldPos = _cachedTillPos - new Vector3(0f, 0f, promptZOffset);
                    return _cachedTillPos;
                }

                return fallback;
            }

            _cachedTillStoreId = store.Id;
            _lastTillProbeMs = nowMs;
            _hasCachedTill = false;

            if (isMloPharmacy)
            {
                int monitorObj = EvoVNatives.GetClosestObjectOfType(
                    store.CounterX,
                    store.CounterY,
                    store.CounterZ,
                    CashRegisterProbeRadiusMeters,
                    MloPharmacyMonitorModelHash);
                if (monitorObj != 0)
                {
                    Entity monitorEnt = Entity.FromHandle(monitorObj);
                    if (monitorEnt != null && monitorEnt.Exists())
                    {
                        tillWorldPos = monitorEnt.Position;
                        _cachedTillPos = tillWorldPos + new Vector3(0f, 0f, promptZOffset);
                        _hasCachedTill = true;
                        hasTillProp = true;
                        return _cachedTillPos;
                    }
                }

                return new Vector3(store.CounterX, store.CounterY, store.CounterZ + promptZOffset);
            }

            if (_tillModelHashes == null)
            {
                _tillModelHashes = new uint[CashRegisterModelNames.Length];
                for (int i = 0; i < CashRegisterModelNames.Length; i++)
                {
                    _tillModelHashes[i] = EvoVNatives.GetHashKey(CashRegisterModelNames[i]);
                }
            }

            for (int i = 0; i < _tillModelHashes.Length; i++)
            {
                int obj = EvoVNatives.GetClosestObjectOfType(
                    store.CounterX,
                    store.CounterY,
                    store.CounterZ,
                    CashRegisterProbeRadiusMeters,
                    _tillModelHashes[i]);
                if (obj != 0)
                {
                    Entity tillEnt = Entity.FromHandle(obj);
                    if (tillEnt != null && tillEnt.Exists())
                    {
                        tillWorldPos = tillEnt.Position;
                        _cachedTillPos = tillWorldPos + new Vector3(0f, 0f, promptZOffset);
                        _hasCachedTill = true;
                        hasTillProp = true;
                        return _cachedTillPos;
                    }
                }
            }

            return fallback;
        }

        private bool CanFitDirtyMoney(int amount)
        {
            return _catalog.TryGet(ActiveRobberySession.RobberyRewardItemName, out ItemDef dirtyDef)
                && _inventory.Inventory.CanAdd(dirtyDef, amount);
        }

        private void AwardRegisterDirtyMoney(long nowUnix)
        {
            if (_activeRobbery == null)
            {
                return;
            }

            int payout = _activeRobbery.RollRegisterPayout(_rng);
            bool added = _inventory.AddItem(ActiveRobberySession.RobberyRewardItemName, payout);
            if (!added)
            {
                _robberyRegisterPayoutBlocked = true;
                EvoVToast.Post("~y~EvoV: Tas penuh — uang kotor kasir tidak muat.", false);
                _logger?.Warn(ModuleName, $"Register payout skipped at '{_activeRobbery.Store.Id}': inventory full (+${payout} dirty_money).");
                return;
            }

            _robberyRegisterPayoutBlocked = false;
            _inventory.SaveNow("store-robbery-register");
            if (_catalog.TryGet(ActiveRobberySession.RobberyRewardItemName, out ItemDef dirtyDef))
            {
                _inventory.NotifyItemToast(
                    dirtyDef,
                    ItemToastKind.Received,
                    "+RAMPOK KASIR",
                    $"${payout:N0} Uang Kotor");
            }

            _robberyState.RecordRobbery(
                _activeRobbery.Store.Id,
                nowUnix,
                safeCracked: _activeRobbery.SafeLooted,
                alarmTriggered: _activeRobbery.AlarmTriggered,
                clerkKilled: _activeRobbery.ClerkState == ClerkRobberyState.Incapacitated);
            SaveRobberyState();
            SyncBlipCooldownVisuals(nowUnix);
            _logger?.Info(ModuleName, $"Register looted at '{_activeRobbery.Store.Id}': +${payout} dirty_money.");
        }

        private void HandleRegisterMinigameFinished(
            MinigameStatus status,
            long nowMs,
            long nowUnix,
            Ped playerPed,
            Vector3 playerPos)
        {
            CloseRegisterMinigameUi(playerPed, forceCleanup: true);

            if (_activeRobbery == null)
            {
                return;
            }

            if (status == MinigameStatus.Succeeded && _activeRobbery.CompleteRegisterLoot())
            {
                AwardRegisterDirtyMoney(nowUnix);
                if (_activeRobbery.ConsumeAlarmTrigger())
                {
                    _onReportRobberyAlarm?.Invoke(nowMs, playerPos, _activeRobbery.LethalEscalation);
                }
            }
            else if (status == MinigameStatus.Failed || status == MinigameStatus.FailedTimeout)
            {
                bool timedOut = status == MinigameStatus.FailedTimeout;
                bool lockpickBroke = ActiveRobberySession.ShouldBreakLockpickOnFailure(_rng.NextDouble(), timedOut);
                if (lockpickBroke && _inventory.Inventory.TryRemoveAmount(ActiveRobberySession.LockpickItemName, 1))
                {
                    _inventory.SaveNow("lockpick-break");
                    EvoVToast.Post("~r~EvoV: Lockpick patah saat membobol kasir!", false);
                    if (_catalog.TryGet(ActiveRobberySession.LockpickItemName, out ItemDef lockpickDef))
                    {
                        _inventory.NotifyItemToast(lockpickDef, ItemToastKind.Dropped, "LOCKPICK PATAH", "-1 Lockpick");
                    }
                }
                else
                {
                    EvoVToast.Post("~y~EvoV: Gagal membobol kasir — lockpick masih utuh.", false);
                }

                _onReportRobberyAlarm?.Invoke(nowMs, playerPos, _activeRobbery.LethalEscalation);
                _logger?.Info(ModuleName, $"Register forcing minigame failed at '{_activeRobbery.Store.Id}' ({status}, lockpickBroke={lockpickBroke}).");
            }
        }

        private void HandleSafeDialFinished(
            MinigameStatus status,
            long nowMs,
            long nowUnix,
            Ped playerPed,
            Vector3 playerPos)
        {
            ShopLocation store = _activeSafeStore;
            CloseSafeDialUi(playerPed, forceCleanup: true);

            if (store == null)
            {
                return;
            }

            if (status == MinigameStatus.Succeeded && _activeRobbery != null && !_activeRobbery.SafeLooted)
            {
                int payout = _activeRobbery.RollSafePayout(_rng);
                bool added = _inventory.AddItem(ActiveRobberySession.RobberyRewardItemName, payout);
                if (!added)
                {
                    EvoVToast.Post("~y~EvoV: Tas penuh — uang kotor brankas tidak muat.", false);
                    _logger?.Warn(ModuleName, $"Safe payout skipped at '{store.Id}': inventory full (+${payout} dirty_money).");
                    return;
                }

                _activeRobbery.MarkSafeLooted();
                _inventory.SaveNow("store-robbery-safe");
                if (_catalog.TryGet(ActiveRobberySession.RobberyRewardItemName, out ItemDef dirtyDef))
                {
                    _inventory.NotifyItemToast(
                        dirtyDef,
                        ItemToastKind.Received,
                        "+BRANKAS",
                        $"${payout:N0} Uang Kotor");
                }

                _robberyState.RecordRobbery(
                    store.Id,
                    nowUnix,
                    safeCracked: true,
                    alarmTriggered: true,
                    clerkKilled: _activeRobbery.ClerkState == ClerkRobberyState.Incapacitated);
                SaveRobberyState();
                SyncBlipCooldownVisuals(nowUnix);

                if (_activeRobbery.ConsumeAlarmTrigger())
                {
                    _onReportRobberyAlarm?.Invoke(nowMs, playerPos, _activeRobbery.LethalEscalation);
                }

                _logger?.Info(ModuleName, $"Safe cracked at '{store.Id}': +${payout} dirty_money.");
            }
            else if (status == MinigameStatus.FailedTimeout || status == MinigameStatus.Failed)
            {
                // Failed safe attempt still alerts police.
                _onReportRobberyAlarm?.Invoke(nowMs, playerPos, false);
            }
        }

        private void FinishRobberySession(long nowUnix, string reason)
        {
            if (_activeRobbery == null)
            {
                return;
            }

            if ((_activeRobbery.RegisterLooted && !_robberyRegisterPayoutBlocked) || _activeRobbery.SafeLooted || _activeRobbery.AlarmTriggered)
            {
                _robberyState.RecordRobbery(
                    _activeRobbery.Store.Id,
                    nowUnix,
                    safeCracked: _activeRobbery.SafeLooted,
                    alarmTriggered: _activeRobbery.AlarmTriggered,
                    clerkKilled: _activeRobbery.ClerkState == ClerkRobberyState.Incapacitated);
                SaveRobberyState();
                SyncBlipCooldownVisuals(nowUnix);
            }
            _robberyRegisterPayoutBlocked = false;

            _logger?.Debug(ModuleName, $"Ended robbery session at '{_activeRobbery.Store.Id}' (reason={reason}).");
            _activeRobbery = null;
            CurrentContextPrompt = string.Empty;
        }

        private void DrawRobberyStatusHud()
        {
            if (_activeRobbery == null)
            {
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float boxW = 390f;
            const float boxH = 62f;
            float x = (screenW - boxW) * 0.5f;
            const float y = 900f;

            _robberyHud.DrawRect(x, y, boxW, boxH, InventoryPalette.Bg);
            Color border = _activeRobbery.AlarmTriggered ? InventoryPalette.Warning : InventoryPalette.Accent;
            _robberyHud.DrawOutline(x, y, boxW, boxH, 1.5f, border);

            string title;
            if (!_activeRobbery.RegisterLooted)
            {
                int pct = (int)Math.Round(_activeRobbery.RegisterProgress * 100f);
                title = _activeRobbery.ClerkState == ClerkRobberyState.Intimidated
                    ? $"PERAMPOKAN KASIR — {pct}%"
                    : $"BONGKAR KASIR — {pct}%";
            }
            else if (!_activeRobbery.SafeLooted)
            {
                title = "KASIR KOSONG — CEK BRANKAS BELAKANG";
            }
            else
            {
                title = "PERAMPOKAN SELESAI — SEGERA KABUR!";
            }

            _robberyHud.DrawText(title, x + 14f, y + 8f, 0.30f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            string alarmBadge = _activeRobbery.AlarmTriggered ? "ALARM AKTIF" : "SENYAP";
            Color alarmColor = _activeRobbery.AlarmTriggered ? InventoryPalette.Warning : InventoryPalette.Success;
            _robberyHud.DrawText(alarmBadge, x + boxW - 14f, y + 8f, 0.26f, alarmColor, Alignment.Right, Font.ChaletLondon);

            // Progress bar.
            float barX = x + 14f;
            float barY = y + 38f;
            float barW = boxW - 28f;
            const float barH = 12f;
            _robberyHud.DrawRect(barX, barY, barW, barH, InventoryPalette.BgSolid);
            float fill = _activeRobbery.RegisterLooted ? 1f : _activeRobbery.RegisterProgress;
            _robberyHud.DrawRect(barX, barY, barW * fill, barH, _activeRobbery.RegisterLooted ? InventoryPalette.Success : InventoryPalette.Accent);
            _robberyHud.DrawOutline(barX, barY, barW, barH, 1f, InventoryPalette.OutlineVariant);
        }

        private bool IsPlayerAimingAtClerkOrCounter(Ped playerPed, ShopLocation store)
        {
            int playerId = EvoVNatives.GetPlayerId();
            if (!EvoVNatives.IsPlayerFreeAiming(playerId))
            {
                return false;
            }

            if (_clerkHandles.TryGetValue(store.Id, out int clerkHandle) && clerkHandle != 0)
            {
                if (EvoVNatives.TryGetEntityPlayerIsFreeAimingAt(playerId, out int aimedHandle) && aimedHandle == clerkHandle)
                {
                    return true;
                }
            }

            // Fallback: player is aiming a weapon inside the store close to the counter.
            Vector3 pos = playerPed.Position;
            return store.DistanceSquaredTo(pos.X, pos.Y, pos.Z) <= (5.5f * 5.5f);
        }

        private static bool IsPlayerHoldingWeapon(Ped playerPed)
        {
            Weapon cur = playerPed.Weapons?.Current;
            return cur != null && cur.Hash != WeaponHash.Unarmed;
        }

        private Ped GetLiveClerkPed(string storeId, out int handle)
        {
            handle = 0;
            if (string.IsNullOrEmpty(storeId) || !_clerkHandles.TryGetValue(storeId, out handle) || handle == 0)
            {
                return null;
            }

            Ped ped = Entity.FromHandle(handle) as Ped;
            return ped != null && ped.Exists() ? ped : null;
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
            _ui.ResetInputState();
            _combatSuppressUntilMs = _lastNowMs + CombatSuppressAfterCloseMs;
            EvoVUiCanvas.SuppressCombatControls();
            _inventory.SaveNow("shop-close");
        }

        private void CloseSafeDialUi(Ped playerPed = null, bool forceCleanup = false)
        {
            if (!forceCleanup && !_safeDialUi.IsActive && _activeSafeStore == null && _pedAnimator.ActiveKind != MinigameAnimKind.SafeCrack)
            {
                return;
            }

            _safeDialUi.Cancel();
            _activeSafeStore = null;
            _pedAnimator.Stop(playerPed ?? Game.Player?.Character);
            _combatSuppressUntilMs = _lastNowMs + CombatSuppressAfterCloseMs;
            EvoVUiCanvas.SuppressCombatControls();
        }

        private void CloseRegisterMinigameUi(Ped playerPed = null, bool forceCleanup = false)
        {
            if (!forceCleanup && !_registerMinigameUi.IsActive && _pedAnimator.ActiveKind != MinigameAnimKind.RegisterForce)
            {
                return;
            }

            _registerMinigameUi.Cancel();
            _pedAnimator.Stop(playerPed ?? Game.Player?.Character);
            _combatSuppressUntilMs = _lastNowMs + CombatSuppressAfterCloseMs;
            EvoVUiCanvas.SuppressCombatControls();
        }

        private void CloseAllUi()
        {
            CloseShopUi();
            CloseSafeDialUi();
            CloseRegisterMinigameUi();
            _registerMenuUi.Close();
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

        private void DismissClerkForShift(ShopLocation loc)
        {
            if (loc == null)
            {
                return;
            }

            if (_clerkHandles.TryGetValue(loc.Id, out int handle))
            {
                Ped ped = Entity.FromHandle(handle) as Ped;
                CleanupClerkPed(handle, ped);
                _clerkHandles.Remove(loc.Id);
            }

            // Also remove any vanilla GTA V ambient clerk ped behind the counter.
            DeduplicateAmbientClerks(loc, keepHandle: 0, radiusMeters: 2.8f);
        }

        private bool TryAdoptExistingClerk(ShopLocation loc, uint expectedModelHash)
        {
            Ped[] nearby = World.GetNearbyPeds(new Vector3(loc.ClerkX, loc.ClerkY, loc.ClerkZ), 2.6f);
            if (nearby == null || nearby.Length == 0)
            {
                return false;
            }

            Ped adopted = null;
            for (int i = 0; i < nearby.Length; i++)
            {
                Ped p = nearby[i];
                if (p == null || !p.Exists() || p.IsPlayer || !p.IsHuman)
                {
                    continue;
                }

                bool matchesModel = expectedModelHash != 0u && unchecked((uint)p.Model.Hash) == expectedModelHash;
                bool rightBehindCounter = loc.ClerkDistanceSquaredTo(p.Position.X, p.Position.Y, p.Position.Z) <= (1.75f * 1.75f);
                if (!matchesModel && !rightBehindCounter)
                {
                    continue;
                }

                if (adopted == null && !p.IsDead)
                {
                    adopted = p;
                }
                else
                {
                    CleanupClerkPed(p.Handle, p);
                }
            }

            if (adopted == null)
            {
                return false;
            }

            int pedHandle = adopted.Handle;
            EvoVNatives.SetEntityAsMissionEntity(pedHandle, true, true);
            if (loc.RequiresInteriorLoaded)
            {
                EvoVNatives.FreezeEntityPosition(pedHandle, false);
                adopted.Position = new Vector3(loc.ClerkX, loc.ClerkY, loc.ClerkZ);
            }
            EvoVNatives.SetEntityHeading(pedHandle, loc.ClerkHeading);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(pedHandle, true);
            EvoVNatives.SetPedDropsWeaponsWhenDead(pedHandle, false);
            bool hasScenario = !string.IsNullOrWhiteSpace(loc.ClerkScenario);
            if (!loc.CanBeRobbed)
            {
                adopted.IsInvincible = true;
                EvoVNatives.FreezeEntityPosition(pedHandle, true);
            }

            if (hasScenario)
            {
                EnsureClerkSeatedAnim(loc, pedHandle);
            }
            else
            {
                EvoVNatives.TaskStandStill(pedHandle, -1);
            }
            _clerkHandles[loc.Id] = pedHandle;
            _logger?.Debug(ModuleName, $"Adopted existing vanilla clerk for '{loc.Id}' (handle={pedHandle}).");
            return true;
        }

        private void DeduplicateAmbientClerks(ShopLocation loc, int keepHandle, float radiusMeters = 2.6f)
        {
            if (loc == null)
            {
                return;
            }

            if (_clerkModelHash == 0u)
            {
                _clerkModelHash = EvoVNatives.GetHashKey(ShopClerkPolicy.DefaultClerkModelName);
            }

            Ped[] nearby = World.GetNearbyPeds(new Vector3(loc.ClerkX, loc.ClerkY, loc.ClerkZ), radiusMeters);
            if (nearby == null || nearby.Length == 0)
            {
                return;
            }

            for (int i = 0; i < nearby.Length; i++)
            {
                Ped p = nearby[i];
                if (p == null || !p.Exists() || p.IsPlayer || p.Handle == keepHandle || !p.IsHuman)
                {
                    continue;
                }

                uint pedModel = unchecked((uint)p.Model.Hash);
                bool isClerkModel =
                    (_clerkModelHash != 0u && pedModel == _clerkModelHash) ||
                    (_hospitalClerkModelHash != 0u && pedModel == _hospitalClerkModelHash);
                if (isClerkModel)
                {
                    CleanupClerkPed(p.Handle, p);
                }
            }
        }

        private int GetBankBalance()
        {
            CharacterProfile profile = _survivalState?.ActiveProfile;
            return profile != null ? Math.Max(0, profile.BankBalance) : 0;
        }

        private bool ApplyBankDelta(int delta, string txTitle)
        {
            CharacterProfile profile = _survivalState?.ActiveProfile;
            if (profile == null)
            {
                return false;
            }

            long current = Math.Max(0, profile.BankBalance);
            long next = current + delta;
            if (next < 0L || next > int.MaxValue)
            {
                return false;
            }

            profile.BankBalance = (int)next;
            _survivalState.ForceAutoSave("shop-bank-tx");
            if (!string.IsNullOrWhiteSpace(txTitle))
            {
                _onRecordBankTransaction?.Invoke(txTitle, delta);
            }

            return true;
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

        private void SaveRobberyState()
        {
            if (_robberyStore == null || string.IsNullOrWhiteSpace(_boundProfileId))
            {
                return;
            }

            try
            {
                _robberyStore.Save(_boundProfileId, _robberyState);
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Failed saving store robbery cooldown state.", ex);
            }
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

        private void SyncMloDoorLocks(Vector3 playerPos)
        {
            const float doorSyncRadiusSq = 40f * 40f;
            for (int i = 0; i < _locations.Count; i++)
            {
                ShopLocation loc = _locations[i];
                if (loc == null || loc.DoorLocks == null || loc.DoorLocks.Count == 0)
                {
                    continue;
                }

                if (loc.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) > doorSyncRadiusSq)
                {
                    continue;
                }

                if (!IsLocationAvailable(loc))
                {
                    continue;
                }

                for (int d = 0; d < loc.DoorLocks.Count; d++)
                {
                    ShopDoorLockSpec door = loc.DoorLocks[d];
                    bool desiredLocked = (_devDoorLocks != null &&
                        _devDoorLocks.TryGetOverride(door.ModelHash, door.X, door.Y, door.Z, out bool devLocked))
                        ? devLocked
                        : door.Locked;
                    EvoVNatives.SetStateOfClosestDoorOfType(door.ModelHash, door.X, door.Y, door.Z, desiredLocked, 0.0f, false);
                    EvoVNatives.SetLockedUnstreamedInDoorOfType(door.ModelHash, door.X, door.Y, door.Z, desiredLocked);
                }
            }

            if (_devDoorLocks != null && _devDoorLocks.Count > 0)
            {
                const float devSyncRadiusSq = 50f * 50f;
                IReadOnlyList<DevDoorOverride> overrides = _devDoorLocks.GetAll();
                for (int i = 0; i < overrides.Count; i++)
                {
                    DevDoorOverride entry = overrides[i];
                    float dx = entry.X - playerPos.X;
                    float dy = entry.Y - playerPos.Y;
                    float dz = entry.Z - playerPos.Z;
                    if (dx * dx + dy * dy + dz * dz > devSyncRadiusSq)
                    {
                        continue;
                    }

                    EvoVNatives.SetStateOfClosestDoorOfType(entry.ModelHash, entry.X, entry.Y, entry.Z, entry.Locked, 0.0f, false);
                    EvoVNatives.SetLockedUnstreamedInDoorOfType(entry.ModelHash, entry.X, entry.Y, entry.Z, entry.Locked);
                }
            }
        }

        private void SyncNearbyClerks(Vector3 playerPos)
        {
            bool anyRetailNeedsSpawn = false;
            bool anyHospitalNeedsSpawn = false;
            for (int i = 0; i < _locations.Count; i++)
            {
                ShopLocation loc = _locations[i];
                if (!IsLocationAvailable(loc))
                {
                    continue;
                }

                bool hasHandle = _clerkHandles.TryGetValue(loc.Id, out int handle);
                Ped existing = hasHandle ? Entity.FromHandle(handle) as Ped : null;
                bool exists = existing != null && existing.Exists();
                bool isThisStoreBeingRobbed = _activeRobbery != null && string.Equals(_activeRobbery.Store.Id, loc.Id, StringComparison.Ordinal);
                bool isThisStoreOnShift = _shiftController.IsShiftActive && string.Equals(_shiftController.ActiveStoreId, loc.Id, StringComparison.Ordinal);

                if (hasHandle && !exists)
                {
                    _clerkHandles.Remove(loc.Id);
                    hasHandle = false;
                }

                float distSq = loc.ClerkDistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z);
                bool shouldExist = !isThisStoreOnShift && ShopClerkPolicy.ShouldClerkBeSpawned(hasHandle, distSq);
                if (shouldExist && !hasHandle && !isThisStoreBeingRobbed)
                {
                    if (loc.Brand == ShopBrand.HospitalPharmacy)
                    {
                        anyHospitalNeedsSpawn = true;
                    }
                    else
                    {
                        anyRetailNeedsSpawn = true;
                    }

                    TrySpawnClerk(loc);
                }
                else if (!shouldExist && hasHandle)
                {
                    CleanupClerkPed(handle, existing);
                    _clerkHandles.Remove(loc.Id);
                }
                else if (shouldExist && hasHandle && distSq <= (16f * 16f))
                {
                    DeduplicateAmbientClerks(loc, keepHandle: handle);
                    EnsureClerkSeatedAnim(loc, handle);
                }
                else if (isThisStoreOnShift && distSq <= (16f * 16f))
                {
                    DeduplicateAmbientClerks(loc, keepHandle: 0, radiusMeters: 2.8f);
                }
            }

            if (!anyRetailNeedsSpawn && _clerkModelRequested && _clerkModelHash != 0u)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_clerkModelHash));
                _clerkModelRequested = false;
            }

            if (!anyHospitalNeedsSpawn && _hospitalClerkModelRequested && _hospitalClerkModelHash != 0u)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_hospitalClerkModelHash));
                _hospitalClerkModelRequested = false;
            }
        }

        private void TrySpawnClerk(ShopLocation loc)
        {
            bool isHospital = loc.Brand == ShopBrand.HospitalPharmacy;
            uint modelHash;
            bool modelRequested;
            if (isHospital)
            {
                if (_hospitalClerkModelHash == 0u)
                {
                    _hospitalClerkModelHash = EvoVNatives.GetHashKey(ShopClerkPolicy.HospitalClerkModelName);
                }

                modelHash = _hospitalClerkModelHash;
                modelRequested = _hospitalClerkModelRequested;
            }
            else
            {
                if (_clerkModelHash == 0u)
                {
                    _clerkModelHash = EvoVNatives.GetHashKey(ShopClerkPolicy.DefaultClerkModelName);
                }

                modelHash = _clerkModelHash;
                modelRequested = _clerkModelRequested;
            }

            if (modelHash == 0u)
            {
                return;
            }

            // Adopt any existing vanilla GTA V clerk ped behind the counter instead of spawning a duplicate.
            if (TryAdoptExistingClerk(loc, modelHash))
            {
                return;
            }

            int modelInt = unchecked((int)modelHash);
            if (!EvoVNatives.HasModelLoaded(modelInt))
            {
                if (!modelRequested)
                {
                    EvoVNatives.RequestModel(modelInt);
                    if (isHospital)
                    {
                        _hospitalClerkModelRequested = true;
                    }
                    else
                    {
                        _clerkModelRequested = true;
                    }
                }

                return;
            }

            EvoVNatives.RequestCollisionAtCoord(loc.ClerkX, loc.ClerkY, loc.ClerkZ);
            int pedHandle = EvoVNatives.CreatePed(
                CivilianPedType,
                modelHash,
                loc.ClerkX,
                loc.ClerkY,
                loc.ClerkZ,
                loc.ClerkHeading);
            if (pedHandle == 0)
            {
                return;
            }

            EvoVNatives.SetEntityAsMissionEntity(pedHandle, true, true);
            EvoVNatives.SetEntityHeading(pedHandle, loc.ClerkHeading);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(pedHandle, true);
            EvoVNatives.SetPedDropsWeaponsWhenDead(pedHandle, false);
            bool hasScenario = !string.IsNullOrWhiteSpace(loc.ClerkScenario);
            if (!loc.CanBeRobbed)
            {
                Ped spawnedPed = Entity.FromHandle(pedHandle) as Ped;
                if (spawnedPed != null && spawnedPed.Exists())
                {
                    spawnedPed.IsInvincible = true;
                }

                EvoVNatives.FreezeEntityPosition(pedHandle, true);
            }

            if (hasScenario)
            {
                EnsureClerkSeatedAnim(loc, pedHandle);
            }
            else
            {
                EvoVNatives.TaskStandStill(pedHandle, -1);
            }

            _clerkHandles[loc.Id] = pedHandle;
            _logger?.Debug(ModuleName, $"Spawned shop clerk for '{loc.Id}' (handle={pedHandle}).");
        }

        private static void EnsureClerkSeatedAnim(ShopLocation loc, int pedHandle)
        {
            if (loc == null || pedHandle == 0 || string.IsNullOrWhiteSpace(loc.ClerkScenario))
            {
                return;
            }

            string animDict = loc.ClerkScenario;
            const string animName = "base";
            if (!EvoVNatives.HasAnimDictLoaded(animDict))
            {
                EvoVNatives.RequestAnimDict(animDict);
                return;
            }

            if (!EvoVNatives.IsEntityPlayingAnim(pedHandle, animDict, animName, 3))
            {
                EvoVNatives.SetEntityHeading(pedHandle, loc.ClerkHeading);
                EvoVNatives.TaskPlayAnim(pedHandle, animDict, animName, 8.0f, -8.0f, -1, 1);
            }
        }

        private void RemoveAllClerks()
        {
            if (_clerkHandles.Count > 0)
            {
                foreach (KeyValuePair<string, int> kv in _clerkHandles)
                {
                    Ped ped = Entity.FromHandle(kv.Value) as Ped;
                    CleanupClerkPed(kv.Value, ped);
                }

                _clerkHandles.Clear();
            }

            if (_clerkModelRequested && _clerkModelHash != 0u)
            {
                try
                {
                    EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_clerkModelHash));
                }
                catch
                {
                    // Ignore cleanup errors during abort.
                }

                _clerkModelRequested = false;
            }

            if (_hospitalClerkModelRequested && _hospitalClerkModelHash != 0u)
            {
                try
                {
                    EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_hospitalClerkModelHash));
                }
                catch
                {
                    // Ignore cleanup errors during abort.
                }

                _hospitalClerkModelRequested = false;
            }
        }

        private static void CleanupClerkPed(int handle, Ped ped)
        {
            try
            {
                if (handle != 0)
                {
                    EvoVNatives.FreezeEntityPosition(handle, false);
                }

                if (ped != null && ped.Exists())
                {
                    ped.Delete();
                }
                else if (handle != 0)
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(handle);
                }
            }
            catch
            {
                // Ignore entity cleanup errors during script abort or unload.
            }
        }

        private void CreateBlips()
        {
            RemoveAllBlips();
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            for (int i = 0; i < _locations.Count; i++)
            {
                ShopLocation loc = _locations[i];
                if (!IsLocationAvailable(loc))
                {
                    continue;
                }

                int blip = EvoVNatives.AddBlipForCoord(loc.CounterX, loc.CounterY, loc.CounterZ);
                if (blip == 0)
                {
                    continue;
                }

                bool onCooldown = loc.CanBeRobbed && _robberyState.IsStoreOnCooldown(loc.Id, nowUnix);
                EvoVNatives.SetBlipSprite(blip, loc.BlipSprite);
                EvoVNatives.SetBlipColour(blip, onCooldown ? ShopLocation.BlipColorCooldown : loc.BlipColor);
                EvoVNatives.SetBlipScale(blip, 0.80f);
                EvoVNatives.SetBlipAsShortRange(blip, loc.BlipShortRange);
                string blipBaseName = loc.RequiresInteriorLoaded ? loc.Name : ShopCatalog.BrandBlipName(loc.Brand);
                EvoVNatives.SetBlipName(
                    blip,
                    onCooldown
                        ? blipBaseName + " (Tutup)"
                        : blipBaseName);

                _blipByStoreId[loc.Id] = blip;
                _blipCooldownVisual[loc.Id] = onCooldown;
                _blipHandles.Add(blip);
            }

            _blipsCreated = true;
            _logger?.Debug(ModuleName, $"Created {_blipHandles.Count} protected shop & hospital pharmacy blips.");
        }

        private void SyncBlipCooldownVisuals(long nowUnix)
        {
            if (!_blipsCreated)
            {
                return;
            }

            for (int i = 0; i < _locations.Count; i++)
            {
                ShopLocation loc = _locations[i];
                if (loc == null || !_blipByStoreId.TryGetValue(loc.Id, out int blip) || blip == 0)
                {
                    continue;
                }

                bool onCooldown = loc.CanBeRobbed && _robberyState.IsStoreOnCooldown(loc.Id, nowUnix);
                if (_blipCooldownVisual.TryGetValue(loc.Id, out bool prev) && prev == onCooldown)
                {
                    continue;
                }

                _blipCooldownVisual[loc.Id] = onCooldown;
                if (EvoVNatives.DoesBlipExist(blip))
                {
                    EvoVNatives.SetBlipColour(blip, onCooldown ? ShopLocation.BlipColorCooldown : loc.BlipColor);
                    EvoVNatives.SetBlipName(
                        blip,
                        onCooldown
                            ? ShopCatalog.BrandBlipName(loc.Brand) + " (Tutup)"
                            : ShopCatalog.BrandBlipName(loc.Brand));
                }
            }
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

            _blipByStoreId.Clear();
            _blipCooldownVisual.Clear();
            _blipsCreated = false;
        }
    }
}
