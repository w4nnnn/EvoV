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
        private readonly EvoVConfig _config;
        private readonly EvoVLogger _logger;
        private readonly InventoryUi _ui;
        private readonly EquippedWeaponTracker _equipped = new EquippedWeaponTracker();

        private InventoryData _inventory = new InventoryData();
        private string _boundProfileId;
        private bool _isOpen;
        private bool _hasSaveBaseline;
        private long _lastSaveMs;
        private long _combatSuppressUntilMs;
        private long _nowMs;

        public InventoryService(
            InventoryStore store,
            ItemDefCatalog catalog,
            SurvivalStateService survivalState,
            EvoVConfig config,
            EvoVLogger logger = null,
            Func<bool> isBlocked = null)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _logger = logger;
            _ui = new InventoryUi(this, catalog, logger, isBlocked);
            InventoryData.SetWeightResolver(name =>
                catalog.TryGet(name, out ItemDef def) ? def.WeightGrams : 0f);
        }

        public string Name => ComponentName;

        public int IntervalMs => PollIntervalMs;

        public InventoryData Inventory => _inventory;

        public bool IsOpen => _isOpen;

        public int EquippedWeaponSlot => _equipped.EquippedSlot;

        public bool IsSlotEquipped(int slot) => _equipped.IsSlotEquipped(slot);

        internal InventoryUi Ui => _ui;

        public void ClearEquippedWeaponState()
        {
            _equipped.Clear();
            StripPedWeaponsAndClearProfile();
        }

        public void OnSandboxEnter()
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            _boundProfileId = profile?.Id ?? string.Empty;
            _inventory = _store.Load(_boundProfileId);
            _catalog.Load();
            _equipped.Clear();
            StripPedWeaponsAndClearProfile();
            _hasSaveBaseline = false;
            _logger?.Info(
                ComponentName,
                $"Inventory loaded for profile '{_boundProfileId}' ({_inventory.Items.Count} stacks, {_inventory.TotalWeightGrams() / 1000f:F2} kg).");
        }

        public void OnSandboxExit()
        {
            Close();
            SyncEquippedAmmoToInventory();
            _equipped.Clear();
            SaveNow("exit-sandbox");
            _boundProfileId = null;
            _inventory = new InventoryData();
        }

        public void Update(long nowMs)
        {
            _nowMs = nowMs;
            SuppressNativeWeaponWheelThisFrame();
            SyncEquippedStateTick();

            if (_isOpen)
            {
                _ui.UpdateAndDraw();
                if (!_isOpen)
                {
                    // UI closed itself this frame; persist the resulting state.
                    SaveNow("ui-close");
                }
                return;
            }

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

            return false;
        }

        /// <summary>
        /// Drops (removes) the whole stack in the given slot. Phase 2 scope: remove and
        /// log; no world pickup entity is spawned.
        /// </summary>
        public bool DropSlot(int slot)
        {
            InventoryItem item = _inventory.GetSlot(slot);
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                return false;
            }

            if (_equipped.IsSlotEquipped(slot))
            {
                SyncEquippedAmmoToInventory();
            }

            _inventory.RemoveFromSlot(slot, item.Amount);
            if (_equipped.OnSlotRemoved(slot, out _))
            {
                StripPedWeaponsAndClearProfile();
            }

            SaveNow("drop-slot");
            _logger?.Info(ComponentName, $"Dropped {item.Amount}x {def.Label} from slot {slot}.");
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
            bool moved = _inventory.MoveSlot(from, to);
            if (moved)
            {
                _equipped.OnSlotMoved(from, to);
                SaveNow("move-slot");
            }
            return moved;
        }

        public bool AddItem(string defName, int amount = 1)
        {
            if (!_catalog.TryGet(defName, out ItemDef def))
            {
                return false;
            }

            return _inventory.AddItem(def, amount);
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
            for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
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
            if (string.IsNullOrWhiteSpace(_boundProfileId))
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

        private void SyncEquippedStateTick()
        {
            if (!_equipped.HasEquippedWeapon)
            {
                return;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists() || ped.IsDead)
            {
                _equipped.Clear();
                return;
            }

            SyncEquippedAmmoToInventory();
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

            SyncWeaponAmmoToItem(_equipped.EquippedWeaponHash, item);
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

            WeaponToggleResult outcome = _equipped.ResolveToggle(slot, def.WeaponHash, out int prevSlot, out uint prevHash);
            if (outcome == WeaponToggleResult.None)
            {
                return false;
            }

            if (outcome == WeaponToggleResult.Holstered)
            {
                SyncWeaponAmmoToItem(prevHash, item);
                StripPedWeaponsAndClearProfile();
                SaveNow("holster-weapon");
                _logger?.Info(ComponentName, $"Holstered {def.Label} from slot {slot} (ammo={item.Ammo}).");
                return true;
            }

            if (outcome == WeaponToggleResult.Switched && prevSlot >= 0)
            {
                InventoryItem prevItem = _inventory.GetSlot(prevSlot);
                SyncWeaponAmmoToItem(prevHash, prevItem);
            }

            ped.Weapons.RemoveAll();
            int ammo = Math.Max(0, item.Ammo);
            ped.Weapons.Give(weaponHash, ammo, false, true);
            ped.Weapons.Select(weaponHash, true);

            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile?.Weapons != null)
            {
                profile.Weapons.Clear();
                profile.Weapons.Add(new WeaponLoadoutEntry
                {
                    WeaponHash = def.WeaponHash,
                    Ammo = ammo,
                    TintIndex = 0,
                    Components = new List<uint>()
                });
            }

            SaveNow(outcome == WeaponToggleResult.Switched ? "switch-weapon" : "equip-weapon");
            _logger?.Info(ComponentName, $"Equipped {def.Label} from slot {slot} (ammo={ammo}).");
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

            SyncWeaponAmmoToItem(def.WeaponHash, item);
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
                    && equippedDef.WeaponHash == _equipped.EquippedWeaponHash;

                if (!stillMatches)
                {
                    ClearEquippedWeaponState();
                }
            }

            SaveNow("loot-transfer");
        }

        /// <summary>Minimum delay in ms between consecutive consumable uses.</summary>
        private const int ConsumableCooldownMs = 1000;

        private readonly ConsumableCooldown _consumableCooldown = new ConsumableCooldown(ConsumableCooldownMs);

        private bool ApplyConsumable(int slot, ItemDef def)
        {
            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return false;
            }

            long nowUtcTicks = DateTime.UtcNow.Ticks;
            if (!_consumableCooldown.TryBegin(nowUtcTicks))
            {
                _logger?.Info(ComponentName, $"Consumable use blocked by cooldown: {def.Name}.");
                return false;
            }

            try
            {
                if (def.HealAmount > 0)
                {
                    ped.Health = Math.Min(ped.MaxHealth, ped.Health + def.HealAmount);
                }

                if (def.ArmorAmount > 0)
                {
                    int maxArmor = Game.Player != null ? Game.Player.MaxArmor : 100;
                    ped.Armor = Math.Min(maxArmor, ped.Armor + def.ArmorAmount);
                }

                if (def.HealAmount <= 0 && def.ArmorAmount <= 0)
                {
                    _logger?.Warn(ComponentName, $"Consumable {def.Name} has no effect (HealAmount/ArmorAmount both 0).");
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"Consumable use failed for {def.Name}.", ex);
                return false;
            }

            _inventory.RemoveFromSlot(slot, 1);
            SaveNow("use-consumable");
            _logger?.Info(ComponentName, $"Used {def.Label} (1 remaining: {Math.Max(0, _inventory.GetSlot(slot)?.Amount ?? 0)}).");
            return true;
        }
    }
}
