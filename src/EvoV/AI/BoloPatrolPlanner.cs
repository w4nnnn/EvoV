using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    public readonly struct PatrolWaypoint
    {
        public PatrolWaypoint(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public float X { get; }
        public float Y { get; }
        public float Z { get; }
    }

    /// <summary>
    /// Pure-C# LKP perimeter patrol planner rotating police units around active BOLO search areas.
    /// </summary>
    public static class BoloPatrolPlanner
    {
        public const float ArrivalRadiusMeters = 6.5f;
        public const long StallAdvanceMs = 8000;

        public static PatrolWaypoint ComputePatrolWaypoint(
            float lkpX,
            float lkpY,
            float lkpZ,
            int unitIndex,
            int waypointIndex)
        {
            int safeUnit = Math.Max(0, unitIndex);
            int safeStep = Math.Max(0, waypointIndex);

            if (safeStep == 0)
            {
                double initialAngle = safeUnit * Math.PI;
                const float initialRadius = 2.0f;
                return new PatrolWaypoint(
                    lkpX + (float)(Math.Cos(initialAngle) * initialRadius),
                    lkpY + (float)(Math.Sin(initialAngle) * initialRadius),
                    lkpZ);
            }

            float radius = 30.0f + ((safeUnit % 2) * 15.0f);
            double angle = (safeUnit * (Math.PI * 0.5)) + ((safeStep - 1) * (Math.PI / 3.0));
            return new PatrolWaypoint(
                lkpX + (float)(Math.Cos(angle) * radius),
                lkpY + (float)(Math.Sin(angle) * radius),
                lkpZ);
        }

        public static PatrolWaypoint ComputeRadiusPatrolWaypoint(
            float centerX,
            float centerY,
            float centerZ,
            float radius,
            int index)
        {
            int safeIndex = Math.Max(0, index);
            double angle = safeIndex * (Math.PI * 2.0 / 8.0);
            float safeRadius = radius <= 0f ? 45.0f : radius;
            return new PatrolWaypoint(
                centerX + (float)(Math.Cos(angle) * safeRadius),
                centerY + (float)(Math.Sin(angle) * safeRadius),
                centerZ);
        }

        public static PatrolWaypoint ComputeSectorPatrolWaypoint(
            float centerX,
            float centerY,
            float centerZ,
            float radius,
            int sectorIndex,
            int sectorCount,
            int waypointIndex,
            int waypointsPerSector)
        {
            int safeSectorCount = sectorCount <= 0 ? 1 : sectorCount;
            int safeSteps = waypointsPerSector <= 0 ? 1 : waypointsPerSector;
            int safeSector = ((sectorIndex % safeSectorCount) + safeSectorCount) % safeSectorCount;
            int safeStep = ((waypointIndex % safeSteps) + safeSteps) % safeSteps;

            double angle = (safeSector + (safeStep / (double)safeSteps)) * (Math.PI * 2.0 / safeSectorCount);
            float safeRadius = radius <= 0f ? 45.0f : radius;
            return new PatrolWaypoint(
                centerX + (float)(Math.Cos(angle) * safeRadius),
                centerY + (float)(Math.Sin(angle) * safeRadius),
                centerZ);
        }

        public static bool ShouldAdvanceWaypoint(
            float copX,
            float copY,
            float targetX,
            float targetY,
            long lastDispatchedMs,
            long nowMs)
        {
            if (lastDispatchedMs <= 0 || (nowMs >= lastDispatchedMs && (nowMs - lastDispatchedMs) >= StallAdvanceMs))
            {
                return true;
            }

            float dx = copX - targetX;
            float dy = copY - targetY;
            return (dx * dx + dy * dy) <= (ArrivalRadiusMeters * ArrivalRadiusMeters);
        }

        public const float SceneArrivalRadiusMeters = 5.0f;
        public const float SceneStallCenterFallbackRadiusMeters = 15.0f;
        public const long ApproachStallMs = 10000;
        public const long ApproachMaxDurationMs = 30000;
        public const float ApproachProgressMinMeters = 2.0f;

        public const float DpoCarArrivalRadiusMeters = 18.0f;
        public const long DpoCarStallAdvanceMs = 25000;

        public const float DepartDespawnRadiusMeters = 8.0f;
        public const long DepartStallMs = 12000;

        public static bool ShouldAdvanceDpoCarWaypoint(
            float carX,
            float carY,
            float targetX,
            float targetY,
            long lastDispatchedMs,
            long nowMs)
        {
            if (lastDispatchedMs <= 0 || (nowMs >= lastDispatchedMs && (nowMs - lastDispatchedMs) >= DpoCarStallAdvanceMs))
            {
                return true;
            }

            float dx = carX - targetX;
            float dy = carY - targetY;
            return (dx * dx + dy * dy) <= (DpoCarArrivalRadiusMeters * DpoCarArrivalRadiusMeters);
        }

        public static bool ShouldArriveAtSceneWithProgress(
            float carX,
            float carY,
            float parkX,
            float parkY,
            ref float bestDistSq,
            ref long lastProgressMs,
            long startedMs,
            long nowMs)
        {
            return EvaluateApproachCore(
                carX,
                carY,
                parkX,
                parkY,
                ref bestDistSq,
                ref lastProgressMs,
                startedMs,
                nowMs,
                allowFarStallArrival: true) == ApproachOutcome.ArrivedAtCenter;
        }

        public static ApproachOutcome EvaluateApproach(
            float carX,
            float carY,
            float parkX,
            float parkY,
            ref float bestDistSq,
            ref long lastProgressMs,
            long startedMs,
            long nowMs)
        {
            return EvaluateApproachCore(
                carX,
                carY,
                parkX,
                parkY,
                ref bestDistSq,
                ref lastProgressMs,
                startedMs,
                nowMs,
                allowFarStallArrival: false);
        }

        private static ApproachOutcome EvaluateApproachCore(
            float carX,
            float carY,
            float parkX,
            float parkY,
            ref float bestDistSq,
            ref long lastProgressMs,
            long startedMs,
            long nowMs,
            bool allowFarStallArrival)
        {
            float dx = carX - parkX;
            float dy = carY - parkY;
            float distSq = (dx * dx) + (dy * dy);
            if (distSq <= (SceneArrivalRadiusMeters * SceneArrivalRadiusMeters))
            {
                return ApproachOutcome.ArrivedAtCenter;
            }

            if (lastProgressMs <= 0 || bestDistSq < 0f)
            {
                bestDistSq = distSq;
                lastProgressMs = nowMs;
                return ApproachOutcome.KeepDriving;
            }

            double bestDist = Math.Sqrt(bestDistSq);
            double curDist = Math.Sqrt(distSq);
            if ((bestDist - curDist) >= ApproachProgressMinMeters)
            {
                bestDistSq = distSq;
                lastProgressMs = nowMs;
            }

            bool maxElapsed = startedMs > 0 && nowMs >= startedMs && (nowMs - startedMs) >= ApproachMaxDurationMs;
            bool stalled = nowMs >= lastProgressMs && (nowMs - lastProgressMs) >= ApproachStallMs;
            if (!maxElapsed && !stalled)
            {
                return ApproachOutcome.KeepDriving;
            }

            if (allowFarStallArrival ||
                distSq <= (SceneStallCenterFallbackRadiusMeters * SceneStallCenterFallbackRadiusMeters))
            {
                return ApproachOutcome.ArrivedAtCenter;
            }

            return ApproachOutcome.StalledFar;
        }

        public static PatrolCarPhase ResolveRelocatePhase(PatrolCarPhase currentPhase, bool driverInCar, bool passengerInCar)
        {
            if (currentPhase == PatrolCarPhase.Departing)
            {
                return PatrolCarPhase.Departing;
            }

            if (currentPhase == PatrolCarPhase.Approaching || driverInCar)
            {
                return PatrolCarPhase.Approaching;
            }

            if (passengerInCar)
            {
                return PatrolCarPhase.Exiting;
            }

            return currentPhase;
        }

        public static bool IsWithinArrivalRadius(float carX, float carY, float parkX, float parkY)
        {
            float dx = carX - parkX;
            float dy = carY - parkY;
            return (dx * dx + dy * dy) <= (SceneArrivalRadiusMeters * SceneArrivalRadiusMeters);
        }

        public static bool ShouldArriveAtScene(
            float carX,
            float carY,
            float parkX,
            float parkY,
            long lastDispatchedMs,
            long nowMs)
        {
            if (lastDispatchedMs <= 0 || (nowMs >= lastDispatchedMs && (nowMs - lastDispatchedMs) >= ApproachStallMs))
            {
                return true;
            }

            float dx = carX - parkX;
            float dy = carY - parkY;
            return (dx * dx + dy * dy) <= (SceneArrivalRadiusMeters * SceneArrivalRadiusMeters);
        }

        public const float CloseProximityBypassMeters = 3.5f;
        public const float MinVisionConeDot = 0.50f;
        public const float ImmediateSightDistanceMeters = 6.0f;
        public const float MediumSightDistanceMeters = 16.0f;
        public const long MediumSightConfirmationMs = 600;
        public const long FarSightConfirmationMs = 900;

        public static bool IsWithinVisionCone(
            float forwardX,
            float forwardY,
            float toTargetX,
            float toTargetY,
            float distanceMeters)
        {
            if (distanceMeters <= CloseProximityBypassMeters)
            {
                return true;
            }

            float fwdLenSq = (forwardX * forwardX) + (forwardY * forwardY);
            float tgtLenSq = (toTargetX * toTargetX) + (toTargetY * toTargetY);
            if (fwdLenSq <= 1e-6f || tgtLenSq <= 1e-6f)
            {
                return false;
            }

            float invProd = 1.0f / (float)Math.Sqrt(fwdLenSq * tgtLenSq);
            float dot = ((forwardX * toTargetX) + (forwardY * toTargetY)) * invProd;
            return dot >= MinVisionConeDot;
        }

        public static bool UpdateCopSightingStreak(
            bool hasClearLos,
            float distanceMeters,
            bool holdingFirearm,
            bool fastEscalation,
            ref long firstSeenMs,
            long nowMs)
        {
            if (!hasClearLos)
            {
                firstSeenMs = 0;
                return false;
            }

            long requiredMs;
            if (distanceMeters <= ImmediateSightDistanceMeters ||
                (holdingFirearm && distanceMeters <= CrimeWitnessAndBoloEngine.OpenWeaponImmediateIdMeters))
            {
                requiredMs = 0;
            }
            else if (distanceMeters <= MediumSightDistanceMeters || fastEscalation)
            {
                requiredMs = MediumSightConfirmationMs;
            }
            else
            {
                requiredMs = FarSightConfirmationMs;
            }

            if (firstSeenMs <= 0)
            {
                firstSeenMs = nowMs;
            }

            return nowMs >= firstSeenMs && (nowMs - firstSeenMs) >= requiredMs;
        }

        public static bool ShouldUseLivePursuitTracking(int vanillaWantedLevel, bool starsGreyedOut)
        {
            return vanillaWantedLevel > 0 && !starsGreyedOut;
        }

        public static bool ShouldDespawnAfterDepart(
            float carX,
            float carY,
            float despawnX,
            float despawnY,
            long departedMs,
            long nowMs)
        {
            if (departedMs <= 0 || (nowMs >= departedMs && (nowMs - departedMs) >= DepartStallMs))
            {
                return true;
            }

            float dx = carX - despawnX;
            float dy = carY - despawnY;
            return (dx * dx + dy * dy) <= (DepartDespawnRadiusMeters * DepartDespawnRadiusMeters);
        }
    }
}
