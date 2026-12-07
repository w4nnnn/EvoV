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

            // Unlike the investigation dispatch there is no ring fallback here: the raw station
            // coordinates are the documented last resort, so the spawn proceeds either way.
            TryResolveStationSpawnPos(
                station,
                _crimeEngine.LastSeenX,
                _crimeEngine.LastSeenY,
                out Vector3 spawnPos,
                out float spawnHeading);

            // Every car resolves the same station node, so fan successive cars out along
            // the road perpendicular to the approach direction instead of stacking them.
            if (slotOffset > 0)
            {
                float towardX = _crimeEngine.LastSeenX - spawnPos.X;
                float towardY = _crimeEngine.LastSeenY - spawnPos.Y;
                float len = (float)Math.Sqrt((towardX * towardX) + (towardY * towardY));
                if (len < 0.5f)
                {
                    towardX = 1f;
                    towardY = 0f;
                    len = 1f;
                }

                float offset = slotOffset * DpoStationSpawnSpacingMeters;
                float offsetX = spawnPos.X - ((towardY / len) * offset);
                float offsetY = spawnPos.Y + ((towardX / len) * offset);
                if (EvoVNatives.TryGetClosestVehicleNode(offsetX, offsetY, spawnPos.Z, out Vector3 offsetPos))
                {
                    spawnPos = offsetPos;
                }
                else
                {
                    spawnPos = new Vector3(offsetX, offsetY, spawnPos.Z);
                }
            }

            // Never materialise a patrol car on top of the player: push it outward instead.
            Ped playerPed = Game.Player?.Character;
            if (playerPed != null && playerPed.Exists() &&
                Vector3.Distance(spawnPos, playerPed.Position) < 35f)
            {
                Vector3 playerPos = playerPed.Position;
                float dx = spawnPos.X - playerPos.X;
                float dy = spawnPos.Y - playerPos.Y;
                float len = (float)Math.Sqrt((dx * dx) + (dy * dy));
                if (len < 0.5f)
                {
                    dx = 1f;
                    dy = 0f;
                    len = 1f;
                }

                float pushX = spawnPos.X + ((dx / len) * 45f);
                float pushY = spawnPos.Y + ((dy / len) * 45f);
                if (EvoVNatives.TryGetClosestVehicleNode(pushX, pushY, spawnPos.Z, out Vector3 pushedPos))
                {
                    spawnPos = pushedPos;
                }
                else
                {
                    spawnPos = new Vector3(pushX, pushY, spawnPos.Z);
                }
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

            // Returns false when no drivable node was found near the station, so callers can
            // fall back (investigation: the 78 m ring; DPO: retry on a later tick).
            bool resolved = EvoVNatives.TryGetClosestVehicleNode(station.X, station.Y, station.Z, out spawnPos) ||
                            EvoVNatives.TryGetSafeCoordForPed(station.X, station.Y, station.Z, out spawnPos);
            if (!resolved)
            {
                spawnPos = new Vector3(station.X, station.Y, station.Z);
            }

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
