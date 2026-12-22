using System;
using EvoV.Core;
using System.Drawing;
using System.Globalization;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Interiors
{
    /// <summary>
    /// Dual-grid Apartment Stash HUD reusing <see cref="InventoryUiLayout.ComputeLootBounds"/>
    /// and Matcha Noir &amp; Hot Pink styling:
    /// - Left panel: TAS ANDA (30 slots, 45 kg) + SIMPAN -&gt; button
    /// - Right panel: STASH APARTEMEN (60 slots, 200 kg scrollable) + AMBIL SEMUA button
    /// - Full 2-way drag-and-drop, click stash item to take, intra-grid rearrange.
    /// </summary>
    internal sealed class StashUi
    {
        private enum GridSide
        {
            None = 0,
            Player = 1,
            Stash = 2
        }

        private const float DragThresholdPx = 6f;

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();

        private readonly Func<StashContainerData> _getStash;
        private readonly Func<bool> _isBlocked;
        private readonly Func<int, int, bool> _onTransferStashToPlayer;
        private readonly Func<int, int, bool> _onTransferPlayerToStash;
        private readonly Func<int, int, bool> _onMoveStashSlot;
        private readonly Action _onTakeAll;
        private readonly Action _onClose;

        private bool _waitAcceptRelease;
        private int _playerScrollRow;
        private int _stashScrollRow;
        private bool _draggingPlayerScrollbar;
        private bool _draggingStashScrollbar;

        private GridSide _selectedSide;
        private int _selectedSlot = -1;
        private GridSide _pressSide;
        private int _pressSlot = -1;
        private PointF _pressCursor;
        private bool _pressArmed;
        private GridSide _dragSide;
        private int _dragSlot = -1;
        private bool _leftHeldPrev;

        private GridSide _hoverOccupiedSide;
        private int _hoverOccupiedSlot = -1;
        private GridSide _hoverCellSide;
        private int _hoverCellSlot = -1;

        private string _title = "STASH APARTEMEN";
        private string _notice = string.Empty;
        private long _noticeUntilMs;
        private long _lastNowMs;

        public StashUi(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<StashContainerData> getStash,
            Func<bool> isBlocked,
            Func<int, int, bool> onTransferStashToPlayer,
            Func<int, int, bool> onTransferPlayerToStash,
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

        public void SetTitle(string title)
        {
            _title = string.IsNullOrWhiteSpace(title) ? "STASH APARTEMEN" : title;
        }

        public void Notify(string message, long nowMs, long durationMs = 2000)
        {
            _notice = message ?? string.Empty;
            _noticeUntilMs = nowMs + durationMs;
        }

        public void ResetInputState()
        {
            _ui.ResetInputState();
            _playerScrollRow = 0;
            _stashScrollRow = 0;
            _draggingPlayerScrollbar = false;
            _draggingStashScrollbar = false;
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
            _waitAcceptRelease = true;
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

            _lastNowMs = nowMs;
            InventoryUiLayout.LootBounds layout = InventoryUiLayout.ComputeLootBounds(GameScreen.AspectRatio);

            _ui.DrawRect(0f, 0f, layout.ScreenW, 1080f, InventoryPalette.Backdrop);
            _ui.DrawRect(layout.Card.X, layout.Card.Y, layout.Card.W, layout.Card.H, InventoryPalette.Bg);
            _ui.DrawOutline(layout.Card.X, layout.Card.Y, layout.Card.W, layout.Card.H, 1f, InventoryPalette.OutlineVariant);

            if (DrawHeader(layout.Header))
            {
                return;
            }

            _hoverOccupiedSide = GridSide.None;
            _hoverOccupiedSlot = -1;
            _hoverCellSide = GridSide.None;
            _hoverCellSlot = -1;

            DrawPlayerPanel(layout);
            DrawStashPanel(layout, stash);

            HandlePointerGestures(stash);
            DrawDragGhost(stash);
            _ui.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(_catalog?.CatalogPath));
        }

        private bool DrawHeader(InventoryUiLayout.RectF header)
        {
            const float btnH = 34f;
            float btnY = header.Y + (header.H - btnH) * 0.5f;

            float kembaliW = _ui.MeasureTextWidth("Kembali", 0.27f, Font.ChaletComprimeCologne);
            float backW = 14f + 10f + kembaliW + 12f;
            bool backHovered = _ui.Hit(header.X, btnY, backW, btnH);
            Color backFg = backHovered ? InventoryPalette.Accent : InventoryPalette.TextSecondary;
            InventoryPalette.DrawChevronLeft(_ui, header.X + 4f, btnY + (btnH - 11f) * 0.5f, backFg);
            _ui.DrawTextCenteredY("Kembali", header.X + 18f, btnY, btnH, 0.27f, backFg, Alignment.Left, Font.ChaletComprimeCologne);

            if (backHovered && _ui.LeftJustPressed)
            {
                _onClose?.Invoke();
                return true;
            }

            float badgeX = header.X + backW + 10f;
            float badgeTextW = _ui.MeasureTextWidth("STASH", 0.19f, Font.ChaletLondon);
            float badgeW = badgeTextW + 18f;
            const float badgeH = 24f;
            float badgeY = header.Y + (header.H - badgeH) * 0.5f;
            _ui.DrawRect(badgeX, badgeY, badgeW, badgeH, InventoryPalette.Success);
            _ui.DrawTextCenteredY("STASH", badgeX + badgeW * 0.5f, badgeY, badgeH, 0.19f, Color.FromArgb(255, 1, 58, 0), Alignment.Center, Font.ChaletLondon);

            float rightEdge = header.Right;
            bool hasNotice = !string.IsNullOrEmpty(_notice) && _lastNowMs <= _noticeUntilMs;
            string hintText = hasNotice ? _notice : "Drag antar tas · Klik item stash untuk ambil";
            Color hintColor = hasNotice ? InventoryPalette.Warning : InventoryPalette.TextSecondary;
            float hintW = _ui.MeasureTextWidth(hintText, 0.18f, Font.ChaletLondon);
            float titleX = badgeX + badgeW + 12f;
            if (rightEdge - titleX > hintW + 170f)
            {
                _ui.DrawTextCenteredY(hintText, rightEdge, btnY, btnH, 0.18f, hintColor, Alignment.Right, Font.ChaletLondon);
                rightEdge -= hintW + 16f;
            }

            float maxTitleW = Math.Max(60f, rightEdge - titleX);
            string fittedTitle = _ui.FitTextWithEllipsis(_title, maxTitleW, 0.34f, Font.ChaletComprimeCologne);
            _ui.DrawTextCenteredY(fittedTitle, titleX, btnY, btnH, 0.34f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            return false;
        }

        private void DrawPlayerPanel(InventoryUiLayout.LootBounds layout)
        {
            InventoryUiLayout.RectF panel = layout.PlayerPanel;
            _ui.DrawRect(panel.X, panel.Y, panel.W, panel.H, InventoryPalette.Surface);
            _ui.DrawOutline(panel.X, panel.Y, panel.W, panel.H, 1f, InventoryPalette.OutlineVariant);

            float innerX = layout.PlayerGrid.X;
            float innerW = layout.PlayerBottomBar.W;
            float headerY = panel.Y + 14f;
            const float headerH = 38f;

            InventoryPalette.DrawBackpackGlyph(_ui, innerX, headerY + 11f, InventoryPalette.Success);
            _ui.DrawTextCenteredY("TAS ANDA", innerX + 24f, headerY, headerH, 0.30f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float totalKg = (_inventory?.Inventory.TotalWeightGrams() ?? 0f) / 1000f;
            float fraction = Math.Max(0f, Math.Min(1f, totalKg / InventoryData.MaxWeightKg));
            string weightText = InventoryPalette.Weight(totalKg, InventoryData.MaxWeightKg);
            DrawPanelWeight(innerX + innerW, headerY, headerH, weightText, fraction, fraction >= 0.85f ? InventoryPalette.Warning : InventoryPalette.Success);

            _ui.DrawRect(innerX, headerY + headerH + 2f, innerW, 1f, InventoryPalette.OutlineVariant);

            if (_selectedSide == GridSide.Player && (_selectedSlot < 0 || _inventory?.Inventory.GetSlot(_selectedSlot) == null))
            {
                _selectedSide = GridSide.None;
                _selectedSlot = -1;
            }

            UpdateGridScroll(
                InventoryData.MaxSlots,
                layout.PlayerGrid,
                layout.PlayerScrollTrack,
                ref _playerScrollRow,
                ref _draggingPlayerScrollbar);

            DrawConnectedGrid(
                GridSide.Player,
                InventoryData.MaxSlots,
                layout.PlayerGrid,
                layout.CellSize,
                _playerScrollRow,
                slot => _inventory?.Inventory.GetSlot(slot));

            DrawScrollbar(
                InventoryData.MaxSlots,
                layout.PlayerScrollTrack,
                ref _playerScrollRow,
                ref _draggingPlayerScrollbar);

            InventoryUiLayout.RectF bar = layout.PlayerBottomBar;
            _ui.DrawRect(bar.X, bar.Y - 7f, bar.W, 1f, InventoryPalette.OutlineVariant);

            InventoryItem selectedPlayerItem = _selectedSide == GridSide.Player && _selectedSlot >= 0
                ? _inventory?.Inventory.GetSlot(_selectedSlot)
                : null;
            ItemDef selDef = null;
            bool hasSelection = selectedPlayerItem != null && _catalog.TryGet(selectedPlayerItem.DefName, out selDef);

            const float sendBtnW = 112f;
            if (hasSelection && selDef != null)
            {
                float sendX = bar.Right - sendBtnW;
                bool sendHovered = _ui.Hit(sendX, bar.Y, sendBtnW, bar.H);
                _ui.DrawRect(sendX, bar.Y, sendBtnW, bar.H, sendHovered ? InventoryPalette.SlotActive : InventoryPalette.SlotHover);
                _ui.DrawOutline(sendX, bar.Y, sendBtnW, bar.H, 1f, sendHovered ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
                _ui.DrawTextCenteredY("SIMPAN ->", sendX + sendBtnW * 0.5f, bar.Y, bar.H, 0.20f, sendHovered ? InventoryPalette.Accent : InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);

                if (sendHovered && _ui.LeftJustPressed)
                {
                    if (_onTransferPlayerToStash != null && _onTransferPlayerToStash(_selectedSlot, -1))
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
                int occupiedCount = _inventory?.Inventory.Items.Count ?? 0;
                string hint = $"Drag ke kanan untuk simpan  ·  {occupiedCount}/{InventoryData.MaxSlots} slot";
                string fitted = _ui.FitTextWithEllipsis(hint, bar.W, 0.19f, Font.ChaletLondon);
                _ui.DrawTextCenteredY(fitted, bar.X, bar.Y, bar.H, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            }
        }

        private void DrawStashPanel(InventoryUiLayout.LootBounds layout, StashContainerData stash)
        {
            InventoryUiLayout.RectF panel = layout.NpcPanel;
            _ui.DrawRect(panel.X, panel.Y, panel.W, panel.H, InventoryPalette.Surface);
            _ui.DrawOutline(panel.X, panel.Y, panel.W, panel.H, 1f, InventoryPalette.OutlineVariant);

            float innerX = layout.NpcGrid.X;
            float innerW = layout.TakeAllButton.W;
            float headerY = panel.Y + 14f;
            const float headerH = 38f;

            InventoryPalette.DrawBackpackGlyph(_ui, innerX, headerY + 11f, InventoryPalette.Accent);
            _ui.DrawTextCenteredY("BRANKAS APARTEMEN", innerX + 24f, headerY, headerH, 0.30f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float stashKg = stash.TotalWeightGrams(ResolveWeight) / 1000f;
            float maxKg = Math.Max(1f, stash.MaxWeightKg);
            float fraction = Math.Max(0f, Math.Min(1f, stashKg / maxKg));
            string weightText = InventoryPalette.Weight(stashKg, maxKg);
            DrawPanelWeight(innerX + innerW, headerY, headerH, weightText, fraction, fraction >= 0.85f ? InventoryPalette.Warning : InventoryPalette.Success);

            _ui.DrawRect(innerX, headerY + headerH + 2f, innerW, 1f, InventoryPalette.OutlineVariant);

            UpdateGridScroll(
                stash.MaxSlots,
                layout.NpcGrid,
                layout.NpcScrollTrack,
                ref _stashScrollRow,
                ref _draggingStashScrollbar);

            DrawConnectedGrid(
                GridSide.Stash,
                stash.MaxSlots,
                layout.NpcGrid,
                layout.CellSize,
                _stashScrollRow,
                slot => stash.GetSlot(slot));

            DrawScrollbar(
                stash.MaxSlots,
                layout.NpcScrollTrack,
                ref _stashScrollRow,
                ref _draggingStashScrollbar);

            InventoryUiLayout.RectF btn = layout.TakeAllButton;
            _ui.DrawRect(btn.X, btn.Y - 7f, btn.W, 1f, InventoryPalette.OutlineVariant);

            bool canTakeAll = stash.Items.Count > 0;
            bool btnHovered = canTakeAll && _ui.Hit(btn.X, btn.Y, btn.W, btn.H);
            Color btnBg = !canTakeAll
                ? InventoryPalette.ActionDisabledBg
                : (btnHovered ? InventoryPalette.AccentHover : InventoryPalette.Accent);
            Color btnFg = !canTakeAll ? InventoryPalette.ActionDisabledFg : InventoryPalette.OnAccent;

            _ui.DrawRect(btn.X, btn.Y, btn.W, btn.H, btnBg);
            _ui.DrawTextCenteredY("AMBIL SEMUA", btn.X + btn.W * 0.5f, btn.Y, btn.H, 0.24f, btnFg, Alignment.Center, Font.ChaletLondon);
            if (btnHovered && _ui.LeftJustPressed)
            {
                _onTakeAll?.Invoke();
            }
        }

        private void UpdateGridScroll(
            int totalSlots,
            InventoryUiLayout.RectF gridBox,
            InventoryUiLayout.RectF track,
            ref int scrollRow,
            ref bool draggingTrack)
        {
            int maxScroll = InventoryUiLayout.ComputeMaxScrollRows(
                totalSlots,
                InventoryUiLayout.GridColumns,
                InventoryUiLayout.LootVisibleRows);
            if (maxScroll <= 0)
            {
                scrollRow = 0;
                draggingTrack = false;
                return;
            }

            if (_ui.Hit(gridBox.X, gridBox.Y, track.Right - gridBox.X, gridBox.H))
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

            scrollRow = Math.Max(0, Math.Min(maxScroll, scrollRow));
        }

        private void DrawConnectedGrid(
            GridSide side,
            int maxSlots,
            InventoryUiLayout.RectF gridBox,
            float cellSize,
            int scrollRow,
            Func<int, InventoryItem> getSlot)
        {
            const int cols = InventoryUiLayout.GridColumns;
            const int visibleRows = InventoryUiLayout.LootVisibleRows;

            _ui.DrawRect(gridBox.X, gridBox.Y, gridBox.W, gridBox.H, InventoryPalette.SurfaceElevated);

            for (int r = 0; r < visibleRows; r++)
            {
                int logicalRow = scrollRow + r;
                for (int c = 0; c < cols; c++)
                {
                    int slot = logicalRow * cols + c;
                    if (slot >= maxSlots)
                    {
                        continue;
                    }

                    float cx = gridBox.X + c * cellSize;
                    float cy = gridBox.Y + r * cellSize;
                    bool hovered = _ui.Hit(cx, cy, cellSize, cellSize);
                    InventoryItem item = getSlot(slot);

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

                    bool selected = _selectedSide == side && _selectedSlot == slot;
                    bool dragSource = _dragSide == side && _dragSlot == slot;
                    bool hotbar = side == GridSide.Player && slot < 5;
                    bool equipped = side == GridSide.Player && _inventory != null && _inventory.IsSlotEquipped(slot);

                    ItemDef def = null;
                    if (item != null)
                    {
                        _catalog.TryGet(item.DefName, out def);
                    }

                    DrawSlotCell(
                        cx,
                        cy,
                        cellSize,
                        item,
                        def,
                        hovered,
                        selected,
                        dragSource,
                        isDragTarget: _dragSide != GridSide.None && hovered && !dragSource,
                        isEquipped: equipped,
                        hotbarNumber: hotbar ? slot + 1 : 0);
                }
            }

            _ui.DrawOutline(gridBox.X, gridBox.Y, gridBox.W, gridBox.H, 1f, InventoryPalette.OutlineVariant);
        }

        private void DrawScrollbar(int totalSlots, InventoryUiLayout.RectF track, ref int scrollRow, ref bool dragging)
        {
            int maxScroll = InventoryUiLayout.ComputeMaxScrollRows(
                totalSlots,
                InventoryUiLayout.GridColumns,
                InventoryUiLayout.LootVisibleRows);
            if (maxScroll <= 0)
            {
                return;
            }

            _ui.DrawRect(track.X, track.Y, track.W, track.H, InventoryPalette.EmptySlot);

            float thumbH = Math.Max(34f, track.H * (InventoryUiLayout.LootVisibleRows / (float)(InventoryUiLayout.LootVisibleRows + maxScroll)));
            float travel = Math.Max(1f, track.H - thumbH);
            float thumbY = track.Y + travel * (scrollRow / (float)maxScroll);

            bool hitTrack = _ui.Hit(track.X - 4f, track.Y, track.W + 8f, track.H);
            if (hitTrack && _ui.LeftJustPressed)
            {
                dragging = true;
            }

            if (dragging)
            {
                if (!_ui.LeftPressed)
                {
                    dragging = false;
                }
                else
                {
                    float norm = EvoVMath.ClampFloat((_ui.Cursor.Y - track.Y - thumbH * 0.5f) / travel, 0f, 1f);
                    scrollRow = (int)Math.Round(norm * maxScroll);
                }
            }

            _ui.DrawRect(track.X, thumbY, track.W, thumbH, (hitTrack || dragging) ? InventoryPalette.AccentHover : InventoryPalette.Accent);
        }

        private void DrawPanelWeight(float rightX, float headerY, float headerH, string weightText, float fraction, Color barColor)
        {
            const float barW = 92f;
            const float barH = 5f;
            float barX = rightX - barW;
            float barY = headerY + headerH - 9f;

            _ui.DrawText(weightText, rightX, headerY + 6f, 0.20f, InventoryPalette.TextSecondary, Alignment.Right, Font.ChaletLondon);
            _ui.DrawRect(barX, barY, barW, barH, InventoryPalette.EmptySlot);
            _ui.DrawRect(barX, barY, barW * EvoVMath.ClampFloat(fraction, 0f, 1f), barH, barColor);
        }

        private void HandlePointerGestures(StashContainerData stash)
        {
            if (_draggingPlayerScrollbar || _draggingStashScrollbar)
            {
                _pressArmed = false;
                _dragSide = GridSide.None;
                _dragSlot = -1;
                _leftHeldPrev = _ui.LeftPressed;
                return;
            }

            if (_ui.LeftJustPressed && _hoverOccupiedSide != GridSide.None)
            {
                _pressArmed = true;
                _pressSide = _hoverOccupiedSide;
                _pressSlot = _hoverOccupiedSlot;
                _pressCursor = _ui.Cursor;
            }

            if (_pressArmed && _ui.LeftPressed && _dragSide == GridSide.None)
            {
                float dx = _ui.Cursor.X - _pressCursor.X;
                float dy = _ui.Cursor.Y - _pressCursor.Y;
                if (dx * dx + dy * dy >= DragThresholdPx * DragThresholdPx)
                {
                    _dragSide = _pressSide;
                    _dragSlot = _pressSlot;
                }
            }

            bool released = _leftHeldPrev && !_ui.LeftPressed;
            if (released)
            {
                if (_dragSide != GridSide.None)
                {
                    CompleteDrop();
                }
                else if (_pressArmed)
                {
                    CompleteClick();
                }

                _pressArmed = false;
                _dragSide = GridSide.None;
                _dragSlot = -1;
            }

            _leftHeldPrev = _ui.LeftPressed;
        }

        private void CompleteClick()
        {
            if (_pressSide == GridSide.Stash)
            {
                _onTransferStashToPlayer?.Invoke(_pressSlot, -1);
                _selectedSide = GridSide.None;
                _selectedSlot = -1;
            }
            else if (_pressSide == GridSide.Player)
            {
                if (_selectedSide == GridSide.Player && _selectedSlot == _pressSlot)
                {
                    _selectedSide = GridSide.None;
                    _selectedSlot = -1;
                }
                else
                {
                    _selectedSide = GridSide.Player;
                    _selectedSlot = _pressSlot;
                }
            }
        }

        private void CompleteDrop()
        {
            if (_hoverCellSide == GridSide.None || _hoverCellSlot < 0)
            {
                return;
            }

            if (_dragSide == GridSide.Player && _hoverCellSide == GridSide.Player)
            {
                if (_dragSlot != _hoverCellSlot)
                {
                    _inventory?.MoveSlot(_dragSlot, _hoverCellSlot);
                }
            }
            else if (_dragSide == GridSide.Stash && _hoverCellSide == GridSide.Stash)
            {
                if (_dragSlot != _hoverCellSlot)
                {
                    _onMoveStashSlot?.Invoke(_dragSlot, _hoverCellSlot);
                }
            }
            else if (_dragSide == GridSide.Player && _hoverCellSide == GridSide.Stash)
            {
                _onTransferPlayerToStash?.Invoke(_dragSlot, _hoverCellSlot);
                _selectedSide = GridSide.None;
                _selectedSlot = -1;
            }
            else if (_dragSide == GridSide.Stash && _hoverCellSide == GridSide.Player)
            {
                _onTransferStashToPlayer?.Invoke(_dragSlot, _hoverCellSlot);
            }
        }

        private void DrawDragGhost(StashContainerData stash)
        {
            if (_dragSide == GridSide.None || _dragSlot < 0)
            {
                return;
            }

            InventoryItem item = _dragSide == GridSide.Player
                ? _inventory?.Inventory.GetSlot(_dragSlot)
                : stash.GetSlot(_dragSlot);
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                return;
            }

            const float ghostSize = 72f;
            float gx = _ui.Cursor.X - ghostSize * 0.5f;
            float gy = _ui.Cursor.Y - ghostSize * 0.5f;
            DrawSlotCell(
                gx,
                gy,
                ghostSize,
                item,
                def,
                isHovered: true,
                isSelected: true,
                isDragSource: false,
                isDragTarget: false,
                isEquipped: false,
                hotbarNumber: 0);
        }

        private void DrawSlotCell(
            float x,
            float y,
            float size,
            InventoryItem item,
            ItemDef def,
            bool isHovered,
            bool isSelected,
            bool isDragSource,
            bool isDragTarget,
            bool isEquipped,
            int hotbarNumber)
        {
            Color bg = isDragTarget
                ? InventoryPalette.SlotActive
                : (isSelected ? InventoryPalette.SlotActive : (isHovered ? InventoryPalette.SlotHover : InventoryPalette.Slot));
            Color border = isDragTarget
                ? InventoryPalette.Success
                : (isSelected ? InventoryPalette.Accent : (isHovered ? InventoryPalette.Outline : InventoryPalette.OutlineVariant));

            _ui.DrawRect(x, y, size, size, bg);
            _ui.DrawOutline(x, y, size, size, (isSelected || isDragTarget) ? 2f : 1f, border);

            if (hotbarNumber > 0)
            {
                _ui.DrawText(hotbarNumber.ToString(CultureInfo.InvariantCulture), x + 5f, y + 3f, 0.16f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            }

            if (item == null || def == null || isDragSource)
            {
                return;
            }

            float iconSize = size * 0.58f;
            float ix = x + (size - iconSize) * 0.5f;
            float iy = y + (size - iconSize) * 0.42f;
            string iconPath = InventorySlotPainter.GetIconPath(def, _catalog?.CatalogPath);
            InventorySlotPainter.DrawItemIcon(_ui, def, ix, iy, iconSize, null, iconPath);

            if (isEquipped)
            {
                _ui.DrawRect(x + size - 11f, y + 5f, 6f, 6f, InventoryPalette.Success);
            }

            string badge = def.IsWeaponType && item.Ammo > 0
                ? $"{item.Ammo}"
                : (item.Amount > 1 ? $"x{item.Amount}" : string.Empty);
            if (!string.IsNullOrEmpty(badge))
            {
                _ui.DrawText(badge, x + size - 5f, y + size - 20f, 0.17f, InventoryPalette.Text, Alignment.Right, Font.ChaletLondon);
            }

            string shortLabel = _ui.FitTextWithEllipsis(def.Label, size - 10f, 0.16f, Font.ChaletLondon);
            _ui.DrawText(shortLabel, x + 5f, y + size - 19f, 0.16f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
        }

        private float ResolveWeight(string defName)
        {
            return _catalog != null && _catalog.TryGet(defName, out ItemDef def) ? def.WeightGrams : 0f;
        }
    }
}
