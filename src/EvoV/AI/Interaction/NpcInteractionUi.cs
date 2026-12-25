using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.UI;
using EvoV.UI.Kit;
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
        private readonly ContextActionMenuUi _contextMenuUi = new ContextActionMenuUi();
        private readonly List<ContextMenuItem> _contextMenuItems = new List<ContextMenuItem>(10);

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
            IReadOnlyList<NpcMenuEntry> menuEntries,
            NpcMenuCategory activeCategory,
            int selectedIndex,
            bool hasWorldAnchor = false,
            float worldAnchorX = 0f,
            float worldAnchorY = 0f,
            bool showWorldPrompt = false,
            string worldPromptKey = "E",
            string worldPromptTitle = "",
            string worldPromptSubtitle = "",
            WorldPromptTone worldPromptTone = WorldPromptTone.Primary,
            float promptAnchorX = 0f,
            float promptAnchorY = 0f,
            IReadOnlyList<NpcGiveChoice> giveChoices = null,
            int giveSelectedIndex = 0,
            ActiveNpcQuest activeQuest = null,
            float questDistanceMeters = -1f,
            bool isPickingTrade = false,
            IReadOnlyList<NpcTradeChoice> tradeChoices = null,
            int tradeSelectedIndex = 0,
            bool isHagglingTrade = false,
            NpcTradeChoice activeTradeChoice = default,
            int activeTradePrice = 0,
            int activeTradePatience = 0,
            int haggleSelectedIndex = 0,
            bool isConfirmingAiTrade = false,
            NpcTradeProposal? pendingAiTrade = null,
            NpcContextSnapshot aiTradeSnapshot = null,
            int aiTradeConfirmSelectedIndex = 0)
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

            if (isPickingTrade && snapshot != null && tradeChoices != null && tradeChoices.Count > 0)
            {
                DrawTradePickerCard(screenW, snapshot, tradeChoices, tradeSelectedIndex);
                return;
            }

            if (isHagglingTrade && snapshot != null)
            {
                DrawTradeHaggleCard(screenW, snapshot, activeTradeChoice, activeTradePrice, activeTradePatience, haggleSelectedIndex);
                if (_toastExpireMs > nowMs && !string.IsNullOrEmpty(_toastText))
                {
                    DrawDialogueToastInternal(screenW, _toastSpeaker, "\"" + _toastText + "\"", _toastTag, _toastIsHostile);
                }

                return;
            }

            if (isConfirmingAiTrade && pendingAiTrade.HasValue && pendingAiTrade.Value.HasProposal)
            {
                DrawAiTradeConfirmCard(screenW, aiTradeSnapshot ?? snapshot, pendingAiTrade.Value, aiTradeConfirmSelectedIndex);
                if (_toastExpireMs > nowMs && !string.IsNullOrEmpty(_toastText))
                {
                    DrawDialogueToastInternal(screenW, _toastSpeaker, "\"" + _toastText + "\"", _toastTag, _toastIsHostile);
                }

                return;
            }

            if (isMenuOpen && snapshot != null && menuEntries != null && menuEntries.Count > 0)
            {
                DrawCommandCard(screenW, snapshot, menuEntries, activeCategory, selectedIndex, hasWorldAnchor, worldAnchorX, worldAnchorY);
            }
            else
            {
                _contextMenuUi.ResetSmoothing();
                if (showWorldPrompt && !string.IsNullOrWhiteSpace(worldPromptTitle))
                {
                    WorldPromptUi.DrawAtScreenAnchor(
                        _canvas,
                        screenW,
                        promptAnchorX,
                        promptAnchorY,
                        worldPromptKey,
                        worldPromptTitle,
                        worldPromptSubtitle,
                        worldPromptTone);
                }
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
            IReadOnlyList<NpcMenuEntry> entries,
            NpcMenuCategory activeCategory,
            int selectedIndex,
            bool hasWorldAnchor,
            float worldAnchorX,
            float worldAnchorY)
        {
            string baseName = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                ? snapshot.NpcName.ToUpperInvariant()
                : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
            string title = activeCategory == NpcMenuCategory.Root
                ? baseName
                : NpcInteractionMenuBuilder.GetCategoryTitle(activeCategory);

            string trustPrefix = snapshot.TrustScore > 0 ? "+" : string.Empty;
            string compLabel = snapshot.IsStayingAtSafehouse
                ? "DI APARTEMEN"
                : (snapshot.IsDrivingToWaypoint
                    ? "MENYETIR"
                    : (snapshot.IsGuarding ? "JAGA AREA" : (snapshot.IsWaiting ? "MENUNGGU" : "PENDAMPING")));
            string badgeText = snapshot.IsCompanion
                ? compLabel + " | " + trustPrefix + snapshot.TrustScore
                : NpcInteractionLabels.MoodName(snapshot.Mood).ToUpperInvariant() + " | " + trustPrefix + snapshot.TrustScore;
            Color badgeColor = snapshot.IsCompanion
                ? UiColors.Success
                : (snapshot.Mood == NpcMood.Hostile || snapshot.Mood == NpcMood.Annoyed
                    ? UiColors.Warning
                    : (snapshot.Mood == NpcMood.Friendly || snapshot.Mood == NpcMood.Happy
                        ? UiColors.Success
                        : UiColors.TextSecondary));
            Color badgeBorder = snapshot.IsCompanion ? UiColors.Matcha : UiColors.OutlineVariant;

            _contextMenuItems.Clear();
            for (int i = 0; i < entries.Count; i++)
            {
                NpcMenuEntry entry = entries[i];
                Color accent = entry.IsHostile ? UiColors.DestructiveHover : UiColors.Accent;
                _contextMenuItems.Add(new ContextMenuItem(
                    entry.IsBack ? "<" : (i + 1).ToString(),
                    entry.Label,
                    accent,
                    isWarning: entry.IsHostile,
                    isMuted: entry.IsBack,
                    rightTag: entry.IsSubmenu ? (entry.SubmenuCount + " >") : string.Empty));
            }

            _contextMenuUi.Draw(
                title,
                badgeText,
                badgeColor,
                badgeBorder,
                _contextMenuItems,
                selectedIndex,
                hasWorldAnchor,
                worldAnchorX,
                worldAnchorY,
                usePersona3Style: true);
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

            UiKit.Card(
                _canvas,
                x,
                y,
                CardWidth,
                cardH,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1.5f,
                    topAccentColor: UiColors.Accent,
                    topAccentHeight: 2.5f));

            string npcTitle = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                ? snapshot.NpcName.ToUpperInvariant()
                : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
            string header = _canvas.FitTextWithEllipsis("BERI KE " + npcTitle, CardWidth - CardPad * 2f - 64f, 0.32f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(header, x + CardPad, y + 3f, HeaderHeight - 3f, 0.32f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

            const float pillW = 46f;
            const float pillH = 22f;
            float pillX = x + CardWidth - CardPad - pillW;
            float pillY = y + (HeaderHeight - pillH) * 0.5f + 1f;
            UiKit.Badge(
                _canvas,
                pillX,
                pillY,
                pillW,
                pillH,
                "TAS",
                new UiBadgeProps(
                    background: UiColors.Surface,
                    textColor: UiColors.Success,
                    borderColor: UiColors.Matcha,
                    outlineThickness: 1f,
                    textScale: 0.22f));

            UiKit.Divider(_canvas, x + CardPad, y + HeaderHeight, CardWidth - CardPad * 2f, 1f, UiColors.Divider);

            float rowY = y + HeaderHeight + CardPad;
            float rowW = CardWidth - CardPad * 2f;
            for (int i = 0; i < count; i++)
            {
                NpcGiveChoice ch = choices[i];
                bool selected = i == selectedIndex;
                UiKit.ListRow(
                    _canvas,
                    x + CardPad,
                    rowY,
                    rowW,
                    RowHeight,
                    (i + 1).ToString(),
                    ch.Label,
                    new UiListRowProps(selected, UiColors.Accent, keySize: 24f));

                rowY += RowHeight + RowGap;
            }

            _canvas.DrawTextCenteredY(
                "ENTER Beri   |   ESC Kembali",
                x + CardWidth * 0.5f,
                rowY + 2f,
                footerH,
                0.22f,
                UiColors.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private void DrawTradePickerCard(
            float screenW,
            NpcContextSnapshot snapshot,
            IReadOnlyList<NpcTradeChoice> choices,
            int selectedIndex)
        {
            const float tradeCardW = 370f;
            int count = choices.Count;
            float rowsHeight = count * RowHeight + Math.Max(0, count - 1) * RowGap;
            float footerH = 22f;
            float cardH = HeaderHeight + CardPad + rowsHeight + CardPad + footerH;
            float x = screenW - tradeCardW - CardRightMargin;
            float y = 1080f - cardH - CardBottomMargin;

            UiKit.Card(
                _canvas,
                x,
                y,
                tradeCardW,
                cardH,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1.5f,
                    topAccentColor: UiColors.Accent,
                    topAccentHeight: 2.5f));

            string npcTitle = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                ? snapshot.NpcName.ToUpperInvariant()
                : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
            string header = _canvas.FitTextWithEllipsis("DAGANG - " + npcTitle, tradeCardW - CardPad * 2f - 80f, 0.32f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(header, x + CardPad, y + 3f, HeaderHeight - 3f, 0.32f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

            string cashPill = "$" + Math.Max(0, snapshot.NpcPocketCash).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            float pillW = _canvas.MeasureTextWidth(cashPill, 0.22f, Font.ChaletLondon) + 14f;
            const float pillH = 22f;
            float pillX = x + tradeCardW - CardPad - pillW;
            float pillY = y + (HeaderHeight - pillH) * 0.5f + 1f;
            UiKit.Badge(
                _canvas,
                pillX,
                pillY,
                pillW,
                pillH,
                cashPill,
                new UiBadgeProps(
                    background: UiColors.Surface,
                    textColor: UiColors.Success,
                    borderColor: UiColors.Matcha,
                    outlineThickness: 1f,
                    textScale: 0.22f));

            UiKit.Divider(_canvas, x + CardPad, y + HeaderHeight, tradeCardW - CardPad * 2f, 1f, UiColors.Divider);

            float rowY = y + HeaderHeight + CardPad;
            float rowW = tradeCardW - CardPad * 2f;
            for (int i = 0; i < count; i++)
            {
                NpcTradeChoice ch = choices[i];
                bool selected = i == selectedIndex;
                bool isBuy = ch.Direction == NpcTradeDirection.PlayerBuysFromNpc;

                Color rowBg = selected ? UiColors.SlotActive : UiColors.Surface;
                Color borderCol = selected ? UiColors.Accent : UiColors.OutlineVariant;
                Color labelCol = selected ? UiColors.Text : UiColors.TextSecondary;

                UiKit.Card(
                    _canvas,
                    x + CardPad,
                    rowY,
                    rowW,
                    RowHeight,
                    new UiCardProps(
                        background: rowBg,
                        borderColor: borderCol,
                        borderThickness: selected ? 1.5f : 1f,
                        leftAccentColor: selected ? UiColors.Accent : (Color?)null,
                        leftAccentWidth: selected ? 3.5f : 0f));

                string keyText = (i + 1).ToString();
                const float keyBoxSize = 24f;
                float keyX = x + CardPad + 10f;
                float keyY = rowY + (RowHeight - keyBoxSize) * 0.5f;
                UiKit.Keycap(
                    _canvas,
                    keyX,
                    keyY,
                    keyBoxSize,
                    keyBoxSize,
                    keyText,
                    new UiKeycapProps(
                        background: selected ? UiColors.Accent : UiColors.BgSolid,
                        textColor: selected ? UiColors.OnAccent : UiColors.TextMuted,
                        textScale: 0.26f));

                string priceTag = (isBuy ? "BELI $" : "JUAL $") + ch.OpeningPrice.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
                Color tagCol = isBuy ? UiColors.Accent : UiColors.Success;
                float tagW = _canvas.MeasureTextWidth(priceTag, 0.21f, Font.ChaletLondon) + 12f;
                const float tagH = 20f;
                float tagX = x + CardPad + rowW - tagW - 8f;
                float tagY = rowY + (RowHeight - tagH) * 0.5f;
                UiKit.Badge(
                    _canvas,
                    tagX,
                    tagY,
                    tagW,
                    tagH,
                    priceTag,
                    new UiBadgeProps(
                        background: UiColors.BgSolid,
                        textColor: tagCol,
                        borderColor: UiColors.OutlineVariant,
                        outlineThickness: 1f,
                        textScale: 0.21f));

                float labelX = keyX + keyBoxSize + 10f;
                float maxLabelW = Math.Max(40f, tagX - labelX - 8f);
                string itemText = ch.AvailableQty > 1 ? $"{ch.ItemLabel} (x{ch.AvailableQty})" : ch.ItemLabel;
                string fittedLabel = _canvas.FitTextWithEllipsis(itemText, maxLabelW, 0.27f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(fittedLabel, labelX, rowY, RowHeight, 0.27f, labelCol, Alignment.Left, Font.ChaletLondon);

                rowY += RowHeight + RowGap;
            }

            _canvas.DrawTextCenteredY(
                "ENTER Tawar   |   ESC Kembali",
                x + tradeCardW * 0.5f,
                rowY + 2f,
                footerH,
                0.22f,
                UiColors.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private void DrawTradeHaggleCard(
            float screenW,
            NpcContextSnapshot snapshot,
            NpcTradeChoice choice,
            int currentPrice,
            int patienceRemaining,
            int selectedIndex)
        {
            const float tradeCardW = 370f;
            bool isBuy = choice.Direction == NpcTradeDirection.PlayerBuysFromNpc;
            int gentleOffer = isBuy
                ? Math.Max(1, (int)Math.Round(currentPrice * 0.88))
                : Math.Max(1, (int)Math.Round(currentPrice * 1.12));
            int hardOffer = isBuy
                ? Math.Max(1, (int)Math.Round(currentPrice * 0.72))
                : Math.Max(1, (int)Math.Round(currentPrice * 1.28));

            string[] options =
            {
                $"Setuju (${currentPrice.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)})",
                $"Tawar Tipis (${gentleOffer.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)})",
                $"Tawar Sadis (${hardOffer.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)})",
                "Lanjut Tawar di Chat AI"
            };

            float subHeaderH = 26f;
            float rowsHeight = options.Length * RowHeight + (options.Length - 1) * RowGap;
            float footerH = 22f;
            float cardH = HeaderHeight + subHeaderH + CardPad + rowsHeight + CardPad + footerH;
            float x = screenW - tradeCardW - CardRightMargin;
            float y = 1080f - cardH - CardBottomMargin;

            UiKit.Card(
                _canvas,
                x,
                y,
                tradeCardW,
                cardH,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1.5f,
                    topAccentColor: UiColors.Accent,
                    topAccentHeight: 2.5f));

            string title = (isBuy ? "BELI: " : "JUAL: ") + choice.ItemLabel.ToUpperInvariant();
            string patPill = $"SABAR {patienceRemaining}/{choice.MaxPatience}";
            float pillW = _canvas.MeasureTextWidth(patPill, 0.22f, Font.ChaletLondon) + 14f;
            const float pillH = 22f;
            float pillX = x + tradeCardW - CardPad - pillW;
            float pillY = y + (HeaderHeight - pillH) * 0.5f + 1f;

            string fittedTitle = _canvas.FitTextWithEllipsis(title, tradeCardW - CardPad * 2f - pillW - 10f, 0.30f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedTitle, x + CardPad, y + 3f, HeaderHeight - 3f, 0.30f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

            Color patCol = patienceRemaining <= 1 ? UiColors.Warning : UiColors.Success;
            UiKit.Badge(
                _canvas,
                pillX,
                pillY,
                pillW,
                pillH,
                patPill,
                new UiBadgeProps(
                    background: UiColors.Surface,
                    textColor: patCol,
                    borderColor: patienceRemaining <= 1 ? UiColors.Warning : UiColors.Matcha,
                    outlineThickness: 1f,
                    textScale: 0.22f));

            UiKit.Divider(_canvas, x + CardPad, y + HeaderHeight, tradeCardW - CardPad * 2f, 1f, UiColors.Divider);

            bool haggleTransfer = snapshot != null &&
                ((isBuy && currentPrice > snapshot.PlayerCash) || (!isBuy && currentPrice > snapshot.NpcPocketCash));
            string paySuffix = haggleTransfer ? " [TRANSFER]" : " [TUNAI]";
            string subLine = $"Harga NPC saat ini: ${currentPrice.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}{paySuffix}";
            _canvas.DrawTextCenteredY(subLine, x + CardPad, y + HeaderHeight + 2f, subHeaderH, 0.24f, haggleTransfer ? UiColors.Success : UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            float rowY = y + HeaderHeight + subHeaderH + CardPad;
            float rowW = tradeCardW - CardPad * 2f;
            for (int i = 0; i < options.Length; i++)
            {
                bool selected = i == selectedIndex;
                bool isRisky = i == 2;
                UiKit.ListRow(
                    _canvas,
                    x + CardPad,
                    rowY,
                    rowW,
                    RowHeight,
                    (i + 1).ToString(),
                    options[i],
                    new UiListRowProps(selected, isRisky ? UiColors.Warning : UiColors.Accent, isWarning: isRisky, keySize: 24f));

                rowY += RowHeight + RowGap;
            }

            _canvas.DrawTextCenteredY(
                "1-4 / ENTER Pilih   |   ESC Kembali",
                x + tradeCardW * 0.5f,
                rowY + 2f,
                footerH,
                0.22f,
                UiColors.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private void DrawAiTradeConfirmCard(
            float screenW,
            NpcContextSnapshot snapshot,
            NpcTradeProposal proposal,
            int selectedIndex)
        {
            const float tradeCardW = 370f;
            bool isBuy = proposal.Direction == NpcTradeDirection.PlayerBuysFromNpc;
            string[] options =
            {
                $"Setuju & Transaksi (${proposal.Price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)})",
                "Tawar Lagi di Chat AI"
            };

            float subHeaderH = 26f;
            float rowsHeight = options.Length * RowHeight + (options.Length - 1) * RowGap;
            float footerH = 22f;
            float cardH = HeaderHeight + subHeaderH + CardPad + rowsHeight + CardPad + footerH;
            float x = screenW - tradeCardW - CardRightMargin;
            float y = 1080f - cardH - CardBottomMargin;

            UiKit.Card(
                _canvas,
                x,
                y,
                tradeCardW,
                cardH,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1.5f,
                    topAccentColor: UiColors.Accent,
                    topAccentHeight: 2.5f));

            string pill = proposal.Status == NpcTradeStatus.Accepted ? "DEAL AI" : "TAWARAN AI";
            float pillW = _canvas.MeasureTextWidth(pill, 0.22f, Font.ChaletLondon) + 14f;
            const float pillH = 22f;
            float pillX = x + tradeCardW - CardPad - pillW;
            float pillY = y + (HeaderHeight - pillH) * 0.5f + 1f;

            string title = (isBuy ? "BELI " : "JUAL ") + $"{proposal.Quantity}x {proposal.ItemLabel}".ToUpperInvariant();
            string fittedTitle = _canvas.FitTextWithEllipsis(title, tradeCardW - CardPad * 2f - pillW - 10f, 0.29f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedTitle, x + CardPad, y + 3f, HeaderHeight - 3f, 0.29f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

            UiKit.Badge(
                _canvas,
                pillX,
                pillY,
                pillW,
                pillH,
                pill,
                new UiBadgeProps(
                    background: UiColors.Surface,
                    textColor: UiColors.Success,
                    borderColor: UiColors.Matcha,
                    outlineThickness: 1f,
                    textScale: 0.22f));

            UiKit.Divider(_canvas, x + CardPad, y + HeaderHeight, tradeCardW - CardPad * 2f, 1f, UiColors.Divider);

            string npcName = snapshot != null && !string.IsNullOrWhiteSpace(snapshot.NpcName) ? snapshot.NpcName : "NPC";
            bool aiTransfer = snapshot != null &&
                ((isBuy && proposal.Price > snapshot.PlayerCash) || (!isBuy && proposal.Price > snapshot.NpcPocketCash));
            string aiPaySuffix = aiTransfer ? " [TRANSFER]" : " [TUNAI]";
            string subLine = $"{npcName} menawarkan ${(proposal.Price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture))}{aiPaySuffix}";
            _canvas.DrawTextCenteredY(subLine, x + CardPad, y + HeaderHeight + 2f, subHeaderH, 0.24f, aiTransfer ? UiColors.Success : UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            float rowY = y + HeaderHeight + subHeaderH + CardPad;
            float rowW = tradeCardW - CardPad * 2f;
            for (int i = 0; i < options.Length; i++)
            {
                bool selected = i == selectedIndex;
                UiKit.ListRow(
                    _canvas,
                    x + CardPad,
                    rowY,
                    rowW,
                    RowHeight,
                    (i + 1).ToString(),
                    options[i],
                    new UiListRowProps(selected, UiColors.Accent, keySize: 24f));

                rowY += RowHeight + RowGap;
            }

            _canvas.DrawTextCenteredY(
                "ENTER Setuju   |   ESC Batalkan",
                x + tradeCardW * 0.5f,
                rowY + 2f,
                footerH,
                0.22f,
                UiColors.TextMuted,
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

            UiKit.Card(
                _canvas,
                x,
                y,
                ChatBoxWidth,
                totalH,
                new UiCardProps(
                    background: UiColors.BgSolid,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1.5f,
                    topAccentColor: UiColors.Accent,
                    topAccentHeight: 2.5f));

            // Header: speaker identity + trust/mood + provider badge
            string trustSign = snapshot.TrustScore > 0 ? "+" : string.Empty;
            string title = "CHAT - "
                + NpcInteractionLabels.FormatSpeakerTitle(snapshot)
                + " | " + NpcInteractionLabels.MoodName(snapshot.Mood).ToUpperInvariant()
                + " (" + trustSign + snapshot.TrustScore + ")";
            string fittedChatTitle = _canvas.FitTextWithEllipsis(title, ChatBoxWidth - 170f, 0.27f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedChatTitle, x + 14f, y + 3f, ChatHeaderHeight - 3f, 0.27f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

            string badge = string.IsNullOrWhiteSpace(providerBadge) ? "OFFLINE" : providerBadge;
            bool isLiveAi = badge.StartsWith("AI:", StringComparison.OrdinalIgnoreCase);
            float badgeW = _canvas.MeasureTextWidth(badge, 0.22f, Font.ChaletLondon) + 14f;
            const float badgeH = 20f;
            float badgeX = x + ChatBoxWidth - 14f - badgeW;
            float badgeY = y + (ChatHeaderHeight - badgeH) * 0.5f + 1f;
            UiKit.Badge(
                _canvas,
                badgeX,
                badgeY,
                badgeW,
                badgeH,
                badge,
                new UiBadgeProps(
                    background: UiColors.Surface,
                    textColor: isLiveAi ? UiColors.Success : UiColors.TextMuted,
                    borderColor: isLiveAi ? UiColors.Matcha : UiColors.OutlineVariant,
                    outlineThickness: 1f,
                    textScale: 0.22f));

            UiKit.Divider(_canvas, x + 14f, y + ChatHeaderHeight, ChatBoxWidth - 28f, 1f, UiColors.Divider);

            float cursorY = y + ChatHeaderHeight + 6f;

            // Optional last 2 chat turns for conversational context
            if (histCount > 0)
            {
                int start = recentHistory.Count - histCount;
                for (int i = start; i < recentHistory.Count; i++)
                {
                    NpcChatTurn turn = recentHistory[i];
                    string prefix = turn.IsPlayer ? "Kamu: " : "NPC: ";
                    Color lineCol = turn.IsPlayer ? UiColors.TextSecondary : UiColors.TextMuted;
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
            UiKit.Card(
                _canvas,
                inputX,
                inputY,
                inputW,
                ChatInputHeight,
                new UiCardProps(background: UiColors.Surface, borderColor: UiColors.Accent, borderThickness: 1.5f));

            float textX = inputX + 12f;
            float maxTextW = inputW - 28f;
            if (string.IsNullOrEmpty(chatBuffer))
            {
                _canvas.DrawTextCenteredY("Ketik pesan untuk NPC...", textX, inputY, ChatInputHeight, 0.30f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                DrawBlinkingCaret(textX, inputY + 9f, ChatInputHeight - 18f, nowMs);
            }
            else
            {
                string visibleText = chatBuffer;
                while (visibleText.Length > 1 && _canvas.MeasureTextWidth(visibleText, 0.30f, Font.ChaletLondon) > maxTextW)
                {
                    visibleText = visibleText.Substring(1);
                }

                _canvas.DrawTextCenteredY(visibleText, textX, inputY, ChatInputHeight, 0.30f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
                float measuredW = _canvas.MeasureTextWidth(visibleText, 0.30f, Font.ChaletLondon);
                DrawBlinkingCaret(textX + measuredW + 2f, inputY + 9f, ChatInputHeight - 18f, nowMs);
            }
        }

        private void DrawBlinkingCaret(float x, float y, float h, long nowMs)
        {
            if (((nowMs / 500L) & 1L) == 0L)
            {
                _canvas.DrawRect(x, y, 2f, h, UiColors.Accent);
            }
        }

        private void DrawDialogueToastInternal(float screenW, string speaker, string bodyText, string rightTag, bool isHostile)
        {
            float toastH = bodyText.Length > 68 ? 86f : 68f;
            float x = (screenW - ToastWidth) * 0.5f;
            float y = ToastBottomY - toastH;

            Color accent = isHostile ? UiColors.DestructiveHover : UiColors.Accent;
            UiKit.Card(
                _canvas,
                x,
                y,
                ToastWidth,
                toastH,
                new UiCardProps(
                    background: UiColors.BgSolid,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1.2f,
                    leftAccentColor: accent,
                    leftAccentWidth: 4f));

            _canvas.DrawText(speaker, x + 18f, y + 8f, 0.25f, isHostile ? UiColors.Warning : UiColors.Accent, Alignment.Left, Font.ChaletLondon);

            if (!string.IsNullOrEmpty(rightTag))
            {
                _canvas.DrawText(rightTag, x + ToastWidth - 16f, y + 8f, 0.25f, UiColors.Success, Alignment.Right, Font.ChaletLondon);
            }

            _canvas.DrawWrappedText(
                bodyText,
                x + 18f,
                y + 30f,
                ToastWidth - 36f,
                0.30f,
                UiColors.Text,
                Alignment.Left,
                Font.ChaletLondon);
        }

        private void DrawActiveQuestCard(float screenW, ActiveNpcQuest quest, float distanceMeters)
        {
            const float cardW = 320f;
            const float cardH = 76f;
            float x = screenW - cardW - 36f;
            float y = 148f;

            UiKit.Card(
                _canvas,
                x,
                y,
                cardW,
                cardH,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1.2f,
                    leftAccentColor: UiColors.Accent,
                    leftAccentWidth: 3.5f));

            string giver = string.IsNullOrWhiteSpace(quest.GiverName) ? "WARGA" : quest.GiverName.ToUpperInvariant();
            string header = _canvas.FitTextWithEllipsis("MISI - " + giver, cardW - 105f, 0.24f, Font.ChaletLondon);
            _canvas.DrawText(header, x + 12f, y + 7f, 0.24f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);

            string rewardTag = quest.RewardCash > 0
                ? "+$" + quest.RewardCash.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                : "TRUST +30";
            _canvas.DrawText(rewardTag, x + cardW - 12f, y + 7f, 0.24f, UiColors.Success, Alignment.Right, Font.ChaletLondon);

            string desc = _canvas.FitTextWithEllipsis(quest.Description ?? string.Empty, cardW - 24f, 0.26f, Font.ChaletLondon);
            _canvas.DrawText(desc, x + 12f, y + 28f, 0.26f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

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
            _canvas.DrawText(fittedSub, x + 12f, y + 51f, 0.22f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
        }
    }
}
