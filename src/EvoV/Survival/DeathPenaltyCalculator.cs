using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Inventory;

namespace EvoV.Survival
{
    /// <summary>
    /// Applies Hardcore Sandbox death rules onto a character profile while preserving identity and appearance.
    /// </summary>
    public static class DeathPenaltyCalculator
    {
        public const int RespawnHealth = 200;
        public const float RespawnNeedLevel = 60f;

        /// <summary>
        /// Wipes carried cash and weapons (ped loadout and inventory weapon items), resets health/armor,
        /// increments death count, and moves spawn coordinates to <paramref name="respawnHospital"/>.
        /// </summary>
        public static void ApplyHardcorePenalty(CharacterProfile profile, HospitalLocation respawnHospital, InventoryData inventory = null)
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

            if (inventory != null)
            {
                for (int i = inventory.Items.Count - 1; i >= 0; i--)
                {
                    InventoryItem item = inventory.Items[i];
                    if (item == null || string.IsNullOrEmpty(item.DefName))
                    {
                        continue;
                    }
                    if (item.IsWeaponItem || ItemDef.IsMoneyName(item.DefName))
                    {
                        inventory.Items.RemoveAt(i);
                    }
                }
            }

            profile.Health = RespawnHealth;
            profile.Armor = 0;
            profile.Hunger = RespawnNeedLevel;
            profile.Thirst = RespawnNeedLevel;
            profile.Energy = RespawnNeedLevel;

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
