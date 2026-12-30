using System;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.Inventory;
using EvoV.Persistence;
using EvoV.Phone;
using EvoV.Survival;
using EvoV.UI;
using GTA.Native;

namespace EvoV.Gangs
{
    /// <summary>
    /// Runtime SHVDN3 module coordinating EvoV gang turf blips, passive income ticks, and UI actions.
    /// </summary>
    public sealed partial class GangModule : IEvoVModule
    {
        private readonly EvoVConfig _config;
        private readonly GangService _service;
        private readonly SurvivalStateService _survivalState;
        private readonly InventoryService _inventoryService;
        private readonly Func<int, string, string, bool> _tryApplyBankDelta;
        private readonly Func<string, long, int> _zoneHeatProvider;
        private readonly Func<bool> _isInsideInterior;
        private readonly Func<PhoneService> _phoneServiceProvider;
        private readonly EvoVLogger _logger;

        private bool _isSandboxActive;
        private long _lastEconomyTickMs;

        public GangModule(
            EvoVConfig config,
            GangStore store,
            SurvivalStateService survivalState,
            InventoryService inventoryService,
            Func<int, string, string, bool> tryApplyBankDelta,
            string storageRoot = null,
            EvoVLogger logger = null,
            Func<string, long, int> zoneHeatProvider = null,
            Func<bool> isInsideInterior = null,
            Func<PhoneService> phoneServiceProvider = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _inventoryService = inventoryService;
            _tryApplyBankDelta = tryApplyBankDelta;
            _zoneHeatProvider = zoneHeatProvider;
            _isInsideInterior = isInsideInterior;
            _phoneServiceProvider = phoneServiceProvider;
            _logger = logger;
            _service = new GangService(store, storageRoot, logger);
        }

        public void DeleteProfile(string profileId) => _service.DeleteProfile(profileId);

        public string Name => "Gangs";

        public int IntervalMs => 250;

        public GangService Service => _service;

        public bool IsOpen => false;

        public void OnSandboxEnter()
        {
            _isSandboxActive = true;
            string profileId = _survivalState.ActiveProfile?.Id ?? string.Empty;
            _service.Load(profileId);
            SetNativeGangModelsSuppressed(true);
            RefreshAllTurfBlips();
            _logger?.Info("GangModule", $"Entered sandbox (profile='{profileId}', gang='{_service.PlayerGangId}').");
        }

        public void OnSandboxExit()
        {
            _isSandboxActive = false;
            CleanupWarEntities();
            CleanupAmbientTurfPeds();
            SetNativeGangModelsSuppressed(false);
            _warEngine.CompleteCleanup();
            CleanupBackupPeds();

            try
            {
                _service.SaveIfDirty();
            }
            catch (Exception ex)
            {
                _logger?.Error("GangModule", "Failed to save gang state on sandbox exit.", ex);
            }

            RemoveAllTurfBlips();
            _service.Reset();
        }

        public void Update(long nowMs)
        {
            if (!_isSandboxActive)
            {
                return;
            }

            UpdateTurfWar(nowMs);
            UpdateAmbientTurfPresence(nowMs);

            if (nowMs - _lastEconomyTickMs < 1000)
            {
                return;
            }

            _lastEconomyTickMs = nowMs;
            PruneBackupPeds();

            if (_service.HasGang)
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                int policeHeat = GetCurrentPoliceZoneHeat(nowMs);
                float heatPenalty = _service.GetIncomeHeatPenalty(policeHeat);
                GangIncomeCycleResult income = _service.TryProcessIncomeCycle(
                    nowUnix,
                    heatPenalty: heatPenalty,
                    tryCreditBank: (amount, title) =>
                        _tryApplyBankDelta != null && _tryApplyBankDelta(amount, "gang-turf-income", title));

                if (income.CyclesProcessed > 0)
                {
                    if (income.BankCredit > 0)
                    {
                        EvoVToast.Post(
                            $"Setoran Turf: +${income.BankCredit:N0} masuk rekening ({income.ZonesCount} zona)",
                            EvoVToastTone.Success);
                    }
                    else if (income.DirtyCashAdded > 0)
                    {
                        EvoVToast.Post(
                            $"Setoran Turf: +${income.DirtyCashAdded:N0} uang kotor siap diambil di TurfNet",
                            EvoVToastTone.Info);
                    }
                }

                UpdateRivalActivity(nowMs, nowUnix);
            }

            _service.SaveIfDirty();
        }

        public GangOperationResult JoinFaction(string factionId)
        {
            GangOperationResult res = _service.JoinFaction(factionId);
            if (res.Success)
            {
                RefreshAllTurfBlips();
                _service.SaveIfDirty();
                EvoVToast.Post($"TurfNet: {res.Message}", EvoVToastTone.Success);
            }
            else
            {
                EvoVToast.Post($"TurfNet: {res.Message}", EvoVToastTone.Warning);
            }

            return res;
        }

        public GangOperationResult CreateCustomGang(string name, int blipColor = 5, GangAiFocus focus = GangAiFocus.Balanced)
        {
            GangOperationResult res = _service.CreateCustomGang(name, blipColor, focus);
            if (res.Success)
            {
                RefreshAllTurfBlips();
                _service.SaveIfDirty();
                EvoVToast.Post($"TurfNet: {res.Message}", EvoVToastTone.Success);
            }
            else
            {
                EvoVToast.Post($"TurfNet: {res.Message}", EvoVToastTone.Warning);
            }

            return res;
        }

        public GangOperationResult LeaveGang()
        {
            GangOperationResult res = _service.LeaveGang();
            if (res.Success)
            {
                RefreshAllTurfBlips();
                _service.SaveIfDirty();
                EvoVToast.Post($"TurfNet: {res.Message}", EvoVToastTone.Info);
            }
            else
            {
                EvoVToast.Post($"TurfNet: {res.Message}", EvoVToastTone.Warning);
            }

            return res;
        }

        public GangOperationResult UpgradeZone(string zoneId)
        {
            GangOperationResult res = _service.TryUpgradeZone(
                zoneId,
                trySpendFunds: (cost, title) =>
                    _tryApplyBankDelta != null && _tryApplyBankDelta(-cost, "gang-turf-upgrade", title));

            if (res.Success)
            {
                RefreshAllTurfBlips();
                _service.SaveIfDirty();
                EvoVToast.Post($"TurfNet: {res.Message}", EvoVToastTone.Success);
            }
            else
            {
                EvoVToast.Post($"TurfNet: {res.Message}", EvoVToastTone.Warning);
            }

            return res;
        }

        public void ToggleIncomeMode()
        {
            GangIncomeMode next = _service.IncomeMode == GangIncomeMode.LaunderedBank
                ? GangIncomeMode.DirtyCash
                : GangIncomeMode.LaunderedBank;
            _service.SetIncomeMode(next);
            _service.SaveIfDirty();

            string label = next == GangIncomeMode.LaunderedBank
                ? "Mode setoran: Rekening Bank (65% bersih)"
                : "Mode setoran: Uang Kotor (100% tunai kotor)";
            EvoVToast.Post($"TurfNet: {label}", EvoVToastTone.Info);
        }

        public bool TryCollectDirtyCash()
        {
            int pending = _service.PendingDirtyCash;
            if (pending <= 0)
            {
                EvoVToast.Post("TurfNet: Belum ada uang kotor untuk diambil.", EvoVToastTone.Warning);
                return false;
            }

            if (_inventoryService != null && _inventoryService.AddItem("dirty_money", pending))
            {
                _service.CollectPendingDirtyCash();
                _service.SaveIfDirty();
                EvoVToast.Post($"TurfNet: +${pending:N0} uang kotor masuk tas.", EvoVToastTone.Success);
                return true;
            }

            EvoVToast.Post("TurfNet: Tas penuh, tidak bisa mengambil uang kotor.", EvoVToastTone.Warning);
            return false;
        }

        public bool SetZoneWaypoint(string zoneId)
        {
            TurfZoneDefinition def = GangCatalog.FindZoneById(zoneId);
            if (def == null)
            {
                return false;
            }

            try
            {
                Function.Call(Hash.SET_NEW_WAYPOINT, def.CenterX, def.CenterY);
                EvoVToast.Post($"GPS TurfNet: Waypoint disetel ke {def.DisplayName}.", EvoVToastTone.Info);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.Warn("GangModule", $"Failed to set waypoint for zone '{zoneId}': {ex.Message}");
                return false;
            }
        }
    }
}
