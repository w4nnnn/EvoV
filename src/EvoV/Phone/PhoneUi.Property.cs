using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Interiors;
using EvoV.Inventory;
using EvoV.Shops;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA.UI;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Phone
{
    internal sealed partial class PhoneUi
    {
        private void DrawPropertyListScreen(
            float x,
            float y,
            float w,
            float h,
            PhoneState state,
            PropertyService propertyService,
            ShopBusinessService businessService = null)
        {
            DrawAppHeader(x, y, w, "DYNASTY 8", "< / >");

            float pad = 10f;
            float tabY = y + 46f;
            const float tabH = 26f;
            float tabW = (w - pad * 2f - 6f) * 0.5f;
            bool isBusinessTab = state.PropertyTabIndex == 1;

            // Borderless 2-tab switch: HUNIAN | BISNIS RITEL
            _canvas.DrawRect(x + pad, tabY, tabW, tabH, !isBusinessTab ? UiColors.AccentSoft : UiColors.Surface);
            _canvas.DrawTextCenteredY("HUNIAN", x + pad + tabW * 0.5f, tabY, tabH, 0.21f, !isBusinessTab ? UiColors.Accent : UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);

            _canvas.DrawRect(x + pad + tabW + 6f, tabY, tabW, tabH, isBusinessTab ? UiColors.AccentSoft : UiColors.Surface);
            _canvas.DrawTextCenteredY("BISNIS RITEL", x + pad + tabW + 6f + tabW * 0.5f, tabY, tabH, 0.21f, isBusinessTab ? UiColors.Accent : UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);

            float listY = tabY + tabH + 8f;
            float rowW = w - pad * 2f;

            if (isBusinessTab)
            {
                DrawBusinessListTab(x + pad, listY, rowW, state, businessService);
                return;
            }

            IReadOnlyList<InteriorSpec> properties = state.GetOrderedProperties(propertyService);
            float rowH = 68f;
            float gap = 7f;

            if (properties.Count == 0)
            {
                _canvas.DrawText(
                    "Belum ada properti tersedia.",
                    x + w * 0.5f,
                    listY + 120f,
                    0.26f,
                    UiColors.TextMuted,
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

                UiKit.Card(_canvas, x + pad, ry, rowW, rowH, new UiCardProps(
                    background: selected ? UiColors.SlotActive : UiColors.Surface,
                    borderColor: selected ? UiColors.Accent : UiColors.OutlineVariant,
                    borderThickness: selected ? 2f : 1f));

                string badgeText = status == PropertyAccessStatus.Locked
                    ? PropertyLabels.AccessModeTag(prop.PropertyAccessMode)
                    : PropertyLabels.StatusBadge(status);
                Color badgeColor = GetPropertyStatusColor(status);

                string name = _canvas.FitTextWithEllipsis(prop.Name, rowW - 82f, 0.23f, Font.ChaletLondon);
                _canvas.DrawText(name, x + pad + 9f, ry + 6f, 0.23f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(badgeText, x + pad + rowW - 9f, ry + 7f, 0.20f, badgeColor, Alignment.Right, Font.ChaletLondon);

                string stashLine = $"Stash {prop.StashMaxSlots} slot | {prop.StashMaxWeightKg:0} kg";
                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(stashLine, rowW - 18f, 0.19f, Font.ChaletLondon),
                    x + pad + 9f,
                    ry + 26f,
                    0.19f,
                    UiColors.TextMuted,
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
                    _canvas.FitTextWithEllipsis(priceLine, rowW - 18f, 0.20f, Font.ChaletLondon),
                    x + pad + 9f,
                    ry + 45f,
                    0.20f,
                    status == PropertyAccessStatus.Owned ? UiColors.Success : UiColors.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);
            }
        }

        private void DrawBusinessListTab(float x, float listY, float rowW, PhoneState state, ShopBusinessService businessService)
        {
            IReadOnlyList<ShopBusinessSpec> businesses = state.GetOrderedBusinesses(businessService);
            const float rowH = 82f;
            const float gap = 8f;

            int start = state.BusinessScrollOffset;
            int end = Math.Min(businesses.Count, start + PhoneState.BusinessVisibleRows);
            for (int i = start; i < end; i++)
            {
                int visualIndex = i - start;
                float ry = listY + visualIndex * (rowH + gap);
                ShopBusinessSpec spec = businesses[i];
                bool selected = i == state.BusinessSelectedIndex;

                ShopLocation loc = FindShopLocation(spec.StoreId);
                string storeName = loc != null ? loc.Name : spec.StoreId;
                ShopBusinessStatus status = businessService != null ? businessService.GetStatus(spec.StoreId) : ShopBusinessStatus.Available;
                ShopBusinessRecord rec = businessService?.GetRecord(spec.StoreId);

                UiKit.Card(_canvas, x, ry, rowW, rowH, new UiCardProps(
                    background: selected ? UiColors.SlotActive : UiColors.Surface,
                    borderColor: selected ? UiColors.Accent : UiColors.OutlineVariant,
                    borderThickness: selected ? 2f : 1f));

                bool hasEvent = businessService != null && businessService.HasOperationalEventFor(spec.StoreId);
                ActiveShopOperationalEvent activeEv = hasEvent ? businessService.ActiveOperationalEvent : null;

                string badge = hasEvent && activeEv != null
                    ? (activeEv.Kind == ShopOperationalEventKind.ThiefDisturbance ? "PENCURI!" : "DARURAT!")
                    : (status == ShopBusinessStatus.Owned
                        ? "MILIK"
                        : (status == ShopBusinessStatus.Leased ? "SEWA" : ShopBusinessCatalog.TierShortLabel(spec.Tier)));
                Color badgeCol = hasEvent
                    ? UiColors.Accent
                    : (status == ShopBusinessStatus.Owned
                        ? UiColors.Success
                        : (status == ShopBusinessStatus.Leased ? UiColors.CatConsumable : UiColors.Accent));

                string fitName = _canvas.FitTextWithEllipsis(storeName, rowW - 78f, 0.22f, Font.ChaletLondon);
                _canvas.DrawText(fitName, x + 9f, ry + 7f, 0.22f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(badge, x + rowW - 9f, ry + 8f, 0.19f, badgeCol, Alignment.Right, Font.ChaletLondon);

                string midLine;
                if (status != ShopBusinessStatus.Available && rec != null)
                {
                    midLine = $"Stok {(int)Math.Round(rec.StockPercent)}% | Brankas {InventoryPalette.Cash(rec.SafeCash)}";
                }
                else
                {
                    midLine = $"{ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays)} | Omzet {InventoryPalette.Cash(spec.GrossRevenuePerCycle)}";
                }

                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(midLine, rowW - 18f, 0.19f, Font.ChaletLondon),
                    x + 9f,
                    ry + 31f,
                    0.19f,
                    UiColors.TextMuted,
                    Alignment.Left,
                    Font.ChaletLondon);

                string bottomLine;
                if (status == ShopBusinessStatus.Leased && rec != null)
                {
                    bottomLine = $"Sisa sewa {ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs)} | Enter: GPS";
                }
                else if (status == ShopBusinessStatus.Owned)
                {
                    bottomLine = $"Kap. Brankas {InventoryPalette.Cash(spec.SafeCapacity)} | Enter: GPS";
                }
                else
                {
                    bottomLine = $"Sewa {InventoryPalette.Cash(spec.WeeklyLeasePrice)}/mgg | Beli {InventoryPalette.Cash(spec.BuyPrice)}";
                }

                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(bottomLine, rowW - 18f, 0.19f, Font.ChaletLondon),
                    x + 9f,
                    ry + 53f,
                    0.19f,
                    status == ShopBusinessStatus.Owned ? UiColors.Success : UiColors.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);
            }
        }

        private void DrawRetailPortalScreen(
            float x,
            float y,
            float w,
            float h,
            PhoneState state,
            ShopBusinessService businessService)
        {
            DrawAppHeader(x, y, w, "EVOBIZ.LS", "PORTAL");

            float pad = 10f;
            float rowW = w - pad * 2f;

            // Compact web-portal URL bar
            float urlY = y + 44f;
            const float urlH = 22f;
            _canvas.DrawRect(x + pad, urlY, rowW, urlH, Color.FromArgb(205, 12, 18, 16));
            _canvas.DrawOutline(x + pad, urlY, rowW, urlH, 1f, UiColors.Divider);
            _canvas.DrawTextCenteredY(
                "https://evobiz.ls/toko-saya",
                x + pad + 8f,
                urlY,
                urlH,
                0.18f,
                UiColors.CatConsumable,
                Alignment.Left,
                Font.ChaletLondon);

            float listY = urlY + urlH + 8f;
            IReadOnlyList<ShopBusinessSpec> managed = state.GetManagedBusinesses(businessService);

            if (managed.Count == 0)
            {
                UiKit.Card(_canvas, x + pad, listY + 12f, rowW, 134f, new UiCardProps(
                    background: UiColors.Surface,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1f));
                _canvas.DrawText(
                    "Belum ada toko aktif.",
                    x + w * 0.5f,
                    listY + 34f,
                    0.25f,
                    UiColors.Text,
                    Alignment.Center,
                    Font.ChaletLondon);
                _canvas.DrawText(
                    "Buka Dynasty 8 -> BISNIS RITEL",
                    x + w * 0.5f,
                    listY + 66f,
                    0.20f,
                    UiColors.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                _canvas.DrawText(
                    "untuk sewa atau beli toko pertama.",
                    x + w * 0.5f,
                    listY + 86f,
                    0.20f,
                    UiColors.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                _canvas.DrawText(
                    "Kelola stok & sewa langsung dari sini.",
                    x + w * 0.5f,
                    listY + 114f,
                    0.18f,
                    UiColors.CatConsumable,
                    Alignment.Center,
                    Font.ChaletLondon);
                return;
            }

            const float rowH = 82f;
            const float gap = 8f;
            int start = state.RetailPortalScrollOffset;
            int end = Math.Min(managed.Count, start + PhoneState.RetailPortalVisibleRows);
            for (int i = start; i < end; i++)
            {
                int visualIndex = i - start;
                float ry = listY + visualIndex * (rowH + gap);
                ShopBusinessSpec spec = managed[i];
                bool selected = i == state.RetailPortalSelectedIndex;

                ShopBusinessStatus status = businessService != null
                    ? businessService.GetStatus(spec.StoreId)
                    : ShopBusinessStatus.Available;
                ShopBusinessRecord rec = businessService?.GetRecord(spec.StoreId);
                ShopLocation loc = FindShopLocation(spec.StoreId);

                UiKit.Card(_canvas, x + pad, ry, rowW, rowH, new UiCardProps(
                    background: selected ? UiColors.SlotActive : UiColors.Surface,
                    borderColor: selected ? UiColors.CatConsumable : UiColors.OutlineVariant,
                    borderThickness: selected ? 2f : 1f));

                string badgeText = status == ShopBusinessStatus.Owned ? "MILIK" : "SEWA";
                Color badgeColor = status == ShopBusinessStatus.Owned ? UiColors.Success : UiColors.CatConsumable;

                string storeName = loc != null ? loc.Name : spec.StoreId;
                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(storeName, rowW - 80f, 0.22f, Font.ChaletLondon),
                    x + pad + 9f,
                    ry + 7f,
                    0.22f,
                    UiColors.Text,
                    Alignment.Left,
                    Font.ChaletLondon);
                _canvas.DrawText(badgeText, x + pad + rowW - 9f, ry + 8f, 0.19f, badgeColor, Alignment.Right, Font.ChaletLondon);

                string midLine = rec != null
                    ? $"Stok {(int)Math.Round(rec.StockPercent)}% | Brankas {InventoryPalette.Cash(rec.SafeCash)}"
                    : $"{ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays)} | Omzet {InventoryPalette.Cash(spec.GrossRevenuePerCycle)}";

                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(midLine, rowW - 18f, 0.19f, Font.ChaletLondon),
                    x + pad + 9f,
                    ry + 31f,
                    0.19f,
                    UiColors.TextMuted,
                    Alignment.Left,
                    Font.ChaletLondon);

                string bottomLine = status == ShopBusinessStatus.Leased && rec != null
                    ? $"Sisa sewa {ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs)} | Enter: Kelola"
                    : $"Omzet {InventoryPalette.Cash(rec != null ? (int)Math.Min(int.MaxValue, rec.LifetimeRevenue) : 0)} | Enter: Kelola";

                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(bottomLine, rowW - 18f, 0.19f, Font.ChaletLondon),
                    x + pad + 9f,
                    ry + 53f,
                    0.19f,
                    selected ? UiColors.CatConsumable : (status == ShopBusinessStatus.Owned ? UiColors.Success : UiColors.TextSecondary),
                    Alignment.Left,
                    Font.ChaletLondon);
            }
        }

        private static ShopLocation FindShopLocation(string storeId)
        {
            for (int i = 0; i < ShopCatalog.DefaultLocations.Count; i++)
            {
                if (string.Equals(ShopCatalog.DefaultLocations[i].Id, storeId, StringComparison.OrdinalIgnoreCase))
                {
                    return ShopCatalog.DefaultLocations[i];
                }
            }

            return null;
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
                _canvas.DrawText("Properti tidak ditemukan.", x + w * 0.5f, cardY + 80f, 0.26f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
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
                ? UiColors.Success
                : (status == PropertyAccessStatus.Rented ? UiColors.Accent : UiColors.OutlineVariant);
            UiKit.Card(_canvas, x + pad, cardY, cardW, infoH, new UiCardProps(
                background: UiColors.Surface,
                borderColor: cardBorder,
                borderThickness: 1.5f));

            _canvas.DrawWrappedText(
                prop.Name,
                x + pad + 12f,
                cardY + 12f,
                cardW - 24f,
                0.27f,
                UiColors.Text,
                Alignment.Left,
                Font.ChaletLondon);

            if (showStatusBadge)
            {
                string badgeText;
                Color badgeColor;
                if (status == PropertyAccessStatus.Owned)
                {
                    badgeText = "MILIK PERMANEN";
                    badgeColor = UiColors.Success;
                }
                else if (status == PropertyAccessStatus.Rented && rec != null)
                {
                    badgeText = "SEWA  |  " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                    badgeColor = UiColors.Accent;
                }
                else
                {
                    badgeText = "MODE SURVEI";
                    badgeColor = UiColors.TextSecondary;
                }

                float badgeY = cardY + 12f + titleBlockH + 2f;
                _canvas.DrawText(badgeText, x + pad + 12f, badgeY, 0.20f, badgeColor, Alignment.Left, Font.ChaletLondon);
            }

            UiKit.Divider(_canvas, x + pad + 12f, dividerY, cardW - 24f, 1f, UiColors.Divider);

            float rowY = dividerY + 11f;
            DrawPropertySpecRow(
                x + pad + 12f,
                rowY,
                cardW - 24f,
                "Stash",
                $"{prop.StashMaxSlots} slot | {prop.StashMaxWeightKg:0} kg",
                UiColors.Text);
            rowY += 26f;

            if (prop.CanRent)
            {
                DrawPropertySpecRow(
                    x + pad + 12f,
                    rowY,
                    cardW - 24f,
                    "Sewa",
                    $"{InventoryPalette.Cash(prop.RentPrice)} / {prop.RentDurationInGameDays} hari",
                    UiColors.TextSecondary);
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
                    UiColors.Success);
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
            _canvas.DrawText(label, x, y, 0.21f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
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
            Color bg = selected ? UiColors.Accent : UiColors.Surface;
            Color border = selected ? UiColors.Accent : UiColors.OutlineVariant;
            Color textColor = selected ? UiColors.OnAccent : UiColors.Text;

            UiKit.Card(_canvas, x, y, w, h, new UiCardProps(
                background: bg,
                borderColor: border,
                borderThickness: selected ? 2f : 1f));

            string fitted = _canvas.FitTextWithEllipsis(label, w - 16f, 0.22f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fitted, x + w * 0.5f, y, h, 0.22f, textColor, Alignment.Center, Font.ChaletLondon);
        }

        private static Color GetPropertyStatusColor(PropertyAccessStatus status)
        {
            switch (status)
            {
                case PropertyAccessStatus.Owned:
                    return UiColors.Success;
                case PropertyAccessStatus.Rented:
                    return UiColors.Warning;
                case PropertyAccessStatus.Viewing:
                    return UiColors.Accent;
                default:
                    return UiColors.TextMuted;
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
