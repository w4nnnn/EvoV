namespace EvoV.AI
{
    /// <summary>
    /// Names, blends, durations and flags for the player weapon draw + aim-hold
    /// animations. Pure data so the values are testable without the GTA runtime.
    /// Adapted from the design of Andyyy7666/WeaponAnimationMenuV2 (FiveM Lua;
    /// patterns only, no code copied). All dicts are vanilla base-game content.
    /// </summary>
    public static class PlayerWeaponAnimSpec
    {
        /// <summary>
        /// One-shot pistol draw: blendIn 8.0, blendOut 2.0, duration -1, flag 50
        /// (upper body, controllable), playbackRate 1.0.
        /// </summary>
        public const string DrawAnimDict = "combat@combat_reactions@pistol_1h_gang";
        public const string DrawAnimClip = "0";
        public const float DrawBlendIn = 8.0f;
        public const float DrawBlendOut = 2.0f;
        public const int DrawDurationMs = -1;
        public const int DrawAnimFlag = 50;
        public const float DrawPlaybackRate = 1.0f;

        /// <summary>
        /// How long the draw task is tracked as playing (~400-600 ms one-shot window).
        /// Firing/aiming overrides it naturally; no task is cleared.
        /// </summary>
        public const long DrawWindowMs = 600;

        /// <summary>
        /// The weapon stays hidden (SET_PED_CURRENT_WEAPON_VISIBLE false) for this long
        /// at the start of the draw, then becomes visible again so the pistol appears
        /// pulled from the holster.
        /// </summary>
        public const long WeaponRevealDelayMs = 100;

        /// <summary>
        /// Looped aim-hold while the player free-aims a pistol: blendIn 8.0,
        /// blendOut -8.0, duration -1, flag 49 (upper body, controllable), rate 0.
        /// </summary>
        public const string AimAnimDict = "combat@aim_variations@1h@gang";
        public const string AimAnimClip = "aim_variation_a";
        public const float AimBlendIn = 8.0f;
        public const float AimBlendOut = -8.0f;
        public const int AimDurationMs = -1;
        public const int AimAnimFlag = 49;
        public const float AimPlaybackRate = 0f;

        /// <summary>
        /// Pure draw decision: a draw plays when the previous hash was unarmed/zero
        /// (holstered or none) and the new hash is a pistol. Holstering (new hash
        /// unarmed/zero) plays nothing in v1; the reference outro is deferred.
        /// Switching directly between two weapons is not a draw.
        /// </summary>
        public static bool ShouldPlayDraw(uint previousWeaponHash, uint newWeaponHash)
        {
            if (newWeaponHash == 0 || newWeaponHash == UnarmedHash)
            {
                return false;
            }

            if (previousWeaponHash != 0 && previousWeaponHash != UnarmedHash)
            {
                return false;
            }

            return IsPistolHash(newWeaponHash);
        }

        /// <summary>
        /// Pure aim-hold decision: the looped pose plays only while the player free-aims
        /// a pistol. Long guns are excluded on purpose (reference dicts are 1h-only).
        /// </summary>
        public static bool ShouldPlayAimHold(bool isFreeAiming, uint weaponHash)
        {
            return isFreeAiming && weaponHash != 0 && weaponHash != UnarmedHash &&
                   IsPistolHash(weaponHash);
        }

        /// <summary>
        /// True while the player is mid-clip from any known shared upper-body dict
        /// (extortion robbery, draw, aim). Used to defer weapon draw/aim so the clips
        /// do not fight for the same scripted upper-body slot. The actual detection is
        /// runtime-side (IS_ENTITY_PLAYING_ANIM per known dict); this predicate is the
        /// pure decision so it is testable.
        /// </summary>
        public static bool IsPlayerScriptedAnimBusy(bool playerExists, bool anyKnownClipPlaying)
        {
            return playerExists && anyKnownClipPlaying;
        }

        /// <summary>
        /// Dicts that hold the player's upper-body scripted slot alongside the weapon
        /// clips. Runtime checks each of these before starting a draw/aim.
        /// </summary>
        public static readonly string[] ScriptedAnimDicts =
        {
            "random@shop_robbery",
            "combat@combat_reactions@pistol_1h_gang",
            "combat@aim_variations@1h@gang"
        };

        /// <summary>WeaponHash.Unarmed (0xA2719263) as a plain uint for the pure core.</summary>
        public const uint UnarmedHash = 0xA2719263u;

        /// <summary>
        /// True for vanilla base-game pistol/revolver hashes. Long guns and non-pistol
        /// groups never qualify.
        /// </summary>
        public static bool IsPistolHash(uint weaponHash)
        {
            switch (weaponHash)
            {
                case 0x1B06D571u: // Pistol
                case 0xBFE256D4u: // PistolMk2
                case 0x5EF9FEC4u: // CombatPistol
                case 0x22D8FE39u: // APPistol
                case 0x99AEEB3Bu: // Pistol50
                case 0xBFD21232u: // SNSPistol
                case 0x88374054u: // SNSPistolMk2
                case 0xD205520Eu: // HeavyPistol
                case 0x083839C4u: // VintagePistol
                case 0x47757124u: // FlareGun
                case 0xDC4DB296u: // MarksmanPistol
                case 0xC1B3C3D1u: // Revolver
                case 0xCB96392Fu: // RevolverMk2
                case 0x97EA20B8u: // DoubleActionRevolver
                case 0x2B5EF5ECu: // CeramicPistol
                case 0x917F6C8Cu: // NavyRevolver
                case 0x57A4368Cu: // PericoPistol
                case 0x1BC4FDB9u: // WM29Pistol
                    return true;
                default:
                    return false;
            }
        }
    }
}
