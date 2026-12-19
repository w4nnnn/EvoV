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

            // Never leave a released patrol car wailing across the map.
            if (unit.CarHandle != 0)
            {
                EvoVNatives.SetVehicleSirenOn(unit.CarHandle, false);
            }

            if (unit.IsRecruited)
            {
                // Hand the ambient car back to the world: clear our tasks only.
                if (unit.DriverHandle != 0)
                {
                    EvoVNatives.ClearPedTasks(unit.DriverHandle);
                }

                if (unit.PassengerHandle != 0 && IsCopPed(unit.PassengerHandle))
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
    }
}
