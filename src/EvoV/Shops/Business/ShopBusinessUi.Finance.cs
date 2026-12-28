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
        private void DrawFinancialReportView(
            ShopBusinessService service,
            ShopBusinessSpec spec,
            ShopBusinessRecord rec,
            int bankBalance,
            string catalogPath,
            bool inputReady)
        {
            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float totalW = 1040f;
            const float gap = 16f;
            const float headerH = 74f;
            const float bodyH = 520f;
            float totalH = headerH + gap + bodyH;

            float originX = (screenW - totalW) * 0.5f;
            float originY = (1080f - totalH) * 0.5f;

            ShopBusinessFinancialSnapshot fin = service.GetFinancialSnapshot(_store.Id);
            Color netCol = ResolveProfitColor(fin.EstDailyNetProfit, fin.NetMarginPercent);

            // Header
            InventoryPalette.DrawGlassPanel(_canvas, originX, originY, totalW, headerH);

            float backX = originX + 18f;
            float backY = originY + (headerH - 34f) * 0.5f;
            if (DrawCleanButton(backX, backY, 108f, 34f, "ESC  Kembali", SubtleSurfaceBg, UiColors.Text, inputReady, textScale: 0.20f))
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                _inFinancialView = false;
                return;
            }

            string title = $"LAPORAN KEUANGAN - {_store.Name.ToUpperInvariant()}";
            _canvas.DrawText(_canvas.FitTextWithEllipsis(title, 470f, 0.36f, Font.ChaletComprimeCologne), backX + 124f, originY + 13f, 0.36f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            int effPct = (int)Math.Round(fin.WeightedStaffEfficiency * 100.0);
            string statusTxt = fin.IsOwned ? "MILIK PENUH" : "SEWA AKTIF";
            _canvas.DrawText(
                $"{statusTxt}  •  Efisiensi Kasir: {effPct}%  •  Siklus: {ShopBusinessService.FormatCycleSpeed(fin.StockCycleInGameDays)}",
                backX + 124f,
                originY + 46f,
                0.18f,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);

            float netRightX = originX + totalW - 22f;
            _canvas.DrawText("EST. LABA / HARI", netRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(FormatSignedCash(fin.EstDailyNetProfit), netRightX, originY + 29f, 0.32f, netCol, Alignment.Right, Font.ChaletComprimeCologne);

            float marginRightX = netRightX - 156f;
            _canvas.DrawRect(marginRightX + 16f, originY + 16f, 1f, headerH - 32f, UiColors.Divider);
            _canvas.DrawText("MARGIN BERSIH", marginRightX, originY + 12f, 0.17f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            string marginTxt = fin.EstDailyGrossRevenue > 0
                ? $"{Math.Round(fin.NetMarginPercent):+0;-0;0}%"
                : "0%";
            _canvas.DrawText(marginTxt, marginRightX, originY + 29f, 0.32f, netCol, Alignment.Right, Font.ChaletComprimeCologne);

            // Body (2 equal columns)
            float bodyY = originY + headerH + gap;
            float colW = (totalW - gap) * 0.5f;
            float leftX = originX;
            float rightX = originX + colW + gap;

            InventoryPalette.DrawGlassPanel(_canvas, leftX, bodyY, colW, bodyH);
            InventoryPalette.DrawGlassPanel(_canvas, rightX, bodyY, colW, bodyH);

            const float pad = 20f;

            // =========================================================
            // LEFT PANEL: PROYEKSI LABA & RUGI (SAAT INI)
            // =========================================================
            float lx = leftX + pad;
            float lw = colW - pad * 2f;
            float ly = bodyY + 18f;

            _canvas.DrawText("PROYEKSI LABA & RUGI (SAAT INI)", lx, ly, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            string effBadge = effPct > 0 ? $"AKTIF {effPct}%" : "KASIR KOSONG";
            float effW = Math.Max(68f, _canvas.MeasureTextWidth(effBadge, 0.14f, Font.ChaletLondon) + 12f);
            DrawStaffPill(
                lx + lw - effW,
                ly - 1f,
                effBadge,
                effPct > 0 ? MatchaSoftBg : UiColors.AccentSoft,
                effPct > 0 ? UiColors.Success : UiColors.Accent,
                effPct > 0 ? UiColors.Success : UiColors.Accent,
                0.14f,
                18f);
            ly += 28f;

            // Table column headers
            float colDayRightX = lx + lw - 112f;
            float colCycleRightX = lx + lw;
            _canvas.DrawRect(lx, ly, lw, 24f, UiColors.Slot);
            _canvas.DrawText("KOMPONEN", lx + 10f, ly + 5f, 0.16f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText("PER HARI", colDayRightX - 8f, ly + 5f, 0.16f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText("PER SIKLUS", colCycleRightX - 10f, ly + 5f, 0.16f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            ly += 30f;

            const float rowStep = 34f;
            DrawFinancialTableRow(
                lx, ly, lw, colDayRightX, colCycleRightX,
                "Omzet Kotor",
                fin.EstDailyGrossRevenue > 0 ? $"+{InventoryPalette.Cash(fin.EstDailyGrossRevenue)}" : "$0",
                $"+{InventoryPalette.Cash(fin.EstCycleGrossRevenue)}",
                UiColors.Text,
                fin.EstDailyGrossRevenue > 0 ? UiColors.Text : UiColors.TextMuted);
            ly += rowStep;

            string franchiseLabel = fin.IsOwned ? "Potongan Franchise (0%)" : $"Potongan Franchise ({spec.LeaseFranchiseCutPercent}%)";
            DrawFinancialTableRow(
                lx, ly, lw, colDayRightX, colCycleRightX,
                franchiseLabel,
                fin.EstDailyFranchiseCut > 0 ? $"-{InventoryPalette.Cash(fin.EstDailyFranchiseCut)}" : "$0",
                fin.EstCycleFranchiseCut > 0 ? $"-{InventoryPalette.Cash(fin.EstCycleFranchiseCut)}" : "$0",
                UiColors.TextSecondary,
                fin.EstDailyFranchiseCut > 0 ? UiColors.Warning : UiColors.TextMuted);
            ly += rowStep;

            DrawFinancialTableRow(
                lx, ly, lw, colDayRightX, colCycleRightX,
                "Biaya Restok (HPP Dasar)",
                fin.EstDailyRestockCost > 0 ? $"-{InventoryPalette.Cash(fin.EstDailyRestockCost)}" : "$0",
                $"-{InventoryPalette.Cash(fin.EstCycleRestockCost)}",
                UiColors.TextSecondary,
                UiColors.TextSecondary);
            ly += rowStep;

            DrawFinancialTableRow(
                lx, ly, lw, colDayRightX, colCycleRightX,
                "Gaji Kasir (Siang + Malam)",
                fin.DailyWages > 0 ? $"-{InventoryPalette.Cash(fin.DailyWages)}" : "$0",
                fin.EstCycleWages > 0 ? $"-{InventoryPalette.Cash(fin.EstCycleWages)}" : "$0",
                UiColors.TextSecondary,
                fin.DailyWages > 0 ? UiColors.TextSecondary : UiColors.TextMuted);
            ly += rowStep;

            string leaseLabel = fin.IsLeased ? "Beban Sewa (Amortisasi 7H)" : "Beban Sewa (Milik Penuh)";
            DrawFinancialTableRow(
                lx, ly, lw, colDayRightX, colCycleRightX,
                leaseLabel,
                fin.DailyLeaseAmortized > 0 ? $"-{InventoryPalette.Cash(fin.DailyLeaseAmortized)}" : "$0",
                fin.EstCycleLease > 0 ? $"-{InventoryPalette.Cash(fin.EstCycleLease)}" : "$0",
                UiColors.TextSecondary,
                fin.DailyLeaseAmortized > 0 ? UiColors.Warning : UiColors.TextMuted);
            ly += rowStep + 4f;

            // Highlighted Total Row
            _canvas.DrawRect(lx, ly, lw, 42f, UiColors.SlotActive);
            _canvas.DrawOutline(lx, ly, lw, 42f, 1f, UiColors.GlassBorder);
            _canvas.DrawText("EST. LABA BERSIH", lx + 12f, ly + 12f, 0.20f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(FormatSignedCash(fin.EstDailyNetProfit), colDayRightX - 8f, ly + 9f, 0.28f, netCol, Alignment.Right, Font.ChaletComprimeCologne);
            _canvas.DrawText(
                fin.WeightedStaffEfficiency > 0.0 ? FormatSignedCash(fin.EstCycleNetProfit) : "$0",
                colCycleRightX - 10f,
                ly + 9f,
                0.28f,
                fin.WeightedStaffEfficiency > 0.0 ? ResolveProfitColor(fin.EstCycleNetProfit, fin.NetMarginPercent) : UiColors.TextMuted,
                Alignment.Right,
                Font.ChaletComprimeCologne);
            ly += 54f;

            // Restock delivery comparison strip
            int netWithCourier = fin.EstDailyNetProfit - fin.EstDailyCourierSurcharge;
            _canvas.DrawRect(lx, ly, lw, 48f, SubtleSurfaceBg);
            _canvas.DrawOutline(lx, ly, lw, 48f, 1f, UiColors.Divider);
            _canvas.DrawText("SIMULASI METODE RESTOK (LABA / HARI)", lx + 12f, ly + 7f, 0.15f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(
                $"Antar Sendiri: {FormatSignedCash(fin.EstDailyNetProfit)}/hr",
                lx + 12f, ly + 25f, 0.18f, netCol, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(
                $"Kurir NPC (+15%): {FormatSignedCash(netWithCourier)}/hr",
                lx + lw - 12f, ly + 25f, 0.18f, ResolveProfitColor(netWithCourier, fin.NetMarginPercent), Alignment.Right, Font.ChaletLondon);
            ly += 60f;

            // Dynamic Optimization Insight Card
            float insightH = (bodyY + bodyH - pad) - ly;
            if (insightH >= 58f)
            {
                _canvas.DrawRect(lx, ly, lw, insightH, SubtleSurfaceBg);
                _canvas.DrawOutline(lx, ly, lw, insightH, 1f, UiColors.Divider);
                _canvas.DrawText("CATATAN OPTIMASI", lx + 12f, ly + 9f, 0.16f, UiColors.CatConsumable, Alignment.Left, Font.ChaletLondon);

                string insightLine1;
                string insightLine2;
                if (fin.WeightedStaffEfficiency <= 0.0)
                {
                    insightLine1 = "Belum ada kasir bertugas pada shift aktif saat ini.";
                    insightLine2 = "Rekrut minimal 1 kasir di menu Karyawan agar penjualan pasif berjalan.";
                }
                else if (fin.EstDailyNetProfit < 0)
                {
                    insightLine1 = "Estimasi pengeluaran harian melebihi omzet lokasi toko ini.";
                    insightLine2 = fin.IsLeased
                        ? "Pertimbangkan kasir lebih hemat atau upgrade milik penuh agar bebas potongan."
                        : "Pertimbangkan menyesuaikan tier kasir atau antar stok sendiri agar hemat ongkir.";
                }
                else if (fin.IsLeased)
                {
                    int dailySavings = fin.EstDailyFranchiseCut + fin.DailyLeaseAmortized;
                    insightLine1 = $"Upgrade ke Milik Penuh menghemat +{InventoryPalette.Cash(dailySavings)}/hari.";
                    insightLine2 = "Bebas potongan franchise 15% dan bebas biaya perpanjangan sewa mingguan.";
                }
                else if (rec.NightStaff == null)
                {
                    insightLine1 = "Shift malam (22:00-06:00) masih kosong.";
                    insightLine2 = "Menambah kasir shift malam dapat meningkatkan omzet harian toko.";
                }
                else
                {
                    insightLine1 = "Struktur biaya & operasional toko berada dalam kondisi sehat.";
                    insightLine2 = "Jaga stok etalase tetap terisi dan tarik brankas sebelum penuh.";
                }

                _canvas.DrawText(_canvas.FitTextWithEllipsis(insightLine1, lw - 24f, 0.18f, Font.ChaletLondon), lx + 12f, ly + 30f, 0.18f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(_canvas.FitTextWithEllipsis(insightLine2, lw - 24f, 0.17f, Font.ChaletLondon), lx + 12f, ly + 50f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }

            // =========================================================
            // RIGHT PANEL: REALISASI HISTORIS & KOMPOSISI OMZET
            // =========================================================
            float rx = rightX + pad;
            float rw = colW - pad * 2f;
            float ry = bodyY + 18f;

            _canvas.DrawText("REALISASI HISTORIS (SEJAK BUKA)", rx, ry, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            ry += 28f;

            // 2x2 Summary KPI Grid
            const float kpiGap = 10f;
            float kpiW = (rw - kpiGap) * 0.5f;
            const float kpiH = 62f;

            Color actualProfitCol = fin.LifetimeOperatingProfit > 0
                ? UiColors.Success
                : (fin.LifetimeOperatingProfit < 0 ? UiColors.Accent : UiColors.TextSecondary);
            string roiText = fin.LifetimeLeaseAndBuyCost > 0
                ? (fin.RoiPercent >= 100.0 ? $"LUNAS ({Math.Round(fin.RoiPercent):N0}%)" : $"{Math.Round(fin.RoiPercent):N0}%")
                : "-";
            Color roiCol = fin.RoiPercent >= 100.0 ? UiColors.Success : UiColors.CatConsumable;

            DrawCompactSummaryTile(rx, ry, kpiW, kpiH, "TOTAL OMZET MASUK", InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeRevenue)), UiColors.Success);
            DrawCompactSummaryTile(rx + kpiW + kpiGap, ry, kpiW, kpiH, "TOTAL BIAYA OPS", InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeOperatingExpenses)), UiColors.Text);
            ry += kpiH + kpiGap;

            DrawCompactSummaryTile(rx, ry, kpiW, kpiH, "LABA OPS AKTUAL", FormatSignedCash(fin.LifetimeOperatingProfit), actualProfitCol);
            DrawCompactSummaryTile(rx + kpiW + kpiGap, ry, kpiW, kpiH, "BALIK MODAL (ROI)", roiText, roiCol);
            ry += kpiH + 16f;

            // Lifetime breakdown box
            const float histH = 122f;
            _canvas.DrawRect(rx, ry, rw, histH, SubtleSurfaceBg);
            _canvas.DrawOutline(rx, ry, rw, histH, 1f, UiColors.Divider);
            _canvas.DrawText("RINCIAN PENGELUARAN TERCATAT", rx + 12f, ry + 9f, 0.16f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            float hrY = ry + 32f;
            DrawKeyValueRow(rx + 12f, hrY, rw - 24f, "Modal Sewa & Beli Toko", InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeLeaseAndBuyCost)), UiColors.TextSecondary);
            DrawKeyValueRow(rx + 12f, hrY + 21f, rw - 24f, "Total Biaya Restok", InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeRestockCost)), UiColors.TextSecondary);
            DrawKeyValueRow(rx + 12f, hrY + 42f, rw - 24f, "Total Gaji Kasir", InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeWagesPaid)), UiColors.TextSecondary);
            DrawKeyValueRow(
                rx + 12f,
                hrY + 63f,
                rw - 24f,
                "Kerugian Pencurian",
                InventoryPalette.Cash((int)Math.Min(int.MaxValue, fin.LifetimeTheftLoss)),
                fin.LifetimeTheftLoss > 0 ? UiColors.Warning : UiColors.TextMuted);
            ry += histH + 16f;

            // Daily Revenue Composition Bars
            float compH = (bodyY + bodyH - pad) - ry;
            _canvas.DrawRect(rx, ry, rw, compH, SubtleSurfaceBg);
            _canvas.DrawOutline(rx, ry, rw, compH, 1f, UiColors.Divider);
            _canvas.DrawText("KOMPOSISI OMZET HARIAN (%)", rx + 12f, ry + 9f, 0.16f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            double grossDenom = Math.Max(1.0, fin.EstDailyGrossRevenue);
            float profitFrac = fin.EstDailyGrossRevenue > 0 ? (float)Math.Max(0.0, fin.EstDailyNetProfit / grossDenom) : 0f;
            float restockFrac = fin.EstDailyGrossRevenue > 0 ? (float)(fin.EstDailyRestockCost / grossDenom) : 0f;
            float wageFrac = fin.EstDailyGrossRevenue > 0 ? (float)(fin.DailyWages / grossDenom) : 0f;
            float leaseFranchiseFrac = fin.EstDailyGrossRevenue > 0 ? (float)((fin.EstDailyFranchiseCut + fin.DailyLeaseAmortized) / grossDenom) : 0f;

            float barTopY = ry + 34f;
            const float barColGap = 16f;
            float halfBarW = (rw - 24f - barColGap) * 0.5f;
            DrawMiniStatBar(rx + 12f, barTopY, halfBarW, "PROFIT BERSIH", $"{Math.Round(profitFrac * 100f):0}%", profitFrac, netCol);
            DrawMiniStatBar(rx + 12f + halfBarW + barColGap, barTopY, halfBarW, "BIAYA RESTOK", $"{Math.Round(restockFrac * 100f):0}%", restockFrac, UiColors.CatConsumable);

            float barRow2Y = barTopY + 46f;
            DrawMiniStatBar(rx + 12f, barRow2Y, halfBarW, "GAJI KASIR", $"{Math.Round(wageFrac * 100f):0}%", wageFrac, UiColors.TextSecondary);
            DrawMiniStatBar(rx + 12f + halfBarW + barColGap, barRow2Y, halfBarW, "FRANCHISE & SEWA", $"{Math.Round(leaseFranchiseFrac * 100f):0}%", leaseFranchiseFrac, UiColors.Warning);

            _canvas.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(catalogPath));
            _canvas.FlushStaleSprites();
        }

        private void DrawFinancialTableRow(
            float x,
            float y,
            float w,
            float dayRightX,
            float cycleRightX,
            string label,
            string dayVal,
            string cycleVal,
            Color labelCol,
            Color valueCol)
        {
            _canvas.DrawText(label, x + 10f, y + 6f, 0.19f, labelCol, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(dayVal, dayRightX - 8f, y + 6f, 0.19f, valueCol, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawText(cycleVal, cycleRightX - 10f, y + 6f, 0.19f, valueCol, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawRect(x, y + 30f, w, 1f, UiColors.Divider);
        }

        private static string FormatSignedCash(long amount)
        {
            long abs = Math.Abs(amount);
            string formatted = InventoryPalette.Cash((int)Math.Min(int.MaxValue, abs));
            if (amount > 0) return $"+{formatted}";
            if (amount < 0) return $"-{formatted}";
            return "$0";
        }

        private static Color ResolveProfitColor(long profit, double marginPercent)
        {
            if (profit < 0) return UiColors.Accent;
            if (profit == 0) return UiColors.TextMuted;
            return marginPercent <= 15.0 ? UiColors.Warning : UiColors.Success;
        }

        // =========================================================================
        // SHARED DRAWING PRIMITIVES
        // =========================================================================

    }
}
