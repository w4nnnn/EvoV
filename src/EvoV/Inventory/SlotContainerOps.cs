using System;
using System.Collections.Generic;

namespace EvoV.Inventory
{
    /// <summary>
    /// Shared pure-C# slot, stacking, overflow, removal, and move/swap operations used by
    /// both <see cref="InventoryData"/> and <see cref="EvoV.Interiors.StashContainerData"/>.
    /// </summary>
    internal static class SlotContainerOps
    {
        public static InventoryItem GetSlot(List<InventoryItem> items, int maxSlots, int slot)
        {
            if (slot < 0 || slot >= maxSlots || items == null)
            {
                return null;
            }

            for (int i = 0; i < items.Count; i++)
            {
                InventoryItem item = items[i];
                if (item != null && item.Slot == slot && !string.IsNullOrEmpty(item.DefName))
                {
                    return item;
                }
            }

            return null;
        }

        public static int FreeSlotCount(List<InventoryItem> items, int maxSlots)
        {
            if (items == null)
            {
                return Math.Max(0, maxSlots);
            }

            int occupied = 0;
            for (int i = 0; i < items.Count; i++)
            {
                InventoryItem item = items[i];
                if (item != null && !string.IsNullOrEmpty(item.DefName))
                {
                    occupied++;
                }
            }

            return Math.Max(0, maxSlots - occupied);
        }

        public static int FirstFreeSlot(List<InventoryItem> items, int maxSlots)
        {
            var occupied = new HashSet<int>();
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    InventoryItem item = items[i];
                    if (item != null && !string.IsNullOrEmpty(item.DefName))
                    {
                        occupied.Add(item.Slot);
                    }
                }
            }

            for (int slot = 0; slot < maxSlots; slot++)
            {
                if (!occupied.Contains(slot))
                {
                    return slot;
                }
            }

            return -1;
        }

        public static int ComputeSlotsNeeded(List<InventoryItem> items, ItemDef def, int amount)
        {
            if (def.Unique || def.MaxStack == 1)
            {
                return amount;
            }

            if (def.MaxStack == 0)
            {
                long existingRoom = 0;
                if (items != null)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        InventoryItem item = items[i];
                        if (item == null || !string.Equals(item.DefName, def.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        existingRoom += Math.Max(0, int.MaxValue - item.Amount);
                        if (existingRoom >= amount)
                        {
                            return 0;
                        }
                    }
                }

                return 1;
            }

            long freeCapacity = 0;
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    InventoryItem item = items[i];
                    if (item == null || !string.Equals(item.DefName, def.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    freeCapacity += Math.Max(0, def.MaxStack - item.Amount);
                }
            }

            long remaining = Math.Max(0L, amount - freeCapacity);
            return (int)((remaining + def.MaxStack - 1) / def.MaxStack);
        }

        public static bool AddItemUnchecked(
            List<InventoryItem> items,
            int maxSlots,
            ItemDef def,
            int amount,
            string serial,
            int ammo)
        {
            if (def.Unique)
            {
                for (int i = 0; i < amount; i++)
                {
                    int slot = FirstFreeSlot(items, maxSlots);
                    if (slot < 0)
                    {
                        return false;
                    }

                    items.Add(new InventoryItem
                    {
                        DefName = def.Name,
                        Slot = slot,
                        Amount = 1,
                        Serial = i == 0 ? (serial ?? Guid.NewGuid().ToString("N")) : Guid.NewGuid().ToString("N"),
                        Ammo = ammo
                    });
                }

                SortItems(items);
                return true;
            }

            int remaining = amount;
            if (def.MaxStack == 0 || def.MaxStack > 1)
            {
                for (int i = 0; i < items.Count && remaining > 0; i++)
                {
                    InventoryItem item = items[i];
                    if (item == null || !string.Equals(item.DefName, def.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    int cap = def.MaxStack > 0 ? def.MaxStack : int.MaxValue;
                    int space = cap - item.Amount;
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
                int slot = FirstFreeSlot(items, maxSlots);
                if (slot < 0)
                {
                    return false;
                }

                int stackSize = def.MaxStack > 0 ? Math.Min(def.MaxStack, remaining) : remaining;
                items.Add(new InventoryItem
                {
                    DefName = def.Name,
                    Slot = slot,
                    Amount = stackSize,
                    Serial = string.Empty,
                    Ammo = 0
                });
                remaining -= stackSize;
            }

            SortItems(items);
            return true;
        }

        public static bool TryAddToSlotUnchecked(
            List<InventoryItem> items,
            int maxSlots,
            ItemDef def,
            int slot,
            int amount,
            string serial,
            int ammo)
        {
            InventoryItem existing = GetSlot(items, maxSlots, slot);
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

                items.Add(new InventoryItem
                {
                    DefName = def.Name,
                    Slot = slot,
                    Amount = amount,
                    Serial = def.Unique ? (serial ?? Guid.NewGuid().ToString("N")) : string.Empty,
                    Ammo = def.IsWeaponType ? ammo : 0
                });
                SortItems(items);
                return true;
            }

            if (def.Unique || !string.Equals(existing.DefName, def.Name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            long total = (long)existing.Amount + amount;
            if (total > int.MaxValue || (def.MaxStack > 0 && total > def.MaxStack))
            {
                return false;
            }

            existing.Amount = (int)total;
            return true;
        }

        public static int RemoveFromSlot(
            List<InventoryItem> items,
            int maxSlots,
            int slot,
            int amount,
            bool infiniteMode)
        {
            if (amount <= 0)
            {
                return 0;
            }

            InventoryItem item = GetSlot(items, maxSlots, slot);
            if (item == null)
            {
                return 0;
            }

            int removed = Math.Min(amount, item.Amount);
            if (infiniteMode)
            {
                return removed;
            }

            item.Amount -= removed;
            if (item.Amount <= 0)
            {
                items.Remove(item);
                SortItems(items);
            }

            return removed;
        }

        public static bool MoveOrSwapSlot(
            List<InventoryItem> items,
            int maxSlots,
            int from,
            int to,
            Func<string, ItemDef> resolveDef,
            bool fallbackStackWithoutDef)
        {
            if (from < 0 || from >= maxSlots || to < 0 || to >= maxSlots || from == to)
            {
                return false;
            }

            InventoryItem source = GetSlot(items, maxSlots, from);
            if (source == null)
            {
                return false;
            }

            InventoryItem target = GetSlot(items, maxSlots, to);
            if (target != null &&
                string.Equals(source.DefName, target.DefName, StringComparison.OrdinalIgnoreCase))
            {
                ItemDef def = resolveDef?.Invoke(source.DefName);
                bool canStack = def != null
                    ? (!def.Unique && (def.MaxStack == 0 || def.MaxStack > 1))
                    : (fallbackStackWithoutDef && string.IsNullOrEmpty(source.Serial) && string.IsNullOrEmpty(target.Serial));

                if (canStack)
                {
                    int cap = (def != null && def.MaxStack > 0) ? def.MaxStack : int.MaxValue;
                    int space = cap - target.Amount;
                    if (space > 0)
                    {
                        int move = Math.Min(space, source.Amount);
                        target.Amount += move;
                        source.Amount -= move;
                        if (source.Amount <= 0)
                        {
                            items.Remove(source);
                        }

                        SortItems(items);
                        return true;
                    }
                }
            }

            source.Slot = to;
            if (target != null)
            {
                target.Slot = from;
            }

            SortItems(items);
            return true;
        }

        public static void SortItems(List<InventoryItem> items)
        {
            items?.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        }
    }
}
