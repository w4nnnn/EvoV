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
        private void TrySpawnDpoUnitsFromStation()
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
            int slotOffset = 0;
            while (_dpoPatrolUnits.Count < MaxDpoPatrolUnits)
            {
                if (!TrySpawnOneDpoUnitFromStation(station, slotOffset))
                {
                    break;
                }

                slotOffset++;
            }

            EvoVNatives.SetModelAsNoLongerNeeded(carModel);
            EvoVNatives.SetModelAsNoLongerNeeded(copModel);
            _dpoPendingCarModel = false;
            _dpoPendingCopModel = false;
        }

        private bool TrySpawnOneDpoUnitFromStation(PoliceStation station, int slotOffset)
        {
            if (station == null)
            {
                return false;
            }

            Ped playerPed = Game.Player?.Character;
            Vector3 playerPos = playerPed != null && playerPed.Exists() ? playerPed.Position : Vector3.Zero;

            Vector3 spawnPos = Vector3.Zero;
            float spawnHeading = 0f;
            bool haveSpawn = false;
            int firstNth = 1 + (slotOffset * 2);
            for (int nth = firstNth; nth <= firstNth + 6 && !haveSpawn; nth++)
            {
                if (TryResolveStationSpawnPos(station, _crimeEngine.LastSeenX, _crimeEngine.LastSeenY, out Vector3 candidate, out float candidateHeading, nth) &&
                    IsDpoSpawnClear(candidate, playerPos))
                {
                    spawnPos = candidate;
                    spawnHeading = candidateHeading;
                    haveSpawn = true;
                }
            }

            if (!haveSpawn)
            {
                // Station may be outside the streamed path-node area: probe road nodes around a
                // point StationRemoteFallbackMeters toward the station instead of spawning inside it.
                float towardX = station.X - _crimeEngine.LastSeenX;
                float towardY = station.Y - _crimeEngine.LastSeenY;
                float len = (float)Math.Sqrt((towardX * towardX) + (towardY * towardY));
                if (len < 0.5f)
                {
                    towardX = 1f;
                    towardY = 0f;
                    len = 1f;
                }

                float remoteX = _crimeEngine.LastSeenX + ((towardX / len) * StationRemoteFallbackMeters);
                float remoteY = _crimeEngine.LastSeenY + ((towardY / len) * StationRemoteFallbackMeters);
                float remoteZ = _crimeEngine.LastSeenZ;
                EvoVNatives.RequestPathNodesInAreaThisFrame(remoteX - 150f, remoteY - 150f, remoteX + 150f, remoteY + 150f);
                for (int nth = firstNth; nth <= firstNth + 6 && !haveSpawn; nth++)
                {
                    if (EvoVNatives.TryGetNthClosestActiveVehicleNodeWithHeading(
                            remoteX, remoteY, remoteZ, nth, out Vector3 candidate, out float candidateHeading) &&
                        IsDpoSpawnClear(candidate, playerPos))
                    {
                        spawnPos = candidate;
                        spawnHeading = candidateHeading;
                        haveSpawn = true;
                    }
                }
            }

            if (!haveSpawn)
            {
                // Retry on the next 2 s DPO scan rather than spawning stuck inside a building.
                return false;
            }

            EvoVNatives.RequestCollisionAtCoord(spawnPos.X, spawnPos.Y, spawnPos.Z);
            int carHandle = EvoVNatives.CreateVehicle(
                _copCarModelHash, spawnPos.X, spawnPos.Y, spawnPos.Z, spawnHeading, true, true);
            if (carHandle == 0)
            {
                return false;
            }

            EvoVNatives.SetVehicleOnGroundProperly(carHandle);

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
                TargetZ = 0f,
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

        private bool IsDpoSpawnClear(Vector3 candidate, Vector3 playerPos)
        {
            if (playerPos != Vector3.Zero &&
                Vector3.Distance(candidate, playerPos) < 35f)
            {
                return false;
            }

            float minSq = MinStationCarSpacingMeters * MinStationCarSpacingMeters;
            for (int i = 0; i < _dpoPatrolUnits.Count; i++)
            {
                var car = Entity.FromHandle(_dpoPatrolUnits[i].CarHandle) as Vehicle;
                if (car == null || !car.Exists())
                {
                    continue;
                }

                Vector3 pos = car.Position;
                float dx = candidate.X - pos.X;
                float dy = candidate.Y - pos.Y;
                if ((dx * dx) + (dy * dy) < minSq)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Resolves a drivable spawn point near the given police station, heading toward (towardX, towardY).
        /// </summary>
        private bool TryResolveStationSpawnPos(
            PoliceStation station,
            float towardX,
            float towardY,
            out Vector3 spawnPos,
            out float heading,
            int nthNode = 1)
        {
            if (station == null)
            {
                spawnPos = Vector3.Zero;
                heading = 0f;
                return false;
            }

            EvoVNatives.RequestPathNodesInAreaThisFrame(
                station.X - 150f,
                station.Y - 150f,
                station.X + 150f,
                station.Y + 150f);

            if (!EvoVNatives.TryGetNthClosestActiveVehicleNodeWithHeading(
                    station.X,
                    station.Y,
                    station.Z,
                    nthNode,
                    out spawnPos,
                    out heading))
            {
                // Never materialise a car at raw building coordinates.
                spawnPos = Vector3.Zero;
                heading = 0f;
                return false;
            }

            // Keep the road heading so spawned cars align with the lane instead of curbs.
            return true;
        }
    }
}
