using System;
using System.IO;
using EvoV.Inventory;
using EvoV.Persistence;
using Xunit;

namespace EvoV.Tests.Persistence
{
    public class InventoryStoreTests : IDisposable
    {
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "evov-tests-" + Guid.NewGuid().ToString("N"));

        public InventoryStoreTests() => Directory.CreateDirectory(_tempDir);

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        [Fact]
        public void SaveAndLoad_RoundTripsItems()
        {
            var store = new InventoryStore(_tempDir);
            var inventory = new InventoryData();
            inventory.AddItem(
                new ItemDef { Name = "water", WeightGrams = 500f, MaxStack = 0 },
                5);
            inventory.AddItem(
                new ItemDef { Name = "pistol", WeightGrams = 1100f, Unique = true, MaxStack = 1 },
                1,
                serial: "serial-x",
                ammo: 12);

            store.Save("nomad", inventory);

            var loaded = store.Load("nomad");
            Assert.Equal(2, loaded.Items.Count);
            Assert.Equal(5, loaded.GetSlot(0).Amount);
            Assert.Equal("water", loaded.GetSlot(0).DefName);
            Assert.Equal("pistol", loaded.GetSlot(1).DefName);
            Assert.Equal("serial-x", loaded.GetSlot(1).Serial);
            Assert.Equal(12, loaded.GetSlot(1).Ammo);
        }

        [Fact]
        public void Load_MissingFile_ReturnsEmptyInventory()
        {
            var store = new InventoryStore(_tempDir);

            var loaded = store.Load("nobody");

            Assert.NotNull(loaded);
            Assert.Empty(loaded.Items);
        }

        [Fact]
        public void Load_CorruptFile_QuarantinesAndReturnsEmpty()
        {
            var store = new InventoryStore(_tempDir);
            string path = Path.Combine(_tempDir, "nomad.inventory.json");
            Directory.CreateDirectory(_tempDir);
            File.WriteAllText(path, "{ broken !!!");

            var loaded = store.Load("nomad");

            Assert.NotNull(loaded);
            Assert.Empty(loaded.Items);
            Assert.NotEmpty(Directory.GetFiles(_tempDir, "nomad.inventory.json.corrupt.*"));
        }

        [Fact]
        public void Load_IgnoresItemsWithUnknownDefNames()
        {
            var store = new InventoryStore(_tempDir);
            File.WriteAllText(
                Path.Combine(_tempDir, "nomad.inventory.json"),
                """
                { "Items": [ { "DefName": "known", "Slot": 0, "Amount": 2 }, { "DefName": "", "Slot": 1, "Amount": 3 } ] }
                """);

            var loaded = store.Load("nomad");

            Assert.Single(loaded.Items);
            Assert.Equal("known", loaded.Items[0].DefName);
        }

        [Fact]
        public void Delete_RemovesInventoryFile()
        {
            var store = new InventoryStore(_tempDir);
            store.Save("nomad", new InventoryData());

            Assert.True(store.Delete("nomad"));
            Assert.False(store.Delete("nomad"));
            Assert.False(File.Exists(Path.Combine(_tempDir, "nomad.inventory.json")));
        }
    }
}
