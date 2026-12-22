using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.UI;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Inventory
{
    /// <summary>
    /// Zero-GC bottom-center HUD renderer styled in Matcha Noir &amp; Hot Pink
    /// (<see cref="InventoryPalette"/>, DESIGN.md Section 2.4 &amp; 7) for:
    /// 1) Instant item-use / equip / holster / drop toast cards,
    /// 2) Timed item-use and weapon reload progress bar with item icon,
    /// 3) Tab hotbar peek strip (slots 1..5).
    /// </summary>
    internal sealed class InventoryFeedbackHud
    {
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly ItemDef _iconDefScratch = new ItemDef();

        public void Draw(
            long nowMs,
            InventoryData inventory,
            ItemDefCatalog catalog,
            int equippedWeaponSlot,
            ItemToastQueue toasts,
            HotbarPeekState hotbarPeek,
            bool showProgressBar,
            string progressLabel,
            ItemDef progressItemDef,
            float progressValue,
            bool suppressAll,
            bool suppressProgressBar)
        {
            if (suppressAll)
            {
                return;
            }

            float screenW = 1080f * Math.Max(1.0f, GameScreen.AspectRatio);
            string catalogPath = catalog?.CatalogPath;

            bool hotbarVisible = hotbarPeek != null && hotbarPeek.IsVisible(nowMs);
            bool progressVisible = showProgressBar && !suppressProgressBar;

            // 1. Hotbar peek strip (bottom-most when active, Y = 960..1034).
            if (hotbarVisible && inventory != null && catalog != null)
            {
                float alpha = hotbarPeek.ComputeAlpha(nowMs);
                DrawHotbarStrip(screenW, 960f, alpha, inventory, catalog, catalogPath, equippedWeaponSlot);
            }

            // 2. Active item/reload progress bar (Y = 876..948, same band as body search).
            if (progressVisible)
            {
                DrawProgressBar(screenW, 876f, progressLabel, progressItemDef, catalogPath, progressValue);
            }

            // 3. Instant item toasts: sit at bottom (Y = 968) normally, or neatly above
            //    whichever bottom HUD element is currently active so nothing overlaps.
            if (toasts != null)
            {
                toasts.Prune(nowMs);
                if (toasts.Entries.Count > 0)
                {
                    float toastY;
                    if (progressVisible)
                    {
                        toastY = 798f;
                    }
                    else if (hotbarVisible)
                    {
                        toastY = 882f;
                    }
                    else
                    {
                        toastY = 968f;
                    }

                    DrawToasts(screenW, toastY, nowMs, toasts.Entries, catalogPath);
                }
            }
        }

        private void DrawProgressBar(
            float screenW,
            float panelY,
            string label,
            ItemDef def,
            string catalogPath,
            float progress)
        {
            float clamped = Math.Max(0f, Math.Min(1f, progress));
            const float iconBoxSize = 44f;
            const float iconGap = 14f;
            const float barW = 264f;
            const float barH = 10f;
            const float padX = 16f;
            const float padY = 14f;
            const float panelW = padX + iconBoxSize + iconGap + barW + padX;
            const float panelH = padY + iconBoxSize + padY; // 72px, matches Searching Body HUD

            float panelX = (screenW - panelW) * 0.5f;
            float iconX = panelX + padX;
            float iconY = panelY + padY;
            float contentX = iconX + iconBoxSize + iconGap;
            float textY = panelY + 13f;
            float barY = panelY + 46f;

            _ui.DrawRect(panelX, panelY, panelW, panelH, InventoryPalette.Bg);
            _ui.DrawOutline(panelX, panelY, panelW, panelH, 1f, InventoryPalette.OutlineVariant);

            // Left icon box
            _ui.DrawRect(iconX, iconY, iconBoxSize, iconBoxSize, InventoryPalette.BgSolid);
            _ui.DrawOutline(iconX, iconY, iconBoxSize, iconBoxSize, 1f, InventoryPalette.OutlineVariant);
            if (def != null)
            {
                string iconPath = InventorySlotPainter.GetIconPath(def, catalogPath);
                InventorySlotPainter.DrawItemIcon(_ui, def, iconX + 4f, iconY + 4f, iconBoxSize - 8f, InventoryPalette.White, iconPath);
            }

            // Right label + progress bar
            string safeLabel = _ui.FitTextWithEllipsis(label ?? string.Empty, barW, 0.27f, Font.ChaletLondon);
            _ui.DrawText(safeLabel, contentX, textY, 0.27f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

            _ui.DrawRect(contentX, barY, barW, barH, InventoryPalette.BgSolid);
            _ui.DrawOutline(contentX, barY, barW, barH, 1f, InventoryPalette.OutlineVariant);
            if (clamped > 0.001f)
            {
                _ui.DrawRect(contentX, barY, barW * clamped, barH, InventoryPalette.Accent);
            }
        }

        private void DrawHotbarStrip(
            float screenW,
            float y,
            float alpha,
            InventoryData inventory,
            ItemDefCatalog catalog,
            string catalogPath,
            int equippedWeaponSlot)
        {
            const int hotbarSize = 5;
            const float slotSize = 74f;
            const float gap = 8f;
            const float pad = 8f;
            const float totalSlotsW = hotbarSize * slotSize + (hotbarSize - 1) * gap;
            const float panelW = totalSlotsW + pad * 2f;
            const float panelH = slotSize + pad * 2f;
            float panelX = (screenW - panelW) * 0.5f;

            _ui.DrawRect(panelX, y, panelW, panelH, ScaleAlpha(InventoryPalette.Bg, alpha));
            _ui.DrawOutline(panelX, y, panelW, panelH, 1f, ScaleAlpha(InventoryPalette.OutlineVariant, alpha));

            for (int i = 0; i < hotbarSize; i++)
            {
                float sx = panelX + pad + i * (slotSize + gap);
                float sy = y + pad;

                int invSlot = FindNthOccupiedSlot(inventory, i);
                InventoryItem item = invSlot >= 0 ? inventory.GetSlot(invSlot) : null;
                ItemDef def = null;
                bool hasItem = item != null && catalog.TryGet(item.DefName, out def);
                bool isEquipped = hasItem && invSlot == equippedWeaponSlot;

                Color cellBg = hasItem
                    ? (isEquipped ? InventoryPalette.SlotActive : InventoryPalette.Slot)
                    : InventoryPalette.EmptySlot;
                Color cellBorder = isEquipped ? InventoryPalette.Accent : InventoryPalette.OutlineVariant;

                _ui.DrawRect(sx, sy, slotSize, slotSize, ScaleAlpha(cellBg, alpha));
                _ui.DrawOutline(sx, sy, slotSize, slotSize, isEquipped ? 1.5f : 1f, ScaleAlpha(cellBorder, alpha));

                // Top-left hotkey badge (1..5)
                const float keySize = 18f;
                Color keyBg = isEquipped ? InventoryPalette.Accent : InventoryPalette.BgSolid;
                Color keyFg = isEquipped ? InventoryPalette.OnAccent : InventoryPalette.TextSecondary;
                _ui.DrawRect(sx + 3f, sy + 3f, keySize, keySize, ScaleAlpha(keyBg, alpha));
                _ui.DrawTextCenteredY(
                    (i + 1).ToString(),
                    sx + 3f + keySize * 0.5f,
                    sy + 3f,
                    keySize,
                    0.19f,
                    ScaleAlpha(keyFg, alpha),
                    Alignment.Center,
                    Font.ChaletLondon);

                if (hasItem && def != null)
                {
                    string iconPath = InventorySlotPainter.GetIconPath(def, catalogPath);
                    InventorySlotPainter.DrawItemIcon(
                        _ui,
                        def,
                        sx + 13f,
                        sy + 11f,
                        slotSize - 26f,
                        ScaleAlpha(InventoryPalette.White, alpha),
                        iconPath);

                    // Bottom-right quantity / ammo pill
                    string badgeText = def.IsWeaponType
                        ? (item.Ammo > 0 ? item.Ammo.ToString() : string.Empty)
                        : InventoryPalette.FormatCellBadge(def, item.Amount);
                    if (!string.IsNullOrEmpty(badgeText))
                    {
                        float bw = Math.Max(22f, _ui.MeasureTextWidth(badgeText, 0.17f, Font.ChaletLondon) + 8f);
                        const float bh = 16f;
                        float bx = sx + slotSize - bw - 3f;
                        float by = sy + slotSize - bh - 3f;
                        _ui.DrawRect(bx, by, bw, bh, ScaleAlpha(InventoryPalette.BadgeBg, alpha));
                        _ui.DrawTextCenteredY(
                            badgeText,
                            bx + bw * 0.5f,
                            by,
                            bh,
                            0.17f,
                            ScaleAlpha(def.IsMoneyItem ? InventoryPalette.Success : InventoryPalette.Text, alpha),
                            Alignment.Center,
                            Font.ChaletLondon);
                    }
                }
            }
        }

        private void DrawToasts(
            float screenW,
            float y,
            long nowMs,
            IReadOnlyList<ItemToastEntry> entries,
            string catalogPath)
        {
            const float cardW = 244f;
            const float compactCardH = 62f;
            const float detailCardH = 72f;
            const float gap = 10f;
            int count = entries.Count;
            float totalW = count * cardW + (count - 1) * gap;
            float startX = (screenW - totalW) * 0.5f;
            float bottomY = y + compactCardH;

            for (int i = 0; i < count; i++)
            {
                ItemToastEntry entry = entries[i];
                float alpha = ItemToastQueue.ComputeAlpha(entry, nowMs);
                if (alpha <= 0.01f)
                {
                    continue;
                }

                bool hasDetail = !string.IsNullOrEmpty(entry.DetailText);
                float cardH = hasDetail ? detailCardH : compactCardH;
                float cx = startX + i * (cardW + gap);
                float cy = bottomY - cardH;
                DrawSingleToast(cx, cy, cardW, cardH, entry, alpha, catalogPath);
            }
        }

        private void DrawSingleToast(
            float x,
            float y,
            float w,
            float h,
            ItemToastEntry entry,
            float alpha,
            string catalogPath)
        {
            const float pad = 9f;
            const float iconSize = 44f;
            float iconX = x + pad;
            float iconY = y + (h - iconSize) * 0.5f;
            float textX = iconX + iconSize + 10f;
            float textW = w - (textX - x) - pad;

            _ui.DrawRect(x, y, w, h, ScaleAlpha(InventoryPalette.Bg, alpha));
            _ui.DrawOutline(x, y, w, h, 1f, ScaleAlpha(InventoryPalette.OutlineVariant, alpha));

            // Icon box
            _ui.DrawRect(iconX, iconY, iconSize, iconSize, ScaleAlpha(InventoryPalette.BgSolid, alpha));
            _ui.DrawOutline(iconX, iconY, iconSize, iconSize, 1f, ScaleAlpha(InventoryPalette.OutlineVariant, alpha));

            _iconDefScratch.Name = entry.DefName;
            _iconDefScratch.Label = entry.Label;
            _iconDefScratch.IconName = entry.IconName;
            _iconDefScratch.Type = entry.ItemType;
            string iconPath = InventorySlotPainter.GetIconPath(_iconDefScratch, catalogPath);
            InventorySlotPainter.DrawItemIcon(
                _ui,
                _iconDefScratch,
                iconX + 4f,
                iconY + 4f,
                iconSize - 8f,
                ScaleAlpha(InventoryPalette.White, alpha),
                iconPath);

            Color badgeColor = ResolveBadgeColor(entry.Kind);
            string badge = entry.ActionBadge ?? string.Empty;
            bool hasDetail = !string.IsNullOrEmpty(entry.DetailText);

            if (hasDetail)
            {
                // 3-row layout when detail text is present: badge -> item name -> detail effect.
                string fittedBadge = _ui.FitTextWithEllipsis(badge, textW, 0.17f, Font.ChaletLondon);
                _ui.DrawText(fittedBadge, textX, y + 7f, 0.17f, ScaleAlpha(badgeColor, alpha), Alignment.Left, Font.ChaletLondon);

                string fittedLabel = _ui.FitTextWithEllipsis(entry.Label, textW, 0.24f, Font.ChaletLondon);
                _ui.DrawText(fittedLabel, textX, y + 23f, 0.24f, ScaleAlpha(InventoryPalette.Text, alpha), Alignment.Left, Font.ChaletLondon);

                Color detailColor = entry.Kind == ItemToastKind.Used || entry.Kind == ItemToastKind.Received
                    ? InventoryPalette.Success
                    : InventoryPalette.TextSecondary;
                string fittedDetail = _ui.FitTextWithEllipsis(entry.DetailText, textW, 0.18f, Font.ChaletLondon);
                _ui.DrawText(fittedDetail, textX, y + 47f, 0.18f, ScaleAlpha(detailColor, alpha), Alignment.Left, Font.ChaletLondon);
            }
            else
            {
                // Compact 2-row layout when no detail text is present: badge -> item name.
                string fittedBadge = _ui.FitTextWithEllipsis(badge, textW, 0.18f, Font.ChaletLondon);
                _ui.DrawText(fittedBadge, textX, y + 8f, 0.18f, ScaleAlpha(badgeColor, alpha), Alignment.Left, Font.ChaletLondon);

                string fittedLabel = _ui.FitTextWithEllipsis(entry.Label, textW, 0.25f, Font.ChaletLondon);
                _ui.DrawText(fittedLabel, textX, y + 29f, 0.25f, ScaleAlpha(InventoryPalette.Text, alpha), Alignment.Left, Font.ChaletLondon);
            }
        }

        private static Color ResolveBadgeColor(ItemToastKind kind)
        {
            switch (kind)
            {
                case ItemToastKind.Used:
                case ItemToastKind.Received:
                    return InventoryPalette.Success;
                case ItemToastKind.Equipped:
                    return InventoryPalette.Accent;
                case ItemToastKind.Dropped:
                case ItemToastKind.Cancelled:
                    return InventoryPalette.Warning;
                default:
                    return InventoryPalette.TextSecondary;
            }
        }

        private static Color ScaleAlpha(Color color, float alpha)
        {
            float clamped = Math.Max(0f, Math.Min(1f, alpha));
            int a = (int)Math.Round(color.A * clamped);
            return Color.FromArgb(Math.Max(0, Math.Min(255, a)), color.R, color.G, color.B);
        }

        private static int FindNthOccupiedSlot(InventoryData inventory, int index)
        {
            int occupied = 0;
            for (int slot = 0; slot < InventoryData.MaxSlots; slot++)
            {
                if (inventory.GetSlot(slot) != null)
                {
                    if (occupied == index)
                    {
                        return slot;
                    }

                    occupied++;
                }
            }

            return -1;
        }
    }
}
