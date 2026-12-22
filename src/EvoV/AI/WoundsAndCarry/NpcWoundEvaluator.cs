using System;

namespace EvoV.AI
{
    /// <summary>
    /// Pure decision helpers for the ambient NPC wounded/limping state. This type owns no
    /// native state so it can be exercised by the managed test project.
    /// </summary>
    public static class NpcWoundEvaluator
    {
        // Verified against context/scripthookvdotnet/source/scripting_v2/GTA/Entities/Peds/Bone.cs
        // (eAnimBoneTag values).
        public const int SkelLThigh = 58271;   // SKEL_L_Thigh (0xE39F)
        public const int SkelRThigh = 51826;   // SKEL_R_Thigh (0xCA72)
        public const int SkelLCalf = 63931;    // SKEL_L_Calf (0xF9BB)
        public const int SkelRCalf = 36864;    // SKEL_R_Calf (0x9000)
        public const int SkelLFoot = 14201;    // SKEL_L_Foot (0x3779)
        public const int SkelRFoot = 52301;    // SKEL_R_Foot (0xCC4D)
        public const int SkelLUpperArm = 45509; // SKEL_L_UpperArm (0xB1C5)
        public const int SkelRUpperArm = 40269; // SKEL_R_UpperArm (0x9D4D)
        public const int SkelLForearm = 61163;  // SKEL_L_Forearm (0xEEEB)
        public const int SkelRForearm = 28252;  // SKEL_R_Forearm (0x6E5C)
        public const int SkelLHand = 18905;     // SKEL_L_Hand (0x49D9)
        public const int SkelRHand = 57005;     // SKEL_R_Hand (0xDEAD)

        // Not present in the bundled bone table. Kept for parity with the legacy arm-bone
        // list; the evaluator still falls back to the health-fraction rule for non-limb hits.
        public const int UnverifiedArmBoneA = 49681;
        public const int UnverifiedArmBoneB = 54187;

        private static readonly int[] LimbBoneTags =
        {
            SkelLThigh,
            SkelRThigh,
            SkelLCalf,
            SkelRCalf,
            SkelLFoot,
            SkelRFoot,
            SkelLUpperArm,
            SkelRUpperArm,
            SkelLForearm,
            SkelRForearm,
            SkelLHand,
            SkelRHand,
            UnverifiedArmBoneA,
            UnverifiedArmBoneB
        };

        /// <summary>
        /// Returns true when the supplied eAnimBoneTag belongs to a leg or arm bone.
        /// Bone tag 0 (no last damage bone) never counts as a limb.
        /// </summary>
        public static bool IsLimbBone(int boneTag)
        {            if (boneTag == 0)
            {
                return false;
            }

            for (int i = 0; i < LimbBoneTags.Length; i++)
            {
                if (LimbBoneTags[i] == boneTag)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Decides whether an NPC should enter the wounded state. Only living, non-cop NPCs
        /// that are not already wounded can transition. A low health fraction or a fresh
        /// limb hit qualifies.
        /// </summary>
        public static bool ShouldBecomeWounded(
            bool alive,
            bool isCop,
            float healthFraction,
            int lastDamageBone,
            bool alreadyWounded,
            float woundedHealthFloor)
        {
            if (!alive || isCop || alreadyWounded)
            {
                return false;
            }

            float safeFloor = SanitizeFraction(woundedHealthFloor);
            float safeFraction = float.IsNaN(healthFraction) || float.IsInfinity(healthFraction)
                ? 1f
                : healthFraction;

            if (safeFraction <= safeFloor)
            {
                return true;
            }

            return IsLimbBone(lastDamageBone);
        }

        /// <summary>
        /// Returns true while the NPC's health remains at or below the wounded floor, so
        /// healing the NPC above the floor releases the wounded state.
        /// </summary>
        public static bool ShouldStayWounded(float healthFraction, float woundedHealthFloor)
        {
            float safeFloor = SanitizeFraction(woundedHealthFloor);
            float safeFraction = float.IsNaN(healthFraction) || float.IsInfinity(healthFraction)
                ? 1f
                : healthFraction;

            return safeFraction <= safeFloor;
        }

        /// <summary>GTA V peds die at health &lt;= 100; living HP spans 101..MaxHealth.</summary>
        public const int PedDeadHealth = 100;

        /// <summary>
        /// Normalizes GTA V ped health onto 0..1 using <see cref="PedDeadHealth"/> (100) as dead.
        /// </summary>
        public static float NormalizeHealthFraction(int currentHealth, int maxHealth)
        {
            int livingMax = maxHealth - PedDeadHealth;
            if (livingMax <= 0)
            {
                return currentHealth > PedDeadHealth ? 1f : 0f;
            }

            if (currentHealth <= PedDeadHealth)
            {
                return 0f;
            }

            if (currentHealth >= maxHealth)
            {
                return 1f;
            }

            return (currentHealth - PedDeadHealth) / (float)livingMax;
        }

        /// <summary>
        /// Clamps a wounded NPC's health to the configured living-HP floor above
        /// <see cref="PedDeadHealth"/> (100), so bleeding can never kill the ped.
        /// </summary>
        public static float ClampWoundedHealth(float currentHealth, float maxHealth, float woundedHealthFloor)
        {
            float minAlive = PedDeadHealth + 1f;
            float safeMax = float.IsNaN(maxHealth) || float.IsInfinity(maxHealth) || maxHealth < minAlive
                ? minAlive
                : maxHealth;

            float livingMax = safeMax - PedDeadHealth;
            float floor = PedDeadHealth + (float)Math.Ceiling(livingMax * SanitizeFraction(woundedHealthFloor));
            if (floor < minAlive)
            {
                floor = minAlive;
            }

            if (floor > safeMax)
            {
                floor = safeMax;
            }

            float safeCurrent = float.IsNaN(currentHealth) || float.IsInfinity(currentHealth)
                ? floor
                : currentHealth;

            if (safeCurrent < floor)
            {
                return floor;
            }

            return safeCurrent > safeMax ? safeMax : safeCurrent;
        }

        /// <summary>
        /// Guards against acting on a recycled handle: the stored wounded model hash must still
        /// match the current entity model before clipset/max-health teardown is applied.
        /// </summary>
        public static bool MatchesWoundedPed(bool exists, int expectedModelHash, int currentModelHash)
        {
            if (!exists)
            {
                return false;
            }

            return expectedModelHash == currentModelHash;
        }

        /// <summary>
        /// True when a wound-native handle was applied but the NPC is no longer tracked, so
        /// the module must run full teardown (clipset, move rate, blocking, health).
        /// </summary>
        public static bool ShouldTeardownWounded(bool woundsApplied, bool stillTracked)
        {
            return woundsApplied && !stillTracked;
        }

        /// <summary>
        /// Widened damage-drop entry: a health drop that lands at or below the floor wounds
        /// the ped even when the engine reports no limb bone (graze-entry keeps the limb rule).
        /// </summary>
        public static bool ShouldEnterWoundedOnHealthDrop(
            bool healthDropped,
            float healthFraction,
            float woundedHealthFloor)
        {
            if (!healthDropped)
            {
                return false;
            }

            return ShouldStayWounded(healthFraction, woundedHealthFloor);
        }

        /// <summary>
        /// True only when a surrender clip must be re-fired: it is not already playing and
        /// the watchdog interval has elapsed since the last fire.
        /// </summary>
        public static bool ShouldRefireSurrenderAnim(bool isPlaying, long lastMs, long nowMs, long watchdogMs)
        {
            if (isPlaying)
            {
                return false;
            }

            return nowMs - lastMs >= watchdogMs;
        }

        /// <summary>
        /// Computes the wounded entry health: max(livingFloor, 25) above <see cref="PedDeadHealth"/> (100),
        /// capped to max health. Entry lifts a near-death ped into the living wounded window instead of dying.
        /// </summary>
        public static int GetWoundedEntryHealth(int currentHealth, int maxHealth, float woundedHealthFloor)
        {
            int minAlive = PedDeadHealth + 1;
            int safeMax = maxHealth < minAlive ? minAlive : maxHealth;
            int livingMax = safeMax - PedDeadHealth;
            float fraction = SanitizeFraction(woundedHealthFloor);
            int floor = PedDeadHealth + (int)Math.Ceiling(livingMax * fraction);
            if (floor < minAlive)
            {
                floor = minAlive;
            }

            int minEntry = PedDeadHealth + 25;
            int pin = floor < minEntry ? minEntry : floor;
            return pin > safeMax ? safeMax : pin;
        }

        /// <summary>
        /// Final health written on wound entry: a near-death ped is lifted to at least 25 living hp
        /// (125 raw hp), a healthy ped is never pushed down, and the result is capped at max health.
        /// </summary>
        public static int GetWoundedEntryWriteHealth(int currentHealth, int maxHealth, float woundedHealthFloor)
        {
            int minAlive = PedDeadHealth + 1;
            int pinHealth = GetWoundedEntryHealth(currentHealth, maxHealth, woundedHealthFloor);
            int safeMax = maxHealth < minAlive ? minAlive : maxHealth;
            return Math.Min(safeMax, Math.Max(currentHealth, pinHealth));
        }

        /// <summary>
        /// Scales current living health above <see cref="PedDeadHealth"/> (100) by the same ratio
        /// as a max-health change. A ped at full health stays full; a damaged ped keeps its exact
        /// living-HP fraction instead of gaining free health.
        /// </summary>
        public static int ScaleHealth(int currentHealth, int currentMaxHealth, int targetMaxHealth)
        {
            int minAlive = PedDeadHealth + 1;
            int targetMax = targetMaxHealth < minAlive ? minAlive : targetMaxHealth;
            int targetLivingMax = targetMax - PedDeadHealth;
            int currentLivingMax = currentMaxHealth - PedDeadHealth;
            if (currentLivingMax <= 0)
            {
                return targetMax;
            }

            if (currentHealth <= PedDeadHealth)
            {
                return minAlive;
            }

            double ratio = (currentHealth - PedDeadHealth) / (double)currentLivingMax;
            if (ratio < 0d)
            {
                ratio = 0d;
            }
            else if (ratio > 1d)
            {
                ratio = 1d;
            }

            int scaled = PedDeadHealth + (int)Math.Round(targetLivingMax * ratio);
            if (scaled < minAlive)
            {
                return minAlive;
            }

            return scaled > targetMax ? targetMax : scaled;
        }

        private static float SanitizeFraction(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return 0.1f;
            }

            if (value < 0f)
            {
                return 0f;
            }

            return value > 1f ? 1f : value;
        }
    }
}
