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
        }

        private void BeginPatrolCarDeparture(long nowMs, Vector3 playerPos)
        {
            PatrolCarUnit unit = _patrolCarUnit;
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

        private void TryCreatePatrolCarUnit(Vector3 playerPos)
        {
            if (_spawnedPatrolCopHandles.Count >= MaxSpawnedPatrolCops)
            {
                return;
            }

            int carModel = unchecked((int)_copCarModelHash);
            int copModel = unchecked((int)_copModelHash);
            if (!_pendingCopCarModel)
            {
                EvoVNatives.RequestModel(carModel);
                _pendingCopCarModel = true;
            }

            if (!_pendingCopSpawnModel)
            {
                EvoVNatives.RequestModel(copModel);
                _pendingCopSpawnModel = true;
            }

            if (!EvoVNatives.HasModelLoaded(carModel) || !EvoVNatives.HasModelLoaded(copModel))
            {
                return;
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

            PoliceStation station = PoliceStations.FindNearest(_crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ);
            bool usedFallbackRing = false;
            Vector3 spawnPos = new Vector3(_crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ);
            float spawnHeading = 0f;

            bool haveStation = station != null &&
                TryResolveStationSpawnPos(station, parkX, parkY, out spawnPos, out spawnHeading);

            if (!haveStation)
            {
                // Fallback: the original 78 m ring around the LKP.
                double spawnAngle = 0.5 + ((_patrolSpawnAngleIndex % 4) * (Math.PI * 0.5));
                _patrolSpawnAngleIndex = (_patrolSpawnAngleIndex + 1) % 4;
                float targetX = _crimeEngine.LkpX + (float)Math.Cos(spawnAngle) * CopSpawnDistanceMeters;
                float targetY = _crimeEngine.LkpY + (float)Math.Sin(spawnAngle) * CopSpawnDistanceMeters;
                float targetZ = _crimeEngine.LkpZ;

                if (!(EvoVNatives.TryGetClosestVehicleNode(targetX, targetY, targetZ, out spawnPos) ||
                      EvoVNatives.TryGetSafeCoordForPed(targetX, targetY, targetZ, out spawnPos)))
                {
                    ReleasePendingPatrolModels();
                    return;
                }

                spawnHeading = (float)(Math.Atan2(-(parkX - spawnPos.X), parkY - spawnPos.Y) * (180.0 / Math.PI));
                usedFallbackRing = true;
            }

            // The 35 m guard only protects the ring fallback; a station can legitimately sit near the player.
            if (usedFallbackRing && Vector3.Distance(spawnPos, playerPos) < 35f)
            {
                ReleasePendingPatrolModels();
                return;
            }

            int carHandle = EvoVNatives.CreateVehicle(_copCarModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, spawnHeading, true, true);
            if (carHandle == 0)
            {
                ReleasePendingPatrolModels();
                return;
            }

            int driverHandle = EvoVNatives.CreatePed(6, _copModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, 0f);
            int passengerHandle = EvoVNatives.CreatePed(6, _copModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, 0f);
            if (driverHandle == 0 || passengerHandle == 0)
            {
                EvoVNatives.SetVehicleAsNoLongerNeeded(carHandle);
                if (driverHandle != 0)
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(driverHandle);
                }

                if (passengerHandle != 0)
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(passengerHandle);
                }

                ReleasePendingPatrolModels();
                return;
            }

            uint copGroupHash = EvoVNatives.GetHashKey("COP");
            ConfigurePatrolCop(driverHandle, copGroupHash, isDriver: true);
            ConfigurePatrolCop(passengerHandle, copGroupHash, isDriver: false);

            EvoVNatives.SetPedIntoVehicle(driverHandle, carHandle, -1);
            EvoVNatives.SetPedIntoVehicle(passengerHandle, carHandle, 0);

            EvoVNatives.SetVehicleSirenOn(carHandle, true);
            EvoVNatives.SetEntityAsMissionEntity(carHandle, true, true);
            AttachPatrolCopBlip(driverHandle);
            AttachPatrolCopBlip(passengerHandle);

            var unit = new PatrolCarUnit
            {
                CarHandle = carHandle,
                DriverHandle = driverHandle,
                PassengerHandle = passengerHandle,
                Phase = PatrolCarPhase.Approaching,
                ParkX = parkX,
                ParkY = parkY,
                ParkZ = parkZ,
                LastTickMs = 0,
                StartedMs = 0,
                BestDistSq = -1f,
                LastProgressMs = 0,
                ExitStartedMs = 0,
                ApproachRetries = 0
            };
            _patrolCarUnit = unit;

            EvoVNatives.TaskVehicleDriveToCoordLongrange(
                driverHandle,
                carHandle,
                parkX,
                parkY,
                parkZ,
                PatrolCarApproachSpeed,
                PatrolCarDrivingStyle,
                PatrolCarParkRadius);

            _spawnedPatrolCopHandles.Add(driverHandle);
            _spawnedPatrolCopHandles.Add(passengerHandle);

            EvoVNatives.SetModelAsNoLongerNeeded(carModel);
            EvoVNatives.SetModelAsNoLongerNeeded(copModel);
            _pendingCopCarModel = false;
            _pendingCopSpawnModel = false;
        }

        private void ReleasePendingPatrolModels()
        {
            if (_pendingCopCarModel && _copCarModelHash != 0)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_copCarModelHash));
                _pendingCopCarModel = false;
            }

            if (_pendingCopSpawnModel && _copModelHash != 0)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_copModelHash));
                _pendingCopSpawnModel = false;
            }
        }

        private void ConfigurePatrolCop(int copHandle, uint copGroupHash, bool isDriver)
        {
            EvoVNatives.SetPedAsCop(copHandle, true);
            EvoVNatives.GiveWeaponToPed(copHandle, CopPistolWeaponHash, 60, isHidden: false, forceInHand: true);
            EvoVNatives.SetPedRelationshipGroupHash(copHandle, copGroupHash);
            EvoVNatives.SetEntityAsMissionEntity(copHandle, true, true);
            EvoVNatives.SetPedCombatAttributes(copHandle, CombatAttrCanUseVehicles, true);
            EvoVNatives.SetPedCombatAttributes(copHandle, CombatAttrCanDoDrivebys, true);
            EvoVNatives.SetPedCombatAttributes(copHandle, CombatAttrAlwaysFight, true);
            EvoVNatives.SetPedCombatAttributes(copHandle, CombatAttrDisableFleeFromCombat, true);
            EvoVNatives.SetPedCombatMovement(copHandle, CombatMovementAdvance);
            EvoVNatives.SetPedCombatRange(copHandle, CombatRangeMedium);
            EvoVNatives.SetPedAccuracy(copHandle, 50);
            EvoVNatives.SetPedFiringPattern(copHandle, FiringPatternBurstFire);
            EvoVNatives.SetPedSeeingRange(copHandle, CopSeeingRangeMeters);
            EvoVNatives.SetPedHearingRange(copHandle, CopHearingRangeMeters);
            EvoVNatives.SetPedVisualFieldAngles(copHandle, -CopVisualFieldHalfAngleDeg, CopVisualFieldHalfAngleDeg);

            if (isDriver)
            {
                EvoVNatives.SetDriverAggressiveness(copHandle, 1.0f);
                EvoVNatives.SetDriverAbility(copHandle, 1.0f);
            }
        }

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
                if (unit.ApproachRetries < MaxApproachRetries &&
                    (nowMs - unit.StartedMs) < BoloPatrolPlanner.ApproachMaxDurationMs)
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
                        PatrolCarDrivingStyle,
                        PatrolCarParkRadius);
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

        private void ReleasePatrolCarUnit()
        {
            if (_patrolCarUnit == null)
            {
                return;
            }

            RemoveCopBlip(_patrolCarUnit.DriverHandle);
            RemoveCopBlip(_patrolCarUnit.PassengerHandle);
            EvoVNatives.SetVehicleAsNoLongerNeeded(_patrolCarUnit.CarHandle);
            EvoVNatives.SetPedAsNoLongerNeeded(_patrolCarUnit.DriverHandle);
            EvoVNatives.SetPedAsNoLongerNeeded(_patrolCarUnit.PassengerHandle);
            _spawnedPatrolCopHandles.Remove(_patrolCarUnit.DriverHandle);
            _spawnedPatrolCopHandles.Remove(_patrolCarUnit.PassengerHandle);
            _patrolUnitTrackers.Remove(_patrolCarUnit.DriverHandle);
            _patrolUnitTrackers.Remove(_patrolCarUnit.PassengerHandle);
            _patrolCarUnit = null;
            _pursuitBoardedMs = 0;
            _pursuitFallbackActive = false;
            _pursuitEnterDispatchedMs = 0;
            _pursuitBoardingStartMs = 0;
            _pursuitSampleMs = 0;
            _pursuitSampleDistSq = -1f;
            _pursuitEvasionSearchActive = false;
            _evasionCarWaypointIndex = 0;
            _evasionCarLastDispatchedMs = 0;
            _evasionCarTargetX = 0f;
            _evasionCarTargetY = 0f;
        }

        private void ReleaseSpawnedPatrolUnits()
        {
            ReleasePatrolCarUnit();
            ReleaseDpoPatrolUnits();
            _patrolUnitLostThisInvestigation = false;

            for (int i = 0; i < _spawnedPatrolCopHandles.Count; i++)
            {
                int handle = _spawnedPatrolCopHandles[i];
                RemoveCopBlip(handle);
                EvoVNatives.SetPedAsNoLongerNeeded(handle);
            }

            for (int i = 0; i < _recruitedAmbientCopHandles.Count; i++)
            {
                int handle = _recruitedAmbientCopHandles[i];
                RemoveCopBlip(handle);
                _registry.ClearStateToIdle(handle);
            }

            _spawnedPatrolCopHandles.Clear();
            _recruitedAmbientCopHandles.Clear();
            _patrolUnitTrackers.Clear();
            if (_pendingCopSpawnModel && _copModelHash != 0)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_copModelHash));
                _pendingCopSpawnModel = false;
            }

            if (_pendingCopCarModel && _copCarModelHash != 0)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_copCarModelHash));
                _pendingCopCarModel = false;
            }
        }
    }
}
