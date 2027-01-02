using System;
using System.Drawing;
using System.Globalization;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.UI;
using EvoV.UI.Kit;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Control = GTA.Control;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    internal sealed partial class ShopShiftUi
    {
        public bool UpdateAndDrawShiftReportModal(
            ShopShiftReport report,
            ItemDefCatalog catalog,
            long nowMs,
            InventoryService inventory = null)
        {
            OverlayBridgeServer bridge = inventory?.OverlayBridge;
            if (report == null)
            {
                NotifyOverlayClosed(bridge);
                _canvas.FlushAllTrackedSprites();
                return true;
            }

            _canvas.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);
            SuppressExtraKeys();

            bool inputReady = nowMs - _reportOpenedAtMs >= 240L;
            if (inputReady &&
                (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendPauseAlternate) ||
                 EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendCancel) ||
                 EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context) ||
                 IsEnterJustPressed()))
            {
                EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                NotifyOverlayClosed(bridge);
                _canvas.FlushAllTrackedSprites();
                SyncKeys();
                return true;
            }

            if (bridge != null && bridge.HasConnectedClients)
            {
                _overlaySession.ApplyGameState(true);
                while (bridge.TryDequeueCommand(out string cmd))
                {
                    if (!string.IsNullOrWhiteSpace(cmd) &&
                        InventoryService.TryReadJsonString(cmd, "action", out string action) &&
                        (string.Equals(action, "close_report", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(action, "close", StringComparison.OrdinalIgnoreCase)))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        NotifyOverlayClosed(bridge);
                        SyncKeys();
                        return true;
                    }
                }

                SyncKeys();
                SyncOverlayCursor(bridge, nowMs);
                _overlaySession.SyncState(bridge, nowMs, () => BuildReportOverlayJson(inventory, report));
                return false;
            }

            NotifyOverlayClosed(bridge);

            float screenW = InventoryUiLayout.NormalizeScreenWidth(GameScreen.AspectRatio);
            UiKit.Backdrop(_canvas, screenW);

            const float cardW = 504f;
            const float cardH = 468f;
            const float pad = 22f;
            float x = (float)Math.Floor((screenW - cardW) * 0.5f);
            float y = (float)Math.Floor((1080f - cardH) * 0.5f);
            float innerX = x + pad;
            float innerW = cardW - pad * 2f;

            // Main Dark Glass Floating Card (clean borderless glass)
            InventoryPalette.DrawGlassPanel(_canvas, x, y, cardW, cardH);

            // Header: Title + Store & End Reason + Grade Badge
            _canvas.DrawText("LAPORAN SHIFT KASIR", innerX, y + 16f, 0.36f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            string subLine = $"{report.StoreName.ToUpperInvariant()}  -  {report.EndReasonLabel}";
            string fittedSub = _canvas.FitTextWithEllipsis(subLine, innerW - 64f, 0.21f, Font.ChaletLondon);
            _canvas.DrawText(fittedSub, innerX, y + 46f, 0.21f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            const float badgeSize = 46f;
            float badgeX = innerX + innerW - badgeSize;
            float badgeY = y + 18f;
            bool highGrade = report.Grade == "S" || report.Grade == "A";
            Color badgeBg = report.Grade == "S" ? UiColors.AccentSoft : (highGrade ? MatchaSoftBg : UiColors.Slot);
            Color badgeFg = report.Grade == "S" ? UiColors.Accent : (highGrade ? UiColors.Success : UiColors.TextSecondary);
            _canvas.DrawRect(badgeX, badgeY, badgeSize, badgeSize, SubtleSurfaceBg);
            _canvas.DrawRect(badgeX, badgeY, badgeSize, badgeSize, badgeBg);
            _canvas.DrawTextCenteredY(report.Grade, badgeX + badgeSize * 0.5f, badgeY, badgeSize, 0.44f, badgeFg, Alignment.Center, Font.ChaletComprimeCologne);

            float curY = y + 76f;
            _canvas.DrawRect(innerX, curY, innerW, 1f, UiColors.Divider);
            curY += 14f;

            // 4-Column KPI Strip: Pelanggan | Akurasi | Streak | Durasi
            const float tileGap = 10f;
            const float tileH = 68f;
            float tileW = (innerW - tileGap * 3f) / 4f;
            DrawReportKpiTile(innerX, curY, tileW, tileH, "PELANGGAN", report.CustomersServed.ToString(CultureInfo.InvariantCulture), $"{report.AccurateCount} pas", UiColors.Text);
            DrawReportKpiTile(
                innerX + (tileW + tileGap),
                curY,
                tileW,
                tileH,
                "AKURASI",
                report.CustomersServed > 0 ? $"{report.AccuracyPercent}%" : "-",
                "ketepatan",
                report.AccuracyPercent >= 85 ? UiColors.Success : UiColors.Warning);
            DrawReportKpiTile(innerX + (tileW + tileGap) * 2f, curY, tileW, tileH, "STREAK", $"{report.BestStreak}x", "terbaik", UiColors.Text);
            DrawReportKpiTile(innerX + (tileW + tileGap) * 3f, curY, tileW, tileH, "DURASI", report.DurationDisplay, "waktu shift", UiColors.TextSecondary);

            curY += tileH + 16f;

            // Financial Breakdown Surface (Wages + Tip Jar -> Total)
            const float finH = 148f;
            _canvas.DrawRect(innerX, curY, innerW, finH, SubtleSurfaceBg);
            _canvas.DrawRect(innerX, curY, innerW, 1f, UiColors.GlassSheen);

            float fx = innerX + 16f;
            float fw = innerW - 32f;
            float fy = curY + 14f;

            // Row 1: Wages
            _canvas.DrawText("Upah & Bonus Shift", fx, fy + 2f, 0.24f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            string wageRight = report.WagesEarned > 0
                ? $"{InventoryPalette.Cash(report.WagesEarned)}  ({report.WageDestination})"
                : "$0";
            _canvas.DrawText(wageRight, fx + fw, fy, 0.28f, report.WagesEarned > 0 ? UiColors.Success : UiColors.TextMuted, Alignment.Right, Font.ChaletComprimeCologne);

            fy += 36f;

            // Row 2: Tip Jar
            string tipLeft = report.TippedCustomersCount > 0
                ? $"Tip Jar ({report.TippedCustomersCount}x tip)"
                : "Tip Jar Pelanggan";
            _canvas.DrawText(tipLeft, fx, fy + 2f, 0.24f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            string tipRight = report.TipsEarned > 0
                ? $"+{InventoryPalette.Cash(report.TipsEarned)}  ({report.TipDestination})"
                : "$0";
            _canvas.DrawText(tipRight, fx + fw, fy, 0.28f, report.TipsEarned > 0 ? UiColors.Accent : UiColors.TextMuted, Alignment.Right, Font.ChaletComprimeCologne);

            fy += 36f;
            _canvas.DrawRect(fx, fy, fw, 1f, UiColors.Divider);
            fy += 14f;

            // Row 3: Total Earned
            _canvas.DrawText("TOTAL PENDAPATAN", fx, fy + 6f, 0.26f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            _canvas.DrawText(InventoryPalette.Cash(report.TotalEarned), fx + fw, fy - 1f, 0.44f, UiColors.Success, Alignment.Right, Font.ChaletComprimeCologne);

            curY += finH + 14f;

            // Compact Compliance & Vigilance Strip
            const float stripH = 44f;
            _canvas.DrawRect(innerX, curY, innerW, stripH, UiColors.Slot);
            _canvas.DrawTextCenteredY(
                $"Cek KTP Tepat: {report.IdChecksCorrect}",
                innerX + 16f,
                curY,
                stripH,
                0.22f,
                UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);
            _canvas.DrawTextCenteredY(
                $"Uang Palsu Dicegat: {report.CounterfeitsCaught}",
                innerX + innerW - 16f,
                curY,
                stripH,
                0.22f,
                UiColors.TextSecondary,
                Alignment.Right,
                Font.ChaletLondon);

            curY += stripH + 18f;

            // Primary Close Button
            bool closeClicked = DrawCleanButton(
                innerX,
                curY,
                innerW,
                44f,
                "TUTUP LAPORAN",
                UiColors.Accent,
                UiColors.OnAccent,
                inputReady,
                hoverBg: UiColors.AccentHover,
                hoverFg: UiColors.OnAccent,
                hoverBorder: UiColors.AccentHover,
                textScale: 0.25f) || (inputReady && IsEnterJustPressed());

            SyncKeys();

            if (closeClicked)
            {
                EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                _canvas.FlushAllTrackedSprites();
                return true;
            }

            _canvas.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(catalog?.CatalogPath));
            _canvas.FlushStaleSprites();
            return false;
        }

        private void DrawReportKpiTile(
            float x,
            float y,
            float w,
            float h,
            string label,
            string value,
            string subLabel,
            Color valueColor)
        {
            _canvas.DrawRect(x, y, w, h, UiColors.GlassSlotBg);
            _canvas.DrawRect(x, y, w, 1f, UiColors.GlassSheen);
            _canvas.DrawText(label, x + w * 0.5f, y + 6f, 0.16f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
            _canvas.DrawText(value, x + w * 0.5f, y + 21f, 0.31f, valueColor, Alignment.Center, Font.ChaletComprimeCologne);
            _canvas.DrawText(subLabel, x + w * 0.5f, y + 48f, 0.16f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
        }

        private static string BuildReportOverlayJson(InventoryService inventory, ShopShiftReport report)
        {
            var desc = new OverlayCashierShiftDescriptor
            {
                Mode = "report",
                StoreName = report.StoreName.ToUpperInvariant(),
                WagesEarned = report.WagesEarned,
                TipsEarned = report.TipsEarned,
                CustomersServed = report.CustomersServed,
                CurrentStreak = report.BestStreak,
                Report = new OverlayCashierReportDescriptor
                {
                    StoreName = report.StoreName.ToUpperInvariant(),
                    EndReasonLabel = report.EndReasonLabel,
                    Grade = report.Grade,
                    CustomersServed = report.CustomersServed,
                    AccurateCount = report.AccurateCount,
                    AccuracyPercent = report.AccuracyPercent,
                    BestStreak = report.BestStreak,
                    DurationDisplay = report.DurationDisplay,
                    WagesEarned = report.WagesEarned,
                    WageDestination = report.WageDestination,
                    TipsEarned = report.TipsEarned,
                    TippedCustomersCount = report.TippedCustomersCount,
                    TipDestination = report.TipDestination,
                    TotalEarned = report.TotalEarned,
                    IdChecksCorrect = report.IdChecksCorrect,
                    CounterfeitsCaught = report.CounterfeitsCaught
                }
            };

            return OverlayShopSnapshot.BuildCashierShiftStateJson(
                inventory?.Inventory,
                inventory != null ? inventory.GetCashTotal() : 0,
                inventory != null ? inventory.CurrentBankBalance : 0,
                desc);
        }
    }
}
