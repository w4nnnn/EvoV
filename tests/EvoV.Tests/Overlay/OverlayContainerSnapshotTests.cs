using System.Collections.Generic;
using EvoV.Inventory;
using EvoV.Overlay;
using Xunit;

namespace EvoV.Tests.Overlay
{
    public sealed class OverlayContainerSnapshotTests
    {
        [Fact]
        public void BuildOpenStateJson_WithContainer_SerializesStashAndLootMetadataCleanly()
        {
            var playerInv = new InventoryData();
            playerInv.Items.Add(new InventoryItem { Slot = 0, DefName = "water", Amount = 3 });

            var container = new OverlayContainerDescriptor
            {
                Mode = "stash",
                Title = "STASH: APARTEMEN",
                MaxSlots = 40,
                WeightGrams = 1000f,
                MaxWeightGrams = 120000f,
                SupportsPartial = true,
                NpcCash = -1,
                Notice = "Tersimpan",
                Items = new List<InventoryItem>
                {
                    new InventoryItem { Slot = 2, DefName = "water", Amount = 2 },
                },
            };

            string json = OverlayInventorySnapshot.BuildOpenStateJson(
                playerInv,
                catalog: null,
                cash: 500,
                bank: 2500,
                equippedSlot: -1,
                hotbarSlots: new[] { 0, -1, -1, -1, -1 },
                container: container);

            Assert.Contains("\"type\":\"inventory_state\"", json);
            Assert.Contains("\"interactiveOpen\":true", json);
            Assert.Contains("\"container\":{", json);
            Assert.Contains("\"mode\":\"stash\"", json);
            Assert.Contains("\"title\":\"STASH: APARTEMEN\"", json);
            Assert.Contains("\"maxSlots\":40", json);
            Assert.Contains("\"supportsPartial\":true", json);
            Assert.Contains("\"notice\":\"Tersimpan\"", json);
            Assert.Contains("\"slot\":2,\"defName\":\"water\"", json);
        }
    }
}
