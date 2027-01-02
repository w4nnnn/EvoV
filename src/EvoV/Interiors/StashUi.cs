using System;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.UI;
using GTA;
using LemonUI.Tools;

namespace EvoV.Interiors
{
    /// <summary>
    /// Stash &amp; Warehouse overlay host backed by React InventoryOverlay container mode.
    /// </summary>
    internal sealed class StashUi
    {
        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private readonly int[] _overlayHotbarScratch = new int[InventoryData.HotbarSize];

        private readonly Func<StashContainerData> _getStash;
        private readonly Func<bool> _isBlocked;
        private readonly Func<int, int, int?, bool> _onTransferStashToPlayer;
        private readonly Func<int, int, int?, bool> _onTransferPlayerToStash;
        private readonly Func<int, int, bool> _onMoveStashSlot;
        private readonly Action _onTakeAll;
        private readonly Action _onClose;

        private bool _waitAcceptRelease;
        private string _title = "STASH APARTEMEN";
        private string _notice = string.Empty;
        private long _noticeUntilMs;

        public StashUi(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<StashContainerData> getStash,
            Func<bool> isBlocked,
            Func<int, int, int?, bool> onTransferStashToPlayer,
            Func<int, int, int?, bool> onTransferPlayerToStash,
            Func<int, int, bool> onMoveStashSlot,
            Action onTakeAll,
            Action onClose,
            EvoVLogger logger = null)
        {
            _inventory = inventory;
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _getStash = getStash ?? throw new ArgumentNullException(nameof(getStash));
            _isBlocked = isBlocked;
            _onTransferStashToPlayer = onTransferStashToPlayer;
            _onTransferPlayerToStash = onTransferPlayerToStash;
            _onMoveStashSlot = onMoveStashSlot;
            _onTakeAll = onTakeAll;
            _onClose = onClose;
            _logger = logger;
        }

        public void SetTitle(string title, string panelLabel = null)
        {
            _title = string.IsNullOrWhiteSpace(title) ? "STASH APARTEMEN" : title;
        }

        public void Notify(string message, long nowMs, long durationMs = 2200)
        {
            _notice = message ?? string.Empty;
            _noticeUntilMs = nowMs + durationMs;
            _overlaySession.InvalidateState();
        }

        public void NotifyOverlayClosed()
        {
            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(_inventory?.OverlayBridge, OverlayInventorySnapshot.ClosedJson(true));
        }

        public void ResetInputState()
        {
            _ui.ResetInputState();
            _overlaySession.ResetCache();
            _waitAcceptRelease = true;
        }

        private string BuildOverlayStateJson(StashContainerData stash, long nowMs)
        {
            for (int i = 0; i < InventoryData.HotbarSize; i++)
            {
                _overlayHotbarScratch[i] = _inventory.GetHotbarSlot(i);
            }

            float weightGrams = stash.TotalWeightGrams(defName =>
                _catalog != null && _catalog.TryGet(defName, out ItemDef def) ? def.WeightGrams : 0f);

            var container = new OverlayContainerDescriptor
            {
                Mode = "stash",
                Title = _title,
                MaxSlots = stash.MaxSlots,
                WeightGrams = weightGrams,
                MaxWeightGrams = stash.MaxWeightGrams,
                SupportsPartial = true,
                NpcCash = -1,
                Notice = nowMs < _noticeUntilMs ? _notice : string.Empty,
                Items = stash.Items,
            };

            return OverlayInventorySnapshot.BuildOpenStateJson(
                _inventory.Inventory,
                _catalog,
                _inventory.GetCashTotal(),
                _inventory.CurrentBankBalance,
                _inventory.EquippedSlotIndex,
                _overlayHotbarScratch,
                container);
        }

        private bool DrainOverlayCommands(OverlayBridgeServer bridge)
        {
            bool mutated = false;
            while (bridge.TryDequeueCommand(out string cmd))
            {
                if (string.IsNullOrWhiteSpace(cmd) || !InventoryService.TryReadJsonString(cmd, "action", out string action))
                {
                    continue;
                }

                if (string.Equals(action, "close", StringComparison.OrdinalIgnoreCase))
                {
                    _onClose?.Invoke();
                    return true;
                }

                if (string.Equals(action, "take_all", StringComparison.OrdinalIgnoreCase))
                {
                    _onTakeAll?.Invoke();
                    mutated = true;
                    continue;
                }

                if (string.Equals(action, "transfer_to_container", StringComparison.OrdinalIgnoreCase))
                {
                    if (InventoryService.TryReadJsonInt(cmd, "from", out int fromSlot))
                    {
                        int toSlot = InventoryService.TryReadJsonInt(cmd, "to", out int parsedTo) ? parsedTo : -1;
                        int? amount = InventoryService.TryReadJsonInt(cmd, "amount", out int parsedAmt) && parsedAmt > 0
                            ? parsedAmt
                            : (int?)null;
                        if (_onTransferPlayerToStash != null && _onTransferPlayerToStash(fromSlot, toSlot, amount))
                        {
                            mutated = true;
                        }
                    }
                    continue;
                }

                if (string.Equals(action, "transfer_to_player", StringComparison.OrdinalIgnoreCase))
                {
                    if (InventoryService.TryReadJsonInt(cmd, "from", out int fromSlot))
                    {
                        int toSlot = InventoryService.TryReadJsonInt(cmd, "to", out int parsedTo) ? parsedTo : -1;
                        int? amount = InventoryService.TryReadJsonInt(cmd, "amount", out int parsedAmt) && parsedAmt > 0
                            ? parsedAmt
                            : (int?)null;
                        if (_onTransferStashToPlayer != null && _onTransferStashToPlayer(fromSlot, toSlot, amount))
                        {
                            mutated = true;
                        }
                    }
                    continue;
                }

                if (string.Equals(action, "move_player", StringComparison.OrdinalIgnoreCase))
                {
                    if (InventoryService.TryReadJsonInt(cmd, "from", out int fromSlot)
                        && InventoryService.TryReadJsonInt(cmd, "to", out int toSlot)
                        && _inventory.MoveSlot(fromSlot, toSlot))
                    {
                        mutated = true;
                    }
                    continue;
                }

                if (string.Equals(action, "move_container", StringComparison.OrdinalIgnoreCase))
                {
                    if (InventoryService.TryReadJsonInt(cmd, "from", out int fromSlot)
                        && InventoryService.TryReadJsonInt(cmd, "to", out int toSlot)
                        && _onMoveStashSlot != null
                        && _onMoveStashSlot(fromSlot, toSlot))
                    {
                        mutated = true;
                    }
                }
            }

            if (mutated)
            {
                _overlaySession.InvalidateState();
            }

            return false;
        }

        public void UpdateAndDraw(long nowMs)
        {
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate))
            {
                _onClose?.Invoke();
                return;
            }

            if (_isBlocked != null && _isBlocked())
            {
                _onClose?.Invoke();
                return;
            }

            StashContainerData stash = _getStash();
            if (stash == null)
            {
                _onClose?.Invoke();
                return;
            }

            OverlayBridgeServer bridge = _inventory?.OverlayBridge;
            if (bridge != null && bridge.HasConnectedClients)
            {
                _overlaySession.ApplyGameState(true);
                if (DrainOverlayCommands(bridge))
                {
                    return;
                }

                if (!_waitAcceptRelease && stash.Items.Count > 0 && EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Jump))
                {
                    _onTakeAll?.Invoke();
                    _overlaySession.InvalidateState();
                }

                float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
                int cx = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.X / screenW) * 10000f), 0, 10000);
                int cy = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.Y / 1080f) * 10000f), 0, 10000);
                bool lbtn = _ui.LeftPressed;
                bool rbtn = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorCancel);
                int wheel = _ui.ScrollUp ? 120 : (_ui.ScrollDown ? -120 : 0);

                _overlaySession.SyncState(bridge, nowMs, () => BuildOverlayStateJson(stash, nowMs));
                _overlaySession.SyncCursor(bridge, nowMs, cx, cy, lbtn, rbtn, wheel);
                return;
            }

            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(bridge, OverlayInventorySnapshot.ClosedJson(true));
        }
    }
}
