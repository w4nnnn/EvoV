using System;

namespace EvoV.AI
{
    public enum RestrainAction
    {
        None = 0,
        Restrain = 1,
        Unrestrain = 2
    }

    /// <summary>
    /// Pure animation specs and eligibility predicates for restraining and releasing NPCs.
    /// Runtime-independent so all rules are unit-testable without GTA/SHVDN.
    /// </summary>
    public static class NpcRestrainSpec
    {
        public const float RestrainInteractRangeMeters = 2.0f;

        public const string PlayerCuffAnimDict = "mp_arrest_paired";
        public const string PlayerCuffAnimClip = "cop_p2_back_right";
        public const int PlayerCuffAnimFlag = 48; // UpperBodyOnly (16) | AllowRotation (32)
        public const int PlayerCuffAnimDurationMs = 1500;

        public const string NpcRestrainedAnimDict = "mp_arresting";
        public const string NpcRestrainedAnimClip = "idle";
        public const int NpcRestrainedAnimFlag = 49; // Loop (1) | UpperBodyOnly (16) | AllowRotation (32)
        public const float RestrainedAnimBlendIn = 8.0f;
        public const float RestrainedAnimBlendOut = -8.0f;
        public const long RestrainedWatchdogMs = 500;

        public const string PlayerUncuffAnimDict = "mp_arresting";
        public const string PlayerUncuffAnimClip = "a_uncuff";
        public const int PlayerUncuffAnimFlag = 48;
        public const int PlayerUncuffAnimDurationMs = 1500;

        public const uint WeaponUnarmedHash = 0xA2719263u;
        public const string RopeItemName = "rope";
        public const string HandcuffsItemName = "handcuffs";

        public static string SelectRestraintItem(int handcuffsCount, int ropeCount)
        {
            if (handcuffsCount > 0)
            {
                return HandcuffsItemName;
            }

            if (ropeCount > 0)
            {
                return RopeItemName;
            }

            return null;
        }

        public static string FormatRestraintItemLabel(string itemName)
        {
            if (string.Equals(itemName, HandcuffsItemName, StringComparison.OrdinalIgnoreCase))
            {
                return "Borgol";
            }

            if (string.Equals(itemName, RopeItemName, StringComparison.OrdinalIgnoreCase))
            {
                return "Tali";
            }

            return "Ikatan";
        }

        public static bool CanRestrain(
            NpcTrackedState state,
            float distanceMeters,
            float maxDistanceMeters = RestrainInteractRangeMeters)
        {
            if (state == null ||
                state.IsDeadOrInjured ||
                state.IsCop ||
                state.IsBeingCarried)
            {
                return false;
            }

            if (state.CurrentState == NpcBehaviorState.Restrained)
            {
                return false;
            }

            if (state.CurrentState != NpcBehaviorState.Surrendered && !state.IsWounded)
            {
                return false;
            }

            return IsWithinRange(distanceMeters, maxDistanceMeters);
        }

        public static bool CanUnrestrain(
            NpcTrackedState state,
            float distanceMeters,
            float maxDistanceMeters = RestrainInteractRangeMeters)
        {
            if (state == null ||
                state.IsDeadOrInjured ||
                state.IsBeingCarried)
            {
                return false;
            }

            if (state.CurrentState != NpcBehaviorState.Restrained)
            {
                return false;
            }

            return IsWithinRange(distanceMeters, maxDistanceMeters);
        }

        public static RestrainAction EvaluateAction(
            NpcTrackedState state,
            float distanceMeters,
            float maxDistanceMeters = RestrainInteractRangeMeters)
        {
            if (CanUnrestrain(state, distanceMeters, maxDistanceMeters))
            {
                return RestrainAction.Unrestrain;
            }

            if (CanRestrain(state, distanceMeters, maxDistanceMeters))
            {
                return RestrainAction.Restrain;
            }

            return RestrainAction.None;
        }

        private static bool IsWithinRange(float distanceMeters, float maxDistanceMeters)
        {
            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) || distanceMeters < 0f)
            {
                return false;
            }

            if (float.IsNaN(maxDistanceMeters) || float.IsInfinity(maxDistanceMeters) || maxDistanceMeters <= 0f)
            {
                return false;
            }

            return distanceMeters <= maxDistanceMeters;
        }
    }
}
