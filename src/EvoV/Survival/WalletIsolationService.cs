using System;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using GTA;

namespace EvoV.Survival
{
    /// <summary>
    /// Isolates the active Story Mode character cash stat from the Sandbox profile wallet and synchronizes in-world cash pickups.
    /// </summary>
    public sealed class WalletIsolationService
    {
        private const string ComponentName = "WalletIsolation";

        private static readonly uint[] StoryCashStats =
        {
            StringHash.AtStringHash("SP0_TOTAL_CASH"),
            StringHash.AtStringHash("SP1_TOTAL_CASH"),
            StringHash.AtStringHash("SP2_TOTAL_CASH")
        };

        private readonly StoryCashBackupStore _backupStore;
        private readonly EvoVLogger _logger;

        private StoryCashBackup _activeBackup;
        private int _activeSlotIndex;
        private int _lastSyncedStatCash;
        private bool _isIsolated;
        private bool _loggedStatWriteMismatch;

        public WalletIsolationService(StoryCashBackupStore backupStore, EvoVLogger logger = null)
        {
            _backupStore = backupStore ?? throw new ArgumentNullException(nameof(backupStore));
            _logger = logger;
        }

        public bool IsIsolated => _isIsolated;

        /// <summary>
        /// Restores Story Mode cash stats if a previous session crashed or closed uncleanly while isolated.
        /// </summary>
        public void RecoverPendingBackupIfPresent()
        {
            if (_isIsolated)
            {
                return;
            }

            StoryCashBackup pending = _backupStore.Load();
            if (pending == null || !pending.IsActive)
            {
                return;
            }

            RestoreStats(pending);
            _backupStore.Delete();
            _logger?.Warn(ComponentName, $"Recovered and restored Story Mode cash from unclean previous Sandbox session (M=${pending.MichaelCash}, F=${pending.FranklinCash}, T=${pending.TrevorCash}).");
        }

        /// <summary>
        /// Backs up Story Mode cash stats and isolates the active character cash stat for Sandbox play.
        /// </summary>
        public void EnterSandboxWallet(int initialProfileCash, int storyModelHash = 0)
        {
            if (!_isIsolated)
            {
                int slotIndex = WalletIsolationMath.ResolveStorySlotIndex(storyModelHash);
                StoryCashBackup backup = CaptureCurrentStoryCash(slotIndex);
                _activeBackup = backup;
                _activeSlotIndex = slotIndex;
                _loggedStatWriteMismatch = false;
                _backupStore.Save(backup);
                _isIsolated = true;
                _logger?.Info(ComponentName, $"Backed up Story Mode cash (Slot={slotIndex}, M=${backup.MichaelCash}, F=${backup.FranklinCash}, T=${backup.TrevorCash}).");
            }

            PushProfileCash(initialProfileCash);
        }

        /// <summary>
        /// Pushes the active Sandbox profile's cash balance into the active stat and calibrates from read-back.
        /// </summary>
        public void PushProfileCash(int profileCash)
        {
            if (!_isIsolated)
            {
                return;
            }

            int safeCash = profileCash < 0 ? 0 : profileCash;
            uint activeStat = StoryCashStats[_activeSlotIndex];
            bool writeOk = EvoVNatives.StatSetInt(activeStat, safeCash, save: true);
            int observed = ReadStatOrFallback(activeStat, safeCash);

            if ((!writeOk || observed != safeCash) && !_loggedStatWriteMismatch)
            {
                _loggedStatWriteMismatch = true;
                _logger?.Warn(ComponentName, $"StatSetInt calibration mismatch on slot {_activeSlotIndex}: wrote={safeCash}, ok={writeOk}, readBack={observed}.");
            }

            _lastSyncedStatCash = observed;
        }

        /// <summary>
        /// Polls the active engine cash stat for pickups/spending deltas and merges them into the active Sandbox profile.
        /// </summary>
        public bool SyncObservedCashDelta(CharacterProfile profile)
        {
            if (!_isIsolated || profile == null)
            {
                return false;
            }

            uint activeStat = StoryCashStats[_activeSlotIndex];
            if (!EvoVNatives.TryStatGetInt(activeStat, out int observed))
            {
                return false;
            }

            WalletDeltaResult result = WalletIsolationMath.ApplySingleSlotDelta(
                profile.Cash,
                _lastSyncedStatCash,
                observed);

            if (!result.Changed)
            {
                return false;
            }

            profile.Cash = result.NewProfileCash;
            PushProfileCash(profile.Cash);

            _logger?.Debug(ComponentName, $"Synced Sandbox wallet change -> ${profile.Cash} (stat={observed}).");
            return true;
        }

        /// <summary>
        /// Restores the original Story Mode cash stats when exiting Sandbox.
        /// </summary>
        public void ExitSandboxWallet()
        {
            StoryCashBackup backup = _activeBackup ?? _backupStore.Load();
            _activeBackup = null;
            _isIsolated = false;
            _lastSyncedStatCash = 0;
            _activeSlotIndex = 0;
            _loggedStatWriteMismatch = false;

            if (backup != null)
            {
                RestoreStats(backup);
                _logger?.Info(ComponentName, $"Restored Story Mode cash (M=${backup.MichaelCash}, F=${backup.FranklinCash}, T=${backup.TrevorCash}).");
            }

            _backupStore.Delete();
        }

        private static StoryCashBackup CaptureCurrentStoryCash(int activeSlotIndex)
        {
            return new StoryCashBackup
            {
                MichaelCash = ReadStatOrFallback(StoryCashStats[0], 0),
                FranklinCash = ReadStatOrFallback(StoryCashStats[1], 0),
                TrevorCash = ReadStatOrFallback(StoryCashStats[2], 0),
                ActiveSlotIndex = activeSlotIndex,
                IsActive = true
            };
        }

        private static void RestoreStats(StoryCashBackup backup)
        {
            EvoVNatives.StatSetInt(StoryCashStats[0], backup.MichaelCash, save: true);
            EvoVNatives.StatSetInt(StoryCashStats[1], backup.FranklinCash, save: true);
            EvoVNatives.StatSetInt(StoryCashStats[2], backup.TrevorCash, save: true);
        }

        private static int ReadStatOrFallback(uint statHash, int fallback)
        {
            return EvoVNatives.TryStatGetInt(statHash, out int value) ? value : fallback;
        }
    }
}
