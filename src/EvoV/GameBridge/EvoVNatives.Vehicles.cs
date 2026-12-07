using System;
using GTA.Math;
using GTA.Native;

namespace EvoV.GameBridge
{
    public static partial class EvoVNatives
    {
        private const ulong HashCreateVehicle = 0xAF35D0D2583051B0UL;
        private const ulong HashSetPedIntoVehicle = 0xF75B0D629E1C063DUL;
        private const ulong HashTaskEnterVehicle = 0xC20E50AA46D09CA8UL;
        private const ulong HashTaskLeaveVehicle = 0xD3DBCE61A490BE02UL;
        private const ulong HashTaskVehicleDriveToCoordLongrange = 0x158BB33F920D360CUL;
        private const ulong HashIsPedInVehicle = 0xA3EE4A07279BB9DBUL;
        private const ulong HashSetVehicleSiren = 0xF4924635A19EB37DUL;
        private const ulong HashSetVehicleAsNoLongerNeeded = 0x629BFA74418D6239UL;
        private const ulong HashTaskVehicleChase = 0x3C08A8E30363B353UL;
        private const ulong HashSetTaskVehicleChaseBehaviorFlag = 0xCC665AAC360D31E7UL;
        private const ulong HashSetTaskVehicleChaseIdealPursuitDistance = 0x639B642FACBE4EDDUL;
        private const ulong HashSetDriveTaskMaxCruiseSpeed = 0x404A5AA9B9F0B746UL;
        private const ulong HashSetDriveTaskDrivingStyle = 0xDACE1BE37D88AF67UL;
        private const ulong HashSetVehicleOnGroundProperly = 0x49733E92263139D1UL;

        public static int CreateVehicle(uint modelHash, float x, float y, float z, float heading, bool isNetwork, bool netMissionEntity)
        {
            return Function.Call<int>((Hash)HashCreateVehicle, unchecked((int)modelHash), x, y, z, heading, isNetwork, netMissionEntity, false);
        }

        public static void SetPedIntoVehicle(int pedHandle, int vehicleHandle, int seatIndex)
        {
            if (pedHandle == 0 || vehicleHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedIntoVehicle, pedHandle, vehicleHandle, seatIndex);
        }

        public static void TaskEnterVehicle(int pedHandle, int vehicleHandle, int timeout, int seat, float speed, int enterFlag)
        {
            if (pedHandle == 0 || vehicleHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskEnterVehicle, pedHandle, vehicleHandle, timeout, seat, speed, enterFlag, 0);
        }

        public static void TaskLeaveVehicle(int pedHandle, int vehicleHandle, int leaveFlag)
        {
            if (pedHandle == 0 || vehicleHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskLeaveVehicle, pedHandle, vehicleHandle, leaveFlag);
        }

        public static void TaskVehicleDriveToCoordLongrange(int driverHandle, int vehicleHandle, float x, float y, float z, float speed, int drivingStyle, float targetRadius)
        {
            if (driverHandle == 0 || vehicleHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskVehicleDriveToCoordLongrange, driverHandle, vehicleHandle, x, y, z, speed, drivingStyle, targetRadius);
        }

        public static bool IsPedInVehicle(int pedHandle, int vehicleHandle, bool atGetIn)
        {
            return pedHandle != 0 && vehicleHandle != 0 &&
                   Function.Call<bool>((Hash)HashIsPedInVehicle, pedHandle, vehicleHandle, atGetIn);
        }

        public static void SetVehicleSirenOn(int vehicleHandle, bool toggle)
        {
            if (vehicleHandle != 0)
            {
                Function.Call((Hash)HashSetVehicleSiren, vehicleHandle, toggle);
            }
        }

        public static void SetVehicleAsNoLongerNeeded(int vehicleHandle)
        {
            if (vehicleHandle == 0)
            {
                return;
            }

            using (var arg = OutputArgument.Init(vehicleHandle))
            {
                Function.Call((Hash)HashSetVehicleAsNoLongerNeeded, arg);
            }
        }

        public static void TaskVehicleChase(int driverHandle, int targetPedHandle)
        {
            if (driverHandle == 0 || targetPedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskVehicleChase, driverHandle, targetPedHandle);
        }

        public static void SetTaskVehicleChaseBehaviorFlag(int pedHandle, int flag, bool enabled)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetTaskVehicleChaseBehaviorFlag, pedHandle, flag, enabled);
        }

        public static void SetTaskVehicleChaseIdealPursuitDistance(int pedHandle, float distance)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetTaskVehicleChaseIdealPursuitDistance, pedHandle, distance);
        }

        public static void SetDriveTaskMaxCruiseSpeed(int pedHandle, float speed, bool updateBaseTask = true)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetDriveTaskMaxCruiseSpeed, pedHandle, speed, updateBaseTask);
        }

        public static void SetDriveTaskDrivingStyle(int pedHandle, int drivingStyle)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetDriveTaskDrivingStyle, pedHandle, drivingStyle);
        }

        public static bool SetVehicleOnGroundProperly(int vehicleHandle)
        {
            if (vehicleHandle == 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashSetVehicleOnGroundProperly, vehicleHandle, 5.0f);
        }
    }
}
