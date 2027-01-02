using System;
using GTA.Math;
using GTA.Native;

namespace EvoV.GameBridge
{
    public static partial class EvoVNatives
    {
        // Sandbox isolation, player switch, death/arrest restart, and script suppression
        private const ulong HashDisableControlAction = 0xFE99B66D079CF6BCUL;
        private const ulong HashEnableControlAction = 0x351220255D64C155UL;
        private const ulong HashDisableAllControlActions = 0x5F4B6931816E599BUL;
        private const ulong HashIsUsingKeyboardAndMouse = 0xA571D46727E2B718UL;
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
        private const ulong HashGetDisabledControlNormal = 0x11E65974A982637CUL;
        private const ulong HashIsPauseMenuActive = 0xB0034A223497FFCBUL;

        public static bool IsPauseMenuActive()
        {
            return Function.Call<bool>((Hash)HashIsPauseMenuActive);
        }

        public static float GetDisabledControlNormal(int padIndex, int control)
        {
            return Function.Call<float>((Hash)HashGetDisabledControlNormal, padIndex, control);
        }

        public static void DisableControlAction(int padIndex, int control, bool disableRelatedActions = true)
        {
            Function.Call((Hash)HashDisableControlAction, padIndex, control, disableRelatedActions);
        }

        public static void EnableControlAction(int padIndex, int control, bool enable = true)
        {
            Function.Call((Hash)HashEnableControlAction, padIndex, control, enable);
        }

        public static void DisableAllControlActions(int padIndex)
        {
            Function.Call((Hash)HashDisableAllControlActions, padIndex);
        }

        public static bool IsUsingKeyboardAndMouse(int padIndex = 0)
        {
            return Function.Call<bool>((Hash)HashIsUsingKeyboardAndMouse, padIndex);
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
    }
}
