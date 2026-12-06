using System;
using GTA.Math;
using GTA.Native;

namespace EvoV.GameBridge
{
    public static partial class EvoVNatives
    {
        // Wanted level & player ID
        private const ulong HashSetMaxWantedLevel = 0xAA5F02DB48D704B9UL;
        private const ulong HashPlayerId = 0x4F8644AF03D0E0D6UL;
        private const ulong HashClearPlayerWantedLevel = 0xB302540597885499UL;

        // Blip inspection & display
        private const ulong HashGetFirstBlipInfoId = 0x1BEDE233E6CD2A1FUL;
        private const ulong HashGetNextBlipInfoId = 0x14F96AA50D6FBEA7UL;
        private const ulong HashDoesBlipExist = 0xA6DB27D19ECBB7DAUL;
        private const ulong HashGetBlipSprite = 0x1FC877464A04FC4FUL;
        private const ulong HashGetBlipInfoIdDisplay = 0x1E314167F701DC3BUL;
        private const ulong HashSetBlipDisplay = 0x9029B2F3DA924928UL;

        // Per-frame world density multipliers
        private const ulong HashSetPedDensityMultiplierThisFrame = 0x95E3D6257B166CF2UL;
        private const ulong HashSetScenarioPedDensityMultiplierThisFrame = 0x7A556143A1C03898UL;
        private const ulong HashSetVehicleDensityMultiplierThisFrame = 0x245A6883D966D537UL;
        private const ulong HashSetRandomVehicleDensityMultiplierThisFrame = 0xB3B3359379FE77D3UL;
        private const ulong HashSetParkedVehicleDensityMultiplierThisFrame = 0xEAE6DCC7EEE3DB1DUL;

        public static void SetMaxWantedLevel(int maxWantedLevel)
        {
            int clamped = maxWantedLevel < 0 ? 0 : (maxWantedLevel > 5 ? 5 : maxWantedLevel);
            Function.Call((Hash)HashSetMaxWantedLevel, clamped);
        }

        public static int GetPlayerId()
        {
            return Function.Call<int>((Hash)HashPlayerId);
        }

        public static void ClearPlayerWantedLevel()
        {
            ClearPlayerWantedLevel(GetPlayerId());
        }

        public static void ClearPlayerWantedLevel(int playerId)
        {
            Function.Call((Hash)HashClearPlayerWantedLevel, playerId);
        }

        public static int GetFirstBlipInfoId(int blipSprite)
        {
            return Function.Call<int>((Hash)HashGetFirstBlipInfoId, blipSprite);
        }

        public static int GetNextBlipInfoId(int blipSprite)
        {
            return Function.Call<int>((Hash)HashGetNextBlipInfoId, blipSprite);
        }

        public static bool DoesBlipExist(int blipHandle)
        {
            if (blipHandle == 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashDoesBlipExist, blipHandle);
        }

        public static int GetBlipSprite(int blipHandle)
        {
            if (blipHandle == 0)
            {
                return 0;
            }

            return Function.Call<int>((Hash)HashGetBlipSprite, blipHandle);
        }

        public static int GetBlipInfoIdDisplay(int blipHandle)
        {
            if (blipHandle == 0)
            {
                return 0;
            }

            return Function.Call<int>((Hash)HashGetBlipInfoIdDisplay, blipHandle);
        }

        public static void SetBlipDisplay(int blipHandle, int displayId)
        {
            if (blipHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetBlipDisplay, blipHandle, displayId);
        }

        public static void SetPedDensityMultiplierThisFrame(float multiplier)
        {
            Function.Call((Hash)HashSetPedDensityMultiplierThisFrame, multiplier);
        }

        public static void SetScenarioPedDensityMultiplierThisFrame(float ambientMultiplier, float scenarioMultiplier)
        {
            Function.Call((Hash)HashSetScenarioPedDensityMultiplierThisFrame, ambientMultiplier, scenarioMultiplier);
        }

        public static void SetVehicleDensityMultiplierThisFrame(float multiplier)
        {
            Function.Call((Hash)HashSetVehicleDensityMultiplierThisFrame, multiplier);
        }

        public static void SetRandomVehicleDensityMultiplierThisFrame(float multiplier)
        {
            Function.Call((Hash)HashSetRandomVehicleDensityMultiplierThisFrame, multiplier);
        }

        public static void SetParkedVehicleDensityMultiplierThisFrame(float multiplier)
        {
            Function.Call((Hash)HashSetParkedVehicleDensityMultiplierThisFrame, multiplier);
        }
    }
}
