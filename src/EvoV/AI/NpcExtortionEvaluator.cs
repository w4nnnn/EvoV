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
        /// <summary>
        /// True only when the explicit context key was pressed and a candidate exists.
        /// Aiming alone never starts extortion; HandleWeaponThreat owns aimed outcomes.
        /// </summary>
        public static bool ShouldTriggerExtortion(bool contextIntimidateQueued, bool hasCandidateHandle)
        {
            return contextIntimidateQueued && hasCandidateHandle;
        }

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
}
