using System;
using System.Collections.Generic;
using EvoV.Inventory;

namespace EvoV.Shops
{
    public enum ShopShiftPhase
    {
        Idle = 0,
        WaitingNextCustomer = 1,
        CustomerApproaching = 2,
        CustomerAtCounter = 3,
        CustomerLeaving = 4
    }

    public sealed class ShiftCartItem
    {
        public ShiftCartItem(string itemName, string label, int unitPrice, int quantity)
        {
            ItemName = itemName ?? string.Empty;
            Label = string.IsNullOrWhiteSpace(label) ? ItemName : label.Trim();
            UnitPrice = Math.Max(1, unitPrice);
            Quantity = Math.Max(1, quantity);
        }

        public string ItemName { get; }

        public string Label { get; }

        public int UnitPrice { get; }

        public int Quantity { get; }

        public int Subtotal => UnitPrice * Quantity;
    }

    public sealed class ShiftCustomerOrder
    {
        public ShiftCustomerOrder(
            string customerName,
            IReadOnlyList<ShiftCartItem> items,
            int totalPrice,
            int cashTendered,
            IReadOnlyList<int> changeOptions,
            int correctOptionIndex,
            long openedAtMs)
        {
            CustomerName = string.IsNullOrWhiteSpace(customerName) ? "Pelanggan" : customerName.Trim();
            Items = items ?? Array.Empty<ShiftCartItem>();
            TotalPrice = Math.Max(1, totalPrice);
            CashTendered = Math.Max(TotalPrice, cashTendered);
            ExpectedChange = CashTendered - TotalPrice;
            ChangeOptions = changeOptions ?? Array.Empty<int>();
            CorrectOptionIndex = correctOptionIndex;
            OpenedAtMs = openedAtMs;
        }

        public string CustomerName { get; }

        public IReadOnlyList<ShiftCartItem> Items { get; }

        public int TotalPrice { get; }

        public int CashTendered { get; }

        public int ExpectedChange { get; }

        public IReadOnlyList<int> ChangeOptions { get; }

        public int CorrectOptionIndex { get; }

        public long OpenedAtMs { get; internal set; }
    }

    public readonly struct ShiftCheckoutOutcome
    {
        public ShiftCheckoutOutcome(
            bool isCorrect,
            int selectedChange,
            int expectedChange,
            int baseWage,
            int speedTip,
            int streakBonus,
            int nightBonus,
            int penalty,
            int totalEarned,
            string title,
            string detail)
        {
            IsCorrect = isCorrect;
            SelectedChange = selectedChange;
            ExpectedChange = expectedChange;
            BaseWage = baseWage;
            SpeedTip = speedTip;
            StreakBonus = streakBonus;
            NightBonus = nightBonus;
            Penalty = penalty;
            TotalEarned = totalEarned;
            Title = title ?? string.Empty;
            Detail = detail ?? string.Empty;
        }

        public bool IsCorrect { get; }

        public int SelectedChange { get; }

        public int ExpectedChange { get; }

        public int BaseWage { get; }

        public int SpeedTip { get; }

        public int StreakBonus { get; }

        public int NightBonus { get; }

        public int Penalty { get; }

        public int TotalEarned { get; }

        public string Title { get; }

        public string Detail { get; }
    }

    /// <summary>
    /// Pure-C# state machine and economy calculator for Tahap 1 Cashier Shift gameplay.
    /// Completely decoupled from GTA natives so all order generation, change choices,
    /// night bonuses, streaks, and wage math are unit tested deterministically.
    /// </summary>
    public sealed class ShopShiftSession
    {
        public const int BaseWagePerCustomer = 35;
        public const int FastTipBonus = 15;
        public const int NormalTipBonus = 8;
        public const long FastCheckoutWindowMs = 6000L;
        public const long NormalCheckoutWindowMs = 11000L;
        public const int StreakBonusStep = 5;
        public const int MaxStreakBonus = 25;
        public const int NightShiftBonus = 15;
        public const int WrongChangePenalty = 15;
        public const int MinWagePerCustomer = 15;
        public const float BehindCounterStartRadiusMeters = 1.55f;
        public const float MaxShiftAbandonRadiusMeters = 7.50f;
        public const int ChangeOptionCount = 4;

        private static readonly string[] CustomerNames =
        {
            "Budi", "Sari", "Dedi", "Rina", "Agus", "Maya",
            "Tono", "Dewi", "Hendra", "Lina", "Fajar", "Nadia",
            "Raka", "Putri", "Bagas", "Wulan"
        };

        private static readonly int[] BillDenominations = { 5, 10, 20, 50, 100, 200, 500 };

        public ShopShiftSession(ShopLocation store, long startedAtMs)
        {
            Store = store ?? throw new ArgumentNullException(nameof(store));
            StartedAtMs = startedAtMs;
            Phase = ShopShiftPhase.WaitingNextCustomer;
        }

        public ShopLocation Store { get; }

        public long StartedAtMs { get; }

        public ShopShiftPhase Phase { get; set; }

        public ShiftCustomerOrder ActiveOrder { get; private set; }

        public int CustomersServed { get; private set; }

        public int AccurateCount { get; private set; }

        public int CurrentStreak { get; private set; }

        public int BestStreak { get; private set; }

        public int TotalEarned { get; private set; }

        public static bool CanStoreHostCashierShift(ShopLocation store)
        {
            return store != null &&
                   store.IsValid() &&
                   store.CanBeRobbed &&
                   store.Brand != ShopBrand.HospitalPharmacy;
        }

        public static bool IsNightShiftHour(int hourOfDay)
        {
            int h = ((hourOfDay % 24) + 24) % 24;
            return h >= 22 || h < 5;
        }

        public static bool IsBehindCounter(ShopLocation store, float playerX, float playerY, float playerZ)
        {
            if (store == null)
            {
                return false;
            }

            float dx = playerX - store.ClerkX;
            float dy = playerY - store.ClerkY;
            float dz = Math.Abs(playerZ - store.ClerkZ);
            return (dx * dx + dy * dy) <= (BehindCounterStartRadiusMeters * BehindCounterStartRadiusMeters) &&
                   dz <= 1.60f;
        }

        public static bool HasAbandonedShiftArea(ShopLocation store, float playerX, float playerY, float playerZ)
        {
            if (store == null)
            {
                return true;
            }

            return store.ClerkDistanceSquaredTo(playerX, playerY, playerZ) >
                   (MaxShiftAbandonRadiusMeters * MaxShiftAbandonRadiusMeters);
        }

        public ShiftCustomerOrder BeginNextCustomerOrder(ItemDefCatalog catalog, Random rng, long nowMs)
        {
            ActiveOrder = GenerateOrder(Store.Brand, catalog, rng ?? new Random(), nowMs);
            return ActiveOrder;
        }

        public void ClearActiveOrder()
        {
            ActiveOrder = null;
        }

        public void MarkCheckoutOpened(long nowMs)
        {
            if (ActiveOrder != null)
            {
                ActiveOrder.OpenedAtMs = nowMs;
            }
        }

        public static bool TryPayoutWages(
            int totalEarned,
            Func<int, bool> depositBank,
            Func<int, bool> depositCash,
            out bool depositedToBank,
            out bool depositedToCash)
        {
            depositedToBank = false;
            depositedToCash = false;

            if (totalEarned <= 0)
            {
                return false;
            }

            depositedToBank = depositBank != null && depositBank(totalEarned);
            if (depositedToBank)
            {
                return true;
            }

            depositedToCash = depositCash != null && depositCash(totalEarned);
            return depositedToCash;
        }

        public ShiftCheckoutOutcome EvaluateCheckout(int selectedOptionIndex, long nowMs, int hourOfDay)
        {
            if (ActiveOrder == null ||
                selectedOptionIndex < 0 ||
                selectedOptionIndex >= ActiveOrder.ChangeOptions.Count)
            {
                return new ShiftCheckoutOutcome(
                    isCorrect: false,
                    selectedChange: 0,
                    expectedChange: 0,
                    baseWage: 0,
                    speedTip: 0,
                    streakBonus: 0,
                    nightBonus: 0,
                    penalty: 0,
                    totalEarned: 0,
                    title: "TIDAK VALID",
                    detail: "Pesanan tidak ditemukan.");
            }

            ShiftCustomerOrder order = ActiveOrder;
            int selectedChange = order.ChangeOptions[selectedOptionIndex];
            bool isCorrect = selectedOptionIndex == order.CorrectOptionIndex || selectedChange == order.ExpectedChange;
            long elapsedMs = Math.Max(0L, nowMs - order.OpenedAtMs);
            int nightBonus = IsNightShiftHour(hourOfDay) ? NightShiftBonus : 0;

            CustomersServed++;

            if (isCorrect)
            {
                AccurateCount++;
                CurrentStreak++;
                if (CurrentStreak > BestStreak)
                {
                    BestStreak = CurrentStreak;
                }

                int speedTip = elapsedMs <= FastCheckoutWindowMs
                    ? FastTipBonus
                    : (elapsedMs <= NormalCheckoutWindowMs ? NormalTipBonus : 0);
                int streakBonus = CurrentStreak >= 2
                    ? Math.Min(MaxStreakBonus, (CurrentStreak - 1) * StreakBonusStep)
                    : 0;
                int earned = BaseWagePerCustomer + speedTip + streakBonus + nightBonus;
                TotalEarned += earned;

                var parts = new List<string>(4) { $"Upah ${BaseWagePerCustomer}" };
                if (speedTip > 0) parts.Add($"Tip +${speedTip}");
                if (streakBonus > 0) parts.Add($"Streak +${streakBonus}");
                if (nightBonus > 0) parts.Add($"Malam +${nightBonus}");

                ActiveOrder = null;
                return new ShiftCheckoutOutcome(
                    isCorrect: true,
                    selectedChange: selectedChange,
                    expectedChange: order.ExpectedChange,
                    baseWage: BaseWagePerCustomer,
                    speedTip: speedTip,
                    streakBonus: streakBonus,
                    nightBonus: nightBonus,
                    penalty: 0,
                    totalEarned: earned,
                    title: $"PAS! +${earned}",
                    detail: string.Join(" | ", parts));
            }
            else
            {
                CurrentStreak = 0;
                int earned = Math.Max(MinWagePerCustomer, BaseWagePerCustomer - WrongChangePenalty + nightBonus);
                TotalEarned += earned;

                ActiveOrder = null;
                return new ShiftCheckoutOutcome(
                    isCorrect: false,
                    selectedChange: selectedChange,
                    expectedChange: order.ExpectedChange,
                    baseWage: BaseWagePerCustomer,
                    speedTip: 0,
                    streakBonus: 0,
                    nightBonus: nightBonus,
                    penalty: WrongChangePenalty,
                    totalEarned: earned,
                    title: $"SALAH KEMBALIAN! +${earned}",
                    detail: $"Seharusnya ${order.ExpectedChange} (Dipotong -${WrongChangePenalty})");
            }
        }

        public string BuildBankTransactionTitle()
        {
            return "Gaji Kasir - " + Store.Name;
        }

        public static ShiftCustomerOrder GenerateOrder(
            ShopBrand brand,
            ItemDefCatalog catalog,
            Random rng,
            long nowMs)
        {
            if (rng == null)
            {
                rng = new Random();
            }

            IReadOnlyList<ShopOffer> allOffers = ShopCatalog.OffersForBrand(brand);
            var everydayPool = new List<ShopOffer>(allOffers.Count);
            for (int i = 0; i < allOffers.Count; i++)
            {
                ShopOffer offer = allOffers[i];
                if (offer != null && offer.IsValid() && offer.Price <= 150)
                {
                    everydayPool.Add(offer);
                }
            }

            if (everydayPool.Count == 0)
            {
                everydayPool.Add(new ShopOffer("water", 5, ShopCategory.FoodAndDrink, 5));
                everydayPool.Add(new ShopOffer("snack", 8, ShopCategory.FoodAndDrink, 5));
                everydayPool.Add(new ShopOffer("coffee", 10, ShopCategory.FoodAndDrink, 5));
            }

            int distinctItems = Math.Min(everydayPool.Count, rng.Next(1, 4));
            var usedIndices = new HashSet<int>();
            var items = new List<ShiftCartItem>(distinctItems);
            int total = 0;

            for (int i = 0; i < distinctItems; i++)
            {
                int pick = rng.Next(everydayPool.Count);
                int guard = 0;
                while (usedIndices.Contains(pick) && guard++ < 16)
                {
                    pick = (pick + 1) % everydayPool.Count;
                }

                usedIndices.Add(pick);
                ShopOffer offer = everydayPool[pick];
                int maxQty = offer.Price <= 20 ? 3 : (offer.Price <= 50 ? 2 : 1);
                int qty = rng.Next(1, maxQty + 1);

                string label = offer.ItemName;
                if (catalog != null && catalog.TryGet(offer.ItemName, out ItemDef def) && !string.IsNullOrWhiteSpace(def.Label))
                {
                    label = def.Label;
                }

                var cartItem = new ShiftCartItem(offer.ItemName, label, offer.Price, qty);
                items.Add(cartItem);
                total += cartItem.Subtotal;
            }

            int cashTendered = PickRealisticCashTendered(total, rng);
            int expectedChange = cashTendered - total;
            List<int> options = BuildChangeOptions(expectedChange, cashTendered, rng, out int correctIndex);
            string customerName = CustomerNames[rng.Next(CustomerNames.Length)];

            return new ShiftCustomerOrder(
                customerName,
                items,
                total,
                cashTendered,
                options,
                correctIndex,
                nowMs);
        }

        public static int PickRealisticCashTendered(int totalPrice, Random rng)
        {
            if (totalPrice <= 0)
            {
                return 10;
            }

            // 15% chance customer pays exact cash ($0 change)
            if (rng != null && rng.Next(100) < 15)
            {
                return totalPrice;
            }

            // Next single bill denomination >= totalPrice
            for (int i = 0; i < BillDenominations.Length; i++)
            {
                if (BillDenominations[i] > totalPrice)
                {
                    // Occasionally pay with the bill one tier higher for mental math variety
                    if (i + 1 < BillDenominations.Length &&
                        BillDenominations[i + 1] <= 100 &&
                        rng != null &&
                        rng.Next(100) < 25)
                    {
                        return BillDenominations[i + 1];
                    }

                    return BillDenominations[i];
                }
            }

            // Round up to next multiple of 50
            return ((totalPrice / 50) + 1) * 50;
        }

        public static List<int> BuildChangeOptions(int expectedChange, int cashTendered, Random rng, out int correctIndex)
        {
            int safeExpected = Math.Max(0, expectedChange);
            var set = new HashSet<int> { safeExpected };
            int[] offsets = { -10, -5, -2, -1, 1, 2, 5, 10, 15, 20 };

            int attempts = 0;
            while (set.Count < ChangeOptionCount && attempts++ < 48)
            {
                int delta = offsets[(rng != null ? rng.Next(offsets.Length) : attempts % offsets.Length)];
                int candidate = safeExpected + delta;
                if (candidate >= 0 && candidate <= Math.Max(cashTendered, safeExpected + 25))
                {
                    set.Add(candidate);
                }
            }

            int fallback = safeExpected + 1;
            while (set.Count < ChangeOptionCount)
            {
                set.Add(fallback++);
            }

            var list = new List<int>(set);
            // Fisher-Yates shuffle
            if (rng != null)
            {
                for (int i = list.Count - 1; i > 0; i--)
                {
                    int j = rng.Next(i + 1);
                    int tmp = list[i];
                    list[i] = list[j];
                    list[j] = tmp;
                }
            }

            correctIndex = list.IndexOf(safeExpected);
            return list;
        }
    }
}
