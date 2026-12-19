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

                if (!IsLootableType(def.Type) || ItemDef.IsCashName(def.Name))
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
                    Slot = picked,
                    Amount = rng.Next(MinLootAmount, MaxLootAmount + 1)
                });
            }

            return loot;
        }

        /// <summary>Default NPC loot capacity in grams (15.0 kg).</summary>
        public const float DefaultNpcMaxWeightGrams = 15000f;

        /// <summary>
        /// Ensures every item in <paramref name="loot"/> holds a unique valid grid slot
        /// within <c>0 .. InventoryData.MaxSlots - 1</c>.
        /// </summary>
        public static void EnsureDistinctSlots(List<InventoryItem> loot)
        {
            if (loot == null || loot.Count == 0)
            {
                return;
            }

            bool[] used = new bool[InventoryData.MaxSlots];
            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
                if (item == null)
                {
                    continue;
                }

                if (item.Slot >= 0 && item.Slot < InventoryData.MaxSlots && !used[item.Slot])
                {
                    used[item.Slot] = true;
                }
                else
                {
                    item.Slot = -1;
                }
            }

            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
                if (item == null || item.Slot >= 0)
                {
                    continue;
                }

                for (int s = 0; s < InventoryData.MaxSlots; s++)
                {
                    if (!used[s])
                    {
                        item.Slot = s;
                        used[s] = true;
                        break;
                    }
                }
            }
        }

        public static int IndexOfSlot(IReadOnlyList<InventoryItem> loot, int slot)
        {
            if (loot == null || slot < 0 || slot >= InventoryData.MaxSlots)
            {
                return -1;
            }

            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
                if (item != null && item.Slot == slot && !string.IsNullOrEmpty(item.DefName))
                {
                    return i;
                }
            }

            return -1;
        }

        public static InventoryItem GetLootAtSlot(IReadOnlyList<InventoryItem> loot, int slot)
        {
            int idx = IndexOfSlot(loot, slot);
            return idx >= 0 ? loot[idx] : null;
        }

        public static int FirstFreeLootSlot(IReadOnlyList<InventoryItem> loot)
        {
            for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
            {
                if (IndexOfSlot(loot, slot) < 0)
                {
                    return slot;
                }
            }

            return -1;
        }

        public static int GetTotalAmount(IReadOnlyList<InventoryItem> loot, string defName)
        {
            if (loot == null || string.IsNullOrWhiteSpace(defName))
            {
                return 0;
            }

            long total = 0;
            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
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

        public static float TotalWeightGrams(IReadOnlyList<InventoryItem> loot, Func<string, ItemDef> resolveDef)
        {
            if (loot == null || resolveDef == null)
            {
                return 0f;
            }

            float total = 0f;
            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
                if (item == null || string.IsNullOrEmpty(item.DefName))
                {
                    continue;
                }

                ItemDef def = resolveDef(item.DefName);
                if (def != null)
                {
                    total += def.WeightGrams * Math.Max(1, item.Amount);
                }
            }

            return total;
        }

        /// <summary>Moves or swaps items within the NPC's 30-slot grid.</summary>
        public static bool MoveNpcSlot(List<InventoryItem> loot, int fromSlot, int toSlot, Func<string, ItemDef> resolveDef = null)
        {
            if (loot == null || fromSlot < 0 || fromSlot >= InventoryData.MaxSlots ||
                toSlot < 0 || toSlot >= InventoryData.MaxSlots || fromSlot == toSlot)
            {
                return false;
            }

            EnsureDistinctSlots(loot);
            int fromIdx = IndexOfSlot(loot, fromSlot);
            if (fromIdx < 0)
            {
                return false;
            }

            InventoryItem source = loot[fromIdx];
            int toIdx = IndexOfSlot(loot, toSlot);
            if (toIdx < 0)
            {
                source.Slot = toSlot;
                return true;
            }

            InventoryItem target = loot[toIdx];
            ItemDef def = resolveDef?.Invoke(source.DefName);
            if (def != null && !def.Unique && (def.MaxStack == 0 || def.MaxStack > 1) &&
                string.Equals(source.DefName, target.DefName, StringComparison.OrdinalIgnoreCase))
            {
                int cap = def.MaxStack > 0 ? def.MaxStack : int.MaxValue;
                int space = cap - target.Amount;
                if (space > 0)
                {
                    int move = Math.Min(space, source.Amount);
                    target.Amount += move;
                    source.Amount -= move;
                    if (source.Amount <= 0)
                    {
                        loot.RemoveAt(fromIdx);
                    }

                    return true;
                }
            }

            source.Slot = toSlot;
            target.Slot = fromSlot;
            return true;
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

            if (!inventory.AddItem(def, entry.Amount, entry.Serial, entry.Ammo))
            {
                return false;
            }

            loot.RemoveAt(index);
            return true;
        }

        /// <summary>
        /// Transfers an item from NPC slot <paramref name="npcSlot"/> into player inventory
        /// (at <paramref name="targetPlayerSlot"/> when &gt;= 0, swapping if occupied by a
        /// different item, or auto-slotting when &lt; 0).
        /// </summary>
        public static bool TryTransferNpcSlotToPlayer(
            InventoryData playerInv,
            List<InventoryItem> loot,
            int npcSlot,
            int targetPlayerSlot,
            Func<string, ItemDef> resolveDef,
            out bool swapped,
            float npcMaxWeightGrams = DefaultNpcMaxWeightGrams)
        {
            swapped = false;
            if (playerInv == null || loot == null || resolveDef == null)
            {
                return false;
            }

            EnsureDistinctSlots(loot);
            int npcIdx = IndexOfSlot(loot, npcSlot);
            if (npcIdx < 0)
            {
                return false;
            }

            InventoryItem entry = loot[npcIdx];
            ItemDef entryDef = resolveDef(entry.DefName);
            if (entryDef == null)
            {
                return false;
            }

            if (targetPlayerSlot < 0)
            {
                return TryTransfer(playerInv, loot, npcIdx, entryDef);
            }

            if (targetPlayerSlot >= InventoryData.MaxSlots)
            {
                return false;
            }

            InventoryItem existingPlayer = playerInv.GetSlot(targetPlayerSlot);
            if (existingPlayer == null ||
                (!entryDef.Unique && string.Equals(existingPlayer.DefName, entry.DefName, StringComparison.OrdinalIgnoreCase)))
            {
                if (!playerInv.TryAddToSlot(entryDef, targetPlayerSlot, entry.Amount, entry.Serial, entry.Ammo))
                {
                    return false;
                }

                loot.RemoveAt(npcIdx);
                return true;
            }

            // Different item occupies targetPlayerSlot -> swap if both weight budgets allow.
            ItemDef playerDef = resolveDef(existingPlayer.DefName);
            if (playerDef == null)
            {
                return false;
            }

            float entryWeight = entryDef.WeightGrams * Math.Max(1, entry.Amount);
            float playerWeight = playerDef.WeightGrams * Math.Max(1, existingPlayer.Amount);

            float playerAfter = playerInv.TotalWeightGrams() - playerWeight + entryWeight;
            if (playerAfter > InventoryData.MaxWeightGrams + 0.0001f)
            {
                return false;
            }

            float npcAfter = TotalWeightGrams(loot, resolveDef) - entryWeight + playerWeight;
            if (npcAfter > npcMaxWeightGrams + 0.0001f)
            {
                return false;
            }

            InventoryItem removedPlayer = new InventoryItem
            {
                DefName = existingPlayer.DefName,
                Slot = npcSlot,
                Amount = existingPlayer.Amount,
                Serial = existingPlayer.Serial,
                Ammo = existingPlayer.Ammo
            };

            playerInv.RemoveFromSlot(targetPlayerSlot, existingPlayer.Amount);
            if (!playerInv.TryAddToSlot(entryDef, targetPlayerSlot, entry.Amount, entry.Serial, entry.Ammo))
            {
                // Rollback if unexpected.
                playerInv.TryAddToSlot(playerDef, targetPlayerSlot, removedPlayer.Amount, removedPlayer.Serial, removedPlayer.Ammo);
                return false;
            }

            loot[npcIdx] = removedPlayer;
            swapped = true;
            return true;
        }

        /// <summary>
        /// Transfers an item from player slot <paramref name="playerSlot"/> into NPC loot
        /// (at <paramref name="targetNpcSlot"/> when &gt;= 0, or first compatible/free slot when &lt; 0).
        /// </summary>
        public static bool TryTransferPlayerSlotToNpc(
            InventoryData playerInv,
            List<InventoryItem> loot,
            int playerSlot,
            int targetNpcSlot,
            Func<string, ItemDef> resolveDef,
            out bool swapped,
            float npcMaxWeightGrams = DefaultNpcMaxWeightGrams)
        {
            swapped = false;
            if (playerInv == null || loot == null || resolveDef == null)
            {
                return false;
            }

            InventoryItem playerItem = playerInv.GetSlot(playerSlot);
            if (playerItem == null || playerItem.Amount <= 0)
            {
                return false;
            }

            ItemDef playerDef = resolveDef(playerItem.DefName);
            if (playerDef == null)
            {
                return false;
            }

            EnsureDistinctSlots(loot);
            int dstSlot = targetNpcSlot;
            if (dstSlot < 0)
            {
                // Prefer stacking onto an existing NPC stack if stackable, otherwise first free slot.
                if (!playerDef.Unique)
                {
                    for (int i = 0; i < loot.Count; i++)
                    {
                        InventoryItem cand = loot[i];
                        if (cand != null &&
                            string.Equals(cand.DefName, playerItem.DefName, StringComparison.OrdinalIgnoreCase) &&
                            (playerDef.MaxStack == 0 || cand.Amount + playerItem.Amount <= playerDef.MaxStack))
                        {
                            dstSlot = cand.Slot;
                            break;
                        }
                    }
                }

                if (dstSlot < 0)
                {
                    dstSlot = FirstFreeLootSlot(loot);
                }
            }

            if (dstSlot < 0 || dstSlot >= InventoryData.MaxSlots)
            {
                return false;
            }

            int npcIdx = IndexOfSlot(loot, dstSlot);
            if (npcIdx < 0)
            {
                float npcAfter = TotalWeightGrams(loot, resolveDef) + playerDef.WeightGrams * playerItem.Amount;
                if (npcAfter > npcMaxWeightGrams + 0.0001f)
                {
                    return false;
                }

                InventoryItem moved = new InventoryItem
                {
                    DefName = playerItem.DefName,
                    Slot = dstSlot,
                    Amount = playerItem.Amount,
                    Serial = playerItem.Serial,
                    Ammo = playerItem.Ammo
                };
                playerInv.RemoveFromSlot(playerSlot, playerItem.Amount);
                loot.Add(moved);
                return true;
            }

            InventoryItem npcExisting = loot[npcIdx];
            if (!playerDef.Unique &&
                string.Equals(npcExisting.DefName, playerItem.DefName, StringComparison.OrdinalIgnoreCase) &&
                (playerDef.MaxStack == 0 || npcExisting.Amount + playerItem.Amount <= playerDef.MaxStack))
            {
                float npcAfter = TotalWeightGrams(loot, resolveDef) + playerDef.WeightGrams * playerItem.Amount;
                if (npcAfter > npcMaxWeightGrams + 0.0001f)
                {
                    return false;
                }

                npcExisting.Amount += playerItem.Amount;
                playerInv.RemoveFromSlot(playerSlot, playerItem.Amount);
                return true;
            }

            // Occupied by a different item -> swap via NPC->Player path.
            return TryTransferNpcSlotToPlayer(playerInv, loot, dstSlot, playerSlot, resolveDef, out swapped, npcMaxWeightGrams);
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
