using GTA.Native;

namespace EvoV.GameBridge
{
    /// <summary>
    /// Typed native wrappers for interior streaming, IPL management, entity sets,
    /// screen fades, and coordinate blips. Every hash is verified identical in both
    /// natives.json (Legacy) and natives_gen9.json (Enhanced).
    /// </summary>
    public static partial class EvoVNatives
    {
        // IPL streaming & MP map activation
        private const ulong HashRequestIpl = 0x41B4893843BBDB74UL;
        private const ulong HashRemoveIpl = 0xEE6C5AD3ECE0A82DUL;
        private const ulong HashIsIplActive = 0x88A741E44A2B3495UL;
        private const ulong HashOnEnterMp = 0x0888C3502DBBEEF5UL;
        private const ulong HashSetInstancePriorityMode = 0x9BAE5AD2508DF078UL;
        private const ulong HashIsDlcPresent = 0x812595A0644CE1DEUL;

        // Interior validation, activation & entity sets
        private const ulong HashIsValidInterior = 0x26B0E73D7EAAF4D3UL;
        private const ulong HashGetInteriorFromEntity = 0x2107BA504071A6BBUL;
        private const ulong HashDisableInterior = 0x6170941419D7D8ECUL;
        private const ulong HashCapInterior = 0xD9175F941610DB54UL;
        private const ulong HashIsInteriorDisabled = 0xBC5115A5A939DD15UL;
        private const ulong HashIsInteriorCapped = 0x92BAC8ACF88CEC26UL;
        private const ulong HashActivateInteriorEntitySet = 0x55E86AF2712B36A1UL;
        private const ulong HashDeactivateInteriorEntitySet = 0x420BD37289EEE162UL;
        private const ulong HashIsInteriorEntitySetActive = 0x35F7DD45E8C0A16DUL;
        private const ulong HashSetInteriorEntitySetTintIndex = 0xC1F1920BAF281317UL;
        private const ulong HashEnableExteriorCullModelThisFrame = 0xA97F257D0151A6ABUL;
        private const ulong HashDisableOcclusionThisFrame = 0x3669F1B198DCAA4FUL;

        // Screen fade transitions
        private const ulong HashDoScreenFadeOut = 0x891B5B39AC6302AFUL;
        private const ulong HashDoScreenFadeIn = 0xD4E8E24955024033UL;
        private const ulong HashIsScreenFadedOut = 0xB16FCE9DDC7BA182UL;
        private const ulong HashIsScreenFadingOut = 0x797AC7CB535BA28FUL;
        private const ulong HashIsScreenFadingIn = 0x5C544BC6C57AC575UL;

        // Entity freeze, native DOOR_SYSTEM & coordinate blip helpers
        private const ulong HashFreezeEntityPosition = 0x428CA6DBD1094446UL;
        private const ulong HashDoorSystemSetDoorState = 0x6BAB9442830C7F53UL;
        private const ulong HashDoorSystemGetDoorState = 0x160AA1B32F6139B8UL;
        private const ulong HashDoorSystemSetOpenRatio = 0xB6E6FBA95C7324ACUL;
        private const ulong HashIsDoorRegisteredWithSystem = 0xC153C43EA202C8C1UL;
        private const ulong HashSetLockedUnstreamedInDoorOfType = 0x9B12F9A24FABEDB0UL;
        private const ulong HashGetStateOfClosestDoorOfType = 0xEDC1A5B84AEF33FFUL;
        private const ulong HashSetStateOfClosestDoorOfType = 0xF82D8F1926A02C3DUL;
        private const ulong HashAddBlipForCoord = 0x5A039BB0BCA604B6UL;
        private const ulong HashSetBlipAsShortRange = 0xBE8BE4FE60E27B72UL;
        private const ulong HashSetBlipScale = 0xD38744167B2FA257UL;
        private const ulong HashBeginTextCommandSetBlipName = 0xF9113A30DE5C6670UL;
        private const ulong HashAddTextComponentSubstringPlayerName = 0x6C188BE134E074AAUL;
        private const ulong HashEndTextCommandSetBlipName = 0xBC38B49BCB83BC9BUL;

        public static void RequestIpl(string iplName)
        {
            if (string.IsNullOrWhiteSpace(iplName))
            {
                return;
            }

            Function.Call((Hash)HashRequestIpl, iplName);
        }

        public static void RemoveIpl(string iplName)
        {
            if (string.IsNullOrWhiteSpace(iplName))
            {
                return;
            }

            Function.Call((Hash)HashRemoveIpl, iplName);
        }

        public static bool IsIplActive(string iplName)
        {
            if (string.IsNullOrWhiteSpace(iplName))
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsIplActive, iplName);
        }

        public static bool IsDlcPresent(int dlcHash)
        {
            return Function.Call<bool>((Hash)HashIsDlcPresent, dlcHash);
        }

        public static void OnEnterMp()
        {
            Function.Call((Hash)HashOnEnterMp);
        }

        public static void SetInstancePriorityMode(int mode)
        {
            Function.Call((Hash)HashSetInstancePriorityMode, mode);
        }

        public static bool IsValidInterior(int interior)
        {
            if (interior <= 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsValidInterior, interior);
        }

        public static int GetInteriorFromEntity(int entityHandle)
        {
            if (entityHandle == 0)
            {
                return 0;
            }

            return Function.Call<int>((Hash)HashGetInteriorFromEntity, entityHandle);
        }

        public static void DisableInterior(int interior, bool toggle)
        {
            if (interior <= 0)
            {
                return;
            }

            Function.Call((Hash)HashDisableInterior, interior, toggle);
        }

        public static void EnableExteriorCullModelThisFrame(int modelHash)
        {
            if (modelHash == 0)
            {
                return;
            }

            Function.Call((Hash)HashEnableExteriorCullModelThisFrame, modelHash);
        }

        public static void DisableOcclusionThisFrame()
        {
            Function.Call((Hash)HashDisableOcclusionThisFrame);
        }

        public static void CapInterior(int interior, bool toggle)
        {
            if (interior <= 0)
            {
                return;
            }

            Function.Call((Hash)HashCapInterior, interior, toggle);
        }

        public static bool IsInteriorDisabled(int interior)
        {
            if (interior <= 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsInteriorDisabled, interior);
        }

        public static bool IsInteriorCapped(int interior)
        {
            if (interior <= 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsInteriorCapped, interior);
        }

        public static void ActivateInteriorEntitySet(int interior, string entitySetName)
        {
            if (interior <= 0 || string.IsNullOrWhiteSpace(entitySetName))
            {
                return;
            }

            Function.Call((Hash)HashActivateInteriorEntitySet, interior, entitySetName);
        }

        public static void DeactivateInteriorEntitySet(int interior, string entitySetName)
        {
            if (interior <= 0 || string.IsNullOrWhiteSpace(entitySetName))
            {
                return;
            }

            Function.Call((Hash)HashDeactivateInteriorEntitySet, interior, entitySetName);
        }

        public static bool IsInteriorEntitySetActive(int interior, string entitySetName)
        {
            if (interior <= 0 || string.IsNullOrWhiteSpace(entitySetName))
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsInteriorEntitySetActive, interior, entitySetName);
        }

        public static void SetInteriorEntitySetTintIndex(int interior, string entitySetName, int colorIndex)
        {
            if (interior <= 0 || string.IsNullOrWhiteSpace(entitySetName))
            {
                return;
            }

            Function.Call((Hash)HashSetInteriorEntitySetTintIndex, interior, entitySetName, colorIndex);
        }

        public static void DoScreenFadeOut(int durationMs)
        {
            int safeDuration = durationMs < 0 ? 0 : durationMs;
            Function.Call((Hash)HashDoScreenFadeOut, safeDuration);
        }

        public static void DoScreenFadeIn(int durationMs)
        {
            int safeDuration = durationMs < 0 ? 0 : durationMs;
            Function.Call((Hash)HashDoScreenFadeIn, safeDuration);
        }

        public static bool IsScreenFadedOut()
        {
            return Function.Call<bool>((Hash)HashIsScreenFadedOut);
        }

        public static bool IsScreenFadingOut()
        {
            return Function.Call<bool>((Hash)HashIsScreenFadingOut);
        }

        public static bool IsScreenFadingIn()
        {
            return Function.Call<bool>((Hash)HashIsScreenFadingIn);
        }

        public static void FreezeEntityPosition(int entityHandle, bool toggle)
        {
            if (entityHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashFreezeEntityPosition, entityHandle, toggle);
        }

        public static bool IsDoorRegisteredWithSystem(int doorHash)
        {
            if (doorHash == 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsDoorRegisteredWithSystem, doorHash);
        }

        public static int DoorSystemGetDoorState(int doorHash)
        {
            if (doorHash == 0)
            {
                return -1;
            }

            return Function.Call<int>((Hash)HashDoorSystemGetDoorState, doorHash);
        }

        public static void DoorSystemSetDoorState(int doorHash, int state, bool requestDoor = false, bool forceUpdate = false)
        {
            if (doorHash == 0)
            {
                return;
            }

            Function.Call((Hash)HashDoorSystemSetDoorState, doorHash, state, requestDoor, forceUpdate);
        }

        public static void DoorSystemSetOpenRatio(int doorHash, float ajar, bool requestDoor = false, bool forceUpdate = false)
        {
            if (doorHash == 0)
            {
                return;
            }

            Function.Call((Hash)HashDoorSystemSetOpenRatio, doorHash, ajar, requestDoor, forceUpdate);
        }

        public static void SetLockedUnstreamedInDoorOfType(
            int modelHash,
            float x,
            float y,
            float z,
            bool locked,
            float xRotMult = 0.0f,
            float yRotMult = 0.0f,
            float zRotMult = 0.0f)
        {
            if (modelHash == 0)
            {
                return;
            }

            Function.Call(
                (Hash)HashSetLockedUnstreamedInDoorOfType,
                modelHash,
                x,
                y,
                z,
                locked,
                xRotMult,
                yRotMult,
                zRotMult);
        }

        public static void GetStateOfClosestDoorOfType(
            int modelHash,
            float x,
            float y,
            float z,
            out bool locked,
            out float heading)
        {
            locked = false;
            heading = 0.0f;

            if (modelHash == 0)
            {
                return;
            }

            var lockedOut = new OutputArgument();
            var headingOut = new OutputArgument();
            Function.Call((Hash)HashGetStateOfClosestDoorOfType, modelHash, x, y, z, lockedOut, headingOut);
            locked = lockedOut.GetResult<bool>();
            heading = headingOut.GetResult<float>();
        }

        public static void SetStateOfClosestDoorOfType(
            int modelHash,
            float x,
            float y,
            float z,
            bool locked,
            float heading = 0.0f,
            bool p6 = false)
        {
            if (modelHash == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetStateOfClosestDoorOfType, modelHash, x, y, z, locked, heading, p6);
        }

        public static int AddBlipForCoord(float x, float y, float z)
        {
            return Function.Call<int>((Hash)HashAddBlipForCoord, x, y, z);
        }

        public static void SetBlipAsShortRange(int blipHandle, bool toggle)
        {
            if (blipHandle == 0)
            {
                return;
            }

            Function.Call((Hash)HashSetBlipAsShortRange, blipHandle, toggle);
        }

        public static void SetBlipScale(int blipHandle, float scale)
        {
            if (blipHandle == 0)
            {
                return;
            }

            float safeScale = scale <= 0f ? 1.0f : scale;
            Function.Call((Hash)HashSetBlipScale, blipHandle, safeScale);
        }

        public static void SetBlipName(int blipHandle, string name)
        {
            if (blipHandle == 0 || string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            Function.Call((Hash)HashBeginTextCommandSetBlipName, "STRING");
            Function.Call((Hash)HashAddTextComponentSubstringPlayerName, name);
            Function.Call((Hash)HashEndTextCommandSetBlipName, blipHandle);
        }
    }
}
