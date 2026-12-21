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

namespace EvoV.Fishing
{
    /// <summary>
    /// Manages the Fishing gameplay loop: protected map blips (recommended spots, Legal Fish
    /// Market, and Illegal Black Market Fish Fence), dynamic water detection, safe
    /// <c>WORLD_HUMAN_STAND_FISHING</c> scenario handling, cast/wait/bite HUD with Bobber Lv.3
    /// sonar preview, Tension Ring reel-in minigame with 5-component tool/bait upgrades,
    /// unified Tackle Shop &amp; Fence UI, legal cash &amp; illegal <c>dirty_money</c> sales,
    /// and per-profile persistent stats.
    /// </summary>
    public sealed class FishingModule : IEvoVModule, IDisposable
    {
        private const string ModuleName = "Fishing";
        private const string FishingRodPropModel = "prop_fishing_rod_01";
        private const string FishingCarryAnimDict = "amb@world_human_stand_fishing@base";
        private const string FishingCarryAnimName = "base";
        private const string FishingAnimDict = "amb@world_human_stand_fishing@idle_a";
        private const string FishingAnimName = "idle_c";
        private const int LeftHandBoneId = 60309; // PH_L_Hand
        private const int CarryAnimFlags = 49; // 1 (Loop) | 16 (UpperBody) | 32 (AllowPlayerControl)
        private const int PlayerControlGroup = 0;
        private const long WaterProbeIntervalMs = 250;
        private const long ToastDurationMs = 3400;
        private const long CombatSuppressAfterCloseMs = 400;
        private const float ShopAbandonDistanceSq = 6.5f * 6.5f;
        private static readonly string[] WaitEllipses = { string.Empty, ".", "..", "..." };

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly SurvivalStateService _survivalState;
        private readonly FishingStatsStore _statsStore;
        private readonly Func<bool> _isBlocked;
        private readonly Action<long, Vector3, bool> _onReportIllegalSale;
        private readonly EvoVLogger _logger;
        private readonly TensionRingMinigameUi _tensionRingUi;
        private readonly FishingShopUi _shopUi = new FishingShopUi();
        private readonly FishingSessionState _session = new FishingSessionState();
        private readonly EvoVUiCanvas _hud = new EvoVUiCanvas();
        private readonly HashSet<int> _blipHandles = new HashSet<int>();
        private readonly Random _rng = new Random();
        private readonly Action<FishBuyerDef, FishingShopCommand> _shopCommandHandler;

        private FishingPersistenceData _stats = new FishingPersistenceData();
        private string _boundProfileId;
        private bool _blipsCreated;
        private bool _scenarioStarted;
        private bool _rodEquipped;
        private int _equippedRodSlot = -1;
        private bool _pendingRodSpawn;
        private bool _carryAnimActive;
        private Model _rodModel;
        private int _rodPropHandle;
        private long _lastNowMs;
        private long _nextWaterProbeMs;
        private long _combatSuppressUntilMs;
        private Vector3 _shopFramePlayerPos;
        private long _shopFrameNowMs;
        private bool _cachedNearWater;
        private FishingZoneKind _cachedWaterZone = FishingZoneKind.Coastal;
        private string _cachedSpotLabel = "Pesisir";
        private bool _waitBiteKeyRelease;
        private long _biteStartedAtMs;

        private string _bannerText = string.Empty;
        private bool _bannerIsWarning;
        private long _bannerUntilMs;

        public FishingModule(
            InventoryService inventory,
            ItemDefCatalog catalog,
            SurvivalStateService survivalState,
            FishingStatsStore statsStore,
            Func<bool> isBlocked = null,
            Action<long, Vector3, bool> onReportIllegalSale = null,
            EvoVLogger logger = null,
            string storageRoot = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _survivalState = survivalState;
            _statsStore = statsStore;
            _isBlocked = isBlocked;
            _onReportIllegalSale = onReportIllegalSale;
            _logger = logger;
            _tensionRingUi = new TensionRingMinigameUi(storageRoot);
            _shopCommandHandler = OnShopCommand;
            _inventory.CustomItemUseHandler = HandleCustomItemUse;
            _inventory.CustomSlotEquippedChecker = IsFishingRodSlotEquipped;
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public bool IsActive => _session.IsActive || _tensionRingUi.IsActive || _shopUi.IsOpen;

        public bool IsReeling => _tensionRingUi.IsActive || _shopUi.IsOpen;

        public string CurrentContextPrompt { get; private set; } = string.Empty;

        public bool IsProtectedBlipHandle(int blipHandle)
        {
            return blipHandle != 0 && _blipHandles.Contains(blipHandle);
        }

        public void OnSandboxEnter()
        {
            CancelSession(Game.Player?.Character, clearBanner: true);
            HolsterFishingRod(Game.Player?.Character, notify: false);
            _shopUi.Close();
            _combatSuppressUntilMs = 0;
            CurrentContextPrompt = string.Empty;
            _nextWaterProbeMs = 0;
            _cachedNearWater = false;

            _boundProfileId = _survivalState?.ActiveProfile?.Id;
            _stats = (_statsStore != null && !string.IsNullOrWhiteSpace(_boundProfileId))
                ? _statsStore.Load(_boundProfileId)
                : new FishingPersistenceData();
            _stats.EnsureValidUpgradeLevels();

            CreateBlips();
        }

        public void OnSandboxExit()
        {
            CancelSession(Game.Player?.Character, clearBanner: true);
            HolsterFishingRod(Game.Player?.Character, notify: false);
            _shopUi.Close();
            _combatSuppressUntilMs = 0;
            CurrentContextPrompt = string.Empty;
            SaveStats();
            _boundProfileId = null;
            RemoveAllBlips();
        }

        public void Dispose()
        {
            CancelSession(Game.Player?.Character, clearBanner: true);
            HolsterFishingRod(Game.Player?.Character, notify: false);
            _shopUi.Close();
            SaveStats();
            RemoveAllBlips();
        }

        public void Update(long nowMs)
        {
            long dtMs = _lastNowMs > 0 && nowMs >= _lastNowMs ? Math.Min(100, nowMs - _lastNowMs) : 16;
            _lastNowMs = nowMs;

            if (!_blipsCreated)
            {
                CreateBlips();
            }

            Ped playerPed = Game.Player?.Character;
            if (playerPed == null || !playerPed.Exists())
            {
                CurrentContextPrompt = string.Empty;
                CancelSession(null, clearBanner: false);
                _shopUi.Close();
                return;
            }

            bool blocked = (_isBlocked != null && _isBlocked()) || Game.IsPaused;
            if (blocked)
            {
                CurrentContextPrompt = string.Empty;
                if (_session.IsActive || _tensionRingUi.IsActive)
                {
                    CancelSession(playerPed, clearBanner: false);
                }

                if (_shopUi.IsOpen)
                {
                    _shopUi.Close();
                }

                return;
            }

            // Tackle Shop / Black Market Fence UI open
            if (_shopUi.IsOpen)
            {
                CurrentContextPrompt = string.Empty;
                FishBuyerDef buyer = _shopUi.ActiveBuyer;
                Vector3 pos = playerPed.Position;
                if (playerPed.IsDead || playerPed.IsRagdoll || playerPed.IsInVehicle()
                    || buyer == null || buyer.DistanceSquaredTo(pos.X, pos.Y, pos.Z) > ShopAbandonDistanceSq)
                {
                    CloseShopUi(nowMs);
                    return;
                }

                _shopFramePlayerPos = pos;
                _shopFrameNowMs = nowMs;
                _shopUi.UpdateAndDraw(_inventory, _catalog, _stats, nowMs, _shopCommandHandler);
                if (!_shopUi.IsOpen)
                {
                    EvoVUiCanvas.SuppressCombatControls();
                    _combatSuppressUntilMs = nowMs + CombatSuppressAfterCloseMs;
                }

                return;
            }

            EvoVUiCanvas.SuppressCombatDuringGrace(ref _combatSuppressUntilMs, nowMs);

            // Keep equipped fishing rod prop synced, attached, and auto-holstered on unsafe states.
            UpdateEquippedRodState(playerPed);

            // Active fishing session update (CastingWaiting -> BiteWindow -> Reeling).
            if (_session.IsActive || _tensionRingUi.IsActive)
            {
                CurrentContextPrompt = string.Empty;
                UpdateFishingAnim(playerPed);
                UpdateActiveSession(playerPed, nowMs, dtMs);
                DrawBannerIfActive(nowMs);
                return;
            }

            // Ensure fishing animation never leaks if player isn't actively fishing.
            if (_scenarioStarted)
            {
                StopFishingScenario(playerPed);
            }

            // Idle: check buyers first, then dynamic water proximity.
            UpdateIdleInteraction(playerPed, nowMs);
            DrawBannerIfActive(nowMs);
        }

        private void UpdateIdleInteraction(Ped playerPed, long nowMs)
        {
            CurrentContextPrompt = string.Empty;

            if (playerPed.IsDead || playerPed.IsRagdoll || playerPed.IsInVehicle() || playerPed.IsSwimming || playerPed.IsSwimmingUnderWater)
            {
                return;
            }

            Vector3 pos = playerPed.Position;

            // 1. Fish Buyers & Upgrade Shops (Legal Fish Market & Illegal Black Market Fence).
            FishBuyerDef buyer = FishingCatalog.FindBuyerInRange(pos.X, pos.Y, pos.Z);
            if (buyer != null)
            {
                CurrentContextPrompt = $"[E] {buyer.Name}";

                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                {
                    _shopUi.Open(buyer);
                    MinigameAudio.PlayDialClick();
                }

                return;
            }

            // 2. Dynamic water detection (throttled every 250ms).
            if (nowMs >= _nextWaterProbeMs)
            {
                _nextWaterProbeMs = nowMs + WaterProbeIntervalMs;
                _cachedNearWater = ProbeWaterInFront(playerPed, out _cachedWaterZone, out _cachedSpotLabel);
            }

            if (!_cachedNearWater)
            {
                return;
            }

            bool hasRod = _inventory.Inventory.GetTotalAmount(FishingCatalog.ItemFishingRod) > 0;
            if (!hasRod)
            {
                CurrentContextPrompt = $"Spot Memancing ({_cachedSpotLabel}) — Beli Fishing Rod di 24/7";
                return;
            }

            if (!_rodEquipped)
            {
                CurrentContextPrompt = "Pegang Fishing Rod untuk memancing";
                return;
            }

            if (!FishingUpgradeCatalog.TrySelectBestBait(_inventory.Inventory, out FishingBaitKind bestBait))
            {
                CurrentContextPrompt = $"Spot Memancing ({_cachedSpotLabel}) — Butuh Umpan (beli di 24/7 atau Fish Market)";
                return;
            }

            string zoneName = FishingCatalog.ZoneDisplayName(_cachedWaterZone);
            string spotPart = string.Equals(_cachedSpotLabel, zoneName, StringComparison.OrdinalIgnoreCase)
                ? zoneName
                : $"{_cachedSpotLabel} • {zoneName}";
            CurrentContextPrompt = $"[E] Mulai Memancing ({spotPart} • {FishingUpgradeCatalog.BaitLabel(bestBait)})";
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
            if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
            {
                StartFishingCast(playerPed, _cachedWaterZone, bestBait, nowMs);
            }
        }

        private void StartFishingCast(Ped playerPed, FishingZoneKind zone, FishingBaitKind bait, long nowMs)
        {
            string baitItem = FishingUpgradeCatalog.BaitItemName(bait);
            if (!_inventory.Inventory.TryRemoveAmount(baitItem, 1))
            {
                ShowBanner("Umpan habis! Beli umpan di 24/7 atau Fish Market.", isWarning: true, nowMs);
                return;
            }

            _inventory.SaveNow("fishing-consume-bait");
            FishingEffectiveStats gearStats = FishingUpgradeCatalog.ComputeStats(_stats, bait);
            _session.BeginCast(zone, gearStats: gearStats);
            _waitBiteKeyRelease = true;
            StartFishingScenario(playerPed);
            MinigameAudio.PlayDialClick();
            _logger?.Info(ModuleName, $"Started fishing cast in zone={zone}, bait={bait}, rig=({gearStats.RodLevel}/{gearStats.LineLevel}/{gearStats.HookLevel}/{gearStats.BobberLevel}).");
        }

        private void UpdateActiveSession(Ped playerPed, long nowMs, long dtMs)
        {
            if (playerPed.IsDead || playerPed.IsRagdoll || playerPed.IsInVehicle() || playerPed.IsSwimming || playerPed.IsSwimmingUnderWater)
            {
                CancelSession(playerPed, clearBanner: false);
                ShowBanner("Memancing dibatalkan.", isWarning: true, nowMs);
                return;
            }

            if (_session.Phase == FishingPhase.Reeling)
            {
                MinigameStatus status = _tensionRingUi.UpdateAndDraw(nowMs);
                if (status != MinigameStatus.Active)
                {
                    HandleReelFinished(status, playerPed, nowMs);
                }

                return;
            }

            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Jump, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Attack, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendCancel, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendPauseAlternate, true);

            if (_waitBiteKeyRelease)
            {
                bool stillHeld =
                    EvoVNatives.IsDisabledControlPressed(PlayerControlGroup, (int)Control.Context)
                    || EvoVNatives.IsDisabledControlPressed(PlayerControlGroup, (int)Control.Jump);
                if (!stillHeld)
                {
                    _waitBiteKeyRelease = false;
                }
            }

            if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendCancel)
                || EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendPauseAlternate))
            {
                CancelSession(playerPed, clearBanner: false);
                EvoVUiCanvas.SuppressCombatControls();
                _combatSuppressUntilMs = nowMs + CombatSuppressAfterCloseMs;
                ShowBanner("Memancing dibatalkan.", isWarning: false, nowMs);
                return;
            }

            _session.Step(dtMs, out bool biteJustStarted, out bool biteExpired);
            if (biteJustStarted)
            {
                _biteStartedAtMs = nowMs;
                MinigameAudio.PlayTumblerLock();
            }
            else if (biteExpired)
            {
                MinigameAudio.PlayFailBuzz();
                StopFishingScenario(playerPed);
                ShowBanner("Terlambat! Ikan lepas dari kail.", isWarning: true, nowMs);
                return;
            }

            if (_session.Phase == FishingPhase.BiteWindow && !_waitBiteKeyRelease)
            {
                bool hookPressed =
                    EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context)
                    || EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Jump)
                    || EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Attack);
                if (hookPressed && _session.TryHookBite())
                {
                    FishingCatchRoll pending = _session.PendingCatch;
                    FishingEffectiveStats gear = _session.ActiveStats;
                    string subtitle = pending.Species.IsIllegal
                        ? $"TARIKAN BERAT • SPESIES DILINDUNGI ({FishingCatalog.ZoneDisplayName(_session.Zone)})"
                        : $"{FishingCatalog.ZoneDisplayName(_session.Zone)} • Rod {gear.RodLevel} • Line {gear.LineLevel} • Hook {gear.HookLevel}";

                    float effectiveZoneWidth = pending.Species.ZoneWidthDeg + gear.ZoneWidthBonusDeg;
                    _tensionRingUi.Open(
                        title: pending.Species.IsIllegal ? "TARIK IKAN LANGKA!" : "TARIK IKAN",
                        subtitle: subtitle,
                        difficulty01: pending.Species.Difficulty01,
                        zoneWidthDeg: effectiveZoneWidth,
                        timeLimitMs: pending.Species.ReelTimeLimitMs,
                        isIllegalAccent: pending.Species.IsIllegal,
                        nowMs: nowMs,
                        modifiers: gear.ToTensionRingModifiers());
                    MinigameAudio.PlaySweetSpotTick();
                    return;
                }
            }

            DrawWaitingOrBiteHud(nowMs);
        }

        private void HandleReelFinished(MinigameStatus status, Ped playerPed, long nowMs)
        {
            FishingCatchRoll catchRoll = _session.PendingCatch;
            _session.Reset();
            StopFishingScenario(playerPed);

            if (status == MinigameStatus.Succeeded && catchRoll?.Species != null)
            {
                FishSpeciesDef sp = catchRoll.Species;
                bool added = _inventory.AddItem(sp.ItemName, 1);
                if (added)
                {
                    _stats.RecordCatch(catchRoll);
                    SaveStats();
                    string weightStr = catchRoll.WeightKg.ToString("0.0", CultureInfo.InvariantCulture);
                    if (sp.IsIllegal)
                    {
                        ShowBanner($"Tertangkap [ILEGAL]: {sp.Label} ({weightStr} kg)! Jual di Black Market Fence.", isWarning: true, nowMs);
                    }
                    else
                    {
                        ShowBanner($"Berhasil menangkap {sp.Label} ({weightStr} kg)!", isWarning: false, nowMs);
                    }

                    if (_catalog.TryGet(sp.ItemName, out ItemDef def))
                    {
                        _inventory.NotifyItemToast(def, ItemToastKind.Received, sp.IsIllegal ? "ILEGAL" : "TANGKAPAN", $"{weightStr} kg");
                    }

                    _logger?.Info(ModuleName, $"Caught fish '{sp.ItemName}' ({weightStr} kg, illegal={sp.IsIllegal}).");
                }
                else
                {
                    ShowBanner($"Tas penuh! {sp.Label} terlepas kembali ke air.", isWarning: true, nowMs);
                }
            }
            else if (status == MinigameStatus.Failed)
            {
                ShowBanner("Senar putus! Tensi terlalu tinggi.", isWarning: true, nowMs);
            }
            else if (status == MinigameStatus.FailedTimeout)
            {
                ShowBanner("Waktu habis! Ikan berhasil meloloskan diri.", isWarning: true, nowMs);
            }
            else
            {
                EvoVUiCanvas.SuppressCombatControls();
                _combatSuppressUntilMs = nowMs + CombatSuppressAfterCloseMs;
                ShowBanner("Memancing dibatalkan.", isWarning: false, nowMs);
            }
        }

        private void CloseShopUi(long nowMs)
        {
            if (!_shopUi.IsOpen)
            {
                return;
            }

            _shopUi.Close();
            EvoVUiCanvas.SuppressCombatControls();
            _combatSuppressUntilMs = nowMs + CombatSuppressAfterCloseMs;
        }

        private void OnShopCommand(FishBuyerDef buyer, FishingShopCommand cmd)
        {
            HandleShopCommand(buyer, cmd, _shopFramePlayerPos, _shopFrameNowMs);
        }

        private void HandleShopCommand(FishBuyerDef buyer, FishingShopCommand cmd, Vector3 playerPos, long nowMs)
        {
            bool allowDirtyPay = buyer.Kind == FishingBuyerKind.IllegalFence;

            switch (cmd.Kind)
            {
                case FishingShopActionKind.SellAllFish:
                    ExecuteBuyerSale(buyer, playerPos, nowMs);
                    break;
                case FishingShopActionKind.SellSingleSpecies:
                    ExecuteSingleSpeciesSale(buyer, cmd.ItemName, playerPos, nowMs);
                    break;
                case FishingShopActionKind.BuyBait:
                    int qty = Math.Max(1, Math.Min(20, cmd.Quantity));
                    string label = _catalog.TryGet(cmd.ItemName, out ItemDef baitDef) ? baitDef.Label : cmd.ItemName;
                    TryBuyBaitPack(cmd.ItemName, label, qty, cmd.UnitPrice * qty, allowDirtyPay, nowMs);
                    break;
                case FishingShopActionKind.UpgradeGear:
                    TryPurchaseUpgrade(cmd.UpgradeKind, allowDirtyPay, nowMs);
                    break;
            }
        }

        private void ExecuteSingleSpeciesSale(FishBuyerDef buyer, string itemName, Vector3 playerPos, long nowMs)
        {
            FishSpeciesDef sp = FishingCatalog.FindSpecies(itemName);
            bool wantIllegal = buyer.Kind == FishingBuyerKind.IllegalFence;
            if (sp == null || sp.IsIllegal != wantIllegal)
            {
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback("Jenis ikan tidak diterima di lokasi ini.", isError: true, nowMs);
                return;
            }

            int qty = _inventory.Inventory.GetTotalAmount(sp.ItemName);
            if (qty <= 0 || !_inventory.Inventory.TryRemoveAmount(sp.ItemName, qty))
            {
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback("Ikan tidak ditemukan di tas.", isError: true, nowMs);
                return;
            }

            int payout = qty * sp.SellPrice;
            if (wantIllegal)
            {
                _inventory.AddItem(FishingCatalog.ItemDirtyMoney, payout);
                if (_catalog.TryGet(FishingCatalog.ItemDirtyMoney, out ItemDef dirtyDef))
                {
                    _inventory.NotifyItemToast(dirtyDef, ItemToastKind.Received, $"+${payout:N0}", "Jual Ikan Ilegal");
                }

                _inventory.SaveNow("fishing-illegal-sale");
            }
            else
            {
                // ApplyCashDelta already persists the inventory via SaveNow.
                _inventory.ApplyCashDelta(payout, "fishing-legal-sale");
            }

            _stats.RecordSale(payout, wantIllegal);
            SaveStats();
            MinigameAudio.PlayUnlockSuccess();

            bool alertedPolice = false;
            if (wantIllegal && buyer.PoliceAlertChance01 > 0f && _rng.NextDouble() < buyer.PoliceAlertChance01)
            {
                alertedPolice = true;
                _onReportIllegalSale?.Invoke(nowMs, playerPos, false);
            }

            string currency = wantIllegal ? "Dirty Money" : "Tunai";
            string msg = alertedPolice
                ? $"Terjual {qty}x {sp.Label} (+${payout:N0} {currency}). Waspada: polisi dilaporkan!"
                : $"Terjual {qty}x {sp.Label} (+${payout:N0} {currency}).";
            _shopUi.SetFeedback(msg, isError: alertedPolice, nowMs);
        }

        private void TryBuyBaitPack(string itemName, string label, int quantity, int cost, bool allowDirtyMoney, long nowMs)
        {
            if (!TryDebitPayment(cost, allowDirtyMoney, out string paidWith))
            {
                MinigameAudio.PlayFailBuzz();
                string needed = allowDirtyMoney ? "Dirty Money / Cash" : "Cash";
                _shopUi.SetFeedback($"{needed} tidak cukup (butuh ${cost:N0}).", isError: true, nowMs);
                return;
            }

            if (!_inventory.AddItem(itemName, quantity))
            {
                // Refund on full inventory
                RefundPayment(cost, paidWith);
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback("Tas penuh! Pembelian umpan dibatalkan.", isError: true, nowMs);
                return;
            }

            _inventory.SaveNow("fishing-buy-bait");
            MinigameAudio.PlayUnlockSuccess();
            _shopUi.SetFeedback($"Berhasil membeli {quantity}x {label} (-${cost:N0} {paidWith}).", isError: false, nowMs);
        }

        private void TryPurchaseUpgrade(FishingUpgradeKind kind, bool allowDirtyMoney, long nowMs)
        {
            int curLv = _stats.GetUpgradeLevel(kind);
            if (curLv >= FishingUpgradeCatalog.MaxLevel)
            {
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback($"{FishingUpgradeCatalog.UpgradeDisplayName(kind)} sudah level maksimal.", isError: true, nowMs);
                return;
            }

            int cost = FishingUpgradeCatalog.GetUpgradeCost(kind, curLv);
            if (!TryDebitPayment(cost, allowDirtyMoney, out string paidWith))
            {
                MinigameAudio.PlayFailBuzz();
                string needed = allowDirtyMoney ? "Dirty Money / Cash" : "Cash";
                _shopUi.SetFeedback($"{needed} tidak cukup untuk upgrade (butuh ${cost:N0}).", isError: true, nowMs);
                return;
            }

            int nextLv = curLv + 1;
            _stats.SetUpgradeLevel(kind, nextLv);
            SaveStats();
            if (string.Equals(paidWith, "Dirty Money", StringComparison.Ordinal))
            {
                _inventory.SaveNow("fishing-upgrade-gear");
            }

            MinigameAudio.PlayUnlockSuccess();
            string tierName = FishingUpgradeCatalog.TierName(kind, nextLv);
            _shopUi.SetFeedback($"Upgrade berhasil! {tierName} (Lv.{nextLv}) aktif (-${cost:N0} {paidWith}).", isError: false, nowMs);
            _logger?.Info(ModuleName, $"Upgraded {kind} to Lv.{nextLv} for ${cost} ({paidWith}).");
        }

        private bool TryDebitPayment(int cost, bool allowDirtyMoney, out string paidWith)
        {
            paidWith = "Cash";
            if (cost <= 0)
            {
                return true;
            }

            if (allowDirtyMoney)
            {
                int dirty = _inventory.Inventory.GetTotalAmount(FishingCatalog.ItemDirtyMoney);
                if (dirty >= cost && _inventory.Inventory.TryRemoveAmount(FishingCatalog.ItemDirtyMoney, cost))
                {
                    paidWith = "Dirty Money";
                    return true;
                }
            }

            if (_inventory.GetCashTotal() >= cost && _inventory.ApplyCashDelta(-cost, "fishing-shop-purchase"))
            {
                paidWith = "Cash";
                return true;
            }

            return false;
        }

        private void RefundPayment(int cost, string paidWith)
        {
            if (cost <= 0)
            {
                return;
            }

            if (string.Equals(paidWith, "Dirty Money", StringComparison.Ordinal))
            {
                _inventory.AddItem(FishingCatalog.ItemDirtyMoney, cost);
            }
            else
            {
                _inventory.ApplyCashDelta(cost, "fishing-shop-refund");
            }
        }

        private void ExecuteBuyerSale(FishBuyerDef buyer, Vector3 playerPos, long nowMs)
        {
            FishingSaleResult result = FishingSaleCalculator.ExecuteSale(_inventory.Inventory, buyer.Kind);
            if (!result.Success)
            {
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback(result.Summary, isError: true, nowMs);
                return;
            }

            if (result.IsDirtyMoney)
            {
                _inventory.AddItem(FishingCatalog.ItemDirtyMoney, result.TotalPayout);
                if (_catalog.TryGet(FishingCatalog.ItemDirtyMoney, out ItemDef dirtyDef))
                {
                    _inventory.NotifyItemToast(dirtyDef, ItemToastKind.Received, $"+${result.TotalPayout:N0}", "Jual Ikan Ilegal");
                }

                _inventory.SaveNow("fishing-illegal-sale");
            }
            else
            {
                // ApplyCashDelta already persists the inventory via SaveNow.
                _inventory.ApplyCashDelta(result.TotalPayout, "fishing-legal-sale");
            }

            _stats.RecordSale(result.TotalPayout, result.IsDirtyMoney);
            SaveStats();
            MinigameAudio.PlayUnlockSuccess();

            bool alertedPolice = false;
            if (buyer.Kind == FishingBuyerKind.IllegalFence && buyer.PoliceAlertChance01 > 0f)
            {
                if (_rng.NextDouble() < buyer.PoliceAlertChance01)
                {
                    alertedPolice = true;
                    _onReportIllegalSale?.Invoke(nowMs, playerPos, false);
                }
            }

            string msg = alertedPolice
                ? $"{result.Summary} Waspada: transaksi ilegal dilaporkan ke polisi!"
                : result.Summary;
            _shopUi.SetFeedback(msg, isError: alertedPolice, nowMs);
            _logger?.Info(ModuleName, $"Sold {result.FishSoldCount} fish at '{buyer.Id}' for ${result.TotalPayout} (dirty={result.IsDirtyMoney}, policeAlert={alertedPolice}).");
        }

        private bool ProbeWaterInFront(Ped playerPed, out FishingZoneKind zone, out string spotLabel)
        {
            Vector3 pos = playerPed.Position;
            zone = FishingCatalog.ResolveZone(pos.X, pos.Y, pos.Z, out FishingSpotDef matchedSpot);
            spotLabel = matchedSpot != null ? matchedSpot.Name : FishingCatalog.ZoneDisplayName(zone);

            if (EvoVNatives.IsEntityInWater(playerPed.Handle))
            {
                return false;
            }

            Vector3 fwd = playerPed.ForwardVector;
            float[] probeDistances = { 3.5f, 6.5f, 10.5f, 15.0f };
            for (int i = 0; i < probeDistances.Length; i++)
            {
                float dist = probeDistances[i];
                float px = pos.X + fwd.X * dist;
                float py = pos.Y + fwd.Y * dist;

                if (EvoVNatives.GetWaterHeight(px, py, pos.Z + 2.0f, out float waterZ))
                {
                    float drop = pos.Z - waterZ;
                    if (drop >= -1.2f && drop <= 14.0f)
                    {
                        return true;
                    }
                }

                if (EvoVNatives.TestProbeAgainstWater(px, py, pos.Z + 3.0f, px, py, pos.Z - 15.0f, out Vector3 hitPos))
                {
                    float drop = pos.Z - hitPos.Z;
                    if (drop >= -1.2f && drop <= 14.0f)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool IsFishingRodSlotEquipped(int slot)
        {
            return _rodEquipped && slot >= 0 && slot == _equippedRodSlot;
        }

        private bool HandleCustomItemUse(int slot, InventoryItem item, ItemDef def)
        {
            if (item == null || def == null || !string.Equals(def.Name, FishingCatalog.ItemFishingRod, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            if (_rodEquipped)
            {
                HolsterFishingRod(ped, notify: true);
                return true;
            }

            if (ped.IsDead || ped.IsRagdoll || ped.IsInVehicle() || ped.IsSwimming || ped.IsSwimmingUnderWater)
            {
                return false;
            }

            _inventory.HolsterActiveWeapon();
            ped.Weapons.Select(WeaponHash.Unarmed, true);

            _rodEquipped = true;
            _equippedRodSlot = slot;
            _pendingRodSpawn = true;
            _rodModel = new Model(FishingRodPropModel);
            _rodModel.Request();
            EvoVNatives.RequestAnimDict(FishingCarryAnimDict);
            _inventory.NotifyItemToast(def, ItemToastKind.Equipped, "DILENGKAPI");
            return true;
        }

        private void UpdateEquippedRodState(Ped playerPed)
        {
            if (!_rodEquipped)
            {
                if (_rodPropHandle != 0)
                {
                    DeleteRodProp();
                }

                if (_carryAnimActive)
                {
                    StopCarryAnim(playerPed);
                }

                return;
            }

            // Auto-holster if player enters unsafe state, equips a weapon, or no longer owns a rod.
            bool unsafeState = playerPed == null || !playerPed.Exists() || playerPed.IsDead || playerPed.IsRagdoll
                || playerPed.IsInVehicle() || playerPed.IsSwimming || playerPed.IsSwimmingUnderWater;
            bool drewWeapon = !unsafeState && (_inventory.EquippedWeaponSlot >= 0 || playerPed.Weapons.Current.Hash != WeaponHash.Unarmed);

            int syncedSlot = FindSyncedRodSlot();
            if (unsafeState || drewWeapon || syncedSlot < 0)
            {
                HolsterFishingRod(playerPed, notify: false);
                return;
            }

            _equippedRodSlot = syncedSlot;

            // Non-blocking prop spawn & attach to left hand bone (PH_L_Hand = 60309).
            bool propAlive = _rodPropHandle != 0 && EvoVNatives.DoesEntityExist(_rodPropHandle);
            if (_pendingRodSpawn && !propAlive)
            {
                if (_rodModel.IsValid && _rodModel.IsLoaded)
                {
                    int handle = EvoVNatives.CreateObject(_rodModel.Hash, playerPed.Position);
                    if (handle != 0 && EvoVNatives.DoesEntityExist(handle))
                    {
                        EvoVNatives.SetEntityCollision(handle, false, false);
                        _rodPropHandle = handle;
                        AttachRodProp(playerPed);
                    }

                    _rodModel.MarkAsNoLongerNeeded();
                    _pendingRodSpawn = false;
                }
            }
            else if (propAlive && !EvoVNatives.IsEntityAttachedToEntity(_rodPropHandle, playerPed.Handle))
            {
                AttachRodProp(playerPed);
            }

            // Keep upper-body rod-carrying pose active while walking/standing idle so the rod points
            // cleanly forward in front of the player instead of hanging backward through the leg.
            bool isActivelyFishing = _scenarioStarted || _session.IsActive || _tensionRingUi.IsActive;
            if (!isActivelyFishing)
            {
                UpdateCarryAnim(playerPed);
            }
            else if (_carryAnimActive)
            {
                StopCarryAnim(playerPed);
            }

            // Suppress accidental melee punches while holding the fishing rod on foot.
            if (!_session.IsActive && !_tensionRingUi.IsActive && !_inventory.IsOpen)
            {
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Attack, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Attack2, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttack1, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttack2, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttackLight, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttackHeavy, true);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttackAlternate, true);
            }
        }

        private int FindSyncedRodSlot()
        {
            if (_equippedRodSlot >= 0)
            {
                InventoryItem cur = _inventory.Inventory.GetSlot(_equippedRodSlot);
                if (cur != null && string.Equals(cur.DefName, FishingCatalog.ItemFishingRod, StringComparison.OrdinalIgnoreCase))
                {
                    return _equippedRodSlot;
                }
            }

            for (int i = 0; i < InventoryData.MaxSlots; i++)
            {
                InventoryItem item = _inventory.Inventory.GetSlot(i);
                if (item != null && string.Equals(item.DefName, FishingCatalog.ItemFishingRod, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }

        private void HolsterFishingRod(Ped playerPed, bool notify)
        {
            bool wasEquipped = _rodEquipped;
            if (_session.IsActive || _tensionRingUi.IsActive)
            {
                CancelSession(playerPed, clearBanner: false);
            }
            else if (_scenarioStarted)
            {
                StopFishingScenario(playerPed);
            }

            StopCarryAnim(playerPed);
            DeleteRodProp();
            _rodEquipped = false;
            _equippedRodSlot = -1;
            _pendingRodSpawn = false;

            if (wasEquipped && notify && _catalog.TryGet(FishingCatalog.ItemFishingRod, out ItemDef def))
            {
                _inventory.NotifyItemToast(def, ItemToastKind.Holstered, "DISIMPAN");
            }
        }

        private void AttachRodProp(Ped playerPed)
        {
            if (_rodPropHandle == 0 || playerPed == null || !playerPed.Exists())
            {
                return;
            }

            int boneIndex = EvoVNatives.GetPedBoneIndex(playerPed.Handle, LeftHandBoneId);
            EvoVNatives.AttachEntityToEntity(
                _rodPropHandle,
                playerPed.Handle,
                boneIndex,
                Vector3.Zero,
                Vector3.Zero,
                useBasicAttachIfPed: false,
                attachOffsetIsRelative: true);
        }

        private void UpdateCarryAnim(Ped playerPed)
        {
            if (playerPed == null || !playerPed.Exists())
            {
                return;
            }

            if (!EvoVNatives.HasAnimDictLoaded(FishingCarryAnimDict))
            {
                EvoVNatives.RequestAnimDict(FishingCarryAnimDict);
                return;
            }

            if (!EvoVNatives.IsEntityPlayingAnim(playerPed.Handle, FishingCarryAnimDict, FishingCarryAnimName, 3))
            {
                EvoVNatives.TaskPlayAnim(
                    playerPed.Handle,
                    FishingCarryAnimDict,
                    FishingCarryAnimName,
                    4f,
                    -4f,
                    -1,
                    CarryAnimFlags);
            }

            _carryAnimActive = true;
        }

        private void StopCarryAnim(Ped playerPed)
        {
            if (!_carryAnimActive)
            {
                return;
            }

            _carryAnimActive = false;
            if (playerPed != null && playerPed.Exists())
            {
                EvoVNatives.ClearPedSecondaryTask(playerPed.Handle);
            }
        }

        private void DeleteRodProp()
        {
            if (_rodPropHandle != 0)
            {
                if (EvoVNatives.DoesEntityExist(_rodPropHandle))
                {
                    EvoVNatives.DetachEntity(_rodPropHandle, keepVelocity: false, enableCollision: false);
                    EvoVNatives.DeleteEntity(_rodPropHandle);
                }

                _rodPropHandle = 0;
            }
        }

        private void StartFishingScenario(Ped playerPed)
        {
            if (playerPed == null || !playerPed.Exists())
            {
                return;
            }

            StopCarryAnim(playerPed);
            EvoVNatives.RequestAnimDict(FishingAnimDict);
            _scenarioStarted = true;
            UpdateFishingAnim(playerPed);
        }

        private void UpdateFishingAnim(Ped playerPed)
        {
            if (!_scenarioStarted || playerPed == null || !playerPed.Exists())
            {
                return;
            }

            if (!EvoVNatives.HasAnimDictLoaded(FishingAnimDict))
            {
                EvoVNatives.RequestAnimDict(FishingAnimDict);
                return;
            }

            if (!EvoVNatives.IsEntityPlayingAnim(playerPed.Handle, FishingAnimDict, FishingAnimName, 3))
            {
                // Flag 1 = loop full-body standing fishing pose while keeping the single persistent rod prop attached.
                EvoVNatives.TaskPlayAnim(playerPed.Handle, FishingAnimDict, FishingAnimName, 4f, -4f, -1, 1);
            }
        }

        private void StopFishingScenario(Ped playerPed)
        {
            if (!_scenarioStarted)
            {
                return;
            }

            _scenarioStarted = false;
            if (playerPed != null && playerPed.Exists())
            {
                EvoVNatives.ClearPedTasks(playerPed.Handle);
            }
        }

        private void CancelSession(Ped playerPed, bool clearBanner)
        {
            _tensionRingUi.Cancel();
            _session.Reset();
            _biteStartedAtMs = 0;
            StopFishingScenario(playerPed);
            if (clearBanner)
            {
                _bannerText = string.Empty;
                _bannerUntilMs = 0;
            }
        }

        private void DrawWaitingOrBiteHud(long nowMs)
        {
            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            float baseCx = screenW * 0.5f;
            bool isBite = _session.Phase == FishingPhase.BiteWindow;

            if (!isBite)
            {
                const float waitCy = 860f;
                const float waitW = 320f;
                const float waitH = 54f;
                float waitLeft = baseCx - waitW * 0.5f;
                float waitTop = waitCy - waitH * 0.5f;

                _hud.DrawRect(waitLeft, waitTop, waitW, waitH, InventoryPalette.Bg);
                _hud.DrawOutline(waitLeft, waitTop, waitW, waitH, 1f, InventoryPalette.OutlineVariant);

                int dots = (int)((nowMs / 400) % 4);
                string ellipsis = WaitEllipses[dots];
                _hud.DrawText(
                    $"MENUNGGU IKAN{ellipsis}",
                    baseCx,
                    waitTop + 8f,
                    0.29f,
                    InventoryPalette.Text,
                    Alignment.Center,
                    Font.ChaletComprimeCologne);

                _hud.DrawText(
                    "[ESC] Batal",
                    baseCx,
                    waitTop + 31f,
                    0.21f,
                    InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                return;
            }

            FishingEffectiveStats gear = _session.ActiveStats;
            FishSpeciesDef pendingSpecies = _session.PendingCatch?.Species;

            Color accentColor = InventoryPalette.Success;
            Color titleColor = InventoryPalette.Success;
            string biteHeadline = "TARIK!";

            if (gear.HasBitePreview && pendingSpecies != null)
            {
                if (pendingSpecies.IsIllegal)
                {
                    accentColor = InventoryPalette.Accent;
                    titleColor = InventoryPalette.Accent;
                    biteHeadline = "IKAN ILEGAL!";
                }
                else if (pendingSpecies.Tier == FishingFishTier.Rare)
                {
                    accentColor = Color.FromArgb(255, 240, 210, 120);
                    titleColor = Color.FromArgb(255, 240, 210, 120);
                    biteHeadline = "IKAN LANGKA!";
                }
                else if (pendingSpecies.Tier == FishingFishTier.Uncommon)
                {
                    accentColor = Color.FromArgb(255, 45, 212, 191);
                    titleColor = Color.FromArgb(255, 45, 212, 191);
                    biteHeadline = "UNCOMMON!";
                }
            }

            // Initial 220ms micro-shake + continuous border/badge pulse for peripheral visibility.
            float shakeX = 0f;
            float shakeY = 0f;
            long sinceBite = nowMs - _biteStartedAtMs;
            if (sinceBite >= 0 && sinceBite < 220)
            {
                float decay = 1f - (sinceBite / 220f);
                shakeX = (float)Math.Sin(sinceBite * 0.14) * 3.0f * decay;
                shakeY = (float)Math.Cos(sinceBite * 0.19) * 1.8f * decay;
            }

            float pulse01 = 0.5f + 0.5f * (float)Math.Sin(nowMs * 0.016);
            int pulseAlpha = (int)(175 + 80 * pulse01);
            Color pulseAccent = Color.FromArgb(pulseAlpha, accentColor.R, accentColor.G, accentColor.B);

            const float strikeCy = 720f;
            const float boxW = 320f;
            const float boxH = 66f;
            float cx = baseCx + shakeX;
            float left = cx - boxW * 0.5f;
            float top = strikeCy - boxH * 0.5f + shakeY;

            // Pulsing "!" alert badge above strike pill.
            const float badgeSize = 28f;
            float badgeX = cx - badgeSize * 0.5f;
            float badgeY = top - badgeSize - 8f;
            _hud.DrawRect(badgeX, badgeY, badgeSize, badgeSize, pulseAccent);
            _hud.DrawTextCenteredY(
                "!",
                cx,
                badgeY,
                badgeSize,
                0.38f,
                InventoryPalette.OnAccent,
                Alignment.Center,
                Font.ChaletComprimeCologne);

            // Strike pill body with pulsing 2px accent outline.
            _hud.DrawRect(left, top, boxW, boxH, InventoryPalette.BgSolid);
            _hud.DrawOutline(left, top, boxW, boxH, 2f, pulseAccent);

            // Keycap badge [SPACE] + short strike label centered horizontally.
            const float keyW = 72f;
            const float keyH = 26f;
            const float rowGap = 12f;
            float headlineW = _hud.MeasureTextWidth(biteHeadline, 0.36f, Font.ChaletComprimeCologne);
            float totalRowW = keyW + rowGap + headlineW;
            float rowLeft = cx - totalRowW * 0.5f;
            float keyY = top + 12f;

            _hud.DrawRect(rowLeft, keyY, keyW, keyH, pulseAccent);
            _hud.DrawTextCenteredY(
                "SPACE",
                rowLeft + keyW * 0.5f,
                keyY,
                keyH,
                0.24f,
                InventoryPalette.OnAccent,
                Alignment.Center,
                Font.ChaletComprimeCologne);

            _hud.DrawTextCenteredY(
                biteHeadline,
                rowLeft + keyW + rowGap,
                keyY,
                keyH,
                0.36f,
                titleColor,
                Alignment.Left,
                Font.ChaletComprimeCologne);

            // Center-in symmetrical countdown bar shrinking toward midpoint.
            float frac = _session.BiteWindowTotalMs > 0
                ? EvoVMath.ClampFloat(_session.BiteRemainingMs / (float)_session.BiteWindowTotalMs, 0f, 1f)
                : 0f;
            float barW = boxW - 32f;
            float barLeft = left + 16f;
            float barY = top + 49f;
            _hud.DrawRect(barLeft, barY, barW, 6f, InventoryPalette.SurfaceElevated);

            float halfFill = barW * 0.5f * frac;
            if (halfFill > 0.5f)
            {
                _hud.DrawRect(cx - halfFill, barY, halfFill * 2f, 6f, accentColor);
            }
        }

        private void DrawBannerIfActive(long nowMs)
        {
            if (string.IsNullOrEmpty(_bannerText) || nowMs > _bannerUntilMs)
            {
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            float cx = screenW * 0.5f;
            const float y = 128f;
            const float w = 560f;
            const float h = 40f;
            float left = cx - w * 0.5f;

            Color accent = _bannerIsWarning ? InventoryPalette.Accent : InventoryPalette.Success;
            _hud.DrawRect(left, y, w, h, InventoryPalette.BgSolid);
            _hud.DrawOutline(left, y, w, h, 1f, accent);
            _hud.DrawTextCenteredY(_bannerText, cx, y, h, 0.27f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);
        }

        private void ShowBanner(string text, bool isWarning, long nowMs)
        {
            _bannerText = text ?? string.Empty;
            _bannerIsWarning = isWarning;
            _bannerUntilMs = nowMs + ToastDurationMs;
        }

        private void CreateBlips()
        {
            RemoveAllBlips();

            for (int i = 0; i < FishingCatalog.DefaultSpots.Count; i++)
            {
                FishingSpotDef spot = FishingCatalog.DefaultSpots[i];
                AddProtectedBlip(spot.X, spot.Y, spot.Z, spot.BlipSprite, spot.BlipColor, $"Spot Mancing: {spot.Name}");
            }

            for (int i = 0; i < FishingCatalog.DefaultBuyers.Count; i++)
            {
                FishBuyerDef buyer = FishingCatalog.DefaultBuyers[i];
                AddProtectedBlip(buyer.X, buyer.Y, buyer.Z, buyer.BlipSprite, buyer.BlipColor, buyer.Name);
            }

            _blipsCreated = true;
        }

        private void AddProtectedBlip(float x, float y, float z, int sprite, int color, string label)
        {
            int blip = EvoVNatives.AddBlipForCoord(x, y, z);
            if (blip == 0)
            {
                return;
            }

            EvoVNatives.SetBlipSprite(blip, sprite);
            EvoVNatives.SetBlipColour(blip, color);
            EvoVNatives.SetBlipScale(blip, 0.80f);
            EvoVNatives.SetBlipAsShortRange(blip, true);
            EvoVNatives.SetBlipName(blip, label);
            _blipHandles.Add(blip);
        }

        private void RemoveAllBlips()
        {
            foreach (int handle in _blipHandles)
            {
                if (handle != 0 && EvoVNatives.DoesBlipExist(handle))
                {
                    EvoVNatives.RemoveBlip(handle);
                }
            }

            _blipHandles.Clear();
            _blipsCreated = false;
        }

        private void SaveStats()
        {
            if (_statsStore != null && !string.IsNullOrWhiteSpace(_boundProfileId))
            {
                _statsStore.Save(_boundProfileId, _stats);
            }
        }
    }
}
