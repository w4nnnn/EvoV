using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Interiors;
using EvoV.Inventory;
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
        private void DrawBankScreen(float x, float y, float w, float h, PhoneState state, int bankBalance, int cashBalance)
        {
            DrawAppHeader(x, y, w, "MAZE BANK", string.Empty);

            float pad = 12f;
            float cardW = w - pad * 2f;
            float summaryY = y + 48f;
            float summaryH = 68f;

            UiKit.Card(
                _canvas,
                x + pad,
                summaryY,
                cardW,
                summaryH,
                new UiCardProps(background: UiColors.Surface, borderColor: UiColors.Success, borderThickness: 1.5f));

            _canvas.DrawText("SALDO REKENING BANK", x + pad + 12f, summaryY + 10f, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(InventoryPalette.Cash(bankBalance), x + pad + 12f, summaryY + 28f, 0.42f, UiColors.Success, Alignment.Left, Font.ChaletLondon);

            float ledgerTitleY = summaryY + summaryH + 14f;
            _canvas.DrawText("RIWAYAT TRANSAKSI BANK", x + pad, ledgerTitleY, 0.21f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            float listY = ledgerTitleY + 22f;
            float rowH = 42f;
            float gap = 5f;

            if (state.Transactions.Count == 0)
            {
                _canvas.DrawText(
                    "Belum ada transaksi tercatat.",
                    x + w * 0.5f,
                    listY + 60f,
                    0.24f,
                    UiColors.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                return;
            }

            int start = state.BankScrollOffset;
            int end = Math.Min(state.Transactions.Count, start + PhoneState.BankVisibleRows);
            for (int i = start; i < end; i++)
            {
                int visualIndex = i - start;
                float ry = listY + visualIndex * (rowH + gap);
                BankTransactionEntry tx = state.Transactions[i];

                UiKit.Card(
                    _canvas,
                    x + pad,
                    ry,
                    cardW,
                    rowH,
                    new UiCardProps(background: UiColors.SurfaceElevated, borderColor: UiColors.Divider, borderThickness: 1f));

                string title = _canvas.FitTextWithEllipsis(tx.Title, cardW - 96f, 0.23f, Font.ChaletLondon);
                _canvas.DrawText(title, x + pad + 8f, ry + 5f, 0.23f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

                _canvas.DrawText(tx.TimestampText, x + pad + 8f, ry + 23f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

                bool positive = tx.Delta >= 0;
                string amountText = (positive ? "+" : "-") + InventoryPalette.Cash(Math.Abs(tx.Delta));
                _canvas.DrawTextCenteredY(
                    amountText,
                    x + pad + cardW - 8f,
                    ry,
                    rowH,
                    0.24f,
                    positive ? UiColors.Success : UiColors.Accent,
                    Alignment.Right,
                    Font.ChaletLondon);
            }
        }

        private void DrawSettingsScreen(float x, float y, float w, float h, PhoneState state)
        {
            DrawAppHeader(x, y, w, "SETTINGS", "PREFERENSI");

            float pad = 12f;
            float rowW = w - pad * 2f;
            float rowH = 62f;
            float gap = 10f;
            float startY = y + 54f;

            DrawSettingRow(
                x + pad,
                startY,
                rowW,
                rowH,
                "Mode Senyap",
                "Matikan suara notifikasi SMS",
                state.Settings.SilentMode ? "ON" : "OFF",
                state.Settings.SilentMode ? UiColors.Warning : UiColors.TextMuted,
                state.SettingsSelectedIndex == 0);

            DrawSettingRow(
                x + pad,
                startY + (rowH + gap),
                rowW,
                rowH,
                "Mode Pesawat",
                "Tahan banner & suara SMS masuk",
                state.Settings.AirplaneMode ? "ON" : "OFF",
                state.Settings.AirplaneMode ? UiColors.Accent : UiColors.TextMuted,
                state.SettingsSelectedIndex == 1);

            DrawSettingRow(
                x + pad,
                startY + (rowH + gap) * 2f,
                rowW,
                rowH,
                "Wallpaper",
                "Warna latar layar smartphone",
                PhoneLabels.WallpaperName(state.Settings.Wallpaper),
                UiColors.Success,
                state.SettingsSelectedIndex == 2);

            DrawSettingRow(
                x + pad,
                startY + (rowH + gap) * 3f,
                rowW,
                rowH,
                "Nada Notifikasi",
                "Preview langsung saat diubah",
                PhoneLabels.ToneName(state.Settings.Tone),
                UiColors.TextSecondary,
                state.SettingsSelectedIndex == 3);
        }

        private void DrawSettingRow(
            float x,
            float y,
            float w,
            float h,
            string title,
            string subtitle,
            string valueText,
            Color valueColor,
            bool selected)
        {
            UiKit.Card(
                _canvas,
                x,
                y,
                w,
                h,
                new UiCardProps(
                    background: selected ? UiColors.SlotActive : UiColors.Surface,
                    borderColor: selected ? UiColors.Accent : UiColors.OutlineVariant,
                    borderThickness: selected ? 2f : 1f));

            _canvas.DrawText(title, x + 10f, y + 10f, 0.26f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(subtitle, x + 10f, y + 35f, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

            _canvas.DrawText(valueText, x + w - 10f, y + 12f, 0.24f, valueColor, Alignment.Right, Font.ChaletLondon);
        }

    }
}
