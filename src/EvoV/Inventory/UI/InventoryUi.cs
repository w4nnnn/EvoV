using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.UI;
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
    /// double-click = use/equip, right-click = context menu, Esc = close (context first).
    /// </summary>
    internal sealed class InventoryUi
    {
        private const float DragThresholdPx = 6f;
        private const int DoubleClickMs = 350;
        private const int AutoScrollIntervalMs = 260;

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
        private int _contextSlot = -1;
        private bool _waitAcceptRelease;
        private bool _autoSelectPending = true;
        private bool _contextOpen;
        private float _splitFraction = 0.5f;
        private int _activeTab;
        private int _scrollRow;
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
            _scrollRow = 0;
            _draggingScrollbar = false;
            _autoSelectPending = true;
            _waitAcceptRelease = true;
            _toastMsg = string.Empty;
            _toastUntilMs = 0;
            CloseContext();
        }

        public void UpdateAndDraw()
        {
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate))
            {
                if (_contextOpen)
                {
                    CloseContext();
                }
                else
                {
                    _service.Close();
                    return;
                }
            }

            if (_isBlocked != null && _isBlocked())
            {
                _service.Close();
                return;
            }

            InventoryUiLayout.InventoryBounds layout = InventoryUiLayout.ComputeInventoryBounds(GameScreen.AspectRatio);

            // Semi-transparent backdrop so the game stays subtly visible behind the HUD.
            _ui.DrawRect(0f, 0f, layout.ScreenW, 1080f, InventoryPalette.Backdrop);

            // Main HUD card shell.
            _ui.DrawRect(layout.Card.X, layout.Card.Y, layout.Card.W, layout.Card.H, InventoryPalette.Bg);
            _ui.DrawOutline(layout.Card.X, layout.Card.Y, layout.Card.W, layout.Card.H, 1f, InventoryPalette.OutlineVariant);

            RefreshHotbarMap();
            EnsureInitialSelection();

            if (DrawHeader(layout.Header))
            {
                return;
            }

            DrawHotbar(layout);
            DrawCategoryTabs(layout.TabsRow);
            DrawGridAndScrollbar(layout);
            DrawInspector(layout.Inspector);

            HandlePointerGestures(layout);
            DrawDragGhost();
            DrawContextMenu(layout.ScreenW);
            _ui.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(_catalog?.CatalogPath));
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

            for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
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
            float labelW = _ui.MeasureTextWidth("Kembali", 0.28f, Font.ChaletComprimeCologne);
            float backW = 14f + 10f + labelW + 14f;
            float btnH = 34f;
            float btnY = header.Y + (header.H - btnH) * 0.5f;
            bool backHovered = !_contextOpen && _ui.Hit(header.X, btnY, backW, btnH);
            Color backFg = backHovered ? InventoryPalette.Accent : InventoryPalette.TextSecondary;

            InventoryPalette.DrawChevronLeft(_ui, header.X + 4f, btnY + (btnH - 11f) * 0.5f, backFg);
            _ui.DrawTextCenteredY("Kembali", header.X + 18f, btnY, btnH, 0.28f, backFg, Alignment.Left, Font.ChaletComprimeCologne);

            if (backHovered && _ui.LeftJustPressed)
            {
                _service.Close();
                return true;
            }

            // Right: Cash box + Muatan weight bar (laid out right-to-left using measured widths).
            float pillH = 34f;
            float pillY = header.Y + (header.H - pillH) * 0.5f;

            string cashText = InventoryPalette.Cash(Game.Player.Money);
            float cashTextW = _ui.MeasureTextWidth(cashText, 0.24f, Font.ChaletLondon);
            float cashW = Math.Max(88f, cashTextW + 24f);
            float cashX = header.Right - cashW;

            _ui.DrawRect(cashX, pillY, cashW, pillH, InventoryPalette.Surface);
            _ui.DrawOutline(cashX, pillY, cashW, pillH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawTextCenteredY(cashText, cashX + cashW * 0.5f, pillY, pillH, 0.24f, InventoryPalette.Success, Alignment.Center, Font.ChaletLondon);

            // Muatan pill.
            float totalKg = _service.Inventory.TotalWeightGrams() / 1000f;
            float fraction = Math.Max(0f, Math.Min(1f, totalKg / InventoryData.MaxWeightKg));
            string weightText = InventoryPalette.Weight(totalKg, InventoryData.MaxWeightKg);
            float muatanLabelW = _ui.MeasureTextWidth("MUATAN", 0.19f, Font.ChaletLondon);
            float weightTextW = _ui.MeasureTextWidth(weightText, 0.22f, Font.ChaletLondon);
            const float barW = 90f;
            const float innerGap = 10f;
            float muatanW = 12f + muatanLabelW + innerGap + barW + innerGap + weightTextW + 12f;
            float muatanX = cashX - 10f - muatanW;

            bool nearCap = fraction >= 0.85f;
            Color barFill = nearCap ? InventoryPalette.Warning : InventoryPalette.Success;

            _ui.DrawRect(muatanX, pillY, muatanW, pillH, InventoryPalette.Surface);
            _ui.DrawOutline(muatanX, pillY, muatanW, pillH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawTextCenteredY("MUATAN", muatanX + 12f, pillY, pillH, 0.19f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            float barX = muatanX + 12f + muatanLabelW + innerGap;
            float barY = pillY + (pillH - 8f) * 0.5f;
            _ui.DrawRect(barX, barY, barW, 8f, InventoryPalette.SlotActive);
            _ui.DrawRect(barX, barY, barW * fraction, 8f, barFill);

            _ui.DrawTextCenteredY(weightText, muatanX + muatanW - 12f, pillY, pillH, 0.22f, barFill, Alignment.Right, Font.ChaletLondon);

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

                bool hovered = !_contextOpen && _ui.Hit(sx, sy, slotSize, slotSize);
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
                bool hovered = !_contextOpen && _ui.Hit(tabX, tabsRow.Y, tabW, tabsRow.H);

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
                        _scrollRow = 0;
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
            bool unfiltered = _activeTab == 0;
            _filteredSlots.Clear();
            if (!unfiltered)
            {
                for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
                {
                    InventoryItem it = _service.Inventory.GetSlot(slot);
                    if (it != null && _catalog.TryGet(it.DefName, out ItemDef vd) && MatchesCategory(vd))
                    {
                        _filteredSlots.Add(slot);
                    }
                }
            }

            int totalCells = unfiltered
                ? InventoryData.MaxSlots
                : Math.Max(InventoryUiLayout.GridColumns * InventoryUiLayout.VisibleInventoryRows,
                    ((_filteredSlots.Count + InventoryUiLayout.GridColumns - 1) / InventoryUiLayout.GridColumns) * InventoryUiLayout.GridColumns);
            int totalRows = Math.Max(InventoryUiLayout.VisibleInventoryRows, (totalCells + InventoryUiLayout.GridColumns - 1) / InventoryUiLayout.GridColumns);
            int maxScroll = Math.Max(0, totalRows - InventoryUiLayout.VisibleInventoryRows);

            // Handle mouse wheel over grid or while actively dragging an item.
            bool pointerOverGridArea = _ui.Hit(layout.GridBox.X, layout.GridBox.Y, layout.ScrollTrack.Right - layout.GridBox.X, layout.GridBox.H);
            if (!_contextOpen && maxScroll > 0 && (pointerOverGridArea || _dragSlot >= 0))
            {
                if (_ui.ScrollUp)
                {
                    _scrollRow = Math.Max(0, _scrollRow - 1);
                }
                else if (_ui.ScrollDown)
                {
                    _scrollRow = Math.Min(maxScroll, _scrollRow + 1);
                }
            }

            // Auto-scroll when dragging near top/bottom edge of visible grid.
            if (!_contextOpen && _dragSlot >= 0 && maxScroll > 0 && pointerOverGridArea)
            {
                int nowMs = Game.GameTime;
                if (nowMs - _lastAutoScrollMs >= AutoScrollIntervalMs)
                {
                    if (_ui.Cursor.Y <= layout.GridBox.Y + 24f && _scrollRow > 0)
                    {
                        _scrollRow--;
                        _lastAutoScrollMs = nowMs;
                    }
                    else if (_ui.Cursor.Y >= layout.GridBox.Bottom - 24f && _scrollRow < maxScroll)
                    {
                        _scrollRow++;
                        _lastAutoScrollMs = nowMs;
                    }
                }
            }

            _scrollRow = InventoryUiLayout.ClampScrollRow(_scrollRow, totalCells, InventoryUiLayout.GridColumns, InventoryUiLayout.VisibleInventoryRows);

            // Grid shell.
            InventoryUiLayout.RectF box = layout.GridBox;
            float cellSize = layout.GridCellSize;
            _ui.DrawRect(box.X, box.Y, box.W, box.H, InventoryPalette.SurfaceElevated);

            // Reset grid hover before scanning visible cells (note: hotbar may already have set _hoverSlot).
            int hoverSlotThisFrame = _hoverSlot;
            _hoverCellSlot = -1;

            for (int vRow = 0; vRow < InventoryUiLayout.VisibleInventoryRows; vRow++)
            {
                for (int col = 0; col < InventoryUiLayout.GridColumns; col++)
                {
                    int cellIdx = (_scrollRow + vRow) * InventoryUiLayout.GridColumns + col;
                    int realSlot = unfiltered
                        ? (cellIdx < InventoryData.MaxSlots ? cellIdx : -1)
                        : (cellIdx < _filteredSlots.Count ? _filteredSlots[cellIdx] : -1);

                    float sx = box.X + 1f + col * cellSize;
                    float sy = box.Y + 1f + vRow * cellSize;

                    InventoryItem item = realSlot >= 0 ? _service.Inventory.GetSlot(realSlot) : null;
                    bool hovered = !_contextOpen && _ui.Hit(sx, sy, cellSize, cellSize);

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
                        Color emptyFill = isDropTarget ? InventoryPalette.SlotHover : InventoryPalette.EmptySlot;
                        _ui.DrawRect(sx, sy, cellSize, cellSize, emptyFill);
                        DrawCellHairlines(sx, sy, cellSize, col, vRow);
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
                    DrawCellHairlines(sx, sy, cellSize, col, vRow);

                    if (isSelected)
                    {
                        _ui.DrawOutline(sx, sy, cellSize, cellSize, 2f, InventoryPalette.Accent);
                    }
                    else if (isDropTarget)
                    {
                        _ui.DrawOutline(sx, sy, cellSize, cellSize, 2f, InventoryPalette.AccentHover);
                    }
                    else if (isEquipped)
                    {
                        _ui.DrawOutline(sx, sy, cellSize, cellSize, 2f, InventoryPalette.Success);
                    }
                    else if (hovered)
                    {
                        _ui.DrawOutline(sx, sy, cellSize, cellSize, 1f, InventoryPalette.Outline);
                    }

                    if (!_catalog.TryGet(item.DefName, out ItemDef def))
                    {
                        _ui.DrawTextCenteredY("?", sx + cellSize * 0.5f, sy, cellSize, 0.36f, InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);
                        continue;
                    }

                    Color iconTint = isDragged ? Color.FromArgb(90, 255, 255, 255) : InventoryPalette.White;
                    float iconSize = cellSize * 0.60f;
                    float iconInset = (cellSize - iconSize) * 0.5f;
                    DrawItemIcon(def, sx + iconInset, sy + iconInset - 2f, iconSize, iconTint);

                    // Top-left hotbar indicator chip if bound to slot 1..5.
                    int hotbarIdx = FindHotbarIndex(realSlot);
                    if (hotbarIdx >= 0)
                    {
                        const float hbSize = 17f;
                        _ui.DrawRect(sx + 4f, sy + 4f, hbSize, hbSize, InventoryPalette.BadgeBg);
                        _ui.DrawOutline(sx + 4f, sy + 4f, hbSize, hbSize, 1f, InventoryPalette.OutlineVariant);
                        _ui.DrawTextCenteredY((hotbarIdx + 1).ToString(), sx + 4f + hbSize * 0.5f, sy + 4f, hbSize, 0.17f, InventoryPalette.Accent, Alignment.Center, Font.ChaletLondon);
                    }

                    // Top-right equipped indicator chip for active weapon slot.
                    if (isEquipped)
                    {
                        DrawEquippedBadge(sx, sy, cellSize);
                    }

                    // Bottom-right quantity badge (x1, x12, etc.).
                    DrawCellQtyBadge(item.Amount, sx, sy, cellSize);

                    // Bottom-left weapon ammo count if applicable.
                    if (def.IsWeaponType && item.Ammo > 0)
                    {
                        string ammoText = item.Ammo.ToString();
                        float aw = Math.Max(22f, _ui.MeasureTextWidth(ammoText, 0.18f, Font.ChaletLondon) + 10f);
                        const float ah = 18f;
                        _ui.DrawRect(sx + 4f, sy + cellSize - ah - 4f, aw, ah, InventoryPalette.BadgeBg);
                        _ui.DrawTextCenteredY(ammoText, sx + 4f + aw * 0.5f, sy + cellSize - ah - 4f, ah, 0.18f, InventoryPalette.Accent, Alignment.Center, Font.ChaletLondon);
                    }
                }
            }

            _ui.DrawOutline(box.X, box.Y, box.W, box.H, 1f, InventoryPalette.OutlineVariant);
            _hoverSlot = hoverSlotThisFrame;

            DrawScrollbar(layout.ScrollTrack, _scrollRow, totalRows, maxScroll);
        }

        private void DrawCellHairlines(float sx, float sy, float cellSize, int col, int vRow)
        {
            if (col < InventoryUiLayout.GridColumns - 1)
            {
                _ui.DrawRect(sx + cellSize - 1f, sy, 1f, cellSize, InventoryPalette.Divider);
            }

            if (vRow < InventoryUiLayout.VisibleInventoryRows - 1)
            {
                _ui.DrawRect(sx, sy + cellSize - 1f, cellSize, 1f, InventoryPalette.Divider);
            }
        }

        private void DrawCellQtyBadge(int amount, float sx, float sy, float cellSize)
        {
            string label = amount > 999 ? "999+" : "x" + amount;
            float textW = _ui.MeasureTextWidth(label, 0.19f, Font.ChaletLondon);
            float bW = Math.Max(24f, textW + 10f);
            const float bH = 19f;
            float bx = sx + cellSize - bW - 4f;
            float by = sy + cellSize - bH - 4f;

            _ui.DrawRect(bx, by, bW, bH, InventoryPalette.BadgeBg);
            _ui.DrawTextCenteredY(label, bx + bW * 0.5f, by, bH, 0.19f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);
        }

        private void DrawEquippedBadge(float sx, float sy, float cellSize)
        {
            const string label = "AKTIF";
            float textW = _ui.MeasureTextWidth(label, 0.16f, Font.ChaletLondon);
            float bW = Math.Max(34f, textW + 8f);
            const float bH = 16f;
            float bx = sx + cellSize - bW - 4f;
            float by = sy + 4f;

            _ui.DrawRect(bx, by, bW, bH, InventoryPalette.BadgeBg);
            _ui.DrawOutline(bx, by, bW, bH, 1f, InventoryPalette.Success);
            _ui.DrawTextCenteredY(label, bx + bW * 0.5f, by, bH, 0.16f, InventoryPalette.Success, Alignment.Center, Font.ChaletLondon);
        }

        private void DrawScrollbar(InventoryUiLayout.RectF track, int scrollRow, int totalRows, int maxScroll)
        {
            _ui.DrawRect(track.X, track.Y, track.W, track.H, InventoryPalette.SlotHover);

            if (maxScroll <= 0)
            {
                _ui.DrawRect(track.X, track.Y, track.W, track.H, InventoryPalette.SlotActive);
                _draggingScrollbar = false;
                return;
            }

            var (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumb(
                track.Y,
                track.H,
                scrollRow,
                totalRows,
                InventoryUiLayout.VisibleInventoryRows);

            bool trackHit = !_contextOpen && _ui.Hit(track.X - 4f, track.Y, track.W + 8f, track.H);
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
                float norm = EvoVUiCanvas.ClampFloat((_ui.Cursor.Y - track.Y - thumbH * 0.5f) / usableH, 0f, 1f);
                _scrollRow = (int)Math.Round(norm * maxScroll);
                (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumb(
                    track.Y,
                    track.H,
                    _scrollRow,
                    totalRows,
                    InventoryUiLayout.VisibleInventoryRows);
            }

            Color thumbColor = (_draggingScrollbar || trackHit) ? InventoryPalette.AccentHover : InventoryPalette.Accent;
            _ui.DrawRect(track.X, thumbY, track.W, thumbH, thumbColor);
        }

        private void HandlePointerGestures(InventoryUiLayout.InventoryBounds layout)
        {
            // Reset frame-level hotbar/grid hover for next frame's Hotbar pass; note that
            // _hoverSlot currently holds this frame's combined hotbar+grid hover!
            if (_contextOpen)
            {
                _leftHeldPrev = _ui.LeftPressed;
                _hoverSlot = -1;
                return;
            }

            int nowMs = Game.GameTime;
            PointF cursor = _ui.Cursor;

            // Right-click opens context menu on hovered (or selected) item.
            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.CursorCancel))
            {
                int target = _hoverSlot >= 0 ? _hoverSlot : _selectedSlot;
                InventoryItem targetItem = target >= 0 ? _service.Inventory.GetSlot(target) : null;
                if (targetItem != null && _catalog.TryGet(targetItem.DefName, out _))
                {
                    _selectedSlot = target;
                    OpenContext(target);
                    _leftHeldPrev = _ui.LeftPressed;
                    _hoverSlot = -1;
                    return;
                }
            }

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

            // Header: Category tag + qty pill + fitted title + bottom divider.
            string catLabel = InventoryPalette.CategoryLabel(def.Type);
            _ui.DrawText(catLabel, innerX, curY, 0.20f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);

            string qtyBadge = "x" + item.Amount;
            float qtyTextW = _ui.MeasureTextWidth(qtyBadge, 0.21f, Font.ChaletLondon);
            float badgeW = Math.Max(34f, qtyTextW + 16f);
            const float badgeH = 24f;
            float badgeX = innerX + innerW - badgeW;
            float badgeY = curY + 14f;
            _ui.DrawRect(badgeX, badgeY, badgeW, badgeH, InventoryPalette.BgSolid);
            _ui.DrawOutline(badgeX, badgeY, badgeW, badgeH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawTextCenteredY(qtyBadge, badgeX + badgeW * 0.5f, badgeY, badgeH, 0.21f, InventoryPalette.Accent, Alignment.Center, Font.ChaletLondon);

            string fittedTitle = _ui.FitTextWithEllipsis(def.Label, innerW - badgeW - 12f, 0.42f, Font.ChaletComprimeCologne);
            _ui.DrawText(fittedTitle, innerX, curY + 16f, 0.42f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float headerBottomY = curY + 54f;
            _ui.DrawRect(innerX, headerBottomY, innerW, 1f, InventoryPalette.OutlineVariant);

            // Preview box.
            float previewY = headerBottomY + 14f;
            const float previewH = 200f;
            _ui.DrawRect(innerX, previewY, innerW, previewH, InventoryPalette.BgSolid);
            _ui.DrawOutline(innerX, previewY, innerW, previewH, 1f, InventoryPalette.OutlineVariant);
            const float previewIconSize = 124f;
            DrawItemIcon(def, innerX + (innerW - previewIconSize) * 0.5f, previewY + (previewH - previewIconSize) * 0.5f, previewIconSize, InventoryPalette.White);

            // Description (true wrapped text).
            float descY = previewY + previewH + 12f;
            _ui.DrawWrappedText(def.Description, innerX, descY, innerW, 0.24f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            // Anchor stats & action buttons cleanly at the bottom of the inspector.
            const float btnH = 38f;
            float btnY = insp.Bottom - pad - btnH;
            const float statsH = 56f;
            float statsY = btnY - 16f - statsH;

            if (!string.IsNullOrEmpty(_toastMsg) && Game.GameTime <= _toastUntilMs)
            {
                string fittedToast = _ui.FitTextWithEllipsis(_toastMsg, innerW, 0.20f, Font.ChaletLondon);
                _ui.DrawText(fittedToast, innerX, statsY - 24f, 0.20f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);
            }

            _ui.DrawRect(innerX, statsY, innerW, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawRect(innerX, statsY + statsH, innerW, 1f, InventoryPalette.OutlineVariant);

            float colW = innerW / 3f;
            string effectVal = InventoryPalette.Effect(def);
            string[] statLabels = { "STOK", "BERAT", "EFEK" };
            string[] statValues =
            {
                "x" + item.Amount,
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

            if (DrawPinkButton("JATUHKAN", innerX + btnW + 8f, btnY, btnW, btnH, InventoryPalette.Destructive, InventoryPalette.DestructiveHover, InventoryPalette.OnDestructive, true))
            {
                string droppedLabel = def.Label;
                if (_service.DropSlot(displaySlot))
                {
                    ShowToast($"Dibuang: {droppedLabel}");
                    if (_service.Inventory.GetSlot(displaySlot) == null)
                    {
                        _selectedSlot = -1;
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
                if (isWeapon)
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
            bool hovered = !_contextOpen && enabled && _ui.Hit(x, y, w, h);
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

        private void DrawContextMenu(float screenW)
        {
            if (!_contextOpen || _contextSlot < 0)
            {
                return;
            }

            InventoryItem item = _service.Inventory.GetSlot(_contextSlot);
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                CloseContext();
                return;
            }

            bool canSplit = item.Amount > 1;
            const float menuW = 246f;
            const float pad = 12f;
            const float btnH = 32f;
            const float gap = 6f;

            float menuH = 44f + btnH + gap + (canSplit ? (20f + 56f + gap + btnH + gap) : 0f) + btnH + gap + btnH + pad;
            InventoryUiLayout.RectF rect = InventoryUiLayout.ClampPopupToScreen(_ui.Cursor.X, _ui.Cursor.Y, menuW, menuH, screenW);

            // Click outside closes context menu.
            if (_ui.LeftJustPressed && !rect.Contains(_ui.Cursor.X, _ui.Cursor.Y))
            {
                CloseContext();
                return;
            }

            _ui.DrawRect(rect.X, rect.Y, rect.W, rect.H, InventoryPalette.Surface);
            _ui.DrawOutline(rect.X, rect.Y, rect.W, rect.H, 1f, InventoryPalette.OutlineVariant);

            string fittedName = _ui.FitTextWithEllipsis(def.Label, rect.W - pad * 2f, 0.28f, Font.ChaletComprimeCologne);
            _ui.DrawText(fittedName, rect.X + pad, rect.Y + 12f, 0.28f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float rowY = rect.Y + 44f;
            float innerW = rect.W - pad * 2f;

            bool isEquipped = _service.IsSlotEquipped(_contextSlot);
            string primaryLabel = isEquipped
                ? "SIMPAN"
                : (def.Useable ? InventoryPalette.ActionLabel(def) : "PAKAI");
            if (DrawContextButton(primaryLabel, rect.X + pad, rowY, innerW, btnH, def.Useable, isAccent: true))
            {
                TriggerUseSlot(_contextSlot);
                CloseContext();
                return;
            }

            rowY += btnH + gap;

            if (canSplit)
            {
                _ui.DrawText("Pecah jumlah", rect.X + pad, rowY, 0.21f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                rowY += 20f;

                int splitAmount = Math.Max(1, (int)Math.Round(_splitFraction * (item.Amount - 1)));
                DrawPinkSlider(
                    "inv-split",
                    splitAmount.ToString(),
                    rect.X + pad,
                    rowY,
                    innerW,
                    56f,
                    ref _splitFraction);
                rowY += 56f + gap;

                splitAmount = Math.Max(1, (int)Math.Round(_splitFraction * (item.Amount - 1)));
                if (DrawContextButton($"PECAH {splitAmount}", rect.X + pad, rowY, innerW, btnH, splitAmount > 0, isAccent: false))
                {
                    if (_service.SplitSlot(_contextSlot, splitAmount))
                    {
                        ShowToast($"Dipecah: {splitAmount}x {def.Label}");
                    }
                    CloseContext();
                    return;
                }

                rowY += btnH + gap;
            }

            if (DrawContextButton("JATUHKAN", rect.X + pad, rowY, innerW, btnH, true, isDestructive: true))
            {
                if (_service.DropSlot(_contextSlot))
                {
                    ShowToast($"Dibuang: {def.Label}");
                }
                CloseContext();
                return;
            }

            rowY += btnH + gap;
            if (DrawContextButton("BATAL", rect.X + pad, rowY, innerW, btnH, true))
            {
                CloseContext();
            }
        }

        private bool DrawContextButton(string label, float x, float y, float w, float h, bool enabled, bool isAccent = false, bool isDestructive = false)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg;
            Color fg;
            if (!enabled)
            {
                bg = InventoryPalette.ActionDisabledBg;
                fg = InventoryPalette.ActionDisabledFg;
            }
            else if (isAccent)
            {
                bg = hovered ? InventoryPalette.AccentHover : InventoryPalette.Accent;
                fg = InventoryPalette.OnAccent;
            }
            else if (isDestructive)
            {
                bg = hovered ? InventoryPalette.DestructiveHover : InventoryPalette.Destructive;
                fg = InventoryPalette.OnDestructive;
            }
            else
            {
                bg = hovered ? InventoryPalette.SlotActive : InventoryPalette.Slot;
                fg = InventoryPalette.Text;
            }

            _ui.DrawRect(x, y, w, h, bg);
            if (!isAccent && !isDestructive)
            {
                _ui.DrawOutline(x, y, w, h, 1f, hovered ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);
            }

            string fitted = _ui.FitTextWithEllipsis(label, w - 12f, 0.22f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.22f, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && _ui.LeftJustPressed;
        }

        private void DrawPinkSlider(string sliderId, string valueText, float x, float y, float w, float h, ref float fraction)
        {
            bool hovered = _ui.Hit(x, y, w, h);
            bool active = string.Equals(_ui.ActiveSliderId, sliderId, StringComparison.Ordinal);

            _ui.DrawRect(x, y, w, h, (hovered || active) ? InventoryPalette.SlotHover : InventoryPalette.Slot);
            _ui.DrawOutline(x, y, w, h, 1f, active ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
            _ui.DrawText("Jumlah", x + 10f, y + 6f, 0.21f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(valueText, x + w - 10f, y + 6f, 0.22f, InventoryPalette.Accent, Alignment.Right, Font.ChaletLondon);

            float trackX = x + 10f;
            float trackW = w - 20f;
            float trackY = y + 36f;
            const float trackH = 6f;

            _ui.DrawRect(trackX, trackY, trackW, trackH, InventoryPalette.BgSolid);
            float norm = EvoVUiCanvas.ClampFloat(fraction, 0f, 1f);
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
                fraction = EvoVUiCanvas.ClampFloat((_ui.Cursor.X - trackX) / trackW, 0f, 1f);
            }
        }

        private void DrawItemIcon(ItemDef def, float x, float y, float size, Color tint)
        {
            string iconPath = InventorySlotPainter.GetIconPath(def, _catalog.CatalogPath);
            InventorySlotPainter.DrawItemIcon(_ui, def, x, y, size, tint, iconPath);
        }

        private void OpenContext(int slot)
        {
            _contextSlot = slot;
            _contextOpen = true;
            _splitFraction = 0.5f;
        }

        private void CloseContext()
        {
            _contextOpen = false;
            _contextSlot = -1;
        }
    }
}
