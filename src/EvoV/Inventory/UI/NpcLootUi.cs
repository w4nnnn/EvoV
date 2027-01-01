using System;
using EvoV.Core;
using System.Collections.Generic;
using System.Drawing;
using EvoV.AI;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Overlay;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Inventory
{
    /// <summary>
    /// Dual-inventory NPC loot HUD matching the exact outer dimensions and connected grid
    /// style of <see cref="InventoryUi"/>:
    /// - Left panel (TAS ANDA): all 30 player slots (5x5 scrollable + synced pink scrollbar)
    /// - Right panel (TAS TARGET): all 30 NPC slots (5x5 scrollable + synced pink scrollbar)
    /// - 2-way transfer via drag-and-drop (Player &lt;-&gt; NPC, plus intra-grid rearrange),
    ///   quick click on NPC item to take, quick button / right-click to send player item,
    ///   and Space / AMBIL SEMUA to loot everything.
    /// </summary>
    internal sealed class NpcLootUi
    {
        private enum GridSide
        {
            None = 0,
            Player = 1,
            Npc = 2
        }

        private const float NpcMaxWeightKg = 15f;
        private const float DragThresholdPx = 6f;
        private const int AutoScrollIntervalMs = 240;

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
        private int _playerScrollRow;
        private int _npcScrollRow;
        private bool _draggingPlayerScrollbar;
        private bool _draggingNpcScrollbar;

        // Selection & drag-drop gesture state across both grids.
        private GridSide _selectedSide;
        private int _selectedSlot = -1;
        private GridSide _pressSide;
        private int _pressSlot = -1;
        private PointF _pressCursor;
        private bool _pressArmed;
        private GridSide _dragSide;
        private int _dragSlot = -1;
        private bool _leftHeldPrev;
        private int _lastAutoScrollMs;

        // Per-frame hover hits computed while drawing both grids.
        private GridSide _hoverOccupiedSide;
        private int _hoverOccupiedSlot = -1;
        private GridSide _hoverCellSide;
        private int _hoverCellSlot = -1;

        private string _title = string.Empty;
        private string _notice = string.Empty;
        private long _noticeUntilMs;
        private long _lastNowMs;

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
            _playerScrollRow = 0;
            _npcScrollRow = 0;
            _draggingPlayerScrollbar = false;
            _draggingNpcScrollbar = false;
            _selectedSide = GridSide.None;
            _selectedSlot = -1;
            _pressSide = GridSide.None;
            _pressSlot = -1;
            _pressArmed = false;
            _dragSide = GridSide.None;
            _dragSlot = -1;
            _leftHeldPrev = false;
            _hoverOccupiedSide = GridSide.None;
            _hoverOccupiedSlot = -1;
            _hoverCellSide = GridSide.None;
            _hoverCellSlot = -1;
            _lastAutoScrollMs = 0;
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

            _lastNowMs = nowMs;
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

            InventoryUiLayout.LootBounds layout = InventoryUiLayout.ComputeLootBounds(GameScreen.AspectRatio);

            if (!_waitAcceptRelease && lootCount > 0 && EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Jump))
            {
                _onTakeAll?.Invoke();
                return;
            }

            // Fullscreen dimmed backdrop + exact same centered HUD card shell as InventoryUi.
            UiKit.Backdrop(_ui, layout.ScreenW);
            UiKit.Card(
                _ui,
                layout.Card.X,
                layout.Card.Y,
                layout.Card.W,
                layout.Card.H,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1f,
                    topAccentHeight: 0f));

            if (DrawHeader(layout.Header))
            {
                return;
            }

            _hoverOccupiedSide = GridSide.None;
            _hoverOccupiedSlot = -1;
            _hoverCellSide = GridSide.None;
            _hoverCellSlot = -1;

            DrawPlayerPanel(layout);
            DrawNpcPanel(layout, loot);

            HandlePointerGestures(layout, loot);
            DrawDragGhost(loot);
            _ui.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(_catalog?.CatalogPath));
        }

        private bool DrawHeader(InventoryUiLayout.RectF header)
        {
            const float btnH = 34f;
            float btnY = header.Y + (header.H - btnH) * 0.5f;

            // Left: "< Kembali" matching InventoryUi header style.
            if (UiKit.BackButton(_ui, header.X, btnY, btnH, out float backW))
            {
                _onClose?.Invoke();
                return true;
            }

            // Badge "GELEDAH".
            float badgeX = header.X + backW + 10f;
            float badgeTextW = _ui.MeasureTextWidth("GELEDAH", 0.19f, Font.ChaletLondon);
            float badgeW = badgeTextW + 18f;
            const float badgeH = 24f;
            float badgeY = header.Y + (header.H - badgeH) * 0.5f;
            UiKit.Badge(
                _ui,
                badgeX,
                badgeY,
                badgeW,
                badgeH,
                "GELEDAH",
                new UiBadgeProps(
                    variant: UiVariant.Accent,
                    textScale: 0.19f));

            // Right: Cash box + hint.
            float rightEdge = header.Right;
            int npcMoney = _getNpcMoney?.Invoke() ?? -1;
            if (npcMoney >= 0)
            {
                string cashText = InventoryPalette.Cash(npcMoney);
                float cashTextW = _ui.MeasureTextWidth(cashText, UiType.Small, Font.ChaletLondon);
                float cashW = Math.Max(88f, cashTextW + 24f);
                float cashX = rightEdge - cashW;
                UiKit.Badge(
                    _ui,
                    cashX,
                    btnY,
                    cashW,
                    btnH,
                    cashText,
                    new UiBadgeProps(
                        background: UiColors.Surface,
                        textColor: UiColors.Success,
                        borderColor: UiColors.OutlineVariant,
                        outlineThickness: 1f,
                        textScale: UiType.Small));
                rightEdge = cashX - 14f;
            }

            bool hasNotice = !string.IsNullOrEmpty(_notice) && _lastNowMs <= _noticeUntilMs;
            string hintText = hasNotice ? _notice : "Drag antar tas · Klik item NPC untuk ambil";
            Color hintColor = hasNotice ? UiColors.Warning : UiColors.TextSecondary;
            float hintW = _ui.MeasureTextWidth(hintText, 0.18f, Font.ChaletLondon);
            float titleX = badgeX + badgeW + 12f;
            if (rightEdge - titleX > hintW + 170f)
            {
                _ui.DrawTextCenteredY(hintText, rightEdge, btnY, btnH, 0.18f, hintColor, Alignment.Right, Font.ChaletLondon);
                rightEdge -= hintW + 16f;
            }

            string rawTitle = string.IsNullOrEmpty(_title) ? "TAS TARGET: NPC" : _title;
            float maxTitleW = Math.Max(60f, rightEdge - titleX);
            string fittedTitle = _ui.FitTextWithEllipsis(rawTitle, maxTitleW, 0.34f, Font.ChaletComprimeCologne);
            _ui.DrawTextCenteredY(fittedTitle, titleX, btnY, btnH, 0.34f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            return false;
        }

        private void DrawPlayerPanel(InventoryUiLayout.LootBounds layout)
        {
            InventoryUiLayout.RectF panel = layout.PlayerPanel;
            UiKit.Card(
                _ui,
                panel.X,
                panel.Y,
                panel.W,
                panel.H,
                new UiCardProps(
                    background: UiColors.Surface,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1f,
                    topAccentHeight: 0f));

            float innerX = layout.PlayerGrid.X;
            float innerW = layout.PlayerBottomBar.W;
            float headerY = panel.Y + 14f;
            const float headerH = 38f;

            InventoryPalette.DrawBackpackGlyph(_ui, innerX, headerY + 11f, UiColors.Success);
            _ui.DrawTextCenteredY("TAS ANDA", innerX + 24f, headerY, headerH, UiType.Subhead, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float totalKg = _inventory?.Inventory.TotalWeightGrams() / 1000f ?? 0f;
            float fraction = Math.Max(0f, Math.Min(1f, totalKg / InventoryData.MaxWeightKg));
            string weightText = InventoryPalette.Weight(totalKg, InventoryData.MaxWeightKg);
            DrawPanelWeight(innerX + innerW, headerY, headerH, weightText, fraction, fraction >= 0.85f ? UiColors.Warning : UiColors.Success);

            UiKit.Divider(_ui, innerX, headerY + headerH + 2f, innerW, 1f, UiColors.OutlineVariant);

            if (_selectedSide == GridSide.Player && (_selectedSlot < 0 || _inventory?.Inventory.GetSlot(_selectedSlot) == null))
            {
                _selectedSide = GridSide.None;
                _selectedSlot = -1;
            }

            UpdateGridScroll(
                layout.PlayerGrid,
                layout.PlayerScrollTrack,
                ref _playerScrollRow,
                ref _draggingPlayerScrollbar);

            DrawConnectedGrid(
                GridSide.Player,
                layout.PlayerGrid,
                layout.CellSize,
                _playerScrollRow,
                slot => _inventory?.Inventory.GetSlot(slot));

            DrawScrollbar(
                layout.PlayerScrollTrack,
                ref _playerScrollRow,
                ref _draggingPlayerScrollbar);

            // Bottom bar: selected item summary + quick "KIRIM ->" transfer button when a player item is selected.
            InventoryUiLayout.RectF bar = layout.PlayerBottomBar;
            _ui.DrawRect(bar.X, bar.Y - 7f, bar.W, 1f, InventoryPalette.OutlineVariant);

            InventoryItem selectedPlayerItem = _selectedSide == GridSide.Player && _selectedSlot >= 0
                ? _inventory?.Inventory.GetSlot(_selectedSlot)
                : null;
            ItemDef selDef = null;
            bool hasSelection = selectedPlayerItem != null && _catalog.TryGet(selectedPlayerItem.DefName, out selDef);

            const float sendBtnW = 104f;
            if (hasSelection && selDef != null)
            {
                float sendX = bar.Right - sendBtnW;
                bool sendHovered = _ui.Hit(sendX, bar.Y, sendBtnW, bar.H);
                _ui.DrawRect(sendX, bar.Y, sendBtnW, bar.H, sendHovered ? InventoryPalette.SlotActive : InventoryPalette.SlotHover);
                _ui.DrawOutline(sendX, bar.Y, sendBtnW, bar.H, 1f, sendHovered ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
                _ui.DrawTextCenteredY("TARUH ->", sendX + sendBtnW * 0.5f, bar.Y, bar.H, 0.20f, sendHovered ? InventoryPalette.Accent : InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);

                if (sendHovered && _ui.LeftJustPressed)
                {
                    if (_onTransferPlayerToNpc != null && _onTransferPlayerToNpc(_selectedSlot, -1))
                    {
                        _selectedSide = GridSide.None;
                        _selectedSlot = -1;
                    }
                }
                else
                {
                    float stackKg = (selDef.WeightGrams * Math.Max(1, selectedPlayerItem.Amount)) / 1000f;
                    string qtyLabel = InventoryPalette.FormatDetailQuantity(selDef, selectedPlayerItem.Amount);
                    string info = string.Format(
                        System.Globalization.CultureInfo.InvariantCulture,
                        "{0} · {1} ({2:0.0} kg)",
                        selDef.Label,
                        qtyLabel,
                        stackKg);
                    string fitted = _ui.FitTextWithEllipsis(info, sendX - bar.X - 10f, 0.20f, Font.ChaletLondon);
                    _ui.DrawTextCenteredY(fitted, bar.X, bar.Y, bar.H, 0.20f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
                }
            }
            else
            {
                int occupiedCount = CountOccupiedPlayerSlots();
                string hint = $"Drag ke kanan untuk taruh  ·  {occupiedCount}/{InventoryData.MaxSlots} slot";
                string fitted = _ui.FitTextWithEllipsis(hint, bar.W, 0.19f, Font.ChaletLondon);
                _ui.DrawTextCenteredY(fitted, bar.X, bar.Y, bar.H, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            }
        }

        private void DrawNpcPanel(InventoryUiLayout.LootBounds layout, IReadOnlyList<InventoryItem> loot)
        {
            InventoryUiLayout.RectF panel = layout.NpcPanel;
            UiKit.Card(
                _ui,
                panel.X,
                panel.Y,
                panel.W,
                panel.H,
                new UiCardProps(
                    background: UiColors.Surface,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1f,
                    topAccentHeight: 0f));

            float innerX = layout.NpcGrid.X;
            float innerW = layout.TakeAllButton.W;
            float headerY = panel.Y + 14f;
            const float headerH = 38f;

            InventoryPalette.DrawTargetGlyph(_ui, innerX, headerY + 11f, UiColors.Success);
            _ui.DrawTextCenteredY("TAS TARGET", innerX + 24f, headerY, headerH, UiType.Subhead, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float lootKg = NpcLootEvaluator.TotalWeightGrams(loot, ResolveDef) / 1000f;
            float fraction = Math.Max(0f, Math.Min(1f, lootKg / NpcMaxWeightKg));
            string weightText = InventoryPalette.Weight(lootKg, NpcMaxWeightKg);
            DrawPanelWeight(innerX + innerW, headerY, headerH, weightText, fraction, UiColors.Success);

            UiKit.Divider(_ui, innerX, headerY + headerH + 2f, innerW, 1f, UiColors.OutlineVariant);

            UpdateGridScroll(
                layout.NpcGrid,
                layout.NpcScrollTrack,
                ref _npcScrollRow,
                ref _draggingNpcScrollbar);

            DrawConnectedGrid(
                GridSide.Npc,
                layout.NpcGrid,
                layout.CellSize,
                _npcScrollRow,
                slot => NpcLootEvaluator.GetLootAtSlot(loot, slot));

            DrawScrollbar(
                layout.NpcScrollTrack,
                ref _npcScrollRow,
                ref _draggingNpcScrollbar);

            // Bottom divider + full-width pink "AMBIL SEMUA" button.
            InventoryUiLayout.RectF btn = layout.TakeAllButton;
            UiKit.Divider(_ui, btn.X, btn.Y - 7f, btn.W, 1f, UiColors.OutlineVariant);

            int lootCount = loot?.Count ?? 0;
            if (UiKit.Button(
                _ui,
                btn.X,
                btn.Y,
                btn.W,
                btn.H,
                "AMBIL SEMUA",
                new UiButtonProps(
                    variant: UiVariant.Accent,
                    size: UiSize.Sm,
                    disabled: lootCount == 0)))
            {
                _onTakeAll?.Invoke();
            }
        }

        private void UpdateGridScroll(
            InventoryUiLayout.RectF gridBox,
            InventoryUiLayout.RectF track,
            ref int scrollRow,
            ref bool draggingTrack)
        {
            int maxScroll = InventoryUiLayout.ComputeMaxScrollRows(
                InventoryData.MaxSlots,
                InventoryUiLayout.GridColumns,
                InventoryUiLayout.LootVisibleRows);
            if (maxScroll <= 0)
            {
                scrollRow = 0;
                draggingTrack = false;
                return;
            }

            bool pointerOverGrid = _ui.Hit(gridBox.X, gridBox.Y, track.Right - gridBox.X, gridBox.H);
            if (pointerOverGrid)
            {
                if (_ui.ScrollUp)
                {
                    scrollRow = Math.Max(0, scrollRow - 1);
                }
                else if (_ui.ScrollDown)
                {
                    scrollRow = Math.Min(maxScroll, scrollRow + 1);
                }
            }

            if (_dragSide != GridSide.None && pointerOverGrid)
            {
                int nowMs = Game.GameTime;
                if (nowMs - _lastAutoScrollMs >= AutoScrollIntervalMs)
                {
                    if (_ui.Cursor.Y <= gridBox.Y + 24f && scrollRow > 0)
                    {
                        scrollRow--;
                        _lastAutoScrollMs = nowMs;
                    }
                    else if (_ui.Cursor.Y >= gridBox.Bottom - 24f && scrollRow < maxScroll)
                    {
                        scrollRow++;
                        _lastAutoScrollMs = nowMs;
                    }
                }
            }

            scrollRow = InventoryUiLayout.ClampScrollRow(
                scrollRow,
                InventoryData.MaxSlots,
                InventoryUiLayout.GridColumns,
                InventoryUiLayout.LootVisibleRows);
        }

        private void DrawConnectedGrid(
            GridSide side,
            InventoryUiLayout.RectF box,
            float cellSize,
            int scrollRow,
            Func<int, InventoryItem> getSlot)
        {
            _ui.DrawRect(box.X, box.Y, box.W, box.H, InventoryPalette.SurfaceElevated);

            for (int vRow = 0; vRow < InventoryUiLayout.LootVisibleRows; vRow++)
            {
                for (int col = 0; col < InventoryUiLayout.GridColumns; col++)
                {
                    int slot = (scrollRow + vRow) * InventoryUiLayout.GridColumns + col;
                    if (slot >= InventoryData.MaxSlots)
                    {
                        continue;
                    }

                    float sx = box.X + 1f + col * cellSize;
                    float sy = box.Y + 1f + vRow * cellSize;

                    InventoryItem item = getSlot(slot);
                    bool hovered = _ui.Hit(sx, sy, cellSize, cellSize);

                    if (hovered)
                    {
                        _hoverCellSide = side;
                        _hoverCellSlot = slot;
                        if (item != null)
                        {
                            _hoverOccupiedSide = side;
                            _hoverOccupiedSlot = slot;
                        }
                    }

                    bool isSelected = _selectedSide == side && _selectedSlot == slot;
                    bool isDragged = _dragSide == side && _dragSlot == slot;
                    bool isDropTarget = hovered && _dragSide != GridSide.None && !(_dragSide == side && _dragSlot == slot);

                    if (item == null)
                    {
                        Color emptyFill = isDropTarget ? InventoryPalette.SlotHover : InventoryPalette.EmptySlot;
                        _ui.DrawRect(sx, sy, cellSize, cellSize, emptyFill);
                        if (isDropTarget)
                        {
                            _ui.DrawOutline(sx + 1f, sy + 1f, cellSize - 2f, cellSize - 2f, 1.5f, InventoryPalette.Accent);
                        }
                        continue;
                    }

                    Color cellFill = isSelected
                        ? InventoryPalette.SlotActive
                        : (hovered ? InventoryPalette.SlotHover : InventoryPalette.Slot);
                    _ui.DrawRect(sx, sy, cellSize, cellSize, cellFill);

                    if (isSelected)
                    {
                        _ui.DrawOutline(sx, sy, cellSize, cellSize, 2f, InventoryPalette.Accent);
                    }
                    else if (isDropTarget)
                    {
                        _ui.DrawOutline(sx, sy, cellSize, cellSize, 2f, InventoryPalette.AccentHover);
                    }
                    else if (hovered)
                    {
                        _ui.DrawOutline(sx, sy, cellSize, cellSize, 1f, InventoryPalette.Outline);
                    }

                    if (!_catalog.TryGet(item.DefName, out ItemDef def))
                    {
                        _ui.DrawTextCenteredY("?", sx + cellSize * 0.5f, sy, cellSize, 0.34f, InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);
                        continue;
                    }

                    Color iconTint = isDragged ? Color.FromArgb(90, 255, 255, 255) : InventoryPalette.White;
                    float iconSize = cellSize * 0.58f;
                    float iconInset = (cellSize - iconSize) * 0.5f;
                    string iconPath = InventorySlotPainter.GetIconPath(def, _catalog.CatalogPath);
                    InventorySlotPainter.DrawItemIcon(_ui, def, sx + iconInset, sy + iconInset - 2f, iconSize, iconTint, iconPath);

                    // Bottom-right quantity badge (matching InventoryUi).
                    string qty = InventoryPalette.FormatCellBadge(def, item.Amount);
                    Color qtyFg = def.IsMoneyItem ? InventoryPalette.Success : InventoryPalette.Text;
                    float qtyW = Math.Max(22f, _ui.MeasureTextWidth(qty, 0.18f, Font.ChaletLondon) + 8f);
                    const float qtyH = 18f;
                    float qx = sx + cellSize - qtyW - 3f;
                    float qy = sy + cellSize - qtyH - 3f;
                    _ui.DrawRect(qx, qy, qtyW, qtyH, InventoryPalette.BadgeBg);
                    _ui.DrawTextCenteredY(qty, qx + qtyW * 0.5f, qy, qtyH, 0.18f, qtyFg, Alignment.Center, Font.ChaletLondon);

                    if (def.IsWeaponType && item.Ammo > 0)
                    {
                        string ammoText = item.Ammo.ToString();
                        float aw = Math.Max(20f, _ui.MeasureTextWidth(ammoText, 0.17f, Font.ChaletLondon) + 8f);
                        const float ah = 17f;
                        _ui.DrawRect(sx + 3f, sy + cellSize - ah - 3f, aw, ah, InventoryPalette.BadgeBg);
                        _ui.DrawTextCenteredY(ammoText, sx + 3f + aw * 0.5f, sy + cellSize - ah - 3f, ah, 0.17f, InventoryPalette.Accent, Alignment.Center, Font.ChaletLondon);
                    }
                }
            }

            // Shared grid divider hairlines (only 8 rects per grid instead of per-cell borders).
            for (int c = 1; c < InventoryUiLayout.GridColumns; c++)
            {
                _ui.DrawRect(box.X + 1f + c * cellSize - 1f, box.Y + 1f, 1f, box.H - 2f, InventoryPalette.Divider);
            }

            for (int r = 1; r < InventoryUiLayout.LootVisibleRows; r++)
            {
                _ui.DrawRect(box.X + 1f, box.Y + 1f + r * cellSize - 1f, box.W - 2f, 1f, InventoryPalette.Divider);
            }

            _ui.DrawOutline(box.X, box.Y, box.W, box.H, 1f, InventoryPalette.OutlineVariant);
        }

        private void DrawScrollbar(InventoryUiLayout.RectF track, ref int scrollRow, ref bool dragging)
        {
            int maxScroll = InventoryUiLayout.ComputeMaxScrollRows(
                InventoryData.MaxSlots,
                InventoryUiLayout.GridColumns,
                InventoryUiLayout.LootVisibleRows);

            _ui.DrawRect(track.X, track.Y, track.W, track.H, InventoryPalette.SlotHover);
            if (maxScroll <= 0)
            {
                _ui.DrawRect(track.X, track.Y, track.W, track.H, InventoryPalette.SlotActive);
                dragging = false;
                return;
            }

            var (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumb(
                track.Y,
                track.H,
                scrollRow,
                InventoryUiLayout.TotalInventoryRows,
                InventoryUiLayout.LootVisibleRows);

            bool trackHit = _ui.Hit(track.X - 4f, track.Y, track.W + 8f, track.H);
            if (trackHit && _ui.LeftJustPressed)
            {
                dragging = true;
            }

            if (!_ui.LeftPressed)
            {
                dragging = false;
            }

            if (dragging)
            {
                float usableH = Math.Max(1f, track.H - thumbH);
                float norm = EvoVMath.ClampFloat((_ui.Cursor.Y - track.Y - thumbH * 0.5f) / usableH, 0f, 1f);
                scrollRow = (int)Math.Round(norm * maxScroll);
                (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumb(
                    track.Y,
                    track.H,
                    scrollRow,
                    InventoryUiLayout.TotalInventoryRows,
                    InventoryUiLayout.LootVisibleRows);
            }

            Color thumbCol = (dragging || trackHit) ? InventoryPalette.AccentHover : InventoryPalette.Accent;
            _ui.DrawRect(track.X, thumbY, track.W, thumbH, thumbCol);
        }

        private void HandlePointerGestures(InventoryUiLayout.LootBounds layout, IReadOnlyList<InventoryItem> loot)
        {
            PointF cursor = _ui.Cursor;

            // Right-click on any item performs quick transfer to the opposite bag.
            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.CursorCancel))
            {
                if (_hoverOccupiedSide == GridSide.Npc && _hoverOccupiedSlot >= 0)
                {
                    _onTransferNpcToPlayer?.Invoke(_hoverOccupiedSlot, -1);
                }
                else if (_hoverOccupiedSide == GridSide.Player && _hoverOccupiedSlot >= 0)
                {
                    _onTransferPlayerToNpc?.Invoke(_hoverOccupiedSlot, -1);
                }

                _leftHeldPrev = _ui.LeftPressed;
                return;
            }

            // 1. Left press on an occupied cell arms a click or drag gesture.
            if (_ui.LeftJustPressed && _hoverOccupiedSide != GridSide.None && _hoverOccupiedSlot >= 0)
            {
                _pressSide = _hoverOccupiedSide;
                _pressSlot = _hoverOccupiedSlot;
                _pressCursor = cursor;
                _pressArmed = true;

                if (_hoverOccupiedSide == GridSide.Player)
                {
                    _selectedSide = GridSide.Player;
                    _selectedSlot = _hoverOccupiedSlot;
                }
            }

            // 2. Moving past threshold while held promotes to drag.
            if (_pressArmed && _ui.LeftPressed)
            {
                float dx = cursor.X - _pressCursor.X;
                float dy = cursor.Y - _pressCursor.Y;
                if ((dx * dx) + (dy * dy) > DragThresholdPx * DragThresholdPx)
                {
                    _dragSide = _pressSide;
                    _dragSlot = _pressSlot;
                    _pressArmed = false;
                }
            }
            else if (!_pressArmed && !_ui.LeftPressed)
            {
                _pressSide = GridSide.None;
                _pressSlot = -1;
            }

            // 3. Release commits either drag-drop transfer/move OR click quick-transfer (for NPC items).
            if (!_ui.LeftPressed && _leftHeldPrev)
            {
                if (_dragSide != GridSide.None && _dragSlot >= 0)
                {
                    CommitDragDrop();
                    _dragSide = GridSide.None;
                    _dragSlot = -1;
                }
                else if (_pressArmed && _pressSide == GridSide.Npc && _pressSlot >= 0)
                {
                    // Quick-click on NPC item transfers straight to player bag.
                    if (_hoverOccupiedSide == GridSide.Npc && _hoverOccupiedSlot == _pressSlot)
                    {
                        _onTransferNpcToPlayer?.Invoke(_pressSlot, -1);
                    }
                }

                _pressArmed = false;
                _pressSide = GridSide.None;
                _pressSlot = -1;
            }

            // 4. Clicking outside card clears player selection.
            if (_ui.LeftJustPressed && _hoverOccupiedSide == GridSide.None && !layout.Card.Contains(cursor.X, cursor.Y))
            {
                _selectedSide = GridSide.None;
                _selectedSlot = -1;
            }

            _leftHeldPrev = _ui.LeftPressed;
        }

        private void CommitDragDrop()
        {
            if (_hoverCellSide == GridSide.None || _hoverCellSlot < 0)
            {
                return;
            }

            if (_dragSide == _hoverCellSide && _dragSlot == _hoverCellSlot)
            {
                return;
            }

            if (_dragSide == GridSide.Player && _hoverCellSide == GridSide.Player)
            {
                if (_inventory.MoveSlot(_dragSlot, _hoverCellSlot))
                {
                    _selectedSide = GridSide.Player;
                    _selectedSlot = _hoverCellSlot;
                }
                return;
            }

            if (_dragSide == GridSide.Player && _hoverCellSide == GridSide.Npc)
            {
                if (_onTransferPlayerToNpc != null && _onTransferPlayerToNpc(_dragSlot, _hoverCellSlot))
                {
                    _selectedSide = GridSide.None;
                    _selectedSlot = -1;
                }
                return;
            }

            if (_dragSide == GridSide.Npc && _hoverCellSide == GridSide.Player)
            {
                if (_onTransferNpcToPlayer != null && _onTransferNpcToPlayer(_dragSlot, _hoverCellSlot))
                {
                    _selectedSide = GridSide.Player;
                    _selectedSlot = _hoverCellSlot;
                }
                return;
            }

            if (_dragSide == GridSide.Npc && _hoverCellSide == GridSide.Npc)
            {
                _onMoveNpcSlot?.Invoke(_dragSlot, _hoverCellSlot);
            }
        }

        private void DrawDragGhost(IReadOnlyList<InventoryItem> loot)
        {
            if (_dragSide == GridSide.None || _dragSlot < 0)
            {
                return;
            }

            InventoryItem item = _dragSide == GridSide.Player
                ? _inventory?.Inventory.GetSlot(_dragSlot)
                : NpcLootEvaluator.GetLootAtSlot(loot, _dragSlot);
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                return;
            }

            const float ghostSize = 62f;
            float gx = _ui.Cursor.X - ghostSize * 0.5f;
            float gy = _ui.Cursor.Y - ghostSize * 0.5f;
            _ui.DrawRect(gx, gy, ghostSize, ghostSize, Color.FromArgb(205, InventoryPalette.Surface.R, InventoryPalette.Surface.G, InventoryPalette.Surface.B));
            _ui.DrawOutline(gx, gy, ghostSize, ghostSize, 1.5f, InventoryPalette.Accent);

            string iconPath = InventorySlotPainter.GetIconPath(def, _catalog.CatalogPath);
            InventorySlotPainter.DrawItemIcon(_ui, def, gx + 6f, gy + 6f, ghostSize - 12f, Color.FromArgb(230, 255, 255, 255), iconPath);
        }

        private void DrawPanelWeight(float rightEdge, float headerY, float headerH, string weightText, float fraction, Color barColor)
        {
            const float barW = 88f;
            const float barH = 6f;
            float barX = rightEdge - barW;
            float barY = headerY + (headerH - barH) * 0.5f;

            UiKit.ProgressBar(_ui, barX, barY, barW, barH, fraction, fillColor: barColor);
            _ui.DrawTextCenteredY(weightText, barX - 10f, headerY, headerH, 0.20f, UiColors.Text, Alignment.Right, Font.ChaletLondon);
        }

        private int CountOccupiedPlayerSlots()
        {
            int count = 0;
            InventoryData inv = _inventory?.Inventory;
            for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
            {
                if (inv?.GetSlot(slot) != null)
                {
                    count++;
                }
            }

            return count;
        }

        private ItemDef ResolveDef(string name)
        {
            return _catalog.TryGet(name, out ItemDef def) ? def : null;
        }
    }
}
