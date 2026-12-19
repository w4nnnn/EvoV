namespace EvoV.AI
{
    /// <summary>
    /// Names, flags and durations for the hold-up surrender presentation. Pure data so the
    /// values are testable without the GTA runtime.
    /// </summary>
    public static class NpcSurrenderAnimSpec
    {
        public const string SurrenderAnimDict = "random@shop_robbery";
        public const string SurrenderKneelAnim = "kneel_loop_p";
        public const string SurrenderGetupAnim = "kneel_getup_p";
        public const int SurrenderKneelAnimFlag = 1;
        public const int SurrenderGetupAnimFlag = 0;
        public const float SurrenderAnimBlend = 2.0f;
        public const float SurrenderKneelBlendOut = 0.0f;
        public const float SurrenderGetupBlendOut = 2.0f;
        public const long SurrenderKneelWatchdogMs = 500;
        public const int SurrenderGetupDurationMs = 2200;

        public const string PlayerRobberyAnim = "robbery_action_b";
        public const int PlayerRobberyAnimFlag = 49;
        public const int PlayerRobberyAnimDurationMs = 3000;
    }
}
