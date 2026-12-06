using System;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using GTA;

namespace EvoV.Survival
{
    /// <summary>
    /// Isolates Sandbox cash per profile across all SP/MP cash stats using calibrated per-slot baselines,
    /// save blocking, sanity guards against Story Mode leaks, and crash recovery.
    /// </summary>
    public sealed class WalletIsolationService
    {
        private const string ComponentName = "WalletIsolation";

        private static readonly uint[] TrackedCashStats =
        {
            StringHash.AtStringHash("SP0_TOTAL_CASH"),
            StringHash.AtStringHash("SP1_TOTAL_CASH"),
            StringHash.AtStringHash("SP2_TOTAL_CASH"),
            StringHash.AtStringHash("MP0_WALLET_BALANCE")
        };

        private readonly StoryCashBackupStore _backupStore;
        private readonly EconomyService _economy;
        private readonly EvoVLogger _logger;
        private readonly int[] _baselines = new int[WalletIsolationMath.TrackedSlotCount];
        private readonly bool[] _available = new bool[WalletIsolationMath.TrackedSlotCount];
        private readonly bool[] _loggedMismatchSlots = new bool[WalletIsolationMath.TrackedSlotCount];

        private bool _isIsolated;
        private StoryCashBackup _activeBackup;
        private bool _loggedSuspiciousAlert;
        private long _lastStatCreditMs;
        private int _lastStatCreditAmount;
        private long _lastDirectCreditMs;
        private int _lastDirectCreditAmount;

        public WalletIsolationService(
            StoryCashBackupStore backupStore,
            EvoVLogger logger = null,
            EconomyService economy = null)
        {
            _backupStore = backupStore ?? throw new ArgumentNullException(nameof(backupStore));
            _logger = logger;
            _economy = economy ?? new EconomyService(logger);
        }

        public bool IsIsolated => _isIsolated;

        public EconomyService Economy => _economy;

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

            RestoreBackupToStats(pending);
            EvoVNatives.StatSetBlockSaves(false);
            _backupStore.Delete();
            _logger?.Info(
                ComponentName,
                $"Recovered pending Story Mode cash backup after unclean exit (M=${pending.MichaelCash}, F=${pending.FranklinCash}, T=${pending.TrevorCash}).");
        }

        public void EnterSandboxWallet(int initialProfileCash, int storyModelHash = 0)
        {
            if (!_isIsolated)
            {
                StoryCashBackup existing = _backupStore.Load();
                if (existing != null && existing.IsActive)
                {
                    _activeBackup = existing;
                    _logger?.Info(
                        ComponentName,
                        $"Reusing existing Story Mode cash backup (M=${existing.MichaelCash}, F=${existing.FranklinCash}, T=${existing.TrevorCash}).");
                }
                else
                {
                    int slotIndex = WalletIsolationMath.ResolveStorySlotIndex(storyModelHash);
                    _activeBackup = CaptureCurrentStoryCash(slotIndex);
                    _backupStore.Save(_activeBackup);
                    _logger?.Info(
                        ComponentName,
                        $"Backed up Story Mode cash (Slot={slotIndex}, M=${_activeBackup.MichaelCash}, F=${_activeBackup.FranklinCash}, T=${_activeBackup.TrevorCash}).");
                }

                Array.Clear(_loggedMismatchSlots, 0, _loggedMismatchSlots.Length);
                _loggedSuspiciousAlert = false;
                _lastStatCreditMs = 0;
                _lastStatCreditAmount = 0;
                _lastDirectCreditMs = 0;
                _lastDirectCreditAmount = 0;
                _isIsolated = true;
            }

            EvoVNatives.StatSetBlockSaves(true);
            EvoVNatives.SetPlayerCanCollectDroppedMoney(Game.Player.Handle, true);
            EvoVNatives.SetAmbientPedsDropMoney(true);
            PushProfileCash(initialProfileCash);
        }

        public void PushProfileCash(int profileCash)
        {
            if (!_isIsolated)
            {
                return;
            }

            int safeCash = profileCash < 0 ? 0 : profileCash;

            // Mirror Sandbox cash into SP0 (the fallback SP stat GTA V targets for freemode peds)
            // and clear other tracked slots so Pause Menu never mixes Story Mode cash.
            for (int i = 0; i < WalletIsolationMath.TrackedSlotCount; i++)
            {
                uint statHash = TrackedCashStats[i];
                if (!EvoVNatives.TryStatGetInt(statHash, out int before))
                {
                    _available[i] = false;
                    _baselines[i] = 0;
                    continue;
                }

                int intended = i == 0 ? safeCash : 0;
                EvoVNatives.StatSetInt(statHash, intended, save: false);

                int observed = EvoVNatives.TryStatGetInt(statHash, out int readBack) ? readBack : before;
                _available[i] = true;
                _baselines[i] = observed;

                if (observed != intended && !_loggedMismatchSlots[i])
                {
                    _loggedMismatchSlots[i] = true;
                    _logger?.Debug(
                        ComponentName,
                        $"Slot {WalletIsolationMath.GetSlotLabel(i)} calibrated to observed={observed} (intended={intended}).");
                }
            }
        }

        public bool SyncObservedCashDelta(CharacterProfile profile)
        {
            if (!_isIsolated || profile == null)
            {
                return false;
            }

            var observed = new int[WalletIsolationMath.TrackedSlotCount];
            var readable = new bool[WalletIsolationMath.TrackedSlotCount];

            for (int i = 0; i < WalletIsolationMath.TrackedSlotCount; i++)
            {
                if (!EvoVNatives.TryStatGetInt(TrackedCashStats[i], out int val))
                {
                    readable[i] = false;
                    continue;
                }

                readable[i] = true;
                observed[i] = val;

                if (!_available[i])
                {
                    // First time this slot became readable; calibrate baseline before diffing.
                    _available[i] = true;
                    _baselines[i] = val;
                }
            }

            MultiSlotDeltaResult result = WalletIsolationMath.EvaluateMultiSlotDeltas(
                profile.Cash,
                _baselines,
                observed,
                readable,
                _activeBackup);

            if (result.HadSuspiciousDelta && !_loggedSuspiciousAlert)
            {
                _loggedSuspiciousAlert = true;
                string slotLabel = WalletIsolationMath.GetSlotLabel(result.SuspiciousSlotIndex);
                _logger?.Warn(
                    ComponentName,
                    $"Blocked suspicious Story cash delta {(result.SuspiciousDelta >= 0 ? "+" : string.Empty)}{result.SuspiciousDelta} on {slotLabel}. Re-calibrating Sandbox stats.");
            }

            if (result.Changed)
            {
                long nowMs = GetUtcNowMs();
                if (result.AcceptedDelta > 0 &&
                    _lastDirectCreditAmount == result.AcceptedDelta &&
                    (nowMs - _lastDirectCreditMs) <= 1200)
                {
                    _lastDirectCreditAmount = 0;
                    PushProfileCash(profile.Cash);
                    return false;
                }

                if (result.AcceptedDelta > 0)
                {
                    _lastStatCreditMs = nowMs;
                    _lastStatCreditAmount = result.AcceptedDelta;
                }

                string source = "pickup:" + WalletIsolationMath.FormatSlotNames(result.ChangedSlotMask);
                _economy.ApplyGameplayDelta(profile, result.AcceptedDelta, source);
                PushProfileCash(profile.Cash);
                _logger?.Info(
                    ComponentName,
                    $"Synced Sandbox cash {(result.AcceptedDelta >= 0 ? "+" : string.Empty)}${result.AcceptedDelta} ({source}) -> ${profile.Cash}.");
                return true;
            }

            if (result.HadSuspiciousDelta)
            {
                PushProfileCash(profile.Cash);
            }

            return false;
        }

        public bool CreditPickupCash(CharacterProfile profile, int amount, string source = "npc-pickup")
        {
            if (!_isIsolated || profile == null || amount <= 0)
            {
                return false;
            }

            long nowMs = GetUtcNowMs();
            if (_lastStatCreditAmount == amount && (nowMs - _lastStatCreditMs) <= 1200)
            {
                _lastStatCreditAmount = 0;
                return false;
            }

            _economy.AddCash(profile, amount, source);
            PushProfileCash(profile.Cash);
            _lastDirectCreditMs = nowMs;
            _lastDirectCreditAmount = amount;
            _logger?.Info(ComponentName, $"Credited NPC pickup +${amount} ({source}) -> ${profile.Cash}.");
            return true;
        }

        public void ExitSandboxWallet()
        {
            if (_isIsolated && _activeBackup != null)
            {
                RestoreBackupToStats(_activeBackup);
                EvoVNatives.StatSetBlockSaves(false);
                _logger?.Info(
                    ComponentName,
                    $"Restored Story Mode cash (M=${_activeBackup.MichaelCash}, F=${_activeBackup.FranklinCash}, T=${_activeBackup.TrevorCash}).");
            }

            _isIsolated = false;
            _activeBackup = null;
            Array.Clear(_baselines, 0, _baselines.Length);
            Array.Clear(_available, 0, _available.Length);
            Array.Clear(_loggedMismatchSlots, 0, _loggedMismatchSlots.Length);
            _loggedSuspiciousAlert = false;
            _lastStatCreditMs = 0;
            _lastStatCreditAmount = 0;
            _lastDirectCreditMs = 0;
            _lastDirectCreditAmount = 0;
            _backupStore.Delete();
        }

        private static long GetUtcNowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private static StoryCashBackup CaptureCurrentStoryCash(int activeSlotIndex)
        {
            return new StoryCashBackup
            {
                MichaelCash = EvoVNatives.TryStatGetInt(TrackedCashStats[0], out int m) ? Math.Max(0, m) : 0,
                FranklinCash = EvoVNatives.TryStatGetInt(TrackedCashStats[1], out int f) ? Math.Max(0, f) : 0,
                TrevorCash = EvoVNatives.TryStatGetInt(TrackedCashStats[2], out int t) ? Math.Max(0, t) : 0,
                ActiveSlotIndex = activeSlotIndex,
                IsActive = true
            };
        }

        private static void RestoreBackupToStats(StoryCashBackup backup)
        {
            if (backup == null)
            {
                return;
            }

            EvoVNatives.StatSetInt(TrackedCashStats[0], Math.Max(0, backup.MichaelCash), save: true);
            EvoVNatives.StatSetInt(TrackedCashStats[1], Math.Max(0, backup.FranklinCash), save: true);
            EvoVNatives.StatSetInt(TrackedCashStats[2], Math.Max(0, backup.TrevorCash), save: true);
        }
    }
}
