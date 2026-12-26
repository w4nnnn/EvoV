using System;
using EvoV.Core;
using System.Collections.Generic;
using System.Drawing;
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
    /// Canvas-driven player inventory HUD following the Los Santos Tactical HUD design
    /// system (docs/referensi-ui/lemonui_inventory_hud_pink_black.html):
    /// top status header, 5 square Quick Access slots aligned 1:1 with a 5x4 scrollable
    /// tactical grid (30 slots total) + synced pink scrollbar on the left, and an item
    /// inspector panel on the right.
    /// Input model: click = sticky select, drag past threshold = move/swap/stack,
    /// double-click = use/equip, split/use/drop actions live in the right-side inspector, Esc = close.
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

            InventoryUiLayout.InventoryBounds layout = InventoryUiLayout.ComputeInventoryBounds(GameScreen.AspectRatio);

            // Semi-transparent backdrop + main HUD card shell.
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

            RefreshHotbarMap();
            EnsureInitialSelection();

            if (DrawHeader(layout.Header))
            {
                _ui.FlushAllTrackedSprites();
                return;
            }

            DrawHotbar(layout);
            DrawCategoryTabs(layout.TabsRow);
            DrawGridAndScrollbar(layout);
            DrawInspector(layout.Inspector);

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

        private bool DrawHeader(InventoryUiLayout.RectF header)
        {
            // Left: "< Kembali" button.
            const float btnH = 34f;
            float btnY = header.Y + (header.H - btnH) * 0.5f;
            if (UiKit.BackButton(_ui, header.X, btnY, btnH, out _))
            {
                _service.Close();
                return true;
            }

            // Right: Cash box + Muatan weight bar (laid out right-to-left using measured widths).
            const float pillH = 34f;
            float pillY = header.Y + (header.H - pillH) * 0.5f;

            string cashText = InventoryPalette.Cash(_service.GetCashTotal());
            float cashTextW = _ui.MeasureTextWidth(cashText, UiType.Small, Font.ChaletLondon);
            float cashW = Math.Max(88f, cashTextW + 24f);
            float cashX = header.Right - cashW;

            UiKit.Badge(
                _ui,
                cashX,
                pillY,
                cashW,
                pillH,
                cashText,
                new UiBadgeProps(
                    background: UiColors.Surface,
                    textColor: UiColors.Success,
                    borderColor: UiColors.OutlineVariant,
                    outlineThickness: 1f,
                    textScale: UiType.Small));

            // Muatan pill.
            bool devInfinite = _service.Inventory.InfiniteMode;
            float totalKg = _service.Inventory.TotalWeightGrams() / 1000f;
            float fraction = devInfinite ? 0f : Math.Max(0f, Math.Min(1f, totalKg / InventoryData.MaxWeightKg));
            string weightText = devInfinite ? "DEV · ∞" : InventoryPalette.Weight(totalKg, InventoryData.MaxWeightKg);
            float muatanLabelW = _ui.MeasureTextWidth("MUATAN", 0.19f, Font.ChaletLondon);
            float weightTextW = _ui.MeasureTextWidth(weightText, UiType.Caption, Font.ChaletLondon);
            const float barW = 90f;
            const float innerGap = 10f;
            float muatanW = 12f + muatanLabelW + innerGap + barW + innerGap + weightTextW + 12f;
            float muatanX = cashX - 10f - muatanW;

            bool nearCap = fraction >= 0.85f;
            Color barFill = nearCap ? UiColors.Warning : UiColors.Success;

            UiKit.Card(
                _ui,
                muatanX,
                pillY,
                muatanW,
                pillH,
                new UiCardProps(
                    background: UiColors.Surface,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1f,
                    topAccentHeight: 0f));
            _ui.DrawTextCenteredY("MUATAN", muatanX + 12f, pillY, pillH, 0.19f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            float barX = muatanX + 12f + muatanLabelW + innerGap;
            float barY = pillY + (pillH - 8f) * 0.5f;
            UiKit.ProgressBar(_ui, barX, barY, barW, 8f, fraction, fillColor: barFill);

            _ui.DrawTextCenteredY(weightText, muatanX + muatanW - 12f, pillY, pillH, UiType.Caption, barFill, Alignment.Right, Font.ChaletLondon);

            return false;
        }

        private void DrawHotbar(InventoryUiLayout.InventoryBounds layout)
        {
            _ui.DrawText("Akses Cepat", layout.LeftColumn.X, layout.LeftColumn.Y, 0.23f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            InventoryUiLayout.RectF strip = layout.HotbarRow;
            float slotSize = layout.HotbarSlotSize;

            _ui.DrawRect(strip.X, strip.Y, strip.W, strip.H, InventoryPalette.Surface);

            for (int i = 0; i < InventoryUiLayout.HotbarCount; i++)
            {
                float sx = strip.X + 1f + i * slotSize;
                float sy = strip.Y + 1f;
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
                    : (hovered && item != null ? InventoryPalette.SlotHover : InventoryPalette.Surface);
                _ui.DrawRect(sx, sy, slotSize, slotSize, fill);

                if (i < InventoryUiLayout.HotbarCount - 1)
                {
                    _ui.DrawRect(sx + slotSize - 1f, sy, 1f, slotSize, InventoryPalette.OutlineVariant);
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
                    _ui.DrawOutline(sx, sy, slotSize, slotSize, 1f, InventoryPalette.Outline);
                }

                if (item != null && _catalog.TryGet(item.DefName, out ItemDef def))
                {
                    float iconSize = slotSize * 0.62f;
                    float iconInset = (slotSize - iconSize) * 0.5f;
                    DrawItemIcon(def, sx + iconInset, sy + iconInset, iconSize, InventoryPalette.White);

                    // Number badge top-left: pink when selected, dark container-highest otherwise.
                    const float badgeSize = 19f;
                    float bx = sx + 5f;
                    float by = sy + 5f;
                    Color badgeBg = selected ? InventoryPalette.Accent : InventoryPalette.SlotActive;
                    Color badgeFg = selected ? InventoryPalette.OnAccent : InventoryPalette.Text;
                    _ui.DrawRect(bx, by, badgeSize, badgeSize, badgeBg);
                    _ui.DrawTextCenteredY((i + 1).ToString(), bx + badgeSize * 0.5f, by, badgeSize, 0.19f, badgeFg, Alignment.Center, Font.ChaletLondon);

                    if (isEquipped)
                    {
                        DrawEquippedBadge(sx, sy, slotSize);
                    }
                }
                else
                {
                    _ui.DrawTextCenteredY((i + 1).ToString(), sx + slotSize * 0.5f, sy, slotSize, 0.23f, InventoryPalette.TextMuted, Alignment.Center, Font.ChaletLondon);
                }
            }

            _ui.DrawOutline(strip.X, strip.Y, strip.W, strip.H, 1f, InventoryPalette.OutlineVariant);
        }

        private void DrawCategoryTabs(InventoryUiLayout.RectF tabsRow)
        {
            float tabX = tabsRow.X;
            for (int i = 0; i < CategoryTabs.Length; i++)
            {
                bool active = i == _activeTab;
                string label = CategoryTabs[i];
                float textW = _ui.MeasureTextWidth(label, 0.24f, Font.ChaletLondon);
                float dotArea = active ? 14f : 0f;
                float tabW = dotArea + textW + 12f;
                bool hovered = _ui.Hit(tabX, tabsRow.Y, tabW, tabsRow.H);

                Color fg = active
                    ? InventoryPalette.Accent
                    : (hovered ? InventoryPalette.Text : InventoryPalette.TextSecondary);

                float labelX = tabX + 4f;
                if (active)
                {
                    float dotY = tabsRow.Y + (tabsRow.H - 6f) * 0.5f;
                    _ui.DrawRect(labelX, dotY, 6f, 6f, InventoryPalette.Accent);
                    labelX += 12f;
                }

                _ui.DrawTextCenteredY(label, labelX, tabsRow.Y, tabsRow.H, 0.24f, fg, Alignment.Left, Font.ChaletLondon);

                if (hovered && _ui.LeftJustPressed)
                {
                    if (_activeTab != i)
                    {
                        _activeTab = i;
                        _targetScrollRow = 0f;
                        _currentScrollRow = 0f;
                        _lastScrollFrameMs = 0;
                    }
                }

                tabX += tabW + 16f;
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

        private void DrawGridAndScrollbar(InventoryUiLayout.InventoryBounds layout)
        {
            int maxSlots = _service.Inventory.EffectiveMaxSlots;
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

            int totalCells = unfiltered
                ? maxSlots
                : Math.Max(InventoryUiLayout.GridColumns * InventoryUiLayout.VisibleInventoryRows,
                    ((_filteredSlots.Count + InventoryUiLayout.GridColumns - 1) / InventoryUiLayout.GridColumns) * InventoryUiLayout.GridColumns);
            int totalRows = Math.Max(InventoryUiLayout.VisibleInventoryRows, (totalCells + InventoryUiLayout.GridColumns - 1) / InventoryUiLayout.GridColumns);
            int maxScroll = Math.Max(0, totalRows - InventoryUiLayout.VisibleInventoryRows);
            int nowMs = Game.GameTime;

            // Handle mouse wheel over grid or while actively dragging an item.
            bool pointerOverGridArea = _ui.Hit(layout.GridBox.X, layout.GridBox.Y, layout.ScrollTrack.Right - layout.GridBox.X, layout.GridBox.H);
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
                    if (_ui.Cursor.Y <= layout.GridBox.Y + 24f && _targetScrollRow > 0f)
                    {
                        _targetScrollRow = EvoVMath.ClampFloat(_targetScrollRow - 1f, 0f, maxScroll);
                        _lastAutoScrollMs = nowMs;
                    }
                    else if (_ui.Cursor.Y >= layout.GridBox.Bottom - 24f && _targetScrollRow < maxScroll)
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

            // Grid shell.
            InventoryUiLayout.RectF box = layout.GridBox;
            float cellSize = layout.GridCellSize;
            float clipTop = box.Y + 1f;
            float clipBottom = box.Y + box.H - 1f;
            _ui.DrawRect(box.X, box.Y, box.W, box.H, InventoryPalette.SurfaceElevated);

            // Reset grid hover before scanning visible cells (note: hotbar may already have set _hoverSlot).
            int hoverSlotThisFrame = _hoverSlot;
            _hoverCellSlot = -1;

            int firstRow = Math.Max(0, (int)Math.Floor(_currentScrollRow));
            int lastRow = Math.Min(totalRows - 1, (int)Math.Ceiling(_currentScrollRow + InventoryUiLayout.VisibleInventoryRows));

            for (int row = firstRow; row <= lastRow; row++)
            {
                float sy = clipTop + (row - _currentScrollRow) * cellSize;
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

                for (int col = 0; col < InventoryUiLayout.GridColumns; col++)
                {
                    int cellIdx = row * InventoryUiLayout.GridColumns + col;
                    int realSlot = unfiltered
                        ? (cellIdx < maxSlots ? cellIdx : -1)
                        : (cellIdx < _filteredSlots.Count ? _filteredSlots[cellIdx] : -1);

                    float sx = box.X + 1f + col * cellSize;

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
                        DrawClippedCellHairlines(sx, sy, cy, ch, cellSize, col, clipTop, clipBottom, rowAlpha);
                        if (isDropTarget && ch > 4f)
                        {
                            _ui.DrawOutline(sx + 1f, cy + 1f, cellSize - 2f, ch - 2f, 1.5f, ScaleAlpha(InventoryPalette.Accent, rowAlpha));
                        }
                        continue;
                    }

                    Color cellFill = ScaleAlpha(
                        isSelected
                            ? InventoryPalette.SlotActive
                            : (hovered ? InventoryPalette.SlotHover : InventoryPalette.Slot),
                        rowAlpha);
                    _ui.DrawRect(sx, cy, cellSize, ch, cellFill);
                    DrawClippedCellHairlines(sx, sy, cy, ch, cellSize, col, clipTop, clipBottom, rowAlpha);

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
                            _ui.DrawOutline(sx, cy, cellSize, ch, 1f, ScaleAlpha(InventoryPalette.Outline, rowAlpha));
                        }
                    }

                    if (!drawContent)
                    {
                        continue;
                    }

                    if (!_catalog.TryGet(item.DefName, out ItemDef def))
                    {
                        _ui.DrawTextCenteredY("?", sx + cellSize * 0.5f, sy, cellSize, 0.36f, ScaleAlpha(InventoryPalette.TextSecondary, rowAlpha), Alignment.Center, Font.ChaletLondon);
                        continue;
                    }

                    if (InventoryUiLayout.ComputeClippedIconBox(
                        sx,
                        sy,
                        cellSize,
                        cy,
                        ch,
                        0.60f,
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
                    if (hotbarIdx >= 0 && sy + 4f >= clipTop && sy + 21f <= clipBottom)
                    {
                        const float hbSize = 17f;
                        _ui.DrawRect(sx + 4f, sy + 4f, hbSize, hbSize, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawOutline(sx + 4f, sy + 4f, hbSize, hbSize, 1f, ScaleAlpha(InventoryPalette.OutlineVariant, rowAlpha));
                        _ui.DrawTextCenteredY((hotbarIdx + 1).ToString(), sx + 4f + hbSize * 0.5f, sy + 4f, hbSize, 0.17f, ScaleAlpha(InventoryPalette.Accent, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    // Top-right equipped indicator chip for active weapon slot.
                    if (isEquipped && sy + 4f >= clipTop && sy + 20f <= clipBottom)
                    {
                        DrawEquippedBadge(sx, sy, cellSize, rowAlpha);
                    }

                    // Bottom-right quantity badge ($500/$12.5K for currency, x1/x12 for items).
                    if (sy + cellSize - 23f >= clipTop && sy + cellSize - 4f <= clipBottom)
                    {
                        DrawCellQtyBadge(def, item.Amount, sx, sy, cellSize, rowAlpha);
                    }

                    // Bottom-left weapon ammo count if applicable.
                    if (def.IsWeaponType && item.Ammo > 0 && sy + cellSize - 22f >= clipTop && sy + cellSize - 4f <= clipBottom)
                    {
                        string ammoText = item.Ammo.ToString();
                        float aw = Math.Max(22f, _ui.MeasureTextWidth(ammoText, 0.18f, Font.ChaletLondon) + 10f);
                        const float ah = 18f;
                        _ui.DrawRect(sx + 4f, sy + cellSize - ah - 4f, aw, ah, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawTextCenteredY(ammoText, sx + 4f + aw * 0.5f, sy + cellSize - ah - 4f, ah, 0.18f, ScaleAlpha(InventoryPalette.Accent, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }
                }
            }

            _ui.DrawOutline(box.X, box.Y, box.W, box.H, 1f, InventoryPalette.OutlineVariant);
            _hoverSlot = hoverSlotThisFrame;

            DrawScrollbar(layout.ScrollTrack, _currentScrollRow, totalRows, maxScroll);
        }

        private void DrawClippedCellHairlines(
            float sx,
            float sy,
            float cy,
            float ch,
            float cellSize,
            int col,
            float clipTop,
            float clipBottom,
            float alpha)
        {
            Color divider = ScaleAlpha(InventoryPalette.Divider, alpha);
            if (col < InventoryUiLayout.GridColumns - 1 && ch > 0.5f)
            {
                _ui.DrawRect(sx + cellSize - 1f, cy, 1f, ch, divider);
            }

            float bottomLineY = sy + cellSize - 1f;
            if (bottomLineY >= clipTop && bottomLineY + 1f <= clipBottom)
            {
                _ui.DrawRect(sx, bottomLineY, cellSize, 1f, divider);
            }
        }

        private void DrawCellQtyBadge(ItemDef def, int amount, float sx, float sy, float cellSize, float alpha = 1f)
        {
            string label = InventoryPalette.FormatCellBadge(def, amount);
            Color fg = ScaleAlpha(def != null && def.IsMoneyItem ? InventoryPalette.Success : InventoryPalette.Text, alpha);
            float textW = _ui.MeasureTextWidth(label, 0.19f, Font.ChaletLondon);
            float bW = Math.Max(24f, textW + 10f);
            const float bH = 19f;
            float bx = sx + cellSize - bW - 4f;
            float by = sy + cellSize - bH - 4f;

            _ui.DrawRect(bx, by, bW, bH, ScaleAlpha(InventoryPalette.BadgeBg, alpha));
            _ui.DrawTextCenteredY(label, bx + bW * 0.5f, by, bH, 0.19f, fg, Alignment.Center, Font.ChaletLondon);
        }

        private void DrawEquippedBadge(float sx, float sy, float cellSize, float alpha = 1f)
        {
            const string label = "AKTIF";
            float textW = _ui.MeasureTextWidth(label, 0.16f, Font.ChaletLondon);
            float bW = Math.Max(34f, textW + 8f);
            const float bH = 16f;
            float bx = sx + cellSize - bW - 4f;
            float by = sy + 4f;

            _ui.DrawRect(bx, by, bW, bH, ScaleAlpha(InventoryPalette.BadgeBg, alpha));
            _ui.DrawOutline(bx, by, bW, bH, 1f, ScaleAlpha(InventoryPalette.Success, alpha));
            _ui.DrawTextCenteredY(label, bx + bW * 0.5f, by, bH, 0.16f, ScaleAlpha(InventoryPalette.Success, alpha), Alignment.Center, Font.ChaletLondon);
        }

        private void DrawScrollbar(InventoryUiLayout.RectF track, float scrollRow, int totalRows, int maxScroll)
        {
            _ui.DrawRect(track.X, track.Y, track.W, track.H, InventoryPalette.SlotHover);

            if (maxScroll <= 0)
            {
                _ui.DrawRect(track.X, track.Y, track.W, track.H, InventoryPalette.SlotActive);
                _draggingScrollbar = false;
                return;
            }

            var (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumbSmooth(
                track.Y,
                track.H,
                scrollRow,
                totalRows,
                InventoryUiLayout.VisibleInventoryRows);

            bool trackHit = _ui.Hit(track.X - 4f, track.Y, track.W + 8f, track.H);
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
                    InventoryUiLayout.VisibleInventoryRows);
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

        private void HandlePointerGestures(InventoryUiLayout.InventoryBounds layout)
        {
            // Reset frame-level hotbar/grid hover for next frame's Hotbar pass; note that
            // _hoverSlot currently holds this frame's combined hotbar+grid hover!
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

            // 3. Release: commit drag move/swap/merge into hovered cell (including empty slots!).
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

            // 4. Clicking outside card/interactive areas clears selection.
            if (_ui.LeftJustPressed &&
                _hoverSlot < 0 &&
                !layout.Card.Contains(cursor.X, cursor.Y))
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
            _ui.DrawRect(insp.X, insp.Y, insp.W, insp.H, InventoryPalette.Surface);
            _ui.DrawOutline(insp.X, insp.Y, insp.W, insp.H, 1f, InventoryPalette.OutlineVariant);

            const float pad = 18f;
            float innerX = insp.X + pad;
            float innerW = insp.W - pad * 2f;
            float curY = insp.Y + pad;

            int displaySlot = _selectedSlot >= 0 ? _selectedSlot : _hoverSlot;
            InventoryItem item = displaySlot >= 0 ? _service.Inventory.GetSlot(displaySlot) : null;
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                _ui.DrawText("PILIH ITEM", innerX, curY + 4f, 0.21f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Detail Item", innerX, curY + 24f, 0.42f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);
                _ui.DrawRect(innerX, curY + 62f, innerW, 1f, InventoryPalette.OutlineVariant);
                _ui.DrawWrappedText("Pilih slot item di sebelah kiri untuk melihat pratinjau, statistik, dan aksi cepat.", innerX, curY + 80f, innerW, 0.25f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                return;
            }

            if (displaySlot != _splitSlot)
            {
                _splitSlot = displaySlot;
                _splitFraction = item.Amount == 2 ? 0f : 0.5f;
                _ui.ActiveSliderId = null;
            }

            bool canSplit = item.Amount > 1;

            // Header: Category tag + qty pill + fitted title + bottom divider.
            string catLabel = InventoryPalette.CategoryLabel(def.Type);
            _ui.DrawText(catLabel, innerX, curY, 0.20f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);

            string qtyBadge = InventoryPalette.FormatDetailQuantity(def, item.Amount);
            Color qtyBadgeFg = def.IsMoneyItem ? InventoryPalette.Success : InventoryPalette.Accent;
            float qtyTextW = _ui.MeasureTextWidth(qtyBadge, 0.21f, Font.ChaletLondon);
            float badgeW = Math.Max(34f, qtyTextW + 16f);
            const float badgeH = 24f;
            float badgeX = innerX + innerW - badgeW;
            float badgeY = curY + 14f;
            _ui.DrawRect(badgeX, badgeY, badgeW, badgeH, InventoryPalette.BgSolid);
            _ui.DrawOutline(badgeX, badgeY, badgeW, badgeH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawTextCenteredY(qtyBadge, badgeX + badgeW * 0.5f, badgeY, badgeH, 0.21f, qtyBadgeFg, Alignment.Center, Font.ChaletLondon);

            string fittedTitle = _ui.FitTextWithEllipsis(def.Label, innerW - badgeW - 12f, 0.42f, Font.ChaletComprimeCologne);
            _ui.DrawText(fittedTitle, innerX, curY + 16f, 0.42f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float headerBottomY = curY + 54f;
            _ui.DrawRect(innerX, headerBottomY, innerW, 1f, InventoryPalette.OutlineVariant);

            // Preview box (slightly more compact when split controls are shown).
            float previewY = headerBottomY + 14f;
            float previewH = canSplit ? 128f : 200f;
            _ui.DrawRect(innerX, previewY, innerW, previewH, InventoryPalette.BgSolid);
            _ui.DrawOutline(innerX, previewY, innerW, previewH, 1f, InventoryPalette.OutlineVariant);
            float previewIconSize = canSplit ? 86f : 124f;
            DrawItemIcon(def, innerX + (innerW - previewIconSize) * 0.5f, previewY + (previewH - previewIconSize) * 0.5f, previewIconSize, InventoryPalette.White);

            // Description (true wrapped text).
            float descY = previewY + previewH + 10f;
            _ui.DrawWrappedText(def.Description, innerX, descY, innerW, 0.24f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            // Anchor stats, split block (when stack > 1), and action buttons at the bottom of the inspector.
            const float btnH = 38f;
            float btnY = insp.Bottom - pad - btnH;
            const float statsH = 56f;
            const float splitBtnH = 32f;
            const float sliderH = 54f;
            float splitBtnY = btnY - 12f - splitBtnH;
            float sliderY = splitBtnY - 6f - sliderH;
            float statsY = canSplit ? (sliderY - 12f - statsH) : (btnY - 16f - statsH);

            if (!string.IsNullOrEmpty(_toastMsg) && Game.GameTime <= _toastUntilMs)
            {
                string fittedToast = _ui.FitTextWithEllipsis(_toastMsg, innerW, 0.20f, Font.ChaletLondon);
                _ui.DrawText(fittedToast, innerX, statsY - 22f, 0.20f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);
            }

            _ui.DrawRect(innerX, statsY, innerW, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawRect(innerX, statsY + statsH, innerW, 1f, InventoryPalette.OutlineVariant);

            float colW = innerW / 3f;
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
                float cx = innerX + i * colW + 4f;
                _ui.DrawText(statLabels[i], cx, statsY + 8f, 0.18f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
                Color valCol = i == 2 && effectVal != "-" ? InventoryPalette.Success : InventoryPalette.Text;
                string fittedVal = _ui.FitTextWithEllipsis(statValues[i], colW - 8f, 0.23f, Font.ChaletLondon);
                _ui.DrawText(fittedVal, cx, statsY + 28f, 0.23f, valCol, Alignment.Left, Font.ChaletLondon);
            }

            // Inline quantity slider in the right-side inspector when stack > 1 (applies to both PECAH and JATUHKAN).
            int selectedQty = item.Amount;
            string selectedDisplay = def.IsMoneyItem ? InventoryPalette.Cash(selectedQty) : selectedQty.ToString();
            if (canSplit)
            {
                selectedQty = Math.Max(1, Math.Min(item.Amount, 1 + (int)Math.Round(_splitFraction * (item.Amount - 1))));
                selectedDisplay = def.IsMoneyItem ? InventoryPalette.Cash(selectedQty) : selectedQty.ToString();
                DrawPinkSlider(
                    "inv-split",
                    selectedDisplay,
                    innerX,
                    sliderY,
                    innerW,
                    sliderH,
                    ref _splitFraction);

                selectedQty = Math.Max(1, Math.Min(item.Amount, 1 + (int)Math.Round(_splitFraction * (item.Amount - 1))));
                selectedDisplay = def.IsMoneyItem ? InventoryPalette.Cash(selectedQty) : selectedQty.ToString();
                bool canSplitSelected = selectedQty < item.Amount;
                string splitBtnLabel = canSplitSelected ? $"PECAH {selectedDisplay}" : "PECAH";
                if (DrawSplitButton(splitBtnLabel, innerX, splitBtnY, innerW, splitBtnH, enabled: canSplitSelected))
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
            if (DrawPinkButton(primaryLabel, innerX, btnY, btnW, btnH, InventoryPalette.Accent, InventoryPalette.AccentHover, InventoryPalette.OnAccent, def.Useable))
            {
                TriggerUseSlot(displaySlot);
            }

            string dropBtnLabel = !canSplit
                ? "JATUHKAN"
                : (selectedQty >= item.Amount ? "JATUHKAN SEMUA" : $"JATUHKAN {selectedDisplay}");
            if (DrawPinkButton(dropBtnLabel, innerX + btnW + 8f, btnY, btnW, btnH, InventoryPalette.Destructive, InventoryPalette.DestructiveHover, InventoryPalette.OnDestructive, true))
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

        private bool DrawPinkButton(string label, float x, float y, float w, float h, Color normal, Color hover, Color fg, bool enabled)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled ? InventoryPalette.ActionDisabledBg : (hovered ? hover : normal);
            Color textCol = !enabled ? InventoryPalette.ActionDisabledFg : fg;

            _ui.DrawRect(x, y, w, h, bg);
            string fitted = _ui.FitTextWithEllipsis(label, w - 12f, 0.23f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.23f, textCol, Alignment.Center, Font.ChaletLondon);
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
            _ui.DrawRect(gx, gy, ghostSize, ghostSize, Color.FromArgb(205, InventoryPalette.Surface.R, InventoryPalette.Surface.G, InventoryPalette.Surface.B));
            _ui.DrawOutline(gx, gy, ghostSize, ghostSize, 1.5f, InventoryPalette.Accent);
            DrawItemIcon(def, gx + 6f, gy + 6f, ghostSize - 12f, Color.FromArgb(230, 255, 255, 255));
        }

        private bool DrawSplitButton(string label, float x, float y, float w, float h, bool enabled = true)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled
                ? InventoryPalette.ActionDisabledBg
                : (hovered ? InventoryPalette.SlotActive : InventoryPalette.Slot);
            Color border = !enabled
                ? InventoryPalette.OutlineVariant
                : (hovered ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
            Color fg = !enabled ? InventoryPalette.ActionDisabledFg : InventoryPalette.Text;

            _ui.DrawRect(x, y, w, h, bg);
            _ui.DrawOutline(x, y, w, h, 1f, border);

            string fitted = _ui.FitTextWithEllipsis(label, w - 12f, 0.22f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.22f, fg, Alignment.Center, Font.ChaletLondon);
            return enabled && hovered && _ui.LeftJustPressed;
        }

        private void DrawPinkSlider(string sliderId, string valueText, float x, float y, float w, float h, ref float fraction)
        {
            bool hovered = _ui.Hit(x, y, w, h);
            bool active = string.Equals(_ui.ActiveSliderId, sliderId, StringComparison.Ordinal);

            _ui.DrawRect(x, y, w, h, (hovered || active) ? InventoryPalette.SlotHover : InventoryPalette.Slot);
            _ui.DrawOutline(x, y, w, h, 1f, active ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
            _ui.DrawText("Pilih jumlah", x + 10f, y + 6f, 0.21f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(valueText, x + w - 10f, y + 6f, 0.22f, InventoryPalette.Accent, Alignment.Right, Font.ChaletLondon);

            float trackX = x + 10f;
            float trackW = w - 20f;
            float trackY = y + 34f;
            const float trackH = 6f;

            _ui.DrawRect(trackX, trackY, trackW, trackH, InventoryPalette.BgSolid);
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

        private void DrawItemIcon(ItemDef def, float x, float y, float size, Color tint)
        {
            string iconPath = InventorySlotPainter.GetIconPath(def, _catalog.CatalogPath);
            InventorySlotPainter.DrawItemIcon(_ui, def, x, y, size, tint, iconPath);
        }
    }
}
