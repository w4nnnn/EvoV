using System;
using System.Collections.Generic;

namespace EvoV.Interiors
{
    /// <summary>
    /// Data-driven catalog of enterable interiors in EvoV (apartments, safehouses, public walk-ins, and future businesses).
    /// </summary>
    public static class InteriorCatalog
    {
        public const string LowEndApartmentId = "low_end_apartment_strawberry";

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

        // Reference: context/bob74_ipl/gta_online/house_low_1.lua (GTAOHouseLow1)
        // Interior center: (261.4586, -998.8196, -99.00863)
        // Exterior door: low-end apartment building in Strawberry / Mission Row near Legion Square.
        private static readonly InteriorSpec LowEndApartmentSpec = new InteriorSpec(
            id: LowEndApartmentId,
            name: "Low-End Apartment",
            entryMode: InteriorEntryMode.Teleport,
            exteriorEntryPosition: new InteriorPoint3(292.53f, -1078.74f, 29.40f),
            exteriorExitHeading: 270.0f,
            interiorPosition: new InteriorPoint3(261.4586f, -998.8196f, -99.00863f),
            interiorSpawnPosition: new InteriorPoint3(265.307f, -1002.802f, -99.0086f),
            interiorSpawnHeading: 0.0f,
            interiorExitPosition: new InteriorPoint3(265.845f, -1007.152f, -100.50f),
            requiredIpls: Array.Empty<string>(),
            defaultEntitySets: Array.Empty<InteriorEntitySetOption>(),
            disabledEntitySets: Array.AsReadOnly(new[]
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
            }),
            requiresMpMap: false,
            blipSprite: InteriorSpec.DefaultSafehouseBlipSprite,
            blipColor: InteriorSpec.DefaultSafehouseBlipColor,
            blipShortRange: true,
            interactRadiusMeters: 1.8f,
            removedIpls: Array.Empty<string>(),
            category: InteriorCategory.Safehouse,
            showBlip: true);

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
            LowEndApartmentSpec,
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
