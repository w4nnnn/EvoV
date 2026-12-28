using System;
using System.Drawing;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Persistence;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;

namespace EvoV.Interiors
{
    /// <summary>
    /// Manages persistent safehouse/apartment stashes: draws an interaction marker and [E] prompt
    /// inside interiors with <see cref="InteriorSpec.HasStash"/>, hosts <see cref="StashUi"/>, and
    /// persists stash contents per character profile.
    /// </summary>
    public sealed class StashModule : IEvoVModule, IDisposable
    {
        private const string ComponentName = "Stash";
        private const long CombatSuppressAfterCloseMs = 400;

        private readonly InteriorModule _interiorModule;
        private readonly InventoryService _inventoryService;
        private readonly ItemDefCatalog _catalog;
        private readonly SurvivalStateService _survivalState;
        private readonly StashStore _store;
        private readonly Func<bool> _isBlocked;
        private readonly Func<string, PropertyAccessStatus> _getPropertyAccess;
        private readonly EvoVLogger _logger;
        private readonly StashUi _ui;

        private string _loadedProfileId;
        private ProfileStashesData _profileStashes = new ProfileStashesData();
        private StashContainerData _activeStash;
        private bool _isOpen;
        private long _combatSuppressUntilMs;
        private long _lastNowMs;

        public StashModule(
            InteriorModule interiorModule,
            InventoryService inventoryService,
            ItemDefCatalog catalog,
            SurvivalStateService survivalState,
            StashStore store,
            Func<bool> isBlocked = null,
            EvoVLogger logger = null,
            Func<string, PropertyAccessStatus> getPropertyAccess = null)
        {
            _interiorModule = interiorModule ?? throw new ArgumentNullException(nameof(interiorModule));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _survivalState = survivalState ?? throw new ArgumentNullException(nameof(survivalState));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _isBlocked = isBlocked;
            _getPropertyAccess = getPropertyAccess;
            _logger = logger;

            _ui = new StashUi(
                _inventoryService,
                _catalog,
                getStash: () => _activeStash,
                isBlocked: () => _isBlocked != null && _isBlocked(),
                onTransferStashToPlayer: HandleStashToPlayer,
                onTransferPlayerToStash: HandlePlayerToStash,
                onMoveStashSlot: HandleMoveStashSlot,
                onTakeAll: HandleTakeAll,
                onClose: Close,
                logger: _logger);
        }

        public string Name => ComponentName;

        public int IntervalMs => 0;

        public bool IsOpen => _isOpen;

        public string CurrentContextPrompt { get; private set; } = string.Empty;

        public bool HasActivePrompt { get; private set; }

        public void DeleteProfile(string profileId)
        {
            _store.Delete(profileId);
        }

        /// <summary>
        /// Permanently deletes all items stored in the stash of <paramref name="interiorId"/> (Option C rental expiry).
        /// </summary>
        public bool ConfiscateStash(string interiorId)
        {
            if (string.IsNullOrWhiteSpace(interiorId))
            {
                return false;
            }

            if (_isOpen && _activeStash != null &&
                string.Equals(_activeStash.StashId, interiorId, StringComparison.OrdinalIgnoreCase))
            {
                Close();
            }

            bool removed = _profileStashes.RemoveStash(interiorId);
            if (removed)
            {
                SaveNow();
                _logger?.Info(ComponentName, $"Confiscated and wiped stash '{interiorId}'.");
            }

            return removed;
        }

        public void OnSandboxEnter()
        {
            Close();
            CurrentContextPrompt = string.Empty;
            _loadedProfileId = _survivalState.ActiveProfile?.Id;
            _profileStashes = !string.IsNullOrWhiteSpace(_loadedProfileId)
                ? _store.Load(_loadedProfileId)
                : new ProfileStashesData();
            _logger?.Debug(ComponentName, $"StashModule loaded for profile '{_loadedProfileId ?? "none"}'.");
        }

        public void OnSandboxExit()
        {
            Close();
            SaveNow();
            CurrentContextPrompt = string.Empty;
            _activeStash = null;
            _profileStashes = new ProfileStashesData();
            _loadedProfileId = null;
        }

        public void Dispose()
        {
            Close();
            SaveNow();
        }

        public void CloseFromKeybind()
        {
            if (_isOpen)
            {
                Close();
            }
        }

        public void Update(long nowMs)
        {
            _lastNowMs = nowMs;
            HasActivePrompt = false;
            EvoVUiCanvas.SuppressCombatDuringGrace(ref _combatSuppressUntilMs, nowMs);

            if (_isOpen)
            {
                CurrentContextPrompt = string.Empty;
                if (!_interiorModule.IsInsideInterior || _activeStash == null || Game.IsPaused)
                {
                    Close();
                    return;
                }

                _ui.UpdateAndDraw(nowMs);
                return;
            }

            InteriorSpec activeInterior = _interiorModule.ActiveInterior;
            if (!_interiorModule.IsInsideInterior || activeInterior == null || !activeInterior.HasStash)
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            if (_isBlocked != null && _isBlocked())
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists() || !ped.IsAlive || ped.IsInVehicle())
            {
                CurrentContextPrompt = string.Empty;
                HasActivePrompt = false;
                return;
            }

            PropertyAccessStatus access = PropertyAccessStatus.Owned;
            if (activeInterior.IsManagedProperty && _getPropertyAccess != null)
            {
                access = _getPropertyAccess(activeInterior.Id);
                if (access == PropertyAccessStatus.Locked)
                {
                    CurrentContextPrompt = string.Empty;
                    HasActivePrompt = false;
                    return;
                }
            }

            Vector3 stashPos = new Vector3(
                activeInterior.StashPosition.X,
                activeInterior.StashPosition.Y,
                activeInterior.StashPosition.Z);

            float dist = Vector3.Distance(ped.Position, stashPos);
            CurrentContextPrompt = string.Empty;
            HasActivePrompt = false;

            if (access == PropertyAccessStatus.Viewing)
            {
                // Muted marker in Viewing mode: features disabled until rented/bought.
                World.DrawMarker(
                    MarkerType.Cylinder,
                    new Vector3(stashPos.X, stashPos.Y, stashPos.Z - 0.95f),
                    Vector3.Zero,
                    Vector3.Zero,
                    new Vector3(0.65f, 0.65f, 0.35f),
                    Color.FromArgb(95, 220, 170, 75));

                if (dist <= activeInterior.StashInteractRadiusMeters)
                {
                    HasActivePrompt = true;
                    WorldPromptUi.TryDrawAtWorldPos(
                        stashPos + new Vector3(0f, 0f, 0.55f),
                        string.Empty,
                        "Stash Nonaktif",
                        "Mode Survei (Dynasty 8)",
                        WorldPromptTone.Warning);
                }

                return;
            }

            // Subtle floor marker so the player can easily spot the apartment stash cabinet.
            World.DrawMarker(
                MarkerType.Cylinder,
                new Vector3(stashPos.X, stashPos.Y, stashPos.Z - 0.95f),
                Vector3.Zero,
                Vector3.Zero,
                new Vector3(0.65f, 0.65f, 0.35f),
                Color.FromArgb(120, 124, 232, 117));

            if (dist <= activeInterior.StashInteractRadiusMeters)
            {
                HasActivePrompt = true;
                WorldPromptUi.TryDrawAtWorldPos(
                    stashPos + new Vector3(0f, 0f, 0.55f),
                    "E",
                    "Buka Stash",
                    activeInterior.Name,
                    WorldPromptTone.Safehouse);
                EvoVNatives.DisableControlAction(0, (int)Control.Context, true);
                if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Context))
                {
                    OpenStash(activeInterior);
                }
            }
        }

        private void OpenStash(InteriorSpec interior)
        {
            _activeStash = _profileStashes.GetOrCreate(
                interior.Id,
                interior.StashMaxSlots,
                interior.StashMaxWeightKg);
            if (_activeStash == null)
            {
                return;
            }

            _ui.SetTitle($"STASH: {interior.Name.ToUpperInvariant()}");
            _ui.ResetInputState();
            _isOpen = true;
            CurrentContextPrompt = string.Empty;
            EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
        }

        private void Close()
        {
            if (!_isOpen)
            {
                return;
            }

            _isOpen = false;
            _activeStash = null;
            _combatSuppressUntilMs = _lastNowMs + CombatSuppressAfterCloseMs;
            EvoVUiCanvas.SuppressCombatControls();
            SaveNow();
        }

        private bool HandlePlayerToStash(int playerSlot, int targetStashSlot, int? amount)
        {
            if (_activeStash == null)
            {
                return false;
            }

            if (_inventoryService.IsSlotEquipped(playerSlot))
            {
                _inventoryService.HolsterActiveWeapon();
            }

            bool ok = StashTransferEngine.TransferPlayerToStash(
                _inventoryService.Inventory,
                _activeStash,
                playerSlot,
                targetStashSlot,
                ResolveDef,
                amount);

            if (!ok)
            {
                _ui.Notify("Stash penuh atau melebihi batas berat!", _lastNowMs);
                return false;
            }

            _inventoryService.SyncCashMirror();
            _inventoryService.SaveNow("stash-deposit");
            SaveNow();
            EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            return true;
        }

        private bool HandleStashToPlayer(int stashSlot, int targetPlayerSlot, int? amount)
        {
            if (_activeStash == null)
            {
                return false;
            }

            bool ok = StashTransferEngine.TransferStashToPlayer(
                _activeStash,
                _inventoryService.Inventory,
                stashSlot,
                targetPlayerSlot,
                ResolveDef,
                amount);

            if (!ok)
            {
                _ui.Notify("Tas penuh atau melebihi batas berat 45 kg!", _lastNowMs);
                return false;
            }

            _inventoryService.SyncCashMirror();
            _inventoryService.SaveNow("stash-withdraw");
            SaveNow();
            EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            return true;
        }

        private bool HandleMoveStashSlot(int fromSlot, int toSlot)
        {
            if (_activeStash == null)
            {
                return false;
            }

            bool ok = _activeStash.MoveOrSwapSlot(fromSlot, toSlot, ResolveDef);
            if (ok)
            {
                SaveNow();
            }

            return ok;
        }

        private void HandleTakeAll()
        {
            if (_activeStash == null)
            {
                return;
            }

            int moved = StashTransferEngine.TakeAllFromStash(_activeStash, _inventoryService.Inventory, ResolveDef);
            if (moved > 0)
            {
                _inventoryService.SyncCashMirror();
                _inventoryService.SaveNow("stash-take-all");
                SaveNow();
                _ui.Notify($"Mengambil {moved} tumpukan barang.", _lastNowMs);
                EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }
            else
            {
                _ui.Notify("Tas terlalu penuh untuk mengambil barang!", _lastNowMs);
            }
        }

        private ItemDef ResolveDef(string defName)
        {
            return _catalog != null && _catalog.TryGet(defName, out ItemDef def) ? def : null;
        }

        private void SaveNow()
        {
            if (string.IsNullOrWhiteSpace(_loadedProfileId))
            {
                return;
            }

            _store.Save(_loadedProfileId, _profileStashes);
        }
    }
}
