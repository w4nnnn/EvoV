using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EvoV.Gangs;
using EvoV.Interiors;
using EvoV.Phone;
using EvoV.Shops;

namespace EvoV.Overlay
{
    public static partial class OverlayPhoneSnapshot
    {
        private static void AppendBrowserHomeJson(
            StringBuilder sb,
            PhoneState state,
            PropertyService propertyService,
            ShopBusinessService businessService)
        {
            int ownedProps = propertyService != null ? propertyService.GetOwnedCount() : 0;
            int rentedProps = propertyService != null ? propertyService.GetRentedCount() : 0;
            int totalProps = state.GetOrderedProperties(propertyService).Count;
            int managedShops = state.GetManagedBusinesses(businessService).Count;
            int totalShops = state.GetOrderedBusinesses(businessService).Count;

            sb.Append("{\"ownedProperties\":");
            sb.Append(ownedProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"rentedProperties\":");
            sb.Append(rentedProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalProperties\":");
            sb.Append(totalProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"managedBusinesses\":");
            sb.Append(managedShops.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalBusinesses\":");
            sb.Append(totalShops.ToString(CultureInfo.InvariantCulture));
            sb.Append('}');
        }

        private static void AppendPropertyListJson(
            StringBuilder sb,
            PhoneState state,
            PropertyService propertyService,
            ShopBusinessService businessService,
            int bankBalance,
            int cashBalance)
        {
            bool isBusinessTab = state.PropertyTabIndex == 1;
            int ownedProps = propertyService != null ? propertyService.GetOwnedCount() : 0;
            int rentedProps = propertyService != null ? propertyService.GetRentedCount() : 0;
            int managedShops = state.GetManagedBusinesses(businessService).Count;
            int totalFunds = Math.Max(0, bankBalance) + Math.Max(0, cashBalance);

            sb.Append("{\"tabIndex\":");
            sb.Append(isBusinessTab ? "1" : "0");
            sb.Append(",\"ownedProperties\":");
            sb.Append(ownedProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"rentedProperties\":");
            sb.Append(rentedProps.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"managedBusinesses\":");
            sb.Append(managedShops.ToString(CultureInfo.InvariantCulture));

            if (!isBusinessTab)
            {
                IReadOnlyList<InteriorSpec> properties = state.GetOrderedProperties(propertyService);
                int selectedIdx = properties.Count > 0
                    ? Math.Max(0, Math.Min(state.PropertySelectedIndex, properties.Count - 1))
                    : 0;

                sb.Append(",\"selectedIndex\":");
                sb.Append(selectedIdx.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"totalCount\":");
                sb.Append(properties.Count.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"items\":[");

                for (int i = 0; i < properties.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    InteriorSpec prop = properties[i];
                    PropertyAccessStatus status = propertyService != null
                        ? propertyService.GetAccessStatus(prop.Id)
                        : PropertyAccessStatus.Locked;
                    PropertyRecord rec = propertyService?.GetRecord(prop.Id);

                    string badge = status == PropertyAccessStatus.Locked
                        ? PropertyLabels.AccessModeTag(prop.PropertyAccessMode)
                        : PropertyLabels.StatusBadge(status);
                    string badgeTone = status == PropertyAccessStatus.Owned
                        ? "success"
                        : (status == PropertyAccessStatus.Rented ? "warning" : (status == PropertyAccessStatus.Viewing ? "accent" : "muted"));
                    string subLine = $"Stash {prop.StashMaxSlots} slot  |  {prop.StashMaxWeightKg:0} kg";
                    string bottomLine;
                    if (status == PropertyAccessStatus.Rented && rec != null)
                    {
                        bottomLine = "Sisa sewa: " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                    }
                    else if (status == PropertyAccessStatus.Owned)
                    {
                        bottomLine = "Kepemilikan Permanen";
                    }
                    else
                    {
                        bottomLine = BuildPropertyPriceSummary(prop);
                    }

                    string priceLabel = status == PropertyAccessStatus.Owned
                        ? "Milik Permanen"
                        : (prop.CanBuy
                            ? FormatCash(prop.BuyPrice)
                            : (prop.CanRent
                                ? $"{FormatCash(prop.RentPrice)}/{prop.RentDurationInGameDays}h"
                                : "-"));
                    string pillText;
                    if (status == PropertyAccessStatus.Rented && rec != null)
                    {
                        pillText = "Sisa " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                    }
                    else if (status == PropertyAccessStatus.Owned)
                    {
                        pillText = "Aset Aktif";
                    }
                    else if (status == PropertyAccessStatus.Viewing)
                    {
                        pillText = "Mode Survei";
                    }
                    else if (prop.CanRent && prop.CanBuy)
                    {
                        pillText = $"Sewa {FormatCash(prop.RentPrice)}/{prop.RentDurationInGameDays}h";
                    }
                    else if (prop.CanRent)
                    {
                        pillText = "Khusus Sewa";
                    }
                    else if (prop.CanBuy)
                    {
                        pillText = "Beli Putus";
                    }
                    else
                    {
                        pillText = string.Empty;
                    }

                    int sortPrice = prop.CanBuy ? prop.BuyPrice : prop.RentPrice;
                    AppendDynastyCardItemJson(
                        sb,
                        i,
                        prop.Name,
                        badge,
                        badgeTone,
                        subLine,
                        bottomLine,
                        status == PropertyAccessStatus.Owned ? "success" : "muted",
                        sortPrice,
                        priceLabel,
                        pillText,
                        prop.CanRent,
                        prop.CanBuy,
                        status == PropertyAccessStatus.Owned,
                        status == PropertyAccessStatus.Rented,
                        false,
                        prop.StashMaxSlots,
                        $"D8-{(i + 1):00}");
                }

                sb.Append("],\"selectedProperty\":");
                if (properties.Count > 0)
                {
                    InteriorSpec sel = properties[selectedIdx];
                    AppendSelectedPropertyDetailJson(sb, state, sel, propertyService, totalFunds);
                }
                else
                {
                    sb.Append("null");
                }
                sb.Append(",\"selectedBusiness\":null}");
                return;
            }

            IReadOnlyList<ShopBusinessSpec> businesses = state.GetOrderedBusinesses(businessService);
            int bSelectedIdx = businesses.Count > 0
                ? Math.Max(0, Math.Min(state.BusinessSelectedIndex, businesses.Count - 1))
                : 0;

            sb.Append(",\"selectedIndex\":");
            sb.Append(bSelectedIdx.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalCount\":");
            sb.Append(businesses.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"items\":[");

            for (int i = 0; i < businesses.Count; i++)
            {
                if (i > 0) sb.Append(',');
                ShopBusinessSpec spec = businesses[i];
                ShopLocation loc = FindShopLocation(spec.StoreId);
                string storeName = loc != null ? loc.Name : spec.StoreId;
                ShopBusinessStatus status = businessService != null ? businessService.GetStatus(spec.StoreId) : ShopBusinessStatus.Available;
                ShopBusinessRecord rec = businessService?.GetRecord(spec.StoreId);
                bool hasEvent = businessService != null && businessService.HasOperationalEventFor(spec.StoreId);
                ActiveShopOperationalEvent activeEv = hasEvent ? businessService.ActiveOperationalEvent : null;

                string badge = hasEvent && activeEv != null
                    ? (activeEv.Kind == ShopOperationalEventKind.ThiefDisturbance ? "PENCURI!" : "DARURAT!")
                    : (status == ShopBusinessStatus.Owned
                        ? "MILIK"
                        : (status == ShopBusinessStatus.Leased ? "SEWA" : ShopBusinessCatalog.TierShortLabel(spec.Tier)));
                string badgeTone = hasEvent
                    ? "danger"
                    : (status == ShopBusinessStatus.Owned ? "success" : (status == ShopBusinessStatus.Leased ? "cyan" : "warning"));

                string subLine = status != ShopBusinessStatus.Available && rec != null
                    ? $"Stok {(int)Math.Round(rec.StockPercent)}%  |  Brankas {FormatCash(rec.SafeCash)}"
                    : $"{ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays)}  |  Omzet {FormatCash(spec.GrossRevenuePerCycle)}";

                string bottomLine;
                if (status == ShopBusinessStatus.Leased && rec != null)
                {
                    bottomLine = $"Sisa sewa {ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs)}";
                }
                else if (status == ShopBusinessStatus.Owned)
                {
                    bottomLine = $"Kap. Brankas {FormatCash(spec.SafeCapacity)}";
                }
                else
                {
                    bottomLine = $"Sewa {FormatCash(spec.WeeklyLeasePrice)}/mgg  |  Beli {FormatCash(spec.BuyPrice)}";
                }

                string bizPriceLabel = status == ShopBusinessStatus.Owned
                    ? "Milik Permanen"
                    : FormatCash(spec.BuyPrice);
                string bizPillText;
                if (hasEvent)
                {
                    bizPillText = "Gangguan Aktif";
                }
                else if (status == ShopBusinessStatus.Leased && rec != null)
                {
                    bizPillText = "Sisa " + ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs);
                }
                else if (status == ShopBusinessStatus.Owned && rec != null)
                {
                    bizPillText = $"Stok {(int)Math.Round(rec.StockPercent)}%";
                }
                else
                {
                    bizPillText = $"Sewa {FormatCash(spec.WeeklyLeasePrice)}/mgg";
                }

                AppendDynastyCardItemJson(
                    sb,
                    i,
                    storeName,
                    badge,
                    badgeTone,
                    subLine,
                    bottomLine,
                    status == ShopBusinessStatus.Owned ? "success" : "muted",
                    spec.BuyPrice,
                    bizPriceLabel,
                    bizPillText,
                    true,
                    true,
                    status == ShopBusinessStatus.Owned,
                    status == ShopBusinessStatus.Leased,
                    hasEvent,
                    spec.GrossRevenuePerCycle,
                    $"RT-{(i + 1):00}");
            }

            sb.Append("],\"selectedProperty\":null,\"selectedBusiness\":");
            if (businesses.Count > 0)
            {
                ShopBusinessSpec selBiz = businesses[bSelectedIdx];
                AppendSelectedBusinessDetailJson(sb, bSelectedIdx, selBiz, businessService);
            }
            else
            {
                sb.Append("null");
            }
            sb.Append('}');
        }

        private static void AppendSelectedPropertyDetailJson(
            StringBuilder sb,
            PhoneState state,
            InteriorSpec prop,
            PropertyService propertyService,
            int totalFunds)
        {
            PropertyAccessStatus status = propertyService != null
                ? propertyService.GetAccessStatus(prop.Id)
                : PropertyAccessStatus.Locked;
            PropertyRecord rec = propertyService?.GetRecord(prop.Id);

            string statusBadge;
            string statusTone;
            if (status == PropertyAccessStatus.Owned)
            {
                statusBadge = "MILIK PERMANEN";
                statusTone = "success";
            }
            else if (status == PropertyAccessStatus.Rented && rec != null)
            {
                statusBadge = "SEWA · " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                statusTone = "warning";
            }
            else if (status == PropertyAccessStatus.Viewing)
            {
                statusBadge = "MODE SURVEI";
                statusTone = "accent";
            }
            else
            {
                statusBadge = PropertyLabels.AccessModeTag(prop.PropertyAccessMode);
                statusTone = "muted";
            }

            IReadOnlyList<PhoneActionKind> actions = state.GetAvailablePropertyDetailActions(prop, status);

            sb.Append("{\"id\":");
            AppendJsonString(sb, prop.Id);
            sb.Append(",\"name\":");
            AppendJsonString(sb, prop.Name);
            sb.Append(",\"statusBadge\":");
            AppendJsonString(sb, statusBadge);
            sb.Append(",\"statusTone\":");
            AppendJsonString(sb, statusTone);
            sb.Append(",\"stashSlots\":");
            sb.Append(prop.StashMaxSlots.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"stashMaxWeightKg\":");
            sb.Append(((int)Math.Round(prop.StashMaxWeightKg)).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"rentText\":");
            AppendJsonString(sb, prop.CanRent ? $"{FormatCash(prop.RentPrice)} / {prop.RentDurationInGameDays} hari" : "Tidak disewakan");
            sb.Append(",\"buyText\":");
            AppendJsonString(sb, prop.CanBuy ? FormatCash(prop.BuyPrice) : "Khusus sewa");
            sb.Append(",\"canRent\":");
            sb.Append(prop.CanRent ? "true" : "false");
            sb.Append(",\"canBuy\":");
            sb.Append(prop.CanBuy ? "true" : "false");
            sb.Append(",\"actions\":[");

            bool first = true;
            for (int i = 0; i < actions.Count; i++)
            {
                string kind;
                string label;
                string tone;
                bool canAfford = true;
                switch (actions[i])
                {
                    case PhoneActionKind.PropertyViewOrWaypoint:
                        kind = "view";
                        label = status == PropertyAccessStatus.Owned || status == PropertyAccessStatus.Rented
                            ? "Tandai GPS Lokasi"
                            : (status == PropertyAccessStatus.Viewing ? "GPS Survei (Aktif)" : "Cek Tempat (Survei)");
                        tone = "cyan";
                        break;
                    case PhoneActionKind.PropertyRentOrExtend:
                        kind = "rent";
                        label = status == PropertyAccessStatus.Rented
                            ? $"Perpanjang ({FormatCash(prop.RentPrice)})"
                            : $"Sewa ({FormatCash(prop.RentPrice)} / {prop.RentDurationInGameDays}h)";
                        tone = "warning";
                        canAfford = totalFunds >= prop.RentPrice;
                        break;
                    case PhoneActionKind.PropertyBuy:
                        kind = "buy";
                        label = $"Beli Permanen ({FormatCash(prop.BuyPrice)})";
                        tone = "success";
                        canAfford = totalFunds >= prop.BuyPrice;
                        break;
                    default:
                        continue;
                }

                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"kind\":");
                AppendJsonString(sb, kind);
                sb.Append(",\"label\":");
                AppendJsonString(sb, label);
                sb.Append(",\"tone\":");
                AppendJsonString(sb, tone);
                sb.Append(",\"canAfford\":");
                sb.Append(canAfford ? "true" : "false");
                sb.Append('}');
            }

            sb.Append("]}");
        }

        private static void AppendSelectedBusinessDetailJson(
            StringBuilder sb,
            int index,
            ShopBusinessSpec spec,
            ShopBusinessService businessService)
        {
            ShopLocation loc = FindShopLocation(spec.StoreId);
            string storeName = loc != null ? loc.Name : spec.StoreId;
            ShopBusinessStatus status = businessService != null ? businessService.GetStatus(spec.StoreId) : ShopBusinessStatus.Available;
            ShopBusinessRecord rec = businessService?.GetRecord(spec.StoreId);
            bool hasEvent = businessService != null && businessService.HasOperationalEventFor(spec.StoreId);
            ActiveShopOperationalEvent activeEv = hasEvent ? businessService.ActiveOperationalEvent : null;

            string statusBadge = hasEvent && activeEv != null
                ? (activeEv.Kind == ShopOperationalEventKind.ThiefDisturbance ? "PENCURI!" : "DARURAT!")
                : (status == ShopBusinessStatus.Owned
                    ? "MILIK PERMANEN"
                    : (status == ShopBusinessStatus.Leased ? "SEWA AKTIF" : ShopBusinessCatalog.TierShortLabel(spec.Tier)));
            string statusTone = hasEvent
                ? "danger"
                : (status == ShopBusinessStatus.Owned ? "success" : (status == ShopBusinessStatus.Leased ? "cyan" : "warning"));

            int stockPct = rec != null ? (int)Math.Round(rec.StockPercent) : 0;
            int safeCash = rec != null ? Math.Max(0, rec.SafeCash) : 0;
            string leaseRemaining = status == ShopBusinessStatus.Leased && rec != null
                ? ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs)
                : string.Empty;

            sb.Append("{\"index\":");
            sb.Append(index.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"storeId\":");
            AppendJsonString(sb, spec.StoreId);
            sb.Append(",\"name\":");
            AppendJsonString(sb, storeName);
            sb.Append(",\"tierLabel\":");
            AppendJsonString(sb, ShopBusinessCatalog.TierShortLabel(spec.Tier));
            sb.Append(",\"statusBadge\":");
            AppendJsonString(sb, statusBadge);
            sb.Append(",\"statusTone\":");
            AppendJsonString(sb, statusTone);
            sb.Append(",\"managed\":");
            sb.Append(status != ShopBusinessStatus.Available ? "true" : "false");
            sb.Append(",\"hasEvent\":");
            sb.Append(hasEvent ? "true" : "false");
            sb.Append(",\"stockPercent\":");
            sb.Append(stockPct.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"safeCash\":");
            sb.Append(safeCash.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"safeCapacity\":");
            sb.Append(spec.SafeCapacity.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"cycleSpeed\":");
            AppendJsonString(sb, ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays));
            sb.Append(",\"grossRevenue\":");
            sb.Append(spec.GrossRevenuePerCycle.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"weeklyLeasePrice\":");
            sb.Append(spec.WeeklyLeasePrice.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"buyPrice\":");
            sb.Append(spec.BuyPrice.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"leaseRemaining\":");
            AppendJsonString(sb, leaseRemaining);
            sb.Append('}');
        }

        private static void AppendPropertyDetailJson(StringBuilder sb, PhoneState state, PropertyService propertyService)
        {
            InteriorSpec prop = InteriorCatalog.FindById(state.OpenPropertyId);
            if (prop == null)
            {
                sb.Append("{\"found\":false,\"name\":\"\",\"statusBadge\":\"\",\"statusTone\":\"muted\",\"stashText\":\"\",\"rentText\":\"\",\"buyText\":\"\",\"selectedActionIndex\":0,\"actions\":[]}");
                return;
            }

            PropertyAccessStatus status = propertyService != null
                ? propertyService.GetAccessStatus(prop.Id)
                : PropertyAccessStatus.Locked;
            PropertyRecord rec = propertyService?.GetRecord(prop.Id);

            string statusBadge = string.Empty;
            string statusTone = "muted";
            if (status == PropertyAccessStatus.Owned)
            {
                statusBadge = "MILIK PERMANEN";
                statusTone = "success";
            }
            else if (status == PropertyAccessStatus.Rented && rec != null)
            {
                statusBadge = "SEWA  |  " + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs);
                statusTone = "warning";
            }
            else if (status == PropertyAccessStatus.Viewing)
            {
                statusBadge = "MODE SURVEI";
                statusTone = "accent";
            }

            IReadOnlyList<PhoneActionKind> actions = state.GetAvailablePropertyDetailActions(prop, status);
            int selectedIdx = actions.Count == 0
                ? 0
                : Math.Max(0, Math.Min(state.PropertyDetailActionIndex, actions.Count - 1));

            sb.Append("{\"found\":true,\"name\":");
            AppendJsonString(sb, prop.Name);
            sb.Append(",\"statusBadge\":");
            AppendJsonString(sb, statusBadge);
            sb.Append(",\"statusTone\":");
            AppendJsonString(sb, statusTone);
            sb.Append(",\"stashText\":");
            AppendJsonString(sb, $"{prop.StashMaxSlots} slot  |  {prop.StashMaxWeightKg:0} kg");
            sb.Append(",\"rentText\":");
            AppendJsonString(sb, prop.CanRent ? $"{FormatCash(prop.RentPrice)} / {prop.RentDurationInGameDays} hari" : string.Empty);
            sb.Append(",\"buyText\":");
            AppendJsonString(sb, prop.CanBuy ? FormatCash(prop.BuyPrice) : string.Empty);
            sb.Append(",\"selectedActionIndex\":");
            sb.Append(selectedIdx.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"actions\":[");

            bool first = true;
            for (int i = 0; i < actions.Count; i++)
            {
                string label;
                string tone;
                switch (actions[i])
                {
                    case PhoneActionKind.PropertyViewOrWaypoint:
                        label = status == PropertyAccessStatus.Owned || status == PropertyAccessStatus.Rented
                            ? "Tandai GPS Lokasi"
                            : (status == PropertyAccessStatus.Viewing ? "GPS Survei (Aktif)" : "Cek Tempat (Survei)");
                        tone = "cyan";
                        break;
                    case PhoneActionKind.PropertyRentOrExtend:
                        label = status == PropertyAccessStatus.Rented
                            ? $"Perpanjang ({FormatCash(prop.RentPrice)})"
                            : $"Sewa ({FormatCash(prop.RentPrice)} / {prop.RentDurationInGameDays}h)";
                        tone = "warning";
                        break;
                    case PhoneActionKind.PropertyBuy:
                        label = $"Beli Permanen ({FormatCash(prop.BuyPrice)})";
                        tone = "success";
                        break;
                    default:
                        continue;
                }

                if (!first) sb.Append(',');
                first = false;
                sb.Append("{\"label\":");
                AppendJsonString(sb, label);
                sb.Append(",\"tone\":");
                AppendJsonString(sb, tone);
                sb.Append('}');
            }

            sb.Append("]}");
        }

        private static void AppendRetailPortalJson(StringBuilder sb, PhoneState state, ShopBusinessService businessService)
        {
            IReadOnlyList<ShopBusinessSpec> managed = state.GetManagedBusinesses(businessService);
            int start = Math.Max(0, Math.Min(state.RetailPortalScrollOffset, Math.Max(0, managed.Count - 1)));
            int end = Math.Min(managed.Count, start + PhoneState.RetailPortalVisibleRows);

            sb.Append("{\"selectedIndex\":");
            sb.Append(state.RetailPortalSelectedIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalCount\":");
            sb.Append(managed.Count.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"items\":[");

            for (int i = start; i < end; i++)
            {
                if (i > start) sb.Append(',');
                ShopBusinessSpec spec = managed[i];
                ShopBusinessStatus status = businessService != null
                    ? businessService.GetStatus(spec.StoreId)
                    : ShopBusinessStatus.Available;
                ShopBusinessRecord rec = businessService?.GetRecord(spec.StoreId);
                ShopLocation loc = FindShopLocation(spec.StoreId);

                string storeName = loc != null ? loc.Name : spec.StoreId;
                string badge = status == ShopBusinessStatus.Owned ? "MILIK" : "SEWA";
                string badgeTone = status == ShopBusinessStatus.Owned ? "success" : "cyan";
                string subLine = rec != null
                    ? $"Stok {(int)Math.Round(rec.StockPercent)}%  |  Brankas {FormatCash(rec.SafeCash)}"
                    : $"{ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays)}  |  Omzet {FormatCash(spec.GrossRevenuePerCycle)}";
                string bottomLine = status == ShopBusinessStatus.Leased && rec != null
                    ? $"Sisa sewa {ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs)}"
                    : $"Omzet total {FormatCash(rec != null ? (int)Math.Min(int.MaxValue, rec.LifetimeRevenue) : 0)}";

                AppendListCardItemJson(sb, i, storeName, badge, badgeTone, subLine, bottomLine, status == ShopBusinessStatus.Owned ? "success" : "muted");
            }

            sb.Append("]}");
        }


        private static void AppendListCardItemJson(
            StringBuilder sb,
            int index,
            string title,
            string badge,
            string badgeTone,
            string subLine,
            string bottomLine,
            string bottomTone)
        {
            sb.Append("{\"index\":");
            sb.Append(index.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"title\":");
            AppendJsonString(sb, title ?? string.Empty);
            sb.Append(",\"badge\":");
            AppendJsonString(sb, badge ?? string.Empty);
            sb.Append(",\"badgeTone\":");
            AppendJsonString(sb, badgeTone);
            sb.Append(",\"subLine\":");
            AppendJsonString(sb, subLine ?? string.Empty);
            sb.Append(",\"bottomLine\":");
            AppendJsonString(sb, bottomLine ?? string.Empty);
            sb.Append(",\"bottomTone\":");
            AppendJsonString(sb, bottomTone);
            sb.Append('}');
        }

        private static void AppendDynastyCardItemJson(
            StringBuilder sb,
            int index,
            string title,
            string badge,
            string badgeTone,
            string subLine,
            string bottomLine,
            string bottomTone,
            int price,
            string priceLabel,
            string pillText,
            bool canRent,
            bool canBuy,
            bool owned,
            bool rented,
            bool hasEvent,
            int stashSlots,
            string code)
        {
            sb.Append("{\"index\":");
            sb.Append(index.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"title\":");
            AppendJsonString(sb, title ?? string.Empty);
            sb.Append(",\"badge\":");
            AppendJsonString(sb, badge ?? string.Empty);
            sb.Append(",\"badgeTone\":");
            AppendJsonString(sb, badgeTone);
            sb.Append(",\"subLine\":");
            AppendJsonString(sb, subLine ?? string.Empty);
            sb.Append(",\"bottomLine\":");
            AppendJsonString(sb, bottomLine ?? string.Empty);
            sb.Append(",\"bottomTone\":");
            AppendJsonString(sb, bottomTone);
            sb.Append(",\"price\":");
            sb.Append(price.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"priceLabel\":");
            AppendJsonString(sb, priceLabel ?? string.Empty);
            sb.Append(",\"pillText\":");
            AppendJsonString(sb, pillText ?? string.Empty);
            sb.Append(",\"canRent\":");
            sb.Append(canRent ? "true" : "false");
            sb.Append(",\"canBuy\":");
            sb.Append(canBuy ? "true" : "false");
            sb.Append(",\"owned\":");
            sb.Append(owned ? "true" : "false");
            sb.Append(",\"rented\":");
            sb.Append(rented ? "true" : "false");
            sb.Append(",\"hasEvent\":");
            sb.Append(hasEvent ? "true" : "false");
            sb.Append(",\"stashSlots\":");
            sb.Append(stashSlots.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"code\":");
            AppendJsonString(sb, code ?? string.Empty);
            sb.Append('}');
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

        private static string BuildPropertyPriceSummary(InteriorSpec prop)
        {
            if (prop.CanRent && prop.CanBuy)
            {
                return $"Sewa {FormatCash(prop.RentPrice)}/{prop.RentDurationInGameDays}h  |  Beli {FormatCash(prop.BuyPrice)}";
            }
            if (prop.CanRent)
            {
                return $"Sewa {FormatCash(prop.RentPrice)} / {prop.RentDurationInGameDays} hari";
            }
            if (prop.CanBuy)
            {
                return $"Beli {FormatCash(prop.BuyPrice)}";
            }
            return "-";
        }

    }
}
