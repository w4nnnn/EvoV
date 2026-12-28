using System;
using System.Collections.Generic;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using GTA;
using GTA.Math;

namespace EvoV.Shops
{
    /// <summary>
    /// Streams live ambient NPC shoppers inside the player-managed retail store that the player
    /// is currently visiting or standing near. Uses calibrated <see cref="ShopShiftWaypoints"/>
    /// so NPCs enter through the door, browse shelves, queue at the cashier, and trigger a real
    /// discrete <see cref="ShopBusinessService.RecordCustomerSale"/> checkout when they pay.
    /// </summary>
    internal sealed class ShopBusinessCustomerController : IDisposable
    {
        private enum AmbientShopperState
        {
            EnteringStore = 0,
            WalkingToShelf = 1,
            BrowsingShelf = 2,
            WalkingToQueue = 3,
            WaitingInQueue = 4,
            PayingAtCounter = 5,
            LeavingToDoor = 6,
            LeavingOutside = 7
        }

        private sealed class AmbientShopper
        {
            public int PedHandle;
            public AmbientShopperState State;
            public int QueueSlot; // 0 = counter, 1 = queue2, 2 = queue3, -2 = browsing, -1 = leaving
            public ShopShiftPoint BrowseSpot;
            public long StateDeadlineMs;
            public long LastProgressCheckMs;
            public float LastProgressDistSq;
            public int StuckCount;
        }

        private const string ModuleName = "ShopBusinessCustomers";
        private const int CivilianPedType = 4;
        private const float ActivateRadiusMeters = 30.0f;
        private const float DeactivateRadiusMeters = 38.0f;
        private const float ArrivalRadiusSq = 1.25f * 1.25f;
        private const float DoorArrivalRadiusSq = 1.45f * 1.45f;
        private const float ExitArrivalRadiusSq = 2.00f * 2.00f;
        private const long StuckCheckIntervalMs = 1400L;

        private const long EnterDoorTimeoutMs = 5500L;
        private const long WalkToShelfTimeoutMs = 11000L;
        private const long WalkToQueueTimeoutMs = 10000L;
        private const long LeaveDoorTimeoutMs = 5500L;
        private const long LeaveOutsideTimeoutMs = 4500L;

        private static readonly string[] CustomerModelNames =
        {
            "a_m_y_hipster_01",
            "a_f_y_hipster_01",
            "a_m_m_business_01",
            "a_f_y_business_01",
            "a_m_y_skater_01",
            "a_f_y_tourist_01",
            "a_m_m_tourist_01",
            "a_f_m_downtown_01"
        };

        private readonly struct DetectedDoor
        {
            public DetectedDoor(int handle, uint modelHash, Vector3 position)
            {
                Handle = handle;
                ModelHash = modelHash;
                Position = position;
            }

            public int Handle { get; }
            public uint ModelHash { get; }
            public Vector3 Position { get; }
        }

        private readonly EvoVLogger _logger;
        private readonly Random _rng = new Random();
        private readonly List<AmbientShopper> _shoppers = new List<AmbientShopper>(4);
        private readonly List<DetectedDoor> _detectedDoors = new List<DetectedDoor>(2);

        private ShopLocation _activeStore;
        private ShopShiftWaypoints _waypoints;
        private long _nextSpawnMs;
        private uint _requestedModelHash;

        public ShopBusinessCustomerController(EvoVLogger logger = null)
        {
            _logger = logger;
        }

        public string ActiveStoreId => _activeStore?.Id ?? string.Empty;

        public void Reset()
        {
            CleanupAllShoppers();
            ReleaseRequestedModel();
            _detectedDoors.Clear();
            _activeStore = null;
            _waypoints = null;
            _nextSpawnMs = 0L;
        }

        public void Dispose()
        {
            Reset();
        }

        public void Update(
            long nowMs,
            int inGameHour,
            Vector3 playerPos,
            IReadOnlyList<ShopLocation> locations,
            ShopBusinessService service,
            bool suppressed,
            List<ShopBusinessTickEvent> outEvents)
        {
            if (suppressed || service == null || locations == null)
            {
                if (_activeStore != null || _shoppers.Count > 0)
                {
                    Reset();
                }

                return;
            }

            // 1. Resolve whether player is near a managed retail store eligible for live NPC traffic
            ShopLocation target = ResolveActiveManagedStore(playerPos, locations, service);
            if (target == null)
            {
                if (_activeStore != null || _shoppers.Count > 0)
                {
                    Reset();
                }

                return;
            }

            if (_activeStore == null || !string.Equals(_activeStore.Id, target.Id, StringComparison.OrdinalIgnoreCase))
            {
                Reset();
                _activeStore = target;
                _waypoints = ResolveDoorRefinedWaypoints(target, ShopShiftWaypoints.BuildForStore(target));
                // First customer arrives relatively soon so the store feels alive naturally
                ShopBusinessSpec initSpec = service.GetSpec(target.Id);
                long fullDelay = ShopBusinessTraffic.RollNextArrivalDelayMs(initSpec, inGameHour, _rng);
                _nextSpawnMs = nowMs + Math.Max(3000L, Math.Min(12000L, fullDelay / 3L));
            }

            ShopBusinessSpec spec = service.GetSpec(_activeStore.Id);
            ShopBusinessRecord rec = service.GetRecord(_activeStore.Id);
            if (spec == null || rec == null)
            {
                Reset();
                return;
            }

            // 2. Tick existing shoppers
            for (int i = _shoppers.Count - 1; i >= 0; i--)
            {
                AmbientShopper agent = _shoppers[i];
                Ped ped = ResolveLivePed(agent.PedHandle);
                if (ped == null)
                {
                    _shoppers.RemoveAt(i);
                    PromoteQueueSlots(nowMs);
                    continue;
                }

                TickShopper(agent, ped, nowMs, inGameHour, playerPos, service, outEvents, out bool remove);
                if (remove)
                {
                    DeletePedHandle(agent.PedHandle);
                    _shoppers.RemoveAt(i);
                }
            }

            PromoteQueueSlots(nowMs);

            // 3. Spawn new ambient shoppers based on time-of-day traffic band, store tier, and active cashier
            ShopStaffMember activeStaff = service.GetActiveStaffForHour(_activeStore.Id, inGameHour);
            bool canServeMore = activeStaff != null && rec.StockPercent > 0f && rec.SafeCash < spec.SafeCapacity;
            ShopTrafficBand band = ShopBusinessTraffic.GetBandForHour(inGameHour);
            int maxShoppers = ShopBusinessTraffic.GetMaxAmbientShoppers(spec.Tier, band);
            int activeCount = CountActiveShoppers();

            if (canServeMore && activeCount < maxShoppers && nowMs >= _nextSpawnMs)
            {
                if (TrySpawnShopperAtEntrance(nowMs))
                {
                    double speedMult = Math.Max(0.25, ShopStaffCatalog.GetSalesEfficiencyMultiplier(activeStaff, ShopStaffCatalog.GetShiftForHour(inGameHour)));
                    long baseDelay = ShopBusinessTraffic.RollNextArrivalDelayMs(spec, inGameHour, _rng);
                    _nextSpawnMs = nowMs + Math.Max(4000L, (long)Math.Round(baseDelay / speedMult));
                }
            }
        }

        private ShopLocation ResolveActiveManagedStore(
            Vector3 playerPos,
            IReadOnlyList<ShopLocation> locations,
            ShopBusinessService service)
        {
            if (_activeStore != null)
            {
                bool stillManaged = service.IsPlayerManaged(_activeStore.Id)
                    && !service.HasThiefDisturbanceFor(_activeStore.Id);
                float distSq = _activeStore.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z);
                if (stillManaged && distSq <= DeactivateRadiusMeters * DeactivateRadiusMeters)
                {
                    return _activeStore;
                }
            }

            ShopLocation best = null;
            float bestDistSq = ActivateRadiusMeters * ActivateRadiusMeters;
            for (int i = 0; i < locations.Count; i++)
            {
                ShopLocation loc = locations[i];
                if (loc == null || !loc.CanBeRobbed || !ShopShiftSession.CanStoreHostCashierShift(loc))
                {
                    continue;
                }

                if (!service.IsPlayerManaged(loc.Id) || service.HasThiefDisturbanceFor(loc.Id))
                {
                    continue;
                }

                float dSq = loc.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    best = loc;
                }
            }

            return best;
        }

        private void TickShopper(
            AmbientShopper agent,
            Ped ped,
            long nowMs,
            int inGameHour,
            Vector3 playerPos,
            ShopBusinessService service,
            List<ShopBusinessTickEvent> outEvents,
            out bool shouldRemove)
        {
            shouldRemove = false;
            Vector3 pos = ped.Position;

            switch (agent.State)
            {
                case AmbientShopperState.EnteringStore:
                {
                    float distSq = DistanceSq2D(pos, _waypoints.DoorThreshold);
                    if (distSq <= DoorArrivalRadiusSq)
                    {
                        StartWalkToShelf(agent, nowMs);
                    }
                    else if (nowMs >= agent.StateDeadlineMs)
                    {
                        ReleaseDoorCollisionForPed(agent.PedHandle);
                        ped.Position = new Vector3(_waypoints.DoorThreshold.X, _waypoints.DoorThreshold.Y, _waypoints.DoorThreshold.Z);
                        EvoVNatives.SetEntityHeading(agent.PedHandle, _waypoints.DoorThreshold.Heading);
                        StartWalkToShelf(agent, nowMs);
                    }
                    else if (nowMs - agent.LastProgressCheckMs >= StuckCheckIntervalMs)
                    {
                        agent.LastProgressCheckMs = nowMs;
                        if (agent.LastProgressDistSq > 0f && (agent.LastProgressDistSq - distSq) < 0.25f)
                        {
                            agent.StuckCount++;
                            if (agent.StuckCount >= 2)
                            {
                                ReleaseDoorCollisionForPed(agent.PedHandle);
                                ped.Position = new Vector3(_waypoints.DoorThreshold.X, _waypoints.DoorThreshold.Y, _waypoints.DoorThreshold.Z);
                                EvoVNatives.SetEntityHeading(agent.PedHandle, _waypoints.DoorThreshold.Heading);
                                StartWalkToShelf(agent, nowMs);
                            }
                            else
                            {
                                // Keep physical collision active on 1st retry so the NPC pushes the unlocked door open naturally
                                UnlockDetectedDoors();
                                EvoVNatives.TaskGoStraightToCoord(
                                    agent.PedHandle,
                                    _waypoints.DoorThreshold.X,
                                    _waypoints.DoorThreshold.Y,
                                    _waypoints.DoorThreshold.Z,
                                    1.25f,
                                    (int)EnterDoorTimeoutMs,
                                    _waypoints.DoorThreshold.Heading,
                                    0.35f);
                            }
                        }
                        else
                        {
                            agent.StuckCount = 0;
                        }

                        agent.LastProgressDistSq = distSq;
                    }
                    break;
                }

                case AmbientShopperState.WalkingToShelf:
                {
                    if (DistanceSq2D(pos, agent.BrowseSpot) <= ArrivalRadiusSq)
                    {
                        EvoVNatives.SetEntityHeading(agent.PedHandle, agent.BrowseSpot.Heading);
                        int browseMs = _rng.Next(2200, 4401);
                        EvoVNatives.TaskStandStill(agent.PedHandle, browseMs);
                        agent.State = AmbientShopperState.BrowsingShelf;
                        agent.StateDeadlineMs = nowMs + browseMs;
                    }
                    else if (nowMs >= agent.StateDeadlineMs)
                    {
                        SendToQueue(agent, nowMs);
                    }
                    break;
                }

                case AmbientShopperState.BrowsingShelf:
                {
                    if (nowMs >= agent.StateDeadlineMs)
                    {
                        SendToQueue(agent, nowMs);
                    }
                    break;
                }

                case AmbientShopperState.WalkingToQueue:
                {
                    ShopShiftPoint target = GetQueuePoint(agent.QueueSlot);
                    if (DistanceSq2D(pos, target) <= ArrivalRadiusSq || nowMs >= agent.StateDeadlineMs)
                    {
                        EvoVNatives.SetEntityHeading(agent.PedHandle, target.Heading);
                        if (agent.QueueSlot == 0)
                        {
                            BeginCounterCheckout(agent, nowMs);
                        }
                        else
                        {
                            EvoVNatives.TaskStandStill(agent.PedHandle, 15000);
                            agent.State = AmbientShopperState.WaitingInQueue;
                            agent.StateDeadlineMs = nowMs + 15000L;
                        }
                    }
                    break;
                }

                case AmbientShopperState.WaitingInQueue:
                {
                    if (agent.QueueSlot == 0)
                    {
                        ShopShiftPoint counterPt = GetQueuePoint(0);
                        EvoVNatives.TaskGoStraightToCoord(agent.PedHandle, counterPt.X, counterPt.Y, counterPt.Z, 1.05f, 8000, counterPt.Heading, 0.35f);
                        agent.State = AmbientShopperState.WalkingToQueue;
                        agent.StateDeadlineMs = nowMs + WalkToQueueTimeoutMs;
                    }
                    break;
                }

                case AmbientShopperState.PayingAtCounter:
                {
                    if (nowMs >= agent.StateDeadlineMs)
                    {
                        // Complete real discrete customer transaction right as the NPC finishes paying!
                        if (_activeStore != null
                            && service.RecordCustomerSale(_activeStore.Id, inGameHour, _rng, outEvents, out int saleAmount)
                            && saleAmount > 0)
                        {
                            float playerDistSq = _activeStore.DistanceSquaredTo(playerPos.X, playerPos.Y, playerPos.Z);
                            if (playerDistSq <= 13.0f * 13.0f)
                            {
                                EvoVNatives.PlaySoundFrontend(-1, "LOCAL_PLYR_CASH_COUNTER_COMPLETE", "DLC_HEISTS_GENERAL_FRONTEND_SOUNDS", true);
                            }
                        }

                        SendShopperOut(agent, nowMs);
                        PromoteQueueSlots(nowMs);
                    }
                    break;
                }

                case AmbientShopperState.LeavingToDoor:
                {
                    if (DistanceSq2D(pos, _waypoints.DoorThreshold) <= DoorArrivalRadiusSq || nowMs >= agent.StateDeadlineMs)
                    {
                        UnlockDetectedDoors();
                        EvoVNatives.TaskGoStraightToCoord(
                            agent.PedHandle,
                            _waypoints.EntranceSpawn.X,
                            _waypoints.EntranceSpawn.Y,
                            _waypoints.EntranceSpawn.Z,
                            1.15f,
                            (int)LeaveOutsideTimeoutMs,
                            _waypoints.EntranceSpawn.Heading,
                            0.45f);
                        agent.State = AmbientShopperState.LeavingOutside;
                        agent.StateDeadlineMs = nowMs + LeaveOutsideTimeoutMs;
                    }
                    break;
                }

                case AmbientShopperState.LeavingOutside:
                {
                    if (DistanceSq2D(pos, _waypoints.EntranceSpawn) <= ExitArrivalRadiusSq || nowMs >= agent.StateDeadlineMs)
                    {
                        shouldRemove = true;
                    }
                    break;
                }
            }
        }

        private bool TrySpawnShopperAtEntrance(long nowMs)
        {
            if (_waypoints == null)
            {
                return false;
            }

            if (_requestedModelHash == 0u)
            {
                string modelName = CustomerModelNames[_rng.Next(CustomerModelNames.Length)];
                _requestedModelHash = EvoVNatives.GetHashKey(modelName);
                if (_requestedModelHash == 0u)
                {
                    return false;
                }

                EvoVNatives.RequestModel(unchecked((int)_requestedModelHash));
            }

            if (!EvoVNatives.HasModelLoaded(unchecked((int)_requestedModelHash)))
            {
                return false;
            }

            ShopShiftPoint spawn = _waypoints.EntranceSpawn;
            int handle = EvoVNatives.CreatePed(CivilianPedType, _requestedModelHash, spawn.X, spawn.Y, spawn.Z, spawn.Heading);
            ReleaseRequestedModel();
            if (handle == 0)
            {
                return false;
            }

            EvoVNatives.SetEntityAsMissionEntity(handle, true, true);
            EvoVNatives.SetBlockingOfNonTemporaryEvents(handle, true);
            EvoVNatives.SetPedDropsWeaponsWhenDead(handle, false);
            UnlockDetectedDoors();
            DisableCollisionWithExistingShoppers(handle);

            var agent = new AmbientShopper
            {
                PedHandle = handle,
                State = AmbientShopperState.EnteringStore,
                QueueSlot = -2,
                StateDeadlineMs = nowMs + EnterDoorTimeoutMs,
                LastProgressCheckMs = nowMs,
                LastProgressDistSq = DistanceSq2D(new Vector3(spawn.X, spawn.Y, spawn.Z), _waypoints.DoorThreshold)
            };

            EvoVNatives.TaskGoStraightToCoord(
                handle,
                _waypoints.DoorThreshold.X,
                _waypoints.DoorThreshold.Y,
                _waypoints.DoorThreshold.Z,
                1.10f,
                (int)EnterDoorTimeoutMs,
                _waypoints.DoorThreshold.Heading,
                0.35f);

            _shoppers.Add(agent);
            return true;
        }

        private void StartWalkToShelf(AmbientShopper agent, long nowMs)
        {
            if (_waypoints.BrowseSpots == null || _waypoints.BrowseSpots.Count == 0)
            {
                SendToQueue(agent, nowMs);
                return;
            }

            ShopShiftPoint spot = _waypoints.BrowseSpots[_rng.Next(_waypoints.BrowseSpots.Count)];
            agent.BrowseSpot = spot;
            agent.State = AmbientShopperState.WalkingToShelf;
            agent.StateDeadlineMs = nowMs + WalkToShelfTimeoutMs;
            EvoVNatives.TaskFollowNavMeshToCoord(agent.PedHandle, spot.X, spot.Y, spot.Z, 1.05f, (int)WalkToShelfTimeoutMs);
        }

        private void SendToQueue(AmbientShopper agent, long nowMs)
        {
            int slot = FindNextOpenQueueSlot();
            agent.QueueSlot = slot;
            ShopShiftPoint target = GetQueuePoint(slot);
            agent.State = AmbientShopperState.WalkingToQueue;
            agent.StateDeadlineMs = nowMs + WalkToQueueTimeoutMs;
            EvoVNatives.TaskFollowNavMeshToCoord(agent.PedHandle, target.X, target.Y, target.Z, 1.05f, (int)WalkToQueueTimeoutMs);
        }

        private void BeginCounterCheckout(AmbientShopper agent, long nowMs)
        {
            int payMs = _rng.Next(2400, 3801);
            EvoVNatives.TaskStandStill(agent.PedHandle, payMs);
            agent.State = AmbientShopperState.PayingAtCounter;
            agent.StateDeadlineMs = nowMs + payMs;
        }

        private void SendShopperOut(AmbientShopper agent, long nowMs)
        {
            agent.QueueSlot = -1;
            agent.State = AmbientShopperState.LeavingToDoor;
            agent.StateDeadlineMs = nowMs + LeaveDoorTimeoutMs;
            EvoVNatives.TaskFollowNavMeshToCoord(
                agent.PedHandle,
                _waypoints.DoorThreshold.X,
                _waypoints.DoorThreshold.Y,
                _waypoints.DoorThreshold.Z,
                1.08f,
                (int)LeaveDoorTimeoutMs);
        }

        private ShopShiftWaypoints ResolveDoorRefinedWaypoints(ShopLocation store, ShopShiftWaypoints fallback)
        {
            _detectedDoors.Clear();
            if (store == null || fallback == null)
            {
                return fallback;
            }

            string[][] doublePairs;
            string[] singleModels;
            switch (store.Brand)
            {
                case ShopBrand.Store247:
                    doublePairs = new[] { new[] { "v_ilev_247door", "v_ilev_247door_r" } };
                    singleModels = new[] { "v_ilev_247door", "v_ilev_247door_r" };
                    break;
                case ShopBrand.LtdGasoline:
                    doublePairs = new[] { new[] { "v_ilev_gasdoor", "v_ilev_gasdoor_r" } };
                    singleModels = new[] { "v_ilev_gasdoor", "v_ilev_gasdoor_r" };
                    break;
                case ShopBrand.RobsLiquor:
                    doublePairs = new[]
                    {
                        new[] { "v_ilev_247door", "v_ilev_247door_r" },
                        new[] { "v_ilev_gasdoor", "v_ilev_gasdoor_r" }
                    };
                    singleModels = new[] { "v_ilev_ml_door1", "v_ilev_gc_door01", "v_ilev_fh_frontdoor" };
                    break;
                default:
                    doublePairs = new[]
                    {
                        new[] { "v_ilev_csr_door_l", "v_ilev_csr_door_r" },
                        new[] { "v_ilev_247door", "v_ilev_247door_r" }
                    };
                    singleModels = new[] { "v_ilev_ml_door1", "v_ilev_gc_door01", "v_ilev_fh_frontdoor" };
                    break;
            }

            for (int i = 0; i < doublePairs.Length; i++)
            {
                if (TryFindDoorProp(store, doublePairs[i][0], out int leftHandle, out uint leftHash, out Vector3 leftPos) &&
                    TryFindDoorProp(store, doublePairs[i][1], out int rightHandle, out uint rightHash, out Vector3 rightPos))
                {
                    _detectedDoors.Add(new DetectedDoor(leftHandle, leftHash, leftPos));
                    _detectedDoors.Add(new DetectedDoor(rightHandle, rightHash, rightPos));
                    UnlockDetectedDoors();

                    return fallback.WithDetectedDoubleDoor(leftPos.X, leftPos.Y, rightPos.X, rightPos.Y);
                }
            }

            for (int i = 0; i < singleModels.Length; i++)
            {
                if (TryFindDoorProp(store, singleModels[i], out int doorHandle, out uint doorHash, out Vector3 doorPos))
                {
                    _detectedDoors.Add(new DetectedDoor(doorHandle, doorHash, doorPos));
                    UnlockDetectedDoors();

                    return fallback.WithDetectedSingleDoor(doorPos.X, doorPos.Y);
                }
            }

            return fallback;
        }

        private void UnlockDetectedDoors()
        {
            for (int i = 0; i < _detectedDoors.Count; i++)
            {
                DetectedDoor door = _detectedDoors[i];
                EvoVNatives.SetStateOfClosestDoorOfType(
                    unchecked((int)door.ModelHash),
                    door.Position.X,
                    door.Position.Y,
                    door.Position.Z,
                    false,
                    0f,
                    false);
            }
        }

        private void ReleaseDoorCollisionForPed(int pedHandle)
        {
            if (pedHandle == 0 || _detectedDoors.Count == 0)
            {
                return;
            }

            for (int i = 0; i < _detectedDoors.Count; i++)
            {
                int doorHandle = _detectedDoors[i].Handle;
                if (doorHandle != 0)
                {
                    EvoVNatives.SetEntityNoCollisionEntity(pedHandle, doorHandle, false);
                }
            }
        }

        private void DisableCollisionWithExistingShoppers(int newPedHandle)
        {
            if (newPedHandle == 0)
            {
                return;
            }

            for (int i = 0; i < _shoppers.Count; i++)
            {
                int otherHandle = _shoppers[i].PedHandle;
                if (otherHandle != 0 && otherHandle != newPedHandle)
                {
                    EvoVNatives.SetEntityNoCollisionEntity(newPedHandle, otherHandle, false);
                    EvoVNatives.SetEntityNoCollisionEntity(otherHandle, newPedHandle, false);
                }
            }
        }

        private static bool TryFindDoorProp(
            ShopLocation store,
            string modelName,
            out int handle,
            out uint modelHash,
            out Vector3 position)
        {
            handle = 0;
            modelHash = 0u;
            position = Vector3.Zero;
            uint hash = EvoVNatives.GetHashKey(modelName);
            if (hash == 0u)
            {
                return false;
            }

            int found = EvoVNatives.GetClosestObjectOfType(store.CounterX, store.CounterY, store.CounterZ, 16.0f, hash);
            if (found == 0)
            {
                return false;
            }

            Entity entity = Entity.FromHandle(found);
            if (entity == null || !entity.Exists())
            {
                return false;
            }

            handle = found;
            modelHash = hash;
            position = entity.Position;
            return true;
        }

        private void PromoteQueueSlots(long nowMs)
        {
            if (!IsSlotOccupied(0))
            {
                AmbientShopper slot1 = FindBySlot(1);
                if (slot1 != null)
                {
                    slot1.QueueSlot = 0;
                    if (slot1.State == AmbientShopperState.WaitingInQueue)
                    {
                        ShopShiftPoint pt = GetQueuePoint(0);
                        EvoVNatives.TaskGoStraightToCoord(slot1.PedHandle, pt.X, pt.Y, pt.Z, 1.05f, (int)WalkToQueueTimeoutMs, pt.Heading, 0.35f);
                        slot1.State = AmbientShopperState.WalkingToQueue;
                        slot1.StateDeadlineMs = nowMs + WalkToQueueTimeoutMs;
                    }
                }
            }

            if (!IsSlotOccupied(1))
            {
                AmbientShopper slot2 = FindBySlot(2);
                if (slot2 != null)
                {
                    slot2.QueueSlot = 1;
                }
            }
        }

        private int FindNextOpenQueueSlot()
        {
            if (!IsSlotOccupied(0)) return 0;
            if (!IsSlotOccupied(1)) return 1;
            return 2;
        }

        private bool IsSlotOccupied(int slot)
        {
            return FindBySlot(slot) != null;
        }

        private AmbientShopper FindBySlot(int slot)
        {
            for (int i = 0; i < _shoppers.Count; i++)
            {
                if (_shoppers[i].QueueSlot == slot)
                {
                    return _shoppers[i];
                }
            }

            return null;
        }

        private ShopShiftPoint GetQueuePoint(int slot)
        {
            if (slot <= 0) return _waypoints.CounterSlot;
            if (slot == 1) return _waypoints.QueueSlot2;
            return _waypoints.QueueSlot3;
        }

        private int CountActiveShoppers()
        {
            int count = 0;
            for (int i = 0; i < _shoppers.Count; i++)
            {
                if (_shoppers[i].QueueSlot != -1)
                {
                    count++;
                }
            }

            return count;
        }

        private void CleanupAllShoppers()
        {
            for (int i = 0; i < _shoppers.Count; i++)
            {
                DeletePedHandle(_shoppers[i].PedHandle);
            }

            _shoppers.Clear();
        }

        private void ReleaseRequestedModel()
        {
            if (_requestedModelHash == 0u)
            {
                return;
            }

            try
            {
                EvoVNatives.SetModelAsNoLongerNeeded(unchecked((int)_requestedModelHash));
            }
            catch
            {
                // Ignore cleanup errors.
            }

            _requestedModelHash = 0u;
        }

        private static Ped ResolveLivePed(int handle)
        {
            if (handle == 0)
            {
                return null;
            }

            Ped ped = Entity.FromHandle(handle) as Ped;
            return ped != null && ped.Exists() && !ped.IsDead ? ped : null;
        }

        private static void DeletePedHandle(int handle)
        {
            if (handle == 0)
            {
                return;
            }

            try
            {
                Ped ped = Entity.FromHandle(handle) as Ped;
                if (ped != null && ped.Exists())
                {
                    ped.Delete();
                }
                else
                {
                    EvoVNatives.SetPedAsNoLongerNeeded(handle);
                }
            }
            catch
            {
                // Ignore cleanup errors during abort.
            }
        }

        private static float DistanceSq2D(Vector3 pos, ShopShiftPoint pt)
        {
            float dx = pos.X - pt.X;
            float dy = pos.Y - pt.Y;
            return dx * dx + dy * dy;
        }
    }
}
