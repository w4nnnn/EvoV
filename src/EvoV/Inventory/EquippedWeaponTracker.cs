namespace EvoV.Inventory
{
    public enum WeaponToggleResult
    {
        None = 0,
        Equipped = 1,
        Holstered = 2,
        Switched = 3
    }

    /// <summary>
    /// Tracks the single weapon slot currently drawn from the player's inventory.
    /// Pure C# so equip/holster/switch/move/drop rules are unit-testable without GTA runtime.
    /// </summary>
    public sealed class EquippedWeaponTracker
    {
        public int EquippedSlot { get; private set; } = -1;

        public uint EquippedWeaponHash { get; private set; }

        public string EquippedWeaponSerial { get; private set; } = string.Empty;

        public bool HasEquippedWeapon => EquippedSlot >= 0 && EquippedWeaponHash != 0;

        public bool IsSlotEquipped(int slot)
        {
            return HasEquippedWeapon && EquippedSlot == slot;
        }

        /// <summary>
        /// Toggles a weapon slot: equips when unarmed, holsters when toggling the same slot,
        /// or switches when toggling a different weapon slot.
        /// </summary>
        public WeaponToggleResult ResolveToggle(
            int slot,
            uint weaponHash,
            out int previousSlot,
            out uint previousWeaponHash,
            string weaponSerial = null)
        {
            previousSlot = -1;
            previousWeaponHash = 0;

            if (slot < 0 || weaponHash == 0)
            {
                return WeaponToggleResult.None;
            }

            if (HasEquippedWeapon && EquippedSlot == slot)
            {
                previousSlot = EquippedSlot;
                previousWeaponHash = EquippedWeaponHash;
                Clear();
                return WeaponToggleResult.Holstered;
            }

            if (HasEquippedWeapon)
            {
                previousSlot = EquippedSlot;
                previousWeaponHash = EquippedWeaponHash;
                EquippedSlot = slot;
                EquippedWeaponHash = weaponHash;
                EquippedWeaponSerial = weaponSerial ?? string.Empty;
                return WeaponToggleResult.Switched;
            }

            EquippedSlot = slot;
            EquippedWeaponHash = weaponHash;
            EquippedWeaponSerial = weaponSerial ?? string.Empty;
            return WeaponToggleResult.Equipped;
        }

        /// <summary>
        /// Keeps the equipped slot index aligned when inventory slots are moved or swapped.
        /// </summary>
        public void OnSlotMoved(int fromSlot, int toSlot)
        {
            if (!HasEquippedWeapon || fromSlot == toSlot)
            {
                return;
            }

            if (EquippedSlot == fromSlot)
            {
                EquippedSlot = toSlot;
            }
            else if (EquippedSlot == toSlot)
            {
                EquippedSlot = fromSlot;
            }
        }

        /// <summary>
        /// Clears equipped state if the given slot was removed (dropped or transferred out).
        /// Returns true when the removed slot was the currently equipped weapon.
        /// </summary>
        public bool OnSlotRemoved(int slot, out uint removedWeaponHash)
        {
            if (HasEquippedWeapon && EquippedSlot == slot)
            {
                removedWeaponHash = EquippedWeaponHash;
                Clear();
                return true;
            }

            removedWeaponHash = 0;
            return false;
        }

        public void Clear()
        {
            EquippedSlot = -1;
            EquippedWeaponHash = 0;
            EquippedWeaponSerial = string.Empty;
        }
    }
}
