using System;
using System.Runtime.Serialization;

namespace EvoV.Survival
{
    /// <summary>
    /// Snapshot of Story Mode character cash stats backed up during Sandbox isolation.
    /// </summary>
    [DataContract]
    public sealed class StoryCashBackup
    {
        [DataMember]
        public int MichaelCash { get; set; }

        [DataMember]
        public int FranklinCash { get; set; }

        [DataMember]
        public int TrevorCash { get; set; }

        [DataMember]
        public bool IsActive { get; set; }
    }

    /// <summary>
    /// Result of reconciling observed GTA V cash stats with the isolated Sandbox character wallet.
    /// </summary>
    public readonly struct WalletDeltaResult
    {
        public WalletDeltaResult(int newProfileCash, int newSyncedStatCash, bool changed)
        {
            NewProfileCash = newProfileCash;
            NewSyncedStatCash = newSyncedStatCash;
            Changed = changed;
        }

        public int NewProfileCash { get; }

        public int NewSyncedStatCash { get; }

        public bool Changed { get; }
    }

    /// <summary>
    /// Pure-C# delta calculation keeping Sandbox profile cash synchronized with GTA V cash pickup stats.
    /// </summary>
    public static class WalletIsolationMath
    {
        public static WalletDeltaResult ApplyObservedStatDelta(
            int profileCash,
            int lastSyncedStatCash,
            int observedMichaelCash,
            int observedFranklinCash,
            int observedTrevorCash)
        {
            long delta = ((long)observedMichaelCash - lastSyncedStatCash)
                + ((long)observedFranklinCash - lastSyncedStatCash)
                + ((long)observedTrevorCash - lastSyncedStatCash);

            if (delta == 0)
            {
                return new WalletDeltaResult(profileCash, lastSyncedStatCash, changed: false);
            }

            long updated = (long)profileCash + delta;
            int clamped = updated < 0L
                ? 0
                : (updated > int.MaxValue ? int.MaxValue : (int)updated);

            return new WalletDeltaResult(clamped, clamped, changed: true);
        }
    }
}
