using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EvoV.Interiors;
using EvoV.Inventory;
using EvoV.Persistence;
using Xunit;

namespace EvoV.Tests.Interiors
{
    public sealed class StashSystemTests
    {
        private static Dictionary<string, ItemDef> BuildDefs()
        {
            return new Dictionary<string, ItemDef>(StringComparer.OrdinalIgnoreCase)
            {
                ["burger"] = new ItemDef { Name = "burger", Label = "Burger", WeightGrams = 300f, MaxStack = 10, Unique = false },
                ["cash"] = new ItemDef { Name = "cash", Label = "Cash", WeightGrams = 0f, MaxStack = 0, Unique = false },
                ["pistol"] = new ItemDef { Name = "pistol", Label = "Pistol", WeightGrams = 1200f, MaxStack = 1, Unique = true, Type = "weapon" },
                ["heavy_crate"] = new ItemDef { Name = "heavy_crate", Label = "Heavy Crate", WeightGrams = 150000f, MaxStack = 5, Unique = false }
            };
        }

        [Fact]
        public void LowEndApartmentSpec_HasConfiguredStash()
        {
            InteriorSpec apt = InteriorCatalog.FindById(InteriorCatalog.LowEndApartmentId);

            Assert.NotNull(apt);
            Assert.True(apt.HasStash);
            Assert.Equal(60, apt.StashMaxSlots);
            Assert.Equal(200f, apt.StashMaxWeightKg);
            Assert.True(apt.StashInteractRadiusMeters > 1.0f);
        }

        [Fact]
        public void TransferPlayerToStash_MovesStackableAndPartialAmounts()
        {
            var defs = BuildDefs();
            Func<string, ItemDef> resolver = name => defs.TryGetValue(name, out var d) ? d : null;
            Func<string, float> weightResolver = name => resolver(name)?.WeightGrams ?? 0f;

            var player = new InventoryData();
            Assert.True(player.AddItem(defs["burger"], 8));
            var stash = new StashContainerData { StashId = "low_end_apartment", MaxSlots = 60, MaxWeightKg = 200f };

            // Partial transfer of 3 burgers to slot 5.
            Assert.True(StashTransferEngine.TransferPlayerToStash(player, stash, 0, 5, resolver, amount: 3));
            Assert.Equal(5, player.GetSlot(0).Amount);
            Assert.Equal(3, stash.GetSlot(5).Amount);
            Assert.Equal(900f, stash.TotalWeightGrams(weightResolver), 1);

            // Transfer remaining 5 burgers into same slot 5 (stacks to 8).
            Assert.True(StashTransferEngine.TransferPlayerToStash(player, stash, 0, 5, resolver));
            Assert.Null(player.GetSlot(0));
            Assert.Equal(8, stash.GetSlot(5).Amount);
        }

        [Fact]
        public void TransferPlayerToStash_PreservesUniqueWeaponSerialAndAmmo()
        {
            var defs = BuildDefs();
            Func<string, ItemDef> resolver = name => defs.TryGetValue(name, out var d) ? d : null;

            var player = new InventoryData();
            Assert.True(player.AddItem(defs["pistol"], 1, serial: "SER-991", ammo: 24));
            var stash = new StashContainerData { StashId = "low_end_apartment", MaxSlots = 60, MaxWeightKg = 200f };

            Assert.True(StashTransferEngine.TransferPlayerToStash(player, stash, 0, 2, resolver));
            Assert.Null(player.GetSlot(0));

            InventoryItem stored = stash.GetSlot(2);
            Assert.NotNull(stored);
            Assert.Equal("pistol", stored.DefName);
            Assert.Equal("SER-991", stored.Serial);
            Assert.Equal(24, stored.Ammo);

            // Withdraw back to player slot 1.
            Assert.True(StashTransferEngine.TransferStashToPlayer(stash, player, 2, 1, resolver));
            Assert.Null(stash.GetSlot(2));
            InventoryItem withdrawn = player.GetSlot(1);
            Assert.NotNull(withdrawn);
            Assert.Equal("SER-991", withdrawn.Serial);
            Assert.Equal(24, withdrawn.Ammo);
        }

        [Fact]
        public void TransferPlayerToStash_RejectsWhenOverStashWeightLimit()
        {
            var defs = BuildDefs();
            Func<string, ItemDef> resolver = name => defs.TryGetValue(name, out var d) ? d : null;

            var player = new InventoryData();
            player.Items.Add(new InventoryItem { DefName = "heavy_crate", Slot = 0, Amount = 2 }); // 300 kg
            var stash = new StashContainerData { StashId = "low_end_apartment", MaxSlots = 60, MaxWeightKg = 200f };

            Assert.False(StashTransferEngine.TransferPlayerToStash(player, stash, 0, -1, resolver));
            Assert.Equal(2, player.GetSlot(0).Amount);
            Assert.Empty(stash.Items);
        }

        [Fact]
        public void TakeAllFromStash_MovesEverythingThatFitsAndLeavesOverflow()
        {
            var defs = BuildDefs();
            Func<string, ItemDef> resolver = name => defs.TryGetValue(name, out var d) ? d : null;
            Func<string, float> weightResolver = name => resolver(name)?.WeightGrams ?? 0f;

            var stash = new StashContainerData { StashId = "low_end_apartment", MaxSlots = 60, MaxWeightKg = 200f };
            Assert.True(stash.AddItem(defs["cash"], 5000, weightResolver));
            Assert.True(stash.AddItem(defs["burger"], 4, weightResolver));
            Assert.True(stash.AddItem(defs["heavy_crate"], 1, weightResolver)); // 150 kg > player 30 kg limit

            var player = new InventoryData();
            int moved = StashTransferEngine.TakeAllFromStash(stash, player, resolver);

            Assert.Equal(2, moved);
            Assert.Equal(5000, player.Items.Where(i => i.DefName == "cash").Sum(i => i.Amount));
            Assert.Equal(4, player.Items.Where(i => i.DefName == "burger").Sum(i => i.Amount));
            // Heavy crate remains safely in stash.
            Assert.Single(stash.Items);
            Assert.Equal("heavy_crate", stash.Items[0].DefName);
        }

        [Fact]
        public void StashStore_SaveLoadDelete_RoundTripsCorrectly()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_stash_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var defs = BuildDefs();
                Func<string, float> weightResolver = name => defs.TryGetValue(name, out var d) ? d.WeightGrams : 0f;

                var store = new StashStore(tempDir);
                var data = new ProfileStashesData();
                StashContainerData apt = data.GetOrCreate("low_end_apartment", 60, 200f);
                Assert.True(apt.AddItem(defs["pistol"], 1, weightResolver, serial: "APT-01", ammo: 18));
                Assert.True(apt.AddItem(defs["cash"], 25000, weightResolver));

                store.Save("char_01", data);
                Assert.True(File.Exists(store.GetPath("char_01")));

                ProfileStashesData reloaded = store.Load("char_01");
                StashContainerData reloadedApt = reloaded.GetOrCreate("low_end_apartment", 60, 200f);
                Assert.Equal(2, reloadedApt.Items.Count);
                Assert.Equal("pistol", reloadedApt.GetSlot(0).DefName);
                Assert.Equal("APT-01", reloadedApt.GetSlot(0).Serial);
                Assert.Equal(18, reloadedApt.GetSlot(0).Ammo);
                Assert.Equal(25000, reloadedApt.GetSlot(1).Amount);

                store.Delete("char_01");
                Assert.False(File.Exists(store.GetPath("char_01")));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Fact]
        public void TryAddToSlot_RejectsIntegerOverflowForUnlimitedStack()
        {
            var defs = BuildDefs();
            Func<string, float> weightResolver = name => defs.TryGetValue(name, out var d) ? d.WeightGrams : 0f;

            var stash = new StashContainerData { StashId = "overflow_test", MaxSlots = 20, MaxWeightKg = 200f };
            int nearMax = int.MaxValue - 10;
            Assert.True(stash.TryAddToSlot(defs["cash"], 0, nearMax, weightResolver));
            Assert.False(stash.TryAddToSlot(defs["cash"], 0, 50, weightResolver));
            Assert.Equal(nearMax, stash.GetSlot(0).Amount);
        }

        [Fact]
        public void StashTransferEngine_BlocksAllTransfersWhenPlayerInDevInfiniteMode()
        {
            var defs = BuildDefs();
            Func<string, ItemDef> resolver = name => defs.TryGetValue(name, out var d) ? d : null;
            Func<string, float> weightResolver = name => resolver(name)?.WeightGrams ?? 0f;

            var stash = new StashContainerData { StashId = "dev_guard_test", MaxSlots = 20, MaxWeightKg = 200f };
            Assert.True(stash.AddItem(defs["pistol"], 1, weightResolver, serial: "REAL-01", ammo: 12));

            var player = new InventoryData { InfiniteMode = true };
            Assert.True(player.AddItem(defs["burger"], 5));

            Assert.False(StashTransferEngine.TransferStashToPlayer(stash, player, 0, -1, resolver));
            Assert.False(StashTransferEngine.TransferPlayerToStash(player, stash, 0, -1, resolver));
            Assert.Equal(0, StashTransferEngine.TakeAllFromStash(stash, player, resolver));

            // Real item in stash must remain untouched
            Assert.Single(stash.Items);
            Assert.Equal("REAL-01", stash.GetSlot(0).Serial);
        }
    }
}
