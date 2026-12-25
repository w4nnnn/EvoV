using System.Linq;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class NpcExpandedActionsTests
    {
        [Fact]
        public void RequestHeal_OnlyShownForMedicalWhenInjured_AndChecksCash()
        {
            var medic = new NpcContextSnapshot
            {
                SocialGroup = NpcPedSocialGroup.EmergencyMedical,
                PlayerIsInjured = true,
                PlayerCash = NpcInteractionEngine.HealServiceCost
            };

            var cmds = NpcInteractionEngine.GetAvailableCommands(medic);
            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.RequestHeal);

            NpcInteractionOutcome ok = NpcInteractionEngine.EvaluateCommand(medic, NpcCommandIntent.RequestHeal, 10);
            Assert.Equal(NpcCommandIntent.RequestHeal, ok.ResolvedAction);
            Assert.True(ok.TrustDelta > 0);

            medic.PlayerCash = 20;
            NpcInteractionOutcome broke = NpcInteractionEngine.EvaluateCommand(medic, NpcCommandIntent.RequestHeal, 10);
            Assert.Equal(NpcCommandIntent.None, broke.ResolvedAction);

            medic.PlayerIsInjured = false;
            Assert.DoesNotContain(NpcInteractionEngine.GetAvailableCommands(medic), c => c.Intent == NpcCommandIntent.RequestHeal);
        }

        [Fact]
        public void HireGuard_ShownForSecurityAndGang_BlockedForPoliceAndLowCash()
        {
            var security = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Security,
                SocialGroup = NpcPedSocialGroup.MilitarySecurity,
                PlayerCash = NpcInteractionEngine.HireGuardCost
            };

            Assert.Contains(NpcInteractionEngine.GetAvailableCommands(security), c => c.Intent == NpcCommandIntent.HireGuard);
            NpcInteractionOutcome hired = NpcInteractionEngine.EvaluateCommand(security, NpcCommandIntent.HireGuard, 25);
            Assert.Equal(NpcCommandIntent.HireGuard, hired.ResolvedAction);
            Assert.True(hired.TrustDelta > 0);

            var police = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Police,
                SocialGroup = NpcPedSocialGroup.LawEnforcement,
                PlayerCash = 500
            };
            Assert.DoesNotContain(NpcInteractionEngine.GetAvailableCommands(police), c => c.Intent == NpcCommandIntent.HireGuard);
            Assert.Equal(NpcCommandIntent.None, NpcInteractionEngine.EvaluateCommand(police, NpcCommandIntent.HireGuard, 25).ResolvedAction);
        }

        [Fact]
        public void AskRumor_ShownForStreetNightlifeHomeless_ReturnsZoneRumor()
        {
            var street = new NpcContextSnapshot
            {
                SocialGroup = NpcPedSocialGroup.HomelessAddict,
                ZoneDisplayName = "Vinewood"
            };

            Assert.Contains(NpcInteractionEngine.GetAvailableCommands(street), c => c.Intent == NpcCommandIntent.AskRumor);
            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(street, NpcCommandIntent.AskRumor, 0);
            Assert.Equal(NpcCommandIntent.AskRumor, outcome.ResolvedAction);
            Assert.Contains("Vinewood", outcome.ReplyText);
            Assert.True(outcome.TrustDelta > 0);
        }

        [Fact]
        public void Bribe_WorksAtLowWanted_RefusedByPoliceAtHighWanted()
        {
            var cop = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Police,
                SocialGroup = NpcPedSocialGroup.LawEnforcement,
                PlayerWantedLevel = 2,
                PlayerCash = NpcInteractionEngine.BribeCost
            };

            Assert.Contains(NpcInteractionEngine.GetAvailableCommands(cop), c => c.Intent == NpcCommandIntent.Bribe);
            NpcInteractionOutcome ok = NpcInteractionEngine.EvaluateCommand(cop, NpcCommandIntent.Bribe, 5);
            Assert.Equal(NpcCommandIntent.Bribe, ok.ResolvedAction);

            cop.PlayerWantedLevel = 3;
            NpcInteractionOutcome refused = NpcInteractionEngine.EvaluateCommand(cop, NpcCommandIntent.Bribe, 5);
            Assert.Equal(NpcCommandIntent.None, refused.ResolvedAction);
            Assert.Equal(NpcMood.Hostile, refused.UpdatedMood);
        }

        [Fact]
        public void Compliment_BoostsTrustAndMood_BlockedWhenHoldingWeapon()
        {
            var npc = new NpcContextSnapshot
            {
                Personality = NpcPersonalityTrait.Friendly,
                RelationshipStage = NpcRelationshipStage.Crush,
                PlayerHasWeapon = false
            };

            Assert.Contains(NpcInteractionEngine.GetAvailableCommands(npc), c => c.Intent == NpcCommandIntent.Compliment);
            NpcInteractionOutcome ok = NpcInteractionEngine.EvaluateCommand(npc, NpcCommandIntent.Compliment, 15);
            Assert.Equal(NpcCommandIntent.Compliment, ok.ResolvedAction);
            Assert.True(ok.TrustDelta > 0);
            Assert.True(ok.AffectionDelta > 0);

            npc.PlayerHasWeapon = true;
            Assert.Equal(NpcCommandIntent.None, NpcInteractionEngine.EvaluateCommand(npc, NpcCommandIntent.Compliment, 15).ResolvedAction);
        }

        [Fact]
        public void Hug_And_Hangout_FollowRelationshipAndLocationRules()
        {
            var stranger = new NpcContextSnapshot
            {
                TrustScore = 10,
                RelationshipStage = NpcRelationshipStage.None,
                ZoneCode = "DOWNT"
            };
            Assert.DoesNotContain(NpcInteractionEngine.GetAvailableCommands(stranger), c => c.Intent == NpcCommandIntent.Hug);
            Assert.DoesNotContain(NpcInteractionEngine.GetAvailableCommands(stranger), c => c.Intent == NpcCommandIntent.Hangout);

            var partner = new NpcContextSnapshot
            {
                IsCompanion = true,
                RelationshipStage = NpcRelationshipStage.Partner,
                ZoneCode = "DELPE"
            };
            var cmds = NpcInteractionEngine.GetAvailableCommands(partner);
            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.Hug);
            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.Hangout);

            NpcInteractionOutcome hug = NpcInteractionEngine.EvaluateCommand(partner, NpcCommandIntent.Hug, 10);
            Assert.Equal(NpcCommandIntent.Hug, hug.ResolvedAction);
            Assert.True(hug.AffectionDelta >= 6);

            NpcInteractionOutcome hangout = NpcInteractionEngine.EvaluateCommand(partner, NpcCommandIntent.Hangout, 10);
            Assert.Equal(NpcCommandIntent.Hangout, hangout.ResolvedAction);
            Assert.True(hangout.AffectionDelta >= 5);
        }

        [Fact]
        public void CompanionActions_SafehouseStay_StanceToggle_And_LeaveVehicle()
        {
            var comp = new NpcContextSnapshot
            {
                IsCompanion = true,
                IsInsidePlayerSafehouse = true,
                IsCompanionInVehicle = true,
                IsCompanionAggressive = false
            };

            var cmds = NpcInteractionEngine.GetAvailableCommands(comp);
            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.StayAtSafehouse);
            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.LeaveVehicle);
            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.ToggleCombatStance && c.Label.Contains("Agresif"));

            Assert.Equal(NpcCommandIntent.StayAtSafehouse, NpcInteractionEngine.EvaluateCommand(comp, NpcCommandIntent.StayAtSafehouse, 0).ResolvedAction);
            Assert.Equal(NpcCommandIntent.LeaveVehicle, NpcInteractionEngine.EvaluateCommand(comp, NpcCommandIntent.LeaveVehicle, 0).ResolvedAction);

            NpcInteractionOutcome toggle = NpcInteractionEngine.EvaluateCommand(comp, NpcCommandIntent.ToggleCombatStance, 0);
            Assert.Equal(NpcCommandIntent.ToggleCombatStance, toggle.ResolvedAction);
            Assert.Contains("agresif", toggle.ReplyText.ToLowerInvariant());

            comp.IsStayingAtSafehouse = true;
            var homeCmds = NpcInteractionEngine.GetAvailableCommands(comp);
            Assert.DoesNotContain(homeCmds, c => c.Intent == NpcCommandIntent.StayAtSafehouse);
            Assert.Contains(homeCmds, c => c.Intent == NpcCommandIntent.Follow);
        }

        [Fact]
        public void ForceKneel_OnlyShownForSurrenderedOrCoercedFollower()
        {
            var normal = new NpcContextSnapshot();
            Assert.DoesNotContain(NpcInteractionEngine.GetAvailableCommands(normal), c => c.Intent == NpcCommandIntent.ForceKneel);

            var surrendered = new NpcContextSnapshot { IsSurrendered = true };
            Assert.Contains(NpcInteractionEngine.GetAvailableCommands(surrendered), c => c.Intent == NpcCommandIntent.ForceKneel);
            NpcInteractionOutcome kneel = NpcInteractionEngine.EvaluateCommand(surrendered, NpcCommandIntent.ForceKneel, 0);
            Assert.Equal(NpcCommandIntent.ForceKneel, kneel.ResolvedAction);
            Assert.Equal(NpcMood.Scared, kneel.UpdatedMood);
        }

        [Fact]
        public void AiChatEngine_ParsesNewActionTags()
        {
            var ctx = new NpcContextSnapshot
            {
                NpcName = "Rina",
                IsCompanion = true,
                IsInsidePlayerSafehouse = true
            };

            NpcInteractionOutcome outcome = NpcAiChatEngine.ParseAiReply(
                "{\"reply\":\"Oke aku jaga apartemen.\",\"action\":\"STAY_SAFEHOUSE\",\"trust_delta\":2,\"mood\":\"friendly\"}",
                ctx);

            Assert.Equal(NpcCommandIntent.StayAtSafehouse, outcome.ResolvedAction);
        }

        [Fact]
        public void MenuBuilder_GroupsActionsIntoSubmenus_AndBuildsCategoryPages()
        {
            var partnerMedic = new NpcContextSnapshot
            {
                IsCompanion = true,
                SocialGroup = NpcPedSocialGroup.EmergencyMedical,
                PlayerIsInjured = true,
                RelationshipStage = NpcRelationshipStage.Partner,
                IsInsidePlayerSafehouse = true,
                IsCompanionInVehicle = true
            };

            var flat = NpcInteractionEngine.GetAvailableCommands(partnerMedic);
            var root = NpcInteractionMenuBuilder.BuildEntries(flat, NpcMenuCategory.Root);

            // Root keeps primary actions + submenu folders + Dismiss at bottom
            Assert.Contains(root, e => !e.IsSubmenu && e.Option.Intent == NpcCommandIntent.FreeChat);
            Assert.Contains(root, e => !e.IsSubmenu && e.Option.Intent == NpcCommandIntent.LeaveVehicle);
            Assert.Contains(root, e => e.IsSubmenu && e.TargetCategory == NpcMenuCategory.Social && e.SubmenuCount > 0);
            Assert.Contains(root, e => e.IsSubmenu && e.TargetCategory == NpcMenuCategory.Profession && e.SubmenuCount > 0);
            Assert.Contains(root, e => e.IsSubmenu && e.TargetCategory == NpcMenuCategory.Tactical && e.SubmenuCount > 0);
            Assert.Equal(NpcCommandIntent.Dismiss, root[root.Count - 1].Option.Intent);

            var social = NpcInteractionMenuBuilder.BuildEntries(flat, NpcMenuCategory.Social);
            Assert.Contains(social, e => e.Option.Intent == NpcCommandIntent.Hug);
            Assert.Contains(social, e => e.Option.Intent == NpcCommandIntent.SpendIntimateTime);
            Assert.True(social[social.Count - 1].IsBack);

            var profession = NpcInteractionMenuBuilder.BuildEntries(flat, NpcMenuCategory.Profession);
            Assert.Contains(profession, e => e.Option.Intent == NpcCommandIntent.RequestHeal);
            Assert.True(profession[profession.Count - 1].IsBack);

            var tactical = NpcInteractionMenuBuilder.BuildEntries(flat, NpcMenuCategory.Tactical);
            Assert.Contains(tactical, e => e.Option.Intent == NpcCommandIntent.ToggleCombatStance);
            Assert.True(tactical[tactical.Count - 1].IsBack);
        }

        [Fact]
        public void MenuBuilder_WorldSpaceCardPosition_FlipsAndClampsInsideViewport()
        {
            // Center anchor places card to the right of NPC
            FloatingCardRect center = NpcInteractionMenuBuilder.ComputeWorldSpaceCardPosition(
                anchorX: 960f, anchorY: 540f, cardW: 330f, cardH: 300f, screenW: 1920f, screenH: 1080f);
            Assert.True(center.X > 960f);
            Assert.InRange(center.Y, 24f, 1080f - 300f - 48f);

            // Near right edge flips card to the left of NPC and stays within margins
            FloatingCardRect rightEdge = NpcInteractionMenuBuilder.ComputeWorldSpaceCardPosition(
                anchorX: 1850f, anchorY: 1000f, cardW: 330f, cardH: 300f, screenW: 1920f, screenH: 1080f);
            Assert.True(rightEdge.X < 1850f);
            Assert.InRange(rightEdge.X, 24f, 1920f - 330f - 24f);
            Assert.InRange(rightEdge.Y, 24f, 1080f - 300f - 48f);
        }

        [Fact]
        public void UnifiedBodyActions_AppearInRootMenu_ForDeadRestrainedSurrenderedAndWounded()
        {
            var deadRoot = NpcInteractionMenuBuilder.BuildEntries(
                NpcInteractionEngine.GetAvailableCommands(new NpcContextSnapshot { IsDead = true }),
                NpcMenuCategory.Root);
            Assert.Contains(deadRoot, e => !e.IsSubmenu && e.Option.Intent == NpcCommandIntent.Frisk);
            Assert.Contains(deadRoot, e => !e.IsSubmenu && e.Option.Intent == NpcCommandIntent.CarryBody);

            var restrainedRoot = NpcInteractionMenuBuilder.BuildEntries(
                NpcInteractionEngine.GetAvailableCommands(new NpcContextSnapshot { IsRestrained = true }),
                NpcMenuCategory.Root);
            Assert.Contains(restrainedRoot, e => !e.IsSubmenu && e.Option.Intent == NpcCommandIntent.Frisk);
            Assert.Contains(restrainedRoot, e => !e.IsSubmenu && e.Option.Intent == NpcCommandIntent.RestrainToggle);
            Assert.Contains(restrainedRoot, e => !e.IsSubmenu && e.Option.Intent == NpcCommandIntent.CarryBody);

            var woundedCmds = NpcInteractionEngine.GetAvailableCommands(new NpcContextSnapshot { IsWounded = true });
            Assert.Contains(woundedCmds, c => c.Intent == NpcCommandIntent.CarryBody);

            var surrenderedCopCmds = NpcInteractionEngine.GetAvailableCommands(new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Police,
                IsSurrendered = true
            });
            Assert.Contains(surrenderedCopCmds, c => c.Intent == NpcCommandIntent.Frisk);
            Assert.DoesNotContain(surrenderedCopCmds, c => c.Intent == NpcCommandIntent.RestrainToggle);
            Assert.DoesNotContain(surrenderedCopCmds, c => c.Intent == NpcCommandIntent.CarryBody);
        }
    }
}
