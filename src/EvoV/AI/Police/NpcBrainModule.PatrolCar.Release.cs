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
            _pursuitChaseTaskActive = false;
            _evasionChaseTaskActive = false;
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
