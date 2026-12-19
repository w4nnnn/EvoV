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
        private static void StartAggressiveVehicleChase(int driverHandle, Ped targetPed)
        {
            if (targetPed == null || !targetPed.Exists())
            {
                return;
            }

            EvoVNatives.TaskVehicleChase(driverHandle, targetPed.Handle);
            EvoVNatives.SetTaskVehicleChaseIdealPursuitDistance(driverHandle, PatrolCarChaseIdealDistanceMeters);
            EvoVNatives.SetTaskVehicleChaseBehaviorFlag(driverHandle, 8, false);
            EvoVNatives.SetTaskVehicleChaseBehaviorFlag(driverHandle, 32, false);
            EvoVNatives.SetDriveTaskMaxCruiseSpeed(driverHandle, PatrolCarPursuitSpeed, true);
            EvoVNatives.SetDriveTaskDrivingStyle(driverHandle, PursuitDrivingStyle);
        }

        private void MaintainBoloPursuitUnits(long nowMs, Ped playerPed, int vanillaWanted, bool starsGreyed, Vector3 wantedCentre)
        {
            if (_patrolCarUnit == null ||
                (_patrolCarUnit.Phase != PatrolCarPhase.SweepingOnFoot &&
                 _patrolCarUnit.Phase != PatrolCarPhase.Exiting &&
                 _patrolCarUnit.Phase != PatrolCarPhase.Approaching))
            {
                return;
            }

            PatrolCarUnit unit = _patrolCarUnit;
            var car = Entity.FromHandle(unit.CarHandle) as Vehicle;
            if (car == null || !car.Exists())
            {
                return;
            }

            bool livePursuit = BoloPatrolPlanner.ShouldUseLivePursuitTracking(vanillaWanted, starsGreyed);
            Vector3 frozenLastSeen = new Vector3(_crimeEngine.LastSeenX, _crimeEngine.LastSeenY, _crimeEngine.LastSeenZ);
            if (frozenLastSeen == Vector3.Zero)
            {
                frozenLastSeen = wantedCentre != Vector3.Zero
                    ? wantedCentre
                    : new Vector3(_crimeEngine.LkpX, _crimeEngine.LkpY, _crimeEngine.LkpZ);
            }

            if (!livePursuit)
            {
                _pursuitFallbackActive = false;
                _pursuitChaseTaskActive = false;
                _pursuitBoardedMs = 0;
                _pursuitSampleMs = 0;
                _pursuitSampleDistSq = -1f;
            }
            else
            {
                _pursuitEvasionSearchActive = false;
                _evasionChaseTaskActive = false;
                _evasionCarWaypointIndex = 0;
                _evasionCarLastDispatchedMs = 0;
                _evasionCarTargetX = 0f;
                _evasionCarTargetY = 0f;
                _evasionOriginLastSeenX = 0f;
                _evasionOriginLastSeenY = 0f;
            }

            if (!playerPed.IsInVehicle())
            {
                _pursuitFallbackActive = false;
                _pursuitChaseTaskActive = false;
                _pursuitBoardedMs = 0;
                _pursuitEnterDispatchedMs = 0;
                _pursuitBoardingStartMs = 0;
                _pursuitSampleMs = 0;
                _pursuitSampleDistSq = -1f;

                EngageFootPursuitOrEvasion(nowMs, unit, playerPed, livePursuit, frozenLastSeen);
                return;
            }

            bool driverBoarded = EvoVNatives.IsPedInVehicle(unit.DriverHandle, unit.CarHandle, false);
            bool passengerBoarded = EvoVNatives.IsPedInVehicle(unit.PassengerHandle, unit.CarHandle, false);

            if (!(driverBoarded && passengerBoarded))
            {
                if (_pursuitBoardingStartMs <= 0)
                {
                    _pursuitBoardingStartMs = nowMs;
                }

                if (nowMs >= _pursuitBoardingStartMs &&
                    (nowMs - _pursuitBoardingStartMs) >= PatrolCarBoardTimeoutMs)
                {
                    EngageFootPursuitOrEvasion(nowMs, unit, playerPed, livePursuit, frozenLastSeen);
                    return;
                }

                if (_pursuitEnterDispatchedMs <= 0 ||
                    (nowMs >= _pursuitEnterDispatchedMs && (nowMs - _pursuitEnterDispatchedMs) >= PatrolCarEnterReissueMs))
                {
                    if (!driverBoarded)
                    {
                        EvoVNatives.TaskEnterVehicle(unit.DriverHandle, unit.CarHandle, 8000, -1, 2.0f, 1);
                    }

                    if (!passengerBoarded)
                    {
                        EvoVNatives.TaskEnterVehicle(unit.PassengerHandle, unit.CarHandle, 8000, 0, 2.0f, 1);
                    }

                    _pursuitEnterDispatchedMs = nowMs;
                }

                return;
            }

            _pursuitEnterDispatchedMs = 0;
            _pursuitBoardingStartMs = 0;

            if (!livePursuit)
            {
                DispatchCarEvasionSearch(nowMs, unit, car, playerPed, frozenLastSeen);
                return;
            }

            if (_pursuitBoardedMs <= 0)
            {
                _pursuitBoardedMs = nowMs;
                _pursuitSampleMs = 0;
                _pursuitSampleDistSq = -1f;
            }

            Vector3 carPos = car.Position;
            Vector3 playerPos = playerPed.Position;
            float dx = carPos.X - playerPos.X;
            float dy = carPos.Y - playerPos.Y;
            float dz = carPos.Z - playerPos.Z;
            float distSq = (dx * dx) + (dy * dy) + (dz * dz);

            if (!_pursuitFallbackActive && (nowMs - _pursuitBoardedMs) >= PatrolCarPursuitGraceMs)
            {
                if (_pursuitSampleMs <= 0 || _pursuitSampleDistSq <= 0f)
                {
                    _pursuitSampleMs = nowMs;
                    _pursuitSampleDistSq = distSq;
                }
                else if (nowMs >= _pursuitSampleMs && (nowMs - _pursuitSampleMs) >= PatrolCarPursuitSampleMs)
                {
                    // Car is not closing if it failed to reduce distance by >2 m over the sample window.
                    bool notClosing = distSq >= (_pursuitSampleDistSq - 4.0f);
                    if (notClosing)
                    {
                        _pursuitFallbackActive = true;
                    }

                    _pursuitSampleMs = nowMs;
                    _pursuitSampleDistSq = distSq;
                }
            }

            if (_pursuitFallbackActive)
            {
                if (!_pursuitChaseTaskActive)
                {
                    StartAggressiveVehicleChase(unit.DriverHandle, playerPed);
                    _pursuitChaseTaskActive = true;
                }
            }
        }

        private void MaintainBoloPatrolUnits(long nowMs, Vector3 playerPos, bool forceRelocate = false)
        {
            if (_patrolCarUnit != null && !IsPatrolCarUnitAlive(_patrolCarUnit))
            {
                ReleasePatrolCarUnit();
                _patrolUnitLostThisInvestigation = true;
            }

            for (int i = _spawnedPatrolCopHandles.Count - 1; i >= 0; i--)
            {
                int handle = _spawnedPatrolCopHandles[i];
                if (!IsPedHandleAlive(handle))
                {
                    RemoveCopBlip(handle);
                    _patrolUnitTrackers.Remove(handle);
                    EvoVNatives.SetPedAsNoLongerNeeded(handle);
                    _spawnedPatrolCopHandles.RemoveAt(i);
                }
            }

            for (int i = _recruitedAmbientCopHandles.Count - 1; i >= 0; i--)
            {
                int handle = _recruitedAmbientCopHandles[i];
                if (!IsPedHandleAlive(handle))
                {
                    RemoveCopBlip(handle);
                    _patrolUnitTrackers.Remove(handle);
                    _recruitedAmbientCopHandles.RemoveAt(i);
                }
            }

            bool lkpMoved = !_hasSyncedBoloLkp ||
                            Math.Abs(_syncedBoloLkpX - _crimeEngine.LkpX) > 1.0f ||
                            Math.Abs(_syncedBoloLkpY - _crimeEngine.LkpY) > 1.0f ||
                            Math.Abs(_syncedBoloLkpZ - _crimeEngine.LkpZ) > 1.0f;

            if (lkpMoved || forceRelocate)
            {
                foreach (PatrolUnitTracker tracker in _patrolUnitTrackers.Values)
                {
                    tracker.WaypointIndex = -1;
                    tracker.LastDispatchedMs = 0;
                }

                if (_patrolCarUnit != null)
                {
                    ReParkPatrolCarUnit(nowMs);
                }
            }

            if (_patrolCarUnit == null)
            {
                if (!_patrolUnitLostThisInvestigation)
                {
                    TryCreatePatrolCarUnit(playerPos);
                }

                return;
            }

            if (_patrolCarUnit.Phase == PatrolCarPhase.Approaching)
            {
                UpdatePatrolCarApproaching(nowMs);
            }
            else if (_patrolCarUnit.Phase == PatrolCarPhase.Exiting)
            {
                UpdatePatrolCarExiting(nowMs);
            }
            else if (_patrolCarUnit.Phase == PatrolCarPhase.SweepingOnFoot)
            {
                UpdatePatrolFootSweep(nowMs);
            }
        }

        private void UpdatePatrolFootSweep(long nowMs)
        {
            foreach (KeyValuePair<int, PatrolUnitTracker> pair in _patrolUnitTrackers)
            {
                int handle = pair.Key;
                PatrolUnitTracker tracker = pair.Value;
                var copPed = Entity.FromHandle(handle) as Ped;
                if (copPed == null || !copPed.Exists() || copPed.IsDead)
                {
                    continue;
                }

                if (_patrolCarUnit != null && EvoVNatives.IsPedInVehicle(handle, _patrolCarUnit.CarHandle, false))
                {
                    continue;
                }

                if (_crimeEngine.CurrentBoloPhase == BoloPhase.Searching)
                {
                    AdvanceAndDispatchEvasionFootWaypoint(
                        nowMs,
                        handle,
                        copPed,
                        tracker,
                        _crimeEngine.LkpX,
                        _crimeEngine.LkpY,
                        _crimeEngine.LkpZ,
                        SearchingFootSweepSpeed);
                }
                else
                {
                    AdvanceAndDispatchFootWaypoint(
                        nowMs,
                        handle,
                        copPed,
                        tracker,
                        _crimeEngine.LkpX,
                        _crimeEngine.LkpY,
                        _crimeEngine.LkpZ,
                        1.65f);
                }
            }
        }

        private void AdvanceAndDispatchEvasionFootWaypoint(
            long nowMs,
            int handle,
            Ped copPed,
            PatrolUnitTracker tracker,
            float anchorX,
            float anchorY,
            float anchorZ,
            float moveSpeed)
        {
            Vector3 copPos = copPed.Position;
            if (!BoloPatrolPlanner.ShouldAdvanceWaypoint(
                    copPos.X,
                    copPos.Y,
                    tracker.TargetX,
                    tracker.TargetY,
                    tracker.LastDispatchedMs,
                    nowMs))
            {
                return;
            }

            tracker.WaypointIndex++;
            PatrolWaypoint nextWp = BoloPatrolPlanner.ComputeEvasionSearchWaypoint(
                anchorX,
                anchorY,
                anchorZ,
                _crimeEngine.LastSeenDirX,
                _crimeEngine.LastSeenDirY,
                _crimeEngine.LastSeenSpeedMps,
                _crimeEngine.LastSeenInVehicle,
                Math.Max(0f, (nowMs - _crimeEngine.LastSeenUpdatedMs) / 1000f),
                (tracker.WaypointIndex * 2) + tracker.UnitIndex);

            DispatchResolvedFootWaypoint(nowMs, handle, copPed, tracker, nextWp, moveSpeed);
        }

        private static void AdvanceAndDispatchFootWaypoint(
            long nowMs,
            int handle,
            Ped copPed,
            PatrolUnitTracker tracker,
            float centerX,
            float centerY,
            float centerZ,
            float moveSpeed)
        {
            Vector3 copPos = copPed.Position;
            if (!BoloPatrolPlanner.ShouldAdvanceWaypoint(
                    copPos.X,
                    copPos.Y,
                    tracker.TargetX,
                    tracker.TargetY,
                    tracker.LastDispatchedMs,
                    nowMs))
            {
                return;
            }

            tracker.WaypointIndex++;
            PatrolWaypoint nextWp = BoloPatrolPlanner.ComputePatrolWaypoint(
                centerX,
                centerY,
                centerZ,
                tracker.UnitIndex,
                tracker.WaypointIndex);

            DispatchResolvedFootWaypoint(nowMs, handle, copPed, tracker, nextWp, moveSpeed);
        }

        private static void DispatchResolvedFootWaypoint(
            long nowMs,
            int handle,
            Ped copPed,
            PatrolUnitTracker tracker,
            PatrolWaypoint nextWp,
            float moveSpeed)
        {
            float destX = nextWp.X;
            float destY = nextWp.Y;
            float destZ = nextWp.Z;
            if (EvoVNatives.TryGetSafeCoordForPed(nextWp.X, nextWp.Y, nextWp.Z, out Vector3 safePos) ||
                EvoVNatives.TryGetClosestVehicleNode(nextWp.X, nextWp.Y, nextWp.Z, out safePos))
            {
                destX = safePos.X;
                destY = safePos.Y;
                destZ = safePos.Z;
            }

            tracker.TargetX = destX;
            tracker.TargetY = destY;
            tracker.TargetZ = destZ;
            tracker.LastDispatchedMs = nowMs;
            EvoVNatives.TaskFollowNavMeshToCoord(handle, destX, destY, destZ, moveSpeed);
        }
    }
}
