using System.Linq;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class NpcInteractionTests
    {
        [Fact]
        public void ResolvePersonality_IsDeterministicForSamePed()
        {
            NpcPersonalityTrait first = NpcInteractionEngine.ResolvePersonality(1024, 0x12345678u, NpcArchetype.Civilian);
            NpcPersonalityTrait second = NpcInteractionEngine.ResolvePersonality(1024, 0x12345678u, NpcArchetype.Civilian);

            Assert.Equal(first, second);
        }

        [Fact]
        public void GetAvailableCommands_ReturnsEmpty_WhenCarried()
        {
            var ctx = new NpcContextSnapshot
            {
                IsBeingCarried = true
            };

            Assert.Empty(NpcInteractionEngine.GetAvailableCommands(ctx));
        }

        [Fact]
        public void GetAvailableCommands_DeadAndRestrained_OfferUnifiedBodyMenuActions()
        {
            var deadCmds = NpcInteractionEngine.GetAvailableCommands(new NpcContextSnapshot { IsDead = true });
            Assert.Equal(2, deadCmds.Count);
            Assert.Contains(deadCmds, c => c.Intent == NpcCommandIntent.Frisk);
            Assert.Contains(deadCmds, c => c.Intent == NpcCommandIntent.CarryBody);

            var restrainedCmds = NpcInteractionEngine.GetAvailableCommands(new NpcContextSnapshot { IsRestrained = true });
            Assert.Equal(3, restrainedCmds.Count);
            Assert.Contains(restrainedCmds, c => c.Intent == NpcCommandIntent.Frisk);
            Assert.Contains(restrainedCmds, c => c.Intent == NpcCommandIntent.RestrainToggle);
            Assert.Contains(restrainedCmds, c => c.Intent == NpcCommandIntent.CarryBody);
        }

        [Fact]
        public void GetAvailableCommands_PoliceCannotBeRecruitedToFollow()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Police,
                Personality = NpcPersonalityTrait.Chill
            };

            var cmds = NpcInteractionEngine.GetAvailableCommands(ctx);

            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.Greet);
            Assert.DoesNotContain(cmds, c => c.Intent == NpcCommandIntent.Follow);
            Assert.Contains(cmds, c => c.Intent == NpcCommandIntent.Intimidate && c.IsHostile);
        }

        [Fact]
        public void GetAvailableCommands_CompanionShowsWaitOrFollowAndVehicleWhenNearby()
        {
            var followingCtx = new NpcContextSnapshot
            {
                IsCompanion = true,
                IsWaiting = false,
                PlayerHasNearbyVehicle = true
            };

            var cmdsFollowing = NpcInteractionEngine.GetAvailableCommands(followingCtx);
            Assert.Contains(cmdsFollowing, c => c.Intent == NpcCommandIntent.WaitHere);
            Assert.Contains(cmdsFollowing, c => c.Intent == NpcCommandIntent.EnterVehicle);
            Assert.Contains(cmdsFollowing, c => c.Intent == NpcCommandIntent.Dismiss);

            var waitingCtx = new NpcContextSnapshot
            {
                IsCompanion = true,
                IsWaiting = true,
                PlayerHasNearbyVehicle = false
            };

            var cmdsWaiting = NpcInteractionEngine.GetAvailableCommands(waitingCtx);
            Assert.Contains(cmdsWaiting, c => c.Intent == NpcCommandIntent.Follow);
            Assert.DoesNotContain(cmdsWaiting, c => c.Intent == NpcCommandIntent.EnterVehicle);
        }

        [Fact]
        public void EvaluateCommand_Greet_ReactsToDrawnWeaponForNervousCivilian()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Nervous,
                PlayerHasWeapon = true,
                ZoneCode = "MIRR"
            };

            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Greet, 10);

            Assert.Equal(NpcCommandIntent.HandsUp, outcome.ResolvedAction);
            Assert.True(outcome.TrustDelta < 0);
            Assert.False(string.IsNullOrWhiteSpace(outcome.ReplyText));
        }

        [Fact]
        public void EvaluateCommand_Greet_MentionsRainAndZone()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Friendly,
                WeatherName = "Raining",
                ZoneCode = "MIRR"
            };

            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Greet, 50);

            Assert.Equal(NpcCommandIntent.Greet, outcome.ResolvedAction);
            Assert.Contains("Mirror Park", outcome.ReplyText);
            Assert.Contains("Hujan", outcome.ReplyText);
        }

        [Fact]
        public void EvaluateCommand_Follow_RespectsCompanionCap()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Friendly,
                ActiveCompanionCount = NpcInteractionEngine.MaxActiveCompanions
            };

            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Follow, 15);

            Assert.Equal(NpcCommandIntent.None, outcome.ResolvedAction);
            Assert.Contains("penuh", outcome.ReplyText);
        }

        [Fact]
        public void EvaluateCommand_Follow_FriendlyCivilianAccepts()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Friendly,
                ActiveCompanionCount = 0
            };

            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Follow, 15);

            Assert.Equal(NpcCommandIntent.Follow, outcome.ResolvedAction);
            Assert.True(outcome.TrustDelta > 0);
        }

        [Fact]
        public void EvaluateCommand_Intimidate_PoliceAlwaysAttacks()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Police,
                Personality = NpcPersonalityTrait.Chill,
                PlayerHasWeapon = true
            };

            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Intimidate, 80);

            Assert.Equal(NpcCommandIntent.Attack, outcome.ResolvedAction);
            Assert.Equal(0, outcome.CashHandedOver);
        }

        [Fact]
        public void EvaluateCommand_Intimidate_ArmedAgainstNervousCivilianHandsOverCash()
        {
            var ctx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Nervous,
                PlayerHasWeapon = true
            };

            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(ctx, NpcCommandIntent.Intimidate, 25);

            Assert.Equal(NpcCommandIntent.HandsUp, outcome.ResolvedAction);
            Assert.True(outcome.CashHandedOver >= 35);
        }

        [Fact]
        public void Labels_FormatKnownAndUnknownZones()
        {
            Assert.Equal("Mirror Park", NpcInteractionLabels.FormatZoneName("MIRR"));
            Assert.Equal("Sandy Shores", NpcInteractionLabels.FormatZoneName("SANDY"));
            Assert.Equal("Los Santos", NpcInteractionLabels.FormatZoneName("UNKNOWN_ZONE"));
            Assert.Equal("Petugas LSPD", NpcInteractionLabels.ArchetypeName(NpcArchetype.Police));
            Assert.Equal("Ramah", NpcInteractionLabels.PersonalityName(NpcPersonalityTrait.Friendly));
        }

        [Fact]
        public void Registry_CompanionFlagBlocksFearAndClearsStateOnDismiss()
        {
            var registry = new NpcRegistry();
            registry.BeginScanFrame(
                1000,
                new[] { new NpcObservation(501, 0f, 0f, 0f, false, false, false, false, 4, 50, "MIRR") },
                0f,
                0f,
                0f);

            // Simulate pre-existing fear/flee state before recruitment
            Assert.True(registry.RequestStateTransition(501, NpcBehaviorState.Fleeing, nowMs: 1100, durationMs: 10000, forceOverride: true));
            Assert.True(registry.TryGetState(501, out NpcTrackedState state));
            state.ThreatPhase = ThreatPhase.Resolved;

            // Recruiting as companion clears fear and blocks further Fleeing/Surrendered transitions
            registry.SetPlayerCompanion(501, true);
            Assert.Equal(NpcBehaviorState.Idle, state.CurrentState);
            Assert.Equal(ThreatPhase.None, state.ThreatPhase);
            Assert.False(registry.RequestStateTransition(501, NpcBehaviorState.Fleeing, nowMs: 1200, durationMs: 10000, forceOverride: true));
            Assert.False(registry.RequestStateTransition(501, NpcBehaviorState.Surrendered, nowMs: 1200, durationMs: 10000, forceOverride: true));
            Assert.False(registry.NeedsTaskDispatch(501, out _));

            // Dismissing clears companion flag and leaves ped calm (Idle, ThreatPhase.None)
            registry.SetPlayerCompanion(501, false);
            Assert.False(state.IsPlayerCompanion);
            Assert.Equal(NpcBehaviorState.Idle, state.CurrentState);
            Assert.Equal(ThreatPhase.None, state.ThreatPhase);
        }

        [Fact]
        public void Intimidate_BlocksRepeatOrAlreadyRobbedTarget_AndHidesCommand()
        {
            var robbedCtx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Nervous,
                PlayerHasWeapon = true,
                PlayerHasFirearm = true,
                PlayerWeaponName = "Pistol",
                HasBeenExtorted = true
            };

            var commands = NpcInteractionEngine.GetAvailableCommands(robbedCtx);
            Assert.DoesNotContain(commands, c => c.Intent == NpcCommandIntent.Intimidate);

            NpcInteractionOutcome outcome = NpcInteractionEngine.EvaluateCommand(robbedCtx, NpcCommandIntent.Intimidate, 15);
            Assert.Equal(NpcCommandIntent.Flee, outcome.ResolvedAction);
            Assert.Equal(0, outcome.CashHandedOver);
        }

        [Fact]
        public void Intimidate_DistinguishesFirearmMeleeUnarmed_CashlessAndHeatScaling()
        {
            // Armed civilian (concealed carry) retaliates on high roll
            var concealedCtx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Chill,
                PlayerHasWeapon = true,
                PlayerHasFirearm = true,
                PlayerWeaponName = "Pistol",
                NpcHasWeapon = true
            };
            NpcInteractionOutcome concealedOut = NpcInteractionEngine.EvaluateCommand(concealedCtx, NpcCommandIntent.Intimidate, 60);
            Assert.Equal(NpcCommandIntent.Attack, concealedOut.ResolvedAction);
            Assert.Equal(0, concealedOut.CashHandedOver);

            // Cashless civilian surrenders with $0 on roll % 10 < 3 (e.g., roll 22)
            var cashlessCtx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Nervous,
                PlayerHasWeapon = true,
                PlayerHasFirearm = true,
                PlayerWeaponName = "Pistol"
            };
            NpcInteractionOutcome cashlessOut = NpcInteractionEngine.EvaluateCommand(cashlessCtx, NpcCommandIntent.Intimidate, 28);
            Assert.Equal(NpcCommandIntent.HandsUp, cashlessOut.ResolvedAction);
            Assert.Equal(0, cashlessOut.CashHandedOver);

            // Hot zone reduces cash drop relative to calm zone
            var calmCtx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Nervous,
                PlayerHasWeapon = true,
                PlayerHasFirearm = true,
                PlayerWeaponName = "Pistol",
                ZoneHeatLevel = 0
            };
            var hotCtx = new NpcContextSnapshot
            {
                Archetype = NpcArchetype.Civilian,
                Personality = NpcPersonalityTrait.Nervous,
                PlayerHasWeapon = true,
                PlayerHasFirearm = true,
                PlayerWeaponName = "Pistol",
                ZoneHeatLevel = 4
            };
            NpcInteractionOutcome calmOut = NpcInteractionEngine.EvaluateCommand(calmCtx, NpcCommandIntent.Intimidate, 24);
            NpcInteractionOutcome hotOut = NpcInteractionEngine.EvaluateCommand(hotCtx, NpcCommandIntent.Intimidate, 24);
            Assert.True(hotOut.CashHandedOver > 0);
            Assert.True(calmOut.CashHandedOver > hotOut.CashHandedOver);
        }

        [Fact]
        public void ZoneHeatTracker_And_ReactionRoll_TrackCooldownHeatExpiryAndAimOdds()
        {
            var tracker = new NpcZoneHeatTracker();
            Assert.Equal(0, tracker.GetZoneHeat("MIRR", 1000));
            Assert.False(tracker.IsGlobalCooldownActive(1000, out _));

            Assert.Equal(1, tracker.RecordIncident("MIRR", 1000));
            Assert.True(tracker.IsGlobalCooldownActive(3000, out long remMs));
            Assert.True(remMs > 0);
            Assert.False(tracker.IsGlobalCooldownActive(1000 + NpcZoneHeatTracker.GlobalIntimidateCooldownMs, out _));

            tracker.RecordIncident("MIRR", 10000);
            tracker.RecordIncident("MIRR", 20000);
            Assert.Equal(3, tracker.GetZoneHeat("MIRR", 25000));
            Assert.Equal(0, tracker.GetZoneHeat("SANDY", 25000));

            // Heat expires after rolling window
            Assert.Equal(0, tracker.GetZoneHeat("MIRR", 20000 + NpcZoneHeatTracker.ZoneHeatWindowMs + 1));

            // Aim-threat reaction roll shifts away from surrender when zone heat is high
            NpcReactionWeights calmWeights = NpcReactionRoll.GetWeights(NpcSocioTier.Mid, WeaponThreat.Pistol, false, false, zoneHeatLevel: 0);
            NpcReactionWeights hotWeights = NpcReactionRoll.GetWeights(NpcSocioTier.Mid, WeaponThreat.Pistol, false, false, zoneHeatLevel: 4);
            Assert.True(hotWeights.Surrender < calmWeights.Surrender);
            Assert.True(hotWeights.Flee > calmWeights.Flee);
        }

        [Fact]
        public void NpcRegistry_DeathClearsFleeingAndCombatStatesImmediately()
        {
            var registry = new NpcRegistry();
            registry.BeginScanFrame(
                1000,
                new[]
                {
                    new NpcObservation(101, 0f, 0f, 0f, false, false, false, false, 4, 25, "MIRR"),
                    new NpcObservation(102, 2f, 0f, 0f, false, false, false, true, 4, 40, "MIRR")
                },
                0f, 0f, 0f);

            Assert.True(registry.RequestStateTransition(101, NpcBehaviorState.Fleeing, 1000, 15000));
            Assert.True(registry.RequestStateTransition(102, NpcBehaviorState.Combat, 1000, 15000));

            // Both peds are killed 500ms later (well before the 15s state timer expires)
            registry.BeginScanFrame(
                1500,
                new[]
                {
                    new NpcObservation(101, 0f, 0f, 0f, true, false, false, false, 4, 25, "MIRR", isDead: true),
                    new NpcObservation(102, 2f, 0f, 0f, true, false, false, true, 4, 40, "MIRR", isDead: true)
                },
                0f, 0f, 0f);

            Assert.True(registry.TryGetState(101, out NpcTrackedState st101));
            Assert.True(registry.TryGetState(102, out NpcTrackedState st102));
            Assert.Equal(NpcBehaviorState.Idle, st101.CurrentState);
            Assert.Equal(NpcBehaviorState.Idle, st102.CurrentState);
        }
    }
}
