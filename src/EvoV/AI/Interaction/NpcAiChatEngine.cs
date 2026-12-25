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
    public static class NpcAiChatEngine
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

        public static string ResolveRequestUrl(string provider, string configuredEndpoint, string model, string apiKey)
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

        internal static string EscapeJson(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(value.Length + 16);
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                switch (ch)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 32)
                        {
                            sb.Append(' ');
                        }
                        else
                        {
                            sb.Append(ch);
                        }
                        break;
                }
            }

            return sb.ToString();
        }

        internal static string ExtractGeminiResponseText(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return string.Empty;
            }

            if (TryFindJsonPropertyValueStart(json, "parts", 0, out int arrStart, out _) &&
                arrStart < json.Length && json[arrStart] == '[')
            {
                var sb = new StringBuilder(256);
                int i = arrStart + 1;
                while (i < json.Length)
                {
                    while (i < json.Length && (char.IsWhiteSpace(json[i]) || json[i] == ','))
                    {
                        i++;
                    }

                    if (i >= json.Length || json[i] == ']')
                    {
                        break;
                    }

                    if (json[i] == '{')
                    {
                        int objEnd = FindMatchingJsonBrace(json, i, '{', '}');
                        if (objEnd < 0)
                        {
                            break;
                        }

                        string partJson = json.Substring(i, objEnd - i + 1);
                        if (!ExtractJsonBoolProperty(partJson, "thought"))
                        {
                            string partText = ExtractJsonStringProperty(partJson, "text");
                            if (!string.IsNullOrEmpty(partText))
                            {
                                sb.Append(partText);
                            }
                        }

                        i = objEnd + 1;
                    }
                    else if (json[i] == '"')
                    {
                        int endQuote = FindJsonStringEnd(json, i);
                        i = endQuote >= 0 ? endQuote + 1 : json.Length;
                    }
                    else
                    {
                        i++;
                    }
                }

                if (sb.Length > 0)
                {
                    return sb.ToString();
                }
            }

            return ExtractJsonStringProperty(json, "text");
        }

        internal static string ExtractJsonStringProperty(string json, string propertyName)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(propertyName))
            {
                return string.Empty;
            }

            int searchFrom = 0;
            while (TryFindJsonPropertyValueStart(json, propertyName, searchFrom, out int valStart, out int nextSearch))
            {
                if (valStart < json.Length && json[valStart] == '"')
                {
                    return ReadJsonStringLiteral(json, valStart + 1);
                }

                searchFrom = nextSearch > searchFrom ? nextSearch : searchFrom + 1;
            }

            return string.Empty;
        }

        internal static bool ExtractJsonBoolProperty(string json, string propertyName)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(propertyName))
            {
                return false;
            }

            int searchFrom = 0;
            while (TryFindJsonPropertyValueStart(json, propertyName, searchFrom, out int valStart, out int nextSearch))
            {
                if (valStart + 4 <= json.Length &&
                    string.Compare(json, valStart, "true", 0, 4, StringComparison.OrdinalIgnoreCase) == 0 &&
                    (valStart + 4 == json.Length || !char.IsLetterOrDigit(json[valStart + 4])))
                {
                    return true;
                }

                if (valStart + 5 <= json.Length &&
                    string.Compare(json, valStart, "false", 0, 5, StringComparison.OrdinalIgnoreCase) == 0 &&
                    (valStart + 5 == json.Length || !char.IsLetterOrDigit(json[valStart + 5])))
                {
                    return false;
                }

                searchFrom = nextSearch > searchFrom ? nextSearch : searchFrom + 1;
            }

            return false;
        }

        internal static int ExtractJsonIntProperty(string json, string propertyName)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(propertyName))
            {
                return 0;
            }

            int searchFrom = 0;
            while (TryFindJsonPropertyValueStart(json, propertyName, searchFrom, out int valStart, out int nextSearch))
            {
                int pos = valStart;
                while (pos < json.Length && (char.IsWhiteSpace(json[pos]) || json[pos] == '"'))
                {
                    pos++;
                }

                int start = pos;
                if (pos < json.Length && (json[pos] == '-' || json[pos] == '+'))
                {
                    pos++;
                }

                while (pos < json.Length && char.IsDigit(json[pos]))
                {
                    pos++;
                }

                if (pos > start &&
                    int.TryParse(json.Substring(start, pos - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                {
                    return parsed;
                }

                searchFrom = nextSearch > searchFrom ? nextSearch : searchFrom + 1;
            }

            return 0;
        }

        private static bool TryFindJsonPropertyValueStart(
            string json,
            string propertyName,
            int startIndex,
            out int valueStart,
            out int nextSearchIndex)
        {
            valueStart = -1;
            nextSearchIndex = json.Length;

            int i = Math.Max(0, startIndex);
            while (i < json.Length)
            {
                if (json[i] != '"')
                {
                    i++;
                    continue;
                }

                int endQuote = FindJsonStringEnd(json, i);
                if (endQuote < 0)
                {
                    return false;
                }

                int after = endQuote + 1;
                while (after < json.Length && char.IsWhiteSpace(json[after]))
                {
                    after++;
                }

                if (after < json.Length && json[after] == ':')
                {
                    int keyLen = endQuote - i - 1;
                    int valPos = after + 1;
                    while (valPos < json.Length && char.IsWhiteSpace(json[valPos]))
                    {
                        valPos++;
                    }

                    if (keyLen == propertyName.Length &&
                        string.Compare(json, i + 1, propertyName, 0, keyLen, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        valueStart = valPos;
                        nextSearchIndex = valPos < json.Length ? valPos + 1 : json.Length;
                        return true;
                    }

                    i = valPos;
                    continue;
                }

                i = endQuote + 1;
            }

            return false;
        }

        private static int FindJsonStringEnd(string json, int openQuoteIndex)
        {
            int i = openQuoteIndex + 1;
            while (i < json.Length)
            {
                char ch = json[i];
                if (ch == '\\')
                {
                    i += 2;
                    continue;
                }

                if (ch == '"')
                {
                    return i;
                }

                i++;
            }

            return -1;
        }

        private static int FindMatchingJsonBrace(string json, int openIndex, char openChar, char closeChar)
        {
            int depth = 0;
            int i = openIndex;
            while (i < json.Length)
            {
                char ch = json[i];
                if (ch == '"')
                {
                    int endQuote = FindJsonStringEnd(json, i);
                    if (endQuote < 0)
                    {
                        return -1;
                    }

                    i = endQuote + 1;
                    continue;
                }

                if (ch == openChar)
                {
                    depth++;
                }
                else if (ch == closeChar)
                {
                    depth--;
                    if (depth == 0)
                    {
                        return i;
                    }
                }

                i++;
            }

            return -1;
        }

        private static string ReadJsonStringLiteral(string json, int startIndex)
        {
            var sb = new StringBuilder(128);
            int i = startIndex;
            while (i < json.Length)
            {
                char ch = json[i];
                if (ch == '"')
                {
                    return sb.ToString();
                }

                if (ch == '\\' && i + 1 < json.Length)
                {
                    char esc = json[++i];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (i + 4 < json.Length &&
                                int.TryParse(json.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                            break;
                        default:
                            sb.Append(esc);
                            break;
                    }
                }
                else
                {
                    sb.Append(ch);
                }

                i++;
            }

            return sb.ToString();
        }
    }
}
