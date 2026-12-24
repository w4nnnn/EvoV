using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Interiors;
using EvoV.Inventory;
using EvoV.UI;
using GTA.UI;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Phone
{
    internal sealed partial class PhoneUi
    {
        private void DrawPropertyListScreen(float x, float y, float w, float h, PhoneState state, PropertyService propertyService)
        {
            IReadOnlyList<InteriorSpec> properties = state.GetOrderedProperties(propertyService);
            DrawAppHeader(x, y, w, "DYNASTY 8", string.Empty);

            float listY = y + 48f;
            float pad = 10f;
            float rowW = w - pad * 2f;
            float rowH = 74f;
            float gap = 8f;

            if (properties.Count == 0)
            {
                _canvas.DrawText(
                    "Belum ada properti tersedia.",
                    x + w * 0.5f,
                    listY + 120f,
                    0.26f,
                    InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                return;
            }

            int start = state.PropertyScrollOffset;
            int end = Math.Min(properties.Count, start + PhoneState.PropertyVisibleRows);
            for (int i = start; i < end; i++)
            {
                int visualIndex = i - start;
                float ry = listY + visualIndex * (rowH + gap);
                InteriorSpec prop = properties[i];
                bool selected = i == state.PropertySelectedIndex;

                PropertyAccessStatus status = propertyService != null
                    ? propertyService.GetAccessStatus(prop.Id)
                    : PropertyAccessStatus.Locked;
                PropertyRecord rec = propertyService?.GetRecord(prop.Id);

                _canvas.DrawRect(x + pad, ry, rowW, rowH, selected ? InventoryPalette.SlotActive : InventoryPalette.Surface);
                _canvas.DrawOutline(x + pad, ry, rowW, rowH, selected ? 2f : 1f, selected ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);

                string badgeText = status == PropertyAccessStatus.Locked
                    ? PropertyLabels.AccessModeTag(prop.PropertyAccessMode)
                    : PropertyLabels.StatusBadge(status);
                Color badgeColor = GetPropertyStatusColor(status);

                string name = _canvas.FitTextWithEllipsis(prop.Name, rowW - 82f, 0.23f, Font.ChaletLondon);
                _canvas.DrawText(name, x + pad + 9f, ry + 7f, 0.23f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(badgeText, x + pad + rowW - 9f, ry + 8f, 0.20f, badgeColor, Alignment.Right, Font.ChaletLondon);

                string stashLine = $"Stash {prop.StashMaxSlots} slot | {prop.StashMaxWeightKg:0} kg";
                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(stashLine, rowW - 18f, 0.20f, Font.ChaletLondon),
                    x + pad + 9f,
                    ry + 29f,
                    0.20f,
                    InventoryPalette.TextMuted,
                    Alignment.Left,
                    Font.ChaletLondon);

                string priceLine;
                if (status == PropertyAccessStatus.Rented && rec != null)
                {
                    priceLine = "Sisa sewa: " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                }
                else if (status == PropertyAccessStatus.Owned)
                {
                    priceLine = "Kepemilikan Permanen";
                }
                else
                {
                    priceLine = BuildPropertyPriceSummary(prop);
                }

                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(priceLine, rowW - 18f, 0.21f, Font.ChaletLondon),
                    x + pad + 9f,
                    ry + 49f,
                    0.21f,
                    status == PropertyAccessStatus.Owned ? InventoryPalette.Success : InventoryPalette.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);
            }
        }

        private void DrawPropertyDetailScreen(float x, float y, float w, float h, PhoneState state, PropertyService propertyService)
        {
            InteriorSpec prop = InteriorCatalog.FindById(state.OpenPropertyId);
            DrawAppHeader(
                x,
                y,
                w,
                "DYNASTY 8",
                string.Empty);

            float pad = 12f;
            float cardW = w - pad * 2f;
            float cardY = y + 48f;

            if (prop == null)
            {
                _canvas.DrawText("Properti tidak ditemukan.", x + w * 0.5f, cardY + 80f, 0.26f, InventoryPalette.TextMuted, Alignment.Center, Font.ChaletLondon);
                return;
            }

            PropertyAccessStatus status = propertyService != null
                ? propertyService.GetAccessStatus(prop.Id)
                : PropertyAccessStatus.Locked;
            PropertyRecord rec = propertyService?.GetRecord(prop.Id);

            bool showStatusBadge = status != PropertyAccessStatus.Locked;
            int specRowCount = 1 + (prop.CanRent ? 1 : 0) + (prop.CanBuy ? 1 : 0);
            float titleBlockH = _canvas.MeasureTextWidth(prop.Name, 0.27f, Font.ChaletLondon) > (cardW - 24f) ? 46f : 26f;
            float badgeBlockH = showStatusBadge ? 24f : 0f;
            float dividerY = cardY + 14f + titleBlockH + badgeBlockH + 8f;
            float infoH = (dividerY - cardY) + 12f + (specRowCount * 26f) + 8f;

            // Property info summary card
            Color cardBorder = status == PropertyAccessStatus.Owned
                ? InventoryPalette.Success
                : (status == PropertyAccessStatus.Rented ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
            _canvas.DrawRect(x + pad, cardY, cardW, infoH, InventoryPalette.Surface);
            _canvas.DrawOutline(x + pad, cardY, cardW, infoH, 1.5f, cardBorder);

            _canvas.DrawWrappedText(
                prop.Name,
                x + pad + 12f,
                cardY + 12f,
                cardW - 24f,
                0.27f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletLondon);

            if (showStatusBadge)
            {
                string badgeText;
                Color badgeColor;
                if (status == PropertyAccessStatus.Owned)
                {
                    badgeText = "MILIK PERMANEN";
                    badgeColor = InventoryPalette.Success;
                }
                else if (status == PropertyAccessStatus.Rented && rec != null)
                {
                    badgeText = "SEWA  |  " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                    badgeColor = InventoryPalette.Accent;
                }
                else
                {
                    badgeText = "MODE SURVEI";
                    badgeColor = InventoryPalette.TextSecondary;
                }

                float badgeY = cardY + 12f + titleBlockH + 2f;
                _canvas.DrawText(badgeText, x + pad + 12f, badgeY, 0.20f, badgeColor, Alignment.Left, Font.ChaletLondon);
            }

            _canvas.DrawRect(x + pad + 12f, dividerY, cardW - 24f, 1f, InventoryPalette.Divider);

            float rowY = dividerY + 11f;
            DrawPropertySpecRow(
                x + pad + 12f,
                rowY,
                cardW - 24f,
                "Stash",
                $"{prop.StashMaxSlots} slot | {prop.StashMaxWeightKg:0} kg",
                InventoryPalette.Text);
            rowY += 26f;

            if (prop.CanRent)
            {
                DrawPropertySpecRow(
                    x + pad + 12f,
                    rowY,
                    cardW - 24f,
                    "Sewa",
                    $"{InventoryPalette.Cash(prop.RentPrice)} / {prop.RentDurationInGameDays} hari",
                    InventoryPalette.TextSecondary);
                rowY += 26f;
            }

            if (prop.CanBuy)
            {
                DrawPropertySpecRow(
                    x + pad + 12f,
                    rowY,
                    cardW - 24f,
                    "Beli",
                    InventoryPalette.Cash(prop.BuyPrice),
                    InventoryPalette.Success);
            }

            // Dynamic action buttons (only actionable choices, unified Matcha Noir & Hot Pink theme)
            IReadOnlyList<PhoneActionKind> actions = state.GetAvailablePropertyDetailActions(prop, status);
            int selectedIdx = EvoVMath.ClampInt(state.PropertyDetailActionIndex, 0, Math.Max(0, actions.Count - 1));

            float btnY = cardY + infoH + 14f;
            const float btnH = 44f;
            const float btnGap = 10f;

            for (int i = 0; i < actions.Count; i++)
            {
                string label;
                switch (actions[i])
                {
                    case PhoneActionKind.PropertyViewOrWaypoint:
                        label = status == PropertyAccessStatus.Owned || status == PropertyAccessStatus.Rented
                            ? "TANDAI GPS LOKASI"
                            : (status == PropertyAccessStatus.Viewing ? "GPS SURVEI (AKTIF)" : "CEK TEMPAT (SURVEI)");
                        break;
                    case PhoneActionKind.PropertyRentOrExtend:
                        label = status == PropertyAccessStatus.Rented
                            ? $"PERPANJANG ({InventoryPalette.Cash(prop.RentPrice)})"
                            : $"SEWA ({InventoryPalette.Cash(prop.RentPrice)} / {prop.RentDurationInGameDays}h)";
                        break;
                    case PhoneActionKind.PropertyBuy:
                        label = $"BELI PERMANEN ({InventoryPalette.Cash(prop.BuyPrice)})";
                        break;
                    default:
                        continue;
                }

                DrawPropertyActionButton(
                    x + pad,
                    btnY + i * (btnH + btnGap),
                    cardW,
                    btnH,
                    label,
                    selected: i == selectedIdx);
            }
        }

        private void DrawPropertySpecRow(float x, float y, float w, string label, string value, Color valueColor)
        {
            _canvas.DrawText(label, x, y, 0.21f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(value, x + w, y, 0.22f, valueColor, Alignment.Right, Font.ChaletLondon);
        }

        private void DrawPropertyActionButton(
            float x,
            float y,
            float w,
            float h,
            string label,
            bool selected)
        {
            Color bg = selected ? InventoryPalette.Accent : InventoryPalette.Surface;
            Color border = selected ? InventoryPalette.Accent : InventoryPalette.OutlineVariant;
            Color textColor = selected ? InventoryPalette.OnAccent : InventoryPalette.Text;

            _canvas.DrawRect(x, y, w, h, bg);
            _canvas.DrawOutline(x, y, w, h, selected ? 2f : 1f, border);

            string fitted = _canvas.FitTextWithEllipsis(label, w - 16f, 0.22f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.22f, textColor, Alignment.Center, Font.ChaletLondon);
        }

        private static Color GetPropertyStatusColor(PropertyAccessStatus status)
        {
            switch (status)
            {
                case PropertyAccessStatus.Owned:
                    return InventoryPalette.Success;
                case PropertyAccessStatus.Rented:
                    return InventoryPalette.Warning;
                case PropertyAccessStatus.Viewing:
                    return InventoryPalette.Accent;
                default:
                    return InventoryPalette.TextMuted;
            }
        }

        private static string BuildPropertyPriceSummary(InteriorSpec prop)
        {
            if (prop.CanRent && prop.CanBuy)
            {
                return $"Sewa {InventoryPalette.Cash(prop.RentPrice)}/{prop.RentDurationInGameDays}h | Beli {InventoryPalette.Cash(prop.BuyPrice)}";
            }

            if (prop.CanRent)
            {
                return $"Sewa {InventoryPalette.Cash(prop.RentPrice)} / {prop.RentDurationInGameDays} hari";
            }

            if (prop.CanBuy)
            {
                return $"Beli {InventoryPalette.Cash(prop.BuyPrice)}";
            }

            return "-";
        }

    }
}
