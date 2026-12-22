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
    /// <summary>
    /// Zero-GC 2D smartphone overlay rendered in the bottom-right corner using EvoV's
    /// Matcha Noir &amp; Hot Pink palette. Compatible with both Enhanced and Legacy editions.
    /// </summary>
    internal sealed class PhoneUi
    {
        private const float PhoneWidth = 304f;
        private const float PhoneHeight = 548f;
        private const float MarginRight = 36f;
        private const float MarginBottom = 34f;
        private const float Bezel = 10f;
        private const float StatusBarHeight = 28f;

        private const float BannerWidth = 320f;
        private const float BannerHeight = 76f;

        private static readonly Color BezelColor = Color.FromArgb(245, 11, 14, 12);
        private static readonly Color BezelOutline = Color.FromArgb(230, 68, 89, 73);
        private static readonly Color SpeakerColor = Color.FromArgb(200, 48, 60, 52);
        private static readonly Color StatusBarBg = Color.FromArgb(220, 10, 13, 11);

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();

        public void Draw(
            PhoneState state,
            long nowMs,
            string clockText,
            string dayText,
            int bankBalance,
            int cashBalance,
            PropertyService propertyService = null)
        {
            if (state == null)
            {
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);

            PhoneIncomingBanner banner = state.GetActiveBanner(nowMs);
            if (banner != null)
            {
                DrawIncomingBanner(screenW, banner);
            }

            if (!state.IsVisuallyVisible(nowMs))
            {
                return;
            }

            float slide = state.GetSlideProgress(nowMs);
            float x = screenW - PhoneWidth - MarginRight;
            float targetY = 1080f - PhoneHeight - MarginBottom;
            float y = targetY + (1f - slide) * (PhoneHeight + MarginBottom + 28f);

            DrawPhoneShell(x, y, state, clockText);

            float contentX = x + Bezel;
            float contentY = y + Bezel + StatusBarHeight;
            float contentW = PhoneWidth - Bezel * 2f;
            float contentH = PhoneHeight - Bezel * 2f - StatusBarHeight;

            switch (state.CurrentScreen)
            {
                case PhoneScreen.Home:
                    DrawHomeScreen(contentX, contentY, contentW, contentH, state, clockText, dayText, bankBalance, cashBalance, propertyService);
                    break;

                case PhoneScreen.MessagesInbox:
                    DrawMessagesInbox(contentX, contentY, contentW, contentH, state);
                    break;

                case PhoneScreen.MessageDetail:
                    PhoneMessage openMsg = state.GetOpenMessage();
                    DrawMessageDetail(contentX, contentY, contentW, contentH, openMsg);
                    break;

                case PhoneScreen.Bank:
                    DrawBankScreen(contentX, contentY, contentW, contentH, state, bankBalance, cashBalance);
                    break;

                case PhoneScreen.Settings:
                    DrawSettingsScreen(contentX, contentY, contentW, contentH, state);
                    break;

                case PhoneScreen.PropertyList:
                    DrawPropertyListScreen(contentX, contentY, contentW, contentH, state, propertyService);
                    break;

                case PhoneScreen.PropertyDetail:
                    DrawPropertyDetailScreen(contentX, contentY, contentW, contentH, state, propertyService);
                    break;
            }
        }

        private void DrawPhoneShell(float x, float y, PhoneState state, string clockText)
        {
            // Outer drop shadow + bezel
            _canvas.DrawRect(x + 5f, y + 6f, PhoneWidth, PhoneHeight, Color.FromArgb(110, 0, 0, 0));
            _canvas.DrawRect(x, y, PhoneWidth, PhoneHeight, BezelColor);
            _canvas.DrawOutline(x, y, PhoneWidth, PhoneHeight, 2f, BezelOutline);

            // Top speaker notch
            _canvas.DrawRect(x + (PhoneWidth - 64f) * 0.5f, y + 3f, 64f, 4f, SpeakerColor);

            float innerX = x + Bezel;
            float innerY = y + Bezel;
            float innerW = PhoneWidth - Bezel * 2f;
            float innerH = PhoneHeight - Bezel * 2f;

            // Screen wallpaper background
            _canvas.DrawRect(innerX, innerY, innerW, innerH, GetWallpaperColor(state.Settings.Wallpaper));
            _canvas.DrawOutline(innerX, innerY, innerW, innerH, 1f, InventoryPalette.Divider);

            // Status bar
            _canvas.DrawRect(innerX, innerY, innerW, StatusBarHeight, StatusBarBg);
            _canvas.DrawTextCenteredY(
                clockText ?? "--:--",
                innerX + 10f,
                innerY,
                StatusBarHeight,
                0.24f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletLondon);

            string statusFlags = state.Settings.AirplaneMode
                ? "AIRPLANE"
                : (state.Settings.SilentMode ? "SILENT | 4G" : "4G");
            Color statusColor = state.Settings.AirplaneMode
                ? InventoryPalette.Accent
                : (state.Settings.SilentMode ? InventoryPalette.Warning : InventoryPalette.Success);

            _canvas.DrawTextCenteredY(
                statusFlags + "  100%",
                innerX + innerW - 10f,
                innerY,
                StatusBarHeight,
                0.22f,
                statusColor,
                Alignment.Right,
                Font.ChaletLondon);

            _canvas.DrawRect(innerX, innerY + StatusBarHeight - 1f, innerW, 1f, InventoryPalette.Divider);
        }

        private void DrawHomeScreen(
            float x,
            float y,
            float w,
            float h,
            PhoneState state,
            string clockText,
            string dayText,
            int bankBalance,
            int cashBalance,
            PropertyService propertyService)
        {
            // Big clock & day header
            _canvas.DrawText(
                clockText ?? "--:--",
                x + w * 0.5f,
                y + 18f,
                0.68f,
                InventoryPalette.Text,
                Alignment.Center,
                Font.ChaletLondon);
            _canvas.DrawText(
                (dayText ?? "Los Santos") + "  |  EvoV Mobile",
                x + w * 0.5f,
                y + 66f,
                0.24f,
                InventoryPalette.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);

            // 3-column smartphone app grid
            const int cols = PhoneState.HomeGridColumns;
            const float padX = 16f;
            const float colGap = 12f;
            const float rowGap = 14f;
            const float labelH = 22f;
            float tileSize = (w - padX * 2f - colGap * (cols - 1)) / cols;
            float gridY = y + 108f;

            int unread = state.UnreadCount;
            int activeProps = propertyService != null
                ? propertyService.GetOwnedCount() + propertyService.GetRentedCount()
                : 0;

            DrawHomeGridTile(
                0,
                cols,
                x + padX,
                gridY,
                tileSize,
                colGap,
                rowGap,
                labelH,
                "Messages",
                "SMS",
                InventoryPalette.Accent,
                unread > 0 ? unread.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.Messages);

            DrawHomeGridTile(
                1,
                cols,
                x + padX,
                gridY,
                tileSize,
                colGap,
                rowGap,
                labelH,
                "Maze Bank",
                "$",
                InventoryPalette.Success,
                null,
                state.HomeSelectedIndex == (int)PhoneAppId.Bank);

            DrawHomeGridTile(
                2,
                cols,
                x + padX,
                gridY,
                tileSize,
                colGap,
                rowGap,
                labelH,
                "Settings",
                "CFG",
                InventoryPalette.Outline,
                null,
                state.HomeSelectedIndex == (int)PhoneAppId.Settings);

            DrawHomeGridTile(
                3,
                cols,
                x + padX,
                gridY,
                tileSize,
                colGap,
                rowGap,
                labelH,
                "Dynasty 8",
                "D8",
                InventoryPalette.Warning,
                activeProps > 0 ? activeProps.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.Property);

            // Compact selected-app status strip above wallet bar
            float cardX = x + 14f;
            float cardW = w - 28f;
            float infoY = y + h - 120f;
            string selectedTitle;
            string selectedSummary;
            switch ((PhoneAppId)state.HomeSelectedIndex)
            {
                case PhoneAppId.Messages:
                    selectedTitle = "MESSAGES";
                    selectedSummary = unread > 0 ? $"{unread} pesan belum dibaca" : $"{state.Messages.Count} pesan tersimpan";
                    break;
                case PhoneAppId.Bank:
                    selectedTitle = "MAZE BANK";
                    selectedSummary = $"{state.Transactions.Count} riwayat transaksi tercatat";
                    break;
                case PhoneAppId.Property:
                    selectedTitle = "DYNASTY 8";
                    selectedSummary = propertyService != null && activeProps > 0
                        ? $"{propertyService.GetOwnedCount()} milik  |  {propertyService.GetRentedCount()} sewa aktif"
                        : "Survei, sewa & beli properti Los Santos";
                    break;
                default:
                    selectedTitle = "SETTINGS";
                    selectedSummary = BuildSettingsSummary(state.Settings);
                    break;
            }

            _canvas.DrawRect(cardX, infoY, cardW, 48f, InventoryPalette.Surface);
            _canvas.DrawOutline(cardX, infoY, cardW, 48f, 1f, InventoryPalette.OutlineVariant);
            _canvas.DrawText(
                selectedTitle,
                cardX + 10f,
                infoY + 6f,
                0.21f,
                InventoryPalette.Accent,
                Alignment.Left,
                Font.ChaletLondon);
            string fittedInfo = _canvas.FitTextWithEllipsis(selectedSummary, cardW - 20f, 0.22f, Font.ChaletLondon);
            _canvas.DrawText(
                fittedInfo,
                cardX + 10f,
                infoY + 24f,
                0.22f,
                InventoryPalette.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);

            // Bottom quick-status wallet strip
            float stripY = y + h - 62f;
            _canvas.DrawRect(cardX, stripY, cardW, 48f, Color.FromArgb(195, 14, 18, 15));
            _canvas.DrawOutline(cardX, stripY, cardW, 48f, 1f, InventoryPalette.Divider);
            _canvas.DrawText(
                "DOMPET CEPAT",
                cardX + 10f,
                stripY + 6f,
                0.20f,
                InventoryPalette.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);
            _canvas.DrawText(
                $"Bank {InventoryPalette.Cash(bankBalance)}   |   Cash {InventoryPalette.Cash(cashBalance)}",
                cardX + 10f,
                stripY + 23f,
                0.24f,
                InventoryPalette.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);
        }

        private void DrawHomeGridTile(
            int index,
            int cols,
            float gridX,
            float gridY,
            float tileSize,
            float colGap,
            float rowGap,
            float labelH,
            string label,
            string iconText,
            Color iconAccent,
            string badgeText,
            bool selected)
        {
            int col = index % cols;
            int row = index / cols;
            float tx = gridX + col * (tileSize + colGap);
            float ty = gridY + row * (tileSize + labelH + rowGap);

            Color bg = selected ? InventoryPalette.SlotActive : InventoryPalette.Surface;
            Color border = selected ? InventoryPalette.Accent : InventoryPalette.OutlineVariant;

            _canvas.DrawRect(tx, ty, tileSize, tileSize, bg);
            _canvas.DrawOutline(tx, ty, tileSize, tileSize, selected ? 2f : 1f, border);

            // Inner accent frame for smartphone app-icon depth
            float innerPad = 10f;
            float innerSize = tileSize - innerPad * 2f;
            _canvas.DrawRect(tx + innerPad, ty + innerPad, innerSize, innerSize, Color.FromArgb(225, 15, 21, 17));
            _canvas.DrawOutline(tx + innerPad, ty + innerPad, innerSize, innerSize, 1.5f, iconAccent);

            _canvas.DrawTextCenteredY(
                iconText,
                tx + tileSize * 0.5f,
                ty,
                tileSize,
                0.32f,
                iconAccent,
                Alignment.Center,
                Font.ChaletLondon);

            if (!string.IsNullOrEmpty(badgeText))
            {
                float badgeW = 24f;
                float badgeH = 20f;
                float bx = tx + tileSize - badgeW + 3f;
                float by = ty - 5f;
                _canvas.DrawRect(bx, by, badgeW, badgeH, InventoryPalette.Accent);
                _canvas.DrawTextCenteredY(
                    badgeText,
                    bx + badgeW * 0.5f,
                    by,
                    badgeH,
                    0.21f,
                    InventoryPalette.OnAccent,
                    Alignment.Center,
                    Font.ChaletLondon);
            }

            string fittedLabel = _canvas.FitTextWithEllipsis(label, tileSize + 8f, 0.21f, Font.ChaletLondon);
            _canvas.DrawText(
                fittedLabel,
                tx + tileSize * 0.5f,
                ty + tileSize + 5f,
                0.21f,
                selected ? InventoryPalette.Text : InventoryPalette.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private void DrawMessagesInbox(float x, float y, float w, float h, PhoneState state)
        {
            DrawAppHeader(x, y, w, "MESSAGES", state.UnreadCount > 0 ? $"{state.UnreadCount} baru" : $"{state.Messages.Count}/{PhoneState.MaxMessages}");

            float listY = y + 48f;
            float pad = 10f;
            float rowW = w - pad * 2f;
            float rowH = 74f;
            float gap = 8f;

            if (state.Messages.Count == 0)
            {
                _canvas.DrawText(
                    "Belum ada pesan masuk.",
                    x + w * 0.5f,
                    listY + 120f,
                    0.26f,
                    InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                return;
            }

            int start = state.MessagesScrollOffset;
            int end = Math.Min(state.Messages.Count, start + PhoneState.MessagesVisibleRows);
            for (int i = start; i < end; i++)
            {
                int visualIndex = i - start;
                float ry = listY + visualIndex * (rowH + gap);
                PhoneMessage msg = state.Messages[i];
                bool selected = i == state.MessagesSelectedIndex;

                _canvas.DrawRect(x + pad, ry, rowW, rowH, selected ? InventoryPalette.SlotActive : InventoryPalette.Surface);
                _canvas.DrawOutline(x + pad, ry, rowW, rowH, selected ? 2f : 1f, selected ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);

                float textLeft = x + pad + 10f;
                if (!msg.IsRead)
                {
                    _canvas.DrawRect(textLeft, ry + 14f, 7f, 7f, InventoryPalette.Accent);
                    textLeft += 13f;
                }

                string sender = _canvas.FitTextWithEllipsis(msg.Sender, rowW - 80f, 0.26f, Font.ChaletLondon);
                _canvas.DrawText(sender, textLeft, ry + 8f, 0.26f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(msg.TimestampText, x + pad + rowW - 10f, ry + 10f, 0.21f, InventoryPalette.TextMuted, Alignment.Right, Font.ChaletLondon);

                string preview = _canvas.FitTextWithEllipsis(msg.Body, rowW - 22f, 0.22f, Font.ChaletLondon);
                _canvas.DrawText(preview, x + pad + 10f, ry + 36f, 0.22f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

                if (msg.HasWaypoint)
                {
                    _canvas.DrawText("GPS", x + pad + rowW - 10f, ry + 54f, 0.19f, InventoryPalette.Success, Alignment.Right, Font.ChaletLondon);
                }
            }
        }

        private void DrawMessageDetail(float x, float y, float w, float h, PhoneMessage msg)
        {
            DrawAppHeader(x, y, w, msg != null ? msg.Sender : "PESAN", msg != null ? msg.TimestampText : string.Empty);

            float pad = 12f;
            float cardY = y + 52f;
            float cardW = w - pad * 2f;

            if (msg == null)
            {
                _canvas.DrawText("Pesan tidak ditemukan.", x + w * 0.5f, cardY + 80f, 0.26f, InventoryPalette.TextMuted, Alignment.Center, Font.ChaletLondon);
                return;
            }

            float bodyBoxH = msg.HasWaypoint ? h - 132f : h - 72f;
            _canvas.DrawRect(x + pad, cardY, cardW, bodyBoxH, InventoryPalette.Surface);
            _canvas.DrawOutline(x + pad, cardY, cardW, bodyBoxH, 1f, InventoryPalette.OutlineVariant);
            _canvas.DrawWrappedText(
                msg.Body,
                x + pad + 12f,
                cardY + 12f,
                cardW - 24f,
                0.26f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletLondon);

            if (msg.HasWaypoint)
            {
                float btnY = cardY + bodyBoxH + 12f;
                float btnH = 44f;
                _canvas.DrawRect(x + pad, btnY, cardW, btnH, InventoryPalette.Accent);
                string wpLabel = string.IsNullOrWhiteSpace(msg.WaypointLabel)
                    ? "ENTER: TANDAI WAYPOINT GPS"
                    : "ENTER: GPS -> " + msg.WaypointLabel.ToUpperInvariant();
                string fitted = _canvas.FitTextWithEllipsis(wpLabel, cardW - 16f, 0.24f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(
                    fitted,
                    x + pad + cardW * 0.5f,
                    btnY,
                    btnH,
                    0.24f,
                    InventoryPalette.OnAccent,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
        }

        private void DrawBankScreen(float x, float y, float w, float h, PhoneState state, int bankBalance, int cashBalance)
        {
            DrawAppHeader(x, y, w, "MAZE BANK", "READ-ONLY");

            float pad = 12f;
            float cardW = w - pad * 2f;
            float summaryY = y + 48f;
            float summaryH = 104f;

            _canvas.DrawRect(x + pad, summaryY, cardW, summaryH, InventoryPalette.Surface);
            _canvas.DrawOutline(x + pad, summaryY, cardW, summaryH, 1.5f, InventoryPalette.Success);

            _canvas.DrawText("SALDO REKENING BANK", x + pad + 12f, summaryY + 8f, 0.20f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(InventoryPalette.Cash(bankBalance), x + pad + 12f, summaryY + 26f, 0.42f, InventoryPalette.Success, Alignment.Left, Font.ChaletLondon);

            _canvas.DrawRect(x + pad + 12f, summaryY + 62f, cardW - 24f, 1f, InventoryPalette.Divider);
            _canvas.DrawText("Cash di Dompet:", x + pad + 12f, summaryY + 70f, 0.22f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(InventoryPalette.Cash(cashBalance), x + pad + cardW - 12f, summaryY + 70f, 0.24f, InventoryPalette.Text, Alignment.Right, Font.ChaletLondon);

            float noteY = summaryY + summaryH + 6f;
            _canvas.DrawText(
                "Setor & tarik tunai hanya melalui ATM / Bank",
                x + w * 0.5f,
                noteY,
                0.20f,
                InventoryPalette.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);

            float ledgerTitleY = noteY + 22f;
            _canvas.DrawText("RIWAYAT TRANSAKSI", x + pad, ledgerTitleY, 0.21f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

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
                    InventoryPalette.TextMuted,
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

                _canvas.DrawRect(x + pad, ry, cardW, rowH, InventoryPalette.SurfaceElevated);
                _canvas.DrawOutline(x + pad, ry, cardW, rowH, 1f, InventoryPalette.Divider);

                string title = _canvas.FitTextWithEllipsis(tx.Title, cardW - 96f, 0.23f, Font.ChaletLondon);
                _canvas.DrawText(title, x + pad + 8f, ry + 5f, 0.23f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

                string meta = (tx.IsBankAccount ? "Bank" : "Cash") + " | " + tx.TimestampText;
                _canvas.DrawText(meta, x + pad + 8f, ry + 23f, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);

                bool positive = tx.Delta >= 0;
                string amountText = (positive ? "+" : "-") + InventoryPalette.Cash(Math.Abs(tx.Delta));
                _canvas.DrawTextCenteredY(
                    amountText,
                    x + pad + cardW - 8f,
                    ry,
                    rowH,
                    0.24f,
                    positive ? InventoryPalette.Success : InventoryPalette.Accent,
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
                state.Settings.SilentMode ? InventoryPalette.Warning : InventoryPalette.TextMuted,
                state.SettingsSelectedIndex == 0);

            DrawSettingRow(
                x + pad,
                startY + (rowH + gap),
                rowW,
                rowH,
                "Mode Pesawat",
                "Tahan banner & suara SMS masuk",
                state.Settings.AirplaneMode ? "ON" : "OFF",
                state.Settings.AirplaneMode ? InventoryPalette.Accent : InventoryPalette.TextMuted,
                state.SettingsSelectedIndex == 1);

            DrawSettingRow(
                x + pad,
                startY + (rowH + gap) * 2f,
                rowW,
                rowH,
                "Wallpaper",
                "Warna latar layar smartphone",
                PhoneLabels.WallpaperName(state.Settings.Wallpaper),
                InventoryPalette.Success,
                state.SettingsSelectedIndex == 2);

            DrawSettingRow(
                x + pad,
                startY + (rowH + gap) * 3f,
                rowW,
                rowH,
                "Nada Notifikasi",
                "Preview langsung saat diubah",
                PhoneLabels.ToneName(state.Settings.Tone),
                InventoryPalette.TextSecondary,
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
            _canvas.DrawRect(x, y, w, h, selected ? InventoryPalette.SlotActive : InventoryPalette.Surface);
            _canvas.DrawOutline(x, y, w, h, selected ? 2f : 1f, selected ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);

            _canvas.DrawText(title, x + 10f, y + 10f, 0.26f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(subtitle, x + 10f, y + 35f, 0.20f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);

            _canvas.DrawText(valueText, x + w - 10f, y + 12f, 0.24f, valueColor, Alignment.Right, Font.ChaletLondon);
        }

        private void DrawPropertyListScreen(float x, float y, float w, float h, PhoneState state, PropertyService propertyService)
        {
            IReadOnlyList<InteriorSpec> properties = InteriorCatalog.GetManagedProperties();
            int owned = propertyService?.GetOwnedCount() ?? 0;
            int rented = propertyService?.GetRentedCount() ?? 0;
            DrawAppHeader(x, y, w, "DYNASTY 8", $"{owned}M / {rented}S");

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

                string tierLine = $"{PropertyLabels.TierName(prop.PropertyTier)}  |  Stash {prop.StashMaxSlots} / {prop.StashMaxWeightKg:0}kg";
                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(tierLine, rowW - 18f, 0.20f, Font.ChaletLondon),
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
                prop != null ? PropertyLabels.TierName(prop.PropertyTier).ToUpperInvariant() : "DETAIL");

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

            // Property info summary card
            float infoH = 196f;
            _canvas.DrawRect(x + pad, cardY, cardW, infoH, InventoryPalette.Surface);
            _canvas.DrawOutline(x + pad, cardY, cardW, infoH, 1.5f, GetPropertyStatusColor(status));

            _canvas.DrawWrappedText(
                prop.Name,
                x + pad + 10f,
                cardY + 10f,
                cardW - 20f,
                0.26f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletLondon);

            string statusText;
            if (status == PropertyAccessStatus.Owned)
            {
                statusText = "Status: MILIK PERMANEN";
            }
            else if (status == PropertyAccessStatus.Rented && rec != null)
            {
                statusText = "Status: SEWA (" + PropertyLabels.FormatRemainingTime(rec.RemainingRentMs) + ")";
            }
            else if (status == PropertyAccessStatus.Viewing)
            {
                statusText = "Status: MODE SURVEI (Fitur nonaktif)";
            }
            else
            {
                statusText = "Status: TERKUNCI";
            }

            _canvas.DrawText(statusText, x + pad + 10f, cardY + 56f, 0.22f, GetPropertyStatusColor(status), Alignment.Left, Font.ChaletLondon);
            _canvas.DrawRect(x + pad + 10f, cardY + 80f, cardW - 20f, 1f, InventoryPalette.Divider);

            _canvas.DrawText($"Kapasitas Stash: {prop.StashMaxSlots} slot / {prop.StashMaxWeightKg:0} kg", x + pad + 10f, cardY + 89f, 0.21f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText($"Tipe Akses: {PropertyLabels.AccessModeTag(prop.PropertyAccessMode)}", x + pad + 10f, cardY + 112f, 0.21f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            string rentText = prop.CanRent
                ? $"Sewa: {InventoryPalette.Cash(prop.RentPrice)} / {prop.RentDurationInGameDays} hari"
                : "Sewa: Tidak tersedia";
            string buyText = prop.CanBuy
                ? $"Beli: {InventoryPalette.Cash(prop.BuyPrice)}"
                : "Beli: Tidak tersedia (Sewa saja)";

            _canvas.DrawText(rentText, x + pad + 10f, cardY + 138f, 0.21f, prop.CanRent ? InventoryPalette.Warning : InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(buyText, x + pad + 10f, cardY + 161f, 0.21f, prop.CanBuy ? InventoryPalette.Success : InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);

            // 3 Action buttons
            float btnY = cardY + infoH + 14f;
            float btnH = 44f;
            float btnGap = 10f;

            string btn0Label = status == PropertyAccessStatus.Owned || status == PropertyAccessStatus.Rented
                ? "TANDAI GPS LOKASI"
                : (status == PropertyAccessStatus.Viewing ? "GPS SURVEI (AKTIF)" : "CEK TEMPAT (SURVEI)");
            DrawPropertyActionButton(x + pad, btnY, cardW, btnH, btn0Label, enabled: true, selected: state.PropertyDetailActionIndex == 0, InventoryPalette.Warning);

            bool canRentNow = prop.CanRent && status != PropertyAccessStatus.Owned;
            string btn1Label = !canRentNow
                ? (status == PropertyAccessStatus.Owned ? "SUDAH DIMILIKI" : "SEWA TIDAK TERSEDIA")
                : (status == PropertyAccessStatus.Rented
                    ? $"PERPANJANG ({InventoryPalette.Cash(prop.RentPrice)})"
                    : $"SEWA ({InventoryPalette.Cash(prop.RentPrice)} / {prop.RentDurationInGameDays}h)");
            DrawPropertyActionButton(x + pad, btnY + (btnH + btnGap), cardW, btnH, btn1Label, enabled: canRentNow, selected: state.PropertyDetailActionIndex == 1, InventoryPalette.Accent);

            bool canBuyNow = prop.CanBuy && status != PropertyAccessStatus.Owned;
            string btn2Label = status == PropertyAccessStatus.Owned
                ? "SUDAH DIMILIKI"
                : (canBuyNow ? $"BELI PERMANEN ({InventoryPalette.Cash(prop.BuyPrice)})" : "HANYA UNTUK SEWA");
            DrawPropertyActionButton(x + pad, btnY + (btnH + btnGap) * 2f, cardW, btnH, btn2Label, enabled: canBuyNow, selected: state.PropertyDetailActionIndex == 2, InventoryPalette.Success);
        }

        private void DrawPropertyActionButton(
            float x,
            float y,
            float w,
            float h,
            string label,
            bool enabled,
            bool selected,
            Color accentColor)
        {
            Color bg = selected
                ? (enabled ? accentColor : InventoryPalette.SurfaceElevated)
                : InventoryPalette.Surface;
            Color border = selected
                ? (enabled ? InventoryPalette.Text : InventoryPalette.Outline)
                : (enabled ? accentColor : InventoryPalette.Divider);
            Color textColor = selected && enabled
                ? InventoryPalette.OnAccent
                : (enabled ? InventoryPalette.Text : InventoryPalette.TextMuted);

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

        private void DrawAppHeader(float x, float y, float w, string title, string rightTag)
        {
            const float headerH = 40f;
            _canvas.DrawRect(x, y, w, headerH, Color.FromArgb(225, 16, 22, 18));
            _canvas.DrawRect(x, y + headerH - 1f, w, 1f, InventoryPalette.Divider);

            _canvas.DrawTextCenteredY(title, x + 12f, y, headerH, 0.28f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
            if (!string.IsNullOrEmpty(rightTag))
            {
                _canvas.DrawTextCenteredY(rightTag, x + w - 12f, y, headerH, 0.21f, InventoryPalette.Accent, Alignment.Right, Font.ChaletLondon);
            }
        }

        private void DrawIncomingBanner(float screenW, PhoneIncomingBanner banner)
        {
            float bx = screenW - BannerWidth - MarginRight;
            float by = 1080f - BannerHeight - MarginBottom;

            _canvas.DrawRect(bx, by, BannerWidth, BannerHeight, Color.FromArgb(232, 16, 20, 17));
            _canvas.DrawOutline(bx, by, BannerWidth, BannerHeight, 1.5f, InventoryPalette.Accent);
            _canvas.DrawRect(bx, by, 5f, BannerHeight, InventoryPalette.Accent);

            _canvas.DrawText("SMS BARU", bx + 14f, by + 7f, 0.20f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);
            string sender = _canvas.FitTextWithEllipsis(banner.Sender, BannerWidth - 110f, 0.24f, Font.ChaletLondon);
            _canvas.DrawText(sender, bx + 84f, by + 6f, 0.24f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

            string preview = _canvas.FitTextWithEllipsis(banner.Preview, BannerWidth - 26f, 0.23f, Font.ChaletLondon);
            _canvas.DrawText(preview, bx + 14f, by + 32f, 0.23f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            _canvas.DrawText("Tekan P untuk membuka HP", bx + 14f, by + 54f, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
        }

        private static string BuildSettingsSummary(PhoneSettings settings)
        {
            if (settings == null)
            {
                return "Normal";
            }

            if (settings.AirplaneMode)
            {
                return "Airplane ON  |  " + PhoneLabels.WallpaperName(settings.Wallpaper);
            }

            if (settings.SilentMode)
            {
                return "Silent ON  |  " + PhoneLabels.WallpaperName(settings.Wallpaper);
            }

            return "Normal  |  " + PhoneLabels.WallpaperName(settings.Wallpaper);
        }

        private static Color GetWallpaperColor(PhoneWallpaperId wallpaper)
        {
            switch (wallpaper)
            {
                case PhoneWallpaperId.MidnightPink:
                    return Color.FromArgb(236, 26, 16, 24);
                case PhoneWallpaperId.CarbonSlate:
                    return Color.FromArgb(236, 17, 21, 27);
                case PhoneWallpaperId.DeepMoss:
                    return Color.FromArgb(236, 14, 24, 18);
                default:
                    return Color.FromArgb(236, 16, 20, 17);
            }
        }
    }
}
