using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.Inventory;
using EvoV.Persistence;
using Xunit;

namespace EvoV.Tests
{
    public sealed class DevModeTests
    {
        [Fact]
        public void EvoVConfig_DevModeEnabled_DefaultsToFalse_AndRoundTripsJson()
        {
            EvoVConfig def = EvoVConfig.CreateDefault();
            Assert.False(def.DevModeEnabled);

            def.DevModeEnabled = true;
            string json = JsonCodec.Serialize(def);
            EvoVConfig loaded = JsonCodec.Deserialize<EvoVConfig>(json);
            Assert.NotNull(loaded);
            Assert.True(loaded.DevModeEnabled);
        }

        [Fact]
        public void DevDoorLockRegistry_Toggle_FlipsNativeState_AndMatchesWithinTolerance()
        {
            var registry = new DevDoorLockRegistry();
            int hash = 1939954886;

            // Initially no override.
            Assert.False(registry.TryGetOverride(hash, -660.0f, -868.0f, 24.0f, out _));

            // Door starts locked natively -> first toggle unlocks it.
            bool first = registry.Toggle(hash, -660.0f, -868.0f, 24.0f, currentNativeLocked: true);
            Assert.False(first);
            Assert.True(registry.TryGetOverride(hash, -660.15f, -868.10f, 24.05f, out bool found1));
            Assert.False(found1);
            Assert.Equal(1, registry.Count);

            // Second toggle on slightly shifted coords flips back to locked without creating a duplicate.
            bool second = registry.Toggle(hash, -660.20f, -868.05f, 24.0f, currentNativeLocked: true);
            Assert.True(second);
            Assert.True(registry.TryGetOverride(hash, -660.0f, -868.0f, 24.0f, out bool found2));
            Assert.True(found2);
            Assert.Equal(1, registry.Count);

            // Distant door with same hash is tracked independently.
            bool other = registry.Toggle(hash, -680.0f, -868.0f, 24.0f, currentNativeLocked: false);
            Assert.True(other);
            Assert.Equal(2, registry.Count);
        }

        private static IReadOnlyList<ItemDef> LoadDefaultCatalogDefs()
        {
            string tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "evov_dev_test_" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var catalog = new ItemDefCatalog(tempDir);
                catalog.Load();
                return catalog.GetAll();
            }
            finally
            {
                try
                {
                    if (System.IO.Directory.Exists(tempDir))
                    {
                        System.IO.Directory.Delete(tempDir, recursive: true);
                    }
                }
                catch
                {
                    // Ignore temp cleanup errors.
                }
            }
        }

        [Fact]
        public void InventoryData_InfiniteMode_PopulatesAllCatalogItems_AndNeverDepletes()
        {
            IReadOnlyList<ItemDef> defaults = LoadDefaultCatalogDefs();

            var inv = new InventoryData();
            int populated = inv.PopulateAllCatalogItems(defaults);

            Assert.True(inv.InfiniteMode);
            Assert.Equal(InventoryData.DevMaxSlots, inv.EffectiveMaxSlots);
            Assert.True(populated >= defaults.Count - 1);
            Assert.True(inv.GetTotalAmount(ItemDef.NameCash) >= 999999);
            Assert.True(inv.GetTotalAmount("burger") > 0);
            Assert.True(inv.GetTotalAmount("ammo_pistol") > 0);

            // Consuming / removing items in InfiniteMode must NOT reduce counts.
            int burgerBefore = inv.GetTotalAmount("burger");
            int burgerSlot = inv.Items.Find(i => i.DefName == "burger").Slot;
            int removed = inv.RemoveFromSlot(burgerSlot, 1);
            Assert.Equal(1, removed);
            Assert.Equal(burgerBefore, inv.GetTotalAmount("burger"));

            int cashBefore = inv.GetTotalAmount(ItemDef.NameCash);
            Assert.True(inv.TryRemoveAmount(ItemDef.NameCash, 5000));
            Assert.Equal(cashBefore, inv.GetTotalAmount(ItemDef.NameCash));

            int ammoBefore = inv.GetTotalAmount("ammo_pistol");
            Assert.True(inv.TryRemoveAmount("ammo_pistol", 12));
            Assert.Equal(ammoBefore, inv.GetTotalAmount("ammo_pistol"));

            int removedAll = inv.RemoveAllByName("burger");
            Assert.Equal(burgerBefore, removedAll);
            Assert.Equal(burgerBefore, inv.GetTotalAmount("burger"));
        }

        [Fact]
        public void InventoryData_CloneItems_PreservesNormalInventoryAcrossDevModeToggle()
        {
            var inv = new InventoryData();
            var water = new ItemDef { Name = "water", Label = "Water", WeightGrams = 500, MaxStack = 10 };
            Assert.True(inv.AddItem(water, 3));

            List<InventoryItem> backup = inv.CloneItems();

            // Activate Dev Mode with all catalog items.
            inv.PopulateAllCatalogItems(LoadDefaultCatalogDefs());
            Assert.True(inv.InfiniteMode);
            Assert.True(inv.Items.Count > 30);

            // Restore normal inventory.
            inv.InfiniteMode = false;
            inv.Items.Clear();
            inv.Items.AddRange(backup);

            Assert.False(inv.InfiniteMode);
            Assert.Equal(InventoryData.MaxSlots, inv.EffectiveMaxSlots);
            Assert.Single(inv.Items);
            Assert.Equal(3, inv.GetTotalAmount("water"));
        }
    }
}
