using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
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
    public sealed class InventoryService : IEvoVModule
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

        /// <summary>
        /// Mirrors the authoritative inventory cash total one-way into <see cref="CharacterProfile.Cash"/>
        /// and GTA V native cash stats via <see cref="WalletIsolationService.PushProfileCash"/> so
        /// stat baselines never drift and echo back as duplicate deltas.
        /// </summary>
        public void SyncCashMirror()
        {
            int total = GetCashTotal();
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile != null)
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
            _devInventoryActive = false;
            _catalog.Load();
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
                _hotbarPeek.Hide();
                _ui.UpdateAndDraw();
                if (!_isOpen)
                {
                    // UI closed itself this frame; persist the resulting state.
                    SaveNow("ui-close");
                }
                return;
            }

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
            _isOpen = true;
            _logger?.Debug(ComponentName, "Inventory opened.");
        }

        public void Close()
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;
            _combatSuppressUntilMs = _nowMs + CombatSuppressAfterCloseMs;
            _ui.ResetInputState();
            _logger?.Debug(ComponentName, "Inventory closed.");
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

        public int GetHotbarSlot(int index)
        {
            if (index < 0 || index >= HotbarSize)
            {
                return -1;
            }

            int occupied = 0;
            int maxSlots = _inventory.EffectiveMaxSlots;
            for (int slot = 0; slot < maxSlots; slot++)
            {
                if (_inventory.GetSlot(slot) != null)
                {
                    if (occupied == index)
                    {
                        return slot;
                    }

                    occupied++;
                }
            }

            return -1;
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

        private void SuppressNativeWeaponWheelThisFrame()
        {
            for (int i = 0; i < SuppressedWeaponControls.Length; i++)
            {
                EvoVNatives.DisableControlAction(0, (int)SuppressedWeaponControls[i], true);
            }

            Hud.HideComponentThisFrame(HudComponent.WeaponWheel);
            Hud.HideComponentThisFrame(HudComponent.WeaponWheelStats);
        }

        private void SyncEquippedStateTick(long nowMs)
        {
            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists() || ped.IsDead)
            {
                if (_equipped.HasEquippedWeapon)
                {
                    _equipped.Clear();
                    ResetLiveAmmoSyncState();
                }

                return;
            }

            EnforceAuthorizedPedWeapons(ped, nowMs);

            if (!_equipped.HasEquippedWeapon)
            {
                return;
            }

            SyncEquippedAmmoToInventory();
        }

        private void EnforceAuthorizedPedWeapons(Ped ped, long nowMs)
        {
            Weapon current = ped.Weapons.Current;
            uint currentHash = current != null ? unchecked((uint)current.Hash) : WeaponAmmoSync.UnarmedWeaponHash;
            bool currentIsUnauthorized =
                currentHash != 0 &&
                currentHash != WeaponAmmoSync.UnarmedWeaponHash &&
                (!_equipped.HasEquippedWeapon || currentHash != _equipped.EquippedWeaponHash);

            bool dueForAudit = nowMs < _lastWeaponAuditMs || (nowMs - _lastWeaponAuditMs) >= WeaponAuditIntervalMs;
            if (!currentIsUnauthorized && !dueForAudit)
            {
                return;
            }

            _lastWeaponAuditMs = nowMs;

            WeaponHash[] allHashes = ped.Weapons.GetAllWeaponHashes();
            if (allHashes == null || allHashes.Length == 0)
            {
                return;
            }

            var rawHashes = new uint[allHashes.Length];
            for (int i = 0; i < allHashes.Length; i++)
            {
                rawHashes[i] = unchecked((uint)allHashes[i]);
            }

            List<uint> unauthorized = WeaponAmmoSync.FindUnauthorizedWeapons(
                rawHashes,
                _equipped.HasEquippedWeapon,
                _equipped.EquippedWeaponHash);

            if (unauthorized.Count == 0 && !currentIsUnauthorized)
            {
                return;
            }

            for (int i = 0; i < unauthorized.Count; i++)
            {
                ped.Weapons.Remove((WeaponHash)unauthorized[i]);
            }

            if (currentIsUnauthorized)
            {
                if (_equipped.HasEquippedWeapon)
                {
                    ped.Weapons.Select((WeaponHash)_equipped.EquippedWeaponHash, true);
                }
                else
                {
                    ped.Weapons.Select(WeaponHash.Unarmed, true);
                }
            }

            if (unauthorized.Count > 0)
            {
                _logger?.Debug(ComponentName, $"Removed {unauthorized.Count} unauthorized native weapon pickup(s) from player ped.");
            }
        }

        private void SyncEquippedAmmoToInventory()
        {
            if (!_equipped.HasEquippedWeapon)
            {
                return;
            }

            InventoryItem item = _inventory.GetSlot(_equipped.EquippedSlot);
            if (item == null)
            {
                return;
            }

            if (string.IsNullOrEmpty(_equippedAmmoDefName) ||
                !_catalog.TryGet(_equippedAmmoDefName, out ItemDef ammoDef))
            {
                SyncWeaponAmmoToItem(_equipped.EquippedWeaponHash, item);
                return;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return;
            }

            Weapon currentWeapon = ped.Weapons.Current;
            if (currentWeapon == null || (uint)currentWeapon.Hash != _equipped.EquippedWeaponHash)
            {
                // Weapon draw/select transition still in progress; do not read transient AmmoInClip=0.
                return;
            }

            Weapon weapon = ped.Weapons[(WeaponHash)_equipped.EquippedWeaponHash];
            if (weapon == null || !weapon.IsPresent)
            {
                return;
            }

            if (_inventory.InfiniteMode)
            {
                weapon.InfiniteAmmoClip = true;
                int maxClip = weapon.MaxAmmoInClip > 0 ? weapon.MaxAmmoInClip : 30;
                if (weapon.AmmoInClip < maxClip)
                {
                    weapon.AmmoInClip = maxClip;
                }

                item.Ammo = maxClip;
                return;
            }

            weapon.InfiniteAmmoClip = false;

            if (!_equipSyncArmed)
            {
                // Once the weapon is actually active in the ped's hand, finalize exact clip + reserve
                // before arming tick reconciliation so GTA's initial equip frame cannot skew deltas.
                int maxTotal = weapon.MaxAmmo > 0 ? weapon.MaxAmmo : WeaponAmmoSync.DefaultMaxTotalAmmo;
                int invReserve = _inventory.GetTotalAmount(ammoDef.Name);
                int clip = Math.Min(Math.Max(0, _pendingEquipClip), maxTotal);
                int pedReserve = Math.Min(invReserve, Math.Max(0, maxTotal - clip));
                int pedTotal = clip + pedReserve;

                weapon.Ammo = pedTotal;
                weapon.AmmoInClip = clip;
                item.Ammo = clip + _pendingOverflowAmmo;
                _lastSyncedPedReserve = pedReserve;
                _equipSyncArmed = true;
                return;
            }

            WeaponAmmoSync.ReconcileTick(
                weapon.Ammo,
                weapon.AmmoInClip,
                weapon.MaxAmmo,
                _lastSyncedPedReserve,
                _inventory,
                ammoDef,
                out int newClip,
                out int newPedReserve,
                out bool shouldApplyToPed,
                out int applyTotal,
                out int applyClip,
                out bool inventoryMutated);

            item.Ammo = newClip + _pendingOverflowAmmo;
            _lastSyncedPedReserve = newPedReserve;

            if (shouldApplyToPed)
            {
                weapon.Ammo = applyTotal;
                weapon.AmmoInClip = applyClip;
            }

            if (inventoryMutated)
            {
                SaveNow("ammo-sync");
            }
        }

        private static void SyncWeaponAmmoToItem(uint weaponHashValue, InventoryItem item)
        {
            if (item == null || weaponHashValue == 0)
            {
                return;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return;
            }

            var weaponHash = (WeaponHash)weaponHashValue;
            Weapon weapon = ped.Weapons[weaponHash];
            if (weapon != null && weapon.IsPresent)
            {
                item.Ammo = Math.Max(0, weapon.Ammo);
            }
        }

        private void StripPedWeaponsAndClearProfile()
        {
            Ped ped = Game.Player?.Character;
            if (ped != null && ped.Exists())
            {
                ped.Weapons.RemoveAll();
                ped.Weapons.Select(WeaponHash.Unarmed, true);
            }

            CharacterProfile profile = _survivalState.ActiveProfile;
            profile?.Weapons?.Clear();
        }

        private bool ToggleWeaponSlot(int slot, InventoryItem item, ItemDef def)
        {
            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            var weaponHash = (WeaponHash)def.WeaponHash;
            if (weaponHash == WeaponHash.Unarmed || !ped.Weapons.IsWeaponValid(weaponHash))
            {
                _logger?.Warn(ComponentName, $"Cannot equip invalid weapon hash 0x{def.WeaponHash:X8}.");
                return false;
            }

            // Sync the currently equipped weapon (magazine + reserve) before toggling or switching.
            if (_equipped.HasEquippedWeapon)
            {
                SyncEquippedAmmoToInventory();
            }

            WeaponToggleResult outcome = _equipped.ResolveToggle(slot, def.WeaponHash, out _, out _, item.Serial);
            if (outcome == WeaponToggleResult.None)
            {
                return false;
            }

            if (outcome == WeaponToggleResult.Holstered)
            {
                ResetLiveAmmoSyncState();
                StripPedWeaponsAndClearProfile();
                SaveNow("holster-weapon");
                NotifyItemToast(def, ItemToastKind.Holstered, "DISIMPAN");
                _logger?.Info(ComponentName, $"Holstered {def.Label} from slot {slot} (mag={item.Ammo}).");
                return true;
            }

            ped.Weapons.RemoveAll();

            int ammoForProfile;
            string ammoDefName = WeaponAmmoSync.ResolveAmmoDefName(def);
            if (!string.IsNullOrEmpty(ammoDefName) && _catalog.TryGet(ammoDefName, out ItemDef ammoDef))
            {
                ped.Weapons.Give(weaponHash, 0, false, true);
                ped.Weapons.Select(weaponHash, true);

                Weapon weapon = ped.Weapons[weaponHash];
                int maxClip = weapon != null && weapon.IsPresent ? weapon.MaxAmmoInClip : 0;
                int maxTotal = weapon != null && weapon.IsPresent && weapon.MaxAmmo > 0
                    ? weapon.MaxAmmo
                    : WeaponAmmoSync.DefaultMaxTotalAmmo;

                WeaponAmmoSync.PrepareEquip(
                    item,
                    maxClip,
                    maxTotal,
                    _inventory,
                    ammoDef,
                    out int clip,
                    out int pedTotal,
                    out int pedReserve);

                if (weapon != null && weapon.IsPresent)
                {
                    weapon.Ammo = pedTotal;
                    weapon.AmmoInClip = clip;
                }

                _equippedAmmoDefName = ammoDefName;
                _lastSyncedPedReserve = pedReserve;
                _pendingEquipClip = clip;
                _pendingOverflowAmmo = Math.Max(0, item.Ammo - clip);
                _equipSyncArmed = false;
                if (_pendingOverflowAmmo > 0)
                {
                    _logger?.Warn(ComponentName, $"Bag full/overweight: kept {_pendingOverflowAmmo} overflow rounds on {def.Label}.");
                }
                ammoForProfile = pedTotal;
            }
            else
            {
                int ammo = Math.Max(0, item.Ammo);
                ped.Weapons.Give(weaponHash, ammo, false, true);
                ped.Weapons.Select(weaponHash, true);
                ResetLiveAmmoSyncState();
                ammoForProfile = ammo;
            }

            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile?.Weapons != null)
            {
                profile.Weapons.Clear();
                profile.Weapons.Add(new WeaponLoadoutEntry
                {
                    WeaponHash = def.WeaponHash,
                    Ammo = ammoForProfile,
                    TintIndex = 0,
                    Components = new List<uint>()
                });
            }

            SaveNow(outcome == WeaponToggleResult.Switched ? "switch-weapon" : "equip-weapon");
            string ammoDetail = !string.IsNullOrEmpty(ammoDefName) ? $"{item.Ammo} peluru" : string.Empty;
            NotifyItemToast(def, ItemToastKind.Equipped, "DILENGKAPI", ammoDetail);
            _logger?.Info(ComponentName, $"Equipped {def.Label} from slot {slot} (mag={item.Ammo}, reserve={_lastSyncedPedReserve}).");
            return true;
        }

        /// <summary>
        /// Syncs live ped weapon ammo onto <paramref name="item"/> before an external transfer
        /// moves it out of the player's inventory.
        /// </summary>
        internal void SnapshotLiveWeaponAmmo(InventoryItem item, ItemDef def)
        {
            if (item == null || def == null || !def.IsWeaponType)
            {
                return;
            }

            if (_equipped.HasEquippedWeapon && _equipped.EquippedWeaponHash == def.WeaponHash)
            {
                SyncEquippedAmmoToInventory();
            }
        }

        /// <summary>
        /// Unequips the active weapon from the player ped/profile if its tracked slot is no
        /// longer occupied by that weapon after an external transfer.
        /// </summary>
        internal void CompleteExternalRemoval(InventoryItem item, ItemDef def)
        {
            if (item == null || def == null)
            {
                return;
            }

            if (def.IsWeaponType && _equipped.HasEquippedWeapon)
            {
                InventoryItem equippedItem = _inventory.GetSlot(_equipped.EquippedSlot);
                bool stillMatches = equippedItem != null
                    && _catalog.TryGet(equippedItem.DefName, out ItemDef equippedDef)
                    && equippedDef.IsWeaponType
                    && equippedDef.WeaponHash == _equipped.EquippedWeaponHash
                    && string.Equals(equippedItem.Serial ?? string.Empty, _equipped.EquippedWeaponSerial ?? string.Empty, StringComparison.Ordinal);

                if (!stillMatches)
                {
                    ClearEquippedWeaponState();
                }
            }

            if (def.IsCashItem)
            {
                SyncCashMirror();
            }

            SaveNow("loot-transfer");
        }

        /// <summary>Minimum delay in ms between consecutive consumable uses.</summary>
        private const int ConsumableCooldownMs = 1000;

        private readonly ConsumableCooldown _consumableCooldown = new ConsumableCooldown(ConsumableCooldownMs);

        private bool ApplyConsumable(int slot, ItemDef def)
        {
            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists() || ped.IsDead || Game.Player.IsDead || ped.IsRagdoll)
            {
                return false;
            }

            if (_activeAction.IsActive)
            {
                return false;
            }

            long nowUtcTicks = DateTime.UtcNow.Ticks;
            if (!_consumableCooldown.TryBegin(nowUtcTicks))
            {
                _logger?.Info(ComponentName, $"Consumable use blocked by cooldown: {def.Name}.");
                return false;
            }

            ItemActionSpec spec = ItemActionSpec.ResolveConsumable(def);
            bool startedFromInventoryUi = _isOpen;
            if (startedFromInventoryUi)
            {
                Close();
            }

            long startMs = _nowMs > 0 ? _nowMs : 1;
            _activeAction.Begin(slot, def, spec, startMs, requireAttackRelease: startedFromInventoryUi);
            StartItemActionAnim(ped, spec);
            _logger?.Debug(ComponentName, $"Started consumable action '{def.Name}' ({spec.Category}, {spec.DurationMs} ms).");
            return true;
        }

        private void UpdateActiveConsumableAction(long nowMs)
        {
            if (!_activeAction.IsActive)
            {
                return;
            }

            Ped ped = Game.Player?.Character;
            bool pedExists = ped != null && ped.Exists();
            bool deadOrRagdoll = !pedExists || ped.IsDead || (Game.Player != null && Game.Player.IsDead) || ped.IsRagdoll;

            InventoryItem slotItem = _inventory.GetSlot(_activeAction.Slot);
            bool slotStillHasItem = slotItem != null &&
                                    slotItem.Amount > 0 &&
                                    string.Equals(slotItem.DefName, _activeAction.DefName, StringComparison.OrdinalIgnoreCase);

            bool attackingOrAiming =
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Attack) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Attack2) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Aim) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.MeleeAttackLight) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.MeleeAttackHeavy) ||
                (pedExists && (EvoVNatives.IsPedShooting(ped.Handle) || ped.IsPerformingMeleeAction));

            bool sprintingOrJumping =
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Sprint) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Jump);

            bool blocked = (_isBlocked != null && _isBlocked()) ||
                           (_isExternalHudBlocked != null && _isExternalHudBlocked()) ||
                           (_isExternalProgressActive != null && _isExternalProgressActive());

            ItemActionSpec spec = _activeAction.Spec;
            int slot = _activeAction.Slot;
            string defName = _activeAction.DefName;
            string label = _activeAction.Label;
            string iconName = _activeAction.IconName;
            string itemType = _activeAction.ItemType;

            ItemActionTickResult result = _activeAction.Tick(
                nowMs,
                slotStillHasItem,
                deadOrRagdoll,
                attackingOrAiming,
                sprintingOrJumping,
                blocked);

            if (result == ItemActionTickResult.Cancelled)
            {
                StopItemActionAnim(ped, spec);
                _toasts.Push(nowMs, defName, label, iconName, itemType, ItemToastKind.Cancelled, "DIBATALKAN");
                _logger?.Debug(ComponentName, $"Consumable action '{defName}' cancelled.");
                return;
            }

            if (result == ItemActionTickResult.Completed)
            {
                _activeAction.Cancel();
                StopItemActionAnim(ped, spec);
                CompleteConsumableAction(ped, slot, defName, nowMs);
                return;
            }

            if (result == ItemActionTickResult.InProgress)
            {
                MaintainItemActionAnim(ped, spec);
            }
        }

        private void CompleteConsumableAction(Ped ped, int slot, string defName, long nowMs)
        {
            if (ped == null || !ped.Exists() || ped.IsDead)
            {
                return;
            }

            InventoryItem item = _inventory.GetSlot(slot);
            if (item == null || item.Amount <= 0 ||
                !string.Equals(item.DefName, defName, StringComparison.OrdinalIgnoreCase) ||
                !_catalog.TryGet(defName, out ItemDef def))
            {
                return;
            }

            try
            {
                if (def.HealAmount > 0)
                {
                    ped.Health = Math.Min(ped.MaxHealth, ped.Health + def.HealAmount);
                }

                if (def.ArmorAmount > 0)
                {
                    int maxArmor = (Game.Player != null && Game.Player.MaxArmor > 0) ? Game.Player.MaxArmor : 100;
                    ped.Armor = Math.Min(maxArmor, ped.Armor + def.ArmorAmount);
                }

                CharacterProfile activeProfile = _survivalState?.ActiveProfile;
                if (activeProfile != null && (def.HungerAmount != 0 || def.ThirstAmount != 0 || def.EnergyAmount != 0))
                {
                    SurvivalNeedsEvaluator.ApplyConsumable(activeProfile, def.HungerAmount, def.ThirstAmount, def.EnergyAmount);
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"Consumable completion failed for {def.Name}.", ex);
                return;
            }

            _inventory.RemoveFromSlot(slot, 1);
            SaveNow("use-consumable");
            string effect = ItemActionSpec.FormatConsumableEffect(def);
            _toasts.Push(nowMs, def.Name, def.Label, def.IconName, def.Type, ItemToastKind.Used, "DIGUNAKAN", effect);
            _logger?.Info(ComponentName, $"Used {def.Label} (remaining: {Math.Max(0, _inventory.GetSlot(slot)?.Amount ?? 0)}).");
        }

        private void UpdateReloadHud(long nowMs)
        {
            Ped ped = Game.Player?.Character;
            if (!_equipped.HasEquippedWeapon || ped == null || !ped.Exists() || ped.IsDead || _activeAction.IsActive)
            {
                _reloadHudActive = false;
                _reloadWeaponDef = null;
                return;
            }

            bool isReloading = EvoVNatives.IsPedReloading(ped.Handle);
            if (isReloading)
            {
                if (!_reloadHudActive)
                {
                    _reloadHudActive = true;
                    _reloadStartedAtMs = nowMs;
                    InventoryItem eqItem = _inventory.GetSlot(_equipped.EquippedSlot);
                    _reloadWeaponDef = eqItem != null && _catalog.TryGet(eqItem.DefName, out ItemDef wDef) ? wDef : null;
                    _reloadDurationMs = ItemActionSpec.ResolveReloadDurationMs(_reloadWeaponDef);
                }
            }
            else if (_reloadHudActive)
            {
                _reloadHudActive = false;
                _reloadWeaponDef = null;
            }
        }

        private void DrawFeedbackHud(long nowMs)
        {
            bool suppressAll = (_isBlocked != null && _isBlocked()) ||
                               (_isExternalHudBlocked != null && _isExternalHudBlocked());
            bool suppressProgress = _isExternalProgressActive != null && _isExternalProgressActive();

            bool showProgress = false;
            string progressLabel = string.Empty;
            ItemDef progressDef = null;
            float progressVal = 0f;

            if (_activeAction.IsActive)
            {
                showProgress = true;
                progressLabel = _activeAction.Spec.ProgressLabel;
                _catalog.TryGet(_activeAction.DefName, out progressDef);
                progressVal = _activeAction.Progress;
            }
            else if (_reloadHudActive)
            {
                showProgress = true;
                string wLabel = _reloadWeaponDef != null && !string.IsNullOrWhiteSpace(_reloadWeaponDef.Label)
                    ? _reloadWeaponDef.Label
                    : "Weapon";
                progressLabel = $"Reloading {wLabel}...";
                progressDef = _reloadWeaponDef;
                long elapsed = nowMs >= _reloadStartedAtMs ? nowMs - _reloadStartedAtMs : 0L;
                progressVal = Math.Max(0f, Math.Min(1f, (float)elapsed / Math.Max(1L, _reloadDurationMs)));
            }

            _feedbackHud.Draw(
                nowMs,
                _inventory,
                _catalog,
                _equipped.EquippedSlot,
                _toasts,
                _hotbarPeek,
                showProgress,
                progressLabel,
                progressDef,
                progressVal,
                suppressAll,
                suppressProgress);
        }

        private bool EnsureAnimDictReady(string dict)
        {
            if (string.IsNullOrEmpty(dict))
            {
                return false;
            }

            if (!_animDictExists.TryGetValue(dict, out bool exists))
            {
                exists = EvoVNatives.DoesAnimDictExist(dict);
                _animDictExists[dict] = exists;
            }

            if (!exists)
            {
                return false;
            }

            if (!EvoVNatives.HasAnimDictLoaded(dict))
            {
                EvoVNatives.RequestAnimDict(dict);
                return EvoVNatives.HasAnimDictLoaded(dict);
            }

            return true;
        }

        private void StartItemActionAnim(Ped ped, ItemActionSpec spec)
        {
            if (ped == null || !ped.Exists() || !spec.HasScriptedAnimation)
            {
                return;
            }

            if (EnsureAnimDictReady(spec.AnimDict))
            {
                EvoVNatives.TaskPlayAnim(
                    ped.Handle,
                    spec.AnimDict,
                    spec.AnimClip,
                    8.0f,
                    -4.0f,
                    -1,
                    spec.AnimFlag);
            }
        }

        private void MaintainItemActionAnim(Ped ped, ItemActionSpec spec)
        {
            if (ped == null || !ped.Exists() || !spec.HasScriptedAnimation)
            {
                return;
            }

            if (!EnsureAnimDictReady(spec.AnimDict))
            {
                return;
            }

            if (!EvoVNatives.IsEntityPlayingAnim(ped.Handle, spec.AnimDict, spec.AnimClip, 3))
            {
                EvoVNatives.TaskPlayAnim(
                    ped.Handle,
                    spec.AnimDict,
                    spec.AnimClip,
                    8.0f,
                    -4.0f,
                    -1,
                    spec.AnimFlag);
            }
        }

        private static void StopItemActionAnim(Ped ped, ItemActionSpec spec)
        {
            if (ped == null || !ped.Exists() || !spec.HasScriptedAnimation)
            {
                return;
            }

            if (EvoVNatives.IsEntityPlayingAnim(ped.Handle, spec.AnimDict, spec.AnimClip, 3))
            {
                EvoVNatives.StopAnimTask(ped.Handle, spec.AnimDict, spec.AnimClip, -4.0f);
            }
        }
    }
}
