using System;

namespace EvoV.Inventory
{
    /// <summary>
    /// Rate-limits consecutive consumable uses: a use is blocked until the cooldown
    /// since the previous accepted use has elapsed. Pure logic, unit-testable without
    /// the GTA script runtime.
    /// </summary>
    public sealed class ConsumableCooldown
    {
        private readonly int _cooldownMs;
        private DateTime _lastUseUtc = DateTime.MinValue;

        public ConsumableCooldown(int cooldownMs)
        {
            if (cooldownMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(cooldownMs));
            }

            _cooldownMs = cooldownMs;
        }

        /// <summary>Remaining cooldown in ms; 0 when a use is allowed.</summary>
        public int RemainingMs(long nowUtcTicks)
        {
            var now = new DateTime(nowUtcTicks, DateTimeKind.Utc);
            double elapsed = (now - _lastUseUtc).TotalMilliseconds;
            return elapsed >= _cooldownMs ? 0 : (int)Math.Ceiling(_cooldownMs - elapsed);
        }

        /// <summary>
        /// Attempts to start the cooldown. Returns false (and changes nothing) while
        /// the previous use is still within the cooldown window.
        /// </summary>
        public bool TryBegin(long nowUtcTicks)
        {
            if (RemainingMs(nowUtcTicks) > 0)
            {
                return false;
            }

            _lastUseUtc = new DateTime(nowUtcTicks, DateTimeKind.Utc);
            return true;
        }

        /// <summary>Test/DI seam: force the cooldown state to a known time.</summary>
        public void Reset(long nowUtcTicks)
        {
            _lastUseUtc = new DateTime(nowUtcTicks, DateTimeKind.Utc);
        }
    }
}
