using System;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using GTA;

namespace EvoV.Survival
{
    /// <summary>
    /// Isolates Story Mode cash stats (SP0/SP1/SP2) from the active Sandbox profile wallet and synchronizes in-world cash pickups.
    /// </summary>
    public sealed class WalletIsolationService
    {
        private const string ComponentName = "WalletIsolation";

        private static readonly uint StatMichaelCash = StringHash.AtStringHash("SP0_TOTAL_CASH");
        private static readonly uint StatFranklinCash = StringHash.AtStringHash("SP1_TOTAL_CASH");
        private static readonly uint StatTrevorCash = StringHash.AtStringHash("SP2_TOTAL_CASH");

        private readonly StoryCashBackupStore _backupStore;
        private readonly EvoVLogger _logger;

        private StoryCashBackup _activeBackup;
        private int _lastSyncedStatCash;
        private bool _isIsolated;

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
        /// Backs up Story Mode cash stats and switches the engine wallet stats to the Sandbox profile's cash.
        /// </summary>
        public void EnterSandboxWallet(int initialProfileCash)
        {
            if (!_isIsolated)
            {
                StoryCashBackup backup = CaptureCurrentStoryCash();
                _activeBackup = backup;
                _backupStore.Save(backup);
                _isIsolated = true;
                _logger?.Info(ComponentName, $"Backed up Story Mode cash (M=${backup.MichaelCash}, F=${backup.FranklinCash}, T=${backup.TrevorCash}).");
            }

            PushProfileCash(initialProfileCash);
        }

        /// <summary>
        /// Pushes the active Sandbox profile's cash balance into the game's cash stats.
        /// </summary>
        public void PushProfileCash(int profileCash)
        {
            int safeCash = profileCash < 0 ? 0 : profileCash;
            SetAllStoryCashStats(safeCash);
            _lastSyncedStatCash = safeCash;
        }

        /// <summary>
        /// Polls the engine cash stats for pickups/spending deltas and merges them into the active Sandbox profile.
        /// </summary>
        public bool SyncObservedCashDelta(CharacterProfile profile)
        {
            if (!_isIsolated || profile == null)
            {
                return false;
            }

            int m = ReadStatOrFallback(StatMichaelCash, _lastSyncedStatCash);
            int f = ReadStatOrFallback(StatFranklinCash, _lastSyncedStatCash);
            int t = ReadStatOrFallback(StatTrevorCash, _lastSyncedStatCash);

            WalletDeltaResult result = WalletIsolationMath.ApplyObservedStatDelta(
                profile.Cash,
                _lastSyncedStatCash,
                m,
                f,
                t);

            if (!result.Changed)
            {
                return false;
            }

            profile.Cash = result.NewProfileCash;
            SetAllStoryCashStats(result.NewSyncedStatCash);
            _lastSyncedStatCash = result.NewSyncedStatCash;

            _logger?.Debug(ComponentName, $"Synced Sandbox wallet change -> ${profile.Cash}.");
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

            if (backup != null)
            {
                RestoreStats(backup);
                _logger?.Info(ComponentName, $"Restored Story Mode cash (M=${backup.MichaelCash}, F=${backup.FranklinCash}, T=${backup.TrevorCash}).");
            }

            _backupStore.Delete();
        }

        private static StoryCashBackup CaptureCurrentStoryCash()
        {
            return new StoryCashBackup
            {
                MichaelCash = ReadStatOrFallback(StatMichaelCash, 0),
                FranklinCash = ReadStatOrFallback(StatFranklinCash, 0),
                TrevorCash = ReadStatOrFallback(StatTrevorCash, 0),
                IsActive = true
            };
        }

        private static void RestoreStats(StoryCashBackup backup)
        {
            EvoVNatives.StatSetInt(StatMichaelCash, backup.MichaelCash, save: true);
            EvoVNatives.StatSetInt(StatFranklinCash, backup.FranklinCash, save: true);
            EvoVNatives.StatSetInt(StatTrevorCash, backup.TrevorCash, save: true);
        }

        private static void SetAllStoryCashStats(int cash)
        {
            EvoVNatives.StatSetInt(StatMichaelCash, cash, save: false);
            EvoVNatives.StatSetInt(StatFranklinCash, cash, save: false);
            EvoVNatives.StatSetInt(StatTrevorCash, cash, save: false);
        }

        private static int ReadStatOrFallback(uint statHash, int fallback)
        {
            return EvoVNatives.TryStatGetInt(statHash, out int value) ? value : fallback;
        }
    }
}
