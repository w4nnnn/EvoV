using System;
using System.Collections.Generic;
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
    /// Canvas-driven player inventory window following the Los Santos Tactical HUD
    /// (docs/referensi-ui/lemonui_inventory_hud_pink_black.html) with the local Pink/Black
    /// palette: hotbar strip + category tabs + 5x6 item grid on the left, inspector panel on
    /// the right. Rendered via shared <see cref="EvoVUiCanvas"/> primitives.
    /// Input model: click = sticky select, drag past a threshold = move, double-click = use,
    /// right-click = context menu, Esc = close (context first).
    /// </summary>
    internal sealed class InventoryUi
    {
        private const float Pad = 24f;
        private const float Gap = 16f;
        private const float HeaderH = 40f;
        private const float HotbarH = 78f;
        private const float TabsH = 30f;
        private const float SlotSize = 66f;
        private const float SlotGap = 8f;
        private const float GridCols = 5f;
        private const float GridRows = 6f;
        private const float InspectorW = 300f;
        private const float DragThresholdPx = 6f;
        private const int DoubleClickMs = 350;

        // Windowed card geometry (1080p-scaled space). The fullscreen backdrop keeps
        // capturing out-of-card clicks for clear-selection; the card is a fixed-size
        // centered floating panel in the same spirit as the F7 Hub. Height = pad + header
        // + hotbar + tabs + 6x66 grid + pad, so grid and inspector end on the card edge.
        private const float CardW = 1180f;
        private const float CardH = 672f;
        private const float CardBorder = 1f;

        private static readonly string[] CategoryTabs = { "SEMUA", "SENJATA", "KONSUMSI", "LAIN" };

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
        private int _activeTab;

        // Press/drag gesture state (see HandleGridInput for the state machine).
        private int _pressSlot = -1;
        private PointF _pressCursor;
        private bool _pressArmed;
        private bool _leftHeldPrev;
        private int _lastClickSlot = -1;
        private int _lastClickMs;

        // Rectangles that must not clear the selection when clicked (inspector + hotbar +
        // tabs), recomputed each frame before grid input runs.
        private float _inspectorX;
        private float _inspectorY;
        private float _inspectorW;
        private float _inspectorH;
        private float _hotbarX;
        private float _hotbarY;
        private float _hotbarW;
        private float _hotbarH;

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

            // Fullscreen semi-transparent backdrop: game stays visible, and any click
            // outside the card still lands here so HandleGridInput clears the selection.
            _ui.DrawRect(0f, 0f, screenW, 1080f, InventoryPalette.Backdrop);

            // Centered floating card (windowed, not fullscreen).
            float cardW = Math.Min(CardW, screenW - 32f);
            float cardH = Math.Min(CardH, 1080f - 32f);
            float cardX = Math.Max(0f, (screenW - cardW) * 0.5f);
            float cardY = Math.Max(0f, (1080f - cardH) * 0.5f);
            _ui.DrawRect(cardX, cardY, cardW, cardH, InventoryPalette.Bg);
            _ui.DrawOutline(cardX, cardY, cardW, cardH, CardBorder, InventoryPalette.OutlineVariant);
            _ui.DrawRect(cardX, cardY, cardW, 3f, InventoryPalette.Accent);

            // Two columns: 1.35fr grid side + 0.85fr inspector, gap 24.
            float contentW = cardW - Pad * 2f - 24f;
            float leftW = contentW * 1.35f / 2.2f;
            float inspectorW = contentW * 0.85f / 2.2f;
            float leftX = cardX + Pad;
            float inspectorX = leftX + leftW + 24f;
            float topY = cardY + Pad;
            float bottomY = cardY + cardH - Pad;

            float hotbarY = topY + HeaderH + Gap;
            float tabsY = hotbarY + HotbarH + Gap;
            float gridY = tabsY + TabsH + 8f;

            DrawHeader(leftX, topY, leftW, inspectorW);
            _hotbarX = leftX;
            _hotbarY = hotbarY;
            _hotbarW = leftW;
            _hotbarH = HotbarH;
            DrawHotbar(leftX, hotbarY, leftW);
            DrawCategoryTabs(leftX, tabsY, leftW);
            DrawGrid(leftX, gridY, leftW, bottomY - gridY);

            _inspectorX = inspectorX;
            _inspectorY = topY;
            _inspectorW = inspectorW;
            _inspectorH = bottomY - topY;
            DrawInspector(_inspectorX, _inspectorY, _inspectorW, _inspectorH);

            DrawDragGhost();
            DrawContextMenu(screenW);
        }

        private void DrawHeader(float leftX, float y, float leftW, float inspectorW)
        {
            // "Kembali" button: chevron + label, hover accent.
            float backW = 110f;
            bool backHovered = _ui.Hit(leftX, y, backW, 30f);
            Color backFg = backHovered ? InventoryPalette.Accent : InventoryPalette.TextSecondary;
            _ui.DrawText("\u2039", leftX, y + 1f, 0.5f, backFg, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText("Kembali", leftX + 18f, y + 4f, 0.3f, backFg, Alignment.Left, Font.ChaletComprimeCologne);
            if (backHovered && _ui.LeftJustPressed)
            {
                _service.Close();
                return;
            }

            // Right-aligned header group: [ MUATAN + bar + weight ] gap [ cash ], laid out
            // from explicit measured widths so nothing overlaps. Each box shares widgetH
            // and sits on the same baseline inside the card's top padding.
            float widgetH = 34f;
            float rightEdge = leftX + leftW + 24f + inspectorW;
            float totalKg = _service.Inventory.TotalWeightGrams() / 1000f;
            float fraction = Math.Min(1f, totalKg / InventoryData.MaxWeightKg);
            string weightText = InventoryPalette.Weight(totalKg, InventoryData.MaxWeightKg);

            // Cash box (far right).
            string cashText = InventoryPalette.Cash(GetCash());
            float cashW = Math.Max(96f, cashText.Length * 9f + 24f);
            float cashX = rightEdge - cashW;
            _ui.DrawRect(cashX, y, cashW, widgetH, InventoryPalette.Surface);
            _ui.DrawOutline(cashX, y, cashW, widgetH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawText(cashText, cashX + cashW * 0.5f, y + 9f, 0.26f, InventoryPalette.Success, Alignment.Center, Font.ChaletLondon);

            // Muatan widget (left of the cash box, 12px gap).
            float weightW = weightText.Length * 7.4f;
            float barW = 72f;
            float widgetW = 12f + 52f + 10f + barW + 10f + weightW + 12f;
            float widgetX = cashX - 12f - widgetW;

            _ui.DrawRect(widgetX, y, widgetW, widgetH, InventoryPalette.Surface);
            _ui.DrawOutline(widgetX, y, widgetW, widgetH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawText("MUATAN", widgetX + 12f, y + 11f, 0.2f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            float barX = widgetX + 12f + 52f + 10f;
            float barY = y + 17f;
            _ui.DrawRect(barX, barY, barW, 2f, InventoryPalette.SlotActive);
            _ui.DrawRect(barX, barY, barW * fraction, 2f, fraction > 0.8f ? InventoryPalette.Warning : InventoryPalette.Accent);
            _ui.DrawText(
                weightText,
                widgetX + widgetW - 12f,
                y + 9f,
                0.22f,
                InventoryPalette.Accent,
                Alignment.Right,
                Font.ChaletLondon);
        }

        private int GetCash()
        {
            return Game.Player.Money;
        }

        private void DrawHotbar(float x, float y, float w)
        {
            _ui.DrawText("AKSES CEPAT", x, y + 2f, 0.2f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
            float stripY = y + 20f;
            float stripH = HotbarH - 20f;
            float slotW = (w - 4f * 4f) / 5f;

            _ui.DrawRect(x, stripY, w, stripH, InventoryPalette.Surface);
            _ui.DrawOutline(x, stripY, w, stripH, 1f, InventoryPalette.OutlineVariant);

            for (int i = 0; i < 5; i++)
            {
                float sx = x + i * (slotW + 4f);
                int slot = _service.GetHotbarSlot(i);
                InventoryItem item = slot >= 0 ? _service.Inventory.GetSlot(slot) : null;
                bool active = item != null;
                float sw = slotW - 4f;

                if (active)
                {
                    _ui.DrawRect(sx + 2f, stripY + 2f, sw, stripH - 4f, InventoryPalette.SlotActive);
                    _ui.DrawOutline(sx + 2f, stripY + 2f, sw, stripH - 4f, 2f, InventoryPalette.Accent);
                }

                _ui.DrawText(
                    (i + 1).ToString(),
                    sx + 8f,
                    stripY + 5f,
                    0.2f,
                    active ? InventoryPalette.OnAccent : InventoryPalette.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);

                if (active)
                {
                    _ui.DrawRect(sx + 2f, stripY + 2f, 16f, 16f, InventoryPalette.Accent);
                    _ui.DrawText((i + 1).ToString(), sx + 10f, stripY + 4f, 0.19f, InventoryPalette.OnAccent, Alignment.Left, Font.ChaletLondon);
                }

                if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    continue;
                }

                // Icon fitted inside the cell between the number badge and the label.
                float iconSize = stripH - 30f;
                DrawItemIcon(
                    def,
                    sx + (sw - iconSize) * 0.5f,
                    stripY + 4f,
                    iconSize,
                    Color.FromArgb(255, 255, 255, 255));
                _ui.DrawText(
                    def.Label,
                    sx + 2f + sw * 0.5f,
                    stripY + stripH - 24f,
                    0.19f,
                    InventoryPalette.Text,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
        }

        private void DrawCategoryTabs(float x, float y, float w)
        {
            float tabX = x;
            for (int i = 0; i < CategoryTabs.Length; i++)
            {
                bool active = i == _activeTab;
                string label = CategoryTabs[i];
                float tabW = 44f + label.Length * 9.5f;
                Color fg = active ? InventoryPalette.Accent : InventoryPalette.TextSecondary;

                if (active)
                {
                    _ui.DrawRect(tabX + 14f, y + 13f, 6f, 6f, InventoryPalette.Accent);
                }

                _ui.DrawText(label, tabX + (active ? 26f : 14f), y + 3f, 0.26f, fg, Alignment.Left, Font.ChaletLondon);

                if (_ui.Hit(tabX, y, tabW, 26f) && _ui.LeftJustPressed)
                {
                    _activeTab = i;
                }

                tabX += tabW + 24f;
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

        private void DrawGrid(float x, float y, float w, float h)
        {
            float gridW = GridCols * SlotSize + (GridCols - 1f) * SlotGap;
            float gridH = GridRows * SlotSize + (GridRows - 1f) * SlotGap;
            float gridX = x;

            _ui.DrawRect(gridX, y, gridW + 2f, gridH + 2f, InventoryPalette.Surface);
            _ui.DrawOutline(gridX, y, gridW + 2f, gridH + 2f, 1f, InventoryPalette.OutlineVariant);

            // Visible slots in current category order, mapping to grid cells.
            List<int> visible = new List<int>(InventoryData.MaxSlots);
            for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
            {
                InventoryItem it = _service.Inventory.GetSlot(slot);
                if (it != null && _catalog.TryGet(it.DefName, out ItemDef vd) && MatchesCategory(vd))
                {
                    visible.Add(slot);
                }
            }

            int hoverNew = -1;
            for (int cell = 0; cell < InventoryData.MaxSlots; cell++)
            {
                int col = cell % (int)GridCols;
                int row = cell / (int)GridCols;
                float sx = gridX + 1f + col * (SlotSize + SlotGap);
                float sy = y + 1f + row * (SlotSize + SlotGap);

                // Internal borders: right edge unless last column, bottom edge unless last row.
                if (col < (int)GridCols - 1)
                {
                    _ui.DrawRect(sx + SlotSize, sy, SlotGap, SlotSize, InventoryPalette.Surface);
                }

                if (row < (int)GridRows - 1)
                {
                    _ui.DrawRect(sx, sy + SlotSize, SlotSize, SlotGap, InventoryPalette.Surface);
                }

                bool hasItem = cell < visible.Count;
                InventoryItem item = hasItem ? _service.Inventory.GetSlot(visible[cell]) : null;
                int sourceSlot = hasItem ? visible[cell] : -1;

                bool hovered = _ui.Hit(sx, sy, SlotSize, SlotSize);
                if (hovered && item != null)
                {
                    hoverNew = sourceSlot;
                }

                bool isSelected = sourceSlot >= 0 && sourceSlot == _selectedSlot;
                bool isDragged = sourceSlot >= 0 && sourceSlot == _dragSlot;

                if (item == null)
                {
                    _ui.DrawRect(sx, sy, SlotSize, SlotSize, InventoryPalette.EmptySlot);
                    continue;
                }

                Color fill = isSelected ? InventoryPalette.SlotActive : (hovered ? InventoryPalette.SlotHover : InventoryPalette.Slot);
                _ui.DrawRect(sx, sy, SlotSize, SlotSize, fill);

                if (isSelected)
                {
                    _ui.DrawOutline(sx, sy, SlotSize, SlotSize, 2f, InventoryPalette.Accent);
                }
                else if (hovered)
                {
                    _ui.DrawOutline(sx, sy, SlotSize, SlotSize, 1f, InventoryPalette.Outline);
                }
                else
                {
                    _ui.DrawOutline(sx, sy, SlotSize, SlotSize, 1f, InventoryPalette.OutlineVariant);
                }

                if (!_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    _ui.DrawText("?", sx + SlotSize * 0.5f, sy + SlotSize * 0.3f, 0.42f, InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);
                    continue;
                }

                Color iconTint = isDragged ? Color.FromArgb(90, 255, 255, 255) : InventoryPalette.White;
                // Icon inset within the slot so it never touches the slot border.
                const float IconInset = 8f;
                DrawItemIcon(def, sx + IconInset, sy + IconInset, SlotSize - IconInset * 2f, iconTint);

                if (item.Amount > 1)
                {
                    DrawCountBadge(item.Amount, sx, sy, SlotSize);
                }

                if (def.IsWeaponType && item.Ammo > 0)
                {
                    _ui.DrawText(
                        item.Ammo.ToString(),
                        sx + 7f,
                        sy + SlotSize - 20f,
                        0.22f,
                        InventoryPalette.Accent,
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
            _ui.DrawRect(bx, by, bW, bH, InventoryPalette.Bg);
            _ui.DrawOutline(bx, by, bW, bH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawText(label, bx + bW * 0.5f, by + 2f, 0.24f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);
        }

        private void DrawItemIcon(ItemDef def, float x, float y, float size, Color tint)
        {
            // PNG icon when the def has an IconName and the texture is deployable, otherwise
            // the type-colored initial fallback. Shared with the NPC loot window.
            string iconPath = InventorySlotPainter.GetIconPath(def, _catalog.CatalogPath);
            InventorySlotPainter.DrawItemIcon(_ui, def, x, y, size, tint, iconPath);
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

            // 4. Click on empty space (outside grid, inspector, hotbar and tabs) clears selection.
            if (_ui.LeftJustPressed && _hoverSlot < 0 &&
                !_ui.Hit(_inspectorX, _inspectorY, _inspectorW, _inspectorH) &&
                !_ui.Hit(_hotbarX, _hotbarY, _hotbarW, _hotbarH))
            {
                _selectedSlot = -1;
                _dragSlot = -1;
                _pressArmed = false;
                _pressSlot = -1;
            }

            _leftHeldPrev = _ui.LeftPressed;
        }

        private void DrawInspector(float x, float y, float w, float h)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.Surface);
            _ui.DrawOutline(x, y, w, h, 1f, InventoryPalette.OutlineVariant);

            float innerX = x + 16f;
            float innerW = w - 32f;
            float curY = y + 16f;

            int displaySlot = _selectedSlot >= 0 ? _selectedSlot : _hoverSlot;
            InventoryItem item = displaySlot >= 0 ? _service.Inventory.GetSlot(displaySlot) : null;

            // ESC split button at the bottom-right; hint/notice text at the bottom-left.
            float btnH = 30f;
            float escW = 40f;
            float tutW = 70f;
            float pairW = escW + tutW;
            float pairX = x + w - pairW - 16f;
            float pairY = y + h - btnH - 16f;

            _ui.DrawText("Klik \u00B7 Drag pindah \u00B7 Dobel-klik pakai", innerX, pairY + 8f, 0.2f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            _ui.DrawRect(pairX, pairY, escW, btnH, InventoryPalette.Accent);
            _ui.DrawText("ESC", pairX + escW * 0.5f, pairY + 7f, 0.22f, InventoryPalette.OnAccent, Alignment.Center, Font.ChaletLondon);
            _ui.DrawRect(pairX + escW, pairY, tutW, btnH, InventoryPalette.Slot);
            _ui.DrawOutline(pairX, pairY, pairW, btnH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawText("TUTUP", pairX + escW + tutW * 0.5f, pairY + 6f, 0.26f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);
            if (_ui.Hit(pairX, pairY, pairW, btnH) && _ui.LeftJustPressed)
            {
                _service.Close();
                return;
            }

            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                _ui.DrawText("PILIH ITEM", innerX, curY + 6f, 0.22f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Klik slot untuk melihat detail.", innerX, curY + 34f, 0.24f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                return;
            }

            string categoryLabel = InventoryPalette.CategoryLabel(def.Type);
            _ui.DrawText(categoryLabel, innerX, curY, 0.2f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);

            // Name + qty badge.
            _ui.DrawText(def.Label, innerX, curY + 22f, 0.48f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);
            string qtyBadge = "x" + item.Amount;
            float badgeW = 34f + qtyBadge.Length * 6f;
            _ui.DrawRect(x + w - badgeW - 16f, curY + 18f, badgeW, 24f, InventoryPalette.Bg);
            _ui.DrawOutline(x + w - badgeW - 16f, curY + 18f, badgeW, 24f, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawText(qtyBadge, x + w - badgeW - 16f + badgeW * 0.5f, curY + 21f, 0.22f, InventoryPalette.Accent, Alignment.Center, Font.ChaletLondon);

            // Preview 176px box.
            float previewY = curY + 62f;
            _ui.DrawRect(innerX, previewY, innerW, 176f, InventoryPalette.Bg);
            _ui.DrawOutline(innerX, previewY, innerW, 176f, 1f, InventoryPalette.OutlineVariant);
            DrawItemIcon(def, innerX + (innerW - 128f) * 0.5f, previewY + 24f, 128f, InventoryPalette.White);

            // Description.
            float descY = previewY + 176f + 12f;
            string desc = WrapText(def.Description, innerW, 34);
            _ui.DrawText(desc, innerX, descY, 0.26f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            // Stats: 3 columns with border-y.
            float statsY = descY + 78f;
            _ui.DrawRect(innerX, statsY, innerW, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawRect(innerX, statsY + 56f, innerW, 1f, InventoryPalette.OutlineVariant);
            float colW = innerW / 3f;
            string[] statLabels = { "STOK", "BERAT", "EFEK" };
            string[] statValues =
            {
                "x" + item.Amount,
                def.WeightGrams >= 1000f ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0} kg", def.WeightGrams / 1000f) : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0} g", def.WeightGrams),
                InventoryPalette.Effect(def)
            };
            for (int i = 0; i < 3; i++)
            {
                float cx = innerX + i * colW + 6f;
                _ui.DrawText(statLabels[i], cx, statsY + 8f, 0.18f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(statValues[i], cx, statsY + 28f, 0.24f, i == 2 ? InventoryPalette.Success : InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
            }

            // Buttons: PAKAI (accent) + JATUHKAN (destructive).
            float btnY = statsY + 74f;
            float btnW = (innerW - 8f) / 2f;
            if (_ui.DrawActionButton("PAKAI", innerX, btnY, btnW, 36f, InventoryPalette.Accent, InventoryPalette.Accent, InventoryPalette.OnAccent, def.Useable))
            {
                _service.UseSlot(displaySlot);
            }

            if (_ui.DrawActionButton("JATUHKAN", innerX + btnW + 8f, btnY, btnW, 36f, InventoryPalette.Destructive, InventoryPalette.Destructive, InventoryPalette.OnDestructive))
            {
                _service.DropSlot(displaySlot);
                _selectedSlot = -1;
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

            float gx = _ui.Cursor.X - 28f;
            float gy = _ui.Cursor.Y - 28f;
            _ui.DrawRect(gx, gy, 56f, 56f, Color.FromArgb(175, InventoryPalette.Surface.R, InventoryPalette.Surface.G, InventoryPalette.Surface.B));
            _ui.DrawOutline(gx, gy, 56f, 56f, 1.5f, InventoryPalette.Accent);
            DrawItemIcon(def, gx + 4f, gy + 4f, 48f, Color.FromArgb(200, 255, 255, 255));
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

            float menuW = 240f;
            float menuH = 264f;
            float mx = _ui.Cursor.X + 12f;
            float my = _ui.Cursor.Y + 12f;
            if (mx + menuW > screenW)
            {
                mx = screenW - menuW - 8f;
            }

            if (my + menuH > 1080f)
            {
                my = 1080f - menuH - 8f;
            }

            _ui.DrawRect(mx, my, menuW, menuH, InventoryPalette.Surface);
            _ui.DrawOutline(mx, my, menuW, menuH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawRect(mx, my, menuW, 3f, InventoryPalette.Accent);
            _ui.DrawText(def.Label, mx + 12f, my + 14f, 0.3f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float rowY = my + 48f;
            if (_ui.DrawCompactButton("PAKAI", mx + 12f, rowY, menuW - 24f, 32f, def.Useable))
            {
                _service.UseSlot(_contextSlot);
                CloseContext();
                return;
            }

            rowY += 38f;

            // Split slider (only for multi-stacks).
            if (item.Amount > 1)
            {
                _ui.DrawText("Pecah jumlah", mx + 12f, rowY, 0.24f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                rowY += 18f;
                float fraction = _splitFraction;
                if (_ui.DrawSliderRow(
                    "inv-split",
                    "Jumlah",
                    fraction,
                    0f,
                    1f,
                    false,
                    100,
                    $"{Math.Max(1, (int)Math.Round(fraction * (item.Amount - 1)))}",
                    mx + 12f,
                    rowY,
                    menuW - 24f,
                    out float newFraction))
                {
                    _splitFraction = newFraction;
                }

                rowY += 66f;
                int splitAmount = Math.Max(1, (int)Math.Round(_splitFraction * (item.Amount - 1)));
                if (_ui.DrawCompactButton($"PECAH {splitAmount}", mx + 12f, rowY, menuW - 24f, 32f, splitAmount > 0))
                {
                    _service.SplitSlot(_contextSlot, splitAmount);
                    CloseContext();
                    return;
                }

                rowY += 38f;
            }

            if (_ui.DrawCompactButton("JATUHKAN", mx + 12f, rowY, menuW - 24f, 32f, true))
            {
                _service.DropSlot(_contextSlot);
                CloseContext();
                return;
            }

            rowY += 38f;
            if (_ui.DrawCompactButton("BATAL", mx + 12f, rowY, menuW - 24f, 32f, true))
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

        private static string WrapText(string text, float maxWidth, int charsPerLine)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            if (text.Length <= charsPerLine)
            {
                return text;
            }

            return text.Substring(0, charsPerLine) + "\n" + text.Substring(charsPerLine).TrimStart();
        }
    }
}
