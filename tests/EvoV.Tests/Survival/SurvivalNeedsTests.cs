using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using EvoV.Core;
using EvoV.Inventory;
using EvoV.Survival;
using Xunit;

namespace EvoV.Tests.Survival
{
    public class SurvivalNeedsTests
    {
        private static CharacterProfile CreateProfile(string name)
        {
            return new CharacterProfile
            {
                Id = "test-" + name.ToLowerInvariant(),
                Name = name,
                Health = 200,
                Armor = 0,
                Hunger = 100f,
                Thirst = 100f,
                Energy = 100f
            };
        }

        [Fact]
        public void Tick_DrainsFasterWhenSprintingThanIdleAndRespectsScale()
        {
            var idleProfile = CreateProfile("Idle");
            var sprintProfile = CreateProfile("Sprint");
            var scaledProfile = CreateProfile("Scaled");

            var idleEval = new SurvivalNeedsEvaluator();
            var sprintEval = new SurvivalNeedsEvaluator();
            var scaledEval = new SurvivalNeedsEvaluator();

            idleEval.Tick(idleProfile, SurvivalActivityState.Idle, deltaSeconds: 60f, drainScale: 1.0f);
            sprintEval.Tick(sprintProfile, SurvivalActivityState.SprintingOrExerting, deltaSeconds: 60f, drainScale: 1.0f);
            scaledEval.Tick(scaledProfile, SurvivalActivityState.Walking, deltaSeconds: 60f, drainScale: 2.0f);

            Assert.True(sprintProfile.Hunger < idleProfile.Hunger);
            Assert.True(sprintProfile.Thirst < idleProfile.Thirst);
            Assert.True(sprintProfile.Energy < idleProfile.Energy);

            // Thirst drains faster than Hunger while walking.
            Assert.True(scaledProfile.Thirst < scaledProfile.Hunger);
        }

        [Fact]
        public void Tick_EmitsOneShotWarningAndCriticalTransitionsAndEffects()
        {
            var profile = CreateProfile("EdgeTest");
            profile.Hunger = 30.2f;
            profile.Thirst = 15.2f;
            profile.Energy = 15.2f;

            var eval = new SurvivalNeedsEvaluator();

            // First tick crosses Hunger into Warning (<= 30) and Thirst/Energy into Critical (<= 15).
            SurvivalNeedsTickResult r1 = eval.Tick(profile, SurvivalActivityState.SprintingOrExerting, deltaSeconds: 5f, drainScale: 1.0f);
            Assert.Equal(NeedSeverity.Warning, r1.HungerSeverity);
            Assert.Equal(NeedSeverity.Critical, r1.ThirstSeverity);
            Assert.Equal(NeedSeverity.Critical, r1.EnergySeverity);
            Assert.True(r1.EnteredHungerWarning);
            Assert.True(r1.EnteredThirstCritical);
            Assert.True(r1.EnteredEnergyCritical);
            Assert.True(r1.DisableSprint);
            Assert.True(r1.DisableHealthRegen);
            Assert.False(r1.BoostStamina);

            // Second tick stays in the same severities and must NOT re-trigger warning flags.
            SurvivalNeedsTickResult r2 = eval.Tick(profile, SurvivalActivityState.Walking, deltaSeconds: 1f, drainScale: 1.0f);
            Assert.False(r2.EnteredHungerWarning);
            Assert.False(r2.EnteredThirstCritical);
            Assert.False(r2.EnteredEnergyCritical);
        }

        [Fact]
        public void Tick_DepletedHungerOrThirstAccumulatesHealthDrain()
        {
            var profile = CreateProfile("Depleted");
            profile.Hunger = 0f;
            profile.Thirst = 0f;
            profile.Energy = 50f;

            var eval = new SurvivalNeedsEvaluator();
            int totalDrain = 0;
            for (int i = 0; i < 4; i++)
            {
                SurvivalNeedsTickResult r = eval.Tick(profile, SurvivalActivityState.Idle, deltaSeconds: 1f, drainScale: 1.0f);
                totalDrain += r.HealthDrain;
            }

            // 0.35 + 0.50 = 0.85 HP/s -> over 4s = 3.4 -> 3 integer HP drained.
            Assert.Equal(3, totalDrain);
        }

        [Fact]
        public void Tick_WellFedHydratedRestedGrantsStaminaBoost()
        {
            var profile = CreateProfile("Well");
            profile.Hunger = 95f;
            profile.Thirst = 95f;
            profile.Energy = 95f;

            var eval = new SurvivalNeedsEvaluator();
            SurvivalNeedsTickResult r = eval.Tick(profile, SurvivalActivityState.Idle, deltaSeconds: 1f, drainScale: 1.0f);

            Assert.True(r.BoostStamina);
            Assert.False(r.DisableSprint);
            Assert.False(r.DisableHealthRegen);
            Assert.Equal(0, r.HealthDrain);
        }

        [Fact]
        public void ApplyConsumable_ClampsNeedsBetweenZeroAndHundred()
        {
            var profile = CreateProfile("Consume");
            profile.Hunger = 70f;
            profile.Thirst = 3f;
            profile.Energy = 98f;

            // Burger (+45 hunger, +5 energy) and Snack (+18 hunger, -5 thirst).
            SurvivalNeedsEvaluator.ApplyConsumable(profile, hungerDelta: 45, thirstDelta: 0, energyDelta: 5);
            Assert.Equal(100f, profile.Hunger);
            Assert.Equal(100f, profile.Energy);

            SurvivalNeedsEvaluator.ApplyConsumable(profile, hungerDelta: 18, thirstDelta: -5, energyDelta: 0);
            Assert.Equal(0f, profile.Thirst);
        }

        [Fact]
        public void DeathPenaltyCalculator_ResetsNeedsToRespawnBaseline()
        {
            var profile = CreateProfile("Respawn");
            profile.Hunger = 5f;
            profile.Thirst = 0f;
            profile.Energy = 12f;

            DeathPenaltyCalculator.ApplyHardcorePenalty(profile, HospitalLocations.Default);

            Assert.Equal(DeathPenaltyCalculator.RespawnNeedLevel, profile.Hunger);
            Assert.Equal(DeathPenaltyCalculator.RespawnNeedLevel, profile.Thirst);
            Assert.Equal(DeathPenaltyCalculator.RespawnNeedLevel, profile.Energy);
        }

        [Fact]
        public void EvoVConfig_LegacyJsonWithoutSurvivalNeedsFields_DefaultsEnabledWithScaleOne()
        {
            const string legacyJson = "{\"ToggleMenuKey\":\"F7\",\"EnableWanted\":true}";
            var serializer = new DataContractJsonSerializer(typeof(EvoVConfig));
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(legacyJson)))
            {
                var config = (EvoVConfig)serializer.ReadObject(ms);
                Assert.NotNull(config);
                Assert.True(config.EnableSurvivalNeeds);
                Assert.Equal(1.0f, config.NeedsDrainScale, 3);
            }
        }

        [Fact]
        public void FormatConsumableEffect_IncludesNeedsDeltasCleanly()
        {
            var burger = new ItemDef { HealAmount = 20, HungerAmount = 45, EnergyAmount = 5 };
            var snack = new ItemDef { HealAmount = 8, HungerAmount = 18, ThirstAmount = -5 };

            Assert.Equal("+20 HP / +45 Lapar / +5 Energi", ItemActionSpec.FormatConsumableEffect(burger));
            Assert.Equal("+8 HP / +18 Lapar / -5 Haus", ItemActionSpec.FormatConsumableEffect(snack));
        }
    }
}
