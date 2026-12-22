using System;
using System.Collections.Generic;

namespace EvoV.Interiors
{
    /// <summary>
    /// Pure-logic tracker for Walk-In interior IPL activation, Story Mode restoration,
    /// throttled proximity-based entity-set synchronization, and door-unlock scheduling.
    /// </summary>
    public sealed class WalkInInteriorTracker
    {
        public const long DefaultSyncIntervalMs = 1000;
        public const long DefaultDoorUnlockIntervalMs = 750;
        public const float ExitHysteresisMeters = 40.0f;

        private readonly HashSet<string> _requestedIpls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _removedIpls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _syncedEntitySetInteriors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        private long _lastProximitySyncMs = long.MinValue / 2;
        private long _lastDoorUnlockMs = long.MinValue / 2;

        public bool IplsApplied { get; private set; }

        public IReadOnlyCollection<string> RequestedIpls => _requestedIpls;

        public IReadOnlyCollection<string> RemovedIpls => _removedIpls;

        public int SyncedEntitySetCount => _syncedEntitySetInteriors.Count;

        public void MarkIplsApplied()
        {
            IplsApplied = true;
        }

        public void RecordIplRequested(string iplName)
        {
            if (string.IsNullOrWhiteSpace(iplName))
            {
                return;
            }

            _removedIpls.Remove(iplName);
            _requestedIpls.Add(iplName);
        }

        public void RecordIplRemoved(string iplName)
        {
            if (string.IsNullOrWhiteSpace(iplName))
            {
                return;
            }

            _requestedIpls.Remove(iplName);
            _removedIpls.Add(iplName);
        }

        public bool ShouldRunProximitySync(long nowMs, long intervalMs = DefaultSyncIntervalMs)
        {
            long safeInterval = intervalMs > 0 ? intervalMs : DefaultSyncIntervalMs;
            return nowMs < _lastProximitySyncMs || (nowMs - _lastProximitySyncMs) >= safeInterval;
        }

        public void MarkProximitySyncRan(long nowMs)
        {
            _lastProximitySyncMs = nowMs;
        }

        public bool ShouldRunDoorUnlock(long nowMs, long intervalMs = DefaultDoorUnlockIntervalMs)
        {
            long safeInterval = intervalMs > 0 ? intervalMs : DefaultDoorUnlockIntervalMs;
            return nowMs < _lastDoorUnlockMs || (nowMs - _lastDoorUnlockMs) >= safeInterval;
        }

        public void MarkDoorUnlockRan(long nowMs)
        {
            _lastDoorUnlockMs = nowMs;
        }

        /// <summary>
        /// Returns true when the player is within an interior's door-unlock radius and the interior defines door rules.
        /// </summary>
        public bool IsWithinDoorUnlockRange(InteriorSpec spec, float playerX, float playerY, float playerZ)
        {
            if (spec == null ||
                !spec.IsValid() ||
                !spec.HasDoorUnlockRules ||
                EvoVMath.IsNonFinite(playerX) ||
                EvoVMath.IsNonFinite(playerY) ||
                EvoVMath.IsNonFinite(playerZ))
            {
                return false;
            }

            float distSq = EvoVMath.DistanceSq(
                playerX,
                playerY,
                playerZ,
                spec.InteriorPosition.X,
                spec.InteriorPosition.Y,
                spec.InteriorPosition.Z);

            float radiusSq = spec.DoorUnlockRadiusMeters * spec.DoorUnlockRadiusMeters;
            return distSq <= radiusSq;
        }

        /// <summary>
        /// Evaluates whether a Walk-In interior is within its activation radius for interior unblocking and entity-set sync.
        /// Clears cached sync state when the player moves beyond radius + hysteresis so re-streamed MLOs refresh cleanly.
        /// </summary>
        public bool EvaluateProximityEntitySetSync(
            InteriorSpec spec,
            float playerX,
            float playerY,
            float playerZ,
            out bool isWithinRadius)
        {
            isWithinRadius = false;

            if (spec == null ||
                !spec.IsValid() ||
                spec.EntryMode != InteriorEntryMode.WalkIn ||
                EvoVMath.IsNonFinite(playerX) ||
                EvoVMath.IsNonFinite(playerY) ||
                EvoVMath.IsNonFinite(playerZ))
            {
                return false;
            }

            float distSq = EvoVMath.DistanceSq(
                playerX,
                playerY,
                playerZ,
                spec.InteriorPosition.X,
                spec.InteriorPosition.Y,
                spec.InteriorPosition.Z);

            float activationRadiusSq = spec.WalkInActivationRadiusMeters * spec.WalkInActivationRadiusMeters;
            if (distSq <= activationRadiusSq)
            {
                isWithinRadius = true;
                return true;
            }

            float exitRadius = spec.WalkInActivationRadiusMeters + ExitHysteresisMeters;
            if (distSq > exitRadius * exitRadius)
            {
                _syncedEntitySetInteriors.Remove(spec.Id);
            }

            return false;
        }

        public bool NeedsEntitySetApply(string specId, int currentInteriorId)
        {
            if (string.IsNullOrWhiteSpace(specId) || currentInteriorId <= 0)
            {
                return false;
            }

            return !_syncedEntitySetInteriors.TryGetValue(specId, out int syncedId) || syncedId != currentInteriorId;
        }

        public void MarkEntitySetSynced(string specId, int interiorId)
        {
            if (string.IsNullOrWhiteSpace(specId) || interiorId <= 0)
            {
                return;
            }

            _syncedEntitySetInteriors[specId] = interiorId;
        }

        public void Reset()
        {
            IplsApplied = false;
            _requestedIpls.Clear();
            _removedIpls.Clear();
            _syncedEntitySetInteriors.Clear();
            _lastProximitySyncMs = long.MinValue / 2;
            _lastDoorUnlockMs = long.MinValue / 2;
        }
    }
}
