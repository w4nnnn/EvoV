using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Phone;
using GTA;
using GTA.Math;

namespace EvoV.AI
{
    public sealed partial class NpcInteractionModule
    {
        public bool IsProtectedCompanion(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return false;
            }

            if (_companions.ContainsKey(pedHandle))
            {
                return true;
            }

            return _npcRegistry != null && _npcRegistry.IsPlayerCompanion(pedHandle);
        }

        public IReadOnlyList<int> GetFollowingCompanionHandles()
        {
            if (_companions.Count == 0)
            {
                return Array.Empty<int>();
            }

            var result = new List<int>(_companions.Count);
            foreach (KeyValuePair<int, NpcCompanionRecord> entry in _companions)
            {
                NpcCompanionRecord rec = entry.Value;
                if (rec == null || rec.Mode != NpcCompanionMode.Following)
                {
                    continue;
                }

                int handle = entry.Key;
                if (_npcRegistry != null &&
                    _npcRegistry.States.TryGetValue(handle, out NpcTrackedState tracked) &&
                    (tracked.IsBeingCarried || tracked.CurrentState == NpcBehaviorState.Restrained))
                {
                    continue;
                }

                try
                {
                    Ped ped = Entity.FromHandle(handle) as Ped;
                    if (ped != null && ped.Exists() && !ped.IsDead)
                    {
                        result.Add(handle);
                    }
                }
                catch
                {
                    // Skip invalid ped handle
                }
            }

            return result;
        }

        private void EnrollOrUpdateCompanion(Ped target, NpcContextSnapshot snapshot, NpcCompanionMode mode)
        {
            if (!_companions.TryGetValue(target.Handle, out NpcCompanionRecord rec))
            {
                rec = new NpcCompanionRecord
                {
                    PedHandle = target.Handle,
                    Archetype = snapshot.Archetype,
                    Personality = snapshot.Personality,
                    TrustScore = snapshot.TrustScore
                };
                _companions[target.Handle] = rec;

                target.IsPersistent = true;
                target.BlockPermanentEvents = true;
                _npcRegistry?.SetPlayerCompanion(target.Handle, true);

                try
                {
                    EvoVNatives.SetPedFleeAttributes(target.Handle, 0, false);
                    EvoVNatives.ClearEntityLastDamageEntity(target.Handle);
                    target.Task.ClearAll();
                }
                catch
                {
                    // Best-effort fear cleanup
                }

                int blip = EvoVNatives.AddBlipForEntity(target.Handle);
                if (blip != 0)
                {
                    EvoVNatives.SetBlipSprite(blip, 1);
                    EvoVNatives.SetBlipColour(blip, 2); // Mint/Green companion dot
                    _companionBlips[target.Handle] = blip;
                }
            }

            rec.Mode = mode;
            rec.LastTaskRefreshMs = _lastNowMs;
        }

        private void ReleaseCompanion(int pedHandle, bool wanderAfter)
        {
            _companions.Remove(pedHandle);
            _npcRegistry?.SetPlayerCompanion(pedHandle, false);

            if (_companionBlips.TryGetValue(pedHandle, out int blip))
            {
                _companionBlips.Remove(pedHandle);
                try
                {
                    EvoVNatives.RemoveBlip(blip);
                }
                catch
                {
                    // Non-fatal
                }
            }

            try
            {
                Ped ped = Entity.FromHandle(pedHandle) as Ped;
                if (ped != null && ped.Exists())
                {
                    // Wipe GTA V native fear/flee state before re-enabling permanent events so
                    // the dismissed companion calmly walks away instead of bolting in panic.
                    EvoVNatives.SetPedFleeAttributes(ped.Handle, 0, false);
                    EvoVNatives.ClearEntityLastDamageEntity(ped.Handle);
                    ped.Task.ClearAll();
                    ped.Task.ClearSecondary();

                    ped.BlockPermanentEvents = false;
                    ped.IsPersistent = false;
                    if (wanderAfter && ped.IsAlive)
                    {
                        ped.Task.Wander();
                    }

                    EvoVNatives.SetPedAsNoLongerNeeded(ped.Handle);
                }
            }
            catch
            {
                // Non-fatal cleanup
            }
        }

        private void ReleaseAllCompanions()
        {
            if (_companions.Count == 0 && _companionBlips.Count == 0)
            {
                return;
            }

            _pruneBuffer.Clear();
            foreach (int handle in _companions.Keys)
            {
                _pruneBuffer.Add(handle);
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                ReleaseCompanion(_pruneBuffer[i], wanderAfter: false);
            }

            _pruneBuffer.Clear();
            foreach (int handle in _companionBlips.Keys)
            {
                _pruneBuffer.Add(handle);
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                if (_companionBlips.TryGetValue(_pruneBuffer[i], out int blip))
                {
                    try { EvoVNatives.RemoveBlip(blip); } catch { }
                }
            }

            _companionBlips.Clear();
            _companions.Clear();
        }

        private void UpdateCompanions(long nowMs, Ped player)
        {
            if (_companions.Count == 0)
            {
                return;
            }

            _pruneBuffer.Clear();
            int slotIndex = 0;
            bool playerInVehicle = player.IsInVehicle();
            Vehicle playerVeh = playerInVehicle ? player.CurrentVehicle : null;

            foreach (KeyValuePair<int, NpcCompanionRecord> entry in _companions)
            {
                int handle = entry.Key;
                NpcCompanionRecord rec = entry.Value;
                Ped ped = Entity.FromHandle(handle) as Ped;

                bool stayingHome = rec.Mode == NpcCompanionMode.StayingAtSafehouse;
                if (ped == null || !ped.Exists() || ped.IsDead ||
                    (!stayingHome && Vector3.Distance(player.Position, ped.Position) > CompanionMaxDistanceMeters))
                {
                    _pruneBuffer.Add(handle);
                    continue;
                }

                if (_npcRegistry != null && _npcRegistry.States.TryGetValue(handle, out NpcTrackedState tracked) &&
                    (tracked.IsBeingCarried || tracked.CurrentState == NpcBehaviorState.Restrained))
                {
                    _pruneBuffer.Add(handle);
                    continue;
                }

                if (stayingHome || rec.Mode == NpcCompanionMode.Waiting)
                {
                    slotIndex++;
                    continue;
                }

                if (rec.Mode == NpcCompanionMode.Guarding)
                {
                    TryDefendPlayerWhileGuarding(ped, player, rec, nowMs);
                    slotIndex++;
                    continue;
                }

                if (rec.Mode == NpcCompanionMode.DrivingToWaypoint)
                {
                    TickCompanionDriveToWaypoint(ped, player, rec, nowMs);
                    slotIndex++;
                    continue;
                }

                if (rec.IsAggressiveCombat)
                {
                    TryDefendPlayerWhileGuarding(ped, player, rec, nowMs);
                }

                try
                {
                    if (playerInVehicle && playerVeh != null && playerVeh.Exists())
                    {
                        if (!ped.IsInVehicle(playerVeh))
                        {
                            float distToCar = Vector3.Distance(ped.Position, playerVeh.Position);
                            if (distToCar < 35f && nowMs - rec.LastTaskRefreshMs >= 2500)
                            {
                                VehicleSeat seat = FindFreePassengerSeat(playerVeh);
                                if (seat != VehicleSeat.None)
                                {
                                    ped.Task.EnterVehicle(playerVeh, seat, 10000, 2.2f);
                                    rec.LastTaskRefreshMs = nowMs;
                                }
                            }
                        }
                    }
                    else
                    {
                        if (ped.IsInVehicle())
                        {
                            ped.Task.LeaveVehicle();
                            rec.LastTaskRefreshMs = nowMs;
                        }
                        else
                        {
                            float dist = Vector3.Distance(player.Position, ped.Position);
                            if (dist > 3.6f && nowMs - rec.LastTaskRefreshMs >= 1500)
                            {
                                IssueFollowOrder(ped, player, slotIndex);
                                rec.LastTaskRefreshMs = nowMs;
                            }
                        }
                    }
                }
                catch
                {
                    // Non-fatal companion tick error
                }

                slotIndex++;
            }

            for (int i = 0; i < _pruneBuffer.Count; i++)
            {
                ReleaseCompanion(_pruneBuffer[i], wanderAfter: false);
            }
        }

        private static void IssueFollowOrder(Ped ped, Ped player, int slotIndex)
        {
            Vector3 right = player.RightVector;
            Vector3 forward = player.ForwardVector;
            float sideSign = (slotIndex % 2 == 0) ? 1.25f : -1.25f;
            Vector3 targetPos = player.Position - forward * 1.9f + right * sideSign;
            float dist = Vector3.Distance(ped.Position, targetPos);
            float speed = dist > 9f ? 2.4f : (dist > 5f ? 1.85f : 1.35f);
            EvoVNatives.TaskFollowNavMeshToCoord(ped.Handle, targetPos.X, targetPos.Y, targetPos.Z, speed, -1);
        }

        private void RallyNearbyBackup(Ped caller, Ped player)
        {
            try
            {
                Ped[] nearby = World.GetNearbyPeds(caller, 35f);
                if (nearby == null || nearby.Length == 0)
                {
                    return;
                }

                int rallied = 0;
                for (int i = 0; i < nearby.Length && rallied < 3; i++)
                {
                    Ped ally = nearby[i];
                    if (ally == null || !ally.Exists() || ally.IsDead || !ally.IsHuman ||
                        ally.Handle == player.Handle || ally.Handle == caller.Handle ||
                        _companions.ContainsKey(ally.Handle))
                    {
                        continue;
                    }

                    if (_npcRegistry != null && _npcRegistry.States.TryGetValue(ally.Handle, out NpcTrackedState st) &&
                        (st.IsBeingCarried || st.CurrentState == NpcBehaviorState.Restrained))
                    {
                        continue;
                    }

                    ForcePedAttackTarget(ally, player);
                    rallied++;
                }
            }
            catch
            {
                // Best-effort backup rally
            }
        }

        private void ForcePedAttackTarget(Ped attacker, Ped victim)
        {
            if (attacker == null || !attacker.Exists() || victim == null || !victim.Exists())
            {
                return;
            }

            try
            {
                // Register Combat state in NpcRegistry so NpcBrainModule crime/fear ticks do not overwrite the fight with TaskSmartFleePed
                if (_npcRegistry != null)
                {
                    _npcRegistry.ClearFearAndThreatState(attacker.Handle);
                    _npcRegistry.RequestStateTransition(attacker.Handle, NpcBehaviorState.Combat, _lastNowMs, 60000L, forceOverride: true);
                    _npcRegistry.MarkTaskDispatched(attacker.Handle, _lastNowMs);
                }

                // Disable flee instinct and force aggressive armed/melee combat engagement
                EvoVNatives.SetPedFleeAttributes(attacker.Handle, 0, false);
                EvoVNatives.SetPedCombatAttributes(attacker.Handle, 17, false); // BF_AlwaysFlee = false
                EvoVNatives.SetPedCombatAttributes(attacker.Handle, 0, true);   // BF_CanUseCover
                EvoVNatives.SetPedCombatAttributes(attacker.Handle, 46, true);  // BF_AlwaysFight
                EvoVNatives.SetPedCombatAttributes(attacker.Handle, 5, true);   // BF_CanFightArmedPedsWhenNotArmed
                EvoVNatives.SetPedCombatMovement(attacker.Handle, 2);           // Offensive

                Weapon bestWeapon = attacker.Weapons?.BestWeapon;
                bool hasRealWeapon = bestWeapon != null && bestWeapon.Hash != WeaponHash.Unarmed;
                EvoVNatives.SetPedCombatAbility(attacker.Handle, hasRealWeapon ? 2 : 1);
                EvoVNatives.SetPedAsEnemy(attacker.Handle, true);
                attacker.Task.ClearAll();

                if (hasRealWeapon)
                {
                    attacker.Weapons.Select(bestWeapon);
                    EvoVNatives.SetCurrentPedWeapon(attacker.Handle, (uint)bestWeapon.Hash, true);
                }

                EvoVNatives.TaskCombatPed(attacker.Handle, victim.Handle);
            }
            catch
            {
                // Best-effort
            }
        }

        private void TryDefendPlayerWhileGuarding(Ped guard, Ped player, NpcCompanionRecord rec, long nowMs)
        {
            if (nowMs - rec.LastTaskRefreshMs < 1500)
            {
                return;
            }

            try
            {
                Ped[] nearby = World.GetNearbyPeds(guard, 25f);
                if (nearby == null || nearby.Length == 0)
                {
                    return;
                }

                for (int i = 0; i < nearby.Length; i++)
                {
                    Ped other = nearby[i];
                    if (other == null || !other.Exists() || other.IsDead || !other.IsHuman ||
                        other.Handle == player.Handle || other.Handle == guard.Handle ||
                        _companions.ContainsKey(other.Handle))
                    {
                        continue;
                    }

                    if (other.IsInCombatAgainst(player))
                    {
                        EvoVNatives.SetPedFleeAttributes(guard.Handle, 0, false);
                        EvoVNatives.TaskCombatPed(guard.Handle, other.Handle);
                        rec.LastTaskRefreshMs = nowMs;
                        return;
                    }
                }
            }
            catch
            {
                // Non-fatal guard scan
            }
        }

        private void TickCompanionDriveToWaypoint(Ped driver, Ped player, NpcCompanionRecord rec, long nowMs)
        {
            try
            {
                if (World.WaypointBlip == null || !World.WaypointBlip.Exists())
                {
                    rec.Mode = NpcCompanionMode.Waiting;
                    return;
                }

                Vector3 dest = World.WaypointPosition;
                if (Vector3.Distance(driver.Position, dest) < 20f)
                {
                    rec.Mode = NpcCompanionMode.Waiting;
                    _ui.ShowDialogue("PENDAMPING", "Kita sudah sampai di tujuan waypoint.", nowMs, "SAMPAI", false);
                    return;
                }

                if (nowMs - rec.LastTaskRefreshMs < 2500)
                {
                    return;
                }

                Vehicle veh = rec.LastAssignedVehicleHandle != 0
                    ? Entity.FromHandle(rec.LastAssignedVehicleHandle) as Vehicle
                    : null;
                if (veh == null || !veh.Exists())
                {
                    veh = FindPlayerVehicle(player);
                }

                if (veh == null || !veh.Exists())
                {
                    rec.Mode = NpcCompanionMode.Following;
                    return;
                }

                if (!driver.IsInVehicle(veh))
                {
                    driver.Task.EnterVehicle(veh, VehicleSeat.Driver, 10000, 2.0f);
                    rec.LastTaskRefreshMs = nowMs;
                    return;
                }

                if (player.IsInVehicle(veh))
                {
                    driver.Task.DriveTo(veh, dest, 12f, VehicleDrivingFlags.DrivingModeStopForVehicles, 22f);
                    rec.LastTaskRefreshMs = nowMs;
                }
            }
            catch
            {
                // Non-fatal drive tick
            }
        }

    }
}
