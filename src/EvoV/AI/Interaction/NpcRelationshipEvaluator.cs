using System;
using System.Globalization;

namespace EvoV.AI
{
    public enum NpcRelationshipStage
    {
        None = 0,
        Crush = 1,
        Partner = 2,
        Ex = 3
    }

    /// <summary>
    /// Pure-C# relationship progression evaluator (flirting, dating, breakup, and
    /// tasteful fade-to-black intimate moments inside owned/rented safehouses).
    /// Deterministic and unit-testable with zero GTA runtime dependencies.
    /// </summary>
    public static class NpcRelationshipEvaluator
    {
        public const int MinAffection = 0;
        public const int MaxAffection = 100;

        public const int FlirtMinTrust = 10;
        public const int CrushMinTrust = 15;
        public const int CrushMinAffection = 25;
        public const int AskToDateMinTrust = 25;
        public const int AskToDateMinAffection = 30;
        public const int IntimacyMinAffection = 55;

        public const long IntimacyCooldownMs = 300_000L; // 5 minutes real-time
        public const int IntimacyTimeAdvanceHours = 2;
        public const float IntimacyEnergyRestore = 35f;
        public const int IntimacyHealthRestore = 30;
        public const int IntimacyAffectionGain = 10;
        public const int IntimacyTrustGain = 5;

        public static int ClampAffection(int score)
        {
            if (score < MinAffection) return MinAffection;
            if (score > MaxAffection) return MaxAffection;
            return score;
        }

        public static string FormatStageLabel(NpcRelationshipStage stage)
        {
            switch (stage)
            {
                case NpcRelationshipStage.Crush: return "PDKT";
                case NpcRelationshipStage.Partner: return "Pacar";
                case NpcRelationshipStage.Ex: return "Mantan";
                default: return string.Empty;
            }
        }

        public static NpcRelationshipStage? ParseAiRelationshipStatus(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            switch (raw.Trim().ToUpperInvariant())
            {
                case "CRUSH":
                case "PDKT":
                    return NpcRelationshipStage.Crush;
                case "PARTNER":
                case "PACAR":
                case "DATING":
                    return NpcRelationshipStage.Partner;
                case "EX":
                case "MANTAN":
                case "BREAKUP":
                case "PUTUS":
                    return NpcRelationshipStage.Ex;
                default:
                    return null;
            }
        }

        public static bool CanFlirt(NpcContextSnapshot ctx)
        {
            if (ctx == null || ctx.IsDead || ctx.IsRestrained || ctx.IsBeingCarried || ctx.IsSurrendered)
            {
                return false;
            }

            if (ctx.Archetype == NpcArchetype.Police)
            {
                return false;
            }

            if (ctx.Mood == NpcMood.Hostile || ctx.Mood == NpcMood.Scared)
            {
                return false;
            }

            if (ctx.RelationshipStage == NpcRelationshipStage.Partner)
            {
                return true;
            }

            return ctx.TrustScore >= FlirtMinTrust;
        }

        public static bool CanAskToDate(NpcContextSnapshot ctx)
        {
            if (!CanFlirt(ctx) || ctx.RelationshipStage == NpcRelationshipStage.Partner)
            {
                return false;
            }

            return ctx.TrustScore >= AskToDateMinTrust && ctx.AffectionScore >= AskToDateMinAffection;
        }

        public static bool CanBreakUp(NpcContextSnapshot ctx)
        {
            return ctx != null &&
                   ctx.RelationshipStage == NpcRelationshipStage.Partner &&
                   !ctx.IsDead &&
                   !ctx.IsRestrained &&
                   !ctx.IsBeingCarried;
        }

        public static bool CanSpendIntimateTime(
            NpcContextSnapshot ctx,
            bool isInsidePlayerSafehouse,
            long nowMs,
            long lastIntimacyMs,
            out string blockReason)
        {
            blockReason = string.Empty;
            if (ctx == null || ctx.IsDead || ctx.IsRestrained || ctx.IsBeingCarried || ctx.IsSurrendered)
            {
                blockReason = "Tidak bisa dilakukan sekarang.";
                return false;
            }

            if (ctx.RelationshipStage != NpcRelationshipStage.Partner)
            {
                blockReason = "Kalian harus berpacaran dulu.";
                return false;
            }

            if (ctx.AffectionScore < IntimacyMinAffection)
            {
                blockReason = $"Affection minimal {IntimacyMinAffection} (sekarang {ctx.AffectionScore}).";
                return false;
            }

            if (!isInsidePlayerSafehouse)
            {
                blockReason = "Ajak pasangan masuk ke apartemen atau safehouse milikmu dulu.";
                return false;
            }

            if (lastIntimacyMs > 0 && nowMs >= lastIntimacyMs && (nowMs - lastIntimacyMs) < IntimacyCooldownMs)
            {
                long remainSec = Math.Max(1L, (IntimacyCooldownMs - (nowMs - lastIntimacyMs) + 999L) / 1000L);
                blockReason = $"Istirahat dulu sebentar ({remainSec} detik lagi).";
                return false;
            }

            return true;
        }

        public static NpcRelationshipStage ResolveStageAfterAffectionChange(
            NpcRelationshipStage currentStage,
            int newTrust,
            int newAffection)
        {
            if (currentStage == NpcRelationshipStage.Partner)
            {
                return NpcRelationshipStage.Partner;
            }

            if (newAffection >= CrushMinAffection && newTrust >= CrushMinTrust)
            {
                return NpcRelationshipStage.Crush;
            }

            return currentStage;
        }

        public static int EvaluateGiftAffectionBonus(NpcContextSnapshot ctx, bool isCash, int amount)
        {
            if (ctx == null || ctx.Archetype == NpcArchetype.Police || ctx.Mood == NpcMood.Hostile || ctx.Mood == NpcMood.Scared)
            {
                return 0;
            }

            if (ctx.RelationshipStage == NpcRelationshipStage.Partner)
            {
                return isCash ? (amount >= 150 ? 10 : 6) : 8;
            }

            if (ctx.RelationshipStage == NpcRelationshipStage.Crush || ctx.TrustScore >= FlirtMinTrust)
            {
                return isCash ? (amount >= 150 ? 8 : 5) : 6;
            }

            return 0;
        }

        public static NpcInteractionOutcome EvaluateFlirt(NpcContextSnapshot ctx, int roll0To99)
        {
            if (!CanFlirt(ctx))
            {
                return new NpcInteractionOutcome(
                    "Eh, maaf ya, saya lagi nggak nyaman diajak ngobrol ke arah situ.",
                    "GENERIC_NO",
                    NpcCommandIntent.None,
                    trustDelta: -2,
                    updatedMood: NpcMood.Annoyed,
                    affectionDelta: -3);
            }

            int roll = Math.Abs(roll0To99) % 100;
            if (ctx.RelationshipStage == NpcRelationshipStage.Partner)
            {
                string[] partnerLines =
                {
                    "Hehe, kamu selalu tahu cara bikin hari aku makin tenang.",
                    "Jangan gombal terus dong, nanti aku makin betah di dekat kamu.",
                    "Senang banget bisa habisin waktu bareng kamu hari ini."
                };
                string reply = partnerLines[roll % partnerLines.Length];
                return new NpcInteractionOutcome(
                    reply,
                    "GENERIC_THANKS",
                    NpcCommandIntent.Flirt,
                    trustDelta: 2,
                    updatedMood: NpcMood.Happy,
                    affectionDelta: 8);
            }

            bool hostileOrAnnoyed = ctx.Mood == NpcMood.Annoyed || (ctx.Personality == NpcPersonalityTrait.Hostile && ctx.TrustScore < 20);
            if (hostileOrAnnoyed && roll < 55)
            {
                return new NpcInteractionOutcome(
                    "Santai aja kali, jangan buru-buru gombal gitu.",
                    "GENERIC_WHATEVER",
                    NpcCommandIntent.Flirt,
                    trustDelta: -1,
                    updatedMood: NpcMood.Annoyed,
                    affectionDelta: -2);
            }

            int affectionGain = ctx.Personality == NpcPersonalityTrait.Friendly ? 12 : 9;
            int nextAffection = ClampAffection(ctx.AffectionScore + affectionGain);
            int nextTrust = NpcInteractionEngine.ClampTrust(ctx.TrustScore + 3);
            NpcRelationshipStage nextStage = ResolveStageAfterAffectionChange(ctx.RelationshipStage, nextTrust, nextAffection);
            NpcRelationshipStage? stageOverride = nextStage != ctx.RelationshipStage ? nextStage : (NpcRelationshipStage?)null;

            string[] flirtLines =
            {
                "Haha, bisa aja kamu. Jujur aku juga nyaman ngobrol sama kamu.",
                "Eh, kamu bikin aku senyum-senyum sendiri nih. Kita sering-sering ketemu ya.",
                "Boleh juga rayuan kamu... kalau terus begini aku bisa beneran jatuh hati."
            };

            return new NpcInteractionOutcome(
                flirtLines[roll % flirtLines.Length],
                "GENERIC_THANKS",
                NpcCommandIntent.Flirt,
                trustDelta: 3,
                updatedMood: NpcMood.Friendly,
                affectionDelta: affectionGain,
                relationshipStageOverride: stageOverride);
        }

        public static NpcInteractionOutcome EvaluateAskToDate(NpcContextSnapshot ctx, int roll0To99)
        {
            if (ctx == null || ctx.RelationshipStage == NpcRelationshipStage.Partner)
            {
                return new NpcInteractionOutcome(
                    "Kita kan sudah pacaran, masa kamu lupa?",
                    "GENERIC_YES",
                    NpcCommandIntent.None,
                    updatedMood: NpcMood.Happy);
            }

            if (!CanAskToDate(ctx) || ctx.Mood == NpcMood.Annoyed)
            {
                return new NpcInteractionOutcome(
                    "Aku hargai perasaan kamu, tapi kayaknya kita kenalan lebih dekat dulu ya.",
                    "GENERIC_NO",
                    NpcCommandIntent.AskToDate,
                    trustDelta: 0,
                    updatedMood: NpcMood.Neutral,
                    affectionDelta: 2);
            }

            int roll = Math.Abs(roll0To99) % 100;
            string[] acceptLines =
            {
                "Serius kamu nanya itu? Iya, aku mau jadi pacar kamu!",
                "Akhirnya kamu ngomong juga... iya, ayo kita resmi pacaran.",
                "Aku juga sudah lama ngerasa klik sama kamu. Iya, aku mau!"
            };

            return new NpcInteractionOutcome(
                acceptLines[roll % acceptLines.Length],
                "GENERIC_YES",
                NpcCommandIntent.AskToDate,
                trustDelta: 8,
                updatedMood: NpcMood.Happy,
                memoryNote: "Resmi berpacaran dengan pemain.",
                affectionDelta: 12,
                relationshipStageOverride: NpcRelationshipStage.Partner);
        }

        public static NpcInteractionOutcome EvaluateBreakUp(NpcContextSnapshot ctx)
        {
            if (!CanBreakUp(ctx))
            {
                return new NpcInteractionOutcome(
                    "Kita memang tidak sedang pacaran.",
                    "GENERIC_WHATEVER",
                    NpcCommandIntent.None);
            }

            return new NpcInteractionOutcome(
                "Kalau itu keputusan kamu, oke... kita selesai sampai di sini.",
                "GENERIC_BYE",
                NpcCommandIntent.BreakUp,
                trustDelta: -15,
                updatedMood: NpcMood.Annoyed,
                memoryNote: "Baru saja putus dengan pemain.",
                affectionDelta: -30,
                relationshipStageOverride: NpcRelationshipStage.Ex);
        }

        public static string FormatRelationshipPromptContext(NpcContextSnapshot ctx)
        {
            if (ctx == null)
            {
                return string.Empty;
            }

            if (ctx.RelationshipStage == NpcRelationshipStage.None && ctx.AffectionScore <= 0)
            {
                return string.Empty;
            }

            string stageText;
            switch (ctx.RelationshipStage)
            {
                case NpcRelationshipStage.Partner:
                    stageText = "Pacar resmi pemain (sikap hangat, romantis, dan suportif, tetap sopan/non-eksplisit)";
                    break;
                case NpcRelationshipStage.Crush:
                    stageText = "Sedang PDKT / dekat secara romantis dengan pemain";
                    break;
                case NpcRelationshipStage.Ex:
                    stageText = "Mantan pacar pemain (sedikit canggung atau menjaga jarak)";
                    break;
                default:
                    stageText = "Kenalan yang mulai tertarik";
                    break;
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "Status hubungan romantis dengan pemain: {0} (Affection {1}/100). ",
                stageText,
                ClampAffection(ctx.AffectionScore));
        }
    }
}
