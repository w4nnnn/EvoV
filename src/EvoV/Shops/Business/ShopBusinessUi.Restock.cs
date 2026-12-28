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
    internal sealed partial class ShopBusinessUi
    {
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

    }
}
