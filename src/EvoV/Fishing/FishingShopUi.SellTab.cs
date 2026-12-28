using System;
using System.Drawing;
using System.Globalization;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.UI;
using EvoV.UI.Kit;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Fishing
{
    internal sealed partial class FishingShopUi
    {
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
    }
}
