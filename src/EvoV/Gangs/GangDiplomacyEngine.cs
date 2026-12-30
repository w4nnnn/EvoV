using System;
using System.Text;

namespace EvoV.Gangs
{
    public enum GangDiplomacyActionKind
    {
        None = 0,
        OfferTruce = 1,
        DemandTribute = 2,
        DeclareRaid = 3,
        SendWarning = 4,
        PraiseStrength = 5
    }

    public readonly struct GangDiplomacyEvent
    {
        public GangDiplomacyActionKind ActionKind { get; }
        public string RivalGangId { get; }
        public string RivalGangName { get; }
        public string BossName { get; }
        public string SmsBody { get; }
        public int TributeAmount { get; }
        public int StandingDelta { get; }
        public long TruceDurationSeconds { get; }

        public GangDiplomacyEvent(
            GangDiplomacyActionKind actionKind,
            string rivalGangId,
            string rivalGangName,
            string bossName,
            string smsBody,
            int tributeAmount = 0,
            int standingDelta = 0,
            long truceDurationSeconds = 0)
        {
            ActionKind = actionKind;
            RivalGangId = rivalGangId ?? string.Empty;
            RivalGangName = rivalGangName ?? string.Empty;
            BossName = bossName ?? string.Empty;
            SmsBody = smsBody ?? string.Empty;
            TributeAmount = tributeAmount;
            StandingDelta = standingDelta;
            TruceDurationSeconds = truceDurationSeconds;
        }

        public static GangDiplomacyEvent None => new GangDiplomacyEvent(
            GangDiplomacyActionKind.None, string.Empty, string.Empty, string.Empty, string.Empty);
    }

    /// <summary>
    /// Pure C# diplomacy engine managing faction standing transitions, truce/tribute rules,
    /// deterministic rival boss SMS generation, and compact LLM prompt context synthesis.
    /// </summary>
    public sealed class GangDiplomacyEngine
    {
        public const int MinStanding = -100;
        public const int MaxStanding = 100;
        public const long DefaultTruceDurationSeconds = 3600; // 60 real minutes
        public const int BaseTributeCost = 2500;

        public static int ClampStanding(int standing)
        {
            return standing < MinStanding ? MinStanding : (standing > MaxStanding ? MaxStanding : standing);
        }

        public static GangDiplomacyStatus ComputeStatus(int standing, bool hasActiveTruce)
        {
            if (hasActiveTruce && standing >= -10)
            {
                return GangDiplomacyStatus.Truce;
            }

            if (standing <= -60) return GangDiplomacyStatus.War;
            if (standing <= -20) return GangDiplomacyStatus.Hostile;
            if (standing < 20) return GangDiplomacyStatus.Neutral;
            if (standing < 60) return GangDiplomacyStatus.Truce;
            return GangDiplomacyStatus.Allied;
        }

        public static string GetBossName(string factionId)
        {
            if (string.IsNullOrWhiteSpace(factionId))
            {
                return "Bos Rival";
            }

            switch (factionId.Trim().ToLowerInvariant())
            {
                case "families": return "OG Marcus";
                case "ballas": return "Big Kev";
                case "vagos": return "El Toro";
                case "marabunta": return "Rico Mendoza";
                case "triads": return "Wei Chen";
                case "lost_mc": return "Jax Vance";
                default: return "Bos " + factionId;
            }
        }

        public static int ComputeTributeCost(int standing, int rivalOwnedZones)
        {
            int hostility = Math.Max(0, -standing); // 0..100
            int zoneScale = Math.Max(1, rivalOwnedZones);
            return BaseTributeCost + (hostility * 20) + (zoneScale * 300);
        }

        public GangDiplomacyEvent EvaluateDiplomacyPulse(
            GangService service,
            string rivalGangId,
            long nowUnix,
            string triggerContext = null)
        {
            if (service == null || !service.HasGang || string.IsNullOrWhiteSpace(rivalGangId))
            {
                return GangDiplomacyEvent.None;
            }

            if (string.Equals(rivalGangId, service.PlayerGangId, StringComparison.OrdinalIgnoreCase))
            {
                return GangDiplomacyEvent.None;
            }

            GangDefinition rival = service.GetFaction(rivalGangId);
            if (rival == null)
            {
                return GangDiplomacyEvent.None;
            }

            GangDiplomacyRecord rec = service.GetDiplomacyRecord(rivalGangId);
            int standing = rec != null ? rec.Standing : 0;
            bool truceActive = service.IsTruceActive(rivalGangId, nowUnix);
            string boss = GetBossName(rival.Id);
            string playerGangName = service.GetPlayerGang()?.Name ?? "gang kamu";
            int rivalZones = service.GetOwnedZones(rival.Id).Count;

            if (truceActive || standing >= 20)
            {
                return new GangDiplomacyEvent(
                    GangDiplomacyActionKind.PraiseStrength,
                    rival.Id,
                    rival.Name,
                    boss,
                    $"[{rival.Name}] {boss}: Bisnis jalan lancar, {playerGangName}. Selama kita saling jaga batas, jalanan tetap aman.");
            }

            if (standing <= -60)
            {
                return new GangDiplomacyEvent(
                    GangDiplomacyActionKind.DeclareRaid,
                    rival.Id,
                    rival.Name,
                    boss,
                    $"[{rival.Name}] {boss}: Kalian sudah kelewatan, {playerGangName}! Anak buahku siap merebut balik wilayah kalian.");
            }

            if (standing <= -20)
            {
                int tribute = ComputeTributeCost(standing, rivalZones);
                return new GangDiplomacyEvent(
                    GangDiplomacyActionKind.DemandTribute,
                    rival.Id,
                    rival.Name,
                    boss,
                    $"[{rival.Name}] {boss}: Ketegangan makin panas. Kirim uang damai ${tribute:N0} jika tidak ingin wilayahmu diserang.",
                    tributeAmount: tribute,
                    truceDurationSeconds: DefaultTruceDurationSeconds);
            }

            return new GangDiplomacyEvent(
                GangDiplomacyActionKind.OfferTruce,
                rival.Id,
                rival.Name,
                boss,
                $"[{rival.Name}] {boss}: Kita lihat {playerGangName} mulai besar. Mau gencatan senjata sementara biar bisnis sama-sama jalan?",
                tributeAmount: BaseTributeCost,
                truceDurationSeconds: DefaultTruceDurationSeconds);
        }

        public static string BuildLlmPromptContext(GangService service, string rivalGangId, string recentEvent)
        {
            if (service == null || string.IsNullOrWhiteSpace(rivalGangId))
            {
                return string.Empty;
            }

            GangDefinition rival = service.GetFaction(rivalGangId);
            GangDiplomacyRecord rec = service.GetDiplomacyRecord(rivalGangId);
            var sb = new StringBuilder(256);
            sb.Append("Rival: ").Append(rival?.Name ?? rivalGangId);
            sb.Append(" (Boss: ").Append(GetBossName(rivalGangId)).Append(") | ");
            sb.Append("PlayerGang: ").Append(service.GetPlayerGang()?.Name ?? "None").Append(" | ");
            sb.Append("Standing: ").Append(rec?.Standing ?? 0);
            sb.Append(" (").Append(rec?.Status ?? GangDiplomacyStatus.Neutral).Append(") | ");
            sb.Append("Heat: ").Append(service.GangHeat).Append("%");
            if (!string.IsNullOrWhiteSpace(recentEvent))
            {
                sb.Append(" | Event: ").Append(recentEvent.Trim());
            }

            return sb.ToString();
        }
    }
}
