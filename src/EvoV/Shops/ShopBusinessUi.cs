using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Control = GTA.Control;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    internal enum ShopBusinessUiAction
    {
        None = 0,
        LeaseOrRenew = 1,
        BuyOrUpgrade = 2,
        OrderRestock = 3,
        CollectSafe = 4,
        StartSelfRestock = 5,
        CancelSelfRestock = 6,
        OrderRestockCart = 7,
        StartSelfRestockCart = 8,
        OpenWarehouseStash = 9,
        HireStaff = 10,
        FireStaff = 11,
        RefreshStaffApplicants = 12,
        ToggleAutoRestock = 13,
        OrderLogisticsRestockCart = 14
    }

    /// <summary>
    /// Dark Glass Floating Dock UI for retail store acquisition (Lease / Buy),
    /// overview management, and a full ShopUi-style 3-column Restock Catalog &amp; Cart
    /// with item icons, category pills, +1/+5/MAX quick-add, and Courier vs Self-Delivery (-50%) checkout.
    /// </summary>
    internal sealed class ShopBusinessUi
    {
        private const int PlayerControlGroup = 0;
        private const long NoticeDurationMs = 3800L;

        // ShopUi-matched grid constants for Restock Catalog mode
        private const int GridCols = 3;
        private const int VisibleRows = 3;
        private const float CellGap = 10f;
        private const float ScrollDampingRate = 16f;
        private const int MaxVisibleCartRows = 4;

        private static readonly ShopCategory[] RestockCategories =
        {
            ShopCategory.All,
            ShopCategory.FoodAndDrink,
            ShopCategory.Medical,
            ShopCategory.Utility
        };

        private sealed class RestockCartEntry
        {
            public readonly ShopOffer Offer;
            public int Quantity;

            public RestockCartEntry(ShopOffer offer, int quantity)
            {
                Offer = offer;
                Quantity = quantity;
            }
        }

        private readonly struct RestockBounds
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

            public RestockBounds(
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

        private static readonly Color MatchaSoftBg = Color.FromArgb(46, 103, 156, 63);
        private static readonly Color AquaSoftBg = Color.FromArgb(40, 137, 212, 207);
        private static readonly Color DestructiveSoftBg = Color.FromArgb(72, 147, 0, 10);
        private static readonly Color SubtleSurfaceBg = UiColors.SurfaceElevated;

        private enum RestockDeliveryMode
        {
            Courier = 0,
            Logistics = 1,
            Self = 2
        }

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private readonly List<ShopOffer> _filteredOffers = new List<ShopOffer>(16);
        private readonly List<RestockCartEntry> _restockCart = new List<RestockCartEntry>(16);

        private ShopLocation _store;
        private long _openedAtMs;
        private bool _waitAcceptRelease;
        private bool _inRestockCatalog;
        private bool _inStaffView;
        private bool _inFinancialView;
        private ShopStaffShift _selectedStaffShift = ShopStaffShift.Day;
        private ShopCategory _restockCategory = ShopCategory.All;
        private RestockDeliveryMode _deliveryMode = RestockDeliveryMode.Courier;
        private int _selectedOfferIndex;
        private float _targetScrollRow;
        private float _currentScrollRow;
        private int _lastScrollFrameMs;
        private bool _draggingScrollbar;

        private string _noticeText = string.Empty;
        private bool _noticePositive;
        private long _noticeUntilMs;
        private bool _isRemotePortal;

        public string PendingStaffApplicantId { get; private set; } = string.Empty;

        public ShopStaffShift PendingStaffShift { get; private set; } = ShopStaffShift.Day;

        public bool IsOpen => _store != null;

        public bool IsRemotePortal => _store != null && _isRemotePortal;

        public ShopLocation ActiveStore => _store;

        public void Open(ShopLocation store, long nowMs)
        {
            if (store == null)
            {
                return;
            }

            _store = store;
            _openedAtMs = nowMs;
            _waitAcceptRelease = true;
            _isRemotePortal = false;
            _inRestockCatalog = false;
            _inStaffView = false;
            _inFinancialView = false;
            _selectedStaffShift = ShopStaffShift.Day;
            PendingStaffApplicantId = string.Empty;
            PendingStaffShift = ShopStaffShift.Day;
            _restockCategory = ShopCategory.All;
            _deliveryMode = RestockDeliveryMode.Courier;
            _selectedOfferIndex = 0;
            _targetScrollRow = 0f;
            _currentScrollRow = 0f;
            _lastScrollFrameMs = 0;
            _draggingScrollbar = false;
            _restockCart.Clear();
            _noticeText = string.Empty;
            _noticeUntilMs = 0;
            _canvas.ResetInputState();
            RebuildFilteredOffers();
        }

        public void OpenRemotePortal(ShopLocation store, long nowMs)
        {
            if (store == null)
            {
                return;
            }

            Open(store, nowMs);
            _isRemotePortal = true;
            _inRestockCatalog = false;
            _inStaffView = false;
            _inFinancialView = false;
            _deliveryMode = RestockDeliveryMode.Courier;
        }

        public void Close()
        {
            _store = null;
            _isRemotePortal = false;
            _inRestockCatalog = false;
            _inStaffView = false;
            _inFinancialView = false;
            _selectedStaffShift = ShopStaffShift.Day;
            _deliveryMode = RestockDeliveryMode.Courier;
            PendingStaffApplicantId = string.Empty;
            _restockCart.Clear();
            _noticeText = string.Empty;
            _noticeUntilMs = 0;
            _canvas.FlushAllTrackedSprites();
            _canvas.ResetInputState();
        }

        public void ClearRestockCart()
        {
            _restockCart.Clear();
        }

        public void PostNotice(string message, bool isPositive, long nowMs)
        {
            _noticeText = message ?? string.Empty;
            _noticePositive = isPositive;
            _noticeUntilMs = nowMs + NoticeDurationMs;
        }

        public void UpdateAndDraw(
            ShopBusinessService service,
            ActiveRestockMission activeMission,
            ItemDefCatalog itemCatalog,
            int bankBalance,
            int inGameHour,
            string catalogPath,
            long nowMs,
            out ShopBusinessUiAction chosenAction,
            out List<ShopItemStockEntry> restockCartItems,
            out bool closed,
            ActiveCourierDelivery activeCourier = null)
        {
            chosenAction = ShopBusinessUiAction.None;
            restockCartItems = null;
            closed = false;

            if (_store == null || service == null)
            {
                return;
            }

            ShopBusinessSpec spec = service.GetSpec(_store.Id);
            if (spec == null)
            {
                Close();
                closed = true;
                return;
            }

            _canvas.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendPause, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendPauseAlternate, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendCancel, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);

            bool inputReady = (nowMs - _openedAtMs) >= 180L;
            bool cancelJustPressed = inputReady &&
                (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendPauseAlternate) ||
                 EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendCancel));

            if (cancelJustPressed)
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                if (_inRestockCatalog)
                {
                    _inRestockCatalog = false;
                    _canvas.FlushAllTrackedSprites();
                    return;
                }

                if (_inStaffView)
                {
                    _inStaffView = false;
                    return;
                }

                if (_inFinancialView)
                {
                    _inFinancialView = false;
                    return;
                }

                Close();
                closed = true;
                return;
            }

            ShopBusinessStatus status = service.GetStatus(_store.Id);
            ShopBusinessRecord rec = service.GetRecord(_store.Id);
            ActiveShopOperationalEvent storeEvent = service.HasOperationalEventFor(_store.Id)
                ? service.ActiveOperationalEvent
                : null;
            bool isManaged = status != ShopBusinessStatus.Available && rec != null;

            if (!isManaged)
            {
                if (_isRemotePortal)
                {
                    Close();
                    closed = true;
                    return;
                }

                _inRestockCatalog = false;
                _inStaffView = false;
                _inFinancialView = false;
            }

            if (_inRestockCatalog && isManaged)
            {
                DrawRestockCatalogView(
                    service,
                    spec,
                    rec,
                    activeMission,
                    activeCourier,
                    itemCatalog,
                    bankBalance,
                    catalogPath,
                    inputReady,
                    nowMs,
                    out chosenAction,
                    out restockCartItems);
                _canvas.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(catalogPath));
                _canvas.FlushStaleSprites();
                return;
            }

            if (_inStaffView && isManaged)
            {
                DrawStaffManagementView(
                    service,
                    spec,
                    rec,
                    bankBalance,
                    inGameHour,
                    catalogPath,
                    inputReady,
                    nowMs,
                    out chosenAction);
                return;
            }

            if (_inFinancialView && isManaged)
            {
                DrawFinancialReportView(
                    service,
                    spec,
                    rec,
                    bankBalance,
                    catalogPath,
                    inputReady);
                return;
            }

            DrawOverviewView(
                service,
                spec,
                status,
                rec,
                storeEvent,
                activeMission,
                bankBalance,
                inGameHour,
                catalogPath,
                inputReady,
                nowMs,
                out chosenAction,
                out closed);
        }

        private void DrawOverviewView(
            ShopBusinessService service,
            ShopBusinessSpec spec,
            ShopBusinessStatus status,
            ShopBusinessRecord rec,
            ActiveShopOperationalEvent storeEvent,
            ActiveRestockMission activeMission,
            int bankBalance,
            int inGameHour,
            string catalogPath,
            bool inputReady,
            long nowMs,
            out ShopBusinessUiAction chosenAction,
            out bool closed)
        {
            chosenAction = ShopBusinessUiAction.None;
            closed = false;

            bool isManaged = status != ShopBusinessStatus.Available && rec != null;
            bool isOwned = status == ShopBusinessStatus.Owned;
            bool isLeased = status == ShopBusinessStatus.Leased;

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float totalW = 1040f;
            const float gap = 16f;
            const float headerH = 74f;
            const float bodyH = 520f;
            float totalH = headerH + gap + bodyH;

            float originX = (screenW - totalW) * 0.5f;
            float originY = (1080f - totalH) * 0.5f;

            float leftW = 582f;
            float rightW = totalW - leftW - gap;
            float rightX = originX + leftW + gap;
            float bodyY = originY + headerH + gap;

            UiKit.Backdrop(_canvas, screenW);

            // 1. Unified Floating Glass Header (consistent with Staff & Restock views)
            InventoryPalette.DrawGlassPanel(_canvas, originX, originY, totalW, headerH);

            string storeTitle = _canvas.FitTextWithEllipsis(_store.Name.ToUpperInvariant(), 420f, 0.38f, Font.ChaletComprimeCologne);
            _canvas.DrawText(storeTitle, originX + 22f, originY + 11f, 0.38f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            float titleW = _canvas.MeasureTextWidth(storeTitle, 0.38f, Font.ChaletComprimeCologne);

            Color statusBg = isOwned ? MatchaSoftBg : (isLeased ? AquaSoftBg : UiColors.AccentSoft);
            Color statusFg = isOwned ? UiColors.Success : (isLeased ? UiColors.CatConsumable : UiColors.Accent);
            DrawStaffPill(
                originX + 22f + titleW + 12f,
                originY + 14f,
                ShopBusinessCatalog.StatusLabel(status),
                statusBg,
                statusFg,
                statusFg,
                0.16f,
                22f);

            string subLine = _isRemotePortal
                ? $"EVOBIZ.LS  •  {_store.Area}  •  Portal Jarak Jauh"
                : $"{_store.Area}  •  {ShopBusinessCatalog.TierLabel(spec.Tier)}";
            _canvas.DrawText(
                _canvas.FitTextWithEllipsis(subLine, 560f, 0.19f, Font.ChaletLondon),
                originX + 22f,
                originY + 46f,
                0.19f,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);

            const float closeW = 104f;
            const float closeH = 34f;
            float closeX = originX + totalW - 20f - closeW;
            float closeY = originY + (headerH - closeH) * 0.5f;
            if (DrawCleanButton(closeX, closeY, closeW, closeH, "ESC  Tutup", SubtleSurfaceBg, UiColors.Text, inputReady, textScale: 0.20f))
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                Close();
                closed = true;
                return;
            }

            float bankRightX = closeX - 22f;
            _canvas.DrawRect(bankRightX + 11f, originY + 16f, 1f, headerH - 32f, UiColors.Divider);
            _canvas.DrawText("MAZE BANK", bankRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(
                InventoryPalette.Cash(bankBalance),
                bankRightX,
                originY + 29f,
                0.33f,
                UiColors.Success,
                Alignment.Right,
                Font.ChaletComprimeCologne);

            // 2. Left Floating Glass Panel: Live Store Condition & Performance
            InventoryPalette.DrawGlassPanel(_canvas, originX, bodyY, leftW, bodyH);
            DrawLeftOverviewPanel(originX, bodyY, leftW, bodyH, spec, status, rec, storeEvent, service.GetLastSaleAmount(_store.Id), inGameHour);

            // 3. Right Floating Glass Panel: Actions, Contracts & Cost Snapshot
            InventoryPalette.DrawGlassPanel(_canvas, rightX, bodyY, rightW, bodyH);
            chosenAction = DrawRightActionPanel(rightX, bodyY, rightW, bodyH, service, spec, status, rec, storeEvent, activeMission, bankBalance, inputReady, nowMs);

            // 4. Virtual Mouse Cursor Overlay
            _canvas.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(catalogPath));
        }

        // =========================================================================
        // SHOPUI-STYLE RESTOK CATALOG & CART MODE
        // =========================================================================

        private void DrawRestockCatalogView(
            ShopBusinessService service,
            ShopBusinessSpec spec,
            ShopBusinessRecord rec,
            ActiveRestockMission activeMission,
            ActiveCourierDelivery activeCourier,
            ItemDefCatalog itemCatalog,
            int bankBalance,
            string catalogPath,
            bool inputReady,
            long nowMs,
            out ShopBusinessUiAction chosenAction,
            out List<ShopItemStockEntry> restockCartItems)
        {
            chosenAction = ShopBusinessUiAction.None;
            restockCartItems = null;

            RestockBounds layout = ComputeRestockBounds(GameScreen.AspectRatio);
            UiKit.Backdrop(_canvas, layout.ScreenW);

            // 1. Split Floating Glass Header (matches ShopUi exactly)
            if (DrawRestockHeader(layout.HeaderLeft, layout.HeaderRight, service, itemCatalog, bankBalance, inputReady))
            {
                _inRestockCatalog = false;
                _canvas.FlushAllTrackedSprites();
                return;
            }

            // 2. Left 3-Column Product Gallery Grid
            DrawRestockGrid(layout, service, itemCatalog, catalogPath, inputReady);

            // 3. Right Restock Cart & Checkout Panel
            DrawRestockCartPanel(
                layout.CartPanel,
                service,
                spec,
                rec,
                activeMission,
                activeCourier,
                itemCatalog,
                bankBalance,
                catalogPath,
                inputReady,
                nowMs,
                out chosenAction,
                out restockCartItems);

            // 4. Bottom Notice Toast
            if (!string.IsNullOrEmpty(_noticeText) && nowMs <= _noticeUntilMs)
            {
                float toastW = layout.HeaderRight.Right - layout.HeaderLeft.X;
                float ty = layout.GridPanel.Bottom + 14f;
                InventoryPalette.DrawGlassPanel(_canvas, layout.HeaderLeft.X, ty, toastW, 38f);
                Color col = _noticePositive ? UiColors.Success : UiColors.Accent;
                _canvas.DrawTextCenteredY(
                    _canvas.FitTextWithEllipsis(_noticeText, toastW - 28f, 0.22f, Font.ChaletLondon),
                    layout.HeaderLeft.X + toastW * 0.5f,
                    ty,
                    38f,
                    0.22f,
                    col,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
        }

        private static RestockBounds ComputeRestockBounds(float aspectRatio)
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

            return new RestockBounds(screenW, headerLeft, headerRight, gridPanel, gridViewport, scrollTrack, cartPanel, cellW, cellH);
        }

        private bool DrawRestockHeader(
            InventoryUiLayout.RectF left,
            InventoryUiLayout.RectF right,
            ShopBusinessService service,
            ItemDefCatalog itemCatalog,
            int bankBalance,
            bool inputReady)
        {
            // Left floating glass header: Back + Title + Category Pills
            InventoryPalette.DrawGlassPanel(_canvas, left.X, left.Y, left.W, left.H);

            const float backBtnH = 32f;
            float backBtnY = left.Y + (left.H - backBtnH) * 0.5f;
            if (UiKit.BackButton(_canvas, left.X + 10f, backBtnY, backBtnH, out float backW, allowClick: inputReady && !_waitAcceptRelease))
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                return true;
            }

            float divX = left.X + 10f + backW + 6f;
            _canvas.DrawRect(divX, left.Y + (left.H - 22f) * 0.5f, 1f, 22f, UiColors.Divider);

            const float pillH = 28f;
            const float pillGap = 6f;
            float pillY = left.Y + (left.H - pillH) * 0.5f;
            float totalTabsW = 0f;
            float[] tabWidths = new float[RestockCategories.Length];
            for (int i = 0; i < RestockCategories.Length; i++)
            {
                string lbl = ShortCategoryLabel(RestockCategories[i]);
                float tw = _canvas.MeasureTextWidth(lbl, 0.20f, Font.ChaletLondon);
                tabWidths[i] = Math.Max(52f, tw + 18f);
                totalTabsW += tabWidths[i] + (i > 0 ? pillGap : 0f);
            }

            float tabsStartX = left.Right - 14f - totalTabsW;
            float titleX = divX + 12f;
            float titleMaxW = Math.Max(100f, tabsStartX - titleX - 12f);
            string title = "RESTOK  " + (_store != null ? _store.Name.ToUpperInvariant() : "TOKO");
            _canvas.DrawTextCenteredY(
                _canvas.FitTextWithEllipsis(title, titleMaxW, 0.33f, Font.ChaletComprimeCologne),
                titleX,
                left.Y,
                left.H,
                0.33f,
                UiColors.Text,
                Alignment.Left,
                Font.ChaletComprimeCologne);

            float tabX = tabsStartX;
            for (int i = 0; i < RestockCategories.Length; i++)
            {
                ShopCategory cat = RestockCategories[i];
                string lbl = ShortCategoryLabel(cat);
                float tw = tabWidths[i];
                bool active = _restockCategory == cat;
                bool hovered = inputReady && _canvas.Hit(tabX, pillY, tw, pillH);

                Color pillBg = active ? UiColors.AccentSoft : (hovered ? UiColors.SlotHover : UiColors.Slot);
                Color pillBorder = active ? UiColors.Accent : (hovered ? UiColors.GlassBorderHover : UiColors.GlassBorder);
                Color pillFg = active ? UiColors.Accent : (hovered ? UiColors.Text : UiColors.TextSecondary);

                _canvas.DrawRect(tabX, pillY, tw, pillH, pillBg);
                _canvas.DrawOutline(tabX, pillY, tw, pillH, 1f, pillBorder);
                _canvas.DrawTextCenteredY(lbl, tabX + tw * 0.5f, pillY, pillH, 0.20f, pillFg, Alignment.Center, Font.ChaletLondon);

                if (hovered && _canvas.LeftJustPressed && !active)
                {
                    _restockCategory = cat;
                    _targetScrollRow = 0f;
                    _currentScrollRow = 0f;
                    _lastScrollFrameMs = 0;
                    _selectedOfferIndex = 0;
                    RebuildFilteredOffers();
                }

                tabX += tw + pillGap;
            }

            // Right floating glass header: Stok Etalase bar + Maze Bank
            InventoryPalette.DrawGlassPanel(_canvas, right.X, right.Y, right.W, right.H);

            string bankText = InventoryPalette.Cash(bankBalance);
            float bankW = Math.Max(
                _canvas.MeasureTextWidth(bankText, 0.24f, Font.ChaletLondon),
                _canvas.MeasureTextWidth("MAZE BANK", 0.16f, Font.ChaletLondon));
            float bankRightX = right.Right - 14f;
            _canvas.DrawText("MAZE BANK", bankRightX, right.Y + 7f, 0.16f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(bankText, bankRightX, right.Y + 23f, 0.24f, UiColors.Success, Alignment.Right, Font.ChaletLondon);

            float rightDivX = bankRightX - bankW - 12f;
            _canvas.DrawRect(rightDivX, right.Y + (right.H - 22f) * 0.5f, 1f, 22f, UiColors.Divider);

            Func<string, ItemDef> resolveDef = name => itemCatalog != null && itemCatalog.TryGet(name, out ItemDef d) ? d : null;
            service.GetWarehouseUsage(_store.Id, resolveDef, out float usedKg, out float maxKg, out _, out _);
            float frac = maxKg > 0.01f ? EvoVMath.ClampFloat(usedKg / maxKg, 0f, 1f) : 0f;
            Color barFill = frac >= 0.95f
                ? UiColors.Accent
                : (frac >= 0.80f ? UiColors.Warning : UiColors.Success);

            float barX = right.X + 14f;
            float barAreaW = Math.Max(100f, rightDivX - 12f - barX);
            string capText = string.Format(CultureInfo.InvariantCulture, "{0:0.0}/{1:0} kg", usedKg, maxKg);
            _canvas.DrawText("KAPASITAS GUDANG", barX, right.Y + 8f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(capText, barX + barAreaW, right.Y + 8f, 0.18f, barFill, Alignment.Right, Font.ChaletLondon);
            UiKit.ProgressBar(_canvas, barX, right.Y + 30f, barAreaW, 7f, frac, fillColor: barFill);

            return false;
        }

        private void DrawRestockGrid(
            RestockBounds layout,
            ShopBusinessService service,
            ItemDefCatalog itemCatalog,
            string catalogPath,
            bool inputReady)
        {
            InventoryPalette.DrawGlassPanel(_canvas, layout.GridPanel.X, layout.GridPanel.Y, layout.GridPanel.W, layout.GridPanel.H);

            int totalOffers = _filteredOffers.Count;
            if (totalOffers == 0)
            {
                _canvas.DrawTextCenteredY(
                    "Tidak ada barang di kategori ini.",
                    layout.GridPanel.X + layout.GridPanel.W * 0.5f,
                    layout.GridPanel.Y,
                    layout.GridPanel.H,
                    0.28f,
                    InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                return;
            }

            int totalRows = (totalOffers + GridCols - 1) / GridCols;
            int maxScroll = Math.Max(0, totalRows - VisibleRows);
            int nowMs = Game.GameTime;

            if (maxScroll > 0 && _canvas.Hit(layout.GridPanel.X, layout.GridPanel.Y, layout.GridPanel.W, layout.GridPanel.H))
            {
                if (_canvas.ScrollUp)
                {
                    _targetScrollRow = EvoVMath.ClampFloat(_targetScrollRow - 1f, 0f, maxScroll);
                }
                else if (_canvas.ScrollDown)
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
            Func<string, ItemDef> resolveDef = name => itemCatalog != null && itemCatalog.TryGet(name, out ItemDef d) ? d : null;
            List<ShopItemStockEntry> cartSnapshot = BuildCartSnapshot();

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
                    ItemDef def = null;
                    itemCatalog?.TryGet(offer.ItemName, out def);

                    float sx = vp.X + col * (cellW + CellGap);
                    int curStock = service.GetItemStock(_store.Id, _store.Brand, offer.ItemName, out _);
                    int inCartQty = GetRestockCartQuantity(offer.ItemName);
                    int maxAddable = service.GetWarehouseMaxAddableUnits(_store.Id, offer.ItemName, cartSnapshot, resolveDef);

                    bool warehouseFullForItem = maxAddable <= 0;
                    bool selected = idx == _selectedOfferIndex;
                    bool hover = drawContent && _canvas.Hit(sx, cy, cellW, ch);

                    Color bg = ScaleAlpha(
                        selected
                            ? InventoryPalette.SlotActive
                            : (hover ? InventoryPalette.SlotHover : UiColors.GlassSlotBg),
                        warehouseFullForItem ? rowAlpha * 0.72f : rowAlpha);
                    Color border = ScaleAlpha(
                        selected || inCartQty > 0
                            ? InventoryPalette.Accent
                            : (hover ? UiColors.GlassBorderHover : UiColors.GlassBorder),
                        rowAlpha);

                    _canvas.DrawRect(sx, cy, cellW, ch, bg);
                    if (ch > 4f)
                    {
                        _canvas.DrawOutline(sx, cy, cellW, ch, selected ? 2f : 1f, border);
                    }

                    if (!drawContent)
                    {
                        continue;
                    }

                    // Top-right price width (precomputed so top-left badges never collide)
                    int unitCost = GetDisplayUnitWholesaleCost(offer);
                    string priceTag = InventoryPalette.Cash(unitCost);
                    float pw = Math.Max(40f, _canvas.MeasureTextWidth(priceTag, 0.21f, Font.ChaletLondon) + 12f);

                    // Top-left: Cart badge (+N) and/or warehouse stock badge (STOK N / HABIS)
                    if (sy + 6f >= clipTop && sy + 26f <= clipBottom)
                    {
                        float leftX = sx + 7f;
                        float maxLeftRight = sx + cellW - pw - 11f;

                        if (inCartQty > 0)
                        {
                            string cartTag = "+" + inCartQty.ToString(CultureInfo.InvariantCulture);
                            float cw = Math.Max(30f, _canvas.MeasureTextWidth(cartTag, 0.19f, Font.ChaletLondon) + 12f);
                            _canvas.DrawRect(leftX, sy + 7f, cw, 19f, ScaleAlpha(UiColors.Accent, rowAlpha));
                            _canvas.DrawTextCenteredY(cartTag, leftX + cw * 0.5f, sy + 7f, 19f, 0.19f, ScaleAlpha(UiColors.OnAccent, rowAlpha), Alignment.Center, Font.ChaletLondon);
                            leftX += cw + 4f;
                        }

                        string stockTag = curStock <= 0
                            ? "HABIS"
                            : string.Format(CultureInfo.InvariantCulture, "STOK {0}", curStock);
                        float sw = curStock <= 0
                            ? 46f
                            : Math.Max(46f, _canvas.MeasureTextWidth(stockTag, 0.17f, Font.ChaletLondon) + 12f);
                        if (leftX + sw <= maxLeftRight)
                        {
                            Color stockBg = curStock <= 0 ? UiColors.AccentSoft : InventoryPalette.BadgeBg;
                            Color stockFg = curStock <= 0
                                ? UiColors.Accent
                                : (curStock <= 5 ? UiColors.Warning : UiColors.Success);
                            _canvas.DrawRect(leftX, sy + 7f, sw, 19f, ScaleAlpha(stockBg, rowAlpha));
                            _canvas.DrawTextCenteredY(stockTag, leftX + sw * 0.5f, sy + 7f, 19f, 0.17f, ScaleAlpha(stockFg, rowAlpha), Alignment.Center, Font.ChaletLondon);
                        }
                    }

                    // Top-right: Wholesale unit price badge
                    if (sy + 6f >= clipTop && sy + 27f <= clipBottom)
                    {
                        _canvas.DrawRect(sx + cellW - pw - 7f, sy + 7f, pw, 20f, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _canvas.DrawTextCenteredY(priceTag, sx + cellW - 7f - pw * 0.5f, sy + 7f, 20f, 0.21f, ScaleAlpha(UiColors.CatConsumable, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    // Center icon with smooth edge clipping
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
                        string iconPath = InventorySlotPainter.GetIconPath(def, catalogPath);
                        InventorySlotPainter.DrawItemIcon(
                            _canvas,
                            def,
                            iconX,
                            iconY,
                            iconSize,
                            ScaleAlpha(InventoryPalette.White, rowAlpha * iconAlpha),
                            iconPath);
                    }

                    // Item name cleanly above quick-add buttons (stock moved to top-left badge)
                    float nameY = sy + cellH - 48f;
                    if (nameY >= clipTop && nameY + 18f <= clipBottom)
                    {
                        string label = def != null && !string.IsNullOrWhiteSpace(def.Label) ? def.Label : offer.ItemName;
                        string fitted = _canvas.FitTextWithEllipsis(label, cellW - 14f, 0.21f, Font.ChaletLondon);
                        _canvas.DrawText(fitted, sx + cellW * 0.5f, nameY, 0.21f, ScaleAlpha(InventoryPalette.Text, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    // Quick-add buttons (+1, +5, +10) along card bottom (bounded by warehouse capacity)
                    const float qBtnH = 22f;
                    float qBtnY = sy + cellH - qBtnH - 6f;
                    bool quickClicked = false;
                    if (qBtnY >= clipTop && qBtnY + qBtnH <= clipBottom)
                    {
                        const float qGap = 4f;
                        float qBtnW = (cellW - 14f - qGap * 2f) / 3f;
                        float q1X = sx + 7f;
                        float q5X = q1X + qBtnW + qGap;
                        float q10X = q5X + qBtnW + qGap;

                        bool canAddMore = inputReady && maxAddable > 0;
                        if (DrawQuickAddButton("+1", q1X, qBtnY, qBtnW, qBtnH, canAddMore, rowAlpha))
                        {
                            _selectedOfferIndex = idx;
                            AddToRestockCart(offer, Math.Min(1, maxAddable));
                            cartSnapshot = BuildCartSnapshot();
                            quickClicked = true;
                        }

                        if (DrawQuickAddButton("+5", q5X, qBtnY, qBtnW, qBtnH, canAddMore, rowAlpha))
                        {
                            _selectedOfferIndex = idx;
                            AddToRestockCart(offer, Math.Min(5, maxAddable));
                            cartSnapshot = BuildCartSnapshot();
                            quickClicked = true;
                        }

                        if (DrawQuickAddButton("+10", q10X, qBtnY, qBtnW, qBtnH, canAddMore, rowAlpha))
                        {
                            _selectedOfferIndex = idx;
                            AddToRestockCart(offer, Math.Min(10, maxAddable));
                            cartSnapshot = BuildCartSnapshot();
                            quickClicked = true;
                        }
                    }

                    if (!quickClicked && inputReady && hover && _canvas.LeftJustPressed)
                    {
                        _selectedOfferIndex = idx;
                    }
                }
            }

            DrawRestockScrollbar(layout.ScrollTrack, _currentScrollRow, totalRows, maxScroll);
        }

        private void DrawRestockCartPanel(
            InventoryUiLayout.RectF panel,
            ShopBusinessService service,
            ShopBusinessSpec spec,
            ShopBusinessRecord rec,
            ActiveRestockMission activeMission,
            ActiveCourierDelivery activeCourier,
            ItemDefCatalog itemCatalog,
            int bankBalance,
            string catalogPath,
            bool inputReady,
            long nowMs,
            out ShopBusinessUiAction chosenAction,
            out List<ShopItemStockEntry> restockCartItems)
        {
            chosenAction = ShopBusinessUiAction.None;
            restockCartItems = null;

            InventoryPalette.DrawGlassPanel(_canvas, panel.X, panel.Y, panel.W, panel.H);

            const float pad = 16f;
            float innerX = panel.X + pad;
            float innerW = panel.W - pad * 2f;
            float curY = panel.Y + pad;

            // 1. Selected Item Preview Card
            const float previewCardH = 84f;
            _canvas.DrawRect(innerX, curY, innerW, previewCardH, UiColors.BgSolid);

            if (_filteredOffers.Count > 0 && _selectedOfferIndex >= 0 && _selectedOfferIndex < _filteredOffers.Count)
            {
                ShopOffer selOffer = _filteredOffers[_selectedOfferIndex];
                ItemDef selDef = null;
                itemCatalog?.TryGet(selOffer.ItemName, out selDef);
                int selStock = service.GetItemStock(_store.Id, _store.Brand, selOffer.ItemName, out int selCap);
                int unitCost = GetDisplayUnitWholesaleCost(selOffer);

                const float iconSize = 54f;
                string iconPath = InventorySlotPainter.GetIconPath(selDef, catalogPath);
                InventorySlotPainter.DrawItemIcon(_canvas, selDef, innerX + 12f, curY + (previewCardH - iconSize) * 0.5f, iconSize, InventoryPalette.White, iconPath);

                float infoX = innerX + 76f;
                float infoW = innerW - 86f;
                string title = selDef != null && !string.IsNullOrWhiteSpace(selDef.Label) ? selDef.Label : selOffer.ItemName;
                _canvas.DrawText(_canvas.FitTextWithEllipsis(title, infoW, 0.30f, Font.ChaletComprimeCologne), infoX, curY + 8f, 0.30f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

                string meta = $"Grosir {InventoryPalette.Cash(unitCost)}  |  Jual {InventoryPalette.Cash(selOffer.Price)}";
                _canvas.DrawText(_canvas.FitTextWithEllipsis(meta, infoW, 0.19f, Font.ChaletLondon), infoX, curY + 34f, 0.19f, UiColors.CatConsumable, Alignment.Left, Font.ChaletLondon);

                float unitWeightKg = selDef != null && selDef.WeightGrams > 0f ? selDef.WeightGrams / 1000f : 0f;
                string stockLine = unitWeightKg > 0f
                    ? string.Format(CultureInfo.InvariantCulture, "Stok gudang: {0} unit  |  {1:0.##} kg/unit", selStock, unitWeightKg)
                    : string.Format(CultureInfo.InvariantCulture, "Stok gudang: {0} unit", selStock);
                _canvas.DrawText(_canvas.FitTextWithEllipsis(stockLine, infoW, 0.18f, Font.ChaletLondon), infoX, curY + 55f, 0.18f, selStock <= 0 ? UiColors.Accent : (selStock <= 5 ? UiColors.Warning : UiColors.Success), Alignment.Left, Font.ChaletLondon);
            }
            else
            {
                _canvas.DrawTextCenteredY("Pilih barang di katalog untuk melihat detail.", innerX + innerW * 0.5f, curY, previewCardH, 0.21f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
            }

            curY += previewCardH + 12f;

            Func<string, ItemDef> resolveDef = name => itemCatalog != null && itemCatalog.TryGet(name, out ItemDef d) ? d : null;

            // 2. Cart Header + ISI SEMUA + KOSONGKAN
            int totalUnits = 0;
            for (int i = 0; i < _restockCart.Count; i++)
            {
                totalUnits += _restockCart[i].Quantity;
            }

            _canvas.DrawText("KERANJANG RESTOK", innerX, curY, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            // ISI SEMUA shortcut button
            const float fillAllW = 70f;
            float clearW = _restockCart.Count > 0 ? 68f : 0f;
            float fillAllX = innerX + innerW - fillAllW - (clearW > 0f ? clearW + 8f : 0f);
            bool fillAllHover = inputReady && _canvas.Hit(fillAllX, curY - 2f, fillAllW, 20f);
            _canvas.DrawText("ISI SEMUA", fillAllX + fillAllW, curY, 0.18f, fillAllHover ? UiColors.Success : UiColors.CatConsumable, Alignment.Right, Font.ChaletLondon);
            if (fillAllHover && _canvas.LeftJustPressed)
            {
                FillCartWithAllMissingItems(service, resolveDef);
            }

            if (_restockCart.Count > 0)
            {
                float clearX = innerX + innerW - clearW;
                bool clearHover = inputReady && _canvas.Hit(clearX, curY - 2f, clearW, 20f);
                _canvas.DrawText("KOSONG", innerX + innerW, curY, 0.18f, clearHover ? UiColors.DestructiveHover : UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
                if (clearHover && _canvas.LeftJustPressed)
                {
                    _restockCart.Clear();
                }
            }

            curY += 24f;
            _canvas.DrawRect(innerX, curY, innerW, 1f, UiColors.Divider);
            curY += 8f;

            // Reserve bottom checkout summary, delivery toggle & CTA button
            const float buyBtnH = 40f;
            float buyBtnY = panel.Bottom - pad - buyBtnH;
            const float summaryH = 108f;
            float summaryY = buyBtnY - 10f - summaryH;
            const float modeToggleH = 28f;
            float modeToggleY = summaryY - 8f - modeToggleH;
            float cartListH = Math.Max(60f, modeToggleY - curY - 8f);

            // 3. Cart Items List
            if (_restockCart.Count == 0)
            {
                _canvas.DrawRect(innerX, curY, innerW, cartListH, UiColors.EmptySlot);
                _canvas.DrawOutline(innerX, curY, innerW, cartListH, 1f, UiColors.Divider);
                _canvas.DrawTextCenteredY("Keranjang restok kosong", innerX + innerW * 0.5f, curY, cartListH - 22f, 0.24f, UiColors.TextSecondary, Alignment.Center, Font.ChaletLondon);
                _canvas.DrawTextCenteredY("Klik +1, +5, +10 atau ISI SEMUA", innerX + innerW * 0.5f, curY + 20f, cartListH - 22f, 0.19f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
            }
            else
            {
                const float rowH = 36f;
                const float rowGap = 6f;
                int visibleCount = Math.Min(_restockCart.Count, MaxVisibleCartRows);
                List<ShopItemStockEntry> rowCartSnap = BuildCartSnapshot();
                for (int i = 0; i < visibleCount; i++)
                {
                    RestockCartEntry entry = _restockCart[i];
                    ItemDef def = null;
                    itemCatalog?.TryGet(entry.Offer.ItemName, out def);
                    int maxAddMore = service.GetWarehouseMaxAddableUnits(_store.Id, entry.Offer.ItemName, rowCartSnap, resolveDef);

                    float ry = curY + i * (rowH + rowGap);
                    _canvas.DrawRect(innerX, ry, innerW, rowH, UiColors.Slot);
                    _canvas.DrawOutline(innerX, ry, innerW, rowH, 1f, UiColors.GlassBorder);

                    const float ctrlSize = 22f;
                    const float ctrlGap = 4f;
                    float ctrlY = ry + (rowH - ctrlSize) * 0.5f;
                    float remX = innerX + innerW - 6f - ctrlSize;
                    float plusX = remX - ctrlGap - ctrlSize;
                    const float qtyW = 28f;
                    float qtyX = plusX - ctrlGap - qtyW;
                    float minusX = qtyX - ctrlGap - ctrlSize;

                    string name = def != null && !string.IsNullOrWhiteSpace(def.Label) ? def.Label : entry.Offer.ItemName;
                    float nameMaxW = Math.Max(60f, minusX - (innerX + 10f) - 8f);
                    _canvas.DrawText(_canvas.FitTextWithEllipsis(name, nameMaxW, 0.21f, Font.ChaletLondon), innerX + 10f, ry + 3f, 0.21f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

                    int linePrice = GetDisplayUnitWholesaleCost(entry.Offer) * entry.Quantity;
                    _canvas.DrawText(InventoryPalette.Cash(linePrice), innerX + 10f, ry + 19f, 0.18f, UiColors.CatConsumable, Alignment.Left, Font.ChaletLondon);

                    if (DrawTinyCartButton("-", minusX, ctrlY, ctrlSize, ctrlSize, inputReady))
                    {
                        entry.Quantity--;
                        if (entry.Quantity <= 0)
                        {
                            _restockCart.RemoveAt(i);
                            break;
                        }
                        rowCartSnap = BuildCartSnapshot();
                    }

                    _canvas.DrawTextCenteredY(entry.Quantity.ToString(CultureInfo.InvariantCulture), qtyX + qtyW * 0.5f, ctrlY, ctrlSize, 0.20f, UiColors.Text, Alignment.Center, Font.ChaletLondon);

                    if (DrawTinyCartButton("+", plusX, ctrlY, ctrlSize, ctrlSize, inputReady && maxAddMore > 0))
                    {
                        entry.Quantity++;
                        rowCartSnap = BuildCartSnapshot();
                    }

                    if (DrawTinyCartButton("x", remX, ctrlY, ctrlSize, ctrlSize, inputReady, destructive: true))
                    {
                        _restockCart.RemoveAt(i);
                        break;
                    }
                }

                if (_restockCart.Count > visibleCount)
                {
                    float moreY = curY + visibleCount * (rowH + rowGap);
                    _canvas.DrawText($"+{_restockCart.Count - visibleCount} barang lainnya ({totalUnits} unit total)", innerX + 4f, moreY, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                }
            }

            // 4. Delivery Mode Toggle: KURIR NPC | LOGISTIK | ANTAR SENDIRI
            DrawDeliveryModeToggle(innerX, modeToggleY, innerW, modeToggleH, inputReady);

            // 5. Live Checkout Summary
            ShopBusinessRecord storeRec = service.GetRecord(_store.Id);
            bool hasLogisticsStaff = storeRec?.LogisticsStaff != null;
            bool isCourier = _deliveryMode == RestockDeliveryMode.Courier;
            bool isLogistics = _deliveryMode == RestockDeliveryMode.Logistics;
            bool isSelf = _deliveryMode == RestockDeliveryMode.Self;

            List<ShopItemStockEntry> snapshot = BuildCartSnapshot();
            int totalCost;
            int validUnits;
            int goodsSubtotal;
            int deliveryFee = 0;
            int logisticsDiscount = 0;
            float logisticsCartKg = 0f;
            if (isLogistics)
            {
                totalCost = service.ComputeLogisticsCartRestockCost(
                    _store.Id,
                    snapshot,
                    out validUnits,
                    out goodsSubtotal,
                    out logisticsDiscount,
                    out logisticsCartKg);
            }
            else
            {
                totalCost = service.ComputeCartRestockCost(
                    _store.Id,
                    snapshot,
                    isSelf,
                    out validUnits,
                    out goodsSubtotal,
                    out deliveryFee);
            }

            int remainingBank = bankBalance - totalCost;
            bool overBudget = !isSelf && remainingBank < 0;
            bool missionConflict = isSelf && activeMission != null;
            bool courierConflict = isCourier
                && activeCourier != null
                && activeCourier.Stage != ShopCourierDeliveryStage.Departing;
            bool noLogisticsStaff = isLogistics && !hasLogisticsStaff;
            bool logisticsTrauma = isLogistics && hasLogisticsStaff && storeRec.LogisticsStaff.IsOnTraumaLeave;
            bool logisticsBusy = isLogistics && hasLogisticsStaff && storeRec.LogisticsTripRemainingMs > 0L;
            float maxLogisticsTripKg = hasLogisticsStaff
                ? ShopStaffCatalog.GetLogisticsMaxTripWeightKg(storeRec.LogisticsStaff)
                : 0f;
            bool overLogisticsWeight = isLogistics
                && hasLogisticsStaff
                && validUnits > 0
                && logisticsCartKg > maxLogisticsTripKg + 0.05f;

            service.GetWarehouseUsage(_store.Id, resolveDef, out float curKg, out float maxKg, out _, out _);
            bool fitsWarehouse = service.CanWarehouseFitCart(
                _store.Id,
                snapshot,
                resolveDef,
                out float cartKg,
                out _,
                out int neededNewSlots,
                out int freeSlots);
            bool overWarehouseSlots = validUnits > 0 && neededNewSlots > freeSlots;
            bool overWarehouseWeight = validUnits > 0 && !fitsWarehouse && !overWarehouseSlots;

            string validationError = string.Empty;
            if (missionConflict)
            {
                validationError = "Misi antar stok lain masih aktif.";
            }
            else if (courierConflict)
            {
                validationError = "Kurir lain sedang dalam pengiriman.";
            }
            else if (noLogisticsStaff)
            {
                validationError = "Belum ada karyawan Logistik.";
            }
            else if (logisticsTrauma)
            {
                validationError = "Karyawan Logistik sedang cuti trauma.";
            }
            else if (logisticsBusy)
            {
                validationError = "Logistik sedang dalam perjalanan.";
            }
            else if (overLogisticsWeight)
            {
                validationError = string.Format(
                    CultureInfo.InvariantCulture,
                    "Muatan melebihi kapasitas ({0:0} kg/trip).",
                    maxLogisticsTripKg);
            }
            else if (overWarehouseSlots)
            {
                validationError = "Slot gudang tidak mencukupi.";
            }
            else if (overWarehouseWeight)
            {
                validationError = "Kapasitas berat gudang penuh.";
            }
            else if (overBudget)
            {
                validationError = "Saldo Maze Bank tidak mencukupi.";
            }

            float projKg = curKg + cartKg;

            _canvas.DrawRect(innerX, summaryY, innerW, summaryH, UiColors.BgSolid);
            if (!string.IsNullOrEmpty(validationError))
            {
                _canvas.DrawOutline(innerX, summaryY, innerW, summaryH, 1f, UiColors.Warning);
            }

            float sy1 = summaryY + 7f;
            _canvas.DrawText("SUBTOTAL BARANG", innerX + 10f, sy1, 0.18f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(InventoryPalette.Cash(goodsSubtotal), innerX + innerW - 10f, sy1, 0.21f, UiColors.Text, Alignment.Right, Font.ChaletLondon);

            float sy2 = summaryY + 27f;
            string feeLabel;
            string feeValue;
            Color feeColor;
            if (isLogistics)
            {
                if (logisticsDiscount > 0)
                {
                    feeLabel = "DISKON LOGISTIK (-5%)";
                    feeValue = "-" + InventoryPalette.Cash(logisticsDiscount);
                    feeColor = UiColors.Success;
                }
                else
                {
                    feeLabel = "ONGKOS LOGISTIK";
                    feeValue = "GRATIS";
                    feeColor = UiColors.Success;
                }
            }
            else if (isSelf)
            {
                feeLabel = "ONGKOS KIRIM";
                feeValue = "GRATIS";
                feeColor = UiColors.Success;
            }
            else
            {
                feeLabel = "ONGKOS KURIR (15%, min $50)";
                feeValue = deliveryFee > 0 ? "+" + InventoryPalette.Cash(deliveryFee) : "$0";
                feeColor = UiColors.CatConsumable;
            }

            _canvas.DrawText(feeLabel, innerX + 10f, sy2, 0.18f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(feeValue, innerX + innerW - 10f, sy2, 0.20f, feeColor, Alignment.Right, Font.ChaletLondon);

            float sy3 = summaryY + 47f;
            _canvas.DrawText("SISA MAZE BANK", innerX + 10f, sy3, 0.18f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            string remText = remainingBank < 0 ? "-" + InventoryPalette.Cash(-remainingBank) : InventoryPalette.Cash(remainingBank);
            _canvas.DrawText(remText, innerX + innerW - 10f, sy3, 0.20f, remainingBank < 0 ? UiColors.DestructiveHover : UiColors.Success, Alignment.Right, Font.ChaletLondon);

            float sy4 = summaryY + 68f;
            string capSim = isLogistics && hasLogisticsStaff
                ? string.Format(CultureInfo.InvariantCulture, "MUATAN: {0:0.0}/{1:0} kg  |  GUDANG: {2:0.0}/{3:0} kg", logisticsCartKg, maxLogisticsTripKg, projKg, maxKg)
                : string.Format(CultureInfo.InvariantCulture, "GUDANG: {0:0.0} -> {1:0.0}/{2:0} kg (+{3} unit)", curKg, projKg, maxKg, validUnits);
            _canvas.DrawText(_canvas.FitTextWithEllipsis(capSim, innerW - 20f, 0.18f, Font.ChaletLondon), innerX + 10f, sy4, 0.18f, (overWarehouseWeight || overWarehouseSlots || overLogisticsWeight) ? UiColors.Warning : UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            float barX = innerX + 10f;
            float barW = innerW - 20f;
            float barY = summaryY + 89f;
            const float barH = 7f;
            _canvas.DrawRect(barX, barY, barW, barH, UiColors.EmptySlot);
            float curFrac = maxKg > 0.01f ? EvoVMath.ClampFloat(curKg / maxKg, 0f, 1f) : 0f;
            float projFrac = maxKg > 0.01f ? EvoVMath.ClampFloat(projKg / maxKg, 0f, 1f) : 0f;
            if (projFrac > curFrac)
            {
                Color addCol = overWarehouseWeight ? UiColors.Accent : UiColors.CatConsumable;
                _canvas.DrawRect(barX + barW * curFrac, barY, barW * (projFrac - curFrac), barH, addCol);
            }
            if (curFrac > 0f)
            {
                _canvas.DrawRect(barX, barY, barW * curFrac, barH, UiColors.Success);
            }

            // 6. Primary Order Button
            bool canSubmit = inputReady && validUnits > 0 && string.IsNullOrEmpty(validationError);
            string ctaLabel;
            if (validUnits <= 0)
            {
                ctaLabel = isSelf
                    ? "MULAI ANTAR SENDIRI"
                    : (isLogistics ? "SURUH LOGISTIK" : "PESAN RESTOK KURIR");
            }
            else if (!string.IsNullOrEmpty(validationError))
            {
                ctaLabel = validationError;
            }
            else
            {
                ctaLabel = isSelf
                    ? $"ANTAR SENDIRI ({InventoryPalette.Cash(totalCost)})"
                    : (isLogistics
                        ? $"SURUH LOGISTIK ({InventoryPalette.Cash(totalCost)})"
                        : $"PESAN KURIR ({InventoryPalette.Cash(totalCost)})");
            }

            if (DrawPayButton(ctaLabel, innerX, buyBtnY, innerW, buyBtnH, canSubmit, UiColors.Accent))
            {
                chosenAction = isSelf
                    ? ShopBusinessUiAction.StartSelfRestockCart
                    : (isLogistics
                        ? ShopBusinessUiAction.OrderLogisticsRestockCart
                        : ShopBusinessUiAction.OrderRestockCart);
                restockCartItems = snapshot;
            }
        }

        private void DrawDeliveryModeToggle(float x, float y, float w, float h, bool inputReady)
        {
            const float gap = 6f;
            float btnW = (w - gap * 2f) / 3f;

            DrawDeliveryModeButton(x, y, btnW, h, "KURIR NPC", RestockDeliveryMode.Courier, inputReady);
            DrawDeliveryModeButton(x + btnW + gap, y, btnW, h, "LOGISTIK", RestockDeliveryMode.Logistics, inputReady);
            DrawDeliveryModeButton(x + (btnW + gap) * 2f, y, btnW, h, "ANTAR SENDIRI", RestockDeliveryMode.Self, inputReady);
        }

        private void DrawDeliveryModeButton(float x, float y, float w, float h, string label, RestockDeliveryMode mode, bool inputReady)
        {
            bool active = _deliveryMode == mode;
            bool hover = inputReady && !active && _canvas.Hit(x, y, w, h);
            Color bg = active ? AquaSoftBg : (hover ? UiColors.SlotHover : UiColors.BgSolid);
            Color border = active ? UiColors.CatConsumable : (hover ? UiColors.GlassBorderHover : UiColors.GlassBorder);
            Color fg = active ? UiColors.CatConsumable : UiColors.TextSecondary;
            _canvas.DrawRect(x, y, w, h, bg);
            _canvas.DrawOutline(x, y, w, h, 1f, border);
            _canvas.DrawTextCenteredY(label, x + w * 0.5f, y, h, 0.17f, fg, Alignment.Center, Font.ChaletLondon);
            if (hover && _canvas.LeftJustPressed && !_waitAcceptRelease)
            {
                _deliveryMode = mode;
            }
        }

        private void DrawRestockScrollbar(InventoryUiLayout.RectF track, float scrollRow, int totalRows, int maxScroll)
        {
            _canvas.DrawRect(track.X, track.Y, track.W, track.H, UiColors.EmptySlot);

            if (maxScroll <= 0)
            {
                _canvas.DrawRect(track.X, track.Y, track.W, track.H, UiColors.GlassBorder);
                _draggingScrollbar = false;
                return;
            }

            var (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumbSmooth(track.Y, track.H, scrollRow, totalRows, VisibleRows);
            bool trackHit = _canvas.Hit(track.X - 5f, track.Y, track.W + 10f, track.H);
            if (trackHit && _canvas.LeftJustPressed)
            {
                _draggingScrollbar = true;
            }

            if (!_canvas.LeftPressed)
            {
                _draggingScrollbar = false;
            }

            if (_draggingScrollbar)
            {
                float usableH = Math.Max(1f, track.H - thumbH);
                float norm = EvoVMath.ClampFloat((_canvas.Cursor.Y - track.Y - thumbH * 0.5f) / usableH, 0f, 1f);
                _targetScrollRow = norm * maxScroll;
                (thumbY, thumbH) = InventoryUiLayout.ComputeScrollThumbSmooth(track.Y, track.H, _currentScrollRow, totalRows, VisibleRows);
            }

            Color thumbColor = (_draggingScrollbar || trackHit) ? InventoryPalette.AccentHover : InventoryPalette.Accent;
            _canvas.DrawRect(track.X, thumbY, track.W, thumbH, thumbColor);
        }

        private void FillCartWithAllMissingItems(ShopBusinessService service, Func<string, ItemDef> resolveDef)
        {
            _restockCart.Clear();
            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            for (int i = 0; i < offers.Count; i++)
            {
                ShopOffer offer = offers[i];
                int cur = service.GetItemStock(_store.Id, _store.Brand, offer.ItemName, out int targetCap);
                int missing = Math.Max(0, targetCap - cur);
                if (missing <= 0)
                {
                    continue;
                }

                int maxAdd = service.GetWarehouseMaxAddableUnits(_store.Id, offer.ItemName, BuildCartSnapshot(), resolveDef);
                int toAdd = Math.Min(missing, maxAdd);
                if (toAdd > 0)
                {
                    _restockCart.Add(new RestockCartEntry(offer, toAdd));
                }
            }
        }

        private void AddToRestockCart(ShopOffer offer, int delta)
        {
            if (offer == null || delta <= 0)
            {
                return;
            }

            for (int i = 0; i < _restockCart.Count; i++)
            {
                if (string.Equals(_restockCart[i].Offer.ItemName, offer.ItemName, StringComparison.OrdinalIgnoreCase))
                {
                    _restockCart[i].Quantity += delta;
                    return;
                }
            }

            _restockCart.Add(new RestockCartEntry(offer, delta));
        }

        private void SetRestockCartQuantity(ShopOffer offer, int qty)
        {
            if (offer == null)
            {
                return;
            }

            for (int i = 0; i < _restockCart.Count; i++)
            {
                if (string.Equals(_restockCart[i].Offer.ItemName, offer.ItemName, StringComparison.OrdinalIgnoreCase))
                {
                    if (qty <= 0)
                    {
                        _restockCart.RemoveAt(i);
                    }
                    else
                    {
                        _restockCart[i].Quantity = qty;
                    }

                    return;
                }
            }

            if (qty > 0)
            {
                _restockCart.Add(new RestockCartEntry(offer, qty));
            }
        }

        private int GetRestockCartQuantity(string itemName)
        {
            for (int i = 0; i < _restockCart.Count; i++)
            {
                if (string.Equals(_restockCart[i].Offer.ItemName, itemName, StringComparison.OrdinalIgnoreCase))
                {
                    return _restockCart[i].Quantity;
                }
            }

            return 0;
        }

        private List<ShopItemStockEntry> BuildCartSnapshot()
        {
            var list = new List<ShopItemStockEntry>(_restockCart.Count);
            for (int i = 0; i < _restockCart.Count; i++)
            {
                if (_restockCart[i].Quantity > 0)
                {
                    list.Add(new ShopItemStockEntry(_restockCart[i].Offer.ItemName, _restockCart[i].Quantity));
                }
            }

            return list;
        }

        private int GetDisplayUnitWholesaleCost(ShopOffer offer)
        {
            return ShopItemStockCatalog.GetUnitRestockCost(offer);
        }

        private void RebuildFilteredOffers()
        {
            _filteredOffers.Clear();
            IReadOnlyList<ShopOffer> offers = ShopCatalog.Default247Offers;
            for (int i = 0; i < offers.Count; i++)
            {
                if (_restockCategory == ShopCategory.All || offers[i].Category == _restockCategory)
                {
                    _filteredOffers.Add(offers[i]);
                }
            }

            if (_selectedOfferIndex >= _filteredOffers.Count)
            {
                _selectedOfferIndex = 0;
            }
        }

        private static string ShortCategoryLabel(ShopCategory cat)
        {
            switch (cat)
            {
                case ShopCategory.FoodAndDrink: return "MAKANAN";
                case ShopCategory.Medical: return "MEDIS";
                case ShopCategory.Utility: return "ALAT";
                default: return "SEMUA";
            }
        }

        // =========================================================================
        // OVERVIEW PANELS (BALANCED LIVE DASHBOARD + ACTION & CONTRACT PANEL)
        // =========================================================================

        private void DrawLeftOverviewPanel(
            float x,
            float y,
            float w,
            float h,
            ShopBusinessSpec spec,
            ShopBusinessStatus status,
            ShopBusinessRecord rec,
            ActiveShopOperationalEvent storeEvent,
            int lastSaleAmount,
            int inGameHour)
        {
            const float pad = 20f;
            float ix = x + pad;
            float iw = w - pad * 2f;
            float curY = y + 18f;

            bool isManaged = status != ShopBusinessStatus.Available && rec != null;
            bool isOwned = status == ShopBusinessStatus.Owned;
            bool isLeased = status == ShopBusinessStatus.Leased;

            if (isManaged)
            {
                _canvas.DrawText("KONDISI OPERASIONAL", ix, curY + 2f, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                if (storeEvent != null)
                {
                    string evText = $"{storeEvent.ShortLabel} ({ShopBusinessEventRules.FormatCountdown(storeEvent.RemainingMs)})";
                    Color evBg = UiColors.AccentSoft;
                    Color evFg = storeEvent.Kind == ShopOperationalEventKind.ThiefDisturbance ? UiColors.Accent : UiColors.Warning;
                    float evW = Math.Max(70f, _canvas.MeasureTextWidth(evText, 0.16f, Font.ChaletLondon) + 14f);
                    DrawStaffPill(ix + iw - evW, curY, evText, evBg, evFg, evFg, 0.16f, 20f);
                }
                else
                {
                    ShopTrafficBand band = ShopBusinessTraffic.GetBandForHour(inGameHour);
                    Color bandBg = band == ShopTrafficBand.Peak
                        ? MatchaSoftBg
                        : (band == ShopTrafficBand.Quiet ? UiColors.EmptySlot : AquaSoftBg);
                    Color bandFg = band == ShopTrafficBand.Peak
                        ? UiColors.Success
                        : (band == ShopTrafficBand.Quiet ? UiColors.TextMuted : UiColors.CatConsumable);
                    string bandTxt = ShopBusinessTraffic.BandLabel(band);
                    float bw = Math.Max(66f, _canvas.MeasureTextWidth(bandTxt, 0.16f, Font.ChaletLondon) + 14f);
                    DrawStaffPill(ix + iw - bw, curY, bandTxt, bandBg, bandFg, bandFg, 0.16f, 20f);
                }

                curY += 28f;

                // Row 1: Two side-by-side Live Gauge Cards (Stok Etalase + Isi Brankas)
                const float gaugeGap = 12f;
                float gaugeW = (iw - gaugeGap) * 0.5f;
                const float gaugeH = 96f;

                // Card A: Stok Etalase
                int stockRounded = (int)Math.Round(rec.StockPercent);
                Color stockCol = rec.StockPercent <= 0.5f
                    ? UiColors.Accent
                    : (rec.StockPercent <= ShopBusinessService.LowStockThresholdPercent ? UiColors.Warning : UiColors.Success);
                string stockSub = rec.StockPercent <= 0.5f
                    ? "Etalase habis - perlu restok"
                    : (rec.StockPercent <= ShopBusinessService.LowStockThresholdPercent ? "Stok mulai menipis" : "Stok etalase aman");
                DrawLiveGaugeCard(
                    ix, curY, gaugeW, gaugeH,
                    "STOK ETALASE",
                    $"{stockRounded}%",
                    null,
                    rec.StockPercent / 100f,
                    stockCol,
                    stockSub);

                // Card B: Isi Brankas (with live fill bar, eliminating duplicate Kapasitas Brankas tile)
                float safeFill = spec.SafeCapacity > 0 ? (float)rec.SafeCash / spec.SafeCapacity : 0f;
                Color safeCol = rec.SafeCash >= spec.SafeCapacity ? UiColors.Warning : UiColors.Success;
                string safeSub = rec.SafeCash >= spec.SafeCapacity
                    ? "Brankas penuh - segera tarik"
                    : (lastSaleAmount > 0
                        ? $"Transaksi terakhir +{InventoryPalette.Cash(lastSaleAmount)}"
                        : (_isRemotePortal ? "Tarik kas langsung di toko" : "Siap disetor ke Maze Bank"));
                DrawLiveGaugeCard(
                    ix + gaugeW + gaugeGap, curY, gaugeW, gaugeH,
                    "ISI BRANKAS",
                    InventoryPalette.Cash(rec.SafeCash),
                    $"/ {InventoryPalette.Cash(spec.SafeCapacity)}",
                    safeFill,
                    safeCol,
                    safeSub);

                curY += gaugeH + 12f;

                // Row 2: Active Cashier Profile Card (consistent with Staff Management view)
                const float cashierH = 92f;
                DrawOverviewCashierCard(ix, curY, iw, cashierH, rec, inGameHour);
                curY += cashierH + 16f;

                _canvas.DrawRect(ix, curY, iw, 1f, UiColors.Divider);
                curY += 14f;

                _canvas.DrawText("PERFORMA & EKONOMI TOKO", ix, curY, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                curY += 24f;

                // Row 3 & 4: Clean 2x2 performance metrics (no duplicate Safe Capacity, no generic filler)
                const float tileGap = 12f;
                float tileW = (iw - tileGap) * 0.5f;
                const float tileH = 74f;

                int effectiveCycleRev = spec.GetEffectiveRevenuePerCycle(isOwned);
                string revSub = isLeased
                    ? $"Bersih setelah potongan {spec.LeaseFranchiseCutPercent}%"
                    : "100% omzet masuk brankas";

                if (isLeased)
                {
                    DrawMetricTile(
                        ix, curY, tileW, tileH,
                        "SISA MASA SEWA",
                        ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs),
                        "Bisa perpanjang atau upgrade",
                        UiColors.CatConsumable);
                }
                else
                {
                    DrawMetricTile(
                        ix, curY, tileW, tileH,
                        "STATUS KEPEMILIKAN",
                        "MILIK PENUH",
                        "Bebas sewa & potongan franchise",
                        UiColors.Success);
                }

                DrawMetricTile(
                    ix + tileW + tileGap, curY, tileW, tileH,
                    "OMZET / SIKLUS",
                    InventoryPalette.Cash(effectiveCycleRev),
                    revSub,
                    UiColors.Success);
                curY += tileH + 12f;

                DrawMetricTile(
                    ix, curY, tileW, tileH,
                    "KECEPATAN SIKLUS STOK",
                    ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays),
                    ShopBusinessCatalog.TierLabel(spec.Tier),
                    UiColors.CatConsumable);

                DrawMetricTile(
                    ix + tileW + tileGap, curY, tileW, tileH,
                    "TOTAL OMZET MASUK",
                    InventoryPalette.Cash((int)Math.Min(int.MaxValue, rec.LifetimeRevenue)),
                    $"Restok penuh ~{InventoryPalette.Cash(spec.RestockFullCost)}",
                    UiColors.Text);
            }
            else
            {
                _canvas.DrawText("RINGKASAN INVESTASI", ix, curY, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                curY += 24f;

                const float introH = 152f;
                _canvas.DrawRect(ix, curY, iw, introH, SubtleSurfaceBg);
                _canvas.DrawOutline(ix, curY, iw, introH, 1f, UiColors.Divider);
                _canvas.DrawText("SEWA KELOLA (7 HARI IN-GAME)", ix + 16f, curY + 14f, 0.21f, UiColors.CatConsumable, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(
                    "Mulai langsung dengan stok awal 100% dan potongan franchise 15%.",
                    ix + 16f, curY + 36f, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(
                    "Bisa upgrade ke Milik Penuh kapan saja dengan diskon 50% biaya sewa.",
                    ix + 16f, curY + 56f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

                _canvas.DrawRect(ix + 16f, curY + 82f, iw - 32f, 1f, UiColors.Divider);

                _canvas.DrawText("MILIK PENUH (PERMANEN)", ix + 16f, curY + 94f, 0.21f, UiColors.Success, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(
                    "Tanpa biaya sewa mingguan dan 100% omzet penjualan masuk ke brankas.",
                    ix + 16f, curY + 116f, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

                curY += introH + 18f;
                _canvas.DrawRect(ix, curY, iw, 1f, UiColors.Divider);
                curY += 14f;

                _canvas.DrawText("SPESIFIKASI EKONOMI LOKASI", ix, curY, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                curY += 24f;

                const float tileGap = 12f;
                float tileW = (iw - tileGap) * 0.5f;
                const float tileH = 74f;

                DrawMetricTile(
                    ix, curY, tileW, tileH,
                    "KECEPATAN SIKLUS STOK",
                    ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays),
                    ShopBusinessCatalog.TierLabel(spec.Tier),
                    UiColors.CatConsumable);
                DrawMetricTile(
                    ix + tileW + tileGap, curY, tileW, tileH,
                    "OMZET / SIKLUS",
                    InventoryPalette.Cash(spec.GetEffectiveRevenuePerCycle(true)),
                    $"Sewa -{spec.LeaseFranchiseCutPercent}%  •  Milik 100%",
                    UiColors.Success);
                curY += tileH + 12f;

                DrawMetricTile(
                    ix, curY, tileW, tileH,
                    "ESTIMASI RESTOK PENUH",
                    InventoryPalette.Cash(spec.RestockFullCost),
                    "Bisa restok per barang / semua",
                    UiColors.Text);
                DrawMetricTile(
                    ix + tileW + tileGap, curY, tileW, tileH,
                    "KAPASITAS BRANKAS",
                    InventoryPalette.Cash(spec.SafeCapacity),
                    "Tarik rutin ke Maze Bank",
                    UiColors.TextSecondary);
            }
        }

        private void DrawLiveGaugeCard(
            float x,
            float y,
            float w,
            float h,
            string label,
            string mainValue,
            string secondaryValue,
            float fillFraction,
            Color accentCol,
            string subText)
        {
            _canvas.DrawRect(x, y, w, h, SubtleSurfaceBg);
            _canvas.DrawOutline(x, y, w, h, 1f, UiColors.Divider);

            float ix = x + 14f;
            float iw = w - 28f;

            _canvas.DrawText(label, ix, y + 10f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(mainValue, ix, y + 27f, 0.34f, accentCol, Alignment.Left, Font.ChaletComprimeCologne);
            if (!string.IsNullOrEmpty(secondaryValue))
            {
                _canvas.DrawText(secondaryValue, ix + iw, y + 36f, 0.19f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            }

            float barY = y + 60f;
            const float barH = 7f;
            _canvas.DrawRect(ix, barY, iw, barH, UiColors.EmptySlot);
            float fillW = iw * EvoVMath.ClampFloat(fillFraction, 0f, 1f);
            if (fillW > 0.5f)
            {
                _canvas.DrawRect(ix, barY, fillW, barH, accentCol);
            }

            if (!string.IsNullOrEmpty(subText))
            {
                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(subText, iw, 0.17f, Font.ChaletLondon),
                    ix, y + 73f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }
        }

        private void DrawOverviewCashierCard(float x, float y, float w, float h, ShopBusinessRecord rec, int inGameHour)
        {
            ShopStaffShift curShift = ShopStaffCatalog.GetShiftForHour(inGameHour);
            ShopStaffShift otherShift = curShift == ShopStaffShift.Night ? ShopStaffShift.Day : ShopStaffShift.Night;
            ShopStaffMember shiftStaff = curShift == ShopStaffShift.Night ? rec.NightStaff : rec.DayStaff;
            ShopStaffMember otherStaff = otherShift == ShopStaffShift.Night ? rec.NightStaff : rec.DayStaff;

            Color cardBorder = shiftStaff == null
                ? UiColors.Accent
                : (shiftStaff.IsOnTraumaLeave ? UiColors.Warning : UiColors.Divider);
            _canvas.DrawRect(x, y, w, h, SubtleSurfaceBg);
            _canvas.DrawOutline(x, y, w, h, 1f, cardBorder);

            float ix = x + 14f;
            float iw = w - 28f;

            string curLabel = $"KASIR SHIFT {ShopStaffCatalog.ShortShiftLabel(curShift)}";
            _canvas.DrawText(curLabel, ix, y + 9f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            // Right pill showing the opposite shift coverage
            string otherTxt = $"{ShopStaffCatalog.ShortShiftLabel(otherShift)}: {(otherStaff != null ? "TERISI" : "KOSONG")}";
            Color otherBg = otherStaff != null ? UiColors.EmptySlot : UiColors.AccentSoft;
            Color otherFg = otherStaff != null ? UiColors.TextSecondary : UiColors.Accent;
            float otherW = Math.Max(78f, _canvas.MeasureTextWidth(otherTxt, 0.15f, Font.ChaletLondon) + 12f);
            DrawStaffPill(ix + iw - otherW, y + 7f, otherTxt, otherBg, otherFg, otherFg, 0.15f, 18f);

            if (shiftStaff == null)
            {
                _canvas.DrawText("KONTER KOSONG - TOKO TUTUP", ix, y + 34f, 0.28f, UiColors.Accent, Alignment.Left, Font.ChaletComprimeCologne);
                _canvas.DrawText(
                    "Penjualan pasif berhenti. Buka menu Karyawan untuk merekrut kasir shift ini.",
                    ix, y + 63f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                return;
            }

            ResolveStaffTierColors(shiftStaff.Tier, out Color tierBg, out Color tierFg);
            const float avSize = 42f;
            float avY = y + 35f;
            DrawStaffInitialsBadge(ix, avY, avSize, GetStaffInitials(shiftStaff.Name), tierBg, tierFg);

            float infoX = ix + avSize + 12f;
            float infoW = iw - avSize - 12f;
            string fittedName = _canvas.FitTextWithEllipsis(shiftStaff.Name, 210f, 0.28f, Font.ChaletComprimeCologne);
            _canvas.DrawText(fittedName, infoX, avY - 2f, 0.28f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            float nameW = _canvas.MeasureTextWidth(fittedName, 0.28f, Font.ChaletComprimeCologne);

            float px = infoX + nameW + 8f;
            float tw = DrawStaffPill(px, avY + 1f, ShortTierBadge(shiftStaff.Tier), tierBg, tierFg, tierFg, 0.14f, 18f);

            if (shiftStaff.IsOnTraumaLeave)
            {
                string trTxt = $"CUTI TRAUMA ({ShopBusinessService.FormatRemainingLease(shiftStaff.TraumaLeaveRemainingMs)})";
                DrawStaffPill(px + tw + 6f, avY + 1f, trTxt, UiColors.AccentSoft, UiColors.Warning, UiColors.Warning, 0.14f, 18f);
                _canvas.DrawText(
                    "Penjualan pasif berhenti sementara hingga kasir pulih.",
                    infoX, avY + 25f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }
            else
            {
                ResolveStaffTraitColors(shiftStaff.Trait, out Color traitBg, out Color traitFg);
                DrawStaffPill(px + tw + 6f, avY + 1f, ShopStaffCatalog.TraitLabel(shiftStaff.Trait).ToUpperInvariant(), traitBg, traitFg, traitFg, 0.14f, 18f);

                int effPct = (int)Math.Round(ShopStaffCatalog.GetSalesEfficiencyMultiplier(shiftStaff, curShift) * 100.0);
                int secPct = (int)Math.Round(ShopStaffCatalog.GetThiefLossReductionFraction(shiftStaff) * 100.0);
                string stats = $"Layanan {effPct}%  •  Proteksi -{secPct}% rugi  •  Gaji {InventoryPalette.Cash(shiftStaff.DailyWage)}/hr";
                _canvas.DrawText(_canvas.FitTextWithEllipsis(stats, infoW, 0.18f, Font.ChaletLondon), infoX, avY + 25f, 0.18f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            }
        }

        private ShopBusinessUiAction DrawRightActionPanel(
            float x,
            float y,
            float w,
            float h,
            ShopBusinessService service,
            ShopBusinessSpec spec,
            ShopBusinessStatus status,
            ShopBusinessRecord rec,
            ActiveShopOperationalEvent storeEvent,
            ActiveRestockMission activeMission,
            int bankBalance,
            bool inputReady,
            long nowMs)
        {
            const float pad = 20f;
            float ix = x + pad;
            float iw = w - pad * 2f;
            float curY = y + 18f;

            ShopBusinessUiAction chosen = ShopBusinessUiAction.None;
            bool isManaged = status != ShopBusinessStatus.Available && rec != null;
            bool isLeased = status == ShopBusinessStatus.Leased;
            bool isEmergency = storeEvent != null && storeEvent.Kind == ShopOperationalEventKind.EmergencySupply;

            _canvas.DrawText("AKSI OPERASIONAL", ix, curY + 2f, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            curY += 28f;

            if (isManaged)
            {
                int staffCount = (rec.DayStaff != null ? 1 : 0)
                    + (rec.NightStaff != null ? 1 : 0)
                    + (rec.LogisticsStaff != null ? 1 : 0);
                string staffSub = staffCount == 0
                    ? "Belum ada karyawan"
                    : $"{staffCount}/3 posisi terisi";

                if (_isRemotePortal)
                {
                    const float splitGap = 10f;
                    float halfW = (iw - splitGap) * 0.5f;
                    string remoteCatalogLabel = isEmergency ? "RESTOK DARURAT!" : "KATALOG RESTOK";
                    if (DrawRichActionButton(
                        ix, curY, halfW, 58f,
                        remoteCatalogLabel,
                        "Kurir, logistik / antar sendiri",
                        AquaSoftBg,
                        UiColors.CatConsumable,
                        UiColors.CatConsumable,
                        inputReady))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _inRestockCatalog = true;
                        _selectedOfferIndex = 0;
                        _targetScrollRow = 0f;
                        _currentScrollRow = 0f;
                        _lastScrollFrameMs = 0;
                        RebuildFilteredOffers();
                        return ShopBusinessUiAction.None;
                    }

                    Color staffBg = staffCount == 0 ? UiColors.AccentSoft : SubtleSurfaceBg;
                    Color staffFg = staffCount == 0 ? UiColors.Accent : UiColors.Text;
                    Color staffBorder = staffCount == 0 ? UiColors.Accent : UiColors.GlassBorder;
                    if (DrawRichActionButton(
                        ix + halfW + splitGap, curY, halfW, 58f,
                        "KARYAWAN",
                        staffSub,
                        staffBg,
                        staffFg,
                        staffBorder,
                        inputReady))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _selectedStaffShift = PickDefaultStaffShift(rec);
                        _inStaffView = true;
                        return ShopBusinessUiAction.None;
                    }
                    curY += 66f;

                    if (DrawCleanButton(
                        ix, curY, iw, 34f, "LAPORAN KEUANGAN",
                        SubtleSurfaceBg, UiColors.Text, inputReady,
                        hoverBorder: UiColors.Outline, textScale: 0.19f))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _inFinancialView = true;
                        return ShopBusinessUiAction.None;
                    }
                    curY += 42f;

                    bool remoteMissionHere = activeMission != null
                        && string.Equals(activeMission.StoreId, spec.StoreId, StringComparison.OrdinalIgnoreCase);
                    if (remoteMissionHere)
                    {
                        if (DrawCleanButton(
                            ix, curY, iw, 38f, "BATALKAN MISI ANTAR STOK",
                            UiColors.AccentSoft, UiColors.Accent, inputReady,
                            hoverBorder: UiColors.Accent, textScale: 0.20f))
                        {
                            chosen = ShopBusinessUiAction.CancelSelfRestock;
                        }
                        curY += 46f;
                    }

                    // Compact remote notice bar
                    const float noteH = 42f;
                    _canvas.DrawRect(ix, curY, iw, noteH, SubtleSurfaceBg);
                    _canvas.DrawOutline(ix, curY, iw, noteH, 1f, UiColors.Divider);
                    _canvas.DrawText("PORTAL JARAK JAUH", ix + 12f, curY + 6f, 0.16f, UiColors.CatConsumable, Alignment.Left, Font.ChaletLondon);
                    _canvas.DrawText(
                        _canvas.FitTextWithEllipsis("Tarik brankas & buka gudang hanya tersedia di toko.", iw - 22f, 0.17f, Font.ChaletLondon),
                        ix + 12f, curY + 21f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                    curY += noteH + 14f;
                }
                else
                {
                    bool canCollect = rec.SafeCash > 0;
                    string collectLabel = canCollect
                        ? $"TARIK BRANKAS  (+{InventoryPalette.Cash(rec.SafeCash)})"
                        : "BRANKAS MASIH KOSONG";
                    if (DrawPayButton(collectLabel, ix, curY, iw, 42f, canCollect && inputReady, UiColors.Success))
                    {
                        chosen = ShopBusinessUiAction.CollectSafe;
                    }
                    curY += 50f;

                    const float splitGap = 10f;
                    float halfW = (iw - splitGap) * 0.5f;
                    string catalogLabel = isEmergency ? "RESTOK DARURAT!" : "KATALOG RESTOK";
                    if (DrawRichActionButton(
                        ix, curY, halfW, 54f,
                        catalogLabel,
                        "Kurir / antar sendiri",
                        AquaSoftBg,
                        UiColors.CatConsumable,
                        UiColors.CatConsumable,
                        inputReady))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _inRestockCatalog = true;
                        _selectedOfferIndex = 0;
                        _targetScrollRow = 0f;
                        _currentScrollRow = 0f;
                        _lastScrollFrameMs = 0;
                        RebuildFilteredOffers();
                        return ShopBusinessUiAction.None;
                    }

                    if (DrawRichActionButton(
                        ix + halfW + splitGap, curY, halfW, 54f,
                        "BUKA GUDANG",
                        "Kelola stok fisik",
                        SubtleSurfaceBg,
                        UiColors.Text,
                        UiColors.GlassBorder,
                        inputReady))
                    {
                        chosen = ShopBusinessUiAction.OpenWarehouseStash;
                    }
                    curY += 62f;

                    Color staffBg = staffCount == 0 ? UiColors.AccentSoft : SubtleSurfaceBg;
                    Color staffFg = staffCount == 0 ? UiColors.Accent : UiColors.Text;
                    Color staffBorder = staffCount == 0 ? UiColors.Accent : UiColors.GlassBorder;
                    if (DrawRichActionButton(
                        ix, curY, halfW, 50f,
                        staffCount == 0 ? "KARYAWAN (0/3)" : $"KARYAWAN ({staffCount}/3)",
                        "Kasir & logistik gudang",
                        staffBg,
                        staffFg,
                        staffBorder,
                        inputReady))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _selectedStaffShift = PickDefaultStaffShift(rec);
                        _inStaffView = true;
                        return ShopBusinessUiAction.None;
                    }

                    if (DrawRichActionButton(
                        ix + halfW + splitGap, curY, halfW, 50f,
                        "LAPORAN KEUANGAN",
                        "Omzet, biaya & laba",
                        SubtleSurfaceBg,
                        UiColors.Text,
                        UiColors.GlassBorder,
                        inputReady))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _inFinancialView = true;
                        return ShopBusinessUiAction.None;
                    }
                    curY += 58f;

                    bool missionHere = activeMission != null
                        && string.Equals(activeMission.StoreId, spec.StoreId, StringComparison.OrdinalIgnoreCase);
                    if (missionHere)
                    {
                        if (DrawCleanButton(
                            ix, curY, iw, 36f, "BATALKAN MISI ANTAR STOK",
                            UiColors.AccentSoft, UiColors.Accent, inputReady,
                            hoverBorder: UiColors.Accent, textScale: 0.19f))
                        {
                            chosen = ShopBusinessUiAction.CancelSelfRestock;
                        }
                        curY += 44f;
                    }

                    curY += 4f;
                }

                if (isLeased)
                {
                    _canvas.DrawRect(ix, curY, iw, 1f, UiColors.Divider);
                    curY += 12f;
                    _canvas.DrawText("KONTRAK SEWA & UPGRADE", ix, curY + 2f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                    string frTag = $"FRANCHISE -{spec.LeaseFranchiseCutPercent}%";
                    float frW = Math.Max(78f, _canvas.MeasureTextWidth(frTag, 0.14f, Font.ChaletLondon) + 12f);
                    DrawStaffPill(ix + iw - frW, curY, frTag, UiColors.AccentSoft, UiColors.Warning, UiColors.Warning, 0.14f, 18f);
                    curY += 24f;

                    bool canRenew = rec.RemainingLeaseMs < ShopBusinessService.MaxLeaseStackMs && bankBalance >= spec.WeeklyLeasePrice;
                    bool canUpgrade = bankBalance >= spec.UpgradeFromLeasePrice;

                    string renewLabel = $"PERPANJANG SEWA +7H  ({InventoryPalette.Cash(spec.WeeklyLeasePrice)})";
                    if (DrawCleanButton(
                        ix, curY, iw, 40f, renewLabel,
                        canRenew ? SubtleSurfaceBg : UiColors.DisabledBg,
                        canRenew ? UiColors.Text : UiColors.DisabledFg,
                        canRenew && inputReady,
                        hoverBorder: UiColors.Outline,
                        textScale: 0.20f))
                    {
                        chosen = ShopBusinessUiAction.LeaseOrRenew;
                    }
                    curY += 48f;

                    string upgradeLabel = $"UPGRADE MILIK PENUH  ({InventoryPalette.Cash(spec.UpgradeFromLeasePrice)})";
                    if (DrawPayButton(upgradeLabel, ix, curY, iw, 42f, canUpgrade && inputReady, UiColors.Accent))
                    {
                        chosen = ShopBusinessUiAction.BuyOrUpgrade;
                    }
                    curY += 47f;

                    _canvas.DrawText(
                        $"Hemat {InventoryPalette.Cash(spec.WeeklyLeasePrice / 2)} (diskon 50% sewa) • Bebas potongan franchise",
                        ix, curY, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                    curY += 22f;
                }

                // Anchored bottom Cost & Cashflow Snapshot Card (balances left & right panels cleanly)
                bool hasNotice = !string.IsNullOrEmpty(_noticeText) && nowMs <= _noticeUntilMs;
                float bottomLimit = hasNotice ? (y + h - 52f) : (y + h - pad);
                float availH = bottomLimit - curY;
                if (availH >= 86f)
                {
                    float cardH = Math.Min(110f, availH);
                    float cardY = bottomLimit - cardH;
                    _canvas.DrawRect(ix, cardY, iw, cardH, SubtleSurfaceBg);
                    _canvas.DrawOutline(ix, cardY, iw, cardH, 1f, UiColors.Divider);

                    ShopBusinessFinancialSnapshot fin = service.GetFinancialSnapshot(_store.Id);
                    _canvas.DrawText("RINGKASAN OMZET & LABA", ix + 14f, cardY + 10f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

                    float rowY = cardY + 34f;
                    string revText = fin.EstDailyEffectiveRevenue > 0
                        ? $"{InventoryPalette.Cash(fin.EstDailyEffectiveRevenue)}/hr"
                        : "$0/hr";
                    Color netCol = ResolveProfitColor(fin.EstDailyNetProfit, fin.NetMarginPercent);
                    Color actualCol = fin.LifetimeOperatingProfit > 0
                        ? UiColors.Success
                        : (fin.LifetimeOperatingProfit < 0 ? UiColors.Accent : UiColors.TextSecondary);

                    DrawKeyValueRow(ix + 14f, rowY, iw - 28f, "Est. Omzet / Hari", revText, fin.EstDailyEffectiveRevenue > 0 ? UiColors.Text : UiColors.TextMuted);
                    DrawKeyValueRow(ix + 14f, rowY + 24f, iw - 28f, "Est. Laba Bersih / Hari", $"{FormatSignedCash(fin.EstDailyNetProfit)}/hr", netCol);
                    DrawKeyValueRow(ix + 14f, rowY + 48f, iw - 28f, "Laba Ops Tercatat", FormatSignedCash(fin.LifetimeOperatingProfit), actualCol);
                }
            }
            else
            {
                bool canLease = bankBalance >= spec.WeeklyLeasePrice;
                bool canBuy = bankBalance >= spec.BuyPrice;

                if (DrawCleanButton(
                    ix, curY, iw, 54f,
                    $"SEWA KELOLA 7 HARI  ({InventoryPalette.Cash(spec.WeeklyLeasePrice)})",
                    canLease ? AquaSoftBg : UiColors.DisabledBg,
                    canLease ? UiColors.CatConsumable : UiColors.DisabledFg,
                    canLease && inputReady,
                    hoverBorder: UiColors.CatConsumable,
                    textScale: 0.22f))
                {
                    chosen = ShopBusinessUiAction.LeaseOrRenew;
                }
                curY += 64f;

                if (DrawPayButton($"BELI PERMANEN  ({InventoryPalette.Cash(spec.BuyPrice)})", ix, curY, iw, 54f, canBuy && inputReady, UiColors.Success))
                {
                    chosen = ShopBusinessUiAction.BuyOrUpgrade;
                }
                curY += 72f;

                _canvas.DrawRect(ix, curY, iw, 96f, SubtleSurfaceBg);
                _canvas.DrawOutline(ix, curY, iw, 96f, 1f, UiColors.Divider);
                _canvas.DrawText("PEMBAYARAN RESMI MAZE BANK", ix + 14f, curY + 14f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(
                    "Transaksi dipotong otomatis dari saldo bank.",
                    ix + 14f, curY + 38f, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(
                    "Setor tunai lewat ATM atau bank jika saldo kurang.",
                    ix + 14f, curY + 60f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }

            if (!string.IsNullOrEmpty(_noticeText) && nowMs <= _noticeUntilMs)
            {
                float footerY = y + h - 42f;
                _canvas.DrawRect(ix, footerY - 8f, iw, 1f, UiColors.Divider);
                Color noticeCol = _noticePositive ? UiColors.Success : UiColors.Accent;
                string clipped = _canvas.FitTextWithEllipsis(_noticeText, iw, 0.19f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(clipped, ix, footerY, 28f, 0.19f, noticeCol, Alignment.Left, Font.ChaletLondon);
            }

            return chosen;
        }

        private bool DrawRichActionButton(
            float x,
            float y,
            float w,
            float h,
            string title,
            string subtitle,
            Color bg,
            Color titleFg,
            Color borderCol,
            bool enabled)
        {
            bool hovered = enabled && _canvas.Hit(x, y, w, h);
            Color resolvedBg = hovered
                ? Color.FromArgb(
                    Math.Min(255, bg.A + 28),
                    Math.Min(255, bg.R + 18),
                    Math.Min(255, bg.G + 18),
                    Math.Min(255, bg.B + 18))
                : bg;
            _canvas.DrawRect(x, y, w, h, resolvedBg);
            _canvas.DrawOutline(x, y, w, h, hovered ? 1.4f : 1f, hovered ? titleFg : borderCol);

            float midY = y + h * 0.5f;
            _canvas.DrawText(
                _canvas.FitTextWithEllipsis(title, w - 16f, 0.20f, Font.ChaletLondon),
                x + w * 0.5f,
                midY - 15f,
                0.20f,
                titleFg,
                Alignment.Center,
                Font.ChaletLondon);
            _canvas.DrawText(
                _canvas.FitTextWithEllipsis(subtitle, w - 16f, 0.16f, Font.ChaletLondon),
                x + w * 0.5f,
                midY + 3f,
                0.16f,
                UiColors.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);

            return enabled && hovered && _canvas.LeftJustPressed;
        }

        private void DrawKeyValueRow(float x, float y, float w, string label, string value, Color valueCol)
        {
            _canvas.DrawText(label, x, y, 0.18f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(value, x + w, y, 0.19f, valueCol, Alignment.Right, Font.ChaletLondon);
        }

        // =========================================================================
        // STAFF MANAGEMENT VIEW (SELECT-SHIFT + PROFILE CARDS + SUMMARY)
        // =========================================================================

        private void DrawStaffManagementView(
            ShopBusinessService service,
            ShopBusinessSpec spec,
            ShopBusinessRecord rec,
            int bankBalance,
            int inGameHour,
            string catalogPath,
            bool inputReady,
            long nowMs,
            out ShopBusinessUiAction chosenAction)
        {
            chosenAction = ShopBusinessUiAction.None;

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float totalW = 1040f;
            const float gap = 16f;
            const float headerH = 74f;
            const float bodyH = 540f;
            float totalH = headerH + gap + bodyH;

            float originX = (screenW - totalW) * 0.5f;
            float originY = (1080f - totalH) * 0.5f;

            // Header bar
            InventoryPalette.DrawGlassPanel(_canvas, originX, originY, totalW, headerH);

            float backX = originX + 18f;
            float backY = originY + (headerH - 34f) * 0.5f;
            if (DrawCleanButton(backX, backY, 108f, 34f, "ESC  Kembali", SubtleSurfaceBg, UiColors.Text, inputReady, textScale: 0.20f))
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                _inStaffView = false;
                return;
            }

            ShopStaffShift currentShift = ShopStaffCatalog.GetShiftForHour(inGameHour);
            string title = $"KARYAWAN - {_store.Name.ToUpperInvariant()}";
            _canvas.DrawText(_canvas.FitTextWithEllipsis(title, 390f, 0.36f, Font.ChaletComprimeCologne), backX + 124f, originY + 13f, 0.36f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            _canvas.DrawText(
                $"Shift aktif: {ShopStaffCatalog.ShiftLabel(currentShift)}  •  Gaji dipotong harian",
                backX + 124f,
                originY + 46f,
                0.18f,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);

            ShopBusinessFinancialSnapshot staffFin = service.GetFinancialSnapshot(_store.Id);
            int totalDailyWages = staffFin.DailyWages;
            float bankRightX = originX + totalW - 22f;
            _canvas.DrawText("MAZE BANK", bankRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(InventoryPalette.Cash(bankBalance), bankRightX, originY + 29f, 0.32f, UiColors.Success, Alignment.Right, Font.ChaletComprimeCologne);

            float wageRightX = bankRightX - 144f;
            _canvas.DrawRect(wageRightX + 14f, originY + 16f, 1f, headerH - 32f, UiColors.Divider);
            _canvas.DrawText("GAJI / HARI", wageRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(
                totalDailyWages > 0 ? InventoryPalette.Cash(totalDailyWages) : "$0",
                wageRightX,
                originY + 29f,
                0.32f,
                totalDailyWages > 0 ? UiColors.Text : UiColors.TextMuted,
                Alignment.Right,
                Font.ChaletComprimeCologne);

            float netRightX = wageRightX - 126f;
            _canvas.DrawRect(netRightX + 14f, originY + 16f, 1f, headerH - 32f, UiColors.Divider);
            _canvas.DrawText("EST. BERSIH / HR", netRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(
                FormatSignedCash(staffFin.EstDailyNetProfit),
                netRightX,
                originY + 29f,
                0.32f,
                ResolveProfitColor(staffFin.EstDailyNetProfit, staffFin.NetMarginPercent),
                Alignment.Right,
                Font.ChaletComprimeCologne);

            // Body panels (Left: 3 Selectable Staff Slots, Right: Applicant Pool)
            float bodyY = originY + headerH + gap;
            const float leftW = 424f;
            float rightX = originX + leftW + gap;
            float rightW = totalW - leftW - gap;

            InventoryPalette.DrawGlassPanel(_canvas, originX, bodyY, leftW, bodyH);
            InventoryPalette.DrawGlassPanel(_canvas, rightX, bodyY, rightW, bodyH);

            // Left panel
            const float pad = 16f;
            float lx = originX + pad;
            float lw = leftW - pad * 2f;
            float ly = bodyY + 14f;

            _canvas.DrawText("PILIH POSISI KARYAWAN", lx, ly, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            int filledSlots = (rec.DayStaff != null ? 1 : 0)
                + (rec.NightStaff != null ? 1 : 0)
                + (rec.LogisticsStaff != null ? 1 : 0);
            _canvas.DrawText($"{filledSlots}/3 TERISI", lx + lw, ly, 0.18f, filledSlots > 0 ? UiColors.Success : UiColors.Accent, Alignment.Right, Font.ChaletLondon);
            ly += 22f;

            const float cardH = 154f;
            const float cardGap = 10f;

            if (DrawStaffShiftCard(
                lx, ly, lw, cardH,
                ShopStaffShift.Day,
                rec.DayStaff,
                currentShift == ShopStaffShift.Day,
                _selectedStaffShift == ShopStaffShift.Day,
                rec.AutoRestockEnabled,
                rec.LogisticsTripRemainingMs,
                inputReady,
                out bool dayCardSelected,
                out _))
            {
                PendingStaffShift = ShopStaffShift.Day;
                chosenAction = ShopBusinessUiAction.FireStaff;
            }
            else if (dayCardSelected)
            {
                _selectedStaffShift = ShopStaffShift.Day;
            }

            ly += cardH + cardGap;

            if (DrawStaffShiftCard(
                lx, ly, lw, cardH,
                ShopStaffShift.Night,
                rec.NightStaff,
                currentShift == ShopStaffShift.Night,
                _selectedStaffShift == ShopStaffShift.Night,
                rec.AutoRestockEnabled,
                rec.LogisticsTripRemainingMs,
                inputReady,
                out bool nightCardSelected,
                out _))
            {
                PendingStaffShift = ShopStaffShift.Night;
                chosenAction = ShopBusinessUiAction.FireStaff;
            }
            else if (nightCardSelected)
            {
                _selectedStaffShift = ShopStaffShift.Night;
            }

            ly += cardH + cardGap;

            if (DrawStaffShiftCard(
                lx, ly, lw, cardH,
                ShopStaffShift.Logistics,
                rec.LogisticsStaff,
                isCurrentShift: true,
                _selectedStaffShift == ShopStaffShift.Logistics,
                rec.AutoRestockEnabled,
                rec.LogisticsTripRemainingMs,
                inputReady,
                out bool logisticsCardSelected,
                out bool autoToggleClicked))
            {
                PendingStaffShift = ShopStaffShift.Logistics;
                chosenAction = ShopBusinessUiAction.FireStaff;
            }
            else if (autoToggleClicked)
            {
                chosenAction = ShopBusinessUiAction.ToggleAutoRestock;
            }
            else if (logisticsCardSelected)
            {
                _selectedStaffShift = ShopStaffShift.Logistics;
            }

            // Right panel: Applicant recruitment pool
            float rx = rightX + pad;
            float rw = rightW - pad * 2f;
            float ry = bodyY + 14f;

            _canvas.DrawText("PELAMAR TERSEDIA", rx, ry + 4f, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            float headerTitleW = _canvas.MeasureTextWidth("PELAMAR TERSEDIA", 0.20f, Font.ChaletLondon);
            string targetPillText = _selectedStaffShift == ShopStaffShift.Logistics
                ? "TARGET: LOGISTIK"
                : $"TARGET: SHIFT {ShopStaffCatalog.ShortShiftLabel(_selectedStaffShift)}";
            DrawStaffPill(rx + headerTitleW + 10f, ry + 2f, targetPillText, UiColors.AccentSoft, UiColors.Accent, UiColors.Accent, 0.16f, 20f);

            bool canRefresh = bankBalance >= ShopStaffCatalog.ApplicantRefreshFee;
            string refreshLabel = $"REFRESH ({InventoryPalette.Cash(ShopStaffCatalog.ApplicantRefreshFee)})";
            if (DrawCleanButton(
                rx + rw - 134f,
                ry - 2f,
                134f,
                26f,
                refreshLabel,
                canRefresh ? SubtleSurfaceBg : UiColors.DisabledBg,
                canRefresh ? UiColors.Text : UiColors.DisabledFg,
                canRefresh && inputReady,
                hoverBorder: UiColors.GlassBorderHover,
                textScale: 0.17f))
            {
                chosenAction = ShopBusinessUiAction.RefreshStaffApplicants;
            }

            ry += 32f;

            IReadOnlyList<ShopStaffApplicant> applicants = service.GetApplicants(_store.Id);
            bool targetOccupied = _selectedStaffShift == ShopStaffShift.Night
                ? rec.NightStaff != null
                : (_selectedStaffShift == ShopStaffShift.Logistics ? rec.LogisticsStaff != null : rec.DayStaff != null);

            const float appCardH = 104f;
            const float appGap = 10f;
            int maxCards = Math.Min(4, applicants.Count);
            for (int i = 0; i < maxCards; i++)
            {
                ShopStaffApplicant app = applicants[i];
                if (app == null)
                {
                    continue;
                }

                float cy = ry + i * (appCardH + appGap);
                if (DrawStaffApplicantCard(
                    rx,
                    cy,
                    rw,
                    appCardH,
                    app,
                    _selectedStaffShift,
                    targetOccupied,
                    bankBalance,
                    inputReady))
                {
                    PendingStaffApplicantId = app.Id;
                    PendingStaffShift = _selectedStaffShift;
                    chosenAction = ShopBusinessUiAction.HireStaff;
                }
            }

            if (!string.IsNullOrEmpty(_noticeText) && nowMs <= _noticeUntilMs)
            {
                float footerY = bodyY + bodyH - 36f;
                _canvas.DrawRect(rx, footerY - 6f, rw, 1f, UiColors.Divider);
                Color noticeCol = _noticePositive ? UiColors.Success : UiColors.Accent;
                string clipped = _canvas.FitTextWithEllipsis(_noticeText, rw, 0.19f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(clipped, rx, footerY, 26f, 0.19f, noticeCol, Alignment.Left, Font.ChaletLondon);
            }

            _canvas.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(catalogPath));
            _canvas.FlushStaleSprites();
        }

        private static ShopStaffShift PickDefaultStaffShift(ShopBusinessRecord rec)
        {
            if (rec == null || rec.DayStaff == null)
            {
                return ShopStaffShift.Day;
            }

            if (rec.NightStaff == null)
            {
                return ShopStaffShift.Night;
            }

            if (rec.LogisticsStaff == null)
            {
                return ShopStaffShift.Logistics;
            }

            return ShopStaffShift.Day;
        }

        private static string FormatLogisticsCountdown(long remainingMs)
        {
            int totalSec = (int)Math.Max(1, Math.Ceiling(remainingMs / 1000.0));
            int mins = totalSec / 60;
            int secs = totalSec % 60;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", mins, secs);
        }

        private bool DrawStaffShiftCard(
            float x,
            float y,
            float w,
            float h,
            ShopStaffShift shift,
            ShopStaffMember staff,
            bool isCurrentShift,
            bool isSelected,
            bool autoRestockEnabled,
            long logisticsTripRemainingMs,
            bool inputReady,
            out bool cardClicked,
            out bool autoToggleClicked)
        {
            cardClicked = false;
            autoToggleClicked = false;
            bool isLogistics = shift == ShopStaffShift.Logistics;
            bool cardHovered = inputReady && _canvas.Hit(x, y, w, h);

            Color cardBg = isSelected
                ? UiColors.SlotActive
                : (cardHovered ? UiColors.SlotHover : SubtleSurfaceBg);
            Color borderCol = isSelected
                ? UiColors.Accent
                : (cardHovered ? UiColors.GlassBorderHover : UiColors.GlassBorder);

            _canvas.DrawRect(x, y, w, h, cardBg);
            _canvas.DrawOutline(x, y, w, h, isSelected ? 1.5f : 1f, borderCol);

            float ix = x + 14f;
            float iw = w - 28f;

            // Top row: shift name + live tag + status pill
            string shiftTitle = isLogistics
                ? "LOGISTIK & GUDANG"
                : (shift == ShopStaffShift.Night ? "SHIFT MALAM" : "SHIFT SIANG");
            string shiftHours = isLogistics
                ? "24 JAM"
                : (shift == ShopStaffShift.Night ? "22:00-06:00" : "06:00-22:00");
            _canvas.DrawText(shiftTitle, ix, y + 10f, 0.21f, isSelected ? UiColors.Text : UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            float titleW = _canvas.MeasureTextWidth(shiftTitle, 0.21f, Font.ChaletLondon);
            _canvas.DrawText(shiftHours, ix + titleW + 8f, y + 11f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            string dutyBadge;
            Color dutyBg;
            Color dutyFg;
            if (staff == null)
            {
                dutyBadge = (!isLogistics && isCurrentShift) ? "TUTUP" : "KOSONG";
                dutyBg = (!isLogistics && isCurrentShift) ? UiColors.AccentSoft : UiColors.EmptySlot;
                dutyFg = (!isLogistics && isCurrentShift) ? UiColors.Accent : UiColors.TextMuted;
            }
            else if (staff.IsOnTraumaLeave)
            {
                dutyBadge = $"TRAUMA {ShopBusinessService.FormatRemainingLease(staff.TraumaLeaveRemainingMs)}";
                dutyBg = UiColors.AccentSoft;
                dutyFg = UiColors.Warning;
            }
            else if (staff.UnpaidDays > 0)
            {
                dutyBadge = "TERTUNGGAK";
                dutyBg = UiColors.AccentSoft;
                dutyFg = UiColors.Accent;
            }
            else if (isLogistics)
            {
                if (logisticsTripRemainingMs > 0L)
                {
                    dutyBadge = $"AMBIL {FormatLogisticsCountdown(logisticsTripRemainingMs)}";
                    dutyBg = AquaSoftBg;
                    dutyFg = UiColors.CatConsumable;
                }
                else
                {
                    dutyBadge = "SIAGA";
                    dutyBg = MatchaSoftBg;
                    dutyFg = UiColors.Success;
                }
            }
            else if (isCurrentShift)
            {
                dutyBadge = "BERTUGAS";
                dutyBg = MatchaSoftBg;
                dutyFg = UiColors.Success;
            }
            else
            {
                dutyBadge = "SIAP SHIFT";
                dutyBg = UiColors.EmptySlot;
                dutyFg = UiColors.TextSecondary;
            }

            float badgeW = Math.Max(54f, _canvas.MeasureTextWidth(dutyBadge, 0.15f, Font.ChaletLondon) + 14f);
            DrawStaffPill(x + w - 12f - badgeW, y + 8f, dutyBadge, dutyBg, dutyFg, dutyFg, 0.15f, 19f);

            _canvas.DrawRect(ix, y + 33f, iw, 1f, UiColors.Divider);

            if (staff == null)
            {
                // Clean, balanced empty state
                float boxY = y + 43f;
                float boxH = h - 55f;
                _canvas.DrawRect(ix, boxY, iw, boxH, UiColors.EmptySlot);
                _canvas.DrawOutline(ix, boxY, iw, boxH, 1f, UiColors.Divider);

                _canvas.DrawTextCenteredY(
                    isLogistics ? "SLOT LOGISTIK KOSONG" : "SLOT KASIR KOSONG",
                    ix + iw * 0.5f,
                    boxY + 14f,
                    24f,
                    0.28f,
                    UiColors.TextSecondary,
                    Alignment.Center,
                    Font.ChaletComprimeCologne);
                _canvas.DrawTextCenteredY(
                    isLogistics ? "Bongkar muatan & auto-restock otomatis." : "Penjualan pasif berhenti selama shift ini.",
                    ix + iw * 0.5f,
                    boxY + 42f,
                    20f,
                    0.18f,
                    UiColors.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                _canvas.DrawTextCenteredY(
                    isSelected ? "Pilih pelamar di panel kanan untuk merekrut" : "Klik kartu ini untuk memilih posisi",
                    ix + iw * 0.5f,
                    boxY + 66f,
                    20f,
                    0.17f,
                    isSelected ? UiColors.Accent : UiColors.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);

                if (cardHovered && _canvas.LeftJustPressed && !_waitAcceptRelease)
                {
                    EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                    cardClicked = true;
                }

                return false;
            }

            // Staffed profile layout
            ResolveStaffTierColors(staff.Tier, out Color tierBg, out Color tierFg);
            const float avatarSize = 40f;
            float avatarY = y + 43f;
            DrawStaffInitialsBadge(ix, avatarY, avatarSize, GetStaffInitials(staff.Name), tierBg, tierFg);

            float infoX = ix + avatarSize + 10f;
            float infoW = iw - avatarSize - 10f;
            _canvas.DrawText(_canvas.FitTextWithEllipsis(staff.Name, infoW - 84f, 0.28f, Font.ChaletComprimeCologne), infoX, avatarY - 2f, 0.28f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            string tierTxt = ShortTierBadge(staff.Tier);
            float tierPillW = Math.Max(46f, _canvas.MeasureTextWidth(tierTxt, 0.15f, Font.ChaletLondon) + 12f);
            DrawStaffPill(ix + iw - tierPillW, avatarY, tierTxt, tierBg, tierFg, tierFg, 0.15f, 18f);

            // Trait pill + short summary
            ResolveStaffTraitColors(staff.Trait, out Color traitBg, out Color traitFg);
            string traitLabel = ShopStaffCatalog.TraitLabel(staff.Trait).ToUpperInvariant();
            float traitPillW = DrawStaffPill(infoX, avatarY + 23f, traitLabel, traitBg, traitFg, traitFg, 0.14f, 17f);
            string traitDesc = ShopStaffCatalog.TraitSummary(staff.Trait);
            _canvas.DrawText(
                _canvas.FitTextWithEllipsis(traitDesc, Math.Max(40f, infoW - traitPillW - 8f), 0.16f, Font.ChaletLondon),
                infoX + traitPillW + 7f,
                avatarY + 24f,
                0.16f,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);

            // 2 compact mini stat bars
            float barRowY = y + 92f;
            const float barGap = 12f;
            float barW = (iw - barGap) * 0.5f;
            if (isLogistics)
            {
                float maxTripKg = ShopStaffCatalog.GetLogisticsMaxTripWeightKg(staff);
                int targetPct = (int)Math.Round(ShopStaffCatalog.GetLogisticsAutoFillTargetFraction(staff) * 100f);
                DrawMiniStatBar(ix, barRowY, barW, "MUATAN", $"{maxTripKg:0} kg/trip", maxTripKg / 160f, UiColors.CatConsumable);
                DrawMiniStatBar(ix + barW + barGap, barRowY, barW, "TARGET ISI", $"{targetPct}%", targetPct / 100f, UiColors.Success);
            }
            else
            {
                int effPct = (int)Math.Round(ShopStaffCatalog.GetSalesEfficiencyMultiplier(staff, shift) * 100.0);
                int secPct = (int)Math.Round(ShopStaffCatalog.GetThiefLossReductionFraction(staff) * 100.0);
                DrawMiniStatBar(ix, barRowY, barW, "LAYANAN", $"{effPct}%", effPct / 135f, UiColors.CatConsumable);
                DrawMiniStatBar(ix + barW + barGap, barRowY, barW, "KEAMANAN", $"-{secPct}%", secPct / 85f, UiColors.Success);
            }

            // Footer row: wage + handled count on left, action button(s) on right
            float footY = y + h - 30f;
            string unitLabel = isLogistics ? "trip" : "transaksi";
            string metaText = $"{InventoryPalette.Cash(staff.DailyWage)}/hr  •  {staff.LifetimeSalesHandled:N0} {unitLabel}";

            const float fireH = 22f;
            float fireW = isLogistics ? 62f : 78f;
            float fireX = ix + iw - fireW;
            bool fireHit = _canvas.Hit(fireX, footY, fireW, fireH);
            bool fired = DrawCleanButton(
                fireX,
                footY,
                fireW,
                fireH,
                "PECAT",
                DestructiveSoftBg,
                UiColors.OnDestructive,
                inputReady,
                hoverBorder: UiColors.DestructiveHover,
                textScale: 0.16f);

            bool autoHit = false;
            float metaMaxW = iw - fireW - 8f;
            if (isLogistics)
            {
                const float autoW = 86f;
                const float btnGap = 6f;
                float autoX = fireX - btnGap - autoW;
                metaMaxW = autoX - ix - 8f;
                autoHit = _canvas.Hit(autoX, footY, autoW, fireH);
                string autoLabel = autoRestockEnabled ? "AUTO: ON" : "AUTO: OFF";
                Color autoBg = autoRestockEnabled ? MatchaSoftBg : SubtleSurfaceBg;
                Color autoFg = autoRestockEnabled ? UiColors.Success : UiColors.TextMuted;
                Color autoBorder = autoRestockEnabled ? UiColors.Success : UiColors.GlassBorderHover;
                if (DrawCleanButton(
                    autoX,
                    footY,
                    autoW,
                    fireH,
                    autoLabel,
                    autoBg,
                    autoFg,
                    inputReady,
                    hoverBorder: autoBorder,
                    textScale: 0.15f))
                {
                    autoToggleClicked = true;
                }
            }

            _canvas.DrawTextCenteredY(
                _canvas.FitTextWithEllipsis(metaText, Math.Max(60f, metaMaxW), 0.17f, Font.ChaletLondon),
                ix,
                footY,
                22f,
                0.17f,
                UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);

            if (!fired && !autoToggleClicked && !fireHit && !autoHit && cardHovered && _canvas.LeftJustPressed && !_waitAcceptRelease)
            {
                EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                cardClicked = true;
            }

            return fired;
        }

        private void DrawCompactSummaryTile(float x, float y, float w, float h, string label, string value, Color valueCol)
        {
            _canvas.DrawRect(x, y, w, h, UiColors.Slot);
            _canvas.DrawText(label, x + 10f, y + 6f, 0.15f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(value, x + 10f, y + 20f, 0.28f, valueCol, Alignment.Left, Font.ChaletComprimeCologne);
        }

        private bool DrawStaffApplicantCard(
            float x,
            float y,
            float w,
            float h,
            ShopStaffApplicant app,
            ShopStaffShift targetShift,
            bool targetOccupied,
            int bankBalance,
            bool inputReady)
        {
            bool cardHovered = inputReady && _canvas.Hit(x, y, w, h);
            _canvas.DrawRect(x, y, w, h, cardHovered ? UiColors.SlotHover : UiColors.Slot);
            _canvas.DrawOutline(x, y, w, h, 1f, cardHovered ? UiColors.GlassBorderHover : UiColors.GlassBorder);

            ResolveStaffTierColors(app.Tier, out Color tierBg, out Color tierFg);
            ResolveStaffTraitColors(app.Trait, out Color traitBg, out Color traitFg);

            // Left: Initials avatar badge
            const float avatarSize = 46f;
            float avatarX = x + 12f;
            float avatarY = y + (h - avatarSize) * 0.5f;
            DrawStaffInitialsBadge(avatarX, avatarY, avatarSize, GetStaffInitials(app.Name), tierBg, tierFg);

            // Right CTA column
            const float ctaColW = 152f;
            float ctaX = x + w - 12f - ctaColW;

            // Middle content area
            float midX = avatarX + avatarSize + 12f;
            float midW = Math.Max(140f, ctaX - midX - 14f);

            // Row 1: Name + Tier Pill + Trait Pill
            string fittedName = _canvas.FitTextWithEllipsis(app.Name, 175f, 0.28f, Font.ChaletComprimeCologne);
            _canvas.DrawText(fittedName, midX, y + 9f, 0.28f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            float nameW = _canvas.MeasureTextWidth(fittedName, 0.28f, Font.ChaletComprimeCologne);

            float pillX = midX + nameW + 8f;
            float tierW = DrawStaffPill(pillX, y + 11f, ShortTierBadge(app.Tier), tierBg, tierFg, tierFg, 0.14f, 18f);
            string traitLabel = ShopStaffCatalog.TraitLabel(app.Trait).ToUpperInvariant();
            if (pillX + tierW + 6f + 60f < ctaX)
            {
                DrawStaffPill(pillX + tierW + 6f, y + 11f, traitLabel, traitBg, traitFg, traitFg, 0.14f, 18f);
            }

            // Row 2: Trait effect summary
            string traitDesc = ShopStaffCatalog.TraitSummary(app.Trait);
            _canvas.DrawText(
                _canvas.FitTextWithEllipsis(traitDesc, midW, 0.17f, Font.ChaletLondon),
                midX,
                y + 36f,
                0.17f,
                UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);

            // Row 3: 2 Mini stat bars (reflecting targetShift: Cashier vs Logistics)
            var previewMember = new ShopStaffMember
            {
                Tier = app.Tier,
                Trait = app.Trait,
                Shift = targetShift
            };
            float statY = y + 60f;
            const float statGap = 12f;
            float statW = (midW - statGap) * 0.5f;
            if (targetShift == ShopStaffShift.Logistics)
            {
                float maxTripKg = ShopStaffCatalog.GetLogisticsMaxTripWeightKg(previewMember);
                int targetPct = (int)Math.Round(ShopStaffCatalog.GetLogisticsAutoFillTargetFraction(previewMember) * 100f);
                DrawMiniStatBar(midX, statY, statW, "MUATAN", $"{maxTripKg:0} kg/trip", maxTripKg / 160f, UiColors.CatConsumable);
                DrawMiniStatBar(midX + statW + statGap, statY, statW, "TARGET ISI", $"{targetPct}%", targetPct / 100f, UiColors.Success);
            }
            else
            {
                int effPct = (int)Math.Round(ShopStaffCatalog.GetSalesEfficiencyMultiplier(previewMember, targetShift) * 100.0);
                int secPct = (int)Math.Round(ShopStaffCatalog.GetThiefLossReductionFraction(previewMember) * 100.0);
                DrawMiniStatBar(midX, statY, statW, "LAYANAN", $"{effPct}%", effPct / 135f, UiColors.CatConsumable);
                DrawMiniStatBar(midX + statW + statGap, statY, statW, "KEAMANAN", $"-{secPct}%", secPct / 85f, UiColors.Success);
            }

            // Right column: vertical divider + wage preview + single CTA button
            _canvas.DrawRect(ctaX - 8f, y + 12f, 1f, h - 24f, UiColors.Divider);

            int shiftWage = app.GetWageForShift(targetShift);
            string shiftTag = ShopStaffCatalog.ShortShiftLabel(targetShift);
            _canvas.DrawText($"GAJI {shiftTag}", ctaX + ctaColW, y + 12f, 0.15f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText($"{InventoryPalette.Cash(shiftWage)}/hr", ctaX + ctaColW, y + 26f, 0.28f, UiColors.Text, Alignment.Right, Font.ChaletComprimeCologne);

            bool canAfford = bankBalance >= app.HireFee;
            bool canHire = inputReady && canAfford && !targetOccupied;
            string occupiedLabel = targetShift == ShopStaffShift.Logistics
                ? "LOGISTIK TERISI"
                : $"SHIFT {shiftTag} TERISI";
            string btnLabel = targetOccupied
                ? occupiedLabel
                : (!canAfford ? "SALDO KURANG" : $"REKRUT • {InventoryPalette.Cash(app.HireFee)}");

            return DrawPayButton(btnLabel, ctaX, y + h - 42f, ctaColW, 30f, canHire, UiColors.Accent);
        }

        private float DrawStaffPill(
            float x,
            float y,
            string text,
            Color bg,
            Color border,
            Color fg,
            float textScale,
            float height)
        {
            float w = Math.Max(42f, _canvas.MeasureTextWidth(text, textScale, Font.ChaletLondon) + 12f);
            _canvas.DrawRect(x, y, w, height, bg);
            _canvas.DrawOutline(x, y, w, height, 1f, border);
            _canvas.DrawTextCenteredY(text, x + w * 0.5f, y, height, textScale, fg, Alignment.Center, Font.ChaletLondon);
            return w;
        }

        private void DrawStaffInitialsBadge(float x, float y, float size, string initials, Color bg, Color fg)
        {
            _canvas.DrawRect(x, y, size, size, bg);
            _canvas.DrawOutline(x, y, size, size, 1.25f, fg);
            _canvas.DrawTextCenteredY(initials, x + size * 0.5f, y, size, 0.30f, fg, Alignment.Center, Font.ChaletComprimeCologne);
        }

        private void DrawMiniStatBar(float x, float y, float w, string label, string valueText, float fillFraction, Color fillCol)
        {
            _canvas.DrawText(label, x, y, 0.15f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(valueText, x + w, y, 0.15f, fillCol, Alignment.Right, Font.ChaletLondon);

            float trackY = y + 17f;
            const float trackH = 6f;
            _canvas.DrawRect(x, trackY, w, trackH, UiColors.EmptySlot);
            float fillW = w * EvoVMath.ClampFloat(fillFraction, 0f, 1f);
            if (fillW > 0.5f)
            {
                _canvas.DrawRect(x, trackY, fillW, trackH, fillCol);
            }
        }

        private static string ShortTierBadge(ShopStaffTier tier)
        {
            switch (tier)
            {
                case ShopStaffTier.Senior: return "SENIOR";
                case ShopStaffTier.Regular: return "TETAP";
                default: return "MAGANG";
            }
        }

        private static void ResolveStaffTierColors(ShopStaffTier tier, out Color bg, out Color fg)
        {
            switch (tier)
            {
                case ShopStaffTier.Senior:
                    bg = UiColors.AccentSoft;
                    fg = UiColors.Accent;
                    break;
                case ShopStaffTier.Regular:
                    bg = MatchaSoftBg;
                    fg = UiColors.Success;
                    break;
                default:
                    bg = UiColors.Slot;
                    fg = UiColors.TextSecondary;
                    break;
            }
        }

        private static void ResolveStaffTraitColors(ShopStaffTrait trait, out Color bg, out Color fg)
        {
            switch (trait)
            {
                case ShopStaffTrait.Friendly:
                case ShopStaffTrait.FastScanner:
                case ShopStaffTrait.Vigilant:
                    bg = MatchaSoftBg;
                    fg = UiColors.Success;
                    break;
                case ShopStaffTrait.NightOwl:
                    bg = AquaSoftBg;
                    fg = UiColors.CatConsumable;
                    break;
                case ShopStaffTrait.Clumsy:
                    bg = DestructiveSoftBg;
                    fg = UiColors.Warning;
                    break;
                default:
                    bg = UiColors.EmptySlot;
                    fg = UiColors.TextMuted;
                    break;
            }
        }

        private static string GetStaffInitials(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "KS";
            }

            string[] parts = name.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                return (char.ToUpperInvariant(parts[0][0]).ToString() + char.ToUpperInvariant(parts[1][0])).Trim();
            }

            return parts[0].Length >= 2
                ? parts[0].Substring(0, 2).ToUpperInvariant()
                : parts[0].ToUpperInvariant();
        }

        // =========================================================================
        // FINANCIAL REPORT VIEW (LAPORAN KEUANGAN TOKO)
        // =========================================================================

        private void DrawFinancialReportView(
            ShopBusinessService service,
            ShopBusinessSpec spec,
            ShopBusinessRecord rec,
            int bankBalance,
            string catalogPath,
            bool inputReady)
        {
            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float totalW = 1040f;
            const float gap = 16f;
            const float headerH = 74f;
            const float bodyH = 520f;
            float totalH = headerH + gap + bodyH;

            float originX = (screenW - totalW) * 0.5f;
            float originY = (1080f - totalH) * 0.5f;

            ShopBusinessFinancialSnapshot fin = service.GetFinancialSnapshot(_store.Id);
            Color netCol = ResolveProfitColor(fin.EstDailyNetProfit, fin.NetMarginPercent);

            // Header
            InventoryPalette.DrawGlassPanel(_canvas, originX, originY, totalW, headerH);

            float backX = originX + 18f;
            float backY = originY + (headerH - 34f) * 0.5f;
            if (DrawCleanButton(backX, backY, 108f, 34f, "ESC  Kembali", SubtleSurfaceBg, UiColors.Text, inputReady, textScale: 0.20f))
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                _inFinancialView = false;
                return;
            }

            string title = $"LAPORAN KEUANGAN - {_store.Name.ToUpperInvariant()}";
            _canvas.DrawText(_canvas.FitTextWithEllipsis(title, 470f, 0.36f, Font.ChaletComprimeCologne), backX + 124f, originY + 13f, 0.36f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            int effPct = (int)Math.Round(fin.WeightedStaffEfficiency * 100.0);
            string statusTxt = fin.IsOwned ? "MILIK PENUH" : "SEWA AKTIF";
            _canvas.DrawText(
                $"{statusTxt}  •  Efisiensi Kasir: {effPct}%  •  Siklus: {ShopBusinessService.FormatCycleSpeed(fin.StockCycleInGameDays)}",
                backX + 124f,
                originY + 46f,
                0.18f,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);

            float netRightX = originX + totalW - 22f;
            _canvas.DrawText("EST. LABA / HARI", netRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(FormatSignedCash(fin.EstDailyNetProfit), netRightX, originY + 29f, 0.32f, netCol, Alignment.Right, Font.ChaletComprimeCologne);

            float marginRightX = netRightX - 156f;
            _canvas.DrawRect(marginRightX + 16f, originY + 16f, 1f, headerH - 32f, UiColors.Divider);
            _canvas.DrawText("MARGIN BERSIH", marginRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            string marginTxt = fin.EstDailyGrossRevenue > 0
                ? $"{Math.Round(fin.NetMarginPercent):+0;-0;0}%"
                : "0%";
            _canvas.DrawText(marginTxt, marginRightX, originY + 29f, 0.32f, netCol, Alignment.Right, Font.ChaletComprimeCologne);

            // Body (2 equal columns)
            float bodyY = originY + headerH + gap;
            float colW = (totalW - gap) * 0.5f;
            float leftX = originX;
            float rightX = originX + colW + gap;

            InventoryPalette.DrawGlassPanel(_canvas, leftX, bodyY, colW, bodyH);
            InventoryPalette.DrawGlassPanel(_canvas, rightX, bodyY, colW, bodyH);

            const float pad = 20f;

            // =========================================================
            // LEFT PANEL: PROYEKSI LABA & RUGI (SAAT INI)
            // =========================================================
            float lx = leftX + pad;
            float lw = colW - pad * 2f;
            float ly = bodyY + 18f;

            _canvas.DrawText("PROYEKSI LABA & RUGI (SAAT INI)", lx, ly, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            string effBadge = effPct > 0 ? $"AKTIF {effPct}%" : "KASIR KOSONG";
            float effW = Math.Max(68f, _canvas.MeasureTextWidth(effBadge, 0.14f, Font.ChaletLondon) + 12f);
            DrawStaffPill(
                lx + lw - effW,
                ly - 1f,
                effBadge,
                effPct > 0 ? MatchaSoftBg : UiColors.AccentSoft,
                effPct > 0 ? UiColors.Success : UiColors.Accent,
                effPct > 0 ? UiColors.Success : UiColors.Accent,
                0.14f,
                18f);
            ly += 28f;

            // Table column headers
            float colDayRightX = lx + lw - 112f;
            float colCycleRightX = lx + lw;
            _canvas.DrawRect(lx, ly, lw, 24f, UiColors.Slot);
            _canvas.DrawText("KOMPONEN", lx + 10f, ly + 5f, 0.16f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText("PER HARI", colDayRightX - 8f, ly + 5f, 0.16f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText("PER SIKLUS", colCycleRightX - 10f, ly + 5f, 0.16f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            ly += 30f;

            const float rowStep = 34f;
            DrawFinancialTableRow(
                lx, ly, lw, colDayRightX, colCycleRightX,
                "Omzet Kotor",
                fin.EstDailyGrossRevenue > 0 ? $"+{InventoryPalette.Cash(fin.EstDailyGrossRevenue)}" : "$0",
                $"+{InventoryPalette.Cash(fin.EstCycleGrossRevenue)}",
                UiColors.Text,
                fin.EstDailyGrossRevenue > 0 ? UiColors.Text : UiColors.TextMuted);
            ly += rowStep;

            string franchiseLabel = fin.IsOwned ? "Potongan Franchise (0%)" : $"Potongan Franchise ({spec.LeaseFranchiseCutPercent}%)";
            DrawFinancialTableRow(
                lx, ly, lw, colDayRightX, colCycleRightX,
                franchiseLabel,
                fin.EstDailyFranchiseCut > 0 ? $"-{InventoryPalette.Cash(fin.EstDailyFranchiseCut)}" : "$0",
                fin.EstCycleFranchiseCut > 0 ? $"-{InventoryPalette.Cash(fin.EstCycleFranchiseCut)}" : "$0",
                UiColors.TextSecondary,
                fin.EstDailyFranchiseCut > 0 ? UiColors.Warning : UiColors.TextMuted);
            ly += rowStep;

            DrawFinancialTableRow(
                lx, ly, lw, colDayRightX, colCycleRightX,
                "Biaya Restok (HPP Dasar)",
                fin.EstDailyRestockCost > 0 ? $"-{InventoryPalette.Cash(fin.EstDailyRestockCost)}" : "$0",
                $"-{InventoryPalette.Cash(fin.EstCycleRestockCost)}",
                UiColors.TextSecondary,
                UiColors.TextSecondary);
            ly += rowStep;

            DrawFinancialTableRow(
                lx, ly, lw, colDayRightX, colCycleRightX,
                "Gaji Kasir (Siang + Malam)",
                fin.DailyWages > 0 ? $"-{InventoryPalette.Cash(fin.DailyWages)}" : "$0",
                fin.EstCycleWages > 0 ? $"-{InventoryPalette.Cash(fin.EstCycleWages)}" : "$0",
                UiColors.TextSecondary,
                fin.DailyWages > 0 ? UiColors.TextSecondary : UiColors.TextMuted);
            ly += rowStep;

            string leaseLabel = fin.IsLeased ? "Beban Sewa (Amortisasi 7H)" : "Beban Sewa (Milik Penuh)";
            DrawFinancialTableRow(
                lx, ly, lw, colDayRightX, colCycleRightX,
                leaseLabel,
                fin.DailyLeaseAmortized > 0 ? $"-{InventoryPalette.Cash(fin.DailyLeaseAmortized)}" : "$0",
                fin.EstCycleLease > 0 ? $"-{InventoryPalette.Cash(fin.EstCycleLease)}" : "$0",
                UiColors.TextSecondary,
                fin.DailyLeaseAmortized > 0 ? UiColors.Warning : UiColors.TextMuted);
            ly += rowStep + 4f;

            // Highlighted Total Row
            _canvas.DrawRect(lx, ly, lw, 42f, UiColors.SlotActive);
            _canvas.DrawOutline(lx, ly, lw, 42f, 1f, UiColors.GlassBorder);
            _canvas.DrawText("EST. LABA BERSIH", lx + 12f, ly + 12f, 0.20f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(FormatSignedCash(fin.EstDailyNetProfit), colDayRightX - 8f, ly + 9f, 0.28f, netCol, Alignment.Right, Font.ChaletComprimeCologne);
            _canvas.DrawText(
                fin.WeightedStaffEfficiency > 0.0 ? FormatSignedCash(fin.EstCycleNetProfit) : "$0",
                colCycleRightX - 10f,
                ly + 9f,
                0.28f,
                fin.WeightedStaffEfficiency > 0.0 ? ResolveProfitColor(fin.EstCycleNetProfit, fin.NetMarginPercent) : UiColors.TextMuted,
                Alignment.Right,
                Font.ChaletComprimeCologne);
            ly += 54f;

            // Restock delivery comparison strip
            int netWithCourier = fin.EstDailyNetProfit - fin.EstDailyCourierSurcharge;
            _canvas.DrawRect(lx, ly, lw, 48f, SubtleSurfaceBg);
            _canvas.DrawOutline(lx, ly, lw, 48f, 1f, UiColors.Divider);
            _canvas.DrawText("SIMULASI METODE RESTOK (LABA / HARI)", lx + 12f, ly + 7f, 0.15f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(
                $"Antar Sendiri: {FormatSignedCash(fin.EstDailyNetProfit)}/hr",
                lx + 12f, ly + 25f, 0.18f, netCol, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(
                $"Kurir NPC (+15%): {FormatSignedCash(netWithCourier)}/hr",
                lx + lw - 12f, ly + 25f, 0.18f, ResolveProfitColor(netWithCourier, fin.NetMarginPercent), Alignment.Right, Font.ChaletLondon);
            ly += 60f;

            // Dynamic Optimization Insight Card
            float insightH = (bodyY + bodyH - pad) - ly;
            if (insightH >= 58f)
            {
                _canvas.DrawRect(lx, ly, lw, insightH, SubtleSurfaceBg);
                _canvas.DrawOutline(lx, ly, lw, insightH, 1f, UiColors.Divider);
                _canvas.DrawText("CATATAN OPTIMASI", lx + 12f, ly + 9f, 0.16f, UiColors.CatConsumable, Alignment.Left, Font.ChaletLondon);

                string insightLine1;
                string insightLine2;
                if (fin.WeightedStaffEfficiency <= 0.0)
                {
                    insightLine1 = "Belum ada kasir bertugas pada shift aktif saat ini.";
                    insightLine2 = "Rekrut minimal 1 kasir di menu Karyawan agar penjualan pasif berjalan.";
                }
                else if (fin.EstDailyNetProfit < 0)
                {
                    insightLine1 = "Estimasi pengeluaran harian melebihi omzet lokasi toko ini.";
                    insightLine2 = fin.IsLeased
                        ? "Pertimbangkan kasir lebih hemat atau upgrade milik penuh agar bebas potongan."
                        : "Pertimbangkan menyesuaikan tier kasir atau antar stok sendiri agar hemat ongkir.";
                }
                else if (fin.IsLeased)
                {
                    int dailySavings = fin.EstDailyFranchiseCut + fin.DailyLeaseAmortized;
                    insightLine1 = $"Upgrade ke Milik Penuh menghemat +{InventoryPalette.Cash(dailySavings)}/hari.";
                    insightLine2 = "Bebas potongan franchise 15% dan bebas biaya perpanjangan sewa mingguan.";
                }
                else if (rec.NightStaff == null)
                {
                    insightLine1 = "Shift malam (22:00-06:00) masih kosong.";
                    insightLine2 = "Menambah kasir shift malam dapat meningkatkan omzet harian toko.";
                }
                else
                {
                    insightLine1 = "Struktur biaya & operasional toko berada dalam kondisi sehat.";
                    insightLine2 = "Jaga stok etalase tetap terisi dan tarik brankas sebelum penuh.";
                }

                _canvas.DrawText(_canvas.FitTextWithEllipsis(insightLine1, lw - 24f, 0.18f, Font.ChaletLondon), lx + 12f, ly + 30f, 0.18f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(_canvas.FitTextWithEllipsis(insightLine2, lw - 24f, 0.17f, Font.ChaletLondon), lx + 12f, ly + 50f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }

            // =========================================================
            // RIGHT PANEL: REALISASI HISTORIS & KOMPOSISI OMZET
            // =========================================================
            float rx = rightX + pad;
            float rw = colW - pad * 2f;
            float ry = bodyY + 18f;

            _canvas.DrawText("REALISASI HISTORIS (SEJAK BUKA)", rx, ry, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            ry += 28f;

            // 2x2 Summary KPI Grid
            const float kpiGap = 10f;
            float kpiW = (rw - kpiGap) * 0.5f;
            const float kpiH = 62f;

            Color actualProfitCol = fin.LifetimeOperatingProfit > 0
                ? UiColors.Success
                : (fin.LifetimeOperatingProfit < 0 ? UiColors.Accent : UiColors.TextSecondary);
            string roiText = fin.LifetimeLeaseAndBuyCost > 0
                ? (fin.RoiPercent >= 100.0 ? $"LUNAS ({Math.Round(fin.RoiPercent):N0}%)" : $"{Math.Round(fin.RoiPercent):N0}%")
                : "-";
            Color roiCol = fin.RoiPercent >= 100.0 ? UiColors.Success : UiColors.CatConsumable;

            DrawCompactSummaryTile(rx, ry, kpiW, kpiH, "TOTAL OMZET MASUK", InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeRevenue)), UiColors.Success);
            DrawCompactSummaryTile(rx + kpiW + kpiGap, ry, kpiW, kpiH, "TOTAL BIAYA OPS", InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeOperatingExpenses)), UiColors.Text);
            ry += kpiH + kpiGap;

            DrawCompactSummaryTile(rx, ry, kpiW, kpiH, "LABA OPS AKTUAL", FormatSignedCash(fin.LifetimeOperatingProfit), actualProfitCol);
            DrawCompactSummaryTile(rx + kpiW + kpiGap, ry, kpiW, kpiH, "BALIK MODAL (ROI)", roiText, roiCol);
            ry += kpiH + 16f;

            // Lifetime breakdown box
            const float histH = 122f;
            _canvas.DrawRect(rx, ry, rw, histH, SubtleSurfaceBg);
            _canvas.DrawOutline(rx, ry, rw, histH, 1f, UiColors.Divider);
            _canvas.DrawText("RINCIAN PENGELUARAN TERCATAT", rx + 12f, ry + 9f, 0.16f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            float hrY = ry + 32f;
            DrawKeyValueRow(rx + 12f, hrY, rw - 24f, "Modal Sewa & Beli Toko", InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeLeaseAndBuyCost)), UiColors.TextSecondary);
            DrawKeyValueRow(rx + 12f, hrY + 21f, rw - 24f, "Total Biaya Restok", InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeRestockCost)), UiColors.TextSecondary);
            DrawKeyValueRow(rx + 12f, hrY + 42f, rw - 24f, "Total Gaji Kasir", InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeWagesPaid)), UiColors.TextSecondary);
            DrawKeyValueRow(
                rx + 12f,
                hrY + 63f,
                rw - 24f,
                "Kerugian Pencurian",
                InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeTheftLoss)),
                fin.LifetimeTheftLoss > 0 ? UiColors.Warning : UiColors.TextMuted);
            ry += histH + 16f;

            // Daily Revenue Composition Bars
            float compH = (bodyY + bodyH - pad) - ry;
            _canvas.DrawRect(rx, ry, rw, compH, SubtleSurfaceBg);
            _canvas.DrawOutline(rx, ry, rw, compH, 1f, UiColors.Divider);
            _canvas.DrawText("KOMPOSISI OMZET HARIAN (%)", rx + 12f, ry + 9f, 0.16f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            double grossDenom = Math.Max(1.0, fin.EstDailyGrossRevenue);
            float profitFrac = fin.EstDailyGrossRevenue > 0 ? (float)Math.Max(0.0, fin.EstDailyNetProfit / grossDenom) : 0f;
            float restockFrac = fin.EstDailyGrossRevenue > 0 ? (float)(fin.EstDailyRestockCost / grossDenom) : 0f;
            float wageFrac = fin.EstDailyGrossRevenue > 0 ? (float)(fin.DailyWages / grossDenom) : 0f;
            float leaseFranchiseFrac = fin.EstDailyGrossRevenue > 0 ? (float)((fin.EstDailyFranchiseCut + fin.DailyLeaseAmortized) / grossDenom) : 0f;

            float barTopY = ry + 34f;
            const float barColGap = 16f;
            float halfBarW = (rw - 24f - barColGap) * 0.5f;
            DrawMiniStatBar(rx + 12f, barTopY, halfBarW, "PROFIT BERSIH", $"{Math.Round(profitFrac * 100f):0}%", profitFrac, netCol);
            DrawMiniStatBar(rx + 12f + halfBarW + barColGap, barTopY, halfBarW, "BIAYA RESTOK", $"{Math.Round(restockFrac * 100f):0}%", restockFrac, UiColors.CatConsumable);

            float barRow2Y = barTopY + 46f;
            DrawMiniStatBar(rx + 12f, barRow2Y, halfBarW, "GAJI KASIR", $"{Math.Round(wageFrac * 100f):0}%", wageFrac, UiColors.TextSecondary);
            DrawMiniStatBar(rx + 12f + halfBarW + barColGap, barRow2Y, halfBarW, "FRANCHISE & SEWA", $"{Math.Round(leaseFranchiseFrac * 100f):0}%", leaseFranchiseFrac, UiColors.Warning);

            _canvas.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(catalogPath));
            _canvas.FlushStaleSprites();
        }

        private void DrawFinancialTableRow(
            float x,
            float y,
            float w,
            float dayRightX,
            float cycleRightX,
            string label,
            string dayVal,
            string cycleVal,
            Color labelCol,
            Color valueCol)
        {
            _canvas.DrawText(label, x + 10f, y + 6f, 0.19f, labelCol, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(dayVal, dayRightX - 8f, y + 6f, 0.19f, valueCol, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(cycleVal, cycleRightX - 10f, y + 6f, 0.19f, valueCol, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawRect(x, y + 30f, w, 1f, UiColors.Divider);
        }

        private static string FormatSignedCash(long amount)
        {
            long abs = Math.Abs(amount);
            string formatted = InventoryPalette.Cash((int)Math.Min(int.MaxValue, abs));
            if (amount > 0) return $"+{formatted}";
            if (amount < 0) return $"-{formatted}";
            return "$0";
        }

        private static Color ResolveProfitColor(long profit, double marginPercent)
        {
            if (profit < 0) return UiColors.Accent;
            if (profit == 0) return UiColors.TextMuted;
            return marginPercent <= 15.0 ? UiColors.Warning : UiColors.Success;
        }

        // =========================================================================
        // SHARED DRAWING PRIMITIVES
        // =========================================================================

        private void DrawMetricTile(float x, float y, float w, float h, string label, string value, string sub, Color valueColor)
        {
            _canvas.DrawRect(x, y, w, h, UiColors.Slot);
            _canvas.DrawText(label, x + 14f, y + 8f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(value, x + 14f, y + 25f, 0.32f, valueColor, Alignment.Left, Font.ChaletComprimeCologne);
            if (!string.IsNullOrEmpty(sub))
            {
                string fitSub = _canvas.FitTextWithEllipsis(sub, w - 28f, 0.19f, Font.ChaletLondon);
                _canvas.DrawText(fitSub, x + 14f, y + 51f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }
        }

        private bool DrawCleanButton(
            float x,
            float y,
            float w,
            float h,
            string label,
            Color bg,
            Color fg,
            bool enabled,
            Color hoverBorder = default,
            float textScale = 0.23f)
        {
            bool hovered = enabled && _canvas.Hit(x, y, w, h);
            Color resolvedBg = hovered
                ? Color.FromArgb(
                    Math.Min(255, bg.A + 28),
                    Math.Min(255, bg.R + 18),
                    Math.Min(255, bg.G + 18),
                    Math.Min(255, bg.B + 18))
                : bg;

            _canvas.DrawRect(x, y, w, h, resolvedBg);
            _canvas.DrawRect(x, y, w, 1f, UiColors.GlassSheen);

            if (hovered)
            {
                Color stroke = hoverBorder.IsEmpty ? UiColors.GlassBorderHover : hoverBorder;
                _canvas.DrawOutline(x, y, w, h, 1.25f, stroke);
            }

            _canvas.DrawTextCenteredY(label, x + w * 0.5f, y, h, textScale, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && _canvas.LeftJustPressed;
        }

        private bool DrawQuickAddButton(string label, float x, float y, float w, float h, bool enabled, float alpha)
        {
            bool hovered = enabled && _canvas.Hit(x, y, w, h);
            Color bg = !enabled
                ? ScaleAlpha(UiColors.DisabledBg, alpha)
                : ScaleAlpha(hovered ? UiColors.Accent : UiColors.AccentSoft, alpha);
            Color border = !enabled
                ? ScaleAlpha(UiColors.Divider, alpha)
                : ScaleAlpha(UiColors.Accent, alpha);
            Color fg = !enabled
                ? ScaleAlpha(UiColors.DisabledFg, alpha)
                : ScaleAlpha(hovered ? UiColors.OnAccent : UiColors.Accent, alpha);

            _canvas.DrawRect(x, y, w, h, bg);
            _canvas.DrawOutline(x, y, w, h, 1f, border);
            _canvas.DrawTextCenteredY(label, x + w * 0.5f, y, h, 0.18f, fg, Alignment.Center, Font.ChaletLondon);
            return enabled && hovered && _canvas.LeftJustPressed;
        }

        private bool DrawTinyCartButton(string label, float x, float y, float w, float h, bool enabled, bool destructive = false)
        {
            bool hovered = enabled && _canvas.Hit(x, y, w, h);
            Color bg = !enabled
                ? UiColors.DisabledBg
                : (hovered ? (destructive ? UiColors.Destructive : UiColors.AccentSoft) : UiColors.BgSolid);
            Color border = !enabled
                ? UiColors.Divider
                : (hovered ? (destructive ? UiColors.DestructiveHover : UiColors.Accent) : UiColors.GlassBorder);
            Color fg = !enabled
                ? UiColors.DisabledFg
                : (hovered ? (destructive ? UiColors.OnDestructive : UiColors.Accent) : UiColors.TextSecondary);

            _canvas.DrawRect(x, y, w, h, bg);
            _canvas.DrawOutline(x, y, w, h, 1f, border);
            _canvas.DrawTextCenteredY(label, x + w * 0.5f, y, h, 0.19f, fg, Alignment.Center, Font.ChaletLondon);
            return enabled && hovered && _canvas.LeftJustPressed;
        }

        private bool DrawPayButton(string label, float x, float y, float w, float h, bool enabled, Color accentColor)
        {
            bool hovered = enabled && _canvas.Hit(x, y, w, h);
            Color bg = !enabled
                ? UiColors.DisabledBg
                : (hovered
                    ? Color.FromArgb(255, Math.Min(255, accentColor.R + 16), Math.Min(255, accentColor.G + 16), Math.Min(255, accentColor.B + 16))
                    : accentColor);
            Color fg = !enabled ? UiColors.DisabledFg : UiColors.OnAccent;

            _canvas.DrawRect(x, y, w, h, bg);
            if (!enabled)
            {
                _canvas.DrawOutline(x, y, w, h, 1f, UiColors.Divider);
            }

            string fitted = _canvas.FitTextWithEllipsis(label, w - 16f, 0.23f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.23f, fg, Alignment.Center, Font.ChaletLondon);
            return enabled && hovered && _canvas.LeftJustPressed;
        }

        private static Color ScaleAlpha(Color c, float factor)
        {
            int a = (int)Math.Round(c.A * EvoVMath.ClampFloat(factor, 0f, 1f));
            return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B);
        }
    }
}
