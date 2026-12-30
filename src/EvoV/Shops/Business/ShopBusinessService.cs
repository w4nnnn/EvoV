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
    public sealed partial class ShopBusinessService
    {
        public const float LowStockThresholdPercent = 20f;
        public const long MaxLeaseStackMs = ShopBusinessSpec.DefaultLeaseDurationMs * 4;
        public const long NpcStoreAutoRestockIntervalMs = 90000L;
        public const long AutoRestockCheckIntervalMs = 3000L;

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
        private readonly Dictionary<string, long> _autoRestockCheckCooldownMs =
            new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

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

        public Func<string, ShopTurfModifier> TurfModifierResolver { get; set; }

        public ShopTurfModifier GetTurfModifier(string storeId)
        {
            if (TurfModifierResolver == null || string.IsNullOrWhiteSpace(storeId))
            {
                return ShopTurfModifier.Neutral;
            }

            return TurfModifierResolver(storeId);
        }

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
            _autoRestockCheckCooldownMs.Clear();
            _autoRestockLowFundsNotified.Clear();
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
            _autoRestockCheckCooldownMs.Clear();
            _autoRestockLowFundsNotified.Clear();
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

                // Preserve legitimate overflow/resign refunds above SafeCapacity across reloads;
                // normal sales and bonuses still cap against spec.SafeCapacity at credit time.
                rec.SafeCash = Math.Max(0, rec.SafeCash);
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
            int refundedUnits = 0;
            int refundAmount = 0;
            if (deliveredItems != null && deliveredItems.Count > 0)
            {
                unitsDelivered = UnloadIncomingStockWithOverflowRefund(
                    rec,
                    spec,
                    deliveredItems,
                    applyLogisticsDiscount: false,
                    out refundedUnits,
                    out refundAmount);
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
            string overflowSuffix = refundedUnits > 0
                ? $" (gudang penuh: {refundedUnits} unit direfund +${refundAmount:N0} ke brankas)"
                : string.Empty;
            if (emergencyBonus > 0)
            {
                message = $"Suplai darurat tiba! Stok {(int)Math.Round(rec.StockPercent)}% + bonus lonjakan +${emergencyBonus:N0} masuk brankas.{overflowSuffix}";
            }
            else if (unitsDelivered > 0 || refundedUnits > 0)
            {
                message = $"Kargo +{unitsDelivered} unit dibongkar! Stok etalase kini {(int)Math.Round(rec.StockPercent)}%.{overflowSuffix}";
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

            bool banked = false;
            if (reward > 0 && depositBank != null)
            {
                banked = depositBank(reward, $"Bonus Keamanan {storeId}");
            }

            if (reward > 0 && !banked)
            {
                ShopBusinessRecord rec = GetRecord(storeId);
                ShopBusinessSpec spec = ShopBusinessCatalog.FindByStoreId(storeId);
                int beforeSafe = rec != null ? rec.SafeCash : 0;
                CreditSafeBonus(rec, spec, reward);
                int credited = rec != null ? Math.Max(0, rec.SafeCash - beforeSafe) : 0;
                if (credited > 0)
                {
                    reward = credited;
                    IsDirty = true;
                    message = $"Toko berhasil diamankan! Setoran bank gagal, bonus +${credited:N0} disimpan ke brankas toko.";
                }
                else
                {
                    reward = 0;
                    message = "Toko berhasil diamankan! Brankas selamat, namun setoran bonus keamanan gagal diproses.";
                }

                return true;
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
            IsDirty = true;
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

            totalUnitsAdded = UnloadIncomingStockWithOverflowRefund(
                rec,
                spec,
                items,
                applyLogisticsDiscount: false,
                out int refundedUnits,
                out int refundAmount);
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
                ScheduleNextEvent(null);
            }

            IsDirty = true;
            string overflowSuffix = refundedUnits > 0
                ? $" (gudang penuh: {refundedUnits} unit direfund +${refundAmount:N0} ke brankas)"
                : string.Empty;
            message = emergencyBonus > 0
                ? $"Pengiriman diterima: +{totalUnitsAdded} unit masuk gudang! Bonus darurat +${emergencyBonus:N0} ke brankas.{overflowSuffix}"
                : $"Pengiriman diterima: +{totalUnitsAdded} unit masuk ke gudang toko.{overflowSuffix}";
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
            double turfRevMult = GetTurfModifier(spec.StoreId).RevenueMultiplier;
            int scaledDollars = Math.Max(8, (int)Math.Round((actualBurnPercent / 100.0) * effectiveCycleRev * staffValueMult * turfRevMult));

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
            Func<int, string, bool> debitBankForPayroll = null,
            Func<string, ItemDef> resolveItemDef = null)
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
                AdvanceLogisticsStaff(rec, spec, deltaMs, debitBankForPayroll, outEvents, resolveItemDef);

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
                        int pendingRefund = Math.Max(0, rec.PendingLogisticsCost);
                        long settledTotal = (long)Math.Max(0, rec.SafeCash) + pendingRefund;
                        int settledSafe = settledTotal > int.MaxValue ? int.MaxValue : (int)settledTotal;
                        rec.SafeCash = 0;
                        rec.LifetimeRestockCost = Math.Max(0, rec.LifetimeRestockCost - pendingRefund);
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
                        double turfLossMult = target != null ? GetTurfModifier(target.StoreId).ThiefLossMultiplier : 1.0;
                        double effectiveLossPercent = expired.ThiefLossPercent * (1.0 - reduction) * turfLossMult;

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
                    double turfRiskMult = GetTurfModifier(chosen.StoreId).ThiefRiskMultiplier;
                    double thiefChance = Math.Max(0.05, Math.Min(0.85, 0.45 * turfRiskMult));
                    bool rollThief = rng != null
                        ? rng.NextDouble() < thiefChance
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
    }
}
