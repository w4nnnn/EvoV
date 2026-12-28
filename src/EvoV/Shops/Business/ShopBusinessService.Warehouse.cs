using System;
using System.Collections.Generic;
using EvoV.Interiors;
using EvoV.Inventory;

namespace EvoV.Shops
{
    public sealed partial class ShopBusinessService
    {
        /// <summary>
        /// Returns the live persistent warehouse stash for a player-managed retail store,
        /// initializing and synchronizing it from per-item stock if needed.
        /// Non-catalog items stored by the player are preserved untouched.
        /// </summary>
        public StashContainerData GetOrCreateWarehouseStash(string storeId)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return null;
            }

            if (rec.WarehouseStash == null)
            {
                EnsureItemStocksNormalized(rec, spec);
                SyncItemStocksToWarehouseStash(rec, spec);
            }
            else
            {
                NormalizeWarehouseMetadata(rec.WarehouseStash, spec);
            }

            return rec.WarehouseStash;
        }

        /// <summary>
        /// Computes current weight and slot utilization for a managed store's warehouse stash.
        /// </summary>
        public void GetWarehouseUsage(
            string storeId,
            Func<string, ItemDef> resolveDef,
            out float currentWeightKg,
            out float maxWeightKg,
            out int usedSlots,
            out int maxSlots)
        {
            currentWeightKg = 0f;
            maxWeightKg = 0f;
            usedSlots = 0;
            maxSlots = 0;

            StashContainerData stash = GetOrCreateWarehouseStash(storeId);
            if (stash == null)
            {
                return;
            }

            maxWeightKg = stash.MaxWeightKg;
            maxSlots = stash.MaxSlots;
            usedSlots = stash.Items?.Count ?? 0;
            if (resolveDef != null)
            {
                currentWeightKg = stash.TotalWeightGrams(name => resolveDef(name)?.WeightGrams ?? 0f) / 1000f;
            }
        }

        /// <summary>
        /// Checks whether the store's warehouse stash has sufficient weight and slot capacity
        /// to hold all items in <paramref name="items"/>.
        /// </summary>
        public bool CanWarehouseFitCart(
            string storeId,
            IReadOnlyList<ShopItemStockEntry> items,
            Func<string, ItemDef> resolveDef,
            out float cartWeightKg,
            out float remainingWeightKg,
            out int neededNewSlots,
            out int freeSlots)
        {
            cartWeightKg = 0f;
            remainingWeightKg = 0f;
            neededNewSlots = 0;
            freeSlots = 0;

            StashContainerData stash = GetOrCreateWarehouseStash(storeId);
            if (stash == null)
            {
                return false;
            }

            float usedWeightGrams = resolveDef != null
                ? stash.TotalWeightGrams(name => resolveDef(name)?.WeightGrams ?? 0f)
                : 0f;
            float maxWeightGrams = Math.Max(0f, stash.MaxWeightKg * 1000f);
            float remGrams = Math.Max(0f, maxWeightGrams - usedWeightGrams);
            remainingWeightKg = remGrams / 1000f;

            var existingDefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (stash.Items != null)
            {
                for (int i = 0; i < stash.Items.Count; i++)
                {
                    InventoryItem it = stash.Items[i];
                    if (it != null && it.Amount > 0 && !string.IsNullOrWhiteSpace(it.DefName))
                    {
                        existingDefs.Add(it.DefName);
                    }
                }
            }

            freeSlots = Math.Max(0, stash.MaxSlots - (stash.Items?.Count ?? 0));
            var newDefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            float cartGrams = 0f;

            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    ShopItemStockEntry req = items[i];
                    if (req == null || string.IsNullOrWhiteSpace(req.ItemName) || req.Quantity <= 0)
                    {
                        continue;
                    }

                    if (!existingDefs.Contains(req.ItemName))
                    {
                        newDefs.Add(req.ItemName);
                    }

                    ItemDef def = resolveDef?.Invoke(req.ItemName);
                    float unitGrams = def != null && def.WeightGrams > 0f ? def.WeightGrams : 0f;
                    cartGrams += unitGrams * req.Quantity;
                }
            }

            neededNewSlots = newDefs.Count;
            cartWeightKg = cartGrams / 1000f;
            return neededNewSlots <= freeSlots && cartGrams <= remGrams + 0.5f;
        }

        /// <summary>
        /// Computes how many additional units of <paramref name="itemName"/> can still fit into
        /// the store's warehouse after accounting for <paramref name="existingCart"/>.
        /// </summary>
        public int GetWarehouseMaxAddableUnits(
            string storeId,
            string itemName,
            IReadOnlyList<ShopItemStockEntry> existingCart,
            Func<string, ItemDef> resolveDef)
        {
            if (string.IsNullOrWhiteSpace(itemName))
            {
                return 0;
            }

            StashContainerData stash = GetOrCreateWarehouseStash(storeId);
            if (stash == null)
            {
                return 0;
            }

            CanWarehouseFitCart(
                storeId,
                existingCart,
                resolveDef,
                out float cartWeightKg,
                out float remainingWeightKg,
                out int neededNewSlots,
                out int freeSlots);

            bool hasExistingStack = false;
            if (stash.Items != null)
            {
                for (int i = 0; i < stash.Items.Count; i++)
                {
                    InventoryItem it = stash.Items[i];
                    if (it != null && it.Amount > 0 && string.Equals(it.DefName, itemName, StringComparison.OrdinalIgnoreCase))
                    {
                        hasExistingStack = true;
                        break;
                    }
                }
            }

            if (!hasExistingStack && existingCart != null)
            {
                for (int i = 0; i < existingCart.Count; i++)
                {
                    ShopItemStockEntry entry = existingCart[i];
                    if (entry != null && entry.Quantity > 0 && string.Equals(entry.ItemName, itemName, StringComparison.OrdinalIgnoreCase))
                    {
                        hasExistingStack = true;
                        break;
                    }
                }
            }

            if (!hasExistingStack && (neededNewSlots + 1) > freeSlots)
            {
                return 0;
            }

            float availGrams = Math.Max(0f, (remainingWeightKg - cartWeightKg) * 1000f);
            ItemDef def = resolveDef?.Invoke(itemName);
            float unitGrams = def != null && def.WeightGrams > 0f ? def.WeightGrams : 0f;
            if (unitGrams <= 0.001f)
            {
                return 999;
            }

            return Math.Max(0, (int)Math.Floor((availGrams + 0.01f) / unitGrams));
        }

        /// <summary>
        /// Recomputes a managed store's sellable retail stock (<see cref="ShopBusinessRecord.ItemStocks"/>
        /// and <see cref="ShopBusinessRecord.StockPercent"/>) from the current contents of its
        /// <see cref="ShopBusinessRecord.WarehouseStash"/>. Only retail catalog items count toward
        /// shelf stock; personal non-catalog items remain stored safely.
        /// </summary>
        public bool SyncFromWarehouseStash(string storeId)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available || rec.WarehouseStash == null)
            {
                return false;
            }

            NormalizeWarehouseMetadata(rec.WarehouseStash, spec);
            SyncItemStocksFromWarehouse(rec, spec);
            rec.SentOutOfStockAlert = rec.StockPercent <= 0.001f;
            if (rec.StockPercent > LowStockThresholdPercent)
            {
                rec.SentLowStockAlert = false;
            }

            IsDirty = true;
            return true;
        }

        private static void RefillAllItems(ShopBusinessRecord rec, ShopBusinessSpec spec)
        {
            rec.ItemStocks = ShopItemStockCatalog.BuildFullRetailStocks(spec.Tier);
            rec.StockPercent = 100f;
            SyncItemStocksToWarehouseStash(rec, spec);
        }

        private static void EnsureItemStocksNormalized(ShopBusinessRecord rec, ShopBusinessSpec spec)
        {
            if (rec == null || spec == null)
            {
                return;
            }

            if (rec.ItemStocks == null || rec.ItemStocks.Count == 0)
            {
                rec.ItemStocks = ShopItemStockCatalog.BuildRetailStocksFromPercent(spec.Tier, rec.StockPercent);
                return;
            }

            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rec.ItemStocks.Count; i++)
            {
                ShopItemStockEntry e = rec.ItemStocks[i];
                if (e != null && !string.IsNullOrWhiteSpace(e.ItemName))
                {
                    map[e.ItemName] = e.Quantity;
                }
            }

            var normalized = new List<ShopItemStockEntry>(offers.Count);
            float fallbackRatio = Math.Max(0f, Math.Min(1f, rec.StockPercent / 100f));
            for (int i = 0; i < offers.Count; i++)
            {
                string name = offers[i].ItemName;
                int cap = ShopItemStockCatalog.GetRetailCapacity(name, spec.Tier);
                int qty = map.TryGetValue(name, out int existing)
                    ? Math.Max(0, existing)
                    : (int)Math.Round(cap * fallbackRatio);
                normalized.Add(new ShopItemStockEntry(name, qty));
            }

            rec.ItemStocks = normalized;
            rec.StockPercent = ShopItemStockCatalog.ComputeRetailStockPercent(rec.ItemStocks, spec.Tier);
        }

        private static void NormalizeWarehouseMetadata(StashContainerData stash, ShopBusinessSpec spec)
        {
            if (stash == null || spec == null)
            {
                return;
            }

            stash.StashId = "shop_" + spec.StoreId;
            stash.MaxSlots = Math.Max(stash.MaxSlots, ShopItemStockCatalog.GetWarehouseMaxSlots(spec.Tier));
            stash.MaxWeightKg = Math.Max(stash.MaxWeightKg, ShopItemStockCatalog.GetWarehouseMaxWeightKg(spec.Tier));
            if (stash.Items == null)
            {
                stash.Items = new List<InventoryItem>();
            }
        }

        private static void SyncItemStocksFromWarehouse(ShopBusinessRecord rec, ShopBusinessSpec spec)
        {
            if (rec == null || spec == null || rec.WarehouseStash == null)
            {
                return;
            }

            var totals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<InventoryItem> items = rec.WarehouseStash.Items;
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    InventoryItem item = items[i];
                    if (item == null || string.IsNullOrWhiteSpace(item.DefName) || item.Amount <= 0)
                    {
                        continue;
                    }

                    if (!ShopItemStockCatalog.IsRetailCatalogItem(item.DefName))
                    {
                        continue;
                    }

                    totals.TryGetValue(item.DefName, out int prev);
                    totals[item.DefName] = prev + item.Amount;
                }
            }

            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            var nextStocks = new List<ShopItemStockEntry>(offers.Count);
            for (int i = 0; i < offers.Count; i++)
            {
                string name = offers[i].ItemName;
                totals.TryGetValue(name, out int qty);
                nextStocks.Add(new ShopItemStockEntry(name, Math.Max(0, qty)));
            }

            rec.ItemStocks = nextStocks;
            rec.StockPercent = ShopItemStockCatalog.ComputeRetailStockPercent(rec.ItemStocks, spec.Tier);
        }

        private static void SyncItemStocksToWarehouseStash(ShopBusinessRecord rec, ShopBusinessSpec spec)
        {
            if (rec == null || spec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return;
            }

            if (rec.WarehouseStash == null)
            {
                rec.WarehouseStash = new StashContainerData
                {
                    StashId = "shop_" + spec.StoreId,
                    MaxSlots = ShopItemStockCatalog.GetWarehouseMaxSlots(spec.Tier),
                    MaxWeightKg = ShopItemStockCatalog.GetWarehouseMaxWeightKg(spec.Tier),
                    Items = new List<InventoryItem>()
                };
            }
            else
            {
                NormalizeWarehouseMetadata(rec.WarehouseStash, spec);
            }

            StashContainerData stash = rec.WarehouseStash;
            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            var targetByItem = new Dictionary<string, int>(offers.Count, StringComparer.OrdinalIgnoreCase);
            if (rec.ItemStocks != null)
            {
                for (int i = 0; i < rec.ItemStocks.Count; i++)
                {
                    ShopItemStockEntry e = rec.ItemStocks[i];
                    if (e != null && !string.IsNullOrWhiteSpace(e.ItemName))
                    {
                        targetByItem[e.ItemName] = Math.Max(0, e.Quantity);
                    }
                }
            }

            for (int i = 0; i < offers.Count; i++)
            {
                string itemName = offers[i].ItemName;
                int targetQty = targetByItem.TryGetValue(itemName, out int tq) ? tq : 0;

                int currentInStash = 0;
                for (int j = 0; j < stash.Items.Count; j++)
                {
                    InventoryItem it = stash.Items[j];
                    if (it != null && it.Amount > 0 && string.Equals(it.DefName, itemName, StringComparison.OrdinalIgnoreCase))
                    {
                        currentInStash += it.Amount;
                    }
                }

                if (targetQty > currentInStash)
                {
                    int toAdd = targetQty - currentInStash;
                    InventoryItem existingStack = null;
                    for (int j = 0; j < stash.Items.Count; j++)
                    {
                        InventoryItem it = stash.Items[j];
                        if (it != null && it.Amount > 0 && string.Equals(it.DefName, itemName, StringComparison.OrdinalIgnoreCase))
                        {
                            existingStack = it;
                            break;
                        }
                    }

                    if (existingStack != null)
                    {
                        existingStack.Amount += toAdd;
                    }
                    else
                    {
                        int slot = stash.FirstFreeSlot();
                        if (slot >= 0)
                        {
                            stash.Items.Add(new InventoryItem
                            {
                                DefName = itemName,
                                Slot = slot,
                                Amount = toAdd,
                                Serial = string.Empty,
                                Ammo = 0
                            });
                        }
                    }
                }
                else if (targetQty < currentInStash)
                {
                    int toRemove = currentInStash - targetQty;
                    for (int j = stash.Items.Count - 1; j >= 0 && toRemove > 0; j--)
                    {
                        InventoryItem it = stash.Items[j];
                        if (it == null || !string.Equals(it.DefName, itemName, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        int take = Math.Min(it.Amount, toRemove);
                        it.Amount -= take;
                        toRemove -= take;
                        if (it.Amount <= 0)
                        {
                            stash.Items.RemoveAt(j);
                        }
                    }
                }
            }

            stash.Items.Sort((a, b) => a.Slot.CompareTo(b.Slot));
        }

        private static StashContainerData CloneWarehouseStash(StashContainerData source)
        {
            if (source == null)
            {
                return null;
            }

            var clone = new StashContainerData
            {
                StashId = source.StashId ?? string.Empty,
                MaxSlots = source.MaxSlots,
                MaxWeightKg = source.MaxWeightKg,
                Items = new List<InventoryItem>(source.Items?.Count ?? 0)
            };

            if (source.Items != null)
            {
                for (int i = 0; i < source.Items.Count; i++)
                {
                    InventoryItem it = source.Items[i];
                    if (it == null || string.IsNullOrWhiteSpace(it.DefName) || it.Amount <= 0)
                    {
                        continue;
                    }

                    clone.Items.Add(new InventoryItem
                    {
                        DefName = it.DefName,
                        Slot = it.Slot,
                        Amount = it.Amount,
                        Serial = it.Serial ?? string.Empty,
                        Ammo = it.Ammo
                    });
                }
            }

            return clone;
        }

        private int ConsumeWeightedItems(List<ShopItemStockEntry> stocks, int targetUnits, Random rng)
        {
            if (stocks == null || stocks.Count == 0 || targetUnits <= 0)
            {
                return 0;
            }

            int consumed = 0;
            for (int step = 0; step < targetUnits; step++)
            {
                int totalWeight = 0;
                for (int i = 0; i < stocks.Count; i++)
                {
                    if (stocks[i].Quantity > 0)
                    {
                        ShopOffer offer = ShopItemStockCatalog.FindRetailOffer(stocks[i].ItemName);
                        totalWeight += ShopItemStockCatalog.GetDemandWeight(offer);
                    }
                }

                if (totalWeight <= 0)
                {
                    break;
                }

                int roll = rng != null
                    ? rng.Next(totalWeight)
                    : ((_itemPickCursor++ * 7) % totalWeight);

                int acc = 0;
                for (int i = 0; i < stocks.Count; i++)
                {
                    if (stocks[i].Quantity <= 0)
                    {
                        continue;
                    }

                    ShopOffer offer = ShopItemStockCatalog.FindRetailOffer(stocks[i].ItemName);
                    acc += ShopItemStockCatalog.GetDemandWeight(offer);
                    if (roll < acc)
                    {
                        stocks[i].Quantity--;
                        consumed++;
                        break;
                    }
                }
            }

            return consumed;
        }

        private static void EmitStockAndSafeAlerts(
            ShopBusinessRecord rec,
            ShopBusinessSpec spec,
            List<ShopBusinessTickEvent> outEvents)
        {
            if (rec.SafeCash >= spec.SafeCapacity && !rec.SentSafeFullAlert)
            {
                rec.SentSafeFullAlert = true;
                outEvents?.Add(new ShopBusinessTickEvent(rec.StoreId, ShopBusinessTickEventKind.SafeFull));
            }

            if (rec.StockPercent <= 0.001f)
            {
                rec.StockPercent = 0f;
                if (!rec.SentOutOfStockAlert)
                {
                    rec.SentOutOfStockAlert = true;
                    rec.SentLowStockAlert = true;
                    outEvents?.Add(new ShopBusinessTickEvent(rec.StoreId, ShopBusinessTickEventKind.OutOfStock));
                }
            }
            else if (rec.StockPercent <= LowStockThresholdPercent && !rec.SentLowStockAlert)
            {
                rec.SentLowStockAlert = true;
                outEvents?.Add(new ShopBusinessTickEvent(rec.StoreId, ShopBusinessTickEventKind.LowStock));
            }
        }

        private Dictionary<string, int> GetOrCreateNpcStockMap(string storeId, ShopBrand brand, ShopBusinessTier tier)
        {
            if (!_npcStoreStocks.TryGetValue(storeId, out Dictionary<string, int> map))
            {
                IReadOnlyList<ShopOffer> offers = ShopCatalog.OffersForBrand(brand);
                map = new Dictionary<string, int>(offers.Count, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < offers.Count; i++)
                {
                    string name = offers[i].ItemName;
                    map[name] = ShopItemStockCatalog.GetCapacity(brand, name, tier);
                }

                _npcStoreStocks[storeId] = map;
                _npcStoreBrands[storeId] = brand;
            }

            return map;
        }

        private void AutoRefillNpcStores(int unitsPerItem)
        {
            if (unitsPerItem <= 0)
            {
                return;
            }

            foreach (KeyValuePair<string, Dictionary<string, int>> kv in _npcStoreStocks)
            {
                string storeId = kv.Key;
                if (IsPlayerManaged(storeId))
                {
                    continue;
                }

                ShopBrand brand = _npcStoreBrands.TryGetValue(storeId, out ShopBrand b) ? b : ShopBrand.Store247;
                ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
                ShopBusinessTier tier = spec != null ? spec.Tier : ShopBusinessTier.Tier1Rural;
                IReadOnlyList<ShopOffer> offers = ShopCatalog.OffersForBrand(brand);
                for (int i = 0; i < offers.Count; i++)
                {
                    string name = offers[i].ItemName;
                    int cap = ShopItemStockCatalog.GetCapacity(brand, name, tier);
                    if (kv.Value.TryGetValue(name, out int cur) && cur < cap)
                    {
                        kv.Value[name] = Math.Min(cap, cur + unitsPerItem);
                    }
                }
            }
        }
    }
}
