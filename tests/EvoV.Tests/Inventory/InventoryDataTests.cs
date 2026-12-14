using System;
using System.Collections.Generic;
using System.Linq;
using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.Inventory
{
    public class InventoryDataTests : IDisposable
    {
        private readonly List<ItemDef> _defs = new List<ItemDef>
        {
            new ItemDef { Name = "water", Label = "Water", WeightGrams = 500f, Type = ItemDef.TypeConsumable, MaxStack = 0, Unique = false, Useable = true },
            new ItemDef { Name = "sandwich", Label = "Sandwich", WeightGrams = 250f, Type = ItemDef.TypeConsumable, MaxStack = 10, Unique = false, Useable = true },
            new ItemDef { Name = "pistol", Label = "Pistol", WeightGrams = 1100f, Type = ItemDef.TypeWeapon, MaxStack = 1, Unique = true, Useable = true },
            new ItemDef { Name = "ammo_pistol", Label = "Pistol Ammo", WeightGrams = 8f, Type = ItemDef.TypeAmmo, MaxStack = 0, Unique = false, Useable = false },
            new ItemDef { Name = "heavy", Label = "Heavy Crate", WeightGrams = InventoryData.MaxWeightGrams, Type = ItemDef.TypeItem, MaxStack = 0, Unique = false, Useable = false }
        };

        public InventoryDataTests()
        {
            InventoryData.SetWeightResolver(name =>
            {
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

        [Fact]
        public void TotalWeightGrams_SumsAmountTimesDefWeight()
        {
            var inv = new InventoryData();
            var water = _defs[0];
            inv.AddItem(water, 3);

            Assert.Equal(1500f, inv.TotalWeightGrams(), 3);
        }

        [Fact]
        public void AddItem_NonUniqueStacksIntoExistingSlotFirst()
        {
            var inv = new InventoryData();
            var sandwich = _defs[1];

            Assert.True(inv.AddItem(sandwich, 5));
            Assert.True(inv.AddItem(sandwich, 3));

            Assert.Equal(1, inv.Items.Count);
            Assert.Equal(5 + 3, inv.Items[0].Amount);
            Assert.Equal(0, inv.Items[0].Slot);
        }

        [Fact]
        public void AddItem_NonUniqueSpillsIntoNewSlotWhenMaxStackReached()
        {
            var inv = new InventoryData();
            var sandwich = _defs[1]; // MaxStack = 10

            Assert.True(inv.AddItem(sandwich, 12));

            Assert.Equal(2, inv.Items.Count);
            Assert.Equal(10, inv.Items[0].Amount);
            Assert.Equal(2, inv.Items[1].Amount);
            Assert.Single(inv.Items, x => x.Amount == 2);
        }

        [Fact]
        public void AddItem_UniqueAlwaysTakesNewSlotWithSerial()
        {
            var inv = new InventoryData();
            var pistol = _defs[2];

            Assert.True(inv.AddItem(pistol, 1, serial: "serial-a", ammo: 12));
            Assert.True(inv.AddItem(pistol, 1, ammo: 5));

            Assert.Equal(2, inv.Items.Count);
            Assert.NotEqual(inv.Items[0].Slot, inv.Items[1].Slot);
            Assert.Equal("serial-a", inv.Items[0].Serial);
            Assert.False(string.IsNullOrEmpty(inv.Items[1].Serial));
            Assert.Equal(12, inv.Items[0].Ammo);
        }

        [Fact]
        public void CanAdd_FailsWhenWeightExceedsBudget()
        {
            var inv = new InventoryData();
            var armor = new ItemDef { Name = "armor", WeightGrams = 50000f, MaxStack = 0, Unique = false };

            // 45 kg = 45000 g budget.
            Assert.False(inv.CanAdd(armor, 1));
            Assert.False(inv.AddItem(armor, 1));
            Assert.Empty(inv.Items);
        }

        [Fact]
        public void CanAdd_FailsWhenNoFreeSlots()
        {
            var inv = new InventoryData();
            var pistol = _defs[2];

            for (int i = 0; i < InventoryData.MaxSlots; i++)
            {
                Assert.True(inv.AddItem(pistol, 1));
            }

            Assert.False(inv.CanAdd(pistol, 1));
            Assert.Equal(InventoryData.MaxSlots, inv.Items.Count);
        }

        [Fact]
        public void RemoveFromSlot_DecrementsAndClearsEmptyStacks()
        {
            var inv = new InventoryData();
            inv.AddItem(_defs[0], 5);

            Assert.Equal(3, inv.RemoveFromSlot(0, 3));
            Assert.NotNull(inv.GetSlot(0));
            Assert.Equal(2, inv.Items[0].Amount);

            Assert.Equal(2, inv.RemoveFromSlot(0, 10));
            Assert.Null(inv.GetSlot(0));
            Assert.Empty(inv.Items);
        }

        [Fact]
        public void MoveSlot_MovesAndSwapsOccupiedTargets()
        {
            var inv = new InventoryData();
            inv.AddItem(_defs[0], 1); // slot 0
            inv.AddItem(_defs[1], 1); // slot 1

            Assert.True(inv.MoveSlot(0, 5));
            Assert.Null(inv.GetSlot(0));
            Assert.Equal("water", inv.GetSlot(5).DefName);

            Assert.True(inv.MoveSlot(5, 1));
            Assert.Equal("water", inv.GetSlot(1).DefName);
            Assert.Equal("sandwich", inv.GetSlot(5).DefName);
        }

        [Fact]
        public void MoveSlot_RejectsInvalidOrEmptySource()
        {
            var inv = new InventoryData();
            inv.AddItem(_defs[0], 1);

            Assert.False(inv.MoveSlot(-1, 3));
            Assert.False(inv.MoveSlot(0, InventoryData.MaxSlots));
            Assert.False(inv.MoveSlot(3, 5));
        }

        [Fact]
        public void SplitStack_MovesRemainderToFirstFreeSlot()
        {
            var inv = new InventoryData();
            inv.AddItem(_defs[0], 10);

            Assert.True(inv.SplitStack(0, 4));

            Assert.Equal(2, inv.Items.Count);
            Assert.Equal(6, inv.GetSlot(0).Amount);
            Assert.Equal(4, inv.GetSlot(1).Amount);
        }

        [Fact]
        public void SplitStack_FailsOnWholeStackOrNoFreeSlot()
        {
            var inv = new InventoryData();
            inv.AddItem(_defs[0], 5);

            Assert.False(inv.SplitStack(0, 5));
            Assert.False(inv.SplitStack(0, 10));

            var full = new InventoryData();
            var pistol = _defs[2];
            for (int i = 0; i < InventoryData.MaxSlots; i++)
            {
                full.AddItem(pistol, 1);
            }

            full.AddItem(_defs[0], 5);
            int waterSlot = full.Items.Count - 1;
            Assert.False(full.SplitStack(waterSlot, 2));
        }

        [Fact]
        public void FirstFreeSlot_ReturnsLowestHoleOrMinusOne()
        {
            var inv = new InventoryData();
            Assert.Equal(0, inv.FirstFreeSlot());

            inv.AddItem(_defs[0], 1);
            inv.AddItem(_defs[1], 1);
            Assert.Equal(2, inv.FirstFreeSlot());

            var full = new InventoryData();
            var pistol = _defs[2];
            for (int i = 0; i < InventoryData.MaxSlots; i++)
            {
                full.AddItem(pistol, 1);
            }

            Assert.Equal(-1, full.FirstFreeSlot());
        }

        [Fact]
        public void CanAdd_PassesWhenExactlyAtBudget()
        {
            var inv = new InventoryData();
            var heavy = new ItemDef { Name = "heavy", WeightGrams = InventoryData.MaxWeightGrams, MaxStack = 0, Unique = false };

            Assert.True(inv.CanAdd(heavy, 1));
            Assert.True(inv.AddItem(heavy, 1));
            Assert.False(inv.CanAdd(heavy, 1));
        }
    }
}
