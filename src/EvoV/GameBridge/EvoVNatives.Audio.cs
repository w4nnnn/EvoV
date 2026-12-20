using GTA.Native;

namespace EvoV.GameBridge
{
    /// <summary>
    /// Verified GTA V frontend audio and animation-dictionary release natives
    /// (cross-checked against context/gta5-nativedb-data/natives_gen9.json).
    /// </summary>
    public static partial class EvoVNatives
    {
        // AUDIO::PLAY_SOUND_FRONTEND
        private const ulong HashPlaySoundFrontend = 0x67C540AA08E4A6F5UL;

        // STREAMING::REMOVE_ANIM_DICT
        private const ulong HashRemoveAnimDict = 0xF66A602F829E2A06UL;

        /// <summary>
        /// Plays a non-positional GTA frontend sound effect (pass soundId = -1 for one-shot).
        /// </summary>
        public static void PlaySoundFrontend(int soundId, string audioName, string audioRef, bool p3 = true)
        {
            if (string.IsNullOrEmpty(audioName) || string.IsNullOrEmpty(audioRef))
            {
                return;
            }

            Function.Call((Hash)HashPlaySoundFrontend, soundId, audioName, audioRef, p3);
        }

        /// <summary>
        /// Releases a previously requested animation dictionary so the engine can stream it out.
        /// </summary>
        public static void RemoveAnimDict(string animDict)
        {
            if (!string.IsNullOrEmpty(animDict))
            {
                Function.Call((Hash)HashRemoveAnimDict, animDict);
            }
        }
    }
}
