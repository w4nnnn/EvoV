using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    /// <summary>A candidate for E-interaction target selection.</summary>
    public readonly struct ThreatTargetCandidate
    {
        public ThreatTargetCandidate(
            int handle,
            bool isSurrendered,
            float distance,
            long lastInteractedMs)
        {
            Handle = handle;
            IsSurrendered = isSurrendered;
            Distance = distance;
            LastInteractedMs = lastInteractedMs;
        }

        public int Handle { get; }
        public bool IsSurrendered { get; }
        public float Distance { get; }
        public long LastInteractedMs { get; }
    }

    /// <summary>
    /// Pure E-interaction target selector. A kneeling/surrendered ped always wins over a
    /// non-kneeling ped, so "press E again to rob" keeps working even when another ambient
    /// NPC stands closer. Otherwise the closest candidate wins, with a short stickiness
    /// window on the most recently interacted ped to prevent flip-flopping.
    /// </summary>
    public static class ThreatTargetSelector
    {
        public const long StickinessWindowMs = 3000;

        /// <summary>
        /// Selects the target handle, or 0 when there are no candidates.
        /// </summary>
        public static int Select(
            IReadOnlyList<ThreatTargetCandidate> candidates,
            float radiusMeters,
            long nowMs,
            int lastTargetHandle)
        {
            if (candidates == null || candidates.Count == 0)
            {
                return 0;
            }

            int bestHandle = 0;
            float bestDistance = float.MaxValue;
            bool bestSurrendered = false;
            long bestLastInteractedMs = 0;

            for (int i = 0; i < candidates.Count; i++)
            {
                ThreatTargetCandidate c = candidates[i];
                if (c.Handle == 0 || c.Distance > radiusMeters)
                {
                    continue;
                }

                bool better;
                if (c.IsSurrendered && !bestSurrendered)
                {
                    better = true;
                }
                else if (c.IsSurrendered == bestSurrendered)
                {
                    long stickinessDeadline = bestLastInteractedMs + StickinessWindowMs;
                    bool sticky = c.Handle == lastTargetHandle &&
                                  nowMs <= stickinessDeadline &&
                                  bestHandle != 0;
                    better = sticky || c.Distance < bestDistance;
                }
                else
                {
                    better = false;
                }

                if (!better)
                {
                    continue;
                }

                bestHandle = c.Handle;
                bestDistance = c.Distance;
                bestSurrendered = c.IsSurrendered;
                bestLastInteractedMs = c.LastInteractedMs;
            }

            return bestHandle;
        }
    }
}
