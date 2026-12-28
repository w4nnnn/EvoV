using System;
using System.Collections.Generic;
using EvoV.Inventory;
using EvoV.Shops;
using Xunit;

namespace EvoV.Tests.Shops
{
    public class ShopShiftTests
    {
        [Fact]
        public void CanStoreHostCashierShift_AllowsRetailStoresAndExcludesHospitalPharmacy()
        {
            ShopLocation retail = ShopCatalog.DefaultLocations[0];
            Assert.True(ShopShiftSession.CanStoreHostCashierShift(retail));

            ShopLocation pharmacy = ShopCatalog.DefaultMloPharmacyLocations[0];
            Assert.False(ShopShiftSession.CanStoreHostCashierShift(pharmacy));
            Assert.False(ShopShiftSession.CanStoreHostCashierShift(null));
        }

        [Theory]
        [InlineData(22, true)]
        [InlineData(23, true)]
        [InlineData(0, true)]
        [InlineData(4, true)]
        [InlineData(5, false)]
        [InlineData(14, false)]
        [InlineData(21, false)]
        public void IsNightShiftHour_ClassifiesNightWindowCorrectly(int hour, bool expected)
        {
            Assert.Equal(expected, ShopShiftSession.IsNightShiftHour(hour));
        }

        [Fact]
        public void SpatialHelpers_DetectBehindCounterAndAbandonment()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            Assert.True(ShopShiftSession.IsBehindCounter(store, store.ClerkX, store.ClerkY, store.ClerkZ));
            Assert.False(ShopShiftSession.IsBehindCounter(store, store.ClerkX + 3.0f, store.ClerkY, store.ClerkZ));

            Assert.False(ShopShiftSession.HasAbandonedShiftArea(store, store.ClerkX + 2.0f, store.ClerkY, store.ClerkZ));
            Assert.True(ShopShiftSession.HasAbandonedShiftArea(store, store.ClerkX + 9.0f, store.ClerkY, store.ClerkZ));
        }

        [Fact]
        public void GenerateOrder_ProducesValidBasketAndFourUniqueChangeOptions()
        {
            var rng = new Random(42);

            for (int i = 0; i < 25; i++)
            {
                ShiftCustomerOrder order = ShopShiftSession.GenerateOrder(ShopBrand.Store247, catalog: null, rng, 1000L + i);
                Assert.False(string.IsNullOrWhiteSpace(order.CustomerName));
                Assert.InRange(order.Items.Count, 1, 3);
                Assert.True(order.TotalPrice > 0);
                Assert.True(order.CashTendered >= order.TotalPrice);
                Assert.Equal(order.CashTendered - order.TotalPrice, order.ExpectedChange);
                Assert.Equal(ShopShiftSession.ChangeOptionCount, order.ChangeOptions.Count);
                Assert.InRange(order.CorrectOptionIndex, 0, ShopShiftSession.ChangeOptionCount - 1);
                Assert.Equal(order.ExpectedChange, order.ChangeOptions[order.CorrectOptionIndex]);

                var unique = new HashSet<int>(order.ChangeOptions);
                Assert.Equal(ShopShiftSession.ChangeOptionCount, unique.Count);
                Assert.All(order.ChangeOptions, opt => Assert.True(opt >= 0));
            }
        }

        [Fact]
        public void EvaluateCheckout_AwardsSpeedStreakAndNightBonuses_AndPenalizesWrongChange()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var rng = new Random(123);
            var session = new ShopShiftSession(store, startedAtMs: 1000L);

            // Customer 1: Fast & accurate during daytime (14:00) -> Base 35 + FastTip 15 = 50
            ShiftCustomerOrder order1 = session.BeginNextCustomerOrder(catalog: null, rng, nowMs: 2000L);
            ShiftCheckoutOutcome r1 = session.EvaluateCheckout(order1.CorrectOptionIndex, nowMs: 5000L, hourOfDay: 14);
            Assert.True(r1.IsCorrect);
            Assert.Equal(ShopShiftSession.BaseWagePerCustomer + ShopShiftSession.FastTipBonus, r1.TotalEarned);
            Assert.Equal(1, session.CustomersServed);
            Assert.Equal(1, session.CurrentStreak);

            // Customer 2: Fast & accurate during night shift (23:00) -> Base 35 + FastTip 15 + Streak 5 + Night 15 = 70
            ShiftCustomerOrder order2 = session.BeginNextCustomerOrder(catalog: null, rng, nowMs: 10000L);
            ShiftCheckoutOutcome r2 = session.EvaluateCheckout(order2.CorrectOptionIndex, nowMs: 13000L, hourOfDay: 23);
            Assert.True(r2.IsCorrect);
            Assert.Equal(ShopShiftSession.StreakBonusStep, r2.StreakBonus);
            Assert.Equal(ShopShiftSession.NightShiftBonus, r2.NightBonus);
            Assert.Equal(
                ShopShiftSession.BaseWagePerCustomer + ShopShiftSession.FastTipBonus + ShopShiftSession.StreakBonusStep + ShopShiftSession.NightShiftBonus,
                r2.TotalEarned);
            Assert.Equal(2, session.CurrentStreak);
            Assert.Equal(2, session.BestStreak);

            // Customer 3: Wrong change during daytime -> resets streak, applies penalty
            ShiftCustomerOrder order3 = session.BeginNextCustomerOrder(catalog: null, rng, nowMs: 20000L);
            int wrongIndex = (order3.CorrectOptionIndex + 1) % order3.ChangeOptions.Count;
            ShiftCheckoutOutcome r3 = session.EvaluateCheckout(wrongIndex, nowMs: 22000L, hourOfDay: 15);
            Assert.False(r3.IsCorrect);
            Assert.Equal(0, session.CurrentStreak);
            Assert.Equal(2, session.BestStreak);
            Assert.Equal(ShopShiftSession.BaseWagePerCustomer - ShopShiftSession.WrongChangePenalty, r3.TotalEarned);
            Assert.Equal(r1.TotalEarned + r2.TotalEarned + r3.TotalEarned, session.TotalEarned);
            Assert.Equal("Gaji Kasir - " + store.Name, session.BuildBankTransactionTitle());
        }

        [Fact]
        public void MarkCheckoutOpened_ResetsSpeedTipTimerFromModalOpenTime()
        {
            ShopLocation store = ShopCatalog.AllDefaultLocations[0];
            var session = new ShopShiftSession(store, startedAtMs: 1000L);
            var rng = new Random(7);

            // Customer arrives at t=1000ms, player waits 10s before pressing [E], then finishes in 3s
            ShiftCustomerOrder order = session.BeginNextCustomerOrder(catalog: null, rng, nowMs: 1000L);
            session.MarkCheckoutOpened(11000L);
            ShiftCheckoutOutcome outcome = session.EvaluateCheckout(order.CorrectOptionIndex, nowMs: 14000L, hourOfDay: 14);

            Assert.True(outcome.IsCorrect);
            Assert.Equal(ShopShiftSession.FastTipBonus, outcome.SpeedTip);
        }

        [Fact]
        public void TryPayoutWages_FallsBackToCashAndReportsFailureWhenBothFail()
        {
            // Bank succeeds -> cash callback not called
            bool cashCalled = false;
            bool okBank = ShopShiftSession.TryPayoutWages(
                120,
                depositBank: amt => amt == 120,
                depositCash: amt => { cashCalled = true; return true; },
                out bool toBank1,
                out bool toCash1);
            Assert.True(okBank);
            Assert.True(toBank1);
            Assert.False(toCash1);
            Assert.False(cashCalled);

            // Bank fails -> falls back to cash
            bool okCash = ShopShiftSession.TryPayoutWages(
                120,
                depositBank: _ => false,
                depositCash: amt => amt == 120,
                out bool toBank2,
                out bool toCash2);
            Assert.True(okCash);
            Assert.False(toBank2);
            Assert.True(toCash2);

            // Both bank and cash fail (e.g. full bag) -> returns false so UI does not falsely report paid
            bool okNone = ShopShiftSession.TryPayoutWages(
                120,
                depositBank: _ => false,
                depositCash: _ => false,
                out bool toBank3,
                out bool toCash3);
            Assert.False(okNone);
            Assert.False(toBank3);
            Assert.False(toCash3);
        }

        [Fact]
        public void TactileCheckout_ScanAndIdCheck_EnforcesAgeVerificationAndComplianceBonus()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ShopShiftSession(store, startedAtMs: 1000L);
            var items = new List<ShiftCartItem>
            {
                new ShiftCartItem("beer", "Pisswasser 6-Pack", 24, 1, isAgeRestricted: true, barcode: "89992188"),
                new ShiftCartItem("water", "Air Mineral", 5, 1, isAgeRestricted: false, barcode: "89910021")
            };
            var underageId = new ShiftCustomerIdCard("Raka", 2008, "12/05/2008", 2029, "05/2029", "SA-1111-22", ShiftIdIssue.Underage);
            var bills = new List<ShiftCashBill> { new ShiftCashBill(50, isCounterfeit: false, serialNumber: "SA-3311-A1") };
            var order = new ShiftCustomerOrder(
                "Raka",
                items,
                totalPrice: 29,
                cashTendered: 50,
                changeOptions: new List<int> { 21, 15, 25, 20 },
                correctOptionIndex: 0,
                openedAtMs: 2000L,
                paymentMethod: ShiftPaymentMethod.Cash,
                idCard: underageId,
                cashBills: bills);
            session.SetActiveOrderForTest(order);

            // Scanning restricted item triggers ID verification step
            Assert.True(session.TryScanItem(0, out bool requiresId, out bool readyEmpty));
            Assert.True(requiresId);
            Assert.False(readyEmpty);
            Assert.Equal(ShiftCheckoutStep.IdVerification, order.CurrentStep);

            // Rejecting underage buyer removes restricted item and awards compliance bonus
            ShiftStepFeedback fb = session.ResolveIdCheck(approve: false, new Random(1), out bool emptyAfterReject);
            Assert.True(fb.IsPositive);
            Assert.False(emptyAfterReject);
            Assert.Equal(ShopShiftSession.IdComplianceBonus, fb.BonusDelta);
            Assert.True(items[0].IsRejected);
            Assert.Equal(1, session.IdChecksCorrect);
            Assert.Equal(ShiftCheckoutStep.Scanning, order.CurrentStep);

            // Scanning remaining water transitions to CashPayment with recalculated cash tender
            Assert.True(session.TryScanItem(1, out bool reqId2, out bool empty2));
            Assert.False(reqId2);
            Assert.False(empty2);
            Assert.Equal(ShiftCheckoutStep.CashPayment, order.CurrentStep);
            Assert.Equal(5, order.ActiveTotalPrice);
            Assert.InRange(order.CashTendered, 5, 20);
            Assert.Equal(order.CashTendered - 5, order.ActiveExpectedChange);

            ShiftCheckoutOutcome outcome = session.CompleteCashCheckout(givenChange: order.ActiveExpectedChange, nowMs: 6000L, hourOfDay: 14);
            Assert.True(outcome.IsCorrect);
            Assert.Equal(0, outcome.SpeedTip);
            Assert.Equal(
                ShopShiftSession.BaseWagePerCustomer + ShopShiftSession.IdComplianceBonus,
                outcome.TotalEarned);
        }

        [Fact]
        public void TactileCheckout_CounterfeitDetection_AwardsBonusAndUncheckedFakePenalizes()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ShopShiftSession(store, startedAtMs: 1000L);
            var items1 = new List<ShiftCartItem> { new ShiftCartItem("coffee", "Kopi", 10, 1) };
            var fakeBills1 = new List<ShiftCashBill> { new ShiftCashBill(20, isCounterfeit: true, serialNumber: "SA-0000-XX") };
            var order1 = new ShiftCustomerOrder(
                "Budi", items1, 10, 20, new List<int> { 10, 5, 15, 0 }, 0, 2000L,
                ShiftPaymentMethod.Cash, null, fakeBills1);
            session.SetActiveOrderForTest(order1);
            session.TryScanItem(0, out _, out _);
            Assert.Equal(ShiftCheckoutStep.CashPayment, order1.CurrentStep);
            Assert.True(order1.HasCounterfeitBill);

            // Catching fake bill replaces it with genuine and awards bonus
            ShiftStepFeedback catchFb = session.RejectCounterfeitCash(new Random(2));
            Assert.True(catchFb.IsPositive);
            Assert.False(order1.HasCounterfeitBill);
            Assert.Equal(1, session.CounterfeitsCaught);

            ShiftCheckoutOutcome okOutcome = session.CompleteCashCheckout(givenChange: 10, nowMs: 5000L, hourOfDay: 14);
            Assert.True(okOutcome.IsCorrect);
            Assert.Equal(0, okOutcome.SpeedTip);
            Assert.Equal(
                ShopShiftSession.BaseWagePerCustomer + ShopShiftSession.CounterfeitCatchBonus,
                okOutcome.TotalEarned);

            // Accepting an unresolved counterfeit bill penalizes and resets streak
            var items2 = new List<ShiftCartItem> { new ShiftCartItem("snack", "Snack", 8, 1) };
            var fakeBills2 = new List<ShiftCashBill> { new ShiftCashBill(20, isCounterfeit: true, serialNumber: "SA-0000-XX") };
            var order2 = new ShiftCustomerOrder(
                "Dedi", items2, 8, 20, new List<int> { 12, 10, 15, 8 }, 0, 10000L,
                ShiftPaymentMethod.Cash, null, fakeBills2);
            session.SetActiveOrderForTest(order2);
            session.TryScanItem(0, out _, out _);

            ShiftCheckoutOutcome failOutcome = session.CompleteCashCheckout(givenChange: 12, nowMs: 13000L, hourOfDay: 14);
            Assert.False(failOutcome.IsCorrect);
            Assert.Equal(0, session.CurrentStreak);
            Assert.Equal(ShopShiftSession.CounterfeitAcceptPenalty, failOutcome.Penalty);
        }

        [Fact]
        public void TactileCheckout_EdcCardPayment_ValidatesExactEnteredAmount()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ShopShiftSession(store, startedAtMs: 1000L);
            var items = new List<ShiftCartItem>
            {
                new ShiftCartItem("burger", "Burger", 18, 2)
            };
            var order = new ShiftCustomerOrder(
                "Sari", items, 36, 36, new List<int> { 0, 1, 2, 5 }, 0, 2000L,
                ShiftPaymentMethod.EdcCard, null, null);
            session.SetActiveOrderForTest(order);

            Assert.True(session.TryScanItem(0, out _, out _));
            Assert.Equal(ShiftCheckoutStep.EdcPayment, order.CurrentStep);

            ShiftCheckoutOutcome ok = session.CompleteEdcCheckout(enteredAmount: 36, nowMs: 60000L, hourOfDay: 14);
            Assert.True(ok.IsCorrect);
            Assert.Equal(0, ok.SpeedTip);
            Assert.Equal(ShopShiftSession.BaseWagePerCustomer, ok.TotalEarned);
        }

        [Fact]
        public void BuildCashBills_UsesFourHundredsFor315AndSingle500NoteFor450()
        {
            List<ShiftCashBill> bills315 = ShopShiftSession.BuildCashBills(315, hasCounterfeit: false, rng: null, out int tendered315);
            Assert.Equal(400, tendered315);
            Assert.Equal(4, bills315.Count);
            Assert.All(bills315, b => Assert.Equal(100, b.Value));

            List<ShiftCashBill> bills450 = ShopShiftSession.BuildCashBills(450, hasCounterfeit: true, rng: null, out int tendered450);
            Assert.Equal(500, tendered450);
            Assert.Single(bills450);
            Assert.Equal(500, bills450[0].Value);
            Assert.True(bills450[0].IsCounterfeit);
            Assert.NotEqual("SA-0000-XX", bills450[0].SerialNumber);
            Assert.StartsWith("SA-", bills450[0].SerialNumber);
        }

        [Fact]
        public void TactileCheckout_HardcorePartTimeEconomy_AwardsMilestoneAtFiveStreakAndZeroOnMistake()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ShopShiftSession(store, startedAtMs: 1000L);

            for (int i = 1; i <= 5; i++)
            {
                var items = new List<ShiftCartItem> { new ShiftCartItem("water", "Air Mineral", 5, 1) };
                var order = new ShiftCustomerOrder(
                    "Budi", items, 5, 5, new List<int> { 0, 1, 2, 5 }, 0, 1000L * i,
                    ShiftPaymentMethod.EdcCard, null, null);
                session.SetActiveOrderForTest(order);
                session.TryScanItem(0, out _, out _);

                ShiftCheckoutOutcome res = session.CompleteEdcCheckout(enteredAmount: 5, nowMs: 2000L * i, hourOfDay: 14);
                Assert.True(res.IsCorrect);
                int expected = i == 5
                    ? ShopShiftSession.BaseWagePerCustomer + ShopShiftSession.MilestoneStreakBonus
                    : ShopShiftSession.BaseWagePerCustomer;
                Assert.Equal(expected, res.TotalEarned);
            }

            // 5 clean daytime customers = 5 * $5 + $25 milestone = $50
            Assert.Equal(50, session.TotalEarned);

            // Wrong EDC amount -> $0 earned and streak resets
            var wrongItems = new List<ShiftCartItem> { new ShiftCartItem("coffee", "Kopi", 10, 1) };
            var wrongOrder = new ShiftCustomerOrder(
                "Sari", wrongItems, 10, 10, new List<int> { 0, 1, 2, 5 }, 0, 20000L,
                ShiftPaymentMethod.EdcCard, null, null);
            session.SetActiveOrderForTest(wrongOrder);
            session.TryScanItem(0, out _, out _);
            ShiftCheckoutOutcome fail = session.CompleteEdcCheckout(enteredAmount: 99, nowMs: 21000L, hourOfDay: 14);
            Assert.False(fail.IsCorrect);
            Assert.Equal(0, fail.TotalEarned);
            Assert.Equal(0, session.CurrentStreak);
        }

        [Fact]
        public void ResolveIdCheck_RejectingRestrictedItem_RecalculatesCashBillsAndPreservesCounterfeit()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ShopShiftSession(store, startedAtMs: 1000L);
            var items = new List<ShiftCartItem>
            {
                new ShiftCartItem("whiskey", "Macbeth Whiskey", 42, 1, isAgeRestricted: true, barcode: "89992240"),
                new ShiftCartItem("burger", "Burger", 18, 3, isAgeRestricted: false, barcode: "89910031"),
                new ShiftCartItem("snack", "Snack", 8, 1, isAgeRestricted: false, barcode: "89910032")
            };
            var underageId = new ShiftCustomerIdCard("Dewi", 2008, "10/08/2008", 2029, "08/2029", "SA-5531-01", ShiftIdIssue.Underage);
            // Initial cart $104 -> paid with 2x $100 ($200), one counterfeit
            var initialBills = new List<ShiftCashBill>
            {
                new ShiftCashBill(100, isCounterfeit: true, serialNumber: "SA-0000-XX"),
                new ShiftCashBill(100, isCounterfeit: false, serialNumber: "SA-3667-Q6")
            };
            var order = new ShiftCustomerOrder(
                "Dewi",
                items,
                totalPrice: 104,
                cashTendered: 200,
                changeOptions: new List<int> { 96, 90, 100, 86 },
                correctOptionIndex: 0,
                openedAtMs: 2000L,
                paymentMethod: ShiftPaymentMethod.Cash,
                idCard: underageId,
                cashBills: initialBills);
            session.SetActiveOrderForTest(order);

            // Scan restricted item & reject underage buyer -> remaining total drops from $104 to $62
            Assert.True(session.TryScanItem(0, out bool reqId, out _));
            Assert.True(reqId);
            ShiftStepFeedback fb = session.ResolveIdCheck(approve: false, new Random(7), out bool empty);
            Assert.True(fb.IsPositive);
            Assert.False(empty);

            // Cash tender & bills must recalculate for $62 ($70 or $100, never $200) and keep counterfeit flag
            Assert.InRange(order.CashTendered, 62, 100);
            Assert.Equal(order.CashTendered - 62, order.ExpectedChange);
            Assert.True(order.HasCounterfeitBill);
            int minBill = int.MaxValue;
            int sumBills = 0;
            for (int i = 0; i < order.CashBills.Count; i++)
            {
                sumBills += order.CashBills[i].Value;
                if (order.CashBills[i].Value < minBill) minBill = order.CashBills[i].Value;
            }

            Assert.Equal(order.CashTendered, sumBills);
            Assert.True(sumBills - minBill < 62, "Cash bills should not include redundant extra notes.");
        }

        [Fact]
        public void ShopShiftWaypoints_BuildForStore_PlacesEntranceFarFromCounterAndProvidesBrowseAndQueueSpots()
        {
            for (int i = 0; i < ShopCatalog.DefaultLocations.Count; i++)
            {
                ShopLocation store = ShopCatalog.DefaultLocations[i];
                ShopShiftWaypoints wp = ShopShiftWaypoints.BuildForStore(store);

                double entranceDist = Distance2D(wp.EntranceSpawn, wp.CounterSlot);
                double doorDist = Distance2D(wp.DoorThreshold, wp.CounterSlot);
                double hubDist = Distance2D(wp.CorridorHub, wp.CounterSlot);
                double queueDist = Distance2D(wp.QueueSlot2, wp.CounterSlot);
                double queue3Dist = Distance2D(wp.QueueSlot3, wp.CounterSlot);

                Assert.InRange(entranceDist, 4.0, 11.0);
                Assert.True(entranceDist > doorDist, $"Entrance must be outside door threshold for {store.Id}");
                Assert.True(doorDist > hubDist, $"Door threshold must be farther than corridor hub for {store.Id}");
                Assert.True(hubDist > queueDist, $"Corridor hub must be farther than queue slot 2 for {store.Id}");
                Assert.InRange(queueDist, 1.3, 1.9);
                Assert.InRange(queue3Dist, 2.5, 3.3);
                Assert.True(queue3Dist > queueDist, $"Queue slot 3 must be behind queue slot 2 for {store.Id}");

                Assert.True(wp.BrowseSpots.Count >= 2);
                for (int b = 0; b < wp.BrowseSpots.Count; b++)
                {
                    double browseDist = Distance2D(wp.BrowseSpots[b], wp.CounterSlot);
                    Assert.InRange(browseDist, 2.4, 12.0);
                }
            }
        }

        [Fact]
        public void ShopShiftWaypoints_WithDetectedDoubleDoor_ComputesPerpendicularOutsideAndInsideThresholds()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            ShopShiftWaypoints baseWp = ShopShiftWaypoints.BuildForStore(store);

            // Simulate a double glass door located 6m east of counter, spanning north-south (Y +/- 0.7m)
            float doorX = baseWp.CounterSlot.X + 6.0f;
            float doorY = baseWp.CounterSlot.Y;
            ShopShiftWaypoints refined = baseWp.WithDetectedDoubleDoor(
                doorX, doorY - 0.7f,
                doorX, doorY + 0.7f);

            // Entrance must be ~1.15m east (outside) of the door, threshold ~1.15m west (inside),
            // offset onto one door leaf (~0.38m along Y) rather than the center seam.
            Assert.InRange(refined.EntranceSpawn.X - doorX, 1.10f, 1.20f);
            Assert.InRange(refined.EntranceSpawn.Y - doorY, 0.30f, 0.42f);
            Assert.InRange(doorX - refined.DoorThreshold.X, 1.10f, 1.20f);
            Assert.InRange(refined.DoorThreshold.Y - doorY, 0.30f, 0.42f);
            // Facing west (into the store) is GTA heading 90 degrees
            Assert.InRange(refined.EntranceSpawn.Heading, 88f, 92f);
        }

        [Fact]
        public void ShopShiftWaypoints_Store247_ProvidesAllSixScannedBrowseSpots()
        {
            ShopLocation store247 = null;
            for (int i = 0; i < ShopCatalog.DefaultLocations.Count; i++)
            {
                if (ShopCatalog.DefaultLocations[i].Brand == ShopBrand.Store247)
                {
                    store247 = ShopCatalog.DefaultLocations[i];
                    break;
                }
            }

            Assert.NotNull(store247);
            ShopShiftWaypoints wp = ShopShiftWaypoints.BuildForStore(store247);
            Assert.Equal(6, wp.BrowseSpots.Count);
        }

        [Fact]
        public void ShopShiftWaypoints_RobsLiquor_ProvidesAllFiveScannedBrowseSpots()
        {
            ShopLocation robs = null;
            for (int i = 0; i < ShopCatalog.DefaultLocations.Count; i++)
            {
                if (ShopCatalog.DefaultLocations[i].Brand == ShopBrand.RobsLiquor)
                {
                    robs = ShopCatalog.DefaultLocations[i];
                    break;
                }
            }

            Assert.NotNull(robs);
            ShopShiftWaypoints wp = ShopShiftWaypoints.BuildForStore(robs);
            Assert.Equal(5, wp.BrowseSpots.Count);
        }

        [Fact]
        public void ShopShiftWaypoints_LtdGasoline_ProvidesAllNineScannedBrowseSpots()
        {
            ShopLocation ltd = null;
            for (int i = 0; i < ShopCatalog.DefaultLocations.Count; i++)
            {
                if (ShopCatalog.DefaultLocations[i].Brand == ShopBrand.LtdGasoline)
                {
                    ltd = ShopCatalog.DefaultLocations[i];
                    break;
                }
            }

            Assert.NotNull(ltd);
            ShopShiftWaypoints wp = ShopShiftWaypoints.BuildForStore(ltd);
            Assert.Equal(9, wp.BrowseSpots.Count);
        }

        [Fact]
        public void ShopShiftWaypoints_AceLiquor_ProvidesAllFiveScannedBrowseSpots()
        {
            ShopLocation ace = null;
            for (int i = 0; i < ShopCatalog.DefaultLocations.Count; i++)
            {
                if (ShopCatalog.DefaultLocations[i].Brand == ShopBrand.AceLiquor)
                {
                    ace = ShopCatalog.DefaultLocations[i];
                    break;
                }
            }

            Assert.NotNull(ace);
            ShopShiftWaypoints wp = ShopShiftWaypoints.BuildForStore(ace);
            Assert.Equal(5, wp.BrowseSpots.Count);
        }

        [Fact]
        public void ShopShiftWaypoints_SelectBrowseRouteIndices_MatchesDistinctItemCountWithUniqueSpots()
        {
            var rng = new Random(123);
            var occupied = new[] { 1 };

            // 2 distinct item types (e.g. 2x Snack + 1x Water) -> 2 unique spots, avoiding occupied & last start
            List<int> route2 = ShopShiftWaypoints.SelectBrowseRouteIndices(
                distinctItemCount: 2,
                spotCount: 6,
                avoidStartIndex: 0,
                occupiedIndices: occupied,
                rng: rng);

            Assert.Equal(2, route2.Count);
            Assert.Equal(2, new HashSet<int>(route2).Count);
            Assert.DoesNotContain(1, route2);
            Assert.NotEqual(0, route2[0]);

            // Clamps cleanly when distinctItemCount exceeds available spots
            List<int> routeClamped = ShopShiftWaypoints.SelectBrowseRouteIndices(
                distinctItemCount: 5,
                spotCount: 3,
                avoidStartIndex: -1,
                occupiedIndices: null,
                rng: rng);

            Assert.Equal(3, routeClamped.Count);
            Assert.Equal(3, new HashSet<int>(routeClamped).Count);
        }

        [Fact]
        public void ShopShiftSession_PrepareAndActivateCustomerOrder_PreservesExactBasketAndUpdatesTimestamp()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ShopShiftSession(store, startedAtMs: 1000L);

            ShiftCustomerOrder prepared = session.PrepareNextCustomerOrder(catalog: null, new Random(42), nowMs: 1500L);
            Assert.NotNull(prepared);
            Assert.Null(session.ActiveOrder);
            Assert.True(prepared.Items.Count >= 1);

            ShiftCustomerOrder activated = session.ActivatePreparedCustomerOrder(prepared, nowMs: 9800L);
            Assert.Same(prepared, activated);
            Assert.Same(prepared, session.ActiveOrder);
            Assert.Equal(9800L, session.ActiveOrder.OpenedAtMs);

            // Synced NPC interaction name must flow into both CustomerName and any generated IdCard
            bool sawIdCard = false;
            for (int seed = 1; seed <= 30; seed++)
            {
                ShiftCustomerOrder synced = session.PrepareNextCustomerOrder(
                    catalog: null,
                    new Random(seed),
                    nowMs: 2000L,
                    overrideCustomerName: "Nadia Putri");
                Assert.Equal("Nadia Putri", synced.CustomerName);
                if (synced.IdCard != null)
                {
                    Assert.Equal("Nadia Putri", synced.IdCard.FullName);
                    sawIdCard = true;
                    break;
                }
            }
            Assert.True(sawIdCard);
        }

        [Fact]
        public void TactileCheckout_KeepTheChange_ZeroesRequiredChangeAndAddsTipToTipJar()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ShopShiftSession(store, startedAtMs: 1000L);
            var items = new List<ShiftCartItem> { new ShiftCartItem("burger", "Burger", 17, 1) };
            var bills = new List<ShiftCashBill> { new ShiftCashBill(20, isCounterfeit: false, serialNumber: "SA-5112-B3") };
            var order = new ShiftCustomerOrder(
                "Budi", items, totalPrice: 17, cashTendered: 20,
                changeOptions: new List<int> { 3, 2, 5, 0 }, correctOptionIndex: 0, openedAtMs: 2000L,
                paymentMethod: ShiftPaymentMethod.Cash, idCard: null, cashBills: bills,
                tipKind: ShiftTipKind.KeepTheChange, tipAmount: 3);
            session.SetActiveOrderForTest(order);

            Assert.True(session.TryScanItem(0, out _, out _));
            Assert.Equal(ShiftCheckoutStep.CashPayment, order.CurrentStep);
            Assert.True(order.IsKeepTheChangeActive);
            Assert.Equal(3, order.RawActiveChange);
            Assert.Equal(0, order.ActiveExpectedChange);
            Assert.Equal(3, order.ActiveTipAmount);

            ShiftCheckoutOutcome outcome = session.CompleteCashCheckout(givenChange: 0, nowMs: 5000L, hourOfDay: 14);
            Assert.True(outcome.IsCorrect);
            Assert.Equal(3, outcome.CustomerTip);
            Assert.Equal(ShiftTipKind.KeepTheChange, outcome.TipKind);
            Assert.Equal(ShopShiftSession.BaseWagePerCustomer + 3, outcome.TotalEarned);
            Assert.Equal(3, session.TipsEarned);
            Assert.Equal(1, session.TippedCustomersCount);
            Assert.Equal(ShopShiftSession.BaseWagePerCustomer, session.WagesEarned);
            Assert.Contains("Tip Kembalian +$3", outcome.Detail);
        }

        [Fact]
        public void TactileCheckout_ExtraCashTip_AwardsOnCleanCheckoutAndForfeitsOnPenalty()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ShopShiftSession(store, startedAtMs: 1000L);

            // Clean EDC checkout with $4 extra tip -> awarded to Tip Jar
            var items1 = new List<ShiftCartItem> { new ShiftCartItem("coffee", "Kopi", 10, 1) };
            var order1 = new ShiftCustomerOrder(
                "Sari", items1, 10, 10, new List<int> { 0, 1, 2, 5 }, 0, 2000L,
                ShiftPaymentMethod.EdcCard, null, null,
                tipKind: ShiftTipKind.ExtraCash, tipAmount: 4);
            session.SetActiveOrderForTest(order1);
            session.TryScanItem(0, out _, out _);

            ShiftCheckoutOutcome ok = session.CompleteEdcCheckout(enteredAmount: 10, nowMs: 5000L, hourOfDay: 14);
            Assert.True(ok.IsCorrect);
            Assert.Equal(4, ok.CustomerTip);
            Assert.Equal(ShiftTipKind.ExtraCash, ok.TipKind);
            Assert.Equal(4, session.TipsEarned);
            Assert.Contains("Tip Pelanggan +$4", ok.Detail);

            // Wrong EDC amount forfeits extra tip
            var items2 = new List<ShiftCartItem> { new ShiftCartItem("snack", "Snack", 8, 1) };
            var order2 = new ShiftCustomerOrder(
                "Dedi", items2, 8, 8, new List<int> { 0, 1, 2, 5 }, 0, 9000L,
                ShiftPaymentMethod.EdcCard, null, null,
                tipKind: ShiftTipKind.ExtraCash, tipAmount: 5);
            session.SetActiveOrderForTest(order2);
            session.TryScanItem(0, out _, out _);

            ShiftCheckoutOutcome fail = session.CompleteEdcCheckout(enteredAmount: 99, nowMs: 11000L, hourOfDay: 14);
            Assert.False(fail.IsCorrect);
            Assert.Equal(0, fail.CustomerTip);
            Assert.Equal(4, session.TipsEarned);
        }

        [Fact]
        public void TryPayoutTips_PrefersCashAndFallsBackToBank()
        {
            bool bankCalled = false;
            bool okCash = ShopShiftSession.TryPayoutTips(
                12,
                depositCash: amt => amt == 12,
                depositBank: amt => { bankCalled = true; return true; },
                out bool toCash1,
                out bool toBank1);
            Assert.True(okCash);
            Assert.True(toCash1);
            Assert.False(toBank1);
            Assert.False(bankCalled);

            bool okBank = ShopShiftSession.TryPayoutTips(
                12,
                depositCash: _ => false,
                depositBank: amt => amt == 12,
                out bool toCash2,
                out bool toBank2);
            Assert.True(okBank);
            Assert.False(toCash2);
            Assert.True(toBank2);
        }

        [Fact]
        public void BuildReport_ComputesAccuracyGradeDurationAndFinancialSplit()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ShopShiftSession(store, startedAtMs: 1000L);

            for (int i = 0; i < 3; i++)
            {
                var items = new List<ShiftCartItem> { new ShiftCartItem("water", "Air Mineral", 5, 1) };
                var order = new ShiftCustomerOrder(
                    "Budi", items, 5, 5, new List<int> { 0, 1, 2, 5 }, 0, 2000L + i * 1000L,
                    ShiftPaymentMethod.EdcCard, null, null,
                    tipKind: i == 0 ? ShiftTipKind.ExtraCash : ShiftTipKind.None,
                    tipAmount: i == 0 ? 4 : 0);
                session.SetActiveOrderForTest(order);
                session.TryScanItem(0, out _, out _);
                session.CompleteEdcCheckout(5, 3000L + i * 1000L, hourOfDay: 14);
            }

            // 3m 15s shift -> 3/3 accurate (100%, Grade S), $15 wages + $4 tip = $19
            ShopShiftReport report = session.BuildReport(
                endedAtMs: 1000L + 195_000L,
                endReasonLabel: "Shift selesai",
                wageDestination: "Maze Bank",
                tipDestination: "Tunai");

            Assert.Equal(store.Name, report.StoreName);
            Assert.Equal("3m 15d", report.DurationDisplay);
            Assert.Equal(3, report.CustomersServed);
            Assert.Equal(3, report.AccurateCount);
            Assert.Equal(100, report.AccuracyPercent);
            Assert.Equal("S", report.Grade);
            Assert.Equal(15, report.WagesEarned);
            Assert.Equal(4, report.TipsEarned);
            Assert.Equal(19, report.TotalEarned);
            Assert.Equal(1, report.TippedCustomersCount);
            Assert.Equal("Maze Bank", report.WageDestination);
            Assert.Equal("Tunai", report.TipDestination);

            Assert.Equal("-", ShopShiftReport.ComputeGrade(0, 100));
            Assert.Equal("1j 05m", ShopShiftReport.FormatDuration(3_900_000L));
        }

        private static double Distance2D(ShopShiftPoint a, ShopShiftPoint b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
