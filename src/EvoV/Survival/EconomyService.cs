using System;
using EvoV.Core;
using EvoV.Diagnostics;

namespace EvoV.Survival
{
    /// <summary>
    /// Explicit transaction service for Sandbox cash mutations with optional diagnostic auditing.
    /// </summary>
    public sealed class EconomyService
    {
        private const string ComponentName = "Economy";
        private readonly EvoVLogger _logger;

        public EconomyService(EvoVLogger logger = null)
        {
            _logger = logger;
        }

        public int ApplyGameplayDelta(CharacterProfile profile, int delta, string source)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            if (delta == 0)
            {
                return Math.Max(0, profile.Cash);
            }

            int before = Math.Max(0, profile.Cash);
            long computed = (long)before + delta;
            int after = computed <= 0 ? 0 : (computed >= int.MaxValue ? int.MaxValue : (int)computed);
            profile.Cash = after;

            string tag = string.IsNullOrWhiteSpace(source) ? "gameplay" : source;
            _logger?.Debug(ComponentName, $"[{tag}] Cash {before} -> {after} (delta={(delta >= 0 ? "+" : string.Empty)}{delta}).");
            return after;
        }

        public int AddCash(CharacterProfile profile, int amount, string reason)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            if (amount <= 0)
            {
                return Math.Max(0, profile.Cash);
            }

            return ApplyGameplayDelta(profile, amount, string.IsNullOrWhiteSpace(reason) ? "credit" : reason);
        }

        public bool TrySpend(CharacterProfile profile, int amount, string reason)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            if (amount < 0)
            {
                return false;
            }

            int before = Math.Max(0, profile.Cash);
            if (before < amount)
            {
                return false;
            }

            if (amount == 0)
            {
                return true;
            }

            profile.Cash = before - amount;
            string tag = string.IsNullOrWhiteSpace(reason) ? "spend" : reason;
            _logger?.Debug(ComponentName, $"[{tag}] Cash {before} -> {profile.Cash} (delta=-{amount}).");
            return true;
        }
    }
}
