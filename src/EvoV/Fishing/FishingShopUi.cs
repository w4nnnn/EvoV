using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.UI;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Fishing
{
    internal enum FishingShopTab
    {
        SellFish = 0,
        BuyBait = 1,
        Upgrades = 2
    }

    internal enum FishingShopActionKind
    {
        SellAllFish = 0,
        SellSingleSpecies = 1,
        BuyBait = 2,
        UpgradeGear = 3
    }

    internal enum FishingPaymentMethod
    {
        Cash = 0,
        DirtyMoney = 1
    }

    internal readonly struct FishingShopCommand
    {
        public FishingShopCommand(
            FishingShopActionKind kind,
            string itemName = null,
            int quantity = 1,
            int unitPrice = 0,
            FishingUpgradeKind upgradeKind = FishingUpgradeKind.Rod,
            FishingPaymentMethod paymentMethod = FishingPaymentMethod.Cash)
        {
            Kind = kind;
            ItemName = itemName ?? string.Empty;
            Quantity = quantity;
            UnitPrice = unitPrice;
            UpgradeKind = upgradeKind;
            PaymentMethod = paymentMethod;
        }

        public FishingShopActionKind Kind { get; }
        public string ItemName { get; }
        public int Quantity { get; }
        public int UnitPrice { get; }
        public FishingUpgradeKind UpgradeKind { get; }
        public FishingPaymentMethod PaymentMethod { get; }
    }

    /// <summary>
    /// Translucent Matcha Noir &amp; Hot Pink 2-column Tackle Shop &amp; Black Market Fish Fence UI
    /// following DESIGN.md Section 2.4, 3, and 4 (matching <c>ShopUi</c> and <c>InventoryUi</c>).
    /// </summary>
    internal sealed class FishingShopUi
    {
        private const float CardWidth = 1040f;
        private const float CardHeight = 680f;
        private const float HeaderHeight = 62f;
        private const float TabRowHeight = 42f;
        private const float OuterPad = 18f;
        private const float ColumnGap = 18f;
        private const float DetailPanelWidth = 340f;
        private const float CellGap = 10f;
        private const long NoticeDurationMs = 3000;

        private readonly struct BaitOffer
        {
            public BaitOffer(string itemName, string label, int unitPrice, string description, bool illegalOnly)
            {
                ItemName = itemName;
                Label = label;
                UnitPrice = unitPrice;
                Description = description;
                IllegalOnly = illegalOnly;
            }

            public string ItemName { get; }
            public string Label { get; }
            public int UnitPrice { get; }
            public string Description { get; }
            public bool IllegalOnly { get; }
        }

        private static readonly BaitOffer[] AllBaitOffers =
        {
            new BaitOffer(
                FishingUpgradeCatalog.ItemBaitWorm,
                "Basic Worm Bait",
                15,
                "Umpan dasar untuk ikan air tawar & pesisir umum.",
                illegalOnly: false),
            new BaitOffer(
                FishingUpgradeCatalog.ItemBaitDough,
                "Sweet Dough Bait",
                25,
                "Umpan manis spesialis Air Tawar. Meningkatkan peluang Carp, Pike & Sturgeon.",
                illegalOnly: false),
            new BaitOffer(
                FishingUpgradeCatalog.ItemBaitShrimp,
                "Shrimp Bait",
                40,
                "Ikan menyambar 20% lebih cepat. Peluang ikan Uncommon & Rare meningkat.",
                illegalOnly: false),
            new BaitOffer(
                FishingUpgradeCatalog.ItemBaitGlow,
                "Glow Jig Lure",
                60,
                "Lure bercahaya spesialis malam & laut dalam. Boost besar ikan Rare legal (Marlin, Swordfish, Lobster).",
                illegalOnly: false),
            new BaitOffer(
                FishingUpgradeCatalog.ItemBaitChum,
                "Chum Lure",
                85,
                "Umpan predator berbau tajam. Sangat efektif memancing Stingray, Sea Turtle & Hiu.",
                illegalOnly: true)
        };

        private static readonly FishingUpgradeKind[] UpgradeKinds =
        {
            FishingUpgradeKind.Rod,
            FishingUpgradeKind.Line,
            FishingUpgradeKind.Hook,
            FishingUpgradeKind.Bobber
        };

        private static readonly FishingShopTab[] Tabs =
        {
            FishingShopTab.SellFish,
            FishingShopTab.BuyBait,
            FishingShopTab.Upgrades
        };

        private readonly struct FitTextKey : IEquatable<FitTextKey>
        {
            private readonly string _text;
            private readonly int _maxWidthPx;
            private readonly int _scaleMilli;
            private readonly int _font;

            public FitTextKey(string text, float maxWidth, float scale, Font font)
            {
                _text = text ?? string.Empty;
                _maxWidthPx = (int)Math.Round(maxWidth);
                _scaleMilli = (int)Math.Round(scale * 1000f);
                _font = (int)font;
            }

            public bool Equals(FitTextKey other)
            {
                return _maxWidthPx == other._maxWidthPx
                    && _scaleMilli == other._scaleMilli
                    && _font == other._font
                    && string.Equals(_text, other._text, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return obj is FitTextKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = _text.GetHashCode();
                    hash = (hash * 397) ^ _maxWidthPx;
                    hash = (hash * 397) ^ _scaleMilli;
                    hash = (hash * 397) ^ _font;
                    return hash;
                }
            }
        }

        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly List<FishSpeciesDef> _carriedFish = new List<FishSpeciesDef>(8);
        private readonly List<BaitOffer> _visibleBaits = new List<BaitOffer>(4);
        private readonly Dictionary<string, string> _iconPathCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<FitTextKey, string> _fittedTextCache = new Dictionary<FitTextKey, string>(64);

        private string _cachedCatalogPath;
        private string _cachedCursorPath;
        private FishBuyerDef _activeBuyer;
        private FishingShopTab _activeTab = FishingShopTab.SellFish;
        private int _selectedIndex;
        private int _sellScrollRow;
        private int _baitScrollRow;
        private int _baitQuantity = 5;
        private FishingPaymentMethod _paymentMethod = FishingPaymentMethod.Cash;
        private bool _waitAcceptRelease;

        private string _notice = string.Empty;
        private bool _noticeIsError;
        private long _noticeUntilMs;

        public bool IsOpen => _activeBuyer != null;

        public FishBuyerDef ActiveBuyer => _activeBuyer;

        public void Open(FishBuyerDef buyer)
        {
            _activeBuyer = buyer;
            _activeTab = FishingShopTab.SellFish;
            _selectedIndex = 0;
            _sellScrollRow = 0;
            _baitScrollRow = 0;
            _baitQuantity = 5;
            _paymentMethod = buyer != null && buyer.Kind == FishingBuyerKind.IllegalFence
                ? FishingPaymentMethod.DirtyMoney
                : FishingPaymentMethod.Cash;
            _notice = string.Empty;
            _noticeIsError = false;
            _noticeUntilMs = 0;
            _waitAcceptRelease = true;
            _fittedTextCache.Clear();
            _ui.ResetInputState();
        }

        public void Close()
        {
            _activeBuyer = null;
            _fittedTextCache.Clear();
            _ui.ResetInputState();
        }

        private string ResolveIconPath(ItemDef def, ItemDefCatalog catalog)
        {
            if (def == null || catalog == null)
            {
                return null;
            }

            EnsurePathCacheForCatalog(catalog.CatalogPath);
            if (_iconPathCache.TryGetValue(def.Name, out string cached))
            {
                return cached;
            }

            string resolved = InventorySlotPainter.GetIconPath(def, catalog.CatalogPath);
            _iconPathCache[def.Name] = resolved;
            return resolved;
        }

        private string ResolveCursorPath(ItemDefCatalog catalog)
        {
            if (catalog == null)
            {
                return null;
            }

            EnsurePathCacheForCatalog(catalog.CatalogPath);
            return _cachedCursorPath;
        }

        private void EnsurePathCacheForCatalog(string catalogPath)
        {
            if (string.Equals(_cachedCatalogPath, catalogPath, StringComparison.Ordinal))
            {
                return;
            }

            _cachedCatalogPath = catalogPath;
            _iconPathCache.Clear();
            _cachedCursorPath = InventorySlotPainter.GetCursorIconPath(catalogPath);
        }

        private string FitTextCached(string content, float maxWidth, float scale, Font font)
        {
            string safe = content ?? string.Empty;
            if (safe.Length == 0 || maxWidth <= 0f)
            {
                return string.Empty;
            }

            var key = new FitTextKey(safe, maxWidth, scale, font);
            if (_fittedTextCache.TryGetValue(key, out string fitted))
            {
                return fitted;
            }

            if (_fittedTextCache.Count >= 128)
            {
                _fittedTextCache.Clear();
            }

            fitted = _ui.FitTextWithEllipsis(safe, maxWidth, scale, font);
            _fittedTextCache[key] = fitted;
            return fitted;
        }

        public void SetFeedback(string message, bool isError, long nowMs)
        {
            _notice = message ?? string.Empty;
            _noticeIsError = isError;
            _noticeUntilMs = nowMs + NoticeDurationMs;
        }

        public void UpdateAndDraw(
            InventoryService inventory,
            ItemDefCatalog catalog,
            FishingPersistenceData stats,
            long nowMs,
            Action<FishBuyerDef, FishingShopCommand> onCommand)
        {
            if (_activeBuyer == null || inventory == null || catalog == null || stats == null)
            {
                return;
            }

            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate)
                || EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendCancel))
            {
                Close();
                return;
            }

            RebuildTabData(inventory);

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            float cardX = (screenW - CardWidth) * 0.5f;
            float cardY = (1080f - CardHeight) * 0.5f;

            // Matcha Noir translucent card shell (DESIGN.md Section 2.4).
            _ui.DrawRect(0f, 0f, screenW, 1080f, InventoryPalette.Backdrop);
            _ui.DrawRect(cardX, cardY, CardWidth, CardHeight, InventoryPalette.Bg);
            _ui.DrawOutline(cardX, cardY, CardWidth, CardHeight, 1f, InventoryPalette.OutlineVariant);

            if (DrawHeader(cardX, cardY, CardWidth, HeaderHeight, inventory))
            {
                return;
            }

            float bodyTop = cardY + HeaderHeight + 10f;
            float leftX = cardX + OuterPad;
            float leftW = CardWidth - OuterPad * 2f - ColumnGap - DetailPanelWidth;
            float detailX = leftX + leftW + ColumnGap;
            float bodyH = CardHeight - HeaderHeight - OuterPad - 10f;

            DrawTabs(leftX, bodyTop, leftW, TabRowHeight);

            float gridTop = bodyTop + TabRowHeight + 10f;
            float gridH = bodyH - TabRowHeight - 10f;

            switch (_activeTab)
            {
                case FishingShopTab.SellFish:
                    DrawSellFishGrid(leftX, gridTop, leftW, gridH, inventory, catalog);
                    DrawSellFishDetail(detailX, bodyTop, DetailPanelWidth, bodyH, inventory, catalog, stats, onCommand);
                    break;
                case FishingShopTab.BuyBait:
                    DrawBaitGrid(leftX, gridTop, leftW, gridH, inventory, catalog);
                    DrawBaitDetail(detailX, bodyTop, DetailPanelWidth, bodyH, inventory, catalog, onCommand);
                    break;
                default:
                    DrawUpgradeGrid(leftX, gridTop, leftW, gridH, catalog, stats);
                    DrawUpgradeDetail(detailX, bodyTop, DetailPanelWidth, bodyH, inventory, catalog, stats, onCommand);
                    break;
            }

            DrawNoticeToastIfActive(cardX, cardY + CardHeight + 12f, CardWidth, nowMs);
            _ui.DrawCursorOverlay(ResolveCursorPath(catalog));
        }

        private bool DrawHeader(float x, float y, float w, float h, InventoryService inventory)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.Surface);
            _ui.DrawRect(x, y + h - 1f, w, 1f, InventoryPalette.Divider);

            // Left: borderless "< Kembali" button matching InventoryUi.
            float backX = x + OuterPad;
            float backLabelW = _ui.MeasureTextWidth("Kembali", 0.28f, Font.ChaletComprimeCologne);
            float backW = 14f + 10f + backLabelW + 14f;
            const float backBtnH = 34f;
            float backBtnY = y + (h - backBtnH) * 0.5f;
            bool backHovered = _ui.Hit(backX, backBtnY, backW, backBtnH);
            Color backFg = backHovered ? InventoryPalette.Accent : InventoryPalette.TextSecondary;

            InventoryPalette.DrawChevronLeft(_ui, backX + 4f, backBtnY + (backBtnH - 11f) * 0.5f, backFg);
            _ui.DrawTextCenteredY("Kembali", backX + 18f, backBtnY, backBtnH, 0.28f, backFg, Alignment.Left, Font.ChaletComprimeCologne);

            if (backHovered && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                Close();
                return true;
            }

            // Right: Cash pill + Dirty Money pill flush to card right edge.
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;
            int cash = inventory.GetCashTotal();
            int dirty = inventory.Inventory.GetTotalAmount(FishingCatalog.ItemDirtyMoney);
            string cashText = "TUNAI: " + InventoryPalette.Cash(cash);
            string dirtyText = "DIRTY: " + InventoryPalette.Cash(dirty);

            const float pillH = 32f;
            float pillY = y + (h - pillH) * 0.5f;
            float cashW = Math.Max(142f, _ui.MeasureTextWidth(cashText, 0.29f, Font.ChaletLondon) + 22f);
            float dirtyW = Math.Max(142f, _ui.MeasureTextWidth(dirtyText, 0.29f, Font.ChaletLondon) + 22f);

            float cashX = x + w - OuterPad - cashW;
            _ui.DrawRect(cashX, pillY, cashW, pillH, InventoryPalette.BgSolid);
            _ui.DrawOutline(cashX, pillY, cashW, pillH, 1f, InventoryPalette.Matcha);
            _ui.DrawTextCenteredY(cashText, cashX + cashW * 0.5f, pillY, pillH, 0.29f, InventoryPalette.Success, Alignment.Center, Font.ChaletLondon);

            float dirtyX = cashX - 10f - dirtyW;
            _ui.DrawRect(dirtyX, pillY, dirtyW, pillH, InventoryPalette.BgSolid);
            _ui.DrawOutline(dirtyX, pillY, dirtyW, pillH, 1f, isFence ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
            _ui.DrawTextCenteredY(dirtyText, dirtyX + dirtyW * 0.5f, pillY, pillH, 0.29f, isFence ? InventoryPalette.Accent : InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);

            // Shop title after subtle vertical divider.
            float divX = backX + backW + 4f;
            _ui.DrawRect(divX, y + (h - 22f) * 0.5f, 1f, 22f, InventoryPalette.Divider);

            string modeTag = isFence ? "  |  BLACK MARKET" : "  |  TACKLE & MARKET";
            float titleX = divX + 14f;
            float titleMaxW = Math.Max(120f, dirtyX - titleX - 14f);
            string titleText = FitTextCached(_activeBuyer.Name.ToUpperInvariant() + modeTag, titleMaxW, 0.40f, Font.ChaletComprimeCologne);
            _ui.DrawTextCenteredY(
                titleText,
                titleX,
                y,
                h,
                0.40f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletComprimeCologne);

            return false;
        }

        private void DrawTabs(float x, float y, float w, float h)
        {
            const float gap = 8f;
            float tabW = (w - gap * (Tabs.Length - 1)) / Tabs.Length;
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;

            for (int i = 0; i < Tabs.Length; i++)
            {
                FishingShopTab tab = Tabs[i];
                float tx = x + i * (tabW + gap);
                bool active = _activeTab == tab;
                bool hover = _ui.Hit(tx, y, tabW, h);

                Color bg = active
                    ? InventoryPalette.Accent
                    : (hover ? InventoryPalette.SlotHover : InventoryPalette.Surface);
                Color fg = active ? InventoryPalette.OnAccent : InventoryPalette.Text;
                Color border = active
                    ? InventoryPalette.Accent
                    : (hover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);

                string label;
                switch (tab)
                {
                    case FishingShopTab.SellFish: label = isFence ? "JUAL IKAN ILEGAL" : "JUAL IKAN LEGAL"; break;
                    case FishingShopTab.BuyBait: label = "BELI UMPAN"; break;
                    default: label = "UPGRADE ALAT"; break;
                }

                _ui.DrawRect(tx, y, tabW, h, bg);
                _ui.DrawOutline(tx, y, tabW, h, 1f, border);
                _ui.DrawTextCenteredY(label, tx + tabW * 0.5f, y, h, 0.30f, fg, Alignment.Center, Font.ChaletLondon);

                if (hover && _ui.LeftJustPressed && !_waitAcceptRelease && !active)
                {
                    _activeTab = tab;
                    _selectedIndex = 0;
                    _sellScrollRow = 0;
                    _baitScrollRow = 0;
                    _baitQuantity = 5;
                    MinigameAudio.PlayDialClick();
                }
            }
        }

        private void DrawSellFishGrid(float x, float y, float w, float h, InventoryService inventory, ItemDefCatalog catalog)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.SurfaceElevated);
            _ui.DrawOutline(x, y, w, h, 1f, InventoryPalette.OutlineVariant);

            if (_carriedFish.Count == 0)
            {
                bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;
                string emptyMsg = isFence
                    ? "Tidak ada ikan dilindungi (Stingray / Tiger Shark) di tas."
                    : "Tidak ada ikan legal di tas. Memancing dulu di pinggir air.";
                _ui.DrawTextCenteredY(emptyMsg, x + w * 0.5f, y, h, 0.31f, InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);
                return;
            }

            const int cols = 3;
            const int visibleRows = 2;
            const float pad = 14f;
            int totalRows = (_carriedFish.Count + cols - 1) / cols;
            int maxScroll = Math.Max(0, totalRows - visibleRows);
            if (_sellScrollRow > maxScroll)
            {
                _sellScrollRow = maxScroll;
            }

            if (maxScroll > 0 && _ui.Hit(x, y, w, h))
            {
                if (_ui.ScrollUp && _sellScrollRow > 0)
                {
                    _sellScrollRow--;
                }
                else if (_ui.ScrollDown && _sellScrollRow < maxScroll)
                {
                    _sellScrollRow++;
                }
            }

            float scrollbarSpace = maxScroll > 0 ? 12f : 0f;
            float innerW = w - pad * 2f - scrollbarSpace;
            float innerH = h - pad * 2f;
            float cellW = (innerW - CellGap * (cols - 1)) / cols;
            float cellH = (innerH - CellGap * (visibleRows - 1)) / visibleRows;

            for (int r = 0; r < visibleRows; r++)
            {
                int rowIndex = _sellScrollRow + r;
                for (int c = 0; c < cols; c++)
                {
                    int i = rowIndex * cols + c;
                    if (i >= _carriedFish.Count)
                    {
                        continue;
                    }

                    FishSpeciesDef sp = _carriedFish[i];
                    catalog.TryGet(sp.ItemName, out ItemDef def);
                    int qty = inventory.Inventory.GetTotalAmount(sp.ItemName);

                    float cx = x + pad + c * (cellW + CellGap);
                    float cy = y + pad + r * (cellH + CellGap);

                    bool selected = i == _selectedIndex;
                    bool hover = _ui.Hit(cx, cy, cellW, cellH);

                    _ui.DrawRect(cx, cy, cellW, cellH, selected ? InventoryPalette.SlotActive : (hover ? InventoryPalette.SlotHover : InventoryPalette.Slot));
                    _ui.DrawOutline(cx, cy, cellW, cellH, selected ? 2f : 1f, selected ? InventoryPalette.Accent : (hover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant));

                    // Top-left quantity pill.
                    string qtyTag = "x" + qty.ToString(CultureInfo.InvariantCulture);
                    float qtyW = Math.Max(36f, _ui.MeasureTextWidth(qtyTag, 0.25f, Font.ChaletLondon) + 12f);
                    _ui.DrawRect(cx + 8f, cy + 8f, qtyW, 22f, InventoryPalette.BadgeBg);
                    _ui.DrawTextCenteredY(qtyTag, cx + 8f + qtyW * 0.5f, cy + 8f, 22f, 0.25f, InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);

                    // Top-right unit price pill.
                    string priceTag = InventoryPalette.Cash(sp.SellPrice);
                    float priceW = Math.Max(48f, _ui.MeasureTextWidth(priceTag, 0.26f, Font.ChaletLondon) + 14f);
                    _ui.DrawRect(cx + cellW - priceW - 8f, cy + 8f, priceW, 22f, InventoryPalette.BadgeBg);
                    _ui.DrawTextCenteredY(priceTag, cx + cellW - 8f - priceW * 0.5f, cy + 8f, 22f, 0.26f, sp.IsIllegal ? InventoryPalette.Accent : InventoryPalette.Success, Alignment.Center, Font.ChaletLondon);

                    // Center fish PNG icon.
                    float iconSize = Math.Min(cellW - 44f, cellH - 86f);
                    iconSize = Math.Max(52f, Math.Min(88f, iconSize));
                    string iconPath = ResolveIconPath(def, catalog);
                    InventorySlotPainter.DrawItemIcon(_ui, def, cx + (cellW - iconSize) * 0.5f, cy + 38f, iconSize, iconPath: iconPath);

                    // Name + subtotal.
                    _ui.DrawText(
                        FitTextCached(sp.Label, cellW - 16f, 0.29f, Font.ChaletLondon),
                        cx + cellW * 0.5f,
                        cy + cellH - 46f,
                        0.29f,
                        InventoryPalette.Text,
                        Alignment.Center,
                        Font.ChaletLondon);
                    _ui.DrawText(
                        "Total: " + InventoryPalette.Cash(sp.SellPrice * qty),
                        cx + cellW * 0.5f,
                        cy + cellH - 24f,
                        0.24f,
                        sp.IsIllegal ? InventoryPalette.Accent : InventoryPalette.Success,
                        Alignment.Center,
                        Font.ChaletLondon);

                    if (hover && _ui.LeftJustPressed && !_waitAcceptRelease)
                    {
                        _selectedIndex = i;
                        MinigameAudio.PlayDialClick();
                    }
                }
            }

            if (maxScroll > 0)
            {
                DrawScrollbar(x + w - 12f, y + pad, innerH, visibleRows, totalRows, _sellScrollRow, maxScroll);
            }
        }

        private void DrawSellFishDetail(
            float x,
            float y,
            float w,
            float h,
            InventoryService inventory,
            ItemDefCatalog catalog,
            FishingPersistenceData stats,
            Action<FishBuyerDef, FishingShopCommand> onCommand)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.Surface);
            _ui.DrawOutline(x, y, w, h, 1f, InventoryPalette.OutlineVariant);

            const float pad = 16f;
            float innerW = w - pad * 2f;
            float cy = y + pad;
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;

            FishingSaleCalculator.PreviewSale(inventory.Inventory, _activeBuyer.Kind, out int totalCount, out int totalPayout, stats);

            if (_carriedFish.Count > 0 && _selectedIndex >= 0 && _selectedIndex < _carriedFish.Count)
            {
                FishSpeciesDef sp = _carriedFish[_selectedIndex];
                catalog.TryGet(sp.ItemName, out ItemDef def);
                int qty = inventory.Inventory.GetTotalAmount(sp.ItemName);
                int trophyCount = stats != null ? Math.Min(qty, stats.GetTrophyCount(sp.ItemName)) : 0;
                int singlePayout = qty * sp.SellPrice + trophyCount * FishingSaleCalculator.GetTrophyUnitBonus(sp);

                // Preview box.
                const float previewH = 128f;
                _ui.DrawRect(x + pad, cy, innerW, previewH, InventoryPalette.BgSolid);
                _ui.DrawOutline(x + pad, cy, innerW, previewH, 1f, InventoryPalette.OutlineVariant);

                const float bigIcon = 92f;
                string iconPath = ResolveIconPath(def, catalog);
                InventorySlotPainter.DrawItemIcon(_ui, def, x + pad + (innerW - bigIcon) * 0.5f, cy + (previewH - bigIcon) * 0.5f, bigIcon, iconPath: iconPath);
                cy += previewH + 14f;

                _ui.DrawText(FitTextCached(sp.Label, innerW, 0.44f, Font.ChaletComprimeCologne), x + pad, cy, 0.44f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);
                cy += 32f;

                string tag = sp.IsIllegal ? "ILEGAL • DIRTY MONEY" : "LEGAL • TUNAI";
                string trophyTag = trophyCount > 0 ? $"  •  {trophyCount} TROPHY (+40%)" : string.Empty;
                _ui.DrawText($"{tag}  •  {InventoryPalette.Cash(sp.SellPrice)} / item{trophyTag}", x + pad, cy, 0.25f, sp.IsIllegal ? InventoryPalette.Accent : InventoryPalette.Success, Alignment.Left, Font.ChaletLondon);
                cy += 26f;

                string desc = def != null ? def.Description : string.Empty;
                _ui.DrawWrappedText(desc, x + pad, cy, innerW, 0.26f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                cy += 58f;

                // Single-species sell button.
                float singleBtnY = y + h - pad - 108f;
                if (DrawActionButton(
                    x + pad,
                    singleBtnY,
                    innerW,
                    44f,
                    $"JUAL {qty}x {sp.Label.ToUpperInvariant()} (+{InventoryPalette.Cash(singlePayout)})",
                    enabled: qty > 0,
                    primary: false))
                {
                    onCommand?.Invoke(_activeBuyer, new FishingShopCommand(FishingShopActionKind.SellSingleSpecies, itemName: sp.ItemName, quantity: qty, unitPrice: sp.SellPrice));
                }
            }
            else
            {
                _ui.DrawText("RINGKASAN TANGKAPAN", x + pad, cy, 0.36f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);
                cy += 34f;
                string rec = stats.TotalCaught > 0
                    ? $"Total Tangkapan: {stats.TotalCaught}\nLegal: {stats.LegalCaught}  •  Ilegal: {stats.IllegalCaught}\nRekor Terberat: {stats.HeaviestCatchName} ({stats.HeaviestCatchKg.ToString("0.0", CultureInfo.InvariantCulture)} kg)"
                    : "Belum ada catatan tangkapan. Pergi ke pinggir air dengan Fishing Rod dan Umpan.";
                _ui.DrawWrappedText(rec, x + pad, cy, innerW, 0.27f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
            }

            // Sell All primary CTA at bottom.
            float allBtnY = y + h - pad - 52f;
            string curLabel = isFence ? "DIRTY" : "TUNAI";
            string allLabel = totalCount > 0
                ? $"JUAL SEMUA IKAN {totalCount} EKOR (+{InventoryPalette.Cash(totalPayout)} {curLabel})"
                : "TIDAK ADA IKAN UNTUK DIJUAL";
            if (DrawActionButton(x + pad, allBtnY, innerW, 48f, allLabel, enabled: totalCount > 0, primary: true))
            {
                onCommand?.Invoke(_activeBuyer, new FishingShopCommand(FishingShopActionKind.SellAllFish));
            }
        }

        private void DrawBaitGrid(float x, float y, float w, float h, InventoryService inventory, ItemDefCatalog catalog)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.SurfaceElevated);
            _ui.DrawOutline(x, y, w, h, 1f, InventoryPalette.OutlineVariant);

            const int cols = 2;
            const int visibleRows = 2;
            const float pad = 14f;
            int totalRows = (_visibleBaits.Count + cols - 1) / cols;
            int maxScroll = Math.Max(0, totalRows - visibleRows);
            if (_baitScrollRow > maxScroll)
            {
                _baitScrollRow = maxScroll;
            }

            if (maxScroll > 0 && _ui.Hit(x, y, w, h))
            {
                if (_ui.ScrollUp && _baitScrollRow > 0)
                {
                    _baitScrollRow--;
                }
                else if (_ui.ScrollDown && _baitScrollRow < maxScroll)
                {
                    _baitScrollRow++;
                }
            }

            float scrollbarSpace = maxScroll > 0 ? 12f : 0f;
            float innerW = w - pad * 2f - scrollbarSpace;
            float innerH = h - pad * 2f;
            float cellW = (innerW - CellGap * (cols - 1)) / cols;
            float cellH = (innerH - CellGap * (visibleRows - 1)) / visibleRows;

            for (int r = 0; r < visibleRows; r++)
            {
                int rowIndex = _baitScrollRow + r;
                for (int c = 0; c < cols; c++)
                {
                    int i = rowIndex * cols + c;
                    if (i >= _visibleBaits.Count)
                    {
                        continue;
                    }

                    BaitOffer offer = _visibleBaits[i];
                    catalog.TryGet(offer.ItemName, out ItemDef def);
                    int owned = inventory.Inventory.GetTotalAmount(offer.ItemName);

                    float cx = x + pad + c * (cellW + CellGap);
                    float cy = y + pad + r * (cellH + CellGap);

                    bool selected = i == _selectedIndex;
                    bool hover = _ui.Hit(cx, cy, cellW, cellH);

                    _ui.DrawRect(cx, cy, cellW, cellH, selected ? InventoryPalette.SlotActive : (hover ? InventoryPalette.SlotHover : InventoryPalette.Slot));
                    _ui.DrawOutline(cx, cy, cellW, cellH, selected ? 2f : 1f, selected ? InventoryPalette.Accent : (hover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant));

                    if (owned > 0)
                    {
                        string ownedTag = "x" + owned.ToString(CultureInfo.InvariantCulture);
                        float tagW = Math.Max(36f, _ui.MeasureTextWidth(ownedTag, 0.25f, Font.ChaletLondon) + 12f);
                        _ui.DrawRect(cx + 8f, cy + 8f, tagW, 22f, InventoryPalette.BadgeBg);
                        _ui.DrawTextCenteredY(ownedTag, cx + 8f + tagW * 0.5f, cy + 8f, 22f, 0.25f, InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);
                    }

                    string priceTag = InventoryPalette.Cash(offer.UnitPrice) + "/pcs";
                    float priceW = Math.Max(64f, _ui.MeasureTextWidth(priceTag, 0.25f, Font.ChaletLondon) + 14f);
                    _ui.DrawRect(cx + cellW - priceW - 8f, cy + 8f, priceW, 22f, InventoryPalette.BadgeBg);
                    _ui.DrawTextCenteredY(priceTag, cx + cellW - 8f - priceW * 0.5f, cy + 8f, 22f, 0.25f, offer.IllegalOnly ? InventoryPalette.Accent : InventoryPalette.Success, Alignment.Center, Font.ChaletLondon);

                    float iconSize = Math.Max(64f, Math.Min(92f, cellH - 116f));
                    string iconPath = ResolveIconPath(def, catalog);
                    InventorySlotPainter.DrawItemIcon(_ui, def, cx + (cellW - iconSize) * 0.5f, cy + 40f, iconSize, iconPath: iconPath);

                    _ui.DrawText(offer.Label, cx + cellW * 0.5f, cy + cellH - 54f, 0.31f, InventoryPalette.Text, Alignment.Center, Font.ChaletComprimeCologne);
                    _ui.DrawText(
                        offer.IllegalOnly ? "KHUSUS BLACK MARKET" : "TERSEDIA DI FISH MARKET",
                        cx + cellW * 0.5f,
                        cy + cellH - 26f,
                        0.23f,
                        offer.IllegalOnly ? InventoryPalette.Accent : InventoryPalette.TextSecondary,
                        Alignment.Center,
                        Font.ChaletLondon);

                    if (hover && _ui.LeftJustPressed && !_waitAcceptRelease)
                    {
                        _selectedIndex = i;
                        MinigameAudio.PlayDialClick();
                    }
                }
            }

            if (maxScroll > 0)
            {
                DrawScrollbar(x + w - 12f, y + pad, innerH, visibleRows, totalRows, _baitScrollRow, maxScroll);
            }
        }

        private void DrawBaitDetail(
            float x,
            float y,
            float w,
            float h,
            InventoryService inventory,
            ItemDefCatalog catalog,
            Action<FishBuyerDef, FishingShopCommand> onCommand)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.Surface);
            _ui.DrawOutline(x, y, w, h, 1f, InventoryPalette.OutlineVariant);

            if (_visibleBaits.Count == 0 || _selectedIndex < 0 || _selectedIndex >= _visibleBaits.Count)
            {
                return;
            }

            BaitOffer offer = _visibleBaits[_selectedIndex];
            catalog.TryGet(offer.ItemName, out ItemDef def);
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;
            bool dirtyOnly = offer.IllegalOnly || FishingUpgradeCatalog.RequiresDirtyMoneyForBait(offer.ItemName);
            FishingPaymentMethod activePay = dirtyOnly
                ? FishingPaymentMethod.DirtyMoney
                : (isFence ? _paymentMethod : FishingPaymentMethod.Cash);

            const float pad = 16f;
            float innerW = w - pad * 2f;
            float cy = y + pad;

            const float previewH = 128f;
            _ui.DrawRect(x + pad, cy, innerW, previewH, InventoryPalette.BgSolid);
            _ui.DrawOutline(x + pad, cy, innerW, previewH, 1f, InventoryPalette.OutlineVariant);

            const float bigIcon = 88f;
            string iconPath = ResolveIconPath(def, catalog);
            InventorySlotPainter.DrawItemIcon(_ui, def, x + pad + (innerW - bigIcon) * 0.5f, cy + (previewH - bigIcon) * 0.5f, bigIcon, iconPath: iconPath);
            cy += previewH + 14f;

            _ui.DrawText(offer.Label, x + pad, cy, 0.44f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);
            cy += 32f;

            string payLabel = activePay == FishingPaymentMethod.DirtyMoney ? "Dirty Money" : "Tunai";
            Color payColor = activePay == FishingPaymentMethod.DirtyMoney ? InventoryPalette.Accent : InventoryPalette.Success;
            _ui.DrawText($"{InventoryPalette.Cash(offer.UnitPrice)} / pcs  •  {payLabel}", x + pad, cy, 0.27f, payColor, Alignment.Left, Font.ChaletLondon);
            cy += 28f;

            _ui.DrawWrappedText(offer.Description, x + pad, cy, innerW, 0.27f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            // Payment method selector at Illegal Fence (placed cleanly above Quantity stepper).
            float stepY = y + h - pad - 114f;
            if (isFence)
            {
                float payY = stepY - 76f;
                DrawPaymentSelector(x + pad, payY, innerW, dirtyOnly);
            }

            // Quantity stepper (- / qty / +)
            const float btnSize = 40f;
            _ui.DrawText("JUMLAH BELI", x + pad, stepY - 22f, 0.24f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            bool minusHover = _ui.Hit(x + pad, stepY, btnSize, btnSize);
            _ui.DrawRect(x + pad, stepY, btnSize, btnSize, minusHover ? InventoryPalette.SlotHover : InventoryPalette.BgSolid);
            _ui.DrawOutline(x + pad, stepY, btnSize, btnSize, 1f, minusHover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);
            _ui.DrawTextCenteredY("-", x + pad + btnSize * 0.5f, stepY, btnSize, 0.38f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);
            if (minusHover && _ui.LeftJustPressed && !_waitAcceptRelease && _baitQuantity > 1)
            {
                _baitQuantity = Math.Max(1, _baitQuantity - 1);
                MinigameAudio.PlayDialClick();
            }

            float qtyBoxX = x + pad + btnSize + 8f;
            float qtyBoxW = innerW - (btnSize + 8f) * 2f;
            _ui.DrawRect(qtyBoxX, stepY, qtyBoxW, btnSize, InventoryPalette.BgSolid);
            _ui.DrawOutline(qtyBoxX, stepY, qtyBoxW, btnSize, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawTextCenteredY(_baitQuantity.ToString(CultureInfo.InvariantCulture) + " pcs", qtyBoxX + qtyBoxW * 0.5f, stepY, btnSize, 0.32f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);

            float plusX = x + pad + innerW - btnSize;
            bool plusHover = _ui.Hit(plusX, stepY, btnSize, btnSize);
            _ui.DrawRect(plusX, stepY, btnSize, btnSize, plusHover ? InventoryPalette.SlotHover : InventoryPalette.BgSolid);
            _ui.DrawOutline(plusX, stepY, btnSize, btnSize, 1f, plusHover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);
            _ui.DrawTextCenteredY("+", plusX + btnSize * 0.5f, stepY, btnSize, 0.36f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);
            if (plusHover && _ui.LeftJustPressed && !_waitAcceptRelease && _baitQuantity < 20)
            {
                _baitQuantity = Math.Min(20, _baitQuantity + 1);
                MinigameAudio.PlayDialClick();
            }

            int totalCost = offer.UnitPrice * _baitQuantity;
            bool canAfford = CanAfford(inventory, totalCost, activePay);
            string curSuffix = isFence
                ? (activePay == FishingPaymentMethod.DirtyMoney ? " DIRTY" : " TUNAI")
                : string.Empty;
            float buyY = y + h - pad - 52f;
            if (DrawActionButton(x + pad, buyY, innerW, 48f, $"BELI {_baitQuantity}x ({InventoryPalette.Cash(totalCost)}{curSuffix})", enabled: canAfford, primary: true))
            {
                onCommand?.Invoke(_activeBuyer, new FishingShopCommand(
                    FishingShopActionKind.BuyBait,
                    itemName: offer.ItemName,
                    quantity: _baitQuantity,
                    unitPrice: offer.UnitPrice,
                    paymentMethod: activePay));
            }
        }

        private void DrawUpgradeGrid(float x, float y, float w, float h, ItemDefCatalog catalog, FishingPersistenceData stats)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.SurfaceElevated);
            _ui.DrawOutline(x, y, w, h, 1f, InventoryPalette.OutlineVariant);

            const int cols = 2;
            const int rows = 2;
            const float pad = 14f;
            float cellW = (w - pad * 2f - CellGap) / cols;
            float cellH = (h - pad * 2f - CellGap) / rows;

            catalog.TryGet(FishingCatalog.ItemFishingRod, out ItemDef rodDef);
            string rodIcon = ResolveIconPath(rodDef, catalog);

            for (int i = 0; i < UpgradeKinds.Length; i++)
            {
                FishingUpgradeKind kind = UpgradeKinds[i];
                bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;
                int shopMaxLv = FishingUpgradeCatalog.GetMaxLevelForShop(isFence);
                int curLv = stats.GetUpgradeLevel(kind);
                int displayMax = Math.Max(shopMaxLv, curLv);
                bool isMax = curLv >= shopMaxLv;
                bool dirtyOnly = !isMax && FishingUpgradeCatalog.RequiresDirtyMoneyForUpgrade(curLv);
                int cost = isMax ? 0 : FishingUpgradeCatalog.GetUpgradeCost(kind, curLv);

                int r = i / cols;
                int c = i % cols;
                float cx = x + pad + c * (cellW + CellGap);
                float cy = y + pad + r * (cellH + CellGap);

                bool selected = i == _selectedIndex;
                bool hover = _ui.Hit(cx, cy, cellW, cellH);

                _ui.DrawRect(cx, cy, cellW, cellH, selected ? InventoryPalette.SlotActive : (hover ? InventoryPalette.SlotHover : InventoryPalette.Slot));
                _ui.DrawOutline(cx, cy, cellW, cellH, selected ? 2f : 1f, selected ? InventoryPalette.Accent : (hover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant));

                // Top-left category label & top-right price/MAX badge.
                _ui.DrawText(FishingUpgradeCatalog.UpgradeDisplayName(kind).ToUpperInvariant(), cx + 14f, cy + 12f, 0.25f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

                string badge = isMax ? "MAX" : (dirtyOnly ? InventoryPalette.Cash(cost) + " DIRTY" : InventoryPalette.Cash(cost));
                Color badgeColor = (isMax || dirtyOnly) ? InventoryPalette.Accent : InventoryPalette.Success;
                float badgeW = Math.Max(52f, _ui.MeasureTextWidth(badge, 0.25f, Font.ChaletLondon) + 14f);
                _ui.DrawRect(cx + cellW - badgeW - 10f, cy + 10f, badgeW, 24f, InventoryPalette.BadgeBg);
                _ui.DrawTextCenteredY(badge, cx + cellW - 10f - badgeW * 0.5f, cy + 10f, 24f, 0.25f, badgeColor, Alignment.Center, Font.ChaletLondon);

                // Subtle icon + current tier title.
                InventorySlotPainter.DrawItemIcon(_ui, rodDef, cx + 14f, cy + 46f, 56f, iconPath: rodIcon);
                _ui.DrawText(
                    FitTextCached(FishingUpgradeCatalog.TierName(kind, curLv), cellW - 92f, 0.34f, Font.ChaletComprimeCologne),
                    cx + 80f,
                    cy + 50f,
                    0.34f,
                    InventoryPalette.Text,
                    Alignment.Left,
                    Font.ChaletComprimeCologne);
                _ui.DrawText(
                    $"Level {curLv} / {displayMax}",
                    cx + 80f,
                    cy + 80f,
                    0.26f,
                    curLv > FishingUpgradeCatalog.MaxLegalLevel ? InventoryPalette.Accent : InventoryPalette.Success,
                    Alignment.Left,
                    Font.ChaletLondon);

                // Multi-segment level progress bar (3 pips at Legal Market, 5 pips at Illegal Fence).
                float pipY = cy + cellH - 54f;
                const float pipGap = 6f;
                float pipW = (cellW - 28f - pipGap * (displayMax - 1)) / displayMax;
                for (int lv = 1; lv <= displayMax; lv++)
                {
                    float px = cx + 14f + (lv - 1) * (pipW + pipGap);
                    bool isContrabandPip = lv > FishingUpgradeCatalog.MaxLegalLevel;
                    Color pipCol = lv <= curLv
                        ? (isContrabandPip ? InventoryPalette.Accent : InventoryPalette.Success)
                        : InventoryPalette.BgSolid;
                    Color pipOutline = lv <= curLv
                        ? (isContrabandPip ? InventoryPalette.Accent : InventoryPalette.Matcha)
                        : (isContrabandPip ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);
                    _ui.DrawRect(px, pipY, pipW, 10f, pipCol);
                    _ui.DrawOutline(px, pipY, pipW, 10f, 1f, pipOutline);
                }

                string nextHint = isMax
                    ? "Level maksimal tercapai"
                    : "Berikutnya: " + FishingUpgradeCatalog.TierName(kind, curLv + 1);
                _ui.DrawText(
                    FitTextCached(nextHint, cellW - 28f, 0.24f, Font.ChaletLondon),
                    cx + 14f,
                    cy + cellH - 34f,
                    0.24f,
                    InventoryPalette.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);

                if (hover && _ui.LeftJustPressed && !_waitAcceptRelease)
                {
                    _selectedIndex = i;
                    MinigameAudio.PlayDialClick();
                }
            }
        }

        private void DrawUpgradeDetail(
            float x,
            float y,
            float w,
            float h,
            InventoryService inventory,
            ItemDefCatalog catalog,
            FishingPersistenceData stats,
            Action<FishBuyerDef, FishingShopCommand> onCommand)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.Surface);
            _ui.DrawOutline(x, y, w, h, 1f, InventoryPalette.OutlineVariant);

            if (_selectedIndex < 0 || _selectedIndex >= UpgradeKinds.Length)
            {
                _selectedIndex = 0;
            }

            FishingUpgradeKind kind = UpgradeKinds[_selectedIndex];
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;
            int shopMaxLv = FishingUpgradeCatalog.GetMaxLevelForShop(isFence);
            int curLv = stats.GetUpgradeLevel(kind);
            int displayMax = Math.Max(shopMaxLv, curLv);
            bool isMax = curLv >= shopMaxLv;
            int nextLv = Math.Min(shopMaxLv, curLv + 1);
            bool dirtyOnly = !isMax && FishingUpgradeCatalog.RequiresDirtyMoneyForUpgrade(curLv);
            int cost = isMax ? 0 : FishingUpgradeCatalog.GetUpgradeCost(kind, curLv);

            const float pad = 16f;
            float innerW = w - pad * 2f;
            float cy = y + pad;

            // Header badge box.
            const float boxH = 112f;
            _ui.DrawRect(x + pad, cy, innerW, boxH, InventoryPalette.BgSolid);
            _ui.DrawOutline(x + pad, cy, innerW, boxH, 1f, InventoryPalette.OutlineVariant);

            catalog.TryGet(FishingCatalog.ItemFishingRod, out ItemDef rodDef);
            InventorySlotPainter.DrawItemIcon(_ui, rodDef, x + pad + 14f, cy + 18f, 76f, iconPath: ResolveIconPath(rodDef, catalog));

            _ui.DrawText(FishingUpgradeCatalog.UpgradeDisplayName(kind).ToUpperInvariant(), x + pad + 102f, cy + 20f, 0.25f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(FitTextCached(FishingUpgradeCatalog.TierName(kind, curLv), innerW - 114f, 0.38f, Font.ChaletComprimeCologne), x + pad + 102f, cy + 42f, 0.38f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);
            _ui.DrawText(
                $"LEVEL AKTIF: {curLv} / {displayMax}",
                x + pad + 102f,
                cy + 74f,
                0.25f,
                curLv > FishingUpgradeCatalog.MaxLegalLevel ? InventoryPalette.Accent : InventoryPalette.Success,
                Alignment.Left,
                Font.ChaletLondon);
            cy += boxH + 16f;

            if (isMax)
            {
                _ui.DrawText("STATUS: MAKSIMAL", x + pad, cy, 0.34f, InventoryPalette.Accent, Alignment.Left, Font.ChaletComprimeCologne);
                cy += 30f;
                _ui.DrawWrappedText(
                    $"Komponen ini sudah berada di level tertinggi (Lv.{curLv}): " + FishingUpgradeCatalog.TierBonusDescription(kind, curLv),
                    x + pad,
                    cy,
                    innerW,
                    0.27f,
                    InventoryPalette.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);
            }
            else
            {
                _ui.DrawText($"UPGRADE KE LV.{nextLv}: {FishingUpgradeCatalog.TierName(kind, nextLv).ToUpperInvariant()}", x + pad, cy, 0.32f, InventoryPalette.Text, Alignment.Left, Font.ChaletComprimeCologne);
                cy += 30f;

                _ui.DrawRect(x + pad, cy, innerW, 74f, InventoryPalette.BgSolid);
                _ui.DrawOutline(x + pad, cy, innerW, 74f, 1f, dirtyOnly ? InventoryPalette.Accent : InventoryPalette.Matcha);
                _ui.DrawText("EFEK BARU", x + pad + 12f, cy + 8f, 0.23f, dirtyOnly ? InventoryPalette.Accent : InventoryPalette.Success, Alignment.Left, Font.ChaletLondon);
                _ui.DrawWrappedText(FishingUpgradeCatalog.TierBonusDescription(kind, nextLv), x + pad + 12f, cy + 28f, innerW - 24f, 0.26f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
                cy += 88f;

                if (isFence)
                {
                    DrawPaymentSelector(x + pad, cy, innerW, dirtyOnly);
                }
                else
                {
                    _ui.DrawText("Pembayaran: Tunai", x + pad, cy, 0.25f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                }
            }

            // Rig summary card above button.
            float rigY = y + h - pad - 118f;
            _ui.DrawRect(x + pad, rigY, innerW, 54f, InventoryPalette.BgSolid);
            _ui.DrawOutline(x + pad, rigY, innerW, 54f, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawText("RIG AKTIF SAAT INI", x + pad + 12f, rigY + 7f, 0.22f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(
                $"Rod {stats.GetUpgradeLevel(FishingUpgradeKind.Rod)}  •  Line {stats.GetUpgradeLevel(FishingUpgradeKind.Line)}  •  Hook {stats.GetUpgradeLevel(FishingUpgradeKind.Hook)}  •  Bobber {stats.GetUpgradeLevel(FishingUpgradeKind.Bobber)}",
                x + pad + 12f,
                rigY + 26f,
                0.26f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletLondon);

            // Upgrade CTA button.
            FishingPaymentMethod activePay = dirtyOnly
                ? FishingPaymentMethod.DirtyMoney
                : (isFence ? _paymentMethod : FishingPaymentMethod.Cash);
            float btnY = y + h - pad - 52f;
            bool canAfford = !isMax && CanAfford(inventory, cost, activePay);
            string curSuffix = (dirtyOnly || isFence)
                ? (activePay == FishingPaymentMethod.DirtyMoney ? " DIRTY" : " TUNAI")
                : string.Empty;
            string btnLabel = isMax
                ? "SUDAH LEVEL MAKSIMAL"
                : $"UPGRADE LV.{curLv} -> LV.{nextLv} ({InventoryPalette.Cash(cost)}{curSuffix})";
            if (DrawActionButton(x + pad, btnY, innerW, 48f, btnLabel, enabled: canAfford, primary: true))
            {
                onCommand?.Invoke(_activeBuyer, new FishingShopCommand(
                    FishingShopActionKind.UpgradeGear,
                    upgradeKind: kind,
                    paymentMethod: activePay));
            }
        }

        private void DrawPaymentSelector(float x, float y, float w, bool dirtyOnly)
        {
            const float btnH = 34f;
            const float gap = 8f;
            float btnW = (w - gap) * 0.5f;

            string title = dirtyOnly ? "METODE BAYAR (KHUSUS DIRTY MONEY)" : "METODE BAYAR";
            _ui.DrawText(title, x, y, 0.23f, dirtyOnly ? InventoryPalette.Accent : InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            float by = y + 20f;
            bool dirtySelected = dirtyOnly || _paymentMethod == FishingPaymentMethod.DirtyMoney;
            bool cashSelected = !dirtyOnly && _paymentMethod == FishingPaymentMethod.Cash;

            // Left button: DIRTY MONEY
            bool dirtyHover = !dirtySelected && _ui.Hit(x, by, btnW, btnH);
            Color dirtyBg = dirtySelected ? InventoryPalette.SlotActive : (dirtyHover ? InventoryPalette.SlotHover : InventoryPalette.BgSolid);
            Color dirtyBorder = dirtySelected ? InventoryPalette.Accent : (dirtyHover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);
            Color dirtyFg = dirtySelected ? InventoryPalette.Accent : InventoryPalette.TextSecondary;
            _ui.DrawRect(x, by, btnW, btnH, dirtyBg);
            _ui.DrawOutline(x, by, btnW, btnH, dirtySelected ? 1.5f : 1f, dirtyBorder);
            _ui.DrawTextCenteredY("DIRTY MONEY", x + btnW * 0.5f, by, btnH, 0.25f, dirtyFg, Alignment.Center, Font.ChaletLondon);
            if (dirtyHover && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                _paymentMethod = FishingPaymentMethod.DirtyMoney;
                MinigameAudio.PlayDialClick();
            }

            // Right button: TUNAI (disabled when dirtyOnly is true)
            float cashX = x + btnW + gap;
            bool cashHover = !dirtyOnly && !cashSelected && _ui.Hit(cashX, by, btnW, btnH);
            Color cashBg = dirtyOnly
                ? InventoryPalette.ActionDisabledBg
                : (cashSelected ? InventoryPalette.SlotActive : (cashHover ? InventoryPalette.SlotHover : InventoryPalette.BgSolid));
            Color cashBorder = dirtyOnly
                ? InventoryPalette.OutlineVariant
                : (cashSelected ? InventoryPalette.Matcha : (cashHover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant));
            Color cashFg = dirtyOnly
                ? InventoryPalette.ActionDisabledFg
                : (cashSelected ? InventoryPalette.Success : InventoryPalette.TextSecondary);
            _ui.DrawRect(cashX, by, btnW, btnH, cashBg);
            _ui.DrawOutline(cashX, by, btnW, btnH, cashSelected ? 1.5f : 1f, cashBorder);
            _ui.DrawTextCenteredY("TUNAI", cashX + btnW * 0.5f, by, btnH, 0.25f, cashFg, Alignment.Center, Font.ChaletLondon);
            if (cashHover && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                _paymentMethod = FishingPaymentMethod.Cash;
                MinigameAudio.PlayDialClick();
            }
        }

        private void DrawScrollbar(float trackX, float trackY, float trackH, int visibleRows, int totalRows, int scrollRow, int maxScroll)
        {
            _ui.DrawRect(trackX, trackY, 4f, trackH, InventoryPalette.BgSolid);
            float thumbH = Math.Max(36f, trackH * (visibleRows / (float)totalRows));
            float thumbY = trackY + (trackH - thumbH) * (scrollRow / (float)maxScroll);
            _ui.DrawRect(trackX, thumbY, 4f, thumbH, InventoryPalette.Accent);
        }

        private bool DrawActionButton(float x, float y, float w, float h, string label, bool enabled, bool primary)
        {
            bool hover = enabled && _ui.Hit(x, y, w, h);
            Color bg;
            Color fg;
            Color border;

            if (!enabled)
            {
                bg = InventoryPalette.ActionDisabledBg;
                fg = InventoryPalette.ActionDisabledFg;
                border = InventoryPalette.OutlineVariant;
            }
            else if (primary)
            {
                bg = hover ? InventoryPalette.AccentHover : InventoryPalette.Accent;
                fg = InventoryPalette.OnAccent;
                border = bg;
            }
            else
            {
                bg = hover ? InventoryPalette.SlotHover : InventoryPalette.BgSolid;
                fg = InventoryPalette.Text;
                border = hover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant;
            }

            _ui.DrawRect(x, y, w, h, bg);
            _ui.DrawOutline(x, y, w, h, 1f, border);
            _ui.DrawTextCenteredY(
                FitTextCached(label, w - 16f, 0.30f, Font.ChaletComprimeCologne),
                x + w * 0.5f,
                y,
                h,
                0.30f,
                fg,
                Alignment.Center,
                Font.ChaletComprimeCologne);

            return hover && _ui.LeftJustPressed && !_waitAcceptRelease;
        }

        private void DrawNoticeToastIfActive(float cardX, float y, float cardW, long nowMs)
        {
            if (string.IsNullOrEmpty(_notice) || nowMs > _noticeUntilMs)
            {
                return;
            }

            const float toastH = 34f;
            float textW = _ui.MeasureTextWidth(_notice, 0.28f, Font.ChaletLondon);
            float toastW = Math.Min(cardW, Math.Max(220f, textW + 32f));
            float toastX = cardX + (cardW - toastW) * 0.5f;
            Color accent = _noticeIsError ? InventoryPalette.Warning : InventoryPalette.Success;

            _ui.DrawRect(toastX, y, toastW, toastH, InventoryPalette.BgSolid);
            _ui.DrawOutline(toastX, y, toastW, toastH, 1f, accent);
            _ui.DrawTextCenteredY(
                FitTextCached(_notice, toastW - 20f, 0.28f, Font.ChaletLondon),
                toastX + toastW * 0.5f,
                y,
                toastH,
                0.28f,
                accent,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private void RebuildTabData(InventoryService inventory)
        {
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;

            _carriedFish.Clear();
            for (int i = 0; i < FishingCatalog.Species.Count; i++)
            {
                FishSpeciesDef sp = FishingCatalog.Species[i];
                if (sp.IsIllegal == isFence && inventory.Inventory.GetTotalAmount(sp.ItemName) > 0)
                {
                    _carriedFish.Add(sp);
                }
            }

            _visibleBaits.Clear();
            for (int i = 0; i < AllBaitOffers.Length; i++)
            {
                BaitOffer offer = AllBaitOffers[i];
                if (isFence || !offer.IllegalOnly)
                {
                    _visibleBaits.Add(offer);
                }
            }

            int count = _activeTab == FishingShopTab.SellFish
                ? _carriedFish.Count
                : (_activeTab == FishingShopTab.BuyBait ? _visibleBaits.Count : UpgradeKinds.Length);
            if (_selectedIndex >= count)
            {
                _selectedIndex = Math.Max(0, count - 1);
            }
        }

        private static bool CanAfford(InventoryService inventory, int cost, FishingPaymentMethod paymentMethod)
        {
            if (cost <= 0) return true;
            if (paymentMethod == FishingPaymentMethod.DirtyMoney)
            {
                return inventory.Inventory.GetTotalAmount(FishingCatalog.ItemDirtyMoney) >= cost;
            }

            return inventory.GetCashTotal() >= cost;
        }
    }
}
