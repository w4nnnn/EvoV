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
        private void DrawOverviewView(
            ShopBusinessService service,
            ShopBusinessSpec spec,
            ShopBusinessStatus status,
            ShopBusinessRecord rec,
            ActiveShopOperationalEvent storeEvent,
            ActiveRestockMission activeMission,
            int bankBalance,
            int inGameHour,
            string catalogPath,
            bool inputReady,
            long nowMs,
            out ShopBusinessUiAction chosenAction,
            out bool closed)
        {
            chosenAction = ShopBusinessUiAction.None;
            closed = false;

            bool isManaged = status != ShopBusinessStatus.Available && rec != null;
            bool isOwned = status == ShopBusinessStatus.Owned;
            bool isLeased = status == ShopBusinessStatus.Leased;

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float totalW = 1040f;
            const float gap = 16f;
            const float headerH = 74f;
            const float bodyH = 520f;
            float totalH = headerH + gap + bodyH;

            float originX = (screenW - totalW) * 0.5f;
            float originY = (1080f - totalH) * 0.5f;

            float leftW = 582f;
            float rightW = totalW - leftW - gap;
            float rightX = originX + leftW + gap;
            float bodyY = originY + headerH + gap;

            UiKit.Backdrop(_canvas, screenW);

            // 1. Unified Floating Glass Header (consistent with Staff & Restock views)
            InventoryPalette.DrawGlassPanel(_canvas, originX, originY, totalW, headerH);

            string storeTitle = _canvas.FitTextWithEllipsis(_store.Name.ToUpperInvariant(), 420f, 0.38f, Font.ChaletComprimeCologne);
            _canvas.DrawText(storeTitle, originX + 22f, originY + 11f, 0.38f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            float titleW = _canvas.MeasureTextWidth(storeTitle, 0.38f, Font.ChaletComprimeCologne);

            Color statusBg = isOwned ? MatchaSoftBg : (isLeased ? AquaSoftBg : UiColors.AccentSoft);
            Color statusFg = isOwned ? UiColors.Success : (isLeased ? UiColors.CatConsumable : UiColors.Accent);
            DrawStaffPill(
                originX + 22f + titleW + 12f,
                originY + 14f,
                ShopBusinessCatalog.StatusLabel(status),
                statusBg,
                statusFg,
                statusFg,
                0.16f,
                22f);

            string subLine = _isRemotePortal
                ? $"EVOBIZ.LS  •  {_store.Area}  •  Portal Jarak Jauh"
                : $"{_store.Area}  •  {ShopBusinessCatalog.TierLabel(spec.Tier)}";
            _canvas.DrawText(
                _canvas.FitTextWithEllipsis(subLine, 560f, 0.19f, Font.ChaletLondon),
                originX + 22f,
                originY + 46f,
                0.19f,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);

            const float closeW = 104f;
            const float closeH = 34f;
            float closeX = originX + totalW - 20f - closeW;
            float closeY = originY + (headerH - closeH) * 0.5f;
            if (DrawCleanButton(closeX, closeY, closeW, closeH, "ESC  Tutup", SubtleSurfaceBg, UiColors.Text, inputReady, textScale: 0.20f))
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                Close();
                closed = true;
                return;
            }

            float bankRightX = closeX - 22f;
            _canvas.DrawRect(bankRightX + 11f, originY + 16f, 1f, headerH - 32f, UiColors.Divider);
            _canvas.DrawText("MAZE BANK", bankRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(
                InventoryPalette.Cash(bankBalance),
                bankRightX,
                originY + 29f,
                0.33f,
                UiColors.Success,
                Alignment.Right,
                Font.ChaletComprimeCologne);

            // 2. Left Floating Glass Panel: Live Store Condition & Performance
            InventoryPalette.DrawGlassPanel(_canvas, originX, bodyY, leftW, bodyH);
            DrawLeftOverviewPanel(originX, bodyY, leftW, bodyH, spec, status, rec, storeEvent, service.GetLastSaleAmount(_store.Id), inGameHour);

            // 3. Right Floating Glass Panel: Actions, Contracts & Cost Snapshot
            InventoryPalette.DrawGlassPanel(_canvas, rightX, bodyY, rightW, bodyH);
            chosenAction = DrawRightActionPanel(rightX, bodyY, rightW, bodyH, service, spec, status, rec, storeEvent, activeMission, bankBalance, inputReady, nowMs);

            // 4. Virtual Mouse Cursor Overlay
            _canvas.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(catalogPath));
        }

        // =========================================================================
        // SHOPUI-STYLE RESTOK CATALOG & CART MODE
        // =========================================================================


        private void DrawLeftOverviewPanel(
            float x,
            float y,
            float w,
            float h,
            ShopBusinessSpec spec,
            ShopBusinessStatus status,
            ShopBusinessRecord rec,
            ActiveShopOperationalEvent storeEvent,
            int lastSaleAmount,
            int inGameHour)
        {
            const float pad = 20f;
            float ix = x + pad;
            float iw = w - pad * 2f;
            float curY = y + 18f;

            bool isManaged = status != ShopBusinessStatus.Available && rec != null;
            bool isOwned = status == ShopBusinessStatus.Owned;
            bool isLeased = status == ShopBusinessStatus.Leased;

            if (isManaged)
            {
                _canvas.DrawText("KONDISI OPERASIONAL", ix, curY + 2f, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                if (storeEvent != null)
                {
                    string evText = $"{storeEvent.ShortLabel} ({ShopBusinessEventRules.FormatCountdown(storeEvent.RemainingMs)})";
                    Color evBg = UiColors.AccentSoft;
                    Color evFg = storeEvent.Kind == ShopOperationalEventKind.ThiefDisturbance ? UiColors.Accent : UiColors.Warning;
                    float evW = Math.Max(70f, _canvas.MeasureTextWidth(evText, 0.16f, Font.ChaletLondon) + 14f);
                    DrawStaffPill(ix + iw - evW, curY, evText, evBg, evFg, evFg, 0.16f, 20f);
                }
                else
                {
                    ShopTrafficBand band = ShopBusinessTraffic.GetBandForHour(inGameHour);
                    Color bandBg = band == ShopTrafficBand.Peak
                        ? MatchaSoftBg
                        : (band == ShopTrafficBand.Quiet ? UiColors.EmptySlot : AquaSoftBg);
                    Color bandFg = band == ShopTrafficBand.Peak
                        ? UiColors.Success
                        : (band == ShopTrafficBand.Quiet ? UiColors.TextMuted : UiColors.CatConsumable);
                    string bandTxt = ShopBusinessTraffic.BandLabel(band);
                    float bw = Math.Max(66f, _canvas.MeasureTextWidth(bandTxt, 0.16f, Font.ChaletLondon) + 14f);
                    DrawStaffPill(ix + iw - bw, curY, bandTxt, bandBg, bandFg, bandFg, 0.16f, 20f);
                }

                curY += 28f;

                // Row 1: Two side-by-side Live Gauge Cards (Stok Etalase + Isi Brankas)
                const float gaugeGap = 12f;
                float gaugeW = (iw - gaugeGap) * 0.5f;
                const float gaugeH = 96f;

                // Card A: Stok Etalase
                int stockRounded = (int)Math.Round(rec.StockPercent);
                Color stockCol = rec.StockPercent <= 0.5f
                    ? UiColors.Accent
                    : (rec.StockPercent <= ShopBusinessService.LowStockThresholdPercent ? UiColors.Warning : UiColors.Success);
                string stockSub = rec.StockPercent <= 0.5f
                    ? "Etalase habis - perlu restok"
                    : (rec.StockPercent <= ShopBusinessService.LowStockThresholdPercent ? "Stok mulai menipis" : "Stok etalase aman");
                DrawLiveGaugeCard(
                    ix, curY, gaugeW, gaugeH,
                    "STOK ETALASE",
                    $"{stockRounded}%",
                    null,
                    rec.StockPercent / 100f,
                    stockCol,
                    stockSub);

                // Card B: Isi Brankas (with live fill bar, eliminating duplicate Kapasitas Brankas tile)
                float safeFill = spec.SafeCapacity > 0 ? (float)rec.SafeCash / spec.SafeCapacity : 0f;
                Color safeCol = rec.SafeCash >= spec.SafeCapacity ? UiColors.Warning : UiColors.Success;
                string safeSub = rec.SafeCash >= spec.SafeCapacity
                    ? "Brankas penuh - segera tarik"
                    : (lastSaleAmount > 0
                        ? $"Transaksi terakhir +{InventoryPalette.Cash(lastSaleAmount)}"
                        : (_isRemotePortal ? "Tarik kas langsung di toko" : "Siap disetor ke Maze Bank"));
                DrawLiveGaugeCard(
                    ix + gaugeW + gaugeGap, curY, gaugeW, gaugeH,
                    "ISI BRANKAS",
                    InventoryPalette.Cash(rec.SafeCash),
                    $"/ {InventoryPalette.Cash(spec.SafeCapacity)}",
                    safeFill,
                    safeCol,
                    safeSub);

                curY += gaugeH + 12f;

                // Row 2: Active Cashier Profile Card (consistent with Staff Management view)
                const float cashierH = 92f;
                DrawOverviewCashierCard(ix, curY, iw, cashierH, rec, inGameHour);
                curY += cashierH + 16f;

                _canvas.DrawRect(ix, curY, iw, 1f, UiColors.Divider);
                curY += 14f;

                _canvas.DrawText("PERFORMA & EKONOMI TOKO", ix, curY, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                curY += 24f;

                // Row 3 & 4: Clean 2x2 performance metrics (no duplicate Safe Capacity, no generic filler)
                const float tileGap = 12f;
                float tileW = (iw - tileGap) * 0.5f;
                const float tileH = 74f;

                int effectiveCycleRev = spec.GetEffectiveRevenuePerCycle(isOwned);
                string revSub = isLeased
                    ? $"Bersih setelah potongan {spec.LeaseFranchiseCutPercent}%"
                    : "100% omzet masuk brankas";

                if (isLeased)
                {
                    DrawMetricTile(
                        ix, curY, tileW, tileH,
                        "SISA MASA SEWA",
                        ShopBusinessService.FormatRemainingLease(rec.RemainingLeaseMs),
                        "Bisa perpanjang atau upgrade",
                        UiColors.CatConsumable);
                }
                else
                {
                    DrawMetricTile(
                        ix, curY, tileW, tileH,
                        "STATUS KEPEMILIKAN",
                        "MILIK PENUH",
                        "Bebas sewa & potongan franchise",
                        UiColors.Success);
                }

                DrawMetricTile(
                    ix + tileW + tileGap, curY, tileW, tileH,
                    "OMZET / SIKLUS",
                    InventoryPalette.Cash(effectiveCycleRev),
                    revSub,
                    UiColors.Success);
                curY += tileH + 12f;

                DrawMetricTile(
                    ix, curY, tileW, tileH,
                    "KECEPATAN SIKLUS STOK",
                    ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays),
                    ShopBusinessCatalog.TierLabel(spec.Tier),
                    UiColors.CatConsumable);

                DrawMetricTile(
                    ix + tileW + tileGap, curY, tileW, tileH,
                    "TOTAL OMZET MASUK",
                    InventoryPalette.Cash((int)Math.Min(int.MaxValue, rec.LifetimeRevenue)),
                    $"Restok penuh ~{InventoryPalette.Cash(spec.RestockFullCost)}",
                    UiColors.Text);
            }
            else
            {
                _canvas.DrawText("RINGKASAN INVESTASI", ix, curY, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                curY += 24f;

                const float introH = 152f;
                _canvas.DrawRect(ix, curY, iw, introH, SubtleSurfaceBg);
                _canvas.DrawOutline(ix, curY, iw, introH, 1f, UiColors.Divider);
                _canvas.DrawText("SEWA KELOLA (7 HARI IN-GAME)", ix + 16f, curY + 14f, 0.21f, UiColors.CatConsumable, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(
                    "Mulai langsung dengan stok awal 100% dan potongan franchise 15%.",
                    ix + 16f, curY + 36f, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(
                    "Bisa upgrade ke Milik Penuh kapan saja dengan diskon 50% biaya sewa.",
                    ix + 16f, curY + 56f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

                _canvas.DrawRect(ix + 16f, curY + 82f, iw - 32f, 1f, UiColors.Divider);

                _canvas.DrawText("MILIK PENUH (PERMANEN)", ix + 16f, curY + 94f, 0.21f, UiColors.Success, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(
                    "Tanpa biaya sewa mingguan dan 100% omzet penjualan masuk ke brankas.",
                    ix + 16f, curY + 116f, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

                curY += introH + 18f;
                _canvas.DrawRect(ix, curY, iw, 1f, UiColors.Divider);
                curY += 14f;

                _canvas.DrawText("SPESIFIKASI EKONOMI LOKASI", ix, curY, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                curY += 24f;

                const float tileGap = 12f;
                float tileW = (iw - tileGap) * 0.5f;
                const float tileH = 74f;

                DrawMetricTile(
                    ix, curY, tileW, tileH,
                    "KECEPATAN SIKLUS STOK",
                    ShopBusinessService.FormatCycleSpeed(spec.StockCycleInGameDays),
                    ShopBusinessCatalog.TierLabel(spec.Tier),
                    UiColors.CatConsumable);
                DrawMetricTile(
                    ix + tileW + tileGap, curY, tileW, tileH,
                    "OMZET / SIKLUS",
                    InventoryPalette.Cash(spec.GetEffectiveRevenuePerCycle(true)),
                    $"Sewa -{spec.LeaseFranchiseCutPercent}%  •  Milik 100%",
                    UiColors.Success);
                curY += tileH + 12f;

                DrawMetricTile(
                    ix, curY, tileW, tileH,
                    "ESTIMASI RESTOK PENUH",
                    InventoryPalette.Cash(spec.RestockFullCost),
                    "Bisa restok per barang / semua",
                    UiColors.Text);
                DrawMetricTile(
                    ix + tileW + tileGap, curY, tileW, tileH,
                    "KAPASITAS BRANKAS",
                    InventoryPalette.Cash(spec.SafeCapacity),
                    "Tarik rutin ke Maze Bank",
                    UiColors.TextSecondary);
            }
        }

        private void DrawLiveGaugeCard(
            float x,
            float y,
            float w,
            float h,
            string label,
            string mainValue,
            string secondaryValue,
            float fillFraction,
            Color accentCol,
            string subText)
        {
            _canvas.DrawRect(x, y, w, h, SubtleSurfaceBg);
            _canvas.DrawOutline(x, y, w, h, 1f, UiColors.Divider);

            float ix = x + 14f;
            float iw = w - 28f;

            _canvas.DrawText(label, ix, y + 10f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(mainValue, ix, y + 27f, 0.34f, accentCol, Alignment.Left, Font.ChaletComprimeCologne);
            if (!string.IsNullOrEmpty(secondaryValue))
            {
                _canvas.DrawText(secondaryValue, ix + iw, y + 36f, 0.19f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            }

            float barY = y + 60f;
            const float barH = 7f;
            _canvas.DrawRect(ix, barY, iw, barH, UiColors.EmptySlot);
            float fillW = iw * EvoVMath.ClampFloat(fillFraction, 0f, 1f);
            if (fillW > 0.5f)
            {
                _canvas.DrawRect(ix, barY, fillW, barH, accentCol);
            }

            if (!string.IsNullOrEmpty(subText))
            {
                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(subText, iw, 0.17f, Font.ChaletLondon),
                    ix, y + 73f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }
        }

        private void DrawOverviewCashierCard(float x, float y, float w, float h, ShopBusinessRecord rec, int inGameHour)
        {
            ShopStaffShift curShift = ShopStaffCatalog.GetShiftForHour(inGameHour);
            ShopStaffShift otherShift = curShift == ShopStaffShift.Night ? ShopStaffShift.Day : ShopStaffShift.Night;
            ShopStaffMember shiftStaff = curShift == ShopStaffShift.Night ? rec.NightStaff : rec.DayStaff;
            ShopStaffMember otherStaff = otherShift == ShopStaffShift.Night ? rec.NightStaff : rec.DayStaff;

            Color cardBorder = shiftStaff == null
                ? UiColors.Accent
                : (shiftStaff.IsOnTraumaLeave ? UiColors.Warning : UiColors.Divider);
            _canvas.DrawRect(x, y, w, h, SubtleSurfaceBg);
            _canvas.DrawOutline(x, y, w, h, 1f, cardBorder);

            float ix = x + 14f;
            float iw = w - 28f;

            string curLabel = $"KASIR SHIFT {ShopStaffCatalog.ShortShiftLabel(curShift)}";
            _canvas.DrawText(curLabel, ix, y + 9f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            // Right pill showing the opposite shift coverage
            string otherTxt = $"{ShopStaffCatalog.ShortShiftLabel(otherShift)}: {(otherStaff != null ? "TERISI" : "KOSONG")}";
            Color otherBg = otherStaff != null ? UiColors.EmptySlot : UiColors.AccentSoft;
            Color otherFg = otherStaff != null ? UiColors.TextSecondary : UiColors.Accent;
            float otherW = Math.Max(78f, _canvas.MeasureTextWidth(otherTxt, 0.15f, Font.ChaletLondon) + 12f);
            DrawStaffPill(ix + iw - otherW, y + 7f, otherTxt, otherBg, otherFg, otherFg, 0.15f, 18f);

            if (shiftStaff == null)
            {
                _canvas.DrawText("KONTER KOSONG - TOKO TUTUP", ix, y + 34f, 0.28f, UiColors.Accent, Alignment.Left, Font.ChaletComprimeCologne);
                _canvas.DrawText(
                    "Penjualan pasif berhenti. Buka menu Karyawan untuk merekrut kasir shift ini.",
                    ix, y + 63f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                return;
            }

            ResolveStaffTierColors(shiftStaff.Tier, out Color tierBg, out Color tierFg);
            const float avSize = 42f;
            float avY = y + 35f;
            DrawStaffInitialsBadge(ix, avY, avSize, GetStaffInitials(shiftStaff.Name), tierBg, tierFg);

            float infoX = ix + avSize + 12f;
            float infoW = iw - avSize - 12f;
            string fittedName = _canvas.FitTextWithEllipsis(shiftStaff.Name, 210f, 0.28f, Font.ChaletComprimeCologne);
            _canvas.DrawText(fittedName, infoX, avY - 2f, 0.28f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            float nameW = _canvas.MeasureTextWidth(fittedName, 0.28f, Font.ChaletComprimeCologne);

            float px = infoX + nameW + 8f;
            float tw = DrawStaffPill(px, avY + 1f, ShortTierBadge(shiftStaff.Tier), tierBg, tierFg, tierFg, 0.14f, 18f);

            if (shiftStaff.IsOnTraumaLeave)
            {
                string trTxt = $"CUTI TRAUMA ({ShopBusinessService.FormatRemainingLease(shiftStaff.TraumaLeaveRemainingMs)})";
                DrawStaffPill(px + tw + 6f, avY + 1f, trTxt, UiColors.AccentSoft, UiColors.Warning, UiColors.Warning, 0.14f, 18f);
                _canvas.DrawText(
                    "Penjualan pasif berhenti sementara hingga kasir pulih.",
                    infoX, avY + 25f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }
            else
            {
                ResolveStaffTraitColors(shiftStaff.Trait, out Color traitBg, out Color traitFg);
                DrawStaffPill(px + tw + 6f, avY + 1f, ShopStaffCatalog.TraitLabel(shiftStaff.Trait).ToUpperInvariant(), traitBg, traitFg, traitFg, 0.14f, 18f);

                int effPct = (int)Math.Round(ShopStaffCatalog.GetSalesEfficiencyMultiplier(shiftStaff, curShift) * 100.0);
                int secPct = (int)Math.Round(ShopStaffCatalog.GetThiefLossReductionFraction(shiftStaff) * 100.0);
                string stats = $"Layanan {effPct}%  •  Proteksi -{secPct}% rugi  •  Gaji {InventoryPalette.Cash(shiftStaff.DailyWage)}/hr";
                _canvas.DrawText(_canvas.FitTextWithEllipsis(stats, infoW, 0.18f, Font.ChaletLondon), infoX, avY + 25f, 0.18f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            }
        }

        private ShopBusinessUiAction DrawRightActionPanel(
            float x,
            float y,
            float w,
            float h,
            ShopBusinessService service,
            ShopBusinessSpec spec,
            ShopBusinessStatus status,
            ShopBusinessRecord rec,
            ActiveShopOperationalEvent storeEvent,
            ActiveRestockMission activeMission,
            int bankBalance,
            bool inputReady,
            long nowMs)
        {
            const float pad = 20f;
            float ix = x + pad;
            float iw = w - pad * 2f;
            float curY = y + 18f;

            ShopBusinessUiAction chosen = ShopBusinessUiAction.None;
            bool isManaged = status != ShopBusinessStatus.Available && rec != null;
            bool isLeased = status == ShopBusinessStatus.Leased;
            bool isEmergency = storeEvent != null && storeEvent.Kind == ShopOperationalEventKind.EmergencySupply;

            _canvas.DrawText("AKSI OPERASIONAL", ix, curY + 2f, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            curY += 28f;

            if (isManaged)
            {
                int staffCount = (rec.DayStaff != null ? 1 : 0)
                    + (rec.NightStaff != null ? 1 : 0)
                    + (rec.LogisticsStaff != null ? 1 : 0);
                string staffSub = staffCount == 0
                    ? "Belum ada karyawan"
                    : $"{staffCount}/3 posisi terisi";

                if (_isRemotePortal)
                {
                    const float splitGap = 10f;
                    float halfW = (iw - splitGap) * 0.5f;
                    string remoteCatalogLabel = isEmergency ? "RESTOK DARURAT!" : "KATALOG RESTOK";
                    if (DrawRichActionButton(
                        ix, curY, halfW, 58f,
                        remoteCatalogLabel,
                        "Kurir, logistik / antar sendiri",
                        AquaSoftBg,
                        UiColors.CatConsumable,
                        UiColors.CatConsumable,
                        inputReady))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _inRestockCatalog = true;
                        _selectedOfferIndex = 0;
                        _targetScrollRow = 0f;
                        _currentScrollRow = 0f;
                        _lastScrollFrameMs = 0;
                        RebuildFilteredOffers();
                        return ShopBusinessUiAction.None;
                    }

                    Color staffBg = staffCount == 0 ? UiColors.AccentSoft : SubtleSurfaceBg;
                    Color staffFg = staffCount == 0 ? UiColors.Accent : UiColors.Text;
                    Color staffBorder = staffCount == 0 ? UiColors.Accent : UiColors.GlassBorder;
                    if (DrawRichActionButton(
                        ix + halfW + splitGap, curY, halfW, 58f,
                        "KARYAWAN",
                        staffSub,
                        staffBg,
                        staffFg,
                        staffBorder,
                        inputReady))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _selectedStaffShift = PickDefaultStaffShift(rec);
                        _inStaffView = true;
                        return ShopBusinessUiAction.None;
                    }
                    curY += 66f;

                    if (DrawCleanButton(
                        ix, curY, iw, 34f, "LAPORAN KEUANGAN",
                        SubtleSurfaceBg, UiColors.Text, inputReady,
                        hoverBorder: UiColors.Outline, textScale: 0.19f))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _inFinancialView = true;
                        return ShopBusinessUiAction.None;
                    }
                    curY += 42f;

                    bool remoteMissionHere = activeMission != null
                        && string.Equals(activeMission.StoreId, spec.StoreId, StringComparison.OrdinalIgnoreCase);
                    if (remoteMissionHere)
                    {
                        if (DrawCleanButton(
                            ix, curY, iw, 38f, "BATALKAN MISI ANTAR STOK",
                            UiColors.AccentSoft, UiColors.Accent, inputReady,
                            hoverBorder: UiColors.Accent, textScale: 0.20f))
                        {
                            chosen = ShopBusinessUiAction.CancelSelfRestock;
                        }
                        curY += 46f;
                    }

                    // Compact remote notice bar
                    const float noteH = 42f;
                    _canvas.DrawRect(ix, curY, iw, noteH, SubtleSurfaceBg);
                    _canvas.DrawOutline(ix, curY, iw, noteH, 1f, UiColors.Divider);
                    _canvas.DrawText("PORTAL JARAK JAUH", ix + 12f, curY + 6f, 0.16f, UiColors.CatConsumable, Alignment.Left, Font.ChaletLondon);
                    _canvas.DrawText(
                        _canvas.FitTextWithEllipsis("Tarik brankas & buka gudang hanya tersedia di toko.", iw - 22f, 0.17f, Font.ChaletLondon),
                        ix + 12f, curY + 21f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                    curY += noteH + 14f;
                }
                else
                {
                    bool canCollect = rec.SafeCash > 0;
                    string collectLabel = canCollect
                        ? $"TARIK BRANKAS  (+{InventoryPalette.Cash(rec.SafeCash)})"
                        : "BRANKAS MASIH KOSONG";
                    if (DrawPayButton(collectLabel, ix, curY, iw, 42f, canCollect && inputReady, UiColors.Success))
                    {
                        chosen = ShopBusinessUiAction.CollectSafe;
                    }
                    curY += 50f;

                    const float splitGap = 10f;
                    float halfW = (iw - splitGap) * 0.5f;
                    string catalogLabel = isEmergency ? "RESTOK DARURAT!" : "KATALOG RESTOK";
                    if (DrawRichActionButton(
                        ix, curY, halfW, 54f,
                        catalogLabel,
                        "Kurir / antar sendiri",
                        AquaSoftBg,
                        UiColors.CatConsumable,
                        UiColors.CatConsumable,
                        inputReady))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _inRestockCatalog = true;
                        _selectedOfferIndex = 0;
                        _targetScrollRow = 0f;
                        _currentScrollRow = 0f;
                        _lastScrollFrameMs = 0;
                        RebuildFilteredOffers();
                        return ShopBusinessUiAction.None;
                    }

                    if (DrawRichActionButton(
                        ix + halfW + splitGap, curY, halfW, 54f,
                        "BUKA GUDANG",
                        "Kelola stok fisik",
                        SubtleSurfaceBg,
                        UiColors.Text,
                        UiColors.GlassBorder,
                        inputReady))
                    {
                        chosen = ShopBusinessUiAction.OpenWarehouseStash;
                    }
                    curY += 62f;

                    Color staffBg = staffCount == 0 ? UiColors.AccentSoft : SubtleSurfaceBg;
                    Color staffFg = staffCount == 0 ? UiColors.Accent : UiColors.Text;
                    Color staffBorder = staffCount == 0 ? UiColors.Accent : UiColors.GlassBorder;
                    if (DrawRichActionButton(
                        ix, curY, halfW, 50f,
                        staffCount == 0 ? "KARYAWAN (0/3)" : $"KARYAWAN ({staffCount}/3)",
                        "Kasir & logistik gudang",
                        staffBg,
                        staffFg,
                        staffBorder,
                        inputReady))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _selectedStaffShift = PickDefaultStaffShift(rec);
                        _inStaffView = true;
                        return ShopBusinessUiAction.None;
                    }

                    if (DrawRichActionButton(
                        ix + halfW + splitGap, curY, halfW, 50f,
                        "LAPORAN KEUANGAN",
                        "Omzet, biaya & laba",
                        SubtleSurfaceBg,
                        UiColors.Text,
                        UiColors.GlassBorder,
                        inputReady))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _inFinancialView = true;
                        return ShopBusinessUiAction.None;
                    }
                    curY += 58f;

                    bool missionHere = activeMission != null
                        && string.Equals(activeMission.StoreId, spec.StoreId, StringComparison.OrdinalIgnoreCase);
                    if (missionHere)
                    {
                        if (DrawCleanButton(
                            ix, curY, iw, 36f, "BATALKAN MISI ANTAR STOK",
                            UiColors.AccentSoft, UiColors.Accent, inputReady,
                            hoverBorder: UiColors.Accent, textScale: 0.19f))
                        {
                            chosen = ShopBusinessUiAction.CancelSelfRestock;
                        }
                        curY += 44f;
                    }

                    curY += 4f;
                }

                if (isLeased)
                {
                    _canvas.DrawRect(ix, curY, iw, 1f, UiColors.Divider);
                    curY += 12f;
                    _canvas.DrawText("KONTRAK SEWA & UPGRADE", ix, curY + 2f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                    string frTag = $"FRANCHISE -{spec.LeaseFranchiseCutPercent}%";
                    float frW = Math.Max(78f, _canvas.MeasureTextWidth(frTag, 0.14f, Font.ChaletLondon) + 12f);
                    DrawStaffPill(ix + iw - frW, curY, frTag, UiColors.AccentSoft, UiColors.Warning, UiColors.Warning, 0.14f, 18f);
                    curY += 24f;

                    bool canRenew = rec.RemainingLeaseMs < ShopBusinessService.MaxLeaseStackMs && bankBalance >= spec.WeeklyLeasePrice;
                    bool canUpgrade = bankBalance >= spec.UpgradeFromLeasePrice;

                    string renewLabel = $"PERPANJANG SEWA +7H  ({InventoryPalette.Cash(spec.WeeklyLeasePrice)})";
                    if (DrawCleanButton(
                        ix, curY, iw, 40f, renewLabel,
                        canRenew ? SubtleSurfaceBg : UiColors.DisabledBg,
                        canRenew ? UiColors.Text : UiColors.DisabledFg,
                        canRenew && inputReady,
                        hoverBorder: UiColors.Outline,
                        textScale: 0.20f))
                    {
                        chosen = ShopBusinessUiAction.LeaseOrRenew;
                    }
                    curY += 48f;

                    string upgradeLabel = $"UPGRADE MILIK PENUH  ({InventoryPalette.Cash(spec.UpgradeFromLeasePrice)})";
                    if (DrawPayButton(upgradeLabel, ix, curY, iw, 42f, canUpgrade && inputReady, UiColors.Accent))
                    {
                        chosen = ShopBusinessUiAction.BuyOrUpgrade;
                    }
                    curY += 47f;

                    _canvas.DrawText(
                        $"Hemat {InventoryPalette.Cash(spec.WeeklyLeasePrice / 2)} (diskon 50% sewa) • Bebas potongan franchise",
                        ix, curY, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                    curY += 22f;
                }

                // Anchored bottom Cost & Cashflow Snapshot Card (balances left & right panels cleanly)
                bool hasNotice = !string.IsNullOrEmpty(_noticeText) && nowMs <= _noticeUntilMs;
                float bottomLimit = hasNotice ? (y + h - 52f) : (y + h - pad);
                float availH = bottomLimit - curY;
                if (availH >= 86f)
                {
                    float cardH = Math.Min(110f, availH);
                    float cardY = bottomLimit - cardH;
                    _canvas.DrawRect(ix, cardY, iw, cardH, SubtleSurfaceBg);
                    _canvas.DrawOutline(ix, cardY, iw, cardH, 1f, UiColors.Divider);

                    ShopBusinessFinancialSnapshot fin = service.GetFinancialSnapshot(_store.Id);
                    _canvas.DrawText("RINGKASAN OMZET & LABA", ix + 14f, cardY + 10f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

                    float rowY = cardY + 34f;
                    string revText = fin.EstDailyEffectiveRevenue > 0
                        ? $"{InventoryPalette.Cash(fin.EstDailyEffectiveRevenue)}/hr"
                        : "$0/hr";
                    Color netCol = ResolveProfitColor(fin.EstDailyNetProfit, fin.NetMarginPercent);
                    Color actualCol = fin.LifetimeOperatingProfit > 0
                        ? UiColors.Success
                        : (fin.LifetimeOperatingProfit < 0 ? UiColors.Accent : UiColors.TextSecondary);

                    DrawKeyValueRow(ix + 14f, rowY, iw - 28f, "Est. Omzet / Hari", revText, fin.EstDailyEffectiveRevenue > 0 ? UiColors.Text : UiColors.TextMuted);
                    DrawKeyValueRow(ix + 14f, rowY + 24f, iw - 28f, "Est. Laba Bersih / Hari", $"{FormatSignedCash(fin.EstDailyNetProfit)}/hr", netCol);
                    DrawKeyValueRow(ix + 14f, rowY + 48f, iw - 28f, "Laba Ops Tercatat", FormatSignedCash(fin.LifetimeOperatingProfit), actualCol);
                }
            }
            else
            {
                bool canLease = bankBalance >= spec.WeeklyLeasePrice;
                bool canBuy = bankBalance >= spec.BuyPrice;

                if (DrawCleanButton(
                    ix, curY, iw, 54f,
                    $"SEWA KELOLA 7 HARI  ({InventoryPalette.Cash(spec.WeeklyLeasePrice)})",
                    canLease ? AquaSoftBg : UiColors.DisabledBg,
                    canLease ? UiColors.CatConsumable : UiColors.DisabledFg,
                    canLease && inputReady,
                    hoverBorder: UiColors.CatConsumable,
                    textScale: 0.22f))
                {
                    chosen = ShopBusinessUiAction.LeaseOrRenew;
                }
                curY += 64f;

                if (DrawPayButton($"BELI PERMANEN  ({InventoryPalette.Cash(spec.BuyPrice)})", ix, curY, iw, 54f, canBuy && inputReady, UiColors.Success))
                {
                    chosen = ShopBusinessUiAction.BuyOrUpgrade;
                }
                curY += 72f;

                _canvas.DrawRect(ix, curY, iw, 96f, SubtleSurfaceBg);
                _canvas.DrawOutline(ix, curY, iw, 96f, 1f, UiColors.Divider);
                _canvas.DrawText("PEMBAYARAN RESMI MAZE BANK", ix + 14f, curY + 14f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(
                    "Transaksi dipotong otomatis dari saldo bank.",
                    ix + 14f, curY + 38f, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(
                    "Setor tunai lewat ATM atau bank jika saldo kurang.",
                    ix + 14f, curY + 60f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }

            if (!string.IsNullOrEmpty(_noticeText) && nowMs <= _noticeUntilMs)
            {
                float footerY = y + h - 42f;
                _canvas.DrawRect(ix, footerY - 8f, iw, 1f, UiColors.Divider);
                Color noticeCol = _noticePositive ? UiColors.Success : UiColors.Accent;
                string clipped = _canvas.FitTextWithEllipsis(_noticeText, iw, 0.19f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(clipped, ix, footerY, 28f, 0.19f, noticeCol, Alignment.Left, Font.ChaletLondon);
            }

            return chosen;
        }

        private bool DrawRichActionButton(
            float x,
            float y,
            float w,
            float h,
            string title,
            string subtitle,
            Color bg,
            Color titleFg,
            Color borderCol,
            bool enabled)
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
            _canvas.DrawOutline(x, y, w, h, hovered ? 1.4f : 1f, hovered ? titleFg : borderCol);

            float midY = y + h * 0.5f;
            _canvas.DrawText(
                _canvas.FitTextWithEllipsis(title, w - 16f, 0.20f, Font.ChaletLondon),
                x + w * 0.5f,
                midY - 15f,
                0.20f,
                titleFg,
                Alignment.Center,
                Font.ChaletLondon);
            _canvas.DrawText(
                _canvas.FitTextWithEllipsis(subtitle, w - 16f, 0.16f, Font.ChaletLondon),
                x + w * 0.5f,
                midY + 3f,
                0.16f,
                UiColors.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);

            return enabled && hovered && _canvas.LeftJustPressed;
        }

        private void DrawKeyValueRow(float x, float y, float w, string label, string value, Color valueCol)
        {
            _canvas.DrawText(label, x, y, 0.18f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(value, x + w, y, 0.19f, valueCol, Alignment.Right, Font.ChaletLondon);
        }

        // =========================================================================
        // STAFF MANAGEMENT VIEW (SELECT-SHIFT + PROFILE CARDS + SUMMARY)
        // =========================================================================

    }
}
