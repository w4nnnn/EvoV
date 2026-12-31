using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Inventory
{
    /// <summary>
    /// Dark Glass · Floating Dock player inventory HUD rendered through <see cref="EvoVUiCanvas"/>:
    /// split floating top header (back + title + inline category pills on left, Muatan + Tunai on right),
    /// floating 6x3 spaced glass tile grid with smooth sub-pixel scrolling on the left,
    /// floating item inspector with hero showcase and split/drop presets on the right,
    /// and a centered floating Quick Access hotbar dock (1-5) at the bottom.
    /// </summary>
    internal sealed class InventoryUi
    {
        private const float DragThresholdPx = 6f;
        private const int DoubleClickMs = 350;
        private const int AutoScrollIntervalMs = 260;
        private const float ScrollDampingRate = 16f;

        private static readonly string[] CategoryTabs = { "SEMUA", "SENJATA", "KONSUMSI", "LAINNYA" };

        private readonly InventoryService _service;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly Func<bool> _isBlocked;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly List<int> _filteredSlots = new List<int>(InventoryData.MaxSlots);
        private readonly int[] _hotbarSlotMap = new int[InventoryUiLayout.HotbarCount];

        private int _hoverSlot = -1;
        private int _hoverCellSlot = -1;
        private int _selectedSlot = -1;
        private int _dragSlot = -1;
        private int _splitSlot = -1;
        private bool _waitAcceptRelease;
        private bool _autoSelectPending = true;
        private float _splitFraction = 0.5f;
        private int _activeTab;
        private float _targetScrollRow;
        private float _currentScrollRow;
        private int _lastScrollFrameMs;
        private bool _draggingScrollbar;

        // Press/drag gesture state.
        private int _pressSlot = -1;
        private PointF _pressCursor;
        private bool _pressArmed;
        private bool _leftHeldPrev;
        private int _lastClickSlot = -1;
        private int _lastClickMs;
        private int _lastAutoScrollMs;

        // Transient status toast rendered in the inspector footer.
        private string _toastMsg = string.Empty;
        private int _toastUntilMs;

        public InventoryUi(InventoryService service, ItemDefCatalog catalog, EvoVLogger logger, Func<bool> isBlocked)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _logger = logger;
            _isBlocked = isBlocked;
        }

        public void ResetInputState()
        {
            _ui.ResetInputState();
            _hoverSlot = -1;
            _hoverCellSlot = -1;
            _selectedSlot = -1;
            _dragSlot = -1;
            _pressSlot = -1;
            _pressArmed = false;
            _leftHeldPrev = false;
            _lastClickSlot = -1;
            _lastClickMs = 0;
            _lastAutoScrollMs = 0;
            _targetScrollRow = 0f;
            _currentScrollRow = 0f;
            _lastScrollFrameMs = 0;
            _draggingScrollbar = false;
            _autoSelectPending = true;
            _waitAcceptRelease = true;
            _toastMsg = string.Empty;
            _toastUntilMs = 0;
            _splitSlot = -1;
            _splitFraction = 0.5f;
        }

        /// <summary>
        /// Suppresses gameplay controls and reads the virtual cursor for the React + Ultralight
        /// overlay without rendering the legacy SHVDN canvas UI.
        /// </summary>
        public bool UpdateOverlayInputOnly(
            out int cursorXNorm,
            out int cursorYNorm,
            out bool leftDown,
            out bool rightDown,
            out int wheelDelta)
        {
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate) ||
                (_isBlocked != null && _isBlocked()))
            {
                cursorXNorm = 5000;
                cursorYNorm = 5000;
                leftDown = false;
                rightDown = false;
                wheelDelta = 0;
                _service.Close();
                return false;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            cursorXNorm = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.X / screenW) * 10000f), 0, 10000);
            cursorYNorm = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.Y / 1080f) * 10000f), 0, 10000);
            leftDown = _ui.LeftPressed;
            rightDown = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorCancel);
            wheelDelta = _ui.ScrollUp ? 120 : (_ui.ScrollDown ? -120 : 0);
            return true;
        }

        public void UpdateAndDraw()
        {
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate))
            {
                _ui.FlushAllTrackedSprites();
                _service.Close();
                return;
            }

            if (_isBlocked != null && _isBlocked())
            {
                _ui.FlushAllTrackedSprites();
                _service.Close();
                return;
            }

            InventoryUiLayout.FloatingDockBounds layout = InventoryUiLayout.ComputeFloatingDockBounds(GameScreen.AspectRatio);

            // Subtle dark backdrop so floating glass panels pop cleanly against the world.
            UiKit.Backdrop(_ui, layout.ScreenW);

            RefreshHotbarMap();
            EnsureInitialSelection();

            if (DrawHeader(layout.HeaderLeft, layout.HeaderRight))
            {
                _ui.FlushAllTrackedSprites();
                return;
            }

            DrawHotbarDock(layout);
            DrawGridAndScrollbar(layout);
            DrawInspector(layout.InspectorPanel);

            HandlePointerGestures(layout);
            DrawDragGhost();
            _ui.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(_catalog?.CatalogPath));
            _ui.FlushStaleSprites();
        }

        private void RefreshHotbarMap()
        {
            for (int i = 0; i < InventoryUiLayout.HotbarCount; i++)
            {
                _hotbarSlotMap[i] = _service.GetHotbarSlot(i);
            }
        }

        private int FindHotbarIndex(int realSlot)
        {
            if (realSlot < 0)
            {
                return -1;
            }

            for (int i = 0; i < _hotbarSlotMap.Length; i++)
            {
                if (_hotbarSlotMap[i] == realSlot)
                {
                    return i;
                }
            }

            return -1;
        }

        private void EnsureInitialSelection()
        {
            if (_selectedSlot >= 0 && _service.Inventory.GetSlot(_selectedSlot) == null)
            {
                _selectedSlot = -1;
            }

            if (!_autoSelectPending)
            {
                return;
            }

            _autoSelectPending = false;
            if (_selectedSlot >= 0)
            {
                return;
            }

            for (int slot = 0; slot < _service.Inventory.EffectiveMaxSlots; slot++)
            {
                if (_service.Inventory.GetSlot(slot) != null)
                {
                    _selectedSlot = slot;
                    break;
                }
            }
        }

        private bool DrawHeader(InventoryUiLayout.RectF left, InventoryUiLayout.RectF right)
        {
            // Left floating glass header: Back + Title + inline Category Pills.
            InventoryPalette.DrawGlassPanel(_ui, left.X, left.Y, left.W, left.H);

            const float btnH = 32f;
            float btnY = left.Y + (left.H - btnH) * 0.5f;
            if (UiKit.BackButton(_ui, left.X + 10f, btnY, btnH, out float backW, allowClick: !_waitAcceptRelease))
            {
                _service.Close();
                return true;
            }

            float divX = left.X + 10f + backW + 6f;
            _ui.DrawRect(divX, left.Y + (left.H - 22f) * 0.5f, 1f, 22f, UiColors.Divider);

            float titleX = divX + 12f;
            const string titleText = "INVENTARIS";
            _ui.DrawTextCenteredY(titleText, titleX, left.Y, left.H, 0.36f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            // Inline category pills aligned to the right side of HeaderLeft.
            const float pillH = 28f;
            const float pillGap = 6f;
            float pillY = left.Y + (left.H - pillH) * 0.5f;
            float totalTabsW = 0f;
            float[] tabWidths = new float[CategoryTabs.Length];
            for (int i = 0; i < CategoryTabs.Length; i++)
            {
                float tw = _ui.MeasureTextWidth(CategoryTabs[i], 0.21f, Font.ChaletLondon);
                tabWidths[i] = Math.Max(54f, tw + 20f);
                totalTabsW += tabWidths[i] + (i > 0 ? pillGap : 0f);
            }

            float tabX = Math.Max(titleX + 112f, left.Right - 14f - totalTabsW);
            for (int i = 0; i < CategoryTabs.Length; i++)
            {
                float tw = tabWidths[i];
                bool active = i == _activeTab;
                bool hovered = _ui.Hit(tabX, pillY, tw, pillH);

                Color pillBg = active
                    ? UiColors.AccentSoft
                    : (hovered ? UiColors.SlotHover : UiColors.Slot);
                Color pillBorder = active
                    ? UiColors.Accent
                    : (hovered ? UiColors.GlassBorderHover : UiColors.GlassBorder);
                Color pillFg = active
                    ? UiColors.Accent
                    : (hovered ? UiColors.Text : UiColors.TextSecondary);

                _ui.DrawRect(tabX, pillY, tw, pillH, pillBg);
                _ui.DrawOutline(tabX, pillY, tw, pillH, 1f, pillBorder);
                _ui.DrawTextCenteredY(CategoryTabs[i], tabX + tw * 0.5f, pillY, pillH, 0.21f, pillFg, Alignment.Center, Font.ChaletLondon);

                if (hovered && _ui.LeftJustPressed && _activeTab != i)
                {
                    _activeTab = i;
                    _targetScrollRow = 0f;
                    _currentScrollRow = 0f;
                    _lastScrollFrameMs = 0;
                }

                tabX += tw + pillGap;
            }

            // Right floating glass header: Muatan bar + Cash.
            InventoryPalette.DrawGlassPanel(_ui, right.X, right.Y, right.W, right.H);

            string cashText = InventoryPalette.Cash(_service.GetCashTotal());
            float cashTextW = _ui.MeasureTextWidth(cashText, 0.26f, Font.ChaletLondon);
            float cashX = right.Right - 14f;
            _ui.DrawTextCenteredY(cashText, cashX, right.Y, right.H, 0.26f, UiColors.Success, Alignment.Right, Font.ChaletLondon);

            float rightDivX = cashX - cashTextW - 12f;
            _ui.DrawRect(rightDivX, right.Y + (right.H - 22f) * 0.5f, 1f, 22f, UiColors.Divider);

            bool devInfinite = _service.Inventory.InfiniteMode;
            float totalKg = _service.Inventory.TotalWeightGrams() / 1000f;
            float fraction = devInfinite ? 0f : Math.Max(0f, Math.Min(1f, totalKg / InventoryData.MaxWeightKg));
            string weightText = devInfinite
                ? "DEV - INF"
                : string.Format(CultureInfo.InvariantCulture, "{0:0.0}/{1:0} kg", totalKg, InventoryData.MaxWeightKg);

            bool nearCap = fraction >= 0.85f;
            Color barFill = nearCap ? UiColors.Warning : UiColors.Success;

            float weightX = right.X + 14f;
            float weightAreaW = Math.Max(100f, rightDivX - 12f - weightX);
            _ui.DrawText("MUATAN", weightX, right.Y + 8f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(weightText, weightX + weightAreaW, right.Y + 8f, 0.19f, nearCap ? UiColors.Warning : UiColors.TextSecondary, Alignment.Right, Font.ChaletLondon);

            float barY = right.Y + 30f;
            UiKit.ProgressBar(_ui, weightX, barY, weightAreaW, 7f, fraction, fillColor: barFill);

            return false;
        }

        private void DrawHotbarDock(InventoryUiLayout.FloatingDockBounds layout)
        {
            InventoryUiLayout.RectF dock = layout.HotbarDock;
            InventoryPalette.DrawGlassPanel(_ui, dock.X, dock.Y, dock.W, dock.H);

            float slotSize = layout.HotbarSlotSize;
            float gap = layout.SlotGap;

            for (int i = 0; i < InventoryUiLayout.HotbarCount; i++)
            {
                float sx = layout.HotbarSlotsArea.X + i * (slotSize + gap);
                float sy = layout.HotbarSlotsArea.Y;
                int realSlot = _hotbarSlotMap[i];
                InventoryItem item = realSlot >= 0 ? _service.Inventory.GetSlot(realSlot) : null;

                bool hovered = _ui.Hit(sx, sy, slotSize, slotSize);
                bool selected = realSlot >= 0 && realSlot == _selectedSlot;
                bool isEquipped = realSlot >= 0 && _service.IsSlotEquipped(realSlot);

                if (hovered && item != null)
                {
                    _hoverSlot = realSlot;
                }

                Color fill = selected
                    ? InventoryPalette.SlotActive
                    : (hovered && item != null ? InventoryPalette.SlotHover : (item != null ? UiColors.GlassSlotBg : InventoryPalette.EmptySlot));
                _ui.DrawRect(sx, sy, slotSize, slotSize, fill);

                // Subtle matcha-green wash behind equipped items (Style C).
                if (isEquipped)
                {
                    _ui.DrawRect(sx, sy, slotSize, slotSize, Color.FromArgb(30, UiColors.Success.R, UiColors.Success.G, UiColors.Success.B));
                }

                if (selected)
                {
                    _ui.DrawOutline(sx, sy, slotSize, slotSize, 2f, InventoryPalette.Accent);
                }
                else if (isEquipped)
                {
                    _ui.DrawOutline(sx, sy, slotSize, slotSize, 2f, InventoryPalette.Success);
                }
                else if (hovered && item != null)
                {
                    _ui.DrawOutline(sx, sy, slotSize, slotSize, 1f, UiColors.GlassBorderHover);
                }
                else
                {
                    _ui.DrawOutline(sx, sy, slotSize, slotSize, 1f, item != null ? UiColors.GlassBorder : UiColors.Divider);
                }

                if (item != null && _catalog.TryGet(item.DefName, out ItemDef def))
                {
                    // Keycap number top-left: solid Hot Pink pill when selected, clean borderless number when idle.
                    if (selected)
                    {
                        const float badgeSize = 18f;
                        float bx = sx + 4f;
                        float by = sy + 4f;
                        _ui.DrawRect(bx, by, badgeSize, badgeSize, InventoryPalette.Accent);
                        _ui.DrawTextCenteredY((i + 1).ToString(), bx + badgeSize * 0.5f, by, badgeSize, 0.17f, InventoryPalette.OnAccent, Alignment.Center, Font.ChaletLondon);
                    }
                    else
                    {
                        Color numCol = hovered ? InventoryPalette.TextSecondary : InventoryPalette.TextMuted;
                        _ui.DrawText((i + 1).ToString(), sx + 7f, sy + 4f, 0.17f, numCol, Alignment.Left, Font.ChaletLondon);
                    }

                    // Minimalist green status dot top-right when equipped (behind foreground icon).
                    if (isEquipped)
                    {
                        const float haloSize = 12f;
                        const float dotSize = 6f;
                        float hx = sx + slotSize - haloSize - 5f;
                        float hy = sy + 5f;
                        _ui.DrawRect(hx, hy, haloSize, haloSize, Color.FromArgb(56, UiColors.Success.R, UiColors.Success.G, UiColors.Success.B));
                        _ui.DrawRect(hx + (haloSize - dotSize) * 0.5f, hy + (haloSize - dotSize) * 0.5f, dotSize, dotSize, UiColors.Success);
                    }

                    // Render item icon last (foreground layer) and slightly enlarge when active/selected.
                    float iconRatio = (isEquipped || selected) ? 0.72f : 0.62f;
                    float iconSize = slotSize * iconRatio;
                    float iconInset = (slotSize - iconSize) * 0.5f;
                    DrawItemIcon(def, sx + iconInset, sy + iconInset, iconSize, InventoryPalette.White);
                }
                else
                {
                    _ui.DrawTextCenteredY((i + 1).ToString(), sx + slotSize * 0.5f, sy, slotSize, 0.23f, InventoryPalette.TextMuted, Alignment.Center, Font.ChaletLondon);
                }
            }
        }

        private bool MatchesCategory(ItemDef def)
        {
            if (_activeTab == 0)
            {
                return true;
            }

            string cat = CategoryTabs[_activeTab];
            if (cat == "SENJATA")
            {
                return def.IsWeaponType;
            }

            if (cat == "KONSUMSI")
            {
                return def.IsConsumableType;
            }

            return !def.IsWeaponType && !def.IsConsumableType;
        }

        private void DrawGridAndScrollbar(InventoryUiLayout.FloatingDockBounds layout)
        {
            InventoryPalette.DrawGlassPanel(_ui, layout.GridPanel.X, layout.GridPanel.Y, layout.GridPanel.W, layout.GridPanel.H);

            int maxSlots = _service.Inventory.EffectiveMaxSlots;
            int occupiedCount = 0;
            for (int slot = 0; slot < maxSlots; slot++)
            {
                if (_service.Inventory.GetSlot(slot) != null)
                {
                    occupiedCount++;
                }
            }

            // Crisp sub-header inside GridPanel eliminating top dead space.
            float subHeaderY = layout.GridPanel.Y + 13f;
            float subHeaderLeft = layout.GridViewport.X;
            float subHeaderRight = layout.ScrollTrack.Right;
            string subTitle = _activeTab == 0 ? "TAS PENYIMPANAN" : "FILTER: " + CategoryTabs[_activeTab];
            _ui.DrawText(subTitle, subHeaderLeft, subHeaderY, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            string slotSummary = string.Format(CultureInfo.InvariantCulture, "{0} / {1} SLOT", occupiedCount, maxSlots);
            _ui.DrawText(slotSummary, subHeaderRight, subHeaderY, 0.19f, UiColors.TextSecondary, Alignment.Right, Font.ChaletLondon);
            _ui.DrawRect(subHeaderLeft, layout.GridViewport.Y - 9f, subHeaderRight - subHeaderLeft, 1f, UiColors.Divider);

            bool unfiltered = _activeTab == 0;
            _filteredSlots.Clear();
            if (!unfiltered)
            {
                for (int slot = 0; slot < maxSlots; slot++)
                {
                    InventoryItem it = _service.Inventory.GetSlot(slot);
                    if (it != null && _catalog.TryGet(it.DefName, out ItemDef vd) && MatchesCategory(vd))
                    {
                        _filteredSlots.Add(slot);
                    }
                }
            }

            const int cols = InventoryUiLayout.DockGridColumns;
            const int visRows = InventoryUiLayout.DockVisibleRows;
            int totalCells = unfiltered
                ? maxSlots
                : Math.Max(cols * visRows, ((_filteredSlots.Count + cols - 1) / cols) * cols);
            int totalRows = Math.Max(visRows, (totalCells + cols - 1) / cols);
            int maxScroll = Math.Max(0, totalRows - visRows);
            int nowMs = Game.GameTime;

            bool pointerOverGridArea = _ui.Hit(layout.GridPanel.X, layout.GridPanel.Y, layout.GridPanel.W, layout.GridPanel.H);
            if (maxScroll > 0 && (pointerOverGridArea || _dragSlot >= 0))
            {
                if (_ui.ScrollUp)
                {
                    _targetScrollRow = EvoVMath.ClampFloat(_targetScrollRow - 1f, 0f, maxScroll);
                }
                else if (_ui.ScrollDown)
                {
                    _targetScrollRow = EvoVMath.ClampFloat(_targetScrollRow + 1f, 0f, maxScroll);
                }
            }

            // Auto-scroll when dragging near top/bottom edge of visible grid.
            if (_dragSlot >= 0 && maxScroll > 0 && pointerOverGridArea)
            {
                if (nowMs - _lastAutoScrollMs >= AutoScrollIntervalMs)
                {
                    if (_ui.Cursor.Y <= layout.GridViewport.Y + 28f && _targetScrollRow > 0f)
                    {
                        _targetScrollRow = EvoVMath.ClampFloat(_targetScrollRow - 1f, 0f, maxScroll);
                        _lastAutoScrollMs = nowMs;
                    }
                    else if (_ui.Cursor.Y >= layout.GridViewport.Bottom - 28f && _targetScrollRow < maxScroll)
                    {
                        _targetScrollRow = EvoVMath.ClampFloat(_targetScrollRow + 1f, 0f, maxScroll);
                        _lastAutoScrollMs = nowMs;
                    }
                }
            }

            _targetScrollRow = EvoVMath.ClampFloat(_targetScrollRow, 0f, maxScroll);
            float dtSeconds = _lastScrollFrameMs > 0
                ? EvoVMath.ClampFloat((nowMs - _lastScrollFrameMs) / 1000f, 0.001f, 0.05f)
                : (1f / 60f);
            _lastScrollFrameMs = nowMs;
            _currentScrollRow = EvoVMath.ClampFloat(
                InventoryUiLayout.StepSmoothScroll(_currentScrollRow, _targetScrollRow, dtSeconds, ScrollDampingRate),
                0f,
                maxScroll);

            InventoryUiLayout.RectF viewport = layout.GridViewport;
            float cellSize = layout.GridCellSize;
            float slotGap = layout.SlotGap;
            float rowPitch = cellSize + slotGap;
            float clipTop = viewport.Y;
            float clipBottom = viewport.Bottom;

            int hoverSlotThisFrame = _hoverSlot;
            _hoverCellSlot = -1;

            int firstRow = Math.Max(0, (int)Math.Floor(_currentScrollRow));
            int lastRow = Math.Min(totalRows - 1, (int)Math.Ceiling(_currentScrollRow + visRows));

            for (int row = firstRow; row <= lastRow; row++)
            {
                float sy = clipTop + (row - _currentScrollRow) * rowPitch;
                InventoryUiLayout.ComputeClippedRowVisuals(
                    sy,
                    cellSize,
                    clipTop,
                    clipBottom,
                    out float cy,
                    out float ch,
                    out float rowAlpha,
                    out bool drawContent);
                if (ch <= 0.5f || rowAlpha <= 0.02f)
                {
                    continue;
                }

                for (int col = 0; col < cols; col++)
                {
                    int cellIdx = row * cols + col;
                    int realSlot = unfiltered
                        ? (cellIdx < maxSlots ? cellIdx : -1)
                        : (cellIdx < _filteredSlots.Count ? _filteredSlots[cellIdx] : -1);

                    float sx = viewport.X + col * (cellSize + slotGap);

                    InventoryItem item = realSlot >= 0 ? _service.Inventory.GetSlot(realSlot) : null;
                    bool hovered = drawContent && _ui.Hit(sx, cy, cellSize, ch);

                    if (hovered && realSlot >= 0)
                    {
                        _hoverCellSlot = realSlot;
                        if (item != null)
                        {
                            hoverSlotThisFrame = realSlot;
                        }
                    }

                    bool isSelected = realSlot >= 0 && realSlot == _selectedSlot;
                    bool isDragged = realSlot >= 0 && realSlot == _dragSlot;
                    bool isDropTarget = hovered && _dragSlot >= 0 && realSlot >= 0 && realSlot != _dragSlot;
                    bool isEquipped = realSlot >= 0 && _service.IsSlotEquipped(realSlot);

                    if (item == null)
                    {
                        Color emptyFill = ScaleAlpha(isDropTarget ? InventoryPalette.SlotHover : InventoryPalette.EmptySlot, rowAlpha);
                        _ui.DrawRect(sx, cy, cellSize, ch, emptyFill);
                        if (ch > 3f)
                        {
                            Color emptyBorder = isDropTarget ? InventoryPalette.Accent : UiColors.Divider;
                            _ui.DrawOutline(sx, cy, cellSize, ch, isDropTarget ? 1.5f : 1f, ScaleAlpha(emptyBorder, rowAlpha));
                        }
                        continue;
                    }

                    Color cellFill = ScaleAlpha(
                        isSelected
                            ? InventoryPalette.SlotActive
                            : (hovered ? InventoryPalette.SlotHover : UiColors.GlassSlotBg),
                        rowAlpha);
                    _ui.DrawRect(sx, cy, cellSize, ch, cellFill);

                    if (ch > 4f)
                    {
                        if (isSelected)
                        {
                            _ui.DrawOutline(sx, cy, cellSize, ch, 2f, ScaleAlpha(InventoryPalette.Accent, rowAlpha));
                        }
                        else if (isDropTarget)
                        {
                            _ui.DrawOutline(sx, cy, cellSize, ch, 2f, ScaleAlpha(InventoryPalette.AccentHover, rowAlpha));
                        }
                        else if (isEquipped)
                        {
                            _ui.DrawOutline(sx, cy, cellSize, ch, 2f, ScaleAlpha(InventoryPalette.Success, rowAlpha));
                        }
                        else if (hovered)
                        {
                            _ui.DrawOutline(sx, cy, cellSize, ch, 1f, ScaleAlpha(UiColors.GlassBorderHover, rowAlpha));
                        }
                        else
                        {
                            _ui.DrawOutline(sx, cy, cellSize, ch, 1f, ScaleAlpha(UiColors.GlassBorder, rowAlpha));
                        }
                    }

                    if (!_catalog.TryGet(item.DefName, out ItemDef def))
                    {
                        if (drawContent)
                        {
                            _ui.DrawTextCenteredY("?", sx + cellSize * 0.5f, sy, cellSize, 0.34f, ScaleAlpha(InventoryPalette.TextSecondary, rowAlpha), Alignment.Center, Font.ChaletLondon);
                        }
                        continue;
                    }

                    if (!drawContent)
                    {
                        continue;
                    }

                    if (InventoryUiLayout.ComputeClippedIconBox(
                        sx,
                        sy,
                        cellSize,
                        cy,
                        ch,
                        0.58f,
                        out float iconX,
                        out float iconY,
                        out float iconSize,
                        out float iconAlpha))
                    {
                        Color iconTint = ScaleAlpha(
                            isDragged ? Color.FromArgb(90, 255, 255, 255) : InventoryPalette.White,
                            rowAlpha * iconAlpha);
                        DrawItemIcon(def, iconX, iconY, iconSize, iconTint);
                    }

                    // Top-left hotbar indicator chip if bound to slot 1..5.
                    int hotbarIdx = FindHotbarIndex(realSlot);
                    if (hotbarIdx >= 0 && sy + 5f >= clipTop && sy + 22f <= clipBottom)
                    {
                        const float hbSize = 17f;
                        _ui.DrawRect(sx + 5f, sy + 5f, hbSize, hbSize, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawOutline(sx + 5f, sy + 5f, hbSize, hbSize, 1f, ScaleAlpha(UiColors.GlassBorder, rowAlpha));
                        _ui.DrawTextCenteredY((hotbarIdx + 1).ToString(), sx + 5f + hbSize * 0.5f, sy + 5f, hbSize, 0.16f, ScaleAlpha(InventoryPalette.Accent, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    // Top-right equipped indicator chip for active weapon slot.
                    if (isEquipped && sy + 5f >= clipTop && sy + 21f <= clipBottom)
                    {
                        DrawEquippedBadge(sx, sy + 1f, cellSize, rowAlpha);
                    }

                    // Bottom-right quantity badge.
                    if (sy + cellSize - 23f >= clipTop && sy + cellSize - 4f <= clipBottom)
                    {
                        DrawCellQtyBadge(def, item.Amount, sx, sy, cellSize, rowAlpha);
                    }

                    // Bottom-left weapon ammo count if applicable.
                    if (def.IsWeaponType && item.Ammo > 0 && sy + cellSize - 22f >= clipTop && sy + cellSize - 4f <= clipBottom)
                    {
                        string ammoText = item.Ammo.ToString();
                        float aw = Math.Max(22f, _ui.MeasureTextWidth(ammoText, 0.17f, Font.ChaletLondon) + 10f);
                        const float ah = 18f;
                        _ui.DrawRect(sx + 4f, sy + cellSize - ah - 4f, aw, ah, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawTextCenteredY(ammoText, sx + 4f + aw * 0.5f, sy + cellSize - ah - 4f, ah, 0.17f, ScaleAlpha(InventoryPalette.Accent, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }
                }
            }

            _hoverSlot = hoverSlotThisFrame;
            DrawScrollbar(layout.ScrollTrack, _currentScrollRow, totalRows, maxScroll, visRows);
        }

        private void DrawCellQtyBadge(ItemDef def, int amount, float sx, float sy, float cellSize, float alpha = 1f)
        {
            string label = InventoryPalette.FormatCellBadge(def, amount);
            Color fg = ScaleAlpha(def != null && def.IsMoneyItem ? InventoryPalette.Success : InventoryPalette.Text, alpha);
            float textW = _ui.MeasureTextWidth(label, 0.18f, Font.ChaletLondon);
            float bW = Math.Max(24f, textW + 10f);
            const float bH = 18f;
            float bx = sx + cellSize - bW - 4f;
            float by = sy + cellSize - bH - 4f;

            _ui.DrawRect(bx, by, bW, bH, ScaleAlpha(InventoryPalette.BadgeBg, alpha));
            _ui.DrawTextCenteredY(label, bx + bW * 0.5f, by, bH, 0.18f, fg, Alignment.Center, Font.ChaletLondon);
        }

        private void DrawEquippedBadge(float sx, float sy, float cellSize, float alpha = 1f)
        {
            const string label = "AKTIF";
            float textW = _ui.MeasureTextWidth(label, 0.15f, Font.ChaletLondon);
            float bW = Math.Max(34f, textW + 8f);
            const float bH = 16f;
            float bx = sx + cellSize - bW - 4f;
            float by = sy + 4f;

            _ui.DrawRect(bx, by, bW, bH, ScaleAlpha(InventoryPalette.BadgeBg, alpha));
            _ui.DrawOutline(bx, by, bW, bH, 1f, ScaleAlpha(InventoryPalette.Success, alpha));
            _ui.DrawTextCenteredY(label, bx + bW * 0.5f, by, bH, 0.15f, ScaleAlpha(InventoryPalette.Success, alpha), Alignment.Center, Font.ChaletLondon);
        }

        private void DrawScrollbar(InventoryUiLayout.RectF track, float scrollRow, int totalRows, int maxScroll, int visibleRows)
        {
            _ui.DrawRect(track.X, track.Y, track.W, track.H, UiColors.EmptySlot);

            if (maxScroll <= 0)
            {
                _ui.DrawRect(track.X, track.Y, track.W, track.H, UiColors.GlassBorder);
                _draggingScrollbar = false;
                return;
            }

            var (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumbSmooth(
                track.Y,
                track.H,
                scrollRow,
                totalRows,
                visibleRows);

            bool trackHit = _ui.Hit(track.X - 5f, track.Y, track.W + 10f, track.H);
            if (trackHit && _ui.LeftJustPressed)
            {
                _draggingScrollbar = true;
            }

            if (!_ui.LeftPressed)
            {
                _draggingScrollbar = false;
            }

            if (_draggingScrollbar)
            {
                float usableH = Math.Max(1f, track.H - thumbH);
                float norm = EvoVMath.ClampFloat((_ui.Cursor.Y - track.Y - thumbH * 0.5f) / usableH, 0f, 1f);
                _targetScrollRow = norm * maxScroll;
                (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumbSmooth(
                    track.Y,
                    track.H,
                    _currentScrollRow,
                    totalRows,
                    visibleRows);
            }

            Color thumbColor = (_draggingScrollbar || trackHit) ? InventoryPalette.AccentHover : InventoryPalette.Accent;
            _ui.DrawRect(track.X, thumbY, track.W, thumbH, thumbColor);
        }

        private static Color ScaleAlpha(Color color, float factor)
        {
            if (factor >= 0.999f)
            {
                return color;
            }

            int a = (int)Math.Round(color.A * EvoVMath.ClampFloat(factor, 0f, 1f));
            return Color.FromArgb(a, color.R, color.G, color.B);
        }

        private void HandlePointerGestures(InventoryUiLayout.FloatingDockBounds layout)
        {
            int nowMs = Game.GameTime;
            PointF cursor = _ui.Cursor;

            // 1. Left press on an occupied slot: sticky select + arm drag + double-click use.
            if (_ui.LeftJustPressed && _hoverSlot >= 0 && _service.Inventory.GetSlot(_hoverSlot) != null)
            {
                _selectedSlot = _hoverSlot;
                _pressSlot = _hoverSlot;
                _pressCursor = cursor;
                _pressArmed = true;

                bool isDoubleClick = _hoverSlot == _lastClickSlot && (nowMs - _lastClickMs) < DoubleClickMs;
                if (isDoubleClick)
                {
                    TriggerUseSlot(_hoverSlot);
                    _lastClickSlot = -1;
                    _lastClickMs = 0;
                    _pressArmed = false;
                }
                else
                {
                    _lastClickSlot = _hoverSlot;
                    _lastClickMs = nowMs;
                }
            }

            // 2. Drag past threshold promotes armed press into active drag.
            if (_pressArmed && _ui.LeftPressed)
            {
                float dx = cursor.X - _pressCursor.X;
                float dy = cursor.Y - _pressCursor.Y;
                if ((dx * dx) + (dy * dy) > DragThresholdPx * DragThresholdPx)
                {
                    _dragSlot = _pressSlot;
                    _pressArmed = false;
                }
            }
            else if (!_pressArmed && !_ui.LeftPressed)
            {
                _pressSlot = -1;
            }

            // 3. Release: commit drag move/swap/merge into hovered cell (including empty slots).
            if (!_ui.LeftPressed && _leftHeldPrev)
            {
                if (_dragSlot >= 0)
                {
                    int targetSlot = _hoverCellSlot >= 0 ? _hoverCellSlot : _hoverSlot;
                    if (targetSlot >= 0 && targetSlot != _dragSlot)
                    {
                        if (_service.MoveSlot(_dragSlot, targetSlot))
                        {
                            _selectedSlot = targetSlot;
                        }
                    }

                    _dragSlot = -1;
                }

                _pressArmed = false;
                _pressSlot = -1;
            }

            // 4. Clicking outside all floating glass panels clears selection.
            bool insideAnyPanel =
                layout.HeaderLeft.Contains(cursor.X, cursor.Y) ||
                layout.HeaderRight.Contains(cursor.X, cursor.Y) ||
                layout.GridPanel.Contains(cursor.X, cursor.Y) ||
                layout.InspectorPanel.Contains(cursor.X, cursor.Y) ||
                layout.HotbarDock.Contains(cursor.X, cursor.Y);

            if (_ui.LeftJustPressed && _hoverSlot < 0 && !insideAnyPanel)
            {
                _selectedSlot = -1;
                _dragSlot = -1;
                _pressArmed = false;
                _pressSlot = -1;
            }

            _leftHeldPrev = _ui.LeftPressed;
            _hoverSlot = -1;
        }

        private void DrawInspector(InventoryUiLayout.RectF insp)
        {
            InventoryPalette.DrawGlassPanel(_ui, insp.X, insp.Y, insp.W, insp.H);

            const float pad = 16f;
            float innerX = insp.X + pad;
            float innerW = insp.W - pad * 2f;
            float curY = insp.Y + pad;

            int displaySlot = _selectedSlot >= 0 ? _selectedSlot : _hoverSlot;
            InventoryItem item = displaySlot >= 0 ? _service.Inventory.GetSlot(displaySlot) : null;
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                _ui.DrawText("INSPEKTOR", innerX, curY + 4f, 0.19f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Pilih Item", innerX, curY + 24f, 0.40f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);
                _ui.DrawRect(innerX, curY + 60f, innerW, 1f, UiColors.Divider);
                _ui.DrawWrappedText("Pilih slot item di sebelah kiri untuk melihat pratinjau, statistik, dan aksi cepat.", innerX, curY + 76f, innerW, 0.24f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                return;
            }

            if (displaySlot != _splitSlot)
            {
                _splitSlot = displaySlot;
                _splitFraction = item.Amount == 2 ? 0f : 0.5f;
                _ui.ActiveSliderId = null;
            }

            bool canSplit = item.Amount > 1;

            // Header: clean uppercase category label + subtle qty pill + fitted item title.
            string catLabel = InventoryPalette.CategoryLabel(def.Type);
            _ui.DrawText(catLabel, innerX, curY + 2f, 0.19f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);

            string qtyBadge = InventoryPalette.FormatDetailQuantity(def, item.Amount);
            Color qtyBadgeFg = def.IsMoneyItem ? InventoryPalette.Success : InventoryPalette.Text;
            float qtyTextW = _ui.MeasureTextWidth(qtyBadge, 0.20f, Font.ChaletLondon);
            float badgeW = Math.Max(36f, qtyTextW + 16f);
            const float badgeH = 22f;
            float badgeX = innerX + innerW - badgeW;
            _ui.DrawRect(badgeX, curY, badgeW, badgeH, UiColors.BgSolid);
            _ui.DrawTextCenteredY(qtyBadge, badgeX + badgeW * 0.5f, curY, badgeH, 0.20f, qtyBadgeFg, Alignment.Center, Font.ChaletLondon);

            string fittedTitle = _ui.FitTextWithEllipsis(def.Label, innerW - badgeW - 10f, 0.40f, Font.ChaletComprimeCologne);
            _ui.DrawText(fittedTitle, innerX, curY + 22f, 0.40f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            // Hero Showcase Card (clean recessed dark surface, no neon strip).
            float previewY = curY + 58f;
            float previewH = canSplit ? 120f : 172f;
            _ui.DrawRect(innerX, previewY, innerW, previewH, UiColors.BgSolid);
            float previewIconSize = canSplit ? 84f : 114f;
            DrawItemIcon(def, innerX + (innerW - previewIconSize) * 0.5f, previewY + (previewH - previewIconSize) * 0.5f, previewIconSize, InventoryPalette.White);

            // Anchor stats, split block (when stack > 1), and primary/drop buttons at bottom.
            const float btnH = 36f;
            float btnY = insp.Bottom - pad - btnH;
            const float statsH = 48f;
            const float splitBtnH = 30f;
            const float sliderH = 54f;
            float splitBtnY = btnY - 10f - splitBtnH;
            float sliderY = splitBtnY - 6f - sliderH;
            float statsY = canSplit ? (sliderY - 10f - statsH) : (btnY - 14f - statsH);

            bool hasActiveToast = !string.IsNullOrEmpty(_toastMsg) && Game.GameTime <= _toastUntilMs;
            if (hasActiveToast)
            {
                string fittedToast = _ui.FitTextWithEllipsis(_toastMsg, innerW, 0.19f, Font.ChaletLondon);
                _ui.DrawText(fittedToast, innerX, statsY - 20f, 0.19f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);
            }

            // Borderless recessed description zone with slot + usage status metadata.
            float descCardY = previewY + previewH + 10f;
            float descCardBottom = hasActiveToast ? (statsY - 26f) : (statsY - 10f);
            float descCardH = Math.Max(46f, descCardBottom - descCardY);
            _ui.DrawRect(innerX, descCardY, innerW, descCardH, Color.FromArgb(145, 11, 15, 12));

            bool isEquippedHeader = _service.IsSlotEquipped(displaySlot);
            string slotTag = string.Format(CultureInfo.InvariantCulture, "SLOT #{0}", displaySlot + 1);
            string statusTag = isEquippedHeader
                ? "TERPASANG"
                : (def.Useable ? "DAPAT DIPAKAI" : "PASIF");
            Color statusTagCol = isEquippedHeader
                ? UiColors.Success
                : (def.Useable ? UiColors.TextSecondary : UiColors.TextMuted);

            _ui.DrawText(slotTag, innerX + 10f, descCardY + 7f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(statusTag, innerX + innerW - 10f, descCardY + 7f, 0.17f, statusTagCol, Alignment.Right, Font.ChaletLondon);
            _ui.DrawRect(innerX + 10f, descCardY + 24f, innerW - 20f, 1f, UiColors.Divider);

            string descText = string.IsNullOrWhiteSpace(def.Description) ? "Tidak ada deskripsi." : def.Description;
            _ui.DrawWrappedText(descText, innerX + 10f, descCardY + 30f, innerW - 20f, 0.21f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            // Single clean 3-column stat strip with subtle vertical hairlines (no box-in-box outlines).
            _ui.DrawRect(innerX, statsY, innerW, statsH, UiColors.BgSolid);
            float statW = innerW / 3f;
            string effectVal = InventoryPalette.Effect(def);
            string[] statLabels = { def.IsMoneyItem ? "NOMINAL" : "STOK", "BERAT", "EFEK" };
            string[] statValues =
            {
                InventoryPalette.FormatDetailQuantity(def, item.Amount),
                InventoryPalette.UnitWeight(def.WeightGrams),
                effectVal
            };

            for (int i = 0; i < 3; i++)
            {
                float cx = innerX + i * statW;
                if (i > 0)
                {
                    _ui.DrawRect(cx, statsY + 10f, 1f, statsH - 20f, UiColors.Divider);
                }
                _ui.DrawText(statLabels[i], cx + 10f, statsY + 7f, 0.16f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
                Color valCol = i == 2 && effectVal != "-" ? InventoryPalette.Success : InventoryPalette.Text;
                string fittedVal = _ui.FitTextWithEllipsis(statValues[i], statW - 16f, 0.22f, Font.ChaletLondon);
                _ui.DrawText(fittedVal, cx + 10f, statsY + 24f, 0.22f, valCol, Alignment.Left, Font.ChaletLondon);
            }

            // Inline quantity slider + 1 / ½ / MAX quick presets when stack > 1.
            int selectedQty = item.Amount;
            string selectedDisplay = def.IsMoneyItem ? InventoryPalette.Cash(selectedQty) : selectedQty.ToString();
            if (canSplit)
            {
                selectedQty = Math.Max(1, Math.Min(item.Amount, 1 + (int)Math.Round(_splitFraction * (item.Amount - 1))));
                selectedDisplay = def.IsMoneyItem ? InventoryPalette.Cash(selectedQty) : selectedQty.ToString();
                DrawQuantitySlider(
                    "inv-split",
                    selectedDisplay,
                    item.Amount,
                    innerX,
                    sliderY,
                    innerW,
                    sliderH,
                    ref _splitFraction);

                selectedQty = Math.Max(1, Math.Min(item.Amount, 1 + (int)Math.Round(_splitFraction * (item.Amount - 1))));
                selectedDisplay = def.IsMoneyItem ? InventoryPalette.Cash(selectedQty) : selectedQty.ToString();
                bool canSplitSelected = selectedQty < item.Amount;
                string splitBtnLabel = canSplitSelected ? $"PECAH {selectedDisplay}" : "PECAH";
                if (DrawSecondaryButton(splitBtnLabel, innerX, splitBtnY, innerW, splitBtnH, enabled: canSplitSelected))
                {
                    if (_service.SplitSlot(displaySlot, selectedQty))
                    {
                        string toastDetail = def.IsMoneyItem ? InventoryPalette.Cash(selectedQty) : $"{selectedQty}x {def.Label}";
                        ShowToast($"Dipecah: {toastDetail}");
                        InventoryItem remaining = _service.Inventory.GetSlot(displaySlot);
                        _splitFraction = (remaining != null && remaining.Amount == 2) ? 0f : 0.5f;
                        _ui.ActiveSliderId = null;
                    }
                    else
                    {
                        ShowToast("Slot kosong penuh");
                    }
                }
            }

            // Primary + Destructive action buttons.
            float btnW = (innerW - 8f) * 0.5f;
            bool isEquipped = _service.IsSlotEquipped(displaySlot);
            string primaryLabel = isEquipped
                ? "SIMPAN"
                : (def.Useable ? InventoryPalette.ActionLabel(def) : "PAKAI");
            if (DrawActionButton(primaryLabel, innerX, btnY, btnW, btnH, InventoryPalette.Accent, InventoryPalette.AccentHover, InventoryPalette.OnAccent, def.Useable))
            {
                TriggerUseSlot(displaySlot);
            }

            string dropBtnLabel = !canSplit
                ? "JATUHKAN"
                : (selectedQty >= item.Amount ? "JATUHKAN SEMUA" : $"JATUHKAN {selectedDisplay}");
            if (DrawActionButton(dropBtnLabel, innerX + btnW + 8f, btnY, btnW, btnH, InventoryPalette.Destructive, InventoryPalette.DestructiveHover, InventoryPalette.OnDestructive, true))
            {
                int dropQty = canSplit ? selectedQty : item.Amount;
                string droppedLabel = def.Label;
                bool isMoney = def.IsMoneyItem;
                if (_service.DropSlot(displaySlot, dropQty))
                {
                    string droppedDetail = isMoney
                        ? InventoryPalette.Cash(dropQty)
                        : (dropQty > 1 ? $"{dropQty}x {droppedLabel}" : droppedLabel);
                    ShowToast($"Dibuang: {droppedDetail}");
                    InventoryItem remaining = _service.Inventory.GetSlot(displaySlot);
                    if (remaining == null)
                    {
                        _selectedSlot = -1;
                    }
                    else
                    {
                        _splitFraction = remaining.Amount == 2 ? 0f : 0.5f;
                        _ui.ActiveSliderId = null;
                    }
                }
            }
        }

        private void TriggerUseSlot(int slot)
        {
            InventoryItem item = _service.Inventory.GetSlot(slot);
            ItemDef def = null;
            bool hasDef = item != null && _catalog.TryGet(item.DefName, out def);
            string label = hasDef ? def.Label : "Item";
            bool isWeapon = hasDef && def.IsWeaponType;
            bool wasEquipped = _service.IsSlotEquipped(slot);

            if (_service.UseSlot(slot))
            {
                bool nowEquipped = _service.IsSlotEquipped(slot);
                if (isWeapon || wasEquipped || nowEquipped)
                {
                    ShowToast(wasEquipped ? $"Disimpan: {label}" : $"Dipasang: {label}");
                }
                else
                {
                    ShowToast($"Dipakai: {label}");
                }
            }
            else
            {
                ShowToast("Tidak bisa dipakai saat ini");
            }
        }

        private void ShowToast(string message)
        {
            _toastMsg = message ?? string.Empty;
            _toastUntilMs = Game.GameTime + 2400;
        }

        private bool DrawActionButton(string label, float x, float y, float w, float h, Color normal, Color hover, Color fg, bool enabled)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled ? InventoryPalette.ActionDisabledBg : (hovered ? hover : normal);
            Color textCol = !enabled ? InventoryPalette.ActionDisabledFg : fg;

            _ui.DrawRect(x, y, w, h, bg);
            if (!enabled)
            {
                _ui.DrawOutline(x, y, w, h, 1f, UiColors.Divider);
            }

            string fitted = _ui.FitTextWithEllipsis(label, w - 12f, 0.22f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.22f, textCol, Alignment.Center, Font.ChaletLondon);
            return hovered && _ui.LeftJustPressed;
        }

        private void DrawDragGhost()
        {
            if (_dragSlot < 0)
            {
                return;
            }

            InventoryItem item = _service.Inventory.GetSlot(_dragSlot);
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                return;
            }

            const float ghostSize = 64f;
            float gx = _ui.Cursor.X - ghostSize * 0.5f;
            float gy = _ui.Cursor.Y - ghostSize * 0.5f;
            _ui.DrawRect(gx, gy, ghostSize, ghostSize, Color.FromArgb(215, UiColors.SurfaceElevated.R, UiColors.SurfaceElevated.G, UiColors.SurfaceElevated.B));
            _ui.DrawOutline(gx, gy, ghostSize, ghostSize, 1.5f, InventoryPalette.Accent);
            DrawItemIcon(def, gx + 6f, gy + 6f, ghostSize - 12f, Color.FromArgb(235, 255, 255, 255));
        }

        private bool DrawSecondaryButton(string label, float x, float y, float w, float h, bool enabled = true)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled
                ? InventoryPalette.ActionDisabledBg
                : (hovered ? InventoryPalette.SlotActive : InventoryPalette.Slot);
            Color border = !enabled
                ? UiColors.Divider
                : (hovered ? InventoryPalette.Accent : UiColors.GlassBorder);
            Color fg = !enabled ? InventoryPalette.ActionDisabledFg : InventoryPalette.Text;

            _ui.DrawRect(x, y, w, h, bg);
            _ui.DrawOutline(x, y, w, h, 1f, border);

            string fitted = _ui.FitTextWithEllipsis(label, w - 12f, 0.21f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.21f, fg, Alignment.Center, Font.ChaletLondon);
            return enabled && hovered && _ui.LeftJustPressed;
        }

        private void DrawQuantitySlider(string sliderId, string valueText, int maxAmount, float x, float y, float w, float h, ref float fraction)
        {
            bool hovered = _ui.Hit(x, y, w, h);
            bool active = string.Equals(_ui.ActiveSliderId, sliderId, StringComparison.Ordinal);

            _ui.DrawRect(x, y, w, h, (hovered || active) ? InventoryPalette.SlotHover : InventoryPalette.Slot);
            _ui.DrawOutline(x, y, w, h, 1f, active ? InventoryPalette.Accent : UiColors.GlassBorder);

            // Top row: value label on left, quick presets (1 / 1/2 / MAX) on right.
            _ui.DrawText("Jumlah: " + valueText, x + 10f, y + 6f, 0.20f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);

            const float presetH = 19f;
            const float presetGap = 4f;
            float presetY = y + 5f;
            float maxBtnW = 34f;
            float halfBtnW = 28f;
            float oneBtnW = 24f;
            float maxBtnX = x + w - 8f - maxBtnW;
            float halfBtnX = maxBtnX - presetGap - halfBtnW;
            float oneBtnX = halfBtnX - presetGap - oneBtnW;

            if (DrawMiniPreset("1", oneBtnX, presetY, oneBtnW, presetH))
            {
                fraction = 0f;
                _ui.ActiveSliderId = null;
            }
            if (DrawMiniPreset("1/2", halfBtnX, presetY, halfBtnW, presetH))
            {
                int halfQty = Math.Max(1, maxAmount / 2);
                fraction = maxAmount > 1 ? EvoVMath.ClampFloat((float)(halfQty - 1) / (maxAmount - 1), 0f, 1f) : 0f;
                _ui.ActiveSliderId = null;
            }
            if (DrawMiniPreset("MAX", maxBtnX, presetY, maxBtnW, presetH))
            {
                fraction = 1f;
                _ui.ActiveSliderId = null;
            }

            float trackX = x + 10f;
            float trackW = w - 20f;
            float trackY = y + 36f;
            const float trackH = 6f;

            _ui.DrawRect(trackX, trackY, trackW, trackH, UiColors.BgSolid);
            float norm = EvoVMath.ClampFloat(fraction, 0f, 1f);
            _ui.DrawRect(trackX, trackY, trackW * norm, trackH, InventoryPalette.Accent);

            float thumbX = trackX + trackW * norm - 5f;
            _ui.DrawRect(thumbX, trackY - 4f, 10f, trackH + 8f, (active || hovered) ? InventoryPalette.Text : InventoryPalette.Accent);

            if (_ui.LeftJustPressed && _ui.Hit(trackX - 6f, trackY - 10f, trackW + 12f, trackH + 20f))
            {
                _ui.ActiveSliderId = sliderId;
                active = true;
            }

            if (active && _ui.LeftPressed)
            {
                fraction = EvoVMath.ClampFloat((_ui.Cursor.X - trackX) / trackW, 0f, 1f);
            }
        }

        private bool DrawMiniPreset(string label, float x, float y, float w, float h)
        {
            bool hovered = _ui.Hit(x, y, w, h);
            _ui.DrawRect(x, y, w, h, hovered ? UiColors.AccentSoft : UiColors.BgSolid);
            _ui.DrawOutline(x, y, w, h, 1f, hovered ? UiColors.Accent : UiColors.GlassBorder);
            _ui.DrawTextCenteredY(label, x + w * 0.5f, y, h, 0.16f, hovered ? UiColors.Accent : UiColors.TextSecondary, Alignment.Center, Font.ChaletLondon);
            return hovered && _ui.LeftJustPressed;
        }

        private void DrawItemIcon(ItemDef def, float x, float y, float size, Color tint)
        {
            string iconPath = InventorySlotPainter.GetIconPath(def, _catalog.CatalogPath);
            InventorySlotPainter.DrawItemIcon(_ui, def, x, y, size, tint, iconPath);
        }
    }
}
