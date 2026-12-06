using System;
using GTA.Native;

namespace EvoV.GameBridge
{
    /// <summary>
    /// Typed wrappers around GTA V Enhanced (Gen9) native hashes verified against natives_gen9.json and SHVDNE.
    /// </summary>
    public static class EvoVNatives
    {
        private const ulong HashSetPedHeadBlendData = 0x9414E18B9434C2FEUL;
        private const ulong HashSetPedMicroMorph = 0x71A5C1DBA060049EUL;
        private const ulong HashSetPedHairTint = 0x4CFFC65454C93A49UL;
        private const ulong HashSetHeadBlendEyeColor = 0x50B56988B170AFDFUL;
        private const ulong HashSetPedHeadOverlay = 0x48F44967FA05CC1EUL;
        private const ulong HashSetPedHeadOverlayTint = 0x497BF74A7B9CB952UL;
        private const ulong HashSetPedComponentVariation = 0x262B14F48D29DE80UL;
        private const ulong HashSetPedDefaultComponentVariation = 0x45EEE61580806D63UL;
        private const ulong HashSetPedPropIndex = 0x93376B65A266EB5FUL;
        private const ulong HashClearPedProp = 0x0943E5B8E078E76EUL;
        private const ulong HashIsPedComponentVariationValid = 0xE825F6B6CEA7671DUL;

        private const ulong HashGetNumberOfPedDrawableVariations = 0x27561561732A7842UL;
        private const ulong HashGetNumberOfPedTextureVariations = 0x8F7156A3142A6BADUL;
        private const ulong HashGetNumberOfPedPropDrawableVariations = 0x5FAF9754E789FB47UL;
        private const ulong HashGetNumberOfPedPropTextureVariations = 0xA6E7F1CEB523E171UL;
        private const ulong HashGetNumPedHairTints = 0xE5C0CF872C2AD150UL;
        private const ulong HashGetNumPedMakeupTints = 0xD1F7CA1535D22818UL;
        private const ulong HashGetPedHairTintColor = 0x4852FC386E2E1BB5UL;
        private const ulong HashGetPedMakeupTintColor = 0x013E5CFC38CD5387UL;
        private const ulong HashGetPedHeadOverlayNum = 0xCF1CE768BB43480EUL;

        // Sandbox isolation, player switch, death/arrest restart, and script suppression
        private const ulong HashDisableControlAction = 0xFE99B66D079CF6BCUL;
        private const ulong HashEnableControlAction = 0x351220255D64C155UL;
        private const ulong HashDisableAllControlActions = 0x5F4B6931816E599BUL;
        private const ulong HashIsDisabledControlJustPressed = 0x91AEF906BCA88877UL;
        private const ulong HashIsDisabledControlPressed = 0xE2587F8CBBD87B1DUL;
        private const ulong HashIsPlayerSwitchInProgress = 0xD9D2CFFF49FAB35FUL;
        private const ulong HashStopPlayerSwitch = 0x95C0A5BBDC189AA1UL;
        private const ulong HashClearCodeRequestedAutosave = 0x06462A961E94B67CUL;
        private const ulong HashPauseDeathArrestRestart = 0x2C2B3493FBF51C71UL;
        private const ulong HashIgnoreNextRestart = 0x21FFB63D8C615361UL;
        private const ulong HashSetFadeOutAfterDeath = 0x4A18E01DF2C87B86UL;
        private const ulong HashSetFadeOutAfterArrest = 0x1E0B4DC0D990A4E7UL;
        private const ulong HashSetMissionFlag = 0xC4301E5121A0ED73UL;
        private const ulong HashSetRandomEventFlag = 0x971927086CFD2158UL;
        private const ulong HashTerminateAllScriptsWithThisName = 0x9DC711BC69C548DFUL;
        private const ulong HashGetNumberOfThreadsRunningScriptWithThisHash = 0x2C83A9DA6BFFC4F9UL;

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
        private const ulong HashResetPedVisibleDamage = 0x3AC1F7B898F30C05UL;
        private const ulong HashClearPedBloodDamage = 0x8FE22675A5A45817UL;
        private const ulong HashRequestCollisionAtCoord = 0x07503F7948F491A7UL;
        private const ulong HashGiveWeaponComponentToPed = 0xD966D51AA5B28BB9UL;
        private const ulong HashDoesWeaponTakeWeaponComponent = 0x5CEE3DF569CECAB0UL;
        private const ulong HashSetPedAmmo = 0x14E56BC5B5DB6A19UL;

        // UI, HUD, and character creator preview lighting
        private const ulong HashDrawLightWithRange = 0xF2A1B2771A01DBD4UL;
        private const ulong HashHideHudComponentThisFrame = 0x6806C51AD12B83B8UL;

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

        public static void SetPedHeadBlendData(
            int pedHandle,
            int shapeFirstId,
            int shapeSecondId,
            int shapeThirdId,
            int skinFirstId,
            int skinSecondId,
            int skinThirdId,
            float shapeMix,
            float skinMix,
            float thirdMix,
            bool isParent = false)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call(
                (Hash)HashSetPedHeadBlendData,
                pedHandle,
                shapeFirstId,
                shapeSecondId,
                shapeThirdId,
                skinFirstId,
                skinSecondId,
                skinThirdId,
                shapeMix,
                skinMix,
                thirdMix,
                isParent);
        }

        public static void SetPedMicroMorph(int pedHandle, int index, float scale)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedMicroMorph, pedHandle, index, scale);
        }

        public static void SetPedHairTint(int pedHandle, int colorId, int highlightColorId)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedHairTint, pedHandle, colorId, highlightColorId);
        }

        public static void SetHeadBlendEyeColor(int pedHandle, int index)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetHeadBlendEyeColor, pedHandle, index);
        }

        public static void SetPedHeadOverlay(int pedHandle, int overlayId, int index, float opacity)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedHeadOverlay, pedHandle, overlayId, index, opacity);
        }

        public static void SetPedHeadOverlayTint(
            int pedHandle,
            int overlayId,
            int colorType,
            int colorId,
            int secondColorId)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedHeadOverlayTint, pedHandle, overlayId, colorType, colorId, secondColorId);
        }

        public static void SetPedComponentVariation(
            int pedHandle,
            int componentId,
            int drawableId,
            int textureId,
            int paletteId = 0)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedComponentVariation, pedHandle, componentId, drawableId, textureId, paletteId);
        }

        public static void SetPedDefaultComponentVariation(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedDefaultComponentVariation, pedHandle);
        }

        public static void SetPedPropIndex(
            int pedHandle,
            int propId,
            int drawableId,
            int textureId,
            bool attach = true)
        {
            if (pedHandle == 0)
            {
                return;
            }

            // natives_gen9.json defines a 6th trailing Any p5 (unused in SHVDNE PedProp.cs; pass 0 cleanly).
            Function.Call((Hash)HashSetPedPropIndex, pedHandle, propId, drawableId, textureId, attach, 0);
        }

        public static void ClearPedProp(int pedHandle, int propId)
        {
            if (pedHandle == 0)
            {
                return;
            }

            // natives_gen9.json defines a 3rd trailing Any p2 (unused in SHVDNE PedProp.cs; pass 0 cleanly).
            Function.Call((Hash)HashClearPedProp, pedHandle, propId, 0);
        }

        public static bool IsPedComponentVariationValid(int pedHandle, int componentId, int drawableId, int textureId)
        {
            if (pedHandle == 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsPedComponentVariationValid, pedHandle, componentId, drawableId, textureId);
        }

        public static int GetNumDrawableVariations(int pedHandle, int componentId)
        {
            if (pedHandle == 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetNumberOfPedDrawableVariations, pedHandle, componentId));
        }

        public static int GetNumTextureVariations(int pedHandle, int componentId, int drawableId)
        {
            if (pedHandle == 0 || drawableId < 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetNumberOfPedTextureVariations, pedHandle, componentId, drawableId));
        }

        public static int GetNumPropDrawableVariations(int pedHandle, int propId)
        {
            if (pedHandle == 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetNumberOfPedPropDrawableVariations, pedHandle, propId));
        }

        public static int GetNumPropTextureVariations(int pedHandle, int propId, int drawableId)
        {
            if (pedHandle == 0 || drawableId < 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetNumberOfPedPropTextureVariations, pedHandle, propId, drawableId));
        }

        public static int GetNumHairTints()
        {
            return Math.Max(0, Function.Call<int>((Hash)HashGetNumPedHairTints));
        }

        public static int GetNumMakeupTints()
        {
            return Math.Max(0, Function.Call<int>((Hash)HashGetNumPedMakeupTints));
        }

        public static void GetPedHairTintColor(int hairColorIndex, out int r, out int g, out int b)
        {
            using (var outR = new OutputArgument())
            using (var outG = new OutputArgument())
            using (var outB = new OutputArgument())
            {
                Function.Call((Hash)HashGetPedHairTintColor, hairColorIndex, outR, outG, outB);
                r = ClampByte(outR.GetResult<int>());
                g = ClampByte(outG.GetResult<int>());
                b = ClampByte(outB.GetResult<int>());
            }
        }

        public static void GetPedMakeupTintColor(int makeupColorIndex, out int r, out int g, out int b)
        {
            using (var outR = new OutputArgument())
            using (var outG = new OutputArgument())
            using (var outB = new OutputArgument())
            {
                Function.Call((Hash)HashGetPedMakeupTintColor, makeupColorIndex, outR, outG, outB);
                r = ClampByte(outR.GetResult<int>());
                g = ClampByte(outG.GetResult<int>());
                b = ClampByte(outB.GetResult<int>());
            }
        }

        private static int ClampByte(int value)
        {
            return value < 0 ? 0 : (value > 255 ? 255 : value);
        }

        public static int GetHeadOverlayNum(int overlayId)
        {
            if (overlayId < 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetPedHeadOverlayNum, overlayId));
        }

        public static void DisableControlAction(int padIndex, int control, bool disableRelatedActions = true)
        {
            Function.Call((Hash)HashDisableControlAction, padIndex, control, disableRelatedActions);
        }

        public static void EnableControlAction(int padIndex, int control, bool enableRelatedActions = true)
        {
            Function.Call((Hash)HashEnableControlAction, padIndex, control, enableRelatedActions);
        }

        public static void DisableAllControlActions(int padIndex = 0)
        {
            Function.Call((Hash)HashDisableAllControlActions, padIndex);
        }

        public static bool IsDisabledControlJustPressed(int padIndex, int control)
        {
            return Function.Call<bool>((Hash)HashIsDisabledControlJustPressed, padIndex, control);
        }

        public static bool IsDisabledControlPressed(int padIndex, int control)
        {
            return Function.Call<bool>((Hash)HashIsDisabledControlPressed, padIndex, control);
        }

        public static bool IsPlayerSwitchInProgress()
        {
            return Function.Call<bool>((Hash)HashIsPlayerSwitchInProgress);
        }

        public static void StopPlayerSwitch()
        {
            Function.Call((Hash)HashStopPlayerSwitch);
        }

        public static void ClearCodeRequestedAutosave()
        {
            Function.Call((Hash)HashClearCodeRequestedAutosave);
        }

        public static void PauseDeathArrestRestart(bool toggle)
        {
            Function.Call((Hash)HashPauseDeathArrestRestart, toggle);
        }

        public static void IgnoreNextRestart(bool toggle)
        {
            Function.Call((Hash)HashIgnoreNextRestart, toggle);
        }

        public static void SetFadeOutAfterDeath(bool toggle)
        {
            Function.Call((Hash)HashSetFadeOutAfterDeath, toggle);
        }

        public static void SetFadeOutAfterArrest(bool toggle)
        {
            Function.Call((Hash)HashSetFadeOutAfterArrest, toggle);
        }

        public static void SetMissionFlag(bool toggle)
        {
            Function.Call((Hash)HashSetMissionFlag, toggle);
        }

        public static void SetRandomEventFlag(bool toggle)
        {
            Function.Call((Hash)HashSetRandomEventFlag, toggle);
        }

        public static void TerminateAllScriptsWithThisName(string scriptName)
        {
            if (string.IsNullOrWhiteSpace(scriptName))
            {
                return;
            }

            Function.Call((Hash)HashTerminateAllScriptsWithThisName, scriptName);
        }

        public static int GetNumberOfThreadsRunningScriptWithThisHash(uint scriptHash)
        {
            if (scriptHash == 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetNumberOfThreadsRunningScriptWithThisHash, scriptHash));
        }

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

        public static void HideHudComponentThisFrame(int componentId)
        {
            if (componentId < 0)
            {
                return;
            }

            Function.Call((Hash)HashHideHudComponentThisFrame, componentId);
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
    }
}
