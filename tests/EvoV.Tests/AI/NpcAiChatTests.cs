using System.Collections.Generic;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class NpcAiChatTests
    {
        [Fact]
        public void BuildSystemPrompt_IncludesWorldAndNpcContext()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Worker,
                Personality = NpcPersonalityTrait.Friendly,
                IsFemale = true,
                ZoneCode = "MIRR",
                HourOfDay = 22,
                WeatherName = "Raining",
                PlayerHasWeapon = true,
                PlayerWeaponName = "Pistol",
                PlayerHasNearbyVehicle = true,
                PlayerVehicleName = "Sultan",
                PlayerVehicleDamaged = true
            };

            string prompt = NpcAiChatEngine.BuildSystemPrompt(ctx);

            Assert.Contains("Pekerja", prompt);
            Assert.Contains("Ramah", prompt);
            Assert.Contains("Mirror Park", prompt);
            Assert.Contains("22:00", prompt);
            Assert.Contains("Raining", prompt);
            Assert.Contains("Pistol", prompt);
            Assert.Contains("Sultan", prompt);
            Assert.Contains("penyok", prompt);
        }

        [Fact]
        public void ResolveRequestUrl_HandlesOllamaGeminiAndOpenAi()
        {
            Assert.Equal(
                "http://127.0.0.1:11434/api/chat",
                NpcAiChatEngine.ResolveRequestUrl("ollama", "", "llama3.2:3b", ""));

            string geminiUrl = NpcAiChatEngine.ResolveRequestUrl("gemini", "http://127.0.0.1:11434/api/chat", "gemma-4-26b-a4b-it", "TESTKEY");
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemma-4-26b-a4b-it:generateContent", geminiUrl);
            Assert.DoesNotContain("TESTKEY", geminiUrl);

            string geminiDefaultUrl = NpcAiChatEngine.ResolveRequestUrl("gemini", "", "", "TESTKEY");
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemma-4-26b-a4b-it:generateContent", geminiDefaultUrl);

            string gemini31Url = NpcAiChatEngine.ResolveRequestUrl("gemini", "", "gemma-4-31b-it", "TESTKEY");
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemma-4-31b-it:generateContent", gemini31Url);

            string gemini35LiteUrl = NpcAiChatEngine.ResolveRequestUrl("gemini", "", "gemini-3.5-flash-lite", "TESTKEY");
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:generateContent", gemini35LiteUrl);

            string geminiCustomWithQuery = NpcAiChatEngine.ResolveRequestUrl("gemini", "https://generativelanguage.googleapis.com/v1beta/models/x:generateContent?key=LEAK", "gemma-4-26b-a4b-it", "TESTKEY");
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/x:generateContent", geminiCustomWithQuery);

            Assert.Equal(
                "https://api.openai.com/v1/chat/completions",
                NpcAiChatEngine.ResolveRequestUrl("openai", "http://127.0.0.1:11434/api/chat", "gpt-4o-mini", "sk-123"));

            Assert.Equal(
                "https://coarena.ai/api/v1/chat/completions",
                NpcAiChatEngine.ResolveRequestUrl("coarena", "", "deepseek-v4-1-flash-1017", "ca-123"));

            Assert.Equal(
                "https://coarena.ai/api/v1/chat/completions",
                NpcAiChatEngine.ResolveRequestUrl("coarena", "https://coarena.ai/api/v1", "gpt-6-luna", "ca-123"));

            Assert.Equal(
                "https://bansos.gratis/v1/chat/completions",
                NpcAiChatEngine.ResolveRequestUrl("bansos", "", "deepseek-v4.1-flash-1214", ""));

            Assert.Equal(
                "https://bansos.gratis/v1/chat/completions",
                NpcAiChatEngine.ResolveRequestUrl("bansos.gratis", "https://bansos.gratis/v1", "deepseek-v4.1-flash-1017", ""));
        }

        [Fact]
        public void ExtractProviderContent_ParsesOllamaOpenAiAndGeminiPayloads()
        {
            string ollamaJson = "{\"model\":\"llama3.2:3b\",\"message\":{\"role\":\"assistant\",\"content\":\"{\\\"reply\\\":\\\"Halo bro!\\\",\\\"action\\\":\\\"NONE\\\",\\\"cash\\\":0}\"}}";
            string ollamaContent = NpcAiChatEngine.ExtractProviderContent("ollama", ollamaJson);
            Assert.Equal("{\"reply\":\"Halo bro!\",\"action\":\"NONE\",\"cash\":0}", ollamaContent);

            string openaiJson = "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"{\\\"reply\\\":\\\"Siap ikut!\\\",\\\"action\\\":\\\"FOLLOW\\\"}\"}}]}";
            string openaiContent = NpcAiChatEngine.ExtractProviderContent("openai", openaiJson);
            Assert.Equal("{\"reply\":\"Siap ikut!\",\"action\":\"FOLLOW\"}", openaiContent);

            string geminiJson = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"reply\\\":\\\"Aman bos\\\",\\\"action\\\":\\\"WAIT\\\"}\"}]}}]}";
            string geminiContent = NpcAiChatEngine.ExtractProviderContent("gemini", geminiJson);
            Assert.Equal("{\"reply\":\"Aman bos\",\"action\":\"WAIT\"}", geminiContent);
        }

        [Fact]
        public void ParseAiReply_HandlesFencedJsonAndActionTags()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Friendly,
                ActiveCompanionCount = 0
            };

            string raw = "```json\n{\"reply\":\"Oke, ayo saya ikut di belakangmu!\",\"action\":\"FOLLOW\",\"cash\":0}\n```";
            NpcInteractionOutcome outcome = NpcAiChatEngine.ParseAiReply(raw, ctx);

            Assert.Equal("Oke, ayo saya ikut di belakangmu!", outcome.ReplyText);
            Assert.Equal(NpcCommandIntent.Follow, outcome.ResolvedAction);
            Assert.Equal(0, outcome.CashHandedOver);
        }

        [Fact]
        public void ParseAiReply_EnforcesPoliceAndCompanionCapAndCashCapGuards()
        {
            var policeCtx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Police,
                ActiveCompanionCount = 0
            };
            NpcInteractionOutcome policeFollow = NpcAiChatEngine.ParseAiReply("{\"reply\":\"Oke\",\"action\":\"FOLLOW\"}", policeCtx);
            Assert.Equal(NpcCommandIntent.Greet, policeFollow.ResolvedAction);

            var armedRobCtx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                PlayerHasWeapon = true
            };
            NpcInteractionOutcome rob = NpcAiChatEngine.ParseAiReply("{\"reply\":\"Ambil uangku!\",\"action\":\"HANDS_UP\",\"cash\":9999}", armedRobCtx);
            Assert.Equal(NpcCommandIntent.HandsUp, rob.ResolvedAction);
            Assert.Equal(NpcAiChatEngine.MaxAiCashHandover, rob.CashHandedOver);
        }

        [Fact]
        public void ParseAiReply_SanitizesUnicodeAndFallsBackToPlainText()
        {
            var ctx = new NpcContextSnapshot { Archetype = NpcArchetype.Civilian };
            NpcInteractionOutcome outcome = NpcAiChatEngine.ParseAiReply("Halo \u2014 apa kabar\u2022 \u2605", ctx);

            Assert.Equal("Halo - apa kabar-", outcome.ReplyText);
            Assert.Equal(NpcCommandIntent.Greet, outcome.ResolvedAction);
        }

        [Fact]
        public void EvaluateOfflineFreeChat_RecognizesIndonesianIntentsAndContext()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Friendly,
                ZoneCode = "MIRR",
                HourOfDay = 19,
                WeatherName = "Clear",
                IsCompanion = false,
                PlayerHasWeapon = true
            };

            NpcInteractionOutcome follow = NpcAiChatEngine.EvaluateOfflineFreeChat(ctx, "Ayo ikut saya bro", 10);
            Assert.Equal(NpcCommandIntent.Follow, follow.ResolvedAction);

            NpcInteractionOutcome where = NpcAiChatEngine.EvaluateOfflineFreeChat(ctx, "Ini daerah dimana ya?", 10);
            Assert.Contains("Mirror Park", where.ReplyText);

            NpcInteractionOutcome time = NpcAiChatEngine.EvaluateOfflineFreeChat(ctx, "Jam berapa sekarang?", 10);
            Assert.Contains("19:00", time.ReplyText);

            NpcInteractionOutcome rob = NpcAiChatEngine.EvaluateOfflineFreeChat(ctx, "Angkat tangan, serahkan uangmu!", 20);
            Assert.Equal(NpcCommandIntent.HandsUp, rob.ResolvedAction);
            Assert.True(rob.CashHandedOver > 0);
        }

        [Fact]
        public void BuildProviderRequestJson_IncludesHistoryTurns()
        {
            var history = new List<NpcChatTurn>
            {
                new NpcChatTurn(true, "Halo"),
                new NpcChatTurn(false, "Halo juga!")
            };

            string json = NpcAiChatEngine.BuildProviderRequestJson("ollama", "llama3.2:3b", "System", history, "Apa kabar?");
            Assert.Contains("\"role\":\"system\"", json);
            Assert.Contains("\"content\":\"Halo\"", json);
            Assert.Contains("\"content\":\"Halo juga!\"", json);
            Assert.Contains("\"content\":\"Apa kabar?\"", json);

            string qwenNoThink = NpcAiChatEngine.BuildProviderRequestJson("ollama", "qwen3:0.6b", "System", history, "Halo", enableThinking: false);
            Assert.Contains("\"think\":false", qwenNoThink);

            string qwenThink = NpcAiChatEngine.BuildProviderRequestJson("ollama", "qwen3:0.6b", "System", history, "Halo", enableThinking: true);
            Assert.Contains("\"think\":true", qwenThink);

            string bansosDefault = NpcAiChatEngine.BuildProviderRequestJson("bansos", "", "System", history, "Halo");
            Assert.Contains("\"model\":\"deepseek-v4.1-flash-1214\"", bansosDefault);
            Assert.DoesNotContain("\"response_format\"", bansosDefault);

            string bansosAlt = NpcAiChatEngine.BuildProviderRequestJson("bansos", "deepseek-v4.1-flash-1017", "System", history, "Halo");
            Assert.Contains("\"model\":\"deepseek-v4.1-flash-1017\"", bansosAlt);
        }

        [Fact]
        public void FormatProviderBadge_ReflectsConfigState()
        {
            Assert.Equal("OFFLINE", NpcAiChatEngine.FormatProviderBadge(false, "ollama", ""));
            Assert.Equal("AI: OLLAMA", NpcAiChatEngine.FormatProviderBadge(true, "ollama", ""));
            Assert.Equal("OFFLINE (NO KEY)", NpcAiChatEngine.FormatProviderBadge(true, "gemini", ""));
            Assert.Equal("AI: GEMINI", NpcAiChatEngine.FormatProviderBadge(true, "gemini", "AIza123"));
            Assert.Equal("OFFLINE (NO KEY)", NpcAiChatEngine.FormatProviderBadge(true, "coarena", ""));
            Assert.Equal("AI: COARENA", NpcAiChatEngine.FormatProviderBadge(true, "coarena", "ca-123"));
            Assert.Equal("AI: BANSOS", NpcAiChatEngine.FormatProviderBadge(true, "bansos", ""));
        }

        [Fact]
        public void ResolveIdentity_IsDeterministicAndContextAware()
        {
            NpcIdentityProfile first = NpcInteractionEngine.ResolveIdentity(42, 0x1234u, NpcArchetype.Worker, NpcPersonalityTrait.Friendly, false, "VINE");
            NpcIdentityProfile second = NpcInteractionEngine.ResolveIdentity(42, 0x1234u, NpcArchetype.Worker, NpcPersonalityTrait.Friendly, false, "VINE");

            Assert.Equal(first.Name, second.Name);
            Assert.Equal(first.Occupation, second.Occupation);
            Assert.Equal(first.SpeakingStyle, second.SpeakingStyle);
            Assert.Equal(first.Quirk, second.Quirk);
            Assert.False(string.IsNullOrWhiteSpace(first.Name));
            Assert.Contains("elit", first.SpeakingStyle);
        }

        [Fact]
        public void PedProfileCatalog_ResolvesModelAwareOccupationStyleQuirkAndArchetype()
        {
            Assert.True(NpcPedProfileCatalog.Count >= 800);

            // a_f_y_bevhills_01 -> Elite, Young, Sosialita Rockford Hills
            NpcIdentityProfile bev = NpcInteractionEngine.ResolveIdentity(101, 1146800212u, NpcArchetype.Civilian, NpcPersonalityTrait.Chill, true, "DAVIS");
            Assert.Equal("Sosialita Rockford Hills", bev.Occupation);
            Assert.Contains("elit", bev.SpeakingStyle);
            Assert.Contains("anak muda", bev.SpeakingStyle);

            // s_m_m_doctor_01 -> EmergencyMedical -> Worker fallback
            Assert.Equal(NpcArchetype.Worker, NpcPedProfileCatalog.ResolveArchetypeFallback(3564307372u, NpcArchetype.Civilian));
            NpcIdentityProfile doc = NpcInteractionEngine.ResolveIdentity(102, 3564307372u, NpcArchetype.Worker, NpcPersonalityTrait.Friendly, false, "PBOX");
            Assert.Equal("Dokter", doc.Occupation);

            // g_m_y_ballaeast_01 -> GangCriminal -> GangMember fallback
            Assert.Equal(NpcArchetype.GangMember, NpcPedProfileCatalog.ResolveArchetypeFallback(4096714883u, NpcArchetype.Civilian));
            NpcIdentityProfile ballas = NpcInteractionEngine.ResolveIdentity(103, 4096714883u, NpcArchetype.GangMember, NpcPersonalityTrait.Hostile, false, "DAVIS");
            Assert.Equal("Anggota Geng Ballas", ballas.Occupation);

            // ig_lamardavis -> Fixed canonical name
            NpcIdentityProfile lamar = NpcInteractionEngine.ResolveIdentity(104, 1706635382u, NpcArchetype.Civilian, NpcPersonalityTrait.Chill, false, "STRAW");
            Assert.Equal("Lamar Davis", lamar.Name);
        }

        [Fact]
        public void FormatInventorySummary_AggregatesDuplicatesAndCapsEntries()
        {
            var items = new List<KeyValuePair<string, int>>
            {
                new KeyValuePair<string, int>("Air Mineral", 2),
                new KeyValuePair<string, int>("Burger", 1),
                new KeyValuePair<string, int>("Air Mineral", 3),
                new KeyValuePair<string, int>("Medkit", 1),
                new KeyValuePair<string, int>("Pancing", 1)
            };

            string summary = NpcAiChatEngine.FormatInventorySummary(items, maxEntries: 3);

            Assert.Contains("Air Mineral x5", summary);
            Assert.Contains("Burger x1", summary);
            Assert.Contains("Medkit x1", summary);
            Assert.Contains("(+1 lainnya)", summary);
        }

        [Fact]
        public void BuildSystemPrompt_IncludesIdentityWorldAwarenessMoodAndInventory()
        {
            var ctx = new NpcContextSnapshot
            {
                NpcName = "Raka",
                NpcOccupation = "Mekanik Bengkel",
                NpcSpeakingStyle = "santai ala jalanan",
                NpcQuirk = "agak mata duitan",
                Archetype = NpcArchetype.Worker,
                Personality = NpcPersonalityTrait.Chill,
                Mood = NpcMood.Friendly,
                TrustScore = 25,
                ZoneCode = "DAVIS",
                StreetName = "Carson Ave",
                HourOfDay = 23,
                WeatherName = "Raining",
                PlayerWantedLevel = 2,
                PlayerHealthPercent = 45,
                PlayerIsInjured = true,
                PlayerHasWeapon = true,
                PlayerIsAiming = true,
                PlayerWeaponName = "Pistol",
                RecentWorldIncident = "Pemain baru saja menembak senjata",
                NpcPocketCash = 1250,
                NpcInventorySummary = "Air Mineral x3, Medkit x1",
                NpcMemorySummary = "Pemain pernah membantu memperbaiki mobil."
            };

            string prompt = NpcAiChatEngine.BuildSystemPrompt(ctx);

            Assert.Contains("Raka", prompt);
            Assert.Contains("Mekanik Bengkel", prompt);
            Assert.Contains("Carson Ave", prompt);
            Assert.Contains("Wanted Bintang 2", prompt);
            Assert.Contains("HP 45%", prompt);
            Assert.Contains("MENODONGKAN", prompt);
            Assert.Contains("$1250", prompt);
            Assert.Contains("Air Mineral x3, Medkit x1", prompt);
            Assert.Contains("Pemain pernah membantu memperbaiki mobil.", prompt);
            Assert.Contains("SAVE_CONTACT", prompt);
            Assert.Contains("trust_delta", prompt);
            Assert.Contains("\"mood\"", prompt);
            Assert.Contains("\"memory\"", prompt);
        }

        [Fact]
        public void ParseAiReply_ExtractsAndClampsTrustDeltaAndMood()
        {
            var ctx = new NpcContextSnapshot { Archetype = NpcArchetype.Civilian };

            NpcInteractionOutcome friendly = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Makasih ya, kamu baik banget!\",\"action\":\"NONE\",\"cash\":0,\"trust_delta\":35,\"mood\":\"happy\"}",
                ctx);
            Assert.Equal(NpcAiChatEngine.MaxTrustDeltaPerTurn, friendly.TrustDelta);
            Assert.Equal(NpcMood.Happy, friendly.UpdatedMood);

            NpcInteractionOutcome hostile = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Jangan dekat-dekat!\",\"action\":\"NONE\",\"cash\":0,\"trust_delta\":-50,\"mood\":\"annoyed\"}",
                ctx);
            Assert.Equal(-NpcAiChatEngine.MaxTrustDeltaPerTurn, hostile.TrustDelta);
            Assert.Equal(NpcMood.Annoyed, hostile.UpdatedMood);
        }

        [Fact]
        public void ParseAiReply_SupportsPhase2WorldActionsAndGuards()
        {
            var stranger = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.GangMember,
                PlayerHasNearbyVehicle = true,
                PlayerHasWaypoint = true,
                ActiveCompanionCount = 0
            };

            NpcInteractionOutcome callPolice = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Saya lapor polisi!\",\"action\":\"CALL_POLICE\",\"mood\":\"scared\"}",
                stranger);
            Assert.Equal(NpcCommandIntent.CallPolice, callPolice.ResolvedAction);

            // Loyal companion cannot call police on player
            var companion = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                IsCompanion = true,
                PlayerHasNearbyVehicle = true,
                PlayerHasWaypoint = true
            };
            NpcInteractionOutcome blockedPolice = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Tidak jadi\",\"action\":\"CALL_POLICE\"}",
                companion);
            Assert.Equal(NpcCommandIntent.Greet, blockedPolice.ResolvedAction);

            NpcInteractionOutcome drive = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Siap antar ke waypoint!\",\"action\":\"DRIVE_TO_WAYPOINT\"}",
                companion);
            Assert.Equal(NpcCommandIntent.DriveToWaypoint, drive.ResolvedAction);

            NpcInteractionOutcome guard = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Saya jaga area ini!\",\"action\":\"GUARD_AREA\"}",
                companion);
            Assert.Equal(NpcCommandIntent.GuardArea, guard.ResolvedAction);

            NpcInteractionOutcome backup = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Woi teman-teman bantu!\",\"action\":\"CALL_BACKUP\"}",
                stranger);
            Assert.Equal(NpcCommandIntent.CallBackup, backup.ResolvedAction);

            NpcInteractionOutcome gift = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Nih buat kamu minum dulu.\",\"action\":\"GIVE_ITEM\",\"item\":\"coffee\"}",
                stranger);
            Assert.Equal(NpcCommandIntent.GiveItem, gift.ResolvedAction);
            Assert.Equal("coffee", gift.GiftItemDefName);
            Assert.Equal(1, gift.GiftItemAmount);
        }

        [Fact]
        public void BuildGiftEventPromptAndOfflineReaction_WorkForCashAndItem()
        {
            string cashPrompt = NpcAiChatEngine.BuildGiftEventPromptMessage("Cash", 50, isCash: true);
            Assert.Contains("$50", cashPrompt);

            string itemPrompt = NpcAiChatEngine.BuildGiftEventPromptMessage("Bottled Water", 1, isCash: false);
            Assert.Contains("Bottled Water", itemPrompt);

            var ctx = new NpcContextSnapshot { NpcName = "Raka" };
            NpcInteractionOutcome offlineCash = NpcAiChatEngine.EvaluateOfflineGiftReaction(ctx, "Cash", 200, isCash: true);
            Assert.True(offlineCash.TrustDelta > 0);
            Assert.Equal(NpcMood.Happy, offlineCash.UpdatedMood);

            NpcInteractionOutcome offlineItem = NpcAiChatEngine.EvaluateOfflineGiftReaction(ctx, "Burger", 1, isCash: false);
            Assert.True(offlineItem.TrustDelta > 0);
            Assert.Equal(NpcMood.Friendly, offlineItem.UpdatedMood);
        }

        [Fact]
        public void NpcPocketInventory_GenerateSerializeAndDeserialize_AreDeterministicAndRoundTrip()
        {
            var pocket1 = NpcInteractionEngine.GenerateInitialNpcInventory(77, 0xABCDu, NpcArchetype.Worker);
            var pocket2 = NpcInteractionEngine.GenerateInitialNpcInventory(77, 0xABCDu, NpcArchetype.Worker);

            Assert.NotEmpty(pocket1);
            Assert.Equal(pocket1.Count, pocket2.Count);

            string serialized = NpcInteractionEngine.SerializePocketInventory(pocket1);
            Assert.False(string.IsNullOrWhiteSpace(serialized));

            var restored = NpcInteractionEngine.DeserializePocketInventory(serialized);
            Assert.Equal(pocket1.Count, restored.Count);
            foreach (var kv in pocket1)
            {
                Assert.True(restored.ContainsKey(kv.Key));
                Assert.Equal(kv.Value, restored[kv.Key]);
            }
        }

        [Fact]
        public void ParseAiReply_AndMergeMemorySummary_HandleSaveContactAndMemoryNotes()
        {
            var ctx = new NpcContextSnapshot
            {
                NpcName = "Bima",
                Archetype = NpcArchetype.Civilian,
                TrustScore = 30,
                IsSavedContact = false
            };

            NpcInteractionOutcome outcome = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Oke catat nomorku ya!\",\"action\":\"SAVE_CONTACT\",\"mood\":\"happy\",\"trust_delta\":5,\"memory\":\"Pemain ramah dan mentraktir kopi\"}",
                ctx);

            Assert.Equal(NpcCommandIntent.SaveContact, outcome.ResolvedAction);
            Assert.Equal("Pemain ramah dan mentraktir kopi", outcome.MemoryNote);

            string merged = NpcAiChatEngine.MergeMemorySummary("", outcome.MemoryNote);
            Assert.Equal("Pemain ramah dan mentraktir kopi", merged);

            string merged2 = NpcAiChatEngine.MergeMemorySummary(merged, "Pemain mengajak keliling Vinewood");
            Assert.Contains("Pemain ramah dan mentraktir kopi", merged2);
            Assert.Contains("Pemain mengajak keliling Vinewood", merged2);

            // Duplicate note is not repeated
            string mergedDup = NpcAiChatEngine.MergeMemorySummary(merged2, "Pemain ramah dan mentraktir kopi");
            Assert.Equal(merged2, mergedDup);

            // Command menu exposes SaveContact when friendly and not yet saved
            var commands = NpcInteractionEngine.GetAvailableCommands(ctx);
            Assert.Contains(commands, c => c.Intent == NpcCommandIntent.SaveContact);

            ctx.IsSavedContact = true;
            var commandsAfterSave = NpcInteractionEngine.GetAvailableCommands(ctx);
            Assert.DoesNotContain(commandsAfterSave, c => c.Intent == NpcCommandIntent.SaveContact);
        }

        [Fact]
        public void ParseAiReply_SupportsOfferQuestForDeliverEscortDonateAndGuards()
        {
            var ctx = new NpcContextSnapshot
            {
                NpcName = "Dika",
                Archetype = NpcArchetype.Civilian,
                ZoneCode = "DOWNT",
                PlayerHasNearbyVehicle = true,
                NpcInventorySummary = "Air Mineral x1",
                HasAnyActiveQuest = false
            };

            // DeliverItem reward is clamped proportionally to item value (coffee base=55, max=100)
            NpcInteractionOutcome deliver = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Tolong belikan kopi dong!\",\"action\":\"OFFER_QUEST\",\"quest_type\":\"DELIVER_ITEM\",\"quest_target\":\"coffee\",\"quest_reward\":180,\"quest_desc\":\"Bawakan 1x Kopi panas\"}",
                ctx);
            Assert.Equal(NpcCommandIntent.OfferQuest, deliver.ResolvedAction);
            Assert.True(deliver.QuestOffer.HasValue && deliver.QuestOffer.Value.HasOffer);
            Assert.Equal(NpcQuestType.DeliverItem, deliver.QuestOffer.Value.Type);
            Assert.Equal("coffee", deliver.QuestOffer.Value.TargetId);
            Assert.InRange(deliver.QuestOffer.Value.RewardCash, 40, 100);

            // Asking for an item the NPC already carries swaps to another needed item
            NpcInteractionOutcome noDupItem = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Minta air dong\",\"action\":\"OFFER_QUEST\",\"quest_type\":\"DELIVER_ITEM\",\"quest_target\":\"water\",\"quest_reward\":50}",
                ctx);
            Assert.True(noDupItem.QuestOffer.HasValue);
            Assert.NotEqual("water", noDupItem.QuestOffer.Value.TargetId);

            // Escort works when player has a nearby vehicle
            NpcInteractionOutcome escort = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Antar saya ke dermaga Del Perro ya!\",\"action\":\"OFFER_QUEST\",\"quest_type\":\"ESCORT_TO_ZONE\",\"quest_target\":\"Del Perro\",\"quest_reward\":220,\"quest_desc\":\"Antar ke Del Perro Pier\"}",
                ctx);
            Assert.Equal(NpcCommandIntent.OfferQuest, escort.ResolvedAction);
            Assert.True(escort.QuestOffer.HasValue);
            Assert.Equal(NpcQuestType.EscortToZone, escort.QuestOffer.Value.Type);
            Assert.Equal("del_perro", escort.QuestOffer.Value.TargetId);
            Assert.Equal("Del Perro Pier", escort.QuestOffer.Value.TargetLabel);

            // Escort falls back to DeliverItem when player is on foot with no vehicle nearby
            ctx.PlayerHasNearbyVehicle = false;
            NpcInteractionOutcome escortNoCar = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Antar saya ke Sandy Shores!\",\"action\":\"OFFER_QUEST\",\"quest_type\":\"ESCORT_TO_ZONE\",\"quest_target\":\"Sandy Shores\",\"quest_reward\":400}",
                ctx);
            Assert.True(escortNoCar.QuestOffer.HasValue);
            Assert.Equal(NpcQuestType.DeliverItem, escortNoCar.QuestOffer.Value.Type);

            // DonateCash never pays back a larger cash reward (RewardCash == 0, grants Trust/contact instead)
            NpcInteractionOutcome donate = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Dompetku hilang, bisa bantu $200?\",\"action\":\"OFFER_QUEST\",\"quest_type\":\"DONATE_CASH\",\"quest_target\":\"200\",\"quest_reward\":350}",
                ctx);
            Assert.Equal(NpcCommandIntent.OfferQuest, donate.ResolvedAction);
            Assert.True(donate.QuestOffer.HasValue);
            Assert.Equal(NpcQuestType.DonateCash, donate.QuestOffer.Value.Type);
            Assert.Equal(200, donate.QuestOffer.Value.TargetAmount);
            Assert.Equal(0, donate.QuestOffer.Value.RewardCash);

            // Guard: cannot offer another quest while one is already active
            ctx.HasAnyActiveQuest = true;
            NpcInteractionOutcome blocked = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Ada misi lagi\",\"action\":\"OFFER_QUEST\",\"quest_type\":\"DELIVER_ITEM\",\"quest_target\":\"water\"}",
                ctx);
            Assert.Equal(NpcCommandIntent.Greet, blocked.ResolvedAction);
            Assert.False(blocked.QuestOffer.HasValue);
        }

        [Fact]
        public void OfflineQuestGenerator_AndCommandMenu_HandleQuestLifecycle()
        {
            var injuredCtx = new NpcContextSnapshot
            {
                NpcName = "Sari",
                Archetype = NpcArchetype.Civilian,
                NpcHealthPercent = 50,
                HasAnyActiveQuest = false
            };

            NpcQuestOffer injuredOffer = NpcInteractionEngine.GenerateOfflineQuestOffer(injuredCtx, 15);
            Assert.Equal(NpcQuestType.DeliverItem, injuredOffer.Type);
            Assert.Equal("bandage", injuredOffer.TargetId);

            NpcInteractionOutcome chatQuest = NpcAiChatEngine.EvaluateOfflineFreeChat(injuredCtx, "Ada misi atau butuh bantuan?", 20);
            Assert.Equal(NpcCommandIntent.OfferQuest, chatQuest.ResolvedAction);
            Assert.True(chatQuest.QuestOffer.HasValue && chatQuest.QuestOffer.Value.HasOffer);

            var commandsIdle = NpcInteractionEngine.GetAvailableCommands(injuredCtx);
            Assert.Contains(commandsIdle, c => c.Intent == NpcCommandIntent.AskForJob);
            Assert.DoesNotContain(commandsIdle, c => c.Intent == NpcCommandIntent.CancelQuest);

            injuredCtx.HasAnyActiveQuest = true;
            injuredCtx.HasActiveQuestWithThisNpc = true;
            var commandsActive = NpcInteractionEngine.GetAvailableCommands(injuredCtx);
            Assert.DoesNotContain(commandsActive, c => c.Intent == NpcCommandIntent.AskForJob);
            Assert.Contains(commandsActive, c => c.Intent == NpcCommandIntent.CancelQuest);
        }

        [Fact]
        public void FightProvocation_CommandOfflineAndHostileAutoEscalation_TriggerAttack()
        {
            var ctx = new NpcContextSnapshot
            {
                NpcName = "Budi",
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Chill,
                TrustScore = -25
            };

            // Menu exposes ProvokeFight ("Ajak Gelut")
            var commands = NpcInteractionEngine.GetAvailableCommands(ctx);
            Assert.Contains(commands, c => c.Intent == NpcCommandIntent.ProvokeFight);

            // Direct ProvokeFight evaluates to Attack + Hostile
            NpcInteractionOutcome directFight = NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.ProvokeFight, 50);
            Assert.Equal(NpcCommandIntent.Attack, directFight.ResolvedAction);
            Assert.Equal(NpcMood.Hostile, directFight.UpdatedMood);

            // Offline chat provocation triggers Attack for non-nervous NPCs
            NpcInteractionOutcome offlineFight = NpcAiChatEngine.EvaluateOfflineFreeChat(ctx, "Ayo gelut sini maju!", 50);
            Assert.Equal(NpcCommandIntent.Attack, offlineFight.ResolvedAction);

            // Hostile mood auto-escalates to Attack when trust drops <= -30
            NpcInteractionOutcome escalated = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Cukup! Gua muak sama lu!\",\"action\":\"NONE\",\"trust_delta\":-10,\"mood\":\"hostile\"}",
                ctx);
            Assert.Equal(NpcCommandIntent.Attack, escalated.ResolvedAction);

            // Nervous NPCs do not auto-escalate to Attack
            ctx.Personality = NpcPersonalityTrait.Nervous;
            NpcInteractionOutcome nervousNoEscalate = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Jangan dekat-dekat!\",\"action\":\"NONE\",\"trust_delta\":-10,\"mood\":\"hostile\"}",
                ctx);
            Assert.Equal(NpcCommandIntent.Greet, nervousNoEscalate.ResolvedAction);
        }

        [Fact]
        public void BuildSystemPrompt_AndOfflineGreet_PreservePhoneMeetupContext()
        {
            var ctx = new NpcContextSnapshot
            {
                NpcName = "Devin",
                NpcOccupation = "Warga Lokal",
                Personality = NpcPersonalityTrait.Nervous,
                IsSavedContact = true,
                ArrivedByPhoneMeetup = true,
                TrustScore = 30,
                ZoneDisplayName = "Downtown"
            };

            string prompt = NpcAiChatEngine.BuildSystemPrompt(ctx);
            Assert.DoesNotContain("Orang asing di jalanan", prompt);
            Assert.Contains("janjian lewat telepon/SMS", prompt);
            Assert.Contains("JANGAN tiba-tiba bilang buru-buru mau pergi", prompt);

            NpcInteractionOutcome greet = NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Greet, 50);
            Assert.Contains("ketemu", greet.ReplyText, System.StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("terburu-buru", greet.ReplyText, System.StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void RobberyByDialog_PromptAndScaredAutoEscalation_TriggerHandsUpFleeOrCallPolice()
        {
            var armedCtx = new NpcContextSnapshot
            {
                NpcName = "Andi",
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Chill,
                PlayerHasWeapon = true,
                TrustScore = 0
            };

            string armedPrompt = NpcAiChatEngine.BuildSystemPrompt(armedCtx);
            Assert.Contains("memalak, membegal, merampok", armedPrompt);
            Assert.Contains("HANDS_UP", armedPrompt);

            // Armed robbery with scared mood + NONE auto-escalates to HandsUp and preserves cash
            NpcInteractionOutcome armedEscalated = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Ampun bang, ini uang saya!\",\"action\":\"NONE\",\"cash\":120,\"trust_delta\":-15,\"mood\":\"scared\"}",
                armedCtx);
            Assert.Equal(NpcCommandIntent.HandsUp, armedEscalated.ResolvedAction);
            Assert.Equal(120, armedEscalated.CashHandedOver);

            // Unarmed robbery on nervous NPC auto-escalates to Flee
            var nervousUnarmedCtx = new NpcContextSnapshot
            {
                NpcName = "Sinta",
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Nervous,
                PlayerHasWeapon = false,
                TrustScore = 0
            };
            NpcInteractionOutcome nervousFlee = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Jangan sakiti saya!\",\"action\":\"NONE\",\"trust_delta\":-15,\"mood\":\"scared\"}",
                nervousUnarmedCtx);
            Assert.Equal(NpcCommandIntent.Flee, nervousFlee.ResolvedAction);

            // Unarmed robbery on non-nervous civilian with heavy negative trust auto-escalates to CallPolice
            var civilianUnarmedCtx = new NpcContextSnapshot
            {
                NpcName = "Rudi",
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Chill,
                PlayerHasWeapon = false,
                TrustScore = 0
            };
            string unarmedPrompt = NpcAiChatEngine.BuildSystemPrompt(civilianUnarmedCtx);
            Assert.Contains("CALL_POLICE", unarmedPrompt);

            NpcInteractionOutcome callPolice = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Tolong! Ada perampok!\",\"action\":\"NONE\",\"trust_delta\":-15,\"mood\":\"scared\"}",
                civilianUnarmedCtx);
            Assert.Equal(NpcCommandIntent.CallPolice, callPolice.ResolvedAction);
        }

        [Fact]
        public void PhonelessNpc_CannotCallPolice_DowngradesToFleeUnlessCop()
        {
            var phonelessCivilian = new NpcContextSnapshot
            {
                NpcName = "Dodi",
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Chill,
                PlayerHasWeapon = false,
                NpcHasPhone = false,
                TrustScore = -25
            };

            string prompt = NpcAiChatEngine.BuildSystemPrompt(phonelessCivilian);
            Assert.Contains("tidak membawa handphone", prompt);

            // Explicit CALL_POLICE is downgraded to Flee when NPC has no phone
            NpcInteractionOutcome explicitCall = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Saya telepon polisi!\",\"action\":\"CALL_POLICE\",\"trust_delta\":-15,\"mood\":\"scared\"}",
                phonelessCivilian);
            Assert.Equal(NpcCommandIntent.Flee, explicitCall.ResolvedAction);

            // Scared auto-escalation also falls back to Flee instead of CallPolice
            NpcInteractionOutcome scaredEscalate = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Tolong!\",\"action\":\"NONE\",\"trust_delta\":-15,\"mood\":\"scared\"}",
                phonelessCivilian);
            Assert.Equal(NpcCommandIntent.Flee, scaredEscalate.ResolvedAction);

            // Police officers still have radio even if NpcHasPhone is false
            var copCtx = new NpcContextSnapshot
            {
                NpcName = "Officer Miller",
                Archetype = NpcArchetype.Police,
                Personality = NpcPersonalityTrait.Chill,
                NpcHasPhone = false,
                TrustScore = -25
            };
            NpcInteractionOutcome copCall = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Dispatch, butuh bantuan!\",\"action\":\"CALL_POLICE\",\"trust_delta\":-15,\"mood\":\"hostile\"}",
                copCtx);
            Assert.Equal(NpcCommandIntent.CallPolice, copCall.ResolvedAction);
        }

        [Fact]
        public void GetAvailableCommands_ShowsFriskOnlyWhenSurrendered()
        {
            var normalCtx = new NpcContextSnapshot
            {
                NpcName = "Budi",
                Archetype = NpcArchetype.Civilian,
                Mood = NpcMood.Neutral,
                IsSurrendered = false
            };
            var normalCmds = NpcInteractionEngine.GetAvailableCommands(normalCtx);
            Assert.DoesNotContain(normalCmds, c => c.Intent == NpcCommandIntent.Frisk);

            var scaredOnlyCtx = new NpcContextSnapshot
            {
                NpcName = "Budi",
                Archetype = NpcArchetype.Civilian,
                Mood = NpcMood.Scared,
                PlayerHasWeapon = true,
                IsSurrendered = false
            };
            var scaredCmds = NpcInteractionEngine.GetAvailableCommands(scaredOnlyCtx);
            Assert.DoesNotContain(scaredCmds, c => c.Intent == NpcCommandIntent.Frisk);

            var surrenderedCtx = new NpcContextSnapshot
            {
                NpcName = "Budi",
                Archetype = NpcArchetype.Civilian,
                Mood = NpcMood.Scared,
                IsSurrendered = true
            };
            var surrenderedCmds = NpcInteractionEngine.GetAvailableCommands(surrenderedCtx);
            Assert.NotEmpty(surrenderedCmds);
            Assert.Equal(NpcCommandIntent.Frisk, surrenderedCmds[0].Intent);
            Assert.Equal("Geledah / Loot", surrenderedCmds[0].Label);
            Assert.True(surrenderedCmds[0].IsHostile);
            Assert.Contains(surrenderedCmds, c => c.Intent == NpcCommandIntent.RestrainToggle);
            Assert.Contains(surrenderedCmds, c => c.Intent == NpcCommandIntent.CarryBody);

            var deadSurrenderedCtx = new NpcContextSnapshot
            {
                NpcName = "Budi",
                IsSurrendered = true,
                IsDead = true
            };
            var deadCmds = NpcInteractionEngine.GetAvailableCommands(deadSurrenderedCtx);
            Assert.Contains(deadCmds, c => c.Intent == NpcCommandIntent.Frisk);
            Assert.Contains(deadCmds, c => c.Intent == NpcCommandIntent.CarryBody);
        }

        [Fact]
        public void CoercedFollow_AllowedWhenArmedCivilian_BlockedWhenUnarmedOrPolice()
        {
            var armedCivilian = new NpcContextSnapshot
            {
                NpcName = "Agus",
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Nervous,
                PlayerHasWeapon = true
            };

            string prompt = NpcAiChatEngine.BuildSystemPrompt(armedCivilian);
            Assert.Contains("COERCED_FOLLOW", prompt);

            NpcInteractionOutcome coerced = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Iya jangan tembak, saya ikut!\",\"action\":\"COERCED_FOLLOW\",\"trust_delta\":-10,\"mood\":\"scared\"}",
                armedCivilian);
            Assert.Equal(NpcCommandIntent.CoercedFollow, coerced.ResolvedAction);
            Assert.Equal(NpcMood.Scared, coerced.UpdatedMood);

            // Unarmed player cannot force COERCED_FOLLOW: nervous civilian flees instead
            var unarmedNervous = new NpcContextSnapshot
            {
                NpcName = "Agus",
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Nervous,
                PlayerHasWeapon = false
            };
            NpcInteractionOutcome unarmedRes = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Nggak mau!\",\"action\":\"COERCED_FOLLOW\",\"mood\":\"scared\"}",
                unarmedNervous);
            Assert.Equal(NpcCommandIntent.Flee, unarmedRes.ResolvedAction);

            // Police cannot be coerced to follow
            var policeCtx = new NpcContextSnapshot
            {
                NpcName = "Officer Davis",
                Archetype = NpcArchetype.Police,
                PlayerHasWeapon = true
            };
            NpcInteractionOutcome policeRes = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Tidak mungkin!\",\"action\":\"COERCED_FOLLOW\"}",
                policeCtx);
            Assert.Equal(NpcCommandIntent.Greet, policeRes.ResolvedAction);
        }

        [Fact]
        public void PlayerAssignedQuest_ParsesNegotiationAcceptanceAndDistraction()
        {
            var ctx = new NpcContextSnapshot
            {
                NpcName = "Rina",
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Chill,
                NpcAssignedTaskSummary = "Sedang tawar-menawar tugas 'Alihkan perhatian' (minta bayaran $150, sudah dibayar $150)"
            };

            string prompt = NpcAiChatEngine.BuildSystemPrompt(ctx);
            Assert.Contains("CREATE_DISTRACTION", prompt);
            Assert.Contains("task_status", prompt);
            Assert.Contains("sudah dibayar $150", prompt);

            NpcInteractionOutcome negotiating = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Boleh, tapi kasih $150 dulu ya.\",\"action\":\"NONE\",\"task_status\":\"NEGOTIATING\",\"task_fee\":150,\"task_desc\":\"Jaga mobil di gang\"}",
                ctx);
            Assert.True(negotiating.AssignedTask.HasValue);
            Assert.Equal(NpcAssignedTaskStatus.Negotiating, negotiating.AssignedTask.Value.Status);
            Assert.Equal(150, negotiating.AssignedTask.Value.AgreedFee);
            Assert.Equal("Jaga mobil di gang", negotiating.AssignedTask.Value.Description);

            NpcInteractionOutcome accepted = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Siap, saya bikin ribut di sana sekarang!\",\"action\":\"CREATE_DISTRACTION\",\"task_status\":\"ACCEPTED\",\"task_fee\":150,\"task_desc\":\"Alihkan perhatian\"}",
                ctx);
            Assert.Equal(NpcCommandIntent.CreateDistraction, accepted.ResolvedAction);
            Assert.True(accepted.AssignedTask.HasValue);
            Assert.Equal(NpcAssignedTaskStatus.Accepted, accepted.AssignedTask.Value.Status);
        }

        [Fact]
        public void ArmedGuardOrGang_DoesNotFleeOnProvocation_AndPromptIncludesNpcWeapon()
        {
            var guardCtx = new NpcContextSnapshot
            {
                NpcName = "Penjaga",
                Archetype = NpcArchetype.Security,
                Personality = NpcPersonalityTrait.Nervous,
                NpcHasWeapon = true,
                NpcWeaponName = "Pistol",
                NpcHealthPercent = 100,
                TrustScore = -10
            };

            string prompt = NpcAiChatEngine.BuildSystemPrompt(guardCtx);
            Assert.Contains("Kamu sendiri membawa senjata (Pistol)", prompt);
            Assert.Contains("JANGAN kabur (FLEE)", prompt);

            // Even if LLM replies with FLEE, guard converts to ATTACK
            NpcInteractionOutcome fleeAttempt = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Aduh bahaya!\",\"action\":\"FLEE\",\"mood\":\"scared\"}",
                guardCtx);
            Assert.Equal(NpcCommandIntent.Attack, fleeAttempt.ResolvedAction);

            // Even if LLM replies NONE + scared, guard stands ground and attacks
            NpcInteractionOutcome scaredNone = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Jangan macam-macam!\",\"action\":\"NONE\",\"mood\":\"scared\"}",
                guardCtx);
            Assert.Equal(NpcCommandIntent.Attack, scaredNone.ResolvedAction);

            // Critically injured guard (< 25% HP) is allowed to flee
            guardCtx.NpcHealthPercent = 20;
            NpcInteractionOutcome lowHpFlee = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Saya mundur dulu!\",\"action\":\"FLEE\",\"mood\":\"scared\"}",
                guardCtx);
            Assert.Equal(NpcCommandIntent.Flee, lowHpFlee.ResolvedAction);
        }

        [Fact]
        public void ExtractProviderContent_Gemini_SkipsThoughtParts()
        {
            string rawGemini =
                "{\"candidates\":[{\"content\":{\"parts\":[" +
                "{\"text\":\"Internal reasoning about the player\",\"thought\":true}," +
                "{\"text\":\"{\\\"reply\\\":\\\"Halo bro!\\\",\\\"action\\\":\\\"NONE\\\"}\"}" +
                "]}}]}";

            string extracted = NpcAiChatEngine.ExtractProviderContent("gemini", rawGemini);
            Assert.Equal("{\"reply\":\"Halo bro!\",\"action\":\"NONE\"}", extracted);

            // Also works when "thought": true appears before "text"
            string rawGeminiReversed =
                "{\"candidates\":[{\"content\":{\"parts\":[" +
                "{\"thought\":true,\"text\":\"Thinking first\"}," +
                "{\"text\":\"{\\\"reply\\\":\\\"Siap!\\\"}\"}" +
                "]}}]}";

            string extractedReversed = NpcAiChatEngine.ExtractProviderContent("gemini", rawGeminiReversed);
            Assert.Equal("{\"reply\":\"Siap!\"}", extractedReversed);
        }

        [Fact]
        public void ParseAiReply_IgnoresQuotedJsonKeysInsideReplyString()
        {
            var ctx = new NpcContextSnapshot
            {
                NpcName = "Dika",
                Archetype = NpcArchetype.Civilian,
                PlayerHasWeapon = true
            };

            string payload = "{\"reply\":\"Dia tadi bilang \\\"cash\\\": 500 tapi bohong!\",\"action\":\"HANDS_UP\",\"cash\":0}";
            NpcInteractionOutcome outcome = NpcAiChatEngine.ParseAiReply(payload, ctx);

            Assert.Equal(NpcCommandIntent.HandsUp, outcome.ResolvedAction);
            Assert.Equal(0, outcome.CashHandedOver);
        }
    }
}
