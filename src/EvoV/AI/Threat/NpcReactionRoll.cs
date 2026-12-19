using System;

namespace EvoV.AI
{
    /// <summary>Hold-up reaction an NPC can roll after a short notice delay.</summary>
    public enum NpcReactionRollOutcome
    {
        Surrender = 0,
        Flee = 1,
        Combat = 2
    }

    /// <summary>Normalized probability triple for a hold-up reaction roll.</summary>
    public readonly struct NpcReactionWeights
    {
        public NpcReactionWeights(double surrender, double flee, double combat)
        {
            Surrender = surrender;
            Flee = flee;
            Combat = combat;
        }

        public double Surrender { get; }
        public double Flee { get; }
        public double Combat { get; }
    }

    /// <summary>
    /// Pure hold-up reaction roller. The base is a strong surrender majority; tier, weapon,
    /// wounds and a recent robbery shift the odds. All modifiers are named constants and the
    /// final triple is normalized so the total is exactly 1.
    /// </summary>
    public static class NpcReactionRoll
    {
        public const double BaseSurrenderWeight = 0.70;
        public const double BaseFleeWeight = 0.20;
        public const double BaseCombatWeight = 0.10;

        public const double LowMidTierSurrenderBonus = 0.10;
        public const double HighHostileTierSurrenderPenalty = 0.15;
        public const double HighHostilePenaltyFleeShare = 0.075;
        public const double HighHostilePenaltyCombatShare = 0.075;

        public const double LongGunSurrenderBonus = 0.10;
        public const double LongGunFleePenalty = 0.05;
        public const double LongGunCombatPenalty = 0.05;

        public const double MeleeSurrenderPenalty = 0.15;
        public const double MeleeFleeShare = 0.075;
        public const double MeleeCombatShare = 0.075;

        public const double WoundedSurrenderWeight = 0.90;
        public const double WoundedFleeWeight = 0.10;

        public const double PreviouslyRobbedFleeShare = 0.075;
        public const double PreviouslyRobbedCombatShare = 0.075;

        /// <summary>Computes the normalized weight triple for the supplied context.</summary>
        public static NpcReactionWeights GetWeights(
            NpcSocioTier tier,
            WeaponThreat threat,
            bool wounded,
            bool previouslyRobbed)
        {
            if (wounded)
            {
                return new NpcReactionWeights(WoundedSurrenderWeight, WoundedFleeWeight, 0.0);
            }

            double surrender = BaseSurrenderWeight;
            double flee = BaseFleeWeight;
            double combat = BaseCombatWeight;

            if (tier == NpcSocioTier.Low || tier == NpcSocioTier.Mid)
            {
                surrender += LowMidTierSurrenderBonus;
            }
            else if (tier == NpcSocioTier.High || tier == NpcSocioTier.HostileGang)
            {
                surrender -= HighHostileTierSurrenderPenalty;
                flee += HighHostilePenaltyFleeShare;
                combat += HighHostilePenaltyCombatShare;
            }

            if (threat == WeaponThreat.LongGun)
            {
                surrender += LongGunSurrenderBonus;
                flee -= LongGunFleePenalty;
                combat -= LongGunCombatPenalty;
            }
            else if (threat == WeaponThreat.Melee)
            {
                surrender -= MeleeSurrenderPenalty;
                flee += MeleeFleeShare;
                combat += MeleeCombatShare;
            }

            if (previouslyRobbed)
            {
                flee += PreviouslyRobbedFleeShare;
                combat += PreviouslyRobbedCombatShare;
            }

            surrender = Math.Max(0.0, surrender);
            flee = Math.Max(0.0, flee);
            combat = Math.Max(0.0, combat);

            double total = surrender + flee + combat;
            if (total <= 0.0)
            {
                return new NpcReactionWeights(BaseSurrenderWeight, BaseFleeWeight, BaseCombatWeight);
            }

            return new NpcReactionWeights(surrender / total, flee / total, combat / total);
        }

        /// <summary>Rolls a hold-up outcome using the supplied seeded random source.</summary>
        public static NpcReactionRollOutcome Roll(
            NpcSocioTier tier,
            WeaponThreat threat,
            bool wounded,
            bool previouslyRobbed,
            Random rng)
        {
            if (rng == null)
            {
                throw new ArgumentNullException(nameof(rng));
            }

            NpcReactionWeights weights = GetWeights(tier, threat, wounded, previouslyRobbed);
            double roll = rng.NextDouble();

            if (roll < weights.Surrender)
            {
                return NpcReactionRollOutcome.Surrender;
            }

            if (roll < weights.Surrender + weights.Flee)
            {
                return NpcReactionRollOutcome.Flee;
            }

            return NpcReactionRollOutcome.Combat;
        }
    }


    /// <summary>
    /// Pure trigger state machine for the E-holdup notice. The reaction roll runs
    /// automatically on the first tick after the notice elapses, with or without a
    /// second E press.
    /// </summary>
    public enum ThreatTriggerAction
    {
        OnCooldown = 0,
        AwaitNotice = 1,
        StartNotice = 2,
        Roll = 3
    }

    public static class ThreatTriggerEvaluator
    {
        public static ThreatTriggerAction ResolveThreatTrigger(
            long noticeUntilMs,
            long nowMs,
            bool eQueued,
            long cooldownUntilMs)
        {
            if (nowMs < cooldownUntilMs)
            {
                return ThreatTriggerAction.OnCooldown;
            }

            if (noticeUntilMs > nowMs)
            {
                return ThreatTriggerAction.AwaitNotice;
            }

            if (noticeUntilMs == 0)
            {
                return eQueued ? ThreatTriggerAction.StartNotice : ThreatTriggerAction.OnCooldown;
            }

            return ThreatTriggerAction.Roll;
        }
    }
}
