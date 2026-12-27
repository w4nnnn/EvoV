using System;
using System.Collections.Generic;

namespace EvoV.Sandbox
{
    /// <summary>
    /// Pure-C# catalog governing which Story Mode scripts and blips are safe to suppress during Sandbox isolation.
    /// </summary>
    public static class StoryScriptCatalog
    {
        private static readonly string[] ProtectedCoreScriptList =
        {
            "main",
            "main_persistent",
            "startup",
            "freemode",
            "standard_global_init",
            "standard_global_reg",
            "initial",
            "respawn_controller",
            "pausemenu",
            "pausemenu_map",
            "pausemenu_multiplayer",
            "pausemenu_sp_repeat",
            "hud",
            "blip_controller",
            "stats_controller",
            "shop_controller",
            "selector",
            "player_controller",
            "player_controller_b"
        };

        private static readonly string[] TerminatedStoryScriptList =
        {
            // Story Mode mission triggerers & character/stranger controllers
            "mission_triggerer_a",
            "mission_triggerer_b",
            "mission_triggerer_c",
            "mission_triggerer_d",
            "mission_stat_watcher",
            "mission_repeat_controller",
            "randomchar_controller",
            "friendactivity",
            "friends_controller",
            "family_scene_f0",
            "family_scene_f1",
            "family_scene_m",
            "family_scene_t0",
            "family_scene_t1",
            "ambient_diving",
            "ambient_mrsphilips",
            "ambient_solomon",
            "ambient_tonyacall",
            "ambient_tonyacall2",
            "ambient_tonyacall5",
            "ambient_ufos",
            "player_timetable_scene",
            "country_race_controller",

            // Phone, messaging & Story Mode comms
            "cellphone_controller",
            "cellphone_flashhand",
            "comms_controller",
            "email_controller",
            "appcontacts",
            "appmission",
            "appquicksave",
            "appsettings",
            "apptextmessage",
            "appemail",
            "appchecklist",
            "appcamera",
            "appinternet",
            "appjoblist",
            "apptrackify",

            // Vanilla Story Mode shops
            "clothes_shop_sp",
            "gunclub_shop",
            "hairdo_shop_sp",
            "tattooshop_sp",
            "carmod_shop",
            "shoprobberies",

            // Story Mode safehouse & side activities
            "ob_sofa_michael",
            "ob_sofa_franklin",
            "ob_sofa_trevor",
            "ob_tv",
            "ob_drinking_shots",
            "ob_bong",
            "ob_wheatgrass",
            "taxilauncher",
            "taxiservice",
            "bailbond_launcher",
            "forclosures_launcher",
            "hunting_ambient",
            "range_modern",
            "tennis",
            "golf",
            "darts",
            "triathlonsp",
            "stunt_plane_races",
            "offroad_races",
            "sea_race",
            "street_race"
        };

        // BlipSprite values preserved from SHVDNE BlipSprite.cs:
        // 6 = Player, 7 = North, 8 = Waypoint,
        // 162 = PointOfInterest, 185 = PlayerPositon, 425 = PlayerNoColor.
        // Note: Sprite 61 (Hospital) is intentionally NOT globally protected so vanilla/legacy
        // hospital blips are suppressed while EvoV's MLO pharmacy blips stay protected by handle.
        private static readonly int[] ProtectedBlipSpriteList =
        {
            6,
            7,
            8,
            162,
            185,
            425
        };

        // Story Mode mission, stranger/freak, property, shop, and SP activity BlipSprite IDs.
        private static readonly int[] SuppressedBlipSpriteList =
        {
            // Safehouses, properties & stores
            40,  // Safehouse
            52,  // Store
            61,  // Hospital (vanilla/legacy hospital blips; MLO pharmacies use handle protection)
            67,  // ArmoredTruck
            68,  // TowTruck
            71,  // Barber
            72,  // LosSantosCustoms
            73,  // Clothes
            75,  // TattooParlor
            85,  // VinewoodTours
            93,  // Bar
            94,  // BaseJump
            100, // CarWash
            102, // ComedyClub
            103, // Dart
            109, // Golf
            110, // AmmuNation
            119, // ShootingRange
            121, // StripClub
            122, // Tennis
            126, // Triathlon
            127, // OffRoadRaceFinish
            135, // MovieTheater
            136, // Music
            141, // Hunting
            147, // ArmsTraffickingGround
            197, // Yoga
            198, // Cab
            251, // ArmsTraffickingAir
            266, // Fairground
            267, // PropertyManagement
            313, // AmmuNationShootingRange
            315, // RaceCar
            316, // RaceSea
            317, // TowTruck2
            350, // SafehouseForSale
            356, // Marina
            357, // Garage
            358, // GolfFlag
            359, // Hangar
            360, // Helipad
            362, // Masks
            369, // GarageForSale
            370, // HelipadForSale
            371, // MarinaForSale
            372, // HangarForSale
            374, // Business
            375, // BusinessForSale
            376, // RaceBike
            377, // Parachute
            379, // RaceFoot
            401, // Blimp
            446, // Bennys

            // Story Mode protagonists, contacts, missions & Strangers and Freaks
            66,  // StrangersAndFreaks
            76,  // Simeon
            77,  // Lester
            78,  // Michael
            79,  // Trevor
            80,  // TheJewelStoreJob
            84,  // Rampage
            86,  // Lamar
            88,  // Franklin
            89,  // Chinese
            96,  // BiolabHeist
            104, // ThePortOfLSHeist
            105, // TheBureauRaid
            106, // FIB
            107, // TheBigScore
            108, // DollarSign (Devin)
            112, // Exile
            113, // TheSharmootaJob
            118, // ThePaletoScore
            120, // Solomon
            123, // Exile2
            124, // Michael2
            149, // Nigel
            205, // Shrink
            206, // Epsilon
            207, // DevinDollarSign2
            208, // Trevor2
            209, // Trevor3
            210, // Franklin2
            211, // Franklin3
            214, // FranklinC
            269, // Altruist
            271, // OnMission
            273, // Chop
            280, // Friend
            293, // SimeonFamily
            352, // MartinMadrazo
            355, // Devin
            363, // HeistSetup
            381, // Barry
            382, // Dom
            383, // MaryAnn
            384, // Cletus
            385, // Josh
            386, // Minute
            387, // Omega
            388, // Tonya
            389, // Paparazzo
            400, // Abigail
            428, // Heist
            445  // LamarD
        };

        private static readonly HashSet<string> ProtectedCoreScriptSet =
            new HashSet<string>(ProtectedCoreScriptList, StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<int> ProtectedBlipSpriteSet =
            new HashSet<int>(ProtectedBlipSpriteList);

        public static IReadOnlyList<string> ProtectedCoreScripts { get; } =
            Array.AsReadOnly(ProtectedCoreScriptList);

        public static IReadOnlyList<string> TerminatedStoryScripts { get; } =
            Array.AsReadOnly(TerminatedStoryScriptList);

        public static IReadOnlyList<int> ProtectedBlipSprites { get; } =
            Array.AsReadOnly(ProtectedBlipSpriteList);

        public static IReadOnlyList<int> SuppressedBlipSprites { get; } =
            Array.AsReadOnly(SuppressedBlipSpriteList);

        /// <summary>
        /// Returns true only when <paramref name="scriptName"/> is non-empty and not a protected core session script.
        /// </summary>
        public static bool IsSafeToTerminate(string scriptName)
        {
            if (string.IsNullOrWhiteSpace(scriptName))
            {
                return false;
            }

            return !ProtectedCoreScriptSet.Contains(scriptName.Trim());
        }

        /// <summary>
        /// Returns true when a blip sprite ID represents player, compass, hospital, or user marker blips that must stay visible.
        /// </summary>
        public static bool IsProtectedBlipSprite(int spriteId)
        {
            return ProtectedBlipSpriteSet.Contains(spriteId);
        }
    }
}
