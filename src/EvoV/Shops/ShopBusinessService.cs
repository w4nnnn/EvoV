using System;
using System.Collections.Generic;
using EvoV.Interiors;
using EvoV.Inventory;

namespace EvoV.Shops
{
    /// <summary>
    /// Pure-C# state machine for retail store ownership, leasing, price-scaled stock burn,
    /// passive safe revenue generation, courier restocking, and safe cash collection.
    /// </summary>
    public sealed class ShopBusinessService
    {
        public const float LowStockThresholdPercent = 20f;
        public const long MaxLeaseStackMs = ShopBusinessSpec.DefaultLeaseDurationMs * 4;
        public const long NpcStoreAutoRestockIntervalMs = 90000L;

        private readonly Dictionary<string, ShopBusinessRecord> _records =
            new Dictionary<string, ShopBusinessRecord>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<string, int>> _npcStoreStocks =
            new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, ShopBrand> _npcStoreBrands =
            new Dictionary<string, ShopBrand>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _nextSaleCountdownMs =
            new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _lastSaleAmountByStore =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private readonly HashSet<string> _autoRestockLowFundsNotified =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private ActiveShopOperationalEvent _activeEvent;
        private long _nextEventCountdownMs = ShopBusinessEventRules.FirstEventDelayMs;
        private long _npcAutoRestockAccumMs;
        private int _eventRollCounter;
        private int _itemPickCursor;
        private int _applicantRollCounter;

        public bool IsDirty { get; private set; }

        public ActiveShopOperationalEvent ActiveOperationalEvent => _activeEvent;

        public int GetLastSaleAmount(string storeId)
        {
            if (string.IsNullOrWhiteSpace(storeId))
            {
                return 0;
            }

            return _lastSaleAmountByStore.TryGetValue(storeId, out int amount) ? amount : 0;
        }

        public bool HasOperationalEventFor(string storeId)
        {
            return _activeEvent != null
                && !string.IsNullOrWhiteSpace(storeId)
                && string.Equals(_activeEvent.StoreId, storeId, StringComparison.OrdinalIgnoreCase);
        }

        public bool HasEmergencySupplyFor(string storeId)
        {
            return HasOperationalEventFor(storeId)
                && _activeEvent.Kind == ShopOperationalEventKind.EmergencySupply;
        }

        public bool HasThiefDisturbanceFor(string storeId)
        {
            return HasOperationalEventFor(storeId)
                && _activeEvent.Kind == ShopOperationalEventKind.ThiefDisturbance;
        }

        public void ClearDirty()
        {
            IsDirty = false;
        }

        public void Reset()
        {
            _records.Clear();
            _npcStoreStocks.Clear();
            _npcStoreBrands.Clear();
            _nextSaleCountdownMs.Clear();
            _lastSaleAmountByStore.Clear();
            _activeEvent = null;
            _nextEventCountdownMs = ShopBusinessEventRules.FirstEventDelayMs;
            _npcAutoRestockAccumMs = 0L;
            IsDirty = false;
        }

        public void Load(ProfileBusinessesData data)
        {
            _records.Clear();
            _npcStoreStocks.Clear();
            _npcStoreBrands.Clear();
            _nextSaleCountdownMs.Clear();
            _lastSaleAmountByStore.Clear();
            _activeEvent = null;
            _nextEventCountdownMs = ShopBusinessEventRules.FirstEventDelayMs;
            _npcAutoRestockAccumMs = 0L;
            IsDirty = false;

            if (data?.Stores == null)
            {
                return;
            }

            for (int i = 0; i < data.Stores.Count; i++)
            {
                ShopBusinessRecord rec = data.Stores[i];
                if (rec == null || string.IsNullOrWhiteSpace(rec.StoreId))
                {
                    continue;
                }

                ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(rec.StoreId);
                if (spec == null)
                {
                    continue;
                }

                rec.StockPercent = Math.Max(0f, Math.Min(100f, rec.StockPercent));
                if (rec.Status != ShopBusinessStatus.Available)
                {
                    if (rec.WarehouseStash != null)
                    {
                        NormalizeWarehouseMetadata(rec.WarehouseStash, spec);
                        SyncItemStocksFromWarehouse(rec, spec);
                    }
                    else
                    {
                        EnsureItemStocksNormalized(rec, spec);
                        SyncItemStocksToWarehouseStash(rec, spec);
                    }
                }
                else
                {
                    EnsureItemStocksNormalized(rec, spec);
                }

                rec.SafeCash = Math.Max(0, Math.Min(spec.SafeCapacity, rec.SafeCash));
                if (double.IsNaN(rec.AccumulatedSafeFraction) || double.IsInfinity(rec.AccumulatedSafeFraction) || rec.AccumulatedSafeFraction < 0.0)
                {
                    rec.AccumulatedSafeFraction = 0.0;
                }

                rec.RemainingLeaseMs = Math.Max(0L, rec.RemainingLeaseMs);
                rec.TotalLeaseDurationMs = Math.Max(rec.RemainingLeaseMs, rec.TotalLeaseDurationMs);
                rec.PayrollAccumMs = Math.Max(0L, rec.PayrollAccumMs);
                rec.LifetimeWagesPaid = Math.Max(0L, rec.LifetimeWagesPaid);
                rec.LifetimeLeaseAndBuyCost = Math.Max(0L, rec.LifetimeLeaseAndBuyCost);
                rec.LifetimeTheftLoss = Math.Max(0L, rec.LifetimeTheftLoss);
                if (rec.Applicants == null)
                {
                    rec.Applicants = new List<ShopStaffApplicant>();
                }

                if (rec.Status != ShopBusinessStatus.Available && rec.Applicants.Count == 0)
                {
                    rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, null);
                    rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                }
                else if (rec.ApplicantRefreshRemainingMs <= 0L && rec.Status != ShopBusinessStatus.Available)
                {
                    rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                }

                NormalizeStaffMember(rec.DayStaff, ShopStaffShift.Day, spec.Tier);
                NormalizeStaffMember(rec.NightStaff, ShopStaffShift.Night, spec.Tier);
                NormalizeStaffMember(rec.LogisticsStaff, ShopStaffShift.Logistics, spec.Tier);
                rec.LogisticsTripRemainingMs = Math.Max(0L, rec.LogisticsTripRemainingMs);
                rec.LogisticsTripTotalMs = Math.Max(rec.LogisticsTripRemainingMs, rec.LogisticsTripTotalMs);
                if (rec.PendingLogisticsCargo == null)
                {
                    rec.PendingLogisticsCargo = new List<ShopItemStockEntry>();
                }
                _records[spec.StoreId] = rec;
            }
        }

        public ProfileBusinessesData Export()
        {
            var data = new ProfileBusinessesData
            {
                SchemaVersion = ProfileBusinessesData.CurrentSchemaVersion,
                Stores = new List<ShopBusinessRecord>(_records.Count)
            };

            foreach (ShopBusinessRecord rec in _records.Values)
            {
                var exportedStocks = new List<ShopItemStockEntry>(rec.ItemStocks?.Count ?? 0);
                if (rec.ItemStocks != null)
                {
                    for (int i = 0; i < rec.ItemStocks.Count; i++)
                    {
                        ShopItemStockEntry entry = rec.ItemStocks[i];
                        if (entry != null && !string.IsNullOrWhiteSpace(entry.ItemName))
                        {
                            exportedStocks.Add(new ShopItemStockEntry(entry.ItemName, entry.Quantity));
                        }
                    }
                }

                var exportedApplicants = new List<ShopStaffApplicant>(rec.Applicants?.Count ?? 0);
                if (rec.Applicants != null)
                {
                    for (int i = 0; i < rec.Applicants.Count; i++)
                    {
                        if (rec.Applicants[i] != null)
                        {
                            exportedApplicants.Add(rec.Applicants[i].Clone());
                        }
                    }
                }

                data.Stores.Add(new ShopBusinessRecord
                {
                    StoreId = rec.StoreId,
                    IsOwned = rec.IsOwned,
                    RemainingLeaseMs = rec.RemainingLeaseMs,
                    TotalLeaseDurationMs = rec.TotalLeaseDurationMs,
                    StockPercent = rec.StockPercent,
                    ItemStocks = exportedStocks,
                    WarehouseStash = CloneWarehouseStash(rec.WarehouseStash),
                    SafeCash = rec.SafeCash,
                    AccumulatedSafeFraction = rec.AccumulatedSafeFraction,
                    LifetimeRevenue = rec.LifetimeRevenue,
                    LifetimeRestockCost = rec.LifetimeRestockCost,
                    SentLowStockAlert = rec.SentLowStockAlert,
                    SentOutOfStockAlert = rec.SentOutOfStockAlert,
                    SentSafeFullAlert = rec.SentSafeFullAlert,
                    SentLeaseWarning25 = rec.SentLeaseWarning25,
                    SentLeaseWarning10 = rec.SentLeaseWarning10,
                    DayStaff = rec.DayStaff?.Clone(),
                    NightStaff = rec.NightStaff?.Clone(),
                    LogisticsStaff = rec.LogisticsStaff?.Clone(),
                    AutoRestockEnabled = rec.AutoRestockEnabled,
                    LogisticsTripRemainingMs = rec.LogisticsTripRemainingMs,
                    LogisticsTripTotalMs = rec.LogisticsTripTotalMs,
                    PendingLogisticsCargo = CloneStockEntries(rec.PendingLogisticsCargo),
                    PendingLogisticsCost = rec.PendingLogisticsCost,
                    PendingLogisticsWasAuto = rec.PendingLogisticsWasAuto,
                    PayrollAccumMs = rec.PayrollAccumMs,
                    LifetimeWagesPaid = rec.LifetimeWagesPaid,
                    LifetimeLeaseAndBuyCost = rec.LifetimeLeaseAndBuyCost,
                    LifetimeTheftLoss = rec.LifetimeTheftLoss,
                    Applicants = exportedApplicants,
                    ApplicantRefreshRemainingMs = rec.ApplicantRefreshRemainingMs
                });
            }

            return data;
        }

        public ShopBusinessSpec GetSpec(string storeId) => ShopBusinessCatalog.FindByStoreId(storeId);

        public ShopBusinessRecord GetRecord(string storeId)
        {
            if (string.IsNullOrWhiteSpace(storeId))
            {
                return null;
            }

            return _records.TryGetValue(storeId, out ShopBusinessRecord rec) ? rec : null;
        }

        public ShopBusinessStatus GetStatus(string storeId)
        {
            ShopBusinessRecord rec = GetRecord(storeId);
            return rec != null ? rec.Status : ShopBusinessStatus.Available;
        }

        public bool IsPlayerManaged(string storeId)
        {
            ShopBusinessStatus status = GetStatus(storeId);
            return status == ShopBusinessStatus.Owned || status == ShopBusinessStatus.Leased;
        }

        public int GetManagedCount()
        {
            int count = 0;
            foreach (ShopBusinessRecord rec in _records.Values)
            {
                if (rec.Status != ShopBusinessStatus.Available)
                {
                    count++;
                }
            }

            return count;
        }

        public int GetTotalSafeCash()
        {
            long sum = 0;
            foreach (ShopBusinessRecord rec in _records.Values)
            {
                if (rec.Status != ShopBusinessStatus.Available && rec.SafeCash > 0)
                {
                    sum += rec.SafeCash;
                }
            }

            return (int)Math.Min(int.MaxValue, sum);
        }

        public bool TryLeaseOrRenew(
            string storeId,
            int availableBank,
            Func<int, string, bool> debitBank,
            out string message)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            if (spec == null)
            {
                message = "Toko ini tidak terdaftar untuk bisnis ritel.";
                return false;
            }

            ShopBusinessRecord rec = GetOrCreateRecord(spec.StoreId);
            if (rec.IsOwned)
            {
                message = "Toko ini sudah menjadi milik permanen kamu.";
                return false;
            }

            bool isRenewal = rec.RemainingLeaseMs > 0;
            if (isRenewal && rec.RemainingLeaseMs >= MaxLeaseStackMs)
            {
                message = "Durasi sewa sudah mencapai batas maksimal (28 hari in-game).";
                return false;
            }

            int cost = spec.WeeklyLeasePrice;
            if (availableBank < cost)
            {
                message = $"Saldo Maze Bank tidak cukup (butuh ${cost:N0}).";
                return false;
            }

            string txLabel = isRenewal ? $"Perpanjang Sewa {storeId}" : $"Sewa Toko {storeId}";
            if (debitBank == null || !debitBank(cost, txLabel))
            {
                message = "Transaksi Maze Bank gagal diproses.";
                return false;
            }

            long nextRemaining = Math.Min(MaxLeaseStackMs, rec.RemainingLeaseMs + ShopBusinessSpec.DefaultLeaseDurationMs);
            rec.RemainingLeaseMs = nextRemaining;
            rec.TotalLeaseDurationMs = Math.Max(ShopBusinessSpec.DefaultLeaseDurationMs, nextRemaining);
            rec.LifetimeLeaseAndBuyCost += cost;
            rec.SentLeaseWarning25 = false;
            rec.SentLeaseWarning10 = false;

            if (!isRenewal)
            {
                // Fresh lease begins with full opening inventory and a fresh applicant pool.
                RefillAllItems(rec, spec);
                rec.SentLowStockAlert = false;
                rec.SentOutOfStockAlert = false;
                rec.PayrollAccumMs = 0L;
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, null);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                _npcStoreStocks.Remove(spec.StoreId);
            }

            IsDirty = true;
            message = isRenewal
                ? $"Sewa diperpanjang +7 hari in-game (-${cost:N0})."
                : $"Sewa kelola aktif 7 hari in-game dengan stok awal 100% (-${cost:N0}).";
            return true;
        }

        public bool TryBuyPermanent(
            string storeId,
            int availableBank,
            Func<int, string, bool> debitBank,
            out string message)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            if (spec == null)
            {
                message = "Toko ini tidak terdaftar untuk bisnis ritel.";
                return false;
            }

            ShopBusinessRecord rec = GetOrCreateRecord(spec.StoreId);
            if (rec.IsOwned)
            {
                message = "Toko ini sudah menjadi milik permanen kamu.";
                return false;
            }

            bool isUpgrade = rec.RemainingLeaseMs > 0;
            int cost = isUpgrade ? spec.UpgradeFromLeasePrice : spec.BuyPrice;
            if (availableBank < cost)
            {
                message = $"Saldo Maze Bank tidak cukup (butuh ${cost:N0}).";
                return false;
            }

            string txLabel = isUpgrade ? $"Upgrade Milik Toko {storeId}" : $"Beli Toko {storeId}";
            if (debitBank == null || !debitBank(cost, txLabel))
            {
                message = "Transaksi Maze Bank gagal diproses.";
                return false;
            }

            rec.IsOwned = true;
            rec.RemainingLeaseMs = 0;
            rec.TotalLeaseDurationMs = 0;
            rec.LifetimeLeaseAndBuyCost += cost;
            rec.SentLeaseWarning25 = false;
            rec.SentLeaseWarning10 = false;

            if (!isUpgrade)
            {
                RefillAllItems(rec, spec);
                rec.SentLowStockAlert = false;
                rec.SentOutOfStockAlert = false;
                rec.PayrollAccumMs = 0L;
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, null);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                _npcStoreStocks.Remove(spec.StoreId);
            }

            IsDirty = true;
            message = isUpgrade
                ? $"Upgrade milik permanen berhasil! 100% omzet kini milikmu (-${cost:N0})."
                : $"Toko resmi jadi milik permanen dengan stok awal 100% (-${cost:N0}).";
            return true;
        }

        public bool TryOrderRestock(
            string storeId,
            int availableBank,
            Func<int, string, bool> debitBank,
            out int cost,
            out string message)
        {
            cost = 0;
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            if (spec == null)
            {
                message = "Toko tidak valid.";
                return false;
            }

            ShopBusinessRecord rec = GetRecord(spec.StoreId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            bool isEmergency = HasEmergencySupplyFor(spec.StoreId);
            cost = spec.ComputeRestockCost(rec.StockPercent);
            if (cost <= 0)
            {
                if (!isEmergency)
                {
                    message = "Stok toko sudah penuh (100%).";
                    return false;
                }

                cost = Math.Max(ShopBusinessSpec.MinRestockCost, (int)Math.Round(spec.RestockFullCost * 0.50));
            }

            if (availableBank < cost)
            {
                message = $"Saldo Maze Bank tidak cukup untuk restok (butuh ${cost:N0}).";
                return false;
            }

            if (debitBank == null || !debitBank(cost, $"Restok Kurir {storeId}"))
            {
                message = "Pembayaran restok ke pemasok gagal.";
                return false;
            }

            RefillAllItems(rec, spec);
            rec.LifetimeRestockCost += cost;
            rec.SentLowStockAlert = false;
            rec.SentOutOfStockAlert = false;

            int bonus = 0;
            if (isEmergency)
            {
                bonus = ShopBusinessEventRules.ComputeEmergencyBonus(spec, rec.IsOwned, selfDelivered: false);
                CreditSafeBonus(rec, spec, bonus);
                _activeEvent = null;
                ScheduleNextEvent(null);
            }

            IsDirty = true;
            message = bonus > 0
                ? $"Kurir suplai darurat tiba (-${cost:N0})! Bonus lonjakan +${bonus:N0} masuk brankas."
                : $"Kurir mengisi stok toko kembali ke 100% (-${cost:N0}).";
            return true;
        }

        public bool CanStartSelfRestock(string storeId, out int wholesaleCost, out bool isEmergency, out string reason)
        {
            wholesaleCost = 0;
            isEmergency = false;
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            if (spec == null)
            {
                reason = "Toko tidak valid.";
                return false;
            }

            ShopBusinessRecord rec = GetRecord(spec.StoreId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                reason = "Kamu belum mengelola toko ini.";
                return false;
            }

            isEmergency = HasEmergencySupplyFor(spec.StoreId);
            if (!isEmergency && rec.StockPercent >= ShopBusinessEventRules.SelfRestockMaxStockPercent)
            {
                reason = "Stok etalase masih hampir penuh (>=96%).";
                return false;
            }

            wholesaleCost = ShopBusinessEventRules.ComputeSelfRestockCost(spec, rec.StockPercent, isEmergency);
            reason = string.Empty;
            return true;
        }

        public bool TryChargeWholesaleCargo(
            string storeId,
            int wholesaleCost,
            int availableBank,
            Func<int, string, bool> debitBank,
            out string message)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Toko sudah tidak kamu kelola.";
                return false;
            }

            int cost = Math.Max(0, wholesaleCost);
            if (cost > 0)
            {
                if (availableBank < cost)
                {
                    message = $"Saldo Maze Bank tidak cukup untuk muat kargo (butuh ${cost:N0}).";
                    return false;
                }

                if (debitBank == null || !debitBank(cost, $"Grosir Stok {storeId}"))
                {
                    message = "Pembayaran grosir di gudang gagal.";
                    return false;
                }

                rec.LifetimeRestockCost += cost;
                IsDirty = true;
            }

            message = cost > 0
                ? $"Kargo stok dimuat ke kendaraan (-${cost:N0}). Antar ke toko!"
                : "Kargo stok dimuat ke kendaraan. Antar ke toko!";
            return true;
        }

        public bool CompleteSelfRestockDelivery(
            string storeId,
            out int emergencyBonus,
            out string message,
            IReadOnlyList<ShopItemStockEntry> deliveredItems = null)
        {
            emergencyBonus = 0;
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Toko sudah tidak aktif.";
                return false;
            }

            int unitsDelivered = 0;
            if (deliveredItems != null && deliveredItems.Count > 0)
            {
                EnsureItemStocksNormalized(rec, spec);
                for (int i = 0; i < deliveredItems.Count; i++)
                {
                    ShopItemStockEntry item = deliveredItems[i];
                    if (item == null || string.IsNullOrWhiteSpace(item.ItemName) || item.Quantity <= 0)
                    {
                        continue;
                    }

                    for (int j = 0; j < rec.ItemStocks.Count; j++)
                    {
                        if (string.Equals(rec.ItemStocks[j].ItemName, item.ItemName, StringComparison.OrdinalIgnoreCase))
                        {
                            rec.ItemStocks[j].Quantity += item.Quantity;
                            unitsDelivered += item.Quantity;
                            break;
                        }
                    }
                }

                rec.StockPercent = ShopItemStockCatalog.ComputeRetailStockPercent(rec.ItemStocks, spec.Tier);
                SyncItemStocksToWarehouseStash(rec, spec);
                rec.SentOutOfStockAlert = rec.StockPercent <= 0.001f;
                if (rec.StockPercent > LowStockThresholdPercent)
                {
                    rec.SentLowStockAlert = false;
                }
            }
            else
            {
                RefillAllItems(rec, spec);
                rec.SentLowStockAlert = false;
                rec.SentOutOfStockAlert = false;
            }

            if (HasEmergencySupplyFor(spec.StoreId))
            {
                emergencyBonus = ShopBusinessEventRules.ComputeEmergencyBonus(spec, rec.IsOwned, selfDelivered: true);
                CreditSafeBonus(rec, spec, emergencyBonus);
                _activeEvent = null;
                ScheduleNextEvent(null);
            }

            IsDirty = true;
            if (emergencyBonus > 0)
            {
                message = $"Suplai darurat tiba! Stok {(int)Math.Round(rec.StockPercent)}% + bonus lonjakan +${emergencyBonus:N0} masuk brankas.";
            }
            else if (unitsDelivered > 0)
            {
                message = $"Kargo +{unitsDelivered} unit dibongkar! Stok etalase kini {(int)Math.Round(rec.StockPercent)}%.";
            }
            else
            {
                message = "Kargo stok dibongkar! Stok etalase kembali penuh 100%.";
            }

            return true;
        }

        public bool TryTriggerOperationalEvent(string storeId, ShopOperationalEventKind kind, bool forceReplace = false)
        {
            if (kind == ShopOperationalEventKind.None || (!forceReplace && _activeEvent != null))
            {
                return false;
            }

            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return false;
            }

            if (kind == ShopOperationalEventKind.EmergencySupply)
            {
                int bonus = ShopBusinessEventRules.ComputeEmergencyBonus(spec, rec.IsOwned, selfDelivered: true);
                _activeEvent = new ActiveShopOperationalEvent(
                    spec.StoreId,
                    ShopOperationalEventKind.EmergencySupply,
                    ShopBusinessEventRules.EmergencySupplyDurationMs,
                    bonus);
                return true;
            }

            if (kind == ShopOperationalEventKind.ThiefDisturbance)
            {
                int reward = ShopBusinessEventRules.ComputeThiefDefenseReward(spec);
                _activeEvent = new ActiveShopOperationalEvent(
                    spec.StoreId,
                    ShopOperationalEventKind.ThiefDisturbance,
                    ShopBusinessEventRules.ThiefDisturbanceDurationMs,
                    reward,
                    ShopBusinessEventRules.ThiefFailSafeLossPercent);
                return true;
            }

            return false;
        }

        public bool TryResolveThiefDisturbance(
            string storeId,
            Func<int, string, bool> depositBank,
            out int reward,
            out string message)
        {
            reward = 0;
            if (!HasThiefDisturbanceFor(storeId))
            {
                message = "Tidak ada gangguan pencuri aktif di toko ini.";
                return false;
            }

            reward = _activeEvent.BonusReward;
            _activeEvent = null;
            ScheduleNextEvent(null);

            if (reward > 0 && depositBank != null)
            {
                depositBank(reward, $"Bonus Keamanan {storeId}");
            }

            message = $"Toko berhasil diamankan! Brankas selamat + bonus keamanan +${reward:N0}.";
            return true;
        }

        private static void CreditSafeBonus(ShopBusinessRecord rec, ShopBusinessSpec spec, int bonus)
        {
            if (rec == null || spec == null || bonus <= 0)
            {
                return;
            }

            int room = Math.Max(0, spec.SafeCapacity - rec.SafeCash);
            int credited = Math.Min(room, bonus);
            if (credited > 0)
            {
                rec.SafeCash += credited;
                rec.LifetimeRevenue += credited;
            }
        }

        private void ScheduleNextEvent(Random rng)
        {
            long span = ShopBusinessEventRules.MaxEventIntervalMs - ShopBusinessEventRules.MinEventIntervalMs;
            long offset = rng != null
                ? (long)(rng.NextDouble() * span)
                : ((_eventRollCounter++ % 4) * (span / 3L));
            _nextEventCountdownMs = ShopBusinessEventRules.MinEventIntervalMs + offset;
        }

        public bool TryCollectSafe(
            string storeId,
            Func<int, string, bool> depositBank,
            out int collected,
            out string message)
        {
            collected = 0;
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            if (spec == null)
            {
                message = "Toko tidak valid.";
                return false;
            }

            ShopBusinessRecord rec = GetRecord(spec.StoreId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            if (rec.SafeCash <= 0)
            {
                message = "Brankas toko masih kosong.";
                return false;
            }

            int amount = rec.SafeCash;
            if (depositBank == null || !depositBank(amount, $"Setoran Brankas {storeId}"))
            {
                message = "Gagal menyetor kas brankas ke Maze Bank.";
                return false;
            }

            rec.SafeCash = 0;
            rec.SentSafeFullAlert = false;
            collected = amount;
            IsDirty = true;
            message = $"Kas brankas +${amount:N0} berhasil disetor ke Maze Bank.";
            return true;
        }

        /// <summary>
        /// Returns the live remaining unit stock and maximum shelf capacity for one item at any store
        /// (player-managed retail business, unmanaged NPC retail store, or hospital pharmacy).
        /// </summary>
        public int GetItemStock(string storeId, ShopBrand brand, string itemName, out int capacity)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessTier tier = spec != null ? spec.Tier : ShopBusinessTier.Tier1Rural;
            capacity = ShopItemStockCatalog.GetCapacity(brand, itemName, tier);

            if (string.IsNullOrWhiteSpace(storeId) || string.IsNullOrWhiteSpace(itemName))
            {
                return capacity;
            }

            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (rec != null && rec.Status != ShopBusinessStatus.Available)
            {
                EnsureItemStocksNormalized(rec, spec);
                for (int i = 0; i < rec.ItemStocks.Count; i++)
                {
                    if (string.Equals(rec.ItemStocks[i].ItemName, itemName, StringComparison.OrdinalIgnoreCase))
                    {
                        return Math.Max(0, rec.ItemStocks[i].Quantity);
                    }
                }

                return 0;
            }

            Dictionary<string, int> npcMap = GetOrCreateNpcStockMap(storeId, brand, tier);
            if (npcMap.TryGetValue(itemName, out int qty))
            {
                return Math.Max(0, Math.Min(capacity, qty));
            }

            npcMap[itemName] = capacity;
            return capacity;
        }

        /// <summary>
        /// Consumes stock for a player counter purchase. For player-managed stores, deducts real units,
        /// updates aggregate StockPercent, and credits net sale revenue into the store safe.
        /// For unmanaged NPC stores/pharmacies, deducts from live in-memory shelf stock.
        /// </summary>
        public bool TryConsumeItemStockForPlayerPurchase(
            string storeId,
            ShopBrand brand,
            string itemName,
            int quantity,
            int paidAmount,
            List<ShopBusinessTickEvent> outEvents = null)
        {
            if (string.IsNullOrWhiteSpace(storeId) || string.IsNullOrWhiteSpace(itemName) || quantity <= 0)
            {
                return false;
            }

            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessTier tier = spec != null ? spec.Tier : ShopBusinessTier.Tier1Rural;
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;

            if (rec != null && rec.Status != ShopBusinessStatus.Available)
            {
                EnsureItemStocksNormalized(rec, spec);
                ShopItemStockEntry target = null;
                for (int i = 0; i < rec.ItemStocks.Count; i++)
                {
                    if (string.Equals(rec.ItemStocks[i].ItemName, itemName, StringComparison.OrdinalIgnoreCase))
                    {
                        target = rec.ItemStocks[i];
                        break;
                    }
                }

                if (target == null || target.Quantity < quantity)
                {
                    return false;
                }

                target.Quantity -= quantity;
                rec.StockPercent = ShopItemStockCatalog.ComputeRetailStockPercent(rec.ItemStocks, spec.Tier);
                SyncItemStocksToWarehouseStash(rec, spec);

                if (paidAmount > 0)
                {
                    int netToSafe = rec.IsOwned || spec.LeaseFranchiseCutPercent <= 0
                        ? paidAmount
                        : Math.Max(1, (int)Math.Round(paidAmount * (1.0 - spec.LeaseFranchiseCutPercent / 100.0)));
                    CreditSafeBonus(rec, spec, netToSafe);
                    _lastSaleAmountByStore[spec.StoreId] = netToSafe;
                }

                IsDirty = true;
                EmitStockAndSafeAlerts(rec, spec, outEvents);
                return true;
            }

            Dictionary<string, int> npcMap = GetOrCreateNpcStockMap(storeId, brand, tier);
            int cap = ShopItemStockCatalog.GetCapacity(brand, itemName, tier);
            int current = npcMap.TryGetValue(itemName, out int existing) ? existing : cap;
            if (current < quantity)
            {
                return false;
            }

            npcMap[itemName] = current - quantity;
            return true;
        }

        /// <summary>
        /// Restocks one specific product at a player-managed store via Maze Bank.
        /// Pass <paramref name="requestedUnits"/> &lt;= 0 to refill that item to 100% shelf capacity.
        /// </summary>
        public bool TryRestockSingleItem(
            string storeId,
            string itemName,
            int requestedUnits,
            int availableBank,
            Func<int, string, bool> debitBank,
            out int unitsAdded,
            out int cost,
            out string message)
        {
            unitsAdded = 0;
            cost = 0;
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            ShopOffer offer = ShopItemStockCatalog.FindRetailOffer(itemName);
            if (offer == null)
            {
                message = "Barang tidak terdaftar di etalase toko.";
                return false;
            }

            EnsureItemStocksNormalized(rec, spec);
            int capacity = ShopItemStockCatalog.GetRetailCapacity(offer.ItemName, spec.Tier);
            ShopItemStockEntry target = null;
            for (int i = 0; i < rec.ItemStocks.Count; i++)
            {
                if (string.Equals(rec.ItemStocks[i].ItemName, offer.ItemName, StringComparison.OrdinalIgnoreCase))
                {
                    target = rec.ItemStocks[i];
                    break;
                }
            }

            if (target == null)
            {
                target = new ShopItemStockEntry(offer.ItemName, 0);
                rec.ItemStocks.Add(target);
            }

            int missing = Math.Max(0, capacity - target.Quantity);
            int toAdd = requestedUnits <= 0 ? missing : requestedUnits;
            if (toAdd <= 0)
            {
                message = "Stok barang ini sudah mencapai target etalase.";
                return false;
            }
            int unitCost = ShopItemStockCatalog.GetUnitRestockCost(offer);
            cost = Math.Max(1, toAdd * unitCost);

            if (availableBank < cost)
            {
                message = $"Saldo Maze Bank tidak cukup (butuh ${cost:N0}).";
                return false;
            }

            if (debitBank == null || !debitBank(cost, $"Restok {offer.ItemName} ({toAdd}x)"))
            {
                message = "Pembayaran restok ke pemasok gagal.";
                return false;
            }

            target.Quantity += toAdd;
            unitsAdded = toAdd;
            rec.StockPercent = ShopItemStockCatalog.ComputeRetailStockPercent(rec.ItemStocks, spec.Tier);
            SyncItemStocksToWarehouseStash(rec, spec);
            rec.LifetimeRestockCost += cost;
            rec.SentOutOfStockAlert = false;
            if (rec.StockPercent > LowStockThresholdPercent)
            {
                rec.SentLowStockAlert = false;
            }

            IsDirty = true;
            message = $"Restok +{toAdd} unit berhasil (-${cost:N0}).";
            return true;
        }

        /// <summary>
        /// Computes total restock cost for a custom restock cart.
        /// Both self-delivery and NPC courier use the same wholesale goods price;
        /// NPC courier adds a delivery fee (15% of goods subtotal, minimum $50).
        /// </summary>
        public int ComputeCartRestockCost(
            string storeId,
            IReadOnlyList<ShopItemStockEntry> items,
            bool selfDelivery,
            out int totalValidUnits)
        {
            return ComputeCartRestockCost(
                storeId,
                items,
                selfDelivery,
                out totalValidUnits,
                out _,
                out _);
        }

        /// <summary>
        /// Computes itemized restock cost (goods subtotal + optional courier delivery fee) for a custom restock cart.
        /// </summary>
        public int ComputeCartRestockCost(
            string storeId,
            IReadOnlyList<ShopItemStockEntry> items,
            bool selfDelivery,
            out int totalValidUnits,
            out int goodsSubtotal,
            out int deliveryFee)
        {
            totalValidUnits = 0;
            goodsSubtotal = 0;
            deliveryFee = 0;
            if (items == null || items.Count == 0)
            {
                return 0;
            }

            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return 0;
            }

            EnsureItemStocksNormalized(rec, spec);
            int rawCost = 0;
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

                totalValidUnits += req.Quantity;
                rawCost += req.Quantity * ShopItemStockCatalog.GetUnitRestockCost(offer);
            }

            if (totalValidUnits <= 0)
            {
                return 0;
            }

            goodsSubtotal = Math.Max(1, rawCost);
            deliveryFee = selfDelivery ? 0 : ShopBusinessEventRules.ComputeCourierDeliveryFee(goodsSubtotal);
            return goodsSubtotal + deliveryFee;
        }

        /// <summary>
        /// Phase 1 of physical NPC courier restocking: validates warehouse capacity and
        /// debits Maze Bank upfront without adding items to the warehouse yet.
        /// If the courier is killed or the van is destroyed en route, the paid cost is forfeited.
        /// </summary>
        public bool TryChargeCourierRestockCart(
            string storeId,
            IReadOnlyList<ShopItemStockEntry> items,
            int availableBank,
            Func<int, string, bool> debitBank,
            out int totalUnits,
            out int cost,
            out string message,
            Func<string, ItemDef> resolveDef = null)
        {
            totalUnits = 0;
            cost = 0;
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            cost = ComputeCartRestockCost(spec.StoreId, items, selfDelivery: false, out int validUnits);
            if (validUnits <= 0 || cost <= 0)
            {
                message = "Keranjang restok masih kosong.";
                return false;
            }

            if (resolveDef != null
                && !CanWarehouseFitCart(
                    spec.StoreId,
                    items,
                    resolveDef,
                    out float cartWeightKg,
                    out float remainingWeightKg,
                    out int neededNewSlots,
                    out int freeSlots))
            {
                message = neededNewSlots > freeSlots
                    ? $"Slot gudang tidak cukup (butuh {neededNewSlots} slot, sisa {freeSlots})."
                    : $"Kapasitas berat gudang tidak cukup (butuh +{cartWeightKg:0.0} kg, sisa {remainingWeightKg:0.0} kg).";
                return false;
            }

            if (availableBank < cost)
            {
                message = $"Saldo Maze Bank tidak cukup (butuh ${cost:N0}).";
                return false;
            }

            if (debitBank == null || !debitBank(cost, $"Kurir Restok ({validUnits} unit)"))
            {
                message = "Pembayaran restok ke pemasok gagal.";
                return false;
            }

            rec.LifetimeRestockCost += cost;
            totalUnits = validUnits;
            message = $"Pesanan kurir {validUnits} unit dibayar (${cost:N0}). Kurir sedang menuju toko.";
            return true;
        }

        /// <summary>
        /// Phase 2 of physical NPC courier restocking: called when the player meets the
        /// arrived courier van at the store and confirms handoff, committing the ordered
        /// units into ItemStocks and WarehouseStash.
        /// </summary>
        public bool CompleteCourierRestockDelivery(
            string storeId,
            IReadOnlyList<ShopItemStockEntry> items,
            out int totalUnitsAdded,
            out int emergencyBonus,
            out string message)
        {
            totalUnitsAdded = 0;
            emergencyBonus = 0;
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Toko tidak lagi dikelola.";
                return false;
            }

            if (items == null || items.Count == 0)
            {
                message = "Daftar pengiriman kurir kosong.";
                return false;
            }

            EnsureItemStocksNormalized(rec, spec);
            for (int i = 0; i < items.Count; i++)
            {
                ShopItemStockEntry req = items[i];
                if (req == null || string.IsNullOrWhiteSpace(req.ItemName) || req.Quantity <= 0)
                {
                    continue;
                }

                for (int j = 0; j < rec.ItemStocks.Count; j++)
                {
                    if (string.Equals(rec.ItemStocks[j].ItemName, req.ItemName, StringComparison.OrdinalIgnoreCase))
                    {
                        rec.ItemStocks[j].Quantity += req.Quantity;
                        totalUnitsAdded += req.Quantity;
                        break;
                    }
                }
            }

            rec.StockPercent = ShopItemStockCatalog.ComputeRetailStockPercent(rec.ItemStocks, spec.Tier);
            SyncItemStocksToWarehouseStash(rec, spec);
            rec.SentOutOfStockAlert = rec.StockPercent <= 0.001f;
            if (rec.StockPercent > LowStockThresholdPercent)
            {
                rec.SentLowStockAlert = false;
            }

            if (HasEmergencySupplyFor(spec.StoreId))
            {
                emergencyBonus = ShopBusinessEventRules.ComputeEmergencyBonus(spec, rec.IsOwned, selfDelivered: false);
                CreditSafeBonus(rec, spec, emergencyBonus);
                _activeEvent = null;
            }

            message = emergencyBonus > 0
                ? $"Pengiriman diterima: +{totalUnitsAdded} unit masuk gudang! Bonus darurat +${emergencyBonus:N0} ke brankas."
                : $"Pengiriman diterima: +{totalUnitsAdded} unit masuk ke gudang toko.";
            return true;
        }

        /// <summary>
        /// Orders a custom multi-item restock cart via courier, charging Maze Bank and adding
        /// the exact requested units to each item in the store (bounded only by warehouse capacity).
        /// </summary>
        public bool TryOrderRestockCart(
            string storeId,
            IReadOnlyList<ShopItemStockEntry> items,
            int availableBank,
            Func<int, string, bool> debitBank,
            out int totalUnitsAdded,
            out int cost,
            out string message,
            Func<string, ItemDef> resolveDef = null)
        {
            totalUnitsAdded = 0;
            cost = 0;
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            cost = ComputeCartRestockCost(spec.StoreId, items, selfDelivery: false, out int validUnits);
            if (validUnits <= 0 || cost <= 0)
            {
                message = "Keranjang restok masih kosong.";
                return false;
            }

            if (resolveDef != null
                && !CanWarehouseFitCart(
                    spec.StoreId,
                    items,
                    resolveDef,
                    out float cartWeightKg,
                    out float remainingWeightKg,
                    out int neededNewSlots,
                    out int freeSlots))
            {
                message = neededNewSlots > freeSlots
                    ? $"Slot gudang tidak cukup (butuh {neededNewSlots} slot, sisa {freeSlots})."
                    : $"Kapasitas berat gudang tidak cukup (butuh +{cartWeightKg:0.0} kg, sisa {remainingWeightKg:0.0} kg).";
                return false;
            }

            if (availableBank < cost)
            {
                message = $"Saldo Maze Bank tidak cukup (butuh ${cost:N0}).";
                return false;
            }

            if (debitBank == null || !debitBank(cost, $"Restok Kurir ({validUnits} unit)"))
            {
                message = "Pembayaran restok ke pemasok gagal.";
                return false;
            }

            EnsureItemStocksNormalized(rec, spec);
            for (int i = 0; i < items.Count; i++)
            {
                ShopItemStockEntry req = items[i];
                if (req == null || string.IsNullOrWhiteSpace(req.ItemName) || req.Quantity <= 0)
                {
                    continue;
                }

                for (int j = 0; j < rec.ItemStocks.Count; j++)
                {
                    if (string.Equals(rec.ItemStocks[j].ItemName, req.ItemName, StringComparison.OrdinalIgnoreCase))
                    {
                        rec.ItemStocks[j].Quantity += req.Quantity;
                        totalUnitsAdded += req.Quantity;
                        break;
                    }
                }
            }

            rec.StockPercent = ShopItemStockCatalog.ComputeRetailStockPercent(rec.ItemStocks, spec.Tier);
            SyncItemStocksToWarehouseStash(rec, spec);
            rec.LifetimeRestockCost += cost;
            rec.SentOutOfStockAlert = rec.StockPercent <= 0.001f;
            if (rec.StockPercent > LowStockThresholdPercent)
            {
                rec.SentLowStockAlert = false;
            }

            int bonus = 0;
            if (HasEmergencySupplyFor(spec.StoreId))
            {
                bonus = ShopBusinessEventRules.ComputeEmergencyBonus(spec, rec.IsOwned, selfDelivered: false);
                CreditSafeBonus(rec, spec, bonus);
                _activeEvent = null;
                ScheduleNextEvent(null);
            }

            IsDirty = true;
            message = bonus > 0
                ? $"Kurir mengisi +{totalUnitsAdded} unit (-${cost:N0})! Bonus darurat +${bonus:N0} masuk brankas."
                : $"Kurir mengisi +{totalUnitsAdded} unit ke etalase (-${cost:N0}).";
            return true;
        }

        /// <summary>
        /// Records one discrete customer checkout at a managed store, burning real per-item stock
        /// and crediting the store safe with natural time-of-day and basket variance. Called both by
        /// background simulation (when player is away) and live on-site NPC customers upon checkout.
        /// </summary>
        public bool RecordCustomerSale(
            string storeId,
            int inGameHour,
            Random rng,
            List<ShopBusinessTickEvent> outEvents,
            out int creditedAmount)
        {
            creditedAmount = 0;
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return false;
            }

            EnsureItemStocksNormalized(rec, spec);
            ShopStaffMember activeStaff = GetActiveStaffForHour(spec.StoreId, inGameHour);
            if (activeStaff == null || rec.StockPercent <= 0f || rec.SafeCash >= spec.SafeCapacity)
            {
                return false;
            }

            ShopBusinessTraffic.RollCustomerSale(spec, rec.IsOwned, inGameHour, rng, out float rolledBurn, out int rolledDollars);
            if (rolledBurn <= 0f || rolledDollars <= 0)
            {
                return false;
            }

            int totalCap = ShopItemStockCatalog.GetTotalRetailCapacity(spec.Tier);
            double exactUnits = (rolledBurn / 100.0) * totalCap + rec.AccumulatedSafeFraction;
            int targetUnits = (int)Math.Floor(exactUnits);
            if (targetUnits <= 0)
            {
                targetUnits = 1;
                rec.AccumulatedSafeFraction = Math.Max(0.0, exactUnits - 1.0);
            }
            else
            {
                rec.AccumulatedSafeFraction = Math.Max(0.0, exactUnits - targetUnits);
            }

            int consumedUnits = ConsumeWeightedItems(rec.ItemStocks, targetUnits, rng);
            if (consumedUnits <= 0)
            {
                rec.StockPercent = 0f;
                EmitStockAndSafeAlerts(rec, spec, outEvents);
                return false;
            }

            rec.StockPercent = ShopItemStockCatalog.ComputeRetailStockPercent(rec.ItemStocks, spec.Tier);
            SyncItemStocksToWarehouseStash(rec, spec);

            double actualBurnPercent = (consumedUnits * 100.0) / totalCap;
            double effectiveCycleRev = spec.GetEffectiveRevenuePerCycle(rec.IsOwned);
            double staffValueMult = ShopStaffCatalog.GetSaleValueMultiplier(activeStaff);
            int scaledDollars = Math.Max(8, (int)Math.Round((actualBurnPercent / 100.0) * effectiveCycleRev * staffValueMult));

            int room = Math.Max(0, spec.SafeCapacity - rec.SafeCash);
            int credited = Math.Min(room, scaledDollars);
            if (credited > 0)
            {
                rec.SafeCash += credited;
                rec.LifetimeRevenue += credited;
                activeStaff.LifetimeSalesHandled++;
                _lastSaleAmountByStore[spec.StoreId] = credited;
                creditedAmount = credited;
            }

            IsDirty = true;
            EmitStockAndSafeAlerts(rec, spec, outEvents);
            return credited > 0;
        }

        /// <summary>
        /// Advances retail store operations (discrete customer transactions, staff payroll &amp; trauma recovery,
        /// lease countdown, and dynamic operational events) by <paramref name="deltaMs"/> of active sandbox play time.
        /// When <paramref name="liveVisualStoreId"/> is specified, background sales are paused for that
        /// store because live on-site NPC shoppers drive its checkouts directly.
        /// </summary>
        public void AdvanceActivePlayTime(
            long deltaMs,
            List<ShopBusinessTickEvent> outEvents = null,
            Random rng = null,
            int inGameHour = 14,
            string liveVisualStoreId = null,
            Func<int, string, bool> debitBankForPayroll = null)
        {
            if (deltaMs <= 0)
            {
                return;
            }

            // Gently auto-restock unmanaged NPC stores/pharmacies over time so shelves feel alive
            // without staying permanently empty after a player buys them out.
            if (_npcStoreStocks.Count > 0)
            {
                _npcAutoRestockAccumMs += deltaMs;
                if (_npcAutoRestockAccumMs >= NpcStoreAutoRestockIntervalMs)
                {
                    int ticks = (int)Math.Min(10L, _npcAutoRestockAccumMs / NpcStoreAutoRestockIntervalMs);
                    _npcAutoRestockAccumMs %= NpcStoreAutoRestockIntervalMs;
                    AutoRefillNpcStores(ticks);
                }
            }

            if (_records.Count == 0)
            {
                return;
            }

            List<ShopBusinessRecord> managedStores = null;
            ShopStaffShift currentShift = ShopStaffCatalog.GetShiftForHour(inGameHour);

            foreach (ShopBusinessRecord rec in _records.Values)
            {
                ShopBusinessStatus status = rec.Status;
                if (status == ShopBusinessStatus.Available)
                {
                    continue;
                }

                ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(rec.StoreId);
                if (spec == null)
                {
                    continue;
                }

                // 0) Advance staff trauma leave recovery, applicant refresh, and daily payroll
                AdvanceStaffRecovery(rec, deltaMs, outEvents);
                AdvanceApplicantRefresh(rec, spec, deltaMs, rng);

                // 1) Discrete customer transactions (only when an active cashier is on duty for this shift)
                bool isLiveVisualStore = !string.IsNullOrWhiteSpace(liveVisualStoreId)
                    && string.Equals(rec.StoreId, liveVisualStoreId, StringComparison.OrdinalIgnoreCase);

                ShopStaffMember activeStaff = GetActiveStaffForHour(rec.StoreId, inGameHour);
                if (!isLiveVisualStore && activeStaff != null && rec.StockPercent > 0f && rec.SafeCash < spec.SafeCapacity)
                {
                    double staffSpeedMult = Math.Max(0.25, ShopStaffCatalog.GetSalesEfficiencyMultiplier(activeStaff, currentShift));
                    if (!_nextSaleCountdownMs.TryGetValue(rec.StoreId, out long countdown) || countdown <= 0L)
                    {
                        long baseDelay = ShopBusinessTraffic.RollNextArrivalDelayMs(spec, inGameHour, rng);
                        countdown = Math.Max(4000L, (long)Math.Round(baseDelay / staffSpeedMult));
                    }

                    countdown -= deltaMs;
                    int safetyGuard = 0;
                    while (countdown <= 0L && rec.StockPercent > 0f && rec.SafeCash < spec.SafeCapacity && safetyGuard++ < 512)
                    {
                        RecordCustomerSale(rec.StoreId, inGameHour, rng, outEvents, out _);
                        long nextBase = ShopBusinessTraffic.RollNextArrivalDelayMs(spec, inGameHour, rng);
                        countdown += Math.Max(4000L, (long)Math.Round(nextBase / staffSpeedMult));
                    }

                    _nextSaleCountdownMs[rec.StoreId] = Math.Max(1000L, countdown);
                }

                // 1b) Logistics staff trip unloading & auto-restock
                AdvanceLogisticsStaff(rec, spec, deltaMs, debitBankForPayroll, outEvents);

                // 1c) Daily staff payroll (deducted from store safe first, then Maze Bank)
                AdvanceDailyPayroll(rec, spec, deltaMs, debitBankForPayroll, outEvents);

                // 2) Lease countdown & reminders
                if (!rec.IsOwned && rec.RemainingLeaseMs > 0)
                {
                    long nextRemaining = Math.Max(0L, rec.RemainingLeaseMs - deltaMs);
                    if (nextRemaining != rec.RemainingLeaseMs)
                    {
                        rec.RemainingLeaseMs = nextRemaining;
                        IsDirty = true;
                    }

                    long total = Math.Max(ShopBusinessSpec.DefaultLeaseDurationMs, rec.TotalLeaseDurationMs);
                    double ratio = total > 0 ? (rec.RemainingLeaseMs / (double)total) : 0.0;

                    if (rec.RemainingLeaseMs <= 0)
                    {
                        int settledSafe = rec.SafeCash;
                        rec.SafeCash = 0;
                        rec.AccumulatedSafeFraction = 0.0;
                        rec.StockPercent = 0f;
                        rec.ItemStocks.Clear();
                        rec.WarehouseStash = null;
                        rec.TotalLeaseDurationMs = 0;
                        rec.SentLowStockAlert = false;
                        rec.SentOutOfStockAlert = false;
                        rec.SentSafeFullAlert = false;
                        rec.SentLeaseWarning25 = false;
                        rec.SentLeaseWarning10 = false;
                        rec.DayStaff = null;
                        rec.NightStaff = null;
                        rec.LogisticsStaff = null;
                        rec.LogisticsTripRemainingMs = 0L;
                        rec.LogisticsTripTotalMs = 0L;
                        rec.PendingLogisticsCargo?.Clear();
                        rec.PendingLogisticsCost = 0;
                        rec.PendingLogisticsWasAuto = false;
                        rec.PayrollAccumMs = 0L;
                        rec.Applicants?.Clear();
                        rec.ApplicantRefreshRemainingMs = 0L;
                        if (HasOperationalEventFor(rec.StoreId))
                        {
                            _activeEvent = null;
                            ScheduleNextEvent(rng);
                        }

                        outEvents?.Add(new ShopBusinessTickEvent(rec.StoreId, ShopBusinessTickEventKind.LeaseExpired, settledSafe));
                        continue;
                    }
                    else if (ratio <= 0.10 && !rec.SentLeaseWarning10)
                    {
                        rec.SentLeaseWarning10 = true;
                        outEvents?.Add(new ShopBusinessTickEvent(rec.StoreId, ShopBusinessTickEventKind.LeaseReminder10));
                    }
                    else if (ratio <= 0.25 && !rec.SentLeaseWarning25)
                    {
                        rec.SentLeaseWarning25 = true;
                        outEvents?.Add(new ShopBusinessTickEvent(rec.StoreId, ShopBusinessTickEventKind.LeaseReminder25));
                    }
                }

                if (managedStores == null)
                {
                    managedStores = new List<ShopBusinessRecord>(4);
                }

                managedStores.Add(rec);
            }

            // 3) Advance active operational event or roll a new one when eligible
            if (_activeEvent != null)
            {
                _activeEvent.RemainingMs = Math.Max(0L, _activeEvent.RemainingMs - deltaMs);
                if (_activeEvent.RemainingMs <= 0L)
                {
                    ActiveShopOperationalEvent expired = _activeEvent;
                    _activeEvent = null;
                    ScheduleNextEvent(rng);

                    ShopBusinessRecord target = GetRecord(expired.StoreId);
                    if (expired.Kind == ShopOperationalEventKind.EmergencySupply)
                    {
                        if (target != null && target.Status != ShopBusinessStatus.Available)
                        {
                            ShopBusinessSpec targetSpec = ShopBusinessCatalog.FindByStoreId(target.StoreId);
                            if (targetSpec != null)
                            {
                                EnsureItemStocksNormalized(target, targetSpec);
                                int totalCap = ShopItemStockCatalog.GetTotalRetailCapacity(targetSpec.Tier);
                                int lossUnits = Math.Max(1, (int)Math.Round(totalCap * (ShopBusinessEventRules.EmergencyFailStockLossPercent / 100.0)));
                                ConsumeWeightedItems(target.ItemStocks, lossUnits, rng);
                                target.StockPercent = ShopItemStockCatalog.ComputeRetailStockPercent(target.ItemStocks, targetSpec.Tier);
                                SyncItemStocksToWarehouseStash(target, targetSpec);
                            }
                            else
                            {
                                target.StockPercent = Math.Max(0f, target.StockPercent - ShopBusinessEventRules.EmergencyFailStockLossPercent);
                            }

                            IsDirty = true;
                        }

                        outEvents?.Add(new ShopBusinessTickEvent(expired.StoreId, ShopBusinessTickEventKind.EmergencySupplyExpired));
                    }
                    else if (expired.Kind == ShopOperationalEventKind.ThiefDisturbance)
                    {
                        int stolen = 0;
                        ShopStaffMember dutyStaff = target != null ? GetActiveStaffForHour(target.StoreId, inGameHour) : null;
                        double reduction = ShopStaffCatalog.GetThiefLossReductionFraction(dutyStaff);
                        double effectiveLossPercent = expired.ThiefLossPercent * (1.0 - reduction);

                        if (target != null && target.Status != ShopBusinessStatus.Available && target.SafeCash > 0)
                        {
                            stolen = Math.Max(1, (int)Math.Round(target.SafeCash * (effectiveLossPercent / 100.0)));
                            stolen = Math.Min(target.SafeCash, stolen);
                            target.SafeCash -= stolen;
                            target.LifetimeTheftLoss += stolen;
                            target.SentSafeFullAlert = false;
                            IsDirty = true;
                        }

                        outEvents?.Add(new ShopBusinessTickEvent(expired.StoreId, ShopBusinessTickEventKind.ThiefDisturbanceExpired, stolen));

                        if (dutyStaff != null && target != null)
                        {
                            ApplyStaffTraumaLeave(target.StoreId, inGameHour, outEvents);
                        }
                    }
                }
            }
            else if (managedStores != null && managedStores.Count > 0)
            {
                _nextEventCountdownMs -= deltaMs;
                if (_nextEventCountdownMs <= 0L)
                {
                    int idx = rng != null
                        ? rng.Next(managedStores.Count)
                        : (_eventRollCounter++ % managedStores.Count);
                    ShopBusinessRecord chosen = managedStores[idx];
                    bool rollThief = rng != null
                        ? rng.NextDouble() < 0.45
                        : ((_eventRollCounter++ % 2) == 1);
                    ShopOperationalEventKind kind = rollThief
                        ? ShopOperationalEventKind.ThiefDisturbance
                        : ShopOperationalEventKind.EmergencySupply;

                    if (TryTriggerOperationalEvent(chosen.StoreId, kind))
                    {
                        outEvents?.Add(new ShopBusinessTickEvent(
                            chosen.StoreId,
                            kind == ShopOperationalEventKind.ThiefDisturbance
                                ? ShopBusinessTickEventKind.ThiefDisturbanceStarted
                                : ShopBusinessTickEventKind.EmergencySupplyStarted));
                    }
                    else
                    {
                        ScheduleNextEvent(rng);
                    }
                }
            }
        }

        // =========================================================================
        // CASHIER STAFF MANAGEMENT, PAYROLL & TRAUMA RECOVERY
        // =========================================================================

        public ShopStaffMember GetAssignedStaff(string storeId, ShopStaffShift shift)
        {
            ShopBusinessRecord rec = GetRecord(storeId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return null;
            }

            if (shift == ShopStaffShift.Night) return rec.NightStaff;
            if (shift == ShopStaffShift.Logistics) return rec.LogisticsStaff;
            return rec.DayStaff;
        }

        public ShopStaffMember GetActiveStaffForHour(string storeId, int inGameHour)
        {
            ShopStaffShift shift = ShopStaffCatalog.GetShiftForHour(inGameHour);
            ShopStaffMember staff = GetAssignedStaff(storeId, shift);
            if (staff == null || staff.IsOnTraumaLeave)
            {
                return null;
            }

            return staff;
        }

        public bool HasActiveCashierAtHour(string storeId, int inGameHour)
        {
            return GetActiveStaffForHour(storeId, inGameHour) != null;
        }

        public int GetAssignedStaffCount(string storeId)
        {
            ShopBusinessRecord rec = GetRecord(storeId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return 0;
            }

            int count = 0;
            if (rec.DayStaff != null) count++;
            if (rec.NightStaff != null) count++;
            if (rec.LogisticsStaff != null) count++;
            return count;
        }

        public int GetTotalDailyWages(string storeId)
        {
            ShopBusinessRecord rec = GetRecord(storeId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return 0;
            }

            int total = 0;
            if (rec.DayStaff != null) total += Math.Max(0, rec.DayStaff.DailyWage);
            if (rec.NightStaff != null) total += Math.Max(0, rec.NightStaff.DailyWage);
            if (rec.LogisticsStaff != null) total += Math.Max(0, rec.LogisticsStaff.DailyWage);
            return total;
        }

        public IReadOnlyList<ShopStaffApplicant> GetApplicants(string storeId, Random rng = null)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                return Array.Empty<ShopStaffApplicant>();
            }

            if (rec.Applicants == null || rec.Applicants.Count == 0)
            {
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, rng);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                IsDirty = true;
            }

            return rec.Applicants;
        }

        public bool TryRefreshApplicants(
            string storeId,
            int availableBank,
            Func<int, string, bool> debitBank,
            Random rng,
            out string message)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            int fee = ShopStaffCatalog.ApplicantRefreshFee;
            if (availableBank < fee)
            {
                message = $"Saldo Maze Bank tidak cukup (butuh ${fee:N0} untuk iklan lowongan).";
                return false;
            }

            if (debitBank == null || !debitBank(fee, $"Iklan Lowongan {storeId}"))
            {
                message = "Pembayaran iklan lowongan gagal diproses.";
                return false;
            }

            rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, rng);
            rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
            IsDirty = true;
            message = $"Daftar pelamar baru tersedia (-${fee:N0}).";
            return true;
        }

        public bool TryHireApplicant(
            string storeId,
            string applicantId,
            ShopStaffShift shift,
            int availableBank,
            Func<int, string, bool> debitBank,
            out string message)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            ShopBusinessRecord rec = spec != null ? GetRecord(spec.StoreId) : null;
            if (spec == null || rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            ShopStaffMember existing = GetAssignedStaff(spec.StoreId, shift);
            if (existing != null)
            {
                message = $"Slot {ShopStaffCatalog.ShortShiftLabel(shift)} sudah terisi oleh {existing.Name}. Pecat dulu sebelum merekrut baru.";
                return false;
            }

            if (rec.Applicants == null || rec.Applicants.Count == 0)
            {
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, null);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
            }

            int idx = -1;
            for (int i = 0; i < rec.Applicants.Count; i++)
            {
                if (rec.Applicants[i] != null && string.Equals(rec.Applicants[i].Id, applicantId, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }

            if (idx < 0)
            {
                message = "Pelamar tidak ditemukan di daftar saat ini.";
                return false;
            }

            ShopStaffApplicant app = rec.Applicants[idx];
            int fee = Math.Max(0, app.HireFee);
            if (availableBank < fee)
            {
                message = $"Saldo Maze Bank tidak cukup (biaya rekrut ${fee:N0}).";
                return false;
            }

            if (fee > 0 && (debitBank == null || !debitBank(fee, $"Rekrut Kasir {app.Name}")))
            {
                message = "Pembayaran biaya rekrut gagal diproses.";
                return false;
            }

            int wage = app.GetWageForShift(shift);
            var hired = new ShopStaffMember
            {
                Id = app.Id,
                Name = app.Name,
                PedModelName = ShopStaffCatalog.ResolveGenderMatchedPedModel(app.Name, app.PedModelName),
                Tier = app.Tier,
                Trait = app.Trait,
                Shift = shift,
                DailyWage = wage,
                UnpaidDays = 0,
                TraumaLeaveRemainingMs = 0L,
                LifetimeSalesHandled = 0,
                LifetimeWagesPaid = 0L
            };

            if (shift == ShopStaffShift.Night)
            {
                rec.NightStaff = hired;
            }
            else if (shift == ShopStaffShift.Logistics)
            {
                rec.LogisticsStaff = hired;
                rec.AutoRestockEnabled = true;
            }
            else
            {
                rec.DayStaff = hired;
            }

            rec.Applicants.RemoveAt(idx);
            if (rec.Applicants.Count == 0)
            {
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, null);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
            }

            IsDirty = true;
            message = $"{hired.Name} ({ShopStaffCatalog.TierLabel(hired.Tier)}) direkrut ke Shift {ShopStaffCatalog.ShortShiftLabel(shift)} (${wage:N0}/hari).";
            return true;
        }

        public bool TryFireStaff(string storeId, ShopStaffShift shift, out string message)
        {
            ShopBusinessRecord rec = GetRecord(storeId);
            if (rec == null || rec.Status == ShopBusinessStatus.Available)
            {
                message = "Kamu belum mengelola toko ini.";
                return false;
            }

            ShopStaffMember target = GetAssignedStaff(storeId, shift);
            if (target == null)
            {
                message = $"Slot {ShopStaffCatalog.ShortShiftLabel(shift)} sudah kosong.";
                return false;
            }

            string name = target.Name;
            if (shift == ShopStaffShift.Night)
            {
                rec.NightStaff = null;
            }
            else if (shift == ShopStaffShift.Logistics)
            {
                rec.LogisticsStaff = null;
                rec.LogisticsTripRemainingMs = 0L;
                rec.LogisticsTripTotalMs = 0L;
                rec.PendingLogisticsCargo?.Clear();
                rec.PendingLogisticsCost = 0;
                rec.PendingLogisticsWasAuto = false;
            }
            else
            {
                rec.DayStaff = null;
            }

            IsDirty = true;
            message = $"{name} diberhentikan dari {ShopStaffCatalog.ShortShiftLabel(shift)}.";
            return true;
        }

        public bool ApplyStaffTraumaLeave(string storeId, int inGameHour, List<ShopBusinessTickEvent> outEvents = null)
        {
            ShopStaffMember duty = GetActiveStaffForHour(storeId, inGameHour);
            if (duty == null)
            {
                return false;
            }

            duty.TraumaLeaveRemainingMs = ShopStaffCatalog.GetTraumaLeaveDurationMs(duty);
            IsDirty = true;
            int days = (int)Math.Max(1, Math.Round(duty.TraumaLeaveRemainingMs / (double)PropertyLabels.InGameDayRealMs));
            outEvents?.Add(new ShopBusinessTickEvent(
                storeId,
                ShopBusinessTickEventKind.StaffTraumaLeaveStarted,
                days,
                $"{duty.Name} (Shift {ShopStaffCatalog.ShortShiftLabel(duty.Shift)})"));
            return true;
        }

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

            if (!CanWarehouseFitCart(storeId, items, resolveItemDef, out _, out float maxKg, out int needSlots, out int freeSlots))
            {
                message = needSlots > freeSlots
                    ? $"Slot gudang tidak cukup (butuh {needSlots} slot, tersisa {freeSlots})."
                    : $"Kapasitas berat gudang ({maxKg:0} kg) tidak cukup untuk muatan ini.";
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
            List<ShopBusinessTickEvent> outEvents)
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
                    int unloadedUnits = UnloadPendingLogisticsCargo(rec, spec);
                    int spentCost = rec.PendingLogisticsCost;
                    bool wasAuto = rec.PendingLogisticsWasAuto;
                    rec.PendingLogisticsCargo?.Clear();
                    rec.PendingLogisticsCost = 0;
                    rec.PendingLogisticsWasAuto = false;
                    rec.LogisticsTripTotalMs = 0L;
                    rec.LogisticsStaff.LifetimeSalesHandled++;
                    IsDirty = true;

                    string modeTag = wasAuto ? "Auto-Restok" : "Logistik";
                    outEvents?.Add(new ShopBusinessTickEvent(
                        rec.StoreId,
                        ShopBusinessTickEventKind.LogisticsRestockCompleted,
                        spentCost,
                        $"{rec.LogisticsStaff.Name} ({modeTag}) menurunkan {unloadedUnits} unit stok ke etalase"));
                }

                return;
            }

            // Phase B: Auto-restock trigger based on balanced per-item fill ratio & warehouse weight cap
            if (!rec.AutoRestockEnabled || rec.LogisticsStaff.IsOnTraumaLeave)
            {
                return;
            }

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

                float unitKg = Math.Max(0.01f, ShopItemStockCatalog.GetRetailItemWeightKg(offer.ItemName));
                int maxFitByWeight = (int)Math.Floor(remainingTripKg / unitKg);
                int take = Math.Min(needed, maxFitByWeight);
                if (take <= 0)
                {
                    continue;
                }

                autoCargo.Add(new ShopItemStockEntry(offer.ItemName, take));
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

        private int UnloadPendingLogisticsCargo(ShopBusinessRecord rec, ShopBusinessSpec spec)
        {
            if (rec == null || spec == null || rec.PendingLogisticsCargo == null || rec.PendingLogisticsCargo.Count == 0)
            {
                return 0;
            }

            EnsureItemStocksNormalized(rec, spec);
            float warehouseMaxKg = rec.WarehouseStash != null && rec.WarehouseStash.MaxWeightKg > 10f
                ? rec.WarehouseStash.MaxWeightKg
                : ShopItemStockCatalog.GetWarehouseMaxWeightKg(spec.Tier);

            int addedUnits = 0;
            for (int i = 0; i < rec.PendingLogisticsCargo.Count; i++)
            {
                ShopItemStockEntry incoming = rec.PendingLogisticsCargo[i];
                if (incoming == null || string.IsNullOrWhiteSpace(incoming.ItemName) || incoming.Quantity <= 0)
                {
                    continue;
                }

                int cap = ShopItemStockCatalog.GetRetailCapacity(incoming.ItemName, spec.Tier, warehouseMaxKg);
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

                int before = target.Quantity;
                target.Quantity = Math.Min(cap, Math.Max(0, target.Quantity) + incoming.Quantity);
                addedUnits += Math.Max(0, target.Quantity - before);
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

        private void AdvanceStaffRecovery(ShopBusinessRecord rec, long deltaMs, List<ShopBusinessTickEvent> outEvents)
        {
            AdvanceSingleStaffRecovery(rec.StoreId, rec.DayStaff, deltaMs, outEvents);
            AdvanceSingleStaffRecovery(rec.StoreId, rec.NightStaff, deltaMs, outEvents);
            AdvanceSingleStaffRecovery(rec.StoreId, rec.LogisticsStaff, deltaMs, outEvents);
        }

        private void AdvanceSingleStaffRecovery(string storeId, ShopStaffMember staff, long deltaMs, List<ShopBusinessTickEvent> outEvents)
        {
            if (staff == null || staff.TraumaLeaveRemainingMs <= 0L)
            {
                return;
            }

            staff.TraumaLeaveRemainingMs = Math.Max(0L, staff.TraumaLeaveRemainingMs - deltaMs);
            IsDirty = true;
            if (staff.TraumaLeaveRemainingMs <= 0L)
            {
                outEvents?.Add(new ShopBusinessTickEvent(
                    storeId,
                    ShopBusinessTickEventKind.StaffTraumaLeaveEnded,
                    0,
                    $"{staff.Name} (Shift {ShopStaffCatalog.ShortShiftLabel(staff.Shift)})"));
            }
        }

        private void AdvanceApplicantRefresh(ShopBusinessRecord rec, ShopBusinessSpec spec, long deltaMs, Random rng)
        {
            if (rec.Applicants == null || rec.Applicants.Count == 0)
            {
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, rng);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                IsDirty = true;
                return;
            }

            if (rec.ApplicantRefreshRemainingMs <= 0L)
            {
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                return;
            }

            rec.ApplicantRefreshRemainingMs -= deltaMs;
            if (rec.ApplicantRefreshRemainingMs <= 0L)
            {
                rec.Applicants = ShopStaffCatalog.GenerateApplicants(spec.Tier, ++_applicantRollCounter, rng);
                rec.ApplicantRefreshRemainingMs = ShopStaffCatalog.ApplicantRefreshIntervalMs;
                IsDirty = true;
            }
        }

        private void AdvanceDailyPayroll(
            ShopBusinessRecord rec,
            ShopBusinessSpec spec,
            long deltaMs,
            Func<int, string, bool> debitBankForPayroll,
            List<ShopBusinessTickEvent> outEvents)
        {
            if (rec.DayStaff == null && rec.NightStaff == null && rec.LogisticsStaff == null)
            {
                rec.PayrollAccumMs = 0L;
                return;
            }

            rec.PayrollAccumMs += deltaMs;
            int safety = 0;
            while (rec.PayrollAccumMs >= PropertyLabels.InGameDayRealMs && safety++ < 14)
            {
                rec.PayrollAccumMs -= PropertyLabels.InGameDayRealMs;
                PaySingleStaffDailyWage(rec, ShopStaffShift.Day, debitBankForPayroll, outEvents);
                PaySingleStaffDailyWage(rec, ShopStaffShift.Night, debitBankForPayroll, outEvents);
                PaySingleStaffDailyWage(rec, ShopStaffShift.Logistics, debitBankForPayroll, outEvents);
            }
        }

        private void PaySingleStaffDailyWage(
            ShopBusinessRecord rec,
            ShopStaffShift shift,
            Func<int, string, bool> debitBankForPayroll,
            List<ShopBusinessTickEvent> outEvents)
        {
            ShopStaffMember staff = shift == ShopStaffShift.Night
                ? rec.NightStaff
                : (shift == ShopStaffShift.Logistics ? rec.LogisticsStaff : rec.DayStaff);
            if (staff == null || staff.IsOnTraumaLeave)
            {
                return;
            }

            int wage = Math.Max(0, staff.DailyWage);
            if (wage <= 0)
            {
                return;
            }

            bool paid = false;
            if (rec.SafeCash >= wage)
            {
                rec.SafeCash -= wage;
                rec.SentSafeFullAlert = false;
                paid = true;
            }
            else
            {
                int fromSafe = Math.Max(0, rec.SafeCash);
                int remaining = wage - fromSafe;
                if (debitBankForPayroll != null && debitBankForPayroll(remaining, $"Gaji Kasir {staff.Name} ({rec.StoreId})"))
                {
                    rec.SafeCash -= fromSafe;
                    rec.SentSafeFullAlert = false;
                    paid = true;
                }
            }

            if (paid)
            {
                staff.UnpaidDays = 0;
                staff.LifetimeWagesPaid += wage;
                rec.LifetimeWagesPaid += wage;
                IsDirty = true;
                return;
            }

            staff.UnpaidDays++;
            IsDirty = true;
            string detail = $"{staff.Name} (Shift {ShopStaffCatalog.ShortShiftLabel(shift)})";
            if (staff.UnpaidDays >= ShopStaffCatalog.MaxUnpaidDaysBeforeResign)
            {
                if (shift == ShopStaffShift.Night)
                {
                    rec.NightStaff = null;
                }
                else if (shift == ShopStaffShift.Logistics)
                {
                    rec.LogisticsStaff = null;
                    rec.LogisticsTripRemainingMs = 0L;
                    rec.LogisticsTripTotalMs = 0L;
                    rec.PendingLogisticsCargo?.Clear();
                }
                else
                {
                    rec.DayStaff = null;
                }

                outEvents?.Add(new ShopBusinessTickEvent(rec.StoreId, ShopBusinessTickEventKind.StaffResigned, wage, detail));
            }
            else
            {
                outEvents?.Add(new ShopBusinessTickEvent(rec.StoreId, ShopBusinessTickEventKind.StaffPayrollUnpaid, wage, detail));
            }
        }

        private static void NormalizeStaffMember(ShopStaffMember staff, ShopStaffShift expectedShift, ShopBusinessTier storeTier)
        {
            if (staff == null)
            {
                return;
            }

            staff.Shift = expectedShift;
            if (string.IsNullOrWhiteSpace(staff.Name))
            {
                staff.Name = "Kasir Toko";
            }

            if (string.IsNullOrWhiteSpace(staff.PedModelName))
            {
                staff.PedModelName = ShopClerkPolicy.DefaultClerkModelName;
            }

            staff.PedModelName = ShopStaffCatalog.ResolveGenderMatchedPedModel(staff.Name, staff.PedModelName);

            if (staff.DailyWage <= 0)
            {
                staff.DailyWage = ShopStaffCatalog.ComputeDailyWage(staff.Tier, staff.Trait, expectedShift, storeTier);
            }

            staff.UnpaidDays = Math.Max(0, staff.UnpaidDays);
            staff.TraumaLeaveRemainingMs = Math.Max(0L, staff.TraumaLeaveRemainingMs);
            staff.LifetimeSalesHandled = Math.Max(0, staff.LifetimeSalesHandled);
            staff.LifetimeWagesPaid = Math.Max(0L, staff.LifetimeWagesPaid);
        }

        public ShopBusinessFinancialSnapshot GetFinancialSnapshot(string storeId)
        {
            ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
            if (spec == null)
            {
                return default;
            }

            ShopBusinessRecord rec = GetRecord(spec.StoreId);
            bool isOwned = rec != null && rec.IsOwned;
            bool isLeased = rec != null && !rec.IsOwned && rec.RemainingLeaseMs > 0;

            double dayEff = (rec?.DayStaff != null && !rec.DayStaff.IsOnTraumaLeave)
                ? ShopStaffCatalog.GetSalesEfficiencyMultiplier(rec.DayStaff, ShopStaffShift.Day)
                : 0.0;
            double nightEff = (rec?.NightStaff != null && !rec.NightStaff.IsOnTraumaLeave)
                ? ShopStaffCatalog.GetSalesEfficiencyMultiplier(rec.NightStaff, ShopStaffShift.Night)
                : 0.0;
            double weightedEff = (dayEff * 16.0 + nightEff * 8.0) / 24.0;

            double cyclesPerDay = weightedEff > 0.0 && spec.StockCycleInGameDays > 0.0
                ? (weightedEff / spec.StockCycleInGameDays)
                : 0.0;

            int cycleGross = spec.GrossRevenuePerCycle;
            int cycleEffective = spec.GetEffectiveRevenuePerCycle(isOwned);
            int cycleFranchise = Math.Max(0, cycleGross - cycleEffective);
            int cycleRestock = spec.RestockFullCost;

            int estDailyGross = (int)Math.Round(cycleGross * cyclesPerDay);
            int estDailyFranchise = isOwned ? 0 : (int)Math.Round(cycleFranchise * cyclesPerDay);
            int estDailyEffective = estDailyGross - estDailyFranchise;
            int estDailyRestock = (int)Math.Round(cycleRestock * cyclesPerDay);
            int estDailyCourierSurcharge = (int)Math.Round(Math.Max(50.0, cycleRestock * 0.15) * cyclesPerDay);

            int dailyWages = GetTotalDailyWages(spec.StoreId);
            int dailyLeaseAmortized = isLeased
                ? (int)Math.Round(spec.WeeklyLeasePrice / (double)ShopBusinessSpec.DefaultLeaseDays)
                : 0;

            int estDailyOperatingNet = estDailyEffective - estDailyRestock - dailyWages;
            int estDailyNetProfit = estDailyOperatingNet - dailyLeaseAmortized;

            double netMarginPercent = estDailyGross > 0
                ? (estDailyNetProfit * 100.0 / estDailyGross)
                : (estDailyNetProfit < 0 ? -100.0 : 0.0);

            int cycleWages = 0;
            int cycleLease = 0;
            int cycleNet = 0;
            if (cyclesPerDay > 0.0)
            {
                double daysPerActiveCycle = 1.0 / cyclesPerDay;
                cycleWages = (int)Math.Round(dailyWages * daysPerActiveCycle);
                cycleLease = (int)Math.Round(dailyLeaseAmortized * daysPerActiveCycle);
                cycleNet = cycleEffective - cycleRestock - cycleWages - cycleLease;
            }

            long lifetimeRev = rec != null ? Math.Max(0L, rec.LifetimeRevenue) : 0L;
            long lifetimeRestock = rec != null ? Math.Max(0L, rec.LifetimeRestockCost) : 0L;
            long lifetimeWages = rec != null ? Math.Max(0L, rec.LifetimeWagesPaid) : 0L;
            long lifetimeLeaseBuy = rec != null ? Math.Max(0L, rec.LifetimeLeaseAndBuyCost) : 0L;
            long lifetimeTheft = rec != null ? Math.Max(0L, rec.LifetimeTheftLoss) : 0L;

            long lifetimeOpsExp = lifetimeRestock + lifetimeWages + lifetimeTheft;
            long lifetimeOpsProfit = lifetimeRev - lifetimeOpsExp;
            long lifetimeNetCashflow = lifetimeOpsProfit - lifetimeLeaseBuy;
            double roiPercent = lifetimeLeaseBuy > 0L
                ? Math.Max(0.0, (lifetimeOpsProfit * 100.0) / lifetimeLeaseBuy)
                : 0.0;

            return new ShopBusinessFinancialSnapshot(
                isOwned,
                isLeased,
                weightedEff,
                spec.StockCycleInGameDays,
                estDailyGross,
                estDailyFranchise,
                estDailyEffective,
                estDailyRestock,
                estDailyCourierSurcharge,
                dailyWages,
                dailyLeaseAmortized,
                estDailyOperatingNet,
                estDailyNetProfit,
                netMarginPercent,
                cycleGross,
                cycleFranchise,
                cycleRestock,
                cycleWages,
                cycleLease,
                cycleNet,
                lifetimeRev,
                lifetimeRestock,
                lifetimeWages,
                lifetimeLeaseBuy,
                lifetimeTheft,
                lifetimeOpsExp,
                lifetimeOpsProfit,
                lifetimeNetCashflow,
                roiPercent);
        }

        public static string FormatCycleSpeed(double inGameDays)
        {
            if (inGameDays < 1.0)
            {
                int hours = Math.Max(1, (int)Math.Round(inGameDays * 24.0));
                return $"{hours} Jam/Siklus";
            }

            return $"{inGameDays:0.0} Hari/Siklus";
        }

        public static string FormatRemainingLease(long remainingMs)
        {
            if (remainingMs <= 0)
            {
                return "Habis";
            }

            double days = remainingMs / (double)PropertyLabels.InGameDayRealMs;
            if (days >= 1.0)
            {
                return $"{days:0.0} Hari";
            }

            int hours = Math.Max(1, (int)Math.Ceiling(remainingMs / (double)PropertyLabels.InGameHourRealMs));
            return $"{hours} Jam";
        }

        private ShopBusinessRecord GetOrCreateRecord(string storeId)
        {
            if (!_records.TryGetValue(storeId, out ShopBusinessRecord rec))
            {
                rec = new ShopBusinessRecord
                {
                    StoreId = storeId
                };
                _records[storeId] = rec;
            }

            return rec;
        }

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
