using System;
using System.Collections.Generic;
using EvoV.Core;

namespace EvoV.Survival
{
    /// <summary>
    /// Applies Hardcore Sandbox death rules onto a character profile while preserving identity and appearance.
    /// </summary>
    public static class DeathPenaltyCalculator
    {
        public const int RespawnHealth = 200;

        /// <summary>
        /// Wipes carried cash and weapons, resets health/armor, increments death count, and moves spawn coordinates to <paramref name="respawnHospital"/>.
        /// </summary>
        public static void ApplyHardcorePenalty(CharacterProfile profile, HospitalLocation respawnHospital)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            HospitalLocation targetHospital = respawnHospital ?? HospitalLocations.Default;

            profile.Cash = 0;

            if (profile.Weapons == null)
            {
                profile.Weapons = new List<WeaponLoadoutEntry>();
            }
            else
            {
                profile.Weapons.Clear();
            }

            profile.Health = RespawnHealth;
            profile.Armor = 0;

            profile.SpawnX = targetHospital.X;
            profile.SpawnY = targetHospital.Y;
            profile.SpawnZ = targetHospital.Z;
            profile.SpawnHeading = targetHospital.Heading;

            if (profile.Stats != null)
            {
                profile.Stats.Deaths++;
            }
        }
    }
}
