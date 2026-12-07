using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.GameBridge;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    public sealed partial class NpcBrainModule
    {
        private void TrySpawnDpoUnitsFromStation(long nowMs, Vector3 playerPos)
        {
            if (_dpoPatrolUnits.Count >= MaxDpoPatrolUnits)
            {
                ReleasePendingDpoModels();
                return;
            }

            int carModel = unchecked((int)_copCarModelHash);
            int copModel = unchecked((int)_copModelHash);
            if (carModel == 0 || copModel == 0)
            {
                return;
            }

            if (!_dpoPendingCarModel)
            {
                EvoVNatives.RequestModel(carModel);
                _dpoPendingCarModel = true;
            }

            if (!_dpoPendingCopModel)
            {
                EvoVNatives.RequestModel(copModel);
                _dpoPendingCopModel = true;
            }

            if (!EvoVNatives.HasModelLoaded(carModel) || !EvoVNatives.HasModelLoaded(copModel))
            {
                return;
            }

            PoliceStation station = PoliceStations.FindNearest(
                _crimeEngine.LastSeenX,
                _crimeEngine.LastSeenY,
                _crimeEngine.LastSeenZ);

            if (station == null)
            {
                return;
            }

            // Fill every free slot in one pass so the 3-car target is met promptly.
            while (_dpoPatrolUnits.Count < MaxDpoPatrolUnits)
            {
                if (!TrySpawnOneDpoUnitFromStation(station))
                {
                    break;
                }
            }

            EvoVNatives.SetModelAsNoLongerNeeded(carModel);
            EvoVNatives.SetModelAsNoLongerNeeded(copModel);
            _dpoPendingCarModel = false;
            _dpoPendingCopModel = false;
        }

        private bool TrySpawnOneDpoUnitFromStation(PoliceStation station)
        {
            if (!TryResolveStationSpawnPos(
                    station,
                    _crimeEngine.LastSeenX,
                    _crimeEngine.LastSeenY,
                    out Vector3 spawnPos,
                    out float spawnHeading))
            {
                return false;
            }

            int carHandle = EvoVNatives.CreateVehicle(
                _copCarModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, spawnHeading, true, true);
            if (carHandle == 0)
            {
                return false;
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

                return false;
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

            _dpoPatrolUnits.Add(new DpoPatrolUnit
            {
                CarHandle = carHandle,
                DriverHandle = driverHandle,
                PassengerHandle = passengerHandle,
                IsRecruited = false,
                SectorIndex = NextFreeSectorIndex(),
                Phase = DpoPatrolPhase.Patrolling,
                WaypointIndex = 0,
                TargetX = 0f,
                TargetY = 0f,
                LastDispatchedMs = 0,
                LastTickMs = 0
            });

            return true;
        }

        private void ReleasePendingDpoModels()
        {
            if (_dpoPendingCarModel && _copCarModelHash != 0)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_copCarModelHash));
                _dpoPendingCarModel = false;
            }

            if (_dpoPendingCopModel && _copModelHash != 0)
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_copModelHash));
                _dpoPendingCopModel = false;
            }
        }

        private bool IsCopPed(int handle)
        {
            if (handle == 0)
            {
                return false;
            }

            int pedType = EvoVNatives.GetPedType(handle);
            if (pedType == 6 || pedType == 27)
            {
                return true;
            }

            return _copRelHashes != null && _copRelHashes.Contains(EvoVNatives.GetPedRelationshipGroupHash(handle));
        }

        /// <summary>
        /// Resolves a drivable spawn point near the given police station, heading toward (towardX, towardY).
        /// </summary>
        private bool TryResolveStationSpawnPos(
            PoliceStation station,
            float towardX,
            float towardY,
            out Vector3 spawnPos,
            out float heading)
        {
            if (station == null)
            {
                spawnPos = Vector3.Zero;
                heading = 0f;
                return false;
            }

            spawnPos = new Vector3(station.X, station.Y, station.Z);
            heading = station.Heading;

            bool resolved = EvoVNatives.TryGetClosestVehicleNode(station.X, station.Y, station.Z, out spawnPos) ||
                            EvoVNatives.TryGetSafeCoordForPed(station.X, station.Y, station.Z, out spawnPos);

            float dx = towardX - spawnPos.X;
            float dy = towardY - spawnPos.Y;
            if ((dx * dx) + (dy * dy) < 1.0f)
            {
                heading = station.Heading;
            }
            else
            {
                heading = (float)(Math.Atan2(-dx, dy) * (180.0 / Math.PI));
            }

            return resolved;
        }
    }
}
