using System;
using System.Collections.Generic;
using System.Globalization;

namespace EvoV.Interiors
{
    /// <summary>
    /// Pure-C# domain service managing property ownership, active-play rentals, Viewing ("Cek Tempat") mode,
    /// 25%/10% SMS reminder triggers, and Option C expiry confiscation events.
    /// </summary>
    public sealed class PropertyService
    {
        public const double Reminder25Threshold = 0.25;
        public const double Reminder10Threshold = 0.10;

        private readonly Dictionary<string, PropertyRecord> _records =
            new Dictionary<string, PropertyRecord>(StringComparer.OrdinalIgnoreCase);

        private string _viewingInteriorId;
        private bool _isDirty;

        public string ActiveViewingInteriorId => _viewingInteriorId;

        public bool IsDirty => _isDirty;

        public void ClearDirty()
        {
            _isDirty = false;
        }

        public void Reset()
        {
            _records.Clear();
            _viewingInteriorId = null;
            _isDirty = false;
        }

        public void Load(ProfilePropertiesData data)
        {
            _records.Clear();
            _viewingInteriorId = null;
            _isDirty = false;

            if (data?.Records == null)
            {
                return;
            }

            for (int i = 0; i < data.Records.Count; i++)
            {
                PropertyRecord rec = data.Records[i];
                if (rec == null || string.IsNullOrWhiteSpace(rec.InteriorId))
                {
                    continue;
                }

                if (!rec.IsOwned && rec.RemainingRentMs <= 0)
                {
                    continue;
                }

                PropertyRecord copy = rec.Clone();
                if (!copy.IsOwned && copy.TotalRentDurationMs < copy.RemainingRentMs)
                {
                    copy.TotalRentDurationMs = copy.RemainingRentMs;
                }

                _records[copy.InteriorId] = copy;
            }
        }

        public void RestoreSnapshot(ProfilePropertiesData data, string viewingInteriorId, bool isDirty)
        {
            Load(data);
            _viewingInteriorId = viewingInteriorId;
            _isDirty = isDirty;
        }

        public ProfilePropertiesData ExportSaveData()
        {
            var data = new ProfilePropertiesData();
            foreach (PropertyRecord rec in _records.Values)
            {
                if (rec != null && (rec.IsOwned || rec.RemainingRentMs > 0))
                {
                    data.Records.Add(rec.Clone());
                }
            }

            return data;
        }

        public PropertyRecord GetRecord(string interiorId)
        {
            if (string.IsNullOrWhiteSpace(interiorId))
            {
                return null;
            }

            return _records.TryGetValue(interiorId, out PropertyRecord rec) ? rec : null;
        }

        public PropertyAccessStatus GetAccessStatus(string interiorId)
        {
            if (string.IsNullOrWhiteSpace(interiorId))
            {
                return PropertyAccessStatus.Locked;
            }

            if (_records.TryGetValue(interiorId, out PropertyRecord rec))
            {
                if (rec.IsOwned)
                {
                    return PropertyAccessStatus.Owned;
                }

                if (rec.RemainingRentMs > 0)
                {
                    return PropertyAccessStatus.Rented;
                }
            }

            if (!string.IsNullOrWhiteSpace(_viewingInteriorId) &&
                string.Equals(_viewingInteriorId, interiorId, StringComparison.OrdinalIgnoreCase))
            {
                return PropertyAccessStatus.Viewing;
            }

            return PropertyAccessStatus.Locked;
        }

        public bool IsViewing(string interiorId)
        {
            return !string.IsNullOrWhiteSpace(interiorId) &&
                   !string.IsNullOrWhiteSpace(_viewingInteriorId) &&
                   string.Equals(_viewingInteriorId, interiorId, StringComparison.OrdinalIgnoreCase);
        }

        public int GetOwnedCount()
        {
            int count = 0;
            foreach (PropertyRecord rec in _records.Values)
            {
                if (rec != null && rec.IsOwned)
                {
                    count++;
                }
            }

            return count;
        }

        public int GetRentedCount()
        {
            int count = 0;
            foreach (PropertyRecord rec in _records.Values)
            {
                if (rec != null && !rec.IsOwned && rec.RemainingRentMs > 0)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Activates Viewing ("Cek Tempat") mode for a locked managed property.
        /// Replaces any previous active viewing session so only one property is open for survey at a time.
        /// </summary>
        public bool StartViewing(InteriorSpec spec, out string message)
        {
            if (spec == null || !spec.IsManagedProperty)
            {
                message = "Properti tidak valid.";
                return false;
            }

            PropertyAccessStatus status = GetAccessStatus(spec.Id);
            if (status == PropertyAccessStatus.Owned || status == PropertyAccessStatus.Rented)
            {
                message = "Kamu sudah memiliki akses ke properti ini.";
                return false;
            }

            _viewingInteriorId = spec.Id;
            message = $"Mode survei aktif untuk {spec.Name}. GPS & blip sementara ditandai.";
            return true;
        }

        /// <summary>
        /// Cancels active Viewing mode (optionally scoped to a specific interior ID).
        /// </summary>
        public bool CancelViewing(string interiorId = null)
        {
            if (string.IsNullOrWhiteSpace(_viewingInteriorId))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(interiorId) &&
                !string.Equals(_viewingInteriorId, interiorId, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            _viewingInteriorId = null;
            return true;
        }

        /// <summary>
        /// Rents or extends a managed property. Deducts from Bank first, then Cash if needed.
        /// </summary>
        public bool TryRentOrExtend(
            InteriorSpec spec,
            int availableCash,
            int availableBank,
            out int cashDeducted,
            out int bankDeducted,
            out string message)
        {
            cashDeducted = 0;
            bankDeducted = 0;

            if (spec == null || !spec.IsManagedProperty)
            {
                message = "Properti tidak valid.";
                return false;
            }

            if (!spec.CanRent || spec.RentPrice <= 0 || spec.RentDurationInGameDays <= 0)
            {
                message = $"{spec.Name} hanya tersedia untuk pembelian permanen.";
                return false;
            }

            if (GetAccessStatus(spec.Id) == PropertyAccessStatus.Owned)
            {
                message = $"Kamu sudah memiliki {spec.Name} secara permanen.";
                return false;
            }

            if (!TrySplitPayment(spec.RentPrice, availableCash, availableBank, out cashDeducted, out bankDeducted))
            {
                message = $"Dana tidak cukup! Butuh {FormatUsd(spec.RentPrice)} (Bank + Cash).";
                return false;
            }

            long addMs = spec.RentDurationInGameDays * PropertyLabels.InGameDayRealMs;
            bool wasRented = false;

            if (_records.TryGetValue(spec.Id, out PropertyRecord existing) && !existing.IsOwned && existing.RemainingRentMs > 0)
            {
                wasRented = true;
                existing.RemainingRentMs += addMs;
                existing.TotalRentDurationMs = existing.RemainingRentMs;
                existing.SentWarning25 = false;
                existing.SentWarning10 = false;
            }
            else
            {
                _records[spec.Id] = new PropertyRecord
                {
                    InteriorId = spec.Id,
                    IsOwned = false,
                    RemainingRentMs = addMs,
                    TotalRentDurationMs = addMs,
                    SentWarning25 = false,
                    SentWarning10 = false
                };
            }

            if (IsViewing(spec.Id))
            {
                _viewingInteriorId = null;
            }

            _isDirty = true;
            message = wasRented
                ? $"Sewa {spec.Name} diperpanjang +{spec.RentDurationInGameDays} hari ({FormatUsd(spec.RentPrice)})."
                : $"Berhasil menyewa {spec.Name} selama {spec.RentDurationInGameDays} hari ({FormatUsd(spec.RentPrice)}).";
            return true;
        }

        /// <summary>
        /// Permanently buys a managed property (including upgrading an active rental without losing its stash).
        /// </summary>
        public bool TryBuy(
            InteriorSpec spec,
            int availableCash,
            int availableBank,
            out int cashDeducted,
            out int bankDeducted,
            out string message)
        {
            cashDeducted = 0;
            bankDeducted = 0;

            if (spec == null || !spec.IsManagedProperty)
            {
                message = "Properti tidak valid.";
                return false;
            }

            if (!spec.CanBuy || spec.BuyPrice <= 0)
            {
                message = $"{spec.Name} hanya tersedia untuk disewa.";
                return false;
            }

            if (GetAccessStatus(spec.Id) == PropertyAccessStatus.Owned)
            {
                message = $"Kamu sudah memiliki {spec.Name}.";
                return false;
            }

            if (!TrySplitPayment(spec.BuyPrice, availableCash, availableBank, out cashDeducted, out bankDeducted))
            {
                message = $"Dana tidak cukup! Butuh {FormatUsd(spec.BuyPrice)} (Bank + Cash).";
                return false;
            }

            _records[spec.Id] = new PropertyRecord
            {
                InteriorId = spec.Id,
                IsOwned = true,
                RemainingRentMs = 0,
                TotalRentDurationMs = 0,
                SentWarning25 = false,
                SentWarning10 = false
            };

            if (IsViewing(spec.Id))
            {
                _viewingInteriorId = null;
            }

            _isDirty = true;
            message = $"Selamat! Kamu resmi memiliki {spec.Name} ({FormatUsd(spec.BuyPrice)}).";
            return true;
        }

        /// <summary>
        /// Advances all active rental timers by <paramref name="deltaMs"/> of active sandbox play time.
        /// Emits 25% reminder, 10% critical reminder, and Option C expiry/confiscation events.
        /// </summary>
        public void AdvanceActivePlayTime(
            long deltaMs,
            IReadOnlyList<InteriorSpec> catalog,
            List<PropertyTickEvent> eventsOut)
        {
            if (deltaMs <= 0 || _records.Count == 0)
            {
                return;
            }

            List<string> expiredIds = null;

            foreach (KeyValuePair<string, PropertyRecord> kvp in _records)
            {
                PropertyRecord rec = kvp.Value;
                if (rec == null || rec.IsOwned || rec.RemainingRentMs <= 0)
                {
                    continue;
                }

                rec.RemainingRentMs = Math.Max(0L, rec.RemainingRentMs - deltaMs);
                _isDirty = true;

                InteriorSpec spec = FindSpec(catalog, rec.InteriorId);
                string propName = spec != null ? spec.Name : rec.InteriorId;
                float extX = spec != null ? spec.ExteriorEntryPosition.X : 0f;
                float extY = spec != null ? spec.ExteriorEntryPosition.Y : 0f;

                if (rec.RemainingRentMs <= 0)
                {
                    if (expiredIds == null)
                    {
                        expiredIds = new List<string>();
                    }

                    expiredIds.Add(kvp.Key);
                    eventsOut?.Add(new PropertyTickEvent(
                        PropertyEventKind.ExpiredConfiscated,
                        rec.InteriorId,
                        propName,
                        0L,
                        extX,
                        extY));
                    continue;
                }

                long total = rec.TotalRentDurationMs > 0 ? rec.TotalRentDurationMs : rec.RemainingRentMs;
                double ratio = (double)rec.RemainingRentMs / total;

                if (!rec.SentWarning10 && ratio <= Reminder10Threshold)
                {
                    rec.SentWarning10 = true;
                    rec.SentWarning25 = true;
                    eventsOut?.Add(new PropertyTickEvent(
                        PropertyEventKind.Reminder10,
                        rec.InteriorId,
                        propName,
                        rec.RemainingRentMs,
                        extX,
                        extY));
                }
                else if (!rec.SentWarning25 && ratio <= Reminder25Threshold)
                {
                    rec.SentWarning25 = true;
                    eventsOut?.Add(new PropertyTickEvent(
                        PropertyEventKind.Reminder25,
                        rec.InteriorId,
                        propName,
                        rec.RemainingRentMs,
                        extX,
                        extY));
                }
            }

            if (expiredIds != null)
            {
                for (int i = 0; i < expiredIds.Count; i++)
                {
                    _records.Remove(expiredIds[i]);
                }
            }
        }

        private static bool TrySplitPayment(int cost, int availableCash, int availableBank, out int cashDeducted, out int bankDeducted)
        {
            cashDeducted = 0;
            bankDeducted = 0;

            int safeCash = Math.Max(0, availableCash);
            int safeBank = Math.Max(0, availableBank);
            long total = (long)safeCash + safeBank;
            if (cost <= 0)
            {
                return true;
            }

            if (total < cost)
            {
                return false;
            }

            if (safeBank >= cost)
            {
                bankDeducted = cost;
                return true;
            }

            if (safeCash >= cost)
            {
                cashDeducted = cost;
                return true;
            }

            bankDeducted = safeBank;
            cashDeducted = cost - safeBank;
            return true;
        }

        private static InteriorSpec FindSpec(IReadOnlyList<InteriorSpec> catalog, string interiorId)
        {
            if (catalog == null || string.IsNullOrWhiteSpace(interiorId))
            {
                return null;
            }

            for (int i = 0; i < catalog.Count; i++)
            {
                InteriorSpec spec = catalog[i];
                if (spec != null && string.Equals(spec.Id, interiorId, StringComparison.OrdinalIgnoreCase))
                {
                    return spec;
                }
            }

            return null;
        }

        private static string FormatUsd(int amount)
        {
            return "$" + amount.ToString("N0", CultureInfo.InvariantCulture);
        }
    }
}
