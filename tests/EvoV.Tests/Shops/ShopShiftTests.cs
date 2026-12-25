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

            ShopLocation hospital = ShopCatalog.DefaultHospitalLocations[0];
            Assert.False(ShopShiftSession.CanStoreHostCashierShift(hospital));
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
    }
}
