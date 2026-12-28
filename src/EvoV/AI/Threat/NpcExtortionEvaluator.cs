using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    public readonly struct ExtortionResolution
    {
        public ExtortionResolution(bool isEligible, ExtortionReaction reaction, int dropAmount)
        {
            IsEligible = isEligible;
            Reaction = reaction;
            DropAmount = dropAmount;
        }

        public bool IsEligible { get; }
        public ExtortionReaction Reaction { get; }
        public int DropAmount { get; }
    }

    /// <summary>
    /// Classifies NPC socioeconomic tiers deterministically from zone, ped traits, and carried money.
    /// </summary>
    public static class NpcProfileClassifier
    {
        private static readonly HashSet<string> HighIncomeZones = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ROCKF", "VINE", "RICHM", "CHU", "DELPE", "BEACH", "GOLFC", "BHILL", "MORN", "MOVIE", "BURTON", "PBLUFF", "PACIFIC"
        };

        private static readonly HashSet<string> LowIncomeZones = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SANDY", "PALETO", "GRAPES", "DESRT", "ALAMO", "PROCO", "BRADP", "CANNY", "MTGORDO", "MTCHIL",
            "SLAB", "STAD", "CYPRE", "ELBURR", "EBURO", "DAVIS", "CHAMH", "RANCHO", "STRAW", "BANNING"
        };

        public static NpcSocioTier ClassifySocioTier(
            string zoneCode,
            int pedType,
            int pedMoney,
            bool isGangOrSecurity)
        {
            if (isGangOrSecurity)
            {
                return NpcSocioTier.HostileGang;
            }

            int safeMoney = Math.Max(0, pedMoney);
            string zone = string.IsNullOrWhiteSpace(zoneCode) ? string.Empty : zoneCode.Trim();

            if (HighIncomeZones.Contains(zone) || safeMoney >= 80)
            {
                return NpcSocioTier.High;
            }

            if ((LowIncomeZones.Contains(zone) && safeMoney < 45) || safeMoney < 20)
            {
                return NpcSocioTier.Low;
            }

            return NpcSocioTier.Mid;
        }
    }

    /// <summary>
    /// Pure-C# extortion reaction and socioeconomic cash-drop resolver.
    /// </summary>
    public static class NpcExtortionEvaluator
    {

        public static ExtortionResolution EvaluateExtortion(
            NpcTrackedState target,
            NpcSocioTier tier,
            bool playerHasFirearm,
            bool hasNearbyAlliesOrCops,
            int seed)
        {
            if (target == null || target.IsDeadOrInjured || target.IsCop || target.HasBeenExtorted)
            {
                return new ExtortionResolution(false, ExtortionReaction.Flee, 0);
            }

            uint mix = MixHash((uint)target.PedHandle, (uint)seed);
            int roll = (int)(mix % 100u);

            GetReactionThresholds(tier, target.HasWeapon, playerHasFirearm, hasNearbyAlliesOrCops, out int surrenderMax, out int fleeMax);

            ExtortionReaction reaction;
            if (roll < surrenderMax)
            {
                reaction = ExtortionReaction.Surrender;
            }
            else if (roll < fleeMax)
            {
                reaction = ExtortionReaction.Flee;
            }
            else
            {
                reaction = ExtortionReaction.Retaliate;
            }

            int dropAmount = 0;
            if (reaction == ExtortionReaction.Surrender)
            {
                uint dropMix = MixHash(mix, 0x9E3779B9u);
                dropAmount = ComputeDropAmount(tier, dropMix);
            }

            return new ExtortionResolution(true, reaction, dropAmount);
        }

        private static void GetReactionThresholds(
            NpcSocioTier tier,
            bool targetHasWeapon,
            bool playerHasFirearm,
            bool hasNearbyAlliesOrCops,
            out int surrenderExclusiveMax,
            out int fleeExclusiveMax)
        {
            int surrender;
            int flee;

            switch (tier)
            {
                case NpcSocioTier.Low:
                    surrender = playerHasFirearm ? 72 : 42;
                    flee = playerHasFirearm ? 94 : 78;
                    break;
                case NpcSocioTier.Mid:
                    surrender = playerHasFirearm ? 76 : 36;
                    flee = playerHasFirearm ? 95 : 80;
                    break;
                case NpcSocioTier.High:
                    surrender = playerHasFirearm ? 74 : 28;
                    flee = playerHasFirearm ? 96 : 86;
                    break;
                case NpcSocioTier.HostileGang:
                    surrender = playerHasFirearm ? 32 : 8;
                    flee = playerHasFirearm ? 52 : 24;
                    break;
                default:
                    surrender = 65;
                    flee = 90;
                    break;
            }

            if (targetHasWeapon && !playerHasFirearm)
            {
                surrender = Math.Min(surrender, 12);
                flee = Math.Min(flee, 30);
            }
            else if (targetHasWeapon)
            {
                surrender = Math.Max(15, surrender - 20);
                flee = Math.Max(surrender + 15, flee - 15);
            }

            if (hasNearbyAlliesOrCops)
            {
                surrender = Math.Max(5, surrender - 22);
                flee = Math.Max(surrender + 12, flee - 10);
            }

            surrenderExclusiveMax = Math.Max(0, Math.Min(100, surrender));
            fleeExclusiveMax = Math.Max(surrenderExclusiveMax, Math.Min(100, flee));
        }

        private static int ComputeDropAmount(NpcSocioTier tier, uint mix)
        {
            int min;
            int max;

            switch (tier)
            {
                case NpcSocioTier.Low:
                    min = 18;
                    max = 55;
                    break;
                case NpcSocioTier.High:
                    min = 140;
                    max = 360;
                    break;
                case NpcSocioTier.HostileGang:
                    min = 90;
                    max = 220;
                    break;
                case NpcSocioTier.Mid:
                default:
                    min = 55;
                    max = 130;
                    break;
            }

            int span = (max - min) + 1;
            return min + (int)(mix % (uint)span);
        }

        private static uint MixHash(uint pedHash, uint seed)
        {
            uint x = (pedHash * 2654435761u) ^ seed;
            x ^= x >> 16;
            x *= 0x7FEB352Du;
            x ^= x >> 15;
            x *= 0x846CA68Bu;
            x ^= x >> 16;
            return x;
        }
    }

    /// <summary>
    /// Tracks rolling district-level mugging/extortion heat and a global anti-spam cooldown
    /// shared across both menu intimidation ("Ancam / Todong") and aim-threat holdups.
    /// </summary>
    public sealed class NpcZoneHeatTracker
    {
        public const long ZoneHeatWindowMs = 10 * 60 * 1000L;
        public const long GlobalIntimidateCooldownMs = 6000L;
        public const int MaxZoneHeat = 5;

        private readonly Dictionary<string, List<long>> _incidentsByZone =
            new Dictionary<string, List<long>>(StringComparer.OrdinalIgnoreCase);

        private long _lastIntimidateAtMs;

        public static string NormalizeZone(string zoneCode)
        {
            return string.IsNullOrWhiteSpace(zoneCode) ? "LOS_SANTOS" : zoneCode.Trim().ToUpperInvariant();
        }

        public static float GetCashMultiplier(int zoneHeatLevel)
        {
            if (zoneHeatLevel <= 1)
            {
                return 1.0f;
            }

            if (zoneHeatLevel == 2)
            {
                return 0.80f;
            }

            if (zoneHeatLevel == 3)
            {
                return 0.65f;
            }

            return 0.50f;
        }

        public int GetZoneHeat(string zoneCode, long nowMs)
        {
            string key = NormalizeZone(zoneCode);
            if (!_incidentsByZone.TryGetValue(key, out List<long> timestamps) || timestamps.Count == 0)
            {
                return 0;
            }

            PruneExpired(timestamps, nowMs);
            return Math.Min(MaxZoneHeat, timestamps.Count);
        }

        public bool IsGlobalCooldownActive(long nowMs, out long remainingMs)
        {
            if (_lastIntimidateAtMs <= 0L)
            {
                remainingMs = 0L;
                return false;
            }

            long expiresAt = _lastIntimidateAtMs + GlobalIntimidateCooldownMs;
            if (nowMs < expiresAt)
            {
                remainingMs = expiresAt - nowMs;
                return true;
            }

            remainingMs = 0L;
            return false;
        }

        public int RecordIncident(string zoneCode, long nowMs, bool updateGlobalCooldown = true)
        {
            string key = NormalizeZone(zoneCode);
            if (!_incidentsByZone.TryGetValue(key, out List<long> timestamps))
            {
                timestamps = new List<long>(8);
                _incidentsByZone[key] = timestamps;
            }

            PruneExpired(timestamps, nowMs);
            timestamps.Add(nowMs);
            if (timestamps.Count > MaxZoneHeat * 2)
            {
                timestamps.RemoveRange(0, timestamps.Count - MaxZoneHeat);
            }

            if (updateGlobalCooldown)
            {
                _lastIntimidateAtMs = nowMs;
            }

            return Math.Min(MaxZoneHeat, timestamps.Count);
        }

        public void Reset()
        {
            _incidentsByZone.Clear();
            _lastIntimidateAtMs = 0L;
        }

        private static void PruneExpired(List<long> timestamps, long nowMs)
        {
            long cutoff = nowMs - ZoneHeatWindowMs;
            for (int i = timestamps.Count - 1; i >= 0; i--)
            {
                if (timestamps[i] < cutoff)
                {
                    timestamps.RemoveAt(i);
                }
            }
        }
    }
}
