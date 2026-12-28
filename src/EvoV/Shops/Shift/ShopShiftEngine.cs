using System;
using System.Collections.Generic;
using EvoV.Inventory;

namespace EvoV.Shops
{
    /// <summary>
    /// Pure-C# state machine and economy calculator for Tactile Cashier Shift gameplay:
    /// barcode scanning, 21+ ID verification, UV counterfeit bill inspection, physical
    /// cash-drawer change assembly, and EDC card terminal confirmation.
    /// </summary>
    public sealed class ShopShiftSession
    {
        public const int CurrentYear = 2026;
        public const int MinimumLegalAge = 21;
        public const int BaseWagePerCustomer = 5;
        public const int FastTipBonus = 15;
        public const int NormalTipBonus = 8;
        public const long FastCheckoutWindowMs = 6000L;
        public const long NormalCheckoutWindowMs = 11000L;
        public const long TactileFastWindowMs = 14000L;
        public const long TactileNormalWindowMs = 24000L;
        public const int StreakBonusStep = 5;
        public const int MaxStreakBonus = 25;
        public const int MilestoneStreakInterval = 5;
        public const int MilestoneStreakBonus = 25;
        public const int NightShiftBonus = 3;
        public const int WrongChangePenalty = 5;
        public const int IdViolationPenalty = 10;
        public const int IdComplianceBonus = 4;
        public const int CounterfeitCatchBonus = 6;
        public const int CounterfeitAcceptPenalty = 10;
        public const int FalseAccusationPenalty = 4;
        public const int MaxKeepTheChangeTip = 8;
        public const int KeepTheChangeChancePercent = 35;
        public const int ExtraCashTipChancePercent = 30;
        public const int ExtraCashTipMin = 1;
        public const int ExtraCashTipMax = 5;
        public const int MinWagePerCustomer = 0;
        public const float BehindCounterStartRadiusMeters = 1.55f;
        public const float MaxShiftAbandonRadiusMeters = 7.50f;
        public const int ChangeOptionCount = 4;

        public static readonly int[] CashDrawerDenominations = { 50, 20, 10, 5, 1 };

        private static readonly string[] CustomerNames =
        {
            "Budi", "Sari", "Dedi", "Rina", "Agus", "Maya",
            "Tono", "Dewi", "Hendra", "Lina", "Fajar", "Nadia",
            "Raka", "Putri", "Bagas", "Wulan"
        };

        private static readonly string[] CustomerQuotes =
        {
            "Malam mas, ini aja ya.",
            "Lagi buru-buru nih, bisa cepat?",
            "Sekalian dicek totalnya ya bang.",
            "Tolong di-scan satu-satu, makasih.",
            "Buat stok malam di apartemen."
        };

        private static readonly int[] BillDenominations = { 5, 10, 20, 50, 100, 200, 300, 400, 500 };

        private static readonly ShiftCartItem[] AgeRestrictedTemplates =
        {
            new ShiftCartItem("cigarettes", "Redwood Rokok", 16, 1, isAgeRestricted: true, barcode: "89992101"),
            new ShiftCartItem("beer", "Pisswasser 6-Pack", 24, 1, isAgeRestricted: true, barcode: "89992188"),
            new ShiftCartItem("whiskey", "Macbeth Whiskey", 42, 1, isAgeRestricted: true, barcode: "89992240")
        };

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

        public int TipsEarned { get; private set; }

        public int TippedCustomersCount { get; private set; }

        public int WagesEarned => Math.Max(0, TotalEarned - TipsEarned);

        public int CounterfeitsCaught { get; private set; }

        public int IdChecksCorrect { get; private set; }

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

        /// <summary>
        /// Pre-generates a customer's basket when they enter the store so their shelf-browsing
        /// stop count matches the exact number of distinct item types they will bring to the counter.
        /// </summary>
        public ShiftCustomerOrder PrepareNextCustomerOrder(
            ItemDefCatalog catalog,
            Random rng,
            long nowMs,
            string overrideCustomerName = null)
        {
            return GenerateOrder(Store.Brand, catalog, rng ?? new Random(), nowMs, overrideCustomerName);
        }

        /// <summary>
        /// Activates a pre-generated customer order when the shopper arrives at the counter.
        /// </summary>
        public ShiftCustomerOrder ActivatePreparedCustomerOrder(ShiftCustomerOrder order, long nowMs)
        {
            if (order == null)
            {
                return null;
            }

            order.OpenedAtMs = nowMs;
            ActiveOrder = order;
            return ActiveOrder;
        }

        public void SetActiveOrderForTest(ShiftCustomerOrder order)
        {
            ActiveOrder = order;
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

        public bool TryScanItem(int itemIndex, out bool requiresIdCheck, out bool readyToFinishEmpty)
        {
            requiresIdCheck = false;
            readyToFinishEmpty = false;

            ShiftCustomerOrder order = ActiveOrder;
            if (order == null ||
                order.CurrentStep != ShiftCheckoutStep.Scanning ||
                itemIndex < 0 ||
                itemIndex >= order.Items.Count)
            {
                return false;
            }

            ShiftCartItem item = order.Items[itemIndex];
            if (item.IsScanned || item.IsRejected)
            {
                return false;
            }

            item.IsScanned = true;

            if (item.IsAgeRestricted && order.IdCard != null && !order.IdCard.IsResolved)
            {
                order.CurrentStep = ShiftCheckoutStep.IdVerification;
                requiresIdCheck = true;
                return true;
            }

            AdvanceAfterItemChange(order, out readyToFinishEmpty);
            return true;
        }

        public ShiftStepFeedback ResolveIdCheck(bool approve, Random rng, out bool readyToFinishEmpty)
        {
            readyToFinishEmpty = false;
            ShiftCustomerOrder order = ActiveOrder;
            if (order == null || order.CurrentStep != ShiftCheckoutStep.IdVerification || order.IdCard == null)
            {
                return new ShiftStepFeedback(false, "Tidak ada KTP untuk diperiksa.", 0, 0);
            }

            ShiftCustomerIdCard id = order.IdCard;
            id.IsResolved = true;
            ShiftStepFeedback feedback;

            if (approve)
            {
                if (id.IsValid)
                {
                    IdChecksCorrect++;
                    feedback = new ShiftStepFeedback(true, "KTP sah diverifikasi. Lanjutkan scan.", 0, 0);
                }
                else
                {
                    CurrentStreak = 0;
                    order.PendingPenalty += IdViolationPenalty;
                    string reason = id.Issue == ShiftIdIssue.Underage ? "di bawah umur (<21)" : "KTP kedaluwarsa";
                    feedback = new ShiftStepFeedback(
                        false,
                        $"Pelanggaran! Pembeli {reason} (-${IdViolationPenalty}).",
                        0,
                        IdViolationPenalty);
                }
            }
            else
            {
                for (int i = 0; i < order.Items.Count; i++)
                {
                    if (order.Items[i].IsAgeRestricted)
                    {
                        order.Items[i].IsRejected = true;
                        order.Items[i].IsScanned = false;
                    }
                }

                order.RecalculateCashTenderForActiveTotal(rng);

                if (!id.IsValid)
                {
                    IdChecksCorrect++;
                    order.PendingBonus += IdComplianceBonus;
                    string reason = id.Issue == ShiftIdIssue.Underage ? "di bawah umur" : "KTP kedaluwarsa";
                    feedback = new ShiftStepFeedback(
                        true,
                        $"Tepat! Barang 21+ ditolak ({reason}) +${IdComplianceBonus}.",
                        IdComplianceBonus,
                        0);
                }
                else
                {
                    CurrentStreak = 0;
                    order.PendingPenalty += FalseAccusationPenalty;
                    feedback = new ShiftStepFeedback(
                        false,
                        $"KTP sebenarnya sah! Pelanggan kesal (-${FalseAccusationPenalty}).",
                        0,
                        FalseAccusationPenalty);
                }
            }

            order.CurrentStep = ShiftCheckoutStep.Scanning;
            AdvanceAfterItemChange(order, out readyToFinishEmpty);
            return feedback;
        }

        public ShiftStepFeedback RejectCounterfeitCash(Random rng)
        {
            ShiftCustomerOrder order = ActiveOrder;
            if (order == null || order.CurrentStep != ShiftCheckoutStep.CashPayment)
            {
                return new ShiftStepFeedback(false, "Tidak ada uang tunai aktif.", 0, 0);
            }

            if (order.HasCounterfeitBill && !order.CounterfeitResolved)
            {
                CounterfeitsCaught++;
                order.ReplaceCounterfeitBillsWithGenuine(rng);
                order.PendingBonus += CounterfeitCatchBonus;
                return new ShiftStepFeedback(
                    true,
                    $"Uang palsu tertangkap! Diganti uang asli (+${CounterfeitCatchBonus}).",
                    CounterfeitCatchBonus,
                    0);
            }

            CurrentStreak = 0;
            order.PendingPenalty += FalseAccusationPenalty;
            return new ShiftStepFeedback(
                false,
                $"Uang tersebut asli! Pelanggan tersinggung (-${FalseAccusationPenalty}).",
                0,
                FalseAccusationPenalty);
        }

        public ShiftCheckoutOutcome CompleteCashCheckout(int givenChange, long nowMs, int hourOfDay)
        {
            ShiftCustomerOrder order = ActiveOrder;
            if (order == null)
            {
                return BuildInvalidOutcome();
            }

            int expectedChange = order.ActiveExpectedChange;
            long elapsedMs = Math.Max(0L, nowMs - order.OpenedAtMs);
            int nightBonus = IsNightShiftHour(hourOfDay) ? NightShiftBonus : 0;

            if (order.HasCounterfeitBill && !order.CounterfeitResolved)
            {
                CustomersServed++;
                CurrentStreak = 0;
                int totalPenalty = CounterfeitAcceptPenalty + order.PendingPenalty;
                int earned = Math.Max(MinWagePerCustomer, BaseWagePerCustomer - totalPenalty + nightBonus + order.PendingBonus);
                TotalEarned += earned;
                ActiveOrder = null;

                return new ShiftCheckoutOutcome(
                    isCorrect: false,
                    selectedChange: givenChange,
                    expectedChange: expectedChange,
                    baseWage: BaseWagePerCustomer,
                    speedTip: 0,
                    streakBonus: 0,
                    nightBonus: nightBonus,
                    penalty: totalPenalty,
                    totalEarned: earned,
                    title: $"TERIMA UANG PALSU! +${earned}",
                    detail: $"Uang palsu lolos cek UV (Dipotong -${totalPenalty})");
            }

            bool isCorrect = givenChange == expectedChange;
            return FinalizeTactileOutcome(
                order,
                isCorrect,
                selectedValue: givenChange,
                expectedValue: expectedChange,
                elapsedMs: elapsedMs,
                nightBonus: nightBonus,
                wrongTitle: "SALAH KEMBALIAN!",
                wrongDetail: $"Seharusnya ${expectedChange} (Dipotong -${WrongChangePenalty})");
        }

        public ShiftCheckoutOutcome CompleteEdcCheckout(int enteredAmount, long nowMs, int hourOfDay)
        {
            ShiftCustomerOrder order = ActiveOrder;
            if (order == null)
            {
                return BuildInvalidOutcome();
            }

            int expectedTotal = order.ActiveTotalPrice;
            long elapsedMs = Math.Max(0L, nowMs - order.OpenedAtMs);
            int nightBonus = IsNightShiftHour(hourOfDay) ? NightShiftBonus : 0;
            bool isCorrect = enteredAmount == expectedTotal;

            return FinalizeTactileOutcome(
                order,
                isCorrect,
                selectedValue: enteredAmount,
                expectedValue: expectedTotal,
                elapsedMs: elapsedMs,
                nightBonus: nightBonus,
                wrongTitle: "NOMINAL EDC SALAH!",
                wrongDetail: $"Seharusnya ${expectedTotal} (Dipotong -${WrongChangePenalty})");
        }

        public ShiftCheckoutOutcome CompleteCancelledOrder(long nowMs, int hourOfDay)
        {
            ShiftCustomerOrder order = ActiveOrder;
            if (order == null)
            {
                return BuildInvalidOutcome();
            }

            int nightBonus = IsNightShiftHour(hourOfDay) ? NightShiftBonus : 0;
            bool cleanCompliance = order.PendingPenalty == 0;
            CustomersServed++;
            int milestoneBonus = 0;
            if (cleanCompliance)
            {
                AccurateCount++;
                CurrentStreak++;
                if (CurrentStreak > BestStreak) BestStreak = CurrentStreak;
                if (CurrentStreak > 0 && CurrentStreak % MilestoneStreakInterval == 0)
                {
                    milestoneBonus = MilestoneStreakBonus;
                }
            }
            else
            {
                CurrentStreak = 0;
            }

            int earned = Math.Max(
                MinWagePerCustomer,
                BaseWagePerCustomer + milestoneBonus + order.PendingBonus + nightBonus - order.PendingPenalty);
            TotalEarned += earned;
            ActiveOrder = null;

            return new ShiftCheckoutOutcome(
                isCorrect: cleanCompliance,
                selectedChange: 0,
                expectedChange: 0,
                baseWage: BaseWagePerCustomer,
                speedTip: 0,
                streakBonus: milestoneBonus,
                nightBonus: nightBonus,
                penalty: order.PendingPenalty,
                totalEarned: earned,
                title: cleanCompliance ? $"BATAL BELANJA +${earned}" : $"TRANSAKSI BATAL +${earned}",
                detail: cleanCompliance
                    ? (milestoneBonus > 0 ? $"Barang 21+ ditolak, Target {CurrentStreak}x +${milestoneBonus}" : "Barang 21+ ditolak sesuai aturan.")
                    : $"Barang ditolak (Denda -${order.PendingPenalty})");
        }

        private ShiftCheckoutOutcome FinalizeTactileOutcome(
            ShiftCustomerOrder order,
            bool isCorrect,
            int selectedValue,
            int expectedValue,
            long elapsedMs,
            int nightBonus,
            string wrongTitle,
            string wrongDetail)
        {
            CustomersServed++;

            if (isCorrect)
            {
                AccurateCount++;
                CurrentStreak++;
                if (CurrentStreak > BestStreak)
                {
                    BestStreak = CurrentStreak;
                }

                int milestoneBonus = (CurrentStreak > 0 && CurrentStreak % MilestoneStreakInterval == 0)
                    ? MilestoneStreakBonus
                    : 0;
                int customerTip = 0;
                ShiftTipKind awardedTipKind = ShiftTipKind.None;
                if (order.PendingPenalty == 0 && order.ActiveTipAmount > 0)
                {
                    customerTip = order.ActiveTipAmount;
                    awardedTipKind = order.IsKeepTheChangeActive ? ShiftTipKind.KeepTheChange : order.TipKind;
                }

                int earned = Math.Max(
                    MinWagePerCustomer,
                    BaseWagePerCustomer + milestoneBonus + nightBonus + order.PendingBonus + customerTip - order.PendingPenalty);
                TotalEarned += earned;
                if (customerTip > 0)
                {
                    TipsEarned += customerTip;
                    TippedCustomersCount++;
                }

                var parts = new List<string>(6) { $"Upah ${BaseWagePerCustomer}" };
                if (customerTip > 0)
                {
                    parts.Add(awardedTipKind == ShiftTipKind.KeepTheChange
                        ? $"Tip Kembalian +${customerTip}"
                        : $"Tip Pelanggan +${customerTip}");
                }
                if (milestoneBonus > 0) parts.Add($"Target {CurrentStreak}x +${milestoneBonus}");
                if (nightBonus > 0) parts.Add($"Malam +${nightBonus}");
                if (order.PendingBonus > 0) parts.Add($"Teliti +${order.PendingBonus}");
                if (order.PendingPenalty > 0) parts.Add($"Denda -${order.PendingPenalty}");

                ActiveOrder = null;
                return new ShiftCheckoutOutcome(
                    isCorrect: true,
                    selectedChange: selectedValue,
                    expectedChange: expectedValue,
                    baseWage: BaseWagePerCustomer,
                    speedTip: 0,
                    streakBonus: milestoneBonus,
                    nightBonus: nightBonus,
                    penalty: order.PendingPenalty,
                    totalEarned: earned,
                    title: $"PAS! +${earned}",
                    detail: string.Join(", ", parts),
                    customerTip: customerTip,
                    tipKind: awardedTipKind);
            }
            else
            {
                CurrentStreak = 0;
                int totalPenalty = WrongChangePenalty + order.PendingPenalty;
                int earned = Math.Max(MinWagePerCustomer, BaseWagePerCustomer - totalPenalty + nightBonus + order.PendingBonus);
                TotalEarned += earned;

                ActiveOrder = null;
                return new ShiftCheckoutOutcome(
                    isCorrect: false,
                    selectedChange: selectedValue,
                    expectedChange: expectedValue,
                    baseWage: BaseWagePerCustomer,
                    speedTip: 0,
                    streakBonus: 0,
                    nightBonus: nightBonus,
                    penalty: totalPenalty,
                    totalEarned: earned,
                    title: $"{wrongTitle} +${earned}",
                    detail: wrongDetail);
            }
        }

        private static void AdvanceAfterItemChange(ShiftCustomerOrder order, out bool readyToFinishEmpty)
        {
            readyToFinishEmpty = false;
            if (!order.AreAllItemsProcessed())
            {
                return;
            }

            if (order.ActiveTotalPrice <= 0)
            {
                readyToFinishEmpty = true;
                return;
            }

            order.CurrentStep = order.PaymentMethod == ShiftPaymentMethod.EdcCard
                ? ShiftCheckoutStep.EdcPayment
                : ShiftCheckoutStep.CashPayment;
        }

        private static ShiftCheckoutOutcome BuildInvalidOutcome()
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
                return BuildInvalidOutcome();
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
                    detail: string.Join(", ", parts));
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

        public static bool TryPayoutTips(
            int tipsEarned,
            Func<int, bool> depositCash,
            Func<int, bool> depositBank,
            out bool depositedToCash,
            out bool depositedToBank)
        {
            depositedToCash = false;
            depositedToBank = false;

            if (tipsEarned <= 0)
            {
                return false;
            }

            depositedToCash = depositCash != null && depositCash(tipsEarned);
            if (depositedToCash)
            {
                return true;
            }

            depositedToBank = depositBank != null && depositBank(tipsEarned);
            return depositedToBank;
        }

        public string BuildBankTransactionTitle()
        {
            return "Gaji Kasir - " + Store.Name;
        }

        public string BuildTipBankTransactionTitle()
        {
            return "Tip Kasir - " + Store.Name;
        }

        public ShopShiftReport BuildReport(
            long endedAtMs,
            string endReasonLabel,
            string wageDestination,
            string tipDestination)
        {
            long durationMs = endedAtMs > StartedAtMs ? endedAtMs - StartedAtMs : 0L;
            return new ShopShiftReport(
                storeName: Store.Name,
                endReasonLabel: endReasonLabel,
                durationMs: durationMs,
                customersServed: CustomersServed,
                accurateCount: AccurateCount,
                bestStreak: BestStreak,
                idChecksCorrect: IdChecksCorrect,
                counterfeitsCaught: CounterfeitsCaught,
                tippedCustomersCount: TippedCustomersCount,
                wagesEarned: WagesEarned,
                tipsEarned: TipsEarned,
                totalEarned: TotalEarned,
                wageDestination: wageDestination,
                tipDestination: tipDestination);
        }

        public static ShiftCustomerOrder GenerateOrder(
            ShopBrand brand,
            ItemDefCatalog catalog,
            Random rng,
            long nowMs,
            string overrideCustomerName = null)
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

            bool isLiquorStore = brand == ShopBrand.RobsLiquor || brand == ShopBrand.AceLiquor;
            bool includeAgeRestricted = rng.Next(100) < (isLiquorStore ? 65 : 25);

            for (int i = 0; i < distinctItems; i++)
            {
                if (i == 0 && includeAgeRestricted)
                {
                    ShiftCartItem tpl = AgeRestrictedTemplates[rng.Next(AgeRestrictedTemplates.Length)];
                    var restrictedItem = new ShiftCartItem(
                        tpl.ItemName,
                        tpl.Label,
                        tpl.UnitPrice,
                        quantity: 1,
                        isAgeRestricted: true,
                        barcode: tpl.Barcode);
                    items.Add(restrictedItem);
                    total += restrictedItem.Subtotal;
                    continue;
                }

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

                string barcode = "8991" + (1000 + Math.Abs(offer.ItemName.GetHashCode()) % 8999);
                var cartItem = new ShiftCartItem(offer.ItemName, label, offer.Price, qty, isAgeRestricted: false, barcode: barcode);
                items.Add(cartItem);
                total += cartItem.Subtotal;
            }

            string customerName = !string.IsNullOrWhiteSpace(overrideCustomerName)
                ? overrideCustomerName.Trim()
                : CustomerNames[rng.Next(CustomerNames.Length)];
            string quote = CustomerQuotes[rng.Next(CustomerQuotes.Length)];

            ShiftCustomerIdCard idCard = includeAgeRestricted
                ? BuildCustomerIdCard(customerName, rng)
                : null;

            ShiftPaymentMethod payMethod = rng.Next(100) < 30
                ? ShiftPaymentMethod.EdcCard
                : ShiftPaymentMethod.Cash;

            bool hasCounterfeit = payMethod == ShiftPaymentMethod.Cash && rng.Next(100) < 25;
            List<ShiftCashBill> bills = BuildCashBills(total, hasCounterfeit, rng, out int cashTendered);

            int expectedChange = cashTendered - total;
            List<int> options = BuildChangeOptions(expectedChange, cashTendered, rng, out int correctIndex);

            ShiftTipKind tipKind = ShiftTipKind.None;
            int tipAmount = 0;
            if (payMethod == ShiftPaymentMethod.Cash &&
                !hasCounterfeit &&
                expectedChange >= 1 &&
                expectedChange <= MaxKeepTheChangeTip &&
                rng.Next(100) < KeepTheChangeChancePercent)
            {
                tipKind = ShiftTipKind.KeepTheChange;
                tipAmount = expectedChange;
            }
            else if (rng.Next(100) < ExtraCashTipChancePercent)
            {
                tipKind = ShiftTipKind.ExtraCash;
                tipAmount = rng.Next(ExtraCashTipMin, ExtraCashTipMax + 1);
            }

            return new ShiftCustomerOrder(
                customerName,
                items,
                total,
                cashTendered,
                options,
                correctIndex,
                nowMs,
                paymentMethod: payMethod,
                idCard: idCard,
                cashBills: bills,
                quote: quote,
                tipKind: tipKind,
                tipAmount: tipAmount);
        }

        public static ShiftCustomerIdCard BuildCustomerIdCard(string fullName, Random rng)
        {
            if (rng == null)
            {
                rng = new Random();
            }

            int roll = rng.Next(100);
            ShiftIdIssue issue = roll < 32
                ? ShiftIdIssue.Underage
                : (roll < 52 ? ShiftIdIssue.Expired : ShiftIdIssue.Valid);

            int birthYear = issue == ShiftIdIssue.Underage
                ? rng.Next(CurrentYear - 19, CurrentYear - 16)
                : rng.Next(1980, CurrentYear - 22);
            int expYear = issue == ShiftIdIssue.Expired
                ? rng.Next(2022, CurrentYear)
                : rng.Next(CurrentYear + 1, CurrentYear + 5);

            int day = rng.Next(1, 29);
            int month = rng.Next(1, 13);
            int expMonth = rng.Next(1, 13);

            string dob = $"{day:00}/{month:00}/{birthYear}";
            string exp = $"{expMonth:00}/{expYear}";
            string serial = $"SA-{rng.Next(1000, 9999)}-{rng.Next(10, 99)}";

            return new ShiftCustomerIdCard(fullName, birthYear, dob, expYear, exp, serial, issue);
        }

        public static List<ShiftCashBill> BuildCashBills(
            int totalPrice,
            bool hasCounterfeit,
            Random rng,
            out int cashTendered)
        {
            int target = PickRealisticCashTendered(totalPrice, rng);
            var bills = new List<ShiftCashBill>(3);

            if (target <= 10)
            {
                bills.Add(MakeBill(10, hasCounterfeit, rng));
                cashTendered = 10;
            }
            else if (target <= 20)
            {
                bills.Add(MakeBill(20, hasCounterfeit, rng));
                cashTendered = 20;
            }
            else if (target <= 40)
            {
                bills.Add(MakeBill(20, hasCounterfeit, rng));
                bills.Add(MakeBill(20, false, rng));
                cashTendered = 40;
            }
            else if (target <= 50)
            {
                bills.Add(MakeBill(50, hasCounterfeit, rng));
                cashTendered = 50;
            }
            else if (target <= 70)
            {
                bills.Add(MakeBill(50, hasCounterfeit, rng));
                bills.Add(MakeBill(20, false, rng));
                cashTendered = 70;
            }
            else if (target <= 100)
            {
                bills.Add(MakeBill(100, hasCounterfeit, rng));
                cashTendered = 100;
            }
            else
            {
                int fiveHundreds = target / 500;
                int remAfter500 = target - fiveHundreds * 500;
                for (int i = 0; i < fiveHundreds; i++)
                {
                    bills.Add(MakeBill(500, hasCounterfeit && i == 0, rng));
                }

                int hundreds = remAfter500 / 100;
                int rem = remAfter500 - hundreds * 100;
                for (int i = 0; i < hundreds; i++)
                {
                    bills.Add(MakeBill(100, hasCounterfeit && bills.Count == 0, rng));
                }

                if (rem > 0)
                {
                    int topUp = rem <= 20 ? 20 : (rem <= 50 ? 50 : 100);
                    bills.Add(MakeBill(topUp, false, rng));
                    cashTendered = fiveHundreds * 500 + hundreds * 100 + topUp;
                }
                else
                {
                    cashTendered = fiveHundreds * 500 + hundreds * 100;
                }
            }

            if (cashTendered < totalPrice)
            {
                int diff = totalPrice - cashTendered;
                int extra = diff <= 10 ? 10 : (diff <= 20 ? 20 : (diff <= 50 ? 50 : 100));
                bills.Add(MakeBill(extra, false, rng));
                cashTendered += extra;
            }

            return bills;
        }

        private static ShiftCashBill MakeBill(int value, bool isCounterfeit, Random rng)
        {
            string serial = $"SA-{(rng != null ? rng.Next(2100, 9899) : 5421)}-{(char)('A' + (rng != null ? rng.Next(0, 20) : 2))}{(rng != null ? rng.Next(1, 9) : 4)}";
            return new ShiftCashBill(value, isCounterfeit, serial);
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
