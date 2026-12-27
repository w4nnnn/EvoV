using System;
using GTA.Math;
using GTA.Native;

namespace EvoV.GameBridge
{
    public static partial class EvoVNatives
    {
        // NPC AI, extortion, witness detection, and BOLO search (Gen9 natives_gen9.json)
        private const ulong HashGetEntityPlayerIsFreeAimingAt = 0x2975C866E6713290UL;
        private const ulong HashIsPlayerFreeAiming = 0x2E397FD2ECD37C87UL;
        private const ulong HashGetPedType = 0xFF059E1E4C01E63CUL;
        private const ulong HashGetPedRelationshipGroupHash = 0x7DBDD04862D95F04UL;
        private const ulong HashGetPedDrawableVariation = 0x67F3780DD425D4FCUL;
        private const ulong HashGetPedTextureVariation = 0x04A355E041E004E6UL;
        private const ulong HashGetPedPropIndex = 0x898CC20EA75BACD8UL;
        private const ulong HashGetNameOfZone = 0xCD90657D4C30E1CAUL;
        private const ulong HashGetPedMoney = 0x3F69145BBA87BAE7UL;
        private const ulong HashSetPedMoney = 0xA9C8960E8684C1B5UL;
        private const ulong HashCreateMoneyPickups = 0x0589B5E791CE9B2BUL;
        private const ulong HashIsPedShooting = 0x34616828CD07F1A1UL;
        private const ulong HashIsPedReloading = 0x24B100C68C645951UL;
        private const ulong HashIsPedJacking = 0x4AE4FF911DFB61DAUL;
        private const ulong HashHasEntityClearLosToEntityInFront = 0x0267D00AF114F17AUL;
        private const ulong HashHasEntityClearLosToEntityAdjustForCover = 0x394BDE2A7BBA031EUL;
        private const ulong HashHasEntityBeenDamagedByEntity = 0xC86D67D52A707CF8UL;
        private const ulong HashClearEntityLastDamageEntity = 0xA72CD9CA74A5ECBAUL;
        private const ulong HashTaskHandsUp = 0xF2EAB31979A7F910UL;
        private const ulong HashTaskSmartFleePed = 0x22B0D0E37CCB840DUL;
        private const ulong HashTaskFollowNavMeshToCoord = 0x15D3A79D4E44B913UL;
        private const ulong HashTaskGoStraightToCoord = 0xD76B57B44F1E6F8BUL;
        private const ulong HashSetEntityNoCollisionEntity = 0xA53ED5520C07654AUL;
        private const ulong HashTaskCombatPed = 0xF166E48407BAC484UL;
        private const ulong HashTaskTurnPedToFaceEntity = 0x5AD23D40115353ACUL;
        private const ulong HashPlayPedAmbientSpeechNative = 0x8E04FEDD28D42462UL;
        private const ulong HashTaskPlayAnim = 0xEA47FE3719165B94UL;
        private const ulong HashTaskStandStill = 0x919BE13EED931959UL;
        private const ulong HashTaskStartScenarioAtPosition = 0xFA4EFC79F69D4F07UL;
        private const ulong HashSetPedFleeAttributes = 0x70A2D1137C8ED7C9UL;
        private const ulong HashSetPedCombatAbility = 0xC7622C0D36B2FDA8UL;
        private const ulong HashSetPedAsEnemy = 0x02A0C9720B854BFAUL;
        private const ulong HashGetVehicleColours = 0xA19435F193E081ACUL;
        private const ulong HashGetVehicleNumberPlateText = 0x7CE1CCB9B293020EUL;
        private const ulong HashCreatePed = 0xD49F9B0955C367DEUL;
        private const ulong HashGetClosestVehicleNode = 0x240A18690AE96513UL;
        private const ulong HashGetNthClosestVehicleNodeWithHeading = 0x80CA6A8B6C094CC4UL;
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

        public static string GetNameOfZone(float x, float y, float z)
        {
            return Function.Call<string>((Hash)HashGetNameOfZone, x, y, z) ?? string.Empty;
        }

        public static int GetPedMoney(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return 0;
            }

            return Math.Max(0, Function.Call<int>((Hash)HashGetPedMoney, pedHandle));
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

        public static bool IsPedReloading(int pedHandle)
        {
            return pedHandle != 0 && Function.Call<bool>((Hash)HashIsPedReloading, pedHandle);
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

        public static bool HasEntityBeenDamagedByEntity(int entityHandle, int damagerHandle, bool checkWeapon = true)
        {
            return entityHandle != 0 && damagerHandle != 0 &&
                   Function.Call<bool>((Hash)HashHasEntityBeenDamagedByEntity, entityHandle, damagerHandle, checkWeapon);
        }

        public static void ClearEntityLastDamageEntity(int entityHandle)
        {
            if (entityHandle != 0)
            {
                Function.Call((Hash)HashClearEntityLastDamageEntity, entityHandle);
            }
        }

        public static void TaskHandsUp(int pedHandle, int durationMs, int facingPedHandle = 0, int timeToFacePedMs = -1)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskHandsUp, pedHandle, durationMs, facingPedHandle, timeToFacePedMs, 0);
        }

        public static void TaskSmartFleePed(
            int pedHandle,
            int fleeTargetHandle,
            float safeDistance = 150f,
            int fleeTimeMs = -1,
            bool preferPavements = false,
            bool updateToNearestHatedPed = false)
        {
            if (pedHandle == 0 || fleeTargetHandle == 0)
            {
                return;
            }

            Function.Call(
                (Hash)HashTaskSmartFleePed,
                pedHandle,
                fleeTargetHandle,
                safeDistance,
                fleeTimeMs,
                preferPavements,
                updateToNearestHatedPed);
        }

        public static void TaskFollowNavMeshToCoord(int pedHandle, float x, float y, float z, float moveBlendRatio = 1.65f, int timeBeforeWarp = -1)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskFollowNavMeshToCoord, pedHandle, x, y, z, moveBlendRatio, timeBeforeWarp, 0.25f, 0, 40000.0f);
        }

        public static void TaskGoStraightToCoord(
            int pedHandle,
            float x,
            float y,
            float z,
            float speed = 1.15f,
            int timeoutMs = -1,
            float targetHeading = 0f,
            float distanceToSlide = 0.5f)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call(
                (Hash)HashTaskGoStraightToCoord,
                pedHandle,
                x,
                y,
                z,
                speed,
                timeoutMs,
                targetHeading,
                distanceToSlide);
        }

        public static void SetEntityNoCollisionEntity(int entity1, int entity2, bool thisFrameOnly = false)
        {
            if (entity1 == 0 || entity2 == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetEntityNoCollisionEntity, entity1, entity2, thisFrameOnly);
        }

        public static void TaskCombatPed(int pedHandle, int targetPedHandle)
        {
            if (pedHandle == 0 || targetPedHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskCombatPed, pedHandle, targetPedHandle, 0, 16);
        }

        public static void TaskTurnPedToFaceEntity(int pedHandle, int entityHandle, int durationMs)
        {
            if (pedHandle == 0 || entityHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashTaskTurnPedToFaceEntity, pedHandle, entityHandle, durationMs);
        }

        public static void PlayPedAmbientSpeechNative(int pedHandle, string speechName, string speechParam)
        {
            if (pedHandle == 0 || string.IsNullOrEmpty(speechName))
            {
                return;
            }

            Function.Call(
                (Hash)HashPlayPedAmbientSpeechNative,
                pedHandle,
                speechName,
                speechParam ?? string.Empty,
                false);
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

        public static bool TryGetClosestVehicleNode(float x, float y, float z, out Vector3 position, int nodeFlags = 0)
        {
            using (var outArg = new OutputArgument())
            {
                bool ok = Function.Call<bool>((Hash)HashGetClosestVehicleNode, x, y, z, outArg, nodeFlags, 3.0f, 0f);
                position = ok ? outArg.GetResult<Vector3>() : Vector3.Zero;
                return ok;
            }
        }

        public static bool TryGetNthClosestActiveVehicleNodeWithHeading(
            float x,
            float y,
            float z,
            int nthClosest,
            out Vector3 position,
            out float heading)
        {
            using (var outPos = new OutputArgument())
            using (var outHeading = new OutputArgument())
            using (var outLanes = new OutputArgument())
            {
                bool ok = Function.Call<bool>(
                    (Hash)HashGetNthClosestVehicleNodeWithHeading,
                    x,
                    y,
                    z,
                    Math.Max(1, nthClosest),
                    outPos,
                    outHeading,
                    outLanes,
                    0,
                    3.0f,
                    0f);
                position = ok ? outPos.GetResult<Vector3>() : Vector3.Zero;
                heading = ok ? outHeading.GetResult<float>() : 0f;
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

        public static void TaskPlayAnim(
            int pedHandle,
            string animDict,
            string animName,
            float blendInSpeed,
            float blendOutSpeed,
            int durationMs,
            int flag,
            float playbackRate = 0f,
            bool lockX = false,
            bool lockY = false,
            bool lockZ = false)
        {
            if (pedHandle == 0 || string.IsNullOrEmpty(animDict) || string.IsNullOrEmpty(animName))
            {
                return;
            }

            Function.Call(
                (Hash)HashTaskPlayAnim,
                pedHandle,
                animDict,
                animName,
                blendInSpeed,
                blendOutSpeed,
                durationMs,
                flag,
                playbackRate,
                lockX,
                lockY,
                lockZ);
        }

        public static void TaskStandStill(int pedHandle, int durationMs = -1)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashTaskStandStill, pedHandle, durationMs);
            }
        }

        public static void TaskStartScenarioAtPosition(
            int pedHandle,
            string scenarioName,
            float x,
            float y,
            float z,
            float heading,
            int timeToLeave = -1,
            bool playIntro = false,
            bool warp = true)
        {
            if (pedHandle != 0 && !string.IsNullOrWhiteSpace(scenarioName))
            {
                Function.Call(
                    (Hash)HashTaskStartScenarioAtPosition,
                    pedHandle,
                    scenarioName,
                    x,
                    y,
                    z,
                    heading,
                    timeToLeave,
                    playIntro,
                    warp);
            }
        }

        public static void SetPedFleeAttributes(int pedHandle, int attributeFlags, bool enable)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedFleeAttributes, pedHandle, attributeFlags, enable);
            }
        }

        public static void SetPedCombatAbility(int pedHandle, int abilityLevel)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedCombatAbility, pedHandle, abilityLevel);
            }
        }

        public static void SetPedAsEnemy(int pedHandle, bool isEnemy)
        {
            if (pedHandle != 0)
            {
                Function.Call((Hash)HashSetPedAsEnemy, pedHandle, isEnemy);
            }
        }
    }
}
