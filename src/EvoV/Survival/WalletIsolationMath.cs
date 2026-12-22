using System;
using System.Collections.Generic;

namespace EvoV.Survival
{
    /// <summary>
    /// Snapshot of Story Mode character cash stats persisted while Sandbox isolation is active.
    /// </summary>
    public sealed class StoryCashBackup
    {
        public int MichaelCash { get; set; }

        public int FranklinCash { get; set; }

        public int TrevorCash { get; set; }

        public bool MichaelUnread { get; set; }

        public bool FranklinUnread { get; set; }

        public bool TrevorUnread { get; set; }

        public int Mp0Cash { get; set; }

        public bool HasMp0Cash { get; set; }

        public int ActiveSlotIndex { get; set; }

        public bool IsActive { get; set; }
    }

    public readonly struct WalletDeltaResult
    {
        public WalletDeltaResult(bool changed, int newProfileCash, int newSyncedStatCash)
        {
            Changed = changed;
            NewProfileCash = newProfileCash;
            NewSyncedStatCash = newSyncedStatCash;
        }

        public bool Changed { get; }

        public int NewProfileCash { get; }

        public int NewSyncedStatCash { get; }
    }

    public readonly struct MultiSlotDeltaResult
    {
        public MultiSlotDeltaResult(
            bool changed,
            int acceptedDelta,
            int newProfileCash,
            int changedSlotMask,
            bool hadSuspiciousDelta,
            int suspiciousSlotIndex,
            int suspiciousDelta)
        {
            Changed = changed;
            AcceptedDelta = acceptedDelta;
            NewProfileCash = newProfileCash;
            ChangedSlotMask = changedSlotMask;
            HadSuspiciousDelta = hadSuspiciousDelta;
            SuspiciousSlotIndex = suspiciousSlotIndex;
            SuspiciousDelta = suspiciousDelta;
        }

        public bool Changed { get; }

        public int AcceptedDelta { get; }

        public int NewProfileCash { get; }

        public int ChangedSlotMask { get; }

        public bool HadSuspiciousDelta { get; }

        public int SuspiciousSlotIndex { get; }

        public int SuspiciousDelta { get; }
    }

    /// <summary>
    /// Pure-C# delta calculation and sanity guard separating Story Mode wallets from Sandbox cash.
    /// </summary>
    public static class WalletIsolationMath
    {
        private const uint MichaelModelHash = 225514697u;   // player_zero
        private const uint FranklinModelHash = 2602752943u; // player_one
        private const uint TrevorModelHash = 2608926626u;   // player_two

        public const int TrackedSlotCount = 4; // SP0, SP1, SP2, MP0
        public const int DefaultMaxSafePollDelta = 5000;
        public const int MinimumBackupMatchThreshold = 100;

        /// <summary>Tracked cash stat hashes in slot order; mirrors WalletIsolationService.TrackedCashStats.</summary>
        public static readonly uint[] TrackedCashStats =
        {
            GTA.StringHash.AtStringHash("SP0_TOTAL_CASH"),
            GTA.StringHash.AtStringHash("SP1_TOTAL_CASH"),
            GTA.StringHash.AtStringHash("SP2_TOTAL_CASH"),
            GTA.StringHash.AtStringHash("MP0_WALLET_BALANCE")
        };

        private static readonly string[] SlotLabels = { "SP0", "SP1", "SP2", "MP0" };

        public static int ResolveStorySlotIndex(int storyModelHash)
        {
            uint hash = unchecked((uint)storyModelHash);
            if (hash == FranklinModelHash)
            {
                return 1;
            }

            if (hash == TrevorModelHash)
            {
                return 2;
            }

            if (hash == MichaelModelHash)
            {
                return 0;
            }

            return 0;
        }

        public static WalletDeltaResult ApplySingleSlotDelta(
            int profileCash,
            int lastSyncedStatCash,
            int observedStatCash)
        {
            int safeProfileCash = profileCash < 0 ? 0 : profileCash;
            int delta = observedStatCash - lastSyncedStatCash;
            if (delta == 0)
            {
                return new WalletDeltaResult(false, safeProfileCash, observedStatCash);
            }

            long computed = (long)safeProfileCash + delta;
            int nextProfileCash = computed <= 0 ? 0 : (computed >= int.MaxValue ? int.MaxValue : (int)computed);
            return new WalletDeltaResult(true, nextProfileCash, observedStatCash);
        }

        public static MultiSlotDeltaResult EvaluateMultiSlotDeltas(
            int profileCash,
            int[] baselines,
            int[] observed,
            bool[] available,
            StoryCashBackup backup,
            int maxSafePollDelta = DefaultMaxSafePollDelta)
        {
            int safeProfileCash = profileCash < 0 ? 0 : profileCash;
            if (baselines == null || observed == null || available == null)
            {
                return new MultiSlotDeltaResult(false, 0, safeProfileCash, 0, false, -1, 0);
            }

            int count = Math.Min(TrackedSlotCount, Math.Min(baselines.Length, Math.Min(observed.Length, available.Length)));
            long acceptedDeltaSum = 0;
            int changedSlotMask = 0;
            bool hadSuspiciousDelta = false;
            int suspiciousSlotIndex = -1;
            int suspiciousDelta = 0;

            for (int i = 0; i < count; i++)
            {
                if (!available[i])
                {
                    continue;
                }

                int rawDelta = observed[i] - baselines[i];
                if (rawDelta == 0)
                {
                    continue;
                }

                if (IsSuspiciousSlotDelta(i, rawDelta, observed[i], backup, maxSafePollDelta))
                {
                    if (!hadSuspiciousDelta)
                    {
                        hadSuspiciousDelta = true;
                        suspiciousSlotIndex = i;
                        suspiciousDelta = rawDelta;
                    }

                    continue;
                }

                acceptedDeltaSum += rawDelta;
                changedSlotMask |= (1 << i);
            }

            if (acceptedDeltaSum == 0)
            {
                return new MultiSlotDeltaResult(
                    changed: false,
                    acceptedDelta: 0,
                    newProfileCash: safeProfileCash,
                    changedSlotMask: 0,
                    hadSuspiciousDelta: hadSuspiciousDelta,
                    suspiciousSlotIndex: suspiciousSlotIndex,
                    suspiciousDelta: suspiciousDelta);
            }

            long computedCash = (long)safeProfileCash + acceptedDeltaSum;
            int nextProfileCash = computedCash <= 0 ? 0 : (computedCash >= int.MaxValue ? int.MaxValue : (int)computedCash);
            int clampedDelta = acceptedDeltaSum > int.MaxValue
                ? int.MaxValue
                : (acceptedDeltaSum < int.MinValue ? int.MinValue : (int)acceptedDeltaSum);

            return new MultiSlotDeltaResult(
                changed: true,
                acceptedDelta: clampedDelta,
                newProfileCash: nextProfileCash,
                changedSlotMask: changedSlotMask,
                hadSuspiciousDelta: hadSuspiciousDelta,
                suspiciousSlotIndex: suspiciousSlotIndex,
                suspiciousDelta: suspiciousDelta);
        }

        public static bool IsSuspiciousSlotDelta(
            int slotIndex,
            int rawDelta,
            int observedValue,
            StoryCashBackup backup,
            int maxSafePollDelta = DefaultMaxSafePollDelta)
        {
            if (maxSafePollDelta > 0 && (rawDelta > maxSafePollDelta || rawDelta < -maxSafePollDelta))
            {
                return true;
            }

            if (rawDelta <= 0 || backup == null)
            {
                return false;
            }

            int backupSlotCash = GetBackupCashForSlot(backup, slotIndex);
            if (backupSlotCash >= MinimumBackupMatchThreshold &&
                observedValue == backupSlotCash &&
                rawDelta == backupSlotCash)
            {
                return true;
            }

            if (rawDelta >= MinimumBackupMatchThreshold)
            {
                long combined = Math.Max(0L, backup.MichaelCash) +
                                Math.Max(0L, backup.FranklinCash) +
                                Math.Max(0L, backup.TrevorCash);
                if (rawDelta == combined)
                {
                    return true;
                }

                if ((backup.MichaelCash >= MinimumBackupMatchThreshold && rawDelta == backup.MichaelCash) ||
                    (backup.FranklinCash >= MinimumBackupMatchThreshold && rawDelta == backup.FranklinCash) ||
                    (backup.TrevorCash >= MinimumBackupMatchThreshold && rawDelta == backup.TrevorCash))
                {
                    return true;
                }
            }

            return false;
        }

        public static string GetSlotLabel(int slotIndex)
        {
            if (slotIndex >= 0 && slotIndex < SlotLabels.Length)
            {
                return SlotLabels[slotIndex];
            }

            return "SLOT" + slotIndex;
        }

        public static string FormatSlotNames(int slotMask)
        {
            if (slotMask == 0)
            {
                return "none";
            }

            var labels = new List<string>(TrackedSlotCount);
            for (int i = 0; i < TrackedSlotCount; i++)
            {
                if ((slotMask & (1 << i)) != 0)
                {
                    labels.Add(SlotLabels[i]);
                }
            }

            return string.Join(",", labels);
        }

        private static int GetBackupCashForSlot(StoryCashBackup backup, int slotIndex)
        {
            switch (slotIndex)
            {
                case 0:
                    return backup.MichaelCash;
                case 1:
                    return backup.FranklinCash;
                case 2:
                    return backup.TrevorCash;
                default:
                    return 0;
            }
        }
    }
}
