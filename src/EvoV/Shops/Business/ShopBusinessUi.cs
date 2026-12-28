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
    internal sealed partial class ShopBusinessUi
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
