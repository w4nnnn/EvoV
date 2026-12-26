using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.UI;
using EvoV.UI.Kit;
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
        DirtyMoney = 1,
        BankTransfer = 2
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
    /// Dark Glass · Floating Dock Tackle Shop &amp; Black Market Fish Fence UI
    /// aligned with <c>InventoryUi</c> and <c>ShopUi</c> (DESIGN.md Section 2.4, 3, and 4):
    /// split floating top header (<c>[ESC] Kembali</c> + title + inline tab pills on left,
    /// Dirty Money + Cash readout on right), floating left catalog panel with smooth sub-pixel
    /// scrolling, and a clean borderless-section floating Inspector/Checkout panel on the right.
    /// </summary>
    internal sealed class FishingShopUi
    {
        private const float CellGap = 10f;
        private const float ScrollDampingRate = 16f;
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

        private readonly struct MarketBounds
        {
            public readonly float ScreenW;
            public readonly InventoryUiLayout.RectF HeaderLeft;
            public readonly InventoryUiLayout.RectF HeaderRight;
            public readonly InventoryUiLayout.RectF GridPanel;
            public readonly InventoryUiLayout.RectF GridHeader;
            public readonly InventoryUiLayout.RectF GridViewport;
            public readonly InventoryUiLayout.RectF ScrollTrack;
            public readonly InventoryUiLayout.RectF DetailPanel;

            public MarketBounds(
                float screenW,
                InventoryUiLayout.RectF headerLeft,
                InventoryUiLayout.RectF headerRight,
                InventoryUiLayout.RectF gridPanel,
                InventoryUiLayout.RectF gridHeader,
                InventoryUiLayout.RectF gridViewport,
                InventoryUiLayout.RectF scrollTrack,
                InventoryUiLayout.RectF detailPanel)
            {
                ScreenW = screenW;
                HeaderLeft = headerLeft;
                HeaderRight = headerRight;
                GridPanel = gridPanel;
                GridHeader = gridHeader;
                GridViewport = gridViewport;
                ScrollTrack = scrollTrack;
                DetailPanel = detailPanel;
            }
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

        private static readonly int[] BaitPresets = { 1, 5, 10, 20 };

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
        private readonly List<BaitOffer> _visibleBaits = new List<BaitOffer>(5);
        private readonly Dictionary<string, string> _iconPathCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<FitTextKey, string> _fittedTextCache = new Dictionary<FitTextKey, string>(64);

        private string _cachedCatalogPath;
        private string _cachedCursorPath;
        private FishBuyerDef _activeBuyer;
        private FishingShopTab _activeTab = FishingShopTab.SellFish;
        private int _selectedIndex;
        private float _targetScrollRow;
        private float _currentScrollRow;
        private int _lastScrollFrameMs;
        private bool _draggingScrollbar;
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
            ResetScroll();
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
            _draggingScrollbar = false;
            _fittedTextCache.Clear();
            _ui.FlushAllTrackedSprites();
            _ui.ResetInputState();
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
            Action<FishBuyerDef, FishingShopCommand> onCommand,
            int bankBalance = 0)
        {
            if (_activeBuyer == null || inventory == null || catalog == null || stats == null)
            {
                return;
            }

            int safeBankBalance = Math.Max(0, bankBalance);
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate)
                || EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendCancel))
            {
                Close();
                return;
            }

            RebuildTabData(inventory);

            MarketBounds layout = ComputeMarketBounds(GameScreen.AspectRatio);
            UiKit.Backdrop(_ui, layout.ScreenW);

            if (DrawHeader(layout.HeaderLeft, layout.HeaderRight, inventory, safeBankBalance))
            {
                return;
            }

            switch (_activeTab)
            {
                case FishingShopTab.SellFish:
                    DrawSellFishGrid(layout, inventory, catalog);
                    DrawSellFishDetail(layout.DetailPanel, inventory, catalog, stats, onCommand);
                    break;
                case FishingShopTab.BuyBait:
                    DrawBaitGrid(layout, inventory, catalog);
                    DrawBaitDetail(layout.DetailPanel, inventory, catalog, safeBankBalance, onCommand);
                    break;
                default:
                    DrawUpgradeGrid(layout, catalog, stats);
                    DrawUpgradeDetail(layout.DetailPanel, inventory, catalog, stats, safeBankBalance, onCommand);
                    break;
            }

            float toastWidth = layout.HeaderRight.Right - layout.HeaderLeft.X;
            DrawNoticeToastIfActive(layout.HeaderLeft.X, layout.GridPanel.Bottom + 14f, toastWidth, nowMs);

            _ui.DrawCursorOverlay(ResolveCursorPath(catalog));
            _ui.FlushStaleSprites();
        }

        private static MarketBounds ComputeMarketBounds(float aspectRatio)
        {
            float screenW = InventoryUiLayout.NormalizeScreenWidth(aspectRatio);

            const float headerH = 50f;
            const float panelGap = 16f;
            const float panelPad = 16f;
            const float subHeaderH = 30f;
            const float scrollGap = 8f;
            const float scrollW = 5f;
            const float mainPanelH = 560f;

            float totalW = Math.Min(1160f, Math.Max(780f, screenW - 64f));
            float leftPanelW = (float)Math.Floor((totalW - panelGap) * 0.655f);
            float rightPanelW = totalW - panelGap - leftPanelW;

            float totalH = headerH + panelGap + mainPanelH;
            float startX = Math.Max(20f, (float)Math.Floor((screenW - totalW) * 0.5f));
            float startY = Math.Max(20f, (float)Math.Floor((1080f - totalH) * 0.5f));

            var headerLeft = new InventoryUiLayout.RectF(startX, startY, leftPanelW, headerH);
            var headerRight = new InventoryUiLayout.RectF(startX + leftPanelW + panelGap, startY, rightPanelW, headerH);

            float mainY = startY + headerH + panelGap;
            var gridPanel = new InventoryUiLayout.RectF(startX, mainY, leftPanelW, mainPanelH);
            var detailPanel = new InventoryUiLayout.RectF(startX + leftPanelW + panelGap, mainY, rightPanelW, mainPanelH);

            float innerX = startX + panelPad;
            float innerW = leftPanelW - panelPad * 2f;
            var gridHeader = new InventoryUiLayout.RectF(innerX, mainY + 12f, innerW, subHeaderH);

            float vpY = mainY + 12f + subHeaderH + 4f;
            float vpW = innerW - scrollGap - scrollW;
            float vpH = gridPanel.Bottom - panelPad - vpY;
            var gridViewport = new InventoryUiLayout.RectF(innerX, vpY, vpW, vpH);
            var scrollTrack = new InventoryUiLayout.RectF(gridViewport.Right + scrollGap, vpY, scrollW, vpH);

            return new MarketBounds(screenW, headerLeft, headerRight, gridPanel, gridHeader, gridViewport, scrollTrack, detailPanel);
        }

        private bool DrawHeader(InventoryUiLayout.RectF left, InventoryUiLayout.RectF right, InventoryService inventory, int bankBalance)
        {
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;

            // Left floating glass header: [ESC] Kembali + Title + Inline Tab Pills.
            InventoryPalette.DrawGlassPanel(_ui, left.X, left.Y, left.W, left.H);

            const float backBtnH = 32f;
            float backBtnY = left.Y + (left.H - backBtnH) * 0.5f;
            if (UiKit.BackButton(_ui, left.X + 10f, backBtnY, backBtnH, out float backW, allowClick: !_waitAcceptRelease))
            {
                Close();
                return true;
            }

            float divX = left.X + 10f + backW + 6f;
            _ui.DrawRect(divX, left.Y + (left.H - 22f) * 0.5f, 1f, 22f, UiColors.Divider);

            const float pillH = 28f;
            const float pillGap = 6f;
            float pillY = left.Y + (left.H - pillH) * 0.5f;
            float totalTabsW = 0f;
            float[] tabWidths = new float[Tabs.Length];
            for (int i = 0; i < Tabs.Length; i++)
            {
                string label = ShortTabLabel(Tabs[i], isFence);
                float tw = _ui.MeasureTextWidth(label, 0.20f, Font.ChaletLondon);
                tabWidths[i] = Math.Max(64f, tw + 18f);
                totalTabsW += tabWidths[i] + (i > 0 ? pillGap : 0f);
            }

            float tabsStartX = left.Right - 14f - totalTabsW;
            float titleX = divX + 12f;
            float titleMaxW = Math.Max(100f, tabsStartX - titleX - 12f);

            string rawTitle = !string.IsNullOrWhiteSpace(_activeBuyer.Name)
                ? _activeBuyer.Name.ToUpperInvariant()
                : (isFence ? "BLACK MARKET" : "FISH MARKET");
            string fittedTitle = FitTextCached(rawTitle, titleMaxW, 0.35f, Font.ChaletComprimeCologne);
            _ui.DrawTextCenteredY(fittedTitle, titleX, left.Y, left.H, 0.35f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float tabX = tabsStartX;
            for (int i = 0; i < Tabs.Length; i++)
            {
                FishingShopTab tab = Tabs[i];
                string label = ShortTabLabel(tab, isFence);
                float tw = tabWidths[i];
                bool active = _activeTab == tab;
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
                _ui.DrawTextCenteredY(label, tabX + tw * 0.5f, pillY, pillH, 0.20f, pillFg, Alignment.Center, Font.ChaletLondon);

                if (hovered && _ui.LeftJustPressed && !_waitAcceptRelease && !active)
                {
                    _activeTab = tab;
                    _selectedIndex = 0;
                    ResetScroll();
                    _baitQuantity = 5;
                    MinigameAudio.PlayDialClick();
                }

                tabX += tw + pillGap;
            }

            // Right floating glass header:
            // - Legal Fish Market: BANK | TUNAI
            // - Black Market Fence: DIRTY MONEY | TUNAI (bank transfers unavailable)
            InventoryPalette.DrawGlassPanel(_ui, right.X, right.Y, right.W, right.H);

            int cash = inventory.GetCashTotal();
            float midX = right.X + right.W * 0.5f;
            _ui.DrawRect(midX, right.Y + (right.H - 24f) * 0.5f, 1f, 24f, UiColors.Divider);

            float leftColX = right.X + 14f;
            if (isFence)
            {
                int dirty = inventory.Inventory.GetTotalAmount(FishingCatalog.ItemDirtyMoney);
                _ui.DrawText("DIRTY MONEY", leftColX, right.Y + 7f, 0.16f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(InventoryPalette.Cash(dirty), leftColX, right.Y + 23f, 0.24f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);
            }
            else
            {
                bool bankActive = _paymentMethod == FishingPaymentMethod.BankTransfer;
                _ui.DrawText("BANK", leftColX, right.Y + 7f, 0.16f, bankActive ? UiColors.Accent : UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(InventoryPalette.Cash(bankBalance), leftColX, right.Y + 23f, 0.24f, bankActive ? UiColors.Accent : UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            }

            float cashRightX = right.Right - 14f;
            _ui.DrawText("TUNAI", cashRightX, right.Y + 7f, 0.16f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _ui.DrawText(InventoryPalette.Cash(cash), cashRightX, right.Y + 23f, 0.24f, UiColors.Success, Alignment.Right, Font.ChaletLondon);

            return false;
        }

        private void DrawGridSubHeader(InventoryUiLayout.RectF header, string leftLabel, string rightLabel)
        {
            _ui.DrawTextCenteredY(leftLabel, header.X, header.Y, header.H - 2f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawTextCenteredY(rightLabel, header.Right, header.Y, header.H - 2f, 0.19f, UiColors.TextSecondary, Alignment.Right, Font.ChaletLondon);
            _ui.DrawRect(header.X, header.Bottom - 2f, header.W, 1f, UiColors.Divider);
        }

        private void DrawSellFishGrid(MarketBounds layout, InventoryService inventory, ItemDefCatalog catalog)
        {
            InventoryPalette.DrawGlassPanel(_ui, layout.GridPanel.X, layout.GridPanel.Y, layout.GridPanel.W, layout.GridPanel.H);

            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;
            int totalFishCount = 0;
            for (int i = 0; i < _carriedFish.Count; i++)
            {
                totalFishCount += inventory.Inventory.GetTotalAmount(_carriedFish[i].ItemName);
            }

            DrawGridSubHeader(
                layout.GridHeader,
                isFence ? "TANGKAPAN ILEGAL DI TAS" : "TANGKAPAN LEGAL DI TAS",
                $"{_carriedFish.Count} SPESIES  |  {totalFishCount} EKOR");

            InventoryUiLayout.RectF vp = layout.GridViewport;
            if (_carriedFish.Count == 0)
            {
                string emptyMsg = isFence
                    ? "Tidak ada ikan dilindungi (Stingray / Sea Turtle / Hiu) di tas."
                    : "Tidak ada ikan legal di tas. Memancing dulu di pinggir air.";
                _ui.DrawTextCenteredY(emptyMsg, vp.X + vp.W * 0.5f, vp.Y, vp.H, 0.25f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
                return;
            }

            const int cols = 3;
            const int visibleRows = 2;
            int totalRows = (_carriedFish.Count + cols - 1) / cols;
            int maxScroll = Math.Max(0, totalRows - visibleRows);
            StepGridScroll(layout.GridPanel, maxScroll);

            float cellW = (float)Math.Floor((vp.W - CellGap * (cols - 1)) / cols);
            float cellH = (float)Math.Floor((vp.H - CellGap * (visibleRows - 1)) / visibleRows);
            float rowPitch = cellH + CellGap;
            float clipTop = vp.Y;
            float clipBottom = vp.Bottom;

            int firstRow = Math.Max(0, (int)Math.Floor(_currentScrollRow));
            int lastRow = Math.Min(totalRows - 1, (int)Math.Ceiling(_currentScrollRow + visibleRows));

            for (int row = firstRow; row <= lastRow; row++)
            {
                float sy = clipTop + (row - _currentScrollRow) * rowPitch;
                InventoryUiLayout.ComputeClippedRowVisuals(
                    sy,
                    cellH,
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
                    int idx = row * cols + col;
                    if (idx >= _carriedFish.Count)
                    {
                        continue;
                    }

                    FishSpeciesDef sp = _carriedFish[idx];
                    catalog.TryGet(sp.ItemName, out ItemDef def);
                    int qty = inventory.Inventory.GetTotalAmount(sp.ItemName);

                    float sx = vp.X + col * (cellW + CellGap);
                    bool selected = idx == _selectedIndex;
                    bool hover = drawContent && _ui.Hit(sx, cy, cellW, ch);

                    Color bg = ScaleAlpha(
                        selected ? InventoryPalette.SlotActive : (hover ? InventoryPalette.SlotHover : UiColors.GlassSlotBg),
                        rowAlpha);
                    Color border = ScaleAlpha(
                        selected ? InventoryPalette.Accent : (hover ? UiColors.GlassBorderHover : UiColors.GlassBorder),
                        rowAlpha);

                    _ui.DrawRect(sx, cy, cellW, ch, bg);
                    if (ch > 4f)
                    {
                        _ui.DrawOutline(sx, cy, cellW, ch, selected ? 2f : 1f, border);
                    }

                    if (!drawContent)
                    {
                        continue;
                    }

                    // Top-left: quantity badge.
                    if (sy + 8f >= clipTop && sy + 28f <= clipBottom)
                    {
                        string qtyTag = "x" + qty.ToString(CultureInfo.InvariantCulture);
                        float qw = Math.Max(32f, _ui.MeasureTextWidth(qtyTag, 0.20f, Font.ChaletLondon) + 12f);
                        _ui.DrawRect(sx + 8f, sy + 8f, qw, 20f, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawTextCenteredY(qtyTag, sx + 8f + qw * 0.5f, sy + 8f, 20f, 0.20f, ScaleAlpha(UiColors.TextSecondary, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    // Top-right: unit price badge.
                    if (sy + 8f >= clipTop && sy + 28f <= clipBottom)
                    {
                        string priceTag = InventoryPalette.Cash(sp.SellPrice);
                        float pw = Math.Max(44f, _ui.MeasureTextWidth(priceTag, 0.21f, Font.ChaletLondon) + 12f);
                        _ui.DrawRect(sx + cellW - pw - 8f, sy + 8f, pw, 20f, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawTextCenteredY(priceTag, sx + cellW - 8f - pw * 0.5f, sy + 8f, 20f, 0.21f, ScaleAlpha(sp.IsIllegal ? UiColors.Accent : UiColors.Success, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    // Center fish icon with edge shrink-out.
                    float iconZoneY = sy + 30f;
                    float iconZoneH = Math.Max(48f, cellH - 84f);
                    float visZoneTop = Math.Max(iconZoneY, clipTop);
                    float visZoneBot = Math.Min(iconZoneY + iconZoneH, clipBottom);
                    float visZoneH = Math.Max(0f, visZoneBot - visZoneTop);
                    if (InventoryUiLayout.ComputeClippedIconBox(
                        sx + (cellW - iconZoneH) * 0.5f,
                        iconZoneY,
                        iconZoneH,
                        visZoneTop,
                        visZoneH,
                        0.76f,
                        out float iconX,
                        out float iconY,
                        out float iconSize,
                        out float iconAlpha))
                    {
                        string iconPath = ResolveIconPath(def, catalog);
                        InventorySlotPainter.DrawItemIcon(_ui, def, iconX, iconY, iconSize, ScaleAlpha(InventoryPalette.White, rowAlpha * iconAlpha), iconPath);
                    }

                    // Name + subtotal.
                    float nameY = sy + cellH - 46f;
                    if (nameY >= clipTop && nameY + 38f <= clipBottom)
                    {
                        _ui.DrawText(
                            FitTextCached(sp.Label, cellW - 16f, 0.24f, Font.ChaletLondon),
                            sx + cellW * 0.5f,
                            nameY,
                            0.24f,
                            ScaleAlpha(UiColors.Text, rowAlpha),
                            Alignment.Center,
                            Font.ChaletLondon);
                        _ui.DrawText(
                            "Total: " + InventoryPalette.Cash(sp.SellPrice * qty),
                            sx + cellW * 0.5f,
                            sy + cellH - 24f,
                            0.20f,
                            ScaleAlpha(sp.IsIllegal ? UiColors.Accent : UiColors.Success, rowAlpha),
                            Alignment.Center,
                            Font.ChaletLondon);
                    }

                    if (hover && _ui.LeftJustPressed && !_waitAcceptRelease)
                    {
                        _selectedIndex = idx;
                        MinigameAudio.PlayDialClick();
                    }
                }
            }

            DrawScrollbar(layout.ScrollTrack, _currentScrollRow, totalRows, visibleRows, maxScroll);
        }

        private void DrawSellFishDetail(
            InventoryUiLayout.RectF panel,
            InventoryService inventory,
            ItemDefCatalog catalog,
            FishingPersistenceData stats,
            Action<FishBuyerDef, FishingShopCommand> onCommand)
        {
            InventoryPalette.DrawGlassPanel(_ui, panel.X, panel.Y, panel.W, panel.H);

            const float pad = 16f;
            float innerX = panel.X + pad;
            float innerW = panel.W - pad * 2f;
            float curY = panel.Y + pad;
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;

            FishingSaleCalculator.PreviewSale(inventory.Inventory, _activeBuyer.Kind, out int totalCount, out int totalPayout, stats);

            const float allBtnH = 44f;
            float allBtnY = panel.Bottom - pad - allBtnH;
            const float singleBtnH = 38f;
            float singleBtnY = allBtnY - 8f - singleBtnH;

            FishingPaymentMethod activeSellPay = isFence
                ? FishingPaymentMethod.DirtyMoney
                : (_paymentMethod == FishingPaymentMethod.BankTransfer ? FishingPaymentMethod.BankTransfer : FishingPaymentMethod.Cash);
            float contentBottomY = singleBtnY - 10f;
            if (!isFence)
            {
                float payY = singleBtnY - 56f;
                DrawLegalPaymentSelector(innerX, payY, innerW, "TERIMA PEMBAYARAN VIA");
                contentBottomY = payY - 10f;
            }

            if (_carriedFish.Count > 0 && _selectedIndex >= 0 && _selectedIndex < _carriedFish.Count)
            {
                FishSpeciesDef sp = _carriedFish[_selectedIndex];
                catalog.TryGet(sp.ItemName, out ItemDef def);
                int qty = inventory.Inventory.GetTotalAmount(sp.ItemName);
                int trophyCount = stats != null ? Math.Min(qty, stats.GetTrophyCount(sp.ItemName)) : 0;
                int singlePayout = qty * sp.SellPrice + trophyCount * FishingSaleCalculator.GetTrophyUnitBonus(sp);

                // Plain uppercase category text + borderless qty pill.
                string catLabel = sp.IsIllegal
                    ? "ILEGAL - DIRTY MONEY"
                    : (activeSellPay == FishingPaymentMethod.BankTransfer ? "LEGAL - TRANSFER BANK" : "LEGAL - TUNAI");
                _ui.DrawText(catLabel, innerX, curY + 2f, 0.19f, sp.IsIllegal || activeSellPay == FishingPaymentMethod.BankTransfer ? UiColors.Accent : UiColors.Success, Alignment.Left, Font.ChaletLondon);

                string qtyPill = "x" + qty.ToString(CultureInfo.InvariantCulture);
                float qpW = Math.Max(36f, _ui.MeasureTextWidth(qtyPill, 0.20f, Font.ChaletLondon) + 12f);
                _ui.DrawRect(innerX + innerW - qpW, curY, qpW, 20f, UiColors.BgSolid);
                _ui.DrawTextCenteredY(qtyPill, innerX + innerW - qpW * 0.5f, curY, 20f, 0.20f, UiColors.TextSecondary, Alignment.Center, Font.ChaletLondon);
                curY += 22f;

                _ui.DrawText(FitTextCached(sp.Label, innerW, 0.42f, Font.ChaletComprimeCologne), innerX, curY, 0.42f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
                curY += 32f;

                // Borderless hero preview surface.
                const float previewH = 104f;
                _ui.DrawRect(innerX, curY, innerW, previewH, UiColors.BgSolid);
                const float bigIcon = 78f;
                string iconPath = ResolveIconPath(def, catalog);
                InventorySlotPainter.DrawItemIcon(_ui, def, innerX + (innerW - bigIcon) * 0.5f, curY + (previewH - bigIcon) * 0.5f, bigIcon, iconPath: iconPath);
                curY += previewH + 10f;

                // Single borderless 3-column stat strip with vertical hairlines.
                const float statH = 46f;
                _ui.DrawRect(innerX, curY, innerW, statH, UiColors.BgSolid);
                float colW = innerW / 3f;
                DrawStatColumn(innerX, curY, colW, statH, "HARGA", InventoryPalette.Cash(sp.SellPrice), UiColors.Text);
                _ui.DrawRect(innerX + colW, curY + 8f, 1f, statH - 16f, UiColors.Divider);
                DrawStatColumn(innerX + colW, curY, colW, statH, "TROPHY", trophyCount > 0 ? $"{trophyCount} (+40%)" : "-", trophyCount > 0 ? UiColors.Accent : UiColors.TextSecondary);
                _ui.DrawRect(innerX + colW * 2f, curY + 8f, 1f, statH - 16f, UiColors.Divider);
                DrawStatColumn(innerX + colW * 2f, curY, colW, statH, "TOTAL", InventoryPalette.Cash(singlePayout), sp.IsIllegal ? UiColors.Accent : UiColors.Success);
                curY += statH + 10f;

                // Borderless recessed description zone.
                float descH = Math.Max(46f, contentBottomY - curY);
                _ui.DrawRect(innerX, curY, innerW, descH, UiColors.BgSolid);
                string desc = def != null && !string.IsNullOrWhiteSpace(def.Description)
                    ? def.Description
                    : "Hasil tangkapan segar siap jual.";
                _ui.DrawWrappedText(desc, innerX + 12f, curY + 10f, innerW - 24f, 0.21f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

                // Single-species sell secondary button.
                if (DrawSecondaryButton(
                    innerX,
                    singleBtnY,
                    innerW,
                    singleBtnH,
                    $"JUAL {qty}x {sp.Label.ToUpperInvariant()} (+{InventoryPalette.Cash(singlePayout)})",
                    enabled: qty > 0))
                {
                    onCommand?.Invoke(_activeBuyer, new FishingShopCommand(
                        FishingShopActionKind.SellSingleSpecies,
                        itemName: sp.ItemName,
                        quantity: qty,
                        unitPrice: sp.SellPrice,
                        paymentMethod: activeSellPay));
                }
            }
            else
            {
                _ui.DrawText("STATISTIK PEMANCING", innerX, curY + 2f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                curY += 22f;
                _ui.DrawText("RINGKASAN TANGKAPAN", innerX, curY, 0.40f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
                curY += 36f;

                const float statH = 52f;
                _ui.DrawRect(innerX, curY, innerW, statH, UiColors.BgSolid);
                float colW = innerW / 3f;
                DrawStatColumn(innerX, curY, colW, statH, "TOTAL", stats.TotalCaught.ToString(CultureInfo.InvariantCulture), UiColors.Text);
                _ui.DrawRect(innerX + colW, curY + 8f, 1f, statH - 16f, UiColors.Divider);
                DrawStatColumn(innerX + colW, curY, colW, statH, "LEGAL", stats.LegalCaught.ToString(CultureInfo.InvariantCulture), UiColors.Success);
                _ui.DrawRect(innerX + colW * 2f, curY + 8f, 1f, statH - 16f, UiColors.Divider);
                DrawStatColumn(innerX + colW * 2f, curY, colW, statH, "ILEGAL", stats.IllegalCaught.ToString(CultureInfo.InvariantCulture), UiColors.Accent);
                curY += statH + 12f;

                float infoH = Math.Max(70f, contentBottomY - curY);
                _ui.DrawRect(innerX, curY, innerW, infoH, UiColors.BgSolid);
                string rec = stats.TotalCaught > 0
                    ? $"Rekor Terberat: {stats.HeaviestCatchName} ({stats.HeaviestCatchKg.ToString("0.0", CultureInfo.InvariantCulture)} kg)\n\nBawa hasil tangkapan ke sini untuk dijual."
                    : "Belum ada catatan tangkapan. Pergi ke pinggir air dengan Fishing Rod dan Umpan.";
                _ui.DrawWrappedText(rec, innerX + 12f, curY + 12f, innerW - 24f, 0.22f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            }

            // Sell All primary CTA at bottom.
            string curLabel = isFence
                ? "DIRTY"
                : (activeSellPay == FishingPaymentMethod.BankTransfer ? "BANK" : "TUNAI");
            string allLabel = totalCount > 0
                ? $"JUAL SEMUA ({totalCount} EKOR  + {InventoryPalette.Cash(totalPayout)} {curLabel})"
                : "TIDAK ADA IKAN UNTUK DIJUAL";
            if (DrawPrimaryButton(innerX, allBtnY, innerW, allBtnH, allLabel, enabled: totalCount > 0))
            {
                onCommand?.Invoke(_activeBuyer, new FishingShopCommand(
                    FishingShopActionKind.SellAllFish,
                    paymentMethod: activeSellPay));
            }
        }

        private void DrawBaitGrid(MarketBounds layout, InventoryService inventory, ItemDefCatalog catalog)
        {
            InventoryPalette.DrawGlassPanel(_ui, layout.GridPanel.X, layout.GridPanel.Y, layout.GridPanel.W, layout.GridPanel.H);

            DrawGridSubHeader(
                layout.GridHeader,
                "KATALOG UMPAN",
                $"{_visibleBaits.Count} JENIS TERSEDIA");

            InventoryUiLayout.RectF vp = layout.GridViewport;
            const int cols = 2;
            const int visibleRows = 2;
            int totalRows = (_visibleBaits.Count + cols - 1) / cols;
            int maxScroll = Math.Max(0, totalRows - visibleRows);
            StepGridScroll(layout.GridPanel, maxScroll);

            float cellW = (float)Math.Floor((vp.W - CellGap * (cols - 1)) / cols);
            float cellH = (float)Math.Floor((vp.H - CellGap * (visibleRows - 1)) / visibleRows);
            float rowPitch = cellH + CellGap;
            float clipTop = vp.Y;
            float clipBottom = vp.Bottom;

            int firstRow = Math.Max(0, (int)Math.Floor(_currentScrollRow));
            int lastRow = Math.Min(totalRows - 1, (int)Math.Ceiling(_currentScrollRow + visibleRows));

            for (int row = firstRow; row <= lastRow; row++)
            {
                float sy = clipTop + (row - _currentScrollRow) * rowPitch;
                InventoryUiLayout.ComputeClippedRowVisuals(
                    sy,
                    cellH,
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
                    int idx = row * cols + col;
                    if (idx >= _visibleBaits.Count)
                    {
                        continue;
                    }

                    BaitOffer offer = _visibleBaits[idx];
                    catalog.TryGet(offer.ItemName, out ItemDef def);
                    int owned = inventory.Inventory.GetTotalAmount(offer.ItemName);

                    float sx = vp.X + col * (cellW + CellGap);
                    bool selected = idx == _selectedIndex;
                    bool hover = drawContent && _ui.Hit(sx, cy, cellW, ch);

                    Color bg = ScaleAlpha(
                        selected ? InventoryPalette.SlotActive : (hover ? InventoryPalette.SlotHover : UiColors.GlassSlotBg),
                        rowAlpha);
                    Color border = ScaleAlpha(
                        selected ? InventoryPalette.Accent : (hover ? UiColors.GlassBorderHover : UiColors.GlassBorder),
                        rowAlpha);

                    _ui.DrawRect(sx, cy, cellW, ch, bg);
                    if (ch > 4f)
                    {
                        _ui.DrawOutline(sx, cy, cellW, ch, selected ? 2f : 1f, border);
                    }

                    if (!drawContent)
                    {
                        continue;
                    }

                    if (owned > 0 && sy + 8f >= clipTop && sy + 28f <= clipBottom)
                    {
                        string ownedTag = "x" + owned.ToString(CultureInfo.InvariantCulture);
                        float ow = Math.Max(32f, _ui.MeasureTextWidth(ownedTag, 0.20f, Font.ChaletLondon) + 12f);
                        _ui.DrawRect(sx + 8f, sy + 8f, ow, 20f, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawTextCenteredY(ownedTag, sx + 8f + ow * 0.5f, sy + 8f, 20f, 0.20f, ScaleAlpha(UiColors.TextSecondary, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    if (sy + 8f >= clipTop && sy + 28f <= clipBottom)
                    {
                        string priceTag = InventoryPalette.Cash(offer.UnitPrice) + "/pcs";
                        float pw = Math.Max(58f, _ui.MeasureTextWidth(priceTag, 0.21f, Font.ChaletLondon) + 12f);
                        _ui.DrawRect(sx + cellW - pw - 8f, sy + 8f, pw, 20f, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawTextCenteredY(priceTag, sx + cellW - 8f - pw * 0.5f, sy + 8f, 20f, 0.21f, ScaleAlpha(offer.IllegalOnly ? UiColors.Accent : UiColors.Success, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    float iconZoneY = sy + 30f;
                    float iconZoneH = Math.Max(56f, cellH - 92f);
                    float visZoneTop = Math.Max(iconZoneY, clipTop);
                    float visZoneBot = Math.Min(iconZoneY + iconZoneH, clipBottom);
                    float visZoneH = Math.Max(0f, visZoneBot - visZoneTop);
                    if (InventoryUiLayout.ComputeClippedIconBox(
                        sx + (cellW - iconZoneH) * 0.5f,
                        iconZoneY,
                        iconZoneH,
                        visZoneTop,
                        visZoneH,
                        0.76f,
                        out float iconX,
                        out float iconY,
                        out float iconSize,
                        out float iconAlpha))
                    {
                        string iconPath = ResolveIconPath(def, catalog);
                        InventorySlotPainter.DrawItemIcon(_ui, def, iconX, iconY, iconSize, ScaleAlpha(InventoryPalette.White, rowAlpha * iconAlpha), iconPath);
                    }

                    float nameY = sy + cellH - 50f;
                    if (nameY >= clipTop && nameY + 42f <= clipBottom)
                    {
                        _ui.DrawText(
                            FitTextCached(offer.Label, cellW - 18f, 0.29f, Font.ChaletComprimeCologne),
                            sx + cellW * 0.5f,
                            nameY,
                            0.29f,
                            ScaleAlpha(UiColors.Text, rowAlpha),
                            Alignment.Center,
                            Font.ChaletComprimeCologne);
                        _ui.DrawText(
                            offer.IllegalOnly ? "KHUSUS BLACK MARKET" : "TERSEDIA DI FISH MARKET",
                            sx + cellW * 0.5f,
                            sy + cellH - 25f,
                            0.19f,
                            ScaleAlpha(offer.IllegalOnly ? UiColors.Accent : UiColors.TextMuted, rowAlpha),
                            Alignment.Center,
                            Font.ChaletLondon);
                    }

                    if (hover && _ui.LeftJustPressed && !_waitAcceptRelease)
                    {
                        _selectedIndex = idx;
                        MinigameAudio.PlayDialClick();
                    }
                }
            }

            DrawScrollbar(layout.ScrollTrack, _currentScrollRow, totalRows, visibleRows, maxScroll);
        }

        private void DrawBaitDetail(
            InventoryUiLayout.RectF panel,
            InventoryService inventory,
            ItemDefCatalog catalog,
            int bankBalance,
            Action<FishBuyerDef, FishingShopCommand> onCommand)
        {
            InventoryPalette.DrawGlassPanel(_ui, panel.X, panel.Y, panel.W, panel.H);

            if (_visibleBaits.Count == 0 || _selectedIndex < 0 || _selectedIndex >= _visibleBaits.Count)
            {
                return;
            }

            BaitOffer offer = _visibleBaits[_selectedIndex];
            catalog.TryGet(offer.ItemName, out ItemDef def);
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;
            bool dirtyOnly = offer.IllegalOnly || FishingUpgradeCatalog.RequiresDirtyMoneyForBait(offer.ItemName);
            FishingPaymentMethod activePay;
            if (isFence)
            {
                activePay = dirtyOnly
                    ? FishingPaymentMethod.DirtyMoney
                    : (_paymentMethod == FishingPaymentMethod.DirtyMoney ? FishingPaymentMethod.DirtyMoney : FishingPaymentMethod.Cash);
            }
            else
            {
                activePay = _paymentMethod == FishingPaymentMethod.BankTransfer
                    ? FishingPaymentMethod.BankTransfer
                    : FishingPaymentMethod.Cash;
            }
            int owned = inventory.Inventory.GetTotalAmount(offer.ItemName);

            const float pad = 16f;
            float innerX = panel.X + pad;
            float innerW = panel.W - pad * 2f;
            float curY = panel.Y + pad;

            // Plain uppercase category text + borderless owned pill.
            string payLabel = activePay == FishingPaymentMethod.DirtyMoney
                ? "UMPAN - DIRTY MONEY"
                : (activePay == FishingPaymentMethod.BankTransfer ? "UMPAN - TRANSFER BANK" : "UMPAN - TUNAI");
            Color payColor = activePay == FishingPaymentMethod.Cash ? UiColors.Success : UiColors.Accent;
            _ui.DrawText(payLabel, innerX, curY + 2f, 0.19f, payColor, Alignment.Left, Font.ChaletLondon);

            string ownedPill = "TAS x" + owned.ToString(CultureInfo.InvariantCulture);
            float opW = Math.Max(48f, _ui.MeasureTextWidth(ownedPill, 0.19f, Font.ChaletLondon) + 12f);
            _ui.DrawRect(innerX + innerW - opW, curY, opW, 20f, UiColors.BgSolid);
            _ui.DrawTextCenteredY(ownedPill, innerX + innerW - opW * 0.5f, curY, 20f, 0.19f, UiColors.TextSecondary, Alignment.Center, Font.ChaletLondon);
            curY += 22f;

            _ui.DrawText(FitTextCached(offer.Label, innerW, 0.42f, Font.ChaletComprimeCologne), innerX, curY, 0.42f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            curY += 32f;

            // Borderless hero preview surface.
            const float previewH = 104f;
            _ui.DrawRect(innerX, curY, innerW, previewH, UiColors.BgSolid);
            const float bigIcon = 78f;
            string iconPath = ResolveIconPath(def, catalog);
            InventorySlotPainter.DrawItemIcon(_ui, def, innerX + (innerW - bigIcon) * 0.5f, curY + (previewH - bigIcon) * 0.5f, bigIcon, iconPath: iconPath);
            curY += previewH + 10f;

            // Bottom anchors.
            const float buyBtnH = 44f;
            float buyBtnY = panel.Bottom - pad - buyBtnH;
            const float stepperH = 34f;
            float stepY = buyBtnY - 12f - stepperH;
            float stepHeaderY = stepY - 22f;
            float payY = stepHeaderY - 58f;
            if (isFence)
            {
                DrawPaymentSelector(innerX, payY, innerW, dirtyOnly);
            }
            else
            {
                DrawLegalPaymentSelector(innerX, payY, innerW, "METODE BAYAR");
            }
            float controlsTopY = payY - 10f;

            // Borderless recessed description card filling middle space cleanly.
            float descH = Math.Max(56f, controlsTopY - curY - 10f);
            _ui.DrawRect(innerX, curY, innerW, descH, UiColors.BgSolid);
            _ui.DrawText(InventoryPalette.Cash(offer.UnitPrice) + " / pcs", innerX + 12f, curY + 8f, 0.21f, payColor, Alignment.Left, Font.ChaletLondon);
            _ui.DrawWrappedText(offer.Description, innerX + 12f, curY + 28f, innerW - 24f, 0.21f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            // Quantity header + quick presets (1, 5, 10, 20).
            _ui.DrawText("JUMLAH BELI", innerX, stepHeaderY + 2f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            const float presetW = 30f;
            const float presetH = 18f;
            const float presetGap = 4f;
            float presetStartX = innerX + innerW - (presetW * BaitPresets.Length + presetGap * (BaitPresets.Length - 1));
            for (int p = 0; p < BaitPresets.Length; p++)
            {
                int val = BaitPresets[p];
                float px = presetStartX + p * (presetW + presetGap);
                bool activePreset = _baitQuantity == val;
                bool pHover = _ui.Hit(px, stepHeaderY, presetW, presetH);
                _ui.DrawRect(px, stepHeaderY, presetW, presetH, activePreset ? UiColors.AccentSoft : (pHover ? UiColors.SlotHover : UiColors.BgSolid));
                if (activePreset)
                {
                    _ui.DrawOutline(px, stepHeaderY, presetW, presetH, 1f, UiColors.Accent);
                }

                _ui.DrawTextCenteredY(
                    val.ToString(CultureInfo.InvariantCulture),
                    px + presetW * 0.5f,
                    stepHeaderY,
                    presetH,
                    0.17f,
                    activePreset ? UiColors.Accent : UiColors.TextSecondary,
                    Alignment.Center,
                    Font.ChaletLondon);
                if (pHover && _ui.LeftJustPressed && !_waitAcceptRelease)
                {
                    _baitQuantity = val;
                    MinigameAudio.PlayDialClick();
                }
            }

            // Stepper (- / qty / +).
            const float btnSize = stepperH;
            bool minusHover = _baitQuantity > 1 && _ui.Hit(innerX, stepY, btnSize, btnSize);
            _ui.DrawRect(innerX, stepY, btnSize, btnSize, minusHover ? UiColors.SlotHover : UiColors.BgSolid);
            _ui.DrawOutline(innerX, stepY, btnSize, btnSize, 1f, minusHover ? UiColors.GlassBorderHover : UiColors.GlassBorder);
            _ui.DrawTextCenteredY("-", innerX + btnSize * 0.5f, stepY, btnSize, 0.30f, _baitQuantity > 1 ? UiColors.Text : UiColors.DisabledFg, Alignment.Center, Font.ChaletLondon);
            if (minusHover && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                _baitQuantity = Math.Max(1, _baitQuantity - 1);
                MinigameAudio.PlayDialClick();
            }

            float qtyBoxX = innerX + btnSize + 8f;
            float qtyBoxW = innerW - (btnSize + 8f) * 2f;
            _ui.DrawRect(qtyBoxX, stepY, qtyBoxW, btnSize, UiColors.BgSolid);
            _ui.DrawTextCenteredY(_baitQuantity.ToString(CultureInfo.InvariantCulture) + " pcs", qtyBoxX + qtyBoxW * 0.5f, stepY, btnSize, 0.25f, UiColors.Text, Alignment.Center, Font.ChaletLondon);

            float plusX = innerX + innerW - btnSize;
            bool plusHover = _baitQuantity < 20 && _ui.Hit(plusX, stepY, btnSize, btnSize);
            _ui.DrawRect(plusX, stepY, btnSize, btnSize, plusHover ? UiColors.SlotHover : UiColors.BgSolid);
            _ui.DrawOutline(plusX, stepY, btnSize, btnSize, 1f, plusHover ? UiColors.GlassBorderHover : UiColors.GlassBorder);
            _ui.DrawTextCenteredY("+", plusX + btnSize * 0.5f, stepY, btnSize, 0.28f, _baitQuantity < 20 ? UiColors.Text : UiColors.DisabledFg, Alignment.Center, Font.ChaletLondon);
            if (plusHover && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                _baitQuantity = Math.Min(20, _baitQuantity + 1);
                MinigameAudio.PlayDialClick();
            }

            int totalCost = offer.UnitPrice * _baitQuantity;
            bool canAfford = CanAfford(inventory, totalCost, activePay, bankBalance);
            string curSuffix = activePay == FishingPaymentMethod.DirtyMoney
                ? " DIRTY"
                : (activePay == FishingPaymentMethod.BankTransfer ? " BANK" : " TUNAI");
            string buyLabel = canAfford
                ? $"BELI {_baitQuantity}x  ({InventoryPalette.Cash(totalCost)}{curSuffix})"
                : $"SALDO KURANG  ({InventoryPalette.Cash(totalCost)}{curSuffix})";
            if (DrawPrimaryButton(innerX, buyBtnY, innerW, buyBtnH, buyLabel, enabled: canAfford))
            {
                onCommand?.Invoke(_activeBuyer, new FishingShopCommand(
                    FishingShopActionKind.BuyBait,
                    itemName: offer.ItemName,
                    quantity: _baitQuantity,
                    unitPrice: offer.UnitPrice,
                    paymentMethod: activePay));
            }
        }

        private void DrawUpgradeGrid(MarketBounds layout, ItemDefCatalog catalog, FishingPersistenceData stats)
        {
            InventoryPalette.DrawGlassPanel(_ui, layout.GridPanel.X, layout.GridPanel.Y, layout.GridPanel.W, layout.GridPanel.H);

            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;
            int shopMaxLv = FishingUpgradeCatalog.GetMaxLevelForShop(isFence);
            DrawGridSubHeader(
                layout.GridHeader,
                "UPGRADE PERALATAN PANCING",
                isFence ? $"BLACK MARKET MAX LV.{shopMaxLv}" : $"LEGAL MAX LV.{shopMaxLv}");

            InventoryUiLayout.RectF vp = layout.GridViewport;
            float fullW = layout.GridHeader.W;
            const int cols = 2;
            const int rows = 2;
            float cellW = (float)Math.Floor((fullW - CellGap) / cols);
            float cellH = (float)Math.Floor((vp.H - CellGap) / rows);

            catalog.TryGet(FishingCatalog.ItemFishingRod, out ItemDef rodDef);
            string rodIcon = ResolveIconPath(rodDef, catalog);

            for (int i = 0; i < UpgradeKinds.Length; i++)
            {
                FishingUpgradeKind kind = UpgradeKinds[i];
                int curLv = stats.GetUpgradeLevel(kind);
                int displayMax = Math.Max(shopMaxLv, curLv);
                bool isMax = curLv >= shopMaxLv;
                bool dirtyOnly = !isMax && FishingUpgradeCatalog.RequiresDirtyMoneyForUpgrade(curLv);
                int cost = isMax ? 0 : FishingUpgradeCatalog.GetUpgradeCost(kind, curLv);

                int r = i / cols;
                int c = i % cols;
                float sx = vp.X + c * (cellW + CellGap);
                float sy = vp.Y + r * (cellH + CellGap);

                bool selected = i == _selectedIndex;
                bool hover = _ui.Hit(sx, sy, cellW, cellH);

                _ui.DrawRect(sx, sy, cellW, cellH, selected ? InventoryPalette.SlotActive : (hover ? InventoryPalette.SlotHover : UiColors.GlassSlotBg));
                _ui.DrawOutline(sx, sy, cellW, cellH, selected ? 2f : 1f, selected ? InventoryPalette.Accent : (hover ? UiColors.GlassBorderHover : UiColors.GlassBorder));

                // Top-left component name + top-right cost/MAX badge.
                _ui.DrawText(FishingUpgradeCatalog.UpgradeDisplayName(kind).ToUpperInvariant(), sx + 14f, sy + 12f, 0.21f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

                string badge = isMax ? "MAX" : (dirtyOnly ? InventoryPalette.Cash(cost) + " DIRTY" : InventoryPalette.Cash(cost));
                Color badgeColor = (isMax || dirtyOnly) ? UiColors.Accent : UiColors.Success;
                float badgeW = Math.Max(46f, _ui.MeasureTextWidth(badge, 0.21f, Font.ChaletLondon) + 14f);
                _ui.DrawRect(sx + cellW - badgeW - 10f, sy + 10f, badgeW, 22f, InventoryPalette.BadgeBg);
                _ui.DrawTextCenteredY(badge, sx + cellW - 10f - badgeW * 0.5f, sy + 10f, 22f, 0.21f, badgeColor, Alignment.Center, Font.ChaletLondon);

                // Icon + tier title + level.
                InventorySlotPainter.DrawItemIcon(_ui, rodDef, sx + 14f, sy + 48f, 56f, iconPath: rodIcon);
                _ui.DrawText(
                    FitTextCached(FishingUpgradeCatalog.TierName(kind, curLv), cellW - 92f, 0.34f, Font.ChaletComprimeCologne),
                    sx + 80f,
                    sy + 52f,
                    0.34f,
                    UiColors.Text,
                    Alignment.Left,
                    Font.ChaletComprimeCologne);
                _ui.DrawText(
                    $"Level {curLv} / {displayMax}",
                    sx + 80f,
                    sy + 82f,
                    0.22f,
                    curLv > FishingUpgradeCatalog.MaxLegalLevel ? UiColors.Accent : UiColors.Success,
                    Alignment.Left,
                    Font.ChaletLondon);

                // Clean segmented level bar (no heavy outlines on empty pips).
                float pipY = sy + cellH - 52f;
                const float pipGap = 6f;
                float pipW = (cellW - 28f - pipGap * (displayMax - 1)) / displayMax;
                for (int lv = 1; lv <= displayMax; lv++)
                {
                    float px = sx + 14f + (lv - 1) * (pipW + pipGap);
                    bool isContrabandPip = lv > FishingUpgradeCatalog.MaxLegalLevel;
                    Color pipCol = lv <= curLv
                        ? (isContrabandPip ? UiColors.Accent : UiColors.Success)
                        : UiColors.EmptySlot;
                    _ui.DrawRect(px, pipY, pipW, 8f, pipCol);
                }

                string nextHint = isMax
                    ? "Level maksimal tercapai"
                    : "Berikutnya: " + FishingUpgradeCatalog.TierName(kind, curLv + 1);
                _ui.DrawText(
                    FitTextCached(nextHint, cellW - 28f, 0.20f, Font.ChaletLondon),
                    sx + 14f,
                    sy + cellH - 32f,
                    0.20f,
                    UiColors.TextSecondary,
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
            InventoryUiLayout.RectF panel,
            InventoryService inventory,
            ItemDefCatalog catalog,
            FishingPersistenceData stats,
            int bankBalance,
            Action<FishBuyerDef, FishingShopCommand> onCommand)
        {
            InventoryPalette.DrawGlassPanel(_ui, panel.X, panel.Y, panel.W, panel.H);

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
            float innerX = panel.X + pad;
            float innerW = panel.W - pad * 2f;
            float curY = panel.Y + pad;

            // Plain uppercase label + borderless level pill.
            _ui.DrawText(FishingUpgradeCatalog.UpgradeDisplayName(kind).ToUpperInvariant(), innerX, curY + 2f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            string lvPill = $"LV.{curLv}/{displayMax}";
            float lpW = Math.Max(54f, _ui.MeasureTextWidth(lvPill, 0.19f, Font.ChaletLondon) + 12f);
            _ui.DrawRect(innerX + innerW - lpW, curY, lpW, 20f, UiColors.BgSolid);
            _ui.DrawTextCenteredY(lvPill, innerX + innerW - lpW * 0.5f, curY, 20f, 0.19f, curLv > FishingUpgradeCatalog.MaxLegalLevel ? UiColors.Accent : UiColors.Success, Alignment.Center, Font.ChaletLondon);
            curY += 22f;

            _ui.DrawText(FitTextCached(FishingUpgradeCatalog.TierName(kind, curLv), innerW, 0.40f, Font.ChaletComprimeCologne), innerX, curY, 0.40f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            curY += 32f;

            // Borderless compact preview strip.
            const float previewH = 84f;
            _ui.DrawRect(innerX, curY, innerW, previewH, UiColors.BgSolid);
            catalog.TryGet(FishingCatalog.ItemFishingRod, out ItemDef rodDef);
            InventorySlotPainter.DrawItemIcon(_ui, rodDef, innerX + 14f, curY + 14f, 56f, iconPath: ResolveIconPath(rodDef, catalog));
            _ui.DrawText("BONUS AKTIF", innerX + 82f, curY + 12f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawWrappedText(
                FishingUpgradeCatalog.TierBonusDescription(kind, curLv),
                innerX + 82f,
                curY + 30f,
                innerW - 94f,
                0.20f,
                UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);
            curY += previewH + 12f;

            // Bottom anchors: CTA button + borderless 4-column Rig strip.
            const float btnH = 44f;
            float btnY = panel.Bottom - pad - btnH;
            const float rigH = 48f;
            float rigY = btnY - 12f - rigH;

            // Payment selector anchor (when not max).
            float contentBottomY = rigY - 12f;
            if (!isMax)
            {
                float payY = rigY - 62f;
                if (isFence)
                {
                    DrawPaymentSelector(innerX, payY, innerW, dirtyOnly);
                }
                else
                {
                    DrawLegalPaymentSelector(innerX, payY, innerW, "METODE BAYAR");
                }
                contentBottomY = payY - 10f;
            }

            // Borderless recessed Next-Upgrade / Max-Status card.
            float nextH = Math.Max(74f, contentBottomY - curY);
            _ui.DrawRect(innerX, curY, innerW, nextH, UiColors.BgSolid);
            if (isMax)
            {
                _ui.DrawText("STATUS: MAKSIMAL", innerX + 12f, curY + 10f, 0.24f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);
                _ui.DrawWrappedText(
                    $"Komponen ini sudah berada di level tertinggi (Lv.{curLv}).",
                    innerX + 12f,
                    curY + 34f,
                    innerW - 24f,
                    0.21f,
                    UiColors.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);
            }
            else
            {
                _ui.DrawText($"UPGRADE KE LV.{nextLv}", innerX + 12f, curY + 10f, 0.18f, dirtyOnly ? UiColors.Accent : UiColors.Success, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(
                    FitTextCached(FishingUpgradeCatalog.TierName(kind, nextLv), innerW - 24f, 0.30f, Font.ChaletComprimeCologne),
                    innerX + 12f,
                    curY + 26f,
                    0.30f,
                    UiColors.Text,
                    Alignment.Left,
                    Font.ChaletComprimeCologne);
                _ui.DrawWrappedText(
                    FishingUpgradeCatalog.TierBonusDescription(kind, nextLv),
                    innerX + 12f,
                    curY + 52f,
                    innerW - 24f,
                    0.21f,
                    UiColors.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);
            }

            // Borderless 4-column Rig Summary strip with vertical hairlines.
            _ui.DrawRect(innerX, rigY, innerW, rigH, UiColors.BgSolid);
            float colW = innerW / 4f;
            DrawStatColumn(innerX, rigY, colW, rigH, "ROD", "Lv." + stats.GetUpgradeLevel(FishingUpgradeKind.Rod), UiColors.Text);
            _ui.DrawRect(innerX + colW, rigY + 8f, 1f, rigH - 16f, UiColors.Divider);
            DrawStatColumn(innerX + colW, rigY, colW, rigH, "LINE", "Lv." + stats.GetUpgradeLevel(FishingUpgradeKind.Line), UiColors.Text);
            _ui.DrawRect(innerX + colW * 2f, rigY + 8f, 1f, rigH - 16f, UiColors.Divider);
            DrawStatColumn(innerX + colW * 2f, rigY, colW, rigH, "HOOK", "Lv." + stats.GetUpgradeLevel(FishingUpgradeKind.Hook), UiColors.Text);
            _ui.DrawRect(innerX + colW * 3f, rigY + 8f, 1f, rigH - 16f, UiColors.Divider);
            DrawStatColumn(innerX + colW * 3f, rigY, colW, rigH, "BOBBER", "Lv." + stats.GetUpgradeLevel(FishingUpgradeKind.Bobber), UiColors.Text);

            // Upgrade CTA button.
            FishingPaymentMethod activePay;
            if (isFence)
            {
                activePay = dirtyOnly
                    ? FishingPaymentMethod.DirtyMoney
                    : (_paymentMethod == FishingPaymentMethod.DirtyMoney ? FishingPaymentMethod.DirtyMoney : FishingPaymentMethod.Cash);
            }
            else
            {
                activePay = _paymentMethod == FishingPaymentMethod.BankTransfer
                    ? FishingPaymentMethod.BankTransfer
                    : FishingPaymentMethod.Cash;
            }

            bool canAfford = !isMax && CanAfford(inventory, cost, activePay, bankBalance);
            string curSuffix = activePay == FishingPaymentMethod.DirtyMoney
                ? " DIRTY"
                : (activePay == FishingPaymentMethod.BankTransfer ? " BANK" : " TUNAI");
            string btnLabel = isMax
                ? "SUDAH LEVEL MAKSIMAL"
                : $"UPGRADE LV.{curLv} -> LV.{nextLv}  ({InventoryPalette.Cash(cost)}{curSuffix})";
            if (DrawPrimaryButton(innerX, btnY, innerW, btnH, btnLabel, enabled: canAfford))
            {
                onCommand?.Invoke(_activeBuyer, new FishingShopCommand(
                    FishingShopActionKind.UpgradeGear,
                    upgradeKind: kind,
                    paymentMethod: activePay));
            }
        }

        private void DrawStatColumn(float x, float y, float w, float h, string label, string value, Color valueColor)
        {
            _ui.DrawText(label, x + w * 0.5f, y + 7f, 0.16f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
            _ui.DrawText(FitTextCached(value, w - 8f, 0.22f, Font.ChaletLondon), x + w * 0.5f, y + 23f, 0.22f, valueColor, Alignment.Center, Font.ChaletLondon);
        }

        private void DrawLegalPaymentSelector(float x, float y, float w, string title)
        {
            const float btnH = 28f;
            const float gap = 8f;
            float btnW = (w - gap) * 0.5f;

            _ui.DrawText(title, x, y, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            float by = y + 18f;
            bool transferSelected = _paymentMethod == FishingPaymentMethod.BankTransfer;
            bool cashSelected = !transferSelected;

            // Left: TUNAI
            bool cashHover = !cashSelected && _ui.Hit(x, by, btnW, btnH);
            Color cashBg = cashSelected ? InventoryPalette.SlotActive : (cashHover ? UiColors.SlotHover : UiColors.BgSolid);
            Color cashBorder = cashSelected ? UiColors.Success : (cashHover ? UiColors.GlassBorderHover : UiColors.GlassBorder);
            Color cashFg = cashSelected ? UiColors.Success : UiColors.TextSecondary;
            _ui.DrawRect(x, by, btnW, btnH, cashBg);
            _ui.DrawOutline(x, by, btnW, btnH, 1f, cashBorder);
            _ui.DrawTextCenteredY("TUNAI", x + btnW * 0.5f, by, btnH, 0.19f, cashFg, Alignment.Center, Font.ChaletLondon);
            if (cashHover && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                _paymentMethod = FishingPaymentMethod.Cash;
                MinigameAudio.PlayDialClick();
            }

            // Right: TRANSFER BANK
            float bankX = x + btnW + gap;
            bool bankHover = !transferSelected && _ui.Hit(bankX, by, btnW, btnH);
            Color bankBg = transferSelected ? UiColors.AccentSoft : (bankHover ? UiColors.SlotHover : UiColors.BgSolid);
            Color bankBorder = transferSelected ? UiColors.Accent : (bankHover ? UiColors.GlassBorderHover : UiColors.GlassBorder);
            Color bankFg = transferSelected ? UiColors.Accent : UiColors.TextSecondary;
            _ui.DrawRect(bankX, by, btnW, btnH, bankBg);
            _ui.DrawOutline(bankX, by, btnW, btnH, 1f, bankBorder);
            _ui.DrawTextCenteredY("TRANSFER BANK", bankX + btnW * 0.5f, by, btnH, 0.19f, bankFg, Alignment.Center, Font.ChaletLondon);
            if (bankHover && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                _paymentMethod = FishingPaymentMethod.BankTransfer;
                MinigameAudio.PlayDialClick();
            }
        }

        private void DrawPaymentSelector(float x, float y, float w, bool dirtyOnly)
        {
            const float btnH = 30f;
            const float gap = 8f;
            float btnW = (w - gap) * 0.5f;

            string title = dirtyOnly ? "METODE BAYAR (KHUSUS DIRTY MONEY)" : "METODE BAYAR";
            _ui.DrawText(title, x, y, 0.18f, dirtyOnly ? UiColors.Accent : UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            float by = y + 18f;
            bool dirtySelected = dirtyOnly || _paymentMethod == FishingPaymentMethod.DirtyMoney;
            bool cashSelected = !dirtyOnly && _paymentMethod == FishingPaymentMethod.Cash;

            // Left: DIRTY MONEY
            bool dirtyHover = !dirtySelected && _ui.Hit(x, by, btnW, btnH);
            Color dirtyBg = dirtySelected ? UiColors.AccentSoft : (dirtyHover ? UiColors.SlotHover : UiColors.BgSolid);
            Color dirtyBorder = dirtySelected ? UiColors.Accent : (dirtyHover ? UiColors.GlassBorderHover : UiColors.GlassBorder);
            Color dirtyFg = dirtySelected ? UiColors.Accent : UiColors.TextSecondary;
            _ui.DrawRect(x, by, btnW, btnH, dirtyBg);
            _ui.DrawOutline(x, by, btnW, btnH, 1f, dirtyBorder);
            _ui.DrawTextCenteredY("DIRTY MONEY", x + btnW * 0.5f, by, btnH, 0.20f, dirtyFg, Alignment.Center, Font.ChaletLondon);
            if (dirtyHover && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                _paymentMethod = FishingPaymentMethod.DirtyMoney;
                MinigameAudio.PlayDialClick();
            }

            // Right: TUNAI
            float cashX = x + btnW + gap;
            bool cashHover = !dirtyOnly && !cashSelected && _ui.Hit(cashX, by, btnW, btnH);
            Color cashBg = dirtyOnly
                ? UiColors.DisabledBg
                : (cashSelected ? InventoryPalette.SlotActive : (cashHover ? UiColors.SlotHover : UiColors.BgSolid));
            Color cashBorder = dirtyOnly
                ? UiColors.Divider
                : (cashSelected ? UiColors.Success : (cashHover ? UiColors.GlassBorderHover : UiColors.GlassBorder));
            Color cashFg = dirtyOnly
                ? UiColors.DisabledFg
                : (cashSelected ? UiColors.Success : UiColors.TextSecondary);
            _ui.DrawRect(cashX, by, btnW, btnH, cashBg);
            _ui.DrawOutline(cashX, by, btnW, btnH, 1f, cashBorder);
            _ui.DrawTextCenteredY("TUNAI", cashX + btnW * 0.5f, by, btnH, 0.20f, cashFg, Alignment.Center, Font.ChaletLondon);
            if (cashHover && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                _paymentMethod = FishingPaymentMethod.Cash;
                MinigameAudio.PlayDialClick();
            }
        }

        private bool DrawPrimaryButton(float x, float y, float w, float h, string label, bool enabled)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled ? UiColors.DisabledBg : (hovered ? UiColors.AccentHover : UiColors.Accent);
            Color fg = !enabled ? UiColors.DisabledFg : UiColors.OnAccent;

            _ui.DrawRect(x, y, w, h, bg);
            if (!enabled)
            {
                _ui.DrawOutline(x, y, w, h, 1f, UiColors.Divider);
            }

            string fitted = FitTextCached(label, w - 16f, 0.24f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.24f, fg, Alignment.Center, Font.ChaletLondon);
            return enabled && hovered && _ui.LeftJustPressed && !_waitAcceptRelease;
        }

        private bool DrawSecondaryButton(float x, float y, float w, float h, string label, bool enabled)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled ? UiColors.DisabledBg : (hovered ? UiColors.SlotHover : UiColors.BgSolid);
            Color border = !enabled ? UiColors.Divider : (hovered ? UiColors.GlassBorderHover : UiColors.GlassBorder);
            Color fg = !enabled ? UiColors.DisabledFg : (hovered ? UiColors.Text : UiColors.TextSecondary);

            _ui.DrawRect(x, y, w, h, bg);
            _ui.DrawOutline(x, y, w, h, 1f, border);

            string fitted = FitTextCached(label, w - 16f, 0.21f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.21f, fg, Alignment.Center, Font.ChaletLondon);
            return enabled && hovered && _ui.LeftJustPressed && !_waitAcceptRelease;
        }

        private void StepGridScroll(InventoryUiLayout.RectF hitPanel, int maxScroll)
        {
            int nowMs = Game.GameTime;
            if (maxScroll > 0 && _ui.Hit(hitPanel.X, hitPanel.Y, hitPanel.W, hitPanel.H))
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

            _targetScrollRow = EvoVMath.ClampFloat(_targetScrollRow, 0f, maxScroll);
            float dtSeconds = _lastScrollFrameMs > 0
                ? EvoVMath.ClampFloat((nowMs - _lastScrollFrameMs) / 1000f, 0.001f, 0.05f)
                : (1f / 60f);
            _lastScrollFrameMs = nowMs;
            _currentScrollRow = EvoVMath.ClampFloat(
                InventoryUiLayout.StepSmoothScroll(_currentScrollRow, _targetScrollRow, dtSeconds, ScrollDampingRate),
                0f,
                maxScroll);
        }

        private void DrawScrollbar(InventoryUiLayout.RectF track, float scrollRow, int totalRows, int visibleRows, int maxScroll)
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

        private void DrawNoticeToastIfActive(float x, float y, float w, long nowMs)
        {
            if (string.IsNullOrEmpty(_notice) || nowMs > _noticeUntilMs)
            {
                return;
            }

            Color accent = _noticeIsError ? UiColors.Warning : UiColors.Success;
            UiKit.Toast(_ui, x + w * 0.5f, y, w, _notice, accent, borderColor: accent, textScale: UiType.BodyActive);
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

        private void ResetScroll()
        {
            _targetScrollRow = 0f;
            _currentScrollRow = 0f;
            _lastScrollFrameMs = 0;
            _draggingScrollbar = false;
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

        private static string ShortTabLabel(FishingShopTab tab, bool isFence)
        {
            switch (tab)
            {
                case FishingShopTab.SellFish:
                    return isFence ? "IKAN ILEGAL" : "JUAL IKAN";
                case FishingShopTab.BuyBait:
                    return "UMPAN";
                default:
                    return "UPGRADE";
            }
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

        private static bool CanAfford(InventoryService inventory, int cost, FishingPaymentMethod paymentMethod, int bankBalance)
        {
            if (cost <= 0) return true;
            if (paymentMethod == FishingPaymentMethod.DirtyMoney)
            {
                return inventory.Inventory.GetTotalAmount(FishingCatalog.ItemDirtyMoney) >= cost;
            }

            if (paymentMethod == FishingPaymentMethod.BankTransfer)
            {
                return bankBalance >= cost;
            }

            return inventory.GetCashTotal() >= cost;
        }
    }
}
