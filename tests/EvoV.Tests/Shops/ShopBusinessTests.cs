using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Core;
using EvoV.Interiors;
using EvoV.Inventory;
using EvoV.Persistence;
using EvoV.Phone;
using EvoV.Shops;
using Xunit;

namespace EvoV.Tests.Shops
{
    public sealed class ShopBusinessTests
    {
        [Fact]
        public void Catalog_CoversAll20RetailStoresWithValidPriceScaledEconomics()
        {
            Assert.Equal(20, ShopCatalog.DefaultLocations.Count);
            Assert.Equal(20, ShopBusinessCatalog.All.Count);

            int prevBuyPrice = 0;
            double prevCycleDays = double.MaxValue;
            int prevGross = 0;
            int prevSafeCap = 0;

            for (int i = 0; i < ShopBusinessCatalog.All.Count; i++)
            {
                ShopBusinessSpec spec = ShopBusinessCatalog.All[i];
                Assert.True(spec.IsValid(), $"Spec '{spec.StoreId}' must be valid.");

                // Every store in ShopBusinessCatalog must exist in ShopCatalog.DefaultLocations.
                bool existsInShopCatalog = false;
                for (int j = 0; j < ShopCatalog.DefaultLocations.Count; j++)
                {
                    if (string.Equals(ShopCatalog.DefaultLocations[j].Id, spec.StoreId, StringComparison.OrdinalIgnoreCase))
                    {
                        existsInShopCatalog = true;
                        break;
                    }
                }
                Assert.True(existsInShopCatalog, $"Store '{spec.StoreId}' missing from ShopCatalog.DefaultLocations.");

                // Strictly monotonic price-driven scaling: higher price => faster stock burn, higher gross, >= safe cap.
                Assert.True(spec.BuyPrice > prevBuyPrice, $"BuyPrice must increase strictly at '{spec.StoreId}'.");
                Assert.True(spec.StockCycleInGameDays < prevCycleDays, $"StockCycleInGameDays must decrease strictly at '{spec.StoreId}'.");
                Assert.True(spec.GrossRevenuePerCycle > prevGross, $"GrossRevenuePerCycle must increase strictly at '{spec.StoreId}'.");
                Assert.True(spec.SafeCapacity >= prevSafeCap, $"SafeCapacity must not decrease at '{spec.StoreId}'.");

                prevBuyPrice = spec.BuyPrice;
                prevCycleDays = spec.StockCycleInGameDays;
                prevGross = spec.GrossRevenuePerCycle;
                prevSafeCap = spec.SafeCapacity;
            }
        }

        private static void HireBaselineCashiers(ShopBusinessService service, string storeId)
        {
            ShopBusinessRecord rec = service.GetRecord(storeId);
            Assert.NotNull(rec);
            rec.DayStaff = new ShopStaffMember
            {
                Id = "test_day",
                Name = "Kasir Siang",
                PedModelName = ShopClerkPolicy.DefaultClerkModelName,
                Tier = ShopStaffTier.Regular,
                Trait = ShopStaffTrait.None,
                Shift = ShopStaffShift.Day,
                DailyWage = 200
            };
            rec.NightStaff = new ShopStaffMember
            {
                Id = "test_night",
                Name = "Kasir Malam",
                PedModelName = ShopClerkPolicy.DefaultClerkModelName,
                Tier = ShopStaffTier.Regular,
                Trait = ShopStaffTrait.None,
                Shift = ShopStaffShift.Night,
                DailyWage = 240
            };
        }

        [Fact]
        public void HigherPricedStore_DepletesStockFasterAndEarnsMoreInSameDuration()
        {
            var ruralService = new ShopBusinessService();
            var urbanService = new ShopBusinessService();

            int bank = 500000;
            Assert.True(ruralService.TryBuyPermanent("ace_sandy", bank, (cost, _) => true, out _));
            Assert.True(urbanService.TryBuyPermanent("247_clinton", bank, (cost, _) => true, out _));
            HireBaselineCashiers(ruralService, "ace_sandy");
            HireBaselineCashiers(urbanService, "247_clinton");

            // Advance 12 in-game hours (half an in-game day).
            long halfDayMs = PropertyLabels.InGameDayRealMs / 2;
            ruralService.AdvanceActivePlayTime(halfDayMs);
            urbanService.AdvanceActivePlayTime(halfDayMs);

            ShopBusinessRecord rural = ruralService.GetRecord("ace_sandy");
            ShopBusinessRecord urban = urbanService.GetRecord("247_clinton");

            Assert.True(urban.StockPercent < rural.StockPercent, "More expensive urban store should burn stock faster.");
            Assert.True(urban.SafeCash > rural.SafeCash * 4, "More expensive urban store should generate substantially more safe revenue.");
        }

        [Fact]
        public void Lease_Renew_AndUpgradeToPermanent_ApplyRebateAndRemoveFranchiseCut()
        {
            var service = new ShopBusinessService();
            ShopBusinessSpec spec = service.GetSpec("ltd_grove");
            int bank = 200000;

            // 1. Initial lease
            bool leased = service.TryLeaseOrRenew("ltd_grove", bank, (cost, _) => { bank -= cost; return true; }, out _);
            Assert.True(leased);
            Assert.Equal(ShopBusinessStatus.Leased, service.GetStatus("ltd_grove"));
            Assert.Equal(200000 - spec.WeeklyLeasePrice, bank);
            Assert.Equal(100f, service.GetRecord("ltd_grove").StockPercent, 2);
            HireBaselineCashiers(service, "ltd_grove");
            service.GetRecord("ltd_grove").DayStaff.DailyWage = 0; // isolate franchise revenue assertion from daily wages
            service.GetRecord("ltd_grove").NightStaff.DailyWage = 0;

            // 2. Advance half a cycle under lease -> applies 15% franchise cut via discrete customer sales
            service.AdvanceActivePlayTime(spec.StockCycleMs / 2);
            int leasedHalfRev = service.GetRecord("ltd_grove").SafeCash;
            int expectedLeasedHalf = spec.GetEffectiveRevenuePerCycle(isOwned: false) / 2;
            Assert.InRange(leasedHalfRev, expectedLeasedHalf - 120, expectedLeasedHalf + 120);

            // 3. Renew lease (+7 days) preserves stock and safe cash
            float stockBeforeRenew = service.GetRecord("ltd_grove").StockPercent;
            bool renewed = service.TryLeaseOrRenew("ltd_grove", bank, (cost, _) => { bank -= cost; return true; }, out _);
            Assert.True(renewed);
            Assert.Equal(stockBeforeRenew, service.GetRecord("ltd_grove").StockPercent, 2);

            // 4. Upgrade to permanent ownership applies 50% weekly lease rebate and preserves stock & safe
            int bankBeforeUpgrade = bank;
            bool upgraded = service.TryBuyPermanent("ltd_grove", bank, (cost, _) => { bank -= cost; return true; }, out _);
            Assert.True(upgraded);
            Assert.Equal(ShopBusinessStatus.Owned, service.GetStatus("ltd_grove"));
            Assert.Equal(bankBeforeUpgrade - spec.UpgradeFromLeasePrice, bank);
            Assert.Equal(leasedHalfRev, service.GetRecord("ltd_grove").SafeCash);
            Assert.Equal(0L, service.GetRecord("ltd_grove").RemainingLeaseMs);
        }

        [Fact]
        public void RestockAndSafeCollection_WorkProportionallyAndResetAlerts()
        {
            var service = new ShopBusinessService();
            ShopBusinessSpec spec = service.GetSpec("247_innocence");
            int bank = 300000;
            Assert.True(service.TryBuyPermanent("247_innocence", bank, (cost, _) => { bank -= cost; return true; }, out _));
            HireBaselineCashiers(service, "247_innocence");

            // Advance 85% of a cycle -> triggers LowStock (<= 20%)
            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime((long)(spec.StockCycleMs * 0.85), events);
            Assert.Contains(events, e => e.StoreId == "247_innocence" && e.Kind == ShopBusinessTickEventKind.LowStock);

            // Order courier restock -> restores to 100%
            bool restocked = service.TryOrderRestock("247_innocence", bank, (cost, _) => { bank -= cost; return true; }, out int restockCost, out _);
            Assert.True(restocked);
            Assert.True(restockCost > 0 && restockCost <= spec.RestockFullCost);
            Assert.Equal(100f, service.GetRecord("247_innocence").StockPercent, 2);
            Assert.False(service.GetRecord("247_innocence").SentLowStockAlert);

            // Collect safe -> transfers all safe cash to bank
            int expectedSafe = service.GetRecord("247_innocence").SafeCash;
            Assert.True(expectedSafe > 0);
            bool collected = service.TryCollectSafe("247_innocence", (amt, _) => { bank += amt; return true; }, out int collectedAmt, out _);
            Assert.True(collected);
            Assert.Equal(expectedSafe, collectedAmt);
            Assert.Equal(0, service.GetRecord("247_innocence").SafeCash);
        }

        [Fact]
        public void LeaseExpiry_SettlesRemainingSafeCashAndRevertsStoreToAvailable()
        {
            var service = new ShopBusinessService();
            ShopBusinessSpec spec = service.GetSpec("ace_sandy");
            Assert.True(service.TryLeaseOrRenew("ace_sandy", 50000, (_, __) => true, out _));
            HireBaselineCashiers(service, "ace_sandy");

            var events = new List<ShopBusinessTickEvent>();
            // Advance full 7-day lease duration
            service.AdvanceActivePlayTime(ShopBusinessSpec.DefaultLeaseDurationMs, events);

            Assert.Equal(ShopBusinessStatus.Available, service.GetStatus("ace_sandy"));
            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.LeaseExpired && e.SettledSafeCash > 0);
            Assert.Equal(0, service.GetRecord("ace_sandy").SafeCash);
        }

        [Fact]
        public void ShopBusinessStore_PersistsRoundTripAndIgnoredByProfileStoreListProfiles()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov-biz-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var profileStore = new ProfileStore(tempDir);
                profileStore.SaveProfile(new CharacterProfile { Id = "biz-owner", Name = "Biz Owner", BankBalance = 100000 });

                var bizStore = new ShopBusinessStore(tempDir);
                var service = new ShopBusinessService();
                Assert.True(service.TryBuyPermanent("247_clinton", 250000, (_, __) => true, out _));
                service.AdvanceActivePlayTime(PropertyLabels.InGameDayRealMs / 2);

                bizStore.Save("biz-owner", service.Export());

                // ProfileStore.ListProfiles must ignore <id>.businesses.json sidecar.
                IReadOnlyList<CharacterProfile> profiles = profileStore.ListProfiles();
                Assert.Single(profiles);
                Assert.Equal("biz-owner", profiles[0].Id);

                // Round-trip reload preserves status, stock, and safe cash.
                var reloaded = new ShopBusinessService();
                reloaded.Load(bizStore.Load("biz-owner"));
                Assert.Equal(ShopBusinessStatus.Owned, reloaded.GetStatus("247_clinton"));
                Assert.Equal(service.GetRecord("247_clinton").SafeCash, reloaded.GetRecord("247_clinton").SafeCash);
                Assert.Equal(service.GetRecord("247_clinton").StockPercent, reloaded.GetRecord("247_clinton").StockPercent, 2);

                Assert.True(bizStore.Delete("biz-owner"));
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
        public void Dynasty8Phone_BusinessTabSwitchesAndSetsStoreWaypoint()
        {
            var state = new PhoneState();
            state.Open(1000);
            // Navigate from Home index 0 -> index 3 (Property / Dynasty 8)
            state.NavigateDown();
            PhoneActionResult openDynasty8 = state.Activate();
            Assert.Equal(PhoneActionKind.UiClick, openDynasty8.Kind);
            Assert.Equal(PhoneScreen.PropertyList, state.CurrentScreen);
            Assert.Equal(0, state.PropertyTabIndex);

            // Switch to BISNIS RITEL tab with Right arrow
            state.NavigateRight();
            Assert.Equal(1, state.PropertyTabIndex);

            // Activate first business -> sets GPS waypoint to that store
            PhoneActionResult wp = state.Activate();
            Assert.Equal(PhoneActionKind.SetWaypoint, wp.Kind);
            Assert.Contains("Ace Liquor", wp.WaypointLabel, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void EvoBizPortal_ListsOnlyManagedStoresAndOpensRemotePortal_WhileDynasty8SetsWaypoint()
        {
            var service = new ShopBusinessService();
            Assert.True(service.TryBuyPermanent("247_clinton", 500_000, (_, __) => true, out _));
            Assert.True(service.TryLeaseOrRenew("ltd_grove", 100_000, (_, __) => true, out _));

            var state = new PhoneState
            {
                BusinessStatusResolver = id => service.GetStatus(id)
            };
            state.Open(1000);

            // Navigate to EvoBiz (row 1, col 2 = index 5)
            state.NavigateDown();   // 0 -> 3 (Dynasty 8)
            state.NavigateRight();  // 3 -> 4 (Kontak)
            state.NavigateRight();  // 4 -> 5 (EvoBiz)
            Assert.Equal((int)PhoneAppId.RetailPortal, state.HomeSelectedIndex);

            PhoneActionResult openPortal = state.Activate();
            Assert.Equal(PhoneActionKind.UiClick, openPortal.Kind);
            Assert.Equal(PhoneScreen.RetailPortal, state.CurrentScreen);
            Assert.Equal(2, state.GetManagedBusinesses(service).Count);

            // First managed store (Owned) -> opens remote portal
            PhoneActionResult first = state.Activate();
            Assert.Equal(PhoneActionKind.OpenBusinessRemotePortal, first.Kind);
            Assert.Equal("247_clinton", first.PropertyId);

            // Second managed store (Leased) -> opens remote portal
            state.NavigateDown();
            PhoneActionResult second = state.Activate();
            Assert.Equal(PhoneActionKind.OpenBusinessRemotePortal, second.Kind);
            Assert.Equal("ltd_grove", second.PropertyId);

            // Going back returns to Home, and Dynasty 8 BISNIS RITEL still sets GPS waypoint
            state.GoBack(1200);
            Assert.Equal(PhoneScreen.Home, state.CurrentScreen);
            state.NavigateLeft(); // 5 -> 4
            state.NavigateLeft(); // 4 -> 3 (Dynasty 8)
            state.Activate();
            state.NavigateRight(); // BISNIS RITEL tab
            PhoneActionResult wp = state.Activate();
            Assert.Equal(PhoneActionKind.SetWaypoint, wp.Kind);
            Assert.False(string.IsNullOrWhiteSpace(wp.WaypointLabel));
        }

        [Fact]
        public void DepotCatalog_AllValidAndSelectsReasonableDepotForEveryRetailStore()
        {
            Assert.True(ShopDepotCatalog.All.Count >= 5);
            for (int i = 0; i < ShopDepotCatalog.All.Count; i++)
            {
                Assert.True(ShopDepotCatalog.All[i].IsValid());
            }

            for (int i = 0; i < ShopCatalog.DefaultLocations.Count; i++)
            {
                ShopLocation store = ShopCatalog.DefaultLocations[i];
                ShopDepotLocation depot = ShopDepotCatalog.SelectDepotForStore(store);
                Assert.NotNull(depot);
                float dist = depot.DistanceTo(store.CounterX, store.CounterY, store.CounterZ);
                Assert.True(dist >= 400f, $"Depot '{depot.Id}' too close ({dist}m) to '{store.Id}'.");
            }
        }

        [Fact]
        public void SelfRestock_Applies50PercentDiscountAndAwardsEmergencyBonusOnDelivery()
        {
            var service = new ShopBusinessService();
            ShopBusinessSpec spec = service.GetSpec("247_clinton");
            int bank = 300000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            HireBaselineCashiers(service, "247_clinton");

            // Burn ~50% stock
            service.AdvanceActivePlayTime(spec.StockCycleMs / 2);
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            int courierCost = spec.ComputeRestockCost(rec.StockPercent);

            Assert.True(service.CanStartSelfRestock("247_clinton", out int wholesaleCost, out bool isEmergency, out _));
            Assert.False(isEmergency);
            Assert.True(wholesaleCost > 0 && wholesaleCost <= (courierCost / 2) + 2);

            // Trigger EmergencySupply event and complete self-restock delivery
            Assert.True(service.TryTriggerOperationalEvent("247_clinton", ShopOperationalEventKind.EmergencySupply, forceReplace: true));
            Assert.True(service.HasEmergencySupplyFor("247_clinton"));

            int bankBeforeCargo = bank;
            Assert.True(service.TryChargeWholesaleCargo("247_clinton", wholesaleCost, bank, (c, _) => { bank -= c; return true; }, out _));
            Assert.Equal(bankBeforeCargo - wholesaleCost, bank);

            int safeBeforeDelivery = rec.SafeCash;
            Assert.True(service.CompleteSelfRestockDelivery("247_clinton", out int bonus, out _));
            Assert.Equal(100f, rec.StockPercent, 2);
            Assert.True(bonus > 0);
            Assert.Equal(safeBeforeDelivery + bonus, rec.SafeCash);
            Assert.Null(service.ActiveOperationalEvent);
        }

        [Fact]
        public void EmergencySupplyEvent_ExpiryReducesStockAndClearsEvent()
        {
            var service = new ShopBusinessService();
            Assert.True(service.TryBuyPermanent("ltd_grove", 200000, (_, __) => true, out _));
            HireBaselineCashiers(service, "ltd_grove");
            Assert.True(service.TryTriggerOperationalEvent("ltd_grove", ShopOperationalEventKind.EmergencySupply));

            float stockBefore = service.GetRecord("ltd_grove").StockPercent;
            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(ShopBusinessEventRules.EmergencySupplyDurationMs, events);

            Assert.Null(service.ActiveOperationalEvent);
            Assert.Contains(events, e => e.StoreId == "ltd_grove" && e.Kind == ShopBusinessTickEventKind.EmergencySupplyExpired);
            Assert.True(service.GetRecord("ltd_grove").StockPercent <= stockBefore - ShopBusinessEventRules.EmergencyFailStockLossPercent + 0.01f);
        }

        [Fact]
        public void ThiefDisturbanceEvent_ResolveAwardsTierSecurityBonusAndExpiryStealsSafeShare()
        {
            // 1) Resolve path: awards Tier 3 security bonus ($3,000) to Maze Bank
            var service1 = new ShopBusinessService();
            int bank = 300000;
            Assert.True(service1.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            Assert.True(service1.TryTriggerOperationalEvent("247_clinton", ShopOperationalEventKind.ThiefDisturbance));

            int bankBeforeReward = bank;
            Assert.True(service1.TryResolveThiefDisturbance("247_clinton", (amt, _) => { bank += amt; return true; }, out int reward, out _));
            Assert.Equal(3000, reward);
            Assert.Equal(bankBeforeReward + 3000, bank);
            Assert.Null(service1.ActiveOperationalEvent);

            // 2) Expiry path: steals reduced safe share and puts duty cashier on trauma leave
            var service2 = new ShopBusinessService();
            Assert.True(service2.TryBuyPermanent("247_clinton", 300000, (_, __) => true, out _));
            HireBaselineCashiers(service2, "247_clinton");
            service2.AdvanceActivePlayTime(PropertyLabels.InGameDayRealMs / 2); // build up safe cash
            int safeBeforeThief = service2.GetRecord("247_clinton").SafeCash;
            Assert.True(safeBeforeThief > 1000);

            Assert.True(service2.TryTriggerOperationalEvent("247_clinton", ShopOperationalEventKind.ThiefDisturbance, forceReplace: true));
            var events = new List<ShopBusinessTickEvent>();
            service2.AdvanceActivePlayTime(ShopBusinessEventRules.ThiefDisturbanceDurationMs, events, liveVisualStoreId: "247_clinton");

            Assert.Null(service2.ActiveOperationalEvent);
            ShopBusinessTickEvent expired = Assert.Single(events, e => e.Kind == ShopBusinessTickEventKind.ThiefDisturbanceExpired);
            Assert.True(expired.SettledSafeCash > 0);
            Assert.True(service2.GetRecord("247_clinton").SafeCash < safeBeforeThief);
        }

        [Fact]
        public void OperationalEvents_AutoTriggerAfterDelayWithSingleActiveEventCap()
        {
            var service = new ShopBusinessService();
            Assert.True(service.TryBuyPermanent("ace_sandy", 100000, (_, __) => true, out _));
            Assert.Null(service.ActiveOperationalEvent);

            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(ShopBusinessEventRules.FirstEventDelayMs, events, new Random(42));

            Assert.NotNull(service.ActiveOperationalEvent);
            Assert.Contains(events, e =>
                e.Kind == ShopBusinessTickEventKind.EmergencySupplyStarted
                || e.Kind == ShopBusinessTickEventKind.ThiefDisturbanceStarted);

            // Second manual trigger while an event is active must be rejected
            Assert.False(service.TryTriggerOperationalEvent("ace_sandy", ShopOperationalEventKind.EmergencySupply));
        }

        [Fact]
        public void TrafficBands_PeakGeneratesMoreSalesThanQuietAndNoPerSecondDrip()
        {
            Assert.Equal(ShopTrafficBand.Quiet, ShopBusinessTraffic.GetBandForHour(3));
            Assert.Equal(ShopTrafficBand.Peak, ShopBusinessTraffic.GetBandForHour(18));
            Assert.Equal(ShopTrafficBand.Normal, ShopBusinessTraffic.GetBandForHour(15));

            var peakSvc = new ShopBusinessService();
            var quietSvc = new ShopBusinessService();
            Assert.True(peakSvc.TryBuyPermanent("247_clinton", 300000, (_, __) => true, out _));
            Assert.True(quietSvc.TryBuyPermanent("247_clinton", 300000, (_, __) => true, out _));
            HireBaselineCashiers(peakSvc, "247_clinton");
            HireBaselineCashiers(quietSvc, "247_clinton");

            // Short 1-second tick must NOT drip arcade dollars every second
            peakSvc.AdvanceActivePlayTime(1000L, inGameHour: 18);
            Assert.Equal(0, peakSvc.GetRecord("247_clinton").SafeCash);

            // Over 10 real minutes, Peak (18:00) must earn substantially more than Quiet (03:00)
            long tenMinMs = 10L * 60L * 1000L;
            peakSvc.AdvanceActivePlayTime(tenMinMs, rng: new Random(10), inGameHour: 18);
            quietSvc.AdvanceActivePlayTime(tenMinMs, rng: new Random(10), inGameHour: 3);

            int peakSafe = peakSvc.GetRecord("247_clinton").SafeCash;
            int quietSafe = quietSvc.GetRecord("247_clinton").SafeCash;
            Assert.True(peakSafe > quietSafe * 3, $"Peak safe (${peakSafe}) should greatly exceed Quiet safe (${quietSafe}).");
        }

        [Fact]
        public void LiveVisualStore_PausesBackgroundSalesAndCreditsOnlyOnCustomerCheckout()
        {
            var service = new ShopBusinessService();
            Assert.True(service.TryBuyPermanent("247_clinton", 300000, (_, __) => true, out _));
            HireBaselineCashiers(service, "247_clinton");

            // Background ticks must pause sales while store is driven by live on-site NPC shoppers
            service.AdvanceActivePlayTime(5L * 60L * 1000L, inGameHour: 18, liveVisualStoreId: "247_clinton");
            Assert.Equal(0, service.GetRecord("247_clinton").SafeCash);
            Assert.Equal(100f, service.GetRecord("247_clinton").StockPercent, 2);

            // Discrete NPC checkout credits safe and records last sale amount
            bool sold = service.RecordCustomerSale("247_clinton", 18, new Random(7), null, out int credited);
            Assert.True(sold);
            Assert.True(credited > 0);
            Assert.Equal(credited, service.GetRecord("247_clinton").SafeCash);
            Assert.Equal(credited, service.GetLastSaleAmount("247_clinton"));
            Assert.True(service.GetRecord("247_clinton").StockPercent < 100f);
        }

        [Fact]
        public void PerItemStock_PlayerPurchaseDepletesManagedAndNpcStoresAndRestocksOneByOne()
        {
            var service = new ShopBusinessService();

            // 1. Unmanaged NPC store starts full, depletes on player purchase, blocks over-buying, and gently auto-refills
            int npcWater = service.GetItemStock("ace_sandy", ShopBrand.AceLiquor, "water", out int npcCap);
            Assert.Equal(npcCap, npcWater);
            Assert.True(service.TryConsumeItemStockForPlayerPurchase("ace_sandy", ShopBrand.AceLiquor, "water", npcCap, npcCap * 5));
            Assert.Equal(0, service.GetItemStock("ace_sandy", ShopBrand.AceLiquor, "water", out _));
            Assert.False(service.TryConsumeItemStockForPlayerPurchase("ace_sandy", ShopBrand.AceLiquor, "water", 1, 5));

            service.AdvanceActivePlayTime(ShopBusinessService.NpcStoreAutoRestockIntervalMs * 2);
            Assert.Equal(2, service.GetItemStock("ace_sandy", ShopBrand.AceLiquor, "water", out _));

            // 2. Player-managed store tracks per-item stock, credits safe on purchase, and restocks 1-by-1
            int bank = 300000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            int startBurger = service.GetItemStock("247_clinton", ShopBrand.Store247, "burger", out int burgerCap);
            Assert.Equal(burgerCap, startBurger);

            Assert.True(service.TryConsumeItemStockForPlayerPurchase("247_clinton", ShopBrand.Store247, "burger", 5, 5 * 18));
            Assert.Equal(burgerCap - 5, service.GetItemStock("247_clinton", ShopBrand.Store247, "burger", out _));
            Assert.Equal(90, service.GetRecord("247_clinton").SafeCash);
            Assert.True(service.GetRecord("247_clinton").StockPercent < 100f);

            // 3. Restock only burger back to full capacity via 2-phase courier flow
            var burgerCart = new[] { new ShopItemStockEntry("burger", 5) };
            bool chargedBurger = service.TryChargeCourierRestockCart(
                "247_clinton",
                burgerCart,
                bank,
                (c, _) => { bank -= c; return true; },
                out int chargedUnits,
                out int cost,
                out _);
            Assert.True(chargedBurger);
            Assert.Equal(5, chargedUnits);
            Assert.True(cost > 0);
            Assert.True(service.CompleteCourierRestockDelivery("247_clinton", burgerCart, out int added, out _, out _));
            Assert.Equal(5, added);
            Assert.Equal(burgerCap, service.GetItemStock("247_clinton", ShopBrand.Store247, "burger", out _));
            Assert.Equal(100f, service.GetRecord("247_clinton").StockPercent, 2);
        }

        [Fact]
        public void PerItemStock_PersistsThroughExportAndLoadRoundTrip()
        {
            var service = new ShopBusinessService();
            Assert.True(service.TryBuyPermanent("ltd_grove", 150000, (_, __) => true, out _));
            Assert.True(service.TryConsumeItemStockForPlayerPurchase("ltd_grove", ShopBrand.LtdGasoline, "snack", 7, 56));
            int expectedSnack = service.GetItemStock("ltd_grove", ShopBrand.LtdGasoline, "snack", out _);

            ProfileBusinessesData exported = service.Export();
            var reloaded = new ShopBusinessService();
            reloaded.Load(exported);

            Assert.Equal(expectedSnack, reloaded.GetItemStock("ltd_grove", ShopBrand.LtdGasoline, "snack", out _));
            Assert.Equal(service.GetRecord("ltd_grove").StockPercent, reloaded.GetRecord("ltd_grove").StockPercent, 2);
        }

        [Fact]
        public void RestockCart_CourierAndSelfDeliveryApplyExactCartItemsAndDiscounts()
        {
            var service = new ShopBusinessService();
            int bank = 300000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));

            int waterCap = 0;
            int coffeeCap = 0;
            int startWater = service.GetItemStock("247_clinton", ShopBrand.Store247, "water", out waterCap);
            int startCoffee = service.GetItemStock("247_clinton", ShopBrand.Store247, "coffee", out coffeeCap);
            Assert.Equal(waterCap, startWater);
            Assert.Equal(coffeeCap, startCoffee);

            Assert.True(service.TryConsumeItemStockForPlayerPurchase("247_clinton", ShopBrand.Store247, "water", 10, 50));
            Assert.True(service.TryConsumeItemStockForPlayerPurchase("247_clinton", ShopBrand.Store247, "coffee", 8, 80));

            // 1. Courier cart restock for partial quantities
            var courierCart = new[]
            {
                new ShopItemStockEntry("water", 4),
                new ShopItemStockEntry("coffee", 3),
            };
            int expectedCourierCost = service.ComputeCartRestockCost("247_clinton", courierCart, selfDelivery: false, out int validUnits);
            Assert.Equal(7, validUnits);
            Assert.True(expectedCourierCost > 0);

            int bankBefore = bank;
            Assert.True(service.TryChargeCourierRestockCart(
                "247_clinton",
                courierCart,
                bank,
                (c, _) => { bank -= c; return true; },
                out int chargedUnits,
                out int paidCost,
                out _));
            Assert.Equal(7, chargedUnits);
            Assert.Equal(expectedCourierCost, paidCost);
            Assert.Equal(bankBefore - expectedCourierCost, bank);
            Assert.True(service.CompleteCourierRestockDelivery("247_clinton", courierCart, out int addedUnits, out _, out _));
            Assert.Equal(7, addedUnits);
            Assert.Equal(waterCap - 6, service.GetItemStock("247_clinton", ShopBrand.Store247, "water", out _));
            Assert.Equal(coffeeCap - 5, service.GetItemStock("247_clinton", ShopBrand.Store247, "coffee", out _));

            // 2. Self-delivery vs Courier use the same wholesale goods price; courier adds 15% fee (min $50)
            var selfCart = new[]
            {
                new ShopItemStockEntry("water", 6),
            };
            int selfCost = service.ComputeCartRestockCost("247_clinton", selfCart, selfDelivery: true, out int selfValidUnits, out int selfGoods, out int selfFee);
            int courierCost = service.ComputeCartRestockCost("247_clinton", selfCart, selfDelivery: false, out _, out int courierGoods, out int courierFee);
            Assert.Equal(6, selfValidUnits);
            Assert.Equal(selfGoods, courierGoods);
            Assert.Equal(0, selfFee);
            Assert.Equal(selfGoods, selfCost);
            Assert.Equal(ShopBusinessEventRules.MinCourierDeliveryFee, courierFee);
            Assert.Equal(courierGoods + courierFee, courierCost);

            // Larger cart triggers 15% courier fee above the $50 minimum
            var bigCart = new[]
            {
                new ShopItemStockEntry("coffee", 100),
            };
            int bigCourierTotal = service.ComputeCartRestockCost("247_clinton", bigCart, selfDelivery: false, out _, out int bigGoods, out int bigFee);
            Assert.True(bigFee > ShopBusinessEventRules.MinCourierDeliveryFee);
            Assert.Equal((int)Math.Round(bigGoods * ShopBusinessEventRules.CourierDeliveryFeeRate), bigFee);
            Assert.Equal(bigGoods + bigFee, bigCourierTotal);

            Assert.True(service.CompleteSelfRestockDelivery("247_clinton", out _, out _, selfCart));
            Assert.Equal(waterCap, service.GetItemStock("247_clinton", ShopBrand.Store247, "water", out _));
            // Coffee was not in selfCart, so it remains unchanged
            Assert.Equal(coffeeCap - 5, service.GetItemStock("247_clinton", ShopBrand.Store247, "coffee", out _));
        }

        [Fact]
        public void WarehouseStash_SyncsCatalogItemsBidirectionallyAndPreservesPersonalNonCatalogItems()
        {
            var service = new ShopBusinessService();
            int bank = 300000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));

            StashContainerData warehouse = service.GetOrCreateWarehouseStash("247_clinton");
            Assert.NotNull(warehouse);
            Assert.True(warehouse.Items.Count >= 14);

            // 1. Store a personal non-catalog item (pistol with serial & ammo) in the warehouse
            var pistolDef = new EvoV.Inventory.ItemDef { Name = "pistol", Label = "Pistol", Unique = true, MaxStack = 1, WeightGrams = 1100f };
            Assert.True(warehouse.AddItem(pistolDef, 1, _ => 1100f, serial: "SER-999", ammo: 24));
            Assert.True(service.SyncFromWarehouseStash("247_clinton"));

            // 2. Player takes all 'water' out of warehouse manually -> store stock drops to 0
            int waterSlot = -1;
            int waterQty = 0;
            for (int i = 0; i < warehouse.Items.Count; i++)
            {
                if (warehouse.Items[i].DefName == "water")
                {
                    waterSlot = warehouse.Items[i].Slot;
                    waterQty = warehouse.Items[i].Amount;
                    break;
                }
            }
            Assert.True(waterSlot >= 0 && waterQty > 0);
            Assert.Equal(waterQty, warehouse.RemoveFromSlot(waterSlot, waterQty));
            Assert.True(service.SyncFromWarehouseStash("247_clinton"));
            Assert.Equal(0, service.GetItemStock("247_clinton", ShopBrand.Store247, "water", out _));
            Assert.True(service.GetRecord("247_clinton").StockPercent < 100f);

            // 3. NPC sales & restock cart update warehouse catalog stacks without touching the personal pistol
            var rng = new Random(42);
            service.RecordCustomerSale("247_clinton", 14, rng, null, out _);
            var waterCart = new[] { new ShopItemStockEntry("water", 5) };
            Assert.True(service.TryChargeCourierRestockCart(
                "247_clinton",
                waterCart,
                bank,
                (c, _) => { bank -= c; return true; },
                out _,
                out _,
                out _));
            Assert.True(service.CompleteCourierRestockDelivery("247_clinton", waterCart, out int added, out _, out _));
            Assert.Equal(5, added);
            Assert.Equal(5, service.GetItemStock("247_clinton", ShopBrand.Store247, "water", out _));

            // 4. Export & reload preserves both synced retail water (5) and personal pistol (SER-999, ammo 24)
            ProfileBusinessesData exported = service.Export();
            var reloaded = new ShopBusinessService();
            reloaded.Load(exported);

            Assert.Equal(5, reloaded.GetItemStock("247_clinton", ShopBrand.Store247, "water", out _));
            StashContainerData reloadedWarehouse = reloaded.GetOrCreateWarehouseStash("247_clinton");
            Assert.NotNull(reloadedWarehouse);
            EvoV.Inventory.InventoryItem savedPistol = reloadedWarehouse.Items.Find(x => x.DefName == "pistol");
            Assert.NotNull(savedPistol);
            Assert.Equal("SER-999", savedPistol.Serial);
            Assert.Equal(24, savedPistol.Ammo);
        }

        [Fact]
        public void WarehouseRestock_AllowsExceedingLegacyPerItemCapAndEnforcesWarehouseWeightLimit()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));

            var burgerDef = new EvoV.Inventory.ItemDef { Name = "burger", Label = "Burger", MaxStack = 9999, WeightGrams = 300f };
            Func<string, EvoV.Inventory.ItemDef> resolveDef = name =>
                string.Equals(name, "burger", StringComparison.OrdinalIgnoreCase)
                    ? burgerDef
                    : new EvoV.Inventory.ItemDef { Name = name, Label = name, MaxStack = 9999, WeightGrams = 200f };

            int beforeBurger = service.GetItemStock("247_clinton", ShopBrand.Store247, "burger", out int legacyCap);
            Assert.Equal(legacyCap, beforeBurger);

            // 1. Ordering +100 burgers beyond legacyCap succeeds when warehouse weight has room
            var bulkCart = new[] { new ShopItemStockEntry("burger", 100) };
            Assert.True(service.TryChargeCourierRestockCart(
                "247_clinton",
                bulkCart,
                bank,
                (c, _) => { bank -= c; return true; },
                out int chargedBulk,
                out _,
                out _,
                resolveDef));
            Assert.Equal(100, chargedBulk);
            Assert.True(service.CompleteCourierRestockDelivery("247_clinton", bulkCart, out int added, out _, out _));
            Assert.Equal(100, added);
            Assert.Equal(beforeBurger + 100, service.GetItemStock("247_clinton", ShopBrand.Store247, "burger", out _));

            // 2. Ordering an amount that exceeds warehouse MaxWeightKg is rejected without debiting bank
            int bankBeforeOverweight = bank;
            Assert.False(service.TryChargeCourierRestockCart(
                "247_clinton",
                new[] { new ShopItemStockEntry("burger", 5000) },
                bank,
                (c, _) => { bank -= c; return true; },
                out int addedOver,
                out _,
                out string errMsg,
                resolveDef));
            Assert.Equal(0, addedOver);
            Assert.Equal(bankBeforeOverweight, bank);
            Assert.Contains("gudang", errMsg, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void CourierRestock_TwoPhaseChargeAndHandoff_CommitsOnlyOnDelivery()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));

            Func<string, EvoV.Inventory.ItemDef> resolveDef = name =>
                new EvoV.Inventory.ItemDef { Name = name, Label = name, MaxStack = 9999, WeightGrams = 300f };

            int beforeBurger = service.GetItemStock("247_clinton", ShopBrand.Store247, "burger", out _);
            int bankBeforeOrder = bank;
            var cart = new[] { new ShopItemStockEntry("burger", 25) };

            // Phase 1: Upfront Maze Bank charge does NOT add stock until physical handoff
            Assert.True(service.TryChargeCourierRestockCart(
                "247_clinton",
                cart,
                bank,
                (c, _) => { bank -= c; return true; },
                out int chargedUnits,
                out int paidCost,
                out _,
                resolveDef));

            Assert.Equal(25, chargedUnits);
            Assert.True(paidCost > 0);
            Assert.Equal(bankBeforeOrder - paidCost, bank);
            Assert.Equal(beforeBurger, service.GetItemStock("247_clinton", ShopBrand.Store247, "burger", out _));

            // Phase 2: Completing physical handoff commits the ordered units to ItemStocks & WarehouseStash
            Assert.True(service.CompleteCourierRestockDelivery(
                "247_clinton",
                cart,
                out int deliveredUnits,
                out _,
                out _));

            Assert.Equal(25, deliveredUnits);
            Assert.Equal(beforeBurger + 25, service.GetItemStock("247_clinton", ShopBrand.Store247, "burger", out _));
            StashContainerData warehouse = service.GetOrCreateWarehouseStash("247_clinton");
            Assert.NotNull(warehouse);
            int stashBurgerCount = 0;
            for (int i = 0; i < warehouse.Items.Count; i++)
            {
                if (string.Equals(warehouse.Items[i].DefName, "burger", StringComparison.OrdinalIgnoreCase))
                {
                    stashBurgerCount += warehouse.Items[i].Amount;
                }
            }
            Assert.Equal(beforeBurger + 25, stashBurgerCount);
        }

        [Fact]
        public void StaffSystem_UnstaffedShiftStopsPassiveSales_AndHiringEnablesShiftSales()
        {
            var service = new ShopBusinessService();
            int bank = 300000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));

            // Unstaffed store produces zero passive sales during day or night
            Assert.False(service.HasActiveCashierAtHour("247_clinton", 14));
            service.AdvanceActivePlayTime(PropertyLabels.InGameDayRealMs / 2, inGameHour: 14);
            Assert.Equal(0, service.GetRecord("247_clinton").SafeCash);

            // Hire a Day cashier from generated applicant pool
            IReadOnlyList<ShopStaffApplicant> applicants = service.GetApplicants("247_clinton");
            Assert.Equal(ShopStaffCatalog.ApplicantPoolSize, applicants.Count);
            ShopStaffApplicant candidate = applicants[1]; // Regular tier
            Assert.True(service.TryHireApplicant("247_clinton", candidate.Id, ShopStaffShift.Day, bank, (c, _) => { bank -= c; return true; }, out _));

            // Day shift now active and generates sales, while Night shift remains closed
            Assert.True(service.HasActiveCashierAtHour("247_clinton", 14));
            Assert.False(service.HasActiveCashierAtHour("247_clinton", 2));

            service.AdvanceActivePlayTime(10L * 60L * 1000L, inGameHour: 2);
            Assert.Equal(0, service.GetRecord("247_clinton").SafeCash);

            service.AdvanceActivePlayTime(10L * 60L * 1000L, inGameHour: 14);
            Assert.True(service.GetRecord("247_clinton").SafeCash > 0);
        }

        [Fact]
        public void StaffSystem_DailyPayrollDeductsSafeFirst_ThenBank_AndResignsAfterTwoUnpaidDays()
        {
            var service = new ShopBusinessService();
            Assert.True(service.TryBuyPermanent("ace_sandy", 100000, (_, __) => true, out _));
            ShopBusinessRecord rec = service.GetRecord("ace_sandy");
            rec.DayStaff = new ShopStaffMember
            {
                Id = "staff_pay",
                Name = "Budi Santoso",
                PedModelName = ShopClerkPolicy.DefaultClerkModelName,
                Tier = ShopStaffTier.Regular,
                Trait = ShopStaffTrait.None,
                Shift = ShopStaffShift.Day,
                DailyWage = 300
            };
            // Keep stock at 0 so passive sales do not interfere with payroll test
            rec.StockPercent = 0f;
            rec.ItemStocks.Clear();
            rec.SafeCash = 100;

            int bank = 500;
            var events = new List<ShopBusinessTickEvent>();

            // Day 1: $100 from safe + $200 from Maze Bank -> paid cleanly (off-duty hour isolates payroll from random robbery trauma)
            service.AdvanceActivePlayTime(
                PropertyLabels.InGameDayRealMs,
                events,
                inGameHour: 2,
                debitBankForPayroll: (cost, _) =>
                {
                    if (bank < cost) return false;
                    bank -= cost;
                    return true;
                });
            Assert.Equal(0, rec.SafeCash);
            Assert.Equal(300, bank);
            Assert.Equal(0, rec.DayStaff.UnpaidDays);
            Assert.Equal(300, rec.LifetimeWagesPaid);

            // Day 2: Insufficient funds -> UnpaidDays = 1 + warning event
            bank = 50;
            events.Clear();
            service.AdvanceActivePlayTime(
                PropertyLabels.InGameDayRealMs,
                events,
                inGameHour: 2,
                debitBankForPayroll: (cost, _) => false);
            Assert.NotNull(rec.DayStaff);
            Assert.Equal(1, rec.DayStaff.UnpaidDays);
            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.StaffPayrollUnpaid);

            // Day 3: Second consecutive unpaid day -> cashier resigns automatically
            events.Clear();
            service.AdvanceActivePlayTime(
                PropertyLabels.InGameDayRealMs,
                events,
                inGameHour: 2,
                debitBankForPayroll: (cost, _) => false);
            Assert.Null(rec.DayStaff);
            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.StaffResigned);
        }

        [Fact]
        public void StaffSystem_ThiefExpiry_ReducesSafeLossBySecurityAndTriggersTraumaLeave()
        {
            var service = new ShopBusinessService();
            Assert.True(service.TryBuyPermanent("247_clinton", 300000, (_, __) => true, out _));
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            rec.DayStaff = new ShopStaffMember
            {
                Id = "staff_sec",
                Name = "Nadia Kusuma",
                PedModelName = "a_f_y_business_01",
                Tier = ShopStaffTier.Senior,
                Trait = ShopStaffTrait.Vigilant,
                Shift = ShopStaffShift.Day,
                DailyWage = 500
            };
            rec.SafeCash = 10000;
            rec.StockPercent = 0f;
            rec.ItemStocks.Clear();

            Assert.True(service.TryTriggerOperationalEvent("247_clinton", ShopOperationalEventKind.ThiefDisturbance, forceReplace: true));
            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(ShopBusinessEventRules.ThiefDisturbanceDurationMs, events, inGameHour: 14);

            // Senior (65%) + Vigilant (20%) = 85% reduction on 25% thief loss -> ~3.75% stolen (~$375 instead of $2,500)
            ShopBusinessTickEvent thiefExpired = Assert.Single(events, e => e.Kind == ShopBusinessTickEventKind.ThiefDisturbanceExpired);
            Assert.True(thiefExpired.SettledSafeCash < 500, $"Expected heavy security reduction, got ${thiefExpired.SettledSafeCash}");

            // Vigilant cashier takes shorter 1-day trauma leave and pauses duty until recovered
            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.StaffTraumaLeaveStarted);
            Assert.True(rec.DayStaff.IsOnTraumaLeave);
            Assert.False(service.HasActiveCashierAtHour("247_clinton", 14));

            events.Clear();
            service.AdvanceActivePlayTime(ShopStaffCatalog.VigilantTraumaLeaveMs, events, inGameHour: 14);
            Assert.False(rec.DayStaff.IsOnTraumaLeave);
            Assert.True(service.HasActiveCashierAtHour("247_clinton", 14));
            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.StaffTraumaLeaveEnded);
        }

        [Fact]
        public void StaffSystem_PersistenceRoundTrip_PreservesAssignedStaffApplicantsAndWages()
        {
            var service = new ShopBusinessService();
            int bank = 300000;
            Assert.True(service.TryBuyPermanent("ltd_grove", bank, (c, _) => { bank -= c; return true; }, out _));
            IReadOnlyList<ShopStaffApplicant> apps = service.GetApplicants("ltd_grove");
            Assert.True(service.TryHireApplicant("ltd_grove", apps[0].Id, ShopStaffShift.Day, bank, (c, _) => { bank -= c; return true; }, out _));
            string hiredName = service.GetAssignedStaff("ltd_grove", ShopStaffShift.Day).Name;
            string hiredModel = service.GetAssignedStaff("ltd_grove", ShopStaffShift.Day).PedModelName;

            ProfileBusinessesData exported = service.Export();
            var reloaded = new ShopBusinessService();
            reloaded.Load(exported);

            ShopStaffMember restored = reloaded.GetAssignedStaff("ltd_grove", ShopStaffShift.Day);
            Assert.NotNull(restored);
            Assert.Equal(hiredName, restored.Name);
            Assert.Equal(hiredModel, restored.PedModelName);
            Assert.Null(reloaded.GetAssignedStaff("ltd_grove", ShopStaffShift.Night));
            Assert.True(reloaded.GetApplicants("ltd_grove").Count > 0);
        }

        [Fact]
        public void FinancialSnapshot_TracksLeaseBuyTheftAndComputesDailyAndCycleProfit()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryLeaseOrRenew("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            HireBaselineCashiers(service, "247_clinton");

            ShopBusinessFinancialSnapshot leasedSnap = service.GetFinancialSnapshot("247_clinton");
            Assert.True(leasedSnap.IsLeased);
            Assert.False(leasedSnap.IsOwned);
            Assert.True(leasedSnap.EstDailyGrossRevenue > 0);
            Assert.True(leasedSnap.EstDailyFranchiseCut > 0);
            Assert.True(leasedSnap.DailyLeaseAmortized > 0);
            Assert.Equal(service.GetSpec("247_clinton").WeeklyLeasePrice, leasedSnap.LifetimeLeaseAndBuyCost);

            // Upgrade to permanent removes franchise cut & amortized lease and adds upgrade cost to lifetime capital
            int expectedCapital = service.GetSpec("247_clinton").WeeklyLeasePrice + service.GetSpec("247_clinton").UpgradeFromLeasePrice;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessFinancialSnapshot ownedSnap = service.GetFinancialSnapshot("247_clinton");
            Assert.True(ownedSnap.IsOwned);
            Assert.Equal(0, ownedSnap.EstDailyFranchiseCut);
            Assert.Equal(0, ownedSnap.DailyLeaseAmortized);
            Assert.Equal(expectedCapital, ownedSnap.LifetimeLeaseAndBuyCost);
            Assert.True(ownedSnap.EstDailyNetProfit > leasedSnap.EstDailyNetProfit);

            // Generate revenue and simulate theft loss, then verify round-trip persistence
            service.AdvanceActivePlayTime(PropertyLabels.InGameDayRealMs / 2);
            Assert.True(service.TryTriggerOperationalEvent("247_clinton", ShopOperationalEventKind.ThiefDisturbance, forceReplace: true));
            service.AdvanceActivePlayTime(ShopBusinessEventRules.ThiefDisturbanceDurationMs, liveVisualStoreId: "247_clinton");

            ShopBusinessFinancialSnapshot afterThief = service.GetFinancialSnapshot("247_clinton");
            Assert.True(afterThief.LifetimeRevenue > 0);
            Assert.True(afterThief.LifetimeTheftLoss > 0);

            ProfileBusinessesData exported = service.Export();
            var reloaded = new ShopBusinessService();
            reloaded.Load(exported);
            ShopBusinessFinancialSnapshot restored = reloaded.GetFinancialSnapshot("247_clinton");
            Assert.Equal(afterThief.LifetimeLeaseAndBuyCost, restored.LifetimeLeaseAndBuyCost);
            Assert.Equal(afterThief.LifetimeTheftLoss, restored.LifetimeTheftLoss);
            Assert.Equal(afterThief.LifetimeRevenue, restored.LifetimeRevenue);
        }

        [Fact]
        public void RetailCapacity_ScalesWithWarehouseWeight_AndComputesBalancedPerItemPercent()
        {
            foreach (ShopBusinessTier tier in new[] { ShopBusinessTier.Tier1Rural, ShopBusinessTier.Tier2Suburban, ShopBusinessTier.Tier3Urban })
            {
                float maxWarehouseKg = ShopItemStockCatalog.GetWarehouseMaxWeightKg(tier);
                float fullWeightKg = ShopItemStockCatalog.GetTotalFullStockWeightKg(tier);
                Assert.True(fullWeightKg > 0f);
                Assert.True(fullWeightKg <= maxWarehouseKg, $"Tier {tier} full stock weight {fullWeightKg:0.0} kg exceeded warehouse max {maxWarehouseKg:0.0} kg");
            }

            // Custom tighter warehouse limit must scale item capacities down proportionally
            float tightWarehouseKg = 80f;
            float tightFullKg = ShopItemStockCatalog.GetTotalFullStockWeightKg(ShopBusinessTier.Tier3Urban, tightWarehouseKg);
            Assert.True(tightFullKg <= tightWarehouseKg, $"Expected tight warehouse full weight <= {tightWarehouseKg} kg, got {tightFullKg:0.0} kg");

            // Balanced per-item average: emptying 1 heavy item (jerrycan) vs 1 light item (snack) yields identical %
            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            var missingHeavy = new List<ShopItemStockEntry>(offers.Count);
            var missingLight = new List<ShopItemStockEntry>(offers.Count);
            for (int i = 0; i < offers.Count; i++)
            {
                string name = offers[i].ItemName;
                int cap = ShopItemStockCatalog.GetRetailCapacity(name, ShopBusinessTier.Tier1Rural);
                missingHeavy.Add(new ShopItemStockEntry(name, string.Equals(name, "jerrycan", StringComparison.OrdinalIgnoreCase) ? 0 : cap));
                missingLight.Add(new ShopItemStockEntry(name, string.Equals(name, "snack", StringComparison.OrdinalIgnoreCase) ? 0 : cap));
            }

            float pctHeavy = ShopItemStockCatalog.ComputeRetailStockPercent(missingHeavy, ShopBusinessTier.Tier1Rural);
            float pctLight = ShopItemStockCatalog.ComputeRetailStockPercent(missingLight, ShopBusinessTier.Tier1Rural);
            float expectedPct = ((offers.Count - 1) / (float)offers.Count) * 100f;
            Assert.InRange(Math.Abs(pctHeavy - pctLight), 0f, 0.05f);
            Assert.InRange(Math.Abs(pctHeavy - expectedPct), 0f, 0.1f);
        }

        [Fact]
        public void LogisticsStaff_ManualDispatch_UnloadsCargoAndAppliesSeniorDiscount()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            rec.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_senior",
                Name = "Budi Santoso",
                PedModelName = "s_m_y_shop_mask",
                Tier = ShopStaffTier.Senior,
                Trait = ShopStaffTrait.FastScanner,
                Shift = ShopStaffShift.Logistics,
                DailyWage = 360
            };
            rec.AutoRestockEnabled = false;

            // Empty water & jerrycan so we have room to restock
            for (int i = 0; i < rec.ItemStocks.Count; i++)
            {
                rec.ItemStocks[i].Quantity = 0;
            }
            rec.StockPercent = 0f;
            rec.WarehouseStash.Items.Clear();

            // Overweight cart (> 160 kg for Senior) must be rejected
            var overweightCart = new List<ShopItemStockEntry> { new ShopItemStockEntry("jerrycan", 40) }; // 40 * 4.5 = 180 kg
            Assert.False(service.TryDispatchLogisticsRestockCart("247_clinton", overweightCart, bank, (c, _) => { bank -= c; return true; }, out _, out string overMsg));
            Assert.Contains("kapasitas", overMsg, StringComparison.OrdinalIgnoreCase);

            // Valid cart: 20 water (10 kg) + 10 jerrycan (45 kg) = 55 kg <= 160 kg, Senior gets 5% wholesale discount & $0 courier fee
            var validCart = new List<ShopItemStockEntry>
            {
                new ShopItemStockEntry("water", 20),
                new ShopItemStockEntry("jerrycan", 10)
            };
            int quotedCost = service.ComputeLogisticsCartRestockCost("247_clinton", validCart, out int validUnits, out int rawSub, out int disc, out float cartKg);
            Assert.Equal(30, validUnits);
            Assert.True(disc > 0);
            Assert.Equal(rawSub - disc, quotedCost);
            Assert.InRange(cartKg, 54.9f, 55.1f);

            int bankBefore = bank;
            Assert.True(service.TryDispatchLogisticsRestockCart("247_clinton", validCart, bank, (c, _) => { bank -= c; return true; }, out int paidCost, out _));
            Assert.Equal(quotedCost, paidCost);
            Assert.Equal(bankBefore - quotedCost, bank);
            Assert.True(rec.LogisticsTripRemainingMs > 0L);

            // Complete trip -> cargo is unloaded onto shelves and LogisticsRestockCompleted fires
            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(rec.LogisticsTripRemainingMs + 1000L, events);
            Assert.Equal(0L, rec.LogisticsTripRemainingMs);
            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.LogisticsRestockCompleted);
            Assert.Equal(20, service.GetItemStock("247_clinton", ShopBrand.Store247, "water", out _));
            Assert.Equal(10, service.GetItemStock("247_clinton", ShopBrand.Store247, "jerrycan", out _));
            Assert.Equal(1, rec.LogisticsStaff.LifetimeSalesHandled);
        }

        [Fact]
        public void LogisticsStaff_AutoRestock_TriggersOnLowStock_RespectsToggleAndPersists()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("ltd_grove", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("ltd_grove");
            rec.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_reg",
                Name = "Raka Pratama",
                PedModelName = "s_m_y_shop_mask",
                Tier = ShopStaffTier.Regular,
                Trait = ShopStaffTrait.None,
                Shift = ShopStaffShift.Logistics,
                DailyWage = 200
            };
            rec.SafeCash = 2000;

            // Deplete all items to 0 so avg fill < 30%
            for (int i = 0; i < rec.ItemStocks.Count; i++)
            {
                rec.ItemStocks[i].Quantity = 0;
            }
            rec.StockPercent = 0f;
            rec.WarehouseStash.Items.Clear();

            // Disable auto-restock first -> nothing should trigger
            Assert.True(service.TryToggleAutoRestock("ltd_grove", out bool autoAfterOff, out _));
            Assert.False(autoAfterOff);
            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(5000L, events, debitBankForPayroll: (c, _) => { bank -= c; return true; });
            Assert.Equal(0L, rec.LogisticsTripRemainingMs);
            Assert.DoesNotContain(events, e => e.Kind == ShopBusinessTickEventKind.LogisticsRestockStarted);

            // Enable auto-restock -> triggers immediately, pays from SafeCash first
            Assert.True(service.TryToggleAutoRestock("ltd_grove", out bool autoAfterOn, out _));
            Assert.True(autoAfterOn);
            service.AdvanceActivePlayTime(5000L, events, debitBankForPayroll: (c, _) => { bank -= c; return true; });
            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.LogisticsRestockStarted);
            Assert.True(rec.LogisticsTripRemainingMs > 0L);
            Assert.True(rec.PendingLogisticsCargo.Count > 0);
            Assert.True(rec.SafeCash < 2000);

            // Verify persistence round-trip preserves in-flight trip, cargo, and toggle
            ProfileBusinessesData exported = service.Export();
            var reloaded = new ShopBusinessService();
            reloaded.Load(exported);
            ShopBusinessRecord restored = reloaded.GetRecord("ltd_grove");
            Assert.NotNull(restored.LogisticsStaff);
            Assert.Equal("Raka Pratama", restored.LogisticsStaff.Name);
            Assert.True(restored.AutoRestockEnabled);
            Assert.Equal(rec.LogisticsTripRemainingMs, restored.LogisticsTripRemainingMs);
            Assert.Equal(rec.PendingLogisticsCargo.Count, restored.PendingLogisticsCargo.Count);

            // Complete trip on reloaded service -> stock rises substantially
            var reloadEvents = new List<ShopBusinessTickEvent>();
            reloaded.AdvanceActivePlayTime(restored.LogisticsTripRemainingMs + 1000L, reloadEvents);
            Assert.Contains(reloadEvents, e => e.Kind == ShopBusinessTickEventKind.LogisticsRestockCompleted);
            Assert.True(restored.StockPercent > 20f);
        }

        [Fact]
        public void StaffCatalog_MatchesNameGenderToPedModelAndAutoCorrectsMismatch()
        {
            var rng = new Random(4242);
            for (int round = 0; round < 5; round++)
            {
                List<ShopStaffApplicant> applicants = ShopStaffCatalog.GenerateApplicants(ShopBusinessTier.Tier2Suburban, round, rng);
                Assert.NotEmpty(applicants);
                foreach (ShopStaffApplicant app in applicants)
                {
                    bool? inferredFemale = ShopStaffCatalog.InferGenderIsFemaleFromName(app.Name);
                    Assert.NotNull(inferredFemale);
                    Assert.Equal(inferredFemale.Value, ShopStaffCatalog.IsFemalePedModelName(app.PedModelName));
                }
            }

            string fixedFemale = ShopStaffCatalog.ResolveGenderMatchedPedModel("Maya Utami", "mp_m_shopkeep_01");
            Assert.True(ShopStaffCatalog.IsFemalePedModelName(fixedFemale));

            string fixedMale = ShopStaffCatalog.ResolveGenderMatchedPedModel("Budi Santoso", "a_f_y_business_01");
            Assert.False(ShopStaffCatalog.IsFemalePedModelName(fixedMale));
        }

        [Fact]
        public void CourierRestock_MarksDirtyAndReschedulesNextEventAfterEmergencySupply()
        {
            var service = new ShopBusinessService();
            string storeId = "247_clinton";
            int bank = 500000;
            Assert.True(service.TryBuyPermanent(storeId, bank, (cost, _) => { bank -= cost; return true; }, out _));
            HireBaselineCashiers(service, storeId);

            // Drain some stock so courier cart fits in warehouse, then trigger EmergencySupply
            service.AdvanceActivePlayTime(PropertyLabels.InGameDayRealMs / 2);
            Assert.True(service.TryTriggerOperationalEvent(storeId, ShopOperationalEventKind.EmergencySupply, forceReplace: true));
            Assert.True(service.HasEmergencySupplyFor(storeId));
            service.ClearDirty();

            var cart = new List<ShopItemStockEntry> { new ShopItemStockEntry("water", 5) };
            Assert.True(service.TryChargeCourierRestockCart(
                storeId,
                cart,
                bank,
                (cost, _) => { bank -= cost; return true; },
                out int chargedUnits,
                out int paidCost,
                out string chargeMsg), chargeMsg);
            Assert.Equal(5, chargedUnits);
            Assert.True(paidCost > 0);
            Assert.True(service.IsDirty);

            service.ClearDirty();
            Assert.True(service.CompleteCourierRestockDelivery(
                storeId,
                cart,
                out int addedUnits,
                out int emergencyBonus,
                out _));
            Assert.Equal(5, addedUnits);
            Assert.True(emergencyBonus > 0);
            Assert.True(service.IsDirty);
            Assert.Null(service.ActiveOperationalEvent);

            // Next tick must NOT immediately spawn a new operational event
            var tickEvents = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(1000L, tickEvents);
            Assert.Null(service.ActiveOperationalEvent);
            Assert.DoesNotContain(tickEvents, e =>
                e.Kind == ShopBusinessTickEventKind.EmergencySupplyStarted
                || e.Kind == ShopBusinessTickEventKind.ThiefDisturbanceStarted);
        }

        [Fact]
        public void LogisticsStaff_AutoRestock_SkipsWhenWarehouseSlotsAreFullWithPersonalItems()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("ltd_grove", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("ltd_grove");
            rec.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_full",
                Name = "Raka Pratama",
                PedModelName = "s_m_y_shop_mask",
                Tier = ShopStaffTier.Regular,
                Trait = ShopStaffTrait.None,
                Shift = ShopStaffShift.Logistics,
                DailyWage = 200
            };
            rec.SafeCash = 5000;
            rec.AutoRestockEnabled = true;

            // Empty all retail stocks and occupy every single warehouse slot with personal items
            for (int i = 0; i < rec.ItemStocks.Count; i++)
            {
                rec.ItemStocks[i].Quantity = 0;
            }
            rec.StockPercent = 0f;
            rec.WarehouseStash.Items.Clear();
            for (int slot = 0; slot < rec.WarehouseStash.MaxSlots; slot++)
            {
                rec.WarehouseStash.Items.Add(new EvoV.Inventory.InventoryItem
                {
                    DefName = "personal_junk_" + slot,
                    Slot = slot,
                    Amount = 1
                });
            }

            int bankBefore = bank;
            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(5000L, events, debitBankForPayroll: (c, _) => { bank -= c; return true; });

            Assert.Equal(0L, rec.LogisticsTripRemainingMs);
            Assert.Equal(5000, rec.SafeCash);
            Assert.Equal(bankBefore, bank);
            Assert.DoesNotContain(events, e => e.Kind == ShopBusinessTickEventKind.LogisticsRestockStarted);
        }

        [Fact]
        public void LogisticsStaff_UnloadPendingCargo_DoesNotDropPaidStockAboveShelfCap()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId("247_clinton");
            rec.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_cap",
                Name = "Raka Pratama",
                PedModelName = "s_m_y_shop_mask",
                Tier = ShopStaffTier.Regular,
                Trait = ShopStaffTrait.None,
                Shift = ShopStaffShift.Logistics,
                DailyWage = 200
            };

            int cap = ShopItemStockCatalog.GetRetailCapacity("water", spec.Tier, rec.WarehouseStash.MaxWeightKg);
            // Set water already at cap while a paid 15-unit logistics trip is finishing
            for (int i = 0; i < rec.ItemStocks.Count; i++)
            {
                if (string.Equals(rec.ItemStocks[i].ItemName, "water", StringComparison.OrdinalIgnoreCase))
                {
                    rec.ItemStocks[i].Quantity = cap;
                    break;
                }
            }

            rec.PendingLogisticsCargo = new List<ShopItemStockEntry> { new ShopItemStockEntry("water", 15) };
            rec.PendingLogisticsCost = 150;
            rec.LogisticsTripRemainingMs = 1000L;
            rec.LogisticsTripTotalMs = 1000L;

            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(1500L, events);

            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.LogisticsRestockCompleted);
            Assert.Equal(cap + 15, service.GetItemStock("247_clinton", ShopBrand.Store247, "water", out _));
        }

        [Fact]
        public void LogisticsStaff_ResignForUnpaidWages_ClearsPendingLogisticsState()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            rec.SafeCash = 0;
            rec.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_unpaid",
                Name = "Raka Pratama",
                PedModelName = "s_m_y_shop_mask",
                Tier = ShopStaffTier.Regular,
                Trait = ShopStaffTrait.None,
                Shift = ShopStaffShift.Logistics,
                DailyWage = 500,
                UnpaidDays = ShopStaffCatalog.MaxUnpaidDaysBeforeResign - 1
            };
            rec.PendingLogisticsCargo = new List<ShopItemStockEntry> { new ShopItemStockEntry("water", 10) };
            rec.PendingLogisticsCost = 1234;
            rec.PendingLogisticsWasAuto = true;
            rec.LogisticsTripRemainingMs = 60000L;
            rec.LogisticsTripTotalMs = 60000L;

            var events = new List<ShopBusinessTickEvent>();
            // Advance one full in-game day with failing bank debit so payroll triggers resign
            service.AdvanceActivePlayTime(
                PropertyLabels.InGameDayRealMs,
                events,
                debitBankForPayroll: (_, __) => false);

            Assert.Null(rec.LogisticsStaff);
            Assert.Equal(0, rec.PendingLogisticsCost);
            Assert.False(rec.PendingLogisticsWasAuto);
            Assert.Equal(0L, rec.LogisticsTripRemainingMs);
            Assert.Empty(rec.PendingLogisticsCargo);
            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.StaffResigned);
        }

        [Fact]
        public void LogisticsUnload_FullWarehouseSlots_RefundsUndeliveredCargoToSafe()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            rec.SafeCash = 0;

            // Clear all retail stock and fill every single warehouse slot with personal non-catalog items
            for (int i = 0; i < rec.ItemStocks.Count; i++)
            {
                rec.ItemStocks[i].Quantity = 0;
            }

            StashContainerData stash = service.GetOrCreateWarehouseStash("247_clinton");
            stash.Items.Clear();
            for (int slot = 0; slot < stash.MaxSlots; slot++)
            {
                stash.Items.Add(new InventoryItem
                {
                    DefName = "personal_gear_" + slot,
                    Slot = slot,
                    Amount = 1,
                    Serial = string.Empty,
                    Ammo = 0
                });
            }

            rec.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_full",
                Name = "Budi Santoso",
                PedModelName = "s_m_y_shop_mask",
                Tier = ShopStaffTier.Regular,
                Trait = ShopStaffTrait.None,
                Shift = ShopStaffShift.Logistics,
                DailyWage = 500
            };

            int expectedRefund = service.ComputeLogisticsCartRestockCost(
                "247_clinton",
                new List<ShopItemStockEntry> { new ShopItemStockEntry("water", 10) },
                out _, out _, out _, out _);

            rec.PendingLogisticsCargo = new List<ShopItemStockEntry> { new ShopItemStockEntry("water", 10) };
            rec.PendingLogisticsCost = expectedRefund;
            rec.LogisticsTripRemainingMs = 500L;
            rec.LogisticsTripTotalMs = 500L;

            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(1000L, events);

            // Paid goods that could not fit must be refunded to safe and not added as phantom stock
            Assert.Equal(expectedRefund, rec.SafeCash);
            Assert.Equal(0, service.GetItemStock("247_clinton", ShopBrand.Store247, "water", out _));
            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.LogisticsRestockCompleted && e.DetailText.Contains("direfund"));
        }

        [Fact]
        public void AutoRestock_AccountsForNonCatalogPersonalItemsWeightInWarehouse()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            rec.AutoRestockEnabled = true;
            rec.SafeCash = 100000;

            for (int i = 0; i < rec.ItemStocks.Count; i++)
            {
                rec.ItemStocks[i].Quantity = 0;
            }

            StashContainerData stash = service.GetOrCreateWarehouseStash("247_clinton");
            stash.Items.Clear();
            // Fill warehouse weight with heavy non-catalog personal items (1 slot, weight == MaxWeightKg)
            stash.Items.Add(new InventoryItem
            {
                DefName = "heavy_personal_crate",
                Slot = 0,
                Amount = 1,
                Serial = string.Empty,
                Ammo = 0
            });

            rec.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_weight",
                Name = "Andi Wijaya",
                PedModelName = "s_m_y_shop_mask",
                Tier = ShopStaffTier.Regular,
                Trait = ShopStaffTrait.None,
                Shift = ShopStaffShift.Logistics,
                DailyWage = 500
            };

            var heavyDef = new ItemDef
            {
                Name = "heavy_personal_crate",
                WeightGrams = stash.MaxWeightKg * 1000f
            };

            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(
                1000L,
                events,
                debitBankForPayroll: (_, __) => true,
                resolveItemDef: name => name == "heavy_personal_crate" ? heavyDef : null);

            // Because warehouse weight is already 100% used by personal items, auto-restock must NOT dispatch
            Assert.DoesNotContain(events, e => e.Kind == ShopBusinessTickEventKind.LogisticsRestockStarted);
            Assert.Equal(0L, rec.LogisticsTripRemainingMs);
            Assert.Equal(100000, rec.SafeCash);
        }

        [Fact]
        public void LoadAndReset_ClearsAutoRestockLowFundsNotifiedAcrossProfileSwitch()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord recA = service.GetRecord("247_clinton");
            recA.AutoRestockEnabled = true;
            recA.SafeCash = 0;
            for (int i = 0; i < recA.ItemStocks.Count; i++)
            {
                recA.ItemStocks[i].Quantity = 0;
            }
            service.GetOrCreateWarehouseStash("247_clinton").Items.Clear();

            recA.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_a",
                Name = "Staff A",
                PedModelName = "s_m_y_shop_mask",
                Tier = ShopStaffTier.Regular,
                Trait = ShopStaffTrait.None,
                Shift = ShopStaffShift.Logistics,
                DailyWage = 500
            };

            var eventsA = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(1000L, eventsA, debitBankForPayroll: (_, __) => false);
            Assert.Contains(eventsA, e => e.Kind == ShopBusinessTickEventKind.LogisticsAutoRestockLowFunds);

            // Switch to Profile B owning the same store
            ProfileBusinessesData profileBData = service.Export();
            service.Load(profileBData);
            ShopBusinessRecord recB = service.GetRecord("247_clinton");
            recB.SafeCash = 0;

            var eventsB = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(1000L, eventsB, debitBankForPayroll: (_, __) => false);
            Assert.Contains(eventsB, e => e.Kind == ShopBusinessTickEventKind.LogisticsAutoRestockLowFunds);
        }

        [Fact]
        public void CompleteCourierRestockDelivery_FullWarehouseSlots_RefundsOverflowToSafe()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));

            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            rec.SafeCash = 0;

            // Empty water from warehouse, then fill every single warehouse slot with personal items.
            StashContainerData stash = service.GetOrCreateWarehouseStash("247_clinton");
            stash.Items.Clear();
            for (int slot = 0; slot < stash.MaxSlots; slot++)
            {
                stash.Items.Add(new EvoV.Inventory.InventoryItem
                {
                    DefName = "personal_junk_" + slot,
                    Slot = slot,
                    Amount = 1
                });
            }
            service.SyncFromWarehouseStash("247_clinton");

            var cart = new[] { new ShopItemStockEntry("water", 10) };
            Assert.True(service.CompleteCourierRestockDelivery("247_clinton", cart, out int addedUnits, out _, out string msg));
            Assert.Equal(0, addedUnits);
            Assert.True(rec.SafeCash > 0);
            Assert.Contains("direfund", msg);
        }

        [Fact]
        public void TryFireStaff_BlocksFiringLogisticsDuringActiveTrip()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            rec.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_trip",
                Name = "Rizal",
                Shift = ShopStaffShift.Logistics,
                DailyWage = 500
            };
            rec.PendingLogisticsCargo = new List<ShopItemStockEntry> { new ShopItemStockEntry("water", 10) };
            rec.PendingLogisticsCost = 1500;
            rec.LogisticsTripRemainingMs = 60000L;
            rec.LogisticsTripTotalMs = 60000L;

            Assert.False(service.TryFireStaff("247_clinton", ShopStaffShift.Logistics, out string msg));
            Assert.Contains("perjalanan", msg);
            Assert.NotNull(rec.LogisticsStaff);
            Assert.Equal(1500, rec.PendingLogisticsCost);
        }

        [Fact]
        public void LogisticsResignMidTrip_RefundsPendingLogisticsCostToSafe()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            rec.SafeCash = 0;
            rec.LifetimeRestockCost = 1800;
            rec.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_resign",
                Name = "Dedi",
                Shift = ShopStaffShift.Logistics,
                DailyWage = 500,
                UnpaidDays = ShopStaffCatalog.MaxUnpaidDaysBeforeResign - 1
            };
            rec.PendingLogisticsCargo = new List<ShopItemStockEntry> { new ShopItemStockEntry("water", 10) };
            rec.PendingLogisticsCost = 1800;
            rec.LogisticsTripRemainingMs = PropertyLabels.InGameDayRealMs * 2;
            rec.LogisticsTripTotalMs = PropertyLabels.InGameDayRealMs * 2;

            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(
                PropertyLabels.InGameDayRealMs,
                events,
                debitBankForPayroll: (_, __) => false);

            Assert.Null(rec.LogisticsStaff);
            Assert.Equal(0, rec.PendingLogisticsCost);
            Assert.Equal(1800, rec.SafeCash);
            Assert.Equal(0, rec.LifetimeRestockCost);
            Assert.Contains(events, e => e.Kind == ShopBusinessTickEventKind.StaffResigned);
        }

        [Fact]
        public void LeaseExpiry_IncludesPendingLogisticsCostInSettledSafe()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryLeaseOrRenew("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            rec.SafeCash = 1000;
            rec.PendingLogisticsCost = 2500;
            rec.LogisticsTripRemainingMs = 999999L;
            rec.RemainingLeaseMs = 500L;

            var events = new List<ShopBusinessTickEvent>();
            service.AdvanceActivePlayTime(1000L, events);

            ShopBusinessTickEvent expired = Assert.Single(events, e => e.Kind == ShopBusinessTickEventKind.LeaseExpired);
            Assert.Equal(3500, expired.SettledSafeCash);
            Assert.Equal(0, rec.PendingLogisticsCost);
        }

        [Fact]
        public void TryResolveThiefDisturbance_WhenBankDepositFails_FallsBackToSafe()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessRecord rec = service.GetRecord("247_clinton");
            rec.SafeCash = 0;

            Assert.True(service.TryTriggerOperationalEvent("247_clinton", ShopOperationalEventKind.ThiefDisturbance));
            Assert.True(service.TryResolveThiefDisturbance("247_clinton", (_, __) => false, out int reward, out string msg));

            Assert.True(reward > 0);
            Assert.Equal(reward, rec.SafeCash);
            Assert.Contains("brankas toko", msg);
        }

        [Fact]
        public void Load_PreservesOverflowRefundAboveSafeCapacity()
        {
            var service = new ShopBusinessService();
            int bank = 500000;
            Assert.True(service.TryBuyPermanent("247_clinton", bank, (c, _) => { bank -= c; return true; }, out _));
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId("247_clinton");
            ShopBusinessRecord rec = service.GetRecord("247_clinton");

            // Fill safe to full capacity, then simulate a mid-trip logistics resign refunding above SafeCapacity.
            rec.SafeCash = spec.SafeCapacity;
            rec.LifetimeRestockCost = 2400;
            rec.LogisticsStaff = new ShopStaffMember
            {
                Id = "log_overflow",
                Name = "Budi",
                Shift = ShopStaffShift.Logistics,
                DailyWage = spec.SafeCapacity + 1000,
                UnpaidDays = ShopStaffCatalog.MaxUnpaidDaysBeforeResign - 1
            };
            rec.PendingLogisticsCargo = new List<ShopItemStockEntry> { new ShopItemStockEntry("water", 10) };
            rec.PendingLogisticsCost = 2400;
            rec.LogisticsTripRemainingMs = PropertyLabels.InGameDayRealMs * 2;
            rec.LogisticsTripTotalMs = PropertyLabels.InGameDayRealMs * 2;

            service.AdvanceActivePlayTime(
                PropertyLabels.InGameDayRealMs,
                debitBankForPayroll: (_, __) => false);

            int expectedSafe = spec.SafeCapacity + 2400;
            Assert.Equal(expectedSafe, rec.SafeCash);

            // Export and reload into a fresh service: overflow refund must survive reload.
            ProfileBusinessesData exported = service.Export();
            var reloaded = new ShopBusinessService();
            reloaded.Load(exported);

            ShopBusinessRecord reloadedRec = reloaded.GetRecord("247_clinton");
            Assert.NotNull(reloadedRec);
            Assert.Equal(expectedSafe, reloadedRec.SafeCash);
        }
    }
}
