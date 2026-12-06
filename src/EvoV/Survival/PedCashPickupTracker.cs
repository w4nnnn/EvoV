using System;
using System.Collections.Generic;
using EvoV.Core;

namespace EvoV.Survival
{
    public readonly struct PedCashObservation
    {
        public PedCashObservation(
            int pedHandle,
            int currentMoney,
            bool isDeadOrInjured,
            bool hasWeapon,
            float x,
            float y,
            float z)
        {
            PedHandle = pedHandle;
            CurrentMoney = currentMoney;
            IsDeadOrInjured = isDeadOrInjured;
            HasWeapon = hasWeapon;
            X = x;
            Y = y;
            Z = z;
        }

        public int PedHandle { get; }

        public int CurrentMoney { get; }

        public bool IsDeadOrInjured { get; }

        public bool HasWeapon { get; }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }
    }

    public readonly struct PickupPropObservation
    {
        public PickupPropObservation(int propHandle, uint modelHash, float x, float y, float z)
        {
            PropHandle = propHandle;
            ModelHash = modelHash;
            X = x;
            Y = y;
            Z = z;
        }

        public int PropHandle { get; }

        public uint ModelHash { get; }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }
    }

    public sealed class CashPickupTickResult
    {
        public CashPickupTickResult(int collectedCash, IReadOnlyList<int> forceDeletePropHandles, IReadOnlyList<string> debugEvents)
        {
            CollectedCash = collectedCash;
            ForceDeletePropHandles = forceDeletePropHandles;
            DebugEvents = debugEvents;
        }

        public int CollectedCash { get; }

        public IReadOnlyList<int> ForceDeletePropHandles { get; }

        public IReadOnlyList<string> DebugEvents { get; }
    }

    /// <summary>
    /// Pure-C# tracker correlating nearby NPCs' carried cash with dropped pickup props and collection distance.
    /// Avoids dependence on Story Mode stat rewards when playing as freemode peds in Single-Player.
    /// </summary>
    public sealed class PedCashPickupTracker
    {
        private const float MaxMatchRadiusSq = 4.5f * 4.5f;
        private const float MaxUnarmedFallbackRadiusSq = 3.2f * 3.2f;
        private const float CollectVanishRadiusSq = 5.0f * 5.0f;
        private const float ForceCollectRadiusSq = 1.4f * 1.4f;
        private const float PointBlankFallbackRadiusSq = 3.0f * 3.0f;
        private const long DropSpawnWindowMs = 1500;
        private const long PointBlankFallbackDelayMs = 350;
        private const long ForceCollectHoldMs = 250;
        private const long TrackedPedExpiryMs = 30000;
        private const long PendingPickupExpiryMs = 120000;

        private static readonly HashSet<uint> KnownMoneyPropHashes = new HashSet<uint>
        {
            JoaatHash("prop_cash_pile_01"),
            JoaatHash("prop_cash_pile_02"),
            JoaatHash("prop_ld_wallet_01"),
            JoaatHash("prop_ld_wallet_01_s"),
            JoaatHash("prop_poly_bag_01"),
            JoaatHash("p_poly_bag_01_s"),
            JoaatHash("prop_cash_envelope_01"),
            JoaatHash("prop_cash_case_01"),
            JoaatHash("prop_cash_case_02"),
            JoaatHash("prop_security_case_01"),
            JoaatHash("prop_money_bag_01"),
            JoaatHash("prop_cs_heist_bag_01"),
            JoaatHash("prop_paper_bag_01"),
            JoaatHash("prop_ld_purse_01")
        };

        public static uint JoaatHash(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0u;
            }

            uint hash = 0u;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= 'A' && c <= 'Z')
                {
                    c = (char)(c + 32);
                }

                hash += c;
                hash += hash << 10;
                hash ^= hash >> 6;
            }

            hash += hash << 3;
            hash ^= hash >> 11;
            hash += hash << 15;
            return hash;
        }

        private sealed class TrackedPedEntry
        {
            public int LastMoney;
            public bool LastHasWeapon;
            public float X;
            public float Y;
            public float Z;
            public long LastSeenMs;
            public long DropDetectedMs;
            public bool SawZeroMoney;
            public bool IsResolved;
        }

        private sealed class PendingPickupEntry
        {
            public int PropHandle;
            public int Amount;
            public float X;
            public float Y;
            public float Z;
            public long PlayerCloseSinceMs;
            public long ExpiresMs;
        }

        private sealed class ExternalDropEntry
        {
            public int Amount;
            public float X;
            public float Y;
            public float Z;
            public long CreatedMs;
        }

        private readonly Dictionary<int, TrackedPedEntry> _trackedPeds = new Dictionary<int, TrackedPedEntry>();
        private readonly Dictionary<int, PendingPickupEntry> _pendingPickups = new Dictionary<int, PendingPickupEntry>();
        private readonly List<ExternalDropEntry> _externalDrops = new List<ExternalDropEntry>();
        private readonly HashSet<int> _knownPropHandles = new HashSet<int>();
        private readonly HashSet<int> _claimedPropHandles = new HashSet<int>();

        private bool _hasBaseline;
        private bool _hasPrevPlayerPos;
        private float _prevPlayerX;
        private float _prevPlayerY;
        private float _prevPlayerZ;

        public void Reset()
        {
            _trackedPeds.Clear();
            _pendingPickups.Clear();
            _externalDrops.Clear();
            _knownPropHandles.Clear();
            _claimedPropHandles.Clear();
            _hasBaseline = false;
            _hasPrevPlayerPos = false;
        }

        public void RegisterExternalCashDrop(long nowMs, float x, float y, float z, int cashValue, int sourcePedHandle = 0)
        {
            if (sourcePedHandle != 0)
            {
                if (!_trackedPeds.TryGetValue(sourcePedHandle, out TrackedPedEntry tracked))
                {
                    tracked = new TrackedPedEntry();
                    _trackedPeds[sourcePedHandle] = tracked;
                }

                tracked.LastMoney = 0;
                tracked.IsResolved = true;
                tracked.LastSeenMs = nowMs;
            }

            if (cashValue <= 0 || float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z))
            {
                return;
            }

            _externalDrops.Add(new ExternalDropEntry
            {
                Amount = cashValue,
                X = x,
                Y = y,
                Z = z,
                CreatedMs = nowMs
            });
        }

        public static bool IsKnownMoneyPropModel(uint modelHash)
        {
            return KnownMoneyPropHashes.Contains(modelHash);
        }

        public CashPickupTickResult Update(
            long nowMs,
            float playerX,
            float playerY,
            float playerZ,
            bool isPlayerAlive,
            IReadOnlyList<PedCashObservation> nearbyPeds,
            IReadOnlyList<PickupPropObservation> nearbyProps)
        {
            var forceDeleteProps = new List<int>();
            var debugEvents = new List<string>();
            int collectedCash = 0;

            var currentPropHandles = new HashSet<int>();
            var newlySpawnedProps = new List<PickupPropObservation>();
            if (nearbyProps != null)
            {
                for (int i = 0; i < nearbyProps.Count; i++)
                {
                    PickupPropObservation prop = nearbyProps[i];
                    if (prop.PropHandle == 0)
                    {
                        continue;
                    }

                    currentPropHandles.Add(prop.PropHandle);
                    if (_hasBaseline && !_knownPropHandles.Contains(prop.PropHandle))
                    {
                        newlySpawnedProps.Add(prop);
                    }
                }
            }

            if (!isPlayerAlive)
            {
                RecordEndOfTickProps(currentPropHandles, playerX, playerY, playerZ);
                return new CashPickupTickResult(0, forceDeleteProps, debugEvents);
            }

            // 1. Update live NPC cash cache and bind drops when an NPC is defeated or drops money.
            if (nearbyPeds != null)
            {
                for (int i = 0; i < nearbyPeds.Count; i++)
                {
                    PedCashObservation ped = nearbyPeds[i];
                    if (ped.PedHandle == 0)
                    {
                        continue;
                    }

                    if (!ped.IsDeadOrInjured && ped.CurrentMoney > 0)
                    {
                        if (!_trackedPeds.TryGetValue(ped.PedHandle, out TrackedPedEntry existing))
                        {
                            existing = new TrackedPedEntry();
                            _trackedPeds[ped.PedHandle] = existing;
                        }

                        existing.LastMoney = ped.CurrentMoney;
                        existing.LastHasWeapon = ped.HasWeapon;
                        existing.X = ped.X;
                        existing.Y = ped.Y;
                        existing.Z = ped.Z;
                        existing.LastSeenMs = nowMs;
                        existing.DropDetectedMs = 0;
                        existing.SawZeroMoney = false;
                        existing.IsResolved = false;
                        continue;
                    }

                    if (!_trackedPeds.TryGetValue(ped.PedHandle, out TrackedPedEntry tracked) || tracked.IsResolved || tracked.LastMoney <= 0)
                    {
                        continue;
                    }

                    bool dropped = ped.IsDeadOrInjured || ped.CurrentMoney == 0;
                    if (!dropped)
                    {
                        continue;
                    }

                    tracked.X = ped.X;
                    tracked.Y = ped.Y;
                    tracked.Z = ped.Z;
                    tracked.LastSeenMs = nowMs;
                    if (ped.CurrentMoney == 0)
                    {
                        tracked.SawZeroMoney = true;
                    }

                    if (tracked.DropDetectedMs == 0)
                    {
                        tracked.DropDetectedMs = nowMs;
                    }

                    PickupPropObservation? matchedProp = FindMatchingDropProp(tracked, newlySpawnedProps, nearbyProps);
                    if (matchedProp.HasValue)
                    {
                        PickupPropObservation prop = matchedProp.Value;
                        _claimedPropHandles.Add(prop.PropHandle);
                        _pendingPickups[prop.PropHandle] = new PendingPickupEntry
                        {
                            PropHandle = prop.PropHandle,
                            Amount = tracked.LastMoney,
                            X = prop.X,
                            Y = prop.Y,
                            Z = prop.Z,
                            PlayerCloseSinceMs = 0,
                            ExpiresMs = nowMs + PendingPickupExpiryMs
                        };
                        tracked.IsResolved = true;
                        debugEvents.Add($"Matched NPC drop ${tracked.LastMoney} -> prop={prop.PropHandle} (model=0x{prop.ModelHash:X8}).");
                    }
                    else if (tracked.SawZeroMoney &&
                             (nowMs - tracked.DropDetectedMs) >= PointBlankFallbackDelayMs &&
                             IsNearPlayer(tracked.X, tracked.Y, tracked.Z, playerX, playerY, playerZ, PointBlankFallbackRadiusSq))
                    {
                        tracked.IsResolved = true;
                        collectedCash += tracked.LastMoney;
                        debugEvents.Add($"Credited close-range NPC money drop ${tracked.LastMoney} (ped={ped.PedHandle}).");
                    }
                    else if ((nowMs - tracked.DropDetectedMs) > DropSpawnWindowMs)
                    {
                        tracked.IsResolved = true;
                    }
                }
            }

            // 1b. Bind explicit external cash drops (e.g., extortion surrenders) without double-counting source peds.
            for (int i = _externalDrops.Count - 1; i >= 0; i--)
            {
                ExternalDropEntry ext = _externalDrops[i];
                PickupPropObservation? extProp = FindClosestUnclaimedProp(newlySpawnedProps, ext.X, ext.Y, ext.Z, MaxMatchRadiusSq, requireKnownMoney: true)
                    ?? FindClosestUnclaimedProp(nearbyProps, ext.X, ext.Y, ext.Z, MaxMatchRadiusSq, requireKnownMoney: true);

                if (extProp.HasValue)
                {
                    PickupPropObservation prop = extProp.Value;
                    _claimedPropHandles.Add(prop.PropHandle);
                    _pendingPickups[prop.PropHandle] = new PendingPickupEntry
                    {
                        PropHandle = prop.PropHandle,
                        Amount = ext.Amount,
                        X = prop.X,
                        Y = prop.Y,
                        Z = prop.Z,
                        PlayerCloseSinceMs = 0,
                        ExpiresMs = nowMs + PendingPickupExpiryMs
                    };
                    debugEvents.Add($"Matched external drop ${ext.Amount} -> prop={prop.PropHandle} (model=0x{prop.ModelHash:X8}).");
                    _externalDrops.RemoveAt(i);
                }
                else if ((nowMs - ext.CreatedMs) >= PointBlankFallbackDelayMs &&
                         IsNearPlayer(ext.X, ext.Y, ext.Z, playerX, playerY, playerZ, PointBlankFallbackRadiusSq))
                {
                    collectedCash += ext.Amount;
                    debugEvents.Add($"Credited close-range external drop ${ext.Amount}.");
                    _externalDrops.RemoveAt(i);
                }
                else if ((nowMs - ext.CreatedMs) > DropSpawnWindowMs)
                {
                    _externalDrops.RemoveAt(i);
                }
            }

            // 2. Check active pending ground pickups for collection (vanished near player) or stuck auto-collect.
            var resolvedPickupHandles = new List<int>();
            foreach (KeyValuePair<int, PendingPickupEntry> pair in _pendingPickups)
            {
                PendingPickupEntry pending = pair.Value;
                if (nowMs >= pending.ExpiresMs)
                {
                    resolvedPickupHandles.Add(pair.Key);
                    continue;
                }

                bool stillExists = currentPropHandles.Contains(pending.PropHandle);
                if (!stillExists)
                {
                    if (IsNearPlayer(pending.X, pending.Y, pending.Z, playerX, playerY, playerZ, CollectVanishRadiusSq))
                    {
                        collectedCash += pending.Amount;
                        debugEvents.Add($"Collected ground NPC pickup +${pending.Amount} (prop={pending.PropHandle}).");
                    }

                    resolvedPickupHandles.Add(pair.Key);
                    continue;
                }

                float currentDistSq = DistanceSq(playerX, playerY, playerZ, pending.X, pending.Y, pending.Z);
                if (currentDistSq <= ForceCollectRadiusSq)
                {
                    if (pending.PlayerCloseSinceMs == 0)
                    {
                        pending.PlayerCloseSinceMs = nowMs;
                    }
                    else if ((nowMs - pending.PlayerCloseSinceMs) >= ForceCollectHoldMs)
                    {
                        collectedCash += pending.Amount;
                        forceDeleteProps.Add(pending.PropHandle);
                        resolvedPickupHandles.Add(pair.Key);
                        debugEvents.Add($"Collected stationary NPC pickup +${pending.Amount} (prop={pending.PropHandle}).");
                    }
                }
                else
                {
                    pending.PlayerCloseSinceMs = 0;
                }
            }

            for (int i = 0; i < resolvedPickupHandles.Count; i++)
            {
                _pendingPickups.Remove(resolvedPickupHandles[i]);
            }

            PruneStaleTrackedPeds(nowMs);
            RecordEndOfTickProps(currentPropHandles, playerX, playerY, playerZ);
            return new CashPickupTickResult(collectedCash, forceDeleteProps, debugEvents);
        }

        private PickupPropObservation? FindMatchingDropProp(
            TrackedPedEntry tracked,
            List<PickupPropObservation> newlySpawnedProps,
            IReadOnlyList<PickupPropObservation> nearbyProps)
        {
            PickupPropObservation? bestKnownMoney = FindClosestUnclaimedProp(newlySpawnedProps, tracked.X, tracked.Y, tracked.Z, MaxMatchRadiusSq, requireKnownMoney: true);
            if (bestKnownMoney.HasValue)
            {
                return bestKnownMoney;
            }

            // Fallback across all nearby unclaimed props (in case prop spawned same tick as baseline) matching known money hashes.
            bestKnownMoney = FindClosestUnclaimedProp(nearbyProps, tracked.X, tracked.Y, tracked.Z, MaxMatchRadiusSq, requireKnownMoney: true);
            if (bestKnownMoney.HasValue)
            {
                return bestKnownMoney;
            }

            // If ped was unarmed and a brand-new pickup prop appeared directly at their collapse location, accept it.
            if (!tracked.LastHasWeapon)
            {
                return FindClosestUnclaimedProp(newlySpawnedProps, tracked.X, tracked.Y, tracked.Z, MaxUnarmedFallbackRadiusSq, requireKnownMoney: false);
            }

            return null;
        }

        private PickupPropObservation? FindClosestUnclaimedProp(
            IReadOnlyList<PickupPropObservation> props,
            float targetX,
            float targetY,
            float targetZ,
            float maxDistSq,
            bool requireKnownMoney)
        {
            if (props == null || props.Count == 0)
            {
                return null;
            }

            PickupPropObservation? best = null;
            float bestDistSq = maxDistSq;

            for (int i = 0; i < props.Count; i++)
            {
                PickupPropObservation prop = props[i];
                if (prop.PropHandle == 0 || _claimedPropHandles.Contains(prop.PropHandle))
                {
                    continue;
                }

                if (requireKnownMoney && !KnownMoneyPropHashes.Contains(prop.ModelHash))
                {
                    continue;
                }

                float dSq = DistanceSq(prop.X, prop.Y, prop.Z, targetX, targetY, targetZ);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    best = prop;
                }
            }

            return best;
        }

        private bool IsNearPlayer(float tx, float ty, float tz, float px, float py, float pz, float thresholdSq)
        {
            if (DistanceSq(tx, ty, tz, px, py, pz) <= thresholdSq)
            {
                return true;
            }

            return _hasPrevPlayerPos && DistanceSq(tx, ty, tz, _prevPlayerX, _prevPlayerY, _prevPlayerZ) <= thresholdSq;
        }

        private void RecordEndOfTickProps(HashSet<int> currentPropHandles, float px, float py, float pz)
        {
            _knownPropHandles.Clear();
            foreach (int h in currentPropHandles)
            {
                _knownPropHandles.Add(h);
            }

            _hasBaseline = true;
            _prevPlayerX = px;
            _prevPlayerY = py;
            _prevPlayerZ = pz;
            _hasPrevPlayerPos = true;
        }

        private void PruneStaleTrackedPeds(long nowMs)
        {
            var expired = new List<int>();
            foreach (KeyValuePair<int, TrackedPedEntry> pair in _trackedPeds)
            {
                long age = nowMs - pair.Value.LastSeenMs;
                if (age > TrackedPedExpiryMs || (pair.Value.IsResolved && age > 3000))
                {
                    expired.Add(pair.Key);
                }
            }

            for (int i = 0; i < expired.Count; i++)
            {
                _trackedPeds.Remove(expired[i]);
            }
        }

        private static float DistanceSq(float ax, float ay, float az, float bx, float by, float bz)
        {
            float dx = ax - bx;
            float dy = ay - by;
            float dz = az - bz;
            return (dx * dx) + (dy * dy) + (dz * dz);
        }
    }
}
