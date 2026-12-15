using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Diagnostics;
using EvoV.UI;
using LemonUI.Elements;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Inventory
{
    /// <summary>
    /// Split-screen loot window: player inventory (read-only 5x6 grid) on the left, the
    /// surrendered NPC's ephemeral loot (2x3 grid) on the right. Rendered with the shared
    /// <see cref="EvoVUiCanvas"/> primitives, matching the player inventory look.
    /// </summary>
    internal sealed class NpcLootUi
    {
        private const float Pad = 20f;
        private const float HeaderH = 56f;
        private const float PlayerGridCols = 5f;
        private const float PlayerGridRows = 6f;
        private const float LootGridCols = 2f;
        private const float LootGridRows = 3f;
        private const float SlotSize = 74f;
        private const float SlotGap = 8f;
        private const float CardW = 720f;
        private const float CardH = 640f;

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
            if (_isBlocked != null && _isBlocked())
            {
                _onClose?.Invoke();
                return;
            }

            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease);

            float screenW = 1080f * Math.Max(1.0f, GameScreen.AspectRatio);
            _lastNowMs = nowMs;
            float cardX = Math.Max(0f, (screenW - CardW) * 0.5f);
            float cardY = Math.Max(0f, (1080f - CardH) * 0.5f);

            _ui.DrawRect(0f, 0f, screenW, 1080f, EvoVUiTheme.BackdropDim);
            _ui.DrawRect(cardX, cardY, CardW, CardH, EvoVUiTheme.BgPanel);
            _ui.DrawRect(cardX, cardY, CardW, 4f, EvoVUiTheme.AccentTeal);

            DrawHeader(cardX, cardY);

            float gridY = cardY + HeaderH + Pad;
            float playerGridW = PlayerGridCols * SlotSize + (PlayerGridCols - 1f) * SlotGap;
            float lootX = cardX + Pad + playerGridW + 48f;

            DrawPlayerGrid(cardX + Pad, gridY);
            DrawLootPanel(lootX, gridY);
            DrawNotice(cardX, cardY + CardH - 40f);
        }

        private void DrawHeader(float cardX, float cardY)
        {
            _ui.DrawRect(cardX, cardY + 4f, CardW, HeaderH - 4f, EvoVUiTheme.BgHeader);
            _ui.DrawText(
                string.IsNullOrEmpty(_title) ? "SEARCHING" : _title,
                cardX + Pad,
                cardY + 18f,
                0.44f,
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
            _ui.DrawText("YOUR BAG", gridX, gridY - 16f, 0.26f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            float gridW = PlayerGridCols * SlotSize + (PlayerGridCols - 1f) * SlotGap;
            float gridH = PlayerGridRows * SlotSize + (PlayerGridRows - 1f) * SlotGap;
            _ui.DrawRect(gridX - 6f, gridY - 6f, gridW + 12f, gridH + 12f, EvoVUiTheme.BgInset);

            InventoryData inv = _inventory?.Inventory;
            for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
            {
                int col = slot % (int)PlayerGridCols;
                int row = slot / (int)PlayerGridCols;
                float x = gridX + col * (SlotSize + SlotGap);
                float y = gridY + row * (SlotSize + SlotGap);

                InventoryItem item = inv?.GetSlot(slot);
                _ui.DrawRect(x, y, SlotSize, SlotSize, item != null ? EvoVUiTheme.BgCard : EvoVUiTheme.BgControl);
                _ui.DrawRect(x, y, SlotSize, 1.5f, EvoVUiTheme.BorderSubtle);

                if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    continue;
                }

                InventorySlotPainter.DrawItemIcon(_ui, def, x, y, SlotSize);
                if (item.Amount > 1)
                {
                    _ui.DrawText(item.Amount.ToString(), x + SlotSize - 4f, y + SlotSize - 20f, 0.26f, EvoVUiTheme.TextPrimary, Alignment.Right, Font.ChaletLondon);
                }
            }
        }

        private void DrawLootPanel(float gridX, float gridY)
        {
            IReadOnlyList<InventoryItem> loot = _getLoot();
            int lootCount = loot?.Count ?? 0;

            _ui.DrawText($"LOOT ({lootCount})", gridX, gridY - 16f, 0.26f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            float gridW = LootGridCols * SlotSize + (LootGridCols - 1f) * SlotGap;
            float gridH = LootGridRows * SlotSize + (LootGridRows - 1f) * SlotGap;
            _ui.DrawRect(gridX - 6f, gridY - 6f, gridW + 12f, gridH + 12f, EvoVUiTheme.BgInset);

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

                Color bg = item != null
                    ? (hovered ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard)
                    : (hovered ? EvoVUiTheme.BgControlHover : EvoVUiTheme.BgControl);
                _ui.DrawRect(x, y, SlotSize, SlotSize, bg);
                _ui.DrawRect(x, y, SlotSize, 1.5f, EvoVUiTheme.BorderSubtle);

                if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    continue;
                }

                InventorySlotPainter.DrawItemIcon(_ui, def, x, y, SlotSize);
                if (item.Amount > 1)
                {
                    _ui.DrawText(item.Amount.ToString(), x + SlotSize - 4f, y + SlotSize - 20f, 0.26f, EvoVUiTheme.TextPrimary, Alignment.Right, Font.ChaletLondon);
                }
            }

            _hoverLootIndex = hoverNew;

            if (_hoverLootIndex >= 0 && _ui.LeftJustPressed && lootCount > 0)
            {
                _onTransfer?.Invoke(_hoverLootIndex);
            }

            float btnY = gridY + gridH + 16f;
            float btnW = gridW;
            bool canTakeAll = lootCount > 0;
            if (_ui.DrawActionButton("TAKE ALL", gridX, btnY, btnW, 42f, EvoVUiTheme.AccentConfirm, EvoVUiTheme.AccentConfirmHover, EvoVUiTheme.TextPrimary, canTakeAll))
            {
                _onTakeAll?.Invoke();
            }
        }

        private void DrawNotice(float cardX, float y)
        {
            if (string.IsNullOrEmpty(_notice) || _lastNowMs > _noticeUntilMs)
            {
                return;
            }

            _ui.DrawText(_notice, cardX + Pad, y, 0.3f, EvoVUiTheme.AccentCancelHover, Alignment.Left, Font.ChaletLondon);
        }
    }
}
