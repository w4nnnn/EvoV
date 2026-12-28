using System;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.Persistence;

namespace EvoV.Survival
{
    /// <summary>
    /// Isolates Sandbox cash per profile across all SP/MP cash stats using calibrated per-slot baselines,
    /// save blocking, sanity guards against Story Mode leaks, and crash recovery.
    /// </summary>
    public sealed class WalletIsolationService
    {
        private const string ComponentName = "WalletIsolation";

        private static uint[] TrackedCashStats => WalletIsolationMath.TrackedCashStats;

        private readonly StoryCashBackupStore _backupStore;
        private readonly IStatStore _stats;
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
        private Func<int> _cashBridgeGet;
        private Func<int, string, bool> _cashBridgeApply;
        private Func<bool> _suppressProfileCashMirror;

        public WalletIsolationService(
            StoryCashBackupStore backupStore,
            EvoVLogger logger = null,
            EconomyService economy = null,
            IStatStore stats = null)
        {
            _backupStore = backupStore ?? throw new ArgumentNullException(nameof(backupStore));
            _logger = logger;
            _economy = economy ?? new EconomyService(logger);
            _stats = stats ?? (DefaultStatStore != null ? DefaultStatStore() : null)
                     ?? throw new InvalidOperationException(
                         "No IStatStore configured. Set WalletIsolationService.DefaultStatStore at startup.");
        }

        /// <summary>
        /// Stat store used when none is injected. The main project points this at the
        /// native-backed implementation at startup; tests inject a fake instead.
        /// </summary>
        public static Func<IStatStore> DefaultStatStore { get; set; } =
            () => throw new InvalidOperationException(
                "No IStatStore configured. Set WalletIsolationService.DefaultStatStore at startup.");

        public bool IsIsolated => _isIsolated;

        public EconomyService Economy => _economy;

        /// <summary>
        /// Binds an authoritative external cash ledger (e.g. inventory-backed cash-as-item) so all
        /// observed stat deltas and pickup credits mutate that single source of truth instead of
        /// mutating <see cref="CharacterProfile.Cash"/> independently.
        /// </summary>
        public void BindCashBridge(
            Func<int> getCash,
            Func<int, string, bool> applyDelta,
            Func<bool> suppressProfileCashMirror = null)
        {
            if (getCash == null && applyDelta == null)
            {
                _cashBridgeGet = null;
                _cashBridgeApply = null;
                _suppressProfileCashMirror = null;
                return;
            }

            if (getCash == null || applyDelta == null)
            {
                throw new ArgumentException("Both getCash and applyDelta must be provided when binding a cash bridge.");
            }

            _cashBridgeGet = getCash;
            _cashBridgeApply = applyDelta;
            _suppressProfileCashMirror = suppressProfileCashMirror;
        }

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
            _stats.SetBlockSaves(false);
            _backupStore.Delete();
            _logger?.Info(
                ComponentName,
                $"Recovered pending Story Mode cash backup after unclean exit (M=${pending.MichaelCash}, F=${pending.FranklinCash}, T=${pending.TrevorCash}).");
        }

        public void EnterSandboxWallet(int initialProfileCash, int storyModelHash = 0)
        {
            if (!_isIsolated)
            {
                StoryCashBackup existing = _backupStore.Load(out bool readFailed);
                if (readFailed)
                {
                    throw new System.IO.IOException("Existing Story Mode cash backup could not be read; refusing to overwrite it.");
                }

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

            _stats.SetBlockSaves(true);
            _stats.SetPedMoneyCollectionEnabled(true);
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
                if (_activeBackup != null && !IsSlotBackedUp(_activeBackup, i))
                {
                    // Never overwrite a Story/MP cash slot whose original value was not backed up.
                    _available[i] = false;
                    _baselines[i] = 0;
                    continue;
                }

                if (!_stats.TryGetInt(statHash, out _))
                {
                    _available[i] = false;
                    _baselines[i] = 0;
                    continue;
                }

                int intended = i == 0 ? safeCash : 0;
                _stats.SetInt(statHash, intended, save: false);

                if (!_stats.TryGetInt(statHash, out int readBack))
                {
                    // Re-calibrate baseline once reads recover instead of seeding a stale Story value.
                    _available[i] = false;
                    _baselines[i] = 0;
                    continue;
                }

                int observed = readBack;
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
                if (!_stats.TryGetInt(TrackedCashStats[i], out int val))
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

            int currentCash = _cashBridgeGet != null ? Math.Max(0, _cashBridgeGet()) : profile.Cash;

            MultiSlotDeltaResult result = WalletIsolationMath.EvaluateMultiSlotDeltas(
                currentCash,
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
                    PushProfileCash(currentCash);
                    return false;
                }

                string source = "pickup:" + WalletIsolationMath.FormatSlotNames(result.ChangedSlotMask);
                if (_cashBridgeApply != null)
                {
                    bool applied = _cashBridgeApply(result.AcceptedDelta, source);
                    int afterCash = Math.Max(0, _cashBridgeGet());
                    if (_suppressProfileCashMirror == null || !_suppressProfileCashMirror())
                    {
                        profile.Cash = afterCash;
                    }
                    PushProfileCash(afterCash);
                    if (!applied)
                    {
                        _logger?.Warn(
                            ComponentName,
                            $"Skipped Sandbox cash delta {(result.AcceptedDelta >= 0 ? "+" : string.Empty)}${result.AcceptedDelta} ({source}): inventory rejected mutation.");
                        return false;
                    }

                    if (result.AcceptedDelta > 0)
                    {
                        _lastStatCreditMs = nowMs;
                        _lastStatCreditAmount = result.AcceptedDelta;
                    }

                    _logger?.Info(
                        ComponentName,
                        $"Synced Sandbox cash {(result.AcceptedDelta >= 0 ? "+" : string.Empty)}${result.AcceptedDelta} ({source}) -> ${afterCash}.");
                    return true;
                }

                if (result.AcceptedDelta > 0)
                {
                    _lastStatCreditMs = nowMs;
                    _lastStatCreditAmount = result.AcceptedDelta;
                }

                _economy.ApplyGameplayDelta(profile, result.AcceptedDelta, source);
                PushProfileCash(profile.Cash);
                _logger?.Info(
                    ComponentName,
                    $"Synced Sandbox cash {(result.AcceptedDelta >= 0 ? "+" : string.Empty)}${result.AcceptedDelta} ({source}) -> ${profile.Cash}.");
                return true;
            }

            if (result.HadSuspiciousDelta)
            {
                PushProfileCash(currentCash);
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

            if (_cashBridgeApply != null)
            {
                bool applied = _cashBridgeApply(amount, source);
                int afterCash = Math.Max(0, _cashBridgeGet());
                if (_suppressProfileCashMirror == null || !_suppressProfileCashMirror())
                {
                    profile.Cash = afterCash;
                }
                PushProfileCash(afterCash);
                if (!applied)
                {
                    _logger?.Warn(ComponentName, $"Skipped NPC pickup +${amount} ({source}): inventory full.");
                    return false;
                }

                _lastDirectCreditMs = nowMs;
                _lastDirectCreditAmount = amount;
                _logger?.Info(ComponentName, $"Credited NPC pickup +${amount} ({source}) -> ${afterCash}.");
                return true;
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
            bool restored = false;
            if (_isIsolated && _activeBackup != null)
            {
                RestoreBackupToStats(_activeBackup);
                _stats.SetBlockSaves(false);
                restored = true;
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
            if (restored)
            {
                _backupStore.Delete();
            }
        }

        private static long GetUtcNowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private StoryCashBackup CaptureCurrentStoryCash(int activeSlotIndex)
        {
            bool hasM = _stats.TryGetInt(TrackedCashStats[0], out int m);
            bool hasF = _stats.TryGetInt(TrackedCashStats[1], out int f);
            bool hasT = _stats.TryGetInt(TrackedCashStats[2], out int t);
            bool hasMp0 = _stats.TryGetInt(TrackedCashStats[3], out int mp0);

            if (!hasM || !hasF || !hasT)
            {
                _logger?.Warn(
                    ComponentName,
                    $"Story cash stat read failed during backup (SP0={hasM}, SP1={hasF}, SP2={hasT}); unread slots will not be overwritten.");
            }

            return new StoryCashBackup
            {
                MichaelCash = hasM ? Math.Max(0, m) : 0,
                FranklinCash = hasF ? Math.Max(0, f) : 0,
                TrevorCash = hasT ? Math.Max(0, t) : 0,
                MichaelUnread = !hasM,
                FranklinUnread = !hasF,
                TrevorUnread = !hasT,
                Mp0Cash = hasMp0 ? Math.Max(0, mp0) : 0,
                HasMp0Cash = hasMp0,
                ActiveSlotIndex = activeSlotIndex,
                IsActive = true
            };
        }

        private static bool IsSlotBackedUp(StoryCashBackup backup, int slotIndex)
        {
            switch (slotIndex)
            {
                case 0: return !backup.MichaelUnread;
                case 1: return !backup.FranklinUnread;
                case 2: return !backup.TrevorUnread;
                case 3: return backup.HasMp0Cash;
                default: return false;
            }
        }

        private void RestoreBackupToStats(StoryCashBackup backup)
        {
            if (backup == null)
            {
                return;
            }

            if (!backup.MichaelUnread)
            {
                _stats.SetInt(TrackedCashStats[0], Math.Max(0, backup.MichaelCash), save: true);
            }

            if (!backup.FranklinUnread)
            {
                _stats.SetInt(TrackedCashStats[1], Math.Max(0, backup.FranklinCash), save: true);
            }

            if (!backup.TrevorUnread)
            {
                _stats.SetInt(TrackedCashStats[2], Math.Max(0, backup.TrevorCash), save: true);
            }

            if (backup.HasMp0Cash)
            {
                _stats.SetInt(TrackedCashStats[3], Math.Max(0, backup.Mp0Cash), save: true);
            }
        }
    }
}
