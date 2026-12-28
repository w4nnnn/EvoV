using System;

namespace EvoV.Core
{
    /// <summary>
    /// Shared fallback <see cref="Random"/> instance for main-thread gameplay helpers,
    /// avoiding duplicate <c>new Random()</c> allocations and 15ms timer-resolution seed collisions
    /// on .NET Framework 4.8.
    /// </summary>
    public static class SharedRng
    {
        public static readonly Random Instance = new Random();
    }
}
