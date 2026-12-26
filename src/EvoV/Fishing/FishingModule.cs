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
    public sealed partial class FishingModule : IEvoVModule, IDisposable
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
        private const long JumpSuppressGraceMs = 550;
        private const long HotspotIntervalMs = 12 * 60 * 1000; // Rotate hotspot every 12 minutes
        private const long HotspotDurationMs = 10 * 60 * 1000; // Active for 10 minutes
        private const float ShopAbandonDistanceSq = 6.5f * 6.5f;
        private static readonly string[] WaitEllipses = { string.Empty, ".", "..", "..." };

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly SurvivalStateService _survivalState;
        private readonly FishingStatsStore _statsStore;
        private readonly Func<bool> _isBlocked;
        private readonly Action<long, Vector3, bool> _onReportIllegalSale;
        private readonly Action<string, int> _onRecordBankTransaction;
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
        private bool _suppressJumpUntilRelease;
        private long _jumpSuppressUntilMs;
        private Vector3 _shopFramePlayerPos;
        private long _shopFrameNowMs;
        private bool _cachedNearWater;
        private FishingZoneKind _cachedWaterZone = FishingZoneKind.Coastal;
        private string _cachedSpotLabel = "Pesisir";
        private Vector3 _cachedWaterHitPos;
        private Vector3 _castWaterPos;
        private FishingBaitKind? _selectedBait;
        private FishingSpotDef _activeHotspot;
        private int _hotspotBlipHandle;
        private long _hotspotEndsAtMs;
        private long _nextHotspotAtMs;
        private bool _waitBiteKeyRelease;
        private long _biteStartedAtMs;
        private bool _activeReelLineOverloaded;
        private bool _activeReelUnderleveledZone;
        private FishingZoneKind _activeReelZone;

        private string _bannerText = string.Empty;
        private string _bannerFittedText = string.Empty;
        private float _bannerBoxW;
        private bool _bannerLayoutDirty;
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
            string storageRoot = null,
            Action<string, int> onRecordBankTransaction = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _survivalState = survivalState;
            _statsStore = statsStore;
            _isBlocked = isBlocked;
            _onReportIllegalSale = onReportIllegalSale;
            _onRecordBankTransaction = onRecordBankTransaction;
            _logger = logger;
            _tensionRingUi = new TensionRingMinigameUi(storageRoot);
            _shopCommandHandler = OnShopCommand;
            _inventory.CustomItemUseHandler = HandleCustomItemUse;
            _inventory.CustomSlotEquippedChecker = IsFishingRodSlotEquipped;
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public void DeleteProfile(string profileId)
        {
            _statsStore?.Delete(profileId);
        }

        public bool IsActive => _session.IsActive || _tensionRingUi.IsActive || _shopUi.IsOpen;

        public bool IsReeling => _tensionRingUi.IsActive || _shopUi.IsOpen;

        public string CurrentContextPrompt { get; private set; } = string.Empty;

        public bool HasActivePrompt { get; private set; }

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
            _suppressJumpUntilRelease = false;
            _jumpSuppressUntilMs = 0;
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
            _suppressJumpUntilRelease = false;
            _jumpSuppressUntilMs = 0;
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
            HasActivePrompt = false;

            if (!_blipsCreated)
            {
                CreateBlips();
            }

            UpdateDynamicHotspot(nowMs);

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
                _shopUi.UpdateAndDraw(_inventory, _catalog, _stats, nowMs, _shopCommandHandler, GetBankBalance());
                if (!_shopUi.IsOpen)
                {
                    EvoVUiCanvas.SuppressCombatControls();
                    _combatSuppressUntilMs = nowMs + CombatSuppressAfterCloseMs;
                }

                return;
            }

            EvoVUiCanvas.SuppressCombatDuringGrace(ref _combatSuppressUntilMs, nowMs);
            UpdateJumpSuppression(nowMs);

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
            HasActivePrompt = false;

            if (playerPed.IsDead || playerPed.IsRagdoll || playerPed.IsInVehicle() || playerPed.IsSwimming || playerPed.IsSwimmingUnderWater)
            {
                return;
            }

            Vector3 pos = playerPed.Position;

            // 1. Fish Buyers & Upgrade Shops (Legal Fish Market & Illegal Black Market Fence).
            FishBuyerDef buyer = FishingCatalog.FindBuyerInRange(pos.X, pos.Y, pos.Z);
            if (buyer != null)
            {
                HasActivePrompt = true;
                WorldPromptTone buyerTone = buyer.Kind == FishingBuyerKind.IllegalFence
                    ? WorldPromptTone.Warning
                    : WorldPromptTone.Safehouse;
                WorldPromptUi.TryDrawAtWorldPos(
                    new Vector3(buyer.X, buyer.Y, buyer.Z + 1.0f),
                    "E",
                    buyer.Name,
                    buyer.Kind == FishingBuyerKind.IllegalFence ? "Pasar Gelap" : "Pasar Ikan",
                    buyerTone);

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
                _cachedNearWater = ProbeWaterInFront(playerPed, out _cachedWaterZone, out _cachedSpotLabel, out _cachedWaterHitPos);
            }

            if (!_cachedNearWater)
            {
                return;
            }

            Vector3 waterAnchor = _cachedWaterHitPos + new Vector3(0f, 0f, 0.45f);
            bool hasRod = _inventory.Inventory.GetTotalAmount(FishingCatalog.ItemFishingRod) > 0;
            if (!hasRod)
            {
                HasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(waterAnchor, string.Empty, "Spot Memancing", "Beli Fishing Rod di 24/7", WorldPromptTone.Warning);
                return;
            }

            if (!_rodEquipped)
            {
                HasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(waterAnchor, string.Empty, "Spot Memancing", "Pegang Fishing Rod", WorldPromptTone.Warning);
                return;
            }

            if (!FishingUpgradeCatalog.TryResolveSelectedBait(_inventory.Inventory, _selectedBait, out FishingBaitKind activeBait))
            {
                HasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(waterAnchor, string.Empty, "Spot Memancing", "Butuh Umpan", WorldPromptTone.Warning);
                return;
            }

            _selectedBait = activeBait;

            // Allow [R] quick-cycle between owned bait types while standing at water's edge.
            int ownedBaitKinds = FishingUpgradeCatalog.CountOwnedBaitTypes(_inventory.Inventory);
            if (ownedBaitKinds > 1)
            {
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Reload, true);
                if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Reload)
                    && FishingUpgradeCatalog.TryCycleOwnedBait(_inventory.Inventory, activeBait, out FishingBaitKind nextBait))
                {
                    _selectedBait = nextBait;
                    activeBait = nextBait;
                    MinigameAudio.PlayDialClick();
                    ShowBanner($"Umpan aktif: {FishingUpgradeCatalog.BaitLabel(activeBait)}", isWarning: false, nowMs);
                }
            }

            FishingEnvironmentModifiers env = ComputeEnvironmentModifiers(pos);
            string baitCycleHint = ownedBaitKinds > 1 ? " | [R] Umpan" : string.Empty;
            string sub = $"{FishingUpgradeCatalog.BaitLabel(activeBait)}{baitCycleHint}";
            HasActivePrompt = true;
            WorldPromptUi.TryDrawAtWorldPos(waterAnchor, "E", "Memancing", sub, WorldPromptTone.Safehouse);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
            if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
            {
                StartFishingCast(playerPed, _cachedWaterZone, activeBait, env, nowMs);
            }
        }

        private void StartFishingCast(Ped playerPed, FishingZoneKind zone, FishingBaitKind bait, FishingEnvironmentModifiers env, long nowMs)
        {
            string baitItem = FishingUpgradeCatalog.BaitItemName(bait);
            if (!_inventory.Inventory.TryRemoveAmount(baitItem, 1))
            {
                ShowBanner("Umpan habis! Beli umpan di 24/7 atau Fish Market.", isWarning: true, nowMs);
                return;
            }

            _inventory.SaveNow("fishing-consume-bait");
            FishingEffectiveStats gearStats = FishingUpgradeCatalog.ComputeStats(_stats, bait);
            _session.BeginCast(zone, gearStats: gearStats, env: env);
            _waitBiteKeyRelease = true;
            _castWaterPos = _cachedWaterHitPos != Vector3.Zero
                ? _cachedWaterHitPos
                : playerPed.Position + playerPed.ForwardVector * 5.0f;

            EvoVNatives.RequestWaterPtfxAsset();
            EvoVNatives.SpawnWaterSplashFx(_castWaterPos, 0.55f);
            EvoVNatives.PlayWaterSplashSound(_castWaterPos, strong: false);

            StartFishingScenario(playerPed);
            MinigameAudio.PlayDialClick();
            _logger?.Info(ModuleName, $"Started fishing cast in zone={zone}, bait={bait}, env='{env.ActiveTags}', rig=({gearStats.RodLevel}/{gearStats.LineLevel}/{gearStats.HookLevel}/{gearStats.BobberLevel}).");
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

            _session.Step(dtMs, out bool biteJustStarted, out bool biteExpired, out bool nibbleJustHappened);
            if (nibbleJustHappened)
            {
                // Subtle water ripple/splash fake bite — striking now will spook the fish.
                EvoVNatives.SpawnWaterSplashFx(_castWaterPos, 0.38f);
                EvoVNatives.PlayWaterSplashSound(_castWaterPos, strong: false);
            }

            if (biteJustStarted)
            {
                _biteStartedAtMs = nowMs;
                EvoVNatives.SpawnWaterSplashFx(_castWaterPos, 1.15f);
                EvoVNatives.PlayWaterSplashSound(_castWaterPos, strong: true);
                MinigameAudio.PlayTumblerLock();
            }
            else if (biteExpired)
            {
                ArmJumpSuppress(nowMs);
                MinigameAudio.PlayFailBuzz();
                StopFishingScenario(playerPed);
                ShowBanner("Terlambat! Ikan lepas dari kail.", isWarning: true, nowMs);
                return;
            }

            if (!_waitBiteKeyRelease)
            {
                bool hookPressed =
                    EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context)
                    || EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Jump)
                    || EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Attack);

                if (_session.Phase == FishingPhase.CastingWaiting && hookPressed)
                {
                    // Struck too early (fooled by a nibble or impatient).
                    ArmJumpSuppress(nowMs);
                    _session.TryPrematureHook();
                    StopFishingScenario(playerPed);
                    MinigameAudio.PlayFailBuzz();
                    ShowBanner("Terlalu cepat! Ikan kaget dan kabur.", isWarning: true, nowMs);
                    return;
                }

                if (_session.Phase == FishingPhase.BiteWindow && hookPressed && _session.TryHookBite())
                {
                    FishingCatchRoll pending = _session.PendingCatch;
                    FishingEffectiveStats gear = _session.ActiveStats;

                    TensionRingModifiers ringMods = FishingUpgradeCatalog.ComputeReelProfile(
                        gear,
                        _session.Zone,
                        pending,
                        out float effectiveDiff,
                        out float effectiveZoneWidth,
                        out bool lineOverloaded,
                        out bool underleveledZone);

                    _activeReelLineOverloaded = lineOverloaded;
                    _activeReelUnderleveledZone = underleveledZone;
                    _activeReelZone = _session.Zone;

                    string subtitle;
                    if (lineOverloaded)
                    {
                        float maxKg = FishingUpgradeCatalog.GetLineMaxWeightKg(gear.LineLevel);
                        subtitle = $"SENAR KEWALAHAN! (Batas {maxKg:0} kg) • {FishingCatalog.ZoneDisplayName(_session.Zone)}";
                    }
                    else if (pending.Species.IsIllegal)
                    {
                        subtitle = $"TARIKAN BERAT • SPESIES DILINDUNGI ({FishingCatalog.ZoneDisplayName(_session.Zone)})";
                    }
                    else
                    {
                        subtitle = $"{FishingCatalog.ZoneDisplayName(_session.Zone)} • Rod {gear.RodLevel} • Line {gear.LineLevel} • Hook {gear.HookLevel}";
                    }

                    _tensionRingUi.Open(
                        title: lineOverloaded ? "BEBAN BERAT!" : (pending.Species.IsIllegal ? "TARIK IKAN LANGKA!" : "TARIK IKAN"),
                        subtitle: subtitle,
                        difficulty01: effectiveDiff,
                        zoneWidthDeg: effectiveZoneWidth,
                        timeLimitMs: pending.Species.ReelTimeLimitMs,
                        isIllegalAccent: pending.Species.IsIllegal || lineOverloaded,
                        nowMs: nowMs,
                        modifiers: ringMods);
                    MinigameAudio.PlaySweetSpotTick();
                    return;
                }
            }

            DrawWaitingOrBiteHud(nowMs);
        }

        private void HandleReelFinished(MinigameStatus status, Ped playerPed, long nowMs)
        {
            ArmJumpSuppress(nowMs);
            FishingCatchRoll catchRoll = _session.PendingCatch;
            _session.Reset();
            StopFishingScenario(playerPed);

            if (status == MinigameStatus.Succeeded && catchRoll?.Species != null)
            {
                FishSpeciesDef sp = catchRoll.Species;
                bool added = _inventory.AddItem(sp.ItemName, 1);
                if (added)
                {
                    _inventory.SaveNow("fishing-catch");
                    _stats.RecordCatch(catchRoll, out bool isNewPb);
                    SaveStats();
                    string weightStr = catchRoll.WeightKg.ToString("0.0", CultureInfo.InvariantCulture);
                    string trophyTag = catchRoll.IsTrophy ? " [TROPHY +40%]" : string.Empty;
                    string pbTag = isNewPb ? " • REKOR BARU!" : string.Empty;

                    if (sp.IsMysteryLoot)
                    {
                        bool isOpenable = string.Equals(sp.ItemName, FishingCatalog.ItemSunkenChest, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(sp.ItemName, FishingCatalog.ItemMessageBottle, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(sp.ItemName, FishingCatalog.ItemSmugglerCase, StringComparison.OrdinalIgnoreCase);
                        string hint = isOpenable
                            ? "Buka via Use di Inventory atau jual!"
                            : (sp.IsIllegal ? "Jual ke Black Market Fence." : "Jual di Fish Market.");
                        ShowBanner($"Menemukan Harta: {sp.Label}! {hint}", isWarning: sp.IsIllegal, nowMs);
                    }
                    else if (sp.IsIllegal)
                    {
                        ShowBanner($"Tertangkap [ILEGAL]: {sp.Label} ({weightStr} kg){trophyTag}{pbTag}", isWarning: true, nowMs);
                    }
                    else
                    {
                        ShowBanner($"Berhasil menangkap {sp.Label} ({weightStr} kg){trophyTag}{pbTag}", isWarning: false, nowMs);
                    }

                    if (_catalog.TryGet(sp.ItemName, out ItemDef def))
                    {
                        string badge = sp.IsMysteryLoot
                            ? "HARTA"
                            : (isNewPb ? "REKOR BARU!" : (catchRoll.IsTrophy ? "TROPHY" : (sp.IsIllegal ? "ILEGAL" : "TANGKAPAN")));
                        string sub = sp.IsMysteryLoot ? sp.Label : $"{weightStr} kg";
                        _inventory.NotifyItemToast(def, ItemToastKind.Received, badge, sub);
                    }

                    _logger?.Info(ModuleName, $"Caught '{sp.ItemName}' ({weightStr} kg, trophy={catchRoll.IsTrophy}, newPb={isNewPb}, illegal={sp.IsIllegal}).");
                }
                else
                {
                    ShowBanner($"Tas penuh! {sp.Label} terlepas kembali ke air.", isWarning: true, nowMs);
                }
            }
            else if (status == MinigameStatus.Failed)
            {
                if (_activeReelLineOverloaded)
                {
                    int lineLv = _stats.GetUpgradeLevel(FishingUpgradeKind.Line);
                    string lineName = FishingUpgradeCatalog.TierName(FishingUpgradeKind.Line, lineLv);
                    float maxKg = FishingUpgradeCatalog.GetLineMaxWeightKg(lineLv);
                    ShowBanner($"Senar {lineName} (maks {maxKg:0} kg) tidak kuat menahan beban ikan ini! Upgrade Line di Fish Market.", isWarning: true, nowMs);
                }
                else if (_activeReelUnderleveledZone)
                {
                    int rodLv = _stats.GetUpgradeLevel(FishingUpgradeKind.Rod);
                    string rodName = FishingUpgradeCatalog.TierName(FishingUpgradeKind.Rod, rodLv);
                    ShowBanner($"Arus {FishingCatalog.ZoneDisplayName(_activeReelZone)} terlalu berat untuk {rodName}! Upgrade Rod & Line di Fish Market.", isWarning: true, nowMs);
                }
                else
                {
                    ShowBanner("Senar putus! Tensi terlalu tinggi.", isWarning: true, nowMs);
                }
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

        private bool ProbeWaterInFront(Ped playerPed, out FishingZoneKind zone, out string spotLabel, out Vector3 waterHitPos)
        {
            Vector3 pos = playerPed.Position;
            waterHitPos = Vector3.Zero;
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
                        waterHitPos = new Vector3(px, py, waterZ);
                        return true;
                    }
                }

                if (EvoVNatives.TestProbeAgainstWater(px, py, pos.Z + 3.0f, px, py, pos.Z - 15.0f, out Vector3 hitPos))
                {
                    float drop = pos.Z - hitPos.Z;
                    if (drop >= -1.2f && drop <= 14.0f)
                    {
                        waterHitPos = hitPos;
                        return true;
                    }
                }
            }

            return false;
        }

        private FishingEnvironmentModifiers ComputeEnvironmentModifiers(Vector3 playerPos)
        {
            int hour = EvoVNatives.GetClockHours();
            bool isRain = EvoVNatives.IsRainingOrStormWeather();
            bool inHotspot = _activeHotspot != null
                && _activeHotspot.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z) <= (_activeHotspot.Radius * 1.5f) * (_activeHotspot.Radius * 1.5f);
            return FishingEnvironmentModifiers.Compute(hour, isRain, inHotspot);
        }

        private void UpdateDynamicHotspot(long nowMs)
        {
            if (FishingCatalog.DefaultSpots.Count == 0)
            {
                return;
            }

            if (_nextHotspotAtMs == 0)
            {
                _nextHotspotAtMs = nowMs + 15000; // Activate first hotspot 15s after entering sandbox
                return;
            }

            if (_activeHotspot != null && nowMs >= _hotspotEndsAtMs)
            {
                ClearHotspotBlip();
                _activeHotspot = null;
                _nextHotspotAtMs = nowMs + (HotspotIntervalMs - HotspotDurationMs);
                return;
            }

            if (_activeHotspot == null && nowMs >= _nextHotspotAtMs)
            {
                int idx = _rng.Next(0, FishingCatalog.DefaultSpots.Count);
                _activeHotspot = FishingCatalog.DefaultSpots[idx];
                _hotspotEndsAtMs = nowMs + HotspotDurationMs;
                CreateHotspotBlip(_activeHotspot);
                _logger?.Info(ModuleName, $"Activated dynamic fishing hotspot at '{_activeHotspot.Name}'.");
            }
        }

        private void CreateHotspotBlip(FishingSpotDef spot)
        {
            ClearHotspotBlip();
            if (spot == null)
            {
                return;
            }

            int blip = EvoVNatives.AddBlipForCoord(spot.X, spot.Y, spot.Z);
            if (blip == 0)
            {
                return;
            }

            EvoVNatives.SetBlipSprite(blip, 68);
            EvoVNatives.SetBlipColour(blip, 46); // Bright gold/yellow hotspot marker
            EvoVNatives.SetBlipScale(blip, 1.05f);
            EvoVNatives.SetBlipAsShortRange(blip, false);
            EvoVNatives.SetBlipName(blip, $"Hotspot Mancing: {spot.Name}");
            _hotspotBlipHandle = blip;
            _blipHandles.Add(blip);
        }

        private void ClearHotspotBlip()
        {
            if (_hotspotBlipHandle != 0)
            {
                if (EvoVNatives.DoesBlipExist(_hotspotBlipHandle))
                {
                    EvoVNatives.RemoveBlip(_hotspotBlipHandle);
                }

                _blipHandles.Remove(_hotspotBlipHandle);
                _hotspotBlipHandle = 0;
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
                bool isTrophyHint = gear.HasTrophyPreview && (_session.PendingCatch?.IsTrophy ?? false);
                if (pendingSpecies.IsIllegal)
                {
                    accentColor = InventoryPalette.Accent;
                    titleColor = InventoryPalette.Accent;
                    biteHeadline = isTrophyHint ? "ILEGAL TROPHY!" : "IKAN ILEGAL!";
                }
                else if (isTrophyHint)
                {
                    accentColor = InventoryPalette.Accent;
                    titleColor = InventoryPalette.Accent;
                    biteHeadline = "IKAN TROPHY!";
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
            const float h = 40f;
            const float padX = 24f;
            const float minW = 360f;
            float maxW = Math.Min(1040f, screenW - 80f);

            if (_bannerLayoutDirty)
            {
                float textW = _hud.MeasureTextWidth(_bannerText, 0.27f, Font.ChaletLondon);
                _bannerBoxW = Math.Max(minW, Math.Min(maxW, textW + padX * 2f));
                _bannerFittedText = _hud.FitTextWithEllipsis(_bannerText, _bannerBoxW - padX * 2f, 0.27f, Font.ChaletLondon);
                _bannerLayoutDirty = false;
            }

            float w = Math.Min(maxW, _bannerBoxW);
            float left = cx - w * 0.5f;

            Color accent = _bannerIsWarning ? InventoryPalette.Accent : InventoryPalette.Success;
            _hud.DrawRect(left, y, w, h, InventoryPalette.BgSolid);
            _hud.DrawOutline(left, y, w, h, 1f, accent);
            _hud.DrawTextCenteredY(_bannerFittedText, cx, y, h, 0.27f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);
        }

        private void ShowBanner(string text, bool isWarning, long nowMs)
        {
            _bannerText = text ?? string.Empty;
            _bannerFittedText = _bannerText;
            _bannerLayoutDirty = true;
            _bannerIsWarning = isWarning;
            _bannerUntilMs = nowMs + ToastDurationMs;
        }

        private void CreateBlips()
        {
            RemoveAllBlips();

            for (int i = 0; i < FishingCatalog.DefaultSpots.Count; i++)
            {
                FishingSpotDef spot = FishingCatalog.DefaultSpots[i];
                AddProtectedBlip(spot.X, spot.Y, spot.Z, spot.BlipSprite, spot.BlipColor, "Spot Mancing");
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
            _hotspotBlipHandle = 0;
            _activeHotspot = null;
            _nextHotspotAtMs = 0;
            _hotspotEndsAtMs = 0;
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
