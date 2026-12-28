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


    public enum ShiftPaymentMethod
    {
        Cash = 0,
        EdcCard = 1
    }

    public enum ShiftIdIssue
    {
        Valid = 0,
        Underage = 1,
        Expired = 2
    }

    public enum ShiftCheckoutStep
    {
        Scanning = 0,
        IdVerification = 1,
        CashPayment = 2,
        EdcPayment = 3
    }

    public enum ShiftTipKind
    {
        None = 0,
        KeepTheChange = 1,
        ExtraCash = 2
    }

    public sealed class ShiftCustomerIdCard
    {
        public ShiftCustomerIdCard(
            string fullName,
            int birthYear,
            string dobDisplay,
            int expiryYear,
            string expiryDisplay,
            string serialNumber,
            ShiftIdIssue issue)
        {
            FullName = string.IsNullOrWhiteSpace(fullName) ? "Pelanggan" : fullName.Trim();
            BirthYear = birthYear;
            DobDisplay = string.IsNullOrWhiteSpace(dobDisplay) ? "01/01/1995" : dobDisplay;
            ExpiryYear = expiryYear;
            ExpiryDisplay = string.IsNullOrWhiteSpace(expiryDisplay) ? "12/2028" : expiryDisplay;
            SerialNumber = string.IsNullOrWhiteSpace(serialNumber) ? "SA-1000-01" : serialNumber;
            Issue = issue;
        }

        public string FullName { get; }

        public int BirthYear { get; }

        public string DobDisplay { get; }

        public int ExpiryYear { get; }

        public string ExpiryDisplay { get; }

        public string SerialNumber { get; }

        public ShiftIdIssue Issue { get; }

        public bool IsValid => Issue == ShiftIdIssue.Valid;

        public bool IsResolved { get; internal set; }
    }

    public sealed class ShiftCashBill
    {
        public ShiftCashBill(int value, bool isCounterfeit, string serialNumber)
        {
            Value = Math.Max(1, value);
            IsCounterfeit = isCounterfeit;
            SerialNumber = string.IsNullOrWhiteSpace(serialNumber) ? "SA-4000-A1" : serialNumber;
        }

        public int Value { get; }

        public bool IsCounterfeit { get; internal set; }

        public string SerialNumber { get; internal set; }
    }

    public readonly struct ShiftStepFeedback
    {
        public ShiftStepFeedback(bool isPositive, string message, int bonusDelta, int penaltyDelta)
        {
            IsPositive = isPositive;
            Message = message ?? string.Empty;
            BonusDelta = bonusDelta;
            PenaltyDelta = penaltyDelta;
        }

        public bool IsPositive { get; }

        public string Message { get; }

        public int BonusDelta { get; }

        public int PenaltyDelta { get; }
    }

    public sealed class ShiftCartItem
    {
        public ShiftCartItem(
            string itemName,
            string label,
            int unitPrice,
            int quantity,
            bool isAgeRestricted = false,
            string barcode = null)
        {
            ItemName = itemName ?? string.Empty;
            Label = string.IsNullOrWhiteSpace(label) ? ItemName : label.Trim();
            UnitPrice = Math.Max(1, unitPrice);
            Quantity = Math.Max(1, quantity);
            IsAgeRestricted = isAgeRestricted;
            Barcode = string.IsNullOrWhiteSpace(barcode) ? "89910001" : barcode;
        }

        public string ItemName { get; }

        public string Label { get; }

        public int UnitPrice { get; }

        public int Quantity { get; }

        public bool IsAgeRestricted { get; }

        public string Barcode { get; }

        public bool IsScanned { get; internal set; }

        public bool IsRejected { get; internal set; }

        public int Subtotal => UnitPrice * Quantity;
    }

    public sealed class ShiftCustomerOrder
    {
        private readonly List<ShiftCashBill> _cashBills;

        public ShiftCustomerOrder(
            string customerName,
            IReadOnlyList<ShiftCartItem> items,
            int totalPrice,
            int cashTendered,
            IReadOnlyList<int> changeOptions,
            int correctOptionIndex,
            long openedAtMs,
            ShiftPaymentMethod paymentMethod = ShiftPaymentMethod.Cash,
            ShiftCustomerIdCard idCard = null,
            IReadOnlyList<ShiftCashBill> cashBills = null,
            string quote = null,
            ShiftTipKind tipKind = ShiftTipKind.None,
            int tipAmount = 0)
        {
            CustomerName = string.IsNullOrWhiteSpace(customerName) ? "Pelanggan" : customerName.Trim();
            Items = items ?? Array.Empty<ShiftCartItem>();
            TotalPrice = Math.Max(1, totalPrice);
            CashTendered = Math.Max(TotalPrice, cashTendered);
            ExpectedChange = CashTendered - TotalPrice;
            ChangeOptions = changeOptions ?? Array.Empty<int>();
            CorrectOptionIndex = correctOptionIndex;
            OpenedAtMs = openedAtMs;
            PaymentMethod = paymentMethod;
            IdCard = idCard;
            Quote = string.IsNullOrWhiteSpace(quote) ? "Ini aja ya, tolong diproses." : quote.Trim();
            TipKind = tipKind;
            TipAmount = Math.Max(0, tipAmount);
            CurrentStep = ShiftCheckoutStep.Scanning;

            _cashBills = new List<ShiftCashBill>();
            if (cashBills != null && cashBills.Count > 0)
            {
                for (int i = 0; i < cashBills.Count; i++)
                {
                    if (cashBills[i] != null)
                    {
                        _cashBills.Add(cashBills[i]);
                    }
                }
            }
            else
            {
                _cashBills.Add(new ShiftCashBill(CashTendered, isCounterfeit: false, serialNumber: "SA-5210-B4"));
            }
        }

        public string CustomerName { get; }

        public string Quote { get; }

        public IReadOnlyList<ShiftCartItem> Items { get; }

        public int TotalPrice { get; }

        public int CashTendered { get; private set; }

        public int ExpectedChange { get; private set; }

        public IReadOnlyList<int> ChangeOptions { get; }

        public int CorrectOptionIndex { get; }

        public long OpenedAtMs { get; internal set; }

        public ShiftPaymentMethod PaymentMethod { get; }

        public ShiftCustomerIdCard IdCard { get; }

        public IReadOnlyList<ShiftCashBill> CashBills => _cashBills;

        public ShiftCheckoutStep CurrentStep { get; internal set; }

        public bool CounterfeitResolved { get; internal set; }

        public int PendingBonus { get; internal set; }

        public int PendingPenalty { get; internal set; }

        public ShiftTipKind TipKind { get; private set; }

        public int TipAmount { get; private set; }

        public bool HasCounterfeitBill
        {
            get
            {
                for (int i = 0; i < _cashBills.Count; i++)
                {
                    if (_cashBills[i].IsCounterfeit)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public int ActiveTotalPrice
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < Items.Count; i++)
                {
                    if (Items[i].IsScanned && !Items[i].IsRejected)
                    {
                        sum += Items[i].Subtotal;
                    }
                }

                return sum;
            }
        }

        public int RawActiveChange
        {
            get
            {
                if (PaymentMethod == ShiftPaymentMethod.EdcCard)
                {
                    return 0;
                }

                return Math.Max(0, CashTendered - ActiveTotalPrice);
            }
        }

        public bool IsKeepTheChangeActive =>
            TipKind == ShiftTipKind.KeepTheChange &&
            PaymentMethod == ShiftPaymentMethod.Cash &&
            !HasCounterfeitBill &&
            RawActiveChange >= 1 &&
            RawActiveChange <= ShopShiftSession.MaxKeepTheChangeTip;

        public int ActiveExpectedChange => IsKeepTheChangeActive ? 0 : RawActiveChange;

        public int ActiveTipAmount =>
            IsKeepTheChangeActive
                ? RawActiveChange
                : (TipKind == ShiftTipKind.ExtraCash ? Math.Max(0, TipAmount) : 0);

        public bool AreAllItemsProcessed()
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (!Items[i].IsScanned && !Items[i].IsRejected)
                {
                    return false;
                }
            }

            return true;
        }

        internal void RecalculateCashTenderForActiveTotal(Random rng)
        {
            int remainingTotal = 0;
            for (int i = 0; i < Items.Count; i++)
            {
                if (!Items[i].IsRejected)
                {
                    remainingTotal += Items[i].Subtotal;
                }
            }

            if (remainingTotal <= 0)
            {
                CashTendered = 0;
                ExpectedChange = 0;
                _cashBills.Clear();
                TipKind = ShiftTipKind.None;
                TipAmount = 0;
                return;
            }

            if (PaymentMethod == ShiftPaymentMethod.Cash)
            {
                bool keepFake = HasCounterfeitBill && !CounterfeitResolved;
                List<ShiftCashBill> rebuilt = ShopShiftSession.BuildCashBills(remainingTotal, keepFake, rng, out int newTender);
                _cashBills.Clear();
                _cashBills.AddRange(rebuilt);
                CashTendered = newTender;
                ExpectedChange = Math.Max(0, CashTendered - remainingTotal);
                if (TipKind == ShiftTipKind.KeepTheChange)
                {
                    if (!HasCounterfeitBill && ExpectedChange >= 1 && ExpectedChange <= ShopShiftSession.MaxKeepTheChangeTip)
                    {
                        TipAmount = ExpectedChange;
                    }
                    else
                    {
                        TipKind = ShiftTipKind.None;
                        TipAmount = 0;
                    }
                }
            }
            else
            {
                CashTendered = remainingTotal;
                ExpectedChange = 0;
            }
        }

        internal void ReplaceCounterfeitBillsWithGenuine(Random rng)
        {
            int seed = rng != null ? rng.Next(2100, 9899) : 6420;
            for (int i = 0; i < _cashBills.Count; i++)
            {
                if (_cashBills[i].IsCounterfeit)
                {
                    _cashBills[i].IsCounterfeit = false;
                    _cashBills[i].SerialNumber = $"SA-{seed + i}-OK";
                }
            }

            CounterfeitResolved = true;
        }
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
            string detail,
            int customerTip = 0,
            ShiftTipKind tipKind = ShiftTipKind.None)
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
            CustomerTip = Math.Max(0, customerTip);
            TipKind = CustomerTip > 0 ? tipKind : ShiftTipKind.None;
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

        public int CustomerTip { get; }

        public ShiftTipKind TipKind { get; }
    }

    public sealed class ShopShiftReport
    {
        public ShopShiftReport(
            string storeName,
            string endReasonLabel,
            long durationMs,
            int customersServed,
            int accurateCount,
            int bestStreak,
            int idChecksCorrect,
            int counterfeitsCaught,
            int tippedCustomersCount,
            int wagesEarned,
            int tipsEarned,
            int totalEarned,
            string wageDestination,
            string tipDestination)
        {
            StoreName = string.IsNullOrWhiteSpace(storeName) ? "Toko Ritel" : storeName.Trim();
            EndReasonLabel = string.IsNullOrWhiteSpace(endReasonLabel) ? "Shift selesai" : endReasonLabel.Trim();
            DurationMs = Math.Max(0L, durationMs);
            DurationDisplay = FormatDuration(DurationMs);
            CustomersServed = Math.Max(0, customersServed);
            AccurateCount = Math.Max(0, Math.Min(CustomersServed, accurateCount));
            AccuracyPercent = CustomersServed > 0
                ? (int)Math.Round(100.0 * AccurateCount / CustomersServed)
                : 100;
            BestStreak = Math.Max(0, bestStreak);
            IdChecksCorrect = Math.Max(0, idChecksCorrect);
            CounterfeitsCaught = Math.Max(0, counterfeitsCaught);
            TippedCustomersCount = Math.Max(0, tippedCustomersCount);
            WagesEarned = Math.Max(0, wagesEarned);
            TipsEarned = Math.Max(0, tipsEarned);
            TotalEarned = Math.Max(0, totalEarned);
            WageDestination = string.IsNullOrWhiteSpace(wageDestination) ? "-" : wageDestination.Trim();
            TipDestination = string.IsNullOrWhiteSpace(tipDestination) ? "-" : tipDestination.Trim();
            Grade = ComputeGrade(CustomersServed, AccuracyPercent);
        }

        public string StoreName { get; }

        public string EndReasonLabel { get; }

        public long DurationMs { get; }

        public string DurationDisplay { get; }

        public int CustomersServed { get; }

        public int AccurateCount { get; }

        public int AccuracyPercent { get; }

        public int BestStreak { get; }

        public int IdChecksCorrect { get; }

        public int CounterfeitsCaught { get; }

        public int TippedCustomersCount { get; }

        public int WagesEarned { get; }

        public int TipsEarned { get; }

        public int TotalEarned { get; }

        public string WageDestination { get; }

        public string TipDestination { get; }

        public string Grade { get; }

        public static string ComputeGrade(int customersServed, int accuracyPercent)
        {
            if (customersServed <= 0)
            {
                return "-";
            }

            if (accuracyPercent >= 95 && customersServed >= 3)
            {
                return "S";
            }

            if (accuracyPercent >= 85)
            {
                return "A";
            }

            if (accuracyPercent >= 65)
            {
                return "B";
            }

            return "C";
        }

        public static string FormatDuration(long durationMs)
        {
            long totalSec = Math.Max(0L, durationMs / 1000L);
            long hours = totalSec / 3600L;
            long minutes = (totalSec % 3600L) / 60L;
            long seconds = totalSec % 60L;

            if (hours > 0L)
            {
                return $"{hours}j {minutes:00}m";
            }

            return $"{minutes}m {seconds:00}d";
        }
    }

}
