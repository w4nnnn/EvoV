using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EvoV.AI
{
    public static partial class NpcAiChatEngine
    {
        public static string ExtractProviderContent(string provider, string rawResponseJson)
        {
            if (string.IsNullOrWhiteSpace(rawResponseJson))
            {
                return string.Empty;
            }

            string norm = NormalizeProvider(provider);
            if (norm == "gemini")
            {
                return ExtractGeminiResponseText(rawResponseJson);
            }

            // Both Ollama (/api/chat -> message.content) and OpenAI (choices[0].message.content) use "content"
            string content = ExtractJsonStringProperty(rawResponseJson, "content");
            if (!string.IsNullOrEmpty(content))
            {
                return content;
            }

            // Fallback for Ollama /api/generate ("response")
            return ExtractJsonStringProperty(rawResponseJson, "response");
        }

        public static bool ShouldStandGroundAndFight(NpcContextSnapshot ctx)
        {
            if (ctx == null || ctx.IsCompanion || ctx.IsSurrendered || ctx.IsRestrained)
            {
                return false;
            }

            if (ctx.NpcHealthPercent > 0 && ctx.NpcHealthPercent < 25)
            {
                return false;
            }

            if (ctx.Archetype == NpcArchetype.Security ||
                ctx.Archetype == NpcArchetype.GangMember ||
                ctx.Archetype == NpcArchetype.Police)
            {
                return true;
            }

            return ctx.NpcHasWeapon && ctx.Personality != NpcPersonalityTrait.Nervous;
        }

        public static NpcInteractionOutcome ParseAiReply(string rawAssistantText, NpcContextSnapshot ctx)
        {
            if (string.IsNullOrWhiteSpace(rawAssistantText))
            {
                return new NpcInteractionOutcome(string.Empty, string.Empty, NpcCommandIntent.None);
            }

            string trimmed = StripThinkBlocks(StripMarkdownFences(rawAssistantText.Trim()));
            string reply = ExtractJsonStringProperty(trimmed, "reply");
            string actionRaw = ExtractJsonStringProperty(trimmed, "action");
            int cashRaw = ExtractJsonIntProperty(trimmed, "cash");
            int aiTrustDelta = ExtractJsonIntProperty(trimmed, "trust_delta");
            string moodRaw = ExtractJsonStringProperty(trimmed, "mood");
            string itemRaw = ExtractJsonStringProperty(trimmed, "item");
            string memoryRaw = ExtractJsonStringProperty(trimmed, "memory");
            string questTypeRaw = ExtractJsonStringProperty(trimmed, "quest_type");
            string questTargetRaw = ExtractJsonStringProperty(trimmed, "quest_target");
            int questRewardRaw = ExtractJsonIntProperty(trimmed, "quest_reward");
            string questDescRaw = ExtractJsonStringProperty(trimmed, "quest_desc");
            string taskStatusRaw = ExtractJsonStringProperty(trimmed, "task_status");
            int taskFeeRaw = ExtractJsonIntProperty(trimmed, "task_fee");
            string taskDescRaw = ExtractJsonStringProperty(trimmed, "task_desc");
            string tradeStatusRaw = ExtractJsonStringProperty(trimmed, "trade_status");
            string tradeDirRaw = ExtractJsonStringProperty(trimmed, "trade_dir");
            string tradeItemRaw = ExtractJsonStringProperty(trimmed, "trade_item");
            int tradeQtyRaw = ExtractJsonIntProperty(trimmed, "trade_qty");
            int tradePriceRaw = ExtractJsonIntProperty(trimmed, "trade_price");
            int affectionDeltaRaw = ExtractJsonIntProperty(trimmed, "affection_delta");
            string relStatusRaw = ExtractJsonStringProperty(trimmed, "rel_status");

            if (string.IsNullOrWhiteSpace(reply))
            {
                // Model returned plain text instead of JSON; still display cleanly.
                reply = trimmed;
            }

            reply = SanitizeAscii(reply, MaxReplyLength);
            NpcCommandIntent action = ParseActionTag(actionRaw);
            action = EnforceGameplayGuards(action, ctx);
            if (action == NpcCommandIntent.Flee && ShouldStandGroundAndFight(ctx))
            {
                action = NpcCommandIntent.Attack;
            }

            int safeCash = 0;
            if (cashRaw > 0 && (action == NpcCommandIntent.HandsUp || action == NpcCommandIntent.GiveItem || (ctx != null && ctx.PlayerHasWeapon)))
            {
                safeCash = Math.Min(MaxAiCashHandover, cashRaw);
            }

            string giftItem = string.Empty;
            int giftAmount = 0;
            if (action == NpcCommandIntent.GiveItem)
            {
                giftItem = NormalizeGiftItemId(itemRaw);
                giftAmount = 1;
            }

            NpcQuestOffer? questOffer = null;
            if (action == NpcCommandIntent.OfferQuest)
            {
                questOffer = BuildValidatedQuestOffer(questTypeRaw, questTargetRaw, questRewardRaw, questDescRaw, ctx);
            }

            string speech = ResolveSpeechForAction(action);
            int clampedAiTrust = Math.Max(-MaxTrustDeltaPerTurn, Math.Min(MaxTrustDeltaPerTurn, aiTrustDelta));
            int trustDelta = clampedAiTrust != 0 ? clampedAiTrust : ResolveTrustDeltaForAction(action);
            NpcMood? parsedMood = ParseMoodTag(moodRaw);

            // Auto-escalation: if AI replies with hostile mood while trust is already low,
            // guards/gangs/armed NPCs escalate faster (<= -15), while other non-nervous NPCs escalate at <= -30.
            bool standGround = ShouldStandGroundAndFight(ctx);
            int hostileThreshold = standGround ? -15 : -30;
            if (action == NpcCommandIntent.Greet &&
                parsedMood == NpcMood.Hostile &&
                ctx != null &&
                !ctx.IsCompanion &&
                (standGround || ctx.Personality != NpcPersonalityTrait.Nervous) &&
                (ctx.TrustScore + trustDelta) <= hostileThreshold)
            {
                action = NpcCommandIntent.Attack;
                speech = ResolveSpeechForAction(action);
            }
            // Auto-escalation for robbery / intimidation: if AI replies with scared mood while returning NONE,
            // escalate physically; armed guards/gangs stand ground and attack instead of surrendering/fleeing.
            else if (action == NpcCommandIntent.Greet &&
                     parsedMood == NpcMood.Scared &&
                     ctx != null &&
                     !ctx.IsCompanion)
            {
                if (standGround)
                {
                    action = NpcCommandIntent.Attack;
                }
                else if (ctx.PlayerHasWeapon)
                {
                    action = NpcCommandIntent.HandsUp;
                    if (safeCash == 0 && cashRaw > 0)
                    {
                        safeCash = Math.Min(MaxAiCashHandover, cashRaw);
                    }
                }
                else if (ctx.Personality == NpcPersonalityTrait.Nervous)
                {
                    action = NpcCommandIntent.Flee;
                }
                else if ((ctx.Archetype == NpcArchetype.Police || trustDelta <= -10 || (ctx.TrustScore + trustDelta) <= -20) &&
                         (ctx.NpcHasPhone || ctx.Archetype == NpcArchetype.Police))
                {
                    action = NpcCommandIntent.CallPolice;
                }
                else
                {
                    action = NpcCommandIntent.Flee;
                }

                speech = ResolveSpeechForAction(action);
            }

            NpcAssignedTaskInfo? assignedTask = ParseAssignedTask(taskStatusRaw, taskFeeRaw, taskDescRaw);
            NpcTradeProposal? tradeProposal = ParseTradeProposal(tradeStatusRaw, tradeDirRaw, tradeItemRaw, tradeQtyRaw, tradePriceRaw, ctx);
            int safeAffectionDelta = Math.Max(-20, Math.Min(20, affectionDeltaRaw));
            NpcRelationshipStage? parsedRelStage = NpcRelationshipEvaluator.ParseAiRelationshipStatus(relStatusRaw);
            if (parsedRelStage == NpcRelationshipStage.Partner && ctx != null && !NpcRelationshipEvaluator.CanAskToDate(ctx) && ctx.RelationshipStage != NpcRelationshipStage.Partner)
            {
                parsedRelStage = null;
            }

            string memoryNote = SanitizeAscii(memoryRaw, 140);

            return new NpcInteractionOutcome(
                reply,
                speech,
                action,
                safeCash,
                trustDelta,
                parsedMood,
                giftItem,
                giftAmount,
                memoryNote,
                questOffer,
                assignedTask,
                tradeProposal,
                safeAffectionDelta,
                parsedRelStage);
        }

        public static NpcTradeProposal? ParseTradeProposal(
            string rawStatus,
            string rawDir,
            string rawItem,
            int rawQty,
            int rawPrice,
            NpcContextSnapshot ctx)
        {
            if (string.IsNullOrWhiteSpace(rawStatus))
            {
                return null;
            }

            NpcTradeStatus status;
            switch (rawStatus.Trim().ToUpperInvariant())
            {
                case "OFFER":
                case "COUNTER":
                case "NEGOTIATING":
                case "TAWAR":
                    status = NpcTradeStatus.Offered;
                    break;
                case "ACCEPT":
                case "ACCEPTED":
                case "DEAL":
                case "SETUJU":
                    status = NpcTradeStatus.Accepted;
                    break;
                case "REJECT":
                case "REJECTED":
                case "DECLINE":
                case "TOLAK":
                    status = NpcTradeStatus.Rejected;
                    break;
                default:
                    return null;
            }

            NpcTradeDirection dir;
            switch ((rawDir ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "BUY":
                case "PLAYER_BUY":
                case "BELI":
                    dir = NpcTradeDirection.PlayerBuysFromNpc;
                    break;
                case "SELL":
                case "PLAYER_SELL":
                case "JUAL":
                    dir = NpcTradeDirection.PlayerSellsToNpc;
                    break;
                default:
                    return null;
            }

            string cleanItem = (rawItem ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(cleanItem))
            {
                return null;
            }

            int safeQty = rawQty > 0 ? Math.Min(NpcTradeEvaluator.MaxTradeQuantity, rawQty) : 1;
            string label = NpcInteractionEngine.FormatQuestItemLabel(cleanItem);
            var raw = new NpcTradeProposal(status, dir, cleanItem, label, safeQty, Math.Max(0, rawPrice));
            NpcTradeProposal sanitized = NpcTradeEvaluator.SanitizeAiTradeProposal(raw, ctx);
            return sanitized.HasProposal ? sanitized : (NpcTradeProposal?)null;
        }

        public static NpcAssignedTaskInfo? ParseAssignedTask(string rawStatus, int rawFee, string rawDesc)
        {
            if (string.IsNullOrWhiteSpace(rawStatus))
            {
                return null;
            }

            NpcAssignedTaskStatus status;
            switch (rawStatus.Trim().ToUpperInvariant())
            {
                case "NEGOTIATING":
                case "NEGOTIATE":
                case "BARGAIN":
                case "TAWAR":
                    status = NpcAssignedTaskStatus.Negotiating;
                    break;
                case "ACCEPTED":
                case "ACCEPT":
                case "DEAL":
                case "ACTIVE":
                    status = NpcAssignedTaskStatus.Accepted;
                    break;
                case "COMPLETED":
                case "COMPLETE":
                case "DONE":
                case "SELESAI":
                    status = NpcAssignedTaskStatus.Completed;
                    break;
                default:
                    return null;
            }

            int clampedFee = Math.Max(0, Math.Min(5000, rawFee));
            string cleanDesc = SanitizeAscii(rawDesc, 110);
            return new NpcAssignedTaskInfo(status, clampedFee, cleanDesc);
        }

        public static NpcQuestOffer BuildValidatedQuestOffer(
            string rawType,
            string rawTarget,
            int rawReward,
            string rawDesc,
            NpcContextSnapshot ctx)
        {
            string normType = (rawType ?? string.Empty).Trim().ToUpperInvariant();
            string cleanDesc = SanitizeAscii(rawDesc, 110);

            if (normType == "ESCORT_TO_ZONE" || normType == "ESCORT" || normType == "DRIVE_ME" || normType == "ANTAR")
            {
                // Do not assign long vehicle escort quests when player is on foot without a nearby vehicle
                if (ctx != null && !ctx.PlayerHasNearbyVehicle)
                {
                    string fallbackItem = NpcInteractionEngine.PickNeededItemForNpc(ctx, ctx.PedHandle);
                    string fallbackLabel = NpcInteractionEngine.FormatQuestItemLabel(fallbackItem);
                    int fallbackReward = NpcInteractionEngine.GetRealisticItemQuestReward(fallbackItem);
                    return new NpcQuestOffer(NpcQuestType.DeliverItem, fallbackItem, fallbackLabel, 1, fallbackReward, $"Berikan 1x {fallbackLabel}");
                }

                var dest = NpcInteractionEngine.ResolveQuestDestination(rawTarget, ctx?.ZoneCode, ctx?.PedHandle ?? 0);
                int baseEscortReward = NpcInteractionEngine.GetRealisticEscortQuestReward(dest.Id);
                int reward = rawReward > 0
                    ? Math.Max(120, Math.Min(dest.Id == "sandy" ? 480 : 300, rawReward))
                    : baseEscortReward;
                string desc = !string.IsNullOrWhiteSpace(cleanDesc) ? cleanDesc : $"Antar ke {dest.Label}";
                return new NpcQuestOffer(NpcQuestType.EscortToZone, dest.Id, dest.Label, 1, reward, desc, dest.X, dest.Y, dest.Z);
            }

            if (normType == "DONATE_CASH" || normType == "CASH" || normType == "MONEY" || normType == "UANG")
            {
                int targetCash = 100;
                string digits = string.Empty;
                if (!string.IsNullOrWhiteSpace(rawTarget))
                {
                    var sb = new StringBuilder(8);
                    for (int i = 0; i < rawTarget.Length; i++)
                    {
                        if (char.IsDigit(rawTarget[i])) sb.Append(rawTarget[i]);
                    }
                    digits = sb.ToString();
                }

                if (int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedCash) && parsedCash > 0)
                {
                    targetCash = Math.Max(50, Math.Min(250, parsedCash));
                }

                // Realistic economy: asking for emergency cash never pays back a larger cash reward;
                // completion grants large Trust + phone contact + optional pocket gift item instead.
                string desc = !string.IsNullOrWhiteSpace(cleanDesc) ? cleanDesc : $"Bantu dana darurat ${targetCash}";
                return new NpcQuestOffer(
                    NpcQuestType.DonateCash,
                    targetCash.ToString(CultureInfo.InvariantCulture),
                    "$" + targetCash.ToString(CultureInfo.InvariantCulture),
                    targetCash,
                    0,
                    desc);
            }

            // Default: DELIVER_ITEM (avoid asking for an item the NPC already carries, and clamp reward to item value)
            string itemId = NormalizeGiftItemId(rawTarget);
            if (ctx != null && NpcInteractionEngine.NpcAlreadyHasItem(ctx, itemId))
            {
                itemId = NpcInteractionEngine.PickNeededItemForNpc(ctx, ctx.PedHandle + itemId.Length);
            }

            string label = NpcInteractionEngine.FormatQuestItemLabel(itemId);
            int baseItemReward = NpcInteractionEngine.GetRealisticItemQuestReward(itemId);
            int minItemReward = Math.Max(30, baseItemReward - 15);
            int maxItemReward = baseItemReward + 45;
            int itemReward = rawReward > 0
                ? Math.Max(minItemReward, Math.Min(maxItemReward, rawReward))
                : baseItemReward;
            string itemDesc = !string.IsNullOrWhiteSpace(cleanDesc) ? cleanDesc : $"Berikan 1x {label}";
            return new NpcQuestOffer(NpcQuestType.DeliverItem, itemId, label, 1, itemReward, itemDesc);
        }

        public static string MergeMemorySummary(string existing, string newNote, int maxLength = 220)
        {
            string cleanNew = SanitizeAscii(newNote, 140);
            if (string.IsNullOrWhiteSpace(cleanNew))
            {
                return existing ?? string.Empty;
            }

            string cleanOld = SanitizeAscii(existing, maxLength);
            if (string.IsNullOrWhiteSpace(cleanOld))
            {
                return cleanNew;
            }

            if (cleanOld.IndexOf(cleanNew, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return cleanOld;
            }

            string combined = cleanOld + " | " + cleanNew;
            if (combined.Length <= maxLength)
            {
                return combined;
            }

            // Keep the newest portion so recent memories are never lost
            int sepIdx = combined.IndexOf(" | ", StringComparison.Ordinal);
            if (sepIdx > 0 && combined.Length - (sepIdx + 3) <= maxLength)
            {
                return combined.Substring(sepIdx + 3);
            }

            return cleanNew;
        }

        public static string NormalizeGiftItemId(string rawItem)
        {
            if (string.IsNullOrWhiteSpace(rawItem))
            {
                return "water";
            }

            switch (rawItem.Trim().ToLowerInvariant())
            {
                case "water":
                case "air":
                case "bottled_water":
                    return "water";
                case "snack":
                case "cemilan":
                    return "snack";
                case "burger":
                case "makanan":
                    return "burger";
                case "coffee":
                case "kopi":
                    return "coffee";
                case "bandage":
                case "perban":
                    return "bandage";
                case "painkillers":
                case "obat":
                    return "painkillers";
                case "energy_drink":
                case "energydrink":
                    return "energy_drink";
                case "lockpick":
                    return "lockpick";
                default:
                    return "water";
            }
        }

        public static NpcMood? ParseMoodTag(string rawMood)
        {
            if (string.IsNullOrWhiteSpace(rawMood))
            {
                return null;
            }

            switch (rawMood.Trim().ToLowerInvariant())
            {
                case "neutral":
                case "netral":
                    return NpcMood.Neutral;
                case "friendly":
                case "ramah":
                case "warm":
                    return NpcMood.Friendly;
                case "happy":
                case "senang":
                case "cheerful":
                    return NpcMood.Happy;
                case "annoyed":
                case "kesal":
                case "irritated":
                    return NpcMood.Annoyed;
                case "scared":
                case "takut":
                case "afraid":
                case "panicked":
                    return NpcMood.Scared;
                case "hostile":
                case "marah":
                case "angry":
                    return NpcMood.Hostile;
                default:
                    return null;
            }
        }

        /// <summary>
        /// Smart Indonesian offline fallback for free-text chat when AI is disabled, unconfigured, or unreachable.
        /// Recognizes common player intents and uses world context (zone, weather, time, vehicle, weapon).
        /// </summary>
        public static NpcInteractionOutcome EvaluateOfflineFreeChat(NpcContextSnapshot ctx, string playerMessage, int roll0To99)
        {
            if (ctx == null || ctx.IsDead || ctx.IsRestrained || ctx.IsBeingCarried)
            {
                return new NpcInteractionOutcome(string.Empty, string.Empty, NpcCommandIntent.None);
            }

            string lower = (playerMessage ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(lower))
            {
                return NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Greet, roll0To99);
            }

            // 1. Intimidation / robbery / coerced follow keywords
            if (ctx.PlayerHasWeapon && ctx.Archetype != NpcArchetype.Police && !ctx.IsCompanion &&
                ((ContainsAny(lower, "ikut", "jalan", "sini", "geser") &&
                  (ctx.IsSurrendered || ctx.Mood == NpcMood.Scared || ContainsAny(lower, "paksa", "sepi", "gang", "tembak", "bunuh", "jangan", "diam", "sandera"))) ||
                 ContainsAny(lower, "ikut paksa", "giring", "jadi sandera")))
            {
                return new NpcInteractionOutcome(
                    "I-iya, jangan tembak! Saya ikut jalan sebentar, tolong jangan sakiti saya!",
                    "GENERIC_FRIGHTENED_HIGH",
                    NpcCommandIntent.CoercedFollow,
                    trustDelta: -12,
                    updatedMood: NpcMood.Scared);
            }

            if (ContainsAny(lower, "serahkan", "rampok", "todong", "angkat tangan", "uangmu", "dompet", "kasih uang", "palak"))
            {
                return NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Intimidate, roll0To99);
            }

            // 1a. Player-assigned distraction / guard task keywords
            if (ctx.Archetype != NpcArchetype.Police &&
                ContainsAny(lower, "alihkan perhatian", "bikin ribut", "distraksi", "buat keributan"))
            {
                if (ctx.TrustScore >= 15)
                {
                    return new NpcInteractionOutcome(
                        "Oke, serahkan ke saya! Saya bikin ribut di sebelah sana biar perhatian teralihkan.",
                        "GENERIC_CURSE_HIGH",
                        NpcCommandIntent.CreateDistraction,
                        trustDelta: 2,
                        updatedMood: NpcMood.Friendly,
                        assignedTask: new NpcAssignedTaskInfo(NpcAssignedTaskStatus.Accepted, 0, "Alihkan perhatian sekitar"));
                }

                return new NpcInteractionOutcome(
                    "Boleh sih, tapi berisiko nih. Kasih saya $100 dulu baru saya alihkan perhatian mereka.",
                    "GENERIC_HI",
                    NpcCommandIntent.Greet,
                    trustDelta: 0,
                    updatedMood: NpcMood.Neutral,
                    assignedTask: new NpcAssignedTaskInfo(NpcAssignedTaskStatus.Negotiating, 100, "Alihkan perhatian sekitar"));
            }

            // 1b. Fight provocation / direct insult keywords
            if (ContainsAny(lower, "gelut", "berantem", "hantam", "pukul", "maju sini", "duel", "ribut", "bacot", "bangsat", "anjing", "goblok", "tolol"))
            {
                if (ctx.Personality == NpcPersonalityTrait.Nervous)
                {
                    return new NpcInteractionOutcome(
                        "Waduh, saya nggak mau ribut! Permisi!",
                        "GENERIC_FRIGHTENED_HIGH",
                        NpcCommandIntent.Flee,
                        trustDelta: -15,
                        updatedMood: NpcMood.Scared);
                }

                return NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.ProvokeFight, roll0To99);
            }

            // 2. Vehicle enter request (companions)
            if (ctx.IsCompanion && ctx.PlayerHasNearbyVehicle &&
                ContainsAny(lower, "masuk mobil", "naik mobil", "masuk kendaraan", "naik"))
            {
                return NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.EnterVehicle, roll0To99);
            }

            // 3. Wait here request (companions)
            if (ctx.IsCompanion && ContainsAny(lower, "tunggu", "diam", "berhenti", "stop", "stay"))
            {
                return NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.WaitHere, roll0To99);
            }

            // 4. Dismiss / leave
            if (ContainsAny(lower, "pergi", "bubar", "cabut", "minggir", "dadah", "bye", "sampai jumpa"))
            {
                return NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Dismiss, roll0To99);
            }

            // 5. Follow / recruit
            if (ContainsAny(lower, "ikut", "ayo", "temenin", "temani", "bareng", "gabung", "follow"))
            {
                return NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Follow, roll0To99);
            }

            // 5b. Spontaneous micro-quest request
            if (!ctx.HasAnyActiveQuest && ctx.Archetype != NpcArchetype.Police &&
                ContainsAny(lower, "misi", "quest", "kerjaan", "pekerjaan", "butuh bantuan", "ada tugas", "perlu bantuan"))
            {
                NpcQuestOffer offer = NpcInteractionEngine.GenerateOfflineQuestOffer(ctx, roll0To99);
                return new NpcInteractionOutcome(
                    $"Kebetulan banget! {offer.Description}. Kalau beres, saya kasih ${offer.RewardCash}.",
                    "GENERIC_YES",
                    NpcCommandIntent.OfferQuest,
                    trustDelta: 2,
                    updatedMood: NpcMood.Friendly,
                    questOffer: offer);
            }

            // 6. Location / time / weather questions
            string zone = string.IsNullOrWhiteSpace(ctx.ZoneDisplayName)
                ? NpcInteractionLabels.FormatZoneName(ctx.ZoneCode)
                : ctx.ZoneDisplayName;

            if (ContainsAny(lower, "dimana", "di mana", "daerah", "tempat apa", "lokasi"))
            {
                return new NpcInteractionOutcome(
                    $"Ini daerah {zone}. Hati-hati saja kalau jalan sendiri di sekitar sini.",
                    "GENERIC_HI",
                    NpcCommandIntent.Greet,
                    trustDelta: 1);
            }

            if (ContainsAny(lower, "jam berapa", "waktu", "cuaca", "hujan", "panas"))
            {
                string clock = ctx.HourOfDay.ToString("00", CultureInfo.InvariantCulture) + ":00";
                return new NpcInteractionOutcome(
                    $"Sekarang sekitar jam {clock} di {zone}, cuacanya lagi {ctx.WeatherName}.",
                    "GENERIC_HI",
                    NpcCommandIntent.Greet,
                    trustDelta: 1);
            }

            if (ContainsAny(lower, "siapa", "namamu", "kerja", "profesi"))
            {
                string role = NpcInteractionLabels.ArchetypeName(ctx.Archetype);
                return new NpcInteractionOutcome(
                    $"Saya cuma {role.ToLowerInvariant()} biasa di sekitar {zone}. Ada yang bisa saya bantu?",
                    "GENERIC_HI",
                    NpcCommandIntent.Greet,
                    trustDelta: 1);
            }

            return NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Greet, roll0To99);
        }

        public static string SanitizeAscii(string input, int maxLength)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(Math.Min(input.Length, maxLength));
            bool lastWasSpace = false;

            for (int i = 0; i < input.Length; i++)
            {
                char ch = input[i];
                if (ch == '\r' || ch == '\n' || ch == '\t')
                {
                    ch = ' ';
                }
                else if (ch == '\u2018' || ch == '\u2019')
                {
                    ch = '\'';
                }
                else if (ch == '\u201C' || ch == '\u201D')
                {
                    ch = '"';
                }
                else if (ch == '\u2013' || ch == '\u2014' || ch == '\u2022')
                {
                    ch = '-';
                }

                if (ch < 32 || ch > 126)
                {
                    continue;
                }

                if (ch == ' ')
                {
                    if (sb.Length == 0 || lastWasSpace)
                    {
                        continue;
                    }

                    lastWasSpace = true;
                }
                else
                {
                    lastWasSpace = false;
                }

                sb.Append(ch);
                if (sb.Length >= maxLength)
                {
                    break;
                }
            }

            return sb.ToString().Trim();
        }

        private static NpcCommandIntent ParseActionTag(string actionRaw)
        {
            if (string.IsNullOrWhiteSpace(actionRaw))
            {
                return NpcCommandIntent.Greet;
            }

            switch (actionRaw.Trim().ToUpperInvariant())
            {
                case "FOLLOW":
                    return NpcCommandIntent.Follow;
                case "COERCED_FOLLOW":
                case "FOLLOW_SCARED":
                case "FORCED_FOLLOW":
                case "HOSTAGE_FOLLOW":
                    return NpcCommandIntent.CoercedFollow;
                case "CREATE_DISTRACTION":
                case "DISTRACTION":
                case "DISTRACT":
                    return NpcCommandIntent.CreateDistraction;
                case "WAIT":
                case "WAIT_HERE":
                    return NpcCommandIntent.WaitHere;
                case "ENTER_VEHICLE":
                case "ENTER_CAR":
                    return NpcCommandIntent.EnterVehicle;
                case "DRIVE_TO_WAYPOINT":
                case "DRIVE":
                case "DRIVE_WAYPOINT":
                    return NpcCommandIntent.DriveToWaypoint;
                case "GUARD_AREA":
                case "GUARD":
                case "COVER_ME":
                    return NpcCommandIntent.GuardArea;
                case "CALL_POLICE":
                case "REPORT_POLICE":
                case "POLICE":
                    return NpcCommandIntent.CallPolice;
                case "CALL_BACKUP":
                case "BACKUP":
                    return NpcCommandIntent.CallBackup;
                case "GIVE_ITEM":
                case "TRADE":
                case "GIFT":
                    return NpcCommandIntent.GiveItem;
                case "SAVE_CONTACT":
                case "EXCHANGE_NUMBER":
                    return NpcCommandIntent.SaveContact;
                case "OFFER_QUEST":
                case "GIVE_QUEST":
                case "QUEST":
                    return NpcCommandIntent.OfferQuest;
                case "HANDS_UP":
                case "SURRENDER":
                    return NpcCommandIntent.HandsUp;
                case "FLEE":
                case "RUN":
                    return NpcCommandIntent.Flee;
                case "ATTACK":
                case "FIGHT":
                    return NpcCommandIntent.Attack;
                case "DISMISS":
                case "LEAVE":
                    return NpcCommandIntent.Dismiss;
                case "HEAL":
                case "REQUEST_HEAL":
                    return NpcCommandIntent.RequestHeal;
                case "HIRE_GUARD":
                case "HIRE":
                    return NpcCommandIntent.HireGuard;
                case "ASK_RUMOR":
                case "RUMOR":
                    return NpcCommandIntent.AskRumor;
                case "BRIBE":
                    return NpcCommandIntent.Bribe;
                case "COMPLIMENT":
                    return NpcCommandIntent.Compliment;
                case "HUG":
                    return NpcCommandIntent.Hug;
                case "HANGOUT":
                    return NpcCommandIntent.Hangout;
                case "STAY_SAFEHOUSE":
                case "STAY_HOME":
                    return NpcCommandIntent.StayAtSafehouse;
                case "LEAVE_VEHICLE":
                case "EXIT_VEHICLE":
                    return NpcCommandIntent.LeaveVehicle;
                case "FORCE_KNEEL":
                case "KNEEL":
                    return NpcCommandIntent.ForceKneel;
                case "NONE":
                default:
                    return NpcCommandIntent.Greet;
            }
        }

        private static NpcCommandIntent EnforceGameplayGuards(NpcCommandIntent action, NpcContextSnapshot ctx)
        {
            if (ctx == null)
            {
                return action;
            }

            if (action == NpcCommandIntent.Follow || action == NpcCommandIntent.GuardArea)
            {
                if (ctx.Archetype == NpcArchetype.Police)
                {
                    return NpcCommandIntent.Greet;
                }

                if (!ctx.IsCompanion && ctx.ActiveCompanionCount >= NpcInteractionEngine.MaxActiveCompanions)
                {
                    return NpcCommandIntent.Greet;
                }
            }

            if (action == NpcCommandIntent.WaitHere && !ctx.IsCompanion)
            {
                return NpcCommandIntent.Greet;
            }

            if (action == NpcCommandIntent.EnterVehicle && (!ctx.IsCompanion || !ctx.PlayerHasNearbyVehicle))
            {
                return NpcCommandIntent.Greet;
            }

            if (action == NpcCommandIntent.DriveToWaypoint)
            {
                if (ctx.Archetype == NpcArchetype.Police || !ctx.PlayerHasNearbyVehicle || !ctx.PlayerHasWaypoint)
                {
                    return NpcCommandIntent.Greet;
                }

                if (!ctx.IsCompanion && ctx.ActiveCompanionCount >= NpcInteractionEngine.MaxActiveCompanions)
                {
                    return NpcCommandIntent.Greet;
                }
            }

            if (action == NpcCommandIntent.CallPolice && ctx.IsCompanion)
            {
                return NpcCommandIntent.Greet;
            }

            if (action == NpcCommandIntent.CallPolice && !ctx.NpcHasPhone && ctx.Archetype != NpcArchetype.Police)
            {
                return NpcCommandIntent.Flee;
            }

            if (action == NpcCommandIntent.OfferQuest && (ctx.HasAnyActiveQuest || ctx.Archetype == NpcArchetype.Police))
            {
                return NpcCommandIntent.Greet;
            }

            if (action == NpcCommandIntent.CoercedFollow)
            {
                if (ctx.Archetype == NpcArchetype.Police || ctx.IsCompanion)
                {
                    return NpcCommandIntent.Greet;
                }

                if (!ctx.PlayerHasWeapon)
                {
                    return (ctx.Mood == NpcMood.Scared || ctx.Personality == NpcPersonalityTrait.Nervous)
                        ? NpcCommandIntent.Flee
                        : NpcCommandIntent.Greet;
                }
            }

            if (action == NpcCommandIntent.CreateDistraction && ctx.Archetype == NpcArchetype.Police)
            {
                return NpcCommandIntent.Greet;
            }

            return action;
        }

        private static string ResolveSpeechForAction(NpcCommandIntent action)
        {
            switch (action)
            {
                case NpcCommandIntent.Follow:
                case NpcCommandIntent.WaitHere:
                case NpcCommandIntent.EnterVehicle:
                case NpcCommandIntent.DriveToWaypoint:
                case NpcCommandIntent.GuardArea:
                    return "GENERIC_YES";
                case NpcCommandIntent.GiveItem:
                    return "GENERIC_THANKS";
                case NpcCommandIntent.CallPolice:
                    return "GENERIC_SHOCKED_HIGH";
                case NpcCommandIntent.CallBackup:
                    return "GENERIC_INSULT_HIGH";
                case NpcCommandIntent.HandsUp:
                case NpcCommandIntent.Flee:
                case NpcCommandIntent.CoercedFollow:
                    return "GENERIC_FRIGHTENED_HIGH";
                case NpcCommandIntent.CreateDistraction:
                    return "GENERIC_CURSE_HIGH";
                case NpcCommandIntent.Attack:
                    return "GENERIC_INSULT_HIGH";
                case NpcCommandIntent.Dismiss:
                    return "GENERIC_BYE";
                default:
                    return "GENERIC_HI";
            }
        }

        private static int ResolveTrustDeltaForAction(NpcCommandIntent action)
        {
            switch (action)
            {
                case NpcCommandIntent.Follow:
                case NpcCommandIntent.GuardArea:
                case NpcCommandIntent.DriveToWaypoint:
                    return 3;
                case NpcCommandIntent.GiveItem:
                    return 5;
                case NpcCommandIntent.HandsUp:
                case NpcCommandIntent.Flee:
                case NpcCommandIntent.CallPolice:
                    return -5;
                case NpcCommandIntent.CoercedFollow:
                    return -10;
                case NpcCommandIntent.Attack:
                case NpcCommandIntent.CallBackup:
                    return -10;
                case NpcCommandIntent.Greet:
                    return 1;
                default:
                    return 0;
            }
        }

        private static bool ContainsAny(string haystack, params string[] needles)
        {
            for (int i = 0; i < needles.Length; i++)
            {
                if (haystack.IndexOf(needles[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static string StripThinkBlocks(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            string current = text;
            while (true)
            {
                int start = current.IndexOf("<think>", StringComparison.OrdinalIgnoreCase);
                if (start < 0)
                {
                    break;
                }

                int end = current.IndexOf("</think>", start, StringComparison.OrdinalIgnoreCase);
                if (end < 0)
                {
                    current = current.Substring(0, start).Trim();
                    break;
                }

                current = (current.Substring(0, start) + " " + current.Substring(end + "</think>".Length)).Trim();
            }

            return current;
        }

        private static string StripMarkdownFences(string text)
        {
            if (!text.StartsWith("```", StringComparison.Ordinal))
            {
                return text;
            }

            int firstNewline = text.IndexOf('\n');
            int lastFence = text.LastIndexOf("```", StringComparison.Ordinal);
            if (firstNewline >= 0 && lastFence > firstNewline)
            {
                return text.Substring(firstNewline + 1, lastFence - firstNewline - 1).Trim();
            }

            return text;
        }

    }
}
