using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Overlay;
using EvoV.UI;
using GTA;
using LemonUI.Tools;

namespace EvoV.Inventory
{
    /// <summary>
    /// NPC loot overlay host backed by React InventoryOverlay loot mode.
    /// </summary>
    internal sealed class NpcLootUi
    {
        private const float NpcMaxWeightKg = 15f;

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private readonly int[] _overlayHotbarScratch = new int[InventoryData.HotbarSize];

        private readonly Func<IReadOnlyList<InventoryItem>> _getLoot;
        private readonly Func<bool> _isBlocked;
        private readonly Func<int> _getNpcMoney;
        private readonly Func<int, int, bool> _onTransferNpcToPlayer;
        private readonly Func<int, int, bool> _onTransferPlayerToNpc;
        private readonly Func<int, int, bool> _onMoveNpcSlot;
        private readonly Action _onTakeAll;
        private readonly Action _onClose;

        private bool _waitAcceptRelease;
        private string _title = string.Empty;
        private string _notice = string.Empty;
        private long _noticeUntilMs;

        public NpcLootUi(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<IReadOnlyList<InventoryItem>> getLoot,
            Func<bool> isBlocked,
            Func<int> getNpcMoney,
            Func<int, int, bool> onTransferNpcToPlayer,
            Func<int, int, bool> onTransferPlayerToNpc,
            Func<int, int, bool> onMoveNpcSlot,
            Action onTakeAll,
            Action onClose,
            EvoVLogger logger = null)
        {
            _inventory = inventory;
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _getLoot = getLoot ?? throw new ArgumentNullException(nameof(getLoot));
            _isBlocked = isBlocked;
            _getNpcMoney = getNpcMoney;
            _onTransferNpcToPlayer = onTransferNpcToPlayer;
            _onTransferPlayerToNpc = onTransferPlayerToNpc;
            _onMoveNpcSlot = onMoveNpcSlot;
            _onTakeAll = onTakeAll;
            _onClose = onClose;
            _logger = logger;
        }

        public void SetTitle(string title)
        {
            _title = title ?? string.Empty;
        }

        public void Notify(string message, long nowMs, long durationMs = 2000)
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

        private string BuildOverlayStateJson(IReadOnlyList<InventoryItem> loot, long nowMs)
        {
            for (int i = 0; i < InventoryData.HotbarSize; i++)
            {
                _overlayHotbarScratch[i] = _inventory.GetHotbarSlot(i);
            }

            float weightGrams = 0f;
            if (loot != null)
            {
                for (int i = 0; i < loot.Count; i++)
                {
                    InventoryItem item = loot[i];
                    if (item != null && item.Amount > 0 && _catalog != null && _catalog.TryGet(item.DefName, out ItemDef def))
                    {
                        weightGrams += def.WeightGrams * item.Amount;
                    }
                }
            }

            var container = new OverlayContainerDescriptor
            {
                Mode = "loot",
                Title = string.IsNullOrWhiteSpace(_title) ? "SAKU TARGET" : _title,
                MaxSlots = InventoryData.MaxSlots,
                WeightGrams = weightGrams,
                MaxWeightGrams = NpcMaxWeightKg * 1000f,
                SupportsPartial = false,
                NpcCash = _getNpcMoney != null ? _getNpcMoney() : -1,
                Notice = nowMs < _noticeUntilMs ? _notice : string.Empty,
                Items = loot,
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
                        if (_onTransferPlayerToNpc != null && _onTransferPlayerToNpc(fromSlot, toSlot))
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
                        if (_onTransferNpcToPlayer != null && _onTransferNpcToPlayer(fromSlot, toSlot))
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
                        && _onMoveNpcSlot != null
                        && _onMoveNpcSlot(fromSlot, toSlot))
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

            IReadOnlyList<InventoryItem> loot = _getLoot();
            int lootCount = loot?.Count ?? 0;

            OverlayBridgeServer bridge = _inventory?.OverlayBridge;
            if (bridge != null && bridge.HasConnectedClients)
            {
                _overlaySession.ApplyGameState(true);
                if (DrainOverlayCommands(bridge))
                {
                    return;
                }

                if (!_waitAcceptRelease && lootCount > 0 && EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Jump))
                {
                    _onTakeAll?.Invoke();
                    _overlaySession.InvalidateState();
                    return;
                }

                float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
                int cx = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.X / screenW) * 10000f), 0, 10000);
                int cy = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.Y / 1080f) * 10000f), 0, 10000);
                bool lbtn = _ui.LeftPressed;
                bool rbtn = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorCancel);
                int wheel = _ui.ScrollUp ? 120 : (_ui.ScrollDown ? -120 : 0);

                _overlaySession.SyncState(bridge, nowMs, () => BuildOverlayStateJson(loot, nowMs));
                _overlaySession.SyncCursor(bridge, nowMs, cx, cy, lbtn, rbtn, wheel);
                return;
            }

            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(bridge, OverlayInventorySnapshot.ClosedJson(true));
        }
    }
}
