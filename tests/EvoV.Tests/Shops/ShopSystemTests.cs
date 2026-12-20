using System;
using System.Collections.Generic;
using EvoV.Inventory;
using EvoV.Shops;
using Xunit;

namespace EvoV.Tests.Shops
{
    [Collection("InventoryWeightResolver")]
    public sealed class ShopSystemTests : IDisposable
    {
        public void Dispose()
        {
            InventoryData.SetWeightResolver(null);
        }
        private static ItemDef MakeItem(string name, string label, float weightGrams, bool unique = false)
        {
            return new ItemDef
            {
                Name = name,
                Label = label,
                WeightGrams = weightGrams,
                Type = unique ? ItemDef.TypeWeapon : ItemDef.TypeConsumable,
                Unique = unique,
                Useable = true,
                MaxStack = unique ? 1 : 0
            };
        }

        [Fact]
        public void DefaultLocations_AllValidWithUniqueIdsAndAllThreeBrands()
        {
            var ids = new HashSet<string>();
            int count247 = 0;
            int countLtd = 0;
            int countRobs = 0;

            Assert.Equal(19, ShopCatalog.DefaultLocations.Count);

            foreach (ShopLocation loc in ShopCatalog.DefaultLocations)
            {
                Assert.True(loc.IsValid());
                Assert.True(ids.Add(loc.Id), $"Duplicate store id: {loc.Id}");
                Assert.Equal(ShopLocation.DefaultStoreBlipSprite, loc.BlipSprite);
                Assert.Equal(ShopLocation.DefaultColorForBrand(loc.Brand), loc.BlipColor);
                Assert.True(loc.InteractRadius > 0f);
                // Clerk must stand near the counter (within 4m), not at origin or across the map.
                float clerkToCounterSq = loc.ClerkDistanceSquaredTo(loc.CounterX, loc.CounterY, loc.CounterZ);
                Assert.True(clerkToCounterSq > 0.1f && clerkToCounterSq <= 16f, $"Clerk offset out of range for {loc.Id}");

                if (loc.Brand == ShopBrand.Store247) count247++;
                else if (loc.Brand == ShopBrand.LtdGasoline) countLtd++;
                else if (loc.Brand == ShopBrand.RobsLiquor) countRobs++;
            }

            Assert.Equal(9, count247);
            Assert.Equal(5, countLtd);
            Assert.Equal(5, countRobs);
        }

        [Fact]
        public void ShopClerkPolicy_AppliesSpawnAndDespawnHysteresis()
        {
            Assert.True(ShopClerkPolicy.ShouldClerkBeSpawned(false, 20f * 20f));
            Assert.False(ShopClerkPolicy.ShouldClerkBeSpawned(false, 40f * 40f));
            // Between spawn (35m) and despawn (48m): keep spawned clerk alive, do not spawn new one.
            Assert.True(ShopClerkPolicy.ShouldClerkBeSpawned(true, 40f * 40f));
            Assert.False(ShopClerkPolicy.ShouldClerkBeSpawned(true, 50f * 50f));
        }

        [Fact]
        public void Default247Offers_AllValidAndCoverCoreCategories()
        {
            var names = new HashSet<string>();
            Assert.True(ShopCatalog.Default247Offers.Count >= 10);

            foreach (ShopOffer offer in ShopCatalog.Default247Offers)
            {
                Assert.True(offer.IsValid());
                Assert.True(names.Add(offer.ItemName), $"Duplicate offer item: {offer.ItemName}");
                Assert.True(offer.Price > 0);
            }

            Assert.NotEmpty(ShopCatalog.FilterByCategory(ShopCategory.FoodAndDrink));
            Assert.NotEmpty(ShopCatalog.FilterByCategory(ShopCategory.Medical));
            Assert.NotEmpty(ShopCatalog.FilterByCategory(ShopCategory.Utility));
            Assert.Equal(ShopCatalog.Default247Offers.Count, ShopCatalog.FilterByCategory(ShopCategory.All).Count);
        }

        [Fact]
        public void FindStoreInRange_ReturnsNearestStoreInsideRadiusAndNullOutside()
        {
            ShopLocation innocence = ShopCatalog.DefaultLocations[0];
            ShopLocation found = ShopCatalog.FindStoreInRange(
                innocence.CounterX + 0.5f,
                innocence.CounterY - 0.5f,
                innocence.CounterZ);
            Assert.NotNull(found);
            Assert.Equal(innocence.Id, found.Id);

            ShopLocation far = ShopCatalog.FindStoreInRange(0f, 0f, 0f);
            Assert.Null(far);
        }

        [Fact]
        public void ExecutePurchase_Success_DebitsCashAndAddsItem()
        {
            ItemDef burger = MakeItem("burger", "Burger", 300f);
            ItemDef cashDef = MakeItem(ItemDef.NameCash, "Cash", 0f);
            InventoryData.SetWeightResolver(name => name == "burger" ? 300f : 0f);

            var inv = new InventoryData();
            Assert.True(inv.AddItem(cashDef, 100));

            var offer = new ShopOffer("burger", 18, ShopCategory.FoodAndDrink, maxPerPurchase: 10);
            ShopPurchaseResult result = ShopPurchaseEvaluator.Execute(
                inv,
                burger,
                offer,
                quantity: 3,
                getAvailableCash: () => inv.GetTotalAmount(ItemDef.NameCash),
                applyCashDelta: (delta, _) =>
                {
                    if (delta < 0)
                    {
                        return inv.TryRemoveAmount(ItemDef.NameCash, -delta);
                    }

                    return inv.AddItem(cashDef, delta);
                },
                addItem: (_, amount) => inv.AddItem(burger, amount));

            Assert.True(result.Success);
            Assert.Equal(ShopPurchaseFailure.None, result.Failure);
            Assert.Equal(54, result.TotalCost);
            Assert.Equal(3, inv.GetTotalAmount("burger"));
            Assert.Equal(46, inv.GetTotalAmount(ItemDef.NameCash));
        }

        [Fact]
        public void ExecutePurchase_InsufficientCash_DoesNotMutateInventory()
        {
            ItemDef medkit = MakeItem("medkit", "Medkit", 2000f);
            InventoryData.SetWeightResolver(name => name == "medkit" ? 2000f : 0f);

            var inv = new InventoryData();
            var offer = new ShopOffer("medkit", 180, ShopCategory.Medical, maxPerPurchase: 3);
            bool debitCalled = false;
            bool addCalled = false;

            ShopPurchaseResult result = ShopPurchaseEvaluator.Execute(
                inv,
                medkit,
                offer,
                quantity: 1,
                getAvailableCash: () => 50,
                applyCashDelta: (_, __) => { debitCalled = true; return true; },
                addItem: (_, __) => { addCalled = true; return true; });

            Assert.False(result.Success);
            Assert.Equal(ShopPurchaseFailure.InsufficientCash, result.Failure);
            Assert.False(debitCalled);
            Assert.False(addCalled);
            Assert.Equal(0, inv.GetTotalAmount("medkit"));
        }

        [Fact]
        public void ExecutePurchase_Overweight_RejectsBeforeDebitingCash()
        {
            ItemDef jerrycan = MakeItem("jerrycan", "Jerrycan", 4500f);
            InventoryData.SetWeightResolver(name => name == "jerrycan" ? 4500f : 0f);

            var inv = new InventoryData();
            // Fill to 45 kg (10 x 4.5 kg) so one more exceeds MaxWeightKg (45 kg).
            Assert.True(inv.AddItem(jerrycan, 10));

            var offer = new ShopOffer("jerrycan", 75, ShopCategory.Utility, maxPerPurchase: 2);
            bool debitCalled = false;

            ShopPurchaseResult result = ShopPurchaseEvaluator.Execute(
                inv,
                jerrycan,
                offer,
                quantity: 1,
                getAvailableCash: () => 500,
                applyCashDelta: (_, __) => { debitCalled = true; return true; },
                addItem: (_, amount) => inv.AddItem(jerrycan, amount));

            Assert.False(result.Success);
            Assert.Equal(ShopPurchaseFailure.InventoryFull, result.Failure);
            Assert.False(debitCalled);
        }

        [Fact]
        public void ExecutePurchase_AddItemFails_RefundsCash()
        {
            ItemDef water = MakeItem("water", "Bottled Water", 500f);
            InventoryData.SetWeightResolver(name => name == "water" ? 500f : 0f);

            var inv = new InventoryData();
            int cash = 100;
            var offer = new ShopOffer("water", 5, ShopCategory.FoodAndDrink, maxPerPurchase: 10);

            ShopPurchaseResult result = ShopPurchaseEvaluator.Execute(
                inv,
                water,
                offer,
                quantity: 2,
                getAvailableCash: () => cash,
                applyCashDelta: (delta, _) => { cash += delta; return true; },
                addItem: (_, __) => false);

            Assert.False(result.Success);
            Assert.Equal(ShopPurchaseFailure.ItemAddFailed, result.Failure);
            Assert.Equal(100, cash);
        }

        [Fact]
        public void Validate_InvalidQuantityOrNullOffer_Rejected()
        {
            ItemDef water = MakeItem("water", "Bottled Water", 500f);
            var inv = new InventoryData();
            var offer = new ShopOffer("water", 5, ShopCategory.FoodAndDrink, maxPerPurchase: 10);

            Assert.Equal(ShopPurchaseFailure.InvalidOffer, ShopPurchaseEvaluator.Validate(inv, water, null, 1, 100).Failure);
            Assert.Equal(ShopPurchaseFailure.UnknownItem, ShopPurchaseEvaluator.Validate(inv, null, offer, 1, 100).Failure);
            Assert.Equal(ShopPurchaseFailure.InvalidQuantity, ShopPurchaseEvaluator.Validate(inv, water, offer, 0, 100).Failure);
            Assert.Equal(ShopPurchaseFailure.InvalidQuantity, ShopPurchaseEvaluator.Validate(inv, water, offer, 11, 100).Failure);
        }
    }
}
