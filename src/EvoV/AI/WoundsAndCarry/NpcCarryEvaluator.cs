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
    /// Closest vehicle access point within 1.2m of the player while carrying a body.
    /// Mutually exclusive: only the single closest access point is offered.
    /// </summary>
    public enum CarryVehicleTargetKind
    {
        None = 0,
        Trunk = 1,
        PassengerSeat = 2
    }

    /// <summary>
    /// Action entries shown inside the contextual Carry / Vehicle Trunk floating menu.
    /// </summary>
    public enum CarryActionType
    {
        None = 0,
        DropBody = 1,
        PutInTrunk = 2,
        PutInPassengerSeat = 3,
        ToggleTrunk = 4,
        TakeFromTrunk = 5
    }

    public readonly struct CarryActionOption
    {
        public CarryActionOption(CarryActionType action, string title, string subtitle, bool isWarning = false)
        {
            Action = action;
            Title = title ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
            IsWarning = isWarning;
        }

        public CarryActionType Action { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public bool IsWarning { get; }
    }

    /// <summary>
    /// Pure decision helpers for the Phase 3 body-carry feature. This type owns no native
    /// state so it can be exercised by the managed test project.
    /// </summary>
    public static class NpcCarryEvaluator
    {
        public const float VehicleAccessRangeMeters = 1.2f;

        /// <summary>
        /// Resolves the single closest vehicle access point within <paramref name="maxDistanceMeters"/>.
        /// If the player is closer to a passenger door, only PassengerSeat is returned; if closer to
        /// the trunk (or tied), only Trunk is returned.
        /// </summary>
        public static CarryVehicleTargetKind ResolveClosestVehicleTarget(
            bool hasValidTrunk,
            float trunkDistanceMeters,
            bool hasValidPassengerDoor,
            float passengerDistanceMeters,
            float maxDistanceMeters = VehicleAccessRangeMeters)
        {
            float safeMax = float.IsNaN(maxDistanceMeters) || float.IsInfinity(maxDistanceMeters) || maxDistanceMeters <= 0f
                ? VehicleAccessRangeMeters
                : maxDistanceMeters;

            bool trunkOk = hasValidTrunk &&
                           !float.IsNaN(trunkDistanceMeters) &&
                           !float.IsInfinity(trunkDistanceMeters) &&
                           trunkDistanceMeters >= 0f &&
                           trunkDistanceMeters <= safeMax;

            bool passengerOk = hasValidPassengerDoor &&
                               !float.IsNaN(passengerDistanceMeters) &&
                               !float.IsInfinity(passengerDistanceMeters) &&
                               passengerDistanceMeters >= 0f &&
                               passengerDistanceMeters <= safeMax;

            if (trunkOk && passengerOk)
            {
                return passengerDistanceMeters < trunkDistanceMeters
                    ? CarryVehicleTargetKind.PassengerSeat
                    : CarryVehicleTargetKind.Trunk;
            }

            if (trunkOk)
            {
                return CarryVehicleTargetKind.Trunk;
            }

            if (passengerOk)
            {
                return CarryVehicleTargetKind.PassengerSeat;
            }

            return CarryVehicleTargetKind.None;
        }

        /// <summary>
        /// Builds the contextual action list shown when pressing [E] while carrying a body.
        /// </summary>
        public static CarryActionOption[] BuildCarryMenuOptions(
            CarryVehicleTargetKind closestTarget,
            bool trunkIsOpen,
            bool trunkHasBody)
        {
            var options = new System.Collections.Generic.List<CarryActionOption>(3)
            {
                new CarryActionOption(
                    CarryActionType.DropBody,
                    "Turunkan",
                    string.Empty,
                    isWarning: true)
            };

            if (closestTarget == CarryVehicleTargetKind.Trunk)
            {
                if (!trunkHasBody)
                {
                    options.Add(new CarryActionOption(
                        CarryActionType.PutInTrunk,
                        "Ke Bagasi",
                        string.Empty));
                }

                options.Add(new CarryActionOption(
                    CarryActionType.ToggleTrunk,
                    trunkIsOpen ? "Tutup Bagasi" : "Buka Bagasi",
                    string.Empty));
            }
            else if (closestTarget == CarryVehicleTargetKind.PassengerSeat)
            {
                options.Add(new CarryActionOption(
                    CarryActionType.PutInPassengerSeat,
                    "Ke Kursi",
                    string.Empty));
            }

            return options.ToArray();
        }

        /// <summary>
        /// Builds the contextual action list shown when pressing [E] near a vehicle trunk
        /// while not carrying a body.
        /// </summary>
        public static CarryActionOption[] BuildTrunkMenuOptions(bool trunkIsOpen, bool trunkHasBody)
        {
            var options = new System.Collections.Generic.List<CarryActionOption>(2);
            if (trunkHasBody)
            {
                options.Add(new CarryActionOption(
                    CarryActionType.TakeFromTrunk,
                    "Keluarkan",
                    string.Empty,
                    isWarning: true));
            }

            options.Add(new CarryActionOption(
                CarryActionType.ToggleTrunk,
                trunkIsOpen ? "Tutup Bagasi" : "Buka Bagasi",
                string.Empty));

            return options.ToArray();
        }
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
