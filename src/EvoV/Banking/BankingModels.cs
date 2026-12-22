using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.Serialization;

namespace EvoV.Banking
{
    public enum AtmOperationStatus
    {
        Success = 0,
        InvalidAmount = 1,
        InsufficientCash = 2,
        InsufficientBankBalance = 3,
        BankOverflow = 4,
        InventoryRejected = 5
    }

    public readonly struct AtmOperationResult
    {
        public AtmOperationResult(AtmOperationStatus status, int amount, int newCash, int newBank)
        {
            Status = status;
            Amount = amount;
            NewCash = newCash;
            NewBank = newBank;
        }

        public AtmOperationStatus Status { get; }

        public int Amount { get; }

        public int NewCash { get; }

        public int NewBank { get; }

        public bool Succeeded => Status == AtmOperationStatus.Success;
    }

    public enum LaunderSubmitStatus
    {
        Success = 0,
        InvalidSpot = 1,
        InvalidAmount = 2,
        BelowMinimumAmount = 3,
        InsufficientDirtyMoney = 4,
        MaxActiveBatchesReached = 5
    }

    public readonly struct LaunderSubmitResult
    {
        public LaunderSubmitResult(
            LaunderSubmitStatus status,
            int grossAmount,
            int feeAmount,
            int netAmount,
            long durationMs,
            LaunderBatchRecord batch)
        {
            Status = status;
            GrossAmount = grossAmount;
            FeeAmount = feeAmount;
            NetAmount = netAmount;
            DurationMs = durationMs;
            Batch = batch;
        }

        public LaunderSubmitStatus Status { get; }

        public int GrossAmount { get; }

        public int FeeAmount { get; }

        public int NetAmount { get; }

        public long DurationMs { get; }

        public LaunderBatchRecord Batch { get; }

        public bool Succeeded => Status == LaunderSubmitStatus.Success;
    }

    public sealed class LaunderSpotSpec
    {
        public LaunderSpotSpec(
            string id,
            string name,
            string subtitle,
            float x,
            float y,
            float z,
            float interactRadiusMeters,
            float feeRate,
            int minAmount,
            long durationMs)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
            X = x;
            Y = y;
            Z = z;
            InteractRadiusMeters = interactRadiusMeters;
            FeeRate = feeRate;
            MinAmount = minAmount;
            DurationMs = durationMs;
        }

        public string Id { get; }

        public string Name { get; }

        public string Subtitle { get; }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }

        public float InteractRadiusMeters { get; }

        public float FeeRate { get; }

        public int MinAmount { get; }

        public long DurationMs { get; }

        public int FeePercent => (int)Math.Round(FeeRate * 100f);
    }

    /// <summary>
    /// Curated money-laundering drop-off spots across Los Santos and Blaine County.
    /// Higher-risk / farther locations offer lower broker fees for larger batches.
    /// </summary>
    public static class LaunderSpotCatalog
    {
        public const string MirrorParkLaundromatId = "launder_mirror_park";
        public const string LaMesaWarehouseId = "launder_la_mesa";
        public const string PaletoBackroomId = "launder_paleto_bay";

        public static readonly IReadOnlyList<LaunderSpotSpec> All = Array.AsReadOnly(new[]
        {
            new LaunderSpotSpec(
                id: MirrorParkLaundromatId,
                name: "Mirror Park Laundromat",
                subtitle: "Gang belakang — potongan 20%, proses cepat (~4 menit)",
                x: 1138.79f,
                y: -322.22f,
                z: 67.15f,
                interactRadiusMeters: 2.2f,
                feeRate: 0.20f,
                minAmount: 500,
                durationMs: 4L * 60L * 1000L),
            new LaunderSpotSpec(
                id: LaMesaWarehouseId,
                name: "La Mesa Broker Warehouse",
                subtitle: "Gudang industri — potongan 15%, min $5,000 (~6 menit)",
                x: 714.40f,
                y: -967.25f,
                z: 30.40f,
                interactRadiusMeters: 2.4f,
                feeRate: 0.15f,
                minAmount: 5000,
                durationMs: 6L * 60L * 1000L),
            new LaunderSpotSpec(
                id: PaletoBackroomId,
                name: "Paleto Bay Backroom Laundry",
                subtitle: "Utara Blaine County — potongan 12%, min $10,000 (~8 menit)",
                x: -109.50f,
                y: 6469.90f,
                z: 31.63f,
                interactRadiusMeters: 2.4f,
                feeRate: 0.12f,
                minAmount: 10000,
                durationMs: 8L * 60L * 1000L)
        });

        public static LaunderSpotSpec FindById(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (int i = 0; i < All.Count; i++)
            {
                if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return All[i];
                }
            }

            return null;
        }

        public static LaunderSpotSpec FindNearestWithin(float x, float y, float z, float extraMarginMeters = 0f)
        {
            LaunderSpotSpec best = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < All.Count; i++)
            {
                LaunderSpotSpec spot = All[i];
                float dx = x - spot.X;
                float dy = y - spot.Y;
                float dz = z - spot.Z;
                if (Math.Abs(dz) > 3.5f)
                {
                    continue;
                }

                float radius = spot.InteractRadiusMeters + Math.Max(0f, extraMarginMeters);
                float distSq = dx * dx + dy * dy + dz * dz;
                if (distSq <= radius * radius && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = spot;
                }
            }

            return best;
        }
    }

    [DataContract]
    public sealed class LaunderBatchRecord
    {
        [DataMember]
        public string BatchId { get; set; } = string.Empty;

        [DataMember]
        public string SpotId { get; set; } = string.Empty;

        [DataMember]
        public string SpotName { get; set; } = string.Empty;

        [DataMember]
        public int GrossAmount { get; set; }

        [DataMember]
        public int FeeAmount { get; set; }

        [DataMember]
        public int NetAmount { get; set; }

        [DataMember]
        public long RemainingMs { get; set; }

        [DataMember]
        public long TotalDurationMs { get; set; }

        public LaunderBatchRecord Clone()
        {
            return new LaunderBatchRecord
            {
                BatchId = BatchId ?? string.Empty,
                SpotId = SpotId ?? string.Empty,
                SpotName = SpotName ?? string.Empty,
                GrossAmount = GrossAmount,
                FeeAmount = FeeAmount,
                NetAmount = NetAmount,
                RemainingMs = RemainingMs,
                TotalDurationMs = TotalDurationMs
            };
        }
    }

    [DataContract]
    public sealed class BankingProfileData
    {
        [DataMember]
        public int SchemaVersion { get; set; } = 1;

        [DataMember]
        public bool HasReceivedLaunderIntroSms { get; set; }

        [DataMember]
        public List<LaunderBatchRecord> ActiveBatches { get; set; } = new List<LaunderBatchRecord>();
    }

    public static class BankingLabels
    {
        public static string FormatRemainingTime(long remainingMs)
        {
            if (remainingMs <= 0L)
            {
                return "Selesai";
            }

            long totalSeconds = (remainingMs + 999L) / 1000L;
            long minutes = totalSeconds / 60L;
            long seconds = totalSeconds % 60L;

            if (minutes > 0L)
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}m {1:00}d", minutes, seconds);
            }

            return string.Format(CultureInfo.InvariantCulture, "{0}d", seconds);
        }

        public static string FormatCash(int amount)
        {
            return "$" + Math.Max(0, amount).ToString("N0", CultureInfo.InvariantCulture);
        }
    }
}
