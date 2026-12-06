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
        private void EngageFootPursuitOrEvasion(long nowMs, PatrolCarUnit unit, Ped playerPed, bool livePursuit, Vector3 frozenLastSeen)
        {
            if (livePursuit)
            {
                foreach (int handle in new[] { unit.DriverHandle, unit.PassengerHandle })
                {
                    var cop = Entity.FromHandle(handle) as Ped;
                    if (cop != null && cop.Exists() && !cop.IsDead && !cop.IsInCombat)
                    {
                        EvoVNatives.TaskCombatPed(handle, playerPed.Handle);
                    }
                }
            }
            else
            {
                DispatchFootEvasionSearch(nowMs, unit, playerPed, frozenLastSeen);
            }
        }

        private void DispatchCarEvasionSearch(long nowMs, PatrolCarUnit unit, Vehicle car, Vector3 frozenLastSeen)
        {
            if (!_pursuitEvasionSearchActive)
            {
                _pursuitEvasionSearchActive = true;
                _evasionCarWaypointIndex = 0;
                _evasionCarLastDispatchedMs = 0;
                EvoVNatives.ClearPedTasks(unit.DriverHandle);
            }

            Vector3 carPos = car.Position;
            float checkX = _evasionCarLastDispatchedMs > 0 ? _evasionCarTargetX : frozenLastSeen.X;
            float checkY = _evasionCarLastDispatchedMs > 0 ? _evasionCarTargetY : frozenLastSeen.Y;

            if (!BoloPatrolPlanner.ShouldAdvanceWaypoint(
                    carPos.X,
                    carPos.Y,
                    checkX,
                    checkY,
                    _evasionCarLastDispatchedMs,
                    nowMs))
            {
                return;
            }

            _evasionCarWaypointIndex = (_evasionCarWaypointIndex + 1) % 8;
            PatrolWaypoint next = BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(
                frozenLastSeen.X,
                frozenLastSeen.Y,
                frozenLastSeen.Z,
                EvasionCarPatrolRadiusMeters,
                _evasionCarWaypointIndex);

            float destX = next.X;
            float destY = next.Y;
            float destZ = next.Z;
            if (EvoVNatives.TryGetClosestVehicleNode(next.X, next.Y, next.Z, out Vector3 safePos))
            {
                destX = safePos.X;
                destY = safePos.Y;
                destZ = safePos.Z;
            }

            _evasionCarTargetX = destX;
            _evasionCarTargetY = destY;
            _evasionCarLastDispatchedMs = nowMs;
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

        private void DispatchFootEvasionSearch(long nowMs, PatrolCarUnit unit, Ped playerPed, Vector3 frozenLastSeen)
        {
            if (!_pursuitEvasionSearchActive)
            {
                _pursuitEvasionSearchActive = true;
                _patrolUnitTrackers.Clear();
                _patrolUnitTrackers[unit.DriverHandle] = new PatrolUnitTracker { UnitIndex = 0 };
                _patrolUnitTrackers[unit.PassengerHandle] = new PatrolUnitTracker { UnitIndex = 1 };

                foreach (int handle in new[] { unit.DriverHandle, unit.PassengerHandle })
                {
                    var cop = Entity.FromHandle(handle) as Ped;
                    if (cop != null && cop.Exists() && !cop.IsDead && !HasPedClearSightToPlayer(cop, playerPed))
                    {
                        EvoVNatives.ClearPedTasks(handle);
                    }
                }
            }

            foreach (int handle in new[] { unit.DriverHandle, unit.PassengerHandle })
            {
                var cop = Entity.FromHandle(handle) as Ped;
                if (cop == null || !cop.Exists() || cop.IsDead)
                {
                    continue;
                }

                if (HasPedClearSightToPlayer(cop, playerPed))
                {
                    if (_patrolUnitTrackers.TryGetValue(handle, out PatrolUnitTracker activeTracker))
                    {
                        activeTracker.LastDispatchedMs = 0;
                    }

                    if (!cop.IsInCombat)
                    {
                        EvoVNatives.TaskCombatPed(handle, playerPed.Handle);
                    }

                    continue;
                }

                if (cop.IsInCombat)
                {
                    EvoVNatives.ClearPedTasks(handle);
                }

                if (!_patrolUnitTrackers.TryGetValue(handle, out PatrolUnitTracker tracker))
                {
                    tracker = new PatrolUnitTracker { UnitIndex = handle == unit.DriverHandle ? 0 : 1 };
                    _patrolUnitTrackers[handle] = tracker;
                }

                AdvanceAndDispatchFootWaypoint(
                    nowMs,
                    handle,
                    cop,
                    tracker,
                    frozenLastSeen.X,
                    frozenLastSeen.Y,
                    frozenLastSeen.Z,
                    1.85f);
            }
        }

        private void MaintainDpoPatrol(long nowMs, Vector3 playerPos)
        {
            DpoBulletin dpo = _crimeEngine.ActiveDpo;
            if (dpo == null)
            {
                return;
            }

            if (_patrolCarUnit != null && !IsPatrolCarUnitAlive(_patrolCarUnit))
            {
                // The patrol car was wrecked or its crew died: release it so a fresh
                // unit can be dispatched instead of leaving the DPO patrol dead.
                ReleasePatrolCarUnit();
                _patrolUnitLostThisInvestigation = false;
                _dpoPatrolLastDispatchedMs = 0;
                _dpoPatrolTargetX = 0f;
                _dpoPatrolTargetY = 0f;
            }

            if (!dpo.IsActive)
            {
                if (_patrolCarUnit != null && _patrolCarUnit.Phase != PatrolCarPhase.Departing)
                {
                    BeginPatrolCarDeparture(nowMs, playerPos);
                }

                return;
            }

            if (_patrolCarUnit == null)
            {
                if (!_patrolUnitLostThisInvestigation)
                {
                    TryCreatePatrolCarUnit(playerPos);
                }

                return;
            }

            PatrolCarUnit unit = _patrolCarUnit;
            if (unit.Phase == PatrolCarPhase.Departing)
            {
                return;
            }

            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                return;
            }

            EvoVNatives.SetVehicleSirenOn(unit.CarHandle, true);

            Vector3 carPos = car.Position;
            float checkX = _dpoPatrolLastDispatchedMs > 0 ? _dpoPatrolTargetX : dpo.LastSeenX;
            float checkY = _dpoPatrolLastDispatchedMs > 0 ? _dpoPatrolTargetY : dpo.LastSeenY;

            if (!BoloPatrolPlanner.ShouldAdvanceDpoCarWaypoint(
                    carPos.X,
                    carPos.Y,
                    checkX,
                    checkY,
                    _dpoPatrolLastDispatchedMs,
                    nowMs))
            {
                return;
            }

            _dpoPatrolWaypointIndex = (_dpoPatrolWaypointIndex + 1) % 8;
            PatrolWaypoint next = BoloPatrolPlanner.ComputeRadiusPatrolWaypoint(
                dpo.LastSeenX, dpo.LastSeenY, dpo.LastSeenZ, DpoPatrolRadiusMeters, _dpoPatrolWaypointIndex);

            float destX = next.X;
            float destY = next.Y;
            float destZ = next.Z;
            if (EvoVNatives.TryGetClosestVehicleNode(next.X, next.Y, next.Z, out Vector3 safePos))
            {
                destX = safePos.X;
                destY = safePos.Y;
                destZ = safePos.Z;
            }

            _dpoPatrolTargetX = destX;
            _dpoPatrolTargetY = destY;
            _dpoPatrolLastDispatchedMs = nowMs;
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
    }
}
