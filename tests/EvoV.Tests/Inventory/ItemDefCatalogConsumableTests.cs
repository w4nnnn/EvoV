using System;
using System.IO;
using System.Linq;
using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.Inventory
{
    public class ItemDefCatalogConsumableTests : IDisposable
    {
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "evov-tests-" + Guid.NewGuid().ToString("N"));

        public ItemDefCatalogConsumableTests() => Directory.CreateDirectory(_tempDir);

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }

        private ItemDefCatalog LoadSeeded()
        {
            var catalog = new ItemDefCatalog(_tempDir);
            Assert.True(catalog.Load());
            return catalog;
        }

        [Theory]
        [InlineData("water", 10, 0)]
        [InlineData("sandwich", 15, 0)]
        [InlineData("bandage", 25, 0)]
        [InlineData("armor", 0, 50)]
        public void FallbackDefs_HaveDataDrivenConsumableEffects(string name, int heal, int armor)
        {
            var catalog = LoadSeeded();

            Assert.True(catalog.TryGet(name, out ItemDef def));
            Assert.Equal(heal, def.HealAmount);
            Assert.Equal(armor, def.ArmorAmount);
        }

        [Theory]
        [InlineData("medkit", "Medkit", 2000f, 100, 0)]
        [InlineData("firstaid", "First Aid Kit", 800f, 50, 0)]
        [InlineData("cola", "eCola", 350f, 5, 0)]
        [InlineData("coffee", "Coffee", 250f, 10, 0)]
        [InlineData("snack_candy", "Candy Bar", 60f, 3, 0)]
        [InlineData("armor_heavy", "Heavy Armor", 6000f, 0, 100)]
        public void NewConsumables_LoadFromCatalog(
            string name, string label, float weight, int heal, int armor)
        {
            var catalog = LoadSeeded();

            Assert.True(catalog.TryGet(name, out ItemDef def));
            Assert.Equal(label, def.Label);
            Assert.Equal(weight, def.WeightGrams);
            Assert.Equal(ItemDef.TypeConsumable, def.Type);
            Assert.False(def.Unique);
            Assert.True(def.Useable);
            Assert.Equal(0, def.MaxStack);
            Assert.Equal(heal, def.HealAmount);
            Assert.Equal(armor, def.ArmorAmount);
        }

        [Fact]
        public void SeedFile_WritesHealAndArmorFields()
        {
            LoadSeeded();

            string seeded = Path.Combine(_tempDir, "inventory", "items.json");
            Assert.True(File.Exists(seeded));
            string json = File.ReadAllText(seeded);

            Assert.Contains("\"HealAmount\"", json);
            Assert.Contains("\"ArmorAmount\"", json);
        }
    }
}
