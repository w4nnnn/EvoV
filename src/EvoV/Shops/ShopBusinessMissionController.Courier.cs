using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using GTA.Math;
using Alignment = GTA.UI.Alignment;
using Control = GTA.Control;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    internal sealed partial class ShopBusinessMissionController
    {
        private const string CourierVanModelName = "pony";
        private const string CourierDriverModelName = "s_m_m_postal_01";
        private const int CivilianPedType = 4;
        private const int BlipSpriteCourierVan = 477;
        private const int BlipColorCourierEnRoute = 3;   // Cyan/Blue
        private const int BlipColorCourierArrived = 2;   // Green

        private const float CourierSpawnMinDistMeters = 135f;
        private const float CourierSpawnMaxDistMeters = 185f;
        private const float CourierCruiseSpeedMps = 16.0f;
        private const float CourierEntrySpeedMps = 4.5f;
        private const float CourierApproachSpeedMps = 3.8f;
        private const float CourierReverseExitSpeedMps = 3.5f;
        private const int CourierDrivingStyleNormal = 786603;
        private const int CourierDrivingStyleAvoidJam = 786468;
        // StopBeforeVehicles(1) | StopBeforePeds(2) | AvoidVehicles(4) | AvoidEmptyVehicles(8) | AvoidPeds(16) | AvoidObjects(32) | ShortestPath(262144) | PreferNavmeshRoute(4194304)
        private const int CourierDrivingStyleCurbApproach = 4456511;
        // Same as curb approach + Reverse(1024) so the van backs straight out of tight alleys/lots to the entry point
        private const int CourierDrivingStyleReverseExit = CourierDrivingStyleCurbApproach | 1024;
        private const int TempActionBrake = 1;
        private const float CourierSlowdownStartRadiusMeters = 48.0f;
        private const float CourierPullOverStartRadiusMeters = 24.0f;
        private const float CourierEntryLineupRadiusMeters = 20.0f;
        private const float CourierEntryReachRadiusMeters = 4.5f;
        private const float CourierArriveRadiusMeters = 2.6f;
        private const float CourierHandoffRadiusMeters = 6.5f;
        private const float CourierDepartCleanupDistMeters = 90.0f;
        private const long CourierStallReissueMs = 6000L;
        private const long CourierPullOverSettleMs = 12000L;
        private const long CourierExitTimeoutMs = 5500L;
        private const long CourierDepartExitTimeoutMs = 11000L;
        private const long CourierDepartMaxMs = 35000L;
        private const long CourierSpawnTimeoutMs = 10000L;

        private ActiveCourierDelivery _courierDelivery;
        private uint _courierVanHash;
        private uint _courierDriverHash;
        private bool _courierModelsRequested;

        public ActiveCourierDelivery ActiveCourierDelivery => _courierDelivery;

        public bool HasActiveCourierDelivery =>
            _courierDelivery != null && _courierDelivery.Stage != ShopCourierDeliveryStage.Departing;

        public bool TryStartCourierRestockCart(
            ShopLocation store,
            ShopBusinessService service,
            IReadOnlyList<ShopItemStockEntry> orderedItems,
            int availableBank,
            Func<int, string, bool> debitBank,
            long nowMs,
            out string message,
            Func<string, ItemDef> resolveDef = null)
        {
            if (store == null || service == null)
            {
                message = "Toko tidak valid.";
                return false;
            }

            if (HasActiveCourierDelivery)
            {
                message = $"Kurir lain masih dalam pengiriman ke {_courierDelivery.StoreName}.";
                return false;
            }

            if (!service.TryChargeCourierRestockCart(
                store.Id,
                orderedItems,
                availableBank,
                debitBank,
                out int totalUnits,
                out int paidCost,
                out message,
                resolveDef))
            {
                return false;
            }

            // Release any previous departing van cleanly before dispatching a new courier
            if (_courierDelivery != null)
            {
                CleanupCourierDelivery();
            }

            var snapshot = new List<ShopItemStockEntry>(orderedItems.Count);
            for (int i = 0; i < orderedItems.Count; i++)
            {
                if (orderedItems[i] != null && orderedItems[i].Quantity > 0)
                {
                    snapshot.Add(new ShopItemStockEntry(orderedItems[i].ItemName, orderedItems[i].Quantity));
                }
            }

            Vector3 curbPos = ResolveStoreCurbDropoff(store, out float dropHeading, out bool hasEntry, out Vector3 entryPos);

            _courierDelivery = new ActiveCourierDelivery(
                store.Id,
                store.Name,
                snapshot,
                totalUnits,
                paidCost,
                curbPos.X,
                curbPos.Y,
                curbPos.Z,
                nowMs)
            {
                DropoffHeading = dropHeading,
                HasEntryWaypoint = hasEntry,
                EntryX = entryPos.X,
                EntryY = entryPos.Y,
                EntryZ = entryPos.Z
            };

            RequestCourierModels();

            EvoVToast.Post($"~g~EvoV: Kurir berangkat menuju {store.Name}! Tunggu di depan toko untuk serah terima.", false);
            _logger?.Info(ModuleName, $"Dispatched physical NPC courier for '{store.Id}' ({totalUnits} units, paid=${paidCost}).");
            return true;
        }

        private void RequestCourierModels()
        {
            if (_courierVanHash == 0)
            {
                _courierVanHash = EvoVNatives.GetHashKey(CourierVanModelName);
            }

            if (_courierDriverHash == 0)
            {
                _courierDriverHash = EvoVNatives.GetHashKey(CourierDriverModelName);
            }

            if (_courierVanHash != 0)
            {
                EvoVNatives.RequestModel(unchecked((int)_courierVanHash));
            }

            if (_courierDriverHash != 0)
            {
                EvoVNatives.RequestModel(unchecked((int)_courierDriverHash));
            }

            _courierModelsRequested = true;
        }

        private void ReleaseCourierModels()
        {
            if (!_courierModelsRequested)
            {
                return;
            }

            try
            {
                if (_courierVanHash != 0)
                {
                    EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_courierVanHash));
                }

                if (_courierDriverHash != 0)
                {
                    EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_courierDriverHash));
                }
            }
            catch
            {
                // Ignore model cleanup errors.
            }

            _courierModelsRequested = false;
        }

        private void UpdateCourierDelivery(
            long nowMs,
            Ped playerPed,
            Vector3 playerPos,
            ShopBusinessService service,
            Func<string, ShopLocation> findLocation,
            Action saveBusinessState,
            ref bool hasWorldPrompt)
        {
            if (_courierDelivery == null)
            {
                return;
            }

            ActiveCourierDelivery order = _courierDelivery;

            if (order.Stage == ShopCourierDeliveryStage.Spawning)
            {
                TrySpawnCourierUnit(order, nowMs, playerPos);
                return;
            }

            Vehicle van = order.VehicleHandle != 0 ? Entity.FromHandle(order.VehicleHandle) as Vehicle : null;
            Ped driver = order.DriverHandle != 0 ? Entity.FromHandle(order.DriverHandle) as Ped : null;

            if (order.Stage == ShopCourierDeliveryStage.Departing)
            {
                UpdateCourierDeparting(order, nowMs, playerPos, van, driver);
                return;
            }

            // Hardcore risk check: if van is destroyed/undriveable (while en route) or courier is killed, order fails & paid cost is forfeited.
            bool vanDead = van == null || !van.Exists() || van.IsDead
                || (order.Stage == ShopCourierDeliveryStage.EnRoute && !van.IsDriveable);
            if (vanDead)
            {
                FailCourierDelivery("van pengiriman hancur di jalan! Biaya tidak dikembalikan");
                return;
            }

            bool driverDead = driver == null || !driver.Exists() || driver.IsDead;
            if (driverDead)
            {
                FailCourierDelivery("kurir tewas sebelum serah terima! Biaya tidak dikembalikan");
                return;
            }

            // Abort if store is no longer managed
            if (!service.IsPlayerManaged(order.StoreId))
            {
                FailCourierDelivery("kontrak toko sudah berakhir");
                return;
            }

            Vector3 dropPos = new Vector3(order.DropoffX, order.DropoffY, order.DropoffZ);

            if (order.Stage == ShopCourierDeliveryStage.EnRoute)
            {
                Vector3 vanPos = van.Position;

                // Phase A (2-point stores): route along main road to the alley/lot entrance mouth first
                if (order.HasEntryWaypoint && !order.EntryReached)
                {
                    Vector3 entryPos = new Vector3(order.EntryX, order.EntryY, order.EntryZ);
                    float distToEntry = Vector3.Distance(vanPos, entryPos);
                    float distEntrySq = distToEntry * distToEntry;

                    if (distEntrySq + 4f < order.BestDistSq)
                    {
                        order.BestDistSq = distEntrySq;
                        order.LastProgressMs = nowMs;
                    }

                    // Gradual slowdown well ahead of the alley/lot entrance
                    if (!order.PullOverIssued
                        && distToEntry <= CourierSlowdownStartRadiusMeters
                        && distToEntry > CourierEntryLineupRadiusMeters)
                    {
                        float t = (distToEntry - CourierEntryLineupRadiusMeters)
                            / Math.Max(1.0f, CourierSlowdownStartRadiusMeters - CourierEntryLineupRadiusMeters);
                        float targetSpeed = 5.5f + Math.Max(0f, Math.Min(1f, t)) * 5.5f;
                        EvoVNatives.SetDriveTaskMaxCruiseSpeed(order.DriverHandle, targetSpeed, true);
                    }

                    // Line up slowly toward the entrance mouth so the van never cuts diagonally across sidewalks
                    if (!order.PullOverIssued && distToEntry <= CourierEntryLineupRadiusMeters)
                    {
                        order.PullOverIssued = true;
                        order.PullOverIssuedMs = nowMs;
                        EvoVNatives.SetVehicleHazardLights(order.VehicleHandle, true);
                        EvoVNatives.TaskVehicleDriveToCoord(
                            order.DriverHandle,
                            order.VehicleHandle,
                            order.EntryX,
                            order.EntryY,
                            order.EntryZ,
                            CourierEntrySpeedMps,
                            _courierVanHash,
                            CourierDrivingStyleCurbApproach,
                            1.5f,
                            16.0f);
                        EvoVNatives.SetDriveTaskMaxCruiseSpeed(order.DriverHandle, CourierEntrySpeedMps, true);
                    }

                    // Once at the entrance mouth, switch to Phase B: drive straight into the off-street parking slot
                    if (distToEntry <= CourierEntryReachRadiusMeters)
                    {
                        order.EntryReached = true;
                        order.PullOverIssued = true;
                        order.PullOverIssuedMs = nowMs;
                        order.LastProgressMs = nowMs;
                        order.LastReissueMs = nowMs;
                        order.BestDistSq = float.MaxValue;
                        EvoVNatives.SetVehicleHazardLights(order.VehicleHandle, true);
                        EvoVNatives.TaskVehicleDriveToCoord(
                            order.DriverHandle,
                            order.VehicleHandle,
                            order.DropoffX,
                            order.DropoffY,
                            order.DropoffZ,
                            CourierApproachSpeedMps,
                            _courierVanHash,
                            CourierDrivingStyleCurbApproach,
                            1.0f,
                            28.0f);
                        EvoVNatives.SetDriveTaskMaxCruiseSpeed(order.DriverHandle, CourierApproachSpeedMps, true);
                        return;
                    }

                    // Nudge traffic pathfinder if stalled while approaching the entrance
                    if (!order.PullOverIssued
                        && van.Speed < 0.5f
                        && nowMs - order.LastProgressMs >= CourierStallReissueMs
                        && nowMs - order.LastReissueMs >= CourierStallReissueMs)
                    {
                        order.LastReissueMs = nowMs;
                        EvoVNatives.TaskVehicleDriveToCoordLongrange(
                            order.DriverHandle,
                            order.VehicleHandle,
                            order.EntryX,
                            order.EntryY,
                            order.EntryZ,
                            CourierCruiseSpeedMps,
                            CourierDrivingStyleAvoidJam,
                            6.0f);
                    }

                    return;
                }

                // Phase B: final parking approach (either straight from alley mouth, or automatic roadside curb pull-over)
                float dist = Vector3.Distance(vanPos, dropPos);
                float distSq = dist * dist;

                if (distSq + 4f < order.BestDistSq)
                {
                    order.BestDistSq = distSq;
                    order.LastProgressMs = nowMs;
                }

                // Begin gradual deceleration well ahead of the store so the heavy van slows down smoothly
                if (!order.PullOverIssued && dist <= CourierSlowdownStartRadiusMeters && dist > CourierPullOverStartRadiusMeters)
                {
                    float t = (dist - CourierPullOverStartRadiusMeters)
                        / Math.Max(1.0f, CourierSlowdownStartRadiusMeters - CourierPullOverStartRadiusMeters);
                    float targetSpeed = 5.5f + Math.Max(0f, Math.Min(1f, t)) * 5.5f;
                    EvoVNatives.SetDriveTaskMaxCruiseSpeed(order.DriverHandle, targetSpeed, true);
                }

                // Switch from road cruise to slow, direct curb approach (no TaskVehiclePark spin/U-turn)
                if (!order.PullOverIssued && dist <= CourierPullOverStartRadiusMeters)
                {
                    order.PullOverIssued = true;
                    order.PullOverIssuedMs = nowMs;
                    EvoVNatives.SetVehicleHazardLights(order.VehicleHandle, true);
                    EvoVNatives.TaskVehicleDriveToCoord(
                        order.DriverHandle,
                        order.VehicleHandle,
                        order.DropoffX,
                        order.DropoffY,
                        order.DropoffZ,
                        CourierApproachSpeedMps,
                        _courierVanHash,
                        CourierDrivingStyleCurbApproach,
                        1.0f,
                        20.0f);
                    EvoVNatives.SetDriveTaskMaxCruiseSpeed(order.DriverHandle, CourierApproachSpeedMps, true);
                }

                // Hold gentle brake until the van comes to a complete stop at the curb/slot before exiting
                bool pullOverTimedOut = order.PullOverIssued && nowMs - order.PullOverIssuedMs >= CourierPullOverSettleMs;
                if (order.PullOverIssued && !pullOverTimedOut && dist <= CourierArriveRadiusMeters && van.Speed >= 0.35f)
                {
                    if (nowMs - order.LastReissueMs >= 900L)
                    {
                        order.LastReissueMs = nowMs;
                        EvoVNatives.TaskVehicleTempAction(order.DriverHandle, order.VehicleHandle, TempActionBrake, 2500);
                    }
                    return;
                }

                bool settledAtCurb = order.PullOverIssued
                    && ((dist <= CourierArriveRadiusMeters && van.Speed < 0.35f)
                        || (dist <= 4.5f && van.Speed < 0.35f && nowMs - order.PullOverIssuedMs >= 5000L)
                        || (dist <= 10.0f && pullOverTimedOut));

                if (settledAtCurb)
                {
                    if (van.Speed >= 0.2f)
                    {
                        EvoVNatives.TaskVehicleTempAction(order.DriverHandle, order.VehicleHandle, TempActionBrake, 1800);
                    }

                    EvoVNatives.SetVehicleHazardLights(order.VehicleHandle, true);

                    try
                    {
                        EvoVNatives.SetVehicleDoorOpen(order.VehicleHandle, 2, false, false);
                        EvoVNatives.SetVehicleDoorOpen(order.VehicleHandle, 3, false, false);
                    }
                    catch
                    {
                        // Non-fatal if model lacks rear double doors.
                    }

                    EvoVNatives.TaskLeaveVehicle(order.DriverHandle, order.VehicleHandle, 0);
                    order.Stage = ShopCourierDeliveryStage.ParkingAndExiting;
                    order.StageEnteredMs = nowMs;
                    return;
                }

                // Nudge GTA V traffic pathfinder if stalled in traffic while still en route (never stop in the middle of the road)
                if (!order.PullOverIssued
                    && van.Speed < 0.5f
                    && nowMs - order.LastProgressMs >= CourierStallReissueMs
                    && nowMs - order.LastReissueMs >= CourierStallReissueMs)
                {
                    order.LastReissueMs = nowMs;
                    EvoVNatives.TaskVehicleDriveToCoordLongrange(
                        order.DriverHandle,
                        order.VehicleHandle,
                        order.DropoffX,
                        order.DropoffY,
                        order.DropoffZ,
                        CourierCruiseSpeedMps,
                        CourierDrivingStyleAvoidJam,
                        6.0f);
                }
            }
            else if (order.Stage == ShopCourierDeliveryStage.ParkingAndExiting)
            {
                bool exited = !EvoVNatives.IsPedInVehicle(order.DriverHandle, order.VehicleHandle, false);
                if (exited || nowMs - order.StageEnteredMs >= CourierExitTimeoutMs)
                {
                    if (!exited)
                    {
                        EvoVNatives.TaskLeaveVehicle(order.DriverHandle, order.VehicleHandle, 16);
                    }

                    // Walk behind the open rear cargo doors instead of standing in the traffic lane
                    Vector3 rearPos = van.Position - van.ForwardVector * 3.8f;
                    EvoVNatives.TaskFollowNavMeshToCoord(order.DriverHandle, rearPos.X, rearPos.Y, rearPos.Z, 1.2f, 6000);

                    order.Stage = ShopCourierDeliveryStage.WaitingForHandoff;
                    order.StageEnteredMs = nowMs;

                    if (order.BlipHandle != 0 && EvoVNatives.DoesBlipExist(order.BlipHandle))
                    {
                        EvoVNatives.SetBlipColour(order.BlipHandle, BlipColorCourierArrived);
                        EvoVNatives.SetBlipName(order.BlipHandle, "Kurir Tiba: " + order.StoreName);
                    }

                    EvoVNatives.PlaySoundFrontend(-1, "Text_Arrive_Tone", "Phone_SoundSet_Default", true);
                    EvoVToast.Post($"~g~EvoV: Kurir sudah tiba di {order.StoreName}! Temui kurir di dekat van untuk terima barang.", false);
                }
            }
            else if (order.Stage == ShopCourierDeliveryStage.WaitingForHandoff)
            {
                float distToDriver = Vector3.Distance(playerPos, driver.Position);
                float distToVan = Vector3.Distance(playerPos, van.Position);
                float nearestDist = Math.Min(distToDriver, distToVan);

                if (nearestDist <= CourierHandoffRadiusMeters)
                {
                    hasWorldPrompt = true;
                    Vector3 promptPos = driver.Position + new Vector3(0f, 0f, 1.05f);
                    WorldPromptUi.TryDrawAtWorldPos(
                        promptPos,
                        "E",
                        "Terima Pengiriman",
                        $"{order.TotalUnits} unit -> {order.StoreName}",
                        WorldPromptTone.Primary);

                    EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
                    if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context))
                    {
                        if (service.CompleteCourierRestockDelivery(
                            order.StoreId,
                            order.OrderedItems,
                            out int unitsAdded,
                            out int bonus,
                            out string msg))
                        {
                            saveBusinessState?.Invoke();
                            EvoVNatives.PlaySoundFrontend(-1, "MISSION_PASS_NOTIFY", "HUD_AWARDS", true);
                            EvoVToast.Post("~g~EvoV: " + msg, false);
                            _logger?.Info(ModuleName, $"Completed physical courier handoff at '{order.StoreId}' (+{unitsAdded} units, bonus=${bonus}).");
                        }

                        // Close rear doors, keep hazard lights on if reversing out of an alley, remove blip, and send courier back
                        if (!order.HasEntryWaypoint)
                        {
                            EvoVNatives.SetVehicleHazardLights(order.VehicleHandle, false);
                        }
                        try
                        {
                            EvoVNatives.SetVehicleDoorShut(order.VehicleHandle, 2, false);
                            EvoVNatives.SetVehicleDoorShut(order.VehicleHandle, 3, false);
                        }
                        catch
                        {
                            // Ignore door shut errors.
                        }

                        RemoveCourierBlip(order);
                        EvoVNatives.TaskEnterVehicle(order.DriverHandle, order.VehicleHandle, 10000, -1, 1.5f, 1);
                        order.Stage = ShopCourierDeliveryStage.Departing;
                        order.StageEnteredMs = nowMs;
                        order.DepartExitIssued = false;
                        order.DepartExitIssuedMs = 0L;
                        order.DepartDriveIssued = false;
                    }
                }
            }
        }

        private void TrySpawnCourierUnit(ActiveCourierDelivery order, long nowMs, Vector3 playerPos)
        {
            if (!_courierModelsRequested)
            {
                RequestCourierModels();
            }

            int vanModel = unchecked((int)_courierVanHash);
            int pedModel = unchecked((int)_courierDriverHash);
            if (!EvoVNatives.HasModelLoaded(vanModel) || !EvoVNatives.HasModelLoaded(pedModel))
            {
                if (nowMs - order.StageEnteredMs >= CourierSpawnTimeoutMs)
                {
                    FailCourierDelivery("gagal memuat kendaraan kurir");
                }
                return;
            }

            Vector3 spawnPos = ResolveCourierSpawnRoadNode(order, playerPos, out float spawnHeading);
            EvoVNatives.RequestCollisionAtCoord(spawnPos.X, spawnPos.Y, spawnPos.Z);

            int vanHandle = EvoVNatives.CreateVehicle(_courierVanHash, spawnPos.X, spawnPos.Y, spawnPos.Z, spawnHeading, true, true);
            if (vanHandle == 0)
            {
                ReleaseCourierModels();
                FailCourierDelivery("gagal memunculkan van kurir");
                return;
            }

            EvoVNatives.SetVehicleOnGroundProperly(vanHandle);
            EvoVNatives.SetEntityAsMissionEntity(vanHandle, true, true);

            int driverHandle = EvoVNatives.CreatePed(CivilianPedType, _courierDriverHash, spawnPos.X, spawnPos.Y, spawnPos.Z, spawnHeading);
            if (driverHandle == 0)
            {
                EvoVNatives.SetVehicleAsNoLongerNeeded(vanHandle);
                ReleaseCourierModels();
                FailCourierDelivery("gagal memunculkan sopir kurir");
                return;
            }

            EvoVNatives.SetEntityAsMissionEntity(driverHandle, true, true);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(driverHandle, true);
            EvoVNatives.SetDriverAbility(driverHandle, 1.0f);
            EvoVNatives.SetDriverAggressiveness(driverHandle, 0.25f);
            EvoVNatives.SetPedIntoVehicle(driverHandle, vanHandle, -1);

            float initialTargetX = order.HasEntryWaypoint ? order.EntryX : order.DropoffX;
            float initialTargetY = order.HasEntryWaypoint ? order.EntryY : order.DropoffY;
            float initialTargetZ = order.HasEntryWaypoint ? order.EntryZ : order.DropoffZ;

            EvoVNatives.TaskVehicleDriveToCoordLongrange(
                driverHandle,
                vanHandle,
                initialTargetX,
                initialTargetY,
                initialTargetZ,
                CourierCruiseSpeedMps,
                CourierDrivingStyleNormal,
                6.0f);
            EvoVNatives.SetDriveTaskMaxCruiseSpeed(driverHandle, CourierCruiseSpeedMps, true);

            int blip = EvoVNatives.AddBlipForEntity(vanHandle);
            if (blip != 0)
            {
                EvoVNatives.SetBlipSprite(blip, BlipSpriteCourierVan);
                EvoVNatives.SetBlipColour(blip, BlipColorCourierEnRoute);
                EvoVNatives.SetBlipScale(blip, 0.90f);
                EvoVNatives.SetBlipAsShortRange(blip, false);
                EvoVNatives.SetBlipName(blip, "Kurir Restok: " + order.StoreName);
                _protectedBlips.Add(blip);
            }

            order.VehicleHandle = vanHandle;
            order.DriverHandle = driverHandle;
            order.BlipHandle = blip;
            order.Stage = ShopCourierDeliveryStage.EnRoute;
            order.StageEnteredMs = nowMs;
            order.LastProgressMs = nowMs;
            order.LastReissueMs = nowMs;
            order.BestDistSq = float.MaxValue;

            ReleaseCourierModels();
        }

        private static Vector3 ResolveStoreCurbDropoff(
            ShopLocation store,
            out float parkHeading,
            out bool hasEntryWaypoint,
            out Vector3 entryPos)
        {
            hasEntryWaypoint = false;
            entryPos = Vector3.Zero;

            if (ShopCourierDropoffCatalog.TryGet(store.Id, out ShopCourierDropoffPoint pinned))
            {
                parkHeading = pinned.Heading;
                hasEntryWaypoint = pinned.HasEntryPoint;
                entryPos = new Vector3(pinned.EntryX, pinned.EntryY, pinned.EntryZ);
                return new Vector3(pinned.X, pinned.Y, pinned.Z);
            }

            Vector3 storePos = new Vector3(store.CounterX, store.CounterY, store.CounterZ);
            parkHeading = 0f;

            Vector3 bestRightSideNode = Vector3.Zero;
            float bestRightSideHeading = 0f;
            float bestRightSideDist = float.MaxValue;
            bool foundRightSide = false;

            Vector3 fallbackNode = Vector3.Zero;
            float fallbackHeading = 0f;
            float fallbackDist = float.MaxValue;
            bool foundAny = false;

            // Inspect up to 6 nearest road nodes and prefer the traffic lane that has the store on its right-hand curb
            for (int n = 1; n <= 6; n++)
            {
                if (!EvoVNatives.TryGetNthClosestActiveVehicleNodeWithHeading(
                    storePos.X,
                    storePos.Y,
                    storePos.Z,
                    n,
                    out Vector3 nodePos,
                    out float nodeHeading))
                {
                    continue;
                }

                float dist = Vector3.Distance(nodePos, storePos);
                if (!foundAny || dist < fallbackDist)
                {
                    foundAny = true;
                    fallbackDist = dist;
                    fallbackNode = nodePos;
                    fallbackHeading = nodeHeading;
                }

                double rad = nodeHeading * (Math.PI / 180.0);
                float rightX = (float)Math.Cos(rad);
                float rightY = (float)Math.Sin(rad);
                float toStoreX = storePos.X - nodePos.X;
                float toStoreY = storePos.Y - nodePos.Y;
                float rightDot = toStoreX * rightX + toStoreY * rightY;

                if (rightDot > 0.5f && dist < bestRightSideDist)
                {
                    foundRightSide = true;
                    bestRightSideDist = dist;
                    bestRightSideNode = nodePos;
                    bestRightSideHeading = nodeHeading;
                }
            }

            if (!foundAny)
            {
                if (EvoVNatives.TryGetClosestVehicleNode(storePos.X, storePos.Y, storePos.Z, out Vector3 simpleNode))
                {
                    return simpleNode;
                }

                return storePos;
            }

            Vector3 chosenNode = foundRightSide ? bestRightSideNode : fallbackNode;
            parkHeading = foundRightSide ? bestRightSideHeading : fallbackHeading;

            double chosenRad = parkHeading * (Math.PI / 180.0);
            float curbRightX = (float)Math.Cos(chosenRad);
            float curbRightY = (float)Math.Sin(chosenRad);

            float toStoreDx = storePos.X - chosenNode.X;
            float toStoreDy = storePos.Y - chosenNode.Y;
            float distToStore2D = (float)Math.Sqrt(toStoreDx * toStoreDx + toStoreDy * toStoreDy);

            // Keep at least 8.5m clearance from the interior counter so we never target inside the store walls
            float maxSafeShift = Math.Max(3.5f, distToStore2D - 8.5f);

            // Prefer GTA V's native side-of-road edge when it lies on the store-side right curb,
            // keeping the van center right along the curbside parking lane (at least 4.2m right of the driving lane center)
            // so the van must physically pull out of the active traffic lane before stopping.
            if (EvoVNatives.TryGetPositionBySideOfRoad(chosenNode.X, chosenNode.Y, chosenNode.Z, out Vector3 sidePos))
            {
                float sdx = sidePos.X - chosenNode.X;
                float sdy = sidePos.Y - chosenNode.Y;
                float sideDist = (float)Math.Sqrt(sdx * sdx + sdy * sdy);
                float sideRightDot = sdx * curbRightX + sdy * curbRightY;

                if (sideRightDot > 0.5f && sideDist >= 3.0f && sideDist <= 9.0f)
                {
                    float curbDist = Math.Min(Math.Max(4.2f, sideDist - 0.4f), maxSafeShift);
                    return new Vector3(
                        chosenNode.X + (sdx / sideDist) * curbDist,
                        chosenNode.Y + (sdy / sideDist) * curbDist,
                        chosenNode.Z);
                }
            }

            // Fallback: shift 4.4m right of the traffic lane centerline onto the curbside parking strip
            float shift = Math.Min(4.4f, maxSafeShift);
            return new Vector3(
                chosenNode.X + curbRightX * shift,
                chosenNode.Y + curbRightY * shift,
                chosenNode.Z);
        }

        private static Vector3 ResolveCourierSpawnRoadNode(ActiveCourierDelivery order, Vector3 playerPos, out float heading)
        {
            Vector3 drop = new Vector3(order.DropoffX, order.DropoffY, order.DropoffZ);
            Vector3 bestPos = drop + new Vector3(CourierSpawnMinDistMeters, 0f, 0f);
            float bestScore = float.MinValue;

            for (int i = 0; i < 8; i++)
            {
                double angle = i * (Math.PI * 0.25);
                float radius = (i % 2 == 0) ? CourierSpawnMinDistMeters : CourierSpawnMaxDistMeters;
                float candX = drop.X + (float)Math.Cos(angle) * radius;
                float candY = drop.Y + (float)Math.Sin(angle) * radius;

                if (!EvoVNatives.TryGetClosestVehicleNode(candX, candY, drop.Z, out Vector3 node))
                {
                    continue;
                }

                float distToPlayer = Vector3.Distance(node, playerPos);
                float distToDrop = Vector3.Distance(node, drop);
                if (distToDrop < 65f)
                {
                    continue;
                }

                // Prefer nodes ~140-180m from drop-off and well away from player view pop-in
                float score = Math.Min(distToPlayer, 150f) - Math.Abs(distToDrop - 155f);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPos = node;
                }
            }

            heading = (float)(Math.Atan2(-(drop.X - bestPos.X), drop.Y - bestPos.Y) * (180.0 / Math.PI));
            return bestPos;
        }

        private void UpdateCourierDeparting(
            ActiveCourierDelivery order,
            long nowMs,
            Vector3 playerPos,
            Vehicle van,
            Ped driver)
        {
            bool vanValid = van != null && van.Exists() && !van.IsDead;
            bool driverValid = driver != null && driver.Exists() && !driver.IsDead;

            if (!vanValid || !driverValid)
            {
                CleanupCourierDelivery();
                return;
            }

            if (!order.DepartDriveIssued && EvoVNatives.IsPedInVehicle(order.DriverHandle, order.VehicleHandle, false))
            {
                Vector3 roadForward = Vector3.Zero;
                bool hasRoadForward = false;

                if (order.HasEntryWaypoint)
                {
                    Vector3 entryPos = new Vector3(order.EntryX, order.EntryY, order.EntryZ);
                    float outDx = order.EntryX - order.DropoffX;
                    float outDy = order.EntryY - order.DropoffY;
                    float outLen = (float)Math.Sqrt(outDx * outDx + outDy * outDy);
                    Vector3 outDir = outLen > 1.0f
                        ? new Vector3(outDx / outLen, outDy / outLen, 0f)
                        : -van.ForwardVector;

                    if (EvoVNatives.TryGetNthClosestActiveVehicleNodeWithHeading(
                        entryPos.X,
                        entryPos.Y,
                        entryPos.Z,
                        1,
                        out Vector3 _,
                        out float roadHeading))
                    {
                        double rad = roadHeading * (Math.PI / 180.0);
                        roadForward = new Vector3((float)(-Math.Sin(rad)), (float)Math.Cos(rad), 0f);
                        hasRoadForward = true;
                    }

                    // Back out 5.0m past the alley mouth onto the asphalt AND swing 6.0m upstream
                    // so the van's nose naturally aligns with roadForward instead of facing the alley
                    Vector3 reverseTarget = entryPos + outDir * 5.0f;
                    if (hasRoadForward)
                    {
                        reverseTarget -= roadForward * 6.0f;
                    }

                    if (!order.DepartExitIssued)
                    {
                        order.DepartExitIssued = true;
                        order.DepartExitIssuedMs = nowMs;
                        EvoVNatives.SetVehicleHazardLights(order.VehicleHandle, true);
                        EvoVNatives.TaskVehicleDriveToCoord(
                            order.DriverHandle,
                            order.VehicleHandle,
                            reverseTarget.X,
                            reverseTarget.Y,
                            reverseTarget.Z,
                            CourierReverseExitSpeedMps,
                            _courierVanHash,
                            CourierDrivingStyleReverseExit,
                            1.0f,
                            35.0f);
                        EvoVNatives.SetDriveTaskDrivingStyle(order.DriverHandle, CourierDrivingStyleReverseExit);
                        EvoVNatives.SetDriveTaskMaxCruiseSpeed(order.DriverHandle, CourierReverseExitSpeedMps, true);
                        return;
                    }

                    float distToReverseTarget = Vector3.Distance(van.Position, reverseTarget);
                    if (distToReverseTarget > 2.5f && nowMs - order.DepartExitIssuedMs < CourierDepartExitTimeoutMs)
                    {
                        return;
                    }

                    EvoVNatives.SetVehicleHazardLights(order.VehicleHandle, false);
                }

                order.DepartDriveIssued = true;
                EvoVNatives.ClearPedTasks(order.DriverHandle);

                if (hasRoadForward)
                {
                    Vector3 departTarget = van.Position + roadForward * 220.0f;
                    if (EvoVNatives.TryGetClosestVehicleNode(departTarget.X, departTarget.Y, departTarget.Z, out Vector3 departNode))
                    {
                        departTarget = departNode;
                    }

                    EvoVNatives.TaskVehicleDriveToCoordLongrange(
                        order.DriverHandle,
                        order.VehicleHandle,
                        departTarget.X,
                        departTarget.Y,
                        departTarget.Z,
                        CourierCruiseSpeedMps,
                        CourierDrivingStyleNormal,
                        15.0f);
                }
                else
                {
                    EvoVNatives.TaskVehicleDriveWander(
                        order.DriverHandle,
                        order.VehicleHandle,
                        CourierCruiseSpeedMps,
                        CourierDrivingStyleNormal);
                }

                EvoVNatives.SetDriveTaskMaxCruiseSpeed(order.DriverHandle, CourierCruiseSpeedMps, true);
            }

            float distFromPlayer = Vector3.Distance(van.Position, playerPos);
            if (distFromPlayer >= CourierDepartCleanupDistMeters || nowMs - order.StageEnteredMs >= CourierDepartMaxMs)
            {
                CleanupCourierDelivery();
            }
        }

        private void FailCourierDelivery(string reason)
        {
            if (_courierDelivery == null)
            {
                return;
            }

            string storeName = _courierDelivery.StoreName;
            int lostCost = _courierDelivery.PaidCost;
            CleanupCourierDelivery();

            EvoVNatives.PlaySoundFrontend(-1, "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            EvoVToast.Post($"~r~EvoV: Pesanan kurir {storeName} gagal ({reason}).", false);
            _logger?.Warn(ModuleName, $"Courier delivery failed for '{storeName}' (forfeited=${lostCost}): {reason}");
        }

        private void RemoveCourierBlip(ActiveCourierDelivery order)
        {
            if (order == null || order.BlipHandle == 0)
            {
                return;
            }

            try
            {
                if (EvoVNatives.DoesBlipExist(order.BlipHandle))
                {
                    EvoVNatives.RemoveBlip(order.BlipHandle);
                }
            }
            catch
            {
                // Ignore blip cleanup errors.
            }

            _protectedBlips.Remove(order.BlipHandle);
            order.BlipHandle = 0;
        }

        private void CleanupCourierDelivery()
        {
            if (_courierDelivery != null)
            {
                ActiveCourierDelivery order = _courierDelivery;
                _courierDelivery = null;

                RemoveCourierBlip(order);

                if (order.DriverHandle != 0)
                {
                    try
                    {
                        Ped driver = Entity.FromHandle(order.DriverHandle) as Ped;
                        if (driver != null && driver.Exists())
                        {
                            driver.MarkAsNoLongerNeeded();
                        }
                        else
                        {
                            EvoVNatives.SetPedAsNoLongerNeeded(order.DriverHandle);
                        }
                    }
                    catch
                    {
                        // Ignore cleanup errors.
                    }
                }

                if (order.VehicleHandle != 0)
                {
                    try
                    {
                        Vehicle van = Entity.FromHandle(order.VehicleHandle) as Vehicle;
                        if (van != null && van.Exists())
                        {
                            van.MarkAsNoLongerNeeded();
                        }
                        else
                        {
                            EvoVNatives.SetVehicleAsNoLongerNeeded(order.VehicleHandle);
                        }
                    }
                    catch
                    {
                        // Ignore cleanup errors.
                    }
                }
            }

            ReleaseCourierModels();
        }

        private void DrawCourierHudCard(float x, ref float y, float boxW, float boxH, Vector3 playerPos)
        {
            if (_courierDelivery == null || _courierDelivery.Stage == ShopCourierDeliveryStage.Departing)
            {
                return;
            }

            InventoryPalette.DrawGlassPanel(_hudCanvas, x, y, boxW, boxH);

            string headerLeft = $"KURIR RESTOK  |  {_courierDelivery.StoreName}";
            bool arrived = _courierDelivery.Stage == ShopCourierDeliveryStage.WaitingForHandoff
                || _courierDelivery.Stage == ShopCourierDeliveryStage.ParkingAndExiting;
            string badge = arrived ? "TIBA" : "OTW";
            Color badgeCol = arrived ? UiColors.Success : UiColors.CatConsumable;

            _hudCanvas.DrawText(
                _hudCanvas.FitTextWithEllipsis(headerLeft, boxW - 100f, 0.27f, Font.ChaletComprimeCologne),
                x + 16f,
                y + 8f,
                0.27f,
                UiColors.Text,
                Alignment.Left,
                Font.ChaletComprimeCologne);
            _hudCanvas.DrawText(badge, x + boxW - 16f, y + 10f, 0.21f, badgeCol, Alignment.Right, Font.ChaletLondon);

            string sub;
            if (arrived)
            {
                sub = $"Temui kurir di dekat van untuk terima {_courierDelivery.TotalUnits} unit";
            }
            else
            {
                Vehicle van = _courierDelivery.VehicleHandle != 0
                    ? Entity.FromHandle(_courierDelivery.VehicleHandle) as Vehicle
                    : null;
                if (van != null && van.Exists())
                {
                    Vector3 drop = new Vector3(_courierDelivery.DropoffX, _courierDelivery.DropoffY, _courierDelivery.DropoffZ);
                    int distM = (int)Math.Round(Vector3.Distance(van.Position, drop));
                    sub = $"Van kurir dalam perjalanan menuju toko ({distM} m)";
                }
                else
                {
                    sub = $"Menyiapkan van pengiriman ({_courierDelivery.TotalUnits} unit)...";
                }
            }

            _hudCanvas.DrawText(
                _hudCanvas.FitTextWithEllipsis(sub, boxW - 32f, 0.21f, Font.ChaletLondon),
                x + 16f,
                y + 33f,
                0.21f,
                UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletLondon);

            y += boxH + 10f;
        }
    }
}
