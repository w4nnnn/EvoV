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
    public sealed partial class InventoryService
    {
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
    }
}
