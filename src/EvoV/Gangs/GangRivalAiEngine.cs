using System;
using System.Collections.Generic;

namespace EvoV.Gangs
{
    public readonly struct GangRivalRaidDecision
    {
        public bool ShouldTriggerRaid { get; }
        public string TargetZoneId { get; }
        public string TargetZoneName { get; }
        public string AttackerGangId { get; }
        public string AttackerGangName { get; }
        public double ComputedProbability { get; }
        public string Reason { get; }

        public GangRivalRaidDecision(
            bool shouldTriggerRaid,
            string targetZoneId,
            string targetZoneName,
            string attackerGangId,
            string attackerGangName,
            double computedProbability,
            string reason)
        {
            ShouldTriggerRaid = shouldTriggerRaid;
            TargetZoneId = targetZoneId ?? string.Empty;
            TargetZoneName = targetZoneName ?? string.Empty;
            AttackerGangId = attackerGangId ?? string.Empty;
            AttackerGangName = attackerGangName ?? string.Empty;
            ComputedProbability = computedProbability;
            Reason = reason ?? string.Empty;
        }

        public static GangRivalRaidDecision None(string reason, double prob = 0.0) =>
            new GangRivalRaidDecision(false, string.Empty, string.Empty, string.Empty, string.Empty, prob, reason);
    }

    /// <summary>
    /// Pure C# passive rival AI evaluator that decides when a rival gang launches a retaliatory raid
    /// against one of the player's turf zones based on GangHeat, zone vulnerability, and raid cooldowns.
    /// </summary>
    public sealed class GangRivalAiEngine
    {
        public const long DefaultRaidCooldownSeconds = 1800; // 30 minutes
        public const int MinHeatForPassiveRaid = 25;
        public const double BaseRaidProbability = 0.08;
        public const double MaxRaidProbability = 0.55;

        public static double ComputeRaidProbability(int gangHeat, int ownedZoneCount, int weakestZoneLevel)
        {
            if (ownedZoneCount <= 0 || gangHeat < MinHeatForPassiveRaid)
            {
                return 0.0;
            }

            double heatFactor = Math.Max(0.0, Math.Min(1.0, (gangHeat - MinHeatForPassiveRaid) / (double)(GangService.MaxGangHeat - MinHeatForPassiveRaid)));
            double spreadBonus = Math.Min(0.12, Math.Max(0, ownedZoneCount - 1) * 0.025);
            double weaknessBonus = weakestZoneLevel <= 1 ? 0.08 : (weakestZoneLevel == 2 ? 0.04 : 0.0);
            double prob = BaseRaidProbability + (heatFactor * 0.30) + spreadBonus + weaknessBonus;
            return Math.Max(0.0, Math.Min(MaxRaidProbability, prob));
        }

        public GangRivalRaidDecision EvaluatePassiveRaid(
            GangService service,
            long nowUnix,
            double rollZeroToOne,
            long raidCooldownSeconds = DefaultRaidCooldownSeconds)
        {
            if (service == null || !service.HasGang)
            {
                return GangRivalRaidDecision.None("Pemain belum tergabung dalam gang.");
            }

            if (nowUnix - service.LastRivalRaidUnix < Math.Max(0, raidCooldownSeconds))
            {
                return GangRivalRaidDecision.None("Masa tenang raid rival masih aktif.");
            }

            List<TurfZoneState> owned = service.GetOwnedZones(service.PlayerGangId);
            if (owned.Count == 0)
            {
                return GangRivalRaidDecision.None("Belum ada wilayah yang dikuasai.");
            }

            // Pick vulnerable zone (lowest strength level among zones not on war cooldown)
            TurfZoneState candidate = null;
            for (int i = 0; i < owned.Count; i++)
            {
                TurfZoneState z = owned[i];
                if (service.IsZoneOnWarCooldown(z.ZoneId, nowUnix))
                {
                    continue;
                }

                if (candidate == null || z.StrengthLevel < candidate.StrengthLevel)
                {
                    candidate = z;
                }
            }

            if (candidate == null)
            {
                return GangRivalRaidDecision.None("Semua wilayah milik pemain sedang masa tenang.");
            }

            double prob = ComputeRaidProbability(service.GangHeat, owned.Count, candidate.StrengthLevel);
            if (prob <= 0.0)
            {
                return GangRivalRaidDecision.None("Heat gang terlalu rendah untuk memicu raid rival.", 0.0);
            }

            double clampedRoll = Math.Max(0.0, Math.Min(1.0, rollZeroToOne));
            if (clampedRoll >= prob)
            {
                return GangRivalRaidDecision.None("Rival belum melancarkan serangan.", prob);
            }

            GangDefinition attacker = PickRivalAttacker(service, nowUnix);
            if (attacker == null)
            {
                return GangRivalRaidDecision.None("Tidak ada faksi rival yang tersedia.", prob);
            }

            TurfZoneDefinition def = GangCatalog.FindZoneById(candidate.ZoneId);
            string zoneName = def != null ? def.DisplayName : candidate.ZoneId;

            return new GangRivalRaidDecision(
                shouldTriggerRaid: true,
                targetZoneId: candidate.ZoneId,
                targetZoneName: zoneName,
                attackerGangId: attacker.Id,
                attackerGangName: attacker.Name,
                computedProbability: prob,
                reason: $"{attacker.Name} menyerang {zoneName} (Heat {service.GangHeat}%).");
        }

        private static GangDefinition PickRivalAttacker(GangService service, long nowUnix)
        {
            IReadOnlyList<GangDefinition> factions = service.GetBuiltinFactions();
            GangDefinition best = null;
            int bestScore = int.MinValue;

            for (int i = 0; i < factions.Count; i++)
            {
                GangDefinition f = factions[i];
                if (string.Equals(f.Id, service.PlayerGangId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (service.IsTruceActive(f.Id, nowUnix))
                {
                    continue;
                }

                GangDiplomacyRecord diplo = service.GetDiplomacyRecord(f.Id);
                if (diplo != null && diplo.Status == GangDiplomacyStatus.Allied)
                {
                    continue;
                }

                int zoneScore = service.GetOwnedZones(f.Id).Count * 10;
                int focusBonus = f.AiFocus == GangAiFocus.Expansion ? 15
                    : (f.AiFocus == GangAiFocus.Weapons ? 10 : 5);
                int hostilityBonus = diplo != null && diplo.Standing < 0 ? Math.Min(20, -diplo.Standing / 5) : 0;
                int total = zoneScore + focusBonus + hostilityBonus;
                if (total > bestScore)
                {
                    bestScore = total;
                    best = f;
                }
            }

            return best;
        }
    }
}
