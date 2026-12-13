using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    /// <summary>
    /// Pure state-machine tests for PlayerWeaponAnimSpec: weapon change detection
    /// (draw once per equip) and aim-hold enter/exit. No GTA runtime required.
    /// </summary>
    public class PlayerWeaponAnimModuleTests
    {
        private const uint Unarmed = PlayerWeaponAnimSpec.UnarmedHash;
        private const uint Pistol = 0x1B06D571u;  // WeaponHash.Pistol
        private const uint Carbine = 0x83BF0278u; // WeaponHash.CarbineRifle (long gun)

        [Theory]
        [InlineData(0u, 0x1B06D571u)]          // none -> Pistol
        [InlineData(0xA2719263u, 0x1B06D571u)] // Unarmed -> Pistol
        [InlineData(0xA2719263u, 0x5EF9FEC4u)] // Unarmed -> CombatPistol
        [InlineData(0xA2719263u, 0xC1B3C3D1u)] // Unarmed -> Revolver
        public void ShouldPlayDraw_FromUnarmedToPistol_IsTrue(uint previous, uint next)
        {
            Assert.True(PlayerWeaponAnimSpec.ShouldPlayDraw(previous, next));
        }

        [Theory]
        [InlineData(0x1B06D571u, 0x5EF9FEC4u)] // Pistol -> CombatPistol (already drawn)
        [InlineData(0x1B06D571u, 0x1B06D571u)] // Pistol -> same pistol (equip persists)
        [InlineData(0x1B06D571u, 0xA2719263u)] // Pistol -> Unarmed (holster: v1 plays nothing)
        [InlineData(0xA2719263u, 0x83BF0278u)] // Unarmed -> rifle (long gun excluded)
        [InlineData(0x83BF0278u, 0x1B06D571u)] // rifle -> Pistol (switch, not draw)
        [InlineData(0xA2719263u, 0x0u)]        // Unarmed -> none
        public void ShouldPlayDraw_OtherTransitions_IsFalse(uint previous, uint next)
        {
            Assert.False(PlayerWeaponAnimSpec.ShouldPlayDraw(previous, next));
        }

        [Theory]
        [InlineData(true, 0x1B06D571u)]  // aiming a pistol
        [InlineData(true, 0x5EF9FEC4u)]  // aiming a combat pistol
        [InlineData(true, 0xC1B3C3D1u)]  // aiming a revolver
        public void ShouldPlayAimHold_AimingPistol_IsTrue(bool aiming, uint hash)
        {
            Assert.True(PlayerWeaponAnimSpec.ShouldPlayAimHold(aiming, hash));
        }

        [Theory]
        [InlineData(false, 0x1B06D571u)] // not aiming
        [InlineData(true, 0xA2719263u)]  // aiming unarmed
        [InlineData(true, 0x0u)]         // aiming none
        [InlineData(true, 0x83BF0278u)]  // aiming a long gun (1h-only limitation)
        public void ShouldPlayAimHold_OtherStates_IsFalse(bool aiming, uint hash)
        {
            Assert.False(PlayerWeaponAnimSpec.ShouldPlayAimHold(aiming, hash));
        }

        [Fact]
        public void AnimConstants_MatchReferenceSpec()
        {
            // Draw: dict combat@combat_reactions@pistol_1h_gang, clip "0",
            // blendIn 8.0, blendOut 2.0, duration -1, flag 50, rate 1.0.
            Assert.Equal("combat@combat_reactions@pistol_1h_gang", PlayerWeaponAnimSpec.DrawAnimDict);
            Assert.Equal("0", PlayerWeaponAnimSpec.DrawAnimClip);
            Assert.Equal(8.0f, PlayerWeaponAnimSpec.DrawBlendIn);
            Assert.Equal(2.0f, PlayerWeaponAnimSpec.DrawBlendOut);
            Assert.Equal(-1, PlayerWeaponAnimSpec.DrawDurationMs);
            Assert.Equal(50, PlayerWeaponAnimSpec.DrawAnimFlag);
            Assert.Equal(1.0f, PlayerWeaponAnimSpec.DrawPlaybackRate);

            // Aim-hold: dict combat@aim_variations@1h@gang, clip aim_variation_a,
            // blendIn 8.0, blendOut -8.0, duration -1, flag 49, rate 0.
            Assert.Equal("combat@aim_variations@1h@gang", PlayerWeaponAnimSpec.AimAnimDict);
            Assert.Equal("aim_variation_a", PlayerWeaponAnimSpec.AimAnimClip);
            Assert.Equal(8.0f, PlayerWeaponAnimSpec.AimBlendIn);
            Assert.Equal(-8.0f, PlayerWeaponAnimSpec.AimBlendOut);
            Assert.Equal(-1, PlayerWeaponAnimSpec.AimDurationMs);
            Assert.Equal(49, PlayerWeaponAnimSpec.AimAnimFlag);
            Assert.Equal(0f, PlayerWeaponAnimSpec.AimPlaybackRate);
        }

        [Fact]
        public void PistolHashSet_ContainsVanillaBaseGamePistols()
        {
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x1B06D571u));  // Pistol
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0xBFE256D4u));  // PistolMk2
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x5EF9FEC4u));  // CombatPistol
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x22D8FE39u));  // APPistol
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x99AEEB3Bu));  // Pistol50
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0xBFD21232u));  // SNSPistol
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x88374054u));  // SNSPistolMk2
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0xD205520Eu));  // HeavyPistol
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x083839C4u));  // VintagePistol
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x47757124u));  // FlareGun
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0xDC4DB296u));  // MarksmanPistol
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0xC1B3C3D1u));  // Revolver
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0xCB96392Fu));  // RevolverMk2
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x97EA20B8u));  // DoubleActionRevolver
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x2B5EF5ECu));  // CeramicPistol
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x917F6C8Cu));  // NavyRevolver
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x57A4368Cu));  // PericoPistol
            Assert.True(PlayerWeaponAnimSpec.IsPistolHash(0x1BC4FDB9u));  // WM29Pistol

            // Long guns / non-pistols never qualify.
            Assert.False(PlayerWeaponAnimSpec.IsPistolHash(0x83BF0278u)); // CarbineRifle
            Assert.False(PlayerWeaponAnimSpec.IsPistolHash(0x13532244u)); // MicroSMG
            Assert.False(PlayerWeaponAnimSpec.IsPistolHash(Unarmed));
            Assert.False(PlayerWeaponAnimSpec.IsPistolHash(0u));
        }

        [Fact]
        public void DrawWindow_IsInReferenceRange()
        {
            // One-shot draw tracked for ~400-600 ms before the module stops tracking it.
            Assert.InRange(PlayerWeaponAnimSpec.DrawWindowMs, 400, 600);
        }

        [Fact]
        public void WeaponRevealDelay_IsAbout100Ms()
        {
            Assert.Equal(100, PlayerWeaponAnimSpec.WeaponRevealDelayMs);
        }

        [Fact]
        public void ScriptedAnimBusy_DetectsKnownDictsOnly()
        {
            // The shared upper-body slot guard: busy only when the player exists AND a
            // known scripted clip is playing.
            Assert.True(PlayerWeaponAnimSpec.IsPlayerScriptedAnimBusy(true, true));
            Assert.False(PlayerWeaponAnimSpec.IsPlayerScriptedAnimBusy(true, false));
            Assert.False(PlayerWeaponAnimSpec.IsPlayerScriptedAnimBusy(false, true));
            Assert.False(PlayerWeaponAnimSpec.IsPlayerScriptedAnimBusy(false, false));
        }

        [Fact]
        public void ScriptedAnimDicts_IncludeExtortionAndWeaponDicts()
        {
            Assert.Contains("random@shop_robbery", PlayerWeaponAnimSpec.ScriptedAnimDicts);
            Assert.Contains("combat@combat_reactions@pistol_1h_gang", PlayerWeaponAnimSpec.ScriptedAnimDicts);
            Assert.Contains("combat@aim_variations@1h@gang", PlayerWeaponAnimSpec.ScriptedAnimDicts);
        }
    }
}
