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
                    DrawMessageDetail(contentX, contentY, contentW, contentH, state, openMsg);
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

                case PhoneScreen.ContactsList:
                    DrawContactsScreen(contentX, contentY, contentW, contentH, state);
                    break;

                case PhoneScreen.ActiveCall:
                    DrawActiveCallScreen(contentX, contentY, contentW, contentH, state, nowMs);
                    break;

                case PhoneScreen.SmsCompose:
                    DrawSmsComposeScreen(contentX, contentY, contentW, contentH, state, nowMs);
                    break;
            }
        }

        private void DrawContactsScreen(float x, float y, float w, float h, PhoneState state)
        {
            const float headerH = 44f;
            _canvas.DrawRect(x, y, w, headerH, InventoryPalette.Surface);
            _canvas.DrawTextCenteredY("KONTAK NPC", x + 12f, y, headerH, 0.30f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(
                state.Contacts.Count.ToString(CultureInfo.InvariantCulture) + " tersimpan",
                x + w - 12f,
                y,
                headerH,
                0.22f,
                InventoryPalette.TextMuted,
                Alignment.Right,
                Font.ChaletLondon);
            _canvas.DrawRect(x, y + headerH - 1f, w, 1f, InventoryPalette.Divider);

            float listY = y + headerH + 8f;
            float footerH = 28f;
            float listH = h - headerH - footerH - 14f;

            if (state.Contacts.Count == 0)
            {
                _canvas.DrawText(
                    "Belum ada kontak NPC.",
                    x + w * 0.5f,
                    listY + listH * 0.38f,
                    0.26f,
                    InventoryPalette.TextSecondary,
                    Alignment.Center,
                    Font.ChaletLondon);
                _canvas.DrawText(
                    "Ajak akrab NPC [E] lalu pilih Simpan Kontak.",
                    x + w * 0.5f,
                    listY + listH * 0.48f,
                    0.21f,
                    InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
            else
            {
                const float rowH = 66f;
                const float rowGap = 6f;
                int start = state.ContactsScrollOffset;
                int end = Math.Min(state.Contacts.Count, start + PhoneState.ContactsVisibleRows);
                float curY = listY;

                for (int i = start; i < end; i++)
                {
                    PhoneNpcContact c = state.Contacts[i];
                    bool selected = i == state.ContactsSelectedIndex;
                    float rowX = x + 8f;
                    float rowW = w - 16f;

                    _canvas.DrawRect(rowX, curY, rowW, rowH, selected ? InventoryPalette.SlotActive : InventoryPalette.Surface);
                    _canvas.DrawOutline(rowX, curY, rowW, rowH, selected ? 1.5f : 1f, selected ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
                    if (selected)
                    {
                        _canvas.DrawRect(rowX, curY, 3f, rowH, InventoryPalette.Accent);
                    }

                    string nameLine = _canvas.FitTextWithEllipsis(
                        (c.Name ?? "Warga") + " - " + (c.Occupation ?? "Lokal"),
                        rowW - 72f,
                        0.25f,
                        Font.ChaletLondon);
                    _canvas.DrawText(nameLine, rowX + 10f, curY + 7f, 0.25f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

                    string trustSign = c.TrustScore > 0 ? "+" : string.Empty;
                    string trustStr = "T:" + trustSign + c.TrustScore.ToString(CultureInfo.InvariantCulture);
                    _canvas.DrawText(
                        trustStr,
                        rowX + rowW - 8f,
                        curY + 8f,
                        0.21f,
                        c.TrustScore >= 15 ? InventoryPalette.Success : InventoryPalette.TextMuted,
                        Alignment.Right,
                        Font.ChaletLondon);

                    string subLine = !string.IsNullOrWhiteSpace(c.MemorySummary)
                        ? _canvas.FitTextWithEllipsis(c.MemorySummary, rowW - 20f, 0.20f, Font.ChaletLondon)
                        : _canvas.FitTextWithEllipsis("Telp: " + (c.PhoneNumber ?? "555-0000"), rowW - 20f, 0.20f, Font.ChaletLondon);
                    _canvas.DrawText(subLine, rowX + 10f, curY + 34f, 0.20f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);

                    curY += rowH + rowGap;
                }
            }

            float footY = y + h - footerH;
            _canvas.DrawRect(x, footY, w, footerH, InventoryPalette.Surface);
            _canvas.DrawRect(x, footY, w, 1f, InventoryPalette.Divider);
            _canvas.DrawTextCenteredY(
                "ENTER Telp  |  M SMS  |  DEL Hapus",
                x + w * 0.5f,
                footY,
                footerH,
                0.19f,
                InventoryPalette.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private void DrawActiveCallScreen(float x, float y, float w, float h, PhoneState state, long nowMs)
        {
            PhoneNpcContact contact = state.FindContact(state.ActiveCallContactId);
            string contactName = contact != null && !string.IsNullOrWhiteSpace(contact.Name) ? contact.Name : "Kontak NPC";
            string occupation = contact != null && !string.IsNullOrWhiteSpace(contact.Occupation) ? contact.Occupation : "Warga";
            string phoneNum = contact != null && !string.IsNullOrWhiteSpace(contact.PhoneNumber) ? contact.PhoneNumber : "555-0000";

            const float headerH = 66f;
            _canvas.DrawRect(x, y, w, headerH, InventoryPalette.Surface);
            _canvas.DrawRect(x, y + headerH - 1f, w, 1f, InventoryPalette.Divider);

            string fittedName = _canvas.FitTextWithEllipsis(contactName, w - 24f, 0.32f, Font.ChaletLondon);
            _canvas.DrawText(fittedName, x + 12f, y + 10f, 0.32f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
            string sub = _canvas.FitTextWithEllipsis(occupation + "  |  " + phoneNum, w - 24f, 0.19f, Font.ChaletLondon);
            _canvas.DrawText(sub, x + 12f, y + 38f, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);

            // Status pill
            float statusY = y + headerH + 10f;
            float pad = 12f;
            float cardW = w - pad * 2f;
            const float statusH = 30f;

            string statusText;
            Color statusColor;
            switch (state.ActiveCallPhase)
            {
                case PhoneCallPhase.Ringing:
                    int dots = (int)((nowMs / 400L) % 4L);
                    statusText = "MEMANGGIL" + new string('.', dots);
                    statusColor = InventoryPalette.Warning;
                    break;
                case PhoneCallPhase.Connected:
                    long sec = Math.Max(0L, (nowMs - state.ActiveCallConnectedMs) / 1000L);
                    long mm = sec / 60L;
                    long ss = sec % 60L;
                    statusText = string.Format(CultureInfo.InvariantCulture, "TERSAMBUNG  {0:00}:{1:00}", mm, ss);
                    statusColor = InventoryPalette.Success;
                    break;
                case PhoneCallPhase.Busy:
                    statusText = "TIDAK DIANGKAT";
                    statusColor = InventoryPalette.Accent;
                    break;
                default:
                    statusText = "PANGGILAN BERAKHIR";
                    statusColor = InventoryPalette.TextMuted;
                    break;
            }

            _canvas.DrawRect(x + pad, statusY, cardW, statusH, InventoryPalette.SurfaceElevated);
            _canvas.DrawOutline(x + pad, statusY, cardW, statusH, 1f, statusColor);
            _canvas.DrawTextCenteredY(statusText, x + w * 0.5f, statusY, statusH, 0.23f, statusColor, Alignment.Center, Font.ChaletLondon);

            // Transcript box
            float boxY = statusY + statusH + 10f;
            const float footerH = 26f;
            float actionsH = state.ActiveCallPhase == PhoneCallPhase.Connected
                ? (state.IsTypingInput ? 88f : 126f)
                : 46f;
            float boxH = Math.Max(110f, h - (boxY - y) - actionsH - footerH - 18f);

            _canvas.DrawRect(x + pad, boxY, cardW, boxH, InventoryPalette.Surface);
            _canvas.DrawOutline(x + pad, boxY, cardW, boxH, 1f, InventoryPalette.OutlineVariant);

            float textY = boxY + 10f;
            if (!string.IsNullOrWhiteSpace(state.ActiveCallLastPlayerLine))
            {
                string youLine = _canvas.FitTextWithEllipsis("Kamu: " + state.ActiveCallLastPlayerLine, cardW - 20f, 0.21f, Font.ChaletLondon);
                _canvas.DrawText(youLine, x + pad + 10f, textY, 0.21f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
                textY += 24f;
            }

            string npcBody;
            Color npcColor = InventoryPalette.Text;
            if (state.ActiveCallWaitingAi)
            {
                int wDots = (int)((nowMs / 350L) % 4L);
                npcBody = contactName + " sedang berbicara" + new string('.', wDots);
                npcColor = InventoryPalette.TextSecondary;
            }
            else if (!string.IsNullOrWhiteSpace(state.ActiveCallLastNpcLine))
            {
                npcBody = state.ActiveCallLastNpcLine;
            }
            else if (state.ActiveCallPhase == PhoneCallPhase.Ringing)
            {
                npcBody = "Menunggu " + contactName + " mengangkat telepon...";
                npcColor = InventoryPalette.TextSecondary;
            }
            else
            {
                npcBody = "Sambungan siap.";
                npcColor = InventoryPalette.TextSecondary;
            }

            _canvas.DrawWrappedText(npcBody, x + pad + 10f, textY, cardW - 20f, 0.24f, npcColor, Alignment.Left, Font.ChaletLondon);

            // Bottom action area
            float actionY = boxY + boxH + 10f;
            if (state.ActiveCallPhase == PhoneCallPhase.Connected)
            {
                if (state.IsTypingInput)
                {
                    _canvas.DrawText("KATAKAN DI TELEPON:", x + pad, actionY, 0.19f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);
                    float inputY = actionY + 20f;
                    float inputH = 56f;
                    _canvas.DrawRect(x + pad, inputY, cardW, inputH, InventoryPalette.SlotActive);
                    _canvas.DrawOutline(x + pad, inputY, cardW, inputH, 1.5f, InventoryPalette.Accent);

                    bool blink = ((nowMs / 450L) % 2L) == 0L;
                    string display = (state.InputBuffer ?? string.Empty) + (blink ? "_" : string.Empty);
                    _canvas.DrawWrappedText(display, x + pad + 8f, inputY + 8f, cardW - 16f, 0.23f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
                }
                else
                {
                    string meetLabel = state.ActiveCallMeetRequested
                        ? "Ajak Ketemu (Sedang OTW)"
                        : "Ajak Ketemu di Sini";
                    DrawCallActionButton(x + pad, actionY, cardW, 34f, meetLabel, state.ActiveCallActionIndex == 0, InventoryPalette.Success);
                    DrawCallActionButton(x + pad, actionY + 40f, cardW, 34f, "Ketik Obrolan Telepon", state.ActiveCallActionIndex == 1, InventoryPalette.Accent);
                    DrawCallActionButton(x + pad, actionY + 80f, cardW, 34f, "Tutup Telepon", state.ActiveCallActionIndex == 2, InventoryPalette.Warning);
                }
            }
            else
            {
                DrawCallActionButton(x + pad, actionY, cardW, 36f, "Kembali ke Kontak", true, InventoryPalette.Accent);
            }

            float footY = y + h - footerH;
            _canvas.DrawRect(x, footY, w, footerH, InventoryPalette.Surface);
            _canvas.DrawRect(x, footY, w, 1f, InventoryPalette.Divider);
            string footHint = state.IsTypingInput
                ? "ENTER Kirim  |  ESC Batal"
                : "ENTER Pilih  |  ESC Tutup Telp";
            _canvas.DrawTextCenteredY(footHint, x + w * 0.5f, footY, footerH, 0.19f, InventoryPalette.TextMuted, Alignment.Center, Font.ChaletLondon);
        }

        private void DrawCallActionButton(float x, float y, float w, float h, string label, bool selected, Color accentColor)
        {
            _canvas.DrawRect(x, y, w, h, selected ? InventoryPalette.SlotActive : InventoryPalette.Surface);
            _canvas.DrawOutline(x, y, w, h, selected ? 1.5f : 1f, selected ? accentColor : InventoryPalette.OutlineVariant);
            if (selected)
            {
                _canvas.DrawRect(x, y, 4f, h, accentColor);
            }

            _canvas.DrawTextCenteredY(
                label,
                x + 12f,
                y,
                h,
                0.23f,
                selected ? InventoryPalette.Text : InventoryPalette.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);
        }

        private void DrawSmsComposeScreen(float x, float y, float w, float h, PhoneState state, long nowMs)
        {
            PhoneNpcContact contact = state.FindContact(state.SmsComposeContactId);
            string targetName = contact != null && !string.IsNullOrWhiteSpace(contact.Name) ? contact.Name : "Kontak";
            string targetNum = contact != null && !string.IsNullOrWhiteSpace(contact.PhoneNumber) ? contact.PhoneNumber : string.Empty;

            DrawAppHeader(x, y, w, "KIRIM SMS", targetNum);

            float pad = 12f;
            float cardW = w - pad * 2f;
            float curY = y + 52f;

            _canvas.DrawText("KEPADA: " + _canvas.FitTextWithEllipsis(targetName, cardW - 64f, 0.23f, Font.ChaletLondon),
                x + pad, curY, 0.23f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
            curY += 26f;

            PhoneMessage latest = state.GetLatestMessageForContact(state.SmsComposeContactId);
            if (latest != null)
            {
                const float prevH = 92f;
                _canvas.DrawRect(x + pad, curY, cardW, prevH, InventoryPalette.Surface);
                _canvas.DrawOutline(x + pad, curY, cardW, prevH, 1f, InventoryPalette.Divider);
                string prevHeader = _canvas.FitTextWithEllipsis(latest.Sender + " (" + latest.TimestampText + ")", cardW - 16f, 0.19f, Font.ChaletLondon);
                _canvas.DrawText(prevHeader, x + pad + 8f, curY + 6f, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
                string prevBody = _canvas.FitTextWithEllipsis(latest.Body, cardW - 16f, 0.21f, Font.ChaletLondon);
                _canvas.DrawWrappedText(prevBody, x + pad + 8f, curY + 26f, cardW - 16f, 0.21f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
                curY += prevH + 12f;
            }

            string lenText = (state.InputBuffer != null ? state.InputBuffer.Length : 0).ToString(CultureInfo.InvariantCulture)
                + "/" + PhoneState.MaxInputLength.ToString(CultureInfo.InvariantCulture);
            _canvas.DrawText("PESAN KAMU:", x + pad, curY, 0.20f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(lenText, x + pad + cardW, curY, 0.19f, InventoryPalette.TextMuted, Alignment.Right, Font.ChaletLondon);
            curY += 22f;

            const float footerH = 26f;
            float inputH = Math.Max(90f, h - (curY - y) - footerH - 14f);
            _canvas.DrawRect(x + pad, curY, cardW, inputH, InventoryPalette.SlotActive);
            _canvas.DrawOutline(x + pad, curY, cardW, inputH, 1.5f, InventoryPalette.Accent);

            bool blink = ((nowMs / 450L) % 2L) == 0L;
            string display = (state.InputBuffer ?? string.Empty) + (blink ? "_" : string.Empty);
            _canvas.DrawWrappedText(display, x + pad + 10f, curY + 10f, cardW - 20f, 0.24f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

            float footY = y + h - footerH;
            _canvas.DrawRect(x, footY, w, footerH, InventoryPalette.Surface);
            _canvas.DrawRect(x, footY, w, 1f, InventoryPalette.Divider);
            _canvas.DrawTextCenteredY(
                "ENTER Kirim SMS  |  ESC Batal",
                x + w * 0.5f,
                footY,
                footerH,
                0.19f,
                InventoryPalette.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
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

            DrawHomeGridTile(
                4,
                cols,
                x + padX,
                gridY,
                tileSize,
                colGap,
                rowGap,
                labelH,
                "Kontak",
                "NPC",
                InventoryPalette.Matcha,
                state.Contacts.Count > 0 ? state.Contacts.Count.ToString(CultureInfo.InvariantCulture) : null,
                state.HomeSelectedIndex == (int)PhoneAppId.Contacts);

            // Compact selected-app status strip at bottom of home screen
            float cardX = x + 14f;
            float cardW = w - 28f;
            float infoY = y + h - 64f;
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
                case PhoneAppId.Contacts:
                    selectedTitle = "KONTAK NPC";
                    selectedSummary = state.Contacts.Count > 0
                        ? $"{state.Contacts.Count} kenalan tersimpan (Enter: panggil)"
                        : "Ajak akrab NPC lalu simpan kontaknya";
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

            // Inner colored icon badge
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
            DrawAppHeader(x, y, w, "MESSAGES", string.Empty);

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

        private void DrawMessageDetail(float x, float y, float w, float h, PhoneState state, PhoneMessage msg)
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

            bool canReply = state != null && state.FindContactForMessage(msg) != null;
            float footerH = canReply ? 26f : 0f;
            float bodyBoxH = msg.HasWaypoint ? h - 142f - footerH : h - 72f - footerH;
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
                float btnY = cardY + bodyBoxH + 10f;
                float btnH = 54f;
                float cardX = x + pad;

                // Two-row Hot Pink location attachment card
                _canvas.DrawRect(cardX, btnY, cardW, btnH, InventoryPalette.Accent);

                // Top row: category label on left + dark [ENTER] keycap pill on right
                _canvas.DrawText(
                    "LOKASI GPS",
                    cardX + 12f,
                    btnY + 7f,
                    0.18f,
                    InventoryPalette.OnAccent,
                    Alignment.Left,
                    Font.ChaletLondon);

                const float pillW = 58f;
                const float pillH = 18f;
                float pillX = cardX + cardW - pillW - 10f;
                float pillY = btnY + 6f;
                _canvas.DrawRect(pillX, pillY, pillW, pillH, InventoryPalette.BgSolid);
                _canvas.DrawTextCenteredY(
                    "ENTER",
                    pillX + pillW * 0.5f,
                    pillY,
                    pillH,
                    0.16f,
                    InventoryPalette.Accent,
                    Alignment.Center,
                    Font.ChaletLondon);

                // Bottom row: full readable location name
                string locationName = string.IsNullOrWhiteSpace(msg.WaypointLabel)
                    ? "Tandai Waypoint GPS"
                    : msg.WaypointLabel.Trim();
                string fitted = _canvas.FitTextWithEllipsis(locationName, cardW - 24f, 0.24f, Font.ChaletLondon);
                _canvas.DrawText(
                    fitted,
                    cardX + 12f,
                    btnY + 27f,
                    0.24f,
                    InventoryPalette.OnAccent,
                    Alignment.Left,
                    Font.ChaletLondon);
            }

            if (canReply)
            {
                float footY = y + h - footerH;
                _canvas.DrawRect(x, footY, w, footerH, InventoryPalette.Surface);
                _canvas.DrawRect(x, footY, w, 1f, InventoryPalette.Divider);
                _canvas.DrawTextCenteredY(
                    msg.HasWaypoint ? "ENTER GPS  |  R Balas SMS  |  ESC" : "R Balas SMS  |  DEL Hapus  |  ESC",
                    x + w * 0.5f,
                    footY,
                    footerH,
                    0.19f,
                    InventoryPalette.Accent,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
        }

        private void DrawBankScreen(float x, float y, float w, float h, PhoneState state, int bankBalance, int cashBalance)
        {
            DrawAppHeader(x, y, w, "MAZE BANK", string.Empty);

            float pad = 12f;
            float cardW = w - pad * 2f;
            float summaryY = y + 48f;
            float summaryH = 68f;

            _canvas.DrawRect(x + pad, summaryY, cardW, summaryH, InventoryPalette.Surface);
            _canvas.DrawOutline(x + pad, summaryY, cardW, summaryH, 1.5f, InventoryPalette.Success);

            _canvas.DrawText("SALDO REKENING BANK", x + pad + 12f, summaryY + 10f, 0.20f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(InventoryPalette.Cash(bankBalance), x + pad + 12f, summaryY + 28f, 0.42f, InventoryPalette.Success, Alignment.Left, Font.ChaletLondon);

            float ledgerTitleY = summaryY + summaryH + 14f;
            _canvas.DrawText("RIWAYAT TRANSAKSI BANK", x + pad, ledgerTitleY, 0.21f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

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

                _canvas.DrawText(tx.TimestampText, x + pad + 8f, ry + 23f, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);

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
