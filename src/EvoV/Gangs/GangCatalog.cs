using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Diagnostics;
using EvoV.Persistence;

namespace EvoV.Gangs
{
    /// <summary>
    /// Built-in and JSON-backed catalog of EvoV factions and 24 Los Santos / Blaine County turf zones.
    /// </summary>
    public static class GangCatalog
    {
        public const string CustomPlayerGangId = "custom_player_gang";
        public const int NeutralBlipColor = 39; // Light grey for unclaimed zones

        private static readonly TurfZoneDefinition[] DefaultZones =
        {
            // South Los Santos
            CreateZone("grove_street", "Grove Street", "Davis", "families", 95.0f, -1935.0f, 20.8f, 165f, 850, isHoodHq: true,
                new[] { "strawberry", "chamberlain_hills", "rancho", "elysian_island" }, 11, "ltd_grove"),
            CreateZone("strawberry", "Strawberry", "Strawberry", "families", -25.0f, -1380.0f, 30.5f, 175f, 920, isHoodHq: false,
                new[] { "grove_street", "chamberlain_hills", "pillbox_hill", "la_mesa", "little_seoul" }, 17, "247_innocence"),
            CreateZone("chamberlain_hills", "Chamberlain Hills", "Chamberlain Hills", "ballas", -290.0f, -1660.0f, 33.0f, 170f, 900, isHoodHq: true,
                new[] { "grove_street", "strawberry", "la_puerta", "little_seoul" }, 23),
            CreateZone("rancho", "Rancho", "Rancho", "vagos", 450.0f, -1990.0f, 21.5f, 175f, 880, isHoodHq: true,
                new[] { "grove_street", "cypress_flats", "el_burro", "la_mesa", "elysian_island" }, 29),
            CreateZone("la_puerta", "La Puerta", "La Puerta", "ballas", -740.0f, -1660.0f, 19.0f, 200f, 940, isHoodHq: false,
                new[] { "chamberlain_hills", "little_seoul", "vespucci", "elysian_island" }, 31),
            CreateZone("cypress_flats", "Cypress Flats", "Cypress Flats", "vagos", 895.0f, -2190.0f, 29.5f, 235f, 920, isHoodHq: false,
                new[] { "rancho", "el_burro", "elysian_island" }, 37),
            CreateZone("elysian_island", "Elysian Island", "Port of Los Santos", "marabunta", 150.0f, -2980.0f, 6.0f, 260f, 980, isHoodHq: false,
                new[] { "grove_street", "rancho", "cypress_flats", "la_puerta" }, 41),

            // East & Central Los Santos
            CreateZone("el_burro", "El Burro Heights", "Murrieta Heights", "marabunta", 1255.0f, -1605.0f, 52.0f, 235f, 840, isHoodHq: true,
                new[] { "rancho", "cypress_flats", "la_mesa", "mirror_park" }, 43, "robs_murrieta"),
            CreateZone("la_mesa", "La Mesa", "La Mesa", "marabunta", 850.0f, -1080.0f, 28.0f, 240f, 950, isHoodHq: false,
                new[] { "strawberry", "rancho", "el_burro", "pillbox_hill", "mirror_park" }, 47),
            CreateZone("pillbox_hill", "Pillbox Hill", "Downtown", string.Empty, 185.0f, -920.0f, 30.7f, 230f, 1150, isHoodHq: false,
                new[] { "strawberry", "la_mesa", "little_seoul", "west_vinewood", "vinewood" }, 53),
            CreateZone("mirror_park", "Mirror Park", "Mirror Park", "vagos", 1155.0f, -330.0f, 69.0f, 235f, 960, isHoodHq: false,
                new[] { "el_burro", "la_mesa", "vinewood", "harmony" }, 59, "ltd_mirrorpark"),

            // West Los Santos & Coast
            CreateZone("little_seoul", "Little Seoul", "Little Seoul", "triads", -705.0f, -920.0f, 19.2f, 220f, 1050, isHoodHq: true,
                new[] { "strawberry", "chamberlain_hills", "la_puerta", "pillbox_hill", "vespucci", "rockford_hills" }, 61, "ltd_littleseoul"),
            CreateZone("vespucci", "Vespucci Canals", "Vespucci Canals", string.Empty, -1180.0f, -1220.0f, 4.5f, 225f, 980, isHoodHq: false,
                new[] { "la_puerta", "little_seoul", "del_perro" }, 67, "robs_vespucci"),
            CreateZone("del_perro", "Del Perro", "Del Perro", string.Empty, -1640.0f, -920.0f, 8.5f, 230f, 1040, isHoodHq: false,
                new[] { "vespucci", "morningwood", "chumash" }, 71),
            CreateZone("morningwood", "Morningwood", "Morningwood", string.Empty, -1480.0f, -380.0f, 40.0f, 220f, 1020, isHoodHq: false,
                new[] { "del_perro", "rockford_hills", "richman_glen", "chumash" }, 73, "robs_morningwood"),

            // North Los Santos & Vinewood
            CreateZone("rockford_hills", "Rockford Hills", "Rockford Hills", "triads", -845.0f, -155.0f, 37.8f, 235f, 1200, isHoodHq: false,
                new[] { "little_seoul", "morningwood", "west_vinewood", "richman_glen" }, 79),
            CreateZone("west_vinewood", "West Vinewood", "Hawick", "ballas", -260.0f, 225.0f, 87.5f, 230f, 1120, isHoodHq: false,
                new[] { "pillbox_hill", "rockford_hills", "vinewood" }, 83),
            CreateZone("vinewood", "Downtown Vinewood", "Downtown Vinewood", "triads", 365.0f, 315.0f, 103.5f, 235f, 1180, isHoodHq: false,
                new[] { "pillbox_hill", "west_vinewood", "mirror_park", "harmony" }, 89, "247_clinton"),
            CreateZone("richman_glen", "Richman Glen", "Richman Glen", "triads", -1820.0f, 790.0f, 138.0f, 230f, 1060, isHoodHq: false,
                new[] { "morningwood", "rockford_hills", "chumash" }, 97, "ltd_richman"),

            // Blaine County & Western Highway
            CreateZone("chumash", "Chumash Coast", "Chumash", string.Empty, -3080.0f, 640.0f, 14.0f, 265f, 900, isHoodHq: false,
                new[] { "del_perro", "morningwood", "richman_glen", "paleto_bay" }, 101, "247_ineseno", "247_barbareno", "robs_banham"),
            CreateZone("harmony", "Harmony & Route 68", "Grand Senora Desert", "lost_mc", 850.0f, 2690.0f, 40.5f, 275f, 880, isHoodHq: true,
                new[] { "mirror_park", "vinewood", "sandy_shores", "paleto_bay" }, 103, "247_route68", "robs_harmony", "247_senora_fwy"),
            CreateZone("sandy_shores", "Sandy Shores", "Sandy Shores", "lost_mc", 1745.0f, 3715.0f, 34.2f, 275f, 900, isHoodHq: false,
                new[] { "harmony", "grapeseed" }, 107, "247_sandy", "ace_sandy"),
            CreateZone("grapeseed", "Grapeseed", "Grapeseed", "lost_mc", 1700.0f, 4880.0f, 42.0f, 260f, 820, isHoodHq: false,
                new[] { "sandy_shores", "paleto_bay" }, 109, "ltd_grapeseed"),
            CreateZone("paleto_bay", "Paleto Bay", "Paleto Bay", string.Empty, -160.0f, 6320.0f, 31.5f, 275f, 920, isHoodHq: false,
                new[] { "chumash", "harmony", "grapeseed" }, 113, "247_chiliad")
        };

        private static TurfZoneDefinition CreateZone(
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
            string[] neighbors,
            int shapeSeed,
            params string[] linkedShopIds)
        {
            TurfPoint[] polygon = BuildNeighborhoodPolygon(centerX, centerY, radius, shapeSeed);
            return new TurfZoneDefinition(
                zoneId,
                displayName,
                district,
                defaultOwnerGangId,
                centerX,
                centerY,
                centerZ,
                radius,
                baseIncomePerCycle,
                isHoodHq,
                polygon,
                neighbors,
                linkedShopIds);
        }

        private static TurfPoint[] BuildNeighborhoodPolygon(float cx, float cy, float radius, int seed)
        {
            const int vertexCount = 6;
            var points = new TurfPoint[vertexCount];
            double baseAngle = ((seed * 37) % 360) * (Math.PI / 180.0);

            for (int i = 0; i < vertexCount; i++)
            {
                double angleJitter = ((((seed * 19 + i * 23) % 11) - 5) * 0.035);
                double angle = baseAngle + (Math.PI * 2.0 * i / vertexCount) + angleJitter;
                float radialScale = 0.78f + (((seed * 13 + i * 29) % 21) / 100.0f); // 0.78..0.98 strictly inside radius
                float px = cx + (float)Math.Cos(angle) * radius * radialScale;
                float py = cy + (float)Math.Sin(angle) * radius * radialScale;
                points[i] = new TurfPoint(px, py);
            }

            return points;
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
