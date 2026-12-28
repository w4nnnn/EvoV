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
    }
}
