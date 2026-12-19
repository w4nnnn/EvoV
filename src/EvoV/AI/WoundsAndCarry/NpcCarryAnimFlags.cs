namespace EvoV.AI
{
    /// <summary>
    /// Numeric animation flag combinations for body carry, kept as pure ints so the managed
    /// test project can assert them without a GTA reference. Values follow
    /// AnimationFlags: Loop=1, UpperBodyOnly=16, AllowRotation=32.
    /// </summary>
    internal static class NpcCarryAnimFlags
    {
        /// <summary>Loop | UpperBodyOnly | AllowRotation (49). Keeps the carrier mobile.</summary>
        public const int CarrierAnimFlags = AnimationFlagBits.Loop |
                                            AnimationFlagBits.UpperBodyOnly |
                                            AnimationFlagBits.AllowRotation;

        /// <summary>Loop | AllowRotation (33). Used for the carried body.</summary>
        public const int CarriedAnimFlags = AnimationFlagBits.Loop |
                                            AnimationFlagBits.AllowRotation;
    }

    /// <summary>
    /// Mirrors the GTA AnimationFlags values used by the carry feature.
    /// </summary>
    internal static class AnimationFlagBits
    {
        public const int Loop = 1;
        public const int UpperBodyOnly = 16;
        public const int AllowRotation = 32;
    }
}
