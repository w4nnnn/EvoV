using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    /// <summary>
    /// Dark Glass · Floating Dock store HUD rendered through <see cref="EvoVUiCanvas"/>:
    /// split floating top header (store title + inline category pills on left, Muatan + Tunai on right),
    /// floating 3-column modern product gallery with smooth sub-pixel scrolling and +1/+5 quick-add buttons,
    /// and a floating right Checkout &amp; Cart panel with live budget/weight simulation.
    /// </summary>
    internal sealed class ShopUi
    {
        private const int GridCols = 3;
        private const int VisibleRows = 3;
        private const float CellGap = 10f;
        private const float ScrollDampingRate = 16f;
        private const int MaxVisibleCartRows = 4;

        private static readonly ShopCategory[] Categories =
        {
            ShopCategory.All,
            ShopCategory.FoodAndDrink,
            ShopCategory.Medical,
            ShopCategory.Utility
        };

        private static readonly ShopCategory[] HospitalCategories =
        {
            ShopCategory.Medical
        };

        private sealed class CartEntry
        {
            public readonly ShopOffer Offer;
            public int Quantity;

            public CartEntry(ShopOffer offer, int quantity)
            {
                Offer = offer;
                Quantity = quantity;
            }
        }

        private readonly struct ShopBounds
        {
            public readonly float ScreenW;
            public readonly InventoryUiLayout.RectF HeaderLeft;
            public readonly InventoryUiLayout.RectF HeaderRight;
            public readonly InventoryUiLayout.RectF GridPanel;
            public readonly InventoryUiLayout.RectF GridViewport;
            public readonly InventoryUiLayout.RectF ScrollTrack;
            public readonly InventoryUiLayout.RectF CartPanel;
            public readonly float CellW;
            public readonly float CellH;

            public ShopBounds(
                float screenW,
                InventoryUiLayout.RectF headerLeft,
                InventoryUiLayout.RectF headerRight,
                InventoryUiLayout.RectF gridPanel,
                InventoryUiLayout.RectF gridViewport,
                InventoryUiLayout.RectF scrollTrack,
                InventoryUiLayout.RectF cartPanel,
                float cellW,
                float cellH)
            {
                ScreenW = screenW;
                HeaderLeft = headerLeft;
                HeaderRight = headerRight;
                GridPanel = gridPanel;
                GridViewport = gridViewport;
                ScrollTrack = scrollTrack;
                CartPanel = cartPanel;
                CellW = cellW;
                CellH = cellH;
            }
        }

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private readonly Func<bool> _isBlocked;
        private readonly Func<ShopOffer, int, ShopPaymentMethod, ShopPurchaseResult> _onPurchase;
        private readonly Action _onClose;
        private readonly Func<int> _getBankBalance;
        private readonly Func<ShopLocation, string, int> _getItemStock;
        private readonly Func<ShopLocation, string, int> _getItemCapacity;

        private readonly List<CartEntry> _cart = new List<CartEntry>();

        private ShopLocation _activeStore;
        private ShopCategory _activeCategory = ShopCategory.All;
        private ShopPaymentMethod _paymentMethod = ShopPaymentMethod.Cash;
        private List<ShopOffer> _filteredOffers = new List<ShopOffer>();
        private int _selectedIndex;
        private float _targetScrollRow;
        private float _currentScrollRow;
        private int _lastScrollFrameMs;
        private bool _draggingScrollbar;
        private bool _waitAcceptRelease;

        private string _notice = string.Empty;
        private bool _noticeIsError;
        private long _noticeUntilMs;

        public ShopUi(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<bool> isBlocked,
            Func<ShopOffer, int, ShopPaymentMethod, ShopPurchaseResult> onPurchase,
            Action onClose,
            Func<int> getBankBalance = null,
            EvoVLogger logger = null,
            Func<ShopLocation, string, int> getItemStock = null,
            Func<ShopLocation, string, int> getItemCapacity = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _isBlocked = isBlocked;
            _onPurchase = onPurchase ?? throw new ArgumentNullException(nameof(onPurchase));
            _onClose = onClose ?? throw new ArgumentNullException(nameof(onClose));
            _getBankBalance = getBankBalance;
            _logger = logger;
            _getItemStock = getItemStock;
            _getItemCapacity = getItemCapacity;
            RebuildOffers();
        }

        public void OpenForStore(ShopLocation store)
        {
            _activeStore = store;
            _activeCategory = store != null && store.Brand == ShopBrand.HospitalPharmacy
                ? ShopCategory.Medical
                : ShopCategory.All;
            _paymentMethod = ShopPaymentMethod.Cash;
            _targetScrollRow = 0f;
            _currentScrollRow = 0f;
            _lastScrollFrameMs = 0;
            _draggingScrollbar = false;
            _selectedIndex = 0;
            _cart.Clear();
            _notice = string.Empty;
            _noticeIsError = false;
            _noticeUntilMs = 0;
            _ui.ResetInputState();
            _overlaySession.ResetCache();
            _waitAcceptRelease = true;
            RebuildOffers();
        }

        public void NotifyOverlayClosed()
        {
            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(_inventory?.OverlayBridge, OverlayInventorySnapshot.ClosedJson(true));
        }

        public void ResetInputState()
        {
            _ui.ResetInputState();
            _waitAcceptRelease = true;
        }

        public void UpdateAndDraw(long nowMs)
        {
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate))
            {
                _ui.FlushAllTrackedSprites();
                _onClose();
                return;
            }

            if (_isBlocked != null && _isBlocked())
            {
                _ui.FlushAllTrackedSprites();
                _onClose();
                return;
            }

            OverlayBridgeServer bridge = _inventory?.OverlayBridge;
            if (bridge != null && bridge.HasConnectedClients)
            {
                _overlaySession.ApplyGameState(true);
                if (DrainOverlayCommands(bridge, nowMs))
                {
                    return;
                }

                float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
                int cx = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.X / screenW) * 10000f), 0, 10000);
                int cy = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.Y / 1080f) * 10000f), 0, 10000);
                bool lbtn = _ui.LeftPressed;
                bool rbtn = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorCancel);
                int wheel = _ui.ScrollUp ? 120 : (_ui.ScrollDown ? -120 : 0);

                _overlaySession.SyncState(bridge, nowMs, () => BuildOverlayStateJson(nowMs));
                _overlaySession.SyncCursor(bridge, nowMs, cx, cy, lbtn, rbtn, wheel);
                return;
            }

            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(bridge, OverlayInventorySnapshot.ClosedJson(true));

            ShopBounds layout = ComputeShopBounds(GameScreen.AspectRatio);

            UiKit.Backdrop(_ui, layout.ScreenW);

            if (DrawHeader(layout.HeaderLeft, layout.HeaderRight))
            {
                _ui.FlushAllTrackedSprites();
                return;
            }

            DrawCatalogGrid(layout);
            DrawCheckoutPanel(layout.CartPanel, nowMs);

            float toastWidth = layout.HeaderRight.Right - layout.HeaderLeft.X;
            DrawNoticeToastIfActive(layout.HeaderLeft.X, layout.GridPanel.Bottom + 14f, toastWidth, nowMs);

            _ui.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(_catalog.CatalogPath));
            _ui.FlushStaleSprites();
        }

        private static ShopBounds ComputeShopBounds(float aspectRatio)
        {
            float screenW = InventoryUiLayout.NormalizeScreenWidth(aspectRatio);

            const float headerH = 50f;
            const float panelGap = 16f;
            const float panelPad = 16f;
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
            var cartPanel = new InventoryUiLayout.RectF(startX + leftPanelW + panelGap, mainY, rightPanelW, mainPanelH);

            float viewportW = leftPanelW - panelPad * 2f - scrollGap - scrollW;
            float viewportH = mainPanelH - panelPad * 2f;
            float cellW = (float)Math.Floor((viewportW - CellGap * (GridCols - 1)) / GridCols);
            float cellH = (float)Math.Floor((viewportH - CellGap * (VisibleRows - 1)) / VisibleRows);
            float exactGridW = cellW * GridCols + CellGap * (GridCols - 1);
            float exactGridH = cellH * VisibleRows + CellGap * (VisibleRows - 1);

            float vpX = startX + panelPad;
            float vpY = mainY + (float)Math.Floor((mainPanelH - exactGridH) * 0.5f);
            var gridViewport = new InventoryUiLayout.RectF(vpX, vpY, exactGridW, exactGridH);
            var scrollTrack = new InventoryUiLayout.RectF(gridViewport.Right + scrollGap, vpY, scrollW, exactGridH);

            return new ShopBounds(screenW, headerLeft, headerRight, gridPanel, gridViewport, scrollTrack, cartPanel, cellW, cellH);
        }

        private bool DrawHeader(InventoryUiLayout.RectF left, InventoryUiLayout.RectF right)
        {
            // Left floating glass header: Back + Store Title + inline Category Pills.
            InventoryPalette.DrawGlassPanel(_ui, left.X, left.Y, left.W, left.H);

            const float backBtnH = 32f;
            float backBtnY = left.Y + (left.H - backBtnH) * 0.5f;
            if (UiKit.BackButton(_ui, left.X + 10f, backBtnY, backBtnH, out float backW, allowClick: !_waitAcceptRelease))
            {
                _onClose();
                return true;
            }

            float divX = left.X + 10f + backW + 6f;
            _ui.DrawRect(divX, left.Y + (left.H - 22f) * 0.5f, 1f, 22f, UiColors.Divider);

            ShopCategory[] activeCategories = _activeStore != null && _activeStore.Brand == ShopBrand.HospitalPharmacy
                ? HospitalCategories
                : Categories;

            const float pillH = 28f;
            const float pillGap = 6f;
            float pillY = left.Y + (left.H - pillH) * 0.5f;
            float totalTabsW = 0f;
            float[] tabWidths = new float[activeCategories.Length];
            for (int i = 0; i < activeCategories.Length; i++)
            {
                string label = ShortCategoryLabel(activeCategories[i]);
                float tw = _ui.MeasureTextWidth(label, 0.20f, Font.ChaletLondon);
                tabWidths[i] = Math.Max(52f, tw + 18f);
                totalTabsW += tabWidths[i] + (i > 0 ? pillGap : 0f);
            }

            float tabsStartX = left.Right - 14f - totalTabsW;
            float titleX = divX + 12f;
            float titleMaxW = Math.Max(100f, tabsStartX - titleX - 12f);

            string storeTitle = _activeStore != null && !string.IsNullOrWhiteSpace(_activeStore.Name)
                ? _activeStore.Name.ToUpperInvariant()
                : "24/7 SUPERMARKET";
            string fittedTitle = _ui.FitTextWithEllipsis(storeTitle, titleMaxW, 0.35f, Font.ChaletComprimeCologne);
            _ui.DrawTextCenteredY(fittedTitle, titleX, left.Y, left.H, 0.35f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float tabX = tabsStartX;
            for (int i = 0; i < activeCategories.Length; i++)
            {
                ShopCategory cat = activeCategories[i];
                string label = ShortCategoryLabel(cat);
                float tw = tabWidths[i];
                bool active = _activeCategory == cat;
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

                if (hovered && _ui.LeftJustPressed && !active)
                {
                    _activeCategory = cat;
                    _targetScrollRow = 0f;
                    _currentScrollRow = 0f;
                    _lastScrollFrameMs = 0;
                    _selectedIndex = 0;
                    RebuildOffers();
                }

                tabX += tw + pillGap;
            }

            // Right floating glass header: Muatan bar + active balance (Tunai / Bank).
            InventoryPalette.DrawGlassPanel(_ui, right.X, right.Y, right.W, right.H);

            bool useTransfer = _paymentMethod == ShopPaymentMethod.BankTransfer;
            int activeFunds = useTransfer ? GetBankBalance() : _inventory.GetCashTotal();
            string fundsLabel = useTransfer ? "BANK" : "TUNAI";
            string fundsText = InventoryPalette.Cash(activeFunds);
            float fundsTextW = Math.Max(
                _ui.MeasureTextWidth(fundsText, 0.24f, Font.ChaletLondon),
                _ui.MeasureTextWidth(fundsLabel, 0.16f, Font.ChaletLondon));
            float fundsRightX = right.Right - 14f;
            _ui.DrawText(fundsLabel, fundsRightX, right.Y + 7f, 0.16f, useTransfer ? UiColors.Accent : UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _ui.DrawText(fundsText, fundsRightX, right.Y + 23f, 0.24f, useTransfer ? UiColors.Accent : UiColors.Success, Alignment.Right, Font.ChaletLondon);

            float rightDivX = fundsRightX - fundsTextW - 12f;
            _ui.DrawRect(rightDivX, right.Y + (right.H - 22f) * 0.5f, 1f, 22f, UiColors.Divider);

            bool devInfinite = _inventory.Inventory.InfiniteMode;
            float totalKg = _inventory.Inventory.TotalWeightGrams() / 1000f;
            float fraction = devInfinite ? 0f : Math.Max(0f, Math.Min(1f, totalKg / InventoryData.MaxWeightKg));
            string weightText = devInfinite
                ? "DEV - INF"
                : string.Format(CultureInfo.InvariantCulture, "{0:0.0}/{1:0} kg", totalKg, InventoryData.MaxWeightKg);

            bool nearCap = fraction >= 0.85f;
            Color barFill = nearCap ? UiColors.Warning : UiColors.Success;

            float weightX = right.X + 14f;
            float weightAreaW = Math.Max(100f, rightDivX - 12f - weightX);
            _ui.DrawText("MUATAN", weightX, right.Y + 8f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(weightText, weightX + weightAreaW, right.Y + 8f, 0.19f, nearCap ? UiColors.Warning : UiColors.TextSecondary, Alignment.Right, Font.ChaletLondon);
            UiKit.ProgressBar(_ui, weightX, right.Y + 30f, weightAreaW, 7f, fraction, fillColor: barFill);

            return false;
        }

        private void DrawCatalogGrid(ShopBounds layout)
        {
            InventoryPalette.DrawGlassPanel(_ui, layout.GridPanel.X, layout.GridPanel.Y, layout.GridPanel.W, layout.GridPanel.H);

            int totalOffers = _filteredOffers.Count;
            if (totalOffers == 0)
            {
                _ui.DrawTextCenteredY(
                    "Tidak ada barang di kategori ini.",
                    layout.GridPanel.X + layout.GridPanel.W * 0.5f,
                    layout.GridPanel.Y,
                    layout.GridPanel.H,
                    0.30f,
                    InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                return;
            }

            int totalRows = (totalOffers + GridCols - 1) / GridCols;
            int maxScroll = Math.Max(0, totalRows - VisibleRows);
            int nowMs = Game.GameTime;

            if (maxScroll > 0 && _ui.Hit(layout.GridPanel.X, layout.GridPanel.Y, layout.GridPanel.W, layout.GridPanel.H))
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

            InventoryUiLayout.RectF vp = layout.GridViewport;
            float cellW = layout.CellW;
            float cellH = layout.CellH;
            float rowPitch = cellH + CellGap;
            float clipTop = vp.Y;
            float clipBottom = vp.Bottom;

            int firstRow = Math.Max(0, (int)Math.Floor(_currentScrollRow));
            int lastRow = Math.Min(totalRows - 1, (int)Math.Ceiling(_currentScrollRow + VisibleRows));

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

                for (int col = 0; col < GridCols; col++)
                {
                    int idx = row * GridCols + col;
                    if (idx >= totalOffers)
                    {
                        continue;
                    }

                    ShopOffer offer = _filteredOffers[idx];
                    _catalog.TryGet(offer.ItemName, out ItemDef def);

                    float sx = vp.X + col * (cellW + CellGap);
                    int inCartQty = GetCartQuantity(offer.ItemName);
                    int itemStock = GetLiveStock(offer.ItemName, out int itemCap);
                    bool isOutOfStock = itemStock <= 0;
                    bool selected = idx == _selectedIndex;
                    bool hover = drawContent && _ui.Hit(sx, cy, cellW, ch);

                    Color bg = ScaleAlpha(
                        selected
                            ? InventoryPalette.SlotActive
                            : (hover ? InventoryPalette.SlotHover : UiColors.GlassSlotBg),
                        isOutOfStock ? rowAlpha * 0.65f : rowAlpha);
                    Color border = ScaleAlpha(
                        selected || inCartQty > 0
                            ? InventoryPalette.Accent
                            : (hover ? UiColors.GlassBorderHover : UiColors.GlassBorder),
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

                    // Top-right price width (precomputed so top-left badges never collide).
                    string priceTag = InventoryPalette.Cash(offer.Price);
                    float pw = Math.Max(42f, _ui.MeasureTextWidth(priceTag, 0.21f, Font.ChaletLondon) + 12f);

                    // Top-left: cart badge (+N) and/or stock badge (STOK N / HABIS), falling back to owned badge for unlimited shops.
                    if (sy + 6f >= clipTop && sy + 26f <= clipBottom)
                    {
                        float leftX = sx + 7f;
                        float maxLeftRight = sx + cellW - pw - 11f;

                        if (inCartQty > 0)
                        {
                            string cartTag = "+" + inCartQty.ToString(CultureInfo.InvariantCulture);
                            float cw = Math.Max(30f, _ui.MeasureTextWidth(cartTag, 0.19f, Font.ChaletLondon) + 12f);
                            _ui.DrawRect(leftX, sy + 7f, cw, 19f, ScaleAlpha(UiColors.Accent, rowAlpha));
                            _ui.DrawTextCenteredY(cartTag, leftX + cw * 0.5f, sy + 7f, 19f, 0.19f, ScaleAlpha(UiColors.OnAccent, rowAlpha), Alignment.Center, Font.ChaletLondon);
                            leftX += cw + 4f;
                        }

                        if (itemCap > 0)
                        {
                            string stockTag = isOutOfStock
                                ? "HABIS"
                                : string.Format(CultureInfo.InvariantCulture, "STOK {0}", itemStock);
                            float sw = isOutOfStock
                                ? 46f
                                : Math.Max(46f, _ui.MeasureTextWidth(stockTag, 0.17f, Font.ChaletLondon) + 12f);
                            if (leftX + sw <= maxLeftRight)
                            {
                                Color stockBg = isOutOfStock ? UiColors.AccentSoft : InventoryPalette.BadgeBg;
                                Color stockFg = isOutOfStock
                                    ? UiColors.Accent
                                    : (itemStock <= 5 ? UiColors.Warning : UiColors.Success);
                                _ui.DrawRect(leftX, sy + 7f, sw, 19f, ScaleAlpha(stockBg, rowAlpha));
                                _ui.DrawTextCenteredY(stockTag, leftX + sw * 0.5f, sy + 7f, 19f, 0.17f, ScaleAlpha(stockFg, rowAlpha), Alignment.Center, Font.ChaletLondon);
                            }
                        }
                        else if (inCartQty <= 0)
                        {
                            int owned = _inventory.Inventory.GetTotalAmount(offer.ItemName);
                            if (owned > 0)
                            {
                                string ownedTag = "x" + owned.ToString(CultureInfo.InvariantCulture);
                                float ow = Math.Max(28f, _ui.MeasureTextWidth(ownedTag, 0.18f, Font.ChaletLondon) + 10f);
                                _ui.DrawRect(leftX, sy + 7f, ow, 19f, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                                _ui.DrawTextCenteredY(ownedTag, leftX + ow * 0.5f, sy + 7f, 19f, 0.18f, ScaleAlpha(InventoryPalette.TextSecondary, rowAlpha), Alignment.Center, Font.ChaletLondon);
                            }
                        }
                    }

                    // Top-right: price badge.
                    if (sy + 6f >= clipTop && sy + 27f <= clipBottom)
                    {
                        _ui.DrawRect(sx + cellW - pw - 7f, sy + 7f, pw, 20f, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawTextCenteredY(priceTag, sx + cellW - 7f - pw * 0.5f, sy + 7f, 20f, 0.21f, ScaleAlpha(InventoryPalette.Success, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    // Center icon with smooth edge shrink-out.
                    float iconZoneY = sy + 26f;
                    float iconZoneH = Math.Max(40f, cellH - 76f);
                    float visZoneTop = Math.Max(iconZoneY, clipTop);
                    float visZoneBot = Math.Min(iconZoneY + iconZoneH, clipBottom);
                    float visZoneH = Math.Max(0f, visZoneBot - visZoneTop);
                    if (InventoryUiLayout.ComputeClippedIconBox(
                        sx + (cellW - iconZoneH) * 0.5f,
                        iconZoneY,
                        iconZoneH,
                        visZoneTop,
                        visZoneH,
                        0.72f,
                        out float iconX,
                        out float iconY,
                        out float iconSize,
                        out float iconAlpha))
                    {
                        string iconPath = InventorySlotPainter.GetIconPath(def, _catalog.CatalogPath);
                        InventorySlotPainter.DrawItemIcon(
                            _ui,
                            def,
                            iconX,
                            iconY,
                            iconSize,
                            ScaleAlpha(InventoryPalette.White, rowAlpha * iconAlpha),
                            iconPath);
                    }

                    // Item name cleanly above quick-add buttons (stock moved to top-left badge).
                    float nameY = sy + cellH - 48f;
                    if (nameY >= clipTop && nameY + 18f <= clipBottom)
                    {
                        string label = def != null ? def.Label : offer.ItemName;
                        string fitted = _ui.FitTextWithEllipsis(label, cellW - 14f, 0.21f, Font.ChaletLondon);
                        _ui.DrawText(fitted, sx + cellW * 0.5f, nameY, 0.21f, ScaleAlpha(isOutOfStock ? UiColors.TextMuted : InventoryPalette.Text, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    // Quick-add buttons (+1 and +5) along card bottom.
                    const float qBtnH = 22f;
                    float qBtnY = sy + cellH - qBtnH - 6f;
                    bool quickButtonClicked = false;
                    if (qBtnY >= clipTop && qBtnY + qBtnH <= clipBottom)
                    {
                        float qBtnW = (cellW - 14f - 6f) * 0.5f;
                        float q1X = sx + 7f;
                        float q5X = q1X + qBtnW + 6f;

                        int effectiveMax = itemCap > 0
                            ? Math.Min(offer.MaxPerPurchase, itemStock)
                            : offer.MaxPerPurchase;
                        bool canAddMore = !isOutOfStock && inCartQty < effectiveMax;
                        if (DrawQuickAddButton("+1", q1X, qBtnY, qBtnW, qBtnH, canAddMore, rowAlpha))
                        {
                            _selectedIndex = idx;
                            AddToCart(offer, 1);
                            quickButtonClicked = true;
                        }

                        if (DrawQuickAddButton("+5", q5X, qBtnY, qBtnW, qBtnH, canAddMore, rowAlpha))
                        {
                            _selectedIndex = idx;
                            AddToCart(offer, 5);
                            quickButtonClicked = true;
                        }
                    }

                    if (!quickButtonClicked && hover && _ui.LeftJustPressed)
                    {
                        _selectedIndex = idx;
                    }
                }
            }

            DrawScrollbar(layout.ScrollTrack, _currentScrollRow, totalRows, maxScroll);
        }

        private bool DrawQuickAddButton(string label, float x, float y, float w, float h, bool enabled, float alpha)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled
                ? ScaleAlpha(UiColors.DisabledBg, alpha)
                : ScaleAlpha(hovered ? UiColors.Accent : UiColors.AccentSoft, alpha);
            Color border = !enabled
                ? ScaleAlpha(UiColors.Divider, alpha)
                : ScaleAlpha(UiColors.Accent, alpha);
            Color fg = !enabled
                ? ScaleAlpha(UiColors.DisabledFg, alpha)
                : ScaleAlpha(hovered ? UiColors.OnAccent : UiColors.Accent, alpha);

            _ui.DrawRect(x, y, w, h, bg);
            _ui.DrawOutline(x, y, w, h, 1f, border);
            _ui.DrawTextCenteredY(label, x + w * 0.5f, y, h, 0.19f, fg, Alignment.Center, Font.ChaletLondon);
            return enabled && hovered && _ui.LeftJustPressed;
        }

        private void DrawScrollbar(InventoryUiLayout.RectF track, float scrollRow, int totalRows, int maxScroll)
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
                VisibleRows);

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
                    VisibleRows);
            }

            Color thumbColor = (_draggingScrollbar || trackHit) ? InventoryPalette.AccentHover : InventoryPalette.Accent;
            _ui.DrawRect(track.X, thumbY, track.W, thumbH, thumbColor);
        }

        private void DrawCheckoutPanel(InventoryUiLayout.RectF panel, long nowMs)
        {
            InventoryPalette.DrawGlassPanel(_ui, panel.X, panel.Y, panel.W, panel.H);

            const float pad = 16f;
            float innerX = panel.X + pad;
            float innerW = panel.W - pad * 2f;
            float curY = panel.Y + pad;

            // 1. Compact Selected Item Info Card at top.
            const float previewCardH = 88f;
            _ui.DrawRect(innerX, curY, innerW, previewCardH, UiColors.BgSolid);

            if (_filteredOffers.Count > 0 && _selectedIndex >= 0 && _selectedIndex < _filteredOffers.Count)
            {
                ShopOffer selOffer = _filteredOffers[_selectedIndex];
                _catalog.TryGet(selOffer.ItemName, out ItemDef selDef);

                const float iconSize = 56f;
                string iconPath = InventorySlotPainter.GetIconPath(selDef, _catalog.CatalogPath);
                InventorySlotPainter.DrawItemIcon(_ui, selDef, innerX + 12f, curY + (previewCardH - iconSize) * 0.5f, iconSize, InventoryPalette.White, iconPath);

                float infoX = innerX + 78f;
                float infoW = innerW - 88f;
                string title = selDef != null ? selDef.Label : selOffer.ItemName;
                _ui.DrawText(_ui.FitTextWithEllipsis(title, infoW, 0.30f, Font.ChaletComprimeCologne), infoX, curY + 10f, 0.30f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

                int selStock = GetLiveStock(selOffer.ItemName, out int selCap);
                int selOwned = _inventory.Inventory.GetTotalAmount(selOffer.ItemName);
                string stockMeta = selCap > 0
                    ? (selStock <= 0 ? "STOK HABIS" : string.Format(CultureInfo.InvariantCulture, "Stok {0}", selStock))
                    : string.Format(CultureInfo.InvariantCulture, "Maks {0}", selOffer.MaxPerPurchase);
                string ownedMeta = selOwned > 0
                    ? string.Format(CultureInfo.InvariantCulture, "  |  Tas x{0}", selOwned)
                    : string.Empty;
                string meta = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}/unit  |  {1:0.##} kg  |  {2}{3}",
                    InventoryPalette.Cash(selOffer.Price),
                    (selDef?.WeightGrams ?? 0f) / 1000f,
                    stockMeta,
                    ownedMeta);
                _ui.DrawText(_ui.FitTextWithEllipsis(meta, infoW, 0.19f, Font.ChaletLondon), infoX, curY + 35f, 0.19f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

                string effects = BuildEffectsSummary(selDef);
                string subLine = !string.IsNullOrEmpty(effects)
                    ? effects
                    : (selDef != null && !string.IsNullOrWhiteSpace(selDef.Description) ? selDef.Description : "Barang toko resmi.");
                _ui.DrawText(_ui.FitTextWithEllipsis(subLine, infoW, 0.18f, Font.ChaletLondon), infoX, curY + 56f, 0.18f, !string.IsNullOrEmpty(effects) ? UiColors.Success : UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }
            else
            {
                _ui.DrawTextCenteredY("Pilih barang di katalog untuk melihat detail.", innerX + innerW * 0.5f, curY, previewCardH, 0.21f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
            }

            curY += previewCardH + 14f;

            // 2. Cart Header.
            int totalUnits = 0;
            for (int i = 0; i < _cart.Count; i++)
            {
                totalUnits += _cart[i].Quantity;
            }

            _ui.DrawText("KERANJANG", innerX, curY, 0.21f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            if (_cart.Count > 0)
            {
                string countPill = totalUnits.ToString(CultureInfo.InvariantCulture) + " item";
                float cpW = Math.Max(48f, _ui.MeasureTextWidth(countPill, 0.18f, Font.ChaletLondon) + 12f);
                _ui.DrawRect(innerX + 86f, curY - 1f, cpW, 19f, UiColors.AccentSoft);
                _ui.DrawOutline(innerX + 86f, curY - 1f, cpW, 19f, 1f, UiColors.Accent);
                _ui.DrawTextCenteredY(countPill, innerX + 86f + cpW * 0.5f, curY - 1f, 19f, 0.18f, UiColors.Accent, Alignment.Center, Font.ChaletLondon);

                const float clearW = 72f;
                float clearX = innerX + innerW - clearW;
                bool clearHover = _ui.Hit(clearX, curY - 2f, clearW, 20f);
                _ui.DrawText("KOSONGKAN", innerX + innerW, curY, 0.18f, clearHover ? UiColors.DestructiveHover : UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
                if (clearHover && _ui.LeftJustPressed)
                {
                    _cart.Clear();
                }
            }

            curY += 24f;
            _ui.DrawRect(innerX, curY, innerW, 1f, UiColors.Divider);
            curY += 8f;

            // Reserve bottom checkout summary, payment toggle & PAY button.
            const float buyBtnH = 40f;
            float buyBtnY = panel.Bottom - pad - buyBtnH;
            const float summaryH = 92f;
            float summaryY = buyBtnY - 10f - summaryH;
            const float payToggleH = 28f;
            float payToggleY = summaryY - 8f - payToggleH;
            float cartListH = Math.Max(60f, payToggleY - curY - 8f);

            // 3. Cart Items List.
            if (_cart.Count == 0)
            {
                _ui.DrawRect(innerX, curY, innerW, cartListH, UiColors.EmptySlot);
                _ui.DrawOutline(innerX, curY, innerW, cartListH, 1f, UiColors.Divider);
                _ui.DrawTextCenteredY("Keranjang kosong", innerX + innerW * 0.5f, curY, cartListH - 22f, 0.25f, UiColors.TextSecondary, Alignment.Center, Font.ChaletLondon);
                _ui.DrawTextCenteredY("Klik +1 atau +5 pada katalog di kiri", innerX + innerW * 0.5f, curY + 20f, cartListH - 22f, 0.19f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
            }
            else
            {
                const float rowH = 36f;
                const float rowGap = 6f;
                int visibleCount = Math.Min(_cart.Count, MaxVisibleCartRows);
                for (int i = 0; i < visibleCount; i++)
                {
                    CartEntry entry = _cart[i];
                    _catalog.TryGet(entry.Offer.ItemName, out ItemDef def);
                    float ry = curY + i * (rowH + rowGap);

                    _ui.DrawRect(innerX, ry, innerW, rowH, UiColors.Slot);
                    _ui.DrawOutline(innerX, ry, innerW, rowH, 1f, UiColors.GlassBorder);

                    // Controls on right: [-][qty][+][x]
                    const float ctrlSize = 22f;
                    const float ctrlGap = 4f;
                    float ctrlY = ry + (rowH - ctrlSize) * 0.5f;
                    float remX = innerX + innerW - 6f - ctrlSize;
                    float plusX = remX - ctrlGap - ctrlSize;
                    float qtyW = 28f;
                    float qtyX = plusX - ctrlGap - qtyW;
                    float minusX = qtyX - ctrlGap - ctrlSize;

                    string name = def != null ? def.Label : entry.Offer.ItemName;
                    float nameMaxW = Math.Max(60f, minusX - (innerX + 10f) - 8f);
                    _ui.DrawText(_ui.FitTextWithEllipsis(name, nameMaxW, 0.21f, Font.ChaletLondon), innerX + 10f, ry + 3f, 0.21f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

                    string lineCost = InventoryPalette.Cash(entry.Offer.Price * entry.Quantity);
                    _ui.DrawText(lineCost, innerX + 10f, ry + 19f, 0.18f, UiColors.Success, Alignment.Left, Font.ChaletLondon);

                    if (DrawTinyCartButton("-", minusX, ctrlY, ctrlSize, ctrlSize, true))
                    {
                        entry.Quantity--;
                        if (entry.Quantity <= 0)
                        {
                            _cart.RemoveAt(i);
                            break;
                        }
                    }

                    _ui.DrawTextCenteredY(entry.Quantity.ToString(CultureInfo.InvariantCulture), qtyX + qtyW * 0.5f, ctrlY, ctrlSize, 0.20f, UiColors.Text, Alignment.Center, Font.ChaletLondon);

                    int entryStock = GetLiveStock(entry.Offer.ItemName, out int entryCap);
                    int entryMax = entryCap > 0
                        ? Math.Min(entry.Offer.MaxPerPurchase, entryStock)
                        : entry.Offer.MaxPerPurchase;
                    if (DrawTinyCartButton("+", plusX, ctrlY, ctrlSize, ctrlSize, entry.Quantity < entryMax))
                    {
                        entry.Quantity = Math.Min(entryMax, entry.Quantity + 1);
                    }

                    if (DrawTinyCartButton("x", remX, ctrlY, ctrlSize, ctrlSize, true, destructive: true))
                    {
                        _cart.RemoveAt(i);
                        break;
                    }
                }

                if (_cart.Count > visibleCount)
                {
                    float moreY = curY + visibleCount * (rowH + rowGap);
                    _ui.DrawText($"+{_cart.Count - visibleCount} item lainnya di keranjang...", innerX + 4f, moreY, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                }
            }

            // 3.5. Payment Method Toggle: TUNAI | TRANSFER
            DrawPaymentMethodToggle(innerX, payToggleY, innerW, payToggleH);

            // 4. Live Checkout Summary (Subtotal, Sisa Tunai/Bank, Projected Weight Bar).
            bool useTransfer = _paymentMethod == ShopPaymentMethod.BankTransfer;
            int availableFunds = useTransfer ? GetBankBalance() : _inventory.GetCashTotal();
            int subtotal = 0;
            float addedWeightGrams = 0f;
            string validationError = string.Empty;

            for (int i = 0; i < _cart.Count; i++)
            {
                CartEntry e = _cart[i];
                subtotal += e.Offer.Price * e.Quantity;
                _catalog.TryGet(e.Offer.ItemName, out ItemDef d);
                addedWeightGrams += (d?.WeightGrams ?? 0f) * e.Quantity;

                if (string.IsNullOrEmpty(validationError))
                {
                    int liveStock = GetLiveStock(e.Offer.ItemName, out int liveCap);
                    if (liveCap > 0 && e.Quantity > liveStock)
                    {
                        string lbl = d != null ? d.Label : e.Offer.ItemName;
                        validationError = liveStock <= 0
                            ? $"Stok {lbl} habis."
                            : $"Stok {lbl} hanya tersisa {liveStock}.";
                    }
                    else
                    {
                        ShopPurchaseResult singleCheck = ShopPurchaseEvaluator.Validate(_inventory.Inventory, d, e.Offer, e.Quantity, availableFunds, _paymentMethod);
                        if (!singleCheck.Success)
                        {
                            validationError = singleCheck.Message;
                        }
                    }
                }
            }

            int remainingFunds = availableFunds - subtotal;
            float currentKg = _inventory.Inventory.TotalWeightGrams() / 1000f;
            float addedKg = addedWeightGrams / 1000f;
            float projectedKg = currentKg + addedKg;
            bool devInfinite = _inventory.Inventory.InfiniteMode;
            bool overBudget = remainingFunds < 0;
            bool overWeight = !devInfinite && projectedKg > InventoryData.MaxWeightKg + 0.001f;

            if (string.IsNullOrEmpty(validationError))
            {
                if (overBudget)
                {
                    validationError = useTransfer ? "Saldo bank tidak mencukupi." : "Uang tunai tidak mencukupi.";
                }
                else if (overWeight)
                {
                    validationError = "Melebihi batas berat tas.";
                }
            }

            _ui.DrawRect(innerX, summaryY, innerW, summaryH, UiColors.BgSolid);
            if (overBudget || overWeight)
            {
                _ui.DrawOutline(innerX, summaryY, innerW, summaryH, 1f, UiColors.Warning);
            }

            float sy1 = summaryY + 8f;
            _ui.DrawText("SUBTOTAL", innerX + 10f, sy1, 0.19f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText(InventoryPalette.Cash(subtotal), innerX + innerW - 10f, sy1, 0.22f, UiColors.Text, Alignment.Right, Font.ChaletLondon);

            float sy2 = summaryY + 30f;
            _ui.DrawText(useTransfer ? "SISA BANK" : "SISA TUNAI", innerX + 10f, sy2, 0.19f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            string remFundsText = remainingFunds < 0
                ? "-" + InventoryPalette.Cash(-remainingFunds)
                : InventoryPalette.Cash(remainingFunds);
            _ui.DrawText(remFundsText, innerX + innerW - 10f, sy2, 0.21f, overBudget ? UiColors.DestructiveHover : (useTransfer ? UiColors.Accent : UiColors.Success), Alignment.Right, Font.ChaletLondon);

            float sy3 = summaryY + 53f;
            string weightSimLabel = devInfinite
                ? "PROYEKSI MUATAN (DEV - INF)"
                : string.Format(CultureInfo.InvariantCulture, "MUATAN: {0:0.0} -> {1:0.0} / {2:0} kg", currentKg, projectedKg, InventoryData.MaxWeightKg);
            _ui.DrawText(_ui.FitTextWithEllipsis(weightSimLabel, innerW - 20f, 0.18f, Font.ChaletLondon), innerX + 10f, sy3, 0.18f, overWeight ? UiColors.Warning : UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            float barX = innerX + 10f;
            float barW = innerW - 20f;
            float barY = summaryY + 74f;
            const float barH = 7f;
            _ui.DrawRect(barX, barY, barW, barH, UiColors.EmptySlot);
            if (!devInfinite)
            {
                float curFrac = EvoVMath.ClampFloat(currentKg / InventoryData.MaxWeightKg, 0f, 1f);
                float projFrac = EvoVMath.ClampFloat(projectedKg / InventoryData.MaxWeightKg, 0f, 1f);
                if (projFrac > curFrac)
                {
                    _ui.DrawRect(barX + barW * curFrac, barY, barW * (projFrac - curFrac), barH, overWeight ? UiColors.DestructiveHover : UiColors.Warning);
                }
                if (curFrac > 0f)
                {
                    _ui.DrawRect(barX, barY, barW * curFrac, barH, UiColors.Success);
                }
            }

            // 5. Primary PAY Button.
            bool canCheckout = _cart.Count > 0 && string.IsNullOrEmpty(validationError);
            string methodTag = useTransfer ? "TRANSFER" : "TUNAI";
            string payLabel = _cart.Count == 0
                ? "BAYAR (" + methodTag + ")"
                : (!string.IsNullOrEmpty(validationError)
                    ? validationError
                    : $"BAYAR {methodTag}  ({InventoryPalette.Cash(subtotal)})");

            if (DrawPayButton(payLabel, innerX, buyBtnY, innerW, buyBtnH, canCheckout))
            {
                ExecuteCartCheckout(nowMs);
            }
        }

        private void DrawPaymentMethodToggle(float x, float y, float w, float h)
        {
            const float gap = 8f;
            float btnW = (w - gap) * 0.5f;

            bool cashActive = _paymentMethod == ShopPaymentMethod.Cash;
            bool transferActive = _paymentMethod == ShopPaymentMethod.BankTransfer;

            bool cashHover = !cashActive && _ui.Hit(x, y, btnW, h);
            Color cashBg = cashActive ? InventoryPalette.SlotActive : (cashHover ? UiColors.SlotHover : UiColors.BgSolid);
            Color cashBorder = cashActive ? UiColors.Success : (cashHover ? UiColors.GlassBorderHover : UiColors.GlassBorder);
            Color cashFg = cashActive ? UiColors.Success : UiColors.TextSecondary;
            _ui.DrawRect(x, y, btnW, h, cashBg);
            _ui.DrawOutline(x, y, btnW, h, 1f, cashBorder);
            _ui.DrawTextCenteredY("TUNAI", x + btnW * 0.5f, y, h, 0.19f, cashFg, Alignment.Center, Font.ChaletLondon);
            if (cashHover && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                _paymentMethod = ShopPaymentMethod.Cash;
            }

            float tx = x + btnW + gap;
            bool transferHover = !transferActive && _ui.Hit(tx, y, btnW, h);
            Color transferBg = transferActive ? UiColors.AccentSoft : (transferHover ? UiColors.SlotHover : UiColors.BgSolid);
            Color transferBorder = transferActive ? UiColors.Accent : (transferHover ? UiColors.GlassBorderHover : UiColors.GlassBorder);
            Color transferFg = transferActive ? UiColors.Accent : UiColors.TextSecondary;
            _ui.DrawRect(tx, y, btnW, h, transferBg);
            _ui.DrawOutline(tx, y, btnW, h, 1f, transferBorder);
            _ui.DrawTextCenteredY("TRANSFER BANK", tx + btnW * 0.5f, y, h, 0.19f, transferFg, Alignment.Center, Font.ChaletLondon);
            if (transferHover && _ui.LeftJustPressed && !_waitAcceptRelease)
            {
                _paymentMethod = ShopPaymentMethod.BankTransfer;
            }
        }

        private int GetBankBalance()
        {
            return _getBankBalance != null ? Math.Max(0, _getBankBalance()) : 0;
        }

        private bool DrawTinyCartButton(string label, float x, float y, float w, float h, bool enabled, bool destructive = false)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled
                ? UiColors.DisabledBg
                : (hovered ? (destructive ? UiColors.Destructive : UiColors.AccentSoft) : UiColors.BgSolid);
            Color border = !enabled
                ? UiColors.Divider
                : (hovered ? (destructive ? UiColors.DestructiveHover : UiColors.Accent) : UiColors.GlassBorder);
            Color fg = !enabled
                ? UiColors.DisabledFg
                : (hovered ? (destructive ? UiColors.OnDestructive : UiColors.Accent) : UiColors.TextSecondary);

            _ui.DrawRect(x, y, w, h, bg);
            _ui.DrawOutline(x, y, w, h, 1f, border);
            _ui.DrawTextCenteredY(label, x + w * 0.5f, y, h, 0.19f, fg, Alignment.Center, Font.ChaletLondon);
            return enabled && hovered && _ui.LeftJustPressed;
        }

        private bool DrawPayButton(string label, float x, float y, float w, float h, bool enabled)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled ? UiColors.DisabledBg : (hovered ? UiColors.AccentHover : UiColors.Accent);
            Color fg = !enabled ? UiColors.DisabledFg : UiColors.OnAccent;

            _ui.DrawRect(x, y, w, h, bg);
            if (!enabled)
            {
                _ui.DrawOutline(x, y, w, h, 1f, UiColors.Divider);
            }

            string fitted = _ui.FitTextWithEllipsis(label, w - 16f, 0.24f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.24f, fg, Alignment.Center, Font.ChaletLondon);
            return enabled && hovered && _ui.LeftJustPressed;
        }

        private int GetLiveStock(string itemName, out int capacity)
        {
            if (_activeStore == null || _getItemStock == null || _getItemCapacity == null)
            {
                capacity = 0;
                return int.MaxValue;
            }

            capacity = Math.Max(0, _getItemCapacity(_activeStore, itemName));
            return Math.Max(0, _getItemStock(_activeStore, itemName));
        }

        private void AddToCart(ShopOffer offer, int delta)
        {
            if (offer == null || delta <= 0)
            {
                return;
            }

            int liveStock = GetLiveStock(offer.ItemName, out int liveCap);
            int maxAllowed = liveCap > 0
                ? Math.Min(offer.MaxPerPurchase, liveStock)
                : offer.MaxPerPurchase;
            if (maxAllowed <= 0)
            {
                return;
            }

            for (int i = 0; i < _cart.Count; i++)
            {
                if (string.Equals(_cart[i].Offer.ItemName, offer.ItemName, StringComparison.OrdinalIgnoreCase))
                {
                    _cart[i].Quantity = Math.Min(maxAllowed, _cart[i].Quantity + delta);
                    return;
                }
            }

            _cart.Add(new CartEntry(offer, Math.Min(maxAllowed, delta)));
        }

        private int GetCartQuantity(string itemName)
        {
            for (int i = 0; i < _cart.Count; i++)
            {
                if (string.Equals(_cart[i].Offer.ItemName, itemName, StringComparison.OrdinalIgnoreCase))
                {
                    return _cart[i].Quantity;
                }
            }

            return 0;
        }

        private void ExecuteCartCheckout(long nowMs)
        {
            int boughtUnits = 0;
            int spentCash = 0;
            string lastError = string.Empty;
            ShopPaymentMethod activeMethod = _paymentMethod;

            for (int i = 0; i < _cart.Count;)
            {
                CartEntry entry = _cart[i];
                ShopPurchaseResult res = _onPurchase(entry.Offer, entry.Quantity, activeMethod);
                if (res.Success)
                {
                    boughtUnits += entry.Quantity;
                    spentCash += entry.Offer.Price * entry.Quantity;
                    _cart.RemoveAt(i);
                }
                else
                {
                    lastError = res.Message;
                    break;
                }
            }

            string methodLabel = activeMethod == ShopPaymentMethod.BankTransfer ? "Transfer Bank" : "Tunai";
            if (string.IsNullOrEmpty(lastError))
            {
                _notice = $"Pembelian berhasil: {boughtUnits} item ({InventoryPalette.Cash(spentCash)} {methodLabel})";
                _noticeIsError = false;
            }
            else if (boughtUnits > 0)
            {
                _notice = $"Sebagian dibeli ({boughtUnits} item) · {lastError}";
                _noticeIsError = true;
            }
            else
            {
                _notice = lastError;
                _noticeIsError = true;
            }

            _noticeUntilMs = nowMs + 2800;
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

        private void RebuildOffers()
        {
            IReadOnlyList<ShopOffer> sourceOffers = ShopCatalog.OffersForBrand(_activeStore?.Brand ?? ShopBrand.Store247);
            _filteredOffers = ShopCatalog.FilterByCategory(_activeCategory, sourceOffers);
            if (_selectedIndex >= _filteredOffers.Count)
            {
                _selectedIndex = 0;
            }
        }

        private static string ShortCategoryLabel(ShopCategory cat)
        {
            switch (cat)
            {
                case ShopCategory.All:
                    return "SEMUA";
                case ShopCategory.FoodAndDrink:
                    return "MAKANAN";
                case ShopCategory.Medical:
                    return "MEDIS";
                case ShopCategory.Utility:
                    return "UTILITAS";
                default:
                    return ShopCatalog.CategoryLabel(cat).ToUpperInvariant();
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

        private static string BuildEffectsSummary(ItemDef def)
        {
            if (def == null)
            {
                return string.Empty;
            }

            var parts = new List<string>(4);
            if (def.HealAmount > 0) parts.Add("HP +" + def.HealAmount);
            if (def.ArmorAmount > 0) parts.Add("Armor +" + def.ArmorAmount);
            if (def.HungerAmount > 0) parts.Add("Lapar +" + def.HungerAmount);
            if (def.ThirstAmount > 0) parts.Add("Haus +" + def.ThirstAmount);
            else if (def.ThirstAmount < 0) parts.Add("Haus " + def.ThirstAmount);
            if (def.EnergyAmount > 0) parts.Add("Energi +" + def.EnergyAmount);

            return parts.Count > 0 ? string.Join("  |  ", parts) : string.Empty;
        }

        private string BuildOverlayStateJson(long nowMs)
        {
            IReadOnlyList<ShopOffer> sourceOffers = ShopCatalog.OffersForBrand(_activeStore?.Brand ?? ShopBrand.Store247);
            var offerDtos = new List<OverlayRetailShopOffer>(sourceOffers.Count);

            for (int i = 0; i < sourceOffers.Count; i++)
            {
                ShopOffer offer = sourceOffers[i];
                if (offer == null) continue;
                _catalog.TryGet(offer.ItemName, out ItemDef def);
                int stock = GetLiveStock(offer.ItemName, out int capacity);
                offerDtos.Add(new OverlayRetailShopOffer
                {
                    ItemName = offer.ItemName,
                    Label = def != null && !string.IsNullOrWhiteSpace(def.Label) ? def.Label : offer.ItemName,
                    Category = MapCategoryKey(offer.Category),
                    Icon = def != null && !string.IsNullOrWhiteSpace(def.IconName) ? def.IconName : offer.ItemName,
                    Price = offer.Price,
                    WeightGrams = def != null ? def.WeightGrams : 0f,
                    MaxPerPurchase = Math.Max(1, offer.MaxPerPurchase),
                    Effects = BuildEffectsSummary(def),
                    Description = def != null ? (def.Description ?? string.Empty) : string.Empty,
                    Stock = stock,
                    Capacity = capacity
                });
            }

            string activeNotice = !string.IsNullOrEmpty(_notice) && nowMs <= _noticeUntilMs ? _notice : string.Empty;
            var desc = new OverlayRetailShopDescriptor
            {
                StoreId = _activeStore?.Id ?? string.Empty,
                Title = _activeStore != null && !string.IsNullOrWhiteSpace(_activeStore.Name)
                    ? _activeStore.Name
                    : "Toko 24/7",
                IsPharmacy = _activeStore != null && _activeStore.Brand == ShopBrand.HospitalPharmacy,
                Notice = activeNotice,
                NoticeIsError = _noticeIsError,
                Offers = offerDtos
            };

            return OverlayShopSnapshot.BuildRetailShopStateJson(
                _inventory.Inventory,
                _inventory.GetCashTotal(),
                GetBankBalance(),
                desc);
        }

        private bool DrainOverlayCommands(OverlayBridgeServer bridge, long nowMs)
        {
            bool mutated = false;
            while (bridge.TryDequeueCommand(out string cmd))
            {
                if (string.IsNullOrWhiteSpace(cmd) || !InventoryService.TryReadJsonString(cmd, "action", out string action))
                {
                    continue;
                }

                if (string.Equals(action, "close", StringComparison.OrdinalIgnoreCase))
                {
                    _onClose?.Invoke();
                    return true;
                }

                if (string.Equals(action, "checkout", StringComparison.OrdinalIgnoreCase))
                {
                    ShopPaymentMethod method = ShopPaymentMethod.Cash;
                    if (InventoryService.TryReadJsonString(cmd, "paymentMethod", out string pm)
                        && string.Equals(pm, "bank", StringComparison.OrdinalIgnoreCase))
                    {
                        method = ShopPaymentMethod.BankTransfer;
                    }

                    if (InventoryService.TryReadJsonString(cmd, "cart", out string cartSpec) && !string.IsNullOrWhiteSpace(cartSpec))
                    {
                        ExecuteOverlayCheckout(cartSpec, method, nowMs);
                        mutated = true;
                    }
                }
            }

            if (mutated)
            {
                _overlaySession.InvalidateState();
            }

            return false;
        }

        private void ExecuteOverlayCheckout(string cartSpec, ShopPaymentMethod method, long nowMs)
        {
            IReadOnlyList<ShopOffer> sourceOffers = ShopCatalog.OffersForBrand(_activeStore?.Brand ?? ShopBrand.Store247);
            int boughtUnits = 0;
            int spentCash = 0;
            string lastError = string.Empty;

            string[] pairs = cartSpec.Split(',');
            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i];
                int sep = pair.IndexOf(':');
                if (sep <= 0 || sep >= pair.Length - 1) continue;

                string itemName = pair.Substring(0, sep).Trim();
                if (!int.TryParse(pair.Substring(sep + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int qty) || qty <= 0)
                {
                    continue;
                }

                ShopOffer matched = null;
                for (int j = 0; j < sourceOffers.Count; j++)
                {
                    if (string.Equals(sourceOffers[j].ItemName, itemName, StringComparison.OrdinalIgnoreCase))
                    {
                        matched = sourceOffers[j];
                        break;
                    }
                }

                if (matched == null) continue;

                ShopPurchaseResult res = _onPurchase(matched, qty, method);
                if (res.Success)
                {
                    boughtUnits += qty;
                    spentCash += matched.Price * qty;
                }
                else
                {
                    lastError = res.Message;
                    break;
                }
            }

            string methodLabel = method == ShopPaymentMethod.BankTransfer ? "Transfer Bank" : "Tunai";
            if (string.IsNullOrEmpty(lastError) && boughtUnits > 0)
            {
                _notice = $"Pembelian berhasil: {boughtUnits} item ({InventoryPalette.Cash(spentCash)} {methodLabel})";
                _noticeIsError = false;
            }
            else if (boughtUnits > 0)
            {
                _notice = $"Sebagian dibeli ({boughtUnits} item) · {lastError}";
                _noticeIsError = true;
            }
            else if (!string.IsNullOrEmpty(lastError))
            {
                _notice = lastError;
                _noticeIsError = true;
            }

            _noticeUntilMs = nowMs + 2800;
        }

        private static string MapCategoryKey(ShopCategory cat)
        {
            switch (cat)
            {
                case ShopCategory.FoodAndDrink: return "FOOD";
                case ShopCategory.Medical: return "MEDICAL";
                case ShopCategory.Utility: return "UTILITY";
                default: return "ALL";
            }
        }
    }
}
