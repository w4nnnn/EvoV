namespace EvoV.Core
{
    /// <summary>
    /// Contract for modular subsystems scheduled by <see cref="TickScheduler"/>.
    /// </summary>
    public interface IEvoVModule
    {
        /// <summary>
        /// Human-readable module identifier used in diagnostics and error reporting.
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Minimum interval in milliseconds between <see cref="Update"/> calls; 0 runs every tick.
        /// </summary>
        int IntervalMs { get; }

        /// <summary>
        /// Called when the player enters EvoV sandbox freemode.
        /// </summary>
        void OnSandboxEnter();

        /// <summary>
        /// Called when the player exits EvoV sandbox freemode.
        /// </summary>
        void OnSandboxExit();

        /// <summary>
        /// Executes one module update step using the caller-supplied monotonic millisecond timestamp.
        /// </summary>
        void Update(long nowMs);
    }
}
