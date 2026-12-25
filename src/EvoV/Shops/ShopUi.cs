using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    /// <summary>
    /// Translucent Matcha Noir &amp; Hot Pink 24/7 store HUD rendered through
    /// <see cref="EvoVUiCanvas"/>, matching <see cref="InventoryUi"/> and <see cref="NpcLootUi"/>.
    /// </summary>
    internal sealed class ShopUi
    {
        private const float CardWidth = 1040f;
        private const float CardHeight = 680f;
        private const float HeaderHeight = 62f;
        private const float TabRowHeight = 42f;
        private const float OuterPad = 18f;
        private const float ColumnGap = 18f;
        private const float DetailPanelWidth = 340f;

        private const int GridCols = 3;
        private const int VisibleRows = 3;
        private const float CellGap = 10f;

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

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly Func<bool> _isBlocked;
        private readonly Func<ShopOffer, int, ShopPurchaseResult> _onPurchase;
        private readonly Action _onClose;

        private ShopLocation _activeStore;
        private ShopCategory _activeCategory = ShopCategory.All;
        private List<ShopOffer> _filteredOffers = new List<ShopOffer>();
        private int _selectedIndex;
        private int _scrollRow;
        private int _quantity = 1;
        private bool _waitAcceptRelease;

        private string _notice = string.Empty;
        private bool _noticeIsError;
        private long _noticeUntilMs;

        public ShopUi(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<bool> isBlocked,
            Func<ShopOffer, int, ShopPurchaseResult> onPurchase,
            Action onClose,
            EvoVLogger logger = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _isBlocked = isBlocked;
            _onPurchase = onPurchase ?? throw new ArgumentNullException(nameof(onPurchase));
            _onClose = onClose ?? throw new ArgumentNullException(nameof(onClose));
            _logger = logger;
            RebuildOffers();
        }

        public void OpenForStore(ShopLocation store)
        {
            _activeStore = store;
            _activeCategory = store != null && store.Brand == ShopBrand.HospitalPharmacy
                ? ShopCategory.Medical
                : ShopCategory.All;
            _scrollRow = 0;
            _selectedIndex = 0;
            _quantity = 1;
            _notice = string.Empty;
            _noticeIsError = false;
            _noticeUntilMs = 0;
            _ui.ResetInputState();
            _waitAcceptRelease = true;
            RebuildOffers();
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
                _onClose();
                return;
            }

            if (_isBlocked != null && _isBlocked())
            {
                _onClose();
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            float cardX = (screenW - CardWidth) * 0.5f;
            float cardY = (1080f - CardHeight) * 0.5f;

            // Dimmed backdrop + Matcha Noir glass card shell.
            UiKit.Backdrop(_ui, screenW);
            UiKit.Card(
                _ui,
                cardX,
                cardY,
                CardWidth,
                CardHeight,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1f,
                    topAccentHeight: 0f));

            if (DrawHeader(cardX, cardY, CardWidth, HeaderHeight))
            {
                return;
            }

            float bodyTop = cardY + HeaderHeight + 10f;
            float leftX = cardX + OuterPad;
            float leftW = CardWidth - OuterPad * 2f - ColumnGap - DetailPanelWidth;
            float detailX = leftX + leftW + ColumnGap;
            float bodyH = CardHeight - HeaderHeight - OuterPad - 10f;

            DrawCategoryTabs(leftX, bodyTop, leftW, TabRowHeight);

            float gridTop = bodyTop + TabRowHeight + 10f;
            float gridH = bodyH - TabRowHeight - 10f;
            DrawCatalogGrid(leftX, gridTop, leftW, gridH);

            DrawDetailPanel(detailX, bodyTop, DetailPanelWidth, bodyH, nowMs);
            DrawNoticeToastIfActive(cardX, cardY + CardHeight + 12f, CardWidth, nowMs);

            _ui.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(_catalog.CatalogPath));
        }

        private bool DrawHeader(float x, float y, float w, float h)
        {
            _ui.DrawRect(x, y, w, h, UiColors.Surface);
            UiKit.Divider(_ui, x, y + h - 1f, w);

            // Left: borderless "< Kembali" button matching InventoryUi & FishingShopUi.
            float backX = x + OuterPad;
            const float backBtnH = 34f;
            float backBtnY = y + (h - backBtnH) * 0.5f;
            if (UiKit.BackButton(_ui, backX, backBtnY, backBtnH, out float backW, allowClick: !_waitAcceptRelease))
            {
                _onClose();
                return true;
            }

            // Right: Cash pill + Bag weight pill flush to card right edge.
            int cash = _inventory.GetCashTotal();
            string cashText = "TUNAI: " + InventoryPalette.Cash(cash);
            float weightKg = _inventory.Inventory.TotalWeightGrams() / 1000f;
            string weightText = string.Format(
                CultureInfo.InvariantCulture,
                "TAS: {0:0.0} / {1:0.0} kg",
                weightKg,
                InventoryData.MaxWeightKg);

            const float pillH = 32f;
            float pillY = y + (h - pillH) * 0.5f;
            float cashPillW = Math.Max(148f, _ui.MeasureTextWidth(cashText, UiType.Subhead, Font.ChaletLondon) + 24f);
            float weightPillW = Math.Max(146f, _ui.MeasureTextWidth(weightText, UiType.BodyActive, Font.ChaletLondon) + 22f);

            float cashPillX = x + w - OuterPad - cashPillW;
            UiKit.Badge(
                _ui,
                cashPillX,
                pillY,
                cashPillW,
                pillH,
                cashText,
                new UiBadgeProps(
                    background: UiColors.BgSolid,
                    textColor: UiColors.Success,
                    borderColor: UiColors.Matcha,
                    outlineThickness: 1f,
                    textScale: UiType.Subhead));

            float weightPillX = cashPillX - 10f - weightPillW;
            UiKit.Badge(
                _ui,
                weightPillX,
                pillY,
                weightPillW,
                pillH,
                weightText,
                new UiBadgeProps(
                    background: UiColors.BgSolid,
                    textColor: UiColors.TextSecondary,
                    borderColor: UiColors.OutlineVariant,
                    outlineThickness: 1f,
                    textScale: UiType.BodyActive));

            // Store title after subtle vertical divider.
            float divX = backX + backW + 4f;
            _ui.DrawRect(divX, y + (h - 22f) * 0.5f, 1f, 22f, UiColors.Divider);

            string storeTitle = _activeStore != null && !string.IsNullOrWhiteSpace(_activeStore.Name)
                ? _activeStore.Name.ToUpperInvariant()
                : "24/7 SUPERMARKET";
            string storeArea = _activeStore != null && !string.IsNullOrWhiteSpace(_activeStore.Area)
                ? "  |  " + _activeStore.Area.ToUpperInvariant()
                : string.Empty;

            float titleX = divX + 14f;
            float titleMaxW = Math.Max(120f, weightPillX - titleX - 14f);
            string fittedTitle = _ui.FitTextWithEllipsis(storeTitle + storeArea, titleMaxW, 0.40f, Font.ChaletComprimeCologne);
            _ui.DrawTextCenteredY(
                fittedTitle,
                titleX,
                y,
                h,
                0.40f,
                UiColors.Text,
                Alignment.Left,
                Font.ChaletComprimeCologne);

            return false;
        }

        private void DrawCategoryTabs(float x, float y, float w, float h)
        {
            ShopCategory[] activeCategories = _activeStore != null && _activeStore.Brand == ShopBrand.HospitalPharmacy
                ? HospitalCategories
                : Categories;
            const float gap = 8f;
            float tabW = (w - gap * (activeCategories.Length - 1)) / activeCategories.Length;

            for (int i = 0; i < activeCategories.Length; i++)
            {
                ShopCategory cat = activeCategories[i];
                float tx = x + i * (tabW + gap);
                bool active = _activeCategory == cat;

                if (UiKit.TabButton(_ui, tx, y, tabW, h, ShopCatalog.CategoryLabel(cat), active, UiType.Subhead) && !active)
                {
                    _activeCategory = cat;
                    _scrollRow = 0;
                    _selectedIndex = 0;
                    _quantity = 1;
                    RebuildOffers();
                }
            }
        }

        private void DrawCatalogGrid(float x, float y, float w, float h)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.SurfaceElevated);
            _ui.DrawOutline(x, y, w, h, 1f, InventoryPalette.OutlineVariant);

            int totalOffers = _filteredOffers.Count;
            if (totalOffers == 0)
            {
                _ui.DrawTextCenteredY(
                    "Tidak ada barang di kategori ini.",
                    x + w * 0.5f,
                    y,
                    h,
                    0.34f,
                    InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                return;
            }

            int totalRows = (totalOffers + GridCols - 1) / GridCols;
            int maxScroll = Math.Max(0, totalRows - VisibleRows);
            if (_scrollRow > maxScroll)
            {
                _scrollRow = maxScroll;
            }

            if (_ui.Hit(x, y, w, h))
            {
                if (_ui.ScrollUp && _scrollRow > 0)
                {
                    _scrollRow--;
                }
                else if (_ui.ScrollDown && _scrollRow < maxScroll)
                {
                    _scrollRow++;
                }
            }

            const float pad = 12f;
            float scrollbarSpace = maxScroll > 0 ? 12f : 0f;
            float innerW = w - pad * 2f - scrollbarSpace;
            float innerH = h - pad * 2f;
            float cellW = (innerW - CellGap * (GridCols - 1)) / GridCols;
            float cellH = (innerH - CellGap * (VisibleRows - 1)) / VisibleRows;

            for (int r = 0; r < VisibleRows; r++)
            {
                int rowIndex = _scrollRow + r;
                for (int c = 0; c < GridCols; c++)
                {
                    int idx = rowIndex * GridCols + c;
                    if (idx >= totalOffers)
                    {
                        continue;
                    }

                    ShopOffer offer = _filteredOffers[idx];
                    _catalog.TryGet(offer.ItemName, out ItemDef def);

                    float cx = x + pad + c * (cellW + CellGap);
                    float cy = y + pad + r * (cellH + CellGap);
                    bool selected = idx == _selectedIndex;
                    bool hover = _ui.Hit(cx, cy, cellW, cellH);

                    Color bg = selected
                        ? InventoryPalette.SlotActive
                        : (hover ? InventoryPalette.SlotHover : InventoryPalette.Slot);
                    Color border = selected
                        ? InventoryPalette.Accent
                        : (hover ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);

                    _ui.DrawRect(cx, cy, cellW, cellH, bg);
                    _ui.DrawOutline(cx, cy, cellW, cellH, selected ? 2f : 1f, border);

                    // Top-left owned count pill if player already carries this item.
                    int owned = _inventory.Inventory.GetTotalAmount(offer.ItemName);
                    if (owned > 0)
                    {
                        string ownedTag = "x" + owned.ToString(CultureInfo.InvariantCulture);
                        float tagW = Math.Max(34f, _ui.MeasureTextWidth(ownedTag, 0.24f, Font.ChaletLondon) + 12f);
                        _ui.DrawRect(cx + 6f, cy + 6f, tagW, 20f, InventoryPalette.BadgeBg);
                        _ui.DrawTextCenteredY(ownedTag, cx + 6f + tagW * 0.5f, cy + 6f, 20f, 0.24f, InventoryPalette.TextSecondary, Alignment.Center, Font.ChaletLondon);
                    }

                    // Top-right price badge.
                    string priceTag = InventoryPalette.Cash(offer.Price);
                    float priceW = Math.Max(46f, _ui.MeasureTextWidth(priceTag, 0.26f, Font.ChaletLondon) + 14f);
                    _ui.DrawRect(cx + cellW - priceW - 6f, cy + 6f, priceW, 22f, InventoryPalette.BadgeBg);
                    _ui.DrawTextCenteredY(priceTag, cx + cellW - 6f - priceW * 0.5f, cy + 6f, 22f, 0.26f, InventoryPalette.Success, Alignment.Center, Font.ChaletLondon);

                    // Center icon.
                    float iconSize = Math.Min(cellW - 36f, cellH - 58f);
                    iconSize = Math.Max(42f, Math.Min(74f, iconSize));
                    float iconX = cx + (cellW - iconSize) * 0.5f;
                    float iconY = cy + 28f;
                    string iconPath = InventorySlotPainter.GetIconPath(def, _catalog.CatalogPath);
                    InventorySlotPainter.DrawItemIcon(_ui, def, iconX, iconY, iconSize, iconPath: iconPath);

                    // Bottom item label.
                    string label = def != null ? def.Label : offer.ItemName;
                    string fitted = _ui.FitTextWithEllipsis(label, cellW - 14f, 0.27f, Font.ChaletLondon);
                    _ui.DrawText(fitted, cx + cellW * 0.5f, cy + cellH - 28f, 0.27f, InventoryPalette.Text, Alignment.Center, Font.ChaletLondon);

                    if (hover && _ui.LeftJustPressed)
                    {
                        if (_selectedIndex != idx)
                        {
                            _selectedIndex = idx;
                            _quantity = 1;
                        }
                    }
                }
            }

            if (maxScroll > 0)
            {
                UiKit.Scrollbar(_ui, x + w - 12f, y + pad, innerH, _scrollRow, maxScroll, VisibleRows, totalRows);
            }
        }

        private void DrawDetailPanel(float x, float y, float w, float h, long nowMs)
        {
            _ui.DrawRect(x, y, w, h, InventoryPalette.Surface);
            _ui.DrawOutline(x, y, w, h, 1f, InventoryPalette.OutlineVariant);

            if (_filteredOffers.Count == 0 || _selectedIndex < 0 || _selectedIndex >= _filteredOffers.Count)
            {
                _ui.DrawTextCenteredY(
                    "Pilih barang untuk dibeli.",
                    x + w * 0.5f,
                    y,
                    h,
                    0.32f,
                    InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                return;
            }

            ShopOffer offer = _filteredOffers[_selectedIndex];
            _catalog.TryGet(offer.ItemName, out ItemDef def);
            if (_quantity > offer.MaxPerPurchase)
            {
                _quantity = offer.MaxPerPurchase;
            }
            if (_quantity < 1)
            {
                _quantity = 1;
            }

            const float pad = 16f;
            float innerW = w - pad * 2f;
            float cursorY = y + pad;

            // Preview box with icon.
            const float previewH = 124f;
            _ui.DrawRect(x + pad, cursorY, innerW, previewH, InventoryPalette.BgSolid);
            _ui.DrawOutline(x + pad, cursorY, innerW, previewH, 1f, InventoryPalette.OutlineVariant);

            const float bigIcon = 88f;
            string iconPath = InventorySlotPainter.GetIconPath(def, _catalog.CatalogPath);
            InventorySlotPainter.DrawItemIcon(
                _ui,
                def,
                x + pad + (innerW - bigIcon) * 0.5f,
                cursorY + (previewH - bigIcon) * 0.5f,
                bigIcon,
                iconPath: iconPath);

            cursorY += previewH + 14f;

            // Name & category.
            string title = def != null ? def.Label : offer.ItemName;
            _ui.DrawText(
                _ui.FitTextWithEllipsis(title, innerW, 0.44f, Font.ChaletComprimeCologne),
                x + pad,
                cursorY,
                0.44f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletComprimeCologne);
            cursorY += 32f;

            string meta = string.Format(
                CultureInfo.InvariantCulture,
                "{0}  •  {1} / unit  •  {2:0.##} kg",
                ShopCatalog.CategoryLabel(offer.Category),
                InventoryPalette.Cash(offer.Price),
                (def?.WeightGrams ?? 0f) / 1000f);
            _ui.DrawText(meta, x + pad, cursorY, 0.27f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
            cursorY += 26f;

            // Description.
            string desc = def != null && !string.IsNullOrWhiteSpace(def.Description)
                ? def.Description
                : "Barang kebutuhan harian dari 24/7 Supermarket.";
            _ui.DrawWrappedText(desc, x + pad, cursorY, innerW, 0.27f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            cursorY += 56f;

            // Effect badges (for consumables).
            string effects = BuildEffectsSummary(def);
            if (!string.IsNullOrEmpty(effects))
            {
                _ui.DrawRect(x + pad, cursorY, innerW, 30f, InventoryPalette.BgSolid);
                _ui.DrawOutline(x + pad, cursorY, innerW, 30f, 1f, InventoryPalette.OutlineVariant);
                _ui.DrawTextCenteredY(effects, x + pad + 10f, cursorY, 30f, 0.25f, InventoryPalette.Success, Alignment.Left, Font.ChaletLondon);
                cursorY += 40f;
            }

            // Bottom checkout controls anchored near panel bottom.
            float buyBtnH = 44f;
            float buyBtnY = y + h - pad - buyBtnH;
            float statusY = buyBtnY - 30f;
            float qtyRowH = 38f;
            float qtyRowY = statusY - 12f - qtyRowH;
            float qtyLabelY = qtyRowY - 24f;

            _ui.DrawText(
                $"JUMLAH (maks {offer.MaxPerPurchase})",
                x + pad,
                qtyLabelY,
                0.26f,
                InventoryPalette.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);

            // Quantity buttons: [-], [qty display], [+], [MAX]
            float btnSmallW = 44f;
            float btnMaxW = 64f;
            float gap = 8f;
            float qtyBoxW = innerW - btnSmallW * 2f - btnMaxW - gap * 3f;

            float minusX = x + pad;
            if (DrawSmallButton("-", minusX, qtyRowY, btnSmallW, qtyRowH, _quantity > 1))
            {
                _quantity = Math.Max(1, _quantity - 1);
            }

            float qtyBoxX = minusX + btnSmallW + gap;
            _ui.DrawRect(qtyBoxX, qtyRowY, qtyBoxW, qtyRowH, InventoryPalette.BgSolid);
            _ui.DrawOutline(qtyBoxX, qtyRowY, qtyBoxW, qtyRowH, 1f, InventoryPalette.OutlineVariant);
            _ui.DrawTextCenteredY(
                _quantity.ToString(CultureInfo.InvariantCulture) + "x",
                qtyBoxX + qtyBoxW * 0.5f,
                qtyRowY,
                qtyRowH,
                0.34f,
                InventoryPalette.Text,
                Alignment.Center,
                Font.ChaletLondon);

            float plusX = qtyBoxX + qtyBoxW + gap;
            if (DrawSmallButton("+", plusX, qtyRowY, btnSmallW, qtyRowH, _quantity < offer.MaxPerPurchase))
            {
                _quantity = Math.Min(offer.MaxPerPurchase, _quantity + 1);
            }

            float maxX = plusX + btnSmallW + gap;
            if (DrawSmallButton("MAX", maxX, qtyRowY, btnMaxW, qtyRowH, _quantity < offer.MaxPerPurchase))
            {
                _quantity = offer.MaxPerPurchase;
            }

            // Live validation preview (cash & weight/slot check).
            int cash = _inventory.GetCashTotal();
            ShopPurchaseResult check = ShopPurchaseEvaluator.Validate(_inventory.Inventory, def, offer, _quantity, cash);
            int totalCost = offer.Price * _quantity;
            float addedWeightKg = ((def?.WeightGrams ?? 0f) * _quantity) / 1000f;

            string statusLine = check.Success
                ? string.Format(CultureInfo.InvariantCulture, "Total {0}  •  +{1:0.##} kg", InventoryPalette.Cash(totalCost), addedWeightKg)
                : check.Message;
            Color statusColor = check.Success ? InventoryPalette.TextSecondary : InventoryPalette.Warning;
            _ui.DrawText(
                _ui.FitTextWithEllipsis(statusLine, innerW, 0.26f, Font.ChaletLondon),
                x + pad,
                statusY,
                0.26f,
                statusColor,
                Alignment.Left,
                Font.ChaletLondon);

            // Primary BUY button.
            if (UiKit.Button(
                _ui,
                x + pad,
                buyBtnY,
                innerW,
                buyBtnH,
                "BELI  (" + InventoryPalette.Cash(totalCost) + ")",
                new UiButtonProps(
                    variant: UiVariant.Accent,
                    size: UiSize.Lg,
                    disabled: !check.Success,
                    drawOutline: true)))
            {
                ShopPurchaseResult res = _onPurchase(offer, _quantity);
                _notice = res.Message;
                _noticeIsError = !res.Success;
                _noticeUntilMs = nowMs + 2600;
            }
        }

        private void DrawNoticeToastIfActive(float cardX, float y, float cardW, long nowMs)
        {
            if (string.IsNullOrEmpty(_notice) || nowMs > _noticeUntilMs)
            {
                return;
            }

            Color accent = _noticeIsError ? UiColors.Warning : UiColors.Success;
            UiKit.Toast(_ui, cardX + cardW * 0.5f, y, cardW, _notice, accent, borderColor: accent, textScale: UiType.BodyActive);
        }

        private bool DrawSmallButton(string label, float x, float y, float w, float h, bool enabled)
        {
            return UiKit.Button(
                _ui,
                x,
                y,
                w,
                h,
                label,
                new UiButtonProps(
                    variant: UiVariant.Secondary,
                    size: UiSize.Lg,
                    disabled: !enabled,
                    drawOutline: true));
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
    }
}
