using System;
using System.Globalization;

namespace EvoV.AI
{
    public static partial class NpcInteractionEngine
    {
        public readonly struct NpcQuestDestination
        {
            public NpcQuestDestination(string id, string label, string zoneCode, float x, float y, float z, string[] keywords)
            {
                Id = id;
                Label = label;
                ZoneCode = zoneCode;
                X = x;
                Y = y;
                Z = z;
                Keywords = keywords ?? Array.Empty<string>();
            }

            public string Id { get; }
            public string Label { get; }
            public string ZoneCode { get; }
            public float X { get; }
            public float Y { get; }
            public float Z { get; }
            public string[] Keywords { get; }
        }

        private static readonly NpcQuestDestination[] QuestDestinations =
        {
            new NpcQuestDestination("del_perro", "Del Perro Pier", "DELPE", -1640.0f, -1085.0f, 13.0f, new[] { "del perro", "pier", "dermaga" }),
            new NpcQuestDestination("vinewood", "Vinewood Blvd", "VINE", 310.0f, 180.0f, 103.5f, new[] { "vinewood", "hollywood", "bioskop" }),
            new NpcQuestDestination("pillbox", "Pillbox Hospital", "PBOX", 298.0f, -584.0f, 43.2f, new[] { "pillbox", "rumah sakit", "hospital", "klinik" }),
            new NpcQuestDestination("vespucci", "Vespucci Beach", "BEACH", -1185.0f, -1550.0f, 4.4f, new[] { "vespucci", "pantai", "beach" }),
            new NpcQuestDestination("mirror_park", "Mirror Park", "MIRR", 1095.0f, -645.0f, 57.6f, new[] { "mirror", "taman" }),
            new NpcQuestDestination("downtown", "Legion Square", "DOWNT", 195.0f, -935.0f, 30.7f, new[] { "downtown", "legion", "pusat kota", "kota" }),
            new NpcQuestDestination("lsia", "LSIA Terminal", "AIRP", -1035.0f, -2733.0f, 20.1f, new[] { "lsia", "bandara", "airport" }),
            new NpcQuestDestination("sandy", "Sandy Shores", "SANDY", 1840.0f, 3675.0f, 34.2f, new[] { "sandy", "gurun", "blaine" })
        };

        public static NpcQuestDestination ResolveQuestDestination(string rawTarget, string currentZoneCode, int fallbackSeed = 0)
        {
            string lower = (rawTarget ?? string.Empty).Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(lower))
            {
                for (int i = 0; i < QuestDestinations.Length; i++)
                {
                    NpcQuestDestination dest = QuestDestinations[i];
                    if (lower.IndexOf(dest.Id, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        lower.IndexOf(dest.Label, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return dest;
                    }

                    for (int k = 0; k < dest.Keywords.Length; k++)
                    {
                        if (lower.IndexOf(dest.Keywords[k], StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return dest;
                        }
                    }
                }
            }

            string curZone = (currentZoneCode ?? string.Empty).Trim().ToUpperInvariant();
            int startIdx = Math.Abs(fallbackSeed) % QuestDestinations.Length;
            for (int offset = 0; offset < QuestDestinations.Length; offset++)
            {
                NpcQuestDestination candidate = QuestDestinations[(startIdx + offset) % QuestDestinations.Length];
                if (!string.Equals(candidate.ZoneCode, curZone, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }

            return QuestDestinations[0];
        }

        public static string FormatQuestItemLabel(string itemDefName)
        {
            switch ((itemDefName ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "water": return "Air Mineral";
                case "coffee": return "Kopi";
                case "burger": return "Burger";
                case "snack": return "Snack";
                case "energy_drink": return "Minuman Energi";
                case "bandage": return "Perban";
                case "medkit": return "Medkit";
                case "painkillers": return "Obat Pereda Nyeri";
                case "lockpick": return "Lockpick";
                case "radio": return "Radio";
                default: return string.IsNullOrWhiteSpace(itemDefName) ? "Air Mineral" : itemDefName.Trim();
            }
        }

        public static int GetRealisticItemQuestReward(string itemDefName)
        {
            switch ((itemDefName ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "water":
                case "snack":
                    return 45;
                case "coffee":
                    return 55;
                case "burger":
                case "energy_drink":
                    return 75;
                case "bandage":
                case "painkillers":
                    return 130;
                case "lockpick":
                case "radio":
                    return 175;
                case "medkit":
                    return 210;
                default:
                    return 60;
            }
        }

        public static int GetRealisticEscortQuestReward(string destId)
        {
            switch ((destId ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "sandy":
                    return 400;
                case "lsia":
                    return 260;
                default:
                    return 180;
            }
        }

        public static bool NpcAlreadyHasItem(NpcContextSnapshot ctx, string itemDefName)
        {
            if (ctx == null || string.IsNullOrWhiteSpace(ctx.NpcInventorySummary) || string.IsNullOrWhiteSpace(itemDefName))
            {
                return false;
            }

            string summary = ctx.NpcInventorySummary;
            string id = itemDefName.Trim();
            string label = FormatQuestItemLabel(id);
            if (summary.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0 ||
                summary.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            // Also match English catalog labels used in EvoV ItemDefCatalog
            switch (id.ToLowerInvariant())
            {
                case "water":
                    return summary.IndexOf("Bottled Water", StringComparison.OrdinalIgnoreCase) >= 0;
                case "energy_drink":
                    return summary.IndexOf("Energy Drink", StringComparison.OrdinalIgnoreCase) >= 0;
                case "painkillers":
                    return summary.IndexOf("Painkiller", StringComparison.OrdinalIgnoreCase) >= 0;
                case "bandage":
                    return summary.IndexOf("Bandage", StringComparison.OrdinalIgnoreCase) >= 0;
                case "medkit":
                    return summary.IndexOf("Medkit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           summary.IndexOf("First Aid", StringComparison.OrdinalIgnoreCase) >= 0;
                default:
                    return false;
            }
        }

        public static string PickNeededItemForNpc(NpcContextSnapshot ctx, int seed)
        {
            string[] pool;
            if (ctx != null && ctx.NpcHealthPercent > 0 && ctx.NpcHealthPercent < 75)
            {
                pool = new[] { "bandage", "painkillers", "medkit", "water" };
            }
            else if (ctx != null && ctx.Archetype == NpcArchetype.Worker)
            {
                pool = new[] { "coffee", "energy_drink", "burger", "water" };
            }
            else if (ctx != null && ctx.Archetype == NpcArchetype.GangMember)
            {
                pool = new[] { "bandage", "painkillers", "lockpick", "energy_drink" };
            }
            else if (ctx != null && ctx.Archetype == NpcArchetype.Security)
            {
                pool = new[] { "coffee", "energy_drink", "bandage", "water" };
            }
            else
            {
                pool = new[] { "water", "coffee", "burger", "snack" };
            }

            int start = Math.Abs(seed) % pool.Length;
            for (int i = 0; i < pool.Length; i++)
            {
                string candidate = pool[(start + i) % pool.Length];
                if (!NpcAlreadyHasItem(ctx, candidate))
                {
                    return candidate;
                }
            }

            return pool[start];
        }

        public static NpcQuestOffer GenerateOfflineQuestOffer(NpcContextSnapshot ctx, int roll0To99)
        {
            int roll = Math.Abs(roll0To99) % 100;
            string currentZone = ctx?.ZoneCode ?? string.Empty;
            bool hasVehicle = ctx != null && ctx.PlayerHasNearbyVehicle;

            // Injured NPC prioritizes bandage or escort to Pillbox Hospital (if player has a vehicle)
            if (ctx != null && ctx.NpcHealthPercent > 0 && ctx.NpcHealthPercent < 75)
            {
                if (hasVehicle && roll >= 55 && !string.Equals(currentZone, "PBOX", StringComparison.OrdinalIgnoreCase))
                {
                    NpcQuestDestination hospital = ResolveQuestDestination("pillbox", currentZone, roll);
                    return new NpcQuestOffer(
                        NpcQuestType.EscortToZone,
                        hospital.Id,
                        hospital.Label,
                        1,
                        GetRealisticEscortQuestReward(hospital.Id),
                        $"Antar ke {hospital.Label} untuk berobat",
                        hospital.X,
                        hospital.Y,
                        hospital.Z);
                }

                string medItem = NpcAlreadyHasItem(ctx, "bandage") ? "painkillers" : "bandage";
                string medLabel = FormatQuestItemLabel(medItem);
                return new NpcQuestOffer(
                    NpcQuestType.DeliverItem,
                    medItem,
                    medLabel,
                    1,
                    GetRealisticItemQuestReward(medItem),
                    $"Berikan 1x {medLabel} untuk mengobati luka");
            }

            // Escort is only offered when player actually has a nearby vehicle
            if (hasVehicle && roll >= 45 && roll < 82)
            {
                NpcQuestDestination dest = ResolveQuestDestination(string.Empty, currentZone, roll + Math.Abs(ctx?.PedHandle ?? 0));
                int reward = GetRealisticEscortQuestReward(dest.Id);
                return new NpcQuestOffer(
                    NpcQuestType.EscortToZone,
                    dest.Id,
                    dest.Label,
                    1,
                    reward,
                    $"Antar ke {dest.Label}",
                    dest.X,
                    dest.Y,
                    dest.Z);
            }

            // DonateCash has $0 cash reward (gives big Trust + Contact + pocket item instead of paradoxical cash profit)
            if (roll >= 82)
            {
                int cashTarget = 50 + ((roll % 3) * 50); // $50, $100, $150
                return new NpcQuestOffer(
                    NpcQuestType.DonateCash,
                    cashTarget.ToString(CultureInfo.InvariantCulture),
                    "$" + cashTarget.ToString(CultureInfo.InvariantCulture),
                    cashTarget,
                    0,
                    $"Bantu dana darurat ${cashTarget}");
            }

            // Default: realistic DeliverItem matching archetype and excluding items already in NPC's pocket
            string itemId = PickNeededItemForNpc(ctx, roll + Math.Abs(ctx?.PedHandle ?? 0));
            string label = FormatQuestItemLabel(itemId);
            return new NpcQuestOffer(
                NpcQuestType.DeliverItem,
                itemId,
                label,
                1,
                GetRealisticItemQuestReward(itemId),
                $"Berikan 1x {label}");
        }
    }
}
