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
        private void DrawStaffManagementView(
            ShopBusinessService service,
            ShopBusinessSpec spec,
            ShopBusinessRecord rec,
            int bankBalance,
            int inGameHour,
            string catalogPath,
            bool inputReady,
            long nowMs,
            out ShopBusinessUiAction chosenAction)
        {
            chosenAction = ShopBusinessUiAction.None;

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float totalW = 1040f;
            const float gap = 16f;
            const float headerH = 74f;
            const float bodyH = 540f;
            float totalH = headerH + gap + bodyH;

            float originX = (screenW - totalW) * 0.5f;
            float originY = (1080f - totalH) * 0.5f;

            // Header bar
            InventoryPalette.DrawGlassPanel(_canvas, originX, originY, totalW, headerH);

            float backX = originX + 18f;
            float backY = originY + (headerH - 34f) * 0.5f;
            if (DrawCleanButton(backX, backY, 108f, 34f, "ESC  Kembali", SubtleSurfaceBg, UiColors.Text, inputReady, textScale: 0.20f))
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                _inStaffView = false;
                return;
            }

            ShopStaffShift currentShift = ShopStaffCatalog.GetShiftForHour(inGameHour);
            string title = $"KARYAWAN - {_store.Name.ToUpperInvariant()}";
            _canvas.DrawText(_canvas.FitTextWithEllipsis(title, 390f, 0.36f, Font.ChaletComprimeCologne), backX + 124f, originY + 13f, 0.36f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            _canvas.DrawText(
                $"Shift aktif: {ShopStaffCatalog.ShiftLabel(currentShift)}  •  Gaji dipotong harian",
                backX + 124f,
                originY + 46f,
                0.18f,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);

            ShopBusinessFinancialSnapshot staffFin = service.GetFinancialSnapshot(_store.Id);
            int totalDailyWages = staffFin.DailyWages;
            float bankRightX = originX + totalW - 22f;
            _canvas.DrawText("MAZE BANK", bankRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(InventoryPalette.Cash(bankBalance), bankRightX, originY + 29f, 0.32f, UiColors.Success, Alignment.Right, Font.ChaletComprimeCologne);

            float wageRightX = bankRightX - 144f;
            _canvas.DrawRect(wageRightX + 14f, originY + 16f, 1f, headerH - 32f, UiColors.Divider);
            _canvas.DrawText("GAJI / HARI", wageRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(
                totalDailyWages > 0 ? InventoryPalette.Cash(totalDailyWages) : "$0",
                wageRightX,
                originY + 29f,
                0.32f,
                totalDailyWages > 0 ? UiColors.Text : UiColors.TextMuted,
                Alignment.Right,
                Font.ChaletComprimeCologne);

            float netRightX = wageRightX - 126f;
            _canvas.DrawRect(netRightX + 14f, originY + 16f, 1f, headerH - 32f, UiColors.Divider);
            _canvas.DrawText("EST. BERSIH / HR", netRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(
                FormatSignedCash(staffFin.EstDailyNetProfit),
                netRightX,
                originY + 29f,
                0.32f,
                ResolveProfitColor(staffFin.EstDailyNetProfit, staffFin.NetMarginPercent),
                Alignment.Right,
                Font.ChaletComprimeCologne);

            // Body panels (Left: 3 Selectable Staff Slots, Right: Applicant Pool)
            float bodyY = originY + headerH + gap;
            const float leftW = 424f;
            float rightX = originX + leftW + gap;
            float rightW = totalW - leftW - gap;

            InventoryPalette.DrawGlassPanel(_canvas, originX, bodyY, leftW, bodyH);
            InventoryPalette.DrawGlassPanel(_canvas, rightX, bodyY, rightW, bodyH);

            // Left panel
            const float pad = 16f;
            float lx = originX + pad;
            float lw = leftW - pad * 2f;
            float ly = bodyY + 14f;

            _canvas.DrawText("PILIH POSISI KARYAWAN", lx, ly, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            int filledSlots = (rec.DayStaff != null ? 1 : 0)
                + (rec.NightStaff != null ? 1 : 0)
                + (rec.LogisticsStaff != null ? 1 : 0);
            _canvas.DrawText($"{filledSlots}/3 TERISI", lx + lw, ly, 0.18f, filledSlots > 0 ? UiColors.Success : UiColors.Accent, Alignment.Right, Font.ChaletLondon);
            ly += 22f;

            const float cardH = 154f;
            const float cardGap = 10f;

            if (DrawStaffShiftCard(
                lx, ly, lw, cardH,
                ShopStaffShift.Day,
                rec.DayStaff,
                currentShift == ShopStaffShift.Day,
                _selectedStaffShift == ShopStaffShift.Day,
                rec.AutoRestockEnabled,
                rec.LogisticsTripRemainingMs,
                inputReady,
                out bool dayCardSelected,
                out _))
            {
                PendingStaffShift = ShopStaffShift.Day;
                chosenAction = ShopBusinessUiAction.FireStaff;
            }
            else if (dayCardSelected)
            {
                _selectedStaffShift = ShopStaffShift.Day;
            }

            ly += cardH + cardGap;

            if (DrawStaffShiftCard(
                lx, ly, lw, cardH,
                ShopStaffShift.Night,
                rec.NightStaff,
                currentShift == ShopStaffShift.Night,
                _selectedStaffShift == ShopStaffShift.Night,
                rec.AutoRestockEnabled,
                rec.LogisticsTripRemainingMs,
                inputReady,
                out bool nightCardSelected,
                out _))
            {
                PendingStaffShift = ShopStaffShift.Night;
                chosenAction = ShopBusinessUiAction.FireStaff;
            }
            else if (nightCardSelected)
            {
                _selectedStaffShift = ShopStaffShift.Night;
            }

            ly += cardH + cardGap;

            if (DrawStaffShiftCard(
                lx, ly, lw, cardH,
                ShopStaffShift.Logistics,
                rec.LogisticsStaff,
                isCurrentShift: true,
                _selectedStaffShift == ShopStaffShift.Logistics,
                rec.AutoRestockEnabled,
                rec.LogisticsTripRemainingMs,
                inputReady,
                out bool logisticsCardSelected,
                out bool autoToggleClicked))
            {
                PendingStaffShift = ShopStaffShift.Logistics;
                chosenAction = ShopBusinessUiAction.FireStaff;
            }
            else if (autoToggleClicked)
            {
                chosenAction = ShopBusinessUiAction.ToggleAutoRestock;
            }
            else if (logisticsCardSelected)
            {
                _selectedStaffShift = ShopStaffShift.Logistics;
            }

            // Right panel: Applicant recruitment pool
            float rx = rightX + pad;
            float rw = rightW - pad * 2f;
            float ry = bodyY + 14f;

            _canvas.DrawText("PELAMAR TERSEDIA", rx, ry + 4f, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            float headerTitleW = _canvas.MeasureTextWidth("PELAMAR TERSEDIA", 0.20f, Font.ChaletLondon);
            string targetPillText = _selectedStaffShift == ShopStaffShift.Logistics
                ? "TARGET: LOGISTIK"
                : $"TARGET: SHIFT {ShopStaffCatalog.ShortShiftLabel(_selectedStaffShift)}";
            DrawStaffPill(rx + headerTitleW + 10f, ry + 2f, targetPillText, UiColors.AccentSoft, UiColors.Accent, UiColors.Accent, 0.16f, 20f);

            bool canRefresh = bankBalance >= ShopStaffCatalog.ApplicantRefreshFee;
            string refreshLabel = $"REFRESH ({InventoryPalette.Cash(ShopStaffCatalog.ApplicantRefreshFee)})";
            if (DrawCleanButton(
                rx + rw - 134f,
                ry - 2f,
                134f,
                26f,
                refreshLabel,
                canRefresh ? SubtleSurfaceBg : UiColors.DisabledBg,
                canRefresh ? UiColors.Text : UiColors.DisabledFg,
                canRefresh && inputReady,
                hoverBorder: UiColors.GlassBorderHover,
                textScale: 0.17f))
            {
                chosenAction = ShopBusinessUiAction.RefreshStaffApplicants;
            }

            ry += 32f;

            IReadOnlyList<ShopStaffApplicant> applicants = service.GetApplicants(_store.Id);
            bool targetOccupied = _selectedStaffShift == ShopStaffShift.Night
                ? rec.NightStaff != null
                : (_selectedStaffShift == ShopStaffShift.Logistics ? rec.LogisticsStaff != null : rec.DayStaff != null);

            const float appCardH = 104f;
            const float appGap = 10f;
            int maxCards = Math.Min(4, applicants.Count);
            for (int i = 0; i < maxCards; i++)
            {
                ShopStaffApplicant app = applicants[i];
                if (app == null)
                {
                    continue;
                }

                float cy = ry + i * (appCardH + appGap);
                if (DrawStaffApplicantCard(
                    rx,
                    cy,
                    rw,
                    appCardH,
                    app,
                    _selectedStaffShift,
                    targetOccupied,
                    bankBalance,
                    inputReady))
                {
                    PendingStaffApplicantId = app.Id;
                    PendingStaffShift = _selectedStaffShift;
                    chosenAction = ShopBusinessUiAction.HireStaff;
                }
            }

            if (!string.IsNullOrEmpty(_noticeText) && nowMs <= _noticeUntilMs)
            {
                float footerY = bodyY + bodyH - 36f;
                _canvas.DrawRect(rx, footerY - 6f, rw, 1f, UiColors.Divider);
                Color noticeCol = _noticePositive ? UiColors.Success : UiColors.Accent;
                string clipped = _canvas.FitTextWithEllipsis(_noticeText, rw, 0.19f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(clipped, rx, footerY, 26f, 0.19f, noticeCol, Alignment.Left, Font.ChaletLondon);
            }

            _canvas.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(catalogPath));
            _canvas.FlushStaleSprites();
        }

        private static ShopStaffShift PickDefaultStaffShift(ShopBusinessRecord rec)
        {
            if (rec == null || rec.DayStaff == null)
            {
                return ShopStaffShift.Day;
            }

            if (rec.NightStaff == null)
            {
                return ShopStaffShift.Night;
            }

            if (rec.LogisticsStaff == null)
            {
                return ShopStaffShift.Logistics;
            }

            return ShopStaffShift.Day;
        }

        private static string FormatLogisticsCountdown(long remainingMs)
        {
            int totalSec = (int)Math.Max(1, Math.Ceiling(remainingMs / 1000.0));
            int mins = totalSec / 60;
            int secs = totalSec % 60;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", mins, secs);
        }

        private bool DrawStaffShiftCard(
            float x,
            float y,
            float w,
            float h,
            ShopStaffShift shift,
            ShopStaffMember staff,
            bool isCurrentShift,
            bool isSelected,
            bool autoRestockEnabled,
            long logisticsTripRemainingMs,
            bool inputReady,
            out bool cardClicked,
            out bool autoToggleClicked)
        {
            cardClicked = false;
            autoToggleClicked = false;
            bool isLogistics = shift == ShopStaffShift.Logistics;
            bool cardHovered = inputReady && _canvas.Hit(x, y, w, h);

            Color cardBg = isSelected
                ? UiColors.SlotActive
                : (cardHovered ? UiColors.SlotHover : SubtleSurfaceBg);
            Color borderCol = isSelected
                ? UiColors.Accent
                : (cardHovered ? UiColors.GlassBorderHover : UiColors.GlassBorder);

            _canvas.DrawRect(x, y, w, h, cardBg);
            _canvas.DrawOutline(x, y, w, h, isSelected ? 1.5f : 1f, borderCol);

            float ix = x + 14f;
            float iw = w - 28f;

            // Top row: shift name + live tag + status pill
            string shiftTitle = isLogistics
                ? "LOGISTIK & GUDANG"
                : (shift == ShopStaffShift.Night ? "SHIFT MALAM" : "SHIFT SIANG");
            string shiftHours = isLogistics
                ? "24 JAM"
                : (shift == ShopStaffShift.Night ? "22:00-06:00" : "06:00-22:00");
            _canvas.DrawText(shiftTitle, ix, y + 10f, 0.21f, isSelected ? UiColors.Text : UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            float titleW = _canvas.MeasureTextWidth(shiftTitle, 0.21f, Font.ChaletLondon);
            _canvas.DrawText(shiftHours, ix + titleW + 8f, y + 11f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            string dutyBadge;
            Color dutyBg;
            Color dutyFg;
            if (staff == null)
            {
                dutyBadge = (!isLogistics && isCurrentShift) ? "TUTUP" : "KOSONG";
                dutyBg = (!isLogistics && isCurrentShift) ? UiColors.AccentSoft : UiColors.EmptySlot;
                dutyFg = (!isLogistics && isCurrentShift) ? UiColors.Accent : UiColors.TextMuted;
            }
            else if (staff.IsOnTraumaLeave)
            {
                dutyBadge = $"TRAUMA {ShopBusinessService.FormatRemainingLease(staff.TraumaLeaveRemainingMs)}";
                dutyBg = UiColors.AccentSoft;
                dutyFg = UiColors.Warning;
            }
            else if (staff.UnpaidDays > 0)
            {
                dutyBadge = "TERTUNGGAK";
                dutyBg = UiColors.AccentSoft;
                dutyFg = UiColors.Accent;
            }
            else if (isLogistics)
            {
                if (logisticsTripRemainingMs > 0L)
                {
                    dutyBadge = $"AMBIL {FormatLogisticsCountdown(logisticsTripRemainingMs)}";
                    dutyBg = AquaSoftBg;
                    dutyFg = UiColors.CatConsumable;
                }
                else
                {
                    dutyBadge = "SIAGA";
                    dutyBg = MatchaSoftBg;
                    dutyFg = UiColors.Success;
                }
            }
            else if (isCurrentShift)
            {
                dutyBadge = "BERTUGAS";
                dutyBg = MatchaSoftBg;
                dutyFg = UiColors.Success;
            }
            else
            {
                dutyBadge = "SIAP SHIFT";
                dutyBg = UiColors.EmptySlot;
                dutyFg = UiColors.TextSecondary;
            }

            float badgeW = Math.Max(54f, _canvas.MeasureTextWidth(dutyBadge, 0.15f, Font.ChaletLondon) + 14f);
            DrawStaffPill(x + w - 12f - badgeW, y + 8f, dutyBadge, dutyBg, dutyFg, dutyFg, 0.15f, 19f);

            _canvas.DrawRect(ix, y + 33f, iw, 1f, UiColors.Divider);

            if (staff == null)
            {
                // Clean, balanced empty state
                float boxY = y + 43f;
                float boxH = h - 55f;
                _canvas.DrawRect(ix, boxY, iw, boxH, UiColors.EmptySlot);
                _canvas.DrawOutline(ix, boxY, iw, boxH, 1f, UiColors.Divider);

                _canvas.DrawTextCenteredY(
                    isLogistics ? "SLOT LOGISTIK KOSONG" : "SLOT KASIR KOSONG",
                    ix + iw * 0.5f,
                    boxY + 14f,
                    24f,
                    0.28f,
                    UiColors.TextSecondary,
                    Alignment.Center,
                    Font.ChaletComprimeCologne);
                _canvas.DrawTextCenteredY(
                    isLogistics ? "Bongkar muatan & auto-restock otomatis." : "Penjualan pasif berhenti selama shift ini.",
                    ix + iw * 0.5f,
                    boxY + 42f,
                    20f,
                    0.18f,
                    UiColors.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                _canvas.DrawTextCenteredY(
                    isSelected ? "Pilih pelamar di panel kanan untuk merekrut" : "Klik kartu ini untuk memilih posisi",
                    ix + iw * 0.5f,
                    boxY + 66f,
                    20f,
                    0.17f,
                    isSelected ? UiColors.Accent : UiColors.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);

                if (cardHovered && _canvas.LeftJustPressed && !_waitAcceptRelease)
                {
                    EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                    cardClicked = true;
                }

                return false;
            }

            // Staffed profile layout
            ResolveStaffTierColors(staff.Tier, out Color tierBg, out Color tierFg);
            const float avatarSize = 40f;
            float avatarY = y + 43f;
            DrawStaffInitialsBadge(ix, avatarY, avatarSize, GetStaffInitials(staff.Name), tierBg, tierFg);

            float infoX = ix + avatarSize + 10f;
            float infoW = iw - avatarSize - 10f;
            _canvas.DrawText(_canvas.FitTextWithEllipsis(staff.Name, infoW - 84f, 0.28f, Font.ChaletComprimeCologne), infoX, avatarY - 2f, 0.28f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            string tierTxt = ShortTierBadge(staff.Tier);
            float tierPillW = Math.Max(46f, _canvas.MeasureTextWidth(tierTxt, 0.15f, Font.ChaletLondon) + 12f);
            DrawStaffPill(ix + iw - tierPillW, avatarY, tierTxt, tierBg, tierFg, tierFg, 0.15f, 18f);

            // Trait pill + short summary
            ResolveStaffTraitColors(staff.Trait, out Color traitBg, out Color traitFg);
            string traitLabel = ShopStaffCatalog.TraitLabel(staff.Trait).ToUpperInvariant();
            float traitPillW = DrawStaffPill(infoX, avatarY + 23f, traitLabel, traitBg, traitFg, traitFg, 0.14f, 17f);
            string traitDesc = ShopStaffCatalog.TraitSummary(staff.Trait);
            _canvas.DrawText(
                _canvas.FitTextWithEllipsis(traitDesc, Math.Max(40f, infoW - traitPillW - 8f), 0.16f, Font.ChaletLondon),
                infoX + traitPillW + 7f,
                avatarY + 24f,
                0.16f,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);

            // 2 compact mini stat bars
            float barRowY = y + 92f;
            const float barGap = 12f;
            float barW = (iw - barGap) * 0.5f;
            if (isLogistics)
            {
                float maxTripKg = ShopStaffCatalog.GetLogisticsMaxTripWeightKg(staff);
                int targetPct = (int)Math.Round(ShopStaffCatalog.GetLogisticsAutoFillTargetFraction(staff) * 100f);
                DrawMiniStatBar(ix, barRowY, barW, "MUATAN", $"{maxTripKg:0} kg/trip", maxTripKg / 160f, UiColors.CatConsumable);
                DrawMiniStatBar(ix + barW + barGap, barRowY, barW, "TARGET ISI", $"{targetPct}%", targetPct / 100f, UiColors.Success);
            }
            else
            {
                int effPct = (int)Math.Round(ShopStaffCatalog.GetSalesEfficiencyMultiplier(staff, shift) * 100.0);
                int secPct = (int)Math.Round(ShopStaffCatalog.GetThiefLossReductionFraction(staff) * 100.0);
                DrawMiniStatBar(ix, barRowY, barW, "LAYANAN", $"{effPct}%", effPct / 135f, UiColors.CatConsumable);
                DrawMiniStatBar(ix + barW + barGap, barRowY, barW, "KEAMANAN", $"-{secPct}%", secPct / 85f, UiColors.Success);
            }

            // Footer row: wage + handled count on left, action button(s) on right
            float footY = y + h - 30f;
            string unitLabel = isLogistics ? "trip" : "transaksi";
            string metaText = $"{InventoryPalette.Cash(staff.DailyWage)}/hr  •  {staff.LifetimeSalesHandled:N0} {unitLabel}";

            const float fireH = 22f;
            float fireW = isLogistics ? 62f : 78f;
            float fireX = ix + iw - fireW;
            bool fireHit = _canvas.Hit(fireX, footY, fireW, fireH);
            bool fired = DrawCleanButton(
                fireX,
                footY,
                fireW,
                fireH,
                "PECAT",
                DestructiveSoftBg,
                UiColors.OnDestructive,
                inputReady,
                hoverBorder: UiColors.DestructiveHover,
                textScale: 0.16f);

            bool autoHit = false;
            float metaMaxW = iw - fireW - 8f;
            if (isLogistics)
            {
                const float autoW = 86f;
                const float btnGap = 6f;
                float autoX = fireX - btnGap - autoW;
                metaMaxW = autoX - ix - 8f;
                autoHit = _canvas.Hit(autoX, footY, autoW, fireH);
                string autoLabel = autoRestockEnabled ? "AUTO: ON" : "AUTO: OFF";
                Color autoBg = autoRestockEnabled ? MatchaSoftBg : SubtleSurfaceBg;
                Color autoFg = autoRestockEnabled ? UiColors.Success : UiColors.TextMuted;
                Color autoBorder = autoRestockEnabled ? UiColors.Success : UiColors.GlassBorderHover;
                if (DrawCleanButton(
                    autoX,
                    footY,
                    autoW,
                    fireH,
                    autoLabel,
                    autoBg,
                    autoFg,
                    inputReady,
                    hoverBorder: autoBorder,
                    textScale: 0.15f))
                {
                    autoToggleClicked = true;
                }
            }

            _canvas.DrawTextCenteredY(
                _canvas.FitTextWithEllipsis(metaText, Math.Max(60f, metaMaxW), 0.17f, Font.ChaletLondon),
                ix,
                footY,
                22f,
                0.17f,
                UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);

            if (!fired && !autoToggleClicked && !fireHit && !autoHit && cardHovered && _canvas.LeftJustPressed && !_waitAcceptRelease)
            {
                EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                cardClicked = true;
            }

            return fired;
        }

        private void DrawCompactSummaryTile(float x, float y, float w, float h, string label, string value, Color valueCol)
        {
            _canvas.DrawRect(x, y, w, h, UiColors.Slot);
            _canvas.DrawText(label, x + 10f, y + 6f, 0.15f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(value, x + 10f, y + 20f, 0.28f, valueCol, Alignment.Left, Font.ChaletComprimeCologne);
        }

        private bool DrawStaffApplicantCard(
            float x,
            float y,
            float w,
            float h,
            ShopStaffApplicant app,
            ShopStaffShift targetShift,
            bool targetOccupied,
            int bankBalance,
            bool inputReady)
        {
            bool cardHovered = inputReady && _canvas.Hit(x, y, w, h);
            _canvas.DrawRect(x, y, w, h, cardHovered ? UiColors.SlotHover : UiColors.Slot);
            _canvas.DrawOutline(x, y, w, h, 1f, cardHovered ? UiColors.GlassBorderHover : UiColors.GlassBorder);

            ResolveStaffTierColors(app.Tier, out Color tierBg, out Color tierFg);
            ResolveStaffTraitColors(app.Trait, out Color traitBg, out Color traitFg);

            // Left: Initials avatar badge
            const float avatarSize = 46f;
            float avatarX = x + 12f;
            float avatarY = y + (h - avatarSize) * 0.5f;
            DrawStaffInitialsBadge(avatarX, avatarY, avatarSize, GetStaffInitials(app.Name), tierBg, tierFg);

            // Right CTA column
            const float ctaColW = 152f;
            float ctaX = x + w - 12f - ctaColW;

            // Middle content area
            float midX = avatarX + avatarSize + 12f;
            float midW = Math.Max(140f, ctaX - midX - 14f);

            // Row 1: Name + Tier Pill + Trait Pill
            string fittedName = _canvas.FitTextWithEllipsis(app.Name, 175f, 0.28f, Font.ChaletComprimeCologne);
            _canvas.DrawText(fittedName, midX, y + 9f, 0.28f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            float nameW = _canvas.MeasureTextWidth(fittedName, 0.28f, Font.ChaletComprimeCologne);

            float pillX = midX + nameW + 8f;
            float tierW = DrawStaffPill(pillX, y + 11f, ShortTierBadge(app.Tier), tierBg, tierFg, tierFg, 0.14f, 18f);
            string traitLabel = ShopStaffCatalog.TraitLabel(app.Trait).ToUpperInvariant();
            if (pillX + tierW + 6f + 60f < ctaX)
            {
                DrawStaffPill(pillX + tierW + 6f, y + 11f, traitLabel, traitBg, traitFg, traitFg, 0.14f, 18f);
            }

            // Row 2: Trait effect summary
            string traitDesc = ShopStaffCatalog.TraitSummary(app.Trait);
            _canvas.DrawText(
                _canvas.FitTextWithEllipsis(traitDesc, midW, 0.17f, Font.ChaletLondon),
                midX,
                y + 36f,
                0.17f,
                UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);

            // Row 3: 2 Mini stat bars (reflecting targetShift: Cashier vs Logistics)
            var previewMember = new ShopStaffMember
            {
                Tier = app.Tier,
                Trait = app.Trait,
                Shift = targetShift
            };
            float statY = y + 60f;
            const float statGap = 12f;
            float statW = (midW - statGap) * 0.5f;
            if (targetShift == ShopStaffShift.Logistics)
            {
                float maxTripKg = ShopStaffCatalog.GetLogisticsMaxTripWeightKg(previewMember);
                int targetPct = (int)Math.Round(ShopStaffCatalog.GetLogisticsAutoFillTargetFraction(previewMember) * 100f);
                DrawMiniStatBar(midX, statY, statW, "MUATAN", $"{maxTripKg:0} kg/trip", maxTripKg / 160f, UiColors.CatConsumable);
                DrawMiniStatBar(midX + statW + statGap, statY, statW, "TARGET ISI", $"{targetPct}%", targetPct / 100f, UiColors.Success);
            }
            else
            {
                int effPct = (int)Math.Round(ShopStaffCatalog.GetSalesEfficiencyMultiplier(previewMember, targetShift) * 100.0);
                int secPct = (int)Math.Round(ShopStaffCatalog.GetThiefLossReductionFraction(previewMember) * 100.0);
                DrawMiniStatBar(midX, statY, statW, "LAYANAN", $"{effPct}%", effPct / 135f, UiColors.CatConsumable);
                DrawMiniStatBar(midX + statW + statGap, statY, statW, "KEAMANAN", $"-{secPct}%", secPct / 85f, UiColors.Success);
            }

            // Right column: vertical divider + wage preview + single CTA button
            _canvas.DrawRect(ctaX - 8f, y + 12f, 1f, h - 24f, UiColors.Divider);

            int shiftWage = app.GetWageForShift(targetShift);
            string shiftTag = ShopStaffCatalog.ShortShiftLabel(targetShift);
            _canvas.DrawText($"GAJI {shiftTag}", ctaX + ctaColW, y + 12f, 0.15f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText($"{InventoryPalette.Cash(shiftWage)}/hr", ctaX + ctaColW, y + 26f, 0.28f, UiColors.Text, Alignment.Right, Font.ChaletComprimeCologne);

            bool canAfford = bankBalance >= app.HireFee;
            bool canHire = inputReady && canAfford && !targetOccupied;
            string occupiedLabel = targetShift == ShopStaffShift.Logistics
                ? "LOGISTIK TERISI"
                : $"SHIFT {shiftTag} TERISI";
            string btnLabel = targetOccupied
                ? occupiedLabel
                : (!canAfford ? "SALDO KURANG" : $"REKRUT • {InventoryPalette.Cash(app.HireFee)}");

            return DrawPayButton(btnLabel, ctaX, y + h - 42f, ctaColW, 30f, canHire, UiColors.Accent);
        }

        private float DrawStaffPill(
            float x,
            float y,
            string text,
            Color bg,
            Color border,
            Color fg,
            float textScale,
            float height)
        {
            float w = Math.Max(42f, _canvas.MeasureTextWidth(text, textScale, Font.ChaletLondon) + 12f);
            _canvas.DrawRect(x, y, w, height, bg);
            _canvas.DrawOutline(x, y, w, height, 1f, border);
            _canvas.DrawTextCenteredY(text, x + w * 0.5f, y, height, textScale, fg, Alignment.Center, Font.ChaletLondon);
            return w;
        }

        private void DrawStaffInitialsBadge(float x, float y, float size, string initials, Color bg, Color fg)
        {
            _canvas.DrawRect(x, y, size, size, bg);
            _canvas.DrawOutline(x, y, size, size, 1.25f, fg);
            _canvas.DrawTextCenteredY(initials, x + size * 0.5f, y, size, 0.30f, fg, Alignment.Center, Font.ChaletComprimeCologne);
        }

        private void DrawMiniStatBar(float x, float y, float w, string label, string valueText, float fillFraction, Color fillCol)
        {
            _canvas.DrawText(label, x, y, 0.15f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(valueText, x + w, y, 0.15f, fillCol, Alignment.Right, Font.ChaletLondon);

            float trackY = y + 17f;
            const float trackH = 6f;
            _canvas.DrawRect(x, trackY, w, trackH, UiColors.EmptySlot);
            float fillW = w * EvoVMath.ClampFloat(fillFraction, 0f, 1f);
            if (fillW > 0.5f)
            {
                _canvas.DrawRect(x, trackY, fillW, trackH, fillCol);
            }
        }

        private static string ShortTierBadge(ShopStaffTier tier)
        {
            switch (tier)
            {
                case ShopStaffTier.Senior: return "SENIOR";
                case ShopStaffTier.Regular: return "TETAP";
                default: return "MAGANG";
            }
        }

        private static void ResolveStaffTierColors(ShopStaffTier tier, out Color bg, out Color fg)
        {
            switch (tier)
            {
                case ShopStaffTier.Senior:
                    bg = UiColors.AccentSoft;
                    fg = UiColors.Accent;
                    break;
                case ShopStaffTier.Regular:
                    bg = MatchaSoftBg;
                    fg = UiColors.Success;
                    break;
                default:
                    bg = UiColors.Slot;
                    fg = UiColors.TextSecondary;
                    break;
            }
        }

        private static void ResolveStaffTraitColors(ShopStaffTrait trait, out Color bg, out Color fg)
        {
            switch (trait)
            {
                case ShopStaffTrait.Friendly:
                case ShopStaffTrait.FastScanner:
                case ShopStaffTrait.Vigilant:
                    bg = MatchaSoftBg;
                    fg = UiColors.Success;
                    break;
                case ShopStaffTrait.NightOwl:
                    bg = AquaSoftBg;
                    fg = UiColors.CatConsumable;
                    break;
                case ShopStaffTrait.Clumsy:
                    bg = DestructiveSoftBg;
                    fg = UiColors.Warning;
                    break;
                default:
                    bg = UiColors.EmptySlot;
                    fg = UiColors.TextMuted;
                    break;
            }
        }

        private static string GetStaffInitials(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "KS";
            }

            string[] parts = name.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                return (char.ToUpperInvariant(parts[0][0]).ToString() + char.ToUpperInvariant(parts[1][0])).Trim();
            }

            return parts[0].Length >= 2
                ? parts[0].Substring(0, 2).ToUpperInvariant()
                : parts[0].ToUpperInvariant();
        }

        // =========================================================================
        // FINANCIAL REPORT VIEW (LAPORAN KEUANGAN TOKO)
        // =========================================================================

    }
}
