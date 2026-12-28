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

        public InventoryItem GetSlot(int slot) => SlotContainerOps.GetSlot(Items, MaxSlots, slot);

        public int FreeSlotCount() => SlotContainerOps.FreeSlotCount(Items, MaxSlots);

        public int FirstFreeSlot() => SlotContainerOps.FirstFreeSlot(Items, MaxSlots);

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

            int slotsNeeded = SlotContainerOps.ComputeSlotsNeeded(Items, def, amount);
            return slotsNeeded >= 0 && slotsNeeded <= FreeSlotCount();
        }

        public bool AddItem(ItemDef def, int amount, Func<string, float> weightResolver, string serial = null, int ammo = 0)
        {
            if (def == null || amount <= 0 || !CanAdd(def, amount, weightResolver))
            {
                return false;
            }

            return SlotContainerOps.AddItemUnchecked(Items, MaxSlots, def, amount, serial, ammo);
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

            return SlotContainerOps.TryAddToSlotUnchecked(Items, MaxSlots, def, slot, amount, serial, ammo);
        }

        public int RemoveFromSlot(int slot, int amount) =>
            SlotContainerOps.RemoveFromSlot(Items, MaxSlots, slot, amount, infiniteMode: false);

        public bool MoveOrSwapSlot(int fromSlot, int toSlot, Func<string, ItemDef> defResolver) =>
            SlotContainerOps.MoveOrSwapSlot(Items, MaxSlots, fromSlot, toSlot, defResolver, fallbackStackWithoutDef: false);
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
            if (player == null || stash == null || defResolver == null || player.InfiniteMode)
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
            if (stash == null || player == null || defResolver == null || player.InfiniteMode)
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
            if (stash == null || player == null || defResolver == null || player.InfiniteMode)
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
