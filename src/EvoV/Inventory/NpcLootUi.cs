using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.UI;
using LemonUI.Elements;
using LemonUI.Tools;
using GTA;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Inventory
{
    /// <summary>
    /// Split-screen loot window: player inventory (read-only 5x6 grid) on the left, the
    /// surrendered NPC's ephemeral loot (2x3 grid) on the right. Rendered with the shared
    /// <see cref="EvoVUiCanvas"/> primitives, matching the player inventory look.
    /// Click-to-transfer model is unchanged; Esc closes the window.
    /// </summary>
    internal sealed class NpcLootUi
    {
        private const float Pad = 20f;
        private const float HeaderH = 56f;
        private const float PlayerGridCols = 5f;
        private const float PlayerGridRows = 6f;
        private const float LootGridCols = 2f;
        private const float LootGridRows = 3f;
        private const float SlotSize = 66f;
        private const float SlotGap = 10f;
        private const float CardW = 760f;
        private const float CardH = 648f;

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();

        private readonly Func<IReadOnlyList<InventoryItem>> _getLoot;
        private readonly Func<bool> _isBlocked;
        private readonly Action<int> _onTransfer;
        private readonly Action _onTakeAll;
        private readonly Action _onClose;

        private bool _waitAcceptRelease;
        private int _hoverLootIndex = -1;
        private string _title = string.Empty;
        private string _notice = string.Empty;
        private long _noticeUntilMs;
        private long _lastNowMs;

        public NpcLootUi(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<IReadOnlyList<InventoryItem>> getLoot,
            Func<bool> isBlocked,
            Action<int> onTransfer,
            Action onTakeAll,
            Action onClose,
            EvoVLogger logger = null)
        {
            _inventory = inventory;
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _getLoot = getLoot ?? throw new ArgumentNullException(nameof(getLoot));
            _isBlocked = isBlocked;
            _onTransfer = onTransfer;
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
        }

        public void ResetInputState()
        {
            _ui.ResetInputState();
            _hoverLootIndex = -1;
            _waitAcceptRelease = true;
        }

        public void UpdateAndDraw(long nowMs)
        {
            // BeginFrame first: it disables gameplay controls (including Attack/Aim) for this
            // frame even on the frame the window force-closes, so a held click cannot fire.
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease);

            // Esc (FrontendPauseAlternate, native 199) closes the window. FrontendPause
            // (200) is the P key, not Esc.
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

            float screenW = 1080f * Math.Max(1.0f, GameScreen.AspectRatio);
            _lastNowMs = nowMs;
            float cardX = Math.Max(0f, (screenW - CardW) * 0.5f);
            float cardY = Math.Max(0f, (1080f - CardH) * 0.5f);

            _ui.DrawRect(0f, 0f, screenW, 1080f, EvoVUiTheme.BackdropDim);
            _ui.DrawRect(cardX, cardY, CardW, CardH, EvoVUiTheme.BgPanel);
            _ui.DrawRect(cardX, cardY, CardW, 3f, EvoVUiTheme.AccentTeal);

            DrawHeader(cardX, cardY);

            float gridY = cardY + HeaderH + Pad + 14f;
            float playerGridW = PlayerGridCols * SlotSize + (PlayerGridCols - 1f) * SlotGap;
            float lootX = cardX + Pad + playerGridW + 44f;

            DrawPlayerGrid(cardX + Pad, gridY);
            DrawLootPanel(lootX, gridY);
            DrawNotice(cardX, cardY + CardH - 36f);
        }

        private void DrawHeader(float cardX, float cardY)
        {
            _ui.DrawRect(cardX, cardY + 3f, CardW, HeaderH - 3f, EvoVUiTheme.BgHeader);
            _ui.DrawRect(cardX + Pad, cardY + HeaderH - 1f, CardW - Pad * 2f, 1f, EvoVUiTheme.BorderSubtle);
            _ui.DrawText(
                string.IsNullOrEmpty(_title) ? "SEARCHING" : _title,
                cardX + Pad,
                cardY + 22f,
                0.48f,
                EvoVUiTheme.TextPrimary,
                Alignment.Left,
                Font.ChaletComprimeCologne);

            float closeW = 88f;
            float closeH = 30f;
            float closeX = cardX + CardW - Pad - closeW;
            if (_ui.DrawCompactButton("Close", closeX, cardY + 14f, closeW, closeH, true))
            {
                _onClose?.Invoke();
            }
        }

        private void DrawPlayerGrid(float gridX, float gridY)
        {
            _ui.DrawText("YOUR BAG", gridX, gridY - 18f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            float gridW = PlayerGridCols * SlotSize + (PlayerGridCols - 1f) * SlotGap;
            float gridH = PlayerGridRows * SlotSize + (PlayerGridRows - 1f) * SlotGap;
            _ui.DrawRect(gridX - 8f, gridY - 8f, gridW + 16f, gridH + 16f, EvoVUiTheme.BgInset);

            InventoryData inv = _inventory?.Inventory;
            for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
            {
                int col = slot % (int)PlayerGridCols;
                int row = slot / (int)PlayerGridCols;
                float x = gridX + col * (SlotSize + SlotGap);
                float y = gridY + row * (SlotSize + SlotGap);

                InventoryItem item = inv?.GetSlot(slot);
                _ui.DrawRect(x, y, SlotSize, SlotSize, item != null ? EvoVUiTheme.BgCard : EvoVUiTheme.BgInset);
                _ui.DrawOutline(x, y, SlotSize, SlotSize, 1f, EvoVUiTheme.BorderSubtle);

                if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    continue;
                }

                InventorySlotPainter.DrawItemIcon(_ui, def, x, y, SlotSize);
                if (item.Amount > 1)
                {
                    DrawCountBadge(item.Amount, x, y, SlotSize);
                }
            }
        }

        private void DrawLootPanel(float gridX, float gridY)
        {
            IReadOnlyList<InventoryItem> loot = _getLoot();
            int lootCount = loot?.Count ?? 0;

            _ui.DrawText($"LOOT ({lootCount})", gridX, gridY - 18f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            float gridW = LootGridCols * SlotSize + (LootGridCols - 1f) * SlotGap;
            float gridH = LootGridRows * SlotSize + (LootGridRows - 1f) * SlotGap;
            _ui.DrawRect(gridX - 8f, gridY - 8f, gridW + 16f, gridH + 16f, EvoVUiTheme.BgInset);

            int slots = (int)(LootGridCols * LootGridRows);
            int hoverNew = -1;
            for (int i = 0; i < slots; i++)
            {
                int col = i % (int)LootGridCols;
                int row = i / (int)LootGridCols;
                float x = gridX + col * (SlotSize + SlotGap);
                float y = gridY + row * (SlotSize + SlotGap);

                bool hovered = _ui.Hit(x, y, SlotSize, SlotSize);
                InventoryItem item = i < lootCount ? loot[i] : null;
                if (hovered && item != null)
                {
                    hoverNew = i;
                }

                Color fill = item != null
                    ? (hovered ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard)
                    : (hovered ? EvoVUiTheme.BgControlHover : EvoVUiTheme.BgInset);
                _ui.DrawRect(x, y, SlotSize, SlotSize, fill);

                if (hovered && item != null)
                {
                    _ui.DrawOutline(x, y, SlotSize, SlotSize, 1f, EvoVUiTheme.AccentTeal);
                }
                else
                {
                    _ui.DrawOutline(x, y, SlotSize, SlotSize, 1f, EvoVUiTheme.BorderSubtle);
                }

                if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    continue;
                }

                InventorySlotPainter.DrawItemIcon(_ui, def, x, y, SlotSize);
                if (item.Amount > 1)
                {
                    DrawCountBadge(item.Amount, x, y, SlotSize);
                }
            }

            _hoverLootIndex = hoverNew;

            if (_hoverLootIndex >= 0 && _ui.LeftJustPressed && lootCount > 0)
            {
                _onTransfer?.Invoke(_hoverLootIndex);
            }

            float btnY = gridY + gridH + 20f;
            float btnW = gridW;
            bool canTakeAll = lootCount > 0;
            if (_ui.DrawActionButton("TAKE ALL", gridX, btnY, btnW, 42f, EvoVUiTheme.AccentConfirm, EvoVUiTheme.AccentConfirmHover, EvoVUiTheme.TextPrimary, canTakeAll))
            {
                _onTakeAll?.Invoke();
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

        private void DrawNotice(float cardX, float y)
        {
            if (string.IsNullOrEmpty(_notice) || _lastNowMs > _noticeUntilMs)
            {
                return;
            }

            _ui.DrawText(_notice, cardX + Pad, y, 0.28f, EvoVUiTheme.AccentCancelHover, Alignment.Left, Font.ChaletLondon);
        }
    }
}
