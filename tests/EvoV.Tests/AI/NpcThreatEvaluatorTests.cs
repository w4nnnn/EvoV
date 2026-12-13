using EvoV.AI;
using GTA;
using Xunit;

namespace EvoV.Tests.AI
{
    public sealed class NpcThreatEvaluatorTests
    {
        [Theory]
        [InlineData(WeaponGroup.Unarmed, WeaponThreat.Unarmed)]
        [InlineData(WeaponGroup.Thrown, WeaponThreat.Unarmed)]
        [InlineData(WeaponGroup.PetrolCan, WeaponThreat.Unarmed)]
        [InlineData(WeaponGroup.Stungun, WeaponThreat.Unarmed)]
        [InlineData(WeaponGroup.DigiScanner, WeaponThreat.Unarmed)]
        [InlineData(WeaponGroup.Melee, WeaponThreat.Melee)]
        [InlineData(WeaponGroup.Pistol, WeaponThreat.Pistol)]
        [InlineData(WeaponGroup.SMG, WeaponThreat.Submachine)]
        [InlineData(WeaponGroup.Shotgun, WeaponThreat.LongGun)]
        [InlineData(WeaponGroup.AssaultRifle, WeaponThreat.LongGun)]
        [InlineData(WeaponGroup.Sniper, WeaponThreat.LongGun)]
        [InlineData(WeaponGroup.MG, WeaponThreat.LongGun)]
        [InlineData(WeaponGroup.Heavy, WeaponThreat.LongGun)]
        public void Classify_MapsVanillaWeaponGroupToThreat(
            WeaponGroup group,
            WeaponThreat expected)
        {
            Assert.Equal(expected, NpcThreatEvaluator.Classify(group));
        }

        [Theory]
        [InlineData(NpcSocioTier.Low, WeaponThreat.Unarmed, 1f, ThreatResponse.Ignore)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.Unarmed, 1f, ThreatResponse.Ignore)]
        [InlineData(NpcSocioTier.Low, WeaponThreat.Melee, 2f, ThreatResponse.Flee)]
        [InlineData(NpcSocioTier.Mid, WeaponThreat.Melee, 10f, ThreatResponse.Flee)]
        [InlineData(NpcSocioTier.High, WeaponThreat.Melee, 2f, ThreatResponse.Flee)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.Melee, 4f, ThreatResponse.Combat)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.Melee, 4.01f, ThreatResponse.Flee)]
        [InlineData(NpcSocioTier.Low, WeaponThreat.Pistol, 5f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.Low, WeaponThreat.Pistol, 5.01f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.Mid, WeaponThreat.Pistol, 10f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.High, WeaponThreat.Pistol, 6f, ThreatResponse.Combat)]
        [InlineData(NpcSocioTier.High, WeaponThreat.Pistol, 6.01f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.Pistol, 3f, ThreatResponse.Combat)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.Pistol, 9f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.Low, WeaponThreat.Submachine, 1f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.Mid, WeaponThreat.Submachine, 20f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.High, WeaponThreat.Submachine, 8f, ThreatResponse.Combat)]
        [InlineData(NpcSocioTier.High, WeaponThreat.Submachine, 8.01f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.Submachine, 7f, ThreatResponse.Combat)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.Submachine, 12f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.Low, WeaponThreat.LongGun, 30f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.Mid, WeaponThreat.LongGun, 1f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.High, WeaponThreat.LongGun, 5f, ThreatResponse.Surrender)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.LongGun, 50f, ThreatResponse.Combat)]
        public void Decide_FollowsTierAndWeaponMatrix(
            NpcSocioTier tier,
            WeaponThreat threat,
            float distanceMeters,
            ThreatResponse expected)
        {
            Assert.Equal(
                expected,
                NpcThreatEvaluator.Decide(tier, threat, distanceMeters, isWounded: false, isCop: false));
        }

        [Theory]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.Melee, 2f)]
        [InlineData(NpcSocioTier.High, WeaponThreat.Pistol, 3f)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.Submachine, 2f)]
        [InlineData(NpcSocioTier.HostileGang, WeaponThreat.LongGun, 20f)]
        public void Decide_WoundedNpcNeverFights(
            NpcSocioTier tier,
            WeaponThreat threat,
            float distanceMeters)
        {
            Assert.Equal(
                ThreatResponse.Surrender,
                NpcThreatEvaluator.Decide(tier, threat, distanceMeters, isWounded: true, isCop: false));
        }

        [Fact]
        public void Decide_WoundedNpcKeepsNonCombatResponse()
        {
            Assert.Equal(
                ThreatResponse.Surrender,
                NpcThreatEvaluator.Decide(
                    NpcSocioTier.Low,
                    WeaponThreat.Pistol,
                    3f,
                    isWounded: true,
                    isCop: false));
        }

        [Theory]
        [InlineData(WeaponThreat.Unarmed, 1f, ThreatResponse.Ignore)]
        [InlineData(WeaponThreat.Melee, 1f, ThreatResponse.Ignore)]
        [InlineData(WeaponThreat.Pistol, 2f, ThreatResponse.Ignore)]
        [InlineData(WeaponThreat.Submachine, 9f, ThreatResponse.Combat)]
        [InlineData(WeaponThreat.Submachine, 10f, ThreatResponse.Combat)]
        [InlineData(WeaponThreat.Submachine, 10.01f, ThreatResponse.Ignore)]
        [InlineData(WeaponThreat.LongGun, 5f, ThreatResponse.Combat)]
        [InlineData(WeaponThreat.LongGun, 20f, ThreatResponse.Ignore)]
        public void Decide_CopOnlyAnswersHeavyWeaponsInsideRange(
            WeaponThreat threat,
            float distanceMeters,
            ThreatResponse expected)
        {
            Assert.Equal(
                expected,
                NpcThreatEvaluator.Decide(
                    NpcSocioTier.Mid,
                    threat,
                    distanceMeters,
                    isWounded: false,
                    isCop: true));
        }

        [Theory]
        [InlineData(1f)]
        [InlineData(4.99f)]
        [InlineData(5f)]
        [InlineData(20f)]
        public void Decide_PistolLowTier_AnyRange_Surrenders(float distanceMeters)
        {
            Assert.Equal(
                ThreatResponse.Surrender,
                NpcThreatEvaluator.Decide(
                    NpcSocioTier.Low,
                    WeaponThreat.Pistol,
                    distanceMeters,
                    isWounded: false,
                    isCop: false));
        }

        [Fact]
        public void ExtortionTrigger_RequiresKeypressNotAimAlone()
        {
            // Aiming alone must never trigger the extortion resolution; the E-key context is
            // the only extortion trigger, so the threat tick owns aimed outcomes.
            Assert.False(NpcExtortionEvaluator.ShouldTriggerExtortion(
                contextIntimidateQueued: false,
                hasCandidateHandle: true));

            Assert.True(NpcExtortionEvaluator.ShouldTriggerExtortion(
                contextIntimidateQueued: true,
                hasCandidateHandle: true));

            Assert.False(NpcExtortionEvaluator.ShouldTriggerExtortion(
                contextIntimidateQueued: true,
                hasCandidateHandle: false));
        }

        [Fact]
        public void ETrigger_PistolLowTier_AnyRange_SurrendersAndUnarmedRoutesToExtortion()
        {
            // Firearm E: the matrix decides immediately; no aiming or dwell is required.
            foreach (float distance in new[] { 1f, 4.99f, 8f, 15f })
            {
                Assert.Equal(
                    ThreatResponse.Surrender,
                    NpcThreatEvaluator.Decide(
                        NpcSocioTier.Low,
                        WeaponThreat.Pistol,
                        distance,
                        isWounded: false,
                        isCop: false));
            }

            // Unarmed keeps the extortion flow; the module gates threat on IsHoldingFirearm.
            Assert.Equal(
                WeaponThreat.Unarmed,
                NpcThreatEvaluator.Classify(WeaponGroup.Unarmed));
        }

        [Fact]
        public void Decide_WoundedCopStaysUnderPoliceHandling()
        {
            // Cops are owned by the police module: a wounded cop keeps its heavy-weapon
            // combat response instead of being downgraded to surrender.
            Assert.Equal(
                ThreatResponse.Combat,
                NpcThreatEvaluator.Decide(
                    NpcSocioTier.Mid,
                    WeaponThreat.Submachine,
                    5f,
                    isWounded: true,
                    isCop: true));

            Assert.Equal(
                ThreatResponse.Ignore,
                NpcThreatEvaluator.Decide(
                    NpcSocioTier.Mid,
                    WeaponThreat.Pistol,
                    5f,
                    isWounded: true,
                    isCop: true));
        }
    }
}
