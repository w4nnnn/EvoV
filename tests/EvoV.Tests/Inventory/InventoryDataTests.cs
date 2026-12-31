using System;
using System.Collections.Generic;
using System.Linq;
using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.Inventory
{
    [Collection("InventoryWeightResolver")]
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

            Assert.Single(inv.Items);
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
        public void MoveSlot_MergesSameStackableItemsCompletely()
        {
            var inv = new InventoryData();
            var water = _defs[0]; // MaxStack = 0 (unlimited)
            inv.AddItem(water, 10);
            Assert.True(inv.SplitStack(0, 4)); // slot 0 = 6, slot 1 = 4

            Assert.True(inv.MoveSlot(1, 0, ResolveDef));

            Assert.Single(inv.Items);
            Assert.Equal(10, inv.GetSlot(0).Amount);
            Assert.Null(inv.GetSlot(1));
        }

        [Fact]
        public void MoveSlot_PartiallyMergesUpToMaxStack()
        {
            var inv = new InventoryData();
            var sandwich = _defs[1]; // MaxStack = 10
            Assert.True(inv.TryAddToSlot(sandwich, 0, 7));
            Assert.True(inv.TryAddToSlot(sandwich, 1, 6));

            Assert.True(inv.MoveSlot(1, 0, ResolveDef));

            Assert.Equal(2, inv.Items.Count);
            Assert.Equal(10, inv.GetSlot(0).Amount);
            Assert.Equal(3, inv.GetSlot(1).Amount);
        }

        [Fact]
        public void MoveSlot_SwapsWhenUniqueOrTargetStackIsFull()
        {
            var inv = new InventoryData();
            var pistol = _defs[2]; // Unique = true
            Assert.True(inv.AddItem(pistol, 1, serial: "pistol-1")); // slot 0
            Assert.True(inv.AddItem(pistol, 1, serial: "pistol-2")); // slot 1

            Assert.True(inv.MoveSlot(0, 1, ResolveDef));
            Assert.Equal("pistol-2", inv.GetSlot(0).Serial);
            Assert.Equal("pistol-1", inv.GetSlot(1).Serial);

            var sandwich = _defs[1]; // MaxStack = 10
            Assert.True(inv.TryAddToSlot(sandwich, 2, 10));
            Assert.True(inv.TryAddToSlot(sandwich, 3, 4));

            // Target slot 2 is already at MaxStack=10 -> swaps instead of merging.
            Assert.True(inv.MoveSlot(3, 2, ResolveDef));
            Assert.Equal(4, inv.GetSlot(2).Amount);
            Assert.Equal(10, inv.GetSlot(3).Amount);
        }

        private ItemDef ResolveDef(string name)
        {
            for (int i = 0; i < _defs.Count; i++)
            {
                if (string.Equals(_defs[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return _defs[i];
                }
            }

            return null;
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
        public void RemoveFromSlot_SupportsPartialDropAndClearsSlotWhenDepleted()
        {
            var inv = new InventoryData();
            inv.AddItem(_defs[0], 10);

            Assert.Equal(3, inv.RemoveFromSlot(0, 3));
            Assert.NotNull(inv.GetSlot(0));
            Assert.Equal(7, inv.GetSlot(0).Amount);

            Assert.Equal(7, inv.RemoveFromSlot(0, 7));
            Assert.Null(inv.GetSlot(0));
            Assert.Empty(inv.Items);
        }

        [Fact]
        public void GrantNewCharacterStarterPack_Adds10WaterAnd10BurgerOnlyWhenEmpty()
        {
            var waterDef = new ItemDef { Name = InventoryData.StarterWaterItemName, Label = "Bottled Water", WeightGrams = 500f, MaxStack = 0 };
            var burgerDef = new ItemDef { Name = InventoryData.StarterFoodItemName, Label = "Burger", WeightGrams = 350f, MaxStack = 0 };
            ItemDef Resolver(string name) =>
                name == waterDef.Name ? waterDef : (name == burgerDef.Name ? burgerDef : null);

            var inv = new InventoryData();
            Assert.Equal(2, inv.GrantNewCharacterStarterPack(Resolver));
            Assert.Equal(10, inv.GetTotalAmount(InventoryData.StarterWaterItemName));
            Assert.Equal(10, inv.GetTotalAmount(InventoryData.StarterFoodItemName));

            // Idempotent: calling again on a non-empty inventory does not duplicate items.
            Assert.Equal(0, inv.GrantNewCharacterStarterPack(Resolver));
            Assert.Equal(10, inv.GetTotalAmount(InventoryData.StarterWaterItemName));
            Assert.Equal(10, inv.GetTotalAmount(InventoryData.StarterFoodItemName));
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

        [Fact]
        public void MaxStackZero_TopsUpExistingStackEvenWhenAllSlotsOccupied()
        {
            var inv = new InventoryData();
            var cash = new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0, Unique = false };
            var pistol = _defs[2];

            Assert.True(inv.AddItem(cash, 500));
            for (int i = 0; i < InventoryData.MaxSlots - 1; i++)
            {
                Assert.True(inv.AddItem(pistol, 1));
            }

            Assert.Equal(0, inv.FreeSlotCount());
            Assert.True(inv.CanAdd(cash, 100000));
            Assert.True(inv.AddItem(cash, 100000));
            Assert.Equal(100500, inv.GetTotalAmount(ItemDef.NameCash));
            Assert.Single(inv.Items, x => x.DefName == ItemDef.NameCash);
        }

        [Fact]
        public void TryRemoveAmount_SpansSplitStacksAtomically()
        {
            var inv = new InventoryData();
            var cash = new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0, Unique = false };

            Assert.True(inv.AddItem(cash, 1000));
            Assert.True(inv.SplitStack(0, 400)); // slot 0 = 600, slot 1 = 400

            Assert.Equal(1000, inv.GetTotalAmount(ItemDef.NameCash));

            // Insufficient funds leaves all stacks untouched.
            Assert.False(inv.TryRemoveAmount(ItemDef.NameCash, 1001));
            Assert.Equal(600, inv.GetSlot(0).Amount);
            Assert.Equal(400, inv.GetSlot(1).Amount);

            // Deducting 550 clears slot 1 (400) and takes 150 from slot 0 (leaving 450).
            Assert.True(inv.TryRemoveAmount(ItemDef.NameCash, 550));
            Assert.Equal(450, inv.GetTotalAmount(ItemDef.NameCash));
            Assert.Equal(450, inv.GetSlot(0).Amount);
            Assert.Null(inv.GetSlot(1));
        }

        [Fact]
        public void RemoveAllByName_RemovesEveryMatchingStack()
        {
            var inv = new InventoryData();
            var cash = new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0, Unique = false };

            inv.AddItem(cash, 500);
            inv.SplitStack(0, 200);
            inv.AddItem(_defs[0], 2);

            int removed = inv.RemoveAllByName(ItemDef.NameCash);
            Assert.Equal(500, removed);
            Assert.Equal(0, inv.GetTotalAmount(ItemDef.NameCash));
            Assert.Single(inv.Items, x => x.DefName == "water");
        }

        [Fact]
        public void AddItem_FiniteMaxStackOrMaxStackOne_IsAllOrNothing()
        {
            var inv = new InventoryData();
            var rod = new ItemDef { Name = "fishing_rod", WeightGrams = 0f, Type = ItemDef.TypeItem, Unique = false, MaxStack = 1 };
            var bait = new ItemDef { Name = "bait", WeightGrams = 0f, Type = ItemDef.TypeItem, Unique = false, MaxStack = 10 };

            // Fill 29 of 30 slots (leaving exactly 1 free slot).
            for (int i = 0; i < InventoryData.MaxSlots - 1; i++)
            {
                Assert.True(inv.AddItem(_defs[2], 1));
            }

            Assert.Equal(1, inv.FreeSlotCount());

            // 2 non-stackable rods need 2 slots; must fail cleanly without adding 1.
            Assert.False(inv.AddItem(rod, 2));
            Assert.Equal(0, inv.GetTotalAmount("fishing_rod"));
            Assert.Equal(1, inv.FreeSlotCount());

            // 15 bait with MaxStack=10 needs 2 slots; must fail cleanly without adding 10.
            Assert.False(inv.AddItem(bait, 15));
            Assert.Equal(0, inv.GetTotalAmount("bait"));
            Assert.Equal(1, inv.FreeSlotCount());

            // 10 bait fits in 1 slot, then adding 5 more must fail without partially topping up.
            Assert.True(inv.AddItem(bait, 10));
            Assert.Equal(0, inv.FreeSlotCount());
            Assert.False(inv.AddItem(bait, 5));
            Assert.Equal(10, inv.GetTotalAmount("bait"));
        }

        [Fact]
        public void AddItem_UniqueMultiple_DoesNotMutateWhenInsufficientSlots()
        {
            var inv = new InventoryData();
            var pistol = _defs[2];

            for (int i = 0; i < InventoryData.MaxSlots - 1; i++)
            {
                Assert.True(inv.AddItem(pistol, 1));
            }

            Assert.False(inv.AddItem(pistol, 2));
            Assert.Equal(InventoryData.MaxSlots - 1, inv.Items.Count);
        }

        [Fact]
        public void TryAddToSlot_UnlimitedStack_RejectsInt32OverflowWithoutWrappingNegative()
        {
            var inv = new InventoryData();
            var cash = new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0, Unique = false };

            Assert.True(inv.TryAddToSlot(cash, 0, int.MaxValue - 10));
            Assert.False(inv.TryAddToSlot(cash, 0, 100));
            Assert.Equal(int.MaxValue - 10, inv.GetSlot(0).Amount);
            Assert.Equal(int.MaxValue - 10, inv.GetTotalAmount(ItemDef.NameCash));
        }

        [Fact]
        public void HotbarBindings_BindUnbindSwapAndFollowGridMoves_WithoutMovingGridItems()
        {
            var inv = new InventoryData();
            var cash = new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0, Unique = false, Useable = false };
            var pistol = new ItemDef { Name = "pistol", Label = "Pistol", WeightGrams = 1000f, Type = ItemDef.TypeWeapon, MaxStack = 1, Unique = true, Useable = true };
            var smg = new ItemDef { Name = "smg", Label = "SMG", WeightGrams = 2000f, Type = ItemDef.TypeWeapon, MaxStack = 1, Unique = true, Useable = true };
            var water = new ItemDef { Name = "water", Label = "Water", WeightGrams = 200f, Type = ItemDef.TypeConsumable, MaxStack = 10, Unique = false, Useable = true };

            Assert.True(inv.TryAddToSlot(cash, 0, 500));
            Assert.True(inv.TryAddToSlot(pistol, 1, 1));
            Assert.True(inv.TryAddToSlot(water, 2, 3));
            Assert.True(inv.TryAddToSlot(smg, 7, 1));

            inv.SeedDefaultHotbar(name => name == "cash" ? cash : (name == "pistol" ? pistol : (name == "water" ? water : smg)));

            // Default seed skips non-useable cash (slot 0) and binds pistol (1), water (2), smg (7).
            Assert.Equal(1, inv.GetHotbarSlot(0));
            Assert.Equal(2, inv.GetHotbarSlot(1));
            Assert.Equal(7, inv.GetHotbarSlot(2));
            Assert.Equal(-1, inv.GetHotbarSlot(3));

            // Binding SMG (slot 7) onto Hotbar 0 (which held pistol slot 1) swaps hotbar bindings ONLY, leaving grid slots untouched.
            Assert.True(inv.BindHotbarSlot(0, 7));
            Assert.Equal(7, inv.GetHotbarSlot(0));
            Assert.Equal(1, inv.GetHotbarSlot(2));
            Assert.Equal("pistol", inv.GetSlot(1).DefName);
            Assert.Equal("smg", inv.GetSlot(7).DefName);

            // Moving SMG from slot 7 -> slot 12 in grid updates Hotbar 0 to follow it to slot 12.
            Assert.True(inv.MoveSlot(7, 12));
            Assert.Equal(12, inv.GetHotbarSlot(0));
            Assert.Equal("smg", inv.GetSlot(12).DefName);

            // Unbinding Hotbar 0 clears the shortcut without removing SMG from slot 12.
            Assert.True(inv.UnbindHotbarSlot(0));
            Assert.Equal(-1, inv.GetHotbarSlot(0));
            Assert.NotNull(inv.GetSlot(12));

            // Removing the last item from a bound slot clears its hotbar binding automatically.
            Assert.Equal(3, inv.RemoveFromSlot(2, 3));
            Assert.Equal(-1, inv.GetHotbarSlot(1));
        }
    }
}
