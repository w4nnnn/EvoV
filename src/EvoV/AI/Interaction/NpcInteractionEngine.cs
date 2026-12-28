using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    /// <summary>
    /// Pure-C# offline social/command decision engine for living NPC interactions.
    /// Deterministic and unit-testable; produces both context-aware dialogue and
    /// physical command intents that execute safely alongside NpcBrainModule.
    /// </summary>
    public static class NpcInteractionEngine
    {
        public const int MaxActiveCompanions = 2;
        public const int MinTrustScore = -100;
        public const int MaxTrustScore = 100;

        private static readonly string[] MaleNames =
        {
            "Raka", "Budi", "Dito", "Bagas", "Rico", "Marco", "Devon", "Carlos",
            "Andre", "Joko", "Leo", "Hendra", "Rizky", "Vino", "Toby", "Dimas",
            "Fajar", "Aditya", "Kevin", "Reza", "Galih", "Bima", "Ilham", "Bayu",
            "Ardi", "Teguh", "Yoga", "Panji", "Satria", "Gilang", "Farhan", "Eko",
            "Ryan", "Nathan", "Daniel", "Mateo", "Lucas", "Ethan", "Julian", "Hector",
            "Dante", "Omar", "Malik", "Tyler", "Jason", "Brandon", "Dylan", "Liam",
            "Noah", "Axel", "Adrian", "Rafael"
        };

        private static readonly string[] FemaleNames =
        {
            "Sari", "Maya", "Nadia", "Clara", "Elena", "Tasha", "Lina", "Rina",
            "Sofia", "Ayu", "Dina", "Vivi", "Klara", "Bella", "Mila", "Gita",
            "Putri", "Sinta", "Dewi", "Wulan", "Citra", "Indah", "Ratna", "Kartika",
            "Laras", "Melati", "Hana", "Intan", "Nabila", "Tiara", "Nisa", "Siska",
            "Chloe", "Mia", "Zoe", "Olivia", "Emma", "Camila", "Lucia", "Valeria",
            "Vanessa", "Bianca", "Naomi", "Audrey", "Ashley", "Lauren", "Rachel", "Megan",
            "Hannah", "Carmen", "Rosa", "Selena"
        };

        private static readonly string[] LastNames =
        {
            "Pratama", "Wijaya", "Santoso", "Kusuma", "Saputra", "Hidayat",
            "Mahendra", "Nugroho", "Ramadhan", "Permana", "Setiawan", "Kurniawan",
            "Wibowo", "Gunawan", "Hartono", "Susanto", "Siregar", "Hakim",
            "Salim", "Utomo", "Suryadi", "Wahyudi", "Lestari", "Anggraini",
            "Morales", "Alvarez", "Ramirez", "Reyes", "Torres", "Castillo",
            "Rivera", "Vargas", "Carter", "Brooks", "Mercer", "Bennett",
            "Hayes", "Collins", "Parker", "Reed", "Foster", "Morgan",
            "Vance", "Rossi", "Moretti", "Kowalski", "Novak", "Chen",
            "Lin", "Park", "Tanaka", "Sato"
        };

        private static readonly string[] CivilianOccupations =
        {
            "Kurir Paket", "Pengusaha Kecil", "Mahasiswa", "Turis",
            "Fotografer", "Barista", "Sopir Taksi", "Warga Lokal"
        };

        private static readonly string[] WorkerOccupations =
        {
            "Mekanik Bengkel", "Pekerja Konstruksi", "Teknisi Listrik", "Petugas Kebersihan", "Tukang Taman"
        };

        private static readonly string[] GangOccupations =
        {
            "Anak Tongkrongan", "Penjaga Wilayah", "Kurir Jalanan", "Preman Lokal"
        };

        private static readonly string[] SecurityOccupations =
        {
            "Satpam Komplek", "Pengawal Pribadi", "Penjaga Klub"
        };

        private static readonly string[] PoliceOccupations =
        {
            "Petugas Patroli LSPD", "Polisi Lalu Lintas"
        };

        private static readonly string[] Quirks =
        {
            "sedang terburu-buru",
            "suka gosip kejadian sekitar",
            "agak mata duitan",
            "curigaan sama orang asing",
            "sedang santai cari angin",
            "butuh teman ngobrol",
            "lelah habis kerja seharian",
            "selalu waspada lingkungan"
        };

        public static int ClampTrust(int score)
        {
            if (score < MinTrustScore) return MinTrustScore;
            if (score > MaxTrustScore) return MaxTrustScore;
            return score;
        }

        public static NpcMood ResolveInitialMood(NpcPersonalityTrait personality)
        {
            switch (personality)
            {
                case NpcPersonalityTrait.Friendly:
                    return NpcMood.Friendly;
                case NpcPersonalityTrait.Hostile:
                    return NpcMood.Annoyed;
                default:
                    return NpcMood.Neutral;
            }
        }

        /// <summary>
        /// Deterministically generates an NPC's own starting pocket inventory based on handle, model, and archetype.
        /// Uses valid EvoV catalog item IDs so items given to the player integrate directly with InventoryService.
        /// </summary>
        public static Dictionary<string, int> GenerateInitialNpcInventory(int pedHandle, uint modelHash, NpcArchetype archetype)
        {
            var pocket = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            unchecked
            {
                uint h = (uint)pedHandle * 2654435761u ^ (modelHash * 2246822519u) ^ ((uint)archetype * 374761393u);
                int roll = (int)(h % 100u);

                switch (archetype)
                {
                    case NpcArchetype.Worker:
                        pocket["water"] = 1;
                        if (roll < 55) pocket["snack"] = 1;
                        if (roll >= 70) pocket["lockpick"] = 1;
                        break;

                    case NpcArchetype.GangMember:
                        pocket["bandage"] = 1;
                        if (roll < 60) pocket["energy_drink"] = 1;
                        if (roll >= 65) pocket["painkillers"] = 1;
                        break;

                    case NpcArchetype.Security:
                        pocket["water"] = 1;
                        pocket["bandage"] = 1;
                        break;

                    case NpcArchetype.Police:
                        pocket["coffee"] = 1;
                        pocket["bandage"] = 1;
                        break;

                    default:
                        if (roll < 45) pocket["water"] = 1;
                        else if (roll < 75) pocket["coffee"] = 1;
                        else pocket["burger"] = 1;
                        if (roll % 3 == 0) pocket["snack"] = 1;
                        break;
                }
            }

            return pocket;
        }

        public static string SerializePocketInventory(IDictionary<string, int> pocket)
        {
            if (pocket == null || pocket.Count == 0)
            {
                return string.Empty;
            }

            var sb = new System.Text.StringBuilder(64);
            bool first = true;
            foreach (KeyValuePair<string, int> kv in pocket)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value <= 0)
                {
                    continue;
                }

                if (!first) sb.Append(',');
                first = false;
                sb.Append(kv.Key.Trim()).Append(':').Append(kv.Value);
            }

            return sb.ToString();
        }

        public static Dictionary<string, int> DeserializePocketInventory(string serialized)
        {
            var pocket = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(serialized))
            {
                return pocket;
            }

            string[] parts = serialized.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string[] kv = parts[i].Split(':');
                if (kv.Length == 2 && !string.IsNullOrWhiteSpace(kv[0]) && int.TryParse(kv[1], out int qty) && qty > 0)
                {
                    pocket[kv[0].Trim()] = qty;
                }
            }

            return pocket;
        }

        public static string GeneratePhoneNumber(int pedHandle, uint modelHash)
        {
            unchecked
            {
                uint h = (uint)pedHandle * 2246822519u ^ (modelHash * 3266489917u);
                int suffix = (int)(1000u + (h % 9000u));
                return "555-" + suffix.ToString("0000", System.Globalization.CultureInfo.InvariantCulture);
            }
        }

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
                    cashTarget.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "$" + cashTarget.ToString(System.Globalization.CultureInfo.InvariantCulture),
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

        /// <summary>
        /// Deterministically derives a rich identity profile (name, occupation, speaking style, quirk)
        /// for a specific ped so each NPC feels like a distinct Los Santos resident.
        /// </summary>
        public static NpcIdentityProfile ResolveIdentity(
            int pedHandle,
            uint modelHash,
            NpcArchetype archetype,
            NpcPersonalityTrait personality,
            bool isFemale,
            string zoneCode)
        {
            unchecked
            {
                uint h1 = (uint)pedHandle * 2654435761u ^ (modelHash * 2246822519u);
                uint h2 = h1 ^ ((uint)archetype * 3266489917u) ^ 0x9E3779B9u;
                uint h3 = (h2 >> 13) ^ (h1 * 668265263u);

                string[] namePool = isFemale ? FemaleNames : MaleNames;
                uint hLast = (h1 >> 7) ^ (h2 * 1597334677u) ^ (h3 * 2246822519u);
                string firstName = namePool[h1 % (uint)namePool.Length];
                string lastName = LastNames[hLast % (uint)LastNames.Length];
                string name = firstName + " " + lastName;

                if (NpcPedProfileCatalog.TryGet(modelHash, out NpcPedModelProfile modelProfile))
                {
                    if (!string.IsNullOrEmpty(modelProfile.FixedName))
                    {
                        name = modelProfile.FixedName;
                    }

                    string modelOccupation = !string.IsNullOrEmpty(modelProfile.Occupation)
                        ? modelProfile.Occupation
                        : ResolveFallbackOccupation(archetype, h2);
                    string modelQuirk = NpcPedProfileCatalog.ResolveQuirk(modelProfile.SocialGroup, h3);
                    string modelStyle = NpcPedProfileCatalog.ResolveSpeakingStyle(modelProfile, personality);
                    return new NpcIdentityProfile(name, modelOccupation, modelStyle, modelQuirk);
                }

                string occupation = ResolveFallbackOccupation(archetype, h2);
                string quirk = Quirks[h3 % (uint)Quirks.Length];
                string style = ResolveSpeakingStyle(zoneCode, archetype, personality);

                return new NpcIdentityProfile(name, occupation, style, quirk);
            }
        }

        private static string ResolveFallbackOccupation(NpcArchetype archetype, uint seed)
        {
            string[] occPool;
            switch (archetype)
            {
                case NpcArchetype.Worker:
                    occPool = WorkerOccupations;
                    break;
                case NpcArchetype.GangMember:
                    occPool = GangOccupations;
                    break;
                case NpcArchetype.Security:
                    occPool = SecurityOccupations;
                    break;
                case NpcArchetype.Police:
                    occPool = PoliceOccupations;
                    break;
                default:
                    occPool = CivilianOccupations;
                    break;
            }

            return occPool[seed % (uint)occPool.Length];
        }

        private static string ResolveSpeakingStyle(string zoneCode, NpcArchetype archetype, NpcPersonalityTrait personality)
        {
            if (archetype == NpcArchetype.Police)
            {
                return "tegas dan formal ala polisi";
            }

            if (archetype == NpcArchetype.GangMember)
            {
                return "slang jalanan blak-blakan dan waspada";
            }

            string code = (zoneCode ?? string.Empty).Trim().ToUpperInvariant();
            switch (code)
            {
                case "VINE":
                case "WVINE":
                case "ROCKF":
                    return "gaya elit, cepat, dan agak sok sibuk";
                case "DAVIS":
                case "STRAW":
                case "RANCHO":
                    return "santai ala jalanan tapi tajam";
                case "SANDY":
                case "PALETO":
                case "HARMO":
                    return "ceplas-ceplos khas pinggiran kota";
                case "DELPE":
                case "BEACH":
                case "VESPU":
                case "VESP":
                    return "santai dan ceria ala anak pantai";
                default:
                    return personality == NpcPersonalityTrait.Hostile
                        ? "ketus dan to the point"
                        : "santai sehari-hari";
            }
        }

        /// <summary>
        /// Deterministically derives an NPC's personality trait from handle, model, and archetype.
        /// </summary>
        public static NpcPersonalityTrait ResolvePersonality(int pedHandle, uint modelHash, NpcArchetype archetype)
        {
            unchecked
            {
                uint hash = (uint)pedHandle * 2654435761u ^ (modelHash * 2246822519u) ^ ((uint)archetype * 3266489917u);
                int bucket = (int)(hash % 100u);

                if (NpcPedProfileCatalog.TryGet(modelHash, out NpcPedModelProfile modelProfile))
                {
                    return NpcPedProfileCatalog.ResolveWeightedPersonality(modelProfile.SocialGroup, bucket);
                }

                switch (archetype)
                {
                    case NpcArchetype.GangMember:
                        if (bucket < 50) return NpcPersonalityTrait.Hostile;
                        if (bucket < 80) return NpcPersonalityTrait.Chill;
                        if (bucket < 92) return NpcPersonalityTrait.Friendly;
                        return NpcPersonalityTrait.Nervous;

                    case NpcArchetype.Police:
                    case NpcArchetype.Security:
                        if (bucket < 45) return NpcPersonalityTrait.Chill;
                        if (bucket < 80) return NpcPersonalityTrait.Hostile;
                        if (bucket < 95) return NpcPersonalityTrait.Friendly;
                        return NpcPersonalityTrait.Nervous;

                    case NpcArchetype.Worker:
                        if (bucket < 35) return NpcPersonalityTrait.Friendly;
                        if (bucket < 75) return NpcPersonalityTrait.Chill;
                        if (bucket < 90) return NpcPersonalityTrait.Nervous;
                        return NpcPersonalityTrait.Hostile;

                    default:
                        if (bucket < 30) return NpcPersonalityTrait.Friendly;
                        if (bucket < 62) return NpcPersonalityTrait.Chill;
                        if (bucket < 86) return NpcPersonalityTrait.Nervous;
                        return NpcPersonalityTrait.Hostile;
                }
            }
        }

        public const int HealServiceCost = 75;
        public const int HireGuardCost = 150;
        public const int BribeCost = 200;

        public static bool CanOfferMedicalHeal(NpcContextSnapshot ctx)
        {
            return ctx != null &&
                ctx.SocialGroup == NpcPedSocialGroup.EmergencyMedical &&
                ctx.PlayerIsInjured &&
                !ctx.IsSurrendered &&
                ctx.Mood != NpcMood.Hostile;
        }

        public static bool CanHireAsGuard(NpcContextSnapshot ctx)
        {
            return ctx != null &&
                !ctx.IsCompanion &&
                !ctx.IsSurrendered &&
                ctx.Archetype != NpcArchetype.Police &&
                (ctx.SocialGroup == NpcPedSocialGroup.MilitarySecurity ||
                 ctx.SocialGroup == NpcPedSocialGroup.GangCriminal ||
                 ctx.Archetype == NpcArchetype.Security ||
                 ctx.Archetype == NpcArchetype.GangMember);
        }

        public static bool CanAskRumor(NpcContextSnapshot ctx)
        {
            return ctx != null &&
                !ctx.IsSurrendered &&
                (ctx.SocialGroup == NpcPedSocialGroup.HomelessAddict ||
                 ctx.SocialGroup == NpcPedSocialGroup.Nightlife ||
                 ctx.SocialGroup == NpcPedSocialGroup.StreetUrban);
        }

        public static bool CanBribe(NpcContextSnapshot ctx)
        {
            return ctx != null &&
                !ctx.IsSurrendered &&
                (ctx.PlayerWantedLevel > 0 || ctx.Mood == NpcMood.Hostile || ctx.Mood == NpcMood.Annoyed) &&
                (ctx.Archetype == NpcArchetype.Police ||
                 ctx.Archetype == NpcArchetype.Security ||
                 ctx.SocialGroup == NpcPedSocialGroup.LawEnforcement ||
                 ctx.SocialGroup == NpcPedSocialGroup.MilitarySecurity ||
                 ctx.Mood == NpcMood.Hostile ||
                 ctx.Mood == NpcMood.Annoyed);
        }

        public static bool CanHug(NpcContextSnapshot ctx)
        {
            return ctx != null &&
                !ctx.IsSurrendered &&
                ctx.Mood != NpcMood.Hostile &&
                ctx.Mood != NpcMood.Scared &&
                (ctx.RelationshipStage == NpcRelationshipStage.Crush ||
                 ctx.RelationshipStage == NpcRelationshipStage.Partner ||
                 ctx.TrustScore >= 40);
        }

        public static bool IsLeisureZone(string zoneCode)
        {
            string code = (zoneCode ?? string.Empty).Trim().ToUpperInvariant();
            switch (code)
            {
                case "BEACH":
                case "VESPU":
                case "VESP":
                case "DELPE":
                case "MIRR":
                case "VINE":
                case "WVINE":
                case "CHU":
                case "GOLF":
                    return true;
                default:
                    return false;
            }
        }

        public static bool CanHangout(NpcContextSnapshot ctx)
        {
            return ctx != null &&
                !ctx.IsSurrendered &&
                ctx.Mood != NpcMood.Hostile &&
                (ctx.IsCompanion ||
                 ctx.RelationshipStage == NpcRelationshipStage.Crush ||
                 ctx.RelationshipStage == NpcRelationshipStage.Partner) &&
                (ctx.IsInsidePlayerSafehouse || IsLeisureZone(ctx.ZoneCode));
        }

        /// <summary>
        /// Returns the exact set of quick-menu actions valid for the target NPC's current state.
        /// Includes unified Loot/Geledah, Ikat/Lepas Ikatan, and Angkat Tubuh actions for
        /// dead, restrained, surrendered, and wounded NPCs.
        /// </summary>
        public static IReadOnlyList<NpcCommandOption> GetAvailableCommands(NpcContextSnapshot ctx)
        {
            if (ctx == null || ctx.IsBeingCarried)
            {
                return Array.Empty<NpcCommandOption>();
            }

            if (ctx.IsDead)
            {
                return new[]
                {
                    new NpcCommandOption(NpcCommandIntent.Frisk, "Geledah / Loot", isHostile: true),
                    new NpcCommandOption(NpcCommandIntent.CarryBody, "Angkat Tubuh")
                };
            }

            if (ctx.IsRestrained)
            {
                return new[]
                {
                    new NpcCommandOption(NpcCommandIntent.Frisk, "Geledah / Loot", isHostile: true),
                    new NpcCommandOption(NpcCommandIntent.RestrainToggle, "Lepas Ikatan"),
                    new NpcCommandOption(NpcCommandIntent.CarryBody, "Angkat Tubuh")
                };
            }

            var list = new List<NpcCommandOption>(14);

            if (ctx.IsCompanion)
            {
                if (ctx.AllowFreeChat)
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.FreeChat, "Chat Bebas"));
                }

                list.Add(new NpcCommandOption(NpcCommandIntent.GiveOffer, "Beri Item / Uang"));
                list.Add(new NpcCommandOption(NpcCommandIntent.Trade, "Tawar / Dagang"));
                list.Add((ctx.IsWaiting || ctx.IsStayingAtSafehouse)
                    ? new NpcCommandOption(NpcCommandIntent.Follow, "Ikuti Saya")
                    : new NpcCommandOption(NpcCommandIntent.WaitHere, "Tunggu di Sini"));

                if (ctx.IsCompanionInVehicle)
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.LeaveVehicle, "Turun Mobil"));
                }
                else if (ctx.PlayerHasNearbyVehicle)
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.EnterVehicle, "Masuk Mobil"));
                }

                list.Add(new NpcCommandOption(
                    NpcCommandIntent.ToggleCombatStance,
                    ctx.IsCompanionAggressive ? "Sikap: Pasif" : "Sikap: Agresif"));

                if (ctx.IsInsidePlayerSafehouse && !ctx.IsStayingAtSafehouse)
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.StayAtSafehouse, "Tinggal di Apartemen"));
                }

                if (CanOfferMedicalHeal(ctx))
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.RequestHeal, $"Minta Pengobatan (${HealServiceCost})"));
                }

                if (ctx.Mood != NpcMood.Hostile && ctx.Mood != NpcMood.Scared)
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.Compliment, "Puji / Bercanda"));
                }

                if (CanHug(ctx))
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.Hug, "Peluk Akrab"));
                }

                if (CanHangout(ctx))
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.Hangout, "Ajak Santai"));
                }

                if (!ctx.IsSavedContact)
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.SaveContact, "Simpan Kontak HP"));
                }

                if (ctx.HasActiveQuestWithThisNpc)
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.CancelQuest, "Batalkan Misi", isHostile: true));
                }
                else if (!ctx.HasAnyActiveQuest && ctx.Archetype != NpcArchetype.Police)
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.AskForJob, "Tanya Misi"));
                }

                AppendRelationshipCommands(list, ctx);

                list.Add(new NpcCommandOption(NpcCommandIntent.Dismiss, "Bubarkan"));
                return list;
            }

            if (ctx.IsSurrendered)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.Frisk, "Geledah / Loot", isHostile: true));
                if (ctx.Archetype != NpcArchetype.Police)
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.RestrainToggle, "Ikat Target", isHostile: true));
                    list.Add(new NpcCommandOption(NpcCommandIntent.CarryBody, "Angkat Tubuh", isHostile: true));
                }
            }
            else if (ctx.IsWounded)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.CarryBody, "Angkat Tubuh"));
            }

            if (ctx.IsSurrendered || ctx.IsCoercedFollowing)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.ForceKneel, "Paksa Berlutut", isHostile: true));
            }

            if (ctx.AllowFreeChat)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.FreeChat, "Chat Bebas"));
            }

            list.Add(new NpcCommandOption(NpcCommandIntent.GiveOffer, "Beri Item / Uang"));

            if (!ctx.IsSurrendered)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.Trade, "Tawar / Dagang"));
            }

            if (CanOfferMedicalHeal(ctx))
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.RequestHeal, $"Minta Pengobatan (${HealServiceCost})"));
            }

            if (CanHireAsGuard(ctx))
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.HireGuard, $"Sewa Pengawal (${HireGuardCost})"));
            }

            if (CanAskRumor(ctx))
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.AskRumor, "Tanya Info / Rumor"));
            }

            if (CanBribe(ctx))
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.Bribe, $"Suap / Tutup Mulut (${BribeCost})"));
            }

            if (ctx.HasActiveQuestWithThisNpc)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.CancelQuest, "Batalkan Misi", isHostile: true));
            }
            else if (!ctx.HasAnyActiveQuest && ctx.Archetype != NpcArchetype.Police)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.AskForJob, "Tanya Misi"));
            }

            list.Add(new NpcCommandOption(NpcCommandIntent.Greet, "Sapa"));

            if (!ctx.IsSurrendered && ctx.Mood != NpcMood.Hostile && ctx.Mood != NpcMood.Scared)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.Compliment, "Puji / Bercanda"));
            }

            if (CanHug(ctx))
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.Hug, "Peluk Akrab"));
            }

            if (CanHangout(ctx))
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.Hangout, "Ajak Santai"));
            }

            if (!ctx.IsSavedContact && ctx.TrustScore >= 15)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.SaveContact, "Simpan Kontak HP"));
            }
            else if (ctx.Archetype != NpcArchetype.Police)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.Follow, "Ajak Ikut"));
            }

            if (!ctx.HasBeenExtorted && !ctx.CashAlreadyTaken && !ctx.IsRobberyLatchActive)
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.Intimidate, "Ancam / Todong", isHostile: true));
            }

            list.Add(new NpcCommandOption(NpcCommandIntent.ProvokeFight, "Ajak Gelut", isHostile: true));
            AppendRelationshipCommands(list, ctx);
            list.Add(new NpcCommandOption(NpcCommandIntent.Dismiss, "Suruh Pergi"));

            return list;
        }

        private static void AppendRelationshipCommands(List<NpcCommandOption> list, NpcContextSnapshot ctx)
        {
            if (ctx == null)
            {
                return;
            }

            if (ctx.RelationshipStage == NpcRelationshipStage.Partner)
            {
                if (ctx.IsInsidePlayerSafehouse)
                {
                    list.Add(new NpcCommandOption(NpcCommandIntent.SpendIntimateTime, "Waktu Intim"));
                }

                list.Add(new NpcCommandOption(NpcCommandIntent.Flirt, "Rayu / Mesra"));
                list.Add(new NpcCommandOption(NpcCommandIntent.BreakUp, "Putus Hubungan", isHostile: true));
                return;
            }

            if (NpcRelationshipEvaluator.CanAskToDate(ctx))
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.AskToDate, "Ajak Pacaran"));
            }

            if (NpcRelationshipEvaluator.CanFlirt(ctx))
            {
                list.Add(new NpcCommandOption(NpcCommandIntent.Flirt, "Rayu / PDKT"));
            }
        }

        /// <summary>
        /// Evaluates a player interaction command against the NPC's context and personality.
        /// </summary>
        public static NpcInteractionOutcome EvaluateCommand(NpcContextSnapshot ctx, NpcCommandIntent intent, int roll0To99)
        {
            if (ctx == null || ctx.IsDead || ctx.IsRestrained || ctx.IsBeingCarried)
            {
                return new NpcInteractionOutcome(string.Empty, string.Empty, NpcCommandIntent.None);
            }

            int roll = Math.Abs(roll0To99) % 100;
            string zone = string.IsNullOrWhiteSpace(ctx.ZoneDisplayName)
                ? NpcInteractionLabels.FormatZoneName(ctx.ZoneCode)
                : ctx.ZoneDisplayName;

            switch (intent)
            {
                case NpcCommandIntent.Greet:
                    return EvaluateGreet(ctx, zone, roll);

                case NpcCommandIntent.Follow:
                    return EvaluateFollow(ctx, roll);

                case NpcCommandIntent.WaitHere:
                    return new NpcInteractionOutcome(
                        "Oke, saya tunggu di sini sampai kamu panggil lagi.",
                        "GENERIC_YES",
                        NpcCommandIntent.WaitHere);

                case NpcCommandIntent.EnterVehicle:
                    return new NpcInteractionOutcome(
                        "Siap, saya langsung masuk ke mobil.",
                        "GENERIC_YES",
                        NpcCommandIntent.EnterVehicle);

                case NpcCommandIntent.Intimidate:
                    return EvaluateIntimidate(ctx, roll);

                case NpcCommandIntent.ProvokeFight:
                    return new NpcInteractionOutcome(
                        "Oh, lu nantangin gua?! Sini maju, gua ladenin!",
                        "GENERIC_INSULT_HIGH",
                        NpcCommandIntent.Attack,
                        trustDelta: -25,
                        updatedMood: NpcMood.Hostile);

                case NpcCommandIntent.Flirt:
                    return NpcRelationshipEvaluator.EvaluateFlirt(ctx, roll);

                case NpcCommandIntent.AskToDate:
                    return NpcRelationshipEvaluator.EvaluateAskToDate(ctx, roll);

                case NpcCommandIntent.BreakUp:
                    return NpcRelationshipEvaluator.EvaluateBreakUp(ctx);

                case NpcCommandIntent.RequestHeal:
                    return EvaluateRequestHeal(ctx);

                case NpcCommandIntent.HireGuard:
                    return EvaluateHireGuard(ctx);

                case NpcCommandIntent.AskRumor:
                    return EvaluateAskRumor(ctx, zone, roll);

                case NpcCommandIntent.Bribe:
                    return EvaluateBribe(ctx);

                case NpcCommandIntent.Compliment:
                    return EvaluateCompliment(ctx, roll);

                case NpcCommandIntent.Hug:
                    return EvaluateHug(ctx);

                case NpcCommandIntent.Hangout:
                    return EvaluateHangout(ctx, zone);

                case NpcCommandIntent.StayAtSafehouse:
                    return EvaluateStayAtSafehouse(ctx);

                case NpcCommandIntent.ToggleCombatStance:
                    return EvaluateToggleCombatStance(ctx);

                case NpcCommandIntent.LeaveVehicle:
                    return EvaluateLeaveVehicle(ctx);

                case NpcCommandIntent.ForceKneel:
                    return EvaluateForceKneel(ctx);

                case NpcCommandIntent.Dismiss:
                    if (ctx.IsCompanion)
                    {
                        return new NpcInteractionOutcome(
                            "Oke, hati-hati di jalan. Sampai ketemu lagi!",
                            "GENERIC_BYE",
                            NpcCommandIntent.Dismiss);
                    }

                    return EvaluateDismissStranger(ctx);

                default:
                    return new NpcInteractionOutcome(string.Empty, string.Empty, NpcCommandIntent.None);
            }
        }

        private static NpcInteractionOutcome EvaluateGreet(NpcContextSnapshot ctx, string zone, int roll)
        {
            // Weapon drawn overrides casual small talk
            if (ctx.PlayerHasWeapon)
            {
                if (ctx.Archetype == NpcArchetype.Police)
                {
                    return new NpcInteractionOutcome(
                        "Turunkan senjatamu sekarang juga, warga!",
                        "GENERIC_CURSE_MED",
                        NpcCommandIntent.None,
                        trustDelta: -2);
                }

                if (ctx.Personality == NpcPersonalityTrait.Nervous)
                {
                    return new NpcInteractionOutcome(
                        "Waduh, tolong simpan senjatanya dulu! Saya nggak cari masalah!",
                        "GENERIC_FRIGHTENED_MED",
                        NpcCommandIntent.HandsUp,
                        trustDelta: -1);
                }

                if (ctx.Personality == NpcPersonalityTrait.Hostile)
                {
                    return new NpcInteractionOutcome(
                        "Ngapain pamer senjata di depan saya? Mau cari ribut?",
                        "GENERIC_INSULT_MED",
                        NpcCommandIntent.None,
                        trustDelta: -1);
                }

                return new NpcInteractionOutcome(
                    "Santai bro, simpan dulu senjatanya biar enak ngobrolnya.",
                    "GENERIC_SHOCKED_MED",
                    NpcCommandIntent.None);
            }

            if (ctx.ArrivedByPhoneMeetup)
            {
                return new NpcInteractionOutcome(
                    $"Akhirnya ketemu juga di {zone}! Santai aja, tadi mau ngobrolin apa nih?",
                    "GENERIC_HI",
                    NpcCommandIntent.Greet,
                    trustDelta: 2,
                    updatedMood: NpcMood.Friendly);
            }

            if (ctx.IsCompanion)
            {
                if (ctx.PlayerVehicleDamaged && !string.IsNullOrEmpty(ctx.PlayerVehicleName))
                {
                    return new NpcInteractionOutcome(
                        $"Mobil {ctx.PlayerVehicleName} kamu lumayan penyok tuh, habis kejar-kejaran ya?",
                        "GENERIC_HI",
                        NpcCommandIntent.Greet,
                        trustDelta: 1);
                }

                return new NpcInteractionOutcome(
                    $"Aman, saya ikut di belakangmu. Daerah {zone} lagi lumayan tenang.",
                    "GENERIC_HI",
                    NpcCommandIntent.Greet,
                    trustDelta: 1);
            }

            // Weather & time-of-day aware small talk
            bool isRain = IsRainyWeather(ctx.WeatherName);
            bool isNight = ctx.HourOfDay >= 21 || ctx.HourOfDay < 5;

            if (ctx.Personality == NpcPersonalityTrait.Hostile)
            {
                return new NpcInteractionOutcome(
                    roll < 50
                        ? $"Lagi sibuk, jangan ganggu saya di {zone}."
                        : "Ada urusan apa? Kalau nggak penting mending jalan terus.",
                    "GENERIC_WHATEVER",
                    NpcCommandIntent.Greet);
            }

            if (ctx.Personality == NpcPersonalityTrait.Nervous)
            {
                string line = isNight
                    ? $"Malam-malam di {zone} bikin deg-degan, saya buru-buru mau pulang."
                    : "Eh, halo... maaf, saya lagi agak terburu-buru nih.";
                return new NpcInteractionOutcome(line, "GENERIC_HI", NpcCommandIntent.Greet, trustDelta: 1);
            }

            if (isRain)
            {
                return new NpcInteractionOutcome(
                    $"Hujan deras begini di {zone}, enak banget kalau berteduh sambil ngopi.",
                    "GENERIC_HI",
                    NpcCommandIntent.Greet,
                    trustDelta: 1);
            }

            if (ctx.PlayerHasNearbyVehicle && !string.IsNullOrEmpty(ctx.PlayerVehicleName) && roll < 35)
            {
                string carLine = ctx.PlayerVehicleDamaged
                    ? $"Waduh, {ctx.PlayerVehicleName} kamu habis nabrak apa tuh?"
                    : $"Keren juga {ctx.PlayerVehicleName} kamu, cocok buat keliling {zone}.";
                return new NpcInteractionOutcome(carLine, "GENERIC_HI", NpcCommandIntent.Greet, trustDelta: 1);
            }

            if (isNight)
            {
                return new NpcInteractionOutcome(
                    $"Malam bro, suasana {zone} malam ini lumayan asyik ya.",
                    "GENERIC_HI",
                    NpcCommandIntent.Greet,
                    trustDelta: 1);
            }

            return new NpcInteractionOutcome(
                ctx.Personality == NpcPersonalityTrait.Friendly
                    ? $"Halo! Hari yang cerah di {zone}, butuh bantuan sesuatu?"
                    : $"Yo, santai aja di {zone}. Ada kabar apa?",
                "GENERIC_HI",
                NpcCommandIntent.Greet,
                trustDelta: 1);
        }

        private static NpcInteractionOutcome EvaluateFollow(NpcContextSnapshot ctx, int roll)
        {
            if (ctx.IsCompanion)
            {
                return new NpcInteractionOutcome(
                    "Siap, saya lanjut ikutin kamu.",
                    "GENERIC_YES",
                    NpcCommandIntent.Follow);
            }

            if (ctx.ActiveCompanionCount >= MaxActiveCompanions)
            {
                return new NpcInteractionOutcome(
                    "Rombonganmu sudah penuh, saya nyusul lain kali saja.",
                    "GENERIC_NO",
                    NpcCommandIntent.None);
            }

            if (ctx.Archetype == NpcArchetype.Police)
            {
                return new NpcInteractionOutcome(
                    "Saya sedang bertugas, tidak bisa ikut sembarangan.",
                    "GENERIC_NO",
                    NpcCommandIntent.None);
            }

            if (ctx.PlayerHasWeapon && ctx.Personality == NpcPersonalityTrait.Nervous)
            {
                return new NpcInteractionOutcome(
                    "Nggak mau! Kamu bawa senjata, saya pergi saja!",
                    "GENERIC_FRIGHTENED_MED",
                    NpcCommandIntent.Flee);
            }

            if (ctx.Personality == NpcPersonalityTrait.Hostile && ctx.TrustScore <= 0 && roll < 65)
            {
                return new NpcInteractionOutcome(
                    "Emang kamu siapa nyuruh-nyuruh saya ikut? Ogah.",
                    "GENERIC_NO",
                    NpcCommandIntent.None);
            }

            if (ctx.Personality == NpcPersonalityTrait.Nervous && ctx.TrustScore <= 0 && roll < 45)
            {
                return new NpcInteractionOutcome(
                    "Maaf ya, saya nggak kenal kamu. Lain kali saja.",
                    "GENERIC_NO",
                    NpcCommandIntent.None);
            }

            return new NpcInteractionOutcome(
                ctx.Personality == NpcPersonalityTrait.Friendly
                    ? "Boleh banget! Ayo jalan, saya ikut di belakangmu."
                    : "Boleh deh, lagi nggak ada kerjaan juga. Ayo.",
                "GENERIC_YES",
                NpcCommandIntent.Follow,
                trustDelta: 2);
        }

        private static NpcInteractionOutcome EvaluateIntimidate(NpcContextSnapshot ctx, int roll)
        {
            // 1. Prevent repeat extortion / double-dipping on already robbed or looted NPCs
            if (ctx.HasBeenExtorted || ctx.CashAlreadyTaken || ctx.IsRobberyLatchActive)
            {
                return new NpcInteractionOutcome(
                    "Saya sudah nggak punya uang lagi! Tolong lepaskan saya!",
                    "GENERIC_FRIGHTENED_HIGH",
                    NpcCommandIntent.Flee,
                    cashHandedOver: 0,
                    trustDelta: -4,
                    updatedMood: NpcMood.Scared);
            }

            bool playerHasFirearm = ctx.PlayerHasFirearm ||
                (ctx.PlayerHasWeapon && string.IsNullOrEmpty(ctx.PlayerWeaponName));
            bool playerHasMelee = ctx.PlayerHasWeapon && !playerHasFirearm;
            int heat = Math.Max(0, Math.Min(NpcZoneHeatTracker.MaxZoneHeat, ctx.ZoneHeatLevel));
            int crowdPenalty = ctx.NearbyBystanderCount >= 3 ? 22 : (ctx.NearbyBystanderCount >= 2 ? 12 : 0);
            int heatPenalty = heat * 8;

            // 2. Police & Security almost always fight back
            if (ctx.Archetype == NpcArchetype.Police || (ctx.Archetype == NpcArchetype.Security && !playerHasFirearm))
            {
                return new NpcInteractionOutcome(
                    "Salah orang kalau mau mengancam petugas!",
                    "GENERIC_CURSE_HIGH",
                    NpcCommandIntent.Attack,
                    trustDelta: -5,
                    updatedMood: NpcMood.Hostile);
            }

            // 3. Hostile / Gang members or concealed-carry armed NPCs fight back much more often
            if (ctx.Personality == NpcPersonalityTrait.Hostile || ctx.Archetype == NpcArchetype.GangMember)
            {
                int surrenderChance = playerHasFirearm ? (42 - heatPenalty - crowdPenalty) : 0;
                if (ctx.NpcHasWeapon)
                {
                    surrenderChance -= 20;
                }

                if (!playerHasFirearm || roll >= Math.Max(8, surrenderChance))
                {
                    return new NpcInteractionOutcome(
                        "Berani-beraninya ngancam di sini?! Hadapi saya!",
                        "GENERIC_INSULT_HIGH",
                        NpcCommandIntent.Attack,
                        trustDelta: -5,
                        updatedMood: NpcMood.Hostile);
                }

                int gangCash = ScaleExtortionCash(60 + (roll % 90), heat);
                return new NpcInteractionOutcome(
                    "Oke, oke! Jangan tembak! Ini ambil uang saya!",
                    "GENERIC_FRIGHTENED_HIGH",
                    NpcCommandIntent.HandsUp,
                    cashHandedOver: gangCash,
                    trustDelta: -4,
                    updatedMood: NpcMood.Scared);
            }

            // 4. Armed firearm intimidation against civilians/workers
            if (playerHasFirearm)
            {
                // Armed civilian (concealed carry) has a real chance to fight back
                if (ctx.NpcHasWeapon && roll >= Math.Max(15, 45 - heatPenalty))
                {
                    return new NpcInteractionOutcome(
                        "Jangan kira saya nggak bawa senjata! Mundur!",
                        "GENERIC_CURSE_HIGH",
                        NpcCommandIntent.Attack,
                        trustDelta: -6,
                        updatedMood: NpcMood.Hostile);
                }

                int baseSurrender = ctx.Personality == NpcPersonalityTrait.Nervous ? 88 : 74;
                int surrenderThreshold = Math.Max(20, baseSurrender - heatPenalty - crowdPenalty);
                if (roll < surrenderThreshold)
                {
                    // Realistic cashless rate: ~30% of civilians carry no cash (higher in hot zones)
                    int cashlessCut = heat >= 3 ? 5 : 3;
                    bool isCashless = (roll % 10) >= (10 - cashlessCut);
                    if (isCashless)
                    {
                        return new NpcInteractionOutcome(
                            "Ampun! Saya nggak bawa uang tunai, cuma kartu! Jangan tembak!",
                            "GENERIC_FRIGHTENED_HIGH",
                            NpcCommandIntent.HandsUp,
                            cashHandedOver: 0,
                            trustDelta: -4,
                            updatedMood: NpcMood.Scared);
                    }

                    int cash = ScaleExtortionCash(35 + (roll % 120), heat);
                    return new NpcInteractionOutcome(
                        "Tolong jangan sakiti saya! Ini semua uang yang saya bawa!",
                        "GENERIC_FRIGHTENED_HIGH",
                        NpcCommandIntent.HandsUp,
                        cashHandedOver: cash,
                        trustDelta: -4,
                        updatedMood: NpcMood.Scared);
                }

                // In a crowd or hot zone, failed intimidation triggers panic/call-police flee
                return new NpcInteractionOutcome(
                    ctx.NearbyBystanderCount >= 2
                        ? "TOLONG! PERAMPOKAN! Hubungi polisi!"
                        : "Gila! Tolong! Ada orang bersenjata!",
                    "GENERIC_FRIGHTENED_HIGH",
                    NpcCommandIntent.Flee,
                    trustDelta: -6,
                    updatedMood: NpcMood.Scared);
            }

            // 5. Melee weapon intimidation: much riskier than firearm, lower payout & higher flee/attack
            if (playerHasMelee)
            {
                if (ctx.NpcHasWeapon)
                {
                    return new NpcInteractionOutcome(
                        "Cuma bawa senjata tajam berani nodong saya?!",
                        "GENERIC_CURSE_HIGH",
                        NpcCommandIntent.Attack,
                        trustDelta: -6,
                        updatedMood: NpcMood.Hostile);
                }

                int meleeSurrender = Math.Max(10, (ctx.Personality == NpcPersonalityTrait.Nervous ? 55 : 38) - heatPenalty - crowdPenalty);
                if (roll < meleeSurrender)
                {
                    bool isCashless = (roll % 10) >= 6;
                    int meleeCash = isCashless ? 0 : ScaleExtortionCash(20 + (roll % 55), heat);
                    return new NpcInteractionOutcome(
                        meleeCash > 0
                            ? "Iya, iya! Ambil aja uang ini, jangan lukai saya!"
                            : "Saya benar-benar nggak bawa cash! Tolong jangan lukai saya!",
                        "GENERIC_FRIGHTENED_HIGH",
                        NpcCommandIntent.HandsUp,
                        cashHandedOver: meleeCash,
                        trustDelta: -4,
                        updatedMood: NpcMood.Scared);
                }

                if (roll < meleeSurrender + 32)
                {
                    return new NpcInteractionOutcome(
                        "Gila! Menjauh dari saya! Tolong!",
                        "GENERIC_FRIGHTENED_HIGH",
                        NpcCommandIntent.Flee,
                        trustDelta: -5,
                        updatedMood: NpcMood.Scared);
                }

                return new NpcInteractionOutcome(
                    "Mau main kasar?! Sini maju kalau berani!",
                    "GENERIC_INSULT_HIGH",
                    NpcCommandIntent.Attack,
                    trustDelta: -5,
                    updatedMood: NpcMood.Hostile);
            }

            // 6. Unarmed verbal/physical intimidation: never yields instant cash; high risk of pushback
            if (ctx.Personality == NpcPersonalityTrait.Nervous && roll < 55)
            {
                return new NpcInteractionOutcome(
                    "Aduh jangan dekat-dekat! Saya pergi sekarang!",
                    "GENERIC_FRIGHTENED_MED",
                    NpcCommandIntent.Flee,
                    trustDelta: -3,
                    updatedMood: NpcMood.Scared);
            }

            int unarmedAttackChance = Math.Min(80, 45 + (heat * 6) + (ctx.NearbyBystanderCount >= 2 ? 12 : 0));
            if (roll < unarmedAttackChance)
            {
                return new NpcInteractionOutcome(
                    "Heh, jangan sok jagoan kalau tangan kosong!",
                    "GENERIC_INSULT_MED",
                    NpcCommandIntent.Attack,
                    trustDelta: -4,
                    updatedMood: NpcMood.Hostile);
            }

            return new NpcInteractionOutcome(
                "Santai bro, nggak usah ribut. Saya minggir.",
                "GENERIC_SHOCKED_MED",
                NpcCommandIntent.Flee,
                trustDelta: -2,
                updatedMood: NpcMood.Scared);
        }

        private static int ScaleExtortionCash(int baseCash, int zoneHeatLevel)
        {
            if (baseCash <= 0)
            {
                return 0;
            }

            float mult = NpcZoneHeatTracker.GetCashMultiplier(zoneHeatLevel);
            return Math.Max(15, (int)Math.Round(baseCash * mult));
        }

        private static NpcInteractionOutcome EvaluateDismissStranger(NpcContextSnapshot ctx)
        {
            if (ctx.Personality == NpcPersonalityTrait.Hostile)
            {
                return new NpcInteractionOutcome(
                    "Cih, dasar nggak sopan. Saya memang mau pergi.",
                    "GENERIC_WHATEVER",
                    NpcCommandIntent.Dismiss);
            }

            return new NpcInteractionOutcome(
                "Oke, saya jalan duluan ya.",
                "GENERIC_BYE",
                NpcCommandIntent.Dismiss);
        }

        private static NpcInteractionOutcome EvaluateRequestHeal(NpcContextSnapshot ctx)
        {
            if (ctx.SocialGroup != NpcPedSocialGroup.EmergencyMedical)
            {
                return new NpcInteractionOutcome(
                    "Maaf, saya bukan tenaga medis.",
                    "GENERIC_NO",
                    NpcCommandIntent.None);
            }

            if (!ctx.PlayerIsInjured)
            {
                return new NpcInteractionOutcome(
                    "Kondisimu kelihatan baik-baik saja kok, tidak perlu perawatan darurat.",
                    "GENERIC_WHATEVER",
                    NpcCommandIntent.None);
            }

            if (ctx.PlayerCash < HealServiceCost)
            {
                return new NpcInteractionOutcome(
                    $"Biaya obat dan perbannya ${HealServiceCost}, uang tunaimu belum cukup.",
                    "GENERIC_NO",
                    NpcCommandIntent.None);
            }

            return new NpcInteractionOutcome(
                "Tenang, tahan sebentar. Saya bersihkan dan balut lukamu sekarang.",
                "GENERIC_YES",
                NpcCommandIntent.RequestHeal,
                trustDelta: 3,
                updatedMood: NpcMood.Friendly);
        }

        private static NpcInteractionOutcome EvaluateHireGuard(NpcContextSnapshot ctx)
        {
            if (ctx.Archetype == NpcArchetype.Police)
            {
                return new NpcInteractionOutcome(
                    "Saya aparat resmi, bukan pengawal bayaran!",
                    "GENERIC_NO",
                    NpcCommandIntent.None,
                    trustDelta: -3);
            }

            if (ctx.PlayerCash < HireGuardCost)
            {
                return new NpcInteractionOutcome(
                    $"Tarif kawal saya ${HireGuardCost} tunai. Balik lagi kalau duitmu sudah siap.",
                    "GENERIC_NO",
                    NpcCommandIntent.None);
            }

            if (ctx.TrustScore <= -20)
            {
                return new NpcInteractionOutcome(
                    "Ogah, saya nggak sudi kerja buat kamu walau dibayar.",
                    "GENERIC_INSULT_MED",
                    NpcCommandIntent.None);
            }

            return new NpcInteractionOutcome(
                $"Deal, ${HireGuardCost} diterima! Saya kawal belakangmu dalam mode tempur aktif.",
                "GENERIC_YES",
                NpcCommandIntent.HireGuard,
                trustDelta: 6,
                updatedMood: NpcMood.Friendly);
        }

        private static NpcInteractionOutcome EvaluateAskRumor(NpcContextSnapshot ctx, string zone, int roll)
        {
            string[] rumors;
            if (ctx.SocialGroup == NpcPedSocialGroup.HomelessAddict)
            {
                rumors = new[]
                {
                    $"Dengar-dengar di sekitar {zone} sering ada mobil bagus ditinggal tanpa kunci pas malam.",
                    $"Tadi saya lihat beberapa orang mencurigakan tukar barang di gang belakang {zone}.",
                    $"Kalau butuh barang murah, coba ajak tawar warga sekitar {zone}, kadang mereka bawa medkit atau perban."
                };
            }
            else if (ctx.SocialGroup == NpcPedSocialGroup.Nightlife)
            {
                rumors = new[]
                {
                    $"Malam ini suasana {zone} lagi ramai, banyak orang elit bawa uang tunai tebal.",
                    $"Katanya ada pesta privat di daerah Vinewood akhir pekan ini, keamanannya lumayan ketat.",
                    $"Kalau mau cari kenalan atau gebetan baru, nongkrong sore di Del Perro atau Vespucci paling pas."
                };
            }
            else
            {
                rumors = new[]
                {
                    $"Patroli polisi di {zone} hari ini agak ketat, hati-hati kalau bawa barang aneh.",
                    $"Harga kebutuhan di toko 24/7 sekitar {zone} lagi stabil, cocok buat stok air dan perban.",
                    $"Banyak warga di {zone} butuh bantuan kecil akhir-akhir ini, lumayan buat tambah uang saku."
                };
            }

            string reply = rumors[roll % rumors.Length];
            return new NpcInteractionOutcome(
                reply,
                "GENERIC_HI",
                NpcCommandIntent.AskRumor,
                trustDelta: 2,
                updatedMood: NpcMood.Friendly);
        }

        private static NpcInteractionOutcome EvaluateBribe(NpcContextSnapshot ctx)
        {
            if (ctx.PlayerCash < BribeCost)
            {
                return new NpcInteractionOutcome(
                    $"Cuma segitu? Minimal ${BribeCost} tunai kalau mau saya tutup mata.",
                    "GENERIC_NO",
                    NpcCommandIntent.None,
                    trustDelta: -2);
            }

            if (ctx.Archetype == NpcArchetype.Police && ctx.PlayerWantedLevel >= 3)
            {
                return new NpcInteractionOutcome(
                    "Status buronanmu sudah terlalu panas! Tidak ada uang suap yang bisa menyelamatkanmu!",
                    "GENERIC_CURSE_HIGH",
                    NpcCommandIntent.None,
                    trustDelta: -5,
                    updatedMood: NpcMood.Hostile);
            }

            return new NpcInteractionOutcome(
                "Sst... saya nggak lihat apa-apa hari ini. Cepat pergi sebelum ada yang sadar.",
                "GENERIC_YES",
                NpcCommandIntent.Bribe,
                trustDelta: 5,
                updatedMood: NpcMood.Neutral);
        }

        private static NpcInteractionOutcome EvaluateCompliment(NpcContextSnapshot ctx, int roll)
        {
            if (ctx.PlayerHasWeapon)
            {
                return new NpcInteractionOutcome(
                    "Agak susah ketawa kalau kamu masih pegang senjata begitu...",
                    "GENERIC_SHOCKED_MED",
                    NpcCommandIntent.None);
            }

            bool isRomantic = ctx.RelationshipStage == NpcRelationshipStage.Crush ||
                              ctx.RelationshipStage == NpcRelationshipStage.Partner;
            int affectionBonus = isRomantic ? 3 : 0;

            if (ctx.Personality == NpcPersonalityTrait.Hostile)
            {
                if (roll < 50)
                {
                    return new NpcInteractionOutcome(
                        "Heh, lumayan juga mulut manismu. Oke lah, makasih.",
                        "GENERIC_THANKS",
                        NpcCommandIntent.Compliment,
                        trustDelta: 3,
                        updatedMood: NpcMood.Neutral,
                        affectionDelta: affectionBonus);
                }

                return new NpcInteractionOutcome(
                    "Hmm, jangan banyak gombal. Tapi ya makasih.",
                    "GENERIC_WHATEVER",
                    NpcCommandIntent.Compliment,
                    trustDelta: 1,
                    affectionDelta: affectionBonus);
            }

            if (ctx.Personality == NpcPersonalityTrait.Nervous)
            {
                return new NpcInteractionOutcome(
                    "Eh, beneran? Makasih banyak ya, jadi agak tenang dengar itu!",
                    "GENERIC_THANKS",
                    NpcCommandIntent.Compliment,
                    trustDelta: 3,
                    updatedMood: NpcMood.Friendly,
                    affectionDelta: affectionBonus);
            }

            string reply = isRomantic
                ? "Haha kamu selalu tahu cara bikin hariku makin cerah!"
                : (roll < 50
                    ? "Haha makasih banyak! Jarang ada orang seramah kamu di Los Santos."
                    : "Wah, apresiasi banget! Semoga harimu juga lancar terus ya.");

            return new NpcInteractionOutcome(
                reply,
                "GENERIC_THANKS",
                NpcCommandIntent.Compliment,
                trustDelta: 4,
                updatedMood: NpcMood.Happy,
                affectionDelta: affectionBonus);
        }

        private static NpcInteractionOutcome EvaluateHug(NpcContextSnapshot ctx)
        {
            if (!CanHug(ctx))
            {
                return new NpcInteractionOutcome(
                    "Eh, tunggu dulu! Kita belum sedekat itu.",
                    "GENERIC_SHOCKED_MED",
                    NpcCommandIntent.None,
                    trustDelta: -2);
            }

            int affection = ctx.RelationshipStage == NpcRelationshipStage.Partner
                ? 8
                : (ctx.RelationshipStage == NpcRelationshipStage.Crush ? 6 : 2);
            string reply = ctx.RelationshipStage == NpcRelationshipStage.Partner
                ? "Sini... pelukanmu selalu bikin tenang."
                : "Makasih pelukannya, hangat banget rasanya!";

            return new NpcInteractionOutcome(
                reply,
                "GENERIC_THANKS",
                NpcCommandIntent.Hug,
                trustDelta: 4,
                updatedMood: NpcMood.Happy,
                affectionDelta: affection);
        }

        private static NpcInteractionOutcome EvaluateHangout(NpcContextSnapshot ctx, string zone)
        {
            if (!CanHangout(ctx))
            {
                return new NpcInteractionOutcome(
                    "Nanti saja ya kalau sudah di tempat yang lebih santai.",
                    "GENERIC_WHATEVER",
                    NpcCommandIntent.None);
            }

            bool isRomantic = ctx.RelationshipStage == NpcRelationshipStage.Crush ||
                              ctx.RelationshipStage == NpcRelationshipStage.Partner;
            string reply = ctx.IsInsidePlayerSafehouse
                ? "Enak banget santai sebentar di apartemen begini, jauh dari ributnya jalanan."
                : $"Suasana di {zone} adem banget buat duduk santai bareng sebentar.";

            return new NpcInteractionOutcome(
                reply,
                "GENERIC_YES",
                NpcCommandIntent.Hangout,
                trustDelta: 5,
                updatedMood: NpcMood.Happy,
                affectionDelta: isRomantic ? 7 : 0);
        }

        private static NpcInteractionOutcome EvaluateStayAtSafehouse(NpcContextSnapshot ctx)
        {
            if (!ctx.IsCompanion || !ctx.IsInsidePlayerSafehouse)
            {
                return new NpcInteractionOutcome(
                    "Kita belum di dalam apartemenmu.",
                    "GENERIC_NO",
                    NpcCommandIntent.None);
            }

            return new NpcInteractionOutcome(
                "Oke, saya santai dan tunggu di apartemen. Hati-hati di luar ya!",
                "GENERIC_YES",
                NpcCommandIntent.StayAtSafehouse,
                trustDelta: 2,
                updatedMood: NpcMood.Friendly);
        }

        private static NpcInteractionOutcome EvaluateToggleCombatStance(NpcContextSnapshot ctx)
        {
            if (!ctx.IsCompanion)
            {
                return new NpcInteractionOutcome(string.Empty, string.Empty, NpcCommandIntent.None);
            }

            bool nextAggressive = !ctx.IsCompanionAggressive;
            string reply = nextAggressive
                ? "Siap, mode agresif aktif! Siapa pun yang menyerangmu langsung saya hajar."
                : "Oke, mode pasif. Saya fokus jaga jarak dan tetap aman di belakangmu.";

            return new NpcInteractionOutcome(
                reply,
                "GENERIC_YES",
                NpcCommandIntent.ToggleCombatStance);
        }

        private static NpcInteractionOutcome EvaluateLeaveVehicle(NpcContextSnapshot ctx)
        {
            if (!ctx.IsCompanion || !ctx.IsCompanionInVehicle)
            {
                return new NpcInteractionOutcome(string.Empty, string.Empty, NpcCommandIntent.None);
            }

            return new NpcInteractionOutcome(
                "Oke, saya turun dari mobil dan tunggu di luar.",
                "GENERIC_YES",
                NpcCommandIntent.LeaveVehicle);
        }

        private static NpcInteractionOutcome EvaluateForceKneel(NpcContextSnapshot ctx)
        {
            if (!ctx.IsSurrendered && !ctx.IsCoercedFollowing)
            {
                return new NpcInteractionOutcome(string.Empty, string.Empty, NpcCommandIntent.None);
            }

            return new NpcInteractionOutcome(
                "Ampun! Iya, saya diam dan menunduk, jangan apa-apakan saya!",
                "GENERIC_FRIGHTENED_HIGH",
                NpcCommandIntent.ForceKneel,
                trustDelta: -5,
                updatedMood: NpcMood.Scared);
        }

        private static bool IsRainyWeather(string weatherName)
        {
            if (string.IsNullOrWhiteSpace(weatherName))
            {
                return false;
            }

            string upper = weatherName.ToUpperInvariant();
            return upper.Contains("RAIN") || upper.Contains("THUNDER") || upper.Contains("CLEARING");
        }

        /// <summary>
        /// Generates a natural, non-spammy spontaneous ambient SMS from a saved NPC contact
        /// based on their occupation, current area/weather/time, and trust level.
        /// </summary>
        public static string GenerateSpontaneousContactSms(
            string contactName,
            string occupation,
            string zoneDisplayName,
            string weatherName,
            int hourOfDay,
            int trustScore,
            string memorySummary,
            int roll0To99)
        {
            string zone = string.IsNullOrWhiteSpace(zoneDisplayName) ? "Los Santos" : zoneDisplayName.Trim();
            string job = string.IsNullOrWhiteSpace(occupation) ? "kerjaan harian" : occupation.Trim();
            int roll = EvoVMath.ClampInt(roll0To99, 0, 99);
            int hour = ((hourOfDay % 24) + 24) % 24;

            if (IsRainyWeather(weatherName) && roll < 35)
            {
                return $"Hujan deras nih, hati-hati di jalan sekitar {zone} ya. Kalau sempat ngopi bareng, kabarin aja!";
            }

            if (hour >= 22 || hour < 5)
            {
                return trustScore >= 50
                    ? $"Masih melek jam segini? Hati-hati kalau lagi keliling {zone} malam-malam. Kalau butuh teman jalan, telepon aja."
                    : $"Malam ini jalanan {zone} agak sepi. Jangan lupa jaga diri, kabarin kalau ada perlu.";
            }

            if (hour >= 6 && hour <= 10 && roll < 40)
            {
                return $"Pagi! Lagi siap-siap urus {job} nih. Gimana kabarmu hari ini?";
            }

            if (!string.IsNullOrWhiteSpace(memorySummary) && roll < 55)
            {
                return $"Halo, apa kabar? Masih ingat waktu terakhir kita ketemu. Kalau lagi di sekitar {zone} dan mau ngobrol, SMS atau telepon aja!";
            }

            if (roll < 75)
            {
                return $"Hei, lama nggak dengar kabar! Kerjaan sebagai {job} lagi lumayan padat, tapi kalau kamu butuh bantuan tinggal telepon ya.";
            }

            return $"Lagi santai di sekitar {zone} nih. Kalau kamu lagi senggang, kabarin ya!";
        }
    }
}
