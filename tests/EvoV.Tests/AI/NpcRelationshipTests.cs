using System.Collections.Generic;
using System.Linq;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class NpcRelationshipTests
    {
        [Fact]
        public void Flirt_RequiresMinimumTrustAndPromotesToCrush()
        {
            var stranger = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Friendly,
                Mood = NpcMood.Neutral,
                TrustScore = 5,
                AffectionScore = 0
            };

            Assert.False(NpcRelationshipEvaluator.CanFlirt(stranger));

            var friendly = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Friendly,
                Mood = NpcMood.Friendly,
                TrustScore = 15,
                AffectionScore = 20,
                RelationshipStage = NpcRelationshipStage.None
            };

            Assert.True(NpcRelationshipEvaluator.CanFlirt(friendly));
            NpcInteractionOutcome outcome = NpcRelationshipEvaluator.EvaluateFlirt(friendly, roll0To99: 10);
            Assert.True(outcome.AffectionDelta >= 9);
            Assert.Equal(NpcRelationshipStage.Crush, outcome.RelationshipStageOverride);
        }

        [Fact]
        public void AskToDate_EnforcesThresholdsAndTransitionsToPartner()
        {
            var lowAffection = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Mood = NpcMood.Friendly,
                TrustScore = 30,
                AffectionScore = 15,
                RelationshipStage = NpcRelationshipStage.None
            };
            Assert.False(NpcRelationshipEvaluator.CanAskToDate(lowAffection));
            NpcInteractionOutcome declined = NpcRelationshipEvaluator.EvaluateAskToDate(lowAffection, roll0To99: 20);
            Assert.Null(declined.RelationshipStageOverride);

            var ready = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Mood = NpcMood.Friendly,
                TrustScore = 30,
                AffectionScore = 35,
                RelationshipStage = NpcRelationshipStage.Crush
            };
            Assert.True(NpcRelationshipEvaluator.CanAskToDate(ready));
            NpcInteractionOutcome accepted = NpcRelationshipEvaluator.EvaluateAskToDate(ready, roll0To99: 20);
            Assert.Equal(NpcRelationshipStage.Partner, accepted.RelationshipStageOverride);
            Assert.True(accepted.AffectionDelta > 0);
            Assert.True(accepted.TrustDelta > 0);
        }

        [Fact]
        public void SpendIntimateTime_RequiresPartnerHighAffectionSafehouseAndCooldown()
        {
            long t0 = 1_000_000L;
            var partner = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Mood = NpcMood.Happy,
                TrustScore = 50,
                AffectionScore = 65,
                RelationshipStage = NpcRelationshipStage.Partner
            };

            // Blocked outside safehouse
            Assert.False(NpcRelationshipEvaluator.CanSpendIntimateTime(partner, isInsidePlayerSafehouse: false, nowMs: t0, lastIntimacyMs: 0, out string outsideReason));
            Assert.Contains("safehouse", outsideReason);

            // Allowed inside safehouse with no cooldown
            Assert.True(NpcRelationshipEvaluator.CanSpendIntimateTime(partner, isInsidePlayerSafehouse: true, nowMs: t0, lastIntimacyMs: 0, out _));

            // Blocked during cooldown
            Assert.False(NpcRelationshipEvaluator.CanSpendIntimateTime(
                partner,
                isInsidePlayerSafehouse: true,
                nowMs: t0 + NpcRelationshipEvaluator.IntimacyCooldownMs - 1000L,
                lastIntimacyMs: t0,
                out string cdReason));
            Assert.Contains("detik", cdReason);

            // Allowed again after cooldown
            Assert.True(NpcRelationshipEvaluator.CanSpendIntimateTime(
                partner,
                isInsidePlayerSafehouse: true,
                nowMs: t0 + NpcRelationshipEvaluator.IntimacyCooldownMs,
                lastIntimacyMs: t0,
                out _));

            // Blocked when affection is too low
            partner.AffectionScore = 40;
            Assert.False(NpcRelationshipEvaluator.CanSpendIntimateTime(partner, isInsidePlayerSafehouse: true, nowMs: t0, lastIntimacyMs: 0, out string affReason));
            Assert.Contains("Affection", affReason);
        }

        [Fact]
        public void BreakUp_TransitionsPartnerToExWithPenalty()
        {
            var partner = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Mood = NpcMood.Happy,
                TrustScore = 60,
                AffectionScore = 70,
                RelationshipStage = NpcRelationshipStage.Partner
            };

            NpcInteractionOutcome outcome = NpcRelationshipEvaluator.EvaluateBreakUp(partner);
            Assert.Equal(NpcRelationshipStage.Ex, outcome.RelationshipStageOverride);
            Assert.True(outcome.AffectionDelta < 0);
            Assert.True(outcome.TrustDelta < 0);
        }

        [Fact]
        public void GetAvailableCommands_ShowsContextualRelationshipOptions()
        {
            var partnerInside = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Mood = NpcMood.Happy,
                TrustScore = 50,
                AffectionScore = 70,
                RelationshipStage = NpcRelationshipStage.Partner,
                IsInsidePlayerSafehouse = true,
                IsCompanion = true
            };

            IReadOnlyList<NpcCommandOption> cmds = NpcInteractionEngine.GetAvailableCommands(partnerInside);
            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.SpendIntimateTime);
            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.Flirt);
            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.BreakUp);

            partnerInside.IsInsidePlayerSafehouse = false;
            IReadOnlyList<NpcCommandOption> outsideCmds = NpcInteractionEngine.GetAvailableCommands(partnerInside);
            Assert.DoesNotContain(outsideCmds, c => c.Intent == NpcCommandIntent.SpendIntimateTime);
        }

        [Fact]
        public void AiChatEngine_InjectsRelationshipContextAndParsesRelationshipFields()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Mood = NpcMood.Friendly,
                TrustScore = 40,
                AffectionScore = 60,
                RelationshipStage = NpcRelationshipStage.Partner
            };

            string prompt = NpcAiChatEngine.BuildSystemPrompt(ctx);
            Assert.Contains("Pacar resmi pemain", prompt);
            Assert.Contains("Affection 60/100", prompt);

            string json = "{\"reply\":\"Aku juga sayang kamu.\",\"action\":\"NONE\",\"cash\":0,\"trust_delta\":3,\"affection_delta\":8,\"rel_status\":\"PARTNER\",\"mood\":\"happy\",\"item\":\"\",\"memory\":\"\"}";
            NpcInteractionOutcome parsed = NpcAiChatEngine.ParseAiReply(json, ctx);
            Assert.Equal(8, parsed.AffectionDelta);
            Assert.Equal(NpcRelationshipStage.Partner, parsed.RelationshipStageOverride);
        }
    }
}
