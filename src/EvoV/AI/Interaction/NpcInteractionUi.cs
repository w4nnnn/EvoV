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
        private const float CardWidth = 340f;
        private const float TradeCardWidth = 370f;
        private const float CardRightMargin = 48f;
        private const float CardBottomMargin = 96f;
        private const float ShardHeaderHeight = 36f;
        private const float ShardSubHeaderHeight = 24f;
        private const float ShardIdleRowHeight = 28f;
        private const float ShardActiveRowHeight = 33f;
        private const float ShardRowStep = 34f;
        private const float ShardIdleKeyWidth = 28f;
        private const float ShardActiveKeyWidth = 32f;
        private const float ShardFooterHeight = 20f;

        private const float ChatBoxWidth = 660f;
        private const float ChatBoxBottomY = 930f;
        private const float ChatHeaderHeight = 32f;
        private const float ChatInputHeight = 38f;
        private const float ChatHistoryLineHeight = 23f;

        private const float ToastWidth = 660f;
        private const float ToastBottomY = 900f;
        private const long DefaultToastDurationMs = 4800;

        private static readonly Color ChatPlaceholderOnLight = Color.FromArgb(205, 72, 90, 80);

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

        public bool TryGetActiveToast(long nowMs, out string speaker, out string text, out string tag, out bool isHostile)
        {
            if (_toastExpireMs > nowMs && !string.IsNullOrEmpty(_toastText))
            {
                speaker = _toastSpeaker;
                text = _toastText;
                tag = _toastTag;
                isHostile = _toastIsHostile;
                return true;
            }

            speaker = string.Empty;
            text = string.Empty;
            tag = string.Empty;
            isHostile = false;
            return false;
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
            int aiTradeConfirmSelectedIndex = 0,
            bool skipStage1Draw = false)
        {
            if (skipStage1Draw)
            {
                _contextMenuUi.ResetSmoothing();
                return;
            }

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

        private void DrawShardPickerHeader(
            float x,
            float y,
            float width,
            string title,
            string badgeText,
            Color badgeTextColor)
        {
            float badgeW = string.IsNullOrWhiteSpace(badgeText)
                ? 0f
                : (_canvas.MeasureTextWidth(badgeText, UiType.Caption, Font.ChaletLondon) + 14f);

            UiKit.HeaderStrip(
                _canvas,
                x,
                y,
                width,
                title,
                new UiHeaderProps(
                    height: ShardHeaderHeight,
                    background: UiColors.ShardHeaderBg,
                    textColor: UiColors.Text,
                    textScale: UiType.Title,
                    font: Font.ChaletComprimeCologne,
                    padLeft: 10f,
                    bottomRuleColor: UiColors.Accent,
                    bottomRuleHeight: 2.5f,
                    badgeText: badgeText,
                    badgeWidth: badgeW,
                    badgeHeight: 21f,
                    badgeProps: new UiBadgeProps(
                        background: UiColors.ShardBadgeBg,
                        textColor: badgeTextColor,
                        textScale: UiType.Caption)));
        }

        private void DrawShardSubHeader(float x, float y, float width, string text, Color textColor)
        {
            _canvas.DrawRect(x, y, width, ShardSubHeaderHeight, UiColors.ShardKeyBg);
            string fitted = _canvas.FitTextWithEllipsis(text, width - 20f, UiType.Small, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fitted, x + 10f, y, ShardSubHeaderHeight, UiType.Small, textColor, Alignment.Left, Font.ChaletLondon);
        }

        private void DrawGivePickerCard(
            float screenW,
            NpcContextSnapshot snapshot,
            IReadOnlyList<NpcGiveChoice> choices,
            int selectedIndex)
        {
            int count = choices.Count;
            int clampedSelected = Math.Max(0, Math.Min(count - 1, selectedIndex));
            float rowsHeight = Math.Max(0, count - 1) * ShardRowStep + ShardActiveRowHeight;
            float totalH = ShardHeaderHeight + UiSpace.Sm + rowsHeight + 10f + ShardFooterHeight;
            float x = screenW - CardWidth - CardRightMargin;
            float y = 1080f - totalH - CardBottomMargin;

            string npcTitle = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                ? snapshot.NpcName.ToUpperInvariant()
                : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
            DrawShardPickerHeader(x, y, CardWidth, "BERI KE " + npcTitle, "TAS", UiColors.Success);

            float baseRowY = y + ShardHeaderHeight + UiSpace.Sm;
            for (int i = 0; i < count; i++)
            {
                NpcGiveChoice ch = choices[i];
                bool selected = i == clampedSelected;
                float rowH = selected ? ShardActiveRowHeight : ShardIdleRowHeight;
                float rx = x + (i * -4.5f) + (selected ? 10f : 0f);
                float ry = baseRowY + i * ShardRowStep - (selected ? (ShardActiveRowHeight - ShardIdleRowHeight) * 0.5f : 0f);

                UiKit.ShardRow(
                    _canvas,
                    rx,
                    ry,
                    CardWidth,
                    rowH,
                    (i + 1).ToString(),
                    ch.Label,
                    new UiShardRowProps(
                        selected: selected,
                        accentColor: UiColors.Accent,
                        keyWidth: selected ? ShardActiveKeyWidth : ShardIdleKeyWidth,
                        keyBodyGap: 3f));
            }

            float hintX = x + (count - 1) * -4.5f;
            _canvas.DrawTextCenteredY(
                "ENTER Beri  |  ESC Kembali",
                hintX + 4f,
                baseRowY + rowsHeight + 6f,
                ShardFooterHeight,
                UiType.Caption,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);
        }

        private void DrawTradePickerCard(
            float screenW,
            NpcContextSnapshot snapshot,
            IReadOnlyList<NpcTradeChoice> choices,
            int selectedIndex)
        {
            int count = choices.Count;
            int clampedSelected = Math.Max(0, Math.Min(count - 1, selectedIndex));
            float rowsHeight = Math.Max(0, count - 1) * ShardRowStep + ShardActiveRowHeight;
            float totalH = ShardHeaderHeight + UiSpace.Sm + rowsHeight + 10f + ShardFooterHeight;
            float x = screenW - TradeCardWidth - CardRightMargin;
            float y = 1080f - totalH - CardBottomMargin;

            string npcTitle = !string.IsNullOrWhiteSpace(snapshot.NpcName)
                ? snapshot.NpcName.ToUpperInvariant()
                : NpcInteractionLabels.ArchetypeName(snapshot.Archetype).ToUpperInvariant();
            string cashPill = "$" + Math.Max(0, snapshot.NpcPocketCash).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            DrawShardPickerHeader(x, y, TradeCardWidth, "DAGANG - " + npcTitle, cashPill, UiColors.Success);

            float baseRowY = y + ShardHeaderHeight + UiSpace.Sm;
            for (int i = 0; i < count; i++)
            {
                NpcTradeChoice ch = choices[i];
                bool selected = i == clampedSelected;
                bool isBuy = ch.Direction == NpcTradeDirection.PlayerBuysFromNpc;
                float rowH = selected ? ShardActiveRowHeight : ShardIdleRowHeight;
                float rx = x + (i * -4.5f) + (selected ? 10f : 0f);
                float ry = baseRowY + i * ShardRowStep - (selected ? (ShardActiveRowHeight - ShardIdleRowHeight) * 0.5f : 0f);

                string itemText = ch.AvailableQty > 1 ? $"{ch.ItemLabel} (x{ch.AvailableQty})" : ch.ItemLabel;
                string priceTag = (isBuy ? "BELI $" : "JUAL $") + ch.OpeningPrice.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

                UiKit.ShardRow(
                    _canvas,
                    rx,
                    ry,
                    TradeCardWidth,
                    rowH,
                    (i + 1).ToString(),
                    itemText,
                    new UiShardRowProps(
                        selected: selected,
                        accentColor: isBuy ? UiColors.Accent : UiColors.Matcha,
                        rightTag: priceTag,
                        keyWidth: selected ? ShardActiveKeyWidth : ShardIdleKeyWidth,
                        keyBodyGap: 3f));
            }

            float hintX = x + (count - 1) * -4.5f;
            _canvas.DrawTextCenteredY(
                "ENTER Tawar  |  ESC Kembali",
                hintX + 4f,
                baseRowY + rowsHeight + 6f,
                ShardFooterHeight,
                UiType.Caption,
                UiColors.TextMuted,
                Alignment.Left,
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

            int count = options.Length;
            int clampedSelected = Math.Max(0, Math.Min(count - 1, selectedIndex));
            float rowsHeight = (count - 1) * ShardRowStep + ShardActiveRowHeight;
            float totalH = ShardHeaderHeight + 3f + ShardSubHeaderHeight + UiSpace.Sm + rowsHeight + 10f + ShardFooterHeight;
            float x = screenW - TradeCardWidth - CardRightMargin;
            float y = 1080f - totalH - CardBottomMargin;

            string title = (isBuy ? "BELI: " : "JUAL: ") + choice.ItemLabel.ToUpperInvariant();
            string patPill = $"SABAR {patienceRemaining}/{choice.MaxPatience}";
            Color patCol = patienceRemaining <= 1 ? UiColors.Warning : UiColors.Success;
            DrawShardPickerHeader(x, y, TradeCardWidth, title, patPill, patCol);

            bool haggleTransfer = snapshot != null &&
                ((isBuy && currentPrice > snapshot.PlayerCash) || (!isBuy && currentPrice > snapshot.NpcPocketCash));
            string paySuffix = haggleTransfer ? " [TRANSFER]" : " [TUNAI]";
            string subLine = $"Harga NPC saat ini: ${currentPrice.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}{paySuffix}";
            DrawShardSubHeader(x - 2f, y + ShardHeaderHeight + 3f, TradeCardWidth, subLine, haggleTransfer ? UiColors.Success : UiColors.TextSecondary);

            float baseRowY = y + ShardHeaderHeight + 3f + ShardSubHeaderHeight + UiSpace.Sm;
            for (int i = 0; i < count; i++)
            {
                bool selected = i == clampedSelected;
                bool isRisky = i == 2;
                float rowH = selected ? ShardActiveRowHeight : ShardIdleRowHeight;
                float rx = x + (i * -4.5f) + (selected ? 10f : 0f);
                float ry = baseRowY + i * ShardRowStep - (selected ? (ShardActiveRowHeight - ShardIdleRowHeight) * 0.5f : 0f);

                UiKit.ShardRow(
                    _canvas,
                    rx,
                    ry,
                    TradeCardWidth,
                    rowH,
                    (i + 1).ToString(),
                    options[i],
                    new UiShardRowProps(
                        selected: selected,
                        accentColor: isRisky ? UiColors.Warning : UiColors.Accent,
                        isWarning: isRisky,
                        keyWidth: selected ? ShardActiveKeyWidth : ShardIdleKeyWidth,
                        keyBodyGap: 3f));
            }

            float hintX = x + (count - 1) * -4.5f;
            _canvas.DrawTextCenteredY(
                "1-4 / ENTER Pilih  |  ESC Kembali",
                hintX + 4f,
                baseRowY + rowsHeight + 6f,
                ShardFooterHeight,
                UiType.Caption,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);
        }

        private void DrawAiTradeConfirmCard(
            float screenW,
            NpcContextSnapshot snapshot,
            NpcTradeProposal proposal,
            int selectedIndex)
        {
            bool isBuy = proposal.Direction == NpcTradeDirection.PlayerBuysFromNpc;
            string[] options =
            {
                $"Setuju & Transaksi (${proposal.Price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)})",
                "Tawar Lagi di Chat AI"
            };

            int count = options.Length;
            int clampedSelected = Math.Max(0, Math.Min(count - 1, selectedIndex));
            float rowsHeight = (count - 1) * ShardRowStep + ShardActiveRowHeight;
            float totalH = ShardHeaderHeight + 3f + ShardSubHeaderHeight + UiSpace.Sm + rowsHeight + 10f + ShardFooterHeight;
            float x = screenW - TradeCardWidth - CardRightMargin;
            float y = 1080f - totalH - CardBottomMargin;

            string pill = proposal.Status == NpcTradeStatus.Accepted ? "DEAL AI" : "TAWARAN AI";
            string title = (isBuy ? "BELI " : "JUAL ") + $"{proposal.Quantity}x {proposal.ItemLabel}".ToUpperInvariant();
            DrawShardPickerHeader(x, y, TradeCardWidth, title, pill, UiColors.Success);

            string npcName = snapshot != null && !string.IsNullOrWhiteSpace(snapshot.NpcName) ? snapshot.NpcName : "NPC";
            bool aiTransfer = snapshot != null &&
                ((isBuy && proposal.Price > snapshot.PlayerCash) || (!isBuy && proposal.Price > snapshot.NpcPocketCash));
            string aiPaySuffix = aiTransfer ? " [TRANSFER]" : " [TUNAI]";
            string subLine = $"{npcName} menawarkan ${(proposal.Price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture))}{aiPaySuffix}";
            DrawShardSubHeader(x - 2f, y + ShardHeaderHeight + 3f, TradeCardWidth, subLine, aiTransfer ? UiColors.Success : UiColors.TextSecondary);

            float baseRowY = y + ShardHeaderHeight + 3f + ShardSubHeaderHeight + UiSpace.Sm;
            for (int i = 0; i < count; i++)
            {
                bool selected = i == clampedSelected;
                float rowH = selected ? ShardActiveRowHeight : ShardIdleRowHeight;
                float rx = x + (i * -4.5f) + (selected ? 10f : 0f);
                float ry = baseRowY + i * ShardRowStep - (selected ? (ShardActiveRowHeight - ShardIdleRowHeight) * 0.5f : 0f);

                UiKit.ShardRow(
                    _canvas,
                    rx,
                    ry,
                    TradeCardWidth,
                    rowH,
                    (i + 1).ToString(),
                    options[i],
                    new UiShardRowProps(
                        selected: selected,
                        accentColor: UiColors.Accent,
                        keyWidth: selected ? ShardActiveKeyWidth : ShardIdleKeyWidth,
                        keyBodyGap: 3f));
            }

            float hintX = x + (count - 1) * -4.5f;
            _canvas.DrawTextCenteredY(
                "ENTER Setuju  |  ESC Batalkan",
                hintX + 4f,
                baseRowY + rowsHeight + 6f,
                ShardFooterHeight,
                UiType.Caption,
                UiColors.TextMuted,
                Alignment.Left,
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
            float histShardH = histCount > 0 ? (histCount * ChatHistoryLineHeight + 10f) : 0f;
            float histGap = histCount > 0 ? 3f : 0f;
            float totalH = ChatHeaderHeight + histGap + histShardH + 3f + ChatInputHeight;
            float x = (screenW - ChatBoxWidth) * 0.5f;
            float y = ChatBoxBottomY - totalH;

            // Borderless Sharp Shard header strip
            string trustSign = snapshot.TrustScore > 0 ? "+" : string.Empty;
            string title = "CHAT - "
                + NpcInteractionLabels.FormatSpeakerTitle(snapshot)
                + " | " + NpcInteractionLabels.MoodName(snapshot.Mood).ToUpperInvariant()
                + " (" + trustSign + snapshot.TrustScore + ")";
            string badge = string.IsNullOrWhiteSpace(providerBadge) ? "OFFLINE" : providerBadge;
            bool isLiveAi = badge.StartsWith("AI:", StringComparison.OrdinalIgnoreCase);
            float badgeW = _canvas.MeasureTextWidth(badge, UiType.Caption, Font.ChaletLondon) + 14f;

            UiKit.HeaderStrip(
                _canvas,
                x,
                y,
                ChatBoxWidth,
                title,
                new UiHeaderProps(
                    height: ChatHeaderHeight,
                    background: UiColors.ShardHeaderBg,
                    textColor: UiColors.Text,
                    textScale: 0.34f,
                    font: Font.ChaletComprimeCologne,
                    padLeft: 12f,
                    bottomRuleColor: UiColors.Accent,
                    bottomRuleHeight: 2f,
                    badgeText: badge,
                    badgeWidth: badgeW,
                    badgeHeight: 20f,
                    badgeProps: new UiBadgeProps(
                        background: UiColors.ShardBadgeBg,
                        textColor: isLiveAi ? UiColors.Success : UiColors.TextMuted,
                        textScale: UiType.Caption)));

            float cursorY = y + ChatHeaderHeight + 3f;

            // Optional detached dark history shard (zero outer border)
            if (histCount > 0)
            {
                _canvas.DrawRect(x - 2f, cursorY, ChatBoxWidth, histShardH, UiColors.ShardBodyBg);
                float lineY = cursorY + 5f;
                int start = recentHistory.Count - histCount;
                for (int i = start; i < recentHistory.Count; i++)
                {
                    NpcChatTurn turn = recentHistory[i];
                    string prefix = turn.IsPlayer ? "Kamu: " : "NPC: ";
                    Color lineCol = turn.IsPlayer ? UiColors.TextSecondary : UiColors.TextMuted;
                    string fitted = _canvas.FitTextWithEllipsis(prefix + turn.Text, ChatBoxWidth - 28f, 0.25f, Font.ChaletLondon);
                    _canvas.DrawText(fitted, x + 12f, lineY, 0.25f, lineCol, Alignment.Left, Font.ChaletLondon);
                    lineY += ChatHistoryLineHeight;
                }

                cursorY += histShardH + 3f;
            }

            // High-contrast active light input shard staggered -4px + blinking 2px Hot Pink caret
            float inputX = x - 4f;
            float inputY = cursorY;
            _canvas.DrawRect(inputX, inputY, ChatBoxWidth, ChatInputHeight, UiColors.ShardActiveBg);

            float textX = inputX + 12f;
            float maxTextW = ChatBoxWidth - 28f;
            if (string.IsNullOrEmpty(chatBuffer))
            {
                _canvas.DrawTextCenteredY("Ketik pesan untuk NPC...", textX, inputY, ChatInputHeight, 0.30f, ChatPlaceholderOnLight, Alignment.Left, Font.ChaletLondon);
                DrawBlinkingCaret(textX, inputY + 8f, ChatInputHeight - 16f, nowMs);
            }
            else
            {
                string visibleText = chatBuffer;
                while (visibleText.Length > 1 && _canvas.MeasureTextWidth(visibleText, 0.30f, Font.ChaletLondon) > maxTextW)
                {
                    visibleText = visibleText.Substring(1);
                }

                _canvas.DrawTextCenteredY(visibleText, textX, inputY, ChatInputHeight, 0.30f, UiColors.ShardActiveText, Alignment.Left, Font.ChaletLondon);
                float measuredW = _canvas.MeasureTextWidth(visibleText, 0.30f, Font.ChaletLondon);
                DrawBlinkingCaret(textX + measuredW + 2f, inputY + 8f, ChatInputHeight - 16f, nowMs);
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
            const float speakerH = 26f;
            const float shardGap = 3f;
            float bodyH = bodyText.Length > 68 ? 64f : 46f;
            float totalH = speakerH + shardGap + bodyH;
            float x = (screenW - ToastWidth) * 0.5f;
            float y = ToastBottomY - totalH;

            Color accent = isHostile ? UiColors.DestructiveHover : UiColors.Accent;
            string safeSpeaker = string.IsNullOrWhiteSpace(speaker) ? "WARGA" : speaker.Trim().ToUpperInvariant();
            float maxSpeakerW = string.IsNullOrEmpty(rightTag) ? ToastWidth : (ToastWidth - 130f);
            float speakerW = Math.Max(90f, Math.Min(maxSpeakerW, _canvas.MeasureTextWidth(safeSpeaker, 0.30f, Font.ChaletComprimeCologne) + 22f));
            string fittedSpeaker = _canvas.FitTextWithEllipsis(safeSpeaker, speakerW - 18f, 0.30f, Font.ChaletComprimeCologne);

            // Detached speaker accent shard
            _canvas.DrawRect(x, y, speakerW, speakerH, accent);
            _canvas.DrawTextCenteredY(fittedSpeaker, x + 10f, y, speakerH, 0.30f, UiColors.OnAccent, Alignment.Left, Font.ChaletComprimeCologne);

            // Optional detached dark tag shard
            if (!string.IsNullOrEmpty(rightTag))
            {
                float tagW = _canvas.MeasureTextWidth(rightTag, UiType.Caption, Font.ChaletLondon) + 16f;
                float tagX = x + speakerW + shardGap;
                _canvas.DrawRect(tagX, y, tagW, speakerH, UiColors.ShardKeyBg);
                _canvas.DrawTextCenteredY(rightTag, tagX + tagW * 0.5f, y, speakerH, UiType.Caption, UiColors.Success, Alignment.Center, Font.ChaletLondon);
            }

            // Staggered borderless dark body shard (zero outer border, zero thick left bar)
            float bodyX = x - 4f;
            float bodyY = y + speakerH + shardGap;
            _canvas.DrawRect(bodyX, bodyY, ToastWidth, bodyH, UiColors.ShardBodyBg);
            _canvas.DrawWrappedText(
                bodyText,
                bodyX + 14f,
                bodyY + 9f,
                ToastWidth - 28f,
                0.30f,
                UiColors.Text,
                Alignment.Left,
                Font.ChaletLondon);
        }

        private void DrawActiveQuestCard(float screenW, ActiveNpcQuest quest, float distanceMeters)
        {
            const float cardW = 320f;
            const float headerH = 28f;
            const float shardGap = 3f;
            const float bodyH = 48f;
            float x = screenW - cardW - 36f;
            float y = 148f;

            string giver = string.IsNullOrWhiteSpace(quest.GiverName) ? "WARGA" : quest.GiverName.Trim().ToUpperInvariant();
            string rewardTag = quest.RewardCash > 0
                ? "+$" + quest.RewardCash.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                : "TRUST +30";
            float rewardW = _canvas.MeasureTextWidth(rewardTag, 0.21f, Font.ChaletLondon) + 14f;

            // Borderless Sharp Shard quest header strip
            UiKit.HeaderStrip(
                _canvas,
                x,
                y,
                cardW,
                "MISI - " + giver,
                new UiHeaderProps(
                    height: headerH,
                    background: UiColors.ShardHeaderBg,
                    textColor: UiColors.Text,
                    textScale: 0.30f,
                    font: Font.ChaletComprimeCologne,
                    padLeft: 10f,
                    bottomRuleColor: UiColors.Accent,
                    bottomRuleHeight: 2f,
                    badgeText: rewardTag,
                    badgeWidth: rewardW,
                    badgeHeight: 19f,
                    badgeProps: new UiBadgeProps(
                        background: UiColors.ShardBadgeBg,
                        textColor: UiColors.Success,
                        textScale: 0.21f)));

            // Staggered borderless dark quest body shard
            float bodyX = x - 3f;
            float bodyY = y + headerH + shardGap;
            _canvas.DrawRect(bodyX, bodyY, cardW, bodyH, UiColors.ShardBodyBg);

            string desc = _canvas.FitTextWithEllipsis(quest.Description ?? string.Empty, cardW - 20f, 0.26f, Font.ChaletLondon);
            _canvas.DrawText(desc, bodyX + 10f, bodyY + 6f, 0.26f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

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

            string fittedSub = _canvas.FitTextWithEllipsis(sub, cardW - 20f, 0.22f, Font.ChaletLondon);
            _canvas.DrawText(fittedSub, bodyX + 10f, bodyY + 27f, 0.22f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
        }
    }
}
