using GTA.Math;
using GTA.Native;

namespace EvoV.GameBridge
{
    /// <summary>
    /// Verified GTA V Single-Player natives for water detection and fishing scenario animations.
    /// All hashes verified against <c>context/gta5-nativedb-data/natives_gen9.json</c>.
    /// </summary>
    public static partial class EvoVNatives
    {
        // WATER::GET_WATER_HEIGHT (float x, float y, float z, float* height) -> BOOL
        private const ulong HashGetWaterHeight = 0xF6829842C06AE524UL;

        // WATER::TEST_PROBE_AGAINST_WATER (float x1, float y1, float z1, float x2, float y2, float z2, Vector3* result) -> BOOL
        private const ulong HashTestProbeAgainstWater = 0xFFA5D878809819DBUL;

        // TASK::TASK_START_SCENARIO_IN_PLACE (Ped ped, const char* scenarioName, int unkDelay, BOOL playEnterAnim) -> void
        private const ulong HashTaskStartScenarioInPlace = 0x142A02425FF02BD9UL;

        // PED::IS_PED_USING_SCENARIO (Ped ped, const char* scenario) -> BOOL
        private const ulong HashIsPedUsingScenario = 0x1BF094736DD62C2EUL;

        // ENTITY::IS_ENTITY_IN_WATER (Entity entity) -> BOOL
        private const ulong HashIsEntityInWater = 0xCFB0A0D8EDD145A3UL;

        // CLOCK::GET_CLOCK_HOURS () -> int
        private const ulong HashGetClockHours = 0x25223CA6B4D20B7FUL;

        // MISC::GET_PREV_WEATHER_TYPE_HASH_NAME () -> Hash
        private const ulong HashGetPrevWeatherTypeHashName = 0x564B884A05EC45A3UL;

        // STREAMING::REQUEST_NAMED_PTFX_ASSET (const char* fxName) -> void
        private const ulong HashRequestNamedPtfxAsset = 0xB80D8756B4668AB6UL;

        // STREAMING::HAS_NAMED_PTFX_ASSET_LOADED (const char* fxName) -> BOOL
        private const ulong HashHasNamedPtfxAssetLoaded = 0x8702416E512EC454UL;

        // GRAPHICS::USE_PARTICLE_FX_ASSET (const char* name) -> void
        private const ulong HashUseParticleFxAsset = 0x6C38AF3693A69A91UL;

        // GRAPHICS::START_PARTICLE_FX_NON_LOOPED_AT_COORD (...) -> BOOL
        private const ulong HashStartParticleFxNonLoopedAtCoord = 0x25129531F77B9ED3UL;

        // AUDIO::PLAY_SOUND_FROM_COORD (...) -> void
        private const ulong HashPlaySoundFromCoord = 0x8D8686B622B88120UL;

        private const int WeatherHashRain = 0x54A69840;
        private const int WeatherHashThunder = unchecked((int)0xB677829F);
        private const int WeatherHashClearing = 0x6DB1A50D;
        private const string WaterPtfxAsset = "core";

        public static bool GetWaterHeight(float x, float y, float z, out float waterHeight)
        {
            var heightArg = new OutputArgument();
            bool hit = Function.Call<bool>((Hash)HashGetWaterHeight, x, y, z, heightArg);
            waterHeight = hit ? heightArg.GetResult<float>() : 0f;
            return hit;
        }

        public static bool TestProbeAgainstWater(
            float x1,
            float y1,
            float z1,
            float x2,
            float y2,
            float z2,
            out Vector3 hitPos)
        {
            var outArg = new OutputArgument();
            bool hit = Function.Call<bool>((Hash)HashTestProbeAgainstWater, x1, y1, z1, x2, y2, z2, outArg);
            hitPos = hit ? outArg.GetResult<Vector3>() : Vector3.Zero;
            return hit;
        }

        public static void TaskStartScenarioInPlace(int pedHandle, string scenarioName, int unkDelay = 0, bool playEnterAnim = true)
        {
            if (pedHandle == 0 || string.IsNullOrEmpty(scenarioName))
            {
                return;
            }

            Function.Call((Hash)HashTaskStartScenarioInPlace, pedHandle, scenarioName, unkDelay, playEnterAnim);
        }

        public static bool IsPedUsingScenario(int pedHandle, string scenarioName)
        {
            if (pedHandle == 0 || string.IsNullOrEmpty(scenarioName))
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsPedUsingScenario, pedHandle, scenarioName);
        }

        public static bool IsEntityInWater(int entityHandle)
        {
            if (entityHandle == 0)
            {
                return false;
            }

            return Function.Call<bool>((Hash)HashIsEntityInWater, entityHandle);
        }

        public static int GetClockHours()
        {
            return Function.Call<int>((Hash)HashGetClockHours);
        }

        public static bool IsRainingOrStormWeather()
        {
            int hash = Function.Call<int>((Hash)HashGetPrevWeatherTypeHashName);
            return hash == WeatherHashRain || hash == WeatherHashThunder || hash == WeatherHashClearing;
        }

        public static void RequestWaterPtfxAsset()
        {
            Function.Call((Hash)HashRequestNamedPtfxAsset, WaterPtfxAsset);
        }

        public static void SpawnWaterSplashFx(Vector3 waterPos, float scale = 0.65f)
        {
            if (!Function.Call<bool>((Hash)HashHasNamedPtfxAssetLoaded, WaterPtfxAsset))
            {
                Function.Call((Hash)HashRequestNamedPtfxAsset, WaterPtfxAsset);
                return;
            }

            Function.Call((Hash)HashUseParticleFxAsset, WaterPtfxAsset);
            Function.Call<bool>(
                (Hash)HashStartParticleFxNonLoopedAtCoord,
                "water_splash_ped_in",
                waterPos.X,
                waterPos.Y,
                waterPos.Z + 0.05f,
                0f,
                0f,
                0f,
                scale,
                false,
                false,
                false);
        }

        public static void PlayWaterSplashSound(Vector3 waterPos, bool strong)
        {
            string soundName = strong ? "SPLASH_WATER_LARGE" : "SPLASH_WATER_SMALL";
            Function.Call(
                (Hash)HashPlaySoundFromCoord,
                -1,
                soundName,
                waterPos.X,
                waterPos.Y,
                waterPos.Z,
                "DLC_EXEC_WH_AUDIO_SOUNDS",
                false,
                25,
                false);
        }
    }
}
