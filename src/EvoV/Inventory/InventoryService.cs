using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Overlay;
using EvoV.Persistence;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.UI;

namespace EvoV.Inventory
{
    /// <summary>
    /// Slot-indexed player inventory module: toggle keybind, canvas-driven UI, weapon
    /// bridge to the character profile, and autosave at the same cadence as the
    /// survival state service.
    /// </summary>
    public sealed partial class InventoryService : IEvoVModule
    {
        private const string ComponentName = "Inventory";
        private const int PollIntervalMs = 0;
        private const int HotbarSize = 5;
        private const long CombatSuppressAfterCloseMs = 400;
        private const long WeaponAuditIntervalMs = 200;

        // Native weapon wheel & weapon-switch controls suppressed every frame in Sandbox so
        // weapons are exclusively drawn/holstered through Inventory USE or hotbar 1-5.
        private static readonly Control[] SuppressedWeaponControls =
        {
            Control.SelectWeapon,
            Control.WeaponWheelUpDown,
            Control.WeaponWheelLeftRight,
            Control.WeaponWheelNext,
            Control.WeaponWheelPrev,
            Control.SelectNextWeapon,
            Control.SelectPrevWeapon,
            Control.NextWeapon,
            Control.PrevWeapon,
            Control.VehicleSelectNextWeapon,
            Control.VehicleSelectPrevWeapon,
            Control.SelectWeaponUnarmed,
            Control.SelectWeaponMelee,
            Control.SelectWeaponHandgun,
            Control.SelectWeaponShotgun,
            Control.SelectWeaponSmg,
            Control.SelectWeaponAutoRifle,
            Control.SelectWeaponSniper,
            Control.SelectWeaponHeavy,
            Control.SelectWeaponSpecial
        };

        private readonly InventoryStore _store;
        private readonly ItemDefCatalog _catalog;
        private readonly SurvivalStateService _survivalState;
        private readonly WalletIsolationService _walletService;
        private readonly EvoVConfig _config;
        private readonly EvoVLogger _logger;
        private readonly Func<bool> _isBlocked;
        private readonly Func<bool> _isExternalHudBlocked;
        private readonly Func<bool> _isExternalProgressActive;
        private readonly InventoryUi _ui;
        private readonly EquippedWeaponTracker _equipped = new EquippedWeaponTracker();
        private readonly ItemToastQueue _toasts = new ItemToastQueue();
        private readonly ItemActionProgress _activeAction = new ItemActionProgress();
        private readonly HotbarPeekState _hotbarPeek = new HotbarPeekState();
        private readonly InventoryFeedbackHud _feedbackHud = new InventoryFeedbackHud();
        private readonly Dictionary<string, bool> _animDictExists = new Dictionary<string, bool>(StringComparer.Ordinal);

        private InventoryData _inventory = new InventoryData();
        private List<InventoryItem> _savedNormalInventoryItems;
        private int[] _savedNormalHotbarSlots;
        private bool _savedNormalHasExplicitHotbar;
        private bool _devInventoryActive;
        private string _boundProfileId;
        private string _equippedAmmoDefName;
        private int _lastSyncedPedReserve;
        private int _pendingEquipClip;
        private int _pendingOverflowAmmo;
        private bool _equipSyncArmed;
        private bool _isOpen;
        private bool _hasSaveBaseline;
        private long _lastSaveMs;
        private long _lastWeaponAuditMs;
        private long _combatSuppressUntilMs;
        private long _nowMs;
        private bool _reloadHudActive;
        private long _reloadStartedAtMs;
        private long _reloadDurationMs = 1600;
        private ItemDef _reloadWeaponDef;
        private OverlayBridgeServer _overlayBridge;
        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private readonly int[] _overlayHotbarScratch = new int[HotbarSize];

        public void SetOverlayBridge(OverlayBridgeServer bridge)
        {
            _overlayBridge = bridge;
        }

        internal OverlayBridgeServer OverlayBridge => _overlayBridge;
        internal int CurrentBankBalance => _survivalState.ActiveProfile != null ? _survivalState.ActiveProfile.BankBalance : 0;
        internal int EquippedSlotIndex => _equipped.EquippedSlot;

        public InventoryService(
            InventoryStore store,
            ItemDefCatalog catalog,
            SurvivalStateService survivalState,
            EvoVConfig config,
            EvoVLogger logger = null,
            Func<bool> isBlocked = null,
            WalletIsolationService walletService = null,
            Func<bool> isExternalHudBlocked = null,
            Func<bool> isExternalProgressActive = null)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _walletService = walletService;
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger;
            _isBlocked = isBlocked;
            _isExternalHudBlocked = isExternalHudBlocked;
            _isExternalProgressActive = isExternalProgressActive;
            _ui = new InventoryUi(this, catalog, logger, isBlocked);
            InventoryData.SetWeightResolver(name =>
                catalog.TryGet(name, out ItemDef def) ? def.WeightGrams : 0f);
        }

        public string Name => ComponentName;

        public int IntervalMs => PollIntervalMs;

        public InventoryData Inventory => _inventory;

        public ItemDefCatalog Catalog => _catalog;

        public bool IsOpen => _isOpen;

        public bool IsUsingItem => _activeAction.IsActive;

        public Func<int, InventoryItem, ItemDef, bool> CustomItemUseHandler { get; set; }

        public Func<int, bool> CustomSlotEquippedChecker { get; set; }

        public int EquippedWeaponSlot => _equipped.EquippedSlot;

        public bool IsSlotEquipped(int slot) =>
            _equipped.IsSlotEquipped(slot)
            || (CustomSlotEquippedChecker != null && CustomSlotEquippedChecker(slot));

        /// <summary>Holsters any currently equipped weapon cleanly back into the inventory.</summary>
        public void HolsterActiveWeapon()
        {
            if (!_equipped.HasEquippedWeapon)
            {
                return;
            }

            SyncEquippedAmmoToInventory();
            _equipped.Clear();
            ResetLiveAmmoSyncState();
            StripPedWeaponsAndClearProfile();
            SaveNow("holster-weapon-for-tool");
        }

        /// <summary>Shows (or refreshes) the Tab hotbar peek HUD strip at the bottom of the screen.</summary>
        public void TriggerHotbarPeek(long durationMs = HotbarPeekState.DefaultVisibleDurationMs)
        {
            if (_isOpen)
            {
                return;
            }

            long now = _nowMs > 0 ? _nowMs : 1;
            _hotbarPeek.Trigger(now, durationMs);
        }

        /// <summary>Cancels any active timed consumable usage and stops its upper-body animation.</summary>
        public void CancelActiveItemAction(bool showCancelledToast = true)
        {
            if (!_activeAction.IsActive)
            {
                return;
            }

            ItemActionSpec spec = _activeAction.Spec;
            string defName = _activeAction.DefName;
            string label = _activeAction.Label;
            string iconName = _activeAction.IconName;
            string itemType = _activeAction.ItemType;

            _activeAction.Cancel();
            StopItemActionAnim(Game.Player?.Character, spec);

            if (showCancelledToast)
            {
                _toasts.Push(
                    _nowMs,
                    defName,
                    label,
                    iconName,
                    itemType,
                    ItemToastKind.Cancelled,
                    "DIBATALKAN");
            }
        }

        /// <summary>Pushes an instant bottom-center item toast notification.</summary>
        public void NotifyItemToast(ItemDef def, ItemToastKind kind, string actionBadge, string detailText = "")
        {
            if (def == null)
            {
                return;
            }

            _toasts.Push(
                _nowMs,
                def.Name,
                def.Label,
                def.IconName,
                def.Type,
                kind,
                actionBadge,
                detailText);
        }

        /// <summary>Total carried cash summed across all <c>cash</c> item stacks in the inventory.</summary>
        public int GetCashTotal() => _inventory.GetTotalAmount(ItemDef.NameCash);

        public bool IsDevInventoryActive => _devInventoryActive;

        /// <summary>
        /// Mirrors the authoritative inventory cash total one-way into <see cref="CharacterProfile.Cash"/>
        /// and GTA V native cash stats via <see cref="WalletIsolationService.PushProfileCash"/> so
        /// stat baselines never drift and echo back as duplicate deltas.
        /// While Dev Mode infinite inventory is active, <see cref="CharacterProfile.Cash"/> is left
        /// untouched so periodic auto-saves never persist the temporary $999,999 dev cash to disk.
        /// </summary>
        public void SyncCashMirror()
        {
            int total = GetCashTotal();
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile != null && !_devInventoryActive)
            {
                profile.Cash = total;
            }

            _walletService?.PushProfileCash(total);
        }

        /// <summary>
        /// Single-entry-point cash mutation for external gameplay deltas (pickups, vanilla shop spends).
        /// Returns false without mutating when adding cash cannot fit in any inventory slot.
        /// </summary>
        public bool ApplyCashDelta(int delta, string reason = "cash-delta")
        {
            if (delta == 0)
            {
                SyncCashMirror();
                return true;
            }

            if (delta > 0)
            {
                if (!_catalog.TryGet(ItemDef.NameCash, out ItemDef cashDef))
                {
                    _logger?.Warn(ComponentName, $"Cannot credit +${delta} ({reason}): 'cash' item definition missing.");
                    return false;
                }

                if (!_inventory.CanAdd(cashDef, delta) || !_inventory.AddItem(cashDef, delta))
                {
                    _logger?.Warn(ComponentName, $"Cannot credit +${delta} ({reason}): inventory full.");
                    return false;
                }

                SyncCashMirror();
                SaveNow(reason);
                return true;
            }

            if (delta == int.MinValue)
            {
                return false;
            }

            int requestedSpend = -delta;
            int available = GetCashTotal();
            if (available < requestedSpend || !_inventory.TryRemoveAmount(ItemDef.NameCash, requestedSpend))
            {
                _logger?.Warn(ComponentName, $"Cannot debit -${requestedSpend} ({reason}): insufficient cash (available=${available}).");
                return false;
            }

            SyncCashMirror();
            SaveNow(reason);
            return true;
        }

        internal InventoryUi Ui => _ui;

        public void ClearEquippedWeaponState()
        {
            _equipped.Clear();
            ResetLiveAmmoSyncState();
            StripPedWeaponsAndClearProfile();
        }

        private void ResetLiveAmmoSyncState()
        {
            _equippedAmmoDefName = null;
            _lastSyncedPedReserve = 0;
            _pendingEquipClip = 0;
            _pendingOverflowAmmo = 0;
            _equipSyncArmed = false;
        }

        /// <summary>
        /// Grants the new-character starter pack (10x Bottled Water + 10x Burger) when
        /// starting a brand-new character with an empty inventory, then persists immediately.
        /// </summary>
        public bool GrantNewCharacterStarterPack()
        {
            int added = _inventory.GrantNewCharacterStarterPack(
                name => _catalog.TryGet(name, out ItemDef def) ? def : null);
            if (added <= 0)
            {
                return false;
            }

            SaveNow("new-character-starter-pack");
            _logger?.Info(
                ComponentName,
                $"Granted new-character starter pack to profile '{_boundProfileId}' ({InventoryData.StarterWaterAmount}x {InventoryData.StarterWaterItemName}, {InventoryData.StarterFoodAmount}x {InventoryData.StarterFoodItemName}).");
            return true;
        }

        public void OnSandboxEnter()
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            _boundProfileId = profile?.Id ?? string.Empty;
            _inventory = _store.Load(_boundProfileId);
            _savedNormalInventoryItems = null;
            _savedNormalHotbarSlots = null;
            _savedNormalHasExplicitHotbar = false;
            _devInventoryActive = false;
            _catalog.Load();
            if (!_inventory.HasExplicitHotbar)
            {
                _inventory.SeedDefaultHotbar(name => _catalog.TryGet(name, out ItemDef def) ? def : null);
            }
            else
            {
                _inventory.PruneStaleHotbarBindings(name => _catalog.TryGet(name, out ItemDef def) ? def : null);
            }
            _equipped.Clear();
            ResetLiveAmmoSyncState();
            _activeAction.Cancel();
            _toasts.Clear();
            _hotbarPeek.Hide();
            _animDictExists.Clear();
            _reloadHudActive = false;
            _reloadWeaponDef = null;
            StripPedWeaponsAndClearProfile();
            if (_config.DevModeEnabled)
            {
                SyncDevModeInventory(true);
            }
            else
            {
                SyncCashMirror();
            }
            _hasSaveBaseline = false;
            _logger?.Info(
                ComponentName,
                $"Inventory loaded for profile '{_boundProfileId}' ({_inventory.Items.Count} stacks, {_inventory.TotalWeightGrams() / 1000f:F2} kg, cash=${GetCashTotal()}, devMode={_devInventoryActive}).");
        }

        public void OnSandboxExit()
        {
            CancelActiveItemAction(showCancelledToast: false);
            _toasts.Clear();
            _hotbarPeek.Hide();
            _reloadHudActive = false;
            _reloadWeaponDef = null;
            Close();
            if (_devInventoryActive)
            {
                RestoreNormalInventoryFromBackup();
            }
            else
            {
                SyncEquippedAmmoToInventory();
            }

            _equipped.Clear();
            ResetLiveAmmoSyncState();
            SaveNow("exit-sandbox");
            _boundProfileId = null;
            _inventory = new InventoryData();
            _savedNormalInventoryItems = null;
            _savedNormalHotbarSlots = null;
            _savedNormalHasExplicitHotbar = false;
            _devInventoryActive = false;
        }

        /// <summary>
        /// Activates or deactivates Dev Mode all-items infinite inventory without overwriting
        /// the player's normal persisted inventory on disk.
        /// </summary>
        public void SyncDevModeInventory(bool enabled)
        {
            if (string.IsNullOrWhiteSpace(_boundProfileId))
            {
                return;
            }

            if (enabled)
            {
                if (_devInventoryActive)
                {
                    _inventory.InfiniteMode = true;
                    return;
                }

                SaveNow("before-dev-mode");
                _savedNormalInventoryItems = _inventory.CloneItems();
                _savedNormalHotbarSlots = new int[InventoryData.HotbarSize];
                Array.Copy(_inventory.HotbarSlots, _savedNormalHotbarSlots, InventoryData.HotbarSize);
                _savedNormalHasExplicitHotbar = _inventory.HasExplicitHotbar;
                if (_catalog.Count == 0)
                {
                    _catalog.Load();
                }

                int populated = _inventory.PopulateAllCatalogItems(_catalog.GetAll());
                _devInventoryActive = true;
                SyncCashMirror();
                _logger?.Info(ComponentName, $"Dev Mode infinite inventory activated ({populated} catalog items; real inventory backed up).");
            }
            else
            {
                if (!_devInventoryActive)
                {
                    _inventory.InfiniteMode = false;
                    return;
                }

                ClearEquippedWeaponState();
                RestoreNormalInventoryFromBackup();
                SyncCashMirror();
                SaveNow("dev-mode-off");
                _logger?.Info(ComponentName, $"Dev Mode infinite inventory deactivated (restored {_inventory.Items.Count} normal stacks).");
            }
        }

        private void RestoreNormalInventoryFromBackup()
        {
            _inventory.InfiniteMode = false;
            _inventory.Items.Clear();
            if (_savedNormalInventoryItems != null)
            {
                for (int i = 0; i < _savedNormalInventoryItems.Count; i++)
                {
                    _inventory.Items.Add(_savedNormalInventoryItems[i]);
                }
            }

            _savedNormalInventoryItems = null;
            _inventory.ClearHotbarBindings(markExplicit: _savedNormalHasExplicitHotbar);
            if (_savedNormalHotbarSlots != null)
            {
                int count = Math.Min(InventoryData.HotbarSize, _savedNormalHotbarSlots.Length);
                Array.Copy(_savedNormalHotbarSlots, _inventory.HotbarSlots, count);
                _inventory.PruneStaleHotbarBindings(name => _catalog.TryGet(name, out ItemDef def) ? def : null);
            }
            _savedNormalHotbarSlots = null;
            _savedNormalHasExplicitHotbar = false;
            _devInventoryActive = false;
        }

        public void Update(long nowMs)
        {
            _nowMs = nowMs;
            SuppressNativeWeaponWheelThisFrame();
            SyncEquippedStateTick(nowMs);
            UpdateActiveConsumableAction(nowMs);
            UpdateReloadHud(nowMs);

            if (_isOpen)
            {
                _overlaySession.ApplyGameState(true);
                _hotbarPeek.Hide();
                if (_overlayBridge != null && _overlayBridge.HasConnectedClients)
                {
                    DrainOverlayInventoryCommands();
                    if (_isOpen && _ui.UpdateOverlayInputOnly(
                        out int cx,
                        out int cy,
                        out bool lbtn,
                        out bool rbtn,
                        out int wheel))
                    {
                        _overlaySession.SyncState(_overlayBridge, nowMs, BuildOverlayOpenStateJson);
                        _overlaySession.SyncCursor(_overlayBridge, nowMs, cx, cy, lbtn, rbtn, wheel);
                    }
                }
                else
                {
                    _overlaySession.NotifyClosedIfNeeded(_overlayBridge, OverlayInventorySnapshot.ClosedJson(true));
                    _ui.UpdateAndDraw();
                }

                if (!_isOpen)
                {
                    // UI closed itself this frame; persist the resulting state.
                    _overlaySession.ApplyGameState(false);
                    _overlaySession.NotifyClosedIfNeeded(_overlayBridge, OverlayInventorySnapshot.ClosedJson(true));
                    SaveNow("ui-close");
                }
                return;
            }

            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(_overlayBridge, OverlayInventorySnapshot.ClosedJson(true));

            DrawFeedbackHud(nowMs);

            if (SuppressCombatDuringGrace(nowMs))
            {
                return;
            }

            TryAutosave(nowMs);
        }

        private bool SuppressCombatDuringGrace(long nowMs) =>
            EvoVUiCanvas.SuppressCombatDuringGrace(ref _combatSuppressUntilMs, nowMs);

        /// <summary>Toggle keybind handler wired from EvoVScript.OnKeyDown.</summary>
        public void Toggle()
        {
            if (_isOpen)
            {
                Close();
                SaveNow("toggle-close");
            }
            else
            {
                if (_isBlocked != null && _isBlocked())
                {
                    return;
                }

                Open();
            }
        }

        public void Open()
        {
            if (_isOpen)
            {
                return;
            }

            _ui.ResetInputState();
            _overlaySession.ResetCache();
            _isOpen = true;
            // Hide native GTA radar on the exact same tick Inventory opens so
            // SurvivalHud never hides the 3D visor frame 1 frame before DisplayRadar(false).
            _overlaySession.ApplyGameState(true);
            _logger?.Debug(ComponentName, "Inventory opened.");
        }

        public void Close()
        {
            _overlaySession.ApplyGameState(false);
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;
            _combatSuppressUntilMs = _nowMs + CombatSuppressAfterCloseMs;
            _ui.ResetInputState();
            _overlaySession.NotifyClosedIfNeeded(_overlayBridge, OverlayInventorySnapshot.ClosedJson(true));
            _logger?.Debug(ComponentName, "Inventory closed.");
        }

        private string BuildOverlayOpenStateJson()
        {
            for (int i = 0; i < HotbarSize; i++)
            {
                _overlayHotbarScratch[i] = GetHotbarSlot(i);
            }

            CharacterProfile profile = _survivalState.ActiveProfile;
            int bank = profile != null ? profile.BankBalance : 0;
            return OverlayInventorySnapshot.BuildOpenStateJson(
                _inventory,
                _catalog,
                GetCashTotal(),
                bank,
                _equipped.EquippedSlot,
                _overlayHotbarScratch);
        }

        private void DrainOverlayInventoryCommands()
        {
            if (_overlayBridge == null)
            {
                return;
            }

            bool mutated = false;
            while (_overlayBridge.TryDequeueCommand(out string cmd))
            {
                if (string.IsNullOrWhiteSpace(cmd))
                {
                    continue;
                }

                if (!TryReadJsonString(cmd, "action", out string action))
                {
                    continue;
                }

                if (string.Equals(action, "close", StringComparison.OrdinalIgnoreCase))
                {
                    Close();
                    return;
                }

                if (string.Equals(action, "use", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadJsonInt(cmd, "slot", out int slot) && UseSlot(slot))
                    {
                        mutated = true;
                    }
                    continue;
                }

                if (string.Equals(action, "move", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadJsonInt(cmd, "from", out int fromSlot)
                        && TryReadJsonInt(cmd, "to", out int toSlot)
                        && MoveSlot(fromSlot, toSlot))
                    {
                        mutated = true;
                    }
                    continue;
                }

                if (string.Equals(action, "split", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadJsonInt(cmd, "slot", out int slot)
                        && TryReadJsonInt(cmd, "amount", out int amount)
                        && amount > 0
                        && SplitSlot(slot, amount))
                    {
                        mutated = true;
                    }
                    continue;
                }

                if (string.Equals(action, "drop", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadJsonInt(cmd, "slot", out int slot))
                    {
                        int? amount = TryReadJsonInt(cmd, "amount", out int parsedAmt) && parsedAmt > 0
                            ? parsedAmt
                            : (int?)null;
                        if (DropSlot(slot, amount))
                        {
                            mutated = true;
                        }
                    }
                    continue;
                }

                if (string.Equals(action, "hotbar_assign", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadJsonInt(cmd, "slot", out int fromSlot)
                        && TryReadJsonInt(cmd, "hotbarIndex", out int hotbarIndex)
                        && BindHotbarSlot(hotbarIndex, fromSlot))
                    {
                        mutated = true;
                    }
                    continue;
                }

                if (string.Equals(action, "hotbar_unbind", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadJsonInt(cmd, "hotbarIndex", out int hotbarIndex)
                        && UnbindHotbarSlot(hotbarIndex))
                    {
                        mutated = true;
                    }
                }
            }

            if (mutated)
            {
                // Force immediate inventory_state push on this exact tick.
                _overlaySession.InvalidateState();
            }
        }

        internal static bool TryReadJsonString(string json, string key, out string value)
        {
            value = null;
            string token = "\"" + key + "\":\"";
            int idx = json.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                return false;
            }

            int start = idx + token.Length;
            int end = json.IndexOf('"', start);
            if (end <= start)
            {
                return false;
            }

            value = json.Substring(start, end - start);
            return true;
        }

        internal static bool TryReadJsonInt(string json, string key, out int value)
        {
            value = 0;
            string token = "\"" + key + "\":";
            int idx = json.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
            {
                return false;
            }

            int pos = idx + token.Length;
            while (pos < json.Length && (json[pos] == ' ' || json[pos] == '\t'))
            {
                pos++;
            }

            int start = pos;
            if (pos < json.Length && json[pos] == '-')
            {
                pos++;
            }
            while (pos < json.Length && json[pos] >= '0' && json[pos] <= '9')
            {
                pos++;
            }

            if (pos <= start)
            {
                return false;
            }

            return int.TryParse(
                json.Substring(start, pos - start),
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out value);
        }

        /// <summary>
        /// Uses (or toggles equip/holster for) the stack in the given slot. Consumables
        /// apply a simple health/armor effect; weapons toggle between equipped on the ped
        /// and holstered back into the inventory slot.
        /// </summary>
        public bool UseSlot(int slot)
        {
            InventoryItem item = _inventory.GetSlot(slot);
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def) || !def.Useable)
            {
                return false;
            }

            if (def.IsWeaponType)
            {
                return ToggleWeaponSlot(slot, item, def);
            }

            if (def.IsConsumableType)
            {
                return ApplyConsumable(slot, def);
            }

            if (CustomItemUseHandler != null)
            {
                return CustomItemUseHandler(slot, item, def);
            }

            return false;
        }

        /// <summary>
        /// Drops (removes) <paramref name="amount"/> items (or the whole stack when omitted) from the given slot.
        /// Phase 2 scope: remove and log; no world pickup entity is spawned.
        /// </summary>
        public bool DropSlot(int slot, int? amount = null)
        {
            InventoryItem item = _inventory.GetSlot(slot);
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                return false;
            }

            int dropAmount = amount.HasValue
                ? Math.Max(1, Math.Min(item.Amount, amount.Value))
                : item.Amount;

            if (_equipped.IsSlotEquipped(slot))
            {
                SyncEquippedAmmoToInventory();
            }

            int removed = _inventory.RemoveFromSlot(slot, dropAmount);
            if (removed <= 0)
            {
                return false;
            }

            bool slotCleared = _inventory.GetSlot(slot) == null;
            if (slotCleared && _equipped.OnSlotRemoved(slot, out _))
            {
                StripPedWeaponsAndClearProfile();
            }

            if (ItemDef.IsCashName(item.DefName))
            {
                SyncCashMirror();
            }

            SaveNow("drop-slot");
            string toastDetail = def.IsMoneyItem
                ? InventoryPalette.Cash(removed)
                : (removed > 1 ? $"x{removed}" : string.Empty);
            NotifyItemToast(def, ItemToastKind.Dropped, "DIJATUHKAN", toastDetail);
            _logger?.Info(ComponentName, $"Dropped {removed}x {def.Label} from slot {slot}.");
            return true;
        }

        public bool SplitSlot(int slot, int amount)
        {
            bool split = _inventory.SplitStack(slot, amount);
            if (split)
            {
                SaveNow("split-slot");
            }
            return split;
        }

        public bool MoveSlot(int from, int to)
        {
            bool moved = _inventory.MoveSlot(from, to, name => _catalog.TryGet(name, out ItemDef def) ? def : null);
            if (moved)
            {
                _equipped.OnSlotMoved(from, to);
                SaveNow("move-slot");
            }
            return moved;
        }

        /// <summary>
        /// Transfers <paramref name="amount"/> units from <paramref name="slot"/> to an NPC,
        /// updating equipped weapon state, saving immediately, and showing a "DIBERIKAN" toast.
        /// </summary>
        public bool TransferSlotToNpc(int slot, int amount = 1)
        {
            InventoryItem item = _inventory.GetSlot(slot);
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                return false;
            }

            int giveAmount = Math.Max(1, Math.Min(item.Amount, amount));
            if (_equipped.IsSlotEquipped(slot))
            {
                SyncEquippedAmmoToInventory();
            }

            int removed = _inventory.RemoveFromSlot(slot, giveAmount);
            if (removed <= 0)
            {
                return false;
            }

            bool slotCleared = _inventory.GetSlot(slot) == null;
            if (slotCleared && _equipped.OnSlotRemoved(slot, out _))
            {
                StripPedWeaponsAndClearProfile();
            }

            if (ItemDef.IsCashName(item.DefName))
            {
                SyncCashMirror();
            }

            SaveNow("give-npc");
            string toastDetail = removed > 1 ? $"x{removed}" : string.Empty;
            NotifyItemToast(def, ItemToastKind.Used, "DIBERIKAN", toastDetail);
            _logger?.Info(ComponentName, $"Gave {removed}x {def.Label} from slot {slot} to NPC.");
            return true;
        }

        public bool AddItem(string defName, int amount = 1)
        {
            if (!_catalog.TryGet(defName, out ItemDef def))
            {
                return false;
            }

            bool added = _inventory.AddItem(def, amount);
            if (added && def.IsCashItem)
            {
                SyncCashMirror();
            }

            return added;
        }

        /// <summary>
        /// Uses the hotbar slot directly (inventory closed). Hotbar slots map to the
        /// first N occupied slots of the inventory, qb-inventory style.
        /// </summary>
        public bool UseHotbar(int index)
        {
            if (index < 0 || index >= HotbarSize)
            {
                return false;
            }

            TriggerHotbarPeek(1800);
            int slot = GetHotbarSlot(index);
            return slot >= 0 && UseSlot(slot);
        }

        public bool BindHotbarSlot(int hotbarIndex, int gridSlot)
        {
            if (hotbarIndex < 0 || hotbarIndex >= HotbarSize)
            {
                return false;
            }

            InventoryItem item = _inventory.GetSlot(gridSlot);
            if (!IsHotbarEligible(item))
            {
                return false;
            }

            if (!_inventory.HasExplicitHotbar)
            {
                _inventory.SeedDefaultHotbar(name => _catalog.TryGet(name, out ItemDef def) ? def : null);
            }

            bool changed = _inventory.BindHotbarSlot(hotbarIndex, gridSlot);
            if (changed)
            {
                SaveNow("hotbar-bind");
            }

            return changed;
        }

        public bool UnbindHotbarSlot(int hotbarIndex)
        {
            if (hotbarIndex < 0 || hotbarIndex >= HotbarSize)
            {
                return false;
            }

            if (!_inventory.HasExplicitHotbar)
            {
                _inventory.SeedDefaultHotbar(name => _catalog.TryGet(name, out ItemDef def) ? def : null);
            }

            bool changed = _inventory.UnbindHotbarSlot(hotbarIndex);
            if (changed)
            {
                SaveNow("hotbar-unbind");
            }

            return changed;
        }

        public int GetHotbarSlot(int index)
        {
            if (index < 0 || index >= HotbarSize)
            {
                return -1;
            }

            if (!_inventory.HasExplicitHotbar)
            {
                _inventory.SeedDefaultHotbar(name => _catalog.TryGet(name, out ItemDef def) ? def : null);
            }

            int slot = _inventory.GetHotbarSlot(index);
            if (slot < 0)
            {
                return -1;
            }

            InventoryItem item = _inventory.GetSlot(slot);
            return IsHotbarEligible(item) ? slot : -1;
        }

        private bool IsHotbarEligible(InventoryItem item)
        {
            if (item == null || string.IsNullOrEmpty(item.DefName))
            {
                return false;
            }

            return _catalog.TryGet(item.DefName, out ItemDef def) && def != null && def.Useable;
        }

        /// <summary>
        /// Persists the inventory now; called at the same points as the survival auto-save.
        /// </summary>
        public void SaveNow(string reason)
        {
            if (string.IsNullOrWhiteSpace(_boundProfileId) || _devInventoryActive)
            {
                return;
            }

            try
            {
                _store.Save(_boundProfileId, _inventory);
                _logger?.Debug(ComponentName, $"Inventory saved for '{_boundProfileId}' (reason={reason}).");
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"Inventory save failed for '{_boundProfileId}' (reason={reason}).", ex);
            }
        }

        /// <summary>Deletes the persisted inventory for a profile (used when the profile is deleted).</summary>
        public void DeleteProfile(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId))
            {
                return;
            }
            try
            {
                _store.Delete(profileId);
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"Inventory delete failed for '{profileId}'.", ex);
            }
        }

        private void TryAutosave(long nowMs)
        {
            if (!_hasSaveBaseline || nowMs < _lastSaveMs)
            {
                _hasSaveBaseline = true;
                _lastSaveMs = nowMs;
                return;
            }

            int intervalSeconds = _config.AutoSaveIntervalSeconds;
            if (intervalSeconds <= 0)
            {
                return;
            }

            if (nowMs - _lastSaveMs >= (long)intervalSeconds * 1000L)
            {
                _lastSaveMs = nowMs;
                SaveNow("periodic");
            }
        }
    }
}
