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
        public const int HotbarSize = 5;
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

        /// <summary>
        /// Explicit shortcut bindings for Hotbar 1-5 (each entry is a grid slot index or -1 if unbound).
        /// Rebinding or swapping hotbar entries never moves items inside the inventory grid.
        /// </summary>
        public int[] HotbarSlots { get; } = { -1, -1, -1, -1, -1 };

        /// <summary>
        /// True once hotbar bindings have been explicitly loaded from disk, seeded, or modified.
        /// </summary>
        public bool HasExplicitHotbar { get; set; }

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

            return SlotContainerOps.AddItemUnchecked(Items, EffectiveMaxSlots, def, amount, serial, ammo);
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

            return SlotContainerOps.TryAddToSlotUnchecked(Items, EffectiveMaxSlots, def, slot, amount, serial, ammo);
        }

        /// <summary>
        /// Removes up to <paramref name="amount"/> units from the given slot.
        /// Returns the number actually removed.
        /// </summary>
        public int RemoveFromSlot(int slot, int amount)
        {
            int removed = SlotContainerOps.RemoveFromSlot(Items, EffectiveMaxSlots, slot, amount, InfiniteMode);
            if (removed > 0 && GetSlot(slot) == null)
            {
                OnSlotCleared(slot);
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
            InventoryItem beforeFrom = GetSlot(from);
            InventoryItem beforeTo = GetSlot(to);
            bool moved = SlotContainerOps.MoveOrSwapSlot(Items, EffectiveMaxSlots, from, to, resolveDef, fallbackStackWithoutDef: true);
            if (moved)
            {
                UpdateHotbarBindingsAfterGridMove(from, to, beforeFrom, beforeTo);
            }

            return moved;
        }

        public int GetHotbarSlot(int hotbarIndex)
        {
            if (hotbarIndex < 0 || hotbarIndex >= HotbarSize)
            {
                return -1;
            }

            int slot = HotbarSlots[hotbarIndex];
            if (slot < 0 || GetSlot(slot) == null)
            {
                return -1;
            }

            return slot;
        }

        /// <summary>
        /// Binds <paramref name="hotbarIndex"/> (0..4) to <paramref name="gridSlot"/> without moving
        /// any item in the grid. If <paramref name="gridSlot"/> is already bound to another hotbar key,
        /// swaps the two hotbar bindings so a slot is never bound twice.
        /// </summary>
        public bool BindHotbarSlot(int hotbarIndex, int gridSlot)
        {
            if (hotbarIndex < 0 || hotbarIndex >= HotbarSize || GetSlot(gridSlot) == null)
            {
                return false;
            }

            HasExplicitHotbar = true;
            if (HotbarSlots[hotbarIndex] == gridSlot)
            {
                return false;
            }

            int existingIdx = -1;
            for (int i = 0; i < HotbarSize; i++)
            {
                if (HotbarSlots[i] == gridSlot)
                {
                    existingIdx = i;
                    break;
                }
            }

            int previousTarget = HotbarSlots[hotbarIndex];
            HotbarSlots[hotbarIndex] = gridSlot;
            if (existingIdx >= 0 && existingIdx != hotbarIndex)
            {
                HotbarSlots[existingIdx] = previousTarget;
            }

            return true;
        }

        /// <summary>Clears the shortcut binding on <paramref name="hotbarIndex"/> without modifying the grid.</summary>
        public bool UnbindHotbarSlot(int hotbarIndex)
        {
            if (hotbarIndex < 0 || hotbarIndex >= HotbarSize)
            {
                return false;
            }

            HasExplicitHotbar = true;
            if (HotbarSlots[hotbarIndex] < 0)
            {
                return false;
            }

            HotbarSlots[hotbarIndex] = -1;
            return true;
        }

        public void ClearHotbarBindings(bool markExplicit = false)
        {
            for (int i = 0; i < HotbarSize; i++)
            {
                HotbarSlots[i] = -1;
            }

            HasExplicitHotbar = markExplicit;
        }

        /// <summary>
        /// Seeds default hotbar bindings once from the first useable occupied slots when no
        /// explicit bindings exist yet (e.g. legacy saves or freshly populated Dev Mode).
        /// </summary>
        public void SeedDefaultHotbar(Func<string, ItemDef> resolveDef)
        {
            if (HasExplicitHotbar)
            {
                return;
            }

            ClearHotbarBindings(markExplicit: true);
            int bound = 0;
            int maxSlots = EffectiveMaxSlots;
            for (int slot = 0; slot < maxSlots && bound < HotbarSize; slot++)
            {
                InventoryItem item = GetSlot(slot);
                if (item == null || string.IsNullOrEmpty(item.DefName))
                {
                    continue;
                }

                ItemDef def = resolveDef?.Invoke(item.DefName);
                if (def != null && !def.Useable)
                {
                    continue;
                }

                HotbarSlots[bound++] = slot;
            }
        }

        public void PruneStaleHotbarBindings(Func<string, ItemDef> resolveDef = null)
        {
            for (int i = 0; i < HotbarSize; i++)
            {
                int slot = HotbarSlots[i];
                if (slot < 0)
                {
                    continue;
                }

                InventoryItem item = GetSlot(slot);
                if (item == null)
                {
                    HotbarSlots[i] = -1;
                    continue;
                }

                if (resolveDef != null)
                {
                    ItemDef def = resolveDef(item.DefName);
                    if (def == null || !def.Useable)
                    {
                        HotbarSlots[i] = -1;
                    }
                }
            }
        }

        private void OnSlotCleared(int slot)
        {
            for (int i = 0; i < HotbarSize; i++)
            {
                if (HotbarSlots[i] == slot)
                {
                    HotbarSlots[i] = -1;
                }
            }
        }

        private void UpdateHotbarBindingsAfterGridMove(int from, int to, InventoryItem beforeFrom, InventoryItem beforeTo)
        {
            InventoryItem afterFrom = GetSlot(from);
            InventoryItem afterTo = GetSlot(to);

            if (afterFrom == null && afterTo != null)
            {
                // Pure move or full stack merge into 'to'
                bool toAlreadyBound = false;
                for (int i = 0; i < HotbarSize; i++)
                {
                    if (HotbarSlots[i] == to)
                    {
                        toAlreadyBound = true;
                        break;
                    }
                }

                for (int i = 0; i < HotbarSize; i++)
                {
                    if (HotbarSlots[i] == from)
                    {
                        HotbarSlots[i] = toAlreadyBound ? -1 : to;
                        toAlreadyBound = true;
                    }
                }

                return;
            }

            // Detect true swap (items traded places) vs partial stack merge (same stack stayed at both slots)
            bool wasSwap = beforeTo != null && ReferenceEquals(afterTo, beforeFrom) && ReferenceEquals(afterFrom, beforeTo);
            if (wasSwap)
            {
                for (int i = 0; i < HotbarSize; i++)
                {
                    if (HotbarSlots[i] == from)
                    {
                        HotbarSlots[i] = to;
                    }
                    else if (HotbarSlots[i] == to)
                    {
                        HotbarSlots[i] = from;
                    }
                }
            }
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
        public int FirstFreeSlot() => SlotContainerOps.FirstFreeSlot(Items, EffectiveMaxSlots);

        public int FreeSlotCount() => SlotContainerOps.FreeSlotCount(Items, EffectiveMaxSlots);

        /// <summary>Gets the stack occupying <paramref name="slot"/>, or null.</summary>
        public InventoryItem GetSlot(int slot) => SlotContainerOps.GetSlot(Items, EffectiveMaxSlots, slot);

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
                PruneStaleHotbarBindings();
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
                PruneStaleHotbarBindings();
            }

            return removed >= int.MaxValue ? int.MaxValue : (int)removed;
        }

        private int ComputeSlotsNeeded(ItemDef def, int amount) =>
            SlotContainerOps.ComputeSlotsNeeded(Items, def, amount);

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
            ClearHotbarBindings(markExplicit: false);
            var defByName = new Dictionary<string, ItemDef>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ordered.Count; i++)
            {
                defByName[ordered[i].Name] = ordered[i];
            }
            SeedDefaultHotbar(name => defByName.TryGetValue(name, out ItemDef d) ? d : null);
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
