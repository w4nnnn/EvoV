using System;
using System.Collections.Generic;
using System.Linq;

namespace EvoV.Inventory
{
    /// <summary>
    /// Slot-indexed sparse inventory state with qb-inventory weight and stacking rules:
    /// MaxSlots=30, MaxWeightKg=45, non-unique stacks fill the first existing stack slot
    /// before opening a new one, unique items (weapons) always take a fresh slot.
    /// </summary>
    public sealed class InventoryData
    {
        public const int MaxSlots = 30;
        public const float MaxWeightKg = 45f;
        public const float MaxWeightGrams = MaxWeightKg * 1000f;

        /// <summary>
        /// Sparse list of occupied slots; unlisted slots are free. Sorted by Slot on mutation.
        /// </summary>
        public List<InventoryItem> Items { get; set; } = new List<InventoryItem>();

        public float TotalWeightGrams()
        {
            float total = 0f;
            for (int i = 0; i < Items.Count; i++)
            {
                InventoryItem item = Items[i];
                if (item == null || string.IsNullOrEmpty(item.DefName))
                {
                    continue;
                }

                total += item.Amount * GetDefWeight(item.DefName);
            }

            return total;
        }

        /// <summary>
        /// Returns true when <paramref name="amount"/> units of <paramref name="def"/> fit
        /// within both slot capacity and weight budget.
        /// </summary>
        public bool CanAdd(ItemDef def, int amount)
        {
            if (def == null || amount <= 0)
            {
                return false;
            }

            int slotsNeeded = ComputeSlotsNeeded(def, amount);
            if (slotsNeeded <= 0 || slotsNeeded > FreeSlotCount())
            {
                return false;
            }

            float weightAfter = TotalWeightGrams() + amount * def.WeightGrams;
            return weightAfter <= MaxWeightGrams + 0.0001f;
        }

        /// <summary>
        /// Adds items following qb-inventory stacking: non-unique stacks top up existing
        /// stacks (first slot first) then open new slots; unique items always occupy a
        /// fresh slot. Returns true when at least one unit was added.
        /// </summary>
        public bool AddItem(ItemDef def, int amount, string serial = null, int ammo = 0)
        {
            if (def == null || amount <= 0)
            {
                return false;
            }

            if (def.Unique)
            {
                int uniqueFreeSlots = FreeSlotCount();
                if (uniqueFreeSlots < amount)
                {
                    return false;
                }

                float uniqueWeightAfter = TotalWeightGrams() + amount * def.WeightGrams;
                if (uniqueWeightAfter > MaxWeightGrams + 0.0001f)
                {
                    return false;
                }

                for (int i = 0; i < amount; i++)
                {
                    int slot = FirstFreeSlot();
                    if (slot < 0)
                    {
                        return false;
                    }

                    Items.Add(new InventoryItem
                    {
                        DefName = def.Name,
                        Slot = slot,
                        Amount = 1,
                        Serial = i == 0 ? (serial ?? Guid.NewGuid().ToString("N")) : Guid.NewGuid().ToString("N"),
                        Ammo = ammo
                    });
                }

                SortItems();
                return true;
            }

            // Non-unique: top up existing stacks (MaxStack 0 = unlimited).
            int remaining = amount;
            int freeSlots = FreeSlotCount();
            float weightAfter = TotalWeightGrams() + amount * def.WeightGrams;
            if (weightAfter > MaxWeightGrams + 0.0001f)
            {
                return false;
            }

            if (def.MaxStack > 1)
            {
                for (int i = 0; i < Items.Count && remaining > 0; i++)
                {
                    InventoryItem item = Items[i];
                    if (item == null || !string.Equals(item.DefName, def.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    int space = def.MaxStack - item.Amount;
                    if (space <= 0)
                    {
                        continue;
                    }

                    int move = Math.Min(space, remaining);
                    item.Amount += move;
                    remaining -= move;
                }
            }

            while (remaining > 0)
            {
                if (freeSlots <= 0)
                {
                    return remaining < amount;
                }

                int slot = FirstFreeSlot();
                if (slot < 0)
                {
                    return remaining < amount;
                }

                int stackSize = def.MaxStack > 0 ? Math.Min(def.MaxStack, remaining) : remaining;
                Items.Add(new InventoryItem
                {
                    DefName = def.Name,
                    Slot = slot,
                    Amount = stackSize,
                    Serial = string.Empty,
                    Ammo = 0
                });
                remaining -= stackSize;
                freeSlots--;
            }

            SortItems();
            return true;
        }

        /// <summary>
        /// Places or stacks <paramref name="amount"/> units directly at <paramref name="slot"/>.
        /// Returns false without mutating when the slot is incompatible or weight exceeds budget.
        /// </summary>
        public bool TryAddToSlot(ItemDef def, int slot, int amount, string serial = null, int ammo = 0)
        {
            if (def == null || amount <= 0 || slot < 0 || slot >= MaxSlots)
            {
                return false;
            }

            float weightAfter = TotalWeightGrams() + amount * def.WeightGrams;
            if (weightAfter > MaxWeightGrams + 0.0001f)
            {
                return false;
            }

            InventoryItem existing = GetSlot(slot);
            if (existing == null)
            {
                if (def.Unique && amount != 1)
                {
                    return false;
                }

                if (def.MaxStack > 0 && amount > def.MaxStack)
                {
                    return false;
                }

                Items.Add(new InventoryItem
                {
                    DefName = def.Name,
                    Slot = slot,
                    Amount = amount,
                    Serial = def.Unique ? (serial ?? Guid.NewGuid().ToString("N")) : string.Empty,
                    Ammo = def.IsWeaponType ? ammo : 0
                });
                SortItems();
                return true;
            }

            if (def.Unique || !string.Equals(existing.DefName, def.Name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (def.MaxStack > 0 && existing.Amount + amount > def.MaxStack)
            {
                return false;
            }

            existing.Amount += amount;
            return true;
        }

        /// <summary>
        /// Removes up to <paramref name="amount"/> units from the given slot.
        /// Returns the number actually removed.
        /// </summary>
        public int RemoveFromSlot(int slot, int amount)
        {
            if (amount <= 0)
            {
                return 0;
            }

            InventoryItem item = GetSlot(slot);
            if (item == null)
            {
                return 0;
            }

            int removed = Math.Min(amount, item.Amount);
            item.Amount -= removed;
            if (item.Amount <= 0)
            {
                Items.Remove(item);
                SortItems();
            }

            return removed;
        }

        /// <summary>
        /// Moves the stack at <paramref name="from"/> to <paramref name="to"/>.
        /// Swaps with the target stack when the target is occupied. Returns false when
        /// the source is empty or the target is out of range.
        /// </summary>
        public bool MoveSlot(int from, int to)
        {
            if (from < 0 || from >= MaxSlots || to < 0 || to >= MaxSlots || from == to)
            {
                return false;
            }

            InventoryItem source = GetSlot(from);
            if (source == null)
            {
                return false;
            }

            InventoryItem target = GetSlot(to);
            source.Slot = to;
            if (target != null)
            {
                target.Slot = from;
            }

            SortItems();
            return true;
        }

        /// <summary>
        /// Splits <paramref name="amount"/> units off the stack at <paramref name="from"/>
        /// into the first free slot. Returns false when there is nothing to split or no
        /// free slot for the remainder.
        /// </summary>
        public bool SplitStack(int from, int amount)
        {
            if (amount <= 0)
            {
                return false;
            }

            InventoryItem source = GetSlot(from);
            if (source == null || source.Amount <= amount)
            {
                return false;
            }

            int targetSlot = FirstFreeSlot();
            if (targetSlot < 0)
            {
                return false;
            }

            source.Amount -= amount;
            Items.Add(new InventoryItem
            {
                DefName = source.DefName,
                Slot = targetSlot,
                Amount = amount,
                Serial = string.Empty,
                Ammo = source.Ammo
            });

            SortItems();
            return true;
        }

        /// <summary>Index of the lowest free slot, or -1 when full.</summary>
        public int FirstFreeSlot()
        {
            for (int slot = 0; slot < MaxSlots; slot++)
            {
                if (GetSlot(slot) == null)
                {
                    return slot;
                }
            }

            return -1;
        }

        public int FreeSlotCount()
        {
            return MaxSlots - Items.Count(item => item != null && !string.IsNullOrEmpty(item.DefName));
        }

        /// <summary>Gets the stack occupying <paramref name="slot"/>, or null.</summary>
        public InventoryItem GetSlot(int slot)
        {
            if (slot < 0 || slot >= MaxSlots)
            {
                return null;
            }

            for (int i = 0; i < Items.Count; i++)
            {
                InventoryItem item = Items[i];
                if (item != null && item.Slot == slot && !string.IsNullOrEmpty(item.DefName))
                {
                    return item;
                }
            }

            return null;
        }

        private int ComputeSlotsNeeded(ItemDef def, int amount)
        {
            if (def.Unique)
            {
                return amount;
            }

            if (def.MaxStack <= 1)
            {
                // Each unit gets its own slot when stacking is disabled for the type.
                return amount;
            }

            int freeCapacity = 0;
            for (int i = 0; i < Items.Count; i++)
            {
                InventoryItem item = Items[i];
                if (item == null || !string.Equals(item.DefName, def.Name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                freeCapacity += Math.Max(0, def.MaxStack - item.Amount);
            }

            int remaining = Math.Max(0, amount - freeCapacity);
            int newSlots = (remaining + def.MaxStack - 1) / def.MaxStack;
            return newSlots;
        }

        private float GetDefWeight(string defName)
        {
            return ResolveWeight(defName);
        }

        /// <summary>
        /// Weight lookup hook. The catalog is injected via <see cref="SetWeightResolver"/>
        /// by the owning service; unit tests use inline defs.
        /// </summary>
        private static float ResolveWeight(string defName)
        {
            return _weightResolver != null ? _weightResolver(defName) : 0f;
        }

        private static Func<string, float> _weightResolver;

        /// <summary>
        /// Injects the catalog-backed weight resolver used by TotalWeightGrams/CanAdd.
        /// </summary>
        public static void SetWeightResolver(Func<string, float> resolver)
        {
            _weightResolver = resolver;
        }

        private void SortItems()
        {
            Items.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        }
    }
}
