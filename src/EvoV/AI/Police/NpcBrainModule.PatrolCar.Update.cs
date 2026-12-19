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
        private void UpdatePatrolCarApproaching(long nowMs)
        {
            PatrolCarUnit unit = _patrolCarUnit;
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                return;
            }

            Vector3 carPos = car.Position;
            if (unit.StartedMs <= 0)
            {
                unit.StartedMs = nowMs;
            }

            ApproachOutcome outcome = BoloPatrolPlanner.EvaluateApproach(
                carPos.X,
                carPos.Y,
                unit.ParkX,
                unit.ParkY,
                ref unit.BestDistSq,
                ref unit.LastProgressMs,
                unit.StartedMs,
                nowMs);

            if (outcome == ApproachOutcome.KeepDriving)
            {
                return;
            }

            if (outcome == ApproachOutcome.StalledFar)
            {
                if (unit.ApproachRetries < MaxApproachRetries)
                {
                    unit.ApproachRetries++;
                    unit.LastProgressMs = nowMs;
                    unit.BestDistSq = -1f;
                    EvoVNatives.TaskVehicleDriveToCoordLongrange(
                        unit.DriverHandle,
                        unit.CarHandle,
                        unit.ParkX,
                        unit.ParkY,
                        unit.ParkZ,
                        PatrolCarApproachSpeed,
                        PursuitDrivingStyle,
                        PatrolCarParkRadius);
                    EvoVNatives.SetDriveTaskMaxCruiseSpeed(unit.DriverHandle, PatrolCarApproachSpeed, true);
                    EvoVNatives.RequestPathNodesInAreaThisFrame(
                        unit.ParkX - 150f, unit.ParkY - 150f, unit.ParkX + 150f, unit.ParkY + 150f);
                }
                else
                {
                    // Never drop cops outside the investigation radius: release the stuck unit
                    // so a fresh unit spawns from a different approach road node.
                    ReleasePatrolCarUnit();
                }

                return;
            }

            EvoVNatives.TaskLeaveVehicle(unit.DriverHandle, unit.CarHandle, 0);
            EvoVNatives.TaskLeaveVehicle(unit.PassengerHandle, unit.CarHandle, 0);
            EvoVNatives.SetVehicleSirenOn(unit.CarHandle, false);

            unit.Phase = PatrolCarPhase.Exiting;
            unit.LastTickMs = 0;
            unit.ExitStartedMs = nowMs;
            _patrolUnitTrackers.Clear();
        }

        private void UpdatePatrolCarExiting(long nowMs)
        {
            PatrolCarUnit unit = _patrolCarUnit;
            bool driverInCar = EvoVNatives.IsPedInVehicle(unit.DriverHandle, unit.CarHandle, true);
            bool passengerInCar = EvoVNatives.IsPedInVehicle(unit.PassengerHandle, unit.CarHandle, true);

            bool timedOut = unit.ExitStartedMs > 0 &&
                            nowMs >= unit.ExitStartedMs &&
                            (nowMs - unit.ExitStartedMs) >= PatrolCarExitTimeoutMs;

            if ((driverInCar || passengerInCar) && !timedOut)
            {
                return;
            }

            unit.Phase = PatrolCarPhase.SweepingOnFoot;
            unit.LastTickMs = 0;

            _patrolUnitTrackers.Clear();
            _patrolUnitTrackers[unit.DriverHandle] = new PatrolUnitTracker { UnitIndex = 0 };
            _patrolUnitTrackers[unit.PassengerHandle] = new PatrolUnitTracker { UnitIndex = 1 };
        }

        private void ReParkPatrolCarUnit(long nowMs)
        {
            PatrolCarUnit unit = _patrolCarUnit;
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car != null && car.Exists())
            {
                float distToLkp = Vector3.Distance(
                    car.Position,
                    new Vector3(_crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ));
                if (distToLkp > MaxReParkDistanceMeters)
                {
                    ReleasePatrolCarUnit();
                    return;
                }
            }

            float parkX = _crimeEngine.LkpX;
            float parkY = _crimeEngine.LkpY;
            float parkZ = _crimeEngine.LkpZ;
            if (EvoVNatives.TryGetClosestVehicleNode(_crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ, out Vector3 parkPos))
            {
                parkX = parkPos.X;
                parkY = parkPos.Y;
                parkZ = parkPos.Z;
            }

            unit.ParkX = parkX;
            unit.ParkY = parkY;
            unit.ParkZ = parkZ;

            bool driverInCar = EvoVNatives.IsPedInVehicle(unit.DriverHandle, unit.CarHandle, true);
            bool passengerInCar = EvoVNatives.IsPedInVehicle(unit.PassengerHandle, unit.CarHandle, true);
            PatrolCarPhase resolvedPhase = BoloPatrolPlanner.ResolveRelocatePhase(unit.Phase, driverInCar, passengerInCar);
            unit.Phase = resolvedPhase;

            if (resolvedPhase == PatrolCarPhase.Approaching)
            {
                if (!passengerInCar)
                {
                    EvoVNatives.TaskEnterVehicle(unit.PassengerHandle, unit.CarHandle, 8000, 0, 2.0f, 1);
                }

                EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);
                _patrolUnitTrackers.Clear();
                unit.LastTickMs = 0;
                unit.StartedMs = 0;
                unit.BestDistSq = -1f;
                unit.LastProgressMs = 0;
                unit.ApproachRetries = 0;
                EvoVNatives.TaskVehicleDriveToCoordLongrange(
                    unit.DriverHandle,
                    unit.CarHandle,
                    parkX,
                    parkY,
                    parkZ,
                    PatrolCarApproachSpeed,
                    PatrolCarDrivingStyle,
                    PatrolCarParkRadius);
            }
            else if (resolvedPhase == PatrolCarPhase.Exiting && passengerInCar)
            {
                EvoVNatives.TaskLeaveVehicle(unit.PassengerHandle, unit.CarHandle, 0);
                unit.ExitStartedMs = nowMs;
                _patrolUnitTrackers.Clear();
            }
        }

    }
}
