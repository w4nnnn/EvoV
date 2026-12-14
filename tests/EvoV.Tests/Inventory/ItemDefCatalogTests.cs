using System;
using System.IO;
using System.Linq;
using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.Inventory
{
    public class ItemDefCatalogTests : IDisposable
    {
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "evov-tests-" + Guid.NewGuid().ToString("N"));

        public ItemDefCatalogTests() => Directory.CreateDirectory(_tempDir);

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        [Fact]
        public void Load_UsesFallbackDefsWhenFileMissing()
        {
            var catalog = new ItemDefCatalog(_tempDir);

            Assert.True(catalog.Load());
            Assert.True(catalog.Count > 0);
            Assert.True(catalog.TryGet("water", out ItemDef water));
            Assert.Equal("Bottled Water", water.Label);
            Assert.True(catalog.TryGet("pistol", out ItemDef pistol));
            Assert.True(pistol.Unique);
            Assert.Equal(ItemDef.TypeWeapon, pistol.Type);
        }

        [Fact]
        public void Load_ReadsFileAndSkipsUnknownOrDuplicateEntries()
        {
            string invDir = Path.Combine(_tempDir, "inventory");
            Directory.CreateDirectory(invDir);
            string path = Path.Combine(invDir, "items.json");
            File.WriteAllText(path, """
                {
                  "Items": [
                    { "Name": "apple", "Label": "Apple", "WeightGrams": 100.0, "Type": "consumable", "Useable": true },
                    { "Name": "", "Label": "Unnamed", "WeightGrams": 1.0 },
                    null,
                    { "Name": "apple", "Label": "Apple Duplicate", "WeightGrams": 100.0 },
                    { "Name": "bomb", "Label": "Bomb", "WeightGrams": 999999.0, "Type": "weapon", "Unique": true, "WeaponHash": 123 }
                  ]
                }
                """);

            var catalog = new ItemDefCatalog(_tempDir);

            Assert.True(catalog.Load());
            Assert.Equal(2, catalog.Count);
            Assert.True(catalog.TryGet("apple", out ItemDef apple));
            Assert.Equal("Apple", apple.Label);
            Assert.False(catalog.TryGet("water", out _));
            Assert.False(catalog.TryGet("nonexistent", out _));
        }

        [Fact]
        public void Load_FallsBackOnCorruptFile()
        {
            string invDir = Path.Combine(_tempDir, "inventory");
            Directory.CreateDirectory(invDir);
            File.WriteAllText(Path.Combine(invDir, "items.json"), "{ broken !!!");

            var catalog = new ItemDefCatalog(_tempDir);

            Assert.True(catalog.Load());
            Assert.True(catalog.Count > 0);
            Assert.True(catalog.TryGet("water", out _));
        }

        [Fact]
        public void Load_NormalizesMissingLabelAndNegativeWeight()
        {
            string invDir = Path.Combine(_tempDir, "inventory");
            Directory.CreateDirectory(invDir);
            File.WriteAllText(Path.Combine(invDir, "items.json"), """
                {
                  "Items": [
                    { "Name": "rock", "WeightGrams": -5.0, "Type": "item" }
                  ]
                }
                """);

            var catalog = new ItemDefCatalog(_tempDir);

            Assert.True(catalog.Load());
            Assert.True(catalog.TryGet("rock", out ItemDef rock));
            Assert.Equal("rock", rock.Label);
            Assert.Equal(0f, rock.WeightGrams);
        }

        [Fact]
        public void Load_MissingFile_SeedsDefaultCatalogFile()
        {
            var catalog = new ItemDefCatalog(_tempDir);

            Assert.True(catalog.Load());

            string seeded = Path.Combine(_tempDir, "inventory", "items.json");
            Assert.True(File.Exists(seeded));

            var reloaded = new ItemDefCatalog(_tempDir);
            Assert.True(reloaded.Load());
            Assert.Equal(catalog.Count, reloaded.Count);
        }

        [Fact]
        public void GetAll_ReturnsLoadedDefinitions()
        {
            var catalog = new ItemDefCatalog(_tempDir);
            catalog.Load();

            var all = catalog.GetAll();

            Assert.NotEmpty(all);
            Assert.Contains(all, d => d.Type == ItemDef.TypeWeapon);
            Assert.Contains(all, d => d.Type == ItemDef.TypeConsumable);
        }
    }
}
