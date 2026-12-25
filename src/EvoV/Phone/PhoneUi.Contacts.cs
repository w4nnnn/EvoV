using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Interiors;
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
        private void DrawContactsScreen(float x, float y, float w, float h, PhoneState state)
        {
            const float headerH = 44f;
            _canvas.DrawRect(x, y, w, headerH, UiColors.Surface);
            _canvas.DrawTextCenteredY("KONTAK NPC", x + 12f, y, headerH, 0.30f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(
                state.Contacts.Count.ToString(CultureInfo.InvariantCulture) + " tersimpan",
                x + w - 12f,
                y,
                headerH,
                0.22f,
                UiColors.TextMuted,
                Alignment.Right,
                Font.ChaletLondon);
            UiKit.Divider(_canvas, x, y + headerH - 1f, w, 1f, UiColors.Divider);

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
                    UiColors.TextSecondary,
                    Alignment.Center,
                    Font.ChaletLondon);
                _canvas.DrawText(
                    "Ajak akrab NPC [E] lalu pilih Simpan Kontak.",
                    x + w * 0.5f,
                    listY + listH * 0.48f,
                    0.21f,
                    UiColors.TextMuted,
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

                    UiKit.Card(
                        _canvas,
                        rowX,
                        curY,
                        rowW,
                        rowH,
                        new UiCardProps(
                            background: selected ? UiColors.SlotActive : UiColors.Surface,
                            borderColor: selected ? UiColors.Accent : UiColors.OutlineVariant,
                            borderThickness: selected ? 1.5f : 1f,
                            leftAccentColor: selected ? UiColors.Accent : (Color?)null,
                            leftAccentWidth: selected ? 3f : 0f));

                    string relBadge = string.Empty;
                    if (c.RelationshipStage == 2) relBadge = "[PACAR] ";
                    else if (c.RelationshipStage == 1) relBadge = "[PDKT] ";

                    string nameLine = _canvas.FitTextWithEllipsis(
                        relBadge + (c.Name ?? "Warga") + " - " + (c.Occupation ?? "Lokal"),
                        rowW - 92f,
                        0.25f,
                        Font.ChaletLondon);
                    _canvas.DrawText(
                        nameLine,
                        rowX + 10f,
                        curY + 7f,
                        0.25f,
                        c.RelationshipStage == 2 ? Color.FromArgb(255, 255, 160, 195) : UiColors.Text,
                        Alignment.Left,
                        Font.ChaletLondon);

                    string trustSign = c.TrustScore > 0 ? "+" : string.Empty;
                    string trustStr = c.AffectionScore > 0
                        ? "T:" + trustSign + c.TrustScore.ToString(CultureInfo.InvariantCulture) + " A:" + c.AffectionScore.ToString(CultureInfo.InvariantCulture)
                        : "T:" + trustSign + c.TrustScore.ToString(CultureInfo.InvariantCulture);
                    _canvas.DrawText(
                        trustStr,
                        rowX + rowW - 8f,
                        curY + 8f,
                        0.20f,
                        c.RelationshipStage == 2
                            ? Color.FromArgb(255, 255, 160, 195)
                            : (c.TrustScore >= 15 ? UiColors.Success : UiColors.TextMuted),
                        Alignment.Right,
                        Font.ChaletLondon);

                    string subLine = !string.IsNullOrWhiteSpace(c.MemorySummary)
                        ? _canvas.FitTextWithEllipsis(c.MemorySummary, rowW - 20f, 0.20f, Font.ChaletLondon)
                        : _canvas.FitTextWithEllipsis("Telp: " + (c.PhoneNumber ?? "555-0000"), rowW - 20f, 0.20f, Font.ChaletLondon);
                    _canvas.DrawText(subLine, rowX + 10f, curY + 34f, 0.20f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

                    curY += rowH + rowGap;
                }
            }

            float footY = y + h - footerH;
            _canvas.DrawRect(x, footY, w, footerH, UiColors.Surface);
            UiKit.Divider(_canvas, x, footY, w, 1f, UiColors.Divider);
            _canvas.DrawTextCenteredY(
                "ENTER Telp  |  M SMS  |  DEL Hapus",
                x + w * 0.5f,
                footY,
                footerH,
                0.19f,
                UiColors.TextMuted,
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
            _canvas.DrawRect(x, y, w, headerH, UiColors.Surface);
            UiKit.Divider(_canvas, x, y + headerH - 1f, w, 1f, UiColors.Divider);

            string fittedName = _canvas.FitTextWithEllipsis(contactName, w - 24f, 0.32f, Font.ChaletLondon);
            _canvas.DrawText(fittedName, x + 12f, y + 10f, 0.32f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
            string sub = _canvas.FitTextWithEllipsis(occupation + "  |  " + phoneNum, w - 24f, 0.19f, Font.ChaletLondon);
            _canvas.DrawText(sub, x + 12f, y + 38f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);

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
                    statusColor = UiColors.Warning;
                    break;
                case PhoneCallPhase.Connected:
                    long sec = Math.Max(0L, (nowMs - state.ActiveCallConnectedMs) / 1000L);
                    long mm = sec / 60L;
                    long ss = sec % 60L;
                    statusText = string.Format(CultureInfo.InvariantCulture, "TERSAMBUNG  {0:00}:{1:00}", mm, ss);
                    statusColor = UiColors.Success;
                    break;
                case PhoneCallPhase.Busy:
                    statusText = "TIDAK DIANGKAT";
                    statusColor = UiColors.Accent;
                    break;
                default:
                    statusText = "PANGGILAN BERAKHIR";
                    statusColor = UiColors.TextMuted;
                    break;
            }

            UiKit.Badge(
                _canvas,
                x + pad,
                statusY,
                cardW,
                statusH,
                statusText,
                new UiBadgeProps(
                    background: UiColors.SurfaceElevated,
                    textColor: statusColor,
                    borderColor: statusColor,
                    outlineThickness: 1f,
                    textScale: 0.23f));

            // Transcript box
            float boxY = statusY + statusH + 10f;
            const float footerH = 26f;
            float actionsH = state.ActiveCallPhase == PhoneCallPhase.Connected
                ? (state.IsTypingInput ? 88f : 126f)
                : 46f;
            float boxH = Math.Max(110f, h - (boxY - y) - actionsH - footerH - 18f);

            UiKit.Card(
                _canvas,
                x + pad,
                boxY,
                cardW,
                boxH,
                new UiCardProps(background: UiColors.Surface, borderColor: UiColors.OutlineVariant, borderThickness: 1f));

            float textY = boxY + 10f;
            if (!string.IsNullOrWhiteSpace(state.ActiveCallLastPlayerLine))
            {
                string youLine = _canvas.FitTextWithEllipsis("Kamu: " + state.ActiveCallLastPlayerLine, cardW - 20f, 0.21f, Font.ChaletLondon);
                _canvas.DrawText(youLine, x + pad + 10f, textY, 0.21f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                textY += 24f;
            }

            string npcBody;
            Color npcColor = UiColors.Text;
            if (state.ActiveCallWaitingAi)
            {
                int wDots = (int)((nowMs / 350L) % 4L);
                npcBody = contactName + " sedang berbicara" + new string('.', wDots);
                npcColor = UiColors.TextSecondary;
            }
            else if (!string.IsNullOrWhiteSpace(state.ActiveCallLastNpcLine))
            {
                npcBody = state.ActiveCallLastNpcLine;
            }
            else if (state.ActiveCallPhase == PhoneCallPhase.Ringing)
            {
                npcBody = "Menunggu " + contactName + " mengangkat telepon...";
                npcColor = UiColors.TextSecondary;
            }
            else
            {
                npcBody = "Sambungan siap.";
                npcColor = UiColors.TextSecondary;
            }

            _canvas.DrawWrappedText(npcBody, x + pad + 10f, textY, cardW - 20f, 0.24f, npcColor, Alignment.Left, Font.ChaletLondon);

            // Bottom action area
            float actionY = boxY + boxH + 10f;
            if (state.ActiveCallPhase == PhoneCallPhase.Connected)
            {
                if (state.IsTypingInput)
                {
                    _canvas.DrawText("KATAKAN DI TELEPON:", x + pad, actionY, 0.19f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);
                    float inputY = actionY + 20f;
                    float inputH = 56f;
                    UiKit.Card(
                        _canvas,
                        x + pad,
                        inputY,
                        cardW,
                        inputH,
                        new UiCardProps(background: UiColors.SlotActive, borderColor: UiColors.Accent, borderThickness: 1.5f));

                    bool blink = ((nowMs / 450L) % 2L) == 0L;
                    string display = (state.InputBuffer ?? string.Empty) + (blink ? "_" : string.Empty);
                    _canvas.DrawWrappedText(display, x + pad + 8f, inputY + 8f, cardW - 16f, 0.23f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
                }
                else
                {
                    string meetLabel = state.ActiveCallMeetRequested
                        ? "Ajak Ketemu (Sedang OTW)"
                        : "Ajak Ketemu di Sini";
                    DrawCallActionButton(x + pad, actionY, cardW, 34f, meetLabel, state.ActiveCallActionIndex == 0, UiColors.Success);
                    DrawCallActionButton(x + pad, actionY + 40f, cardW, 34f, "Ketik Obrolan Telepon", state.ActiveCallActionIndex == 1, UiColors.Accent);
                    DrawCallActionButton(x + pad, actionY + 80f, cardW, 34f, "Tutup Telepon", state.ActiveCallActionIndex == 2, UiColors.Warning);
                }
            }
            else
            {
                DrawCallActionButton(x + pad, actionY, cardW, 36f, "Kembali ke Kontak", true, UiColors.Accent);
            }

            float footY = y + h - footerH;
            _canvas.DrawRect(x, footY, w, footerH, UiColors.Surface);
            UiKit.Divider(_canvas, x, footY, w, 1f, UiColors.Divider);
            string footHint = state.IsTypingInput
                ? "ENTER Kirim  |  ESC Batal"
                : "ENTER Pilih  |  ESC Tutup Telp";
            _canvas.DrawTextCenteredY(footHint, x + w * 0.5f, footY, footerH, 0.19f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
        }

        private void DrawCallActionButton(float x, float y, float w, float h, string label, bool selected, Color accentColor)
        {
            UiKit.Card(
                _canvas,
                x,
                y,
                w,
                h,
                new UiCardProps(
                    background: selected ? UiColors.SlotActive : UiColors.Surface,
                    borderColor: selected ? accentColor : UiColors.OutlineVariant,
                    borderThickness: selected ? 1.5f : 1f,
                    leftAccentColor: selected ? accentColor : (Color?)null,
                    leftAccentWidth: selected ? 4f : 0f));

            _canvas.DrawTextCenteredY(
                label,
                x + 12f,
                y,
                h,
                0.23f,
                selected ? UiColors.Text : UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);
        }

    }
}
