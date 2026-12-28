using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Persistence;
using EvoV.Phone;
using EvoV.Survival;
using GTA;
using GTA.UI;
using EvoV.UI;

namespace EvoV.Interiors
{
    /// <summary>
    /// Runtime coordinator for property ownership, active-play rentals, Viewing ("Cek Tempat") mode,
    /// SMS reminders via <see cref="PhoneService"/>, and Option C expiry eviction + stash confiscation.
    /// </summary>
    public sealed class PropertyModule : IEvoVModule, IDisposable
    {
        private const string ComponentName = "Property";
        private const long MaxTickDeltaMs = 5000L;

        private readonly PropertyStore _store;
        private readonly SurvivalStateService _survivalState;
        private readonly InventoryService _inventoryService;
        private readonly InteriorModule _interiorModule;
        private readonly StashModule _stashModule;
        private readonly Func<PhoneService> _phoneServiceProvider;
        private readonly EvoVLogger _logger;
        private readonly PropertyService _service = new PropertyService();
        private readonly List<PropertyTickEvent> _pendingEvents = new List<PropertyTickEvent>(8);

        private string _loadedProfileId;
        private long _lastTickMs;
        private long _lastSaveMs;

        public PropertyModule(
            PropertyStore store,
            SurvivalStateService survivalState,
            InventoryService inventoryService,
            InteriorModule interiorModule,
            StashModule stashModule,
            Func<PhoneService> phoneServiceProvider,
            EvoVLogger logger = null)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _interiorModule = interiorModule ?? throw new ArgumentNullException(nameof(interiorModule));
            _stashModule = stashModule ?? throw new ArgumentNullException(nameof(stashModule));
            _phoneServiceProvider = phoneServiceProvider;
            _logger = logger;
        }

        public string Name => ComponentName;

        public int IntervalMs => 1000;

        public PropertyService Service => _service;

        public void DeleteProfile(string profileId)
        {
            _store.Delete(profileId);
        }

        public void OnSandboxEnter()
        {
            _lastTickMs = 0;
            _lastSaveMs = 0;
            _loadedProfileId = _survivalState.ActiveProfile?.Id;
            if (!string.IsNullOrWhiteSpace(_loadedProfileId))
            {
                ProfilePropertiesData loaded = _store.Load(_loadedProfileId);
                _service.Load(loaded);
            }
            else
            {
                _service.Reset();
            }

            _interiorModule.RefreshBlips();
            _logger?.Info(
                ComponentName,
                $"PropertyModule loaded for '{_loadedProfileId ?? "none"}' (Owned={_service.GetOwnedCount()}, Rented={_service.GetRentedCount()}).");
        }

        public void OnSandboxExit()
        {
            SaveNow(force: true);
            _service.Reset();
            _loadedProfileId = null;
            _lastTickMs = 0;
        }

        public void Dispose()
        {
            SaveNow(force: true);
        }

        public void Update(long nowMs)
        {
            if (string.IsNullOrWhiteSpace(_loadedProfileId))
            {
                return;
            }

            if (Game.IsPaused)
            {
                _lastTickMs = nowMs;
                return;
            }

            if (_lastTickMs <= 0)
            {
                _lastTickMs = nowMs;
                return;
            }

            long deltaMs = nowMs - _lastTickMs;
            _lastTickMs = nowMs;

            if (deltaMs <= 0)
            {
                return;
            }

            if (deltaMs > MaxTickDeltaMs)
            {
                deltaMs = MaxTickDeltaMs;
            }

            _pendingEvents.Clear();
            _service.AdvanceActivePlayTime(deltaMs, InteriorCatalog.All, _pendingEvents);

            if (_pendingEvents.Count > 0)
            {
                ProcessTickEvents(_pendingEvents, nowMs);
                SaveNow(force: true);
            }
            else if (_service.IsDirty && nowMs - _lastSaveMs >= 15000L)
            {
                SaveNow(force: false);
                _lastSaveMs = nowMs;
            }
        }

        public PropertyAccessStatus GetAccessStatus(string interiorId)
        {
            return _service.GetAccessStatus(interiorId);
        }

        public bool TryStartViewingOrWaypoint(string interiorId, out string feedback)
        {
            InteriorSpec spec = InteriorCatalog.FindById(interiorId);
            if (spec == null || !spec.IsManagedProperty)
            {
                feedback = "Properti tidak ditemukan.";
                return false;
            }

            PropertyAccessStatus status = _service.GetAccessStatus(spec.Id);
            if (status == PropertyAccessStatus.Owned || status == PropertyAccessStatus.Rented)
            {
                EvoVNatives.SetNewWaypoint(spec.ExteriorEntryPosition.X, spec.ExteriorEntryPosition.Y);
                feedback = $"GPS ditandai ke {spec.Name}.";
                EvoVToast.Post($"~g~Dynasty 8: {feedback}", false);
                return true;
            }

            if (!_service.StartViewing(spec, out feedback))
            {
                EvoVToast.Post($"~r~Dynasty 8: {feedback}", false);
                return false;
            }

            _interiorModule.RefreshBlips();
            EvoVNatives.SetNewWaypoint(spec.ExteriorEntryPosition.X, spec.ExteriorEntryPosition.Y);
            EvoVToast.Post($"~y~Dynasty 8: {feedback}", false);
            return true;
        }

        public bool TryRentOrExtend(string interiorId, out string feedback)
        {
            InteriorSpec spec = InteriorCatalog.FindById(interiorId);
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (spec == null || profile == null)
            {
                feedback = "Gagal memproses sewa properti.";
                return false;
            }

            int cash = Math.Max(0, _inventoryService.GetCashTotal());
            int bank = Math.Max(0, profile.BankBalance);
            ProfilePropertiesData snapshot = _service.ExportSaveData();
            string prevViewing = _service.ActiveViewingInteriorId;
            bool prevDirty = _service.IsDirty;

            if (!_service.TryRentOrExtend(spec, cash, bank, out int cashDeducted, out int bankDeducted, out feedback))
            {
                EvoVToast.Post($"~r~Dynasty 8: {feedback}", false);
                return false;
            }

            if (!TryApplyPaymentDeduction(profile, spec.Name, "Sewa", cashDeducted, bankDeducted))
            {
                _service.RestoreSnapshot(snapshot, prevViewing, prevDirty);
                feedback = "Gagal memotong dana tunai dari tas.";
                EvoVToast.Post($"~r~Dynasty 8: {feedback}", false);
                return false;
            }

            SaveNow(force: true);
            _interiorModule.RefreshBlips();
            EvoVToast.Post($"~g~Dynasty 8: {feedback}", false);
            return true;
        }

        public bool TryBuy(string interiorId, out string feedback)
        {
            InteriorSpec spec = InteriorCatalog.FindById(interiorId);
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (spec == null || profile == null)
            {
                feedback = "Gagal memproses pembelian properti.";
                return false;
            }

            int cash = Math.Max(0, _inventoryService.GetCashTotal());
            int bank = Math.Max(0, profile.BankBalance);
            ProfilePropertiesData snapshot = _service.ExportSaveData();
            string prevViewing = _service.ActiveViewingInteriorId;
            bool prevDirty = _service.IsDirty;

            if (!_service.TryBuy(spec, cash, bank, out int cashDeducted, out int bankDeducted, out feedback))
            {
                EvoVToast.Post($"~r~Dynasty 8: {feedback}", false);
                return false;
            }

            if (!TryApplyPaymentDeduction(profile, spec.Name, "Beli", cashDeducted, bankDeducted))
            {
                _service.RestoreSnapshot(snapshot, prevViewing, prevDirty);
                feedback = "Gagal memotong dana tunai dari tas.";
                EvoVToast.Post($"~r~Dynasty 8: {feedback}", false);
                return false;
            }

            SaveNow(force: true);
            _interiorModule.RefreshBlips();
            EvoVToast.Post($"~g~Dynasty 8: {feedback}", false);
            return true;
        }

        public void HandleInteriorExited(string interiorId)
        {
            if (_service.CancelViewing(interiorId))
            {
                _interiorModule.RefreshBlips();
                EvoVToast.Post("~y~Dynasty 8: Mode survei selesai. Pintu dikunci kembali.", false);
            }
        }

        private bool TryApplyPaymentDeduction(CharacterProfile profile, string propertyName, string actionLabel, int cashDeducted, int bankDeducted)
        {
            if (cashDeducted > 0 && !_inventoryService.ApplyCashDelta(-cashDeducted, "property-" + actionLabel.ToLowerInvariant()))
            {
                return false;
            }

            PhoneService phone = _phoneServiceProvider?.Invoke();

            if (bankDeducted > 0)
            {
                if (!_survivalState.TryApplyBankDelta(
                        -bankDeducted,
                        "property-transaction",
                        (title, d) => phone?.RecordTransaction(title, d, isBankAccount: true),
                        $"{actionLabel} {propertyName}"))
                {
                    if (cashDeducted > 0)
                    {
                        _inventoryService.ApplyCashDelta(cashDeducted, "property-rollback");
                    }

                    return false;
                }
            }

            if (cashDeducted > 0)
            {
                phone?.RecordTransaction($"{actionLabel} {propertyName}", -cashDeducted, isBankAccount: false);
                if (bankDeducted <= 0)
                {
                    _survivalState.ForceAutoSave("property-transaction");
                }
            }

            return true;
        }

        private void ProcessTickEvents(List<PropertyTickEvent> events, long nowMs)
        {
            PhoneService phone = _phoneServiceProvider?.Invoke();

            for (int i = 0; i < events.Count; i++)
            {
                PropertyTickEvent ev = events[i];
                switch (ev.Kind)
                {
                    case PropertyEventKind.Reminder25:
                        string rem25 = PropertyLabels.FormatRemainingTime(ev.RemainingMs);
                        phone?.PushMessage(
                            "Dynasty 8",
                            $"Pengingat: Masa sewa {ev.PropertyName} tersisa {rem25}. Perpanjang lewat aplikasi Dynasty 8 atau kosongkan stash sebelum disita.",
                            hasWaypoint: true,
                            waypointX: ev.ExteriorX,
                            waypointY: ev.ExteriorY,
                            waypointLabel: ev.PropertyName);
                        break;

                    case PropertyEventKind.Reminder10:
                        string rem10 = PropertyLabels.FormatRemainingTime(ev.RemainingMs);
                        phone?.PushMessage(
                            "Dynasty 8",
                            $"PERINGATAN AKHIR: Sewa {ev.PropertyName} hampir habis ({rem10})! Jika habis, akses pintu dicabut & seluruh isi stash disita.",
                            hasWaypoint: true,
                            waypointX: ev.ExteriorX,
                            waypointY: ev.ExteriorY,
                            waypointLabel: ev.PropertyName);
                        break;

                    case PropertyEventKind.ExpiredConfiscated:
                        _stashModule.ConfiscateStash(ev.InteriorId);
                        _interiorModule.ForceExitIfInside(ev.InteriorId, nowMs);
                        _interiorModule.RefreshBlips();
                        phone?.PushMessage(
                            "Dynasty 8",
                            $"Masa sewa {ev.PropertyName} telah habis. Akses pintu dicabut dan seluruh barang di dalam stash telah disita pihak pengelola.",
                            hasWaypoint: true,
                            waypointX: ev.ExteriorX,
                            waypointY: ev.ExteriorY,
                            waypointLabel: ev.PropertyName);
                        EvoVToast.Post($"~r~Dynasty 8: Sewa {ev.PropertyName} habis! Akses dicabut & stash disita.", false);
                        _logger?.Info(ComponentName, $"Rental expired & stash confiscated for '{ev.InteriorId}'.");
                        break;
                }
            }
        }

        private void SaveNow(bool force)
        {
            if (string.IsNullOrWhiteSpace(_loadedProfileId))
            {
                return;
            }

            if (!force && !_service.IsDirty)
            {
                return;
            }

            _store.Save(_loadedProfileId, _service.ExportSaveData());
            _service.ClearDirty();
        }
    }
}
