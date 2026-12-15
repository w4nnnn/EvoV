using System;
using System.Collections.Generic;
using EvoV.Inventory;

namespace EvoV.AI
{
    /// <summary>
    /// Pure, runtime-independent logic for phase-1 NPC looting: eligibility of a surrendered
    /// NPC as a search target, deterministic loot-table generation from the item catalog, and
    /// the player-inventory transfer math. Kept free of GTA runtime calls so the full decision
    /// surface is unit-testable; <see cref="NpcLootModule"/> owns the native plumbing.
    /// </summary>
    public static class NpcLootEvaluator
    {
        /// <summary>Player must be this close to a surrendered NPC to search it.</summary>
        public const float LootInteractRangeMeters = 1.5f;

        /// <summary>A surrendered NPC is pre-rolled for loot once inside this radius.</summary>
        public const float LootGenerateRadiusMeters = 15f;

        /// <summary>Latch applied to <c>RecentRobberyUntilMs</c> after a search window opens, in ms.</summary>
        public const long LootRobberyLatchMs = 3000;

        private const int MaxLootItemsDefault = 3;
        private const int MinLootAmount = 1;
        private const int MaxLootAmount = 2;

        /// <summary>
        /// True when <paramref name="state"/> is an alive, un-locked, not-carried surrendered
        /// civilian inside the interaction radius.
        /// </summary>
        public static bool IsLootCandidate(NpcTrackedState state, float distanceMeters, long nowMs)
        {
            if (state == null)
            {
                return false;
            }

            if (state.IsDeadOrInjured || state.IsCop || state.IsBeingCarried)
            {
                return false;
            }

            if (state.CurrentState != NpcBehaviorState.Surrendered)
            {
                return false;
            }

            return distanceMeters <= LootInteractRangeMeters;
        }

        /// <summary>
        /// True when an NPC's loot table should be pre-generated: alive surrendered civilian
        /// within the generate radius.
        /// </summary>
        public static bool ShouldPreGenerateLoot(NpcTrackedState state, float distanceMeters, long nowMs)
        {
            if (state == null || state.IsDeadOrInjured || state.IsCop || state.IsBeingCarried)
            {
                return false;
            }

            if (state.CurrentState != NpcBehaviorState.Surrendered)
            {
                return false;
            }

            return distanceMeters <= LootGenerateRadiusMeters;
        }

        /// <summary>
        /// Rolls a 1..maxItems loot table of distinct consumable/item stacks (no weapons or
        /// ammo for the MVP). Amount per stack is 1..2. Deterministic for a given
        /// <paramref name="rng"/> sequence.
        /// </summary>
        public static List<InventoryItem> GenerateLoot(
            IReadOnlyList<ItemDef> defs,
            Random rng,
            int maxItems = MaxLootItemsDefault)
        {
            var loot = new List<InventoryItem>();
            if (defs == null || rng == null || maxItems < 1)
            {
                return loot;
            }

            var pool = new List<ItemDef>();
            for (int i = 0; i < defs.Count; i++)
            {
                ItemDef def = defs[i];
                if (def == null || def.Unique)
                {
                    continue;
                }

                if (!IsLootableType(def.Type))
                {
                    continue;
                }

                pool.Add(def);
            }

            if (pool.Count == 0)
            {
                return loot;
            }

            int cap = Math.Min(maxItems, pool.Count);
            int count = rng.Next(1, cap + 1);

            // Partial Fisher-Yates over the pool so picks are distinct without mutating the caller.
            for (int picked = 0; picked < count; picked++)
            {
                int swapIndex = picked + rng.Next(pool.Count - picked);
                ItemDef tmp = pool[picked];
                pool[picked] = pool[swapIndex];
                pool[swapIndex] = tmp;

                loot.Add(new InventoryItem
                {
                    DefName = pool[picked].Name,
                    Amount = rng.Next(MinLootAmount, MaxLootAmount + 1)
                });
            }

            return loot;
        }

        /// <summary>
        /// Moves the whole stack at <paramref name="index"/> from the NPC loot table into the
        /// player's inventory. Returns false (and leaves both sides untouched) when the player
        /// inventory cannot fit it (slots or weight).
        /// </summary>
        public static bool TryTransfer(InventoryData inventory, List<InventoryItem> loot, int index, ItemDef def)
        {
            if (inventory == null || loot == null || def == null)
            {
                return false;
            }

            if (index < 0 || index >= loot.Count)
            {
                return false;
            }

            InventoryItem entry = loot[index];
            if (entry == null || entry.Amount <= 0 || string.IsNullOrEmpty(entry.DefName))
            {
                return false;
            }

            if (!inventory.CanAdd(def, entry.Amount))
            {
                return false;
            }

            if (!inventory.AddItem(def, entry.Amount))
            {
                return false;
            }

            loot.RemoveAt(index);
            return true;
        }

        /// <summary>
        /// Transfers as many loot stacks as fit, highest index first so removals stay valid.
        /// Returns the number of stacks moved.
        /// </summary>
        public static int TransferAll(
            InventoryData inventory,
            List<InventoryItem> loot,
            Func<string, ItemDef> resolveDef)
        {
            if (inventory == null || loot == null || resolveDef == null)
            {
                return 0;
            }

            int moved = 0;
            for (int i = loot.Count - 1; i >= 0; i--)
            {
                InventoryItem entry = loot[i];
                if (entry == null)
                {
                    continue;
                }

                ItemDef def = resolveDef(entry.DefName);
                if (TryTransfer(inventory, loot, i, def))
                {
                    moved++;
                }
            }

            return moved;
        }

        private static bool IsLootableType(string type)
        {
            if (string.IsNullOrEmpty(type))
            {
                return false;
            }

            return string.Equals(type, ItemDef.TypeItem, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(type, ItemDef.TypeConsumable, StringComparison.OrdinalIgnoreCase);
        }
    }
}
