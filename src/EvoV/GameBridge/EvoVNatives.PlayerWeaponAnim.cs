using GTA.Native;

namespace EvoV.GameBridge
{
    /// <summary>
    /// Player weapon draw/aim-hold animation natives (Gen9, cross-checked against
    /// natives_gen9.json and SHVDNE NativeHashes.cs).
    /// </summary>
    public static partial class EvoVNatives
    {
        // Player weapon animation support (Gen9 natives_gen9.json; hashes cross-checked
        // against context/ScriptHookVDotNetEnhanced/source/scripting_v3/GTA.Native/NativeHashes.cs).
        private const ulong HashSetPedCurrentWeaponVisible = 0x0725A4CCFDED9A70UL;
        private const ulong HashGetSelectedPedWeapon = 0x0A6DB4965674D243UL;
        private const ulong HashStopAnimTask = 0x97FF36A1D40EA00AUL;

        /// <summary>
        /// Shows or hides the ped's currently equipped weapon. The Gen9 signature has
        /// five parameters (visible, deselectWeapon, p3, p4); callers that only want a
        /// temporary holster hide pass deselectWeapon=false so the weapon stays selected.
        /// </summary>
        public static void SetPedCurrentWeaponVisible(
            int pedHandle,
            bool visible,
            bool deselectWeapon,
            bool p3,
            bool p4)
        {
            if (pedHandle == 0)
            {
                return;
            }

            Function.Call(
                (Hash)HashSetPedCurrentWeaponVisible,
                pedHandle,
                visible,
                deselectWeapon,
                p3,
                p4);
        }

        /// <summary>
        /// Returns the hash of the ped's currently selected weapon (0 when unknown).
        /// </summary>
        public static uint GetSelectedPedWeapon(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return 0;
            }

            return unchecked((uint)Function.Call<int>((Hash)HashGetSelectedPedWeapon, pedHandle));
        }

        /// <summary>
        /// Blends out a single scripted animation task without clearing the ped's other
        /// tasks; used to stop the aim-hold loop when aiming ends.
        /// </summary>
        public static void StopAnimTask(
            int pedHandle,
            string animDict,
            string animName,
            float blendDelta)
        {
            if (pedHandle == 0 || string.IsNullOrEmpty(animDict) || string.IsNullOrEmpty(animName))
            {
                return;
            }

            Function.Call((Hash)HashStopAnimTask, pedHandle, animDict, animName, blendDelta);
        }

        /// <summary>
        /// Returns true when the ped is playing any clip from the given dictionary.
        /// Uses IS_ENTITY_PLAYING_ANIM with a taskFlag of 3 (any scripted upper-body
        /// clip in the dict) so shared upper-body slot holders are detected regardless
        /// of which exact clip is playing.
        /// </summary>
        public static bool IsAnyClipInDictPlaying(int pedHandle, string animDict)
        {
            if (pedHandle == 0 || string.IsNullOrEmpty(animDict))
            {
                return false;
            }

            return Function.Call<bool>(
                (Hash)HashIsEntityPlayingAnim,
                pedHandle,
                animDict,
                animDict,
                3);
        }
    }
}
