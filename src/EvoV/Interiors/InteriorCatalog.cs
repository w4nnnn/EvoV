using System;
using System.Collections.Generic;

namespace EvoV.Interiors
{
    /// <summary>
    /// Data-driven catalog of enterable interiors in EvoV (apartments, safehouses, public walk-ins, and future businesses).
    /// </summary>
    public static class InteriorCatalog
    {
        // Curated Low-End Apartment IDs (4 strategic locations with distinct atmosphere presets)
        public const string LowEndApartmentId = "low_end_apartment_strawberry";
        public const string LowEndZancudoAvenue140Id = "low_end_apartment_140_zancudo";
        public const string LowEndGrapeseedAvenue1893Id = "low_end_apartment_1893_grapeseed";
        public const string LowEndBlvdDelPerro1115Id = "low_end_apartment_1115_del_perro";

        // Curated Medium-End Apartment IDs (4 strategic locations with distinct atmosphere presets)
        public const string MediumEndHangmanAve4Id = "medium_end_apartment_4_hangman";
        public const string MediumEndProcopioDrive4401Id = "medium_end_apartment_4401_procopio";
        public const string MediumEndSustanciaRoad12Id = "medium_end_apartment_12_sustancia";
        public const string MediumEndDreamTowerApt15Id = "medium_end_apartment_dream_tower_15";

        // Shared Multi-Unit Building IDs
        public const string BuildingEclipseTowersId = "building_eclipse_towers";
        public const string BuildingEclipseTowersName = "Eclipse Towers";
        public static readonly InteriorPoint3 EclipseTowersSharedEntryPosition = new InteriorPoint3(-777.3174f, 312.8665f, 85.6982f);

        // Curated High-End Classic Apartment IDs (5 flagship units — 1 per iconic tower)
        public const string HighEndEclipseTowersApt31Id = "high_end_eclipse_towers_apt_31";
        public const string HighEndWeazelPlazaApt101Id = "high_end_weazel_plaza_apt_101";
        public const string HighEndTinselTowersApt29Id = "high_end_tinsel_towers_apt_29";
        public const string HighEndIntegrityWayApt35Id = "high_end_4_integrity_way_apt_35";
        public const string HighEndDelPerroHeightsApt20Id = "high_end_del_perro_heights_apt_20";

        // DLC Eclipse Penthouse Suites (bob74_ipl dlc_executive — fixed deterministic themes, requires MP DLC map)
        public const string DlcPenthouseSuite1ModernId = "dlc_eclipse_penthouse_suite_1_modern";
        public const string DlcPenthouseSuite2MonochromeId = "dlc_eclipse_penthouse_suite_2_monochrome";
        public const string DlcPenthouseSuite3AquaId = "dlc_eclipse_penthouse_suite_3_aqua";

        // Distinct-layout unique & DLC properties (Motel, Stilt Houses, Executive Offices, Casino Penthouse)
        public const string MotelHarmonyId = "motel_harmony_motor_motel";
        public const string StiltHouseWildOats3655Id = "stilt_house_3655_wild_oats";
        public const string StiltHouseNorthConker2044Id = "stilt_house_2044_north_conker";
        public const string DlcOfficeArcadiusRichId = "dlc_office_arcadius_rich";
        public const string DlcOfficeLombankPolishedId = "dlc_office_lombank_polished";
        public const string DlcDiamondCasinoPenthouseId = "dlc_diamond_casino_penthouse";

        // Public interior IDs (referenced from context/bob74_ipl/ and context/InteriorsV-ScriptHookV/)
        public const string SimeonDealershipId = "public_simeon_dealership";
        public const string VangelicoJewelStoreId = "public_vangelico_jewel_store";
        public const string FibLobbyId = "public_fib_lobby";
        public const string LifeinvaderLobbyId = "public_lifeinvader_lobby";
        public const string LesterFactoryId = "public_lester_factory";
        public const string CluckinBellFarmsId = "public_cluckin_bell_farms";
        public const string ONeilRanchFarmhouseId = "public_oneil_ranch_farmhouse";
        public const string LostMcSafehouseId = "public_lost_mc_safehouse";
        public const string MaxRendaShopId = "public_max_renda_shop";
        public const string VanillaUnicornStripClubId = "public_vanilla_unicorn_stripclub";

        // Rockstar Story Mode DOOR_SYSTEM hashes (verified from InteriorsV-ScriptHookV interiors.h)
        private const int DoorHashDealershipSideL = 1496005418;
        private const int DoorHashDealershipSideR = -1863079210;
        private const int DoorHashDealershipFrontL = -293141277;
        private const int DoorHashDealershipFrontR = 506750037;
        private const int DoorHashArm2SimeonOffice = -1831288286;
        private const int DoorHashHeistJewelersL = 1874948872;
        private const int DoorHashHeistJewelersR = -1965020851;
        private const int DoorHashFibFrontL = 756894459;
        private const int DoorHashFibFrontR = 476981677;
        private const int DoorHashLifeInvaderFrontL = -1563127729;
        private const int DoorHashLifeInvaderFrontR = 759145763;
        private const int DoorHashLifeInvaderRearL = -84399179;
        private const int DoorHashLifeInvaderRearR = -461898059;
        private const int DoorHashLifeInvaderOfficeUp = -1772472848;
        private const int DoorHashSweatshopL = -826072862;
        private const int DoorHashSweatshopR = 763780711;
        private const int DoorHashChickenFactoryExtGate = -1331552374;
        private const int DoorHashStripClubFront = 1840510598;
        private const int DoorHashStripClubRear = 1382825971;

        private static readonly IReadOnlyList<InteriorEntitySetOption> GunStoreHooksEntitySets = Array.AsReadOnly(new[]
        {
            new InteriorEntitySetOption("GunStoreHooks")
        });

        private static readonly IReadOnlyList<InteriorEntitySetOption> GunClubHooksEntitySets = Array.AsReadOnly(new[]
        {
            new InteriorEntitySetOption("GunClubWallHooks")
        });

        private static readonly IReadOnlyList<string> LowEndApartmentDisabledEntitySets = Array.AsReadOnly(new[]
        {
            "Studio_Lo_Strip_A",
            "Studio_Lo_Strip_B",
            "Studio_Lo_Strip_C",
            "Studio_Lo_Booze_A",
            "Studio_Lo_Booze_B",
            "Studio_Lo_Booze_C",
            "Studio_Lo_Smoke_A",
            "Studio_Lo_Smoke_B",
            "Studio_Lo_Smoke_C"
        });

        // Reference: context/bob74_ipl/gta_online/house_low_1.lua (GTAOHouseLow1)
        // & context/InteriorsV-ScriptHookV/InteriorsV/source/utils/onlineteleports.cpp (LowEndApartments)
        // 4 curated Low-End Apartments (shared shell center: 261.4586, -998.8196, -99.00863) with deterministic atmosphere presets
        private static readonly InteriorSpec LowEndApartmentSpec = CreateLowEndApartment(
            id: LowEndApartmentId,
            name: "Low-End Apartment (Strawberry)",
            exteriorX: 292.53f,
            exteriorY: -1078.74f,
            exteriorZ: 29.40f,
            exteriorExitHeading: 270.0f);

        private static readonly InteriorSpec LowEndZancudoAvenue140Spec = CreateLowEndApartment(
            id: LowEndZancudoAvenue140Id,
            name: "140 Zancudo Avenue (Sandy Shores)",
            exteriorX: 1900.1719f,
            exteriorY: 3772.9207f,
            exteriorZ: 31.8744f,
            exteriorExitHeading: 210.0f,
            enabledAtmosphereSets: new[] { "Studio_Lo_Booze_A", "Studio_Lo_Booze_B", "Studio_Lo_Smoke_A", "Studio_Lo_Smoke_B" });

        private static readonly InteriorSpec LowEndGrapeseedAvenue1893Spec = CreateLowEndApartment(
            id: LowEndGrapeseedAvenue1893Id,
            name: "1893 Grapeseed Avenue",
            exteriorX: 1662.7830f,
            exteriorY: 4776.2407f,
            exteriorZ: 41.0076f,
            exteriorExitHeading: 280.0f,
            enabledAtmosphereSets: new[] { "Studio_Lo_Booze_A", "Studio_Lo_Smoke_A" });

        private static readonly InteriorSpec LowEndBlvdDelPerro1115Spec = CreateLowEndApartment(
            id: LowEndBlvdDelPerro1115Id,
            name: "1115 Boulevard Del Perro, Apt 18",
            exteriorX: -1606.642f,
            exteriorY: -432.2548f,
            exteriorZ: 39.4367f,
            exteriorExitHeading: 50.0f);

        private static readonly IReadOnlyList<string> MediumEndApartmentDisabledEntitySets = Array.AsReadOnly(new[]
        {
            "Apart_Mid_Strip_A",
            "Apart_Mid_Strip_B",
            "Apart_Mid_Strip_C",
            "Apart_Mid_Booze_A",
            "Apart_Mid_Booze_B",
            "Apart_Mid_Booze_C",
            "Apart_Mid_Smoke_A",
            "Apart_Mid_Smoke_B",
            "Apart_Mid_Smoke_C"
        });

        private static readonly IReadOnlyList<string> HighEndApartmentDisabledEntitySets = Array.AsReadOnly(new[]
        {
            "Apart_Hi_Strip_A",
            "Apart_Hi_Strip_B",
            "Apart_Hi_Strip_C",
            "Apart_Hi_Booze_A",
            "Apart_Hi_Booze_B",
            "Apart_Hi_Booze_C",
            "Apart_Hi_Smokes_A",
            "Apart_Hi_Smokes_B",
            "Apart_Hi_Smokes_C"
        });

        // High-End exterior cull model hashes per building (verified from InteriorsV-ScriptHookV onlineteleports.cpp)
        private static readonly IReadOnlyList<int> EclipseTowersCullHashes = Array.AsReadOnly(new[]
        {
            1590383694,  // ss1_11_flats
            -1799920002, // ss1_11_ss1_emissive_a
            651180941,   // ss1_11_detail01b
            -1862254987, // ss1_11_Flats_LOD
            738827591,   // SS1_02_Building01_LOD
            287959306,   // SS1_LOD_01_02_08_09_10_11
            2064708988   // SS1_02_SLOD1
        });

        private static readonly IReadOnlyList<int> WeazelPlazaCullHashes = Array.AsReadOnly(new[]
        {
            1359069635, // bh1_09_bld_01
            41930611,   // bh1_09_ema
            -200410159  // prop_wall_light_12a
        });

        private static readonly IReadOnlyList<int> TinselTowersCullHashes = Array.AsReadOnly(new[]
        {
            -1426709080, // ss1_02_building01
            253211729,   // SS1_Emissive_SS1_02a_LOD
            -500045280   // ss1_02_ss1_emissive_ss1_02
        });

        private static readonly IReadOnlyList<int> IntegrityWayCullHashes = Array.AsReadOnly(new[]
        {
            -180177302,  // dt1_03_build1x
            -1825769292, // DT1_Emissive_DT1_03_b1
            -285026450   // dt1_03_dt1_Emissive_b1
        });

        private static readonly IReadOnlyList<int> DelPerroHeightsCullHashes = Array.AsReadOnly(new[]
        {
            -160801422, // sm_14_bld2
            -1969201018 // sm_14_emissive
        });

        // 4 curated Medium-End Apartments (shared shell center: 347.2686, -999.2955, -99.19622) with deterministic atmosphere presets
        private static readonly InteriorSpec MediumEndHangmanAve4Spec = CreateMediumEndApartment(
            MediumEndHangmanAve4Id, "4 Hangman Avenue (Vinewood Hills)", -1406.0433f, 526.8655f, 123.8362f, 90.0f);

        private static readonly InteriorSpec MediumEndProcopioDrive4401Spec = CreateMediumEndApartment(
            MediumEndProcopioDrive4401Id, "4401 Procopio Drive (Paleto Bay)", -302.4685f, 6327.2275f, 32.8920f, 40.0f);

        private static readonly InteriorSpec MediumEndSustanciaRoad12Spec = CreateMediumEndApartment(
            MediumEndSustanciaRoad12Id, "12 Sustancia Road (El Burro Heights)", 1342.2675f, -1578.931f, 54.0533f, 210.0f,
            enabledAtmosphereSets: new[] { "Apart_Mid_Booze_A", "Apart_Mid_Booze_B", "Apart_Mid_Smoke_A", "Apart_Mid_Smoke_B" });

        private static readonly InteriorSpec MediumEndDreamTowerApt15Spec = CreateMediumEndApartment(
            MediumEndDreamTowerApt15Id, "Dream Tower, Apt 15 (Vespucci)", -762.9729f, -753.7900f, 27.8736f, 270.0f,
            enabledAtmosphereSets: new[] { "Apart_Mid_Booze_A" });

        // 5 curated High-End Classic Apartments (1 flagship unit per iconic tower, real building interiors + exterior culling)
        private static readonly InteriorSpec HighEndEclipseTowersApt31Spec = CreateHighEndApartment(
            HighEndEclipseTowersApt31Id, "Eclipse Towers, Apt 31",
            EclipseTowersSharedEntryPosition, 180.0f,
            new InteriorPoint3(-797.5f, 335.31f, 207.29f),
            new InteriorPoint3(-774.1730f, 333.5828f, 207.6216f), 0.0f,
            EclipseTowersCullHashes, showBlip: true,
            buildingId: BuildingEclipseTowersId, buildingName: BuildingEclipseTowersName);

        private static readonly InteriorSpec HighEndWeazelPlazaApt101Spec = CreateHighEndApartment(
            HighEndWeazelPlazaApt101Id, "Weazel Plaza, Apt 101",
            new InteriorPoint3(-916.5256f, -450.6372f, 39.5999f), 115.0f,
            new InteriorPoint3(-889.31f, -450.9f, 126.21f),
            new InteriorPoint3(-906.4988f, -455.8776f, 126.5245f), 210.0f,
            WeazelPlazaCullHashes, showBlip: true);

        private static readonly InteriorSpec HighEndTinselTowersApt29Spec = CreateHighEndApartment(
            HighEndTinselTowersApt29Id, "Tinsel Towers, Apt 29",
            new InteriorPoint3(-616.9627f, 37.4050f, 43.5870f), 180.0f,
            new InteriorPoint3(-586.9371f, 46.5519f, 92.2204f),
            new InteriorPoint3(-604.9368f, 48.5689f, 93.6262f), 180.0f,
            TinselTowersCullHashes, showBlip: true);

        private static readonly InteriorSpec HighEndIntegrityWayApt35Spec = CreateHighEndApartment(
            HighEndIntegrityWayApt35Id, "4 Integrity Way, Apt 35",
            new InteriorPoint3(-47.0121f, -584.5853f, 37.9580f), 70.0f,
            new InteriorPoint3(-15.0248f, -590.8832f, 98.8302f),
            new InteriorPoint3(-22.9808f, -608.2526f, 100.2329f), 250.0f,
            IntegrityWayCullHashes, showBlip: true);

        private static readonly InteriorSpec HighEndDelPerroHeightsApt20Spec = CreateHighEndApartment(
            HighEndDelPerroHeightsApt20Id, "Del Perro Heights, Apt 20",
            new InteriorPoint3(-1443.0387f, -545.7762f, 34.7418f), 210.0f,
            new InteriorPoint3(-1451.538f, -523.6300f, 68.5566f),
            new InteriorPoint3(-1451.538f, -523.6300f, 69.5566f), 40.0f,
            DelPerroHeightsCullHashes, showBlip: true);

        // 3 DLC Eclipse Towers Penthouse Suites (context/bob74_ipl/dlc_executive/apartment1..3.lua; requiresMpMap: true)
        // All 3 suites share the single Eclipse Towers main lobby entry point with Eclipse Towers, Apt 31.
        private static readonly InteriorSpec DlcPenthouseSuite1ModernSpec = CreateDlcPenthouseSuite(
            DlcPenthouseSuite1ModernId,
            "Eclipse Penthouse Suite 1 (Modern)",
            EclipseTowersSharedEntryPosition,
            180.0f,
            new InteriorPoint3(-787.7805f, 334.9232f, 215.8384f),
            new InteriorPoint3(-786.8663f, 315.7642f, 217.6385f),
            0.0f,
            activeIpl: "apa_v_mp_h_01_a",
            conflictingIpls: new[]
            {
                "apa_v_mp_h_02_a", "apa_v_mp_h_03_a", "apa_v_mp_h_04_a",
                "apa_v_mp_h_05_a", "apa_v_mp_h_06_a", "apa_v_mp_h_07_a", "apa_v_mp_h_08_a"
            },
            showBlip: true,
            stashPosition: new InteriorPoint3(-795.4100f, 326.5900f, 217.0400f),
            buildingId: BuildingEclipseTowersId,
            buildingName: BuildingEclipseTowersName);

        private static readonly InteriorSpec DlcPenthouseSuite2MonochromeSpec = CreateDlcPenthouseSuite(
            DlcPenthouseSuite2MonochromeId,
            "Eclipse Penthouse Suite 2 (Monochrome)",
            EclipseTowersSharedEntryPosition,
            180.0f,
            new InteriorPoint3(-773.2258f, 322.8252f, 194.8862f),
            new InteriorPoint3(-774.0675f, 342.0773f, 196.6864f),
            180.0f,
            activeIpl: "apa_v_mp_h_05_b",
            conflictingIpls: new[]
            {
                "apa_v_mp_h_01_b", "apa_v_mp_h_02_b", "apa_v_mp_h_03_b",
                "apa_v_mp_h_04_b", "apa_v_mp_h_06_b", "apa_v_mp_h_07_b", "apa_v_mp_h_08_b"
            },
            showBlip: true,
            stashPosition: new InteriorPoint3(-765.5963f, 331.1584f, 196.0878f),
            buildingId: BuildingEclipseTowersId,
            buildingName: BuildingEclipseTowersName);

        private static readonly InteriorSpec DlcPenthouseSuite3AquaSpec = CreateDlcPenthouseSuite(
            DlcPenthouseSuite3AquaId,
            "Eclipse Penthouse Suite 3 (Aqua)",
            EclipseTowersSharedEntryPosition,
            180.0f,
            new InteriorPoint3(-787.7805f, 334.9232f, 186.1134f),
            new InteriorPoint3(-787.0155f, 315.7071f, 187.9135f),
            0.0f,
            activeIpl: "apa_v_mp_h_08_c",
            conflictingIpls: new[]
            {
                "apa_v_mp_h_01_c", "apa_v_mp_h_02_c", "apa_v_mp_h_03_c",
                "apa_v_mp_h_04_c", "apa_v_mp_h_05_c", "apa_v_mp_h_06_c", "apa_v_mp_h_07_c"
            },
            showBlip: true,
            stashPosition: new InteriorPoint3(-795.4100f, 326.5900f, 187.3150f),
            buildingId: BuildingEclipseTowersId,
            buildingName: BuildingEclipseTowersName);

        // Distinct-layout unique & DLC properties (Motel, Stilt Houses, Executive Offices, Casino Penthouse)
        private static readonly InteriorSpec MotelHarmonySpec = new InteriorSpec(
            id: MotelHarmonyId,
            name: "The Motor Motel (Harmony)",
            entryMode: InteriorEntryMode.Teleport,
            exteriorEntryPosition: new InteriorPoint3(1121.4703f, 2641.7883f, 38.1487f),
            exteriorExitHeading: 0.0f,
            interiorPosition: new InteriorPoint3(152.2600f, -1004.4700f, -99.0000f),
            interiorSpawnPosition: new InteriorPoint3(151.3630f, -1007.6400f, -99.0000f),
            interiorSpawnHeading: 0.0f,
            interiorExitPosition: new InteriorPoint3(151.3630f, -1007.6400f, -99.0000f),
            requiredIpls: Array.AsReadOnly(new[] { "v_motel_mp" }),
            defaultEntitySets: Array.Empty<InteriorEntitySetOption>(),
            disabledEntitySets: Array.Empty<string>(),
            requiresMpMap: false,
            blipSprite: InteriorSpec.DefaultSafehouseBlipSprite,
            blipColor: 47,
            blipShortRange: true,
            interactRadiusMeters: 1.8f,
            removedIpls: Array.Empty<string>(),
            category: InteriorCategory.Safehouse,
            showBlip: true,
            stashPosition: new InteriorPoint3(151.35f, -1003.10f, -99.0000f),
            stashInteractRadiusMeters: 2.0f,
            stashMaxSlots: 20,
            stashMaxWeightKg: 50.0f,
            propertyTier: PropertyTier.Motel,
            propertyAccessMode: PropertyAccessMode.RentOnly,
            rentPrice: 500,
            rentDurationInGameDays: 3,
            buyPrice: 0);

        private static readonly InteriorSpec StiltHouseWildOats3655Spec = CreateStiltHouse(
            id: StiltHouseWildOats3655Id,
            name: "3655 Wild Oats Drive (Stilt House)",
            exteriorEntryPosition: new InteriorPoint3(-174.90f, 502.37f, 137.42f),
            exteriorExitHeading: 77.73f,
            interiorPosition: new InteriorPoint3(-169.286f, 486.4938f, 137.4436f),
            interiorSpawnAndExitPosition: new InteriorPoint3(-174.33f, 497.53f, 137.67f),
            interiorSpawnHeading: 190.77f,
            stashPosition: new InteriorPoint3(-169.286f, 486.4938f, 137.4436f));

        private static readonly InteriorSpec StiltHouseNorthConker2044Spec = CreateStiltHouse(
            id: StiltHouseNorthConker2044Id,
            name: "2044 North Conker Avenue (Stilt House)",
            exteriorEntryPosition: new InteriorPoint3(346.83f, 440.71f, 147.70f),
            exteriorExitHeading: 301.65f,
            interiorPosition: new InteriorPoint3(340.9412f, 437.1798f, 149.3925f),
            interiorSpawnAndExitPosition: new InteriorPoint3(341.75f, 437.58f, 149.39f),
            interiorSpawnHeading: 122.12f,
            stashPosition: new InteriorPoint3(338.20f, 435.00f, 149.3925f));

        private static readonly InteriorSpec DlcOfficeArcadiusRichSpec = CreateDlcExecutiveOffice(
            id: DlcOfficeArcadiusRichId,
            name: "Arcadius Business Centre (Executive Rich)",
            exteriorEntryPosition: new InteriorPoint3(-115.88f, -604.96f, 36.28f),
            exteriorExitHeading: 248.76f,
            interiorPosition: new InteriorPoint3(-141.1987f, -620.913f, 168.8205f),
            interiorSpawnAndExitPosition: new InteriorPoint3(-141.40f, -621.01f, 168.82f),
            interiorSpawnHeading: 275.04f,
            activeIpl: "ex_dt1_02_office_02b",
            conflictingIpls: new[]
            {
                "ex_dt1_02_office_01a", "ex_dt1_02_office_01b", "ex_dt1_02_office_01c",
                "ex_dt1_02_office_02a", "ex_dt1_02_office_02c",
                "ex_dt1_02_office_03a", "ex_dt1_02_office_03b", "ex_dt1_02_office_03c"
            },
            blipColor: 5,
            stashPosition: new InteriorPoint3(-137.50f, -626.00f, 168.8205f));

        private static readonly InteriorSpec DlcOfficeLombankPolishedSpec = CreateDlcExecutiveOffice(
            id: DlcOfficeLombankPolishedId,
            name: "Lombank West (Power Broker Polished)",
            exteriorEntryPosition: new InteriorPoint3(-1581.47f, -558.02f, 34.95f),
            exteriorExitHeading: 37.76f,
            interiorPosition: new InteriorPoint3(-1579.756f, -565.0661f, 108.523f),
            interiorSpawnAndExitPosition: new InteriorPoint3(-1579.30f, -564.77f, 108.52f),
            interiorSpawnHeading: 301.98f,
            activeIpl: "ex_sm_13_office_03c",
            conflictingIpls: new[]
            {
                "ex_sm_13_office_01a", "ex_sm_13_office_01b", "ex_sm_13_office_01c",
                "ex_sm_13_office_02a", "ex_sm_13_office_02b", "ex_sm_13_office_02c",
                "ex_sm_13_office_03a", "ex_sm_13_office_03b"
            },
            blipColor: 3,
            stashPosition: new InteriorPoint3(-1574.50f, -568.50f, 108.523f));

        private static readonly InteriorSpec DlcDiamondCasinoPenthouseSpec = new InteriorSpec(
            id: DlcDiamondCasinoPenthouseId,
            name: "Diamond Casino Master Penthouse",
            entryMode: InteriorEntryMode.Teleport,
            exteriorEntryPosition: new InteriorPoint3(935.80f, 46.88f, 81.10f),
            exteriorExitHeading: 133.58f,
            interiorPosition: new InteriorPoint3(976.636f, 70.295f, 115.164f),
            interiorSpawnPosition: new InteriorPoint3(969.82f, 63.10f, 112.56f),
            interiorSpawnHeading: 244.20f,
            interiorExitPosition: new InteriorPoint3(969.82f, 63.10f, 112.56f),
            requiredIpls: Array.AsReadOnly(new[] { "vw_casino_penthouse", "hei_dlc_windows_casino" }),
            defaultEntitySets: Array.AsReadOnly(new[]
            {
                new InteriorEntitySetOption("Set_Pent_Tint_Shell", tintIndex: 1),
                new InteriorEntitySetOption("Set_Pent_Pattern_01", tintIndex: 1),
                new InteriorEntitySetOption("Set_Pent_Spa_Bar_Open"),
                new InteriorEntitySetOption("Set_Pent_Media_Bar_Open"),
                new InteriorEntitySetOption("Set_Pent_Dealer_Open")
            }),
            disabledEntitySets: Array.AsReadOnly(new[]
            {
                "Set_Pent_Spa_Bar_Closed",
                "Set_Pent_Media_Bar_Closed",
                "Set_Pent_NoDealer",
                "Set_Pent_Clutter_01",
                "Set_Pent_Clutter_02",
                "Set_Pent_Clutter_03",
                "Set_Pent_Bar_Clutter",
                "Set_Pent_CINE_BLOCKER",
                "Set_Pent_SPA_BLOCKER",
                "Set_Pent_BAR_BLOCKER",
                "Set_Pent_OFFICE_BLOCKER",
                "Set_Pent_LOUNGE_BLOCKER",
                "Set_Pent_GUEST_BLOCKER"
            }),
            requiresMpMap: true,
            blipSprite: 679,
            blipColor: 27,
            blipShortRange: true,
            interactRadiusMeters: 1.8f,
            removedIpls: Array.Empty<string>(),
            category: InteriorCategory.Safehouse,
            showBlip: true,
            stashPosition: new InteriorPoint3(975.80f, 67.50f, 112.56f),
            stashInteractRadiusMeters: 2.4f,
            stashMaxSlots: 200,
            stashMaxWeightKg: 1000.0f,
            propertyTier: PropertyTier.CasinoPenthouse,
            propertyAccessMode: PropertyAccessMode.BuyOnly,
            rentPrice: 0,
            rentDurationInGameDays: 0,
            buyPrice: 950000);

        // Public / Walk-In interiors (Story Mode compatible; no global ON_ENTER_MP)
        private static readonly InteriorSpec SimeonDealershipSpec = CreatePublicWalkIn(
            id: SimeonDealershipId,
            name: "Premium Deluxe Motorsport",
            position: new InteriorPoint3(-44.0f, -1097.5f, 27.0f),
            requiredIpls: new[] { "shr_int", "shr_int_lod", "reh_simeonfix" },
            removedIpls: new[] { "fakeint", "fakeint_lod" },
            defaultEntitySets: new[]
            {
                new InteriorEntitySetOption("csr_beforeMission"),
                new InteriorEntitySetOption("shutter_open")
            },
            disabledEntitySets: new[]
            {
                "csr_inMission",
                "csr_afterMissionA",
                "csr_afterMissionB",
                "shutter_closed"
            },
            blipSprite: 225,
            blipColor: 5,
            showBlip: true,
            unlockedDoorSystemHashes: new[]
            {
                DoorHashDealershipSideL,
                DoorHashDealershipSideR,
                DoorHashDealershipFrontL,
                DoorHashDealershipFrontR,
                DoorHashArm2SimeonOffice
            });

        private static readonly InteriorSpec VangelicoJewelStoreSpec = CreatePublicWalkIn(
            id: VangelicoJewelStoreId,
            name: "Vangelico Jewel Store",
            position: new InteriorPoint3(-630.0f, -238.0f, 38.0f),
            requiredIpls: new[] { "post_hiest_unload", "post_hiest_unload_lod" },
            removedIpls: new[] { "jewel2fake", "jewel2fake_lod", "bh1_16_refurb" },
            blipSprite: 617,
            blipColor: 3,
            showBlip: true,
            unlockedDoorSystemHashes: new[]
            {
                DoorHashHeistJewelersL,
                DoorHashHeistJewelersR
            });

        private static readonly InteriorSpec FibLobbySpec = CreatePublicWalkIn(
            id: FibLobbyId,
            name: "FIB Headquarters Lobby",
            position: new InteriorPoint3(106.0f, -745.0f, 46.0f),
            requiredIpls: new[] { "fiblobby", "fiblobby_lod" },
            removedIpls: new[] { "fiblobbyfake", "fiblobbyfake_lod" },
            blipSprite: 475,
            blipColor: 3,
            showBlip: true,
            doorUnlockRadiusMeters: 90.0f,
            unlockedDoorSystemHashes: new[]
            {
                DoorHashFibFrontL,
                DoorHashFibFrontR
            },
            unlockedDoors: new[]
            {
                new InteriorDoorLockSpec(-2051651622, new InteriorPoint3(127.8489f, -760.4548f, 45.90111f)),
                new InteriorDoorLockSpec(-1225363909, new InteriorPoint3(134.9403f, -762.9027f, 44.75291f)),
                new InteriorDoorLockSpec(1219957182, new InteriorPoint3(137.7594f, -763.9288f, 44.75291f)),
                new InteriorDoorLockSpec(1219957182, new InteriorPoint3(139.1689f, -764.4418f, 44.75182f))
            });

        private static readonly InteriorSpec LifeinvaderLobbySpec = CreatePublicWalkIn(
            id: LifeinvaderLobbyId,
            name: "Lifeinvader Office",
            position: new InteriorPoint3(-1050.0f, -235.0f, 40.0f),
            requiredIpls: new[] { "facelobby", "facelobby_lod" },
            removedIpls: new[] { "facelobbyfake", "facelobbyfake_lod" },
            blipSprite: 475,
            blipColor: 1,
            showBlip: true,
            doorUnlockRadiusMeters: 90.0f,
            unlockedDoorSystemHashes: new[]
            {
                DoorHashLifeInvaderFrontL,
                DoorHashLifeInvaderFrontR,
                DoorHashLifeInvaderRearL,
                DoorHashLifeInvaderRearR,
                DoorHashLifeInvaderOfficeUp
            },
            unlockedDoors: new[]
            {
                new InteriorDoorLockSpec(969847031, new InteriorPoint3(-1057.767f, -237.484f, 43.021f)),
                new InteriorDoorLockSpec(969847031, new InteriorPoint3(-1063.842f, -240.6464f, 43.021f))
            });

        private static readonly InteriorSpec LesterFactorySpec = CreatePublicWalkIn(
            id: LesterFactoryId,
            name: "Lester's Garment Factory",
            position: new InteriorPoint3(717.0f, -975.0f, 25.0f),
            requiredIpls: new[] { "id2_14_during_door", "id2_14_during1", "id2_14_during1_lod" },
            removedIpls: new[]
            {
                "id2_14_pre_no_int",
                "id2_14_pre_no_int_lod",
                "id2_14_post_no_int",
                "id2_14_post_no_int_lod",
                "id2_14_during2"
            },
            disabledEntitySets: new[]
            {
                "V_53_Agency_Blueprint",
                "V_35_KitBag",
                "V_35_Fireman",
                "V_35_Body_Armour",
                "Jewel_Gasmasks",
                "v_53_agency _overalls"
            },
            blipSprite: 473,
            blipColor: 47,
            showBlip: true,
            unlockedDoorSystemHashes: new[]
            {
                DoorHashSweatshopL,
                DoorHashSweatshopR
            });

        private static readonly InteriorSpec CluckinBellFarmsSpec = CreatePublicWalkIn(
            id: CluckinBellFarmsId,
            name: "Cluckin' Bell Farms",
            position: new InteriorPoint3(-71.0f, 6266.0f, 32.0f),
            requiredIpls: new[]
            {
                "cs1_02_cf_onmission1",
                "cs1_02_cf_onmission1_lod",
                "cs1_02_cf_onmission2",
                "cs1_02_cf_onmission3",
                "cs1_02_cf_onmission3_lod",
                "cs1_02_cf_onmission4",
                "cs1_02_cf_onmission4_lod"
            },
            removedIpls: new[] { "cs1_02_cf_offmission", "cs1_02_cf_offmission_lod" },
            blipSprite: 473,
            blipColor: 5,
            showBlip: true,
            doorUnlockRadiusMeters: 120.0f,
            unlockedDoorSystemHashes: new[]
            {
                DoorHashChickenFactoryExtGate
            });

        private static readonly InteriorSpec ONeilRanchFarmhouseSpec = CreatePublicWalkIn(
            id: ONeilRanchFarmhouseId,
            name: "O'Neil Ranch Farmhouse",
            position: new InteriorPoint3(2445.0f, 4976.0f, 50.0f),
            requiredIpls: new[] { "farm", "farmint", "farm_lod", "farm_props", "des_farmhouse" },
            removedIpls: new[]
            {
                "farm_burnt",
                "farm_burnt_lod",
                "farm_burnt_props",
                "farmint_cap",
                "farmint_cap_lod",
                "des_farmhs_endimap"
            },
            blipSprite: 40,
            blipColor: 47,
            showBlip: true);

        private static readonly InteriorSpec LostMcSafehouseSpec = CreatePublicWalkIn(
            id: LostMcSafehouseId,
            name: "Lost MC Safehouse",
            position: new InteriorPoint3(984.1552f, -95.3662f, 74.50f),
            requiredIpls: new[] { "bkr_bi_hw1_13_int" },
            blipSprite: 492,
            blipColor: 1,
            showBlip: true,
            requiresMpMap: false);

        private static readonly InteriorSpec MaxRendaShopSpec = CreatePublicWalkIn(
            id: MaxRendaShopId,
            name: "Max Renda Shop",
            position: new InteriorPoint3(-585.8247f, -282.72f, 35.45475f),
            requiredIpls: new[] { "refit_unload", "refit_unload_lod" },
            removedIpls: new[] { "bh1_16_doors_shut" },
            showBlip: false);

        private static readonly InteriorSpec VanillaUnicornStripClubSpec = CreatePublicWalkIn(
            id: VanillaUnicornStripClubId,
            name: "Vanilla Unicorn Strip Club",
            position: new InteriorPoint3(127.0f, -1298.0f, 29.27f),
            disabledEntitySets: new[] { "V_19_Trevor_Mess" },
            showBlip: false,
            unlockedDoorSystemHashes: new[]
            {
                DoorHashStripClubFront,
                DoorHashStripClubRear
            });

        private static readonly IReadOnlyList<InteriorSpec> Specs = Array.AsReadOnly(new[]
        {
            // 4 curated Low-End Apartments (distinct clean/gritty atmospheres)
            LowEndApartmentSpec,
            LowEndZancudoAvenue140Spec,
            LowEndGrapeseedAvenue1893Spec,
            LowEndBlvdDelPerro1115Spec,
            // 4 curated Medium-End Apartments (distinct clean/chill/cluttered atmospheres)
            MediumEndHangmanAve4Spec,
            MediumEndProcopioDrive4401Spec,
            MediumEndSustanciaRoad12Spec,
            MediumEndDreamTowerApt15Spec,
            // 5 curated High-End Classic Apartments (1 flagship unit per iconic tower)
            HighEndEclipseTowersApt31Spec,
            HighEndWeazelPlazaApt101Spec,
            HighEndTinselTowersApt29Spec,
            HighEndIntegrityWayApt35Spec,
            HighEndDelPerroHeightsApt20Spec,
            // 3 DLC Eclipse Towers Penthouse Suites (fixed themes: Modern, Monochrome, Aqua)
            DlcPenthouseSuite1ModernSpec,
            DlcPenthouseSuite2MonochromeSpec,
            DlcPenthouseSuite3AquaSpec,
            // 6 Distinct-Layout Unique & DLC Properties
            MotelHarmonySpec,
            StiltHouseWildOats3655Spec,
            StiltHouseNorthConker2044Spec,
            DlcOfficeArcadiusRichSpec,
            DlcOfficeLombankPolishedSpec,
            DlcDiamondCasinoPenthouseSpec,
            SimeonDealershipSpec,
            VangelicoJewelStoreSpec,
            FibLobbySpec,
            LifeinvaderLobbySpec,
            LesterFactorySpec,
            CluckinBellFarmsSpec,
            ONeilRanchFarmhouseSpec,
            LostMcSafehouseSpec,
            MaxRendaShopSpec,
            VanillaUnicornStripClubSpec,
            // Ammu-Nation weapon display hooks (context/bob74_ipl/gtav/ammunations.lua)
            CreateAmmunationHooks("public_ammunation_hawick", "Ammu-Nation (Hawick)", 249.8f, -47.1f, 70.0f, isGunClub: false),
            CreateAmmunationHooks("public_ammunation_la_mesa", "Ammu-Nation (La Mesa)", 844.0f, -1031.5f, 28.2f, isGunClub: false),
            CreateAmmunationHooks("public_ammunation_little_seoul", "Ammu-Nation (Little Seoul)", -664.0f, -939.2f, 21.8f, isGunClub: false),
            CreateAmmunationHooks("public_ammunation_morningwood", "Ammu-Nation (Morningwood)", -1308.7f, -391.5f, 36.7f, isGunClub: false),
            CreateAmmunationHooks("public_ammunation_chumash", "Ammu-Nation (Chumash)", -3170.0f, 1085.0f, 20.8f, isGunClub: false),
            CreateAmmunationHooks("public_ammunation_great_chaparral", "Ammu-Nation (Great Chaparral)", -1116.0f, 2694.1f, 18.6f, isGunClub: false),
            CreateAmmunationHooks("public_ammunation_sandy_shores", "Ammu-Nation (Sandy Shores)", 1695.2f, 3756.0f, 34.7f, isGunClub: false),
            CreateAmmunationHooks("public_ammunation_paleto_bay", "Ammu-Nation (Paleto Bay)", -328.7f, 6079.0f, 31.5f, isGunClub: false),
            CreateAmmunationHooks("public_ammunation_tataviam", "Ammu-Nation (Tataviam Mountains)", 2569.8f, 297.8f, 108.7f, isGunClub: false),
            CreateAmmunationHooks("public_gunclub_pillbox", "Ammu-Nation Shooting Range (Pillbox)", 19.1f, -1110.0f, 29.8f, isGunClub: true),
            CreateAmmunationHooks("public_gunclub_cypress", "Ammu-Nation Shooting Range (Cypress Flats)", 811.0f, -2152.0f, 29.6f, isGunClub: true)
        });

        public static IReadOnlyList<InteriorSpec> All => Specs;

        public static InteriorSpec DefaultTestApartment => LowEndApartmentSpec;

        public static InteriorSpec FindById(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (int i = 0; i < Specs.Count; i++)
            {
                if (string.Equals(Specs[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Specs[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Safety-net lookup: finds the closest teleport interior whose interior bounds
        /// encompass the given world coordinates (used when a profile spawned inside an
        /// interior without a persisted <c>ActiveInteriorId</c>, e.g., after an abrupt crash).
        /// </summary>
        public static InteriorSpec FindTeleportInteriorContaining(
            float x,
            float y,
            float z,
            float maxHorizontalRadiusMeters = 28.0f,
            float maxVerticalDeltaMeters = 8.0f,
            IReadOnlyList<InteriorSpec> catalog = null)
        {
            IReadOnlyList<InteriorSpec> list = catalog ?? Specs;
            float maxHorizSq = maxHorizontalRadiusMeters * maxHorizontalRadiusMeters;
            InteriorSpec best = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < list.Count; i++)
            {
                InteriorSpec spec = list[i];
                if (spec == null || spec.EntryMode != InteriorEntryMode.Teleport || !spec.IsValid())
                {
                    continue;
                }

                float bestSpecDistSq = float.MaxValue;
                bool matched = false;

                // Check against both interior anchor and interior exit point.
                float dz1 = Math.Abs(z - spec.InteriorPosition.Z);
                if (dz1 <= maxVerticalDeltaMeters)
                {
                    float dx = x - spec.InteriorPosition.X;
                    float dy = y - spec.InteriorPosition.Y;
                    float horizSq = dx * dx + dy * dy;
                    if (horizSq <= maxHorizSq)
                    {
                        float dSq = horizSq + dz1 * dz1;
                        if (dSq < bestSpecDistSq)
                        {
                            bestSpecDistSq = dSq;
                            matched = true;
                        }
                    }
                }

                float dz2 = Math.Abs(z - spec.InteriorExitPosition.Z);
                if (dz2 <= maxVerticalDeltaMeters)
                {
                    float dx = x - spec.InteriorExitPosition.X;
                    float dy = y - spec.InteriorExitPosition.Y;
                    float horizSq = dx * dx + dy * dy;
                    if (horizSq <= maxHorizSq)
                    {
                        float dSq = horizSq + dz2 * dz2;
                        if (dSq < bestSpecDistSq)
                        {
                            bestSpecDistSq = dSq;
                            matched = true;
                        }
                    }
                }

                if (matched && bestSpecDistSq < bestDistSq)
                {
                    bestDistSq = bestSpecDistSq;
                    best = spec;
                }
            }

            return best;
        }

        public static IReadOnlyList<InteriorSpec> GetByEntryMode(InteriorEntryMode entryMode, IReadOnlyList<InteriorSpec> catalog = null)
        {
            IReadOnlyList<InteriorSpec> list = catalog ?? Specs;
            var matches = new List<InteriorSpec>();

            for (int i = 0; i < list.Count; i++)
            {
                InteriorSpec spec = list[i];
                if (spec != null && spec.IsValid() && spec.EntryMode == entryMode)
                {
                    matches.Add(spec);
                }
            }

            return matches;
        }

        public static IReadOnlyList<InteriorSpec> GetByCategory(InteriorCategory category, IReadOnlyList<InteriorSpec> catalog = null)
        {
            IReadOnlyList<InteriorSpec> list = catalog ?? Specs;
            var matches = new List<InteriorSpec>();

            for (int i = 0; i < list.Count; i++)
            {
                InteriorSpec spec = list[i];
                if (spec != null && spec.IsValid() && spec.Category == category)
                {
                    matches.Add(spec);
                }
            }

            return matches;
        }

        public static IReadOnlyList<InteriorSpec> GetManagedProperties(IReadOnlyList<InteriorSpec> catalog = null)
        {
            IReadOnlyList<InteriorSpec> list = catalog ?? Specs;
            var matches = new List<InteriorSpec>();

            for (int i = 0; i < list.Count; i++)
            {
                InteriorSpec spec = list[i];
                if (spec != null && spec.IsValid() && spec.IsManagedProperty)
                {
                    matches.Add(spec);
                }
            }

            return matches;
        }

        /// <summary>
        /// Finds the closest teleport-entry interior whose exterior door is within its interaction radius.
        /// </summary>
        public static InteriorSpec FindExteriorDoorInRange(float x, float y, float z, IReadOnlyList<InteriorSpec> catalog = null)
        {
            if (EvoVMath.IsNonFinite(x) || EvoVMath.IsNonFinite(y) || EvoVMath.IsNonFinite(z))
            {
                return null;
            }

            IReadOnlyList<InteriorSpec> list = catalog ?? Specs;
            InteriorSpec best = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < list.Count; i++)
            {
                InteriorSpec spec = list[i];
                if (spec == null || !spec.IsValid() || spec.EntryMode != InteriorEntryMode.Teleport)
                {
                    continue;
                }

                float radiusSq = spec.InteractRadiusMeters * spec.InteractRadiusMeters;
                float distSq = EvoVMath.DistanceSq(
                    x,
                    y,
                    z,
                    spec.ExteriorEntryPosition.X,
                    spec.ExteriorEntryPosition.Y,
                    spec.ExteriorEntryPosition.Z);

                if (distSq <= radiusSq && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = spec;
                }
            }

            return best;
        }

        /// <summary>
        /// Finds all teleport-entry interiors whose exterior door is within interaction radius
        /// at the closest matching building (supporting multi-unit buildings that share a single entry point).
        /// </summary>
        public static IReadOnlyList<InteriorSpec> FindExteriorDoorsInRange(float x, float y, float z, IReadOnlyList<InteriorSpec> catalog = null)
        {
            if (EvoVMath.IsNonFinite(x) || EvoVMath.IsNonFinite(y) || EvoVMath.IsNonFinite(z))
            {
                return Array.Empty<InteriorSpec>();
            }

            IReadOnlyList<InteriorSpec> list = catalog ?? Specs;
            InteriorSpec closest = null;
            float bestDistSq = float.MaxValue;
            var inRange = new List<InteriorSpec>();

            for (int i = 0; i < list.Count; i++)
            {
                InteriorSpec spec = list[i];
                if (spec == null || !spec.IsValid() || spec.EntryMode != InteriorEntryMode.Teleport)
                {
                    continue;
                }

                float radiusSq = spec.InteractRadiusMeters * spec.InteractRadiusMeters;
                float distSq = EvoVMath.DistanceSq(
                    x,
                    y,
                    z,
                    spec.ExteriorEntryPosition.X,
                    spec.ExteriorEntryPosition.Y,
                    spec.ExteriorEntryPosition.Z);

                if (distSq <= radiusSq)
                {
                    inRange.Add(spec);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        closest = spec;
                    }
                }
            }

            if (closest == null)
            {
                return Array.Empty<InteriorSpec>();
            }

            if (inRange.Count == 1)
            {
                return inRange.AsReadOnly();
            }

            string targetBuildingKey = closest.EffectiveBuildingKey;
            var sameBuilding = new List<InteriorSpec>(inRange.Count);
            for (int i = 0; i < inRange.Count; i++)
            {
                if (string.Equals(inRange[i].EffectiveBuildingKey, targetBuildingKey, StringComparison.OrdinalIgnoreCase))
                {
                    sameBuilding.Add(inRange[i]);
                }
            }

            return sameBuilding.AsReadOnly();
        }

        /// <summary>
        /// Returns true when the given position is within the active interior's exit interaction radius.
        /// </summary>
        public static bool IsWithinExitRange(InteriorSpec activeInterior, float x, float y, float z)
        {
            if (activeInterior == null ||
                !activeInterior.IsValid() ||
                activeInterior.EntryMode != InteriorEntryMode.Teleport ||
                EvoVMath.IsNonFinite(x) ||
                EvoVMath.IsNonFinite(y) ||
                EvoVMath.IsNonFinite(z))
            {
                return false;
            }

            float radiusSq = activeInterior.InteractRadiusMeters * activeInterior.InteractRadiusMeters;
            float distSq = EvoVMath.DistanceSq(
                x,
                y,
                z,
                activeInterior.InteriorExitPosition.X,
                activeInterior.InteriorExitPosition.Y,
                activeInterior.InteriorExitPosition.Z);

            return distSq <= radiusSq;
        }

        private static InteriorSpec CreateLowEndApartment(
            string id,
            string name,
            float exteriorX,
            float exteriorY,
            float exteriorZ,
            float exteriorExitHeading,
            string[] enabledAtmosphereSets = null)
        {
            return new InteriorSpec(
                id: id,
                name: name,
                entryMode: InteriorEntryMode.Teleport,
                exteriorEntryPosition: new InteriorPoint3(exteriorX, exteriorY, exteriorZ),
                exteriorExitHeading: exteriorExitHeading,
                interiorPosition: new InteriorPoint3(261.4586f, -998.8196f, -99.00863f),
                interiorSpawnPosition: new InteriorPoint3(265.307f, -1002.802f, -99.0086f),
                interiorSpawnHeading: 0.0f,
                interiorExitPosition: new InteriorPoint3(265.845f, -1007.152f, -100.50f),
                requiredIpls: Array.Empty<string>(),
                defaultEntitySets: BuildEntitySetOptions(enabledAtmosphereSets),
                disabledEntitySets: BuildDisabledEntitySets(LowEndApartmentDisabledEntitySets, enabledAtmosphereSets),
                requiresMpMap: false,
                blipSprite: InteriorSpec.DefaultSafehouseBlipSprite,
                blipColor: InteriorSpec.DefaultSafehouseBlipColor,
                blipShortRange: true,
                interactRadiusMeters: 1.8f,
                removedIpls: Array.Empty<string>(),
                category: InteriorCategory.Safehouse,
                showBlip: true,
                stashPosition: new InteriorPoint3(259.95f, -1003.65f, -99.0086f),
                stashInteractRadiusMeters: 2.2f,
                stashMaxSlots: 60,
                stashMaxWeightKg: 200.0f,
                propertyTier: PropertyTier.LowEnd,
                propertyAccessMode: PropertyAccessMode.RentOrBuy,
                rentPrice: 1200,
                rentDurationInGameDays: 7,
                buyPrice: 25000);
        }

        private static InteriorSpec CreateMediumEndApartment(
            string id,
            string name,
            float exteriorX,
            float exteriorY,
            float exteriorZ,
            float exteriorExitHeading,
            string[] enabledAtmosphereSets = null)
        {
            var spawnAndExit = new InteriorPoint3(346.5050f, -1002.471f, -99.2062f);
            return new InteriorSpec(
                id: id,
                name: name,
                entryMode: InteriorEntryMode.Teleport,
                exteriorEntryPosition: new InteriorPoint3(exteriorX, exteriorY, exteriorZ),
                exteriorExitHeading: exteriorExitHeading,
                interiorPosition: new InteriorPoint3(347.2686f, -999.2955f, -99.19622f),
                interiorSpawnPosition: spawnAndExit,
                interiorSpawnHeading: 0.0f,
                interiorExitPosition: spawnAndExit,
                requiredIpls: Array.Empty<string>(),
                defaultEntitySets: BuildEntitySetOptions(enabledAtmosphereSets),
                disabledEntitySets: BuildDisabledEntitySets(MediumEndApartmentDisabledEntitySets, enabledAtmosphereSets),
                requiresMpMap: false,
                blipSprite: InteriorSpec.DefaultSafehouseBlipSprite,
                blipColor: 3,
                blipShortRange: true,
                interactRadiusMeters: 1.8f,
                removedIpls: Array.Empty<string>(),
                category: InteriorCategory.Safehouse,
                showBlip: true,
                stashPosition: new InteriorPoint3(350.65f, -999.45f, -99.1962f),
                stashInteractRadiusMeters: 2.2f,
                stashMaxSlots: 90,
                stashMaxWeightKg: 350.0f,
                propertyTier: PropertyTier.MediumEnd,
                propertyAccessMode: PropertyAccessMode.RentOrBuy,
                rentPrice: 3000,
                rentDurationInGameDays: 7,
                buyPrice: 75000);
        }

        private static InteriorSpec CreateStiltHouse(
            string id,
            string name,
            InteriorPoint3 exteriorEntryPosition,
            float exteriorExitHeading,
            InteriorPoint3 interiorPosition,
            InteriorPoint3 interiorSpawnAndExitPosition,
            float interiorSpawnHeading,
            InteriorPoint3 stashPosition)
        {
            return new InteriorSpec(
                id: id,
                name: name,
                entryMode: InteriorEntryMode.Teleport,
                exteriorEntryPosition: exteriorEntryPosition,
                exteriorExitHeading: exteriorExitHeading,
                interiorPosition: interiorPosition,
                interiorSpawnPosition: interiorSpawnAndExitPosition,
                interiorSpawnHeading: interiorSpawnHeading,
                interiorExitPosition: interiorSpawnAndExitPosition,
                requiredIpls: Array.Empty<string>(),
                defaultEntitySets: Array.Empty<InteriorEntitySetOption>(),
                disabledEntitySets: HighEndApartmentDisabledEntitySets,
                requiresMpMap: false,
                blipSprite: InteriorSpec.DefaultSafehouseBlipSprite,
                blipColor: 2,
                blipShortRange: true,
                interactRadiusMeters: 1.8f,
                removedIpls: Array.Empty<string>(),
                category: InteriorCategory.Safehouse,
                showBlip: true,
                stashPosition: stashPosition,
                stashInteractRadiusMeters: 2.2f,
                stashMaxSlots: 130,
                stashMaxWeightKg: 550.0f,
                propertyTier: PropertyTier.StiltHouse,
                propertyAccessMode: PropertyAccessMode.BuyOnly,
                rentPrice: 0,
                rentDurationInGameDays: 0,
                buyPrice: 300000);
        }

        private static InteriorSpec CreateDlcExecutiveOffice(
            string id,
            string name,
            InteriorPoint3 exteriorEntryPosition,
            float exteriorExitHeading,
            InteriorPoint3 interiorPosition,
            InteriorPoint3 interiorSpawnAndExitPosition,
            float interiorSpawnHeading,
            string activeIpl,
            string[] conflictingIpls,
            int blipColor,
            InteriorPoint3 stashPosition)
        {
            return new InteriorSpec(
                id: id,
                name: name,
                entryMode: InteriorEntryMode.Teleport,
                exteriorEntryPosition: exteriorEntryPosition,
                exteriorExitHeading: exteriorExitHeading,
                interiorPosition: interiorPosition,
                interiorSpawnPosition: interiorSpawnAndExitPosition,
                interiorSpawnHeading: interiorSpawnHeading,
                interiorExitPosition: interiorSpawnAndExitPosition,
                requiredIpls: Array.AsReadOnly(new[] { activeIpl }),
                defaultEntitySets: Array.Empty<InteriorEntitySetOption>(),
                disabledEntitySets: Array.Empty<string>(),
                requiresMpMap: true,
                blipSprite: 475,
                blipColor: blipColor,
                blipShortRange: true,
                interactRadiusMeters: 1.8f,
                removedIpls: Array.AsReadOnly(conflictingIpls),
                category: InteriorCategory.Safehouse,
                showBlip: true,
                stashPosition: stashPosition,
                stashInteractRadiusMeters: 2.4f,
                stashMaxSlots: 100,
                stashMaxWeightKg: 450.0f,
                propertyTier: PropertyTier.ExecutiveOffice,
                propertyAccessMode: PropertyAccessMode.BuyOnly,
                rentPrice: 0,
                rentDurationInGameDays: 0,
                buyPrice: 550000);
        }

        private static IReadOnlyList<InteriorEntitySetOption> BuildEntitySetOptions(string[] enabledSets)
        {
            if (enabledSets == null || enabledSets.Length == 0)
            {
                return Array.Empty<InteriorEntitySetOption>();
            }

            var options = new InteriorEntitySetOption[enabledSets.Length];
            for (int i = 0; i < enabledSets.Length; i++)
            {
                options[i] = new InteriorEntitySetOption(enabledSets[i]);
            }

            return Array.AsReadOnly(options);
        }

        private static IReadOnlyList<string> BuildDisabledEntitySets(IReadOnlyList<string> allSets, string[] enabledSets)
        {
            if (enabledSets == null || enabledSets.Length == 0)
            {
                return allSets;
            }

            var enabledLookup = new HashSet<string>(enabledSets, StringComparer.OrdinalIgnoreCase);
            var disabled = new List<string>(allSets.Count);
            for (int i = 0; i < allSets.Count; i++)
            {
                if (!enabledLookup.Contains(allSets[i]))
                {
                    disabled.Add(allSets[i]);
                }
            }

            return disabled.AsReadOnly();
        }

        private static InteriorSpec CreateHighEndApartment(
            string id,
            string name,
            InteriorPoint3 exteriorEntryPosition,
            float exteriorExitHeading,
            InteriorPoint3 interiorPosition,
            InteriorPoint3 interiorSpawnAndExitPosition,
            float interiorSpawnHeading,
            IReadOnlyList<int> exteriorCullModelHashes,
            bool showBlip,
            string buildingId = null,
            string buildingName = null)
        {
            float distFromExit = interiorPosition.DistanceTo(interiorSpawnAndExitPosition);
            InteriorPoint3 stashPos = distFromExit >= 2.5f
                ? new InteriorPoint3(interiorPosition.X, interiorPosition.Y, interiorSpawnAndExitPosition.Z)
                : new InteriorPoint3(
                    interiorSpawnAndExitPosition.X + 2.8f,
                    interiorSpawnAndExitPosition.Y + 2.0f,
                    interiorSpawnAndExitPosition.Z);

            return new InteriorSpec(
                id: id,
                name: name,
                entryMode: InteriorEntryMode.Teleport,
                exteriorEntryPosition: exteriorEntryPosition,
                exteriorExitHeading: exteriorExitHeading,
                interiorPosition: interiorPosition,
                interiorSpawnPosition: interiorSpawnAndExitPosition,
                interiorSpawnHeading: interiorSpawnHeading,
                interiorExitPosition: interiorSpawnAndExitPosition,
                requiredIpls: Array.Empty<string>(),
                defaultEntitySets: Array.Empty<InteriorEntitySetOption>(),
                disabledEntitySets: HighEndApartmentDisabledEntitySets,
                requiresMpMap: false,
                blipSprite: InteriorSpec.DefaultSafehouseBlipSprite,
                blipColor: 5,
                blipShortRange: true,
                interactRadiusMeters: 1.5f,
                removedIpls: Array.Empty<string>(),
                category: InteriorCategory.Safehouse,
                showBlip: showBlip,
                stashPosition: stashPos,
                stashInteractRadiusMeters: 2.4f,
                stashMaxSlots: 120,
                stashMaxWeightKg: 500.0f,
                exteriorCullModelHashes: exteriorCullModelHashes,
                disableOcclusionWhenInside: true,
                propertyTier: PropertyTier.HighEndClassic,
                propertyAccessMode: PropertyAccessMode.BuyOnly,
                rentPrice: 0,
                rentDurationInGameDays: 0,
                buyPrice: 220000,
                buildingId: buildingId,
                buildingName: buildingName);
        }

        private static InteriorSpec CreateDlcPenthouseSuite(
            string id,
            string name,
            InteriorPoint3 exteriorEntryPosition,
            float exteriorExitHeading,
            InteriorPoint3 interiorPosition,
            InteriorPoint3 interiorSpawnAndExitPosition,
            float interiorSpawnHeading,
            string activeIpl,
            string[] conflictingIpls,
            bool showBlip,
            InteriorPoint3? stashPosition = null,
            string buildingId = null,
            string buildingName = null)
        {
            return new InteriorSpec(
                id: id,
                name: name,
                entryMode: InteriorEntryMode.Teleport,
                exteriorEntryPosition: exteriorEntryPosition,
                exteriorExitHeading: exteriorExitHeading,
                interiorPosition: interiorPosition,
                interiorSpawnPosition: interiorSpawnAndExitPosition,
                interiorSpawnHeading: interiorSpawnHeading,
                interiorExitPosition: interiorSpawnAndExitPosition,
                requiredIpls: Array.AsReadOnly(new[] { activeIpl }),
                defaultEntitySets: Array.Empty<InteriorEntitySetOption>(),
                disabledEntitySets: HighEndApartmentDisabledEntitySets,
                requiresMpMap: true,
                blipSprite: InteriorSpec.DefaultSafehouseBlipSprite,
                blipColor: 27,
                blipShortRange: true,
                interactRadiusMeters: 1.5f,
                removedIpls: Array.AsReadOnly(conflictingIpls),
                category: InteriorCategory.Safehouse,
                showBlip: showBlip,
                stashPosition: stashPosition ?? interiorPosition,
                stashInteractRadiusMeters: 2.4f,
                stashMaxSlots: 160,
                stashMaxWeightKg: 700.0f,
                exteriorCullModelHashes: EclipseTowersCullHashes,
                disableOcclusionWhenInside: true,
                propertyTier: PropertyTier.DlcPenthouse,
                propertyAccessMode: PropertyAccessMode.BuyOnly,
                rentPrice: 0,
                rentDurationInGameDays: 0,
                buyPrice: 450000,
                buildingId: buildingId,
                buildingName: buildingName);
        }

        private static InteriorSpec CreatePublicWalkIn(
            string id,
            string name,
            InteriorPoint3 position,
            string[] requiredIpls = null,
            string[] removedIpls = null,
            InteriorEntitySetOption[] defaultEntitySets = null,
            string[] disabledEntitySets = null,
            int blipSprite = InteriorSpec.DefaultSafehouseBlipSprite,
            int blipColor = 0,
            bool showBlip = false,
            bool requiresMpMap = false,
            float walkInActivationRadiusMeters = InteriorSpec.DefaultWalkInActivationRadiusMeters,
            float doorUnlockRadiusMeters = InteriorSpec.DefaultDoorUnlockRadiusMeters,
            int[] unlockedDoorSystemHashes = null,
            InteriorDoorLockSpec[] unlockedDoors = null)
        {
            return new InteriorSpec(
                id: id,
                name: name,
                entryMode: InteriorEntryMode.WalkIn,
                exteriorEntryPosition: position,
                exteriorExitHeading: 0.0f,
                interiorPosition: position,
                interiorSpawnPosition: position,
                interiorSpawnHeading: 0.0f,
                interiorExitPosition: position,
                requiredIpls: requiredIpls != null ? Array.AsReadOnly(requiredIpls) : Array.Empty<string>(),
                defaultEntitySets: defaultEntitySets != null ? Array.AsReadOnly(defaultEntitySets) : Array.Empty<InteriorEntitySetOption>(),
                disabledEntitySets: disabledEntitySets != null ? Array.AsReadOnly(disabledEntitySets) : Array.Empty<string>(),
                requiresMpMap: requiresMpMap,
                blipSprite: blipSprite,
                blipColor: blipColor,
                blipShortRange: true,
                interactRadiusMeters: InteriorSpec.DefaultInteractRadiusMeters,
                removedIpls: removedIpls != null ? Array.AsReadOnly(removedIpls) : Array.Empty<string>(),
                category: InteriorCategory.Public,
                showBlip: showBlip,
                walkInActivationRadiusMeters: walkInActivationRadiusMeters,
                doorUnlockRadiusMeters: doorUnlockRadiusMeters,
                unlockedDoorSystemHashes: unlockedDoorSystemHashes != null ? Array.AsReadOnly(unlockedDoorSystemHashes) : Array.Empty<int>(),
                unlockedDoors: unlockedDoors != null ? Array.AsReadOnly(unlockedDoors) : Array.Empty<InteriorDoorLockSpec>());
        }

        private static InteriorSpec CreateAmmunationHooks(string id, string name, float x, float y, float z, bool isGunClub)
        {
            var pos = new InteriorPoint3(x, y, z);
            return new InteriorSpec(
                id: id,
                name: name,
                entryMode: InteriorEntryMode.WalkIn,
                exteriorEntryPosition: pos,
                exteriorExitHeading: 0.0f,
                interiorPosition: pos,
                interiorSpawnPosition: pos,
                interiorSpawnHeading: 0.0f,
                interiorExitPosition: pos,
                requiredIpls: Array.Empty<string>(),
                defaultEntitySets: isGunClub ? GunClubHooksEntitySets : GunStoreHooksEntitySets,
                disabledEntitySets: Array.Empty<string>(),
                requiresMpMap: false,
                blipSprite: 110,
                blipColor: 0,
                blipShortRange: true,
                interactRadiusMeters: InteriorSpec.DefaultInteractRadiusMeters,
                removedIpls: Array.Empty<string>(),
                category: InteriorCategory.Public,
                showBlip: false,
                walkInActivationRadiusMeters: 80.0f);
        }
    }
}
