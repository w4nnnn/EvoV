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

        // AUDIO::GET_SOUND_ID
        private const ulong HashGetSoundId = 0x430386FE9BF80B45UL;

        // AUDIO::STOP_SOUND
        private const ulong HashStopSound = 0xA3B0C41BA5CC0BB5UL;

        // AUDIO::RELEASE_SOUND_ID
        private const ulong HashReleaseSoundId = 0x353FC880830B88FAUL;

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
        /// Allocates a trackable GTA audio sound ID so looping sounds can be stopped cleanly.
        /// </summary>
        public static int GetSoundId()
        {
            return Function.Call<int>((Hash)HashGetSoundId);
        }

        /// <summary>
        /// Stops a currently playing sound by its allocated sound ID.
        /// </summary>
        public static void StopSound(int soundId)
        {
            if (soundId >= 0)
            {
                Function.Call((Hash)HashStopSound, soundId);
            }
        }

        /// <summary>
        /// Releases a previously allocated sound ID back to the GTA audio engine.
        /// </summary>
        public static void ReleaseSoundId(int soundId)
        {
            if (soundId >= 0)
            {
                Function.Call((Hash)HashReleaseSoundId, soundId);
            }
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
