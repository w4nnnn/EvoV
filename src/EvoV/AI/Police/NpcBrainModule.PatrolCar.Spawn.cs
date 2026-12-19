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

            EvoVNatives.RequestCollisionAtCoord(spawnPos.X, spawnPos.Y, spawnPos.Z);
            if (!TrySpawnPatrolCarWithCrew(spawnPos, spawnHeading, out int carHandle, out int driverHandle, out int passengerHandle))
            {
                ReleasePendingPatrolModels();
                return;
            }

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
                PursuitDrivingStyle,
                PatrolCarParkRadius);
            EvoVNatives.SetDriveTaskMaxCruiseSpeed(driverHandle, PatrolCarApproachSpeed, true);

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

        private bool TrySpawnPatrolCarWithCrew(
            Vector3 spawnPos,
            float spawnHeading,
            out int carHandle,
            out int driverHandle,
            out int passengerHandle)
        {
            driverHandle = 0;
            passengerHandle = 0;
            carHandle = EvoVNatives.CreateVehicle(_copCarModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, spawnHeading, true, true);
            if (carHandle == 0)
            {
                return false;
            }

            EvoVNatives.SetVehicleOnGroundProperly(carHandle);

            driverHandle = EvoVNatives.CreatePed(6, _copModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, 0f);
            passengerHandle = EvoVNatives.CreatePed(6, _copModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, 0f);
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

                carHandle = 0;
                driverHandle = 0;
                passengerHandle = 0;
                return false;
            }

            uint copGroupHash = EvoVNatives.GetHashKey("COP");
            ConfigurePatrolCop(driverHandle, copGroupHash, isDriver: true);
            ConfigurePatrolCop(passengerHandle, copGroupHash, isDriver: false);

            EvoVNatives.SetPedIntoVehicle(driverHandle, carHandle, -1);
            EvoVNatives.SetPedIntoVehicle(passengerHandle, carHandle, 0);
            return true;
        }
    }
}
