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
            public float TargetZ;
            public float BestDistSq = -1f;
            public long LastProgressMs;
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
                if (_patrolCarUnit != null && _patrolCarUnit.Phase != PatrolCarPhase.Departing)
                {
                    BeginPatrolCarDeparture(nowMs, playerPos);
                }

                UpdateDpoPatrolTeardown(nowMs);
                return;
            }

            PruneDeadDpoUnits();

            if (_dpoPatrolUnits.Count < MaxDpoPatrolUnits &&
                (_dpoRecruitLastScanMs == 0 || (nowMs - _dpoRecruitLastScanMs) >= DpoRecruitScanIntervalMs))
            {
                _dpoRecruitLastScanMs = nowMs;
                TryRecruitDpoUnits();
                TrySpawnDpoUnitsFromStation();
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

            Vector3 carPos = car.Position;
            DpoCarStepAction step = BoloPatrolPlanner.EvaluateDpoCarStep(
                carPos.X,
                carPos.Y,
                unit.TargetX,
                unit.TargetY,
                unit.LastDispatchedMs,
                ref unit.BestDistSq,
                ref unit.LastProgressMs,
                nowMs);

            if (step == DpoCarStepAction.KeepDriving)
            {
                return;
            }

            if (step == DpoCarStepAction.ReissueTask)
            {
                EvoVNatives.TaskVehicleDriveToCoordLongrange(
                    unit.DriverHandle,
                    unit.CarHandle,
                    unit.TargetX,
                    unit.TargetY,
                    unit.TargetZ,
                    DpoPatrolSpeed,
                    PatrolCarDrivingStyle,
                    PatrolCarParkRadius);
                EvoVNatives.SetDriveTaskMaxCruiseSpeed(unit.DriverHandle, DpoPatrolSpeed, true);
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
            EvoVNatives.RequestPathNodesInAreaThisFrame(next.X - 100f, next.Y - 100f, next.X + 100f, next.Y + 100f);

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
            unit.TargetZ = destZ;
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
            EvoVNatives.SetDriveTaskMaxCruiseSpeed(unit.DriverHandle, DpoPatrolSpeed, true);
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

            // Order candidates nearest-first so a distant car never wins over one next door.
            var candidates = new List<KeyValuePair<float, Vehicle>>(nearby.Length);
            for (int i = 0; i < nearby.Length; i++)
            {
                Vehicle candidate = nearby[i];
                if (!IsDpoRecruitCandidate(candidate, playerVehicle))
                {
                    continue;
                }

                float dx = candidate.Position.X - centre.X;
                float dy = candidate.Position.Y - centre.Y;
                candidates.Add(new KeyValuePair<float, Vehicle>((dx * dx) + (dy * dy), candidate));
            }

            candidates.Sort((a, b) => a.Key.CompareTo(b.Key));

            for (int i = 0; i < candidates.Count && freeSlots > 0; i++)
            {
                Vehicle car = candidates[i].Value;
                Ped driver = car.Driver;
                Ped passenger = car.GetPedOnSeat(VehicleSeat.Passenger);

                // Only a cop passenger is ours to command; a civilian rider must be left alone.
                int passengerHandle = passenger != null && passenger.Exists() && IsCopPed(passenger.Handle)
                    ? passenger.Handle
                    : 0;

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
                    TargetZ = 0f,
                    LastDispatchedMs = 0,
                    LastTickMs = 0
                };

                _dpoPatrolUnits.Add(unit);
                EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);
                AttachPatrolCopBlip(unit.DriverHandle);
                if (unit.PassengerHandle != 0)
                {
                    AttachPatrolCopBlip(unit.PassengerHandle);
                }

                freeSlots--;
            }
        }

        private bool IsDpoRecruitCandidate(Vehicle car, Vehicle playerVehicle)
        {
            if (car == null || !car.Exists() || car.IsDead)
            {
                return false;
            }

            if (playerVehicle != null && playerVehicle.Exists() && car.Handle == playerVehicle.Handle)
            {
                return false;
            }

            if (_patrolCarUnit != null && car.Handle == _patrolCarUnit.CarHandle)
            {
                return false;
            }

            if (IsCarAlreadyInDpoPatrol(car.Handle))
            {
                return false;
            }

            Ped driver = car.Driver;
            return driver != null && driver.Exists() && !driver.IsDead && IsCopPed(driver.Handle);
        }
    }
}
