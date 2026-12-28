using System;
using System.Collections.Generic;
using EvoV.Interiors;
using EvoV.Inventory;

namespace EvoV.Shops
{
    public sealed partial class ShopBusinessService
    {
        public bool TryToggleAutoRestock(string storeId, out bool enabled, out string message)
        {
            enabled = false;
            ShopBusinessRecord rec = GetRecord(storeId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            if (rec.LogisticsStaff == null)
            {
                message = "Rekrut karyawan Logistik terlebih dahulu untuk mengaktifkan auto-restock.";
                return false;
            }

            rec.AutoRestockEnabled = !rec.AutoRestockEnabled;
            enabled = rec.AutoRestockEnabled;
            _autoRestockLowFundsNotified.Remove(rec.StoreId);
            IsDirty = true;
            message = enabled
                ? $"Auto-restock diaktifkan ({rec.LogisticsStaff.Name} akan otomatis mengisi stok menipis)."
                : "Auto-restock dinonaktifkan.";
            return true;
        }

        public int ComputeLogisticsCartRestockCost(
            string storeId,
            IReadOnlyList<ShopItemStockEntry> items,
            out int validUnits,
            out int rawGoodsSubtotal,
            out int discountAmount,
            out float totalWeightKg)
        {
            validUnits = 0;
            rawGoodsSubtotal = 0;
            discountAmount = 0;
            totalWeightKg = 0f;

            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || items == null || items.Count == 0)
            {
                return 0;
            }

            for (int i = 0; i < items.Count; i++)
            {
                ShopItemStockEntry req = items[i];
                if (req == null || string.IsNullOrWhiteSpace(req.ItemName) || req.Quantity <= 0)
                {
                    continue;
                }

                ShopOffer offer = ShopItemStockCatalog.FindRetailOffer(req.ItemName);
                if (offer == null)
                {
                    continue;
                }

                validUnits += req.Quantity;
                rawGoodsSubtotal += req.Quantity * ShopItemStockCatalog.GetUnitRestockCost(offer);
                totalWeightKg += req.Quantity * ShopItemStockCatalog.GetRetailItemWeightKg(offer.ItemName);
            }

            if (validUnits <= 0 || rawGoodsSubtotal <= 0)
            {
                return 0;
            }

            double discRate = ShopStaffCatalog.GetLogisticsWholesaleDiscount(rec.LogisticsStaff);
            discountAmount = discRate > 0.0 ? (int)Math.Round(rawGoodsSubtotal * discRate) : 0;
            return Math.Max(1, rawGoodsSubtotal - discountAmount);
        }

        public bool TryDispatchLogisticsRestockCart(
            string storeId,
            IReadOnlyList<ShopItemStockEntry> items,
            int availableBank,
            Func<int, string, bool> debitBank,
            out int totalCost,
            out string message,
            Func<string, ItemDef> resolveItemDef = null)
        {
            totalCost = 0;
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            if (rec.LogisticsStaff == null)
            {
                message = "Belum ada karyawan Logistik. Rekrut di menu Karyawan terlebih dahulu.";
                return false;
            }

            if (rec.LogisticsStaff.IsOnTraumaLeave)
            {
                message = $"{rec.LogisticsStaff.Name} sedang cuti trauma dan belum bisa mengambil stok.";
                return false;
            }

            if (rec.LogisticsTripRemainingMs > 0L)
            {
                message = $"{rec.LogisticsStaff.Name} sedang dalam perjalanan mengambil stok.";
                return false;
            }

            totalCost = ComputeLogisticsCartRestockCost(storeId, items, out int validUnits, out _, out _, out float cartKg);
            if (validUnits <= 0 || totalCost <= 0)
            {
                message = "Keranjang restok masih kosong.";
                return false;
            }

            float maxTripKg = ShopStaffCatalog.GetLogisticsMaxTripWeightKg(rec.LogisticsStaff);
            if (cartKg > maxTripKg + 0.05f)
            {
                message = $"Muatan ({cartKg:0.0} kg) melebihi kapasitas angkut {rec.LogisticsStaff.Name} ({maxTripKg:0} kg/trip).";
                return false;
            }

            if (!CanWarehouseFitCart(storeId, items, resolveItemDef, out _, out float remainingKg, out int needSlots, out int freeSlots))
            {
                message = needSlots > freeSlots
                    ? $"Slot gudang tidak cukup (butuh {needSlots} slot, tersisa {freeSlots})."
                    : $"Sisa kapasitas berat gudang ({remainingKg:0.0} kg) tidak cukup untuk muatan ini.";
                return false;
            }

            if (availableBank < totalCost)
            {
                message = $"Saldo Maze Bank tidak cukup (butuh ${totalCost:N0}).";
                return false;
            }

            if (debitBank == null || !debitBank(totalCost, $"Logistik {storeId}"))
            {
                message = "Pembayaran restok logistik gagal diproses.";
                return false;
            }

            var cargo = new List<ShopItemStockEntry>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                ShopItemStockEntry req = items[i];
                if (req != null && !string.IsNullOrWhiteSpace(req.ItemName) && req.Quantity > 0 && ShopItemStockCatalog.IsRetailCatalogItem(req.ItemName))
                {
                    cargo.Add(new ShopItemStockEntry(req.ItemName, req.Quantity));
                }
            }

            long durationMs = ShopStaffCatalog.GetLogisticsTripDurationMs(rec.LogisticsStaff);
            rec.PendingLogisticsCargo = cargo;
            rec.PendingLogisticsCost = totalCost;
            rec.PendingLogisticsWasAuto = false;
            rec.LogisticsTripRemainingMs = durationMs;
            rec.LogisticsTripTotalMs = durationMs;
            rec.LifetimeRestockCost += totalCost;
            _autoRestockLowFundsNotified.Remove(rec.StoreId);
            IsDirty = true;

            int mins = (int)Math.Max(1, Math.Round(durationMs / 60000.0));
            message = $"{rec.LogisticsStaff.Name} berangkat mengambil {validUnits} unit stok (-${totalCost:N0}, estimasi ~{mins} menit).";
            return true;
        }

        private void AdvanceLogisticsStaff(
            ShopBusinessRecord rec,
            ShopBusinessSpec spec,
            long deltaMs,
            Func<int, string, bool> debitBankForAutoRestock,
            List<ShopBusinessTickEvent> outEvents,
            Func<string, ItemDef> resolveItemDef = null)
        {
            if (rec == null || spec == null || rec.LogisticsStaff == null)
            {
                return;
            }

            // Phase A: Active delivery trip countdown & shelf unloading ("menurunkan stok")
            if (rec.LogisticsTripRemainingMs > 0L)
            {
                rec.LogisticsTripRemainingMs = Math.Max(0L, rec.LogisticsTripRemainingMs - deltaMs);
                IsDirty = true;
                if (rec.LogisticsTripRemainingMs <= 0L)
                {
                    int unloadedUnits = UnloadIncomingStockWithOverflowRefund(
                        rec,
                        spec,
                        rec.PendingLogisticsCargo,
                        applyLogisticsDiscount: true,
                        out int refundedUnits,
                        out int refundAmount);
                    int spentCost = Math.Max(0, rec.PendingLogisticsCost - refundAmount);
                    bool wasAuto = rec.PendingLogisticsWasAuto;
                    rec.PendingLogisticsCargo?.Clear();
                    rec.PendingLogisticsCost = 0;
                    rec.PendingLogisticsWasAuto = false;
                    rec.LogisticsTripTotalMs = 0L;
                    rec.LogisticsStaff.LifetimeSalesHandled++;
                    IsDirty = true;

                    string modeTag = wasAuto ? "Auto-Restok" : "Logistik";
                    string overflowNote = refundedUnits > 0
                        ? $" (gudang penuh: {refundedUnits} unit direfund +${refundAmount:N0} ke brankas)"
                        : string.Empty;
                    outEvents?.Add(new ShopBusinessTickEvent(
                        rec.StoreId,
                        ShopBusinessTickEventKind.LogisticsRestockCompleted,
                        spentCost,
                        $"{rec.LogisticsStaff.Name} ({modeTag}) menurunkan {unloadedUnits} unit stok ke etalase{overflowNote}"));
                }

                return;
            }

            // Phase B: Auto-restock trigger based on balanced per-item fill ratio & warehouse weight cap
            if (!rec.AutoRestockEnabled || rec.LogisticsStaff.IsOnTraumaLeave)
            {
                return;
            }

            if (_autoRestockCheckCooldownMs.TryGetValue(rec.StoreId, out long remainingCooldownMs) && remainingCooldownMs > 0L)
            {
                remainingCooldownMs -= Math.Max(0L, deltaMs);
                if (remainingCooldownMs > 0L)
                {
                    _autoRestockCheckCooldownMs[rec.StoreId] = remainingCooldownMs;
                    return;
                }
            }

            _autoRestockCheckCooldownMs[rec.StoreId] = AutoRestockCheckIntervalMs;

            float warehouseMaxKg = rec.WarehouseStash != null && rec.WarehouseStash.MaxWeightKg > 10f
                ? rec.WarehouseStash.MaxWeightKg
                : ShopItemStockCatalog.GetWarehouseMaxWeightKg(spec.Tier);

            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            if (offers.Count == 0)
            {
                return;
            }

            var qtyMap = new Dictionary<string, int>(rec.ItemStocks?.Count ?? 0, StringComparer.OrdinalIgnoreCase);
            if (rec.ItemStocks != null)
            {
                for (int i = 0; i < rec.ItemStocks.Count; i++)
                {
                    ShopItemStockEntry e = rec.ItemStocks[i];
                    if (e != null && !string.IsNullOrWhiteSpace(e.ItemName))
                    {
                        qtyMap[e.ItemName] = Math.Max(0, e.Quantity);
                    }
                }
            }

            double ratioSum = 0.0;
            int criticalCount = 0;
            float currentWeightKg = 0f;
            var candidates = new List<Tuple<ShopOffer, int, int, double>>(offers.Count);

            for (int i = 0; i < offers.Count; i++)
            {
                ShopOffer offer = offers[i];
                int cap = ShopItemStockCatalog.GetRetailCapacity(offer.ItemName, spec.Tier, warehouseMaxKg);
                int cur = qtyMap.TryGetValue(offer.ItemName, out int q) ? q : 0;
                double ratio = cap > 0 ? Math.Min(1.0, Math.Max(0.0, cur / (double)cap)) : 1.0;
                ratioSum += ratio;
                if (ratio < 0.20)
                {
                    criticalCount++;
                }

                currentWeightKg += cur * ShopItemStockCatalog.GetRetailItemWeightKg(offer.ItemName);
                candidates.Add(Tuple.Create(offer, cur, cap, ratio));
            }

            double avgRatio = ratioSum / offers.Count;
            if (avgRatio >= 0.30 && criticalCount < 3)
            {
                return;
            }

            // Sort emptiest items first so light & heavy critical items are prioritized fairly
            candidates.Sort((a, b) => a.Item4.CompareTo(b.Item4));

            var existingWarehouseDefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int freeWarehouseSlots = int.MaxValue;
            if (rec.WarehouseStash != null)
            {
                var occupiedSlots = new HashSet<int>();
                float stashWeightKg = 0f;
                if (rec.WarehouseStash.Items != null)
                {
                    for (int i = 0; i < rec.WarehouseStash.Items.Count; i++)
                    {
                        InventoryItem it = rec.WarehouseStash.Items[i];
                        if (it == null || it.Amount <= 0 || string.IsNullOrWhiteSpace(it.DefName))
                        {
                            continue;
                        }

                        existingWarehouseDefs.Add(it.DefName);
                        if (it.Slot >= 0 && it.Slot < rec.WarehouseStash.MaxSlots)
                        {
                            occupiedSlots.Add(it.Slot);
                        }

                        ItemDef resolved = resolveItemDef?.Invoke(it.DefName);
                        float itemKg = resolved != null && resolved.WeightGrams > 0f
                            ? resolved.WeightGrams / 1000f
                            : ShopItemStockCatalog.GetRetailItemWeightKg(it.DefName);
                        stashWeightKg += it.Amount * itemKg;
                    }
                }

                // Include non-catalog personal items stored in the warehouse stash so auto-restock
                // never orders past MaxWeightKg.
                currentWeightKg = Math.Max(currentWeightKg, stashWeightKg);
                freeWarehouseSlots = Math.Max(0, rec.WarehouseStash.MaxSlots - occupiedSlots.Count);
            }

            float maxTripKg = ShopStaffCatalog.GetLogisticsMaxTripWeightKg(rec.LogisticsStaff);
            float remainingWarehouseKg = Math.Max(0f, (warehouseMaxKg * 0.98f) - currentWeightKg);
            float remainingTripKg = Math.Min(maxTripKg, remainingWarehouseKg);
            float targetFrac = ShopStaffCatalog.GetLogisticsAutoFillTargetFraction(rec.LogisticsStaff);

            var autoCargo = new List<ShopItemStockEntry>(offers.Count);
            int totalUnits = 0;
            for (int i = 0; i < candidates.Count; i++)
            {
                ShopOffer offer = candidates[i].Item1;
                int cur = candidates[i].Item2;
                int cap = candidates[i].Item3;
                int targetQty = Math.Max(1, (int)Math.Round(cap * targetFrac));
                int needed = targetQty - cur;
                if (needed <= 0)
                {
                    continue;
                }

                bool needsNewSlot = !existingWarehouseDefs.Contains(offer.ItemName);
                if (needsNewSlot && freeWarehouseSlots <= 0)
                {
                    continue;
                }

                float unitKg = Math.Max(0.01f, ShopItemStockCatalog.GetRetailItemWeightKg(offer.ItemName));
                int maxFitByWeight = (int)Math.Floor(remainingTripKg / unitKg);
                int take = Math.Min(needed, maxFitByWeight);
                if (take <= 0)
                {
                    continue;
                }

                autoCargo.Add(new ShopItemStockEntry(offer.ItemName, take));
                if (needsNewSlot)
                {
                    existingWarehouseDefs.Add(offer.ItemName);
                    freeWarehouseSlots--;
                }

                remainingTripKg -= take * unitKg;
                totalUnits += take;
            }

            if (totalUnits <= 0 || autoCargo.Count == 0)
            {
                return;
            }

            int totalCost = ComputeLogisticsCartRestockCost(rec.StoreId, autoCargo, out _, out _, out _, out _);
            if (totalCost <= 0)
            {
                return;
            }

            // Deduct from Store Safe first, then Maze Bank
            bool paid = false;
            if (rec.SafeCash >= totalCost)
            {
                rec.SafeCash -= totalCost;
                rec.SentSafeFullAlert = false;
                paid = true;
            }
            else
            {
                int fromSafe = Math.Max(0, rec.SafeCash);
                int remaining = totalCost - fromSafe;
                if (debitBankForAutoRestock != null && debitBankForAutoRestock(remaining, $"Auto-Restok {rec.StoreId}"))
                {
                    rec.SafeCash -= fromSafe;
                    rec.SentSafeFullAlert = false;
                    paid = true;
                }
            }

            if (!paid)
            {
                if (_autoRestockLowFundsNotified.Add(rec.StoreId))
                {
                    outEvents?.Add(new ShopBusinessTickEvent(
                        rec.StoreId,
                        ShopBusinessTickEventKind.LogisticsAutoRestockLowFunds,
                        totalCost,
                        $"{rec.LogisticsStaff.Name} gagal auto-restock (butuh ${totalCost:N0})"));
                }

                return;
            }

            _autoRestockLowFundsNotified.Remove(rec.StoreId);
            long durationMs = ShopStaffCatalog.GetLogisticsTripDurationMs(rec.LogisticsStaff);
            rec.PendingLogisticsCargo = autoCargo;
            rec.PendingLogisticsCost = totalCost;
            rec.PendingLogisticsWasAuto = true;
            rec.LogisticsTripRemainingMs = durationMs;
            rec.LogisticsTripTotalMs = durationMs;
            rec.LifetimeRestockCost += totalCost;
            IsDirty = true;

            outEvents?.Add(new ShopBusinessTickEvent(
                rec.StoreId,
                ShopBusinessTickEventKind.LogisticsRestockStarted,
                totalCost,
                $"{rec.LogisticsStaff.Name} berangkat auto-restock {totalUnits} unit (-${totalCost:N0})"));
        }

        private int UnloadIncomingStockWithOverflowRefund(
            ShopBusinessRecord rec,
            ShopBusinessSpec spec,
            IReadOnlyList<ShopItemStockEntry> incomingItems,
            bool applyLogisticsDiscount,
            out int refundedUnits,
            out int refundAmount)
        {
            refundedUnits = 0;
            refundAmount = 0;

            if (rec == null || spec == null || incomingItems == null || incomingItems.Count == 0)
            {
                return 0;
            }

            EnsureItemStocksNormalized(rec, spec);
            if (rec.WarehouseStash == null)
            {
                SyncItemStocksToWarehouseStash(rec, spec);
            }
            else
            {
                NormalizeWarehouseMetadata(rec.WarehouseStash, spec);
            }

            float warehouseMaxKg = rec.WarehouseStash != null && rec.WarehouseStash.MaxWeightKg > 10f
                ? rec.WarehouseStash.MaxWeightKg
                : ShopItemStockCatalog.GetWarehouseMaxWeightKg(spec.Tier);

            var existingDefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var occupiedSlots = new HashSet<int>();
            int freeSlots = int.MaxValue;
            if (rec.WarehouseStash != null)
            {
                if (rec.WarehouseStash.Items != null)
                {
                    for (int i = 0; i < rec.WarehouseStash.Items.Count; i++)
                    {
                        InventoryItem it = rec.WarehouseStash.Items[i];
                        if (it == null || it.Amount <= 0 || string.IsNullOrWhiteSpace(it.DefName))
                        {
                            continue;
                        }

                        existingDefs.Add(it.DefName);
                        if (it.Slot >= 0 && it.Slot < rec.WarehouseStash.MaxSlots)
                        {
                            occupiedSlots.Add(it.Slot);
                        }
                    }
                }

                freeSlots = Math.Max(0, rec.WarehouseStash.MaxSlots - occupiedSlots.Count);
            }

            int addedUnits = 0;
            int rawRefundSubtotal = 0;
            for (int i = 0; i < incomingItems.Count; i++)
            {
                ShopItemStockEntry incoming = incomingItems[i];
                if (incoming == null || string.IsNullOrWhiteSpace(incoming.ItemName) || incoming.Quantity <= 0)
                {
                    continue;
                }

                bool hasExistingStack = existingDefs.Contains(incoming.ItemName);
                if (!hasExistingStack && freeSlots <= 0)
                {
                    refundedUnits += incoming.Quantity;
                    ShopOffer offer = ShopItemStockCatalog.FindRetailOffer(incoming.ItemName);
                    if (offer != null)
                    {
                        rawRefundSubtotal += incoming.Quantity * ShopItemStockCatalog.GetUnitRestockCost(offer);
                    }

                    continue;
                }

                ShopItemStockEntry target = null;
                for (int j = 0; j < rec.ItemStocks.Count; j++)
                {
                    if (string.Equals(rec.ItemStocks[j].ItemName, incoming.ItemName, StringComparison.OrdinalIgnoreCase))
                    {
                        target = rec.ItemStocks[j];
                        break;
                    }
                }

                if (target == null)
                {
                    target = new ShopItemStockEntry(incoming.ItemName, 0);
                    rec.ItemStocks.Add(target);
                }

                target.Quantity = Math.Max(0, target.Quantity) + incoming.Quantity;
                addedUnits += incoming.Quantity;

                if (!hasExistingStack)
                {
                    existingDefs.Add(incoming.ItemName);
                    freeSlots--;
                }
            }

            if (rawRefundSubtotal > 0)
            {
                double discRate = applyLogisticsDiscount
                    ? ShopStaffCatalog.GetLogisticsWholesaleDiscount(rec.LogisticsStaff)
                    : 0.0;
                int disc = discRate > 0.0 ? (int)Math.Round(rawRefundSubtotal * discRate) : 0;
                refundAmount = Math.Max(1, rawRefundSubtotal - disc);
                rec.SafeCash = (int)Math.Min(int.MaxValue, (long)Math.Max(0, rec.SafeCash) + refundAmount);
                rec.LifetimeRestockCost = Math.Max(0, rec.LifetimeRestockCost - refundAmount);
            }

            rec.StockPercent = ShopItemStockCatalog.ComputeRetailStockPercent(rec.ItemStocks, spec.Tier, warehouseMaxKg);
            SyncItemStocksToWarehouseStash(rec, spec);
            if (rec.StockPercent >= 25f)
            {
                rec.SentLowStockAlert = false;
                rec.SentOutOfStockAlert = false;
            }

            return addedUnits;
        }

        private static List<ShopItemStockEntry> CloneStockEntries(List<ShopItemStockEntry> source)
        {
            var list = new List<ShopItemStockEntry>(source?.Count ?? 0);
            if (source == null)
            {
                return list;
            }

            for (int i = 0; i < source.Count; i++)
            {
                ShopItemStockEntry e = source[i];
                if (e != null && !string.IsNullOrWhiteSpace(e.ItemName) && e.Quantity > 0)
                {
                    list.Add(new ShopItemStockEntry(e.ItemName, e.Quantity));
                }
            }

            return list;
        }
    }
}
