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
        private void ApplyPhysicalAction(Ped target, Ped player, NpcContextSnapshot snapshot, NpcCommandIntent action)
        {
            try
            {
                switch (action)
                {
                    case NpcCommandIntent.Greet:
                        EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 4000);
                        break;

                    case NpcCommandIntent.Follow:
                        RemoveCoercedFollower(target.Handle);
                        EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.Following);
                        IssueFollowOrder(target, player, 0);
                        break;

                    case NpcCommandIntent.CoercedFollow:
                        StartCoercedFollow(target, player, snapshot);
                        break;

                    case NpcCommandIntent.CreateDistraction:
                        RemoveCoercedFollower(target.Handle);
                        StartNpcDistraction(target, player);
                        break;

                    case NpcCommandIntent.WaitHere:
                        EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.Waiting);
                        target.Task.ClearAll();
                        EvoVNatives.TaskStandStill(target.Handle, -1);
                        break;

                    case NpcCommandIntent.EnterVehicle:
                        Vehicle veh = FindPlayerVehicle(player);
                        if (veh != null && veh.Exists())
                        {
                            VehicleSeat seat = FindFreePassengerSeat(veh);
                            if (seat != VehicleSeat.None)
                            {
                                target.Task.EnterVehicle(veh, seat, 10000, 2.0f);
                                if (_companions.TryGetValue(target.Handle, out NpcCompanionRecord rec))
                                {
                                    rec.LastAssignedVehicleHandle = veh.Handle;
                                }
                            }
                        }
                        break;

                    case NpcCommandIntent.DriveToWaypoint:
                        Vehicle driveVeh = FindPlayerVehicle(player);
                        if (driveVeh != null && driveVeh.Exists() && World.WaypointBlip != null && World.WaypointBlip.Exists())
                        {
                            EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.DrivingToWaypoint);
                            if (_companions.TryGetValue(target.Handle, out NpcCompanionRecord driveRec))
                            {
                                driveRec.LastAssignedVehicleHandle = driveVeh.Handle;
                            }

                            if (!target.IsInVehicle(driveVeh))
                            {
                                target.Task.EnterVehicle(driveVeh, VehicleSeat.Driver, 12000, 2.0f);
                            }
                            else
                            {
                                target.Task.DriveTo(driveVeh, World.WaypointPosition, 12f, VehicleDrivingFlags.DrivingModeStopForVehicles, 22f);
                            }
                        }
                        break;

                    case NpcCommandIntent.GuardArea:
                        EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.Guarding);
                        target.Task.ClearAll();
                        EvoVNatives.TaskStandStill(target.Handle, -1);
                        break;

                    case NpcCommandIntent.CallPolice:
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        bool canCall = CanPedReportPolice(target, snapshot != null && snapshot.Archetype == NpcArchetype.Police, materializeLoot: true);
                        if (canCall)
                        {
                            int playerId = EvoVNatives.GetPlayerId();
                            int curWanted = EvoVNatives.GetPlayerWantedLevel(playerId);
                            int nextWanted = Math.Min(3, Math.Max(1, curWanted + 1));
                            EvoVNatives.SetPlayerWantedLevel(playerId, nextWanted, false);
                            EvoVNatives.SetPlayerWantedLevelNow(playerId);
                        }
                        else
                        {
                            string noPhoneSpeaker = snapshot != null ? NpcInteractionLabels.FormatSpeakerTitle(snapshot) : "Warga";
                            _ui.ShowDialogue(noPhoneSpeaker, "Korban tidak punya HP untuk melapor polisi!", _lastNowMs, "TANPA HP", isHostile: false);
                        }

                        target.Task.ClearAll();
                        EvoVNatives.TaskSmartFleePed(target.Handle, player.Handle, 150f, -1);
                        if (_npcRegistry != null)
                        {
                            _npcRegistry.RequestStateTransition(target.Handle, NpcBehaviorState.Fleeing, _lastNowMs, 15000, forceOverride: true);
                            _npcRegistry.MarkTaskDispatched(target.Handle, _lastNowMs);
                        }
                        break;

                    case NpcCommandIntent.CallBackup:
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        RallyNearbyBackup(target, player);
                        ForcePedAttackTarget(target, player);
                        break;

                    case NpcCommandIntent.GiveItem:
                        EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 4000);
                        break;

                    case NpcCommandIntent.HandsUp:
                        RemoveCoercedFollower(target.Handle);
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        EnsurePedSurrenderedForFrisk(target, snapshot);
                        target.Task.ClearAll();
                        EvoVNatives.TaskHandsUp(target.Handle, 12000, player.Handle, 12000);
                        _npcRegistry?.MarkTaskDispatched(target.Handle, _lastNowMs);
                        break;

                    case NpcCommandIntent.Flee:
                        RemoveCoercedFollower(target.Handle);
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        target.Task.ClearAll();
                        EvoVNatives.TaskSmartFleePed(target.Handle, player.Handle, 150f, -1);
                        if (_npcRegistry != null)
                        {
                            _npcRegistry.RequestStateTransition(target.Handle, NpcBehaviorState.Fleeing, _lastNowMs, 15000, forceOverride: true);
                            _npcRegistry.MarkTaskDispatched(target.Handle, _lastNowMs);
                        }
                        break;

                    case NpcCommandIntent.Attack:
                        RemoveCoercedFollower(target.Handle);
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        ForcePedAttackTarget(target, player);
                        break;

                    case NpcCommandIntent.Dismiss:
                        RemoveCoercedFollower(target.Handle);
                        _assignedTasksByPedHandle.Remove(target.Handle);
                        if (_companions.ContainsKey(target.Handle))
                        {
                            ReleaseCompanion(target.Handle, wanderAfter: true);
                        }
                        else
                        {
                            target.Task.Wander();
                        }
                        break;

                    case NpcCommandIntent.RequestHeal:
                        if (_inventoryService != null &&
                            _inventoryService.ApplyCashDelta(-NpcInteractionEngine.HealServiceCost, "npc-medical-heal"))
                        {
                            int medMoney = EvoVNatives.GetPedMoney(target.Handle);
                            EvoVNatives.SetPedMoney(target.Handle, medMoney + NpcInteractionEngine.HealServiceCost);
                            if (player.Health < player.MaxHealth)
                            {
                                player.Health = Math.Min(player.MaxHealth, player.Health + 75);
                            }
                        }

                        EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 4000);
                        break;

                    case NpcCommandIntent.HireGuard:
                        if (_inventoryService != null &&
                            _inventoryService.ApplyCashDelta(-NpcInteractionEngine.HireGuardCost, "npc-hire-guard"))
                        {
                            int guardMoney = EvoVNatives.GetPedMoney(target.Handle);
                            EvoVNatives.SetPedMoney(target.Handle, guardMoney + NpcInteractionEngine.HireGuardCost);
                            RemoveCoercedFollower(target.Handle);
                            EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.Following);
                            if (_companions.TryGetValue(target.Handle, out NpcCompanionRecord hiredRec))
                            {
                                hiredRec.IsAggressiveCombat = true;
                            }

                            IssueFollowOrder(target, player, 0);
                        }
                        break;

                    case NpcCommandIntent.AskRumor:
                    case NpcCommandIntent.Compliment:
                        EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 4000);
                        break;

                    case NpcCommandIntent.Bribe:
                        if (_inventoryService != null &&
                            _inventoryService.ApplyCashDelta(-NpcInteractionEngine.BribeCost, "npc-bribe"))
                        {
                            int bribeMoney = EvoVNatives.GetPedMoney(target.Handle);
                            EvoVNatives.SetPedMoney(target.Handle, bribeMoney + NpcInteractionEngine.BribeCost);

                            int pid = EvoVNatives.GetPlayerId();
                            if (EvoVNatives.GetPlayerWantedLevel(pid) > 0)
                            {
                                EvoVNatives.SetPlayerWantedLevel(pid, 0, false);
                                EvoVNatives.SetPlayerWantedLevelNow(pid);
                            }

                            EvoVNatives.ClearEntityLastDamageEntity(target.Handle);
                            target.Task.ClearAll();
                            EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 4000);
                        }
                        break;

                    case NpcCommandIntent.Hug:
                        EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 3500);
                        EvoVNatives.TaskStandStill(target.Handle, 2500);
                        break;

                    case NpcCommandIntent.Hangout:
                        if (player.Health < player.MaxHealth)
                        {
                            player.Health = Math.Min(player.MaxHealth, player.Health + 10);
                        }

                        EvoVNatives.TaskTurnPedToFaceEntity(target.Handle, player.Handle, 4500);
                        break;

                    case NpcCommandIntent.StayAtSafehouse:
                        EnrollOrUpdateCompanion(target, snapshot, NpcCompanionMode.StayingAtSafehouse);
                        target.Task.ClearAll();
                        EvoVNatives.TaskStandStill(target.Handle, -1);
                        break;

                    case NpcCommandIntent.ToggleCombatStance:
                        if (_companions.TryGetValue(target.Handle, out NpcCompanionRecord stanceRec))
                        {
                            stanceRec.IsAggressiveCombat = !stanceRec.IsAggressiveCombat;
                        }
                        break;

                    case NpcCommandIntent.LeaveVehicle:
                        if (target.IsInVehicle())
                        {
                            target.Task.LeaveVehicle();
                        }

                        if (_companions.TryGetValue(target.Handle, out NpcCompanionRecord leaveRec))
                        {
                            leaveRec.Mode = NpcCompanionMode.Waiting;
                            leaveRec.LastTaskRefreshMs = _lastNowMs;
                        }
                        break;

                    case NpcCommandIntent.ForceKneel:
                        RemoveCoercedFollower(target.Handle);
                        ReleaseCompanion(target.Handle, wanderAfter: false);
                        EnsurePedSurrenderedForFrisk(target, snapshot);
                        target.Task.ClearAll();
                        target.Task.Cower(20000);
                        _npcRegistry?.MarkTaskDispatched(target.Handle, _lastNowMs);
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, $"ApplyPhysicalAction({action}) failed for ped {target.Handle}.", ex);
            }
        }

        private void RemoveCoercedFollower(int pedHandle)
        {
            for (int i = _coercedFollowers.Count - 1; i >= 0; i--)
            {
                if (_coercedFollowers[i].PedHandle == pedHandle)
                {
                    _coercedFollowers.RemoveAt(i);
                }
            }
        }

        private bool IsPedCoercedFollowing(int pedHandle)
        {
            for (int i = 0; i < _coercedFollowers.Count; i++)
            {
                if (_coercedFollowers[i].PedHandle == pedHandle)
                {
                    return true;
                }
            }

            return false;
        }

        private void StartCoercedFollow(Ped target, Ped player, NpcContextSnapshot snapshot)
        {
            if (target == null || !target.Exists() || player == null || !player.Exists())
            {
                return;
            }

            ReleaseCompanion(target.Handle, wanderAfter: false);
            RemoveCoercedFollower(target.Handle);

            // Cancel any pending post-robbery timer while the victim is being marched under gunpoint.
            for (int i = _postRobberyReactions.Count - 1; i >= 0; i--)
            {
                if (_postRobberyReactions[i].PedHandle == target.Handle)
                {
                    _postRobberyReactions.RemoveAt(i);
                }
            }

            bool isCop = snapshot != null && snapshot.Archetype == NpcArchetype.Police;
            bool isGangOrSec = snapshot != null &&
                (snapshot.Archetype == NpcArchetype.GangMember || snapshot.Archetype == NpcArchetype.Security);
            bool willReportPolice = snapshot == null || snapshot.Archetype != NpcArchetype.GangMember;

            if (_npcRegistry != null)
            {
                Vector3 pos = target.Position;
                NpcTrackedState state = _npcRegistry.EnsureTracked(target.Handle, pos.X, pos.Y, pos.Z, isCop, isGangOrSec, _lastNowMs);
                if (state != null)
                {
                    state.ThreatPhase = ThreatPhase.Resolved;
                    state.PendingPostSurrenderReport = false;
                    state.HandsUpTaskActiveUntilMs = 0;
                    _npcRegistry.RequestStateTransition(target.Handle, NpcBehaviorState.Idle, _lastNowMs, 30000, forceOverride: true);
                }
            }

            try
            {
                EvoVNatives.SetPedFleeAttributes(target.Handle, 0, false);
                target.Task.ClearAll();
                IssueFollowOrder(target, player, 0);
                _npcRegistry?.MarkTaskDispatched(target.Handle, _lastNowMs);
            }
            catch
            {
                // Best-effort coerced follow
            }

            string speaker = snapshot != null ? NpcInteractionLabels.FormatSpeakerTitle(snapshot) : "Warga";
            _coercedFollowers.Add(new CoercedFollowRecord
            {
                Ped = target,
                PedHandle = target.Handle,
                SpeakerName = speaker,
                IsCop = isCop,
                WillReportPolice = willReportPolice,
                ExpiresAtMs = _lastNowMs + 28000,
                UnarmedSinceMs = 0,
                LastOrderRefreshMs = _lastNowMs
            });
        }

        private void UpdateCoercedFollowers(Ped player, long nowMs)
        {
            bool playerHasWeapon = false;
            try
            {
                Weapon w = player.Weapons?.Current;
                playerHasWeapon = w != null && w.Hash != WeaponHash.Unarmed;
            }
            catch
            {
                playerHasWeapon = false;
            }

            for (int i = _coercedFollowers.Count - 1; i >= 0; i--)
            {
                CoercedFollowRecord rec = _coercedFollowers[i];
                if (rec == null || rec.Ped == null || !rec.Ped.Exists() || rec.Ped.IsDead)
                {
                    _coercedFollowers.RemoveAt(i);
                    continue;
                }

                if (_npcRegistry != null && _npcRegistry.TryGetState(rec.PedHandle, out NpcTrackedState tracked))
                {
                    if (tracked.CurrentState == NpcBehaviorState.Surrendered ||
                        tracked.CurrentState == NpcBehaviorState.Restrained ||
                        tracked.IsBeingCarried ||
                        tracked.IsDeadOrInjured ||
                        tracked.CurrentState == NpcBehaviorState.Combat)
                    {
                        _coercedFollowers.RemoveAt(i);
                        continue;
                    }

                    tracked.PendingPostSurrenderReport = false;
                }

                bool playerInteracting =
                    (IsOpen && _activePed != null && _activePed.Handle == rec.PedHandle) ||
                    (_pendingAi != null && _pendingAi.TargetPed != null && _pendingAi.TargetPed.Handle == rec.PedHandle);
                if (playerInteracting)
                {
                    rec.ExpiresAtMs = Math.Max(rec.ExpiresAtMs, nowMs + 4000);
                    rec.UnarmedSinceMs = 0;
                    continue;
                }

                if (playerHasWeapon)
                {
                    rec.UnarmedSinceMs = 0;
                }
                else if (rec.UnarmedSinceMs == 0)
                {
                    rec.UnarmedSinceMs = nowMs;
                }

                float dist = Vector3.Distance(player.Position, rec.Ped.Position);
                bool unarmedTooLong = rec.UnarmedSinceMs > 0 && (nowMs - rec.UnarmedSinceMs >= 4000);
                bool expired = nowMs >= rec.ExpiresAtMs || dist > 14.0f || unarmedTooLong;

                if (expired)
                {
                    _coercedFollowers.RemoveAt(i);
                    if (_npcRegistry != null)
                    {
                        _npcRegistry.RequestStateTransition(rec.PedHandle, NpcBehaviorState.Fleeing, nowMs, 15000, forceOverride: true);
                    }

                    try
                    {
                        rec.Ped.Task.ClearAll();
                        EvoVNatives.TaskSmartFleePed(rec.Ped.Handle, player.Handle, 180f, -1);
                        EvoVNatives.PlayPedAmbientSpeechNative(rec.Ped.Handle, "GENERIC_FRIGHTENED_HIGH", "SPEECH_PARAMS_FORCE_NORMAL");
                    }
                    catch
                    {
                        // Best-effort flee
                    }

                    _npcRegistry?.MarkTaskDispatched(rec.PedHandle, nowMs);

                    if (rec.WillReportPolice)
                    {
                        bool hasPhone = CanPedReportPolice(rec.Ped, rec.IsCop, materializeLoot: true);
                        if (hasPhone)
                        {
                            SchedulePostRobberyReaction(rec.Ped, rec.SpeakerName, rec.IsCop, alreadyFleeing: true, willReportPolice: true);
                        }
                        else
                        {
                            _ui.ShowDialogue(rec.SpeakerName, "Korban kabur, tapi tidak punya HP untuk melapor polisi!", nowMs, "TANPA HP", isHostile: false);
                        }
                    }

                    continue;
                }

                if (dist > 3.2f && nowMs - rec.LastOrderRefreshMs >= 1600)
                {
                    try
                    {
                        IssueFollowOrder(rec.Ped, player, 0);
                        rec.LastOrderRefreshMs = nowMs;
                    }
                    catch
                    {
                        // Non-fatal follow refresh
                    }
                }
            }
        }

        private void StartNpcDistraction(Ped target, Ped player)
        {
            if (target == null || !target.Exists() || player == null || !player.Exists())
            {
                return;
            }

            ReleaseCompanion(target.Handle, wanderAfter: false);
            try
            {
                Vector3 awayDir = target.Position - player.Position;
                if (awayDir.Length() < 0.5f)
                {
                    awayDir = player.RightVector;
                }
                else
                {
                    awayDir.Normalize();
                }

                Vector3 distractPos = target.Position + awayDir * 16f;
                target.Task.ClearAll();
                EvoVNatives.TaskFollowNavMeshToCoord(target.Handle, distractPos.X, distractPos.Y, distractPos.Z, 2.2f, 12000);
                EvoVNatives.PlayPedAmbientSpeechNative(target.Handle, "GENERIC_CURSE_HIGH", "SPEECH_PARAMS_FORCE_NORMAL");
                _npcRegistry?.MarkTaskDispatched(target.Handle, _lastNowMs);
            }
            catch
            {
                // Best-effort distraction
            }
        }

        private string FormatAssignedTaskSummary(int pedHandle)
        {
            if (!_assignedTasksByPedHandle.TryGetValue(pedHandle, out NpcAssignedTaskRecord rec) || rec == null)
            {
                return string.Empty;
            }

            string desc = string.IsNullOrWhiteSpace(rec.Description) ? "tugas dari pemain" : rec.Description;
            if (rec.Status == NpcAssignedTaskStatus.Negotiating)
            {
                return rec.RequestedFee > 0
                    ? $"Sedang tawar-menawar tugas '{desc}' (minta bayaran ${rec.RequestedFee}, sudah dibayar ${rec.PaidSoFar})"
                    : $"Sedang membicarakan tugas '{desc}' dari pemain";
            }

            if (rec.Status == NpcAssignedTaskStatus.Accepted)
            {
                return rec.RequestedFee > 0
                    ? $"Sedang menjalankan tugas '{desc}' (bayaran disepakati ${rec.RequestedFee}, sudah dibayar ${rec.PaidSoFar})"
                    : $"Sedang menjalankan tugas '{desc}' dari pemain";
            }

            return string.Empty;
        }

        private void EnsurePedSurrenderedForFrisk(Ped target, NpcContextSnapshot snapshot)
        {
            if (target == null || !target.Exists() || _npcRegistry == null)
            {
                return;
            }

            Vector3 pos = target.Position;
            bool isCop = snapshot != null && snapshot.Archetype == NpcArchetype.Police;
            bool isGangOrSec = snapshot != null &&
                (snapshot.Archetype == NpcArchetype.GangMember || snapshot.Archetype == NpcArchetype.Security);
            NpcTrackedState state = _npcRegistry.EnsureTracked(target.Handle, pos.X, pos.Y, pos.Z, isCop, isGangOrSec, _lastNowMs);
            if (state != null)
            {
                state.SurrenderedAtMs = _lastNowMs;
                state.SurrenderLockedUntilMs = 0;
                state.ThreatPhase = ThreatPhase.Resolved;
                state.ThreatSurrenderedAtMs = _lastNowMs;
                state.ThreatSurrenderEscalated = false;
                state.PendingPostSurrenderReport = false;
                state.HandsUpTaskActiveUntilMs = _lastNowMs + 12000;
                _npcRegistry.RequestStateTransition(target.Handle, NpcBehaviorState.Surrendered, _lastNowMs, 12000, forceOverride: true);
            }

            // Pre-materialize loot record so [E] Geledah and HasPhone state are immediately synchronized.
            try
            {
                _checkPedHasPhone?.Invoke(target);
            }
            catch
            {
                // Best-effort loot pre-generation
            }
        }

        private bool CanPedReportPolice(Ped target, bool isCop, bool materializeLoot)
        {
            if (isCop)
            {
                return true;
            }

            if (target == null || !target.Exists())
            {
                return false;
            }

            if (materializeLoot && _checkPedHasPhone != null)
            {
                try
                {
                    return _checkPedHasPhone(target);
                }
                catch
                {
                    // Fall through to registry check
                }
            }

            if (_npcRegistry != null && _npcRegistry.TryGetState(target.Handle, out NpcTrackedState state))
            {
                return state.CanCallPolice;
            }

            return true;
        }

        private void SchedulePostRobberyReaction(Ped target, string speakerName, bool isCop, bool alreadyFleeing, bool willReportPolice)
        {
            if (target == null || !target.Exists() || target.IsDead)
            {
                return;
            }

            int handle = target.Handle;
            for (int i = _postRobberyReactions.Count - 1; i >= 0; i--)
            {
                if (_postRobberyReactions[i].PedHandle == handle)
                {
                    _postRobberyReactions.RemoveAt(i);
                }
            }

            long nowMs = _lastNowMs;
            int reportDelayMs = _rng.Next(5000, 8001);
            _postRobberyReactions.Add(new PostRobberyReactionRecord
            {
                Ped = target,
                PedHandle = handle,
                SpeakerName = string.IsNullOrWhiteSpace(speakerName) ? "Warga" : speakerName,
                IsCop = isCop,
                FleeAtMs = alreadyFleeing ? nowMs : nowMs + 8500,
                HasFled = alreadyFleeing,
                WillReportPolice = willReportPolice,
                ReportPoliceAtMs = alreadyFleeing && willReportPolice ? nowMs + reportDelayMs : 0
            });
        }

        private void UpdatePostRobberyReactions(Ped player, long nowMs)
        {
            bool playerLooting = _isLooting != null && _isLooting();

            for (int i = _postRobberyReactions.Count - 1; i >= 0; i--)
            {
                PostRobberyReactionRecord rec = _postRobberyReactions[i];
                if (rec == null || rec.Ped == null || !rec.Ped.Exists() || rec.Ped.IsDead)
                {
                    _postRobberyReactions.RemoveAt(i);
                    continue;
                }

                NpcTrackedState tracked = null;
                if (_npcRegistry != null && _npcRegistry.TryGetState(rec.PedHandle, out tracked))
                {
                    // If victim was restrained, carried, injured, or intimidated/silenced by threat system,
                    // cancel post-robbery flee & police report cleanly.
                    if (tracked.CurrentState == NpcBehaviorState.Restrained ||
                        tracked.IsBeingCarried ||
                        tracked.IsDeadOrInjured ||
                        tracked.IsSilencedWitness)
                    {
                        _postRobberyReactions.RemoveAt(i);
                        continue;
                    }

                    // Prevent duplicate police report from NpcBrainModule.Crime's post-surrender path.
                    tracked.PendingPostSurrenderReport = false;
                }

                if (!rec.HasFled)
                {
                    bool beingSearched = playerLooting || (tracked != null && tracked.IsBeingSearched(nowMs));
                    bool playerInteracting =
                        beingSearched ||
                        (IsOpen && _activePed != null && _activePed.Handle == rec.PedHandle) ||
                        (_pendingAi != null && _pendingAi.TargetPed != null && _pendingAi.TargetPed.Handle == rec.PedHandle);
                    if (playerInteracting)
                    {
                        // Keep victim surrendered and hands-up while player is choosing frisk in menu or looting.
                        rec.FleeAtMs = Math.Max(rec.FleeAtMs, nowMs + 2500);
                        if (tracked != null)
                        {
                            tracked.StateExpiresAtMs = Math.Max(tracked.StateExpiresAtMs, nowMs + 6000);
                        }

                        continue;
                    }

                    float dist = Vector3.Distance(player.Position, rec.Ped.Position);
                    if (nowMs < rec.FleeAtMs && dist < 6.0f)
                    {
                        continue;
                    }

                    rec.HasFled = true;
                    if (_npcRegistry != null)
                    {
                        _npcRegistry.RequestStateTransition(rec.PedHandle, NpcBehaviorState.Fleeing, nowMs, 15000, forceOverride: true);
                    }

                    try
                    {
                        rec.Ped.Task.ClearAll();
                        EvoVNatives.TaskSmartFleePed(rec.Ped.Handle, player.Handle, 180f, -1);
                        EvoVNatives.PlayPedAmbientSpeechNative(rec.Ped.Handle, "GENERIC_FRIGHTENED_HIGH", "SPEECH_PARAMS_FORCE_NORMAL");
                    }
                    catch
                    {
                        // Best-effort flee task
                    }

                    _npcRegistry?.MarkTaskDispatched(rec.PedHandle, nowMs);

                    if (rec.WillReportPolice)
                    {
                        bool hasPhone = CanPedReportPolice(rec.Ped, rec.IsCop, materializeLoot: true);
                        if (hasPhone)
                        {
                            rec.ReportPoliceAtMs = nowMs + _rng.Next(5000, 8001);
                            _ui.ShowDialogue(rec.SpeakerName, "Korban kabur dan bersiap melapor ke polisi!", nowMs, "SAKSI KABUR", isHostile: true);
                        }
                        else
                        {
                            rec.WillReportPolice = false;
                            _ui.ShowDialogue(rec.SpeakerName, "Korban kabur, tapi tidak punya HP untuk melapor polisi!", nowMs, "TANPA HP", isHostile: false);
                            _postRobberyReactions.RemoveAt(i);
                        }
                    }
                    else
                    {
                        _postRobberyReactions.RemoveAt(i);
                    }

                    continue;
                }

                if (!rec.WillReportPolice)
                {
                    _postRobberyReactions.RemoveAt(i);
                    continue;
                }

                if (nowMs < rec.ReportPoliceAtMs)
                {
                    continue;
                }

                try
                {
                    if (!rec.Ped.IsDead && !rec.Ped.IsRagdoll)
                    {
                        if (CanPedReportPolice(rec.Ped, rec.IsCop, materializeLoot: true))
                        {
                            Vector3 pos = rec.Ped.Position;
                            string victimZone = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);
                            if (_reportVictimPoliceCall != null)
                            {
                                _reportVictimPoliceCall(nowMs, rec.PedHandle, pos, victimZone);
                            }
                            else
                            {
                                int playerId = EvoVNatives.GetPlayerId();
                                int curWanted = EvoVNatives.GetPlayerWantedLevel(playerId);
                                int nextWanted = Math.Min(3, Math.Max(1, curWanted + 1));
                                EvoVNatives.SetPlayerWantedLevel(playerId, nextWanted, false);
                                EvoVNatives.SetPlayerWantedLevelNow(playerId);
                            }

                            _ui.ShowDialogue("DISPATCH LSPD", rec.SpeakerName + " melaporkan perampokan & ciri-cirimu ke polisi!", nowMs, "BOLO / LAPOR", isHostile: true);
                        }
                        else
                        {
                            _ui.ShowDialogue(rec.SpeakerName, "Korban gagal melapor — tidak punya HP!", nowMs, "TANPA HP", isHostile: false);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger?.Error(ModuleName, $"UpdatePostRobberyReactions wanted escalation failed for ped {rec.PedHandle}.", ex);
                }

                _postRobberyReactions.RemoveAt(i);
            }
        }

        private IReadOnlyList<NpcChatTurn> GetHistoryCopy(int pedHandle)
        {
            if (!_chatHistoryByPed.TryGetValue(pedHandle, out List<NpcChatTurn> list) || list.Count == 0)
            {
                return Array.Empty<NpcChatTurn>();
            }

            return list.ToArray();
        }

        private void AppendHistory(int pedHandle, string playerText, string npcReply)
        {
            if (!_chatHistoryByPed.TryGetValue(pedHandle, out List<NpcChatTurn> list))
            {
                list = new List<NpcChatTurn>(NpcAiChatEngine.MaxHistoryTurns + 2);
                _chatHistoryByPed[pedHandle] = list;
            }

            if (!string.IsNullOrWhiteSpace(playerText))
            {
                list.Add(new NpcChatTurn(true, playerText.Trim()));
            }

            if (!string.IsNullOrWhiteSpace(npcReply))
            {
                list.Add(new NpcChatTurn(false, npcReply.Trim()));
            }

            while (list.Count > NpcAiChatEngine.MaxHistoryTurns)
            {
                list.RemoveAt(0);
            }

            if (_contactIdByPedHandle.TryGetValue(pedHandle, out string contactId) && !string.IsNullOrWhiteSpace(contactId))
            {
                AppendPhoneChatHistory(contactId, playerText, npcReply);
            }
        }

    }
}
