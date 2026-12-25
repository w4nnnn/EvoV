using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Survival;
using GTA;
using GTA.Math;
using GTA.UI;

namespace EvoV.AI
{
    public sealed partial class NpcBrainModule
    {
        private sealed class PatrolUnitTracker
        {
            public int UnitIndex;
            public int WaypointIndex = -1;
            public float TargetX;
            public float TargetY;
            public float TargetZ;
            public long LastDispatchedMs;
        }

        private sealed class PatrolCarUnit
        {
            public int CarHandle;
            public int DriverHandle;
            public int PassengerHandle;
            public PatrolCarPhase Phase;
            public float ParkX;
            public float ParkY;
            public float ParkZ;
            public float DespawnX;
            public float DespawnY;
            public float DespawnZ;
            public long LastTickMs;
            public long StartedMs;
            public float BestDistSq = -1f;
            public long LastProgressMs;
            public long ExitStartedMs;
            public int ApproachRetries;
            public bool DepartDriveDispatched;
        }

        private void BeginPatrolCarDeparture(long nowMs, Vector3 playerPos)
        {
            PatrolCarUnit unit = _patrolCarUnit;
            unit.DepartDriveDispatched = false;
            EvoVNatives.TaskEnterVehicle(unit.DriverHandle, unit.CarHandle, 8000, -1, 2.0f, 1);
            EvoVNatives.TaskEnterVehicle(unit.PassengerHandle, unit.CarHandle, 8000, 0, 2.0f, 1);

            float despawnX = playerPos.X + PatrolCarDespawnDistanceMeters;
            float despawnY = playerPos.Y;
            float despawnZ = playerPos.Z;
            if (EvoVNatives.TryGetClosestVehicleNode(despawnX, despawnY, despawnZ, out Vector3 despawnPos) ||
                EvoVNatives.TryGetSafeCoordForPed(despawnX, despawnY, despawnZ, out despawnPos))
            {
                despawnX = despawnPos.X;
                despawnY = despawnPos.Y;
                despawnZ = despawnPos.Z;
            }

            unit.DespawnX = despawnX;
            unit.DespawnY = despawnY;
            unit.DespawnZ = despawnZ;
            unit.Phase = PatrolCarPhase.Departing;
            unit.LastTickMs = nowMs;
        }

        private void UpdatePatrolCarDeparting(long nowMs, Vector3 playerPos)
        {
            PatrolCarUnit unit = _patrolCarUnit;
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                ReleaseSpawnedPatrolUnits();
                return;
            }

            bool driverBoarded = EvoVNatives.IsPedInVehicle(unit.DriverHandle, unit.CarHandle, false);
            bool passengerBoarded = EvoVNatives.IsPedInVehicle(unit.PassengerHandle, unit.CarHandle, false);
            if (driverBoarded && passengerBoarded)
            {
                if (!unit.DepartDriveDispatched)
                {
                    unit.DepartDriveDispatched = true;
                    EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);
                    EvoVNatives.TaskVehicleDriveToCoordLongrange(
                        unit.DriverHandle,
                        unit.CarHandle,
                        unit.DespawnX,
                        unit.DespawnY,
                        unit.DespawnZ,
                        PatrolCarDepartSpeed,
                        PatrolCarDrivingStyle,
                        PatrolCarParkRadius);
                }

                Vector3 carPos = car.Position;
                if (BoloPatrolPlanner.ShouldDespawnAfterDepart(
                        carPos.X,
                        carPos.Y,
                        unit.DespawnX,
                        unit.DespawnY,
                        unit.LastTickMs,
                        nowMs))
                {
                    ReleaseSpawnedPatrolUnits();
                }
            }
            else if (unit.LastTickMs > 0 && nowMs >= unit.LastTickMs &&
                     (nowMs - unit.LastTickMs) >= PatrolCarBoardTimeoutMs)
            {
                ReleaseSpawnedPatrolUnits();
            }
        }

        private bool IsPatrolCarUnitAlive(PatrolCarUnit unit)
        {
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists() || car.IsDead)
            {
                return false;
            }

            return IsPedHandleAlive(unit.DriverHandle) && IsPedHandleAlive(unit.PassengerHandle);
        }

    }
}
