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
        public int ActiveSlotIndex { get; set; }

        [DataMember]
        public bool IsActive { get; set; }
    }

    /// <summary>
    /// Result of reconciling the active GTA V cash stat with the isolated Sandbox character wallet.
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
    /// Pure-C# delta calculation keeping Sandbox profile cash synchronized with the active Story Mode cash stat.
    /// </summary>
    public static class WalletIsolationMath
    {
        private const uint ModelHashMichael = 225514697u;
        private const uint ModelHashFranklin = 2602752943u;
        private const uint ModelHashTrevor = 2608926626u;

        public static int ResolveStorySlotIndex(int storyModelHash)
        {
            uint hash = unchecked((uint)storyModelHash);
            if (hash == ModelHashFranklin)
            {
                return 1;
            }

            if (hash == ModelHashTrevor)
            {
                return 2;
            }

            if (hash == ModelHashMichael)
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
            long delta = (long)observedStatCash - lastSyncedStatCash;
            if (delta == 0)
            {
                return new WalletDeltaResult(profileCash, lastSyncedStatCash, changed: false);
            }

            long updated = (long)profileCash + delta;
            int clamped = updated < 0L
                ? 0
                : (updated > int.MaxValue ? int.MaxValue : (int)updated);

            return new WalletDeltaResult(clamped, observedStatCash, changed: true);
        }
    }
}
