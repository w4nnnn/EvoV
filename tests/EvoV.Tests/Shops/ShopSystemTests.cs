using System;
using System.Collections.Generic;
using System.IO;
using EvoV.AI;
using EvoV.Inventory;
using EvoV.Persistence;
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
        public void DefaultLocations_All20ValidWithUniqueIdsAllFourBrandsAndBackRoomSafes()
        {
            var ids = new HashSet<string>();
            int count247 = 0;
            int countLtd = 0;
            int countRobs = 0;
            int countAce = 0;

            Assert.Equal(20, ShopCatalog.DefaultLocations.Count);

            foreach (ShopLocation loc in ShopCatalog.DefaultLocations)
            {
                Assert.True(loc.IsValid(), $"Invalid store: {loc.Id}");
                Assert.True(ids.Add(loc.Id), $"Duplicate store id: {loc.Id}");
                Assert.Equal(ShopLocation.DefaultStoreBlipSprite, loc.BlipSprite);
                Assert.Equal(ShopLocation.DefaultColorForBrand(loc.Brand), loc.BlipColor);
                Assert.True(loc.InteractRadius > 0f);
                Assert.True(loc.SafeInteractRadius > 0f);
                Assert.InRange(loc.SafeComboCount, 3, 4);

                // Clerk must stand near the counter (within 4m).
                float clerkToCounterSq = loc.ClerkDistanceSquaredTo(loc.CounterX, loc.CounterY, loc.CounterZ);
                Assert.True(clerkToCounterSq > 0.1f && clerkToCounterSq <= 16f, $"Clerk offset out of range for {loc.Id}");

                // Back-room safe must be inside the store footprint (within 18m of counter, distinct from counter).
                float safeToCounterSq = loc.SafeDistanceSquaredTo(loc.CounterX, loc.CounterY, loc.CounterZ);
                Assert.True(safeToCounterSq > 4f && safeToCounterSq <= 324f, $"Safe offset out of range for {loc.Id}");

                if (loc.Brand == ShopBrand.Store247) count247++;
                else if (loc.Brand == ShopBrand.LtdGasoline) countLtd++;
                else if (loc.Brand == ShopBrand.RobsLiquor) countRobs++;
                else if (loc.Brand == ShopBrand.AceLiquor) countAce++;
            }

            Assert.Equal(9, count247);
            Assert.Equal(5, countLtd);
            Assert.Equal(5, countRobs);
            Assert.Equal(1, countAce);
        }

        [Fact]
        public void ShopClerkPolicy_AppliesSpawnAndDespawnHysteresis()
        {
            Assert.True(ShopClerkPolicy.ShouldClerkBeSpawned(false, 20f * 20f));
            Assert.False(ShopClerkPolicy.ShouldClerkBeSpawned(false, 40f * 40f));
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

            // Convenience stores only carry light medical supplies (bandage), not painkillers/medkit.
            Assert.Contains("bandage", names);
            Assert.DoesNotContain("painkillers", names);
            Assert.DoesNotContain("medkit", names);
        }

        [Fact]
        public void DefaultHospitalLocationsAndOffers_All5ValidNonRobbableAndSellFullMedicalLineup()
        {
            var ids = new HashSet<string>();
            Assert.Equal(5, ShopCatalog.DefaultHospitalLocations.Count);
            Assert.Equal(25, ShopCatalog.AllDefaultLocations.Count);

            foreach (ShopLocation loc in ShopCatalog.DefaultHospitalLocations)
            {
                Assert.True(loc.IsValid(), $"Invalid hospital pharmacy: {loc.Id}");
                Assert.True(ids.Add(loc.Id), $"Duplicate hospital id: {loc.Id}");
                Assert.Equal(ShopBrand.HospitalPharmacy, loc.Brand);
                Assert.Equal(ShopLocation.HospitalBlipSprite, loc.BlipSprite);
                Assert.Equal(ShopLocation.BlipColorHospital, loc.BlipColor);
                Assert.False(loc.CanBeRobbed);
            }

            var offerNames = new HashSet<string>();
            foreach (ShopOffer offer in ShopCatalog.DefaultHospitalOffers)
            {
                Assert.True(offer.IsValid());
                Assert.Equal(ShopCategory.Medical, offer.Category);
                Assert.True(offerNames.Add(offer.ItemName));
            }

            Assert.Contains("bandage", offerNames);
            Assert.Contains("painkillers", offerNames);
            Assert.Contains("medkit", offerNames);
            Assert.Same(ShopCatalog.DefaultHospitalOffers, ShopCatalog.OffersForBrand(ShopBrand.HospitalPharmacy));
            Assert.Same(ShopCatalog.Default247Offers, ShopCatalog.OffersForBrand(ShopBrand.Store247));
        }

        [Fact]
        public void FindStoreAndSafeInRange_ReturnsNearestInsideRadiusAndNullOutside()
        {
            ShopLocation innocence = ShopCatalog.DefaultLocations[0];
            ShopLocation found = ShopCatalog.FindStoreInRange(
                innocence.CounterX + 0.5f,
                innocence.CounterY - 0.5f,
                innocence.CounterZ);
            Assert.NotNull(found);
            Assert.Equal(innocence.Id, found.Id);

            ShopLocation safe = ShopCatalog.FindSafeInRange(
                innocence.SafeX + 0.4f,
                innocence.SafeY,
                innocence.SafeZ);
            Assert.NotNull(safe);
            Assert.Equal(innocence.Id, safe.Id);

            Assert.Null(ShopCatalog.FindStoreInRange(0f, 0f, 0f));
            Assert.Null(ShopCatalog.FindSafeInRange(0f, 0f, 0f));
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

        [Fact]
        public void ActiveRobberySession_AimingEmptiesRegisterTriggersSilentAlarmAndRollsDirtyMoney()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ActiveRobberySession(store, startedAtMs: 1000);

            Assert.Equal("dirty_money", ActiveRobberySession.RobberyRewardItemName);
            Assert.Equal(ClerkRobberyState.Intimidated, session.ClerkState);

            // Step 7s -> silent alarm triggers, register at 70%.
            bool finished = session.Step(7000, playerAimingAtClerkOrCounter: true, playerForcingRegister: false, playerHasLockpick: false, clerkAlive: true);
            Assert.False(finished);
            Assert.True(session.AlarmTriggered);
            Assert.True(session.ConsumeAlarmTrigger());
            Assert.False(session.LethalEscalation);

            // Step remaining 3s -> register finishes, clerk surrenders.
            finished = session.Step(3000, playerAimingAtClerkOrCounter: true, playerForcingRegister: false, playerHasLockpick: false, clerkAlive: true);
            Assert.True(finished);
            Assert.True(session.RegisterLooted);
            Assert.Equal(ClerkRobberyState.Surrendered, session.ClerkState);

            int regPayout = session.RollRegisterPayout(new Random(42));
            int safePayout = session.RollSafePayout(new Random(42));
            Assert.InRange(regPayout, store.RegisterPayoutMin, store.RegisterPayoutMax);
            Assert.InRange(safePayout, store.SafePayoutMin, store.SafePayoutMax);
        }

        [Fact]
        public void ActiveRobberySession_ClerkKilledEscalatesLethalAndAllowsFasterLockpickForce()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ActiveRobberySession(store, startedAtMs: 0);

            // Clerk killed mid-robbery -> immediate lethal alarm.
            session.Step(1000, playerAimingAtClerkOrCounter: false, playerForcingRegister: false, playerHasLockpick: true, clerkAlive: false);
            Assert.Equal(ClerkRobberyState.Incapacitated, session.ClerkState);
            Assert.True(session.LethalEscalation);
            Assert.True(session.ConsumeAlarmTrigger());

            // Forcing register with lockpick finishes in 4500ms.
            bool finished = session.Step(4500, playerAimingAtClerkOrCounter: false, playerForcingRegister: true, playerHasLockpick: true, clerkAlive: false);
            Assert.True(finished);
            Assert.True(session.RegisterLooted);
        }

        [Fact]
        public void ActiveRobberySession_IntimidationShotBoostsProgressAndFleeOnAimLost()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ActiveRobberySession(store, startedAtMs: 0);

            session.NotifyIntimidationShot();
            Assert.True(session.AlarmTriggered);
            Assert.Equal(1, session.IntimidationBoostsUsed);
            Assert.True(session.RegisterProgress >= ActiveRobberySession.IntimidationShotBoost - 0.001f);

            // Losing aim past AimGraceBeforeFleeMs causes clerk to flee.
            session.Step(ActiveRobberySession.AimGraceBeforeFleeMs, playerAimingAtClerkOrCounter: false, playerForcingRegister: false, playerHasLockpick: false, clerkAlive: true);
            Assert.Equal(ClerkRobberyState.Fleeing, session.ClerkState);
        }

        [Fact]
        public void SafeCrackMinigame_FullUnlockMissPenaltyAndTimeout()
        {
            var game = new SafeCrackMinigameState();
            game.Start(pinCount: 3, timeLimitMs: 30000, fixedTargets: new[] { 10, 50, 80 });
            Assert.Equal(SafeCrackStatus.Active, game.Status);
            Assert.Equal(3, game.PinCount);
            Assert.True(game.ExpectsClockwise);

            // Miss at dial 0 (target 10) -> applies 3000ms penalty.
            Assert.Equal(SafePinAttemptResult.Miss, game.TryLockCurrentPin());
            Assert.Equal(1, game.MissCount);
            Assert.Equal(27000, game.TimeRemainingMs);

            // Rotate onto pin 1 (10), pin 2 (50), pin 3 (80) and unlock all three.
            for (int p = 0; p < 3; p++)
            {
                int target = game.ActiveTarget;
                for (int step = 0; step < 300 && !game.IsInSweetSpot(); step++)
                {
                    game.Step(50, turnInput: 1f, fineControl: false);
                }

                Assert.True(game.IsInSweetSpot(), $"Failed reaching target {target}");
                Assert.True(game.GetProximity01() > 0.8f);
                SafePinAttemptResult res = game.TryLockCurrentPin();
                Assert.Equal(p == 2 ? SafePinAttemptResult.SafeUnlocked : SafePinAttemptResult.PinUnlocked, res);
            }

            Assert.Equal(SafeCrackStatus.Unlocked, game.Status);

            // Verify timeout state.
            game.Start(pinCount: 3, timeLimitMs: 1000, fixedTargets: new[] { 20, 40, 60 });
            game.Step(1000, turnInput: 0f, fineControl: false);
            Assert.Equal(SafeCrackStatus.FailedTimeout, game.Status);
        }

        [Fact]
        public void ShopRobberyStore_PersistsCooldownAcrossReload()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_shop_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new ShopRobberyStore(tempDir);
                var data = new ShopRobberyPersistenceData();
                long t0 = 1_700_000_000;
                data.RecordRobbery("247_innocence", t0, safeCracked: true, alarmTriggered: true, clerkKilled: false, cooldownSeconds: 600);
                store.Save("profile_alpha", data);

                ShopRobberyPersistenceData reloaded = store.Load("profile_alpha");
                Assert.True(reloaded.IsStoreOnCooldown("247_innocence", t0 + 300));
                Assert.Equal(300, reloaded.GetRemainingCooldownSeconds("247_innocence", t0 + 300));
                Assert.False(reloaded.IsStoreOnCooldown("247_innocence", t0 + 601));
                Assert.True(reloaded.Find("247_innocence").SafeCracked);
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
        public void ProfileStore_ListProfiles_IgnoresShopsAndInventorySidecarFiles()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_profile_sidecar_" + Guid.NewGuid().ToString("N"));
            try
            {
                var profileStore = new ProfileStore(tempDir);
                var profile = new EvoV.Core.CharacterProfile { Id = "nomad", Name = "Nomad" };
                profileStore.SaveProfile(profile);

                var robberyStore = new ShopRobberyStore(tempDir);
                var robberyData = new ShopRobberyPersistenceData();
                robberyData.RecordRobbery("247_innocence", 1_700_000_000, safeCracked: false, alarmTriggered: true, clerkKilled: false);
                robberyStore.Save("nomad", robberyData);

                File.WriteAllText(Path.Combine(tempDir, "nomad.inventory.json"), "{\"Items\":[]}");

                IReadOnlyList<EvoV.Core.CharacterProfile> listed = profileStore.ListProfiles();
                Assert.Single(listed);
                Assert.Equal("nomad", listed[0].Id);
                Assert.Equal("Nomad", listed[0].Name);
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
        public void CrimeEngine_ReportStoreAlarm_StartsInvestigationWithZeroWitnessesAndRespectsLethalEscalation()
        {
            var engine = new CrimeWitnessAndBoloEngine();
            var suspect = new SuspectAppearanceSnapshot(1u, 0, 1, 0, 1, 0, -1, -1, false, 0, 0u, 0, string.Empty);

            engine.ReportStoreAlarm(1000, 25.7f, -1346.8f, 29.5f, suspect, lethalEscalation: true, enableWanted: true);

            Assert.Equal(BoloPhase.Investigating, engine.CurrentBoloPhase);
            Assert.True(engine.FastEscalationActive);
            Assert.True(engine.InvestigationRemainingSeconds > 0f);
        }
    }
}
