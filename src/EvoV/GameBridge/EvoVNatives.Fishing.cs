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
    }
}
