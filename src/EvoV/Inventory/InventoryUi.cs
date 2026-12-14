using System;
using System.Drawing;
using EvoV.Diagnostics;
using EvoV.UI;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Inventory
{
    /// <summary>
    /// Canvas-driven inventory window: 5x6 grid on the left, item detail panel on the
    /// right, and a 5-slot hotbar strip at the bottom. Rendered via shared
    /// <see cref="EvoVUiCanvas"/> primitives (Obsidian Glass + Teal theme).
    /// </summary>
    internal sealed class InventoryUi
    {
        private const float Pad = 20f;
        private const float HeaderH = 56f;
        private const float WeightBarH = 26f;
        private const float GridCols = 5f;
        private const float GridRows = 6f;
        private const float SlotSize = 74f;
        private const float SlotGap = 8f;
        private const float HotbarH = 70f;
        private const float DetailW = 240f;
        private const float CardW = 720f;
        private const float CardH = 640f;

        private readonly InventoryService _service;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly Func<bool> _isBlocked;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();

        private int _hoverSlot = -1;
        private int _dragSlot = -1;
        private int _contextSlot = -1;
        private bool _waitAcceptRelease;
        private bool _contextOpen;
        private string _contextDefName;
        private int _contextAmount;
        private float _splitFraction = 0.5f;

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
            _dragSlot = -1;
            CloseContext();
        }

        public void UpdateAndDraw()
        {
            if (_isBlocked != null && _isBlocked())
            {
                _service.Close();
                return;
            }

            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease);

            float screenW = 1080f * GameScreen.AspectRatio;
            float cardX = Math.Max(0f, (screenW - CardW) * 0.5f);
            float cardY = Math.Max(0f, (1080f - CardH) * 0.5f);

            _ui.DrawRect(0f, 0f, screenW, 1080f, EvoVUiTheme.BackdropDim);
            _ui.DrawRect(cardX, cardY, CardW, CardH, EvoVUiTheme.BgPanel);
            _ui.DrawRect(cardX, cardY, CardW, 4f, EvoVUiTheme.AccentTeal);

            DrawHeader(cardX, cardY);
            float gridX = cardX + Pad;
            float gridY = cardY + HeaderH + WeightBarH + Pad;
            DrawWeightBar(cardX, cardY + HeaderH, CardW);
            DrawGrid(gridX, gridY);
            DrawDetailPanel(cardX + CardW - Pad - DetailW, gridY, DetailW);
            DrawHotbar(cardX, cardY + CardH - HotbarH - Pad, CardW - Pad * 2f);
            DrawDragGhost();
            DrawContextMenu(cardX, cardY);

            if (_ui.Hit(cardX, cardY, CardW, CardH) && _ui.LeftJustPressed && !_contextOpen)
            {
                // Click on empty space inside the card: cancel any active drag.
                if (_dragSlot >= 0 && _hoverSlot < 0)
                {
                    _dragSlot = -1;
                }
            }
        }

        private void DrawHeader(float cardX, float cardY)
        {
            _ui.DrawRect(cardX, cardY + 4f, CardW, HeaderH - 4f, EvoVUiTheme.BgHeader);
            _ui.DrawText(
                "EVOV // INVENTORY",
                cardX + Pad,
                cardY + 18f,
                0.48f,
                EvoVUiTheme.TextPrimary,
                Alignment.Left,
                Font.ChaletComprimeCologne);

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
            Color labelColor = fraction > 0.8f ? EvoVUiTheme.AccentCancelHover : EvoVUiTheme.TextMuted;

            _ui.DrawText(
                $"Weight {totalKg:F2} / {InventoryData.MaxWeightKg:F0} kg",
                innerX,
                y + 5f,
                0.26f,
                labelColor,
                Alignment.Left,
                Font.ChaletLondon);
            _ui.DrawText(
                "Drag to move  |  Right-click for actions  |  1-5 use hotbar",
                innerX + innerW,
                y + 5f,
                0.24f,
                EvoVUiTheme.TextMuted,
                Alignment.Right,
                Font.ChaletLondon);

            float barY = y + WeightBarH - 8f;
            _ui.DrawRect(innerX, barY, innerW, 4f, EvoVUiTheme.BgInset);
            _ui.DrawRect(innerX, barY, innerW * fraction, 4f, barColor);
        }

        private void DrawGrid(float gridX, float gridY)
        {
            float gridW = GridCols * SlotSize + (GridCols - 1f) * SlotGap;
            float gridH = GridRows * SlotSize + (GridRows - 1f) * SlotGap;

            _ui.DrawRect(gridX - 6f, gridY - 6f, gridW + 12f, gridH + 12f, EvoVUiTheme.BgInset);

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
                Color bg = item != null
                    ? (hovered ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard)
                    : (hovered ? EvoVUiTheme.BgControlHover : EvoVUiTheme.BgControl);

                _ui.DrawRect(x, y, SlotSize, SlotSize, bg);
                _ui.DrawRect(x, y, SlotSize, 1.5f, EvoVUiTheme.BorderSubtle);

                if (item == null)
                {
                    continue;
                }

                if (!_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    _ui.DrawText("?", x + SlotSize * 0.5f, y + SlotSize * 0.32f, 0.42f, EvoVUiTheme.TextDisabled, Alignment.Center, Font.ChaletLondon);
                    continue;
                }

                DrawItemIcon(def, x, y, SlotSize);

                if (item.Amount > 1)
                {
                    _ui.DrawText(
                        item.Amount.ToString(),
                        x + SlotSize - 4f,
                        y + SlotSize - 20f,
                        0.26f,
                        EvoVUiTheme.TextPrimary,
                        Alignment.Right,
                        Font.ChaletLondon);
                }

                if (def.IsWeaponType && item.Ammo > 0)
                {
                    _ui.DrawText(
                        $"{item.Ammo} rd",
                        x + 4f,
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
        }

        private void DrawItemIcon(ItemDef def, float x, float y, float size)
        {
            // Fallback icon: type-colored initial, no asset dependency.
            Color typeColor = GetTypeColor(def.Type);
            _ui.DrawRect(x + 8f, y + 8f, size - 16f, size - 26f, Color.FromArgb(70, typeColor.R, typeColor.G, typeColor.B));
            string initial = string.IsNullOrEmpty(def.Label) ? "?" : def.Label.Substring(0, 1).ToUpperInvariant();
            _ui.DrawText(initial, x + size * 0.5f, y + 14f, 0.52f, typeColor, Alignment.Center, Font.ChaletComprimeCologne);
        }

        private static Color GetTypeColor(string type)
        {
            switch (type)
            {
                case ItemDef.TypeWeapon: return Color.FromArgb(255, 239, 68, 68);
                case ItemDef.TypeAmmo: return Color.FromArgb(255, 251, 191, 36);
                case ItemDef.TypeConsumable: return Color.FromArgb(255, 74, 222, 128);
                default: return EvoVUiTheme.AccentTeal;
            }
        }

        private void HandleGridInput()
        {
            if (_contextOpen)
            {
                return;
            }

            if (_ui.LeftJustPressed && _hoverSlot >= 0)
            {
                if (_dragSlot < 0 && _service.Inventory.GetSlot(_hoverSlot) != null)
                {
                    _dragSlot = _hoverSlot;
                }
                else if (_dragSlot >= 0 && _dragSlot != _hoverSlot)
                {
                    _service.MoveSlot(_dragSlot, _hoverSlot);
                    _dragSlot = -1;
                }
            }

            if (!_ui.LeftPressed && _dragSlot >= 0 && _hoverSlot < 0)
            {
                // Dropped outside the grid: phase 2 placeholder = remove from inventory + log.
                InventoryItem item = _service.Inventory.GetSlot(_dragSlot);
                if (item != null && !_ui.Hit(0f, 0f, 1f, 1f))
                {
                    // cursor off-grid; keep simple: only when outside the whole card handled in UpdateAndDraw.
                }
            }
        }

        private void DrawDetailPanel(float x, float y, float w)
        {
            float h = GridRows * SlotSize + (GridRows - 1f) * SlotGap;
            _ui.DrawRect(x, y, w, h, EvoVUiTheme.BgCard);

            InventoryItem item = _hoverSlot >= 0 ? _service.Inventory.GetSlot(_hoverSlot) : null;
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                _ui.DrawText("Hover an item", x + 12f, y + 14f, 0.3f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("to inspect it.", x + 12f, y + 40f, 0.3f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
                return;
            }

            Color typeColor = GetTypeColor(def.Type);
            _ui.DrawRect(x, y, w, 4f, typeColor);
            _ui.DrawText(def.Label, x + 12f, y + 16f, 0.34f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText($"{def.Type}  x{item.Amount}", x + 12f, y + 46f, 0.25f, typeColor, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(WrapText(def.Description, x + 12f, y + 78f, w - 24f), x + 12f, y + 78f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(
                def.WeightGrams >= 1000f
                    ? $"Weight: {def.WeightGrams / 1000f:F2} kg"
                    : $"Weight: {def.WeightGrams:F0} g",
                x + 12f,
                y + h - 118f,
                0.25f,
                EvoVUiTheme.TextPrimary,
                Alignment.Left,
                Font.ChaletLondon);

            if (def.IsWeaponType && item.Ammo > 0)
            {
                _ui.DrawText($"Ammo: {item.Ammo}", x + 12f, y + h - 92f, 0.25f, EvoVUiTheme.AccentTeal, Alignment.Left, Font.ChaletLondon);
            }

            float btnY = y + h - 56f;
            float btnW = (w - 24f - 8f) / 2f;
            if (_ui.DrawActionButton("USE", x + 12f, y + h - 56f, btnW, 38f, EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary, def.Useable))
            {
                _service.UseSlot(_hoverSlot);
            }

            if (item.Amount > 1 && _ui.DrawActionButton("SPLIT", x + 12f + btnW + 8f, btnY, btnW, 38f, EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary))
            {
                OpenContext(_hoverSlot, def);
            }

            if (_ui.DrawActionButton("DROP", x + 12f, btnY + 44f, w - 24f, 30f, EvoVUiTheme.AccentCancel, EvoVUiTheme.AccentCancelHover, EvoVUiTheme.TextPrimary))
            {
                _service.DropSlot(_hoverSlot);
            }
        }

        private void DrawHotbar(float x, float y, float w)
        {
            _ui.DrawRect(x, y, w, HotbarH, EvoVUiTheme.BgHeader);
            _ui.DrawText("HOTBAR 1-5", x + 8f, y + 6f, 0.22f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            float slotW = 52f;
            float gap = 6f;
            float slotsX = x + w - (5 * slotW + 4 * gap) - 8f;
            for (int i = 0; i < 5; i++)
            {
                float sx = slotsX + i * (slotW + gap);
                int slot = _service.GetHotbarSlot(i);
                InventoryItem item = slot >= 0 ? _service.Inventory.GetSlot(slot) : null;

                _ui.DrawRect(sx, y + 14f, slotW, HotbarH - 22f, item != null ? EvoVUiTheme.BgCard : EvoVUiTheme.BgControl);
                _ui.DrawText(
                    (i + 1).ToString(),
                    sx + 3f,
                    y + 16f,
                    0.2f,
                    EvoVUiTheme.TextMuted,
                    Alignment.Left,
                    Font.ChaletLondon);

                if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    continue;
                }

                DrawItemIcon(def, sx, y + 14f, slotW);
                _ui.DrawText(
                    def.Label,
                    sx + slotW * 0.5f,
                    y + HotbarH - 24f,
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

            _ui.DrawRect(_ui.Cursor.X - 20f, _ui.Cursor.Y - 20f, 40f, 40f, Color.FromArgb(160, EvoVUiTheme.BgCard));
            _ui.DrawText(
                def.Label,
                _ui.Cursor.X,
                _ui.Cursor.Y + 24f,
                0.24f,
                EvoVUiTheme.TextPrimary,
                Alignment.Center,
                Font.ChaletLondon);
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

        private static string WrapText(string text, float x, float y, float maxWidth)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            // Simple fixed-width wrap (~46 chars per line at 0.24 scale in 240px).
            const int charsPerLine = 26;
            if (text.Length <= charsPerLine)
            {
                return text;
            }

            return text.Substring(0, charsPerLine) + "\n" + text.Substring(charsPerLine).TrimStart();
        }
    }
}
