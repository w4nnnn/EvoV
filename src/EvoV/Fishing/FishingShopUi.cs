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
    internal sealed partial class FishingShopUi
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
