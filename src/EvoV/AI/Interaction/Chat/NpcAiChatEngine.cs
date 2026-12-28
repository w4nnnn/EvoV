using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace EvoV.AI
{
    /// <summary>
    /// Pure-C# AI text chat prompt builder, multi-provider JSON codec (Ollama, Gemini, OpenAI),
    /// action-tag parser, and smart Indonesian offline fallback engine.
    /// Zero GTA/SHVDN coupling so every prompt, parser, and fallback branch is unit-tested.
    /// </summary>
    public static partial class NpcAiChatEngine
    {
        public const int MaxHistoryTurns = 6;
        public const int MaxReplyLength = 220;
        public const int MaxAiCashHandover = 250;
        public const int MaxTrustDeltaPerTurn = 20;

        public static string NormalizeProvider(string provider)
        {
            if (string.IsNullOrWhiteSpace(provider))
            {
                return "ollama";
            }

            string lower = provider.Trim().ToLowerInvariant();
            if (lower == "nectere")
            {
                return "coarena";
            }

            if (lower == "bansos.gratis")
            {
                return "bansos";
            }

            if (lower == "gemini" || lower == "openai" || lower == "ollama" || lower == "coarena" || lower == "bansos")
            {
                return lower;
            }

            return "ollama";
        }

        public static string FormatProviderBadge(bool enabled, string provider, string apiKey)
        {
            if (!enabled)
            {
                return "OFFLINE";
            }

            string norm = NormalizeProvider(provider);
            if ((norm == "gemini" || norm == "openai" || norm == "coarena") && string.IsNullOrWhiteSpace(apiKey))
            {
                return "OFFLINE (NO KEY)";
            }

            return "AI: " + norm.ToUpperInvariant();
        }

        public static string ResolveRequestUrl(string provider, string configuredEndpoint, string model)
        {
            string norm = NormalizeProvider(provider);
            string safeModel = string.IsNullOrWhiteSpace(model)
                ? (norm == "gemini"
                    ? "gemma-4-26b-a4b-it"
                    : (norm == "coarena"
                        ? "deepseek-v4-1-flash-1017"
                        : (norm == "bansos"
                            ? "deepseek-v4.1-flash-1214"
                            : (norm == "openai" ? "gpt-4o-mini" : "llama3.2:3b"))))
                : model.Trim();

            if (norm == "gemini")
            {
                if (!string.IsNullOrWhiteSpace(configuredEndpoint) &&
                    configuredEndpoint.IndexOf("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string trimmed = configuredEndpoint.Trim();
                    int queryIdx = trimmed.IndexOf('?');
                    return queryIdx >= 0 ? trimmed.Substring(0, queryIdx) : trimmed;
                }

                return "https://generativelanguage.googleapis.com/v1beta/models/"
                    + Uri.EscapeDataString(safeModel)
                    + ":generateContent";
            }

            if (norm == "coarena")
            {
                if (!string.IsNullOrWhiteSpace(configuredEndpoint) &&
                    configuredEndpoint.IndexOf("coarena.ai", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return EnsureChatCompletionsSuffix(configuredEndpoint.Trim());
                }

                return "https://coarena.ai/api/v1/chat/completions";
            }

            if (norm == "bansos")
            {
                if (!string.IsNullOrWhiteSpace(configuredEndpoint) &&
                    configuredEndpoint.IndexOf("bansos.gratis", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return EnsureChatCompletionsSuffix(configuredEndpoint.Trim());
                }

                return "https://bansos.gratis/v1/chat/completions";
            }

            if (norm == "openai")
            {
                if (!string.IsNullOrWhiteSpace(configuredEndpoint) &&
                    configuredEndpoint.IndexOf("127.0.0.1:11434", StringComparison.OrdinalIgnoreCase) < 0 &&
                    configuredEndpoint.IndexOf("coarena.ai", StringComparison.OrdinalIgnoreCase) < 0 &&
                    configuredEndpoint.IndexOf("bansos.gratis", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    return EnsureChatCompletionsSuffix(configuredEndpoint.Trim());
                }

                return "https://api.openai.com/v1/chat/completions";
            }

            return string.IsNullOrWhiteSpace(configuredEndpoint)
                ? "http://127.0.0.1:11434/api/chat"
                : configuredEndpoint.Trim();
        }

        private static string EnsureChatCompletionsSuffix(string endpoint)
        {
            string trimmed = endpoint.TrimEnd('/');
            if (trimmed.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }

            if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed + "/chat/completions";
            }

            return trimmed;
        }

        /// <summary>
        /// Formats player inventory items into a compact, token-efficient summary for the AI system prompt.
        /// Aggregates duplicate labels and caps output at <paramref name="maxEntries"/> items.
        /// </summary>
        public static string FormatInventorySummary(IEnumerable<KeyValuePair<string, int>> items, int maxEntries = 8)
        {
            if (items == null || maxEntries <= 0)
            {
                return string.Empty;
            }

            var totals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>(maxEntries + 4);

            foreach (KeyValuePair<string, int> kv in items)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value <= 0)
                {
                    continue;
                }

                string label = SanitizeAscii(kv.Key.Trim(), 32);
                if (string.IsNullOrEmpty(label))
                {
                    continue;
                }

                if (totals.TryGetValue(label, out int existing))
                {
                    totals[label] = existing + kv.Value;
                }
                else
                {
                    totals[label] = kv.Value;
                    order.Add(label);
                }
            }

            if (order.Count == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder(160);
            int limit = Math.Min(order.Count, maxEntries);
            for (int i = 0; i < limit; i++)
            {
                if (i > 0) sb.Append(", ");
                string name = order[i];
                sb.Append(name).Append(" x").Append(totals[name].ToString(CultureInfo.InvariantCulture));
            }

            if (order.Count > maxEntries)
            {
                sb.Append(" (+").Append((order.Count - maxEntries).ToString(CultureInfo.InvariantCulture)).Append(" lainnya)");
            }

            return sb.ToString();
        }

        public static string BuildSystemPrompt(NpcContextSnapshot ctx)
        {
            if (ctx == null)
            {
                return string.Empty;
            }

            string zone = string.IsNullOrWhiteSpace(ctx.ZoneDisplayName)
                ? NpcInteractionLabels.FormatZoneName(ctx.ZoneCode)
                : ctx.ZoneDisplayName;
            string role = NpcInteractionLabels.ArchetypeName(ctx.Archetype);
            string personality = NpcInteractionLabels.PersonalityName(ctx.Personality);
            string gender = ctx.IsFemale ? "Perempuan" : "Laki-laki";
            string status;
            if (ctx.IsCoercedFollowing)
            {
                status = "Sedang dipaksa ikut berjalan oleh pemain di bawah ancaman senjata (ketakutan)";
            }
            else if (ctx.ArrivedByPhoneMeetup)
            {
                status = "Kontak kenalan pemain yang baru saja datang menemui pemain sesuai janjian lewat telepon/SMS";
            }
            else if (ctx.IsCompanion)
            {
                status = ctx.IsWaiting ? "Pendamping pemain (sedang menunggu)" : "Pendamping pemain (sedang mengikuti)";
            }
            else if (ctx.IsSavedContact)
            {
                status = "Kontak kenalan pemain yang sudah saling kenal";
            }
            else
            {
                status = "Orang asing di jalanan";
            }

            var sb = new StringBuilder(960);
            sb.Append("Kamu adalah NPC hidup di GTA V (Los Santos). ");

            // 1. Dynamic NPC Identity
            if (!string.IsNullOrWhiteSpace(ctx.NpcName))
            {
                sb.Append("Identitas: nama ").Append(ctx.NpcName);
                if (!string.IsNullOrWhiteSpace(ctx.NpcOccupation))
                {
                    sb.Append(", profesi ").Append(ctx.NpcOccupation);
                }

                sb.Append(" (").Append(role).Append(", ").Append(gender).Append(", sifat ").Append(personality).Append("). ");
            }
            else
            {
                sb.Append("Profil: ").Append(role).Append(", ").Append(gender).Append(", sifat ").Append(personality).Append(". ");
            }

            if (!string.IsNullOrWhiteSpace(ctx.NpcSpeakingStyle))
            {
                sb.Append("Gaya bicara: ").Append(ctx.NpcSpeakingStyle).Append(". ");
            }

            if (!string.IsNullOrWhiteSpace(ctx.NpcQuirk))
            {
                sb.Append("Ciri saat ini: ").Append(ctx.NpcQuirk).Append(". ");
            }

            // 2. Relationship, Trust, Mood & Persistent Memory
            sb.Append("Status: ").Append(status)
              .Append(". Trust: ").Append(ctx.TrustScore).Append(" (").Append(NpcInteractionLabels.TrustTierName(ctx.TrustScore)).Append(")")
              .Append(". Mood saat ini: ").Append(NpcInteractionLabels.MoodName(ctx.Mood)).Append(". ");

            if (!string.IsNullOrWhiteSpace(ctx.NpcMemorySummary))
            {
                sb.Append("Ingatanmu tentang pemain ini: ").Append(ctx.NpcMemorySummary).Append(". ");
            }

            if (ctx.ArrivedByPhoneMeetup)
            {
                sb.Append("PENTING: Kamu sengaja datang ke lokasi ini karena barusan sepakat bertemu dan berbincang dengan pemain lewat telepon/SMS. ");
                sb.Append("Tetap santai, sambungkan obrolan dengan percakapan telepon/SMS terakhir, dan JANGAN tiba-tiba bilang buru-buru mau pergi atau memilih action DISMISS/FLEE kecuali pemain sendiri menyuruh pergi, bersikap kasar/mengancam, atau situasi darurat. ");
            }

            // 3. Deep World Awareness
            sb.Append("Konteks dunia: ");
            if (!string.IsNullOrWhiteSpace(ctx.StreetName))
            {
                sb.Append("jalan ").Append(ctx.StreetName).Append(", ");
            }

            sb.Append("zona ").Append(zone)
              .Append(", jam ").Append(ctx.HourOfDay.ToString("00", CultureInfo.InvariantCulture)).Append(":00")
              .Append(", cuaca ").Append(string.IsNullOrWhiteSpace(ctx.WeatherName) ? "Clear" : ctx.WeatherName).Append(". ");

            if (ctx.PlayerWantedLevel > 0)
            {
                sb.Append("PERHATIAN: Pemain sedang diburu polisi (Wanted Bintang ").Append(ctx.PlayerWantedLevel).Append(")! ");
            }

            if (ctx.PlayerIsInjured)
            {
                sb.Append("Pemain terlihat terluka (HP ").Append(ctx.PlayerHealthPercent).Append("%). ");
            }

            if (ctx.NpcHealthPercent > 0 && ctx.NpcHealthPercent < 70)
            {
                sb.Append("Kamu sendiri sedang terluka (HP ").Append(ctx.NpcHealthPercent).Append("%). ");
            }

            if (!string.IsNullOrWhiteSpace(ctx.RecentWorldIncident))
            {
                sb.Append("Kejadian barusan di sekitar: ").Append(ctx.RecentWorldIncident).Append(". ");
            }

            if (ctx.PlayerHasWeapon)
            {
                sb.Append(ctx.PlayerIsAiming
                    ? "Pemain sedang MENODONGKAN senjata ("
                    : "Pemain sedang memegang senjata (");
                sb.Append(ctx.PlayerWeaponName).Append("). ");
            }
            else
            {
                sb.Append("Pemain tidak memegang senjata. ");
            }

            if (ctx.PlayerHasNearbyVehicle && !string.IsNullOrWhiteSpace(ctx.PlayerVehicleName))
            {
                sb.Append("Mobil pemain di dekat sini: ").Append(ctx.PlayerVehicleName)
                  .Append(ctx.PlayerVehicleDamaged ? " (penyok/rusak). " : " (mulus). ");
            }

            if (ctx.PlayerHasWaypoint)
            {
                sb.Append("Pemain memasang titik tujuan (Waypoint) di peta. ");
            }

            // 4. NPC Own Inventory & Weapon Awareness
            if (ctx.NpcHasWeapon)
            {
                sb.Append("Kamu sendiri membawa senjata (")
                  .Append(string.IsNullOrWhiteSpace(ctx.NpcWeaponName) ? "Senjata" : ctx.NpcWeaponName)
                  .Append("). ");
            }
            sb.Append("Uang di kantongmu sendiri: $").Append(Math.Max(0, ctx.NpcPocketCash).ToString(CultureInfo.InvariantCulture)).Append(". ");
            int npcTransferLimit = NpcTradeEvaluator.GetRemainingNpcTransferLimit(ctx);
            if (npcTransferLimit > 0 && ctx.PlayerHasPhone)
            {
                sb.Append("Kamu juga bisa transfer bank sampai $").Append(npcTransferLimit.ToString(CultureInfo.InvariantCulture)).Append(" jika harga melebihi uang sakumu. ");
            }
            if (!string.IsNullOrWhiteSpace(ctx.NpcInventorySummary))
            {
                sb.Append("Isi tas/kantong kamu sendiri (NPC) yang bisa kamu jual ke pemain: ").Append(ctx.NpcInventorySummary).Append(". ");
            }
            else
            {
                sb.Append("Tas/kantongmu sendiri sedang kosong. ");
            }

            sb.Append("Uang tunai pemain: $").Append(Math.Max(0, ctx.PlayerCash).ToString(CultureInfo.InvariantCulture));
            if (ctx.PlayerHasPhone)
            {
                sb.Append(" (Saldo Bank: $").Append(Math.Max(0, ctx.PlayerBankBalance).ToString(CultureInfo.InvariantCulture)).Append(")");
            }
            sb.Append(". ");
            if (!string.IsNullOrWhiteSpace(ctx.PlayerInventorySummary))
            {
                sb.Append("Barang di tas pemain yang bisa dijual: ").Append(ctx.PlayerInventorySummary).Append(". ");
            }

            if (ctx.HasActiveQuestWithThisNpc && !string.IsNullOrWhiteSpace(ctx.ActiveQuestSummary))
            {
                sb.Append("Misi aktif darimu untuk pemain saat ini: ").Append(ctx.ActiveQuestSummary).Append(". ");
            }

            if (!string.IsNullOrWhiteSpace(ctx.NpcAssignedTaskSummary))
            {
                sb.Append("Tugas/kesepakatan dari pemain untukmu saat ini: ").Append(ctx.NpcAssignedTaskSummary).Append(". ");
            }

            string relContext = NpcRelationshipEvaluator.FormatRelationshipPromptContext(ctx);
            if (!string.IsNullOrWhiteSpace(relContext))
            {
                sb.Append(relContext);
            }

            // 5. Output contract
            sb.Append("Jawab natural sesuai identitas & situasi (maksimal 2 kalimat bahasa Indonesia, ASCII biasa tanpa emoji). ");
            sb.Append("BALAS HANYA JSON VALID dengan format: ");
            sb.Append("{\"reply\":\"teks dialog\",\"action\":\"NONE\",\"cash\":0,\"trust_delta\":0,\"affection_delta\":0,\"rel_status\":\"\",\"mood\":\"neutral\",\"item\":\"\",\"memory\":\"\",\"quest_type\":\"\",\"quest_target\":\"\",\"quest_reward\":0,\"quest_desc\":\"\",\"task_status\":\"\",\"task_fee\":0,\"task_desc\":\"\",\"trade_status\":\"\",\"trade_dir\":\"\",\"trade_item\":\"\",\"trade_qty\":1,\"trade_price\":0}. ");
            sb.Append("Nilai action: NONE, FOLLOW, COERCED_FOLLOW, WAIT, STAY_SAFEHOUSE, ENTER_VEHICLE, LEAVE_VEHICLE, DRIVE_TO_WAYPOINT, GUARD_AREA, CREATE_DISTRACTION, HANDS_UP, FORCE_KNEEL, FLEE, ATTACK, CALL_POLICE, CALL_BACKUP, GIVE_ITEM, SAVE_CONTACT, OFFER_QUEST, HEAL, HIRE_GUARD, ASK_RUMOR, BRIBE, COMPLIMENT, HUG, HANGOUT, DISMISS. ");
            sb.Append("Nilai mood: neutral, friendly, happy, annoyed, scared, hostile. ");
            sb.Append("Nilai trust_delta: -20 sampai 20 sesuai sikap pemain. ");
            sb.Append("Jika percakapan bersifat romantis/PDKT/pacaran (tetap sopan & non-eksplisit): isi affection_delta (-20 sampai 20), dan opsional rel_status (\"CRUSH\", \"PARTNER\" jika sepakat jadian, atau \"EX\" jika putus). ");
            sb.Append("Jika pemain menghina keras, memprovokasi, menantang gelut/berantem, atau Trust sudah <= -25 dan kamu marah, gunakan action ATTACK agar kamu langsung maju melawan (atau FLEE jika sifatmu penakut dan tidak bersenjata). ");
            if (ShouldStandGroundAndFight(ctx))
            {
                sb.Append("Karena kamu penjaga wilayah/geng/polisi atau membawa senjata, JANGAN kabur (FLEE) saat diprovokasi atau ditantang; gunakan ATTACK atau CALL_BACKUP untuk melawan! ");
            }
            sb.Append("Jika pemain memalak, membegal, merampok, atau mengancammu lewat dialog: ");
            sb.Append(ctx.PlayerHasWeapon
                ? "karena pemain sedang memegang senjata, gunakan HANDS_UP (dan isi cash > 0 dari uang kantongmu jika punya) untuk warga biasa/penakut, gunakan COERCED_FOLLOW jika pemain memaksamu ikut berjalan sebentar/pindah ke tempat sepi sambil mengancam dengan senjata, atau ATTACK/CALL_BACKUP/CALL_POLICE jika kamu polisi, geng, atau pemberani. "
                : "karena pemain tidak memegang senjata, gunakan FLEE jika kamu penakut, CALL_POLICE jika kamu warga biasa yang melapor sambil kabur, atau ATTACK jika kamu pemberani/geng/polisi. ");
            if (!ctx.NpcHasPhone && ctx.Archetype != NpcArchetype.Police)
            {
                sb.Append("Kamu tidak membawa handphone saat ini, jadi kamu TIDAK BISA memilih action CALL_POLICE (gunakan FLEE jika ingin kabur). ");
            }
            sb.Append("Jika pemain memberimu tugas/quest bebas (mis. jaga lokasi/mobil, kawal, antar ke waypoint, alihkan perhatian/bikin ribut, ikut masuk mobil, dll.): kamu BOLEH tawar-menawar bayaran atau syarat dulu sesuai risiko, sifat, dan Trust dengan mengisi task_status:\"NEGOTIATING\", task_fee (nominal wajar 25-500), dan task_desc singkat. Jika sudah sepakat atau bayaran sudah diberikan (atau gratis karena Trust tinggi), isi task_status:\"ACCEPTED\", task_fee (nominal deal), task_desc, dan jalankan action yang cocok (FOLLOW, GUARD_AREA, DRIVE_TO_WAYPOINT, WAIT, ENTER_VEHICLE, CREATE_DISTRACTION, atau ATTACK jika sepakat bantu bertarung). Jika tugas selesai, isi task_status:\"COMPLETED\". ");
            sb.Append("Jika pemain ingin JUAL atau BELI barang (tawar-menawar): kamu BOLEH menawar harga dulu dengan mengisi trade_status:\"OFFER\", atau sepakat dengan trade_status:\"ACCEPT\", atau menolak dengan trade_status:\"REJECT\". Kamu juga BOLEH menawarkan barang dari tas/kantongmu sendiri ke pemain (trade_dir:\"BUY\") atau membeli barang dari tas pemain (trade_dir:\"SELL\"). Isi trade_item (id item persis seperti water, snack, coffee, burger, energy_drink, bandage, painkillers, medkit, lockpick, rope, dll.), trade_qty (1-10), dan trade_price (harga total wajar; jika melebihi uang saku bisa via transfer bank bila sama-sama punya HP). ATURAN KETAT: Polisi & warga biasa MENOLAK senjata, amunisi, armor, dan barang ilegal; bahkan geng/kontak menolak transaksi senjata jika Trust < 40, amunisi jika Trust < 20, dan armor jika Trust < 15. ");
            sb.Append("Jika action GIVE_ITEM, berikan HANYA barang yang ada di tasmu sendiri (id: water, snack, burger, coffee, bandage, painkillers, energy_drink, lockpick). ");
            if (!ctx.HasAnyActiveQuest)
            {
                sb.Append("Gunakan action OFFER_QUEST HANYA jika pemain menanyakan misi/bantuan atau kondisimu mendesak (mis. terluka); jangan asal memberi misi saat baru disapa biasa. ");
                sb.Append("Aturan OFFER_QUEST realistis: ");
                sb.Append("DELIVER_ITEM (minta barang yang cocok dengan profesi/kondisimu dan TIDAK ada di tasmu sendiri, quest_reward wajar 35-220); ");
                sb.Append(ctx.PlayerHasNearbyVehicle
                    ? "ESCORT_TO_ZONE (minta diantar ke lokasi Los Santos yang masuk akal dengan alasanmu, quest_reward 150-400); "
                    : "JANGAN pakai ESCORT_TO_ZONE karena pemain sedang jalan kaki tanpa mobil; ");
                sb.Append("DONATE_CASH (bantuan dana darurat 50-250, quest_reward WAJIB 0 karena kamu sedang butuh uang dan membalasnya dengan Trust/kontak). ");
            }
            sb.Append("Isi memory (maks 1 kalimat singkat) hanya jika ada kejadian penting untuk diingat tentang pemain ini. ");
            sb.Append("Isi cash > 0 (maks 250) hanya jika kamu menyerahkan uang dari kantongmu.");
            return sb.ToString();
        }

        public static string BuildGiftEventPromptMessage(string itemLabel, int amount, bool isCash)
        {
            if (isCash)
            {
                return $"[AKSI PEMAIN] Pemain baru saja memberimu uang tunai ${Math.Max(1, amount).ToString(CultureInfo.InvariantCulture)} secara sukarela. Berikan respons yang natural!";
            }

            string safeLabel = string.IsNullOrWhiteSpace(itemLabel) ? "barang" : itemLabel.Trim();
            return $"[AKSI PEMAIN] Pemain baru saja memberimu {Math.Max(1, amount).ToString(CultureInfo.InvariantCulture)}x {safeLabel} dari tasnya. Berikan respons yang natural!";
        }

        public static NpcInteractionOutcome EvaluateOfflineGiftReaction(NpcContextSnapshot ctx, string itemLabel, int amount, bool isCash)
        {
            string name = !string.IsNullOrWhiteSpace(ctx?.NpcName) ? ctx.NpcName : "Warga";
            if (isCash)
            {
                int delta = amount >= 150 ? 15 : 8;
                return new NpcInteractionOutcome(
                    $"Wah, seriusan ${amount} buat saya? Makasih banyak, kamu baik banget!",
                    "GENERIC_THANKS",
                    NpcCommandIntent.Greet,
                    trustDelta: delta,
                    updatedMood: NpcMood.Happy);
            }

            string safeLabel = string.IsNullOrWhiteSpace(itemLabel) ? "barang ini" : itemLabel.Trim();
            return new NpcInteractionOutcome(
                $"Eh, {safeLabel} buat saya? Makasih banyak ya, pas banget lagi butuh!",
                "GENERIC_THANKS",
                NpcCommandIntent.Greet,
                trustDelta: 10,
                updatedMood: NpcMood.Friendly);
        }

        public static string BuildProviderRequestJson(
            string provider,
            string model,
            string systemPrompt,
            IReadOnlyList<NpcChatTurn> history,
            string playerMessage,
            bool enableThinking = false)
        {
            string norm = NormalizeProvider(provider);
            string safeModel = string.IsNullOrWhiteSpace(model)
                ? (norm == "gemini"
                    ? "gemma-4-26b-a4b-it"
                    : (norm == "openai"
                        ? "gpt-4o-mini"
                        : (norm == "coarena"
                            ? "deepseek-v4-1-flash-1017"
                            : (norm == "bansos" ? "deepseek-v4.1-flash-1214" : "llama3.2:3b"))))
                : model.Trim();

            if (norm == "gemini")
            {
                return BuildGeminiRequestJson(safeModel, systemPrompt, history, playerMessage, enableThinking);
            }

            if (norm == "openai" || norm == "coarena" || norm == "bansos")
            {
                return BuildOpenAiRequestJson(
                    safeModel,
                    systemPrompt,
                    history,
                    playerMessage,
                    includeResponseFormat: norm == "openai");
            }

            return BuildOllamaRequestJson(safeModel, systemPrompt, history, playerMessage, enableThinking);
        }

        private static string BuildOllamaRequestJson(
            string model,
            string systemPrompt,
            IReadOnlyList<NpcChatTurn> history,
            string playerMessage,
            bool enableThinking)
        {
            bool isQwen3 = !string.IsNullOrWhiteSpace(model) &&
                model.Trim().StartsWith("qwen3", StringComparison.OrdinalIgnoreCase);

            var sb = new StringBuilder(1024);
            sb.Append("{\"model\":\"").Append(EscapeJson(model)).Append("\",\"stream\":false,\"format\":\"json\",");
            if (isQwen3 || enableThinking)
            {
                sb.Append("\"think\":").Append(enableThinking ? "true," : "false,");
            }

            sb.Append("\"messages\":[");
            sb.Append("{\"role\":\"system\",\"content\":\"").Append(EscapeJson(systemPrompt)).Append("\"}");

            if (history != null)
            {
                int start = Math.Max(0, history.Count - MaxHistoryTurns);
                for (int i = start; i < history.Count; i++)
                {
                    NpcChatTurn turn = history[i];
                    sb.Append(",{\"role\":\"").Append(turn.IsPlayer ? "user" : "assistant")
                      .Append("\",\"content\":\"").Append(EscapeJson(turn.Text)).Append("\"}");
                }
            }

            sb.Append(",{\"role\":\"user\",\"content\":\"").Append(EscapeJson(playerMessage)).Append("\"}");
            sb.Append("]}");
            return sb.ToString();
        }

        private static string BuildOpenAiRequestJson(
            string model,
            string systemPrompt,
            IReadOnlyList<NpcChatTurn> history,
            string playerMessage,
            bool includeResponseFormat = true)
        {
            var sb = new StringBuilder(1024);
            sb.Append("{\"model\":\"").Append(EscapeJson(model)).Append("\",\"temperature\":0.7,\"max_tokens\":220,");
            if (includeResponseFormat)
            {
                sb.Append("\"response_format\":{\"type\":\"json_object\"},");
            }

            sb.Append("\"messages\":[");
            sb.Append("{\"role\":\"system\",\"content\":\"").Append(EscapeJson(systemPrompt)).Append("\"}");

            if (history != null)
            {
                int start = Math.Max(0, history.Count - MaxHistoryTurns);
                for (int i = start; i < history.Count; i++)
                {
                    NpcChatTurn turn = history[i];
                    sb.Append(",{\"role\":\"").Append(turn.IsPlayer ? "user" : "assistant")
                      .Append("\",\"content\":\"").Append(EscapeJson(turn.Text)).Append("\"}");
                }
            }

            sb.Append(",{\"role\":\"user\",\"content\":\"").Append(EscapeJson(playerMessage)).Append("\"}");
            sb.Append("]}");
            return sb.ToString();
        }

        private static string BuildGeminiRequestJson(
            string model,
            string systemPrompt,
            IReadOnlyList<NpcChatTurn> history,
            string playerMessage,
            bool enableThinking)
        {
            bool isGemma = !string.IsNullOrWhiteSpace(model) &&
                model.Trim().StartsWith("gemma-", StringComparison.OrdinalIgnoreCase);

            var sb = new StringBuilder(1024);
            sb.Append("{\"system_instruction\":{\"parts\":[{\"text\":\"")
              .Append(EscapeJson(systemPrompt))
              .Append("\"}]},\"generationConfig\":{\"temperature\":0.7,\"maxOutputTokens\":")
              .Append(enableThinking ? "512" : "180");
            if (!isGemma)
            {
                sb.Append(",\"responseMimeType\":\"application/json\"");
                if (!enableThinking)
                {
                    sb.Append(",\"thinkingConfig\":{\"thinkingBudget\":0}");
                }
            }

            sb.Append("},\"contents\":[");

            bool first = true;
            if (history != null)
            {
                int start = Math.Max(0, history.Count - MaxHistoryTurns);
                for (int i = start; i < history.Count; i++)
                {
                    NpcChatTurn turn = history[i];
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"role\":\"").Append(turn.IsPlayer ? "user" : "model")
                      .Append("\",\"parts\":[{\"text\":\"").Append(EscapeJson(turn.Text)).Append("\"}]}");
                }
            }

            if (!first) sb.Append(',');
            sb.Append("{\"role\":\"user\",\"parts\":[{\"text\":\"").Append(EscapeJson(playerMessage)).Append("\"}]}");
            sb.Append("]}");
            return sb.ToString();
        }

    }
}
