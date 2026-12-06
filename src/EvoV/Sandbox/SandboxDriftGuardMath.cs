namespace EvoV.Sandbox
{
    /// <summary>
    /// Pure-C# guard evaluating whether Sandbox ped model drift requires reapplying freemode appearance.
    /// </summary>
    public static class SandboxDriftGuardMath
    {
        public const long DefaultRecoveryCooldownMs = 5000;

        public static bool ShouldReapplyFreemodeModel(
            bool isSandboxActive,
            bool isCreatorOpen,
            bool isPedAlive,
            uint expectedModelHash,
            uint actualModelHash,
            long nowMs,
            long lastRecoveryAttemptMs,
            long cooldownMs = DefaultRecoveryCooldownMs)
        {
            if (!isSandboxActive || isCreatorOpen || !isPedAlive)
            {
                return false;
            }

            if (expectedModelHash == 0 || actualModelHash == 0 || expectedModelHash == actualModelHash)
            {
                return false;
            }

            if (lastRecoveryAttemptMs >= 0 && nowMs >= lastRecoveryAttemptMs && (nowMs - lastRecoveryAttemptMs) < cooldownMs)
            {
                return false;
            }

            return true;
        }
    }
}
