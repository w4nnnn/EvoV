using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace EvoV.Gangs
{
    public enum GangAiFocus
    {
        Balanced = 0,
        Weapons = 1,
        Armor = 2,
        Expansion = 3
    }

    public enum GangDiplomacyStatus
    {
        War = 0,
        Hostile = 1,
        Neutral = 2,
        Truce = 3,
        Allied = 4
    }

    public enum GangIncomeMode
    {
        DirtyCash = 0,
        LaunderedBank = 1
    }

    [DataContract]
    public sealed class GangDefinition
    {
        [DataMember(Order = 1)]
        public string Id { get; set; } = string.Empty;

        [DataMember(Order = 2)]
        public string Name { get; set; } = string.Empty;

        [DataMember(Order = 3)]
        public bool IsCustom { get; set; }

        [DataMember(Order = 4)]
        public int BlipColor { get; set; } = 2;

        [DataMember(Order = 5)]
        public string RelGroupName { get; set; } = string.Empty;

        [DataMember(Order = 6)]
        public GangAiFocus AiFocus { get; set; } = GangAiFocus.Balanced;

        [DataMember(Order = 7)]
        public List<string> PedModels { get; set; } = new List<string>();

        [DataMember(Order = 8)]
        public List<string> VehicleModels { get; set; } = new List<string>();

        [DataMember(Order = 9)]
        public List<string> WeaponTiers { get; set; } = new List<string>();

        public GangDefinition Clone()
        {
            return new GangDefinition
            {
                Id = Id ?? string.Empty,
                Name = Name ?? string.Empty,
                IsCustom = IsCustom,
                BlipColor = BlipColor,
                RelGroupName = RelGroupName ?? string.Empty,
                AiFocus = AiFocus,
                PedModels = PedModels != null ? new List<string>(PedModels) : new List<string>(),
                VehicleModels = VehicleModels != null ? new List<string>(VehicleModels) : new List<string>(),
                WeaponTiers = WeaponTiers != null ? new List<string>(WeaponTiers) : new List<string>()
            };
        }
    }

    [DataContract]
    public sealed class GangFactionCatalogFile
    {
        [DataMember(Order = 1)]
        public List<GangDefinition> Factions { get; set; } = new List<GangDefinition>();
    }

    public readonly struct TurfPoint
    {
        public float X { get; }
        public float Y { get; }

        public TurfPoint(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    public readonly struct GangAttackEligibility
    {
        public bool CanAttack { get; }
        public bool IsBorderZone { get; }
        public bool IsHqLocked { get; }
        public int RemainingEnemyBuffers { get; }
        public string Reason { get; }

        public GangAttackEligibility(
            bool canAttack,
            bool isBorderZone,
            bool isHqLocked,
            int remainingEnemyBuffers,
            string reason)
        {
            CanAttack = canAttack;
            IsBorderZone = isBorderZone;
            IsHqLocked = isHqLocked;
            RemainingEnemyBuffers = remainingEnemyBuffers;
            Reason = reason ?? string.Empty;
        }
    }

    public sealed class TurfZoneDefinition
    {
        public string ZoneId { get; }
        public string DisplayName { get; }
        public string District { get; }
        public string DefaultOwnerGangId { get; }
        public float CenterX { get; }
        public float CenterY { get; }
        public float CenterZ { get; }
        public float Radius { get; }
        public int BaseIncomePerCycle { get; }
        public bool IsHoodHq { get; }
        public IReadOnlyList<TurfPoint> Polygon { get; }
        public IReadOnlyList<string> NeighborZoneIds { get; }
        public IReadOnlyList<string> LinkedShopIds { get; }

        public TurfZoneDefinition(
            string zoneId,
            string displayName,
            string district,
            string defaultOwnerGangId,
            float centerX,
            float centerY,
            float centerZ,
            float radius,
            int baseIncomePerCycle,
            bool isHoodHq,
            IReadOnlyList<TurfPoint> polygon,
            IReadOnlyList<string> neighborZoneIds,
            params string[] linkedShopIds)
        {
            ZoneId = zoneId ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            District = district ?? string.Empty;
            DefaultOwnerGangId = defaultOwnerGangId ?? string.Empty;
            CenterX = centerX;
            CenterY = centerY;
            CenterZ = centerZ;
            Radius = radius > 10f ? radius : 120f;
            BaseIncomePerCycle = Math.Max(0, baseIncomePerCycle);
            IsHoodHq = isHoodHq;
            Polygon = polygon ?? Array.Empty<TurfPoint>();
            NeighborZoneIds = neighborZoneIds ?? Array.Empty<string>();
            LinkedShopIds = linkedShopIds ?? Array.Empty<string>();
        }

        public bool ContainsPoint(float x, float y)
        {
            if (Polygon == null || Polygon.Count < 3)
            {
                float dx = x - CenterX;
                float dy = y - CenterY;
                return (dx * dx + dy * dy) <= (Radius * Radius);
            }

            bool inside = false;
            int count = Polygon.Count;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                float xi = Polygon[i].X;
                float yi = Polygon[i].Y;
                float xj = Polygon[j].X;
                float yj = Polygon[j].Y;

                bool crosses = ((yi > y) != (yj > y)) &&
                    (x < (xj - xi) * (y - yi) / ((yj - yi) == 0f ? 0.00001f : (yj - yi)) + xi);
                if (crosses)
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        public bool IsWithinExtendedBounds(float x, float y, float marginMeters)
        {
            if (ContainsPoint(x, y))
            {
                return true;
            }

            float maxR = Radius + Math.Max(0f, marginMeters);
            float dx = x - CenterX;
            float dy = y - CenterY;
            return (dx * dx + dy * dy) <= (maxR * maxR);
        }
    }

    [DataContract]
    public sealed class TurfZoneState
    {
        [DataMember(Order = 1)]
        public string ZoneId { get; set; } = string.Empty;

        [DataMember(Order = 2)]
        public string OwnerGangId { get; set; } = string.Empty;

        [DataMember(Order = 3)]
        public int StrengthLevel { get; set; } = 1;

        [DataMember(Order = 4)]
        public long UnderAttackCooldownUntilUnix { get; set; }
    }

    [DataContract]
    public sealed class GangDiplomacyRecord
    {
        [DataMember(Order = 1)]
        public string FactionA { get; set; } = string.Empty;

        [DataMember(Order = 2)]
        public string FactionB { get; set; } = string.Empty;

        [DataMember(Order = 3)]
        public int Standing { get; set; }

        [DataMember(Order = 4)]
        public GangDiplomacyStatus Status { get; set; } = GangDiplomacyStatus.Neutral;

        [DataMember(Order = 5)]
        public long TruceExpiresAtUnix { get; set; }

        [DataMember(Order = 6)]
        public string LastEventSummary { get; set; } = string.Empty;
    }

    [DataContract]
    public sealed class GangSaveData
    {
        [DataMember(Order = 1)]
        public string PlayerGangId { get; set; } = string.Empty;

        [DataMember(Order = 2)]
        public GangDefinition CustomGang { get; set; }

        [DataMember(Order = 3)]
        public GangIncomeMode IncomeMode { get; set; } = GangIncomeMode.LaunderedBank;

        [DataMember(Order = 4)]
        public int PendingDirtyCash { get; set; }

        [DataMember(Order = 5)]
        public long LastIncomeCycleUnix { get; set; }

        [DataMember(Order = 6)]
        public int TotalWarsWon { get; set; }

        [DataMember(Order = 7)]
        public int TotalWarsLost { get; set; }

        [DataMember(Order = 8)]
        public List<TurfZoneState> Zones { get; set; } = new List<TurfZoneState>();

        [DataMember(Order = 9)]
        public List<GangDiplomacyRecord> Diplomacy { get; set; } = new List<GangDiplomacyRecord>();

        [DataMember(Order = 10)]
        public int GangHeat { get; set; }

        [DataMember(Order = 11)]
        public long LastHeatDecayUnix { get; set; }

        [DataMember(Order = 12)]
        public long LastRivalRaidUnix { get; set; }
    }

    public enum GangShopTurfStatus
    {
        Neutral = 0,
        ProtectedByPlayerGang = 1,
        ExtortedByRivalGang = 2
    }

    public readonly struct GangShopTurfImpact
    {
        public GangShopTurfStatus Status { get; }
        public string ZoneId { get; }
        public string ZoneName { get; }
        public string OwnerGangId { get; }
        public string OwnerGangName { get; }
        public double RevenueMultiplier { get; }
        public double ThiefRiskMultiplier { get; }
        public double ThiefLossMultiplier { get; }

        public GangShopTurfImpact(
            GangShopTurfStatus status,
            string zoneId,
            string zoneName,
            string ownerGangId,
            string ownerGangName,
            double revenueMultiplier,
            double thiefRiskMultiplier,
            double thiefLossMultiplier)
        {
            Status = status;
            ZoneId = zoneId ?? string.Empty;
            ZoneName = zoneName ?? string.Empty;
            OwnerGangId = ownerGangId ?? string.Empty;
            OwnerGangName = ownerGangName ?? string.Empty;
            RevenueMultiplier = revenueMultiplier;
            ThiefRiskMultiplier = thiefRiskMultiplier;
            ThiefLossMultiplier = thiefLossMultiplier;
        }

        public static GangShopTurfImpact Neutral(string zoneId = "", string zoneName = "") =>
            new GangShopTurfImpact(GangShopTurfStatus.Neutral, zoneId, zoneName, string.Empty, "Netral", 1.0, 1.0, 1.0);
    }

    public readonly struct GangOperationResult
    {
        public bool Success { get; }
        public string Message { get; }
        public int CostApplied { get; }

        public GangOperationResult(bool success, string message, int costApplied = 0)
        {
            Success = success;
            Message = message ?? string.Empty;
            CostApplied = costApplied;
        }
    }

    public readonly struct GangIncomeCycleResult
    {
        public int ZonesCount { get; }
        public int GrossIncome { get; }
        public int UpkeepCost { get; }
        public int NetIncome { get; }
        public int BankCredit { get; }
        public int DirtyCashAdded { get; }
        public int CyclesProcessed { get; }

        public GangIncomeCycleResult(
            int zonesCount,
            int grossIncome,
            int upkeepCost,
            int netIncome,
            int bankCredit,
            int dirtyCashAdded,
            int cyclesProcessed)
        {
            ZonesCount = zonesCount;
            GrossIncome = grossIncome;
            UpkeepCost = upkeepCost;
            NetIncome = netIncome;
            BankCredit = bankCredit;
            DirtyCashAdded = dirtyCashAdded;
            CyclesProcessed = cyclesProcessed;
        }
    }
}
