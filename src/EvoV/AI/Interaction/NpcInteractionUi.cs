using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Inventory;
using EvoV.UI;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.AI
{
    /// <summary>
    /// World-first Matcha Noir &amp; Hot Pink RDR2-style overlay for living NPC interactions.
    /// Renders:
    /// 1) Compact lower-right command card (no fullscreen backdrop so the 3D NPC stays visible),
    /// 2) Inline lower-center AI text chat composer with blinking 2px Hot Pink caret,
    /// 3) Lower-center floating dialogue toast.
    /// </summary>
    internal sealed class NpcInteractionUi
    {
        private const float CardWidth = 330f;
        private const float CardRightMargin = 48f;
        private const float CardBottomMargin = 96f;
        private const float HeaderHeight = 46f;
        private const float RowHeight = 40f;
        private const float RowGap = 6f;
        private const float CardPad = 12f;

        private const float ChatBoxWidth = 660f;
        private const float ChatBoxBottomY = 930f;
        private const float ChatHeaderHeight = 38f;
        private const float ChatInputHeight = 42f;
        private const float ChatHistoryLineHeight = 24f;

        private const float ToastWidth = 660f;
        private const float ToastBottomY = 900f;
        private const long DefaultToastDurationMs = 4800;

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();

        private string _toastSpeaker = string.Empty;
        private string _toastText = string.Empty;
        private string _toastTag = string.Empty;
        private bool _toastIsHostile;
        private long _toastExpireMs;

        public void ShowDialogue(string speaker, string text, long nowMs, string extraTag = null, bool isHostile = false, long durationMs = DefaultToastDurationMs)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            _toastSpeaker = speaker ?? "WARGA";
            _toastText = text.Trim();
            _toastTag = extraTag ?? string.Empty;
            _toastIsHostile = isHostile;
            _toastExpireMs = nowMs + Math.Max(1500, durationMs);
        }

        public void ClearToast()
        {
            _toastExpireMs = 0;
            _toastText = string.Empty;
            _toastTag = string.Empty;
        }

        public void Draw(
            long nowMs,
            bool isMenuOpen,
            bool isTypingChat,
            bool isPickingGive,
            bool isWaitingAi,
            string chatBuffer,
            string providerBadge,
            IReadOnlyList<NpcChatTurn> recentHistory,
            NpcContextSnapshot snapshot,
            IReadOnlyList<NpcCommandOption> commands,
            int selectedIndex,
            IReadOnlyList<NpcGiveChoice> giveChoices = null,
            int giveSelectedIndex = 0,
            ActiveNpcQuest activeQuest = null,
            float questDistanceMeters = -1f)
        {
            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);

            if (activeQuest != null)
            {
                DrawActiveQuestCard(screenW, activeQuest, questDistanceMeters);
            }

            if (isTypingChat && snapshot != null)
            {
                DrawChatInputBox(screenW, nowMs, snapshot, chatBuffer ?? string.Empty, providerBadge, recentHistory);
                return;
            }

            if (isPickingGive && snapshot != null && giveChoices != null && giveChoices.Count > 0)
            {
                DrawGivePickerCard(screenW, snapshot, giveChoices, giveSelectedIndex);
                return;
            }

            if (isMenuOpen && snapshot != null && commands != null && commands.Count > 0)
            {
                DrawCommandCard(screenW, snapshot, commands, selectedIndex);
            }

            if (isWaitingAi && snapshot != null)
            {
                string speaker = NpcInteractionLabels.FormatSpeakerTitle(snapshot);
                int dots = (int)((nowMs / 350L) % 3L) + 1;
                string thinking = "Sedang menanggapi" + new string('.', dots);
                DrawDialogueToastInternal(screenW, speaker, thinking, providerBadge ?? string.Empty, false);
                return;
            }

            if (_toastExpireMs > nowMs && !string.IsNullOrEmpty(_toastText))
            {
                DrawDialogueToastInternal(screenW, _toastSpeaker, "\"" + _toastText + "\"", _toastTag, _toastIsHostile);
            }
        }

        private void DrawCommandCard(
            float screenW,
            NpcContextSnapshot snapshot,
            IReadOnlyList<NpcCommandOption> commands,
            int selectedIndex)
        {
            int count = commands.Count;
            float rowsHeight = count * RowHeight + Math.Max(0, count - 1) * RowGap;
            float cardH = HeaderHeight + CardPad + rowsHeight + CardPad;
            float x = screenW - CardWidth - CardRightMargin;
            float y = 1080f - cardH - CardBottomMargin;

            // Translucent Matcha Noir card shell + subtle moss outline (no fullscreen backdrop)
            _canvas.DrawRect(x, y, CardWidth, cardH, InventoryPalette.Bg);
            _canvas.DrawOutline(x, y, CardWidth, cardH, 1.5f, InventoryPalette.OutlineVariant);
            _canvas.DrawRect(x, y, CardWidth, 2.5f, InventoryPalette.Accent);

            // Header: Identity on left, Companion / Mood+Trust pill on right
            string title = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                ? snapshot.NpcName.ToUpperInvariant()
                : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
            string fittedTitle = _canvas.FitTextWithEllipsis(title, CardWidth * 0.48f, 0.34f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedTitle, x + CardPad, y + 3f, HeaderHeight - 3f, 0.34f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

            string trustPrefix = snapshot.TrustScore > 0 ? "+" : string.Empty;
            string compLabel = snapshot.IsDrivingToWaypoint
                ? "MENYETIR"
                : (snapshot.IsGuarding ? "JAGA AREA" : (snapshot.IsWaiting ? "MENUNGGU" : "PENDAMPING"));
            string badgeText = snapshot.IsCompanion
                ? compLabel + " | " + trustPrefix + snapshot.TrustScore
                : NpcInteractionLabels.MoodName(snapshot.Mood).ToUpperInvariant() + " | " + trustPrefix + snapshot.TrustScore;
            Color badgeColor = snapshot.IsCompanion
                ? InventoryPalette.Success
                : (snapshot.Mood == NpcMood.Hostile || snapshot.Mood == NpcMood.Annoyed
                    ? InventoryPalette.Warning
                    : (snapshot.Mood == NpcMood.Friendly || snapshot.Mood == NpcMood.Happy
                        ? InventoryPalette.Success
                        : InventoryPalette.TextSecondary));

            float badgeW = _canvas.MeasureTextWidth(badgeText, 0.24f, Font.ChaletLondon) + 16f;
            float badgeH = 22f;
            float badgeX = x + CardWidth - CardPad - badgeW;
            float badgeY = y + (HeaderHeight - badgeH) * 0.5f + 1f;
            _canvas.DrawRect(badgeX, badgeY, badgeW, badgeH, InventoryPalette.Surface);
            _canvas.DrawOutline(badgeX, badgeY, badgeW, badgeH, 1f, snapshot.IsCompanion ? InventoryPalette.Matcha : InventoryPalette.OutlineVariant);
            _canvas.DrawTextCenteredY(badgeText, badgeX + badgeW * 0.5f, badgeY, badgeH, 0.24f, badgeColor, Alignment.Center, Font.ChaletLondon);

            // Header divider
            _canvas.DrawRect(x + CardPad, y + HeaderHeight, CardWidth - CardPad * 2f, 1f, InventoryPalette.Divider);

            // Command rows
            float rowY = y + HeaderHeight + CardPad;
            float rowW = CardWidth - CardPad * 2f;
            for (int i = 0; i < count; i++)
            {
                NpcCommandOption opt = commands[i];
                bool selected = i == selectedIndex;

                Color rowBg = selected ? InventoryPalette.SlotActive : InventoryPalette.Surface;
                Color borderCol = selected
                    ? (opt.IsHostile ? InventoryPalette.DestructiveHover : InventoryPalette.Accent)
                    : InventoryPalette.OutlineVariant;
                Color labelCol = selected
                    ? InventoryPalette.Text
                    : (opt.IsHostile ? InventoryPalette.Warning : InventoryPalette.TextSecondary);

                _canvas.DrawRect(x + CardPad, rowY, rowW, RowHeight, rowBg);
                _canvas.DrawOutline(x + CardPad, rowY, rowW, RowHeight, selected ? 1.5f : 1f, borderCol);

                if (selected)
                {
                    _canvas.DrawRect(
                        x + CardPad,
                        rowY,
                        3.5f,
                        RowHeight,
                        opt.IsHostile ? InventoryPalette.DestructiveHover : InventoryPalette.Accent);
                }

                // Keycap pill [1]..[5]
                string keyText = (i + 1).ToString();
                float keyBoxSize = 24f;
                float keyX = x + CardPad + 10f;
                float keyY = rowY + (RowHeight - keyBoxSize) * 0.5f;
                _canvas.DrawRect(
                    keyX,
                    keyY,
                    keyBoxSize,
                    keyBoxSize,
                    selected ? (opt.IsHostile ? InventoryPalette.DestructiveHover : InventoryPalette.Accent) : InventoryPalette.BgSolid);
                _canvas.DrawTextCenteredY(
                    keyText,
                    keyX + keyBoxSize * 0.5f,
                    keyY,
                    keyBoxSize,
                    0.26f,
                    selected ? InventoryPalette.OnAccent : InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);

                string fittedLabel = _canvas.FitTextWithEllipsis(opt.Label, rowW - 56f, 0.30f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(fittedLabel, keyX + keyBoxSize + 12f, rowY, RowHeight, 0.30f, labelCol, Alignment.Left, Font.ChaletLondon);

                rowY += RowHeight + RowGap;
            }
        }

        private void DrawGivePickerCard(
            float screenW,
            NpcContextSnapshot snapshot,
            IReadOnlyList<NpcGiveChoice> choices,
            int selectedIndex)
        {
            int count = choices.Count;
            float rowsHeight = count * RowHeight + Math.Max(0, count - 1) * RowGap;
            float footerH = 22f;
            float cardH = HeaderHeight + CardPad + rowsHeight + CardPad + footerH;
            float x = screenW - CardWidth - CardRightMargin;
            float y = 1080f - cardH - CardBottomMargin;

            _canvas.DrawRect(x, y, CardWidth, cardH, InventoryPalette.Bg);
            _canvas.DrawOutline(x, y, CardWidth, cardH, 1.5f, InventoryPalette.OutlineVariant);
            _canvas.DrawRect(x, y, CardWidth, 2.5f, InventoryPalette.Accent);

            string npcTitle = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                ? snapshot.NpcName.ToUpperInvariant()
                : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
            string header = _canvas.FitTextWithEllipsis("BERI KE " + npcTitle, CardWidth - CardPad * 2f - 64f, 0.32f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(header, x + CardPad, y + 3f, HeaderHeight - 3f, 0.32f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

            string pill = "TAS";
            float pillW = 46f;
            float pillH = 22f;
            float pillX = x + CardWidth - CardPad - pillW;
            float pillY = y + (HeaderHeight - pillH) * 0.5f + 1f;
            _canvas.DrawRect(pillX, pillY, pillW, pillH, InventoryPalette.Surface);
            _canvas.DrawOutline(pillX, pillY, pillW, pillH, 1f, InventoryPalette.Matcha);
            _canvas.DrawTextCenteredY(pill, pillX + pillW * 0.5f, pillY, pillH, 0.22f, InventoryPalette.Success, Alignment.Center, Font.ChaletLondon);

            _canvas.DrawRect(x + CardPad, y + HeaderHeight, CardWidth - CardPad * 2f, 1f, InventoryPalette.Divider);

            float rowY = y + HeaderHeight + CardPad;
            float rowW = CardWidth - CardPad * 2f;
            for (int i = 0; i < count; i++)
            {
                NpcGiveChoice ch = choices[i];
                bool selected = i == selectedIndex;

                Color rowBg = selected ? InventoryPalette.SlotActive : InventoryPalette.Surface;
                Color borderCol = selected ? InventoryPalette.Accent : InventoryPalette.OutlineVariant;
                Color labelCol = selected ? InventoryPalette.Text : InventoryPalette.TextSecondary;

                _canvas.DrawRect(x + CardPad, rowY, rowW, RowHeight, rowBg);
                _canvas.DrawOutline(x + CardPad, rowY, rowW, RowHeight, selected ? 1.5f : 1f, borderCol);

                if (selected)
                {
                    _canvas.DrawRect(x + CardPad, rowY, 3.5f, RowHeight, InventoryPalette.Accent);
                }

                string keyText = (i + 1).ToString();
                float keyBoxSize = 24f;
                float keyX = x + CardPad + 10f;
                float keyY = rowY + (RowHeight - keyBoxSize) * 0.5f;
                _canvas.DrawRect(keyX, keyY, keyBoxSize, keyBoxSize, selected ? InventoryPalette.Accent : InventoryPalette.BgSolid);
                _canvas.DrawTextCenteredY(
                    keyText,
                    keyX + keyBoxSize * 0.5f,
                    keyY,
                    keyBoxSize,
                    0.26f,
                    selected ? InventoryPalette.OnAccent : InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);

                string fittedLabel = _canvas.FitTextWithEllipsis(ch.Label, rowW - 56f, 0.29f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(fittedLabel, keyX + keyBoxSize + 12f, rowY, RowHeight, 0.29f, labelCol, Alignment.Left, Font.ChaletLondon);

                rowY += RowHeight + RowGap;
            }

            _canvas.DrawTextCenteredY(
                "ENTER Beri   |   ESC Kembali",
                x + CardWidth * 0.5f,
                rowY + 2f,
                footerH,
                0.22f,
                InventoryPalette.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private void DrawChatInputBox(
            float screenW,
            long nowMs,
            NpcContextSnapshot snapshot,
            string chatBuffer,
            string providerBadge,
            IReadOnlyList<NpcChatTurn> recentHistory)
        {
            int histCount = recentHistory != null ? Math.Min(2, recentHistory.Count) : 0;
            float histBlockH = histCount > 0 ? (histCount * ChatHistoryLineHeight + 10f) : 0f;
            float totalH = ChatHeaderHeight + histBlockH + CardPad + ChatInputHeight + CardPad;
            float x = (screenW - ChatBoxWidth) * 0.5f;
            float y = ChatBoxBottomY - totalH;

            _canvas.DrawRect(x, y, ChatBoxWidth, totalH, InventoryPalette.BgSolid);
            _canvas.DrawOutline(x, y, ChatBoxWidth, totalH, 1.5f, InventoryPalette.OutlineVariant);
            _canvas.DrawRect(x, y, ChatBoxWidth, 2.5f, InventoryPalette.Accent);

            // Header: speaker identity + trust/mood + provider badge
            string trustSign = snapshot.TrustScore > 0 ? "+" : string.Empty;
            string title = "CHAT - "
                + NpcInteractionLabels.FormatSpeakerTitle(snapshot)
                + " | " + NpcInteractionLabels.MoodName(snapshot.Mood).ToUpperInvariant()
                + " (" + trustSign + snapshot.TrustScore + ")";
            string fittedChatTitle = _canvas.FitTextWithEllipsis(title, ChatBoxWidth - 170f, 0.27f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedChatTitle, x + 14f, y + 3f, ChatHeaderHeight - 3f, 0.27f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

            string badge = string.IsNullOrWhiteSpace(providerBadge) ? "OFFLINE" : providerBadge;
            bool isLiveAi = badge.StartsWith("AI:", StringComparison.OrdinalIgnoreCase);
            float badgeW = _canvas.MeasureTextWidth(badge, 0.22f, Font.ChaletLondon) + 14f;
            float badgeH = 20f;
            float badgeX = x + ChatBoxWidth - 14f - badgeW;
            float badgeY = y + (ChatHeaderHeight - badgeH) * 0.5f + 1f;
            _canvas.DrawRect(badgeX, badgeY, badgeW, badgeH, InventoryPalette.Surface);
            _canvas.DrawOutline(badgeX, badgeY, badgeW, badgeH, 1f, isLiveAi ? InventoryPalette.Matcha : InventoryPalette.OutlineVariant);
            _canvas.DrawTextCenteredY(badge, badgeX + badgeW * 0.5f, badgeY, badgeH, 0.22f, isLiveAi ? InventoryPalette.Success : InventoryPalette.TextMuted, Alignment.Center, Font.ChaletLondon);

            _canvas.DrawRect(x + 14f, y + ChatHeaderHeight, ChatBoxWidth - 28f, 1f, InventoryPalette.Divider);

            float cursorY = y + ChatHeaderHeight + 6f;

            // Optional last 2 chat turns for conversational context
            if (histCount > 0)
            {
                int start = recentHistory.Count - histCount;
                for (int i = start; i < recentHistory.Count; i++)
                {
                    NpcChatTurn turn = recentHistory[i];
                    string prefix = turn.IsPlayer ? "Kamu: " : "NPC: ";
                    Color lineCol = turn.IsPlayer ? InventoryPalette.TextSecondary : InventoryPalette.TextMuted;
                    string fitted = _canvas.FitTextWithEllipsis(prefix + turn.Text, ChatBoxWidth - 32f, 0.25f, Font.ChaletLondon);
                    _canvas.DrawText(fitted, x + 16f, cursorY, 0.25f, lineCol, Alignment.Left, Font.ChaletLondon);
                    cursorY += ChatHistoryLineHeight;
                }

                cursorY += 4f;
            }

            // Input field with Hot Pink focus border + blinking 2px Hot Pink caret
            float inputX = x + 14f;
            float inputY = cursorY + 4f;
            float inputW = ChatBoxWidth - 28f;
            _canvas.DrawRect(inputX, inputY, inputW, ChatInputHeight, InventoryPalette.Surface);
            _canvas.DrawOutline(inputX, inputY, inputW, ChatInputHeight, 1.5f, InventoryPalette.Accent);

            float textX = inputX + 12f;
            float maxTextW = inputW - 28f;
            if (string.IsNullOrEmpty(chatBuffer))
            {
                _canvas.DrawTextCenteredY("Ketik pesan untuk NPC...", textX, inputY, ChatInputHeight, 0.30f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
                DrawBlinkingCaret(textX, inputY + 9f, ChatInputHeight - 18f, nowMs);
            }
            else
            {
                string visibleText = chatBuffer;
                while (visibleText.Length > 1 && _canvas.MeasureTextWidth(visibleText, 0.30f, Font.ChaletLondon) > maxTextW)
                {
                    visibleText = visibleText.Substring(1);
                }

                _canvas.DrawTextCenteredY(visibleText, textX, inputY, ChatInputHeight, 0.30f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
                float measuredW = _canvas.MeasureTextWidth(visibleText, 0.30f, Font.ChaletLondon);
                DrawBlinkingCaret(textX + measuredW + 2f, inputY + 9f, ChatInputHeight - 18f, nowMs);
            }
        }

        private void DrawBlinkingCaret(float x, float y, float h, long nowMs)
        {
            if (((nowMs / 500L) & 1L) == 0L)
            {
                _canvas.DrawRect(x, y, 2f, h, InventoryPalette.Accent);
            }
        }

        private void DrawDialogueToastInternal(float screenW, string speaker, string bodyText, string rightTag, bool isHostile)
        {
            float toastH = bodyText.Length > 68 ? 86f : 68f;
            float x = (screenW - ToastWidth) * 0.5f;
            float y = ToastBottomY - toastH;

            Color accent = isHostile ? InventoryPalette.DestructiveHover : InventoryPalette.Accent;
            _canvas.DrawRect(x, y, ToastWidth, toastH, InventoryPalette.BgSolid);
            _canvas.DrawOutline(x, y, ToastWidth, toastH, 1.2f, InventoryPalette.OutlineVariant);
            _canvas.DrawRect(x, y, 4f, toastH, accent);

            _canvas.DrawText(speaker, x + 18f, y + 8f, 0.25f, isHostile ? InventoryPalette.Warning : InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);

            if (!string.IsNullOrEmpty(rightTag))
            {
                _canvas.DrawText(rightTag, x + ToastWidth - 16f, y + 8f, 0.25f, InventoryPalette.Success, Alignment.Right, Font.ChaletLondon);
            }

            _canvas.DrawWrappedText(
                bodyText,
                x + 18f,
                y + 30f,
                ToastWidth - 36f,
                0.30f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletLondon);
        }

        private void DrawActiveQuestCard(float screenW, ActiveNpcQuest quest, float distanceMeters)
        {
            const float cardW = 320f;
            const float cardH = 76f;
            float x = screenW - cardW - 36f;
            float y = 148f;

            _canvas.DrawRect(x, y, cardW, cardH, InventoryPalette.Bg);
            _canvas.DrawOutline(x, y, cardW, cardH, 1.2f, InventoryPalette.OutlineVariant);
            _canvas.DrawRect(x, y, 3.5f, cardH, InventoryPalette.Accent);

            string giver = string.IsNullOrWhiteSpace(quest.GiverName) ? "WARGA" : quest.GiverName.ToUpperInvariant();
            string header = _canvas.FitTextWithEllipsis("MISI - " + giver, cardW - 105f, 0.24f, Font.ChaletLondon);
            _canvas.DrawText(header, x + 12f, y + 7f, 0.24f, InventoryPalette.Accent, Alignment.Left, Font.ChaletLondon);

            string rewardTag = quest.RewardCash > 0
                ? "+$" + quest.RewardCash.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                : "TRUST +30";
            _canvas.DrawText(rewardTag, x + cardW - 12f, y + 7f, 0.24f, InventoryPalette.Success, Alignment.Right, Font.ChaletLondon);

            string desc = _canvas.FitTextWithEllipsis(quest.Description ?? string.Empty, cardW - 24f, 0.26f, Font.ChaletLondon);
            _canvas.DrawText(desc, x + 12f, y + 28f, 0.26f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

            string sub;
            if (quest.Type == NpcQuestType.EscortToZone)
            {
                string distText = distanceMeters >= 0f
                    ? " (" + Math.Round(distanceMeters).ToString(System.Globalization.CultureInfo.InvariantCulture) + "m)"
                    : string.Empty;
                sub = "Antar ke " + quest.TargetLabel + distText;
            }
            else if (quest.Type == NpcQuestType.DonateCash)
            {
                sub = "Progres: $" + quest.CurrentProgress + " / $" + quest.TargetAmount + " (Menu [E] -> Beri)";
            }
            else
            {
                sub = "Target: " + quest.TargetAmount + "x " + quest.TargetLabel + " (Menu [E] -> Beri)";
            }

            string fittedSub = _canvas.FitTextWithEllipsis(sub, cardW - 24f, 0.22f, Font.ChaletLondon);
            _canvas.DrawText(fittedSub, x + 12f, y + 51f, 0.22f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);
        }
    }
}
