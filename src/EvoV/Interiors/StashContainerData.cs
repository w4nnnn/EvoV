using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using EvoV.Inventory;

namespace EvoV.Interiors
{
    /// <summary>
    /// Persistent slot-indexed storage container for a safehouse/apartment stash.
    /// Separate from the player's carried inventory so stored items survive hospital respawns.
    /// </summary>
    [DataContract]
    public sealed class StashContainerData
    {
        public const int DefaultMaxSlots = 60;
        public const float DefaultMaxWeightKg = 200f;

        [DataMember]
        public string StashId { get; set; } = string.Empty;

        [DataMember]
        public int MaxSlots { get; set; } = DefaultMaxSlots;

        [DataMember]
        public float MaxWeightKg { get; set; } = DefaultMaxWeightKg;

        [DataMember]
        public List<InventoryItem> Items { get; set; } = new List<InventoryItem>();

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            MaxSlots = DefaultMaxSlots;
            MaxWeightKg = DefaultMaxWeightKg;
            Items = new List<InventoryItem>();
        }

        public float MaxWeightGrams => Math.Max(1f, MaxWeightKg) * 1000f;

        public float TotalWeightGrams(Func<string, float> weightResolver)
        {
            if (weightResolver == null || Items == null)
            {
                return 0f;
            }

            float total = 0f;
            for (int i = 0; i < Items.Count; i++)
            {
                InventoryItem item = Items[i];
                if (item == null || string.IsNullOrEmpty(item.DefName) || item.Amount <= 0)
                {
                    continue;
                }

                total += item.Amount * Math.Max(0f, weightResolver(item.DefName));
            }

            return total;
        }

        public InventoryItem GetSlot(int slot)
        {
            if (slot < 0 || slot >= MaxSlots || Items == null)
            {
                return null;
            }

            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i] != null && Items[i].Slot == slot)
                {
                    return Items[i];
                }
            }

            return null;
        }

        public int FreeSlotCount()
        {
            return Math.Max(0, MaxSlots - (Items?.Count ?? 0));
        }

        public int FirstFreeSlot()
        {
            var occupied = new HashSet<int>();
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i] != null)
                {
                    occupied.Add(Items[i].Slot);
                }
            }

            for (int s = 0; s < MaxSlots; s++)
            {
                if (!occupied.Contains(s))
                {
                    return s;
                }
            }

            return -1;
        }

        public bool CanAdd(ItemDef def, int amount, Func<string, float> weightResolver)
        {
            if (def == null || amount <= 0)
            {
                return false;
            }

            float weightAfter = TotalWeightGrams(weightResolver) + amount * def.WeightGrams;
            if (weightAfter > MaxWeightGrams + 0.0001f)
            {
                return false;
            }

            int slotsNeeded = ComputeSlotsNeeded(def, amount);
            return slotsNeeded >= 0 && slotsNeeded <= FreeSlotCount();
        }

        public bool AddItem(ItemDef def, int amount, Func<string, float> weightResolver, string serial = null, int ammo = 0)
        {
            if (def == null || amount <= 0 || !CanAdd(def, amount, weightResolver))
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

        public bool TryAddToSlot(ItemDef def, int slot, int amount, Func<string, float> weightResolver, string serial = null, int ammo = 0)
        {
            if (def == null || amount <= 0 || slot < 0 || slot >= MaxSlots)
            {
                return false;
            }

            float weightAfter = TotalWeightGrams(weightResolver) + amount * def.WeightGrams;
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
            }

            return removed;
        }

        public bool MoveOrSwapSlot(int fromSlot, int toSlot, Func<string, ItemDef> defResolver)
        {
            if (fromSlot == toSlot || fromSlot < 0 || fromSlot >= MaxSlots || toSlot < 0 || toSlot >= MaxSlots)
            {
                return false;
            }

            InventoryItem source = GetSlot(fromSlot);
            if (source == null)
            {
                return false;
            }

            InventoryItem target = GetSlot(toSlot);
            if (target == null)
            {
                source.Slot = toSlot;
                SortItems();
                return true;
            }

            ItemDef def = defResolver != null ? defResolver(source.DefName) : null;
            if (def != null && !def.Unique && string.Equals(source.DefName, target.DefName, StringComparison.OrdinalIgnoreCase))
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
                        Items.Remove(source);
                    }

                    SortItems();
                    return true;
                }
            }

            source.Slot = toSlot;
            target.Slot = fromSlot;
            SortItems();
            return true;
        }

        private int ComputeSlotsNeeded(ItemDef def, int amount)
        {
            if (def.Unique)
            {
                return amount;
            }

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
                    int space = Math.Max(0, cap - item.Amount);
                    remaining -= Math.Min(space, remaining);
                }
            }

            if (remaining <= 0)
            {
                return 0;
            }

            if (def.MaxStack <= 0)
            {
                return 1;
            }

            return (remaining + def.MaxStack - 1) / def.MaxStack;
        }

        private void SortItems()
        {
            Items.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        }
    }

    [DataContract]
    public sealed class ProfileStashesData
    {
        [DataMember]
        public List<StashContainerData> Stashes { get; set; } = new List<StashContainerData>();

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Stashes = new List<StashContainerData>();
        }

        public StashContainerData GetOrCreate(string stashId, int maxSlots = StashContainerData.DefaultMaxSlots, float maxWeightKg = StashContainerData.DefaultMaxWeightKg)
        {
            if (string.IsNullOrWhiteSpace(stashId))
            {
                return null;
            }

            for (int i = 0; i < Stashes.Count; i++)
            {
                if (Stashes[i] != null && string.Equals(Stashes[i].StashId, stashId, StringComparison.OrdinalIgnoreCase))
                {
                    Stashes[i].MaxSlots = Math.Max(Stashes[i].MaxSlots, maxSlots);
                    Stashes[i].MaxWeightKg = Math.Max(Stashes[i].MaxWeightKg, maxWeightKg);
                    return Stashes[i];
                }
            }

            var created = new StashContainerData
            {
                StashId = stashId,
                MaxSlots = maxSlots > 0 ? maxSlots : StashContainerData.DefaultMaxSlots,
                MaxWeightKg = maxWeightKg > 1f ? maxWeightKg : StashContainerData.DefaultMaxWeightKg
            };
            Stashes.Add(created);
            return created;
        }

        public bool RemoveStash(string stashId)
        {
            if (string.IsNullOrWhiteSpace(stashId))
            {
                return false;
            }

            for (int i = 0; i < Stashes.Count; i++)
            {
                if (Stashes[i] != null && string.Equals(Stashes[i].StashId, stashId, StringComparison.OrdinalIgnoreCase))
                {
                    Stashes.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Pure-C# atomic transfer operations between a player's <see cref="InventoryData"/> and
    /// a property <see cref="StashContainerData"/>.
    /// </summary>
    public static class StashTransferEngine
    {
        public static bool TransferPlayerToStash(
            InventoryData player,
            StashContainerData stash,
            int playerSlot,
            int targetStashSlot,
            Func<string, ItemDef> defResolver,
            int? amount = null)
        {
            if (player == null || stash == null || defResolver == null)
            {
                return false;
            }

            InventoryItem source = player.GetSlot(playerSlot);
            if (source == null || source.Amount <= 0)
            {
                return false;
            }

            ItemDef def = defResolver(source.DefName);
            if (def == null)
            {
                return false;
            }

            int moveAmount = amount.HasValue ? Math.Min(Math.Max(1, amount.Value), source.Amount) : source.Amount;
            Func<string, float> weightResolver = name => defResolver(name)?.WeightGrams ?? 0f;

            bool added = targetStashSlot >= 0
                ? stash.TryAddToSlot(def, targetStashSlot, moveAmount, weightResolver, source.Serial, source.Ammo)
                : stash.AddItem(def, moveAmount, weightResolver, source.Serial, source.Ammo);

            if (!added && targetStashSlot >= 0)
            {
                added = stash.AddItem(def, moveAmount, weightResolver, source.Serial, source.Ammo);
            }

            if (!added)
            {
                return false;
            }

            player.RemoveFromSlot(playerSlot, moveAmount);
            return true;
        }

        public static bool TransferStashToPlayer(
            StashContainerData stash,
            InventoryData player,
            int stashSlot,
            int targetPlayerSlot,
            Func<string, ItemDef> defResolver,
            int? amount = null)
        {
            if (stash == null || player == null || defResolver == null)
            {
                return false;
            }

            InventoryItem source = stash.GetSlot(stashSlot);
            if (source == null || source.Amount <= 0)
            {
                return false;
            }

            ItemDef def = defResolver(source.DefName);
            if (def == null)
            {
                return false;
            }

            int moveAmount = amount.HasValue ? Math.Min(Math.Max(1, amount.Value), source.Amount) : source.Amount;
            bool added = targetPlayerSlot >= 0
                ? player.TryAddToSlot(def, targetPlayerSlot, moveAmount, source.Serial, source.Ammo)
                : player.AddItem(def, moveAmount, source.Serial, source.Ammo);

            if (!added && targetPlayerSlot >= 0)
            {
                added = player.AddItem(def, moveAmount, source.Serial, source.Ammo);
            }

            if (!added)
            {
                return false;
            }

            stash.RemoveFromSlot(stashSlot, moveAmount);
            return true;
        }

        public static int TakeAllFromStash(
            StashContainerData stash,
            InventoryData player,
            Func<string, ItemDef> defResolver)
        {
            if (stash == null || player == null || defResolver == null)
            {
                return 0;
            }

            int movedCount = 0;
            var snapshot = new List<InventoryItem>(stash.Items);
            for (int i = 0; i < snapshot.Count; i++)
            {
                InventoryItem item = snapshot[i];
                if (item == null)
                {
                    continue;
                }

                if (TransferStashToPlayer(stash, player, item.Slot, -1, defResolver))
                {
                    movedCount++;
                }
            }

            return movedCount;
        }
    }
}
