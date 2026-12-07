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

    public enum DpoCarStepAction
    {
        KeepDriving = 0,
        ReissueTask = 1,
        AdvanceWaypoint = 2
    }

    /// <summary>
    /// Pure-C# LKP perimeter patrol planner rotating police units around active BOLO search areas.
    /// </summary>
    public static class BoloPatrolPlanner
    {
        public const float ArrivalRadiusMeters = 6.5f;
        public const long StallAdvanceMs = 8000;

        public const float MaxPredictionWindowSeconds = 14.0f;
        public const float CarLeadSpeedFactor = 0.75f;
        public const float MinCarLeadSpeedMps = 12.0f;
        public const float MaxCarLeadSpeedMps = 28.0f;
        public const float MaxCarLeadMeters = 160.0f;
        public const float FootLeadSpeedFactor = 0.85f;
        public const float MinFootLeadSpeedMps = 2.4f;
        public const float MaxFootLeadSpeedMps = 6.0f;
        public const float MaxFootLeadMeters = 45.0f;

        private static readonly float[] FanAngleDegrees = { 0f, 35f, -35f, 70f, -70f, 115f, -115f, 180f };
        private static readonly float[] StationaryCarSweepRadii = { 18f, 35f, 55f };
        private static readonly float[] StationaryFootSweepRadii = { 10f, 22f, 36f };

        private static bool TryNormalizeDirection(float dx, float dy, out float nx, out float ny)
        {
            float lenSq = (dx * dx) + (dy * dy);
            if (lenSq <= 0.25f)
            {
                nx = 0f;
                ny = 0f;
                return false;
            }

            float invLen = 1.0f / (float)Math.Sqrt(lenSq);
            nx = dx * invLen;
            ny = dy * invLen;
            return true;
        }

        public static PatrolWaypoint ComputePredictedEvasionAnchor(
            float lastSeenX,
            float lastSeenY,
            float lastSeenZ,
            float dirX,
            float dirY,
            float speedMps,
            bool inVehicle,
            float elapsedSeconds)
        {
            if (!TryNormalizeDirection(dirX, dirY, out float nx, out float ny))
            {
                return new PatrolWaypoint(lastSeenX, lastSeenY, lastSeenZ);
            }

            float clampedSec = Math.Max(0f, Math.Min(elapsedSeconds, MaxPredictionWindowSeconds));
            float speedFactor = inVehicle ? CarLeadSpeedFactor : FootLeadSpeedFactor;
            float minSpeed = inVehicle ? MinCarLeadSpeedMps : MinFootLeadSpeedMps;
            float maxSpeed = inVehicle ? MaxCarLeadSpeedMps : MaxFootLeadSpeedMps;
            float maxLead = inVehicle ? MaxCarLeadMeters : MaxFootLeadMeters;

            float effectiveSpeed = Math.Max(minSpeed, Math.Min(speedMps * speedFactor, maxSpeed));
            float lead = Math.Max(0f, Math.Min(effectiveSpeed * clampedSec, maxLead));
            return new PatrolWaypoint(lastSeenX + (nx * lead), lastSeenY + (ny * lead), lastSeenZ);
        }

        public static PatrolWaypoint ComputeEvasionSearchWaypoint(
            float lastSeenX,
            float lastSeenY,
            float lastSeenZ,
            float dirX,
            float dirY,
            float speedMps,
            bool inVehicle,
            float elapsedSeconds,
            int waypointIndex)
        {
            int safeStep = Math.Max(0, waypointIndex);
            PatrolWaypoint anchor = ComputePredictedEvasionAnchor(
                lastSeenX, lastSeenY, lastSeenZ, dirX, dirY, speedMps, inVehicle, elapsedSeconds);

            if (!TryNormalizeDirection(dirX, dirY, out float nx, out float ny))
            {
                float[] radii = inVehicle ? StationaryCarSweepRadii : StationaryFootSweepRadii;
                int ring = Math.Min(radii.Length - 1, safeStep / 6);
                int slot = safeStep % 6;
                double spiralAngle = (slot * 60.0 + ring * 30.0) * (Math.PI / 180.0);
                return new PatrolWaypoint(
                    lastSeenX + (float)(Math.Cos(spiralAngle) * radii[ring]),
                    lastSeenY + (float)(Math.Sin(spiralAngle) * radii[ring]),
                    lastSeenZ);
            }

            if (safeStep == 0)
            {
                return anchor;
            }

            int cycle = (safeStep - 1) / FanAngleDegrees.Length;
            int fanIndex = (safeStep - 1) % FanAngleDegrees.Length;
            float baseSpread = inVehicle ? 32f : 16f;
            float spreadPerCycle = inVehicle ? 20f : 10f;
            float maxSpread = inVehicle ? 90f : 45f;
            float spread = Math.Min(maxSpread, baseSpread + (cycle * spreadPerCycle));

            double rotatedRad = FanAngleDegrees[fanIndex] * (Math.PI / 180.0);
            float rotX = (float)((nx * Math.Cos(rotatedRad)) - (ny * Math.Sin(rotatedRad)));
            float rotY = (float)((nx * Math.Sin(rotatedRad)) + (ny * Math.Cos(rotatedRad)));
            return new PatrolWaypoint(
                anchor.X + (rotX * spread),
                anchor.Y + (rotY * spread),
                anchor.Z);
        }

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
        public const long DpoCarStuckReissueMs = 4500;
        public const float DpoCarProgressMinMeters = 2.5f;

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

        public static DpoCarStepAction EvaluateDpoCarStep(
            float carX,
            float carY,
            float targetX,
            float targetY,
            long lastDispatchedMs,
            ref float bestDistSq,
            ref long lastProgressMs,
            long nowMs)
        {
            if (ShouldAdvanceDpoCarWaypoint(carX, carY, targetX, targetY, lastDispatchedMs, nowMs))
            {
                bestDistSq = -1f;
                lastProgressMs = nowMs;
                return DpoCarStepAction.AdvanceWaypoint;
            }

            float dx = carX - targetX;
            float dy = carY - targetY;
            float distSq = (dx * dx) + (dy * dy);

            if (bestDistSq < 0f || ((float)Math.Sqrt(bestDistSq) - (float)Math.Sqrt(distSq)) >= DpoCarProgressMinMeters)
            {
                bestDistSq = distSq;
                lastProgressMs = nowMs;
                return DpoCarStepAction.KeepDriving;
            }

            if (lastProgressMs <= 0)
            {
                lastProgressMs = nowMs;
                return DpoCarStepAction.KeepDriving;
            }

            if (nowMs >= lastProgressMs && (nowMs - lastProgressMs) >= DpoCarStuckReissueMs)
            {
                lastProgressMs = nowMs;
                return DpoCarStepAction.ReissueTask;
            }

            return DpoCarStepAction.KeepDriving;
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
            // EvaluateApproach keeps driving past ApproachMaxDurationMs while still making progress;
            // only ShouldArriveAtSceneWithProgress treats the cap as an arrival.
            if (!stalled && (!maxElapsed || !allowFarStallArrival))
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
        public const float InVehicleWitnessMinVisionConeDot = -0.15f;
        public const float ImmediateSightDistanceMeters = 6.0f;
        public const float MediumSightDistanceMeters = 16.0f;
        public const long MediumSightConfirmationMs = 600;
        public const long FarSightConfirmationMs = 900;

        public static bool IsWithinVisionCone(
            float forwardX,
            float forwardY,
            float toTargetX,
            float toTargetY,
            float distanceMeters,
            float minDot = MinVisionConeDot)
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
            return dot >= minDot;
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
