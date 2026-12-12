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

        /// <summary>Fireman-style shoulder carry used for live, surrendered or wounded NPCs.</summary>
        Shoulder = 1,

        /// <summary>One-arm drag used for dead bodies.</summary>
        Drag = 2
    }

    /// <summary>
    /// Pure decision helpers for the Phase 3 body-carry feature. This type owns no native
    /// state so it can be exercised by the managed test project.
    /// </summary>
    public static class NpcCarryEvaluator
    {
        /// <summary>
        /// Chooses the carry pose for an NPC. Live NPCs are shouldered while surrendered or
        /// wounded; dead NPCs are dragged. Contradictory inputs (alive and dead, dead but not
        /// flagged dead, alive but neither surrendered nor wounded) yield <see cref="CarryPose.None"/>.
        /// </summary>
        public static CarryPose ChoosePose(bool isAlive, bool isWounded, bool isSurrendered, bool isDead)
        {
            if (isAlive && isDead)
            {
                // Conflicting liveness signals are never trustworthy enough to start a carry.
                return CarryPose.None;
            }

            if (!isAlive)
            {
                return isDead ? CarryPose.Drag : CarryPose.None;
            }

            if (isSurrendered || isWounded)
            {
                return CarryPose.Shoulder;
            }

            return CarryPose.None;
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
            float maxDistanceMeters)
        {
            if (!pedExists)
            {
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
    }
}
