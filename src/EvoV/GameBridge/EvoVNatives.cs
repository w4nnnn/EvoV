using System;
using GTA.Math;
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
        private const ulong HashClearPedTasks = 0xE1EF3C1216AFF2CDUL;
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

        // NPC AI, extortion, witness detection, and BOLO search (Gen9 natives_gen9.json)
        private const ulong HashGetEntityPlayerIsFreeAimingAt = 0x2975C866E6713290UL;
        private const ulong HashIsPlayerFreeAiming = 0x2E397FD2ECD37C87UL;
        private const ulong HashIsPlayerTargetingAnything = 0x78CFE51896B6B8A4UL;
        private const ulong HashGetPedType = 0xFF059E1E4C01E63CUL;
        private const ulong HashGetPedRelationshipGroupHash = 0x7DBDD04862D95F04UL;
        private const ulong HashGetPedDrawableVariation = 0x67F3780DD425D4FCUL;
        private const ulong HashGetPedTextureVariation = 0x04A355E041E004E6UL;
        private const ulong HashGetPedPropIndex = 0x898CC20EA75BACD8UL;
        private const ulong HashGetPedPropTextureIndex = 0xE131A28626F81AB2UL;
        private const ulong HashGetNameOfZone = 0xCD90657D4C30E1CAUL;
        private const ulong HashSetPedMoney = 0xA9C8960E8684C1B5UL;
        private const ulong HashCreateMoneyPickups = 0x0589B5E791CE9B2BUL;
        private const ulong HashIsPedShooting = 0x34616828CD07F1A1UL;
        private const ulong HashIsPedJacking = 0x4AE4FF911DFB61DAUL;
        private const ulong HashHasEntityClearLosToEntityInFront = 0x0267D00AF114F17AUL;
        private const ulong HashHasEntityClearLosToEntityAdjustForCover = 0x394BDE2A7BBA031EUL;
        private const ulong HashTaskHandsUp = 0xF2EAB31979A7F910UL;
        private const ulong HashTaskReactAndFleePed = 0x72C896464915D1B1UL;
        private const ulong HashTaskUseMobilePhoneTimed = 0x5EE02954A14C69DBUL;
        private const ulong HashTaskGoToCoordAnyMeans = 0x5BC448CB78FA3E88UL;
        private const ulong HashTaskFollowNavMeshToCoord = 0x15D3A79D4E44B913UL;
        private const ulong HashTaskCombatPed = 0xF166E48407BAC484UL;
        private const ulong HashGetVehicleColours = 0xA19435F193E081ACUL;
        private const ulong HashGetVehicleNumberPlateText = 0x7CE1CCB9B293020EUL;
        private const ulong HashCreatePed = 0xD49F9B0955C367DEUL;
        private const ulong HashGetClosestVehicleNode = 0x240A18690AE96513UL;
        private const ulong HashGetSafeCoordForPed = 0xB61C8E878A4199CAUL;
        private const ulong HashSetPlayerWantedLevel = 0x39FF19C64EF7DA5BUL;
        private const ulong HashSetPlayerWantedLevelNow = 0xE0A7D1E497FFCD6FUL;
        private const ulong HashGetPlayerWantedLevel = 0xE28E54788CE8F12DUL;
        private const ulong HashGetPlayerWantedCentrePosition = 0x0C92BA89F1AF26F8UL;
        private const ulong HashArePlayerStarsGreyedOut = 0x0A6EB355EE14A2DBUL;
        private const ulong HashSetPedAsNoLongerNeeded = 0x2595DD4236549CE3UL;
        private const ulong HashAddBlipForEntity = 0x5CDE92C702A8FCE7UL;
        private const ulong HashAddBlipForRadius = 0x46818D79B1F7499AUL;
        private const ulong HashSetBlipSprite = 0xDF735600A4696DAFUL;
        private const ulong HashSetBlipColour = 0x03D7FB09E75D6B7EUL;
        private const ulong HashSetBlipAlpha = 0x45FF974EEE1C8734UL;
        private const ulong HashRemoveBlip = 0x86A652570E5F25DDUL;
        private const ulong HashGetHashKey = 0xD24D37CC275948CCUL;
        private const ulong HashGiveWeaponToPed = 0xBF0FD6E56C964FCBUL;
        private const ulong HashSetPedAsCop = 0xBB03C38DD3FB7FFDUL;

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

        public static bool TryGetEntityPlayerIsFreeAimingAt(int playerId, out int entityHandle)
        {
            using (var outArg = new OutputArgument())
            {
                bool ok = Function.Call<bool>((Hash)HashGetEntityPlayerIsFreeAimingAt, playerId, outArg);
                entityHandle = ok ? outArg.GetResult<int>() : 0;
                return ok && entityHandle != 0;
            }
        }

        public static bool IsPlayerFreeAiming(int playerId)
        {
            return Function.Call<bool>((Hash)HashIsPlayerFreeAiming, playerId);
        }

        public static bool IsPlayerTargetingAnything(int playerId)
        {
            return Function.Call<bool>((Hash)HashIsPlayerTargetingAnything, playerId);
        }

        public static int GetPedType(int pedHandle)
        {
            return pedHandle == 0 ? 0 : Function.Call<int>((Hash)HashGetPedType, pedHandle);
        }

        public static uint GetPedRelationshipGroupHash(int pedHandle)
        {
            return pedHandle == 0 ? 0u : unchecked((uint)Function.Call<int>((Hash)HashGetPedRelationshipGroupHash, pedHandle));
        }

        public static int GetPedDrawableVariation(int pedHandle, int componentId)
        {
            return pedHandle == 0 ? 0 : Function.Call<int>((Hash)HashGetPedDrawableVariation, pedHandle, componentId);
        }

        public static int GetPedTextureVariation(int pedHandle, int componentId)
        {
            return pedHandle == 0 ? 0 : Function.Call<int>((Hash)HashGetPedTextureVariation, pedHandle, componentId);
        }

        public static int GetPedPropIndex(int pedHandle, int propId)
        {
            return pedHandle == 0 ? -1 : Function.Call<int>((Hash)HashGetPedPropIndex, pedHandle, propId, 0);
        }

        public static int GetPedPropTextureIndex(int pedHandle, int propId)
        {
            return pedHandle == 0 ? -1 : Function.Call<int>((Hash)HashGetPedPropTextureIndex, pedHandle, propId);
        }

        public static string GetNameOfZone(float x, float y, float z)
        {
            return Function.Call<string>((Hash)HashGetNameOfZone, x, y, z) ?? string.Empty;
        }

        public static void SetPedMoney(int pedHandle, int amount)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedMoney, pedHandle, Math.Max(0, amount));
        }

        public static void CreateMoneyPickups(float x, float y, float z, int value, int amount = 1, uint modelHash = 0)
        {
            Function.Call((Hash)HashCreateMoneyPickups, x, y, z, Math.Max(0, value), Math.Max(1, amount), unchecked((int)modelHash));
        }

        public static bool IsPedShooting(int pedHandle)
        {
            return pedHandle != 0 && Function.Call<bool>((Hash)HashIsPedShooting, pedHandle);
        }

        public static bool IsPedJacking(int pedHandle)
        {
            return pedHandle != 0 && Function.Call<bool>((Hash)HashIsPedJacking, pedHandle);
        }

        public static bool HasEntityClearLosToEntityInFront(int observerHandle, int targetHandle)
        {
            return observerHandle != 0 && targetHandle != 0 &&
                   Function.Call<bool>((Hash)HashHasEntityClearLosToEntityInFront, observerHandle, targetHandle);
        }

        public static bool HasEntityClearLosToEntityAdjustForCover(int observerHandle, int targetHandle, int traceType = 275)
        {
            return observerHandle != 0 && targetHandle != 0 &&
                   Function.Call<bool>((Hash)HashHasEntityClearLosToEntityAdjustForCover, observerHandle, targetHandle, traceType);
        }

        public static void TaskHandsUp(int pedHandle, int durationMs, int facingPedHandle = 0, int timeToFacePedMs = -1)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskHandsUp, pedHandle, durationMs, facingPedHandle, timeToFacePedMs, 0);
        }

        public static void TaskReactAndFleePed(int pedHandle, int fleeTargetHandle)
        {
            if (pedHandle == 0 || fleeTargetHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskReactAndFleePed, pedHandle, fleeTargetHandle);
        }

        public static void TaskUseMobilePhoneTimed(int pedHandle, int durationMs)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskUseMobilePhoneTimed, pedHandle, durationMs);
        }

        public static void TaskGoToCoordAnyMeans(int pedHandle, float x, float y, float z, float moveBlendRatio = 2.0f)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskGoToCoordAnyMeans, pedHandle, x, y, z, moveBlendRatio, 0, false, 786603, 0f);
        }

        public static void TaskFollowNavMeshToCoord(int pedHandle, float x, float y, float z, float moveBlendRatio = 1.65f, int timeBeforeWarp = -1)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskFollowNavMeshToCoord, pedHandle, x, y, z, moveBlendRatio, timeBeforeWarp, 0.25f, 0, 40000.0f);
        }

        public static void TaskCombatPed(int pedHandle, int targetPedHandle)
        {
            if (pedHandle == 0 || targetPedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskCombatPed, pedHandle, targetPedHandle, 0, 16);
        }

        public static void GetVehicleColours(int vehicleHandle, out int primaryColor, out int secondaryColor)
        {
            if (vehicleHandle == 0)
            {
                primaryColor = 0;
                secondaryColor = 0;
                return;
            }

            using (var primaryArg = new OutputArgument())
            using (var secondaryArg = new OutputArgument())
            {
                Function.Call((Hash)HashGetVehicleColours, vehicleHandle, primaryArg, secondaryArg);
                primaryColor = primaryArg.GetResult<int>();
                secondaryColor = secondaryArg.GetResult<int>();
            }
        }

        public static string GetVehicleNumberPlateText(int vehicleHandle)
        {
            return vehicleHandle == 0
                ? string.Empty
                : (Function.Call<string>((Hash)HashGetVehicleNumberPlateText, vehicleHandle) ?? string.Empty);
        }

        public static int CreatePed(int pedType, uint modelHash, float x, float y, float z, float heading)
        {
            return Function.Call<int>((Hash)HashCreatePed, pedType, unchecked((int)modelHash), x, y, z, heading, false, false);
        }

        public static bool TryGetClosestVehicleNode(float x, float y, float z, out Vector3 position)
        {
            using (var outArg = new OutputArgument())
            {
                bool ok = Function.Call<bool>((Hash)HashGetClosestVehicleNode, x, y, z, outArg, 1, 3.0f, 0f);
                position = ok ? outArg.GetResult<Vector3>() : Vector3.Zero;
                return ok;
            }
        }

        public static bool TryGetSafeCoordForPed(float x, float y, float z, out Vector3 position)
        {
            using (var outArg = new OutputArgument())
            {
                bool ok = Function.Call<bool>((Hash)HashGetSafeCoordForPed, x, y, z, true, outArg, 0);
                position = ok ? outArg.GetResult<Vector3>() : Vector3.Zero;
                return ok;
            }
        }

        public static void SetPlayerWantedLevel(int playerId, int wantedLevel, bool disableNoMission = false)
        {
            Function.Call((Hash)HashSetPlayerWantedLevel, playerId, wantedLevel, disableNoMission);
        }

        public static void SetPlayerWantedLevelNow(int playerId)
        {
            Function.Call((Hash)HashSetPlayerWantedLevelNow, playerId, false);
        }

        public static int GetPlayerWantedLevel(int playerId)
        {
            return Function.Call<int>((Hash)HashGetPlayerWantedLevel, playerId);
        }

        public static Vector3 GetPlayerWantedCentrePosition(int playerId)
        {
            return Function.Call<Vector3>((Hash)HashGetPlayerWantedCentrePosition, playerId);
        }

        public static bool ArePlayerStarsGreyedOut(int playerId)
        {
            return Function.Call<bool>((Hash)HashArePlayerStarsGreyedOut, playerId);
        }

        public static void SetPedAsNoLongerNeeded(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return;
            }

            using (var arg = OutputArgument.Init(pedHandle))
            {
                Function.Call((Hash)HashSetPedAsNoLongerNeeded, arg);
            }
        }

        public static int AddBlipForEntity(int entityHandle)
        {
            return entityHandle == 0 ? 0 : Function.Call<int>((Hash)HashAddBlipForEntity, entityHandle);
        }

        public static int AddBlipForRadius(float x, float y, float z, float radius)
        {
            return Function.Call<int>((Hash)HashAddBlipForRadius, x, y, z, radius);
        }

        public static void SetBlipSprite(int blipHandle, int spriteId)
        {
            if (blipHandle != 0)
            {
                Function.Call((Hash)HashSetBlipSprite, blipHandle, spriteId);
            }
        }

        public static void SetBlipColour(int blipHandle, int color)
        {
            if (blipHandle != 0)
            {
                Function.Call((Hash)HashSetBlipColour, blipHandle, color);
            }
        }

        public static void SetBlipAlpha(int blipHandle, int alpha)
        {
            if (blipHandle != 0)
            {
                Function.Call((Hash)HashSetBlipAlpha, blipHandle, alpha);
            }
        }

        public static void RemoveBlip(int blipHandle)
        {
            if (blipHandle == 0)
            {
                return;
            }

            using (var arg = OutputArgument.Init(blipHandle))
            {
                Function.Call((Hash)HashRemoveBlip, arg);
            }
        }

        public static uint GetHashKey(string value)
        {
            return string.IsNullOrEmpty(value) ? 0u : unchecked((uint)Function.Call<int>((Hash)HashGetHashKey, value));
        }

        public static void GiveWeaponToPed(int pedHandle, uint weaponHash, int ammoCount, bool isHidden = false, bool forceInHand = true)
        {
            if (pedHandle == 0 || weaponHash == 0u)
            {
                return;
            }

            Function.Call((Hash)HashGiveWeaponToPed, pedHandle, unchecked((int)weaponHash), ammoCount, isHidden, forceInHand);
        }

        public static void SetPedAsCop(int pedHandle, bool toggle)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedAsCop, pedHandle, toggle);
            }
        }

        private const ulong HashCreateVehicle = 0xAF35D0D2583051B0UL;
        private const ulong HashSetPedIntoVehicle = 0xF75B0D629E1C063DUL;
        private const ulong HashTaskEnterVehicle = 0xC20E50AA46D09CA8UL;
        private const ulong HashTaskLeaveVehicle = 0xD3DBCE61A490BE02UL;
        private const ulong HashTaskVehicleDriveToCoordLongrange = 0x158BB33F920D360CUL;
        private const ulong HashIsPedInVehicle = 0xA3EE4A07279BB9DBUL;
        private const ulong HashSetVehicleSiren = 0xF4924635A19EB37DUL;
        private const ulong HashSetVehicleAsNoLongerNeeded = 0x629BFA74418D6239UL;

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

        private const ulong HashSetPedRelationshipGroupHash = 0xC80A74AC829DDD92UL;
        private const ulong HashSetEntityAsMissionEntity = 0xAD738C3085FE7E11UL;
        private const ulong HashSetDriverAggressiveness = 0xA731F608CA104E3CUL;
        private const ulong HashSetDriverAbility = 0xB195FFA8042FC5C3UL;
        private const ulong HashSetPedCombatAttributes = 0x9F7794730795E019UL;
        private const ulong HashSetPedCombatMovement = 0x4D9CA1009AFBD057UL;
        private const ulong HashSetPedCombatRange = 0x3C606747B23E497BUL;
        private const ulong HashSetPedAccuracy = 0x7AEFB85C1D49DEB6UL;
        private const ulong HashSetPedFiringPattern = 0x9AC577F5A12AD8A9UL;
        private const ulong HashSetPedSeeingRange = 0xF29CF591C4BF6CEEUL;
        private const ulong HashSetPedHearingRange = 0x33A8F7F7D5F7F33CUL;
        private const ulong HashSetPedVisualFieldMinAngle = 0x2DB492222FB21E26UL;
        private const ulong HashSetPedVisualFieldMaxAngle = 0x70793BDCA1E854D4UL;

        public static void SetPedRelationshipGroupHash(int pedHandle, uint groupHash)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetPedRelationshipGroupHash, pedHandle, unchecked((int)groupHash));
        }

        public static void SetEntityAsMissionEntity(int entityHandle, bool scriptHostObject, bool grabFromOtherScript)
        {
            if (entityHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetEntityAsMissionEntity, entityHandle, scriptHostObject, grabFromOtherScript);
        }

        public static void SetDriverAggressiveness(int driverHandle, float aggressiveness)
        {
            if (driverHandle != 0)
            {
                Function.Call((Hash)HashSetDriverAggressiveness, driverHandle, aggressiveness);
            }
        }

        public static void SetDriverAbility(int driverHandle, float ability)
        {
            if (driverHandle != 0)
            {
                Function.Call((Hash)HashSetDriverAbility, driverHandle, ability);
            }
        }

        public static void SetPedCombatAttributes(int pedHandle, int attributeId, bool enabled)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedCombatAttributes, pedHandle, attributeId, enabled);
            }
        }

        public static void SetPedCombatMovement(int pedHandle, int combatMovement)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedCombatMovement, pedHandle, combatMovement);
            }
        }

        public static void SetPedCombatRange(int pedHandle, int combatRange)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedCombatRange, pedHandle, combatRange);
            }
        }

        public static void SetPedAccuracy(int pedHandle, int accuracy)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedAccuracy, pedHandle, accuracy);
            }
        }

        public static void SetPedFiringPattern(int pedHandle, uint patternHash)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedFiringPattern, pedHandle, unchecked((int)patternHash));
            }
        }

        public static void SetPedSeeingRange(int pedHandle, float range)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedSeeingRange, pedHandle, range);
            }
        }

        public static void SetPedHearingRange(int pedHandle, float range)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedHearingRange, pedHandle, range);
            }
        }

        public static void SetPedVisualFieldAngles(int pedHandle, float minAngle, float maxAngle)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedVisualFieldMinAngle, pedHandle, minAngle);
                Function.Call((Hash)HashSetPedVisualFieldMaxAngle, pedHandle, maxAngle);
            }
        }
    }
}
