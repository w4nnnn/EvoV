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
        public const int DevMaxSlots = 120;
        public const float MaxWeightKg = 45f;
        public const float MaxWeightGrams = MaxWeightKg * 1000f;

        /// <summary>
        /// When true (Dev Mode), ignores weight limits, expands slot capacity to <see cref="DevMaxSlots"/>,
        /// and prevents item removal/consumption from decrementing quantities.
        /// </summary>
        public bool InfiniteMode { get; set; }

        /// <summary>
        /// Active slot capacity: <see cref="DevMaxSlots"/> in Dev Infinite Mode, otherwise <see cref="MaxSlots"/>.
        /// </summary>
        public int EffectiveMaxSlots => InfiniteMode ? DevMaxSlots : MaxSlots;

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
            if (slotsNeeded < 0 || slotsNeeded > FreeSlotCount())
            {
                return false;
            }

            if (InfiniteMode)
            {
                return true;
            }

            float weightAfter = TotalWeightGrams() + amount * def.WeightGrams;
            return weightAfter <= MaxWeightGrams + 0.0001f;
        }

        /// <summary>
        /// Adds items following qb-inventory stacking: non-unique stacks top up existing
        /// stacks (first slot first) then open new slots; unique items always occupy a
        /// fresh slot. Returns true only when all units fit and were added; otherwise
        /// leaves the inventory unchanged and returns false.
        /// </summary>
        public bool AddItem(ItemDef def, int amount, string serial = null, int ammo = 0)
        {
            if (def == null || amount <= 0 || !CanAdd(def, amount))
            {
                return false;
            }

            if (def.Unique)
            {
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
            if (def.MaxStack == 0 || def.MaxStack > 1)
            {
                for (int i = 0; i < Items.Count && remaining > 0; i++)
                {
                    InventoryItem item = Items[i];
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
                int slot = FirstFreeSlot();
                if (slot < 0)
                {
                    return false;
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
            if (def == null || amount <= 0 || slot < 0 || slot >= EffectiveMaxSlots)
            {
                return false;
            }

            if (!InfiniteMode)
            {
                float weightAfter = TotalWeightGrams() + amount * def.WeightGrams;
                if (weightAfter > MaxWeightGrams + 0.0001f)
                {
                    return false;
                }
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

            long total = (long)existing.Amount + amount;
            if (total > int.MaxValue || (def.MaxStack > 0 && total > def.MaxStack))
            {
                return false;
            }

            existing.Amount = (int)total;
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
            if (InfiniteMode)
            {
                return removed;
            }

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
        /// When <paramref name="to"/> holds the same stackable item, merges as many units as fit
        /// into <paramref name="to"/> (removing <paramref name="from"/> if fully merged).
        /// Swaps with the target stack when occupied by a different item, a unique/non-stackable
        /// item, or a stack that is already full. Returns false when the source is empty or
        /// either slot is out of range.
        /// </summary>
        public bool MoveSlot(int from, int to, Func<string, ItemDef> resolveDef = null)
        {
            int maxSlots = EffectiveMaxSlots;
            if (from < 0 || from >= maxSlots || to < 0 || to >= maxSlots || from == to)
            {
                return false;
            }

            InventoryItem source = GetSlot(from);
            if (source == null)
            {
                return false;
            }

            InventoryItem target = GetSlot(to);
            if (target != null &&
                string.Equals(source.DefName, target.DefName, StringComparison.OrdinalIgnoreCase))
            {
                ItemDef def = resolveDef?.Invoke(source.DefName);
                bool canStack = def != null
                    ? (!def.Unique && (def.MaxStack == 0 || def.MaxStack > 1))
                    : (string.IsNullOrEmpty(source.Serial) && string.IsNullOrEmpty(target.Serial));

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
                            Items.Remove(source);
                        }

                        SortItems();
                        return true;
                    }
                }
            }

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

        public const string StarterWaterItemName = "water";
        public const string StarterFoodItemName = "burger";
        public const int StarterWaterAmount = 10;
        public const int StarterFoodAmount = 10;

        /// <summary>
        /// Grants the new-character survival starter pack (10x Bottled Water + 10x Burger)
        /// when the inventory is empty. Returns the number of item stacks added (0 if already populated).
        /// </summary>
        public int GrantNewCharacterStarterPack(Func<string, ItemDef> resolveDef)
        {
            if (resolveDef == null || Items.Count > 0)
            {
                return 0;
            }

            int added = 0;
            ItemDef waterDef = resolveDef(StarterWaterItemName);
            if (waterDef != null && AddItem(waterDef, StarterWaterAmount))
            {
                added++;
            }

            ItemDef foodDef = resolveDef(StarterFoodItemName);
            if (foodDef != null && AddItem(foodDef, StarterFoodAmount))
            {
                added++;
            }

            return added;
        }

        /// <summary>Index of the lowest free slot, or -1 when full.</summary>
        public int FirstFreeSlot()
        {
            int maxSlots = EffectiveMaxSlots;
            for (int slot = 0; slot < maxSlots; slot++)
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
            return EffectiveMaxSlots - Items.Count(item => item != null && !string.IsNullOrEmpty(item.DefName));
        }

        /// <summary>Gets the stack occupying <paramref name="slot"/>, or null.</summary>
        public InventoryItem GetSlot(int slot)
        {
            if (slot < 0 || slot >= EffectiveMaxSlots)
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

        /// <summary>
        /// Returns the total quantity across all occupied slots matching <paramref name="defName"/>
        /// (clamped to <see cref="int.MaxValue"/>).
        /// </summary>
        public int GetTotalAmount(string defName)
        {
            if (string.IsNullOrWhiteSpace(defName))
            {
                return 0;
            }

            long total = 0;
            for (int i = 0; i < Items.Count; i++)
            {
                InventoryItem item = Items[i];
                if (item == null || item.Amount <= 0 ||
                    !string.Equals(item.DefName, defName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                total += item.Amount;
                if (total >= int.MaxValue)
                {
                    return int.MaxValue;
                }
            }

            return (int)total;
        }

        /// <summary>
        /// Atomically removes <paramref name="amount"/> units across stacks matching
        /// <paramref name="defName"/> (highest slot first to keep primary low-slot stacks intact).
        /// Leaves the inventory untouched and returns false when the total available is insufficient.
        /// </summary>
        public bool TryRemoveAmount(string defName, int amount)
        {
            if (string.IsNullOrWhiteSpace(defName) || amount < 0)
            {
                return false;
            }

            if (amount == 0)
            {
                return true;
            }

            if (GetTotalAmount(defName) < amount)
            {
                return false;
            }

            if (InfiniteMode)
            {
                return true;
            }

            int remaining = amount;
            bool removedAnySlot = false;
            for (int i = Items.Count - 1; i >= 0 && remaining > 0; i--)
            {
                InventoryItem item = Items[i];
                if (item == null || item.Amount <= 0 ||
                    !string.Equals(item.DefName, defName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                int take = Math.Min(remaining, item.Amount);
                item.Amount -= take;
                remaining -= take;

                if (item.Amount <= 0)
                {
                    Items.RemoveAt(i);
                    removedAnySlot = true;
                }
            }

            if (removedAnySlot)
            {
                SortItems();
            }

            return true;
        }

        /// <summary>
        /// Removes every stack matching <paramref name="defName"/> and returns the total removed.
        /// </summary>
        public int RemoveAllByName(string defName)
        {
            if (string.IsNullOrWhiteSpace(defName))
            {
                return 0;
            }

            if (InfiniteMode)
            {
                return GetTotalAmount(defName);
            }

            long removed = 0;
            bool removedAny = false;
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                InventoryItem item = Items[i];
                if (item == null ||
                    !string.Equals(item.DefName, defName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (item.Amount > 0)
                {
                    removed += item.Amount;
                }

                Items.RemoveAt(i);
                removedAny = true;
            }

            if (removedAny)
            {
                SortItems();
            }

            return removed >= int.MaxValue ? int.MaxValue : (int)removed;
        }

        private int ComputeSlotsNeeded(ItemDef def, int amount)
        {
            if (def.Unique)
            {
                return amount;
            }

            if (def.MaxStack == 0)
            {
                long existingRoom = 0;
                for (int i = 0; i < Items.Count; i++)
                {
                    InventoryItem item = Items[i];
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

                return 1;
            }

            if (def.MaxStack == 1)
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

        /// <summary>
        /// Creates a deep copy of the current <see cref="Items"/> list (used to preserve the
        /// player's real inventory while Dev Mode infinite inventory is active).
        /// </summary>
        public List<InventoryItem> CloneItems()
        {
            var copy = new List<InventoryItem>(Items.Count);
            for (int i = 0; i < Items.Count; i++)
            {
                InventoryItem item = Items[i];
                if (item == null || string.IsNullOrEmpty(item.DefName))
                {
                    continue;
                }

                copy.Add(new InventoryItem
                {
                    DefName = item.DefName,
                    Slot = item.Slot,
                    Amount = item.Amount,
                    Serial = item.Serial ?? string.Empty,
                    Ammo = item.Ammo
                });
            }

            return copy;
        }

        /// <summary>
        /// Replaces this inventory with one stack of every definition in <paramref name="defs"/>
        /// in Dev Infinite Mode (weapons with generous magazine ammo, cash at $999,999,
        /// stackable items filled to their stack cap or <paramref name="defaultStackAmount"/>).
        /// </summary>
        public int PopulateAllCatalogItems(IEnumerable<ItemDef> defs, int defaultStackAmount = 999)
        {
            InfiniteMode = true;
            Items.Clear();

            if (defs == null)
            {
                return 0;
            }

            var ordered = defs
                .Where(d => d != null && !string.IsNullOrWhiteSpace(d.Name))
                .OrderBy(GetDevCatalogSortOrder)
                .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            int added = 0;
            int slot = 0;
            for (int i = 0; i < ordered.Count && slot < DevMaxSlots; i++)
            {
                ItemDef def = ordered[i];
                int amount;
                int ammo = 0;

                if (string.Equals(def.Name, ItemDef.NameCash, StringComparison.OrdinalIgnoreCase))
                {
                    amount = 999999;
                }
                else if (def.Unique)
                {
                    amount = 1;
                    if (def.IsWeaponType && !string.IsNullOrWhiteSpace(WeaponAmmoSync.ResolveAmmoDefName(def)))
                    {
                        ammo = 60;
                    }
                }
                else
                {
                    int target = defaultStackAmount > 0 ? defaultStackAmount : 999;
                    amount = def.MaxStack > 0 ? Math.Min(def.MaxStack, target) : target;
                    if (amount <= 0)
                    {
                        amount = 1;
                    }
                }

                Items.Add(new InventoryItem
                {
                    DefName = def.Name,
                    Slot = slot++,
                    Amount = amount,
                    Serial = def.Unique ? ("DEV-" + def.Name.ToUpperInvariant()) : string.Empty,
                    Ammo = ammo
                });
                added++;
            }

            SortItems();
            return added;
        }

        private static int GetDevCatalogSortOrder(ItemDef def)
        {
            if (string.Equals(def.Name, ItemDef.NameCash, StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (def.IsWeaponType)
            {
                return 1;
            }

            if (def.Name.StartsWith("ammo_", StringComparison.OrdinalIgnoreCase))
            {
                return 2;
            }

            if (def.IsConsumableType)
            {
                return 3;
            }

            return 4;
        }

        private void SortItems()
        {
            Items.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        }
    }
}
