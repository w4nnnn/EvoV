using GTA.Native;

namespace EvoV.GameBridge
{
    /// <summary>
    /// Verified GTA V clock and waypoint natives used by the EvoV Phone module
    /// (identical hashes in context/gta5-nativedb-data/natives.json and natives_gen9.json).
    /// </summary>
    public static partial class EvoVNatives
    {
        // CLOCK::GET_CLOCK_MINUTES
        private const ulong HashGetClockMinutes = 0x13D2B8ADD79640F2UL;

        // CLOCK::GET_CLOCK_DAY_OF_WEEK
        private const ulong HashGetClockDayOfWeek = 0xD972E4BD7AEB235FUL;

        // HUD::SET_NEW_WAYPOINT
        private const ulong HashSetNewWaypoint = 0xFE43368D2AA4F2FCUL;

        // CLOCK::ADD_TO_CLOCK_TIME
        private const ulong HashAddToClockTime = 0xD716F30D8C8980E2UL;

        public static int GetClockMinutes()
        {
            return Function.Call<int>((Hash)HashGetClockMinutes);
        }

        public static int GetClockDayOfWeek()
        {
            return Function.Call<int>((Hash)HashGetClockDayOfWeek);
        }

        public static void SetNewWaypoint(float x, float y)
        {
            Function.Call((Hash)HashSetNewWaypoint, x, y);
        }

        public static void AddToClockTime(int hours, int minutes, int seconds)
        {
            Function.Call((Hash)HashAddToClockTime, hours, minutes, seconds);
        }
    }
}
