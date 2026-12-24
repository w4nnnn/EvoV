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

        private void DrawMessageDetail(float x, float y, float w, float h, PhoneState state, PhoneMessage msg, long nowMs)
        {
            PhoneNpcContact linkedContact = (state != null && msg != null) ? state.FindContactForMessage(msg) : null;
            string headerTitle = linkedContact != null
                ? linkedContact.Name
                : (msg != null ? msg.Sender : "PESAN");
            string headerTag = linkedContact != null
                ? (linkedContact.PhoneNumber ?? (msg != null ? msg.TimestampText : string.Empty))
                : (msg != null ? msg.TimestampText : string.Empty);

            DrawAppHeader(x, y, w, headerTitle, headerTag);

            float pad = 12f;
            float cardY = y + 48f;
            float cardW = w - pad * 2f;

            if (msg == null)
            {
                _canvas.DrawText("Pesan tidak ditemukan.", x + w * 0.5f, cardY + 80f, 0.26f, InventoryPalette.TextMuted, Alignment.Center, Font.ChaletLondon);
                return;
            }

            bool canReply = linkedContact != null;
            float inputBarH = canReply ? 48f : 0f;
            float footerH = canReply ? 22f : 0f;
            float waypointH = msg.HasWaypoint ? 62f : 0f;
            float areaH = h - 54f - inputBarH - footerH - waypointH - (canReply ? 6f : 0f);

            bool isContactThread = state != null && !string.IsNullOrWhiteSpace(msg.ContactId);
            if (isContactThread)
            {
                DrawContactChatThread(x + pad, cardY, cardW, areaH, state, msg);
            }
            else
            {
                _canvas.DrawRect(x + pad, cardY, cardW, areaH, InventoryPalette.Surface);
                _canvas.DrawOutline(x + pad, cardY, cardW, areaH, 1f, InventoryPalette.OutlineVariant);
                _canvas.DrawRect(x + pad, cardY, 3f, areaH, InventoryPalette.Accent);
                _canvas.DrawWrappedText(
                    msg.Body,
                    x + pad + 14f,
                    cardY + 12f,
                    cardW - 26f,
                    0.25f,
                    InventoryPalette.Text,
                    Alignment.Left,
                    Font.ChaletLondon);
            }

            if (msg.HasWaypoint)
            {
                float btnY = cardY + areaH + 8f;
                float btnH = 54f;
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

                float footY = y + h - footerH;
                _canvas.DrawRect(x, footY, w, footerH, Color.FromArgb(232, 14, 19, 16));
                _canvas.DrawRect(x, footY, w, 1f, InventoryPalette.Divider);
                _canvas.DrawTextCenteredY(
                    msg.HasWaypoint ? "[ENTER] Kirim / GPS  |  [ESC] Kembali" : "[ENTER] Kirim  |  [ESC] Kembali",
                    x + w * 0.5f,
                    footY,
                    footerH,
                    0.18f,
                    InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
        }

        private void DrawContactChatThread(float x, float y, float w, float h, PhoneState state, PhoneMessage openMsg)
        {
            _canvas.DrawRect(x, y, w, h, Color.FromArgb(165, 10, 14, 12));
            _canvas.DrawOutline(x, y, w, h, 1f, InventoryPalette.Divider);

            // Collect thread messages for this ContactId (state.Messages is newest-first)
            _threadBuffer.Clear();
            IReadOnlyList<PhoneMessage> all = state.Messages;
            for (int i = 0; i < all.Count && _threadBuffer.Count < 8; i++)
            {
                PhoneMessage candidate = all[i];
                if (candidate != null && string.Equals(candidate.ContactId, openMsg.ContactId, StringComparison.OrdinalIgnoreCase))
                {
                    _threadBuffer.Add(candidate);
                }
            }

            if (_threadBuffer.Count == 0)
            {
                _threadBuffer.Add(openMsg);
            }

            // Render from bottom up so newest chat bubbles sit at the bottom like modern messaging apps
            const float innerPad = 8f;
            const float bubbleGap = 8f;
            float maxBubbleW = w - innerPad * 2f - 28f;
            float cursorBottom = y + h - innerPad;

            for (int i = 0; i < _threadBuffer.Count; i++)
            {
                PhoneMessage m = _threadBuffer[i];
                bool isOutgoing = !string.IsNullOrEmpty(m.Sender) &&
                    m.Sender.StartsWith("Kamu -> ", StringComparison.OrdinalIgnoreCase);

                string body = string.IsNullOrWhiteSpace(m.Body) ? "..." : m.Body.Trim();
                int estCharsPerLine = 26;
                int estLines = Math.Max(1, Math.Min(5, (body.Length + estCharsPerLine - 1) / estCharsPerLine));
                float bubbleH = 26f + estLines * 17f;
                float bubbleY = cursorBottom - bubbleH;
                if (bubbleY < y + innerPad)
                {
                    break;
                }

                float bubbleX = isOutgoing ? (x + w - innerPad - maxBubbleW) : (x + innerPad);
                Color bubbleBg = isOutgoing
                    ? Color.FromArgb(230, 56, 22, 42)
                    : Color.FromArgb(230, 22, 30, 25);
                Color accentBar = isOutgoing ? InventoryPalette.Accent : InventoryPalette.Matcha;
                Color borderCol = isOutgoing
                    ? Color.FromArgb(180, 236, 72, 153)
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

                string label = isOutgoing ? "Kamu" : (string.IsNullOrWhiteSpace(m.Sender) ? "Kontak" : m.Sender);
                string headerLeft = _canvas.FitTextWithEllipsis(label, maxBubbleW - 58f, 0.18f, Font.ChaletLondon);
                _canvas.DrawText(headerLeft, bubbleX + 9f, bubbleY + 5f, 0.18f, accentBar, Alignment.Left, Font.ChaletLondon);
                if (!string.IsNullOrEmpty(m.TimestampText))
                {
                    _canvas.DrawText(m.TimestampText, bubbleX + maxBubbleW - 9f, bubbleY + 5f, 0.17f, InventoryPalette.TextMuted, Alignment.Right, Font.ChaletLondon);
                }

                string clippedBody = body.Length > 140 ? body.Substring(0, 137) + "..." : body;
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

    }
}
