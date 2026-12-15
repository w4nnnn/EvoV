using System;
using System.Drawing;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.UI;
using LemonUI.Tools;
using GTA;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Inventory
{
    /// <summary>
    /// Canvas-driven inventory window: 5x6 grid on the left, item detail panel on the
    /// right, and a 5-slot hotbar strip at the bottom. Rendered via shared
    /// <see cref="EvoVUiCanvas"/> primitives (Obsidian Glass + Teal theme).
    /// Input model: click = sticky select, drag past a threshold = move, double-click = use,
    /// right-click = context menu, Esc = close.
    /// </summary>
    internal sealed class InventoryUi
    {
        private const float Pad = 20f;
        private const float HeaderH = 56f;
        private const float WeightBarH = 26f;
        private const float GridCols = 5f;
        private const float GridRows = 6f;
        private const float SlotSize = 66f;
        private const float SlotGap = 10f;
        private const float HotbarH = 66f;
        private const float DetailW = 256f;
        private const float CardW = 760f;
        private const float CardH = 648f;
        private const float DragThresholdPx = 6f;
        private const int DoubleClickMs = 350;

        private readonly InventoryService _service;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly Func<bool> _isBlocked;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();

        private int _hoverSlot = -1;
        private int _selectedSlot = -1;
        private int _dragSlot = -1;
        private int _contextSlot = -1;
        private bool _waitAcceptRelease;
        private bool _contextOpen;
        private string _contextDefName;
        private int _contextAmount;
        private float _splitFraction = 0.5f;

        // Press/drag gesture state (see HandleGridInput for the state machine).
        private int _pressSlot = -1;
        private PointF _pressCursor;
        private bool _pressArmed;
        private bool _leftHeldPrev;
        private int _lastClickSlot = -1;
        private int _lastClickMs;

        // Rectangles that must not clear the selection when clicked (detail panel + hotbar),
        // recomputed each frame before grid input runs.
        private float _detailX;
        private float _detailY;
        private float _detailW;
        private float _detailH;
        private float _hotbarX;
        private float _hotbarY;
        private float _hotbarW;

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
            _selectedSlot = -1;
            _dragSlot = -1;
            _pressSlot = -1;
            _pressArmed = false;
            _leftHeldPrev = false;
            _lastClickSlot = -1;
            _lastClickMs = 0;
            CloseContext();
        }

        public void UpdateAndDraw()
        {
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease);

            // Esc closes: context menu first, then the window. Must run after BeginFrame so
            // the disabled-control state for this frame is already applied.
            // FrontendPauseAlternate (native 199, INPUT_FRONTEND_PAUSE_ALTERNATE) is Esc;
            // FrontendPause (200) is the P key.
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

            float screenW = 1080f * GameScreen.AspectRatio;
            float cardX = Math.Max(0f, (screenW - CardW) * 0.5f);
            float cardY = Math.Max(0f, (1080f - CardH) * 0.5f);

            _ui.DrawRect(0f, 0f, screenW, 1080f, EvoVUiTheme.BackdropDim);
            _ui.DrawRect(cardX, cardY, CardW, CardH, EvoVUiTheme.BgPanel);
            _ui.DrawRect(cardX, cardY, CardW, 3f, EvoVUiTheme.AccentTeal);

            DrawHeader(cardX, cardY);
            float gridX = cardX + Pad;
            float gridY = cardY + HeaderH + WeightBarH + Pad + 8f;
            DrawWeightBar(cardX, cardY + HeaderH, CardW);
            _detailX = cardX + CardW - Pad - DetailW;
            _detailY = gridY;
            _detailW = DetailW;
            _detailH = GridRows * SlotSize + (GridRows - 1f) * SlotGap;
            _hotbarX = cardX;
            _hotbarY = cardY + CardH - HotbarH - Pad;
            _hotbarW = CardW - Pad * 2f;

            DrawGrid(gridX, gridY);
            DrawDetailPanel(_detailX, _detailY, _detailW, _detailH);
            DrawHotbar(_hotbarX, _hotbarY, _hotbarW);
            DrawDragGhost();
            DrawContextMenu(cardX, cardY);
        }

        private void DrawHeader(float cardX, float cardY)
        {
            _ui.DrawRect(cardX, cardY + 3f, CardW, HeaderH - 3f, EvoVUiTheme.BgHeader);
            _ui.DrawRect(cardX + Pad, cardY + HeaderH - 1f, CardW - Pad * 2f, 1f, EvoVUiTheme.BorderSubtle);
            _ui.DrawText(
                "INVENTORY",
                cardX + Pad,
                cardY + 22f,
                0.5f,
                EvoVUiTheme.TextPrimary,
                Alignment.Left,
                Font.ChaletComprimeCologne);

            float totalKg = _service.Inventory.TotalWeightGrams() / 1000f;
            _ui.DrawText(
                $"{totalKg:F2} / {InventoryData.MaxWeightKg:F0} kg",
                cardX + CardW - Pad - 104f,
                cardY + 26f,
                0.26f,
                totalKg > InventoryData.MaxWeightKg * 0.8f ? EvoVUiTheme.AccentCancelHover : EvoVUiTheme.TextMuted,
                Alignment.Right,
                Font.ChaletLondon);

            float closeW = 88f;
            float closeH = 30f;
            float closeX = cardX + CardW - Pad - closeW;
            if (_ui.DrawCompactButton("Close", closeX, cardY + 14f, closeW, closeH, true))
            {
                _service.Close();
            }
        }

        private void DrawWeightBar(float x, float y, float w)
        {
            float innerX = x + Pad;
            float innerW = w - Pad * 2f;
            float totalKg = _service.Inventory.TotalWeightGrams() / 1000f;
            float fraction = Math.Min(1f, totalKg / InventoryData.MaxWeightKg);
            Color barColor = fraction > 0.8f ? EvoVUiTheme.AccentCancel : EvoVUiTheme.AccentTeal;

            float barY = y + 14f;
            _ui.DrawRect(innerX, barY, innerW, 4f, EvoVUiTheme.BgInset);
            _ui.DrawRect(innerX, barY, innerW * fraction, 4f, barColor);

            _ui.DrawText(
                "Click to select  \u00B7  Drag to move  \u00B7  Double-click to use  \u00B7  Right-click for actions",
                innerX,
                y + WeightBarH - 4f,
                0.235f,
                EvoVUiTheme.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);
        }

        private void DrawGrid(float gridX, float gridY)
        {
            float gridW = GridCols * SlotSize + (GridCols - 1f) * SlotGap;
            float gridH = GridRows * SlotSize + (GridRows - 1f) * SlotGap;

            _ui.DrawRect(gridX - 8f, gridY - 8f, gridW + 16f, gridH + 16f, EvoVUiTheme.BgInset);

            int hoverNew = -1;
            for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
            {
                int col = slot % (int)GridCols;
                int row = slot / (int)GridCols;
                float x = gridX + col * (SlotSize + SlotGap);
                float y = gridY + row * (SlotSize + SlotGap);

                bool hovered = _ui.Hit(x, y, SlotSize, SlotSize);
                if (hovered)
                {
                    hoverNew = slot;
                }

                InventoryItem item = _service.Inventory.GetSlot(slot);
                bool isSelected = slot == _selectedSlot;
                bool isDragged = slot == _dragSlot;

                Color fill = item != null
                    ? (isSelected ? EvoVUiTheme.BgCardHover : (hovered ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard))
                    : (hovered ? EvoVUiTheme.BgControlHover : EvoVUiTheme.BgInset);

                _ui.DrawRect(x, y, SlotSize, SlotSize, fill);

                if (isSelected)
                {
                    _ui.DrawOutline(x, y, SlotSize, SlotSize, 2.5f, EvoVUiTheme.AccentTeal);
                }
                else if (hovered && item != null)
                {
                    _ui.DrawOutline(x, y, SlotSize, SlotSize, 1f, EvoVUiTheme.AccentTeal);
                }
                else
                {
                    _ui.DrawOutline(x, y, SlotSize, SlotSize, 1f, EvoVUiTheme.BorderSubtle);
                }

                if (item == null)
                {
                    continue;
                }

                Color iconTint = isDragged ? Color.FromArgb(90, 255, 255, 255) : Color.FromArgb(255, 255, 255, 255);
                if (!_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    _ui.DrawText("?", x + SlotSize * 0.5f, y + SlotSize * 0.3f, 0.42f, EvoVUiTheme.TextDisabled, Alignment.Center, Font.ChaletLondon);
                    continue;
                }

                DrawItemIcon(def, x, y, SlotSize, iconTint);

                if (item.Amount > 1)
                {
                    DrawCountBadge(item.Amount, x, y, SlotSize);
                }

                if (def.IsWeaponType && item.Ammo > 0)
                {
                    _ui.DrawText(
                        $"{item.Ammo}",
                        x + 7f,
                        y + SlotSize - 20f,
                        0.22f,
                        EvoVUiTheme.AccentTeal,
                        Alignment.Left,
                        Font.ChaletLondon);
                }
            }

            if (hoverNew != _hoverSlot)
            {
                _hoverSlot = hoverNew;
            }

            HandleGridInput();

            if (_selectedSlot >= 0 && _service.Inventory.GetSlot(_selectedSlot) == null)
            {
                _selectedSlot = -1;
            }

            // Right-click opens the context menu on the hovered (or selected) slot.
            if (!_contextOpen &&
                EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.CursorCancel))
            {
                int target = _hoverSlot >= 0 ? _hoverSlot : _selectedSlot;
                if (target >= 0 && _service.Inventory.GetSlot(target) != null &&
                    _catalog.TryGet(_service.Inventory.GetSlot(target).DefName, out ItemDef ctxDef))
                {
                    _selectedSlot = target;
                    OpenContext(target, ctxDef);
                }
            }
        }

        private void DrawCountBadge(int amount, float x, float y, float size)
        {
            string label = amount > 99 ? "99+" : amount.ToString();
            float bW = Math.Max(22f, label.Length * 8.5f + 10f);
            float bH = 20f;
            float bx = x + size - bW - 4f;
            float by = y + size - bH - 4f;
            _ui.DrawRect(bx, by, bW, bH, Color.FromArgb(220, 7, 10, 15));
            _ui.DrawText(label, bx + bW * 0.5f, by + 2f, 0.24f, EvoVUiTheme.TextPrimary, Alignment.Center, Font.ChaletLondon);
        }

        private void DrawItemIcon(ItemDef def, float x, float y, float size, Color tint)
        {
            // Fallback icon: type-colored initial, no asset dependency. Shared with the NPC
            // loot window via InventorySlotPainter.
            InventorySlotPainter.DrawItemIcon(_ui, def, x, y, size, tint);
        }

        private static Color GetTypeColor(string type)
        {
            return InventorySlotPainter.GetTypeColor(type);
        }

        private void HandleGridInput()
        {
            if (_contextOpen)
            {
                _leftHeldPrev = _ui.LeftPressed;
                return;
            }

            int nowMs = Game.GameTime;
            PointF cursor = _ui.Cursor;

            // 1. Press on a slot: sticky select + arm potential drag + double-click detection.
            if (_ui.LeftJustPressed && _hoverSlot >= 0 && _service.Inventory.GetSlot(_hoverSlot) != null)
            {
                _selectedSlot = _hoverSlot;
                _pressSlot = _hoverSlot;
                _pressCursor = cursor;
                _pressArmed = true;

                bool isDoubleClick = _hoverSlot == _lastClickSlot && (nowMs - _lastClickMs) < DoubleClickMs;
                if (isDoubleClick)
                {
                    _service.UseSlot(_hoverSlot);
                    _lastClickSlot = -1;
                    _lastClickMs = 0;
                }
                else
                {
                    _lastClickSlot = _hoverSlot;
                    _lastClickMs = nowMs;
                }
            }

            // 2. Drag past the threshold promotes the armed press into an actual drag.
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

            // 3. Release: commit a drag move, then reset the gesture.
            if (!_ui.LeftPressed && _leftHeldPrev)
            {
                if (_dragSlot >= 0)
                {
                    if (_hoverSlot >= 0 && _hoverSlot != _dragSlot)
                    {
                        _service.MoveSlot(_dragSlot, _hoverSlot);
                    }

                    _dragSlot = -1;
                }

                _pressArmed = false;
                _pressSlot = -1;
            }

            // 4. Click on empty space (outside grid, detail panel and hotbar) clears selection.
            if (_ui.LeftJustPressed && _hoverSlot < 0 &&
                !_ui.Hit(_detailX, _detailY, _detailW, _detailH) &&
                !_ui.Hit(_hotbarX, _hotbarY, _hotbarW, HotbarH))
            {
                _selectedSlot = -1;
                _dragSlot = -1;
                _pressArmed = false;
                _pressSlot = -1;
            }

            _leftHeldPrev = _ui.LeftPressed;
        }

        private void DrawDetailPanel(float x, float y, float w, float h)
        {
            _ui.DrawRect(x, y, w, h, EvoVUiTheme.BgCard);

            int displaySlot = _selectedSlot >= 0 ? _selectedSlot : _hoverSlot;
            InventoryItem item = displaySlot >= 0 ? _service.Inventory.GetSlot(displaySlot) : null;
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                _ui.DrawText("Select an item", x + Pad, y + 20f, 0.32f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Click a slot to inspect it.", x + Pad, y + 48f, 0.24f, EvoVUiTheme.TextDisabled, Alignment.Left, Font.ChaletLondon);
                return;
            }

            Color typeColor = GetTypeColor(def.Type);
            float innerX = x + Pad;
            float innerW = w - Pad * 2f;

            // Header: icon + name.
            _ui.DrawRect(x, y, w, 3f, typeColor);
            DrawItemIcon(def, innerX, y + 16f, 48f, Color.FromArgb(255, 255, 255, 255));
            _ui.DrawText(def.Label, innerX + 60f, y + 22f, 0.34f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);

            // Type pill + weight on the same line.
            float pillY = y + 52f;
            _ui.DrawPill(def.Type.ToUpperInvariant(), innerX + 60f, pillY, 22f,
                Color.FromArgb(60, typeColor), typeColor);

            string weightText = def.WeightGrams >= 1000f
                ? $"{def.WeightGrams / 1000f:F2} kg"
                : $"{def.WeightGrams:F0} g";
            _ui.DrawText(weightText, x + w - Pad, pillY + 2f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Right, Font.ChaletLondon);

            // Description section.
            float descY = y + 92f;
            _ui.DrawText("DESCRIPTION", innerX, descY, 0.2f, EvoVUiTheme.TextDisabled, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(WrapText(def.Description, innerW), innerX, descY + 18f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            // Stats section.
            float statsY = descY + 96f;
            _ui.DrawText("STACK", innerX, statsY, 0.2f, EvoVUiTheme.TextDisabled, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText($"x{item.Amount}", x + w - Pad, statsY, 0.24f, EvoVUiTheme.TextPrimary, Alignment.Right, Font.ChaletLondon);

            if (def.IsWeaponType && item.Ammo > 0)
            {
                _ui.DrawText("AMMO", innerX, statsY + 22f, 0.2f, EvoVUiTheme.TextDisabled, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(item.Ammo.ToString(), x + w - Pad, statsY + 22f, 0.24f, EvoVUiTheme.AccentTeal, Alignment.Right, Font.ChaletLondon);
            }

            // Actions anchored to the bottom, one row each (full width).
            float actionsLabelY = y + h - 152f;
            _ui.DrawText("ACTIONS", innerX, actionsLabelY, 0.2f, EvoVUiTheme.TextDisabled, Alignment.Left, Font.ChaletLondon);

            float rowH = 34f;
            float rowGap = 8f;
            float rowY = actionsLabelY + 22f;

            if (_ui.DrawActionButton("USE", innerX, rowY, innerW, rowH,
                EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary, def.Useable))
            {
                _service.UseSlot(displaySlot);
            }

            rowY += rowH + rowGap;
            if (item.Amount > 1 &&
                _ui.DrawActionButton("SPLIT", innerX, rowY, innerW, rowH,
                    EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary))
            {
                OpenContext(displaySlot, def);
            }

            rowY += rowH + rowGap;
            if (_ui.DrawActionButton("DROP", innerX, rowY, innerW, rowH,
                EvoVUiTheme.AccentCancel, EvoVUiTheme.AccentCancelHover, EvoVUiTheme.TextPrimary))
            {
                _service.DropSlot(displaySlot);
                _selectedSlot = -1;
            }
        }

        private void DrawHotbar(float x, float y, float w)
        {
            _ui.DrawRect(x, y, w, HotbarH, EvoVUiTheme.BgHeader);
            _ui.DrawText("HOTBAR", x + 12f, y + 10f, 0.22f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText("1-5", x + 12f, y + 34f, 0.22f, EvoVUiTheme.TextDisabled, Alignment.Left, Font.ChaletLondon);

            float slotW = 52f;
            float gap = 8f;
            float slotsX = x + w - (5 * slotW + 4 * gap) - 12f;
            for (int i = 0; i < 5; i++)
            {
                float sx = slotsX + i * (slotW + gap);
                int slot = _service.GetHotbarSlot(i);
                InventoryItem item = slot >= 0 ? _service.Inventory.GetSlot(slot) : null;

                _ui.DrawRect(sx, y + 12f, slotW, HotbarH - 24f, item != null ? EvoVUiTheme.BgCard : EvoVUiTheme.BgInset);
                _ui.DrawOutline(sx, y + 12f, slotW, HotbarH - 24f, 1f, EvoVUiTheme.BorderSubtle);
                _ui.DrawText(
                    (i + 1).ToString(),
                    sx + 6f,
                    y + 15f,
                    0.2f,
                    EvoVUiTheme.TextMuted,
                    Alignment.Left,
                    Font.ChaletLondon);

                if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    continue;
                }

                DrawItemIcon(def, sx, y + 12f, slotW, Color.FromArgb(255, 255, 255, 255));
                _ui.DrawText(
                    def.Label,
                    sx + slotW * 0.5f,
                    y + HotbarH - 26f,
                    0.19f,
                    EvoVUiTheme.TextPrimary,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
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

            _ui.DrawRect(_ui.Cursor.X - 22f, _ui.Cursor.Y - 22f, 44f, 44f, Color.FromArgb(175, EvoVUiTheme.BgCard));
            _ui.DrawOutline(_ui.Cursor.X - 22f, _ui.Cursor.Y - 22f, 44f, 44f, 1.5f, EvoVUiTheme.AccentTeal);
            _ui.DrawText(def.Label, _ui.Cursor.X, _ui.Cursor.Y + 26f, 0.24f, EvoVUiTheme.TextPrimary, Alignment.Center, Font.ChaletLondon);
        }

        private void DrawContextMenu(float cardX, float cardY)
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

            float menuW = 220f;
            float menuH = 250f;
            float mx = _ui.Cursor.X + 12f;
            float my = _ui.Cursor.Y + 12f;
            float screenW = 1080f * GameScreen.AspectRatio;
            if (mx + menuW > screenW)
            {
                mx = screenW - menuW - 8f;
            }

            if (my + menuH > 1080f)
            {
                my = 1080f - menuH - 8f;
            }

            _ui.DrawRect(mx, my, menuW, menuH, EvoVUiTheme.BgPanel);
            _ui.DrawRect(mx, my, menuW, 3f, EvoVUiTheme.AccentTeal);
            _ui.DrawText(def.Label, mx + 10f, my + 12f, 0.3f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);

            float rowY = my + 46f;
            if (_ui.DrawCompactButton("USE", mx + 10f, rowY, menuW - 20f, 32f, def.Useable))
            {
                _service.UseSlot(_contextSlot);
                CloseContext();
                return;
            }

            rowY += 38f;

            // Split slider (only for multi-stacks).
            if (item.Amount > 1)
            {
                _ui.DrawText("Split amount", mx + 10f, rowY, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
                rowY += 18f;
                float fraction = _splitFraction;
                if (_ui.DrawSliderRow(
                    "inv-split",
                    "Amount",
                    fraction,
                    0f,
                    1f,
                    false,
                    100,
                    $"{Math.Max(1, (int)Math.Round(fraction * (item.Amount - 1)))}",
                    mx + 10f,
                    rowY,
                    menuW - 20f,
                    out float newFraction))
                {
                    _splitFraction = newFraction;
                }

                rowY += 66f;
                int splitAmount = Math.Max(1, (int)Math.Round(_splitFraction * (item.Amount - 1)));
                if (_ui.DrawCompactButton($"SPLIT {splitAmount}", mx + 10f, rowY, menuW - 20f, 32f, splitAmount > 0))
                {
                    _service.SplitSlot(_contextSlot, splitAmount);
                    CloseContext();
                    return;
                }

                rowY += 38f;
            }

            if (_ui.DrawCompactButton("DROP", mx + 10f, rowY, menuW - 20f, 32f, true))
            {
                _service.DropSlot(_contextSlot);
                CloseContext();
                return;
            }

            rowY += 38f;
            if (_ui.DrawCompactButton("Cancel", mx + 10f, rowY, menuW - 20f, 32f, true))
            {
                CloseContext();
            }
        }

        private void OpenContext(int slot, ItemDef def)
        {
            _contextSlot = slot;
            _contextOpen = true;
            _contextDefName = def?.Name;
            _contextAmount = 0;
            _splitFraction = 0.5f;
        }

        private void CloseContext()
        {
            _contextOpen = false;
            _contextSlot = -1;
            _contextDefName = null;
        }

        private string WrapText(string text, float maxWidth)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            // Simple fixed-width wrap: ~30 chars per line at 0.24 scale in a 256px panel.
            const int charsPerLine = 30;
            if (text.Length <= charsPerLine)
            {
                return text;
            }

            return text.Substring(0, charsPerLine) + "\n" + text.Substring(charsPerLine).TrimStart();
        }
    }
}
