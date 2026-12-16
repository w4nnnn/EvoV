using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using EvoV.Survival;
using EvoV.UI;
using GTA;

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

        private readonly InventoryStore _store;
        private readonly ItemDefCatalog _catalog;
        private readonly SurvivalStateService _survivalState;
        private readonly EvoVConfig _config;
        private readonly EvoVLogger _logger;
        private readonly InventoryUi _ui;

        private InventoryData _inventory = new InventoryData();
        private string _boundProfileId;
        private bool _isOpen;
        private bool _waitAcceptRelease;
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

        internal InventoryUi Ui => _ui;

        public void OnSandboxEnter()
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            _boundProfileId = profile?.Id ?? string.Empty;
            _inventory = _store.Load(_boundProfileId);
            _catalog.Load();
            _hasSaveBaseline = false;
            _logger?.Info(
                ComponentName,
                $"Inventory loaded for profile '{_boundProfileId}' ({_inventory.Items.Count} stacks, {_inventory.TotalWeightGrams() / 1000f:F2} kg).");
        }

        public void OnSandboxExit()
        {
            Close();
            SaveNow("exit-sandbox");
            _boundProfileId = null;
            _inventory = new InventoryData();
        }

        public void Update(long nowMs)
        {
            _nowMs = nowMs;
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

        /// <summary>
        /// Keeps Attack / Aim disabled for a bounded grace after the window closes, holding
        /// until the left button is released, so the closing click cannot fire the weapon.
        /// </summary>
        private bool SuppressCombatDuringGrace(long nowMs)
        {
            if (_combatSuppressUntilMs == 0)
            {
                return false;
            }

            bool leftHeld = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorAccept);
            if (!leftHeld && nowMs >= _combatSuppressUntilMs)
            {
                _combatSuppressUntilMs = 0;
                return false;
            }

            EvoVUiCanvas.SuppressCombatControls();
            return true;
        }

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

            _waitAcceptRelease = true;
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
        /// Uses (or equips) the stack in the given slot. Consumables apply a simple
        /// health/armor effect; weapons are equipped onto the ped and mirrored into the
        /// profile weapon loadout.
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
                bool equipped = EquipWeapon(item, def);
                if (equipped)
                {
                    SaveNow("use-weapon");
                }
                return equipped;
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

            _inventory.RemoveFromSlot(slot, item.Amount);
            UnequipIfDropped(item, def);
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

        private bool EquipWeapon(InventoryItem item, ItemDef def)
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

            // Give to ped with the stored ammo count, then mirror into the profile loadout
            // via the same sync path the survival service uses.
            ped.Weapons.Give(weaponHash, Math.Max(0, item.Ammo), false, true);

            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile?.Weapons != null)
            {
                profile.Weapons.RemoveAll(w => w.WeaponHash == def.WeaponHash);
                profile.Weapons.Add(new WeaponLoadoutEntry
                {
                    WeaponHash = def.WeaponHash,
                    Ammo = Math.Max(0, item.Ammo),
                    TintIndex = 0,
                    Components = new List<uint>()
                });
            }

            _logger?.Info(ComponentName, $"Equipped {def.Label} (ammo={item.Ammo}).");
            return true;
        }

        private void UnequipIfDropped(InventoryItem item, ItemDef def)
        {
            if (!def.IsWeaponType)
            {
                return;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return;
            }

            var weaponHash = (WeaponHash)def.WeaponHash;
            Weapon weapon = ped.Weapons[weaponHash];
            if (weapon != null && weapon.IsPresent)
            {
                // Preserve live rounds on the dropped stack so re-equipping restores them.
                item.Ammo = Math.Max(0, weapon.Ammo);
                ped.Weapons.Remove(weaponHash);
            }

            CharacterProfile profile = _survivalState.ActiveProfile;
            profile?.Weapons?.RemoveAll(w => w.WeaponHash == def.WeaponHash);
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

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return;
            }

            var weaponHash = (WeaponHash)def.WeaponHash;
            Weapon weapon = ped.Weapons[weaponHash];
            if (weapon != null && weapon.IsPresent)
            {
                item.Ammo = Math.Max(0, weapon.Ammo);
            }
        }

        /// <summary>
        /// Unequips a weapon from the player ped/profile if no copy of <paramref name="def"/>
        /// remains in the player's inventory after an external transfer.
        /// </summary>
        internal void CompleteExternalRemoval(InventoryItem item, ItemDef def)
        {
            if (item == null || def == null)
            {
                return;
            }

            if (def.IsWeaponType)
            {
                bool stillOwned = false;
                for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
                {
                    InventoryItem remaining = _inventory.GetSlot(slot);
                    if (remaining != null && string.Equals(remaining.DefName, def.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        stillOwned = true;
                        break;
                    }
                }

                if (!stillOwned)
                {
                    UnequipIfDropped(item, def);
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
