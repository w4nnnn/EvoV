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
        private void DrawMessagesInbox(float x, float y, float w, float h, PhoneState state)
        {
            IReadOnlyList<PhoneMessageThread> threads = state.GetMessageThreads();
            string headerTag = state.UnreadCount > 0
                ? state.UnreadCount.ToString(CultureInfo.InvariantCulture) + " BARU"
                : (threads.Count > 0 ? threads.Count.ToString(CultureInfo.InvariantCulture) + " CHAT" : string.Empty);

            DrawAppHeader(x, y, w, "MESSAGES", headerTag);

            const float headerH = 44f;
            const float footerH = 22f;
            float listY = y + headerH;
            float listH = h - headerH - footerH;

            // Subtle dark list backdrop for crisp contrast over wallpaper grid
            _canvas.DrawRect(x, listY, w, listH, Color.FromArgb(160, 11, 15, 13));

            if (threads.Count == 0)
            {
                _canvas.DrawText(
                    "Belum ada pesan masuk.",
                    x + w * 0.5f,
                    listY + 124f,
                    0.25f,
                    InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
                DrawMessagesFooter(x, y + h - footerH, w, footerH, "[ESC] Kembali");
                return;
            }

            const float rowH = 68f;
            int start = Math.Max(0, Math.Min(state.MessagesScrollOffset, Math.Max(0, threads.Count - 1)));
            int end = Math.Min(threads.Count, start + PhoneState.MessagesVisibleRows);

            for (int i = start; i < end; i++)
            {
                int visualIndex = i - start;
                float ry = listY + visualIndex * rowH;
                PhoneMessageThread thread = threads[i];
                PhoneMessage latest = thread.LatestMessage;
                bool selected = i == state.MessagesSelectedIndex;
                bool hasUnread = thread.UnreadCount > 0;

                if (selected)
                {
                    _canvas.DrawRect(x, ry, w, rowH, InventoryPalette.SlotActive);
                    _canvas.DrawRect(x, ry, 3f, rowH, InventoryPalette.Accent);
                }

                // Subtle 1px divider aligned with text column (modern flat list)
                if (i < end - 1 && !selected)
                {
                    _canvas.DrawRect(x + 58f, ry + rowH - 1f, w - 70f, 1f, InventoryPalette.Divider);
                }

                // Left initials avatar badge (Matcha for contacts, obsidian slate for system/service)
                const float avatarSize = 36f;
                float avatarX = x + 12f;
                float avatarY = ry + (rowH - avatarSize) * 0.5f;
                Color avatarBg = thread.IsContact
                    ? Color.FromArgb(232, 28, 48, 32)
                    : Color.FromArgb(232, 26, 31, 36);
                Color avatarBorder = selected
                    ? InventoryPalette.Accent
                    : (thread.IsContact ? InventoryPalette.Matcha : InventoryPalette.OutlineVariant);
                Color initialsCol = thread.IsContact ? InventoryPalette.Text : InventoryPalette.TextSecondary;

                _canvas.DrawRect(avatarX, avatarY, avatarSize, avatarSize, avatarBg);
                _canvas.DrawOutline(avatarX, avatarY, avatarSize, avatarSize, 1f, avatarBorder);
                _canvas.DrawTextCenteredY(
                    thread.Initials,
                    avatarX + avatarSize * 0.5f,
                    avatarY,
                    avatarSize,
                    0.25f,
                    initialsCol,
                    Alignment.Center,
                    Font.ChaletLondon);

                float textX = x + 58f;
                float rightEdge = x + w - 12f;

                // Top line: sender name + timestamp
                string timeText = latest != null ? latest.TimestampText : string.Empty;
                Color timeCol = hasUnread ? InventoryPalette.Accent : InventoryPalette.TextMuted;
                _canvas.DrawText(timeText, rightEdge, ry + 12f, 0.19f, timeCol, Alignment.Right, Font.ChaletLondon);

                string sender = _canvas.FitTextWithEllipsis(thread.DisplayName, rightEdge - textX - 46f, 0.25f, Font.ChaletLondon);
                Color senderCol = (hasUnread || selected) ? InventoryPalette.Text : Color.FromArgb(232, 212, 224, 214);
                _canvas.DrawText(sender, textX, ry + 10f, 0.25f, senderCol, Alignment.Left, Font.ChaletLondon);

                // Right-side badge on bottom line: unread count pill or GPS indicator
                float badgeReserve = 4f;
                if (hasUnread)
                {
                    string countText = thread.UnreadCount > 9
                        ? "9+"
                        : thread.UnreadCount.ToString(CultureInfo.InvariantCulture);
                    float pillW = countText.Length > 1 ? 24f : 18f;
                    const float pillH = 16f;
                    float pillX = rightEdge - pillW;
                    float pillY = ry + 38f;
                    _canvas.DrawRect(pillX, pillY, pillW, pillH, InventoryPalette.Accent);
                    _canvas.DrawTextCenteredY(
                        countText,
                        pillX + pillW * 0.5f,
                        pillY,
                        pillH,
                        0.17f,
                        InventoryPalette.OnAccent,
                        Alignment.Center,
                        Font.ChaletLondon);
                    badgeReserve = pillW + 8f;
                }
                else if (thread.HasWaypoint)
                {
                    _canvas.DrawText("GPS", rightEdge, ry + 38f, 0.18f, InventoryPalette.Success, Alignment.Right, Font.ChaletLondon);
                    badgeReserve = 30f;
                }

                // Bottom line: latest message preview (prefixed with "Kamu: " if outgoing)
                string rawBody = latest != null ? latest.Body : string.Empty;
                string previewSource = PhoneState.IsOutgoingMessage(latest)
                    ? ("Kamu: " + rawBody)
                    : rawBody;
                string preview = _canvas.FitTextWithEllipsis(previewSource, rightEdge - textX - badgeReserve, 0.21f, Font.ChaletLondon);
                Color previewCol = hasUnread ? InventoryPalette.Text : InventoryPalette.TextSecondary;
                _canvas.DrawText(preview, textX, ry + 37f, 0.21f, previewCol, Alignment.Left, Font.ChaletLondon);
            }

            // Sleek scrollbar indicator when thread list overflows viewport
            if (threads.Count > PhoneState.MessagesVisibleRows)
            {
                float trackY = listY + 6f;
                float trackH = listH - 12f;
                float thumbH = Math.Max(26f, trackH * ((float)PhoneState.MessagesVisibleRows / threads.Count));
                int maxScroll = Math.Max(1, threads.Count - PhoneState.MessagesVisibleRows);
                float ratio = (float)start / maxScroll;
                float thumbY = trackY + (trackH - thumbH) * ratio;
                _canvas.DrawRect(x + w - 4f, trackY, 2f, trackH, Color.FromArgb(65, 134, 156, 137));
                _canvas.DrawRect(x + w - 4f, thumbY, 2f, thumbH, InventoryPalette.Accent);
            }

            DrawMessagesFooter(x, y + h - footerH, w, footerH, "[ENTER] Buka  |  [DEL] Hapus");
        }

        private void DrawMessageDetail(float x, float y, float w, float h, PhoneState state, PhoneMessage msg, long nowMs)
        {
            PhoneNpcContact linkedContact = (state != null && msg != null) ? state.FindContactForMessage(msg) : null;
            string headerTitle = linkedContact != null
                ? linkedContact.Name
                : (msg != null ? PhoneState.NormalizeSenderName(msg.Sender) : "PESAN");
            string headerTag = linkedContact != null
                ? (!string.IsNullOrWhiteSpace(linkedContact.PhoneNumber) ? linkedContact.PhoneNumber : (msg != null ? msg.TimestampText : string.Empty))
                : (msg != null ? msg.TimestampText : string.Empty);

            DrawAppHeader(x, y, w, headerTitle, headerTag);

            float pad = 10f;
            float cardY = y + 46f;
            float cardW = w - pad * 2f;

            if (msg == null)
            {
                _canvas.DrawText("Pesan tidak ditemukan.", x + w * 0.5f, cardY + 80f, 0.26f, InventoryPalette.TextMuted, Alignment.Center, Font.ChaletLondon);
                return;
            }

            PhoneMessage wpMsg = state != null ? state.GetThreadWaypointMessage(msg) : (msg.HasWaypoint ? msg : null);
            bool hasWaypoint = wpMsg != null && wpMsg.HasWaypoint;
            bool canReply = linkedContact != null;

            const float footerH = 22f;
            float inputBarH = canReply ? 48f : 0f;
            float waypointH = hasWaypoint ? 60f : 0f;
            float areaH = h - 48f - inputBarH - footerH - waypointH - (canReply ? 8f : 4f);

            DrawChatThread(x + pad, cardY, cardW, areaH, state, msg);

            if (hasWaypoint)
            {
                float btnY = cardY + areaH + 6f;
                const float btnH = 52f;
                float cardX = x + pad;

                _canvas.DrawRect(cardX, btnY, cardW, btnH, InventoryPalette.Accent);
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

                string locationName = string.IsNullOrWhiteSpace(wpMsg.WaypointLabel)
                    ? "Tandai Waypoint GPS"
                    : wpMsg.WaypointLabel.Trim();
                string fitted = _canvas.FitTextWithEllipsis(locationName, cardW - 24f, 0.23f, Font.ChaletLondon);
                _canvas.DrawText(
                    fitted,
                    cardX + 12f,
                    btnY + 26f,
                    0.23f,
                    InventoryPalette.OnAccent,
                    Alignment.Left,
                    Font.ChaletLondon);
            }

            if (canReply)
            {
                float inputY = y + h - footerH - inputBarH - 4f;
                float inputX = x + pad;
                _canvas.DrawRect(inputX, inputY, cardW, inputBarH, InventoryPalette.SlotActive);
                _canvas.DrawOutline(inputX, inputY, cardW, inputBarH, 1.5f, InventoryPalette.Accent);

                string rawInput = state.InputBuffer ?? string.Empty;
                bool blink = ((nowMs / 450L) % 2L) == 0L;
                string cursor = blink ? "_" : string.Empty;

                if (rawInput.Length == 0)
                {
                    _canvas.DrawTextCenteredY(
                        "Ketik balasan..." + cursor,
                        inputX + 10f,
                        inputY,
                        inputBarH,
                        0.22f,
                        InventoryPalette.TextMuted,
                        Alignment.Left,
                        Font.ChaletLondon);
                }
                else
                {
                    string display = rawInput.Length > 72 ? "..." + rawInput.Substring(rawInput.Length - 69) : rawInput;
                    _canvas.DrawWrappedText(
                        display + cursor,
                        inputX + 10f,
                        inputY + 7f,
                        cardW - 52f,
                        0.21f,
                        InventoryPalette.Text,
                        Alignment.Left,
                        Font.ChaletLondon);
                }

                string lenText = rawInput.Length.ToString(CultureInfo.InvariantCulture) + "/" + PhoneState.MaxInputLength.ToString(CultureInfo.InvariantCulture);
                _canvas.DrawText(
                    lenText,
                    inputX + cardW - 8f,
                    inputY + inputBarH - 16f,
                    0.16f,
                    InventoryPalette.TextMuted,
                    Alignment.Right,
                    Font.ChaletLondon);

                DrawMessagesFooter(
                    x,
                    y + h - footerH,
                    w,
                    footerH,
                    hasWaypoint ? "[ENTER] Kirim / GPS  |  [ESC] Kembali" : "[ENTER] Kirim  |  [ESC] Kembali");
            }
            else
            {
                DrawMessagesFooter(
                    x,
                    y + h - footerH,
                    w,
                    footerH,
                    hasWaypoint ? "[ENTER] GPS  |  [DEL] Hapus  |  [ESC] Kembali" : "[DEL] Hapus  |  [ESC] Kembali");
            }
        }

        private void DrawChatThread(float x, float y, float w, float h, PhoneState state, PhoneMessage openMsg)
        {
            _canvas.DrawRect(x, y, w, h, Color.FromArgb(175, 10, 14, 12));
            _canvas.DrawOutline(x, y, w, h, 1f, InventoryPalette.Divider);

            if (state != null)
            {
                state.FillThreadMessages(openMsg, _threadBuffer, 10);
            }
            else
            {
                _threadBuffer.Clear();
                if (openMsg != null)
                {
                    _threadBuffer.Add(openMsg);
                }
            }

            // Render from bottom up so newest chat bubbles sit at the bottom like modern messaging apps
            const float innerPad = 8f;
            const float bubbleGap = 8f;
            float maxBubbleW = w - innerPad * 2f - 24f;
            float cursorBottom = y + h - innerPad;

            for (int i = 0; i < _threadBuffer.Count; i++)
            {
                PhoneMessage m = _threadBuffer[i];
                bool isOutgoing = PhoneState.IsOutgoingMessage(m);

                string body = string.IsNullOrWhiteSpace(m.Body) ? "..." : m.Body.Trim();
                int estCharsPerLine = 26;
                int estLines = Math.Max(1, Math.Min(6, (body.Length + estCharsPerLine - 1) / estCharsPerLine));
                float bubbleH = 26f + estLines * 17f;
                float bubbleY = cursorBottom - bubbleH;
                if (bubbleY < y + innerPad)
                {
                    if (i == 0)
                    {
                        bubbleY = y + innerPad;
                        bubbleH = Math.Max(48f, cursorBottom - bubbleY);
                    }
                    else
                    {
                        break;
                    }
                }

                float bubbleX = isOutgoing ? (x + w - innerPad - maxBubbleW) : (x + innerPad);
                Color bubbleBg = isOutgoing
                    ? Color.FromArgb(232, 52, 20, 38)
                    : Color.FromArgb(232, 22, 30, 25);
                Color accentBar = isOutgoing ? InventoryPalette.Accent : InventoryPalette.Matcha;
                Color borderCol = isOutgoing
                    ? Color.FromArgb(165, 255, 75, 136)
                    : InventoryPalette.OutlineVariant;

                _canvas.DrawRect(bubbleX, bubbleY, maxBubbleW, bubbleH, bubbleBg);
                _canvas.DrawOutline(bubbleX, bubbleY, maxBubbleW, bubbleH, 1f, borderCol);

                if (isOutgoing)
                {
                    _canvas.DrawRect(bubbleX + maxBubbleW - 3f, bubbleY, 3f, bubbleH, accentBar);
                }
                else
                {
                    _canvas.DrawRect(bubbleX, bubbleY, 3f, bubbleH, accentBar);
                }

                string label = isOutgoing ? "Kamu" : PhoneState.NormalizeSenderName(m.Sender);
                string headerLeft = _canvas.FitTextWithEllipsis(label, maxBubbleW - 56f, 0.18f, Font.ChaletLondon);
                _canvas.DrawText(headerLeft, bubbleX + 9f, bubbleY + 5f, 0.18f, accentBar, Alignment.Left, Font.ChaletLondon);
                if (!string.IsNullOrEmpty(m.TimestampText))
                {
                    _canvas.DrawText(m.TimestampText, bubbleX + maxBubbleW - 9f, bubbleY + 5f, 0.17f, InventoryPalette.TextMuted, Alignment.Right, Font.ChaletLondon);
                }

                string clippedBody = body.Length > 180 ? body.Substring(0, 177) + "..." : body;
                _canvas.DrawWrappedText(
                    clippedBody,
                    bubbleX + 9f,
                    bubbleY + 21f,
                    maxBubbleW - 18f,
                    0.22f,
                    InventoryPalette.Text,
                    Alignment.Left,
                    Font.ChaletLondon);

                cursorBottom = bubbleY - bubbleGap;
            }
        }

        private void DrawMessagesFooter(float x, float y, float w, float h, string hintText)
        {
            _canvas.DrawRect(x, y, w, h, Color.FromArgb(232, 14, 19, 16));
            _canvas.DrawRect(x, y, w, 1f, InventoryPalette.Divider);
            _canvas.DrawTextCenteredY(
                hintText,
                x + w * 0.5f,
                y,
                h,
                0.18f,
                InventoryPalette.TextMuted,
                Alignment.Center,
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

            DrawMessagesFooter(x, y + h - footerH, w, footerH, "ENTER Kirim SMS  |  ESC Batal");
        }
    }
}
