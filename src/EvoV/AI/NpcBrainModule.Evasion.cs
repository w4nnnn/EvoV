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

        private bool HasPatrolUnitClearSightToPlayer(PatrolCarUnit unit, Ped playerPed, Vector3 playerPos)
        {
            foreach (int handle in new[] { unit.DriverHandle, unit.PassengerHandle })
            {
                var cop = Entity.FromHandle(handle) as Ped;
                if (cop == null || !cop.Exists() || cop.IsDead)
                {
                    continue;
                }

                float dist = Vector3.Distance(cop.Position, playerPos);
                if (dist <= CopSeeingRangeMeters && HasPedClearSightToPlayer(cop, playerPed, dist))
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasLastSeenShifted(Vector3 frozenLastSeen)
        {
            float dx = frozenLastSeen.X - _evasionOriginLastSeenX;
            float dy = frozenLastSeen.Y - _evasionOriginLastSeenY;
            return (dx * dx) + (dy * dy) > (EvasionLastSeenResetMeters * EvasionLastSeenResetMeters);
        }

        private void DispatchCarEvasionSearch(long nowMs, PatrolCarUnit unit, Vehicle car, Ped playerPed, Vector3 frozenLastSeen)
        {
            if (HasPatrolUnitClearSightToPlayer(unit, playerPed, playerPed.Position))
            {
                // Re-acquired sight while stars are greyed: issue TASK_VEHICLE_CHASE once per LOS
                // window (not every 200 ms) and keep the last-seen tracking synced to the target.
                if (!_evasionChaseTaskActive)
                {
                    StartAggressiveVehicleChase(unit.DriverHandle, playerPed);
                    _evasionChaseTaskActive = true;
                }

                _pursuitEvasionSearchActive = true;
                _evasionOriginLastSeenX = frozenLastSeen.X;
                _evasionOriginLastSeenY = frozenLastSeen.Y;
                _evasionCarTargetX = frozenLastSeen.X;
                _evasionCarTargetY = frozenLastSeen.Y;
                _evasionCarLastDispatchedMs = nowMs;
                return;
            }

            if (_evasionChaseTaskActive)
            {
                _evasionChaseTaskActive = false;
                _evasionCarWaypointIndex = 0;
                _evasionCarLastDispatchedMs = 0;
            }

            if (!_pursuitEvasionSearchActive || HasLastSeenShifted(frozenLastSeen))
            {
                _pursuitEvasionSearchActive = true;
                _evasionCarWaypointIndex = 0;
                _evasionCarLastDispatchedMs = 0;
                _evasionOriginLastSeenX = frozenLastSeen.X;
                _evasionOriginLastSeenY = frozenLastSeen.Y;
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

            PatrolWaypoint next = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                frozenLastSeen.X,
                frozenLastSeen.Y,
                frozenLastSeen.Z,
                _crimeEngine.LastSeenDirX,
                _crimeEngine.LastSeenDirY,
                _crimeEngine.LastSeenSpeedMps,
                _crimeEngine.LastSeenInVehicle,
                Math.Max(0f, (nowMs - _crimeEngine.LastSeenUpdatedMs) / 1000f),
                _evasionCarWaypointIndex);
            _evasionCarWaypointIndex++;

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
                EvasionCarSearchSpeed,
                PursuitDrivingStyle,
                PatrolCarParkRadius);
            EvoVNatives.SetDriveTaskMaxCruiseSpeed(unit.DriverHandle, EvasionCarSearchSpeed, true);
        }

        private void DispatchFootEvasionSearch(long nowMs, PatrolCarUnit unit, Ped playerPed, Vector3 frozenLastSeen)
        {
            if (!_pursuitEvasionSearchActive || HasLastSeenShifted(frozenLastSeen))
            {
                _pursuitEvasionSearchActive = true;
                _evasionOriginLastSeenX = frozenLastSeen.X;
                _evasionOriginLastSeenY = frozenLastSeen.Y;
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

                AdvanceAndDispatchEvasionFootWaypoint(
                    nowMs,
                    handle,
                    cop,
                    tracker,
                    frozenLastSeen.X,
                    frozenLastSeen.Y,
                    frozenLastSeen.Z,
                    EvasionFootSearchSpeed);
            }
        }
    }
}
