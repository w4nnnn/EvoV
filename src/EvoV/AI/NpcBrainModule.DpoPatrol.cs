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
        private enum DpoPatrolPhase
        {
            Patrolling = 0,
            Departing = 1
        }

        /// <summary>
        /// One police car assigned to the DPO last-seen sector patrol. Distinct from the single
        /// investigation <see cref="PatrolCarUnit"/> so pursuit/investigation state is untouched.
        /// </summary>
        private sealed class DpoPatrolUnit
        {
            public int CarHandle;
            public int DriverHandle;
            public int PassengerHandle;
            public bool IsRecruited;
            public int SectorIndex;
            public DpoPatrolPhase Phase;
            public int WaypointIndex;
            public float TargetX;
            public float TargetY;
            public long LastDispatchedMs;
            public float DespawnX;
            public float DespawnY;
            public long LastTickMs;
        }

        private bool _dpoPendingCarModel;
        private bool _dpoPendingCopModel;

        private void MaintainDpoPatrol(long nowMs, Vector3 playerPos)
        {
            DpoBulletin dpo = _crimeEngine.ActiveDpo;
            if (dpo == null)
            {
                return;
            }

            if (!dpo.IsActive)
            {
                // The record is still on file but no longer actively searched: let units leave.
                UpdateDpoPatrolTeardown(nowMs);
                return;
            }

            PruneDeadDpoUnits();

            if (_dpoPatrolUnits.Count < MaxDpoPatrolUnits &&
                (_dpoRecruitLastScanMs == 0 || (nowMs - _dpoRecruitLastScanMs) >= DpoRecruitScanIntervalMs))
            {
                _dpoRecruitLastScanMs = nowMs;
                TryRecruitDpoUnits();
                TrySpawnDpoUnitsFromStation(nowMs, playerPos);
            }

            for (int i = _dpoPatrolUnits.Count - 1; i >= 0; i--)
            {
                DpoPatrolUnit unit = _dpoPatrolUnits[i];
                if (unit.Phase == DpoPatrolPhase.Patrolling)
                {
                    UpdateDpoPatrollingUnit(unit, nowMs);
                }
                else
                {
                    UpdateDpoDepartingUnit(unit, nowMs);
                }
            }
        }

        private void PruneDeadDpoUnits()
        {
            for (int i = _dpoPatrolUnits.Count - 1; i >= 0; i--)
            {
                DpoPatrolUnit unit = _dpoPatrolUnits[i];
                if (IsDpoUnitAlive(unit))
                {
                    continue;
                }

                ReleaseDpoUnit(unit);
            }
        }

        private bool IsDpoUnitAlive(DpoPatrolUnit unit)
        {
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists() || car.IsDead)
            {
                return false;
            }

            if (unit.DriverHandle != 0 && !IsPedHandleAlive(unit.DriverHandle))
            {
                return false;
            }

            return unit.PassengerHandle == 0 || IsPedHandleAlive(unit.PassengerHandle);
        }

        private void UpdateDpoPatrollingUnit(DpoPatrolUnit unit, long nowMs)
        {
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                return;
            }

            EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);

            Vector3 carPos = car.Position;
            if (!BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint(
                    carPos.X,
                    carPos.Y,
                    unit.TargetX,
                    unit.TargetY,
                    unit.LastDispatchedMs,
                    nowMs))
            {
                return;
            }

            PatrolWaypoint next = BoloPatrolPlanner.ComputeSectorPatrolWaypoint(
                _crimeEngine.LastSeenX,
                _crimeEngine.LastSeenY,
                _crimeEngine.LastSeenZ,
                DpoPatrolRadiusMeters,
                unit.SectorIndex,
                MaxDpoPatrolUnits,
                unit.WaypointIndex,
                DpoWaypointsPerSector);

            float destX = next.X;
            float destY = next.Y;
            float destZ = next.Z;
            if (EvoVNatives.TryGetClosestVehicleNode(next.X, next.Y, next.Z, out Vector3 safePos) ||
                EvoVNatives.TryGetSafeCoordForPed(next.X, next.Y, next.Z, out safePos))
            {
                destX = safePos.X;
                destY = safePos.Y;
                destZ = safePos.Z;
            }

            unit.WaypointIndex += 1;
            unit.TargetX = destX;
            unit.TargetY = destY;
            unit.LastDispatchedMs = nowMs;
            EvoVNatives.TaskVehicleDriveToCoordLongrange(
                unit.DriverHandle,
                unit.CarHandle,
                destX,
                destY,
                destZ,
                DpoPatrolSpeed,
                PatrolCarDrivingStyle,
                PatrolCarParkRadius);
        }

        private void UpdateDpoDepartingUnit(DpoPatrolUnit unit, long nowMs)
        {
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                return;
            }

            if (unit.LastTickMs <= 0)
            {
                unit.LastTickMs = nowMs;
                EvoVNatives.TaskVehicleDriveToCoordLongrange(
                    unit.DriverHandle,
                    unit.CarHandle,
                    unit.DespawnX,
                    unit.DespawnY,
                    car.Position.Z,
                    PatrolCarDepartSpeed,
                    PatrolCarDrivingStyle,
                    PatrolCarParkRadius);
            }

            Vector3 carPos = car.Position;
            bool arrived = BoloPatrolPlanner.ShouldDespawnAfterDepart(
                carPos.X,
                carPos.Y,
                unit.DespawnX,
                unit.DespawnY,
                unit.LastTickMs,
                nowMs);
            if (arrived)
            {
                ReleaseDpoUnit(unit);
            }
        }

        private void TryRecruitDpoUnits()
        {
            int freeSlots = MaxDpoPatrolUnits - _dpoPatrolUnits.Count;
            if (freeSlots <= 0)
            {
                return;
            }

            var centre = new Vector3(_crimeEngine.LastSeenX, _crimeEngine.LastSeenY, _crimeEngine.LastSeenZ);
            Vehicle[] nearby = World.GetNearbyVehicles(centre, DpoRecruitRadiusMeters);
            if (nearby == null || nearby.Length == 0)
            {
                return;
            }

            Vehicle playerVehicle = Game.Player?.Character?.CurrentVehicle;

            for (int i = 0; i < nearby.Length && freeSlots > 0; i++)
            {
                Vehicle car = nearby[i];
                if (car == null || !car.Exists() || car.IsDead)
                {
                    continue;
                }

                if (playerVehicle != null && playerVehicle.Exists() && car.Handle == playerVehicle.Handle)
                {
                    continue;
                }

                if (_patrolCarUnit != null && car.Handle == _patrolCarUnit.CarHandle)
                {
                    continue;
                }

                if (IsCarAlreadyInDpoPatrol(car.Handle))
                {
                    continue;
                }

                Ped driver = car.Driver;
                if (driver == null || !driver.Exists() || driver.IsDead || !IsCopPed(driver.Handle))
                {
                    continue;
                }

                Ped passenger = car.GetPedOnSeat(VehicleSeat.Passenger);
                int passengerHandle = passenger != null && passenger.Exists() ? passenger.Handle : 0;

                var unit = new DpoPatrolUnit
                {
                    CarHandle = car.Handle,
                    DriverHandle = driver.Handle,
                    PassengerHandle = passengerHandle,
                    IsRecruited = true,
                    SectorIndex = NextFreeSectorIndex(),
                    Phase = DpoPatrolPhase.Patrolling,
                    WaypointIndex = 0,
                    TargetX = 0f,
                    TargetY = 0f,
                    LastDispatchedMs = 0,
                    LastTickMs = 0
                };

                _dpoPatrolUnits.Add(unit);
                AttachPatrolCopBlip(unit.DriverHandle);
                if (unit.PassengerHandle != 0)
                {
                    AttachPatrolCopBlip(unit.PassengerHandle);
                }

                freeSlots--;
            }
        }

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

        /// <summary>
        /// Called once per tick while no DPO record is active, to release recruited cars
        /// immediately and drive spawned cars away before releasing them.
        /// </summary>
        private void UpdateDpoPatrolTeardown(long nowMs)
        {
            for (int i = _dpoPatrolUnits.Count - 1; i >= 0; i--)
            {
                DpoPatrolUnit unit = _dpoPatrolUnits[i];
                if (!IsDpoUnitAlive(unit) || unit.IsRecruited)
                {
                    ReleaseDpoUnit(unit);
                    continue;
                }

                if (unit.Phase == DpoPatrolPhase.Patrolling)
                {
                    BeginDpoDeparture(unit, nowMs);
                }

                UpdateDpoDepartingUnit(unit, nowMs);
            }
        }

        private void BeginDpoDeparture(DpoPatrolUnit unit, long nowMs)
        {
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                return;
            }

            Ped playerPed = Game.Player?.Character;
            Vector3 origin = playerPed != null && playerPed.Exists() ? playerPed.Position : car.Position;
            Vector3 pos = car.Position;
            float dx = pos.X - origin.X;
            float dy = pos.Y - origin.Y;
            float len = (float)Math.Sqrt((dx * dx) + (dy * dy));
            if (len < 0.5f)
            {
                dx = 1f;
                dy = 0f;
                len = 1f;
            }

            float despawnX = pos.X + (dx / len) * PatrolCarDespawnDistanceMeters;
            float despawnY = pos.Y + (dy / len) * PatrolCarDespawnDistanceMeters;
            if (EvoVNatives.TryGetClosestVehicleNode(despawnX, despawnY, pos.Z, out Vector3 despawnPos))
            {
                despawnX = despawnPos.X;
                despawnY = despawnPos.Y;
            }

            unit.DespawnX = despawnX;
            unit.DespawnY = despawnY;
            unit.Phase = DpoPatrolPhase.Departing;
            unit.LastTickMs = 0;
            EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);
        }

        private void ReleaseDpoPatrolUnits()
        {
            while (_dpoPatrolUnits.Count > 0)
            {
                ReleaseDpoUnit(_dpoPatrolUnits[_dpoPatrolUnits.Count - 1]);
            }

            _dpoRecruitLastScanMs = 0;
            ReleasePendingDpoModels();
        }

        /// <summary>
        /// Releases the unit's entities and blips and removes it from the active list.
        /// </summary>
        private void ReleaseDpoUnit(DpoPatrolUnit unit)
        {
            RemoveDpoUnitBlips(unit);

            if (unit.IsRecruited)
            {
                // Hand the ambient car back to the world: clear our tasks only.
                if (unit.DriverHandle != 0)
                {
                    EvoVNatives.ClearPedTasks(unit.DriverHandle);
                }

                if (unit.PassengerHandle != 0)
                {
                    EvoVNatives.ClearPedTasks(unit.PassengerHandle);
                }
            }
            else
            {
                EvoVNatives.SetVehicleAsNoLongerNeeded(unit.CarHandle);
                if (unit.DriverHandle != 0)
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(unit.DriverHandle);
                }

                if (unit.PassengerHandle != 0)
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(unit.PassengerHandle);
                }
            }

            _dpoPatrolUnits.Remove(unit);
        }

        private void RemoveDpoUnitBlips(DpoPatrolUnit unit)
        {
            if (unit.DriverHandle != 0)
            {
                RemoveCopBlip(unit.DriverHandle);
            }

            if (unit.PassengerHandle != 0)
            {
                RemoveCopBlip(unit.PassengerHandle);
            }
        }

        private bool IsCarAlreadyInDpoPatrol(int carHandle)
        {
            for (int i = 0; i < _dpoPatrolUnits.Count; i++)
            {
                if (_dpoPatrolUnits[i].CarHandle == carHandle)
                {
                    return true;
                }
            }

            return false;
        }

        private int NextFreeSectorIndex()
        {
            for (int sector = 0; sector < MaxDpoPatrolUnits; sector++)
            {
                bool used = false;
                for (int i = 0; i < _dpoPatrolUnits.Count; i++)
                {
                    if (_dpoPatrolUnits[i].SectorIndex == sector)
                    {
                        used = true;
                        break;
                    }
                }

                if (!used)
                {
                    return sector;
                }
            }

            return 0;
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