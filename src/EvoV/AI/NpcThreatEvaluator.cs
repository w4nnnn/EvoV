using GTA;

namespace EvoV.AI
{
    /// <summary>
    /// Weapon class seen by a threatened NPC, ordered from least to most dangerous.
    /// </summary>
    public enum WeaponThreat
    {
        Unarmed = 0,
        Melee = 1,
        Pistol = 2,
        Submachine = 3,
        LongGun = 4
    }

    /// <summary>
    /// Automatic reaction an NPC picks when a player aims a weapon at it.
    /// </summary>
    public enum ThreatResponse
    {
        Ignore,
        Flee,
        Surrender,
        Combat
    }

    /// <summary>
    /// Pure decision logic for automated weapon intimidation. No GTA runtime state is read
    /// here, so the full matrix is unit-testable.
    /// </summary>
    public static class NpcThreatEvaluator
    {
        /// <summary>Hostile gang members charge a melee threat inside this range.</summary>
        public const float MeleeCombatRangeMeters = 4f;

        /// <summary>High-tier and hostile gang NPCs fight a pistol inside this range.</summary>
        public const float PistolCombatRangeMeters = 6f;

        /// <summary>High-tier and hostile gang NPCs fight an SMG inside this range.</summary>
        public const float SubmachineCombatRangeMeters = 8f;

        /// <summary>Cops answer an SMG or heavier threat inside this range.</summary>
        public const float CopCombatRangeMeters = 10f;

        /// <summary>
        /// Maps a vanilla weapon group to the threat ladder used by <see cref="Decide"/>.
        /// Unarmed, thrown, and utility groups are treated as no threat.
        /// </summary>
        public static WeaponThreat Classify(WeaponGroup group)
        {
            switch (group)
            {
                case WeaponGroup.Melee:
                    return WeaponThreat.Melee;
                case WeaponGroup.Pistol:
                    return WeaponThreat.Pistol;
                case WeaponGroup.SMG:
                    return WeaponThreat.Submachine;
                case WeaponGroup.Shotgun:
                case WeaponGroup.AssaultRifle:
                case WeaponGroup.Sniper:
                case WeaponGroup.MG:
                case WeaponGroup.Heavy:
                    return WeaponThreat.LongGun;
                case WeaponGroup.Unarmed:
                case WeaponGroup.Thrown:
                case WeaponGroup.PetrolCan:
                case WeaponGroup.FireExtinguisher:
                case WeaponGroup.DigiScanner:
                case WeaponGroup.NightVision:
                case WeaponGroup.Parachute:
                case WeaponGroup.Stungun:
                default:
                    return WeaponThreat.Unarmed;
            }
        }

        /// <summary>
        /// True while a time-windowed threat suppression is still active. This replaces the
        /// old permanent "already extorted" latch; once the window lapses the NPC can react
        /// to a drawn weapon again.
        /// </summary>
        public static bool IsThreatSuppressed(long silencedUntilMs, long nowMs)
        {
            return silencedUntilMs > nowMs;
        }

        /// <summary>
        /// True while a recent robbery latch blocks re-rolling or re-extorting this ped.
        /// </summary>
        public static bool IsRobberyLatchActive(long recentRobberyUntilMs, long nowMs)
        {
            return recentRobberyUntilMs > nowMs;
        }

        /// <summary>
        /// Picks the NPC's automatic response to the aim threat. Wounded civilians never fight;
        /// wounded cops stay under the police module's control, which only answers heavy weapons.
        /// </summary>
        public static ThreatResponse Decide(
            NpcSocioTier tier,
            WeaponThreat threat,
            float distanceMeters,
            bool isWounded,
            bool isCop)
        {
            ThreatResponse response = DecideBase(tier, threat, distanceMeters, isCop);

            // Wounded downgrade applies to civilians only. Cops remain under the police
            // module's control, so their heavy-weapon response is left untouched.
            if (isWounded && !isCop && response == ThreatResponse.Combat)
            {
                return ThreatResponse.Surrender;
            }

            return response;
        }

        private static ThreatResponse DecideBase(
            NpcSocioTier tier,
            WeaponThreat threat,
            float distanceMeters,
            bool isCop)
        {
            if (isCop)
            {
                return threat >= WeaponThreat.Submachine && distanceMeters <= CopCombatRangeMeters
                    ? ThreatResponse.Combat
                    : ThreatResponse.Ignore;
            }

            switch (threat)
            {
                case WeaponThreat.Unarmed:
                    return ThreatResponse.Ignore;

                case WeaponThreat.Melee:
                    return tier == NpcSocioTier.HostileGang && distanceMeters <= MeleeCombatRangeMeters
                        ? ThreatResponse.Combat
                        : ThreatResponse.Flee;

                case WeaponThreat.Pistol:
                    if (tier == NpcSocioTier.High || tier == NpcSocioTier.HostileGang)
                    {
                        return distanceMeters <= PistolCombatRangeMeters
                            ? ThreatResponse.Combat
                            : ThreatResponse.Surrender;
                    }

                    // Point-blank pistol aim still produces hands-up first; fleeing only comes
                    // from the sustained-aim escalation path.
                    return ThreatResponse.Surrender;

                case WeaponThreat.Submachine:
                    if (tier == NpcSocioTier.High || tier == NpcSocioTier.HostileGang)
                    {
                        return distanceMeters <= SubmachineCombatRangeMeters
                            ? ThreatResponse.Combat
                            : ThreatResponse.Surrender;
                    }

                    return ThreatResponse.Surrender;

                case WeaponThreat.LongGun:
                    return tier == NpcSocioTier.HostileGang
                        ? ThreatResponse.Combat
                        : ThreatResponse.Surrender;

                default:
                    return ThreatResponse.Ignore;
            }
        }
    }
}
