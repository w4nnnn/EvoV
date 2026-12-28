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

    public readonly struct ShopShiftPoint
    {
        public ShopShiftPoint(float x, float y, float z, float heading)
        {
            X = x;
            Y = y;
            Z = z;
            Heading = heading;
        }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }

        public float Heading { get; }
    }

    /// <summary>
    /// Pure-C# interior navigation waypoints (door entrance, shelf browse spots, and 2-slot counter queue)
    /// computed from each store's brand geometry and clerk orientation so shoppers enter from the door,
    /// browse a shelf, queue behind the active customer, and walk back out after checkout.
    /// </summary>
    public sealed class ShopShiftWaypoints
    {
        public ShopShiftWaypoints(
            ShopShiftPoint entranceSpawn,
            ShopShiftPoint doorThreshold,
            ShopShiftPoint corridorHub,
            ShopShiftPoint counterSlot,
            ShopShiftPoint queueSlot2,
            ShopShiftPoint queueSlot3,
            IReadOnlyList<ShopShiftPoint> browseSpots)
        {
            EntranceSpawn = entranceSpawn;
            DoorThreshold = doorThreshold;
            CorridorHub = corridorHub;
            CounterSlot = counterSlot;
            QueueSlot2 = queueSlot2;
            QueueSlot3 = queueSlot3;
            BrowseSpots = browseSpots ?? Array.Empty<ShopShiftPoint>();
        }

        public ShopShiftPoint EntranceSpawn { get; }

        public ShopShiftPoint DoorThreshold { get; }

        public ShopShiftPoint CorridorHub { get; }

        public ShopShiftPoint CounterSlot { get; }

        public ShopShiftPoint QueueSlot2 { get; }

        public ShopShiftPoint QueueSlot3 { get; }

        public IReadOnlyList<ShopShiftPoint> BrowseSpots { get; }

        public static ShopShiftWaypoints BuildForStore(ShopLocation store)
        {
            if (store == null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            double rad = store.ClerkHeading * (Math.PI / 180.0);
            float fwdX = -(float)Math.Sin(rad);
            float fwdY = (float)Math.Cos(rad);
            float rightX = (float)Math.Cos(rad);
            float rightY = (float)Math.Sin(rad);
            float faceCounterHeading = (store.ClerkHeading + 180f) % 360f;
            float faceRightHeading = (store.ClerkHeading + 270f) % 360f;
            float faceLeftHeading = (store.ClerkHeading + 90f) % 360f;

            ShopShiftPoint Local(float fwd, float right, float heading)
            {
                return new ShopShiftPoint(
                    store.CounterX + fwdX * fwd + rightX * right,
                    store.CounterY + fwdY * fwd + rightY * right,
                    store.CounterZ,
                    heading);
            }

            ShopShiftPoint counterSlot = Local(0f, 0f, faceCounterHeading);
            ShopShiftPoint queueSlot2;
            ShopShiftPoint queueSlot3;
            ShopShiftPoint entranceSpawn;
            ShopShiftPoint doorThreshold;
            ShopShiftPoint corridorHub;
            List<ShopShiftPoint> browseSpots;

            switch (store.Brand)
            {
                case ShopBrand.Store247:
                    // 24/7 Supermarket: calibrated from live interior scans (all 9 branches share the same MLO shell).
                    // Glass entrance sits to clerk's right; all 6 verified shelf/cooler spots sit forward/left of the counter.
                    entranceSpawn = Local(3.35f, 2.60f, faceLeftHeading);
                    doorThreshold = Local(3.35f, 0.30f, faceLeftHeading);
                    corridorHub = Local(2.20f, -0.50f, faceCounterHeading);
                    queueSlot2 = Local(1.45f, -0.35f, faceCounterHeading);
                    queueSlot3 = Local(2.75f, -0.65f, faceCounterHeading);
                    browseSpots = new List<ShopShiftPoint>(6)
                    {
                        Local(2.60f, -2.50f, faceCounterHeading), // Aisle 1 (middle rack)
                        Local(5.60f, -3.95f, faceCounterHeading), // Aisle 2 (deep rack & back wall)
                        Local(6.75f, -0.60f, store.ClerkHeading), // Far front-right shelf / cooler
                        Local(0.50f, -2.50f, store.ClerkHeading), // Front rack near counter
                        Local(0.10f, -4.50f, faceLeftHeading),    // Side/back display rack
                        Local(-1.90f, -4.30f, faceCounterHeading) // Back-left cooler & coffee area
                    };
                    break;

                case ShopBrand.LtdGasoline:
                    // LTD Gasoline: calibrated from live interior scans (all 5 branches share the same MLO shell).
                    // Double glass doors sit forward-left (fwd=+4.31, right=-1.71); 9 verified racks/coolers span up to 11.4m deep.
                    entranceSpawn = Local(5.45f, -1.70f, faceCounterHeading);
                    doorThreshold = Local(3.15f, -1.70f, faceCounterHeading);
                    corridorHub = Local(2.35f, -0.35f, faceCounterHeading);
                    queueSlot2 = Local(1.45f, -0.35f, faceCounterHeading);
                    queueSlot3 = Local(2.65f, -0.80f, faceCounterHeading);
                    browseSpots = new List<ShopShiftPoint>(9)
                    {
                        Local(7.89f, -0.53f, faceLeftHeading),    // Front-left window display
                        Local(6.80f, 2.38f, store.ClerkHeading),  // Middle aisle 1
                        Local(10.22f, 1.62f, faceRightHeading),   // Deep front-left aisle
                        Local(10.38f, 4.64f, faceRightHeading),   // Back-left wall rack
                        Local(8.79f, 5.89f, faceRightHeading),    // Back-center cooler wall
                        Local(5.50f, 5.79f, faceRightHeading),    // Back-right cooler aisle
                        Local(2.61f, 2.91f, faceCounterHeading),  // Near-right rack
                        Local(3.50f, 1.12f, faceRightHeading),    // Center-front display
                        Local(1.83f, 4.45f, faceRightHeading)     // Right wall coffee/drink machine
                    };
                    break;

                case ShopBrand.RobsLiquor:
                    // Rob's Liquor: calibrated from live interior scans (all 5 branches share the same MLO shell).
                    // Single glass door sits forward-left (fwd=+5.45, right=-1.00); main open aisle runs along right=-0.8.
                    entranceSpawn = Local(6.60f, -1.00f, faceCounterHeading);
                    doorThreshold = Local(4.30f, -1.00f, faceCounterHeading);
                    corridorHub = Local(2.60f, -0.80f, faceCounterHeading);
                    queueSlot2 = Local(1.40f, -0.45f, faceCounterHeading);
                    queueSlot3 = Local(2.70f, -0.85f, faceCounterHeading);
                    browseSpots = new List<ShopShiftPoint>(5)
                    {
                        Local(0.28f, -3.10f, faceRightHeading),   // Left-side bottle rack near back
                        Local(2.79f, -3.18f, faceLeftHeading),    // Front-left wall cooler / rack
                        Local(3.45f, 1.81f, store.ClerkHeading),  // Front-right bottle wall
                        Local(1.36f, 2.30f, faceRightHeading),    // Far-right shelf / cooler
                        Local(2.13f, 1.60f, faceLeftHeading)      // Central bottle island
                    };
                    break;

                default:
                    // Ace Liquor (Sandy Shores) & fallback retail shell: calibrated from live interior scans.
                    // Double v_ilev_ml_door1 entrance sits straight ahead (fwd=+5.02); 5 verified coolers/racks span both wings.
                    entranceSpawn = Local(6.15f, -0.20f, faceCounterHeading);
                    doorThreshold = Local(3.85f, -0.20f, faceCounterHeading);
                    corridorHub = Local(2.40f, -0.20f, faceCounterHeading);
                    queueSlot2 = Local(1.45f, -0.20f, faceCounterHeading);
                    queueSlot3 = Local(2.75f, -0.30f, faceCounterHeading);
                    browseSpots = new List<ShopShiftPoint>(5)
                    {
                        Local(0.41f, 3.85f, faceRightHeading),    // Right/west wall cooler
                        Local(2.85f, 2.99f, faceRightHeading),    // Front-right cooler
                        Local(2.70f, -6.36f, faceLeftHeading),    // Far-left/east display wall
                        Local(-1.13f, -5.27f, faceCounterHeading),// Back-left bottle rack
                        Local(-0.22f, -6.15f, faceCounterHeading) // Back-left cooler wall
                    };
                    break;
            }

            return new ShopShiftWaypoints(
                entranceSpawn,
                doorThreshold,
                corridorHub,
                counterSlot,
                queueSlot2,
                queueSlot3,
                browseSpots);
        }

        /// <summary>
        /// Refines EntranceSpawn and DoorThreshold from a live pair of double glass entrance doors
        /// (midpoint + outward perpendicular normal facing away from the counter).
        /// </summary>
        public ShopShiftWaypoints WithDetectedDoubleDoor(
            float leftX,
            float leftY,
            float rightX,
            float rightY)
        {
            float midX = (leftX + rightX) * 0.5f;
            float midY = (leftY + rightY) * 0.5f;
            float toDoorX = midX - CounterSlot.X;
            float toDoorY = midY - CounterSlot.Y;
            float doorDistSq = toDoorX * toDoorX + toDoorY * toDoorY;
            if (doorDistSq < 3.0f * 3.0f || doorDistSq > 16.0f * 16.0f)
            {
                return this;
            }

            float tx = rightX - leftX;
            float ty = rightY - leftY;
            float tLen = (float)Math.Sqrt(tx * tx + ty * ty);

            float nx;
            float ny;
            float passX = midX;
            float passY = midY;
            if (tLen >= 0.25f && tLen <= 4.0f)
            {
                float ux = tx / tLen;
                float uy = ty / tLen;
                // Aim ~0.38m onto one swinging door leaf instead of the center seam/mullion
                // so shoppers push one door open cleanly without getting wedged between both leaves.
                float leafOffset = Math.Min(0.38f, tLen * 0.28f);
                passX = midX + ux * leafOffset;
                passY = midY + uy * leafOffset;

                nx = -uy;
                ny = ux;
                if (nx * toDoorX + ny * toDoorY < 0f)
                {
                    nx = -nx;
                    ny = -ny;
                }
            }
            else
            {
                float dLen = (float)Math.Sqrt(doorDistSq);
                nx = toDoorX / dLen;
                ny = toDoorY / dLen;
            }

            float inwardHeading = HeadingFromDirection(-nx, -ny);
            var entrance = new ShopShiftPoint(passX + nx * 1.15f, passY + ny * 1.15f, CounterSlot.Z, inwardHeading);
            var threshold = new ShopShiftPoint(passX - nx * 1.15f, passY - ny * 1.15f, CounterSlot.Z, inwardHeading);
            return new ShopShiftWaypoints(entrance, threshold, CorridorHub, CounterSlot, QueueSlot2, QueueSlot3, BrowseSpots);
        }

        /// <summary>
        /// Refines EntranceSpawn and DoorThreshold from a single live entrance door prop.
        /// </summary>
        public ShopShiftWaypoints WithDetectedSingleDoor(float doorX, float doorY)
        {
            float toDoorX = doorX - CounterSlot.X;
            float toDoorY = doorY - CounterSlot.Y;
            float doorDistSq = toDoorX * toDoorX + toDoorY * toDoorY;
            if (doorDistSq < 3.0f * 3.0f || doorDistSq > 16.0f * 16.0f)
            {
                return this;
            }

            float dLen = (float)Math.Sqrt(doorDistSq);
            float nx = toDoorX / dLen;
            float ny = toDoorY / dLen;
            float inwardHeading = HeadingFromDirection(-nx, -ny);
            var entrance = new ShopShiftPoint(doorX + nx * 1.15f, doorY + ny * 1.15f, CounterSlot.Z, inwardHeading);
            var threshold = new ShopShiftPoint(doorX - nx * 1.15f, doorY - ny * 1.15f, CounterSlot.Z, inwardHeading);
            return new ShopShiftWaypoints(entrance, threshold, CorridorHub, CounterSlot, QueueSlot2, QueueSlot3, BrowseSpots);
        }

        /// <summary>
        /// Plans a sequence of unique browse spot indices matching the number of distinct item types
        /// in a shopper's basket (e.g. 2x Snack + 1x Water = 2 distinct items -> 2 distinct racks),
        /// prioritizing spots not currently occupied by another shopper and avoiding repeating the
        /// immediately previous shopper's starting rack when possible.
        /// </summary>
        public static List<int> SelectBrowseRouteIndices(
            int distinctItemCount,
            int spotCount,
            int avoidStartIndex,
            IReadOnlyCollection<int> occupiedIndices,
            Random rng)
        {
            var route = new List<int>();
            if (spotCount <= 0)
            {
                return route;
            }

            int targetCount = Math.Max(1, Math.Min(distinctItemCount, spotCount));
            var occupied = occupiedIndices != null
                ? new HashSet<int>(occupiedIndices)
                : new HashSet<int>();

            var preferred = new List<int>(spotCount);
            var secondary = new List<int>(spotCount);
            var fallback = new List<int>(spotCount);

            for (int i = 0; i < spotCount; i++)
            {
                bool isOccupied = occupied.Contains(i);
                bool isAvoided = i == avoidStartIndex;
                if (!isOccupied && !isAvoided)
                {
                    preferred.Add(i);
                }
                else if (!isOccupied)
                {
                    secondary.Add(i);
                }
                else
                {
                    fallback.Add(i);
                }
            }

            ShuffleIndices(preferred, rng);
            ShuffleIndices(secondary, rng);
            ShuffleIndices(fallback, rng);

            void AppendFrom(List<int> bucket)
            {
                for (int i = 0; i < bucket.Count && route.Count < targetCount; i++)
                {
                    route.Add(bucket[i]);
                }
            }

            AppendFrom(preferred);
            AppendFrom(secondary);
            AppendFrom(fallback);
            return route;
        }

        private static void ShuffleIndices(List<int> list, Random rng)
        {
            if (rng == null || list.Count <= 1)
            {
                return;
            }

            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                int tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        private static float HeadingFromDirection(float dx, float dy)
        {
            float deg = (float)(Math.Atan2(-dx, dy) * (180.0 / Math.PI));
            deg %= 360f;
            return deg < 0f ? deg + 360f : deg;
        }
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
