using System;
using System.Collections.Generic;
using EvoV.Interiors;
using Xunit;

namespace EvoV.Tests.Interiors
{
    public class InteriorSystemTests
    {
        [Fact]
        public void InteriorCatalog_ContainsValidLowEndApartmentTestEntry()
        {
            Assert.NotEmpty(InteriorCatalog.All);

            InteriorSpec apt = InteriorCatalog.FindById(InteriorCatalog.LowEndApartmentId);
            Assert.NotNull(apt);
            Assert.Same(InteriorCatalog.DefaultTestApartment, apt);
            Assert.True(apt.IsValid());
            Assert.Equal(InteriorEntryMode.Teleport, apt.EntryMode);
            Assert.Equal(InteriorCategory.Safehouse, apt.Category);
            Assert.Equal(261.4586f, apt.InteriorPosition.X, 3);
            Assert.Equal(-998.8196f, apt.InteriorPosition.Y, 3);
            Assert.Equal(-99.00863f, apt.InteriorPosition.Z, 3);
            Assert.NotEmpty(apt.DisabledEntitySets);
            Assert.Contains("Studio_Lo_Strip_A", apt.DisabledEntitySets);
            Assert.Contains("Studio_Lo_Booze_A", apt.DisabledEntitySets);
            Assert.Contains("Studio_Lo_Smoke_A", apt.DisabledEntitySets);
        }

        [Fact]
        public void InteriorCatalog_ContainsCuratedLowEndApartmentsWithAtmospherePresetsAndStashes()
        {
            string[] expectedIds =
            {
                InteriorCatalog.LowEndApartmentId,
                InteriorCatalog.LowEndZancudoAvenue140Id,
                InteriorCatalog.LowEndGrapeseedAvenue1893Id,
                InteriorCatalog.LowEndBlvdDelPerro1115Id
            };

            Assert.Equal(4, expectedIds.Length);

            foreach (string id in expectedIds)
            {
                InteriorSpec spec = InteriorCatalog.FindById(id);
                Assert.NotNull(spec);
                Assert.True(spec.IsValid(), $"Low-end apartment '{id}' should be valid.");
                Assert.Equal(InteriorEntryMode.Teleport, spec.EntryMode);
                Assert.Equal(InteriorCategory.Safehouse, spec.Category);
                Assert.True(spec.ShowBlip);
                Assert.True(spec.HasStash, $"Low-end apartment '{id}' should have a stash.");
                Assert.Equal(60, spec.StashMaxSlots);
                Assert.Equal(200.0f, spec.StashMaxWeightKg, 1);

                // Ensure enabled atmosphere sets never overlap with disabled sets
                foreach (InteriorEntitySetOption enabled in spec.DefaultEntitySets)
                {
                    Assert.DoesNotContain(enabled.Name, spec.DisabledEntitySets);
                }

                InteriorSpec matchedDoor = InteriorCatalog.FindExteriorDoorInRange(
                    spec.ExteriorEntryPosition.X,
                    spec.ExteriorEntryPosition.Y,
                    spec.ExteriorEntryPosition.Z);
                Assert.Same(spec, matchedDoor);
            }

            // Verify deterministic atmosphere variations across Low-End addresses
            InteriorSpec zancudo = InteriorCatalog.FindById(InteriorCatalog.LowEndZancudoAvenue140Id);
            Assert.Contains(zancudo.DefaultEntitySets, e => e.Name == "Studio_Lo_Booze_A");
            Assert.Contains(zancudo.DefaultEntitySets, e => e.Name == "Studio_Lo_Smoke_A");
            Assert.Equal(5, zancudo.DisabledEntitySets.Count);

            InteriorSpec delPerro = InteriorCatalog.FindById(InteriorCatalog.LowEndBlvdDelPerro1115Id);
            Assert.Empty(delPerro.DefaultEntitySets);
            Assert.Equal(9, delPerro.DisabledEntitySets.Count);

            IReadOnlyList<InteriorSpec> safehouses = InteriorCatalog.GetByCategory(InteriorCategory.Safehouse);
            Assert.Equal(22, safehouses.Count); // 4 Low + 4 Mid + 5 High + 3 DLC Suites + 1 Motel + 2 Stilt + 2 Offices + 1 Casino Penthouse

            IReadOnlyList<InteriorSpec> teleports = InteriorCatalog.GetByEntryMode(InteriorEntryMode.Teleport);
            Assert.Equal(22, teleports.Count);
        }

        [Fact]
        public void InteriorCatalog_ContainsThreeDlcPenthouseSuitesWithMpMapAndThemeIpls()
        {
            var suites = new[]
            {
                (Id: InteriorCatalog.DlcPenthouseSuite1ModernId, RequiredIpl: "apa_v_mp_h_01_a"),
                (Id: InteriorCatalog.DlcPenthouseSuite2MonochromeId, RequiredIpl: "apa_v_mp_h_05_b"),
                (Id: InteriorCatalog.DlcPenthouseSuite3AquaId, RequiredIpl: "apa_v_mp_h_08_c")
            };

            foreach (var suite in suites)
            {
                InteriorSpec spec = InteriorCatalog.FindById(suite.Id);
                Assert.NotNull(spec);
                Assert.True(spec.IsValid());
                Assert.Equal(InteriorEntryMode.Teleport, spec.EntryMode);
                Assert.Equal(InteriorCategory.Safehouse, spec.Category);
                Assert.Equal(InteriorCatalog.BuildingEclipseTowersId, spec.BuildingId);
                Assert.Equal(InteriorCatalog.BuildingEclipseTowersName, spec.BuildingName);
                Assert.True(spec.RequiresMpMap);
                Assert.True(spec.HasExteriorCulling);
                Assert.Contains(suite.RequiredIpl, spec.RequiredIpls);
                Assert.Equal(7, spec.RemovedIpls.Count);
                Assert.DoesNotContain(suite.RequiredIpl, spec.RemovedIpls);

                IReadOnlyList<InteriorSpec> matchedDoors = InteriorCatalog.FindExteriorDoorsInRange(
                    spec.ExteriorEntryPosition.X,
                    spec.ExteriorEntryPosition.Y,
                    spec.ExteriorEntryPosition.Z);
                Assert.Contains(matchedDoors, d => ReferenceEquals(d, spec));
            }

            IReadOnlyList<InteriorSpec> eclipseDoors = InteriorCatalog.FindExteriorDoorsInRange(
                InteriorCatalog.EclipseTowersSharedEntryPosition.X,
                InteriorCatalog.EclipseTowersSharedEntryPosition.Y,
                InteriorCatalog.EclipseTowersSharedEntryPosition.Z);
            Assert.Equal(4, eclipseDoors.Count);
            Assert.Contains(eclipseDoors, d => d.Id == InteriorCatalog.HighEndEclipseTowersApt31Id);
            Assert.Contains(eclipseDoors, d => d.Id == InteriorCatalog.DlcPenthouseSuite1ModernId);
            Assert.Contains(eclipseDoors, d => d.Id == InteriorCatalog.DlcPenthouseSuite2MonochromeId);
            Assert.Contains(eclipseDoors, d => d.Id == InteriorCatalog.DlcPenthouseSuite3AquaId);
        }

        [Fact]
        public void InteriorCatalog_ContainsCuratedMediumEndApartmentsWithAtmospherePresets()
        {
            string[] expectedIds =
            {
                InteriorCatalog.MediumEndHangmanAve4Id,
                InteriorCatalog.MediumEndProcopioDrive4401Id,
                InteriorCatalog.MediumEndSustanciaRoad12Id,
                InteriorCatalog.MediumEndDreamTowerApt15Id
            };

            Assert.Equal(4, expectedIds.Length);

            foreach (string id in expectedIds)
            {
                InteriorSpec spec = InteriorCatalog.FindById(id);
                Assert.NotNull(spec);
                Assert.True(spec.IsValid(), $"Medium-end apartment '{id}' should be valid.");
                Assert.Equal(InteriorEntryMode.Teleport, spec.EntryMode);
                Assert.Equal(InteriorCategory.Safehouse, spec.Category);
                Assert.True(spec.ShowBlip);
                Assert.False(spec.HasExteriorCulling);
                Assert.Equal(347.2686f, spec.InteriorPosition.X, 3);
                Assert.Equal(-999.2955f, spec.InteriorPosition.Y, 3);
                Assert.Equal(-99.19622f, spec.InteriorPosition.Z, 3);
                Assert.Contains("Apart_Mid_Strip_A", spec.DisabledEntitySets);

                foreach (InteriorEntitySetOption enabled in spec.DefaultEntitySets)
                {
                    Assert.DoesNotContain(enabled.Name, spec.DisabledEntitySets);
                }

                InteriorSpec matchedDoor = InteriorCatalog.FindExteriorDoorInRange(
                    spec.ExteriorEntryPosition.X,
                    spec.ExteriorEntryPosition.Y,
                    spec.ExteriorEntryPosition.Z);
                Assert.Same(spec, matchedDoor);
            }

            InteriorSpec sustancia = InteriorCatalog.FindById(InteriorCatalog.MediumEndSustanciaRoad12Id);
            Assert.Contains(sustancia.DefaultEntitySets, e => e.Name == "Apart_Mid_Booze_A");
            Assert.Contains(sustancia.DefaultEntitySets, e => e.Name == "Apart_Mid_Smoke_A");

            InteriorSpec paleto = InteriorCatalog.FindById(InteriorCatalog.MediumEndProcopioDrive4401Id);
            Assert.Empty(paleto.DefaultEntitySets);
            Assert.Equal(9, paleto.DisabledEntitySets.Count);
        }

        [Fact]
        public void InteriorCatalog_ContainsFiveCuratedHighEndFlagshipApartmentsWithCullingAndBlips()
        {
            string[] expectedIds =
            {
                InteriorCatalog.HighEndEclipseTowersApt31Id,
                InteriorCatalog.HighEndWeazelPlazaApt101Id,
                InteriorCatalog.HighEndTinselTowersApt29Id,
                InteriorCatalog.HighEndIntegrityWayApt35Id,
                InteriorCatalog.HighEndDelPerroHeightsApt20Id
            };

            Assert.Equal(5, expectedIds.Length);

            foreach (string id in expectedIds)
            {
                InteriorSpec spec = InteriorCatalog.FindById(id);
                Assert.NotNull(spec);
                Assert.True(spec.IsValid(), $"High-end apartment '{id}' should be valid.");
                Assert.Equal(InteriorEntryMode.Teleport, spec.EntryMode);
                Assert.Equal(InteriorCategory.Safehouse, spec.Category);
                Assert.True(spec.ShowBlip);
                Assert.True(spec.HasExteriorCulling, $"High-end apartment '{id}' must enable exterior culling.");
                Assert.True(spec.DisableOcclusionWhenInside);
                Assert.NotEmpty(spec.ExteriorCullModelHashes);
                Assert.Contains("Apart_Hi_Strip_A", spec.DisabledEntitySets);

                InteriorSpec matchedDoor = InteriorCatalog.FindExteriorDoorInRange(
                    spec.ExteriorEntryPosition.X,
                    spec.ExteriorEntryPosition.Y,
                    spec.ExteriorEntryPosition.Z);
                Assert.Same(spec, matchedDoor);
            }
        }

        [Fact]
        public void InteriorCatalog_ContainsDistinctLayoutUniqueAndDlcProperties()
        {
            // 1. The Motor Motel (Harmony)
            InteriorSpec motel = InteriorCatalog.FindById(InteriorCatalog.MotelHarmonyId);
            Assert.NotNull(motel);
            Assert.True(motel.IsValid());
            Assert.False(motel.RequiresMpMap);
            Assert.Contains("v_motel_mp", motel.RequiredIpls);
            Assert.Same(motel, InteriorCatalog.FindExteriorDoorInRange(
                motel.ExteriorEntryPosition.X, motel.ExteriorEntryPosition.Y, motel.ExteriorEntryPosition.Z));

            // 2. Two Vinewood Hills Stilt Houses
            foreach (string stiltId in new[] { InteriorCatalog.StiltHouseWildOats3655Id, InteriorCatalog.StiltHouseNorthConker2044Id })
            {
                InteriorSpec stilt = InteriorCatalog.FindById(stiltId);
                Assert.NotNull(stilt);
                Assert.True(stilt.IsValid());
                Assert.False(stilt.RequiresMpMap);
                Assert.Contains("Apart_Hi_Strip_A", stilt.DisabledEntitySets);
                Assert.Same(stilt, InteriorCatalog.FindExteriorDoorInRange(
                    stilt.ExteriorEntryPosition.X, stilt.ExteriorEntryPosition.Y, stilt.ExteriorEntryPosition.Z));
            }

            // 3. Two Executive Offices (fixed themes + conflicting IPLs removed)
            var offices = new[]
            {
                (Id: InteriorCatalog.DlcOfficeArcadiusRichId, ActiveIpl: "ex_dt1_02_office_02b"),
                (Id: InteriorCatalog.DlcOfficeLombankPolishedId, ActiveIpl: "ex_sm_13_office_03c")
            };
            foreach (var office in offices)
            {
                InteriorSpec spec = InteriorCatalog.FindById(office.Id);
                Assert.NotNull(spec);
                Assert.True(spec.IsValid());
                Assert.True(spec.RequiresMpMap);
                Assert.Contains(office.ActiveIpl, spec.RequiredIpls);
                Assert.Equal(8, spec.RemovedIpls.Count);
                Assert.DoesNotContain(office.ActiveIpl, spec.RemovedIpls);
                Assert.Same(spec, InteriorCatalog.FindExteriorDoorInRange(
                    spec.ExteriorEntryPosition.X, spec.ExteriorEntryPosition.Y, spec.ExteriorEntryPosition.Z));
            }

            // 4. Diamond Casino Master Penthouse
            InteriorSpec casino = InteriorCatalog.FindById(InteriorCatalog.DlcDiamondCasinoPenthouseId);
            Assert.NotNull(casino);
            Assert.True(casino.IsValid());
            Assert.True(casino.RequiresMpMap);
            Assert.Contains("vw_casino_penthouse", casino.RequiredIpls);
            Assert.Contains("hei_dlc_windows_casino", casino.RequiredIpls);
            Assert.Contains(casino.DefaultEntitySets, e => e.Name == "Set_Pent_Tint_Shell" && e.TintIndex == 1);
            Assert.Contains(casino.DefaultEntitySets, e => e.Name == "Set_Pent_Spa_Bar_Open");
            Assert.Contains("Set_Pent_SPA_BLOCKER", casino.DisabledEntitySets);
            Assert.Same(casino, InteriorCatalog.FindExteriorDoorInRange(
                casino.ExteriorEntryPosition.X, casino.ExteriorEntryPosition.Y, casino.ExteriorEntryPosition.Z));
        }

        [Fact]
        public void InteriorCatalog_AllEntriesAreValidWithUniqueIds()
        {
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (InteriorSpec spec in InteriorCatalog.All)
            {
                Assert.NotNull(spec);
                Assert.True(spec.IsValid(), $"Interior '{spec.Id}' should be valid.");
                Assert.True(seenIds.Add(spec.Id), $"Duplicate interior ID '{spec.Id}'.");
            }
        }

        [Fact]
        public void InteriorCatalog_ContainsAllPublicWalkInAndTeleportInteriors()
        {
            string[] expectedWalkInIds =
            {
                InteriorCatalog.SimeonDealershipId,
                InteriorCatalog.VangelicoJewelStoreId,
                InteriorCatalog.FibLobbyId,
                InteriorCatalog.LifeinvaderLobbyId,
                InteriorCatalog.LesterFactoryId,
                InteriorCatalog.CluckinBellFarmsId,
                InteriorCatalog.ONeilRanchFarmhouseId,
                InteriorCatalog.LostMcSafehouseId,
                InteriorCatalog.MaxRendaShopId,
                InteriorCatalog.VanillaUnicornStripClubId
            };

            foreach (string id in expectedWalkInIds)
            {
                InteriorSpec spec = InteriorCatalog.FindById(id);
                Assert.NotNull(spec);
                Assert.Equal(InteriorEntryMode.WalkIn, spec.EntryMode);
                Assert.Equal(InteriorCategory.Public, spec.Category);
                Assert.False(spec.RequiresMpMap, $"Walk-in interior '{id}' must not trigger global ON_ENTER_MP.");
                Assert.True(spec.HasIplRules || spec.HasEntitySetRules, $"Walk-in interior '{id}' must define IPL or entity-set rules.");
            }

            string[] expectedDoorSystemIds =
            {
                InteriorCatalog.SimeonDealershipId,
                InteriorCatalog.VangelicoJewelStoreId,
                InteriorCatalog.FibLobbyId,
                InteriorCatalog.LifeinvaderLobbyId,
                InteriorCatalog.LesterFactoryId,
                InteriorCatalog.CluckinBellFarmsId,
                InteriorCatalog.VanillaUnicornStripClubId
            };

            foreach (string id in expectedDoorSystemIds)
            {
                InteriorSpec spec = InteriorCatalog.FindById(id);
                Assert.NotNull(spec);
                Assert.NotEmpty(spec.UnlockedDoorSystemHashes);
                Assert.True(spec.HasDoorUnlockRules);
            }

            IReadOnlyList<InteriorSpec> walkIns = InteriorCatalog.GetByEntryMode(InteriorEntryMode.WalkIn);
            Assert.Equal(21, walkIns.Count); // 10 public walk-ins + 9 Ammu-Nation + 2 Gun Clubs

            IReadOnlyList<InteriorSpec> publicSpecs = InteriorCatalog.GetByCategory(InteriorCategory.Public);
            Assert.Equal(21, publicSpecs.Count); // 21 walk-ins
        }

        [Fact]
        public void InteriorCatalog_SimeonAndLester_DefineExpectedEntitySetRules()
        {
            InteriorSpec simeon = InteriorCatalog.FindById(InteriorCatalog.SimeonDealershipId);
            Assert.NotNull(simeon);
            Assert.Contains("shr_int", simeon.RequiredIpls);
            Assert.Contains(simeon.DefaultEntitySets, e => e.Name == "csr_beforeMission");
            Assert.Contains(simeon.DefaultEntitySets, e => e.Name == "shutter_open");
            Assert.Contains("shutter_closed", simeon.DisabledEntitySets);

            InteriorSpec lester = InteriorCatalog.FindById(InteriorCatalog.LesterFactoryId);
            Assert.NotNull(lester);
            Assert.Contains("id2_14_during_door", lester.RequiredIpls);
            Assert.Contains("id2_14_during1", lester.RequiredIpls);
            Assert.Contains("V_53_Agency_Blueprint", lester.DisabledEntitySets);
            Assert.Contains("v_53_agency _overalls", lester.DisabledEntitySets);
        }

        [Fact]
        public void InteriorCatalog_FindById_HandlesMissingAndCaseInsensitiveIds()
        {
            Assert.Null(InteriorCatalog.FindById(null));
            Assert.Null(InteriorCatalog.FindById("   "));
            Assert.Null(InteriorCatalog.FindById("non_existent_interior"));

            InteriorSpec found = InteriorCatalog.FindById(InteriorCatalog.LowEndApartmentId.ToUpperInvariant());
            Assert.NotNull(found);
            Assert.Equal(InteriorCatalog.LowEndApartmentId, found.Id);
        }

        [Fact]
        public void InteriorCatalog_DoorRangeChecks_MatchExteriorAndExitPointsAndIgnoreWalkIns()
        {
            InteriorSpec apt = InteriorCatalog.DefaultTestApartment;

            InteriorSpec nearExterior = InteriorCatalog.FindExteriorDoorInRange(
                apt.ExteriorEntryPosition.X + 0.5f,
                apt.ExteriorEntryPosition.Y,
                apt.ExteriorEntryPosition.Z);
            Assert.Same(apt, nearExterior);

            InteriorSpec farExterior = InteriorCatalog.FindExteriorDoorInRange(
                apt.ExteriorEntryPosition.X + 10f,
                apt.ExteriorEntryPosition.Y,
                apt.ExteriorEntryPosition.Z);
            Assert.Null(farExterior);

            // Standing directly on a Walk-In interior coordinate must not trigger teleport door prompt
            InteriorSpec simeon = InteriorCatalog.FindById(InteriorCatalog.SimeonDealershipId);
            Assert.Null(InteriorCatalog.FindExteriorDoorInRange(
                simeon.ExteriorEntryPosition.X,
                simeon.ExteriorEntryPosition.Y,
                simeon.ExteriorEntryPosition.Z));

            Assert.True(InteriorCatalog.IsWithinExitRange(
                apt,
                apt.InteriorExitPosition.X,
                apt.InteriorExitPosition.Y + 0.5f,
                apt.InteriorExitPosition.Z));

            Assert.False(InteriorCatalog.IsWithinExitRange(
                apt,
                apt.InteriorSpawnPosition.X,
                apt.InteriorSpawnPosition.Y,
                apt.InteriorSpawnPosition.Z));
        }

        [Fact]
        public void InteriorSpec_IsValid_RejectsEmptyMetadataOrNonFiniteCoordinates()
        {
            var validPoint = new InteriorPoint3(1f, 2f, 3f);
            var invalidPoint = new InteriorPoint3(float.NaN, 2f, 3f);

            var missingId = new InteriorSpec("", "Test", InteriorEntryMode.Teleport, validPoint, 0f, validPoint, validPoint, 0f, validPoint);
            var nanCoord = new InteriorSpec("test_id", "Test", InteriorEntryMode.Teleport, invalidPoint, 0f, validPoint, validPoint, 0f, validPoint);

            Assert.False(missingId.IsValid());
            Assert.False(nanCoord.IsValid());
        }

        [Fact]
        public void WalkInInteriorTracker_TracksIplsAndProximityEntitySetSyncWithHysteresis()
        {
            var tracker = new WalkInInteriorTracker();
            InteriorSpec simeon = InteriorCatalog.FindById(InteriorCatalog.SimeonDealershipId);
            Assert.NotNull(simeon);

            // IPL tracking
            Assert.False(tracker.IplsApplied);
            tracker.RecordIplRemoved("rc12b_default");
            tracker.RecordIplRequested("rc12b_hospitalinterior");
            tracker.MarkIplsApplied();
            Assert.True(tracker.IplsApplied);
            Assert.Contains("rc12b_default", tracker.RemovedIpls);
            Assert.Contains("rc12b_hospitalinterior", tracker.RequestedIpls);

            // Throttling
            Assert.True(tracker.ShouldRunProximitySync(1000));
            tracker.MarkProximitySyncRan(1000);
            Assert.False(tracker.ShouldRunProximitySync(1500));
            Assert.True(tracker.ShouldRunProximitySync(2000));

            // Inside radius -> needs apply until marked synced
            Assert.True(tracker.EvaluateProximityEntitySetSync(
                simeon,
                simeon.InteriorPosition.X + 10f,
                simeon.InteriorPosition.Y,
                simeon.InteriorPosition.Z,
                out bool within));
            Assert.True(within);
            Assert.True(tracker.NeedsEntitySetApply(simeon.Id, 7170));

            tracker.MarkEntitySetSynced(simeon.Id, 7170);
            Assert.False(tracker.NeedsEntitySetApply(simeon.Id, 7170));

            // Different interior handle -> needs re-apply
            Assert.True(tracker.NeedsEntitySetApply(simeon.Id, 7171));
            tracker.MarkEntitySetSynced(simeon.Id, 7170);

            // Slightly outside activation radius but within hysteresis -> keeps synced cache
            float hysteresisEdge = simeon.WalkInActivationRadiusMeters + 10f;
            Assert.False(tracker.EvaluateProximityEntitySetSync(
                simeon,
                simeon.InteriorPosition.X + hysteresisEdge,
                simeon.InteriorPosition.Y,
                simeon.InteriorPosition.Z,
                out within));
            Assert.False(within);
            Assert.False(tracker.NeedsEntitySetApply(simeon.Id, 7170));

            // Far outside activation radius + hysteresis -> clears cache so next visit re-syncs
            float farDistance = simeon.WalkInActivationRadiusMeters + WalkInInteriorTracker.ExitHysteresisMeters + 10f;
            Assert.False(tracker.EvaluateProximityEntitySetSync(
                simeon,
                simeon.InteriorPosition.X + farDistance,
                simeon.InteriorPosition.Y,
                simeon.InteriorPosition.Z,
                out within));
            Assert.True(tracker.NeedsEntitySetApply(simeon.Id, 7170));

            // Reset clears all state
            tracker.Reset();
            Assert.False(tracker.IplsApplied);
            Assert.Empty(tracker.RequestedIpls);
            Assert.Empty(tracker.RemovedIpls);
            Assert.Equal(0, tracker.SyncedEntitySetCount);
        }

        [Fact]
        public void WalkInInteriorTracker_DoorUnlockThrottlingAndRangeCheck_WorksAsExpected()
        {
            var tracker = new WalkInInteriorTracker();
            InteriorSpec simeon = InteriorCatalog.FindById(InteriorCatalog.SimeonDealershipId);
            InteriorSpec farmhouse = InteriorCatalog.FindById(InteriorCatalog.ONeilRanchFarmhouseId);
            Assert.NotNull(simeon);
            Assert.NotNull(farmhouse);

            Assert.True(tracker.ShouldRunDoorUnlock(1000));
            tracker.MarkDoorUnlockRan(1000);
            Assert.False(tracker.ShouldRunDoorUnlock(1500));
            Assert.True(tracker.ShouldRunDoorUnlock(1750));

            Assert.True(tracker.IsWithinDoorUnlockRange(
                simeon,
                simeon.InteriorPosition.X + 10f,
                simeon.InteriorPosition.Y,
                simeon.InteriorPosition.Z));

            Assert.False(tracker.IsWithinDoorUnlockRange(
                simeon,
                simeon.InteriorPosition.X + simeon.DoorUnlockRadiusMeters + 20f,
                simeon.InteriorPosition.Y,
                simeon.InteriorPosition.Z));

            // Interiors without door rules are excluded from door unlock sweep
            Assert.False(tracker.IsWithinDoorUnlockRange(
                farmhouse,
                farmhouse.InteriorPosition.X,
                farmhouse.InteriorPosition.Y,
                farmhouse.InteriorPosition.Z));

            // Verify critical fake/shut IPL removals from InteriorsV reference
            Assert.Contains("fakeint", simeon.RemovedIpls);
            Assert.Contains("fakeint_lod", simeon.RemovedIpls);
            Assert.Contains("facelobbyfake", InteriorCatalog.FindById(InteriorCatalog.LifeinvaderLobbyId).RemovedIpls);
            Assert.Contains("bh1_16_doors_shut", InteriorCatalog.FindById(InteriorCatalog.MaxRendaShopId).RemovedIpls);
        }

        [Fact]
        public void TransitionStateMachine_EnterAndExitFlow_CompletesCleanlyAndPreventsSpam()
        {
            var sm = new InteriorTransitionStateMachine();
            InteriorSpec apt = InteriorCatalog.DefaultTestApartment;

            Assert.False(sm.IsTransitioning);
            Assert.False(sm.IsInsideInterior);
            Assert.False(sm.TryBeginExit(1000));

            // Start entering
            Assert.True(sm.TryBeginEnter(apt, 1000));
            Assert.True(sm.IsTransitioning);
            Assert.Equal(InteriorTransitionPhase.FadingOut, sm.Phase);
            Assert.Equal(InteriorTransitionDirection.Entering, sm.Direction);

            // Spam prevented while transitioning
            Assert.False(sm.TryBeginEnter(apt, 1100));
            Assert.False(sm.TryBeginExit(1100));

            // Still fading out
            Assert.Equal(InteriorTransitionAction.None, sm.Step(1200, isScreenFadedOut: false, isScreenFadingIn: false, isTargetReady: false));
            Assert.Equal(InteriorTransitionPhase.FadingOut, sm.Phase);

            // Fade-out complete -> prepare & teleport
            Assert.Equal(InteriorTransitionAction.PrepareAndTeleportToInterior, sm.Step(1450, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: false));
            Assert.Equal(InteriorTransitionPhase.LoadingTarget, sm.Phase);

            // Waiting for interior/collision ready
            Assert.Equal(InteriorTransitionAction.PollTargetStreaming, sm.Step(1600, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: false));

            // Target ready -> finish load & fade in
            Assert.Equal(InteriorTransitionAction.FinishLoadAndFadeIn, sm.Step(1750, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: true));
            Assert.Equal(InteriorTransitionPhase.FadingIn, sm.Phase);
            Assert.Same(apt, sm.ActiveInterior);

            // Still fading in
            Assert.Equal(InteriorTransitionAction.None, sm.Step(1900, isScreenFadedOut: false, isScreenFadingIn: true, isTargetReady: true));

            // Fade in complete -> Idle
            Assert.Equal(InteriorTransitionAction.Completed, sm.Step(2200, isScreenFadedOut: false, isScreenFadingIn: false, isTargetReady: true));
            Assert.False(sm.IsTransitioning);
            Assert.True(sm.IsInsideInterior);

            // Cooldown prevents immediate re-trigger
            Assert.True(sm.IsInCooldown(2500));
            Assert.False(sm.TryBeginExit(2500));

            // After cooldown -> exit flow
            long exitStart = 2200 + InteriorTransitionStateMachine.TransitionCooldownMs;
            Assert.True(sm.TryBeginExit(exitStart));
            Assert.Equal(InteriorTransitionDirection.Exiting, sm.Direction);
            Assert.Equal(InteriorTransitionAction.TeleportToExterior, sm.Step(exitStart + 450, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: false));
            Assert.Equal(InteriorTransitionAction.FinishLoadAndFadeIn, sm.Step(exitStart + 600, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: true));
            Assert.Null(sm.ActiveInterior);
            Assert.Equal(InteriorTransitionAction.Completed, sm.Step(exitStart + 1050, isScreenFadedOut: false, isScreenFadingIn: false, isTargetReady: true));
            Assert.False(sm.IsInsideInterior);
        }

        [Fact]
        public void TransitionStateMachine_TimeoutsGuaranteeCompletionEvenIfFlagsNeverFlip()
        {
            var sm = new InteriorTransitionStateMachine();
            InteriorSpec apt = InteriorCatalog.DefaultTestApartment;

            Assert.True(sm.TryBeginEnter(apt, 1000));

            // Fade out timeout
            long t1 = 1000 + InteriorTransitionStateMachine.FadeOutTimeoutMs;
            Assert.Equal(InteriorTransitionAction.PrepareAndTeleportToInterior, sm.Step(t1, isScreenFadedOut: false, isScreenFadingIn: false, isTargetReady: false));

            // Enter load timeout
            long t2 = t1 + InteriorTransitionStateMachine.EnterLoadTimeoutMs;
            Assert.Equal(InteriorTransitionAction.FinishLoadAndFadeIn, sm.Step(t2, isScreenFadedOut: true, isScreenFadingIn: false, isTargetReady: false));

            // Fade in timeout
            long t3 = t2 + InteriorTransitionStateMachine.FadeInTimeoutMs;
            Assert.Equal(InteriorTransitionAction.Completed, sm.Step(t3, isScreenFadedOut: true, isScreenFadingIn: true, isTargetReady: false));
            Assert.Equal(InteriorTransitionPhase.Idle, sm.Phase);
        }

        [Fact]
        public void TransitionStateMachine_ForceAbort_SignalsFadeInRecoveryWhenStuckOrTransitioning()
        {
            var sm = new InteriorTransitionStateMachine();
            InteriorSpec apt = InteriorCatalog.DefaultTestApartment;

            // Idle and clear screen -> no fade-in recovery needed
            Assert.False(sm.ForceAbort(clearActiveInterior: false, isScreenFadedOut: false, isScreenFadingOut: false));

            // Transitioning -> must request recovery fade-in and reset to Idle
            Assert.True(sm.TryBeginEnter(apt, 1000));
            Assert.True(sm.ForceAbort(clearActiveInterior: true, isScreenFadedOut: false, isScreenFadingOut: true));
            Assert.Equal(InteriorTransitionPhase.Idle, sm.Phase);
            Assert.Null(sm.ActiveInterior);

            // Idle but screen faded out externally -> still signals recovery fade-in
            Assert.True(sm.ForceAbort(clearActiveInterior: false, isScreenFadedOut: true, isScreenFadingOut: false));
        }

        [Fact]
        public void TransitionStateMachine_RejectsWalkInModeForTeleportFlow()
        {
            var sm = new InteriorTransitionStateMachine();
            var pt = new InteriorPoint3(10f, 20f, 30f);
            var walkInSpec = new InteriorSpec("walkin_shop", "Walk-In Shop", InteriorEntryMode.WalkIn, pt, 0f, pt, pt, 0f, pt);

            Assert.False(sm.TryBeginEnter(walkInSpec, 1000));
            Assert.Equal(InteriorTransitionPhase.Idle, sm.Phase);
        }

        [Fact]
        public void TransitionStateMachine_TryRestoreInside_EnablesImmediateExitFlow()
        {
            var sm = new InteriorTransitionStateMachine();
            InteriorSpec penthouse = InteriorCatalog.FindById(InteriorCatalog.DlcPenthouseSuite1ModernId);
            Assert.NotNull(penthouse);

            Assert.True(sm.TryRestoreInside(penthouse));
            Assert.True(sm.IsInsideInterior);
            Assert.Equal(penthouse, sm.ActiveInterior);
            Assert.Equal(InteriorTransitionPhase.Idle, sm.Phase);

            // Exit transition must work right away after restoring inside state.
            Assert.True(sm.TryBeginExit(1000));
            Assert.Equal(InteriorTransitionDirection.Exiting, sm.Direction);

            // WalkIn specs must be rejected.
            var pt = new InteriorPoint3(10f, 20f, 30f);
            var walkInSpec = new InteriorSpec("walkin_shop", "Walk-In Shop", InteriorEntryMode.WalkIn, pt, 0f, pt, pt, 0f, pt);
            Assert.False(sm.TryRestoreInside(walkInSpec));
        }

        [Fact]
        public void Catalog_FindTeleportInteriorContaining_DetectsInteriorAndIgnoresOutdoors()
        {
            // Point inside Eclipse Penthouse Suite 1 (Modern) near stash
            InteriorSpec found = InteriorCatalog.FindTeleportInteriorContaining(-795.41f, 326.59f, 217.04f);
            Assert.NotNull(found);
            Assert.Equal(InteriorCatalog.DlcPenthouseSuite1ModernId, found.Id);

            // Street-level point outside Eclipse Towers should NOT match the penthouse interior
            InteriorSpec outdoors = InteriorCatalog.FindTeleportInteriorContaining(-768.20f, 312.88f, 85.70f);
            Assert.Null(outdoors);
        }

        [Fact]
        public void BuildingEntryEvaluator_EvaluatesZeroOneAndMultipleAccessibleUnits()
        {
            IReadOnlyList<InteriorSpec> eclipseDoors = InteriorCatalog.FindExteriorDoorsInRange(
                InteriorCatalog.EclipseTowersSharedEntryPosition.X,
                InteriorCatalog.EclipseTowersSharedEntryPosition.Y,
                InteriorCatalog.EclipseTowersSharedEntryPosition.Z);
            Assert.Equal(4, eclipseDoors.Count);

            // 0 accessible units -> Locked
            BuildingEntryDecision lockedDecision = InteriorBuildingEntryEvaluator.EvaluateEntry(
                eclipseDoors,
                _ => PropertyAccessStatus.Locked);
            Assert.Equal(BuildingEntryAction.Locked, lockedDecision.Action);
            Assert.Equal(InteriorCatalog.BuildingEclipseTowersName, lockedDecision.BuildingDisplayName);
            Assert.Empty(lockedDecision.AccessibleUnits);

            // 1 accessible unit -> DirectEnter without opening selector
            BuildingEntryDecision singleDecision = InteriorBuildingEntryEvaluator.EvaluateEntry(
                eclipseDoors,
                id => id == InteriorCatalog.DlcPenthouseSuite2MonochromeId
                    ? PropertyAccessStatus.Owned
                    : PropertyAccessStatus.Locked);
            Assert.Equal(BuildingEntryAction.DirectEnter, singleDecision.Action);
            Assert.NotNull(singleDecision.DirectTarget);
            Assert.Equal(InteriorCatalog.DlcPenthouseSuite2MonochromeId, singleDecision.DirectTarget.Id);
            Assert.Equal(PropertyAccessStatus.Owned, singleDecision.DirectTargetAccess);
            Assert.Single(singleDecision.AccessibleUnits);

            // 2+ accessible units (Owned + Rented + Viewing) -> OpenUnitSelector
            BuildingEntryDecision multiDecision = InteriorBuildingEntryEvaluator.EvaluateEntry(
                eclipseDoors,
                id =>
                {
                    if (id == InteriorCatalog.HighEndEclipseTowersApt31Id) return PropertyAccessStatus.Owned;
                    if (id == InteriorCatalog.DlcPenthouseSuite1ModernId) return PropertyAccessStatus.Rented;
                    if (id == InteriorCatalog.DlcPenthouseSuite3AquaId) return PropertyAccessStatus.Viewing;
                    return PropertyAccessStatus.Locked;
                });
            Assert.Equal(BuildingEntryAction.OpenUnitSelector, multiDecision.Action);
            Assert.Equal(InteriorCatalog.BuildingEclipseTowersName, multiDecision.BuildingDisplayName);
            Assert.Equal(3, multiDecision.AccessibleUnits.Count);
            Assert.Equal("MILIK", multiDecision.AccessibleUnits[0].AccessBadge);
            Assert.Equal("SEWA", multiDecision.AccessibleUnits[1].AccessBadge);
            Assert.Equal("SURVEI", multiDecision.AccessibleUnits[2].AccessBadge);
        }

        [Fact]
        public void BuildingEntryEvaluator_BuildExteriorBlips_ConsolidatesMultiUnitBuildingIntoSingleBlip()
        {
            IReadOnlyList<InteriorSpec> eclipseOnly = InteriorCatalog.FindExteriorDoorsInRange(
                InteriorCatalog.EclipseTowersSharedEntryPosition.X,
                InteriorCatalog.EclipseTowersSharedEntryPosition.Y,
                InteriorCatalog.EclipseTowersSharedEntryPosition.Z);

            // When 0 accessible -> 0 blips
            IReadOnlyList<BuildingBlipSpec> none = InteriorBuildingEntryEvaluator.BuildExteriorBlips(
                eclipseOnly,
                _ => PropertyAccessStatus.Locked);
            Assert.Empty(none);

            // When 1 accessible (Viewing) -> 1 blip with [Survei] prefix and Viewing color
            IReadOnlyList<BuildingBlipSpec> singleViewing = InteriorBuildingEntryEvaluator.BuildExteriorBlips(
                eclipseOnly,
                id => id == InteriorCatalog.DlcPenthouseSuite1ModernId
                    ? PropertyAccessStatus.Viewing
                    : PropertyAccessStatus.Locked);
            Assert.Single(singleViewing);
            Assert.StartsWith("[Survei] ", singleViewing[0].Label);
            Assert.Equal(InteriorBuildingEntryEvaluator.ViewingBlipColor, singleViewing[0].Color);
            Assert.False(singleViewing[0].ShortRange);

            // When 2 accessible in same building -> 1 consolidated building blip with unit count
            IReadOnlyList<BuildingBlipSpec> multiOwned = InteriorBuildingEntryEvaluator.BuildExteriorBlips(
                eclipseOnly,
                id => (id == InteriorCatalog.HighEndEclipseTowersApt31Id || id == InteriorCatalog.DlcPenthouseSuite2MonochromeId)
                    ? PropertyAccessStatus.Owned
                    : PropertyAccessStatus.Locked);
            Assert.Single(multiOwned);
            Assert.Contains(InteriorCatalog.BuildingEclipseTowersName, multiOwned[0].Label);
            Assert.Contains("2 Unit", multiOwned[0].Label);
        }
    }
}
