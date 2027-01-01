using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Diagnostics;
using EvoV.Persistence;

namespace EvoV.Gangs
{
    /// <summary>
    /// Built-in and JSON-backed catalog of EvoV factions and 10 non-overlapping AddBlipForArea turf zones
    /// (6 Canon GTA V Hood HQs + 4 Neutral Zones).
    /// </summary>
    public static class GangCatalog
    {
        public const string CustomPlayerGangId = "custom_player_gang";
        public const int NeutralBlipColor = 39; // Light grey for unclaimed zones

        private static readonly TurfZoneDefinition[] DefaultZones =
        {
            // 6 Canon GTA V Hood HQs (flush, non-overlapping AddBlipForArea rectangles)
            CreateZone(
                "chamberlain_hills", "Chamberlain Hills", "Chamberlain Hills", "families",
                -222.35f, -1692.62f, 32.88f,
                new TurfAreaBounds(-284f, -1762f, -64f, -1425f),
                900, isHoodHq: true, "247_innocence"),
            CreateZone(
                "grove_street", "Davis & Grove Street", "Davis", "ballas",
                95.0f, -1935.0f, 20.8f,
                new TurfAreaBounds(-64f, -2023f, 272f, -1425f),
                900, isHoodHq: true, "ltd_grove"),
            CreateZone(
                "rancho", "Rancho", "Rancho", "vagos",
                450.0f, -1990.0f, 21.5f,
                new TurfAreaBounds(272f, -2169f, 618f, -1425f),
                880, isHoodHq: true),
            CreateZone(
                "el_burro", "El Burro Heights", "Murrieta Heights", "marabunta",
                1255.0f, -1605.0f, 52.0f,
                new TurfAreaBounds(1060f, -1901f, 1768f, -1305f),
                860, isHoodHq: true, "robs_murrieta"),
            CreateZone(
                "little_seoul", "Little Seoul", "Little Seoul", "triads",
                -705.0f, -920.0f, 19.2f,
                new TurfAreaBounds(-932f, -1158f, -404f, -465f),
                1050, isHoodHq: true, "ltd_littleseoul"),
            CreateZone(
                "harmony", "Harmony & Route 68", "Grand Senora Desert", "lost_mc",
                850.0f, 2690.0f, 40.5f,
                new TurfAreaBounds(160f, 2400f, 1140f, 2820f),
                880, isHoodHq: true, "247_route68", "robs_harmony", "247_senora_fwy"),

            // 4 Neutral Zones (claimable territories)
            CreateZone(
                "vespucci", "Vespucci", "Vespucci Canals", string.Empty,
                -1180.0f, -1220.0f, 4.5f,
                new TurfAreaBounds(-1407f, -1703f, -932f, -849f),
                980, isHoodHq: false, "robs_vespucci"),
            CreateZone(
                "la_mesa", "La Mesa", "La Mesa", string.Empty,
                689.76f, -954.24f, 22.49f,
                new TurfAreaBounds(505f, -1392f, 870f, -511f),
                950, isHoodHq: false),
            CreateZone(
                "vinewood", "Downtown Vinewood", "Downtown Vinewood", string.Empty,
                365.0f, 315.0f, 103.5f,
                new TurfAreaBounds(49f, -21f, 696f, 445f),
                1180, isHoodHq: false, "247_clinton"),
            CreateZone(
                "paleto_bay", "Paleto Bay", "Paleto Bay", string.Empty,
                -160.0f, 6320.0f, 31.5f,
                new TurfAreaBounds(-598f, 6007f, 517f, 6700f),
                920, isHoodHq: false, "247_chiliad")
        };

        private static TurfZoneDefinition CreateZone(
            string zoneId,
            string displayName,
            string district,
            string defaultOwnerGangId,
            float centerX,
            float centerY,
            float centerZ,
            TurfAreaBounds area,
            int baseIncomePerCycle,
            bool isHoodHq,
            params string[] linkedShopIds)
        {
            return new TurfZoneDefinition(
                zoneId,
                displayName,
                district,
                defaultOwnerGangId,
                centerX,
                centerY,
                centerZ,
                area,
                baseIncomePerCycle,
                isHoodHq,
                linkedShopIds);
        }

        public static IReadOnlyList<TurfZoneDefinition> GetDefaultZones() => DefaultZones;

        public static List<GangDefinition> CreateDefaultFactions()
        {
            return new List<GangDefinition>
            {
                new GangDefinition
                {
                    Id = "families",
                    Name = "The Families",
                    BlipColor = 2, // Green
                    RelGroupName = "AMBIENT_GANG_FAMILY",
                    AiFocus = GangAiFocus.Balanced,
                    PedModels = new List<string> { "g_m_y_famca_01", "g_m_y_famdnf_01", "g_m_y_famfor_01" },
                    VehicleModels = new List<string> { "buccaneer", "manana", "chino" },
                    WeaponTiers = new List<string> { "WEAPON_PISTOL", "WEAPON_MICROSMG", "WEAPON_ASSAULTRIFLE" }
                },
                new GangDefinition
                {
                    Id = "ballas",
                    Name = "Ballas",
                    BlipColor = 27, // Purple
                    RelGroupName = "AMBIENT_GANG_BALLAS",
                    AiFocus = GangAiFocus.Expansion,
                    PedModels = new List<string> { "g_m_y_ballaeast_01", "g_m_y_ballaorig_01", "g_m_y_ballasout_01" },
                    VehicleModels = new List<string> { "peyote", "tornado", "cavalcade" },
                    WeaponTiers = new List<string> { "WEAPON_PISTOL", "WEAPON_SMG", "WEAPON_ASSAULTRIFLE" }
                },
                new GangDefinition
                {
                    Id = "vagos",
                    Name = "Los Santos Vagos",
                    BlipColor = 46, // Yellow
                    RelGroupName = "AMBIENT_GANG_MEXICAN",
                    AiFocus = GangAiFocus.Expansion,
                    PedModels = new List<string> { "g_m_y_mexgoon_01", "g_m_y_mexgoon_02", "g_m_y_mexgoon_03" },
                    VehicleModels = new List<string> { "voodoo", "tornado2", "manana" },
                    WeaponTiers = new List<string> { "WEAPON_PISTOL", "WEAPON_MICROSMG", "WEAPON_CARBINERIFLE" }
                },
                new GangDefinition
                {
                    Id = "marabunta",
                    Name = "Marabunta Grande",
                    BlipColor = 3, // Light Blue
                    RelGroupName = "AMBIENT_GANG_SALVA",
                    AiFocus = GangAiFocus.Weapons,
                    PedModels = new List<string> { "g_m_y_salvagoon_01", "g_m_y_salvagoon_02", "g_m_y_salvagoon_03" },
                    VehicleModels = new List<string> { "rebel", "emperor", "burrito3" },
                    WeaponTiers = new List<string> { "WEAPON_PISTOL", "WEAPON_PUMPSHOTGUN", "WEAPON_ASSAULTRIFLE" }
                },
                new GangDefinition
                {
                    Id = "lost_mc",
                    Name = "The Lost MC",
                    BlipColor = 1, // Red
                    RelGroupName = "AMBIENT_GANG_LOST",
                    AiFocus = GangAiFocus.Weapons,
                    PedModels = new List<string> { "g_m_y_lost_01", "g_m_y_lost_02", "g_m_y_lost_03" },
                    VehicleModels = new List<string> { "hexer", "daemon", "gburrito" },
                    WeaponTiers = new List<string> { "WEAPON_SAWNOFFSHOTGUN", "WEAPON_SMG", "WEAPON_ASSAULTRIFLE" }
                },
                new GangDefinition
                {
                    Id = "triads",
                    Name = "Los Santos Triads",
                    BlipColor = 38, // Dark Blue
                    RelGroupName = "AMBIENT_GANG_WEICHENG",
                    AiFocus = GangAiFocus.Armor,
                    PedModels = new List<string> { "g_m_m_chigoon_01", "g_m_m_chigoon_02", "g_m_y_korean_01" },
                    VehicleModels = new List<string> { "sultan", "kuruma", "fugitive" },
                    WeaponTiers = new List<string> { "WEAPON_COMBATPISTOL", "WEAPON_SMG", "WEAPON_CARBINERIFLE" }
                }
            };
        }

        public static List<GangDefinition> LoadFactions(string storageRoot, EvoVLogger logger = null)
        {
            List<GangDefinition> defaults = CreateDefaultFactions();
            if (string.IsNullOrWhiteSpace(storageRoot))
            {
                return defaults;
            }

            string gangsDir = Path.Combine(storageRoot, "gangs");
            string filePath = Path.Combine(gangsDir, "factions.json");

            if (!File.Exists(filePath))
            {
                TrySeedDefaultCatalog(gangsDir, filePath, defaults, logger);
                return defaults;
            }

            try
            {
                string json = File.ReadAllText(filePath);
                GangFactionCatalogFile parsed = JsonCodec.Deserialize<GangFactionCatalogFile>(json);
                if (parsed?.Factions == null || parsed.Factions.Count == 0)
                {
                    logger?.Warn("GangCatalog", "factions.json empty or invalid; falling back to built-in factions.");
                    return defaults;
                }

                var result = new List<GangDefinition>();
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (GangDefinition raw in parsed.Factions)
                {
                    if (raw == null || string.IsNullOrWhiteSpace(raw.Id) || string.IsNullOrWhiteSpace(raw.Name))
                    {
                        continue;
                    }

                    string normalizedId = raw.Id.Trim().ToLowerInvariant();
                    if (!seenIds.Add(normalizedId))
                    {
                        continue;
                    }

                    GangDefinition clean = raw.Clone();
                    clean.Id = normalizedId;
                    clean.Name = raw.Name.Trim();
                    clean.IsCustom = false;
                    if (clean.PedModels.Count == 0)
                    {
                        clean.PedModels.Add("g_m_y_famca_01");
                    }
                    if (clean.WeaponTiers.Count == 0)
                    {
                        clean.WeaponTiers.Add("WEAPON_PISTOL");
                    }
                    result.Add(clean);
                }

                return result.Count > 0 ? result : defaults;
            }
            catch (Exception ex)
            {
                logger?.Warn("GangCatalog", $"Failed to parse factions.json; using built-in defaults: {ex.Message}");
                return defaults;
            }
        }

        public static TurfZoneDefinition FindZoneById(string zoneId)
        {
            if (string.IsNullOrWhiteSpace(zoneId))
            {
                return null;
            }

            for (int i = 0; i < DefaultZones.Length; i++)
            {
                if (string.Equals(DefaultZones[i].ZoneId, zoneId, StringComparison.OrdinalIgnoreCase))
                {
                    return DefaultZones[i];
                }
            }

            return null;
        }

        public static TurfZoneDefinition FindZoneContaining(float x, float y)
        {
            TurfZoneDefinition closest = null;
            float closestDistSq = float.MaxValue;

            for (int i = 0; i < DefaultZones.Length; i++)
            {
                TurfZoneDefinition z = DefaultZones[i];
                if (!z.ContainsPoint(x, y))
                {
                    continue;
                }

                float dx = x - z.CenterX;
                float dy = y - z.CenterY;
                float distSq = dx * dx + dy * dy;
                if (distSq < closestDistSq)
                {
                    closestDistSq = distSq;
                    closest = z;
                }
            }

            return closest;
        }

        public static TurfZoneDefinition FindZoneForShop(string shopId)
        {
            if (string.IsNullOrWhiteSpace(shopId))
            {
                return null;
            }

            for (int i = 0; i < DefaultZones.Length; i++)
            {
                TurfZoneDefinition z = DefaultZones[i];
                for (int j = 0; j < z.LinkedShopIds.Count; j++)
                {
                    if (string.Equals(z.LinkedShopIds[j], shopId, StringComparison.OrdinalIgnoreCase))
                    {
                        return z;
                    }
                }
            }

            return null;
        }

        private static void TrySeedDefaultCatalog(string gangsDir, string filePath, List<GangDefinition> defaults, EvoVLogger logger)
        {
            try
            {
                Directory.CreateDirectory(gangsDir);
                var payload = new GangFactionCatalogFile { Factions = defaults };
                File.WriteAllText(filePath, JsonCodec.Serialize(payload));
            }
            catch (Exception ex)
            {
                logger?.Warn("GangCatalog", $"Could not seed default factions.json: {ex.Message}");
            }
        }
    }
}
