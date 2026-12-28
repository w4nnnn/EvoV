using System;
using System.Collections.Generic;
using System.Globalization;

namespace EvoV.Banking
{
    /// <summary>
    /// Pure C# banking and money-laundering coordinator (unit-testable without GTA runtime).
    /// Handles ATM deposit/withdraw validation and multi-batch laundering countdowns.
    /// </summary>
    public sealed class BankingService
    {
        public const int MaxActiveLaunderBatches = 3;
        public const int LaunderIntroMinDirtyMoney = 500;

        private readonly List<LaunderBatchRecord> _batches = new List<LaunderBatchRecord>();
        private int _nextBatchSeq = 1;

        public bool HasReceivedLaunderIntroSms { get; private set; }

        public bool IsDirty { get; private set; }

        public IReadOnlyList<LaunderBatchRecord> ActiveBatches => _batches;

        public void Load(BankingProfileData data)
        {
            _batches.Clear();
            HasReceivedLaunderIntroSms = false;
            IsDirty = false;
            _nextBatchSeq = 1;

            if (data == null)
            {
                return;
            }

            HasReceivedLaunderIntroSms = data.HasReceivedLaunderIntroSms;

            if (data.ActiveBatches != null)
            {
                for (int i = 0; i < data.ActiveBatches.Count; i++)
                {
                    LaunderBatchRecord rec = data.ActiveBatches[i];
                    if (rec == null || rec.NetAmount <= 0 || rec.GrossAmount <= 0)
                    {
                        continue;
                    }

                    LaunderBatchRecord copy = rec.Clone();
                    if (copy.TotalDurationMs <= 0L)
                    {
                        copy.TotalDurationMs = Math.Max(1000L, copy.RemainingMs);
                    }

                    if (copy.RemainingMs < 0L)
                    {
                        copy.RemainingMs = 0L;
                    }

                    _batches.Add(copy);
                }
            }

            int maxSeq = _batches.Count;
            for (int i = 0; i < _batches.Count; i++)
            {
                string id = _batches[i].BatchId;
                if (!string.IsNullOrEmpty(id) &&
                    id.StartsWith("LND-", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(id.Substring(4), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) &&
                    parsed > maxSeq)
                {
                    maxSeq = parsed;
                }
            }

            _nextBatchSeq = maxSeq + 1;
        }

        public BankingProfileData Export()
        {
            var data = new BankingProfileData
            {
                SchemaVersion = 1,
                HasReceivedLaunderIntroSms = HasReceivedLaunderIntroSms,
                ActiveBatches = new List<LaunderBatchRecord>(_batches.Count)
            };

            for (int i = 0; i < _batches.Count; i++)
            {
                data.ActiveBatches.Add(_batches[i].Clone());
            }

            return data;
        }

        public void ClearDirty()
        {
            IsDirty = false;
        }

        public void Reset()
        {
            _batches.Clear();
            HasReceivedLaunderIntroSms = false;
            IsDirty = false;
            _nextBatchSeq = 1;
        }

        public bool TryMarkLaunderIntroSmsSent(int currentDirtyMoney)
        {
            if (HasReceivedLaunderIntroSms || currentDirtyMoney < LaunderIntroMinDirtyMoney)
            {
                return false;
            }

            HasReceivedLaunderIntroSms = true;
            IsDirty = true;
            return true;
        }

        public static AtmOperationResult EvaluateDeposit(int requestedAmount, int currentCash, int currentBank)
        {
            int safeCash = Math.Max(0, currentCash);
            int safeBank = Math.Max(0, currentBank);

            if (requestedAmount <= 0)
            {
                return new AtmOperationResult(AtmOperationStatus.InvalidAmount, 0, safeCash, safeBank);
            }

            if (requestedAmount > safeCash)
            {
                return new AtmOperationResult(AtmOperationStatus.InsufficientCash, 0, safeCash, safeBank);
            }

            long nextBank = (long)safeBank + requestedAmount;
            if (nextBank > int.MaxValue)
            {
                return new AtmOperationResult(AtmOperationStatus.BankOverflow, 0, safeCash, safeBank);
            }

            return new AtmOperationResult(
                AtmOperationStatus.Success,
                requestedAmount,
                safeCash - requestedAmount,
                (int)nextBank);
        }

        public static AtmOperationResult EvaluateWithdraw(int requestedAmount, int currentCash, int currentBank)
        {
            int safeCash = Math.Max(0, currentCash);
            int safeBank = Math.Max(0, currentBank);

            if (requestedAmount <= 0)
            {
                return new AtmOperationResult(AtmOperationStatus.InvalidAmount, 0, safeCash, safeBank);
            }

            if (requestedAmount > safeBank)
            {
                return new AtmOperationResult(AtmOperationStatus.InsufficientBankBalance, 0, safeCash, safeBank);
            }

            long nextCash = (long)safeCash + requestedAmount;
            if (nextCash > int.MaxValue)
            {
                return new AtmOperationResult(AtmOperationStatus.BankOverflow, 0, safeCash, safeBank);
            }

            return new AtmOperationResult(
                AtmOperationStatus.Success,
                requestedAmount,
                (int)nextCash,
                safeBank - requestedAmount);
        }

        public static void CalculateLaunderBreakdown(LaunderSpotSpec spot, int grossAmount, out int feeAmount, out int netAmount)
        {
            if (spot == null || grossAmount <= 0)
            {
                feeAmount = 0;
                netAmount = 0;
                return;
            }

            float clampedRate = Math.Max(0f, Math.Min(0.95f, spot.FeeRate));
            feeAmount = (int)Math.Round(grossAmount * clampedRate);
            if (feeAmount >= grossAmount)
            {
                feeAmount = Math.Max(0, grossAmount - 1);
            }

            netAmount = grossAmount - feeAmount;
        }

        public LaunderSubmitResult TrySubmitLaunderBatch(LaunderSpotSpec spot, int requestedAmount, int availableDirtyMoney)
        {
            if (spot == null)
            {
                return new LaunderSubmitResult(LaunderSubmitStatus.InvalidSpot, 0, 0, 0, 0L, null);
            }

            if (requestedAmount <= 0)
            {
                return new LaunderSubmitResult(LaunderSubmitStatus.InvalidAmount, 0, 0, 0, 0L, null);
            }

            if (_batches.Count >= MaxActiveLaunderBatches)
            {
                return new LaunderSubmitResult(LaunderSubmitStatus.MaxActiveBatchesReached, 0, 0, 0, 0L, null);
            }

            if (requestedAmount < spot.MinAmount)
            {
                return new LaunderSubmitResult(LaunderSubmitStatus.BelowMinimumAmount, 0, 0, 0, 0L, null);
            }

            if (requestedAmount > Math.Max(0, availableDirtyMoney))
            {
                return new LaunderSubmitResult(LaunderSubmitStatus.InsufficientDirtyMoney, 0, 0, 0, 0L, null);
            }

            CalculateLaunderBreakdown(spot, requestedAmount, out int fee, out int net);
            if (net <= 0)
            {
                return new LaunderSubmitResult(LaunderSubmitStatus.InvalidAmount, 0, 0, 0, 0L, null);
            }

            var batch = new LaunderBatchRecord
            {
                BatchId = "LND-" + (_nextBatchSeq++),
                SpotId = spot.Id,
                SpotName = spot.Name,
                GrossAmount = requestedAmount,
                FeeAmount = fee,
                NetAmount = net,
                RemainingMs = spot.DurationMs,
                TotalDurationMs = spot.DurationMs
            };

            _batches.Add(batch);
            IsDirty = true;

            return new LaunderSubmitResult(
                LaunderSubmitStatus.Success,
                requestedAmount,
                fee,
                net,
                spot.DurationMs,
                batch.Clone());
        }

        public bool TryRemoveBatchById(string batchId)
        {
            if (string.IsNullOrWhiteSpace(batchId))
            {
                return false;
            }

            for (int i = _batches.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_batches[i].BatchId, batchId, StringComparison.Ordinal))
                {
                    _batches.RemoveAt(i);
                    IsDirty = true;
                    return true;
                }
            }

            return false;
        }

        public void RequeueBatch(LaunderBatchRecord batch, long retryDelayMs = 5000L)
        {
            if (batch == null)
            {
                return;
            }

            batch.RemainingMs = Math.Max(1000L, retryDelayMs);
            _batches.Add(batch);
            IsDirty = true;
        }

        /// <summary>
        /// Advances all active laundering batches by <paramref name="deltaMs"/> of active gameplay
        /// and returns any batches that finished this tick (removing them from <see cref="ActiveBatches"/>).
        /// </summary>
        public List<LaunderBatchRecord> Tick(long deltaMs)
        {
            if (deltaMs <= 0L || _batches.Count == 0)
            {
                return null;
            }

            List<LaunderBatchRecord> completed = null;
            for (int i = _batches.Count - 1; i >= 0; i--)
            {
                LaunderBatchRecord batch = _batches[i];
                long prevRemaining = batch.RemainingMs;
                batch.RemainingMs = Math.Max(0L, batch.RemainingMs - deltaMs);
                if (batch.RemainingMs != prevRemaining)
                {
                    IsDirty = true;
                }

                if (batch.RemainingMs <= 0L)
                {
                    if (completed == null)
                    {
                        completed = new List<LaunderBatchRecord>();
                    }

                    completed.Add(batch);
                    _batches.RemoveAt(i);
                    IsDirty = true;
                }
            }

            return completed;
        }

        public int GetTotalPendingNetAmount()
        {
            long total = 0L;
            for (int i = 0; i < _batches.Count; i++)
            {
                total += Math.Max(0, _batches[i].NetAmount);
            }

            return (int)Math.Min(int.MaxValue, total);
        }
    }
}
