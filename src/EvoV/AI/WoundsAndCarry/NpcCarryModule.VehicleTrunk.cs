using System;
using System.Collections.Generic;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.UI;
using GTA;
using GTA.Math;
using Control = GTA.Control;

namespace EvoV.AI
{
    public sealed partial class NpcCarryModule
    {
        private void UpdateStandaloneTrunkInteraction(
            Ped player,
            bool playerExists,
            bool playerDead,
            bool playerInVehicle,
            bool playerRagdoll,
            bool playerInWater,
            long nowMs)
        {
            if (!playerExists || playerDead || playerInVehicle || playerRagdoll || playerInWater ||
                IsBlockingUiOpen() || IsExternalUiBlocked())
            {
                _cachedTrunkVehHandle = 0;
                if (_carryMenuUi.IsOpen)
                {
                    _carryMenuUi.Close();
                }

                return;
            }

            Vehicle trunkVeh = null;
            Vector3 trunkAnchorPos = Vector3.Zero;
            bool shouldProbe = _carryMenuUi.IsOpen || _lastTrunkProbeMs == 0L || (nowMs - _lastTrunkProbeMs >= TrunkProbeIntervalMs);
            if (shouldProbe)
            {
                _lastTrunkProbeMs = nowMs;
                Vehicle found = FindNearbyVehicleAccess(
                    player,
                    out CarryVehicleTargetKind closestTarget,
                    out VehicleSeat _,
                    out Vector3 anchorPos);
                if (found != null && closestTarget == CarryVehicleTargetKind.Trunk)
                {
                    trunkVeh = found;
                    trunkAnchorPos = anchorPos;
                    _cachedTrunkVehHandle = found.Handle;
                    _cachedTrunkAnchorPos = anchorPos;
                }
                else
                {
                    _cachedTrunkVehHandle = 0;
                }
            }
            else if (_cachedTrunkVehHandle != 0)
            {
                var cached = Entity.FromHandle(_cachedTrunkVehHandle) as Vehicle;
                if (cached != null && cached.Exists() && !cached.IsDead)
                {
                    trunkVeh = cached;
                    trunkAnchorPos = _cachedTrunkAnchorPos;
                }
                else
                {
                    _cachedTrunkVehHandle = 0;
                }
            }

            if (trunkVeh == null)
            {
                if (_carryMenuUi.IsOpen && _menuOpenedForTrunkOnly)
                {
                    _carryMenuUi.Close();
                }

                return;
            }

            _hasNearbyTrunkPrompt = true;
            bool trunkIsOpen = IsTrunkOpen(trunkVeh.Handle);
            bool trunkHasBody = _trunkBodiesByVehicle.ContainsKey(trunkVeh.Handle);
            string vehLabel = FormatVehicleLabel(trunkVeh);
            CarryActionOption[] trunkOptions = NpcCarryEvaluator.BuildTrunkMenuOptions(trunkIsOpen, trunkHasBody);

            if (_carryMenuUi.IsOpen && _menuOpenedForTrunkOnly)
            {
                if (trunkOptions.Length <= 1)
                {
                    _carryMenuUi.Close();
                    return;
                }

                _carryMenuUi.UpdateOptions("BAGASI", vehLabel, trunkOptions);
                _carryMenuUi.UpdateAndDraw(trunkAnchorPos, nowMs, out CarryActionType chosen, out bool cancelled);

                if (cancelled)
                {
                    _postActionGraceUntilMs = nowMs + 220L;
                    return;
                }

                if (chosen == CarryActionType.ToggleTrunk)
                {
                    ToggleVehicleTrunk(trunkVeh.Handle);
                    _postActionGraceUntilMs = nowMs + PostActionGraceMs;
                }
                else if (chosen == CarryActionType.TakeFromTrunk)
                {
                    TakeBodyFromTrunk(player, trunkVeh, nowMs);
                }

                return;
            }

            if (nowMs < _postActionGraceUntilMs)
            {
                return;
            }

            string promptTitle = trunkOptions.Length == 1
                ? trunkOptions[0].Title
                : "Bagasi";
            WorldPromptUi.TryDrawAtWorldPos(
                trunkAnchorPos,
                "E",
                promptTitle,
                string.Empty,
                trunkHasBody ? WorldPromptTone.Warning : WorldPromptTone.Primary);

            EvoVNatives.DisableControlAction(0, (int)Control.Context, true);
            bool openENow = Game.IsKeyPressed(Keys.E);
            bool openETriggered = (openENow && !_wasOpenEDown) ||
                                  EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Context);
            _wasOpenEDown = openENow;

            if (openETriggered && trunkOptions.Length > 0)
            {
                if (trunkOptions.Length == 1)
                {
                    if (trunkOptions[0].Action == CarryActionType.ToggleTrunk)
                    {
                        ToggleVehicleTrunk(trunkVeh.Handle);
                        _postActionGraceUntilMs = nowMs + PostActionGraceMs;
                    }
                    else if (trunkOptions[0].Action == CarryActionType.TakeFromTrunk)
                    {
                        TakeBodyFromTrunk(player, trunkVeh, nowMs);
                    }

                    _logger?.Debug(ModuleName, $"Direct-executed single trunk option ({trunkOptions[0].Action}) for vehicle {trunkVeh.Handle}.");
                }
                else
                {
                    _menuOpenedForTrunkOnly = true;
                    _menuTargetVehicleHandle = trunkVeh.Handle;
                    _menuTargetPassengerSeat = VehicleSeat.None;
                    _menuAnchorWorldPos = trunkAnchorPos;
                    _carryMenuUi.Open("BAGASI", vehLabel, trunkOptions, nowMs);
                    _logger?.Debug(ModuleName, $"Opened trunk menu for vehicle {trunkVeh.Handle} (hasBody={trunkHasBody}, open={trunkIsOpen}).");
                }
            }
        }

        private void ExecuteCarryAction(
            CarryActionType action,
            Ped player,
            Ped body,
            Vehicle nearbyVeh,
            VehicleSeat freePassengerSeat,
            long nowMs)
        {
            switch (action)
            {
                case CarryActionType.DropBody:
                    Drop(player, nowMs);
                    break;

                case CarryActionType.PutInTrunk:
                    if (nearbyVeh != null && nearbyVeh.Exists() && !_trunkBodiesByVehicle.ContainsKey(nearbyVeh.Handle))
                    {
                        PutBodyInTrunk(player, body, nearbyVeh, nowMs);
                    }
                    break;

                case CarryActionType.PutInPassengerSeat:
                    if (nearbyVeh != null && nearbyVeh.Exists() && freePassengerSeat != VehicleSeat.None)
                    {
                        PutBodyInPassengerSeat(player, body, nearbyVeh, freePassengerSeat, nowMs);
                    }
                    break;

                case CarryActionType.ToggleTrunk:
                    if (nearbyVeh != null && nearbyVeh.Exists())
                    {
                        ToggleVehicleTrunk(nearbyVeh.Handle);
                        _postActionGraceUntilMs = nowMs + 250L;
                    }
                    break;
            }
        }

        private void PutBodyInTrunk(Ped player, Ped body, Vehicle vehicle, long nowMs)
        {
            if (player == null || !player.Exists() || body == null || !body.Exists() || vehicle == null || !vehicle.Exists())
            {
                return;
            }

            int carriedHandle = _carriedHandle;
            int carriedModelHash = _carriedModelHash;
            bool wasDead = _wasDeadAtPickup;
            bool tempResurrected = _tempResurrected;
            bool storedSuccessfully = false;

            try
            {
                EvoVNatives.SetVehicleDoorOpen(vehicle.Handle, TrunkDoorIndex, false, false);

                EvoVNatives.StopAnimTask(player.Handle, ShoulderCarrierDict, ShoulderCarrierClip, -4.0f);
                EvoVNatives.ClearPedSecondaryTask(player.Handle);
                EvoVNatives.ClearPedTasksImmediately(player.Handle);

                // Stop the dangling firemans_carry clip so limbs do not hang down beneath the bumper.
                EvoVNatives.StopAnimTask(body.Handle, ShoulderCarriedDict, ShoulderCarriedClip, -4.0f);
                EvoVNatives.ClearPedSecondaryTask(body.Handle);
                EvoVNatives.ClearPedTasksImmediately(body.Handle);
                EvoVNatives.DetachEntity(body.Handle, false, false);
                EvoVNatives.SetEntityCollision(body.Handle, false, true);
                EvoVNatives.SetPedCanRagdoll(body.Handle, false);
                EvoVNatives.SetBlockingOfNonTemporaryEvents(body.Handle, true);

                Vector3 localOffset = ComputeTrunkStowLocalOffset(vehicle);
                EvoVNatives.AttachEntityToEntity(
                    body.Handle,
                    vehicle.Handle,
                    0,
                    localOffset,
                    TrunkStowRotation,
                    useBasicAttachIfPed: true,
                    attachOffsetIsRelative: true);

                body.IsVisible = IsTrunkOpen(vehicle.Handle);

                _trunkBodiesByVehicle[vehicle.Handle] = new TrunkStoredBody
                {
                    VehicleHandle = vehicle.Handle,
                    PedHandle = body.Handle,
                    PedModelHash = carriedModelHash,
                    WasDead = wasDead,
                    TempResurrected = tempResurrected,
                    LocalOffset = localOffset
                };
                storedSuccessfully = true;

                ScheduleDoorClose(vehicle.Handle, TrunkDoorIndex, nowMs + 750L);
                EvoVToast.Post("~g~EvoV:~s~ Tubuh dimasukkan ke bagasi.", false);
                _logger?.Debug(ModuleName, $"Stowed ped {body.Handle} into trunk of vehicle {vehicle.Handle}.");
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Failed to stow body in trunk.", ex);
            }
            finally
            {
                // Keep registry IsBeingCarried pinned while stowed so AI/loot/interaction ignore the body.
                if (carriedHandle != 0 && !storedSuccessfully)
                {
                    _registry.SetBeingCarried(carriedHandle, false);
                }

                _carriedHandle = 0;
                _carriedModelHash = 0;
                _pose = CarryPose.None;
                _wasDeadAtPickup = false;
                _tempResurrected = false;
                _postActionGraceUntilMs = nowMs + PostActionGraceMs;
                ResetLoadState();
            }
        }

        private void TakeBodyFromTrunk(Ped player, Vehicle vehicle, long nowMs)
        {
            if (player == null || !player.Exists() || vehicle == null || !vehicle.Exists())
            {
                return;
            }

            if (!_trunkBodiesByVehicle.TryGetValue(vehicle.Handle, out TrunkStoredBody stored))
            {
                return;
            }

            _trunkBodiesByVehicle.Remove(vehicle.Handle);
            EvoVNatives.SetVehicleDoorOpen(vehicle.Handle, TrunkDoorIndex, false, false);
            ScheduleDoorClose(vehicle.Handle, TrunkDoorIndex, nowMs + 750L);

            var body = Entity.FromHandle(stored.PedHandle) as Ped;
            if (body == null || !body.Exists() ||
                !NpcCarryEvaluator.MatchesCarriedBody(true, stored.PedModelHash, body.Model.Hash))
            {
                if (stored.PedHandle != 0)
                {
                    _registry.SetBeingCarried(stored.PedHandle, false);
                }

                _postActionGraceUntilMs = nowMs + PostActionGraceMs;
                return;
            }

            body.IsVisible = true;
            EvoVNatives.DetachEntity(body.Handle, false, false);
            Vector3 behindPos = player.Position + player.ForwardVector * 0.4f;
            EvoVNatives.SetEntityCoordsNoOffset(body.Handle, behindPos.X, behindPos.Y, behindPos.Z);

            // Preserve original death/resurrection tracking while transitioning back to shoulder carry
            StartCarry(player, body, CarryPose.Shoulder, forceWasDead: stored.WasDead, alreadyTempResurrected: stored.TempResurrected);
            _postActionGraceUntilMs = nowMs + PostActionGraceMs;
            _logger?.Debug(ModuleName, $"Removed ped {body.Handle} from trunk of vehicle {vehicle.Handle}.");
        }

        private void PutBodyInPassengerSeat(Ped player, Ped body, Vehicle vehicle, VehicleSeat seat, long nowMs)
        {
            if (player == null || !player.Exists() || body == null || !body.Exists() || vehicle == null || !vehicle.Exists())
            {
                return;
            }

            int carriedHandle = _carriedHandle;
            int doorIndex = MapSeatToDoorIndex(seat);

            try
            {
                if (doorIndex >= 0)
                {
                    EvoVNatives.SetVehicleDoorOpen(vehicle.Handle, doorIndex, false, false);
                }

                EvoVNatives.StopAnimTask(player.Handle, ShoulderCarrierDict, ShoulderCarrierClip, -4.0f);
                EvoVNatives.ClearPedSecondaryTask(player.Handle);
                EvoVNatives.ClearPedTasksImmediately(player.Handle);

                EvoVNatives.StopAnimTask(body.Handle, ShoulderCarriedDict, ShoulderCarriedClip, -4.0f);
                EvoVNatives.ClearPedSecondaryTask(body.Handle);
                EvoVNatives.DetachEntity(body.Handle, false, false);
                EvoVNatives.SetEntityCollision(body.Handle, true, true);
                EvoVNatives.SetPedCanRagdoll(body.Handle, true);
                EvoVNatives.ClearPedTasksImmediately(body.Handle);

                // Seat the ped while still playable (temp-resurrected if dead), then restore death if needed.
                EvoVNatives.SetPedIntoVehicle(body.Handle, vehicle.Handle, (int)seat);
                EvoVNatives.SetBlockingOfNonTemporaryEvents(body.Handle, true);

                if (_tempResurrected || _wasDeadAtPickup)
                {
                    body.IsInvincible = false;
                    EvoVNatives.SetEntityHealth(body.Handle, 0);
                }
                else
                {
                    bool isRestrained = _registry.TryGetState(body.Handle, out NpcTrackedState st) &&
                                        st.CurrentState == NpcBehaviorState.Restrained;
                    if (isRestrained)
                    {
                        EvoVNatives.SetEnableHandcuffs(body.Handle, true);
                    }
                }

                if (doorIndex >= 0)
                {
                    ScheduleDoorClose(vehicle.Handle, doorIndex, nowMs + 650L);
                }

                EvoVToast.Post("~g~EvoV:~s~ Tubuh dimasukkan ke kursi penumpang.", false);
                _logger?.Debug(ModuleName, $"Placed ped {body.Handle} into passenger seat {seat} of vehicle {vehicle.Handle}.");
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Failed to place body in passenger seat.", ex);
            }
            finally
            {
                if (carriedHandle != 0)
                {
                    _registry.SetBeingCarried(carriedHandle, false);
                }

                _carriedHandle = 0;
                _carriedModelHash = 0;
                _pose = CarryPose.None;
                _wasDeadAtPickup = false;
                _tempResurrected = false;
                _postActionGraceUntilMs = nowMs + PostActionGraceMs;
                ResetLoadState();
            }
        }

        private void ToggleVehicleTrunk(int vehicleHandle)
        {
            if (vehicleHandle == 0 || !EvoVNatives.DoesEntityExist(vehicleHandle))
            {
                return;
            }

            if (IsTrunkOpen(vehicleHandle))
            {
                EvoVNatives.SetVehicleDoorShut(vehicleHandle, TrunkDoorIndex, false);
                _logger?.Debug(ModuleName, $"Closed trunk of vehicle {vehicleHandle}.");
            }
            else
            {
                EvoVNatives.SetVehicleDoorOpen(vehicleHandle, TrunkDoorIndex, false, false);
                _logger?.Debug(ModuleName, $"Opened trunk of vehicle {vehicleHandle}.");
            }
        }

        private static bool IsTrunkOpen(int vehicleHandle)
        {
            return vehicleHandle != 0 && EvoVNatives.GetVehicleDoorAngleRatio(vehicleHandle, TrunkDoorIndex) > 0.1f;
        }

        private void ScheduleDoorClose(int vehicleHandle, int doorIndex, long closeAtMs)
        {
            for (int i = 0; i < _pendingDoorCloses.Count; i++)
            {
                if (_pendingDoorCloses[i].VehicleHandle == vehicleHandle &&
                    _pendingDoorCloses[i].DoorIndex == doorIndex)
                {
                    _pendingDoorCloses[i].CloseAtMs = closeAtMs;
                    return;
                }
            }

            _pendingDoorCloses.Add(new PendingDoorClose
            {
                VehicleHandle = vehicleHandle,
                DoorIndex = doorIndex,
                CloseAtMs = closeAtMs
            });
        }

        private void TickPendingDoorCloses(long nowMs)
        {
            for (int i = _pendingDoorCloses.Count - 1; i >= 0; i--)
            {
                PendingDoorClose item = _pendingDoorCloses[i];
                if (nowMs < item.CloseAtMs)
                {
                    continue;
                }

                if (item.VehicleHandle != 0 && EvoVNatives.DoesEntityExist(item.VehicleHandle))
                {
                    EvoVNatives.SetVehicleDoorShut(item.VehicleHandle, item.DoorIndex, false);
                }

                _pendingDoorCloses.RemoveAt(i);
            }
        }

        private void MaintainTrunkBodies()
        {
            if (_trunkBodiesByVehicle.Count == 0)
            {
                return;
            }

            _pruneVehBuffer.Clear();
            foreach (KeyValuePair<int, TrunkStoredBody> kv in _trunkBodiesByVehicle)
            {
                TrunkStoredBody stored = kv.Value;
                var veh = Entity.FromHandle(stored.VehicleHandle) as Vehicle;
                var body = Entity.FromHandle(stored.PedHandle) as Ped;

                if (veh == null || !veh.Exists() || veh.IsDead ||
                    body == null || !body.Exists() ||
                    !NpcCarryEvaluator.MatchesCarriedBody(true, stored.PedModelHash, body.Model.Hash))
                {
                    ReleaseTrunkBodyEntity(body, stored);

                    if (stored.PedHandle != 0)
                    {
                        _registry.SetBeingCarried(stored.PedHandle, false);
                    }

                    _pruneVehBuffer.Add(kv.Key);
                    continue;
                }

                if (!EvoVNatives.IsEntityAttachedToEntity(body.Handle, veh.Handle))
                {
                    EvoVNatives.AttachEntityToEntity(
                        body.Handle,
                        veh.Handle,
                        0,
                        stored.LocalOffset,
                        TrunkStowRotation,
                        useBasicAttachIfPed: true,
                        attachOffsetIsRelative: true);
                    EvoVNatives.SetEntityCollision(body.Handle, false, true);
                }

                // Hide the body completely while the trunk lid is closed so limbs never clip through the bumper.
                bool trunkOpen = IsTrunkOpen(veh.Handle);
                if (body.IsVisible != trunkOpen)
                {
                    body.IsVisible = trunkOpen;
                }
            }

            for (int i = 0; i < _pruneVehBuffer.Count; i++)
            {
                _trunkBodiesByVehicle.Remove(_pruneVehBuffer[i]);
            }
        }

        private void ClearAllTrunkBodies()
        {
            foreach (KeyValuePair<int, TrunkStoredBody> kv in _trunkBodiesByVehicle)
            {
                TrunkStoredBody stored = kv.Value;
                if (stored.PedHandle != 0)
                {
                    _registry.SetBeingCarried(stored.PedHandle, false);
                }

                var body = Entity.FromHandle(stored.PedHandle) as Ped;
                ReleaseTrunkBodyEntity(body, stored);
            }

            _trunkBodiesByVehicle.Clear();
        }

        private static void ReleaseTrunkBodyEntity(Ped body, TrunkStoredBody stored)
        {
            if (body == null || !body.Exists())
            {
                return;
            }

            body.IsVisible = true;
            EvoVNatives.DetachEntity(body.Handle, true, false);
            EvoVNatives.SetEntityCollision(body.Handle, true, true);
            EvoVNatives.SetPedCanRagdoll(body.Handle, true);
            EvoVNatives.SetEntityAsMissionEntity(body.Handle, false, false);

            if (stored.TempResurrected || stored.WasDead)
            {
                body.IsInvincible = false;
                EvoVNatives.SetEntityHealth(body.Handle, 0);
            }
        }

        private Vehicle FindNearbyVehicleAccess(
            Ped player,
            out CarryVehicleTargetKind closestTarget,
            out VehicleSeat freePassengerSeat,
            out Vector3 anchorWorldPos)
        {
            closestTarget = CarryVehicleTargetKind.None;
            freePassengerSeat = VehicleSeat.None;
            anchorWorldPos = Vector3.Zero;

            if (player == null || !player.Exists())
            {
                return null;
            }

            Vehicle[] vehicles = World.GetNearbyVehicles(player, VehicleScanRadiusMeters);
            if (vehicles == null || vehicles.Length == 0)
            {
                return null;
            }

            Vector3 playerPos = player.Position;
            Vehicle bestVehicle = null;
            float bestOverallDist = NpcCarryEvaluator.VehicleAccessRangeMeters + 0.001f;

            for (int i = 0; i < vehicles.Length; i++)
            {
                Vehicle veh = vehicles[i];
                if (veh == null || !veh.Exists() || veh.IsDead)
                {
                    continue;
                }

                // Skip locked vehicles (lock status 2 = locked, 3 = locked for player, 10 = locked no enter)
                int lockStatus = EvoVNatives.GetVehicleDoorLockStatus(veh.Handle);
                if (lockStatus == 2 || lockStatus == 3 || lockStatus == 10)
                {
                    continue;
                }

                // 1) Evaluate trunk access point (must have boot bone and not be a bike/bicycle/quad)
                bool hasValidTrunk = false;
                float trunkDist = float.MaxValue;
                Vector3 trunkPoint = Vector3.Zero;

                if (!veh.Model.IsBike && !veh.Model.IsBicycle && !veh.Model.IsQuadBike &&
                    !veh.Model.IsBoat && !veh.Model.IsHelicopter && !veh.Model.IsPlane)
                {
                    int bootBone = EvoVNatives.GetEntityBoneIndexByName(veh.Handle, "boot");
                    if (bootBone >= 0)
                    {
                        hasValidTrunk = true;
                        Vector3 bootPos = EvoVNatives.GetWorldPositionOfEntityBone(veh.Handle, bootBone);
                        Vector3 rearEdge = ComputeTrunkRearEdgeWorldPos(veh);
                        float dBoot = HorizontalDistance(playerPos, bootPos);
                        float dRear = HorizontalDistance(playerPos, rearEdge);
                        if (dRear < dBoot)
                        {
                            trunkDist = dRear;
                            trunkPoint = rearEdge + new Vector3(0f, 0f, 0.35f);
                        }
                        else
                        {
                            trunkDist = dBoot;
                            trunkPoint = bootPos + new Vector3(0f, 0f, 0.25f);
                        }
                    }
                }

                // 2) Evaluate closest free passenger door access point
                bool hasValidPassenger = false;
                float passengerDist = float.MaxValue;
                VehicleSeat bestSeatForVeh = VehicleSeat.None;
                Vector3 passengerPoint = Vector3.Zero;

                TryCheckPassengerSeat(veh, playerPos, VehicleSeat.Passenger, "door_pside_f", "seat_pside_f", new Vector3(0.95f, 0.25f, 0.2f), ref hasValidPassenger, ref passengerDist, ref bestSeatForVeh, ref passengerPoint);
                TryCheckPassengerSeat(veh, playerPos, VehicleSeat.LeftRear, "door_dside_r", "seat_dside_r", new Vector3(-0.95f, -0.75f, 0.2f), ref hasValidPassenger, ref passengerDist, ref bestSeatForVeh, ref passengerPoint);
                TryCheckPassengerSeat(veh, playerPos, VehicleSeat.RightRear, "door_pside_r", "seat_pside_r", new Vector3(0.95f, -0.75f, 0.2f), ref hasValidPassenger, ref passengerDist, ref bestSeatForVeh, ref passengerPoint);

                CarryVehicleTargetKind vehChoice = NpcCarryEvaluator.ResolveClosestVehicleTarget(
                    hasValidTrunk,
                    trunkDist,
                    hasValidPassenger,
                    passengerDist,
                    NpcCarryEvaluator.VehicleAccessRangeMeters);

                if (vehChoice == CarryVehicleTargetKind.None)
                {
                    continue;
                }

                float chosenDist = vehChoice == CarryVehicleTargetKind.Trunk ? trunkDist : passengerDist;
                if (chosenDist < bestOverallDist)
                {
                    bestOverallDist = chosenDist;
                    bestVehicle = veh;
                    closestTarget = vehChoice;
                    freePassengerSeat = vehChoice == CarryVehicleTargetKind.PassengerSeat ? bestSeatForVeh : VehicleSeat.None;
                    anchorWorldPos = vehChoice == CarryVehicleTargetKind.Trunk ? trunkPoint : passengerPoint;
                }
            }

            return bestVehicle;
        }

        private static void TryCheckPassengerSeat(
            Vehicle veh,
            Vector3 playerPos,
            VehicleSeat seat,
            string doorBoneName,
            string seatBoneName,
            Vector3 fallbackLocalOffset,
            ref bool hasValidPassenger,
            ref float bestDist,
            ref VehicleSeat bestSeat,
            ref Vector3 bestPoint)
        {
            if (!veh.IsSeatFree(seat))
            {
                return;
            }

            int boneIdx = EvoVNatives.GetEntityBoneIndexByName(veh.Handle, doorBoneName);
            if (boneIdx < 0)
            {
                boneIdx = EvoVNatives.GetEntityBoneIndexByName(veh.Handle, seatBoneName);
            }

            Vector3 point = boneIdx >= 0
                ? EvoVNatives.GetWorldPositionOfEntityBone(veh.Handle, boneIdx)
                : veh.GetOffsetPosition(fallbackLocalOffset);

            // Only accept seats that actually exist on this vehicle (rear seats on 2-door coupes have no bone)
            if (boneIdx < 0 && seat != VehicleSeat.Passenger)
            {
                return;
            }

            float dist = HorizontalDistance(playerPos, point);
            if (dist < bestDist)
            {
                hasValidPassenger = true;
                bestDist = dist;
                bestSeat = seat;
                bestPoint = point + new Vector3(0f, 0f, 0.35f);
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            float dz = a.Z - b.Z;
            if (Math.Abs(dz) > 1.5f)
            {
                return float.MaxValue;
            }

            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static Vector3 ComputeTrunkRearEdgeWorldPos(Vehicle veh)
        {
            try
            {
                (Vector3 rearBottomLeft, Vector3 _) = veh.Model.Dimensions;
                float rearY = rearBottomLeft.Y < -0.5f ? rearBottomLeft.Y : -2.1f;
                return veh.GetOffsetPosition(new Vector3(0f, rearY, 0.25f));
            }
            catch
            {
                return veh.GetOffsetPosition(new Vector3(0f, -2.1f, 0.25f));
            }
        }

        private static Vector3 ComputeTrunkStowLocalOffset(Vehicle veh)
        {
            try
            {
                (Vector3 rearBottomLeft, Vector3 _) = veh.Model.Dimensions;
                float stowY = rearBottomLeft.Y < -0.9f ? rearBottomLeft.Y + 0.78f : -1.45f;
                return new Vector3(0f, stowY, 0.40f);
            }
            catch
            {
                return new Vector3(0f, -1.45f, 0.40f);
            }
        }

        private static int MapSeatToDoorIndex(VehicleSeat seat)
        {
            switch (seat)
            {
                case VehicleSeat.Passenger:
                    return 1; // FrontRight
                case VehicleSeat.LeftRear:
                    return 2; // BackLeft
                case VehicleSeat.RightRear:
                    return 3; // BackRight
                default:
                    return -1;
            }
        }

        private static string FormatVehicleLabel(Vehicle veh)
        {
            if (veh == null || !veh.Exists())
            {
                return "KENDARAAN";
            }

            try
            {
                string name = veh.LocalizedName;
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name.ToUpperInvariant();
                }

                return veh.DisplayName ?? "KENDARAAN";
            }
            catch
            {
                return "KENDARAAN";
            }
        }
    }
}
