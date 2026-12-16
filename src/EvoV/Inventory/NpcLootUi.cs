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
    /// Dual-grid loot window following the Los Santos Tactical HUD geledah reference
    /// (docs/referensi-ui/geledah_npc_dual_grid_split.html) with the local Pink/Black
    /// palette: player bag (5x3, read-only) on the left, the surrendered NPC's ephemeral
    /// loot (5x3) on the right. Click-to-transfer model is unchanged; Esc closes the window.
    /// </summary>
    internal sealed class NpcLootUi
    {
        private const float Pad = 16f;
        private const float Gap = 12f;
        private const float HeaderH = 44f;
        private const float SlotSize = 78f;
        private const float SlotGap = 8f;
        private const float GridCols = 5f;
        private const float GridRows = 3f;
        private const float PanelPad = 16f;
        private const float PanelHeaderH = 40f;
        private const float PanelFooterH = 40f;

        // Windowed card geometry (1080p-scaled space); backdrop stays fullscreen for the
        // out-of-card click handling and game visibility behind the loot window.
        private const float CardW = 1160f;
        private const float CardH = 600f;

        private const float NpcMaxWeightKg = 15f;

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();

        private readonly Func<IReadOnlyList<InventoryItem>> _getLoot;
        private readonly Func<bool> _isBlocked;
        private readonly Func<int> _getNpcMoney;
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
            Func<int> getNpcMoney,
            Action<int> onTransfer,
            Action onTakeAll,
            Action onClose,
            EvoVLogger logger = null)
        {
            _inventory = inventory;
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _getLoot = getLoot ?? throw new ArgumentNullException(nameof(getLoot));
            _isBlocked = isBlocked;
            _getNpcMoney = getNpcMoney;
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

            // Fullscreen semi-transparent backdrop, then a centered floating card.
            _ui.DrawRect(0f, 0f, screenW, 1080f, InventoryPalette.Backdrop);

            float cardW = Math.Min(CardW, screenW - 32f);
            float cardH = Math.Min(CardH, 1080f - 32f);
            float cardX = Math.Max(0f, (screenW - cardW) * 0.5f);
            float cardY = Math.Max(0f, (1080f - cardH) * 0.5f);
            _ui.DrawRect(cardX, cardY, cardW, cardH, InventoryPalette.Bg);
            _ui.DrawOutline(cardX, cardY, cardW, cardH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawRect(cardX, cardY, cardW, 3f, InventoryPalette.Accent);

            float topY = cardY + Pad;
            float headerBottom = topY + HeaderH;
            _ui.DrawRect(cardX + Pad, headerBottom, cardW - Pad * 2f, 1f, InventoryPalette.OutlineVariant);

            float panelGap = Gap;
            float panelW = (cardW - Pad * 2f - panelGap) / 2f;
            float panelY = headerBottom + Gap;
            float panelH = cardY + cardH - panelY - Pad - 34f;
            float leftX = cardX + Pad;
            float rightX = leftX + panelW + panelGap;

            DrawHeader(leftX, topY, cardW - Pad * 2f);

            IReadOnlyList<InventoryItem> loot = _getLoot();
            DrawPlayerPanel(leftX, panelY, panelW, panelH);
            DrawNpcPanel(rightX, panelY, panelW, panelH, loot);

            DrawFooter(leftX, cardY + cardH - 30f, cardW - Pad * 2f);
            DrawNotice(leftX, cardY + cardH - 30f - 20f);
        }

        private void DrawHeader(float x, float y, float w)
        {
            // "Kembali" button.
            float backW = 108f;
            bool backHovered = _ui.Hit(x, y, backW, 30f);
            _ui.DrawRect(x, y, backW, 30f, InventoryPalette.Surface);
            _ui.DrawOutline(x, y, backW, 30f, 1f, backHovered ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
            _ui.DrawText("\u2039", x + 10f, y + 1f, 0.46f, backHovered ? InventoryPalette.Accent : InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText("Kembali", x + 26f, y + 5f, 0.26f, backHovered ? InventoryPalette.Accent : InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);
            if (backHovered && _ui.LeftJustPressed)
            {
                _onClose?.Invoke();
                return;
            }

            // "GELEDAH" badge + title.
            float bx = x + backW + 16f;
            float badgeW = 74f;
            _ui.DrawRect(bx, y + 3f, badgeW, 24f, InventoryPalette.Accent);
            _ui.DrawText("GELEDAH", bx, y + 8f, 0.2f, InventoryPalette.OnAccent, Alignment.Left, Font.ChaletLondon);

            string title = string.IsNullOrEmpty(_title) ? "TAS TARGET: NPC" : _title;
            _ui.DrawText(title, bx + badgeW + 12f, y + 2f, 0.34f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            // Right side: hint + NPC money box (hidden when no money getter / zero data).
            float rightEdge = x + w;
            int npcMoney = _getNpcMoney?.Invoke() ?? -1;
            if (npcMoney >= 0)
            {
                string cashText = InventoryPalette.Cash(npcMoney);
                float cashW = Math.Max(90f, cashText.Length * 9f + 24f);
                _ui.DrawRect(rightEdge - cashW, y, cashW, 30f, InventoryPalette.Surface);
                _ui.DrawOutline(rightEdge - cashW, y, cashW, 30f, 1f, InventoryPalette.OutlineVariant);
                _ui.DrawText(cashText, rightEdge - cashW * 0.5f, y + 6f, 0.26f, InventoryPalette.Success, Alignment.Center, Font.ChaletLondon);
                rightEdge -= cashW + 16f;
            }

            _ui.DrawText(
                "Klik item NPC untuk langsung memindahkan",
                rightEdge - 300f,
                y + 9f,
                0.19f,
                InventoryPalette.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);
        }

        private void DrawPlayerPanel(float x, float y, float w, float h)
        {
            DrawPanelChrome(x, y, w, h);
            float innerX = x + PanelPad;
            float innerY = y + PanelPad;

            // Panel header: backpack icon + "TAS ANDA" + weight bar.
            _ui.DrawRect(innerX + 22f, innerY + 8f, 2f, 18f, InventoryPalette.Accent);
            _ui.DrawText("TAS ANDA", innerX + 34f, innerY + 5f, 0.3f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float totalKg = _inventory?.Inventory.TotalWeightGrams() / 1000f ?? 0f;
            float fraction = Math.Min(1f, totalKg / InventoryData.MaxWeightKg);
            string weightText = InventoryPalette.Weight(totalKg, InventoryData.MaxWeightKg);
            float barW = 96f;
            float barX = x + w - PanelPad - 12f - barW;
            _ui.DrawText(weightText, barX - 12f, innerY + 7f, 0.2f, InventoryPalette.Text, Alignment.Right, Font.ChaletLondon);
            _ui.DrawRect(barX, innerY + 12f, barW, 2f, InventoryPalette.Bg);
            _ui.DrawRect(barX, innerY + 12f, barW * fraction, 2f, InventoryPalette.Accent);
            _ui.DrawRect(innerX, innerY + PanelHeaderH - 6f, w - PanelPad * 2f, 1f, InventoryPalette.OutlineVariant);

            DrawGrid(innerX, innerY + PanelHeaderH + 8f, GetGridInventoryItems(), npcOwned: true);
        }

        private void DrawNpcPanel(float x, float y, float w, float h, IReadOnlyList<InventoryItem> loot)
        {
            DrawPanelChrome(x, y, w, h);
            float innerX = x + PanelPad;
            float innerY = y + PanelPad;

            // Panel header: person icon + "TAS TARGET" + weight bar (success).
            _ui.DrawRect(innerX + 22f, innerY + 8f, 2f, 18f, InventoryPalette.Success);
            _ui.DrawText("TAS TARGET", innerX + 34f, innerY + 5f, 0.3f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float lootKg = TotalLootWeightKg(loot, _catalog.GetAll());
            float fraction = Math.Min(1f, lootKg / NpcMaxWeightKg);
            string weightText = InventoryPalette.Weight(lootKg, NpcMaxWeightKg);
            float barW = 96f;
            float barX = x + w - PanelPad - 12f - barW;
            _ui.DrawText(weightText, barX - 12f, innerY + 7f, 0.2f, InventoryPalette.Text, Alignment.Right, Font.ChaletLondon);
            _ui.DrawRect(barX, innerY + 12f, barW, 2f, InventoryPalette.Bg);
            _ui.DrawRect(barX, innerY + 12f, barW * fraction, 2f, InventoryPalette.Success);
            _ui.DrawRect(innerX, innerY + PanelHeaderH - 6f, w - PanelPad * 2f, 1f, InventoryPalette.OutlineVariant);

            int hoverNew = DrawGrid(innerX, innerY + PanelHeaderH + 8f, loot, npcOwned: false);

            // Footer: full-width AMBIL SEMUA button.
            int lootCount = loot?.Count ?? 0;
            float btnY = y + h - PanelPad - 36f;
            float btnW = w - PanelPad * 2f;
            bool canTakeAll = lootCount > 0;
            if (_ui.DrawActionButton("AMBIL SEMUA", innerX, btnY, btnW, 36f, InventoryPalette.Accent, InventoryPalette.Accent, InventoryPalette.OnAccent, canTakeAll))
            {
                _onTakeAll?.Invoke();
            }

            _hoverLootIndex = hoverNew;
            if (_hoverLootIndex >= 0 && _ui.LeftJustPressed && lootCount > 0)
            {
                _onTransfer?.Invoke(_hoverLootIndex);
            }
        }

        private void DrawPanelChrome(float x, float y, float w, float h)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.Surface);
            _ui.DrawOutline(x, y, w, h, 1f, InventoryPalette.OutlineVariant);
        }

        private IReadOnlyList<InventoryItem> GetGridInventoryItems()
        {
            List<InventoryItem> items = new List<InventoryItem>(15);
            InventoryData inv = _inventory?.Inventory;
            for (int slot = 0; slot < InventoryData.MaxSlots && items.Count < 15; slot++)
            {
                InventoryItem item = inv?.GetSlot(slot);
                if (item != null)
                {
                    items.Add(item);
                }
            }

            return items;
        }

        private static float TotalLootWeightKg(IReadOnlyList<InventoryItem> loot, IReadOnlyList<ItemDef> defs)
        {
            if (loot == null || defs == null)
            {
                return 0f;
            }

            float grams = 0f;
            for (int i = 0; i < loot.Count; i++)
            {
                InventoryItem item = loot[i];
                if (item == null)
                {
                    continue;
                }

                for (int d = 0; d < defs.Count; d++)
                {
                    ItemDef def = defs[d];
                    if (def != null && string.Equals(def.Name, item.DefName, StringComparison.OrdinalIgnoreCase))
                    {
                        grams += def.WeightGrams * Math.Max(1, item.Amount);
                        break;
                    }
                }
            }

            return grams / 1000f;
        }

        /// <summary>
        /// Draws a 5x3 dual-grid. Returns the hovered loot index (npcOwned = false) or -1.
        /// </summary>
        private int DrawGrid(float x, float y, IReadOnlyList<InventoryItem> items, bool npcOwned)
        {
            int count = items?.Count ?? 0;
            int hoverNew = -1;

            for (int i = 0; i < (int)(GridCols * GridRows); i++)
            {
                int col = i % (int)GridCols;
                int row = i / (int)GridCols;
                float sx = x + col * (SlotSize + SlotGap);
                float sy = y + row * (SlotSize + SlotGap);
                InventoryItem item = i < count ? items[i] : null;

                if (item == null)
                {
                    _ui.DrawRect(sx, sy, SlotSize, SlotSize, InventoryPalette.EmptySlot);
                    InventoryPalette.DrawDashedOutline(_ui, sx, sy, SlotSize, SlotSize, 1f, InventoryPalette.OutlineVariant);
                    continue;
                }

                bool hovered = npcOwned ? false : _ui.Hit(sx, sy, SlotSize, SlotSize);
                if (hovered)
                {
                    hoverNew = i;
                }

                _ui.DrawRect(sx, sy, SlotSize, SlotSize, InventoryPalette.Slot);
                _ui.DrawOutline(sx, sy, SlotSize, SlotSize, 1f, hovered ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);

                if (!_catalog.TryGet(item.DefName, out ItemDef def))
                {
                    _ui.DrawText("?", sx + SlotSize * 0.5f, sy + 26f, 0.4f, InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);
                    continue;
                }

                // Badge qty top-left (accent mono).
                string qty = item.Amount > 1 ? "x" + item.Amount : null;
                if (qty != null)
                {
                    float bW = 10f + qty.Length * 7.5f;
                    _ui.DrawRect(sx + 5f, sy + 5f, bW, 16f, InventoryPalette.Bg);
                    _ui.DrawText(qty, sx + 5f + bW * 0.5f, sy + 7f, 0.19f, npcOwned ? InventoryPalette.Accent : InventoryPalette.Accent, Alignment.Center, Font.ChaletLondon);
                }

                // Icon 40px centered.
                string iconPath = InventorySlotPainter.GetIconPath(def, _catalog.CatalogPath);
                InventorySlotPainter.DrawItemIcon(_ui, def, sx + (SlotSize - 40f) * 0.5f, sy + 22f, 40f, InventoryPalette.White, iconPath);

                // Name bottom, truncated to ~14 chars, centered.
                string label = def.Label;
                if (!string.IsNullOrEmpty(label) && label.Length > 14)
                {
                    label = label.Substring(0, 13) + "\u2026";
                }

                _ui.DrawText(label, sx + SlotSize * 0.5f, sy + SlotSize - 22f, 0.22f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);
            }

            return hoverNew;
        }

        private void DrawFooter(float x, float y, float w)
        {
            _ui.DrawRect(x, y, w, 1f, InventoryPalette.OutlineVariant);

            // SPACE keycap hint on the left.
            float kx = x;
            float ky = y + 8f;
            _ui.DrawRect(kx, ky, 62f, 18f, InventoryPalette.SlotActive);
            _ui.DrawOutline(kx, ky, 62f, 18f, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawText("SPACE", kx + 31f, ky + 2f, 0.18f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);
            _ui.DrawText("AMBIL SEMUA", kx + 74f, ky + 2f, 0.18f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            // ESC keycap hint on the right (accent).
            float ex = x + w - 132f;
            _ui.DrawRect(ex, ky, 40f, 18f, InventoryPalette.Accent);
            _ui.DrawText("ESC", ex + 20f, ky + 2f, 0.18f, InventoryPalette.OnAccent, Alignment.Center, Font.ChaletLondon);
            _ui.DrawText("TUTUP", ex + 52f, ky + 2f, 0.18f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
        }

        private void DrawNotice(float x, float y)
        {
            if (string.IsNullOrEmpty(_notice) || _lastNowMs > _noticeUntilMs)
            {
                return;
            }

            _ui.DrawText(_notice, x, y, 0.26f, InventoryPalette.Warning, Alignment.Left, Font.ChaletLondon);
        }
    }
}
