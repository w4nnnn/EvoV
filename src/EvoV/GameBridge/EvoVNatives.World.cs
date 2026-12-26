using System;
using GTA.Math;
using GTA.Native;

namespace EvoV.GameBridge
{
    public static partial class EvoVNatives
    {
        // Survival, resurrection, positioning, and loadout
        private const ulong HashResurrectPed = 0x71BC8E838B9C6035UL;
        private const ulong HashReviveInjuredPed = 0x8D8ACD8388CD99CEUL;
        private const ulong HashNetworkResurrectLocalPlayer = 0xEA23C49EAA83ACFBUL;
        private const ulong HashIsPedInjured = 0x84A2DD9AC37C35C1UL;
        private const ulong HashIsPlayerDead = 0x424D4687FA1E5652UL;
        private const ulong HashSetEntityCoordsNoOffset = 0x239A3351AC1DA385UL;
        private const ulong HashSetEntityHeading = 0x8E2530AA8ADA980EUL;
        private const ulong HashSetEntityHealth = 0x6B76DC1F3AE6E6A3UL;
        private const ulong HashClearPedTasksImmediately = 0xAAA34F8A7CB32098UL;
        private const ulong HashClearPedTasks = 0xE1EF3C1216AFF2CDUL;
        private const ulong HashResetPedVisibleDamage = 0x3AC1F7B898F30C05UL;
        private const ulong HashClearPedBloodDamage = 0x8FE22675A5A45817UL;
        private const ulong HashRequestCollisionAtCoord = 0x07503F7948F491A7UL;
        private const ulong HashRequestPathNodesInAreaThisFrame = 0x07FB139B592FA687UL;
        private const ulong HashGiveWeaponComponentToPed = 0xD966D51AA5B28BB9UL;
        private const ulong HashDoesWeaponTakeWeaponComponent = 0x5CEE3DF569CECAB0UL;
        private const ulong HashSetPedAmmo = 0x14E56BC5B5DB6A19UL;
        private const ulong HashSetPlayerSprint = 0xA01B8075D8B92DF4UL;
        private const ulong HashRestorePlayerStamina = 0xA352C1B864CAFD33UL;
        private const ulong HashSetPlayerHealthRechargeMultiplier = 0x5DB660B38DD98A31UL;

        // UI, HUD, and character creator preview lighting
        private const ulong HashDrawLightWithRange = 0xF2A1B2771A01DBD4UL;
        private const ulong HashRequestScaleformMovie = 0x11FE353CF9733E6FUL;
        private const ulong HashHasScaleformMovieLoaded = 0x85F01B8D5B90570EUL;
        private const ulong HashBeginScaleformMovieMethod = 0xF6E48914C7A8694EUL;
        private const ulong HashScaleformMovieMethodAddParamInt = 0xC3D0841A0CC546A6UL;
        private const ulong HashEndScaleformMovieMethod = 0xC6796A8FFA375E53UL;

        // Player model streaming and assignment (non-yielding for script abort safety)
        private const ulong HashRequestModel = 0x963D27A58DF860ACUL;
        private const ulong HashHasModelLoaded = 0x98A4EB5D89A0C952UL;
        private const ulong HashSetPlayerModel = 0x00A1CADD00108836UL;
        private const ulong HashSetModelAsNoLongerNeeded = 0xE532F5D78798DAABUL;

        // Respawn game-state / pause menu recovery, streaming, and isolated wallet stats
        private const ulong HashForceGameStatePlaying = 0xC0AA53F866B3134DUL;
        private const ulong HashSetPauseMenuActive = 0xDF47FC56C71569CFUL;
        private const ulong HashDisplayHud = 0xA6294919E56FF02AUL;
        private const ulong HashDisplayRadar = 0xA0EBB943C300E693UL;
        private const ulong HashSetBigmapActive = 0x231C8F89D0539D8FUL;
        private const ulong HashSetMinimapHideFow = 0xF8DEE0A5600CBB93UL;
        private const ulong HashHasCollisionLoadedAroundEntity = 0xE9676F61BC0B3321UL;
        private const ulong HashStatGetInt = 0x767FBC2AC802EF3DUL;
        private const ulong HashStatSetInt = 0xB3271D7AB655B441UL;
        private const ulong HashStatSetBlockSaves = 0xF434A10BA01C37D0UL;
        private const ulong HashSetPlayerCanCollectDroppedMoney = 0xCAC57395B151135FUL;
        private const ulong HashSetAmbientPedsDropMoney = 0x6B0E6172C9A4D902UL;

        // Interior streaming for character creator studio
        private const ulong HashGetInteriorAtCoords = 0xB0F7F8663821D9C3UL;
        private const ulong HashPinInteriorInMemory = 0x2CA429C029CCF247UL;
        private const ulong HashUnpinInterior = 0x261CCE7EED010641UL;
        private const ulong HashIsInteriorReady = 0x6726BDCCC1932F0EUL;
        private const ulong HashRefreshInterior = 0x41F37C3427C75AE0UL;
        private const ulong HashLoadScene = 0x4448EB75B4904BDBUL;

        public static bool IsPedInjured(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsPedInjured, pedHandle);
        }

        public static bool IsPlayerDead()
        {
            return IsPlayerDead(GetPlayerId());
        }

        public static bool IsPlayerDead(int playerId)
        {
            return Function.Call<bool>((Hash)HashIsPlayerDead, playerId);
        }

        public static void ResurrectPed(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashResurrectPed, pedHandle);
        }

        public static void ReviveInjuredPed(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashReviveInjuredPed, pedHandle);
        }

        public static void NetworkResurrectLocalPlayer(
            float x,
            float y,
            float z,
            float heading,
            bool leaveDeadPed = true,
            bool changeTime = false)
        {
            Function.Call(
                (Hash)HashNetworkResurrectLocalPlayer,
                x,
                y,
                z,
                heading,
                leaveDeadPed,
                changeTime,
                false,
                0,
                0);
        }

        public static void SetEntityCoordsNoOffset(
            int entityHandle,
            float x,
            float y,
            float z,
            bool xAxis = false,
            bool yAxis = false,
            bool zAxis = false)
        {
            if (entityHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetEntityCoordsNoOffset, entityHandle, x, y, z, xAxis, yAxis, zAxis);
        }

        public static void SetEntityHeading(int entityHandle, float heading)
        {
            if (entityHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetEntityHeading, entityHandle, heading);
        }

        public static void SetEntityHealth(int entityHandle, int health)
        {
            if (entityHandle == 0)
            {
                return;
            }

            int clamped = health < 0 ? 0 : health;
            Function.Call((Hash)HashSetEntityHealth, entityHandle, clamped, 0, 0);
        }

        public static void ClearPedTasksImmediately(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashClearPedTasksImmediately, pedHandle);
        }

        public static void ClearPedTasks(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashClearPedTasks, pedHandle);
        }

        public static void ResetPedVisibleDamage(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashResetPedVisibleDamage, pedHandle);
        }

        public static void ClearPedBloodDamage(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashClearPedBloodDamage, pedHandle);
        }

        public static void RequestCollisionAtCoord(float x, float y, float z)
        {
            Function.Call((Hash)HashRequestCollisionAtCoord, x, y, z);
        }

        public static bool RequestPathNodesInAreaThisFrame(float x1, float y1, float x2, float y2)
        {
            float minX = Math.Min(x1, x2);
            float maxX = Math.Max(x1, x2);
            float minY = Math.Min(y1, y2);
            float maxY = Math.Max(y1, y2);
            return Function.Call<bool>((Hash)HashRequestPathNodesInAreaThisFrame, minX, minY, maxX, maxY);
        }

        public static void GiveWeaponComponentToPed(int pedHandle, uint weaponHash, uint componentHash)
        {
            if (pedHandle == 0 || weaponHash == 0 || componentHash == 0)
            {
                return;
            }

            Function.Call((Hash)HashGiveWeaponComponentToPed, pedHandle, weaponHash, componentHash);
        }

        public static bool DoesWeaponTakeWeaponComponent(uint weaponHash, uint componentHash)
        {
            if (weaponHash == 0 || componentHash == 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashDoesWeaponTakeWeaponComponent, weaponHash, componentHash);
        }

        public static void SetPedAmmo(int pedHandle, uint weaponHash, int ammo)
        {
            if (pedHandle == 0 || weaponHash == 0)
            {
                return;
            }

            int clampedAmmo = ammo < 0 ? 0 : ammo;
            Function.Call((Hash)HashSetPedAmmo, pedHandle, weaponHash, clampedAmmo, false);
        }

        public static void DrawLightWithRange(
            float posX,
            float posY,
            float posZ,
            int colorR,
            int colorG,
            int colorB,
            float range,
            float intensity)
        {
            int r = colorR < 0 ? 0 : (colorR > 255 ? 255 : colorR);
            int g = colorG < 0 ? 0 : (colorG > 255 ? 255 : colorG);
            int b = colorB < 0 ? 0 : (colorB > 255 ? 255 : colorB);
            float safeRange = range < 0f ? 0f : range;
            float safeIntensity = intensity < 0f ? 0f : intensity;

            Function.Call(
                (Hash)HashDrawLightWithRange,
                posX,
                posY,
                posZ,
                r,
                g,
                b,
                safeRange,
                safeIntensity);
        }

        public static void RequestModel(int modelHash)
        {
            if (modelHash == 0)
            {
                return;
            }

            Function.Call((Hash)HashRequestModel, modelHash);
        }

        public static bool HasModelLoaded(int modelHash)
        {
            if (modelHash == 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashHasModelLoaded, modelHash);
        }

        public static void SetPlayerModel(int playerId, int modelHash)
        {
            if (modelHash == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPlayerModel, playerId, modelHash);
        }

        public static void SetModelAsNoLongerNeeded(int modelHash)
        {
            if (modelHash == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetModelAsNoLongerNeeded, modelHash);
        }

        public static void ForceGameStatePlaying()
        {
            Function.Call((Hash)HashForceGameStatePlaying);
        }

        public static void SetPauseMenuActive(bool toggle)
        {
            Function.Call((Hash)HashSetPauseMenuActive, toggle);
        }

        public static void DisplayHud(bool toggle)
        {
            Function.Call((Hash)HashDisplayHud, toggle);
        }

        public static void DisplayRadar(bool toggle)
        {
            Function.Call((Hash)HashDisplayRadar, toggle);
        }

        /// <summary>
        /// Toggles the expanded GTA V minimap (<c>HUD::SET_BIGMAP_ACTIVE</c>). Calling
        /// <c>(true, false)</c> followed by <c>(false, false)</c> forces RAGE to refresh
        /// blank/dark radar tiles after applying <c>SETUP_HEALTH_ARMOUR(3)</c> on Sandbox entry.
        /// </summary>
        public static void SetBigmapActive(bool toggleBigMap, bool showFullMap)
        {
            Function.Call((Hash)HashSetBigmapActive, toggleBigMap, showFullMap);
        }

        public static void SetMinimapHideFow(bool toggle)
        {
            Function.Call((Hash)HashSetMinimapHideFow, toggle);
        }

        public static bool HasCollisionLoadedAroundEntity(int entityHandle)
        {
            if (entityHandle == 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashHasCollisionLoadedAroundEntity, entityHandle);
        }

        public static bool TryStatGetInt(uint statHash, out int value)
        {
            using (var outArg = new OutputArgument())
            {
                bool ok = Function.Call<bool>((Hash)HashStatGetInt, statHash, outArg, -1);
                value = outArg.GetResult<int>();
                return ok;
            }
        }

        public static bool StatSetInt(uint statHash, int value, bool save = true)
        {
            return Function.Call<bool>((Hash)HashStatSetInt, statHash, value, save);
        }

        public static void StatSetBlockSaves(bool toggle)
        {
            Function.Call((Hash)HashStatSetBlockSaves, toggle);
        }

        public static void SetPlayerCanCollectDroppedMoney(int playerId, bool toggle)
        {
            Function.Call((Hash)HashSetPlayerCanCollectDroppedMoney, playerId, toggle);
        }

        public static void SetAmbientPedsDropMoney(bool toggle)
        {
            Function.Call((Hash)HashSetAmbientPedsDropMoney, toggle);
        }

        public static int GetInteriorAtCoords(float x, float y, float z)
        {
            return Function.Call<int>((Hash)HashGetInteriorAtCoords, x, y, z);
        }

        public static void PinInteriorInMemory(int interior)
        {
            if (interior <= 0)
            {
                return;
            }

            Function.Call((Hash)HashPinInteriorInMemory, interior);
        }

        public static void UnpinInterior(int interior)
        {
            if (interior <= 0)
            {
                return;
            }

            Function.Call((Hash)HashUnpinInterior, interior);
        }

        public static bool IsInteriorReady(int interior)
        {
            if (interior <= 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsInteriorReady, interior);
        }

        public static void RefreshInterior(int interior)
        {
            if (interior <= 0)
            {
                return;
            }

            Function.Call((Hash)HashRefreshInterior, interior);
        }

        public static void LoadScene(float x, float y, float z)
        {
            Function.Call((Hash)HashLoadScene, x, y, z);
        }

        public static int RequestScaleformMovie(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return 0;
            }

            return Function.Call<int>((Hash)HashRequestScaleformMovie, name);
        }

        public static bool HasScaleformMovieLoaded(int scaleformHandle)
        {
            if (scaleformHandle <= 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashHasScaleformMovieLoaded, scaleformHandle);
        }

        /// <summary>
        /// Sets the native minimap health/armor/special bar style via Scaleform
        /// <c>SETUP_HEALTH_ARMOUR</c> (3 = hidden, 0 = default GTA V bars).
        /// </summary>
        public static bool SetMinimapHealthArmorStyle(int scaleformHandle, int style)
        {
            if (scaleformHandle <= 0 || !HasScaleformMovieLoaded(scaleformHandle))
            {
                return false;
            }

            if (!Function.Call<bool>((Hash)HashBeginScaleformMovieMethod, scaleformHandle, "SETUP_HEALTH_ARMOUR"))
            {
                return false;
            }

            Function.Call((Hash)HashScaleformMovieMethodAddParamInt, style);
            Function.Call((Hash)HashEndScaleformMovieMethod);
            return true;
        }

        public static void SetPlayerSprint(int playerHandle, bool enabled)
        {
            Function.Call((Hash)HashSetPlayerSprint, playerHandle, enabled);
        }

        public static void RestorePlayerStamina(int playerHandle, float percent)
        {
            float clamped = percent < 0f ? 0f : (percent > 100f ? 100f : percent);
            Function.Call((Hash)HashRestorePlayerStamina, playerHandle, clamped);
        }

        public static void SetPlayerHealthRechargeMultiplier(int playerHandle, float multiplier)
        {
            float clamped = multiplier < 0f ? 0f : (multiplier > 2f ? 2f : multiplier);
            Function.Call((Hash)HashSetPlayerHealthRechargeMultiplier, playerHandle, clamped);
        }

        private const ulong HashGetClosestObjectOfType = 0xE143FA2249364369UL;

        /// <summary>
        /// Returns the handle of the closest world object matching <paramref name="modelHash"/>
        /// within <paramref name="radius"/> meters of the given coordinates, or 0 if none found.
        /// </summary>
        public static int GetClosestObjectOfType(float x, float y, float z, float radius, uint modelHash)
        {
            if (modelHash == 0u || radius <= 0f)
            {
                return 0;
            }

            return Function.Call<int>(
                (Hash)HashGetClosestObjectOfType,
                x, y, z, radius, unchecked((int)modelHash), false, false, false);
        }
    }
}
