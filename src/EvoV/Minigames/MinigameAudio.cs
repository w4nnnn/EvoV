using EvoV.GameBridge;

namespace EvoV.Minigames
{
    /// <summary>
    /// GTA V frontend sound effects for <c>EvoV.Minigames</c> using always-resident
    /// base frontend soundsets via <c>AUDIO::PLAY_SOUND_FRONTEND</c>.
    /// </summary>
    internal static class MinigameAudio
    {
        private const string FrontendDefaultSet = "HUD_FRONTEND_DEFAULT_SOUNDSET";
        private const string MiniGameSet = "HUD_MINI_GAME_SOUNDSET";

        /// <summary>Subtle mechanical click as the safe dial ticks past each notch.</summary>
        public static void PlayDialClick()
        {
            EvoVNatives.PlaySoundFrontend(-1, "NAV_LEFT_RIGHT", FrontendDefaultSet, true);
        }

        /// <summary>Tactile feedback tick when the dial enters the sweet-spot window.</summary>
        public static void PlaySweetSpotTick()
        {
            EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", FrontendDefaultSet, true);
        }

        /// <summary>Solid lock-in click when a tumbler pin or lockpick stage succeeds.</summary>
        public static void PlayTumblerLock()
        {
            EvoVNatives.PlaySoundFrontend(-1, "SELECT", FrontendDefaultSet, true);
        }

        /// <summary>Error buzz when a click or pin attempt misses or fails.</summary>
        public static void PlayFailBuzz()
        {
            EvoVNatives.PlaySoundFrontend(-1, "ERROR", FrontendDefaultSet, true);
        }

        /// <summary>Rewarding chime when the register or safe is completely unlocked.</summary>
        public static void PlayUnlockSuccess()
        {
            EvoVNatives.PlaySoundFrontend(-1, "CHECKPOINT_PERFECT", MiniGameSet, true);
        }
    }
}
