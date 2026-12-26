using System;
using System.Collections.Generic;

namespace EvoV.Diagnostics
{
    /// <summary>
    /// Immutable record of a Dev Mode manual door lock override.
    /// </summary>
    public readonly struct DevDoorOverride
    {
        public readonly int ModelHash;
        public readonly float X;
        public readonly float Y;
        public readonly float Z;
        public readonly bool Locked;

        public DevDoorOverride(int modelHash, float x, float y, float z, bool locked)
        {
            ModelHash = modelHash;
            X = x;
            Y = y;
            Z = z;
            Locked = locked;
        }
    }

    /// <summary>
    /// Pure-C# registry of Dev Mode door lock/unlock overrides. Matches physical doors by
    /// <c>ModelHash</c> within a small spatial tolerance so Dev toggles cleanly override
    /// default MLO door locks (e.g. <c>ShopModule.SyncMloDoorLocks</c>) and persist across
    /// interior streaming ticks until cleared or toggled again.
    /// </summary>
    public sealed class DevDoorLockRegistry
    {
        public const float DefaultMatchRadiusMeters = 1.25f;

        private readonly List<DevDoorOverride> _overrides = new List<DevDoorOverride>();
        private readonly float _matchRadiusSq;

        public DevDoorLockRegistry(float matchRadiusMeters = DefaultMatchRadiusMeters)
        {
            float r = matchRadiusMeters > 0.05f ? matchRadiusMeters : DefaultMatchRadiusMeters;
            _matchRadiusSq = r * r;
        }

        public int Count => _overrides.Count;

        public IReadOnlyList<DevDoorOverride> GetAll() => _overrides;

        /// <summary>
        /// Looks up an existing Dev Mode lock override for the given door model and position.
        /// </summary>
        public bool TryGetOverride(int modelHash, float x, float y, float z, out bool locked)
        {
            int idx = FindIndex(modelHash, x, y, z);
            if (idx >= 0)
            {
                locked = _overrides[idx].Locked;
                return true;
            }

            locked = false;
            return false;
        }

        /// <summary>
        /// Sets or updates an explicit lock state override for the given door.
        /// </summary>
        public void Set(int modelHash, float x, float y, float z, bool locked)
        {
            int idx = FindIndex(modelHash, x, y, z);
            var entry = new DevDoorOverride(modelHash, x, y, z, locked);
            if (idx >= 0)
            {
                _overrides[idx] = entry;
            }
            else
            {
                _overrides.Add(entry);
            }
        }

        /// <summary>
        /// Toggles the lock state of the given door. If an override already exists, flips it;
        /// otherwise inverts <paramref name="currentNativeLocked"/> and records the override.
        /// Returns the newly applied lock state.
        /// </summary>
        public bool Toggle(int modelHash, float x, float y, float z, bool currentNativeLocked)
        {
            int idx = FindIndex(modelHash, x, y, z);
            bool nextLocked = idx >= 0 ? !_overrides[idx].Locked : !currentNativeLocked;
            var entry = new DevDoorOverride(modelHash, x, y, z, nextLocked);
            if (idx >= 0)
            {
                _overrides[idx] = entry;
            }
            else
            {
                _overrides.Add(entry);
            }

            return nextLocked;
        }

        public void Clear()
        {
            _overrides.Clear();
        }

        private int FindIndex(int modelHash, float x, float y, float z)
        {
            int bestIdx = -1;
            float bestDistSq = _matchRadiusSq;

            for (int i = 0; i < _overrides.Count; i++)
            {
                DevDoorOverride item = _overrides[i];
                if (item.ModelHash != modelHash)
                {
                    continue;
                }

                float dx = item.X - x;
                float dy = item.Y - y;
                float dz = item.Z - z;
                float distSq = dx * dx + dy * dy + dz * dz;
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }
    }
}
