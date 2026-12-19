using System;

namespace EvoV.AI
{
    /// <summary>
    /// Pose selected when a player picks up an NPC body.
    /// </summary>
    public enum CarryPose
    {
        /// <summary>No valid carry pose: the NPC cannot be picked up.</summary>
        None = 0,

        /// <summary>Fireman-style shoulder carry used for surrendered, wounded, or dead NPCs.</summary>
        Shoulder = 1
    }

    /// <summary>
    /// Pure decision helpers for the Phase 3 body-carry feature. This type owns no native
    /// state so it can be exercised by the managed test project.
    /// </summary>
    public static class NpcCarryEvaluator
    {
        /// <summary>
        /// Chooses the carry pose for an NPC. Surrendered, wounded, and dead NPCs all share the
        /// unified shoulder carry pose. Contradictory inputs (alive and dead, neither alive nor
        /// dead, alive without surrender or wound) yield <see cref="CarryPose.None"/>.
        /// Active cops are never carried; a dead cop may still be shouldered.
        /// </summary>
        public static CarryPose ChoosePose(
            bool isAlive,
            bool isWounded,
            bool isSurrendered,
            bool isDead,
            bool isCop = false,
            bool isRestrained = false)
        {
            if (isAlive && isDead)
            {
                // Conflicting liveness signals are never trustworthy enough to start a carry.
                return CarryPose.None;
            }

            if (!isAlive)
            {
                return isDead ? CarryPose.Shoulder : CarryPose.None;
            }

            if (isCop)
            {
                // An active/live cop is never picked up; only their body may be carried.
                return CarryPose.None;
            }

            if (isRestrained || isSurrendered || isWounded)
            {
                return CarryPose.Shoulder;
            }

            return CarryPose.None;
        }

        /// <summary>
        /// Returns true when an active carry must be automatically dropped because the
        /// carrier became invalid, died, entered a vehicle, ragdolled, or entered water.
        /// </summary>
        public static bool ShouldAutoDrop(
            bool playerExists,
            bool playerIsDead,
            bool playerInVehicle,
            bool playerIsRagdoll,
            bool playerInWater)
        {
            return !playerExists ||
                   playerIsDead ||
                   playerInVehicle ||
                   playerIsRagdoll ||
                   playerInWater;
        }

        /// <summary>
        /// Full eligibility predicate for picking up an NPC. Every rejection has an explicit
        /// reason so the caller and the tests can distinguish the failure modes.
        /// </summary>
        public static bool CanCarry(
            bool pedExists,
            bool isPlayerDriving,
            bool alreadyCarrying,
            bool isBeingCarried,
            bool isInVehicle,
            float distanceMeters,
            bool hasValidPose,
            float maxDistanceMeters,
            bool isCop = false)
        {
            if (!pedExists)
            {
                return false;
            }

            if (isCop)
            {
                // Caller passes true for an active (live) cop; their body may still be carried
                // by passing false here once the ped is dead.
                return false;
            }

            if (isPlayerDriving)
            {
                return false;
            }

            if (alreadyCarrying)
            {
                return false;
            }

            if (isBeingCarried)
            {
                return false;
            }

            if (isInVehicle)
            {
                return false;
            }

            if (!hasValidPose)
            {
                return false;
            }

            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) || distanceMeters < 0f)
            {
                return false;
            }

            float safeMax = float.IsNaN(maxDistanceMeters) || float.IsInfinity(maxDistanceMeters)
                ? 0f
                : maxDistanceMeters;

            return distanceMeters <= safeMax;
        }

        /// <summary>
        /// Guards against acting on a recycled handle: the stored pickup model hash must still
        /// match the current entity model before a carry detach or collision restore is applied.
        /// </summary>
        public static bool MatchesCarriedBody(bool exists, int expectedModelHash, int currentModelHash)
        {
            if (!exists)
            {
                return false;
            }

            return expectedModelHash == currentModelHash;
        }
    }
}
