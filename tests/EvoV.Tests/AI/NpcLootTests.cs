using System;
using System.Collections.Generic;
using System.Linq;
using EvoV.AI;
using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.AI
{
    [Collection("InventoryWeightResolver")]
    public class NpcLootTests : IDisposable
    {
        private readonly List<ItemDef> _defs = new List<ItemDef>
        {
            new ItemDef { Name = "water", Label = "Bottled Water", WeightGrams = 500f, Type = ItemDef.TypeConsumable, MaxStack = 0 },
            new ItemDef { Name = "sandwich", Label = "Sandwich", WeightGrams = 250f, Type = ItemDef.TypeConsumable, MaxStack = 10 },
            new ItemDef { Name = "lockpick", Label = "Lockpick", WeightGrams = 30f, Type = ItemDef.TypeItem },
            new ItemDef { Name = "radio", Label = "Handheld Radio", WeightGrams = 350f, Type = ItemDef.TypeItem },
            new ItemDef { Name = "pistol", Label = "Pistol", WeightGrams = 1100f, Type = ItemDef.TypeWeapon, Unique = true },
            new ItemDef { Name = "ammo_pistol", Label = "Pistol Ammo", WeightGrams = 8f, Type = ItemDef.TypeAmmo }
        };

        public NpcLootTests()
        {
            InventoryData.SetWeightResolver(name =>
            {
                if (string.Equals(name, "heavy", StringComparison.OrdinalIgnoreCase))
                {
                    // Leaves 100g of budget: lockpick (30g) fits, water (500g) does not.
                    return InventoryData.MaxWeightGrams - 100f;
                }

                for (int i = 0; i < _defs.Count; i++)
                {
                    if (string.Equals(_defs[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return _defs[i].WeightGrams;
                    }
                }

                return 0f;
            });
        }

        public void Dispose()
        {
            InventoryData.SetWeightResolver(null);
        }

        private ItemDef Resolve(string name) => _defs.First(d => d.Name == name);

        private static NpcTrackedState Surrendered(long lockedUntil = 0) => new NpcTrackedState
        {
            PedHandle = 123,
            CurrentState = NpcBehaviorState.Surrendered,
            SurrenderLockedUntilMs = lockedUntil
        };

        [Fact]
        public void IsLootCandidate_RequiresSurrenderedInRange()
        {
            var state = Surrendered();
            Assert.True(NpcLootEvaluator.IsLootCandidate(state, NpcLootEvaluator.LootInteractRangeMeters, 1000));
            Assert.False(NpcLootEvaluator.IsLootCandidate(state, NpcLootEvaluator.LootInteractRangeMeters + 0.01f, 1000));
        }

        [Fact]
        public void IsLootCandidate_RejectsCopDeadCarried()
        {
            long now = 1000;
            var cop = Surrendered();
            cop.IsCop = true;
            Assert.False(NpcLootEvaluator.IsLootCandidate(cop, 1f, now));

            var dead = Surrendered();
            dead.IsDeadOrInjured = true;
            Assert.False(NpcLootEvaluator.IsLootCandidate(dead, 1f, now));

            var carried = Surrendered();
            carried.IsBeingCarried = true;
            Assert.False(NpcLootEvaluator.IsLootCandidate(carried, 1f, now));

            var idle = new NpcTrackedState { CurrentState = NpcBehaviorState.Idle };
            Assert.False(NpcLootEvaluator.IsLootCandidate(idle, 1f, now));
        }

        [Fact]
        public void IsLootCandidate_IgnoresSurrenderLock()
        {
            long now = 1000;
            var locked = Surrendered(lockedUntil: now + 5000);
            Assert.True(NpcLootEvaluator.IsLootCandidate(locked, 1f, now));
        }

        [Fact]
        public void GenerateLoot_OnlyConsumableAndItemTypes()
        {
            var rng = new Random(1234);
            for (int run = 0; run < 50; run++)
            {
                List<InventoryItem> loot = NpcLootEvaluator.GenerateLoot(_defs, rng);
                Assert.InRange(loot.Count, 1, 3);
                foreach (InventoryItem entry in loot)
                {
                    ItemDef def = Resolve(entry.DefName);
                    Assert.True(def.Type == ItemDef.TypeConsumable || def.Type == ItemDef.TypeItem,
                        $"Unexpected type '{def.Type}' looted");
                    Assert.InRange(entry.Amount, 1, 2);
                }
            }
        }

        [Fact]
        public void GenerateLoot_PicksDistinctItems()
        {
            var rng = new Random(7);
            List<InventoryItem> loot = NpcLootEvaluator.GenerateLoot(_defs, rng);
            Assert.Equal(loot.Count, loot.Select(x => x.DefName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }

        [Fact]
        public void GenerateLoot_DeterministicForSameSeed()
        {
            var a = NpcLootEvaluator.GenerateLoot(_defs, new Random(99));
            var b = NpcLootEvaluator.GenerateLoot(_defs, new Random(99));
            Assert.Equal(a.Select(x => (x.DefName, x.Amount)), b.Select(x => (x.DefName, x.Amount)));
        }

        [Fact]
        public void GenerateLoot_EmptyWhenNoLootableDefs()
        {
            var onlyWeapons = new List<ItemDef>
            {
                new ItemDef { Name = "pistol", Type = ItemDef.TypeWeapon, Unique = true },
                new ItemDef { Name = "ammo", Type = ItemDef.TypeAmmo },
                new ItemDef { Name = ItemDef.NameCash, Type = ItemDef.TypeItem }
            };
            Assert.Empty(NpcLootEvaluator.GenerateLoot(onlyWeapons, new Random(1)));
        }

        [Fact]
        public void GenerateLoot_NeverRollsCashFromRandomPool()
        {
            var defsWithCash = new List<ItemDef>(_defs)
            {
                new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0 }
            };

            var rng = new Random(42);
            for (int run = 0; run < 100; run++)
            {
                List<InventoryItem> loot = NpcLootEvaluator.GenerateLoot(defsWithCash, rng);
                Assert.DoesNotContain(loot, x => ItemDef.IsCashName(x.DefName));
            }
        }

        [Fact]
        public void TryTransfer_MovesStackIntoInventory()
        {
            var inventory = new InventoryData();
            var loot = new List<InventoryItem> { new InventoryItem { DefName = "water", Amount = 2 } };

            Assert.True(NpcLootEvaluator.TryTransfer(inventory, loot, 0, Resolve("water")));
            Assert.Empty(loot);
            Assert.Equal(2, inventory.GetSlot(0)?.Amount);
        }

        [Fact]
        public void TryTransfer_RejectedWhenInventoryFull()
        {
            var inventory = new InventoryData();
            ItemDef heavy = new ItemDef { Name = "heavy", WeightGrams = InventoryData.MaxWeightGrams };
            inventory.AddItem(heavy, 1);

            var loot = new List<InventoryItem> { new InventoryItem { DefName = "water", Amount = 1 } };
            Assert.False(NpcLootEvaluator.TryTransfer(inventory, loot, 0, Resolve("water")));
            Assert.Single(loot); // untouched
        }

        [Fact]
        public void TryTransfer_RejectedForBadIndex()
        {
            var inventory = new InventoryData();
            var loot = new List<InventoryItem>();
            Assert.False(NpcLootEvaluator.TryTransfer(inventory, loot, 0, Resolve("water")));
        }

        [Fact]
        public void TransferAll_MovesWhatFitsAndReportsCount()
        {
            var inventory = new InventoryData();
            var loot = new List<InventoryItem>
            {
                new InventoryItem { DefName = "water", Amount = 1 },
                new InventoryItem { DefName = "sandwich", Amount = 2 },
                new InventoryItem { DefName = "lockpick", Amount = 1 }
            };

            int moved = NpcLootEvaluator.TransferAll(inventory, loot, Resolve);

            Assert.Equal(3, moved);
            Assert.Empty(loot);
        }

        [Fact]
        public void TransferAll_PartialWhenWeightExceeded()
        {
            var inventory = new InventoryData();
            // Fill up most of the weight budget.
            ItemDef heavy = new ItemDef { Name = "heavy", WeightGrams = InventoryData.MaxWeightGrams - 100f };
            inventory.AddItem(heavy, 1);

            var loot = new List<InventoryItem>
            {
                new InventoryItem { DefName = "water", Amount = 1 },   // 500g -> won't fit
                new InventoryItem { DefName = "lockpick", Amount = 1 } // 30g -> fits
            };

            Func<string, ItemDef> resolve = name =>
                name == "heavy" ? heavy : _defs.First(d => d.Name == name);

            int moved = NpcLootEvaluator.TransferAll(inventory, loot, resolve);

            Assert.Equal(1, moved);
            Assert.Single(loot);
            Assert.Equal("water", loot[0].DefName);
        }

        [Fact]
        public void TwoWayTransfer_MovesPlayerToNpcAndNpcToSpecificPlayerSlot()
        {
            var inventory = new InventoryData();
            inventory.TryAddToSlot(Resolve("pistol"), 4, 1, "ser-1", 12);
            var loot = new List<InventoryItem>
            {
                new InventoryItem { DefName = "water", Slot = 2, Amount = 1 }
            };

            // Player slot 4 -> NPC slot 10.
            Assert.True(NpcLootEvaluator.TryTransferPlayerSlotToNpc(inventory, loot, 4, 10, Resolve, out bool swappedOut));
            Assert.False(swappedOut);
            Assert.Null(inventory.GetSlot(4));
            InventoryItem movedToNpc = NpcLootEvaluator.GetLootAtSlot(loot, 10);
            Assert.NotNull(movedToNpc);
            Assert.Equal("pistol", movedToNpc.DefName);
            Assert.Equal(12, movedToNpc.Ammo);

            // NPC slot 2 -> Player slot 19.
            Assert.True(NpcLootEvaluator.TryTransferNpcSlotToPlayer(inventory, loot, 2, 19, Resolve, out bool swappedIn));
            Assert.False(swappedIn);
            Assert.Null(NpcLootEvaluator.GetLootAtSlot(loot, 2));
            Assert.Equal("water", inventory.GetSlot(19)?.DefName);
        }

        [Fact]
        public void TwoWayTransfer_SwapsOccupiedSlotsAndRespectsNpcWeightLimit()
        {
            var inventory = new InventoryData();
            inventory.TryAddToSlot(Resolve("lockpick"), 0, 1);
            var loot = new List<InventoryItem>
            {
                new InventoryItem { DefName = "radio", Slot = 1, Amount = 1 }
            };

            // Drag NPC slot 1 (radio) onto Player slot 0 (lockpick) -> swaps slots.
            Assert.True(NpcLootEvaluator.TryTransferNpcSlotToPlayer(inventory, loot, 1, 0, Resolve, out bool swapped));
            Assert.True(swapped);
            Assert.Equal("radio", inventory.GetSlot(0)?.DefName);
            Assert.Equal("lockpick", NpcLootEvaluator.GetLootAtSlot(loot, 1)?.DefName);

            // Reject Player -> NPC when exceeding NPC weight cap (15 kg).
            ItemDef superHeavy = new ItemDef { Name = "crate", WeightGrams = 16000f, Type = ItemDef.TypeItem };
            inventory.TryAddToSlot(superHeavy, 5, 1);
            Assert.False(NpcLootEvaluator.TryTransferPlayerSlotToNpc(
                inventory,
                loot,
                5,
                12,
                n => n == "crate" ? superHeavy : Resolve(n),
                out _));
            Assert.NotNull(inventory.GetSlot(5));
        }

        [Fact]
        public void MoveNpcSlot_RearrangesAndStacksInsideNpcGrid()
        {
            var loot = new List<InventoryItem>
            {
                new InventoryItem { DefName = "sandwich", Slot = 0, Amount = 2 },
                new InventoryItem { DefName = "sandwich", Slot = 5, Amount = 3 }
            };

            Assert.True(NpcLootEvaluator.MoveNpcSlot(loot, 0, 5, Resolve));
            Assert.Single(loot);
            Assert.Equal(5, NpcLootEvaluator.GetLootAtSlot(loot, 5)?.Amount);

            Assert.True(NpcLootEvaluator.MoveNpcSlot(loot, 5, 28, Resolve));
            Assert.Equal(5, NpcLootEvaluator.GetLootAtSlot(loot, 28)?.Amount);
        }
    }
}
