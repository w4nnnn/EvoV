namespace EvoV.Sandbox
{
    /// <summary>
    /// Pure-C# density clamping helpers shared with host unit tests.
    /// </summary>
    public sealed partial class WorldDensityModule
    {
        public const float DefaultDensity = 0.7f;
        public const float MinDensity = 0.0f;
        public const float MaxDensity = 1.0f;

        /// <summary>
        /// Clamps a ped or vehicle density multiplier to <c>[0.0, 1.0]</c>, falling back to <c>0.7</c> for non-finite inputs.
        /// </summary>
        public static float ClampDensity(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return DefaultDensity;
            }

            if (value < MinDensity)
            {
                return MinDensity;
            }

            return value > MaxDensity ? MaxDensity : value;
        }
    }
}
