using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EvoV.Overlay
{
    public readonly struct OverlayNpcPrompt
    {
        public OverlayNpcPrompt(
            bool visible,
            string key,
            string title,
            string subtitle,
            string tone,
            float x,
            float y)
        {
            Visible = visible;
            Key = string.IsNullOrWhiteSpace(key) ? "E" : key.Trim();
            Title = title ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
            Tone = string.IsNullOrWhiteSpace(tone) ? "primary" : tone;
            X = QuantizeCoord(x);
            Y = QuantizeCoord(y);
        }

        public bool Visible { get; }
        public string Key { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public string Tone { get; }
        public float X { get; }
        public float Y { get; }

        private static float QuantizeCoord(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return 0.5f;
            float clamped = v < 0f ? 0f : (v > 1f ? 1f : v);
            return (float)(Math.Round(clamped * 500.0) / 500.0);
        }
    }

    public readonly struct OverlayNpcMenuItem
    {
        public OverlayNpcMenuItem(
            string key,
            string label,
            bool isSubmenu,
            bool isBack,
            bool isHostile,
            string rightTag)
        {
            Key = key ?? string.Empty;
            Label = label ?? string.Empty;
            IsSubmenu = isSubmenu;
            IsBack = isBack;
            IsHostile = isHostile;
            RightTag = rightTag ?? string.Empty;
        }

        public string Key { get; }
        public string Label { get; }
        public bool IsSubmenu { get; }
        public bool IsBack { get; }
        public bool IsHostile { get; }
        public string RightTag { get; }
    }

    public readonly struct OverlayNpcMenu
    {
        public OverlayNpcMenu(
            bool visible,
            string title,
            string badge,
            string badgeTone,
            string category,
            int selectedIndex,
            bool hasAnchor,
            float x,
            float y,
            IReadOnlyList<OverlayNpcMenuItem> items,
            string subLine = "",
            string subTone = "muted",
            string footerHint = "")
        {
            Visible = visible;
            Title = title ?? string.Empty;
            Badge = badge ?? string.Empty;
            BadgeTone = string.IsNullOrWhiteSpace(badgeTone) ? "muted" : badgeTone;
            Category = string.IsNullOrWhiteSpace(category) ? "root" : category;
            SelectedIndex = selectedIndex < 0 ? 0 : selectedIndex;
            HasAnchor = hasAnchor;
            X = QuantizeCoord(x);
            Y = QuantizeCoord(y);
            Items = items;
            SubLine = subLine ?? string.Empty;
            SubTone = string.IsNullOrWhiteSpace(subTone) ? "muted" : subTone;
            FooterHint = footerHint ?? string.Empty;
        }

        public bool Visible { get; }
        public string Title { get; }
        public string Badge { get; }
        public string BadgeTone { get; }
        public string Category { get; }
        public int SelectedIndex { get; }
        public bool HasAnchor { get; }
        public float X { get; }
        public float Y { get; }
        public IReadOnlyList<OverlayNpcMenuItem> Items { get; }
        public string SubLine { get; }
        public string SubTone { get; }
        public string FooterHint { get; }

        private static float QuantizeCoord(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return 0.5f;
            float clamped = v < 0f ? 0f : (v > 1f ? 1f : v);
            return (float)(Math.Round(clamped * 500.0) / 500.0);
        }
    }

    public readonly struct OverlayNpcDialogue
    {
        public OverlayNpcDialogue(
            bool visible,
            string speaker,
            string text,
            string tag,
            bool isHostile,
            bool isThinking)
        {
            Visible = visible;
            Speaker = speaker ?? string.Empty;
            Text = text ?? string.Empty;
            Tag = tag ?? string.Empty;
            IsHostile = isHostile;
            IsThinking = isThinking;
        }

        public bool Visible { get; }
        public string Speaker { get; }
        public string Text { get; }
        public string Tag { get; }
        public bool IsHostile { get; }
        public bool IsThinking { get; }
    }

    public readonly struct OverlayNpcQuest
    {
        public OverlayNpcQuest(
            bool visible,
            string giver,
            string rewardTag,
            string description,
            string subText)
        {
            Visible = visible;
            Giver = giver ?? string.Empty;
            RewardTag = rewardTag ?? string.Empty;
            Description = description ?? string.Empty;
            SubText = subText ?? string.Empty;
        }

        public bool Visible { get; }
        public string Giver { get; }
        public string RewardTag { get; }
        public string Description { get; }
        public string SubText { get; }
    }

    public readonly struct OverlayNpcChatTurn
    {
        public OverlayNpcChatTurn(bool isPlayer, string text)
        {
            IsPlayer = isPlayer;
            Text = text ?? string.Empty;
        }

        public bool IsPlayer { get; }
        public string Text { get; }
    }

    public readonly struct OverlayNpcChat
    {
        public OverlayNpcChat(
            bool visible,
            string speaker,
            string moodBadge,
            string moodTone,
            string providerBadge,
            bool isLiveAi,
            string buffer,
            int maxLength,
            IReadOnlyList<OverlayNpcChatTurn> history)
        {
            Visible = visible;
            Speaker = speaker ?? string.Empty;
            MoodBadge = moodBadge ?? string.Empty;
            MoodTone = string.IsNullOrWhiteSpace(moodTone) ? "muted" : moodTone;
            ProviderBadge = string.IsNullOrWhiteSpace(providerBadge) ? "OFFLINE" : providerBadge;
            IsLiveAi = isLiveAi;
            Buffer = buffer ?? string.Empty;
            MaxLength = maxLength > 0 ? maxLength : 110;
            History = history;
        }

        public bool Visible { get; }
        public string Speaker { get; }
        public string MoodBadge { get; }
        public string MoodTone { get; }
        public string ProviderBadge { get; }
        public bool IsLiveAi { get; }
        public string Buffer { get; }
        public int MaxLength { get; }
        public IReadOnlyList<OverlayNpcChatTurn> History { get; }
    }

    public readonly struct OverlayNpcTradeItem
    {
        public OverlayNpcTradeItem(
            string key,
            int index,
            bool isBuy,
            string icon,
            string label,
            int quantity,
            int price,
            bool isIllegal,
            bool useTransfer,
            int maxQty = -1,
            int unitWeightGrams = 0,
            string payMethod = "",
            string blockReason = "")
        {
            Key = key ?? string.Empty;
            Index = index < 0 ? 0 : index;
            IsBuy = isBuy;
            Icon = icon ?? string.Empty;
            Label = label ?? string.Empty;
            Quantity = Math.Max(1, quantity);
            Price = Math.Max(0, price);
            IsIllegal = isIllegal;
            UseTransfer = useTransfer;
            MaxQty = maxQty < 0 ? Quantity : Math.Max(0, maxQty);
            UnitWeightGrams = Math.Max(0, unitWeightGrams);
            PayMethod = string.IsNullOrWhiteSpace(payMethod)
                ? (useTransfer ? "bank" : (!isBuy && isIllegal ? "dirty" : "cash"))
                : payMethod;
            BlockReason = blockReason ?? string.Empty;
        }

        public string Key { get; }
        public int Index { get; }
        public bool IsBuy { get; }
        public string Icon { get; }
        public string Label { get; }
        public int Quantity { get; }
        public int Price { get; }
        public bool IsIllegal { get; }
        public bool UseTransfer { get; }
        public int MaxQty { get; }
        public int UnitWeightGrams { get; }
        public string PayMethod { get; }
        public string BlockReason { get; }
    }

    public readonly struct OverlayNpcTradeOption
    {
        public OverlayNpcTradeOption(
            string key,
            string label,
            string priceTag,
            string deltaTag,
            bool isRisky)
        {
            Key = key ?? string.Empty;
            Label = label ?? string.Empty;
            PriceTag = priceTag ?? string.Empty;
            DeltaTag = deltaTag ?? string.Empty;
            IsRisky = isRisky;
        }

        public string Key { get; }
        public string Label { get; }
        public string PriceTag { get; }
        public string DeltaTag { get; }
        public bool IsRisky { get; }
    }

    public readonly struct OverlayNpcTrade
    {
        public OverlayNpcTrade(
            bool visible,
            string mode,
            string npcName,
            string badge,
            string badgeTone,
            int playerCash,
            int playerBank,
            int npcCash,
            int selectedIndex,
            IReadOnlyList<OverlayNpcTradeItem> items = null,
            bool activeIsBuy = true,
            string activeIcon = "",
            string activeLabel = "",
            int activeQty = 1,
            int openingPrice = 0,
            int currentPrice = 0,
            bool activeIsIllegal = false,
            bool activeUseTransfer = false,
            int patience = 0,
            int maxPatience = 0,
            IReadOnlyList<OverlayNpcTradeOption> options = null,
            int npcTransferRemaining = 0,
            int npcPocketSlotsUsed = 0,
            int npcPocketSlotsMax = 10,
            int npcPocketWeightGrams = 0,
            int npcPocketMaxWeightGrams = 12000,
            int playerWeightGrams = 0,
            int playerMaxWeightGrams = 45000,
            string activePayMethod = "")
        {
            Visible = visible;
            Mode = string.IsNullOrWhiteSpace(mode) ? "picker" : mode;
            NpcName = npcName ?? string.Empty;
            Badge = badge ?? string.Empty;
            BadgeTone = string.IsNullOrWhiteSpace(badgeTone) ? "muted" : badgeTone;
            PlayerCash = Math.Max(0, playerCash);
            PlayerBank = Math.Max(0, playerBank);
            NpcCash = Math.Max(0, npcCash);
            SelectedIndex = selectedIndex < 0 ? 0 : selectedIndex;
            Items = items;
            ActiveIsBuy = activeIsBuy;
            ActiveIcon = activeIcon ?? string.Empty;
            ActiveLabel = activeLabel ?? string.Empty;
            ActiveQty = Math.Max(1, activeQty);
            OpeningPrice = Math.Max(0, openingPrice);
            CurrentPrice = Math.Max(0, currentPrice);
            ActiveIsIllegal = activeIsIllegal;
            ActiveUseTransfer = activeUseTransfer;
            Patience = Math.Max(0, patience);
            MaxPatience = Math.Max(0, maxPatience);
            Options = options;
            NpcTransferRemaining = Math.Max(0, npcTransferRemaining);
            NpcPocketSlotsUsed = Math.Max(0, npcPocketSlotsUsed);
            NpcPocketSlotsMax = Math.Max(1, npcPocketSlotsMax);
            NpcPocketWeightGrams = Math.Max(0, npcPocketWeightGrams);
            NpcPocketMaxWeightGrams = Math.Max(1000, npcPocketMaxWeightGrams);
            PlayerWeightGrams = Math.Max(0, playerWeightGrams);
            PlayerMaxWeightGrams = Math.Max(1000, playerMaxWeightGrams);
            ActivePayMethod = string.IsNullOrWhiteSpace(activePayMethod)
                ? (activeUseTransfer ? "bank" : (!activeIsBuy && activeIsIllegal ? "dirty" : "cash"))
                : activePayMethod;
        }

        public bool Visible { get; }
        public string Mode { get; }
        public string NpcName { get; }
        public string Badge { get; }
        public string BadgeTone { get; }
        public int PlayerCash { get; }
        public int PlayerBank { get; }
        public int NpcCash { get; }
        public int SelectedIndex { get; }
        public IReadOnlyList<OverlayNpcTradeItem> Items { get; }
        public bool ActiveIsBuy { get; }
        public string ActiveIcon { get; }
        public string ActiveLabel { get; }
        public int ActiveQty { get; }
        public int OpeningPrice { get; }
        public int CurrentPrice { get; }
        public bool ActiveIsIllegal { get; }
        public bool ActiveUseTransfer { get; }
        public int Patience { get; }
        public int MaxPatience { get; }
        public IReadOnlyList<OverlayNpcTradeOption> Options { get; }
        public int NpcTransferRemaining { get; }
        public int NpcPocketSlotsUsed { get; }
        public int NpcPocketSlotsMax { get; }
        public int NpcPocketWeightGrams { get; }
        public int NpcPocketMaxWeightGrams { get; }
        public int PlayerWeightGrams { get; }
        public int PlayerMaxWeightGrams { get; }
        public string ActivePayMethod { get; }
    }

    /// <summary>
    /// Immutable snapshot of NPC interaction overlay state (Stage 1: World Prompt, Command Menu,
    /// Dialogue/Thinking Toast, Active Quest Card; Stage 2: AI Free Chat Composer;
    /// Stage 3: Dual-Wing Street Deal Trade/Haggle/AI Confirm &amp; Give Picker) serialized to JSON.
    /// </summary>
    public readonly struct OverlayNpcSnapshot
    {
        public OverlayNpcSnapshot(
            bool isSandboxActive,
            OverlayNpcPrompt prompt = default,
            OverlayNpcMenu menu = default,
            OverlayNpcDialogue dialogue = default,
            OverlayNpcQuest quest = default,
            OverlayNpcChat chat = default,
            OverlayNpcTrade trade = default)
        {
            IsSandboxActive = isSandboxActive;
            Prompt = prompt;
            Menu = menu;
            Dialogue = dialogue;
            Quest = quest;
            Chat = chat;
            Trade = trade;
        }

        public bool IsSandboxActive { get; }
        public OverlayNpcPrompt Prompt { get; }
        public OverlayNpcMenu Menu { get; }
        public OverlayNpcDialogue Dialogue { get; }
        public OverlayNpcQuest Quest { get; }
        public OverlayNpcChat Chat { get; }
        public OverlayNpcTrade Trade { get; }

        public bool HasAnyVisibleElement =>
            IsSandboxActive && (Prompt.Visible || Menu.Visible || Dialogue.Visible || Quest.Visible || Chat.Visible || Trade.Visible);

        public static string BuildEmptyJson(bool isSandboxActive)
        {
            return isSandboxActive
                ? "{\"type\":\"npc_state\",\"sandbox\":true,\"prompt\":null,\"menu\":null,\"dialogue\":null,\"quest\":null,\"chat\":null,\"trade\":null}"
                : "{\"type\":\"npc_state\",\"sandbox\":false,\"prompt\":null,\"menu\":null,\"dialogue\":null,\"quest\":null,\"chat\":null,\"trade\":null}";
        }

        /// <summary>
        /// Lightweight (~42 byte) high-precision (0..10000) world-anchor update packet for the
        /// 3D-tracked NPC prompt, bypassing React re-renders for 60+ FPS camera tracking.
        /// </summary>
        public static string BuildAnchorJson(int promptXNorm, int promptYNorm)
        {
            int px = promptXNorm < 0 ? 0 : (promptXNorm > 10000 ? 10000 : promptXNorm);
            int py = promptYNorm < 0 ? 0 : (promptYNorm > 10000 ? 10000 : promptYNorm);
            return string.Concat(
                "{\"type\":\"npc_anchor\",\"px\":",
                px.ToString(CultureInfo.InvariantCulture),
                ",\"py\":",
                py.ToString(CultureInfo.InvariantCulture),
                "}");
        }

        public string ToJson()
        {
            if (!HasAnyVisibleElement)
            {
                return BuildEmptyJson(IsSandboxActive);
            }

            var sb = new StringBuilder(512);
            sb.Append("{\"type\":\"npc_state\",\"sandbox\":true");

            sb.Append(",\"prompt\":");
            if (Prompt.Visible && !string.IsNullOrWhiteSpace(Prompt.Title))
            {
                sb.Append("{\"key\":");
                OverlayHudSnapshot.AppendJsonString(sb, Prompt.Key);
                sb.Append(",\"title\":");
                OverlayHudSnapshot.AppendJsonString(sb, Prompt.Title);
                sb.Append(",\"subtitle\":");
                OverlayHudSnapshot.AppendJsonString(sb, Prompt.Subtitle);
                sb.Append(",\"tone\":");
                OverlayHudSnapshot.AppendJsonString(sb, Prompt.Tone);
                sb.Append(",\"x\":").Append(FormatCoord(Prompt.X));
                sb.Append(",\"y\":").Append(FormatCoord(Prompt.Y));
                sb.Append('}');
            }
            else
            {
                sb.Append("null");
            }

            sb.Append(",\"menu\":");
            if (Menu.Visible && Menu.Items != null && Menu.Items.Count > 0)
            {
                int clampedIndex = Math.Max(0, Math.Min(Menu.Items.Count - 1, Menu.SelectedIndex));
                sb.Append("{\"title\":");
                OverlayHudSnapshot.AppendJsonString(sb, Menu.Title);
                sb.Append(",\"badge\":");
                OverlayHudSnapshot.AppendJsonString(sb, Menu.Badge);
                sb.Append(",\"badgeTone\":");
                OverlayHudSnapshot.AppendJsonString(sb, Menu.BadgeTone);
                sb.Append(",\"category\":");
                OverlayHudSnapshot.AppendJsonString(sb, Menu.Category);
                sb.Append(",\"selectedIndex\":").Append(clampedIndex.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"hasAnchor\":").Append(Menu.HasAnchor ? "true" : "false");
                sb.Append(",\"x\":").Append(FormatCoord(Menu.X));
                sb.Append(",\"y\":").Append(FormatCoord(Menu.Y));
                sb.Append(",\"subLine\":");
                OverlayHudSnapshot.AppendJsonString(sb, Menu.SubLine);
                sb.Append(",\"subTone\":");
                OverlayHudSnapshot.AppendJsonString(sb, Menu.SubTone);
                sb.Append(",\"footerHint\":");
                OverlayHudSnapshot.AppendJsonString(sb, Menu.FooterHint);
                sb.Append(",\"items\":[");
                for (int i = 0; i < Menu.Items.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    OverlayNpcMenuItem item = Menu.Items[i];
                    sb.Append("{\"key\":");
                    OverlayHudSnapshot.AppendJsonString(sb, item.Key);
                    sb.Append(",\"label\":");
                    OverlayHudSnapshot.AppendJsonString(sb, item.Label);
                    sb.Append(",\"isSubmenu\":").Append(item.IsSubmenu ? "true" : "false");
                    sb.Append(",\"isBack\":").Append(item.IsBack ? "true" : "false");
                    sb.Append(",\"isHostile\":").Append(item.IsHostile ? "true" : "false");
                    sb.Append(",\"rightTag\":");
                    OverlayHudSnapshot.AppendJsonString(sb, item.RightTag);
                    sb.Append('}');
                }
                sb.Append("]}");
            }
            else
            {
                sb.Append("null");
            }

            sb.Append(",\"dialogue\":");
            if (Dialogue.Visible && (!string.IsNullOrWhiteSpace(Dialogue.Text) || Dialogue.IsThinking))
            {
                sb.Append("{\"speaker\":");
                OverlayHudSnapshot.AppendJsonString(sb, Dialogue.Speaker);
                sb.Append(",\"text\":");
                OverlayHudSnapshot.AppendJsonString(sb, Dialogue.Text);
                sb.Append(",\"tag\":");
                OverlayHudSnapshot.AppendJsonString(sb, Dialogue.Tag);
                sb.Append(",\"isHostile\":").Append(Dialogue.IsHostile ? "true" : "false");
                sb.Append(",\"isThinking\":").Append(Dialogue.IsThinking ? "true" : "false");
                sb.Append('}');
            }
            else
            {
                sb.Append("null");
            }

            sb.Append(",\"quest\":");
            if (Quest.Visible && !string.IsNullOrWhiteSpace(Quest.Description))
            {
                sb.Append("{\"giver\":");
                OverlayHudSnapshot.AppendJsonString(sb, Quest.Giver);
                sb.Append(",\"rewardTag\":");
                OverlayHudSnapshot.AppendJsonString(sb, Quest.RewardTag);
                sb.Append(",\"description\":");
                OverlayHudSnapshot.AppendJsonString(sb, Quest.Description);
                sb.Append(",\"subText\":");
                OverlayHudSnapshot.AppendJsonString(sb, Quest.SubText);
                sb.Append('}');
            }
            else
            {
                sb.Append("null");
            }

            sb.Append(",\"chat\":");
            if (Chat.Visible)
            {
                sb.Append("{\"speaker\":");
                OverlayHudSnapshot.AppendJsonString(sb, Chat.Speaker);
                sb.Append(",\"moodBadge\":");
                OverlayHudSnapshot.AppendJsonString(sb, Chat.MoodBadge);
                sb.Append(",\"moodTone\":");
                OverlayHudSnapshot.AppendJsonString(sb, Chat.MoodTone);
                sb.Append(",\"providerBadge\":");
                OverlayHudSnapshot.AppendJsonString(sb, Chat.ProviderBadge);
                sb.Append(",\"isLiveAi\":").Append(Chat.IsLiveAi ? "true" : "false");
                sb.Append(",\"buffer\":");
                OverlayHudSnapshot.AppendJsonString(sb, Chat.Buffer);
                sb.Append(",\"maxLength\":").Append(Chat.MaxLength.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"history\":[");
                if (Chat.History != null)
                {
                    for (int i = 0; i < Chat.History.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        OverlayNpcChatTurn turn = Chat.History[i];
                        sb.Append("{\"isPlayer\":").Append(turn.IsPlayer ? "true" : "false");
                        sb.Append(",\"text\":");
                        OverlayHudSnapshot.AppendJsonString(sb, turn.Text);
                        sb.Append('}');
                    }
                }
                sb.Append("]}");
            }
            else
            {
                sb.Append("null");
            }

            sb.Append(",\"trade\":");
            if (Trade.Visible)
            {
                sb.Append("{\"mode\":");
                OverlayHudSnapshot.AppendJsonString(sb, Trade.Mode);
                sb.Append(",\"npcName\":");
                OverlayHudSnapshot.AppendJsonString(sb, Trade.NpcName);
                sb.Append(",\"badge\":");
                OverlayHudSnapshot.AppendJsonString(sb, Trade.Badge);
                sb.Append(",\"badgeTone\":");
                OverlayHudSnapshot.AppendJsonString(sb, Trade.BadgeTone);
                sb.Append(",\"playerCash\":").Append(Trade.PlayerCash.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"playerBank\":").Append(Trade.PlayerBank.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"npcCash\":").Append(Trade.NpcCash.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"selectedIndex\":").Append(Trade.SelectedIndex.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"activeIsBuy\":").Append(Trade.ActiveIsBuy ? "true" : "false");
                sb.Append(",\"activeIcon\":");
                OverlayHudSnapshot.AppendJsonString(sb, Trade.ActiveIcon);
                sb.Append(",\"activeLabel\":");
                OverlayHudSnapshot.AppendJsonString(sb, Trade.ActiveLabel);
                sb.Append(",\"activeQty\":").Append(Trade.ActiveQty.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"openingPrice\":").Append(Trade.OpeningPrice.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"currentPrice\":").Append(Trade.CurrentPrice.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"activeIsIllegal\":").Append(Trade.ActiveIsIllegal ? "true" : "false");
                sb.Append(",\"activeUseTransfer\":").Append(Trade.ActiveUseTransfer ? "true" : "false");
                sb.Append(",\"activePayMethod\":");
                OverlayHudSnapshot.AppendJsonString(sb, Trade.ActivePayMethod);
                sb.Append(",\"patience\":").Append(Trade.Patience.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"maxPatience\":").Append(Trade.MaxPatience.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"npcTransferRemaining\":").Append(Trade.NpcTransferRemaining.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"npcPocketSlotsUsed\":").Append(Trade.NpcPocketSlotsUsed.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"npcPocketSlotsMax\":").Append(Trade.NpcPocketSlotsMax.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"npcPocketWeightGrams\":").Append(Trade.NpcPocketWeightGrams.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"npcPocketMaxWeightGrams\":").Append(Trade.NpcPocketMaxWeightGrams.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"playerWeightGrams\":").Append(Trade.PlayerWeightGrams.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"playerMaxWeightGrams\":").Append(Trade.PlayerMaxWeightGrams.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"items\":[");
                if (Trade.Items != null)
                {
                    for (int i = 0; i < Trade.Items.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        OverlayNpcTradeItem it = Trade.Items[i];
                        sb.Append("{\"key\":");
                        OverlayHudSnapshot.AppendJsonString(sb, it.Key);
                        sb.Append(",\"index\":").Append(it.Index.ToString(CultureInfo.InvariantCulture));
                        sb.Append(",\"isBuy\":").Append(it.IsBuy ? "true" : "false");
                        sb.Append(",\"icon\":");
                        OverlayHudSnapshot.AppendJsonString(sb, it.Icon);
                        sb.Append(",\"label\":");
                        OverlayHudSnapshot.AppendJsonString(sb, it.Label);
                        sb.Append(",\"quantity\":").Append(it.Quantity.ToString(CultureInfo.InvariantCulture));
                        sb.Append(",\"maxQty\":").Append(it.MaxQty.ToString(CultureInfo.InvariantCulture));
                        sb.Append(",\"unitWeightGrams\":").Append(it.UnitWeightGrams.ToString(CultureInfo.InvariantCulture));
                        sb.Append(",\"price\":").Append(it.Price.ToString(CultureInfo.InvariantCulture));
                        sb.Append(",\"isIllegal\":").Append(it.IsIllegal ? "true" : "false");
                        sb.Append(",\"useTransfer\":").Append(it.UseTransfer ? "true" : "false");
                        sb.Append(",\"payMethod\":");
                        OverlayHudSnapshot.AppendJsonString(sb, it.PayMethod);
                        sb.Append(",\"blockReason\":");
                        OverlayHudSnapshot.AppendJsonString(sb, it.BlockReason);
                        sb.Append('}');
                    }
                }
                sb.Append("],\"options\":[");
                if (Trade.Options != null)
                {
                    for (int i = 0; i < Trade.Options.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        OverlayNpcTradeOption opt = Trade.Options[i];
                        sb.Append("{\"key\":");
                        OverlayHudSnapshot.AppendJsonString(sb, opt.Key);
                        sb.Append(",\"label\":");
                        OverlayHudSnapshot.AppendJsonString(sb, opt.Label);
                        sb.Append(",\"priceTag\":");
                        OverlayHudSnapshot.AppendJsonString(sb, opt.PriceTag);
                        sb.Append(",\"deltaTag\":");
                        OverlayHudSnapshot.AppendJsonString(sb, opt.DeltaTag);
                        sb.Append(",\"isRisky\":").Append(opt.IsRisky ? "true" : "false");
                        sb.Append('}');
                    }
                }
                sb.Append("]}");
            }
            else
            {
                sb.Append("null");
            }

            sb.Append('}');
            return sb.ToString();
        }

        private static string FormatCoord(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }
}
