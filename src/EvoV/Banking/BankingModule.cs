using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Persistence;
using EvoV.Phone;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;
using GTA.UI;

namespace EvoV.Banking
{
    /// <summary>
    /// Runtime module managing Maze Bank ATMs (auto-detected via world ATM props) and
    /// underground Money Laundering drop-off spots with persistent async timers and SMS alerts.
    /// </summary>
    public sealed class BankingModule : IEvoVModule, IDisposable
    {
        private const string ModuleName = "Banking";
        private const int PlayerControlGroup = 0;
        private const float AtmProbeRadiusMeters = 1.85f;
        private const float AtmHorizontalInteractRadiusMeters = 1.15f;
        private const float AtmMaxVerticalDeltaMeters = 1.60f;
        private const float LaunderMarkerVisibleRadiusMeters = 12.0f;
        private const long AtmProbeIntervalMs = 250L;
        private const long BatchTickIntervalMs = 1000L;
        private const long DirtyMoneyIntroCheckIntervalMs = 3000L;

        private static readonly string[] AtmModelNames =
        {
            "prop_atm_01",
            "prop_atm_02",
            "prop_atm_03",
            "prop_fleeca_atm"
        };

        private readonly BankingService _service;
        private readonly BankingStore _store;
        private readonly SurvivalStateService _survivalState;
        private readonly InventoryService _inventoryService;
        private readonly PhoneModule _phoneModule;
        private readonly Func<bool> _isBlocked;
        private readonly EvoVLogger _logger;
        private readonly BankingUi _ui = new BankingUi();

        private uint[] _atmModelHashes;
        private bool _sandboxActive;
        private string _activeProfileId = string.Empty;
        private long _lastNowMs;
        private long _lastAtmProbeMs;
        private long _lastBatchTickMs;
        private long _lastIntroCheckMs;
        private bool _isNearAtm;
        private Vector3 _nearbyAtmPos;
        private LaunderSpotSpec _nearbyLaunderSpot;
        private LaunderSpotSpec _openLaunderSpot;

        public BankingModule(
            BankingStore store,
            SurvivalStateService survivalState,
            InventoryService inventoryService,
            PhoneModule phoneModule,
            Func<bool> isBlocked = null,
            EvoVLogger logger = null)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _phoneModule = phoneModule;
            _isBlocked = isBlocked;
            _logger = logger;
            _service = new BankingService();
        }

        public string Name => ModuleName;

        public int IntervalMs => 0;

        public bool IsOpen => _ui.IsOpen;

        public string CurrentContextPrompt { get; private set; } = string.Empty;

        public bool HasActivePrompt { get; private set; }

        public BankingService Service => _service;

        public void OnSandboxEnter()
        {
            _sandboxActive = true;
            _ui.Close();
            _openLaunderSpot = null;
            _nearbyLaunderSpot = null;
            _isNearAtm = false;
            CurrentContextPrompt = string.Empty;
            _lastAtmProbeMs = 0L;
            _lastBatchTickMs = 0L;
            _lastIntroCheckMs = 0L;

            CharacterProfile profile = _survivalState.ActiveProfile;
            _activeProfileId = profile?.Id ?? string.Empty;

            if (!string.IsNullOrEmpty(_activeProfileId))
            {
                _service.Load(_store.Load(_activeProfileId));
            }
            else
            {
                _service.Reset();
            }

            _logger?.Info(
                ModuleName,
                $"BankingModule activated for '{_activeProfileId}' (ActiveLaunderBatches={_service.ActiveBatches.Count}).");
        }

        public void OnSandboxExit()
        {
            SaveIfDirty();
            _sandboxActive = false;
            _ui.Close();
            _openLaunderSpot = null;
            _nearbyLaunderSpot = null;
            _isNearAtm = false;
            CurrentContextPrompt = string.Empty;
            _service.Reset();
            _activeProfileId = string.Empty;
        }

        public void Dispose()
        {
            OnSandboxExit();
        }

        public void DeleteProfile(string profileId)
        {
            _store.Delete(profileId);
        }

        public void CloseUi()
        {
            _ui.Close();
            _openLaunderSpot = null;
        }

        public bool HandleKeyDown(System.Windows.Forms.Keys key)
        {
            if (!_sandboxActive || !_ui.IsOpen)
            {
                return false;
            }

            return _ui.HandleKeyDown(key, HandleAtmDeposit, HandleAtmWithdraw, HandleSubmitLaunder);
        }

        public void Update(long nowMs)
        {
            _lastNowMs = nowMs;
            HasActivePrompt = false;
            if (!_sandboxActive)
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            TickLaunderBatches(nowMs);
            CheckLaunderIntroSms(nowMs);

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists() || ped.IsDead || ped.IsInVehicle())
            {
                if (_ui.IsOpen)
                {
                    CloseUi();
                }

                CurrentContextPrompt = string.Empty;
                return;
            }

            Vector3 pos = ped.Position;

            if (_ui.IsOpen)
            {
                CurrentContextPrompt = string.Empty;
                if (Game.IsPaused || (_isBlocked != null && _isBlocked()))
                {
                    CloseUi();
                    return;
                }

                RenderActiveUi(nowMs);
                return;
            }

            if (Game.IsPaused || (_isBlocked != null && _isBlocked()))
            {
                CurrentContextPrompt = string.Empty;
                HasActivePrompt = false;
                return;
            }

            DrawNearbyLaunderMarkers(pos);
            ProbeProximity(pos, nowMs);
            CurrentContextPrompt = string.Empty;
            HasActivePrompt = false;

            if (_nearbyLaunderSpot != null)
            {
                HasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(
                    new Vector3(_nearbyLaunderSpot.X, _nearbyLaunderSpot.Y, _nearbyLaunderSpot.Z + 0.75f),
                    "E",
                    "Cuci Uang",
                    _nearbyLaunderSpot.Name,
                    WorldPromptTone.Warning);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                {
                    _openLaunderSpot = _nearbyLaunderSpot;
                    _ui.OpenLaunder();
                    PlayFrontendSound("SELECT");
                }

                return;
            }

            if (_isNearAtm)
            {
                HasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(
                    _nearbyAtmPos,
                    "E",
                    "ATM Maze Bank",
                    "Tarik & Setor",
                    WorldPromptTone.Primary);
                EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                {
                    _openLaunderSpot = null;
                    _ui.OpenAtm();
                    PlayFrontendSound("SELECT");
                }

                return;
            }
        }

        private void RenderActiveUi(long nowMs)
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            int cash = _inventoryService.GetCashTotal();
            int bank = profile != null ? Math.Max(0, profile.BankBalance) : 0;
            int dirty = _inventoryService.Inventory.GetTotalAmount(ItemDef.NameDirtyMoney);

            _ui.Render(
                nowMs,
                cash,
                bank,
                dirty,
                _openLaunderSpot,
                _service.ActiveBatches,
                onAtmDeposit: HandleAtmDeposit,
                onAtmWithdraw: HandleAtmWithdraw,
                onSubmitLaunder: HandleSubmitLaunder,
                onClose: CloseUi);
        }

        private void HandleAtmDeposit(int amount)
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile == null)
            {
                return;
            }

            int currentCash = _inventoryService.GetCashTotal();
            int currentBank = Math.Max(0, profile.BankBalance);
            AtmOperationResult eval = BankingService.EvaluateDeposit(amount, currentCash, currentBank);

            if (!eval.Succeeded)
            {
                _ui.ShowToast(
                    eval.Status == AtmOperationStatus.InsufficientCash ? "Cash tidak cukup!" : "Nominal tidak valid!",
                    InventoryPalette.Warning,
                    _lastNowMs);
                PlayFrontendSound("ERROR");
                return;
            }

            if (!_inventoryService.ApplyCashDelta(-eval.Amount, "atm-deposit"))
            {
                _ui.ShowToast("Gagal memotong cash dari tas.", InventoryPalette.Warning, _lastNowMs);
                PlayFrontendSound("ERROR");
                return;
            }

            if (!_survivalState.TryApplyBankDelta(
                    eval.Amount,
                    "atm-deposit",
                    (title, d) => _phoneModule?.RecordExternalTransaction(title, d, isBankAccount: true),
                    "Setor ATM Maze Bank"))
            {
                _inventoryService.ApplyCashDelta(eval.Amount, "atm-deposit-rollback");
                _ui.ShowToast("Saldo bank melebihi batas maksimum!", InventoryPalette.Warning, _lastNowMs);
                PlayFrontendSound("ERROR");
                return;
            }

            _ui.ShowToast($"Setor {HudFormatter.FormatCash(eval.Amount)} berhasil!", InventoryPalette.Success, _lastNowMs);
            PlayFrontendSound("SELECT");
            _logger?.Info(ModuleName, $"ATM deposit: +{eval.Amount} (Bank={profile.BankBalance}, Cash={_inventoryService.GetCashTotal()}).");
        }

        private void HandleAtmWithdraw(int amount)
        {
            CharacterProfile profile = _survivalState.ActiveProfile;
            if (profile == null)
            {
                return;
            }

            int currentCash = _inventoryService.GetCashTotal();
            int currentBank = Math.Max(0, profile.BankBalance);
            AtmOperationResult eval = BankingService.EvaluateWithdraw(amount, currentCash, currentBank);

            if (!eval.Succeeded)
            {
                _ui.ShowToast(
                    eval.Status == AtmOperationStatus.InsufficientBankBalance ? "Saldo bank tidak cukup!" : "Nominal tidak valid!",
                    InventoryPalette.Warning,
                    _lastNowMs);
                PlayFrontendSound("ERROR");
                return;
            }

            if (!_inventoryService.ApplyCashDelta(eval.Amount, "atm-withdraw"))
            {
                _ui.ShowToast("Tas penuh — gagal menerima cash!", InventoryPalette.Warning, _lastNowMs);
                PlayFrontendSound("ERROR");
                return;
            }

            if (!_survivalState.TryApplyBankDelta(
                    -eval.Amount,
                    "atm-withdraw",
                    (title, d) => _phoneModule?.RecordExternalTransaction(title, d, isBankAccount: true),
                    "Tarik ATM Maze Bank"))
            {
                _inventoryService.ApplyCashDelta(-eval.Amount, "atm-withdraw-rollback");
                _ui.ShowToast("Saldo bank tidak cukup!", InventoryPalette.Warning, _lastNowMs);
                PlayFrontendSound("ERROR");
                return;
            }

            _ui.ShowToast($"Tarik {HudFormatter.FormatCash(eval.Amount)} berhasil!", InventoryPalette.Success, _lastNowMs);
            PlayFrontendSound("SELECT");
            _logger?.Info(ModuleName, $"ATM withdraw: -{eval.Amount} (Bank={profile.BankBalance}, Cash={_inventoryService.GetCashTotal()}).");
        }

        private void HandleSubmitLaunder(int amount)
        {
            LaunderSpotSpec spot = _openLaunderSpot;
            if (spot == null)
            {
                return;
            }

            int availableDirty = _inventoryService.Inventory.GetTotalAmount(ItemDef.NameDirtyMoney);
            LaunderSubmitResult res = _service.TrySubmitLaunderBatch(spot, amount, availableDirty);

            if (!res.Succeeded)
            {
                string msg;
                switch (res.Status)
                {
                    case LaunderSubmitStatus.MaxActiveBatchesReached:
                        msg = $"Maksimal {BankingService.MaxActiveLaunderBatches} proses aktif bersamaan!";
                        break;
                    case LaunderSubmitStatus.BelowMinimumAmount:
                        msg = $"Minimal setor di sini {HudFormatter.FormatCash(spot.MinAmount)}!";
                        break;
                    case LaunderSubmitStatus.InsufficientDirtyMoney:
                        msg = "Dirty Money di tas tidak cukup!";
                        break;
                    default:
                        msg = "Nominal tidak valid!";
                        break;
                }

                _ui.ShowToast(msg, InventoryPalette.Warning, _lastNowMs);
                PlayFrontendSound("ERROR");
                return;
            }

            if (!_inventoryService.Inventory.TryRemoveAmount(ItemDef.NameDirtyMoney, res.GrossAmount))
            {
                // Roll back only the newly queued batch in memory so active timers on other batches stay intact.
                _service.TryRemoveBatchById(res.Batch?.BatchId);
                _ui.ShowToast("Gagal mengambil Dirty Money dari tas.", InventoryPalette.Warning, _lastNowMs);
                PlayFrontendSound("ERROR");
                return;
            }

            _inventoryService.SaveNow("launder-deposit");
            SaveIfDirty();
            _ui.ShowToast(
                $"Diproses! {HudFormatter.FormatCash(res.NetAmount)} bersih masuk dalam {BankingLabels.FormatRemainingTime(res.DurationMs)}.",
                InventoryPalette.Success,
                _lastNowMs,
                3200L);
            PlayFrontendSound("SELECT");
            _logger?.Info(
                ModuleName,
                $"Queued launder batch at '{spot.Id}': Gross={res.GrossAmount}, Fee={res.FeeAmount}, Net={res.NetAmount}, DurationMs={res.DurationMs}.");
        }

        private void TickLaunderBatches(long nowMs)
        {
            if (_lastBatchTickMs <= 0L)
            {
                _lastBatchTickMs = nowMs;
                return;
            }

            long deltaMs = nowMs - _lastBatchTickMs;
            if (deltaMs < BatchTickIntervalMs)
            {
                return;
            }

            _lastBatchTickMs = nowMs;
            if (Game.IsPaused || deltaMs > 60000L)
            {
                return;
            }

            List<LaunderBatchRecord> completed = _service.Tick(deltaMs);
            if (completed == null || completed.Count == 0)
            {
                return;
            }

            for (int i = 0; i < completed.Count; i++)
            {
                LaunderBatchRecord batch = completed[i];
                if (batch.NetAmount > 0)
                {
                    bool credited = _survivalState.TryApplyBankDelta(
                        batch.NetAmount,
                        "launder-complete",
                        (title, d) => _phoneModule?.RecordExternalTransaction(title, d, isBankAccount: true),
                        "Transfer Masuk (Anonim)");
                    if (!credited)
                    {
                        _service.RequeueBatch(batch, 5000L);
                        _logger?.Warn(ModuleName, $"Failed to credit launder batch '{batch.BatchId}' (+{batch.NetAmount}); requeued for retry.");
                        continue;
                    }
                }

                _phoneModule?.Service?.PushMessage(
                    sender: "Mr. Clean",
                    body: $"Pencucian selesai ({batch.SpotName}). Dana bersih {HudFormatter.FormatCash(batch.NetAmount)} sudah masuk ke rekening Maze Bank kamu. Tidak ada jejak.");

                EvoVToast.Post(
                    $"~g~Maze Bank:~s~ +{HudFormatter.FormatCash(batch.NetAmount)} transfer masuk (Anonim).",
                    false);
                _logger?.Info(ModuleName, $"Completed launder batch '{batch.BatchId}': +{batch.NetAmount} to BankBalance.");
            }

            SaveIfDirty();
        }

        private void CheckLaunderIntroSms(long nowMs)
        {
            if (_service.HasReceivedLaunderIntroSms || nowMs - _lastIntroCheckMs < DirtyMoneyIntroCheckIntervalMs)
            {
                return;
            }

            _lastIntroCheckMs = nowMs;
            int dirty = _inventoryService.Inventory.GetTotalAmount(ItemDef.NameDirtyMoney);
            if (!_service.TryMarkLaunderIntroSmsSent(dirty))
            {
                return;
            }

            LaunderSpotSpec starterSpot = LaunderSpotCatalog.FindById(LaunderSpotCatalog.MirrorParkLaundromatId);
            if (starterSpot != null)
            {
                _phoneModule?.Service?.PushMessage(
                    sender: "Mr. Clean",
                    body: "Kudengar kamu pegang uang panas. Bawa ke gang belakang Mirror Park Laundromat (potongan 20%). Untuk jumlah besar, cek gudang La Mesa (15%) atau Paleto Bay (12%). Dana bersih langsung masuk Maze Bank.",
                    hasWaypoint: true,
                    waypointX: starterSpot.X,
                    waypointY: starterSpot.Y,
                    waypointLabel: starterSpot.Name);
            }

            SaveIfDirty();
            _logger?.Info(ModuleName, "Sent Mr. Clean intro SMS with Mirror Park Laundromat waypoint.");
        }

        private void ProbeProximity(Vector3 playerPos, long nowMs)
        {
            _nearbyLaunderSpot = LaunderSpotCatalog.FindNearestWithin(playerPos.X, playerPos.Y, playerPos.Z);
            if (_nearbyLaunderSpot != null)
            {
                _isNearAtm = false;
                return;
            }

            if (nowMs - _lastAtmProbeMs < AtmProbeIntervalMs)
            {
                return;
            }

            _lastAtmProbeMs = nowMs;
            EnsureAtmHashesResolved();
            _isNearAtm = false;

            for (int i = 0; i < _atmModelHashes.Length; i++)
            {
                int obj = EvoVNatives.GetClosestObjectOfType(
                    playerPos.X, playerPos.Y, playerPos.Z,
                    AtmProbeRadiusMeters,
                    _atmModelHashes[i]);
                if (obj != 0)
                {
                    Entity atmEnt = Entity.FromHandle(obj);
                    if (atmEnt != null && atmEnt.Exists())
                    {
                        Vector3 atmPos = atmEnt.Position;
                        float dx = playerPos.X - atmPos.X;
                        float dy = playerPos.Y - atmPos.Y;
                        float dz = Math.Abs(playerPos.Z - atmPos.Z);
                        if (dx * dx + dy * dy <= AtmHorizontalInteractRadiusMeters * AtmHorizontalInteractRadiusMeters &&
                            dz <= AtmMaxVerticalDeltaMeters)
                        {
                            _isNearAtm = true;
                            _nearbyAtmPos = atmPos + new Vector3(0f, 0f, 1.15f);
                            break;
                        }
                    }
                }
            }
        }

        private void DrawNearbyLaunderMarkers(Vector3 playerPos)
        {
            const float visSq = LaunderMarkerVisibleRadiusMeters * LaunderMarkerVisibleRadiusMeters;
            for (int i = 0; i < LaunderSpotCatalog.All.Count; i++)
            {
                LaunderSpotSpec spot = LaunderSpotCatalog.All[i];
                float dx = playerPos.X - spot.X;
                float dy = playerPos.Y - spot.Y;
                float dz = playerPos.Z - spot.Z;
                if (dx * dx + dy * dy + dz * dz <= visSq)
                {
                    World.DrawMarker(
                        MarkerType.Cylinder,
                        new Vector3(spot.X, spot.Y, spot.Z - 0.95f),
                        Vector3.Zero,
                        Vector3.Zero,
                        new Vector3(1.1f, 1.1f, 0.35f),
                        System.Drawing.Color.FromArgb(145, 235, 72, 153));
                }
            }
        }

        private void EnsureAtmHashesResolved()
        {
            if (_atmModelHashes != null)
            {
                return;
            }

            _atmModelHashes = new uint[AtmModelNames.Length];
            for (int i = 0; i < AtmModelNames.Length; i++)
            {
                _atmModelHashes[i] = EvoVNatives.GetHashKey(AtmModelNames[i]);
            }
        }

        private void SaveIfDirty()
        {
            if (_service.IsDirty && !string.IsNullOrEmpty(_activeProfileId))
            {
                _store.Save(_activeProfileId, _service.Export());
                _service.ClearDirty();
            }
        }

        private static void PlayFrontendSound(string soundName)
        {
            EvoVNatives.PlaySoundFrontend(-1, soundName, "HUD_FRONTEND_DEFAULT_SOUNDSET");
        }
    }
}
