using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Survival;
using GTA;
using GTA.Math;
using GTA.UI;

namespace EvoV.AI
{
    public sealed partial class NpcBrainModule
    {
        private const long ExtortionThreatSilenceMs = 9000;
        private const long MurderGunfireSuppressionMs = 400;
        private readonly HashSet<int> _murderReportedVictimHandles = new HashSet<int>(8);
        private readonly List<int> _murderVictimPruneBuffer = new List<int>(8);
        private long _lastMurderReportAtMs;

        private void ScanNearbyPeds(long nowMs, Ped playerPed, Vector3 playerPos, bool playerHoldingFirearm)
        {
            _scanBuffer.Clear();
            _pedByHandleBuffer.Clear();
            _copLosBuffer.Clear();
            _seenCopHandlesBuffer.Clear();

            bool evaluateCopLos = _crimeEngine.CurrentBoloPhase == BoloPhase.Investigating ||
                                  _crimeEngine.CurrentBoloPhase == BoloPhase.Searching ||
                                  _crimeEngine.ActiveDpo != null;
            if (!evaluateCopLos && _copSightingStartedMs.Count > 0)
            {
                _copSightingStartedMs.Clear();
            }

            float copLosAdmitMeters = _crimeEngine.FastEscalationActive
                ? CrimeWitnessAndBoloEngine.FastEscalationDistanceMeters
                : CrimeWitnessAndBoloEngine.GeneralBoloLosMeters;

            Ped[] nearby = World.GetNearbyPeds(playerPed, evaluateCopLos ? Math.Max(NpcScanRadiusMeters, copLosAdmitMeters) : NpcScanRadiusMeters);
            if (nearby != null)
            {
                for (int i = 0; i < nearby.Length; i++)
                {
                    Ped p = nearby[i];
                    if (p == null || !p.Exists() || p.IsPlayer || !p.IsHuman)
                    {
                        continue;
                    }

                    int handle = p.Handle;
                    Vector3 pos = p.Position;
                    int pedType = EvoVNatives.GetPedType(handle);
                    uint relHash = EvoVNatives.GetPedRelationshipGroupHash(handle);
                    bool isCop = pedType == 6 || pedType == 27 || _copRelHashes.Contains(relHash);
                    bool isGang = !isCop && (pedType == 20 || pedType == 29 || _gangRelHashes.Contains(relHash));
                    bool isDeadOrInjured = p.IsDead || p.IsInjured;
                    Weapon curWep = p.Weapons?.Current;
                    bool hasWeapon = curWep != null && curWep.Hash != WeaponHash.Unarmed;
                    int money = Math.Max(0, p.Money);
                    string zone = EvoVNatives.GetNameOfZone(pos.X, pos.Y, pos.Z);

                    _pedByHandleBuffer[handle] = p;
                    _scanBuffer.Add(new NpcObservation(
                        handle,
                        pos.X,
                        pos.Y,
                        pos.Z,
                        isDeadOrInjured,
                        isCop,
                        isGang,
                        hasWeapon,
                        pedType,
                        money,
                        zone,
                        isDead: p.IsDead));

                    if (isCop && !isDeadOrInjured && evaluateCopLos && !_registry.IsBeingCarried(handle))
                    {
                        float dist = Vector3.Distance(playerPos, pos);
                        if (dist <= copLosAdmitMeters)
                        {
                            _seenCopHandlesBuffer.Add(handle);
                            bool hasRawLos = HasPedClearSightToPlayer(p, playerPed, dist);
                            long firstSeenMs = _copSightingStartedMs.TryGetValue(handle, out long prevSeenMs) ? prevSeenMs : 0;
                            bool confirmedLos = BoloPatrolPlanner.UpdateCopSightingStreak(
                                hasRawLos,
                                dist,
                                playerHoldingFirearm,
                                _crimeEngine.FastEscalationActive,
                                ref firstSeenMs,
                                nowMs);
                            if (firstSeenMs > 0)
                            {
                                _copSightingStartedMs[handle] = firstSeenMs;
                            }
                            else
                            {
                                _copSightingStartedMs.Remove(handle);
                            }

                            _copLosBuffer.Add(new CopLosObservation(handle, dist, confirmedLos));
                        }
                    }
                }
            }

            if (evaluateCopLos && _copSightingStartedMs.Count > 0)
            {
                _staleCopSightingBuffer.Clear();
                foreach (int trackedHandle in _copSightingStartedMs.Keys)
                {
                    if (!_seenCopHandlesBuffer.Contains(trackedHandle))
                    {
                        _staleCopSightingBuffer.Add(trackedHandle);
                    }
                }

                for (int i = 0; i < _staleCopSightingBuffer.Count; i++)
                {
                    _copSightingStartedMs.Remove(_staleCopSightingBuffer[i]);
                }
            }

            _registry.BeginScanFrame(nowMs, _scanBuffer, playerPos.X, playerPos.Y, playerPos.Z);
            ApplyNpcHealthScaling();
        }

        private static bool HasPedClearSightToPlayer(Ped observerPed, Ped playerPed, float precomputedDist = -1f, float minVisionConeDot = BoloPatrolPlanner.MinVisionConeDot)
        {
            if (observerPed == null || !observerPed.Exists() || playerPed == null || !playerPed.Exists())
            {
                return false;
            }

            Vector3 obsPos = observerPed.Position;
            Vector3 plyPos = playerPed.Position;
            float dist = precomputedDist >= 0f ? precomputedDist : Vector3.Distance(obsPos, plyPos);
            Vector3 fwd = observerPed.ForwardVector;
            if (!BoloPatrolPlanner.IsWithinVisionCone(fwd.X, fwd.Y, plyPos.X - obsPos.X, plyPos.Y - obsPos.Y, dist, minVisionConeDot))
            {
                return false;
            }

            int traceType = (observerPed.IsInVehicle() || playerPed.IsInVehicle())
                ? LosFlagsInVehicle
                : LosFlagsOnFoot;
            return EvoVNatives.HasEntityClearLosToEntityAdjustForCover(observerPed.Handle, playerPed.Handle, traceType);
        }

        private void HandleExtortionAndPrompt(
            long nowMs,
            Ped playerPed,
            int playerId,
            Vector3 playerPos,
            bool playerHoldingFirearm)
        {
            if (playerPed.IsInVehicle())
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            int closeCandidateHandle = FindClosestEligibleExtortionTarget(playerPed, playerPos);

            if (closeCandidateHandle != 0)
            {
                CurrentContextPrompt = "[E] Intimidate Target";
            }
            else
            {
                CurrentContextPrompt = string.Empty;
            }

            // Aiming never triggers extortion: HandleWeaponThreat exclusively owns aimed
            // outcomes, so this flow only fires from the explicit context key.
            int triggerHandle = NpcExtortionEvaluator.ShouldTriggerExtortion(
                _contextIntimidateQueued,
                closeCandidateHandle != 0)
                ? closeCandidateHandle
                : 0;

            if (triggerHandle == 0 ||
                !_registry.TryGetState(triggerHandle, out NpcTrackedState target) ||
                !_pedByHandleBuffer.TryGetValue(triggerHandle, out Ped targetPed) ||
                !targetPed.Exists())
            {
                return;
            }

            // Witness intimidation is automatic now; wounded peds stay in the wound flow, and
            // with a firearm only a hands-up ped goes through extortion.
            if (target.IsWounded)
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            if (playerHoldingFirearm && target.CurrentState != NpcBehaviorState.Surrendered)
            {
                CurrentContextPrompt = string.Empty;
                return;
            }

            if (IsActiveWitness(target.PedHandle))
            {
                return;
            }

            float maxRange = UnarmedExtortionRangeMeters;
            float dist = Vector3.Distance(playerPos, targetPed.Position);
            if (dist > maxRange)
            {
                return;
            }

            if (target.HasBeenExtorted || target.IsBeingCarried ||
                NpcThreatEvaluator.IsRobberyLatchActive(target.RecentRobberyUntilMs, nowMs) ||
                (target.CurrentState != NpcBehaviorState.Idle &&
                 target.CurrentState != NpcBehaviorState.Surrendered))
            {
                return;
            }

            if (_extortionCooldowns.TryGetValue(target.PedHandle, out long cooldownUntil) && nowMs < cooldownUntil)
            {
                return;
            }

            if (!EvoVNatives.HasEntityClearLosToEntityInFront(playerPed.Handle, targetPed.Handle))
            {
                return;
            }

            _extortionCooldowns[target.PedHandle] = nowMs + 1500;

            bool alliesOrCopsNear = HasNearbyAlliesOrCops(target, distLimit: 15f);
            ExtortionResolution resolution = NpcExtortionEvaluator.EvaluateExtortion(
                target,
                target.SocioTier,
                playerHoldingFirearm,
                alliesOrCopsNear,
                seed: (int)(nowMs / 250));

            if (!resolution.IsEligible)
            {
                return;
            }

            long robberyCooldownMs = Math.Max(1, _config.RobberyCooldownMinutes) * 60000L;

            switch (resolution.Reaction)
            {
                case ExtortionReaction.Surrender:
                    target.HasBeenExtorted = true;
                    target.ThreatSilencedUntilMs = nowMs + ExtortionThreatSilenceMs;
                    target.RecentRobberyUntilMs = nowMs + robberyCooldownMs;
                    target.PendingPostSurrenderReport = true;
                    target.CashDroppedForExtortion = false;
                    target.PendingExtortionDropAmount = resolution.DropAmount;
                    PlayPlayerRobberyAnim(playerPed);
                    _registry.RequestStateTransition(target.PedHandle, NpcBehaviorState.Surrendered, nowMs, 9000, forceOverride: true);
                    break;
                case ExtortionReaction.Retaliate:
                    target.HasBeenExtorted = true;
                    target.ThreatSilencedUntilMs = nowMs + ExtortionThreatSilenceMs;
                    target.RecentRobberyUntilMs = nowMs + robberyCooldownMs;
                    _registry.RequestStateTransition(target.PedHandle, NpcBehaviorState.Combat, nowMs, 15000);
                    break;
                case ExtortionReaction.Flee:
                default:
                    target.HasBeenExtorted = true;
                    target.ThreatSilencedUntilMs = nowMs + ExtortionThreatSilenceMs;
                    target.RecentRobberyUntilMs = nowMs + robberyCooldownMs;
                    target.WitnessIntimidateGraceUntilMs = nowMs + 1200;
                    _registry.RequestStateTransition(target.PedHandle, NpcBehaviorState.ReportingCrime, nowMs, 8000, forceOverride: true);
                    _crimeEngine.RegisterDirectWitness(
                        nowMs,
                        target.PedHandle,
                        CrimeEventKind.Extortion,
                        target.X,
                        target.Y,
                        target.Z,
                        CapturePlayerSnapshot(playerPed),
                        _config.EnableWanted);
                    break;
            }

            TriggerCrimeReport(nowMs, CrimeEventKind.Extortion, playerPed, targetPed.Position, excludedPedHandle: target.PedHandle);
        }

        private void ProcessPendingPostSurrenderReports(long nowMs, Ped playerPed, Vector3 playerPos)
        {
            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                NpcTrackedState st = pair.Value;
                if (!st.PendingPostSurrenderReport ||
                    st.CurrentState != NpcBehaviorState.Idle ||
                    st.IsDeadOrInjured ||
                    st.IsBeingCarried ||
                    st.IsSilencedWitness)
                {
                    continue;
                }

                st.PendingPostSurrenderReport = false;
                st.WitnessIntimidateGraceUntilMs = nowMs + 1200;
                _registry.RequestStateTransition(st.PedHandle, NpcBehaviorState.ReportingCrime, nowMs, 8000, forceOverride: true);

                SuspectAppearanceSnapshot snapshot = _crimeEngine.ActiveBolo ?? CapturePlayerSnapshot(playerPed);
                Vector3 crimePos = new Vector3(st.X, st.Y, st.Z);
                _crimeEngine.RegisterDirectWitness(
                    nowMs,
                    st.PedHandle,
                    CrimeEventKind.Extortion,
                    crimePos.X,
                    crimePos.Y,
                    crimePos.Z,
                    snapshot,
                    _config.EnableWanted);

                TriggerCrimeReport(nowMs, CrimeEventKind.Extortion, playerPed, crimePos, excludedPedHandle: st.PedHandle);
            }
        }

        private void ProcessSurrenderedDropTimers(long nowMs, Ped playerPed, Vector3 playerPos)
        {
            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                NpcTrackedState st = pair.Value;
                if (st.CurrentState != NpcBehaviorState.Surrendered ||
                    st.CashDroppedForExtortion ||
                    st.PendingExtortionDropAmount <= 0 ||
                    st.IsBeingCarried ||
                    st.IsDeadOrInjured)
                {
                    continue;
                }

                float dist = Vector3.Distance(playerPos, new Vector3(st.X, st.Y, st.Z));
                bool readyByTime = (nowMs - st.SurrenderedAtMs) >= SurrenderDropDelayMs;
                if (!readyByTime && dist > UnarmedExtortionRangeMeters && !_contextIntimidateQueued)
                {
                    continue;
                }

                st.CashDroppedForExtortion = true;
                int amount = st.PendingExtortionDropAmount;
                EvoVNatives.SetPedMoney(st.PedHandle, 0);
                EvoVNatives.CreateMoneyPickups(st.X, st.Y, st.Z, amount, amount: 1, modelHash: 0);
                _cashPickupModule.RegisterExternalCashDrop(nowMs, st.X, st.Y, st.Z, amount, sourcePedHandle: st.PedHandle);
                Notification.PostTicker($"~g~EvoV: Target dropped ${amount}.", false);
            }
        }

        private void DetectDirectPlayerCrimes(long nowMs, Ped playerPed, int playerId, Vector3 playerPos)
        {
            DetectPlayerKill(nowMs, playerPed, playerPos);
            bool murderReportedThisTick = _lastMurderReportAtMs == nowMs;

            if (_gunfireCrimeQueued && (nowMs - _lastGunfireCrimeMs) >= 1500)
            {
                // A same-tick gunfire report would use the cop shortcut and close the murder
                // witness chain; suppress it for this kill and for the immediately next tick.
                bool recentMurder = _lastMurderReportAtMs > 0 &&
                                    nowMs - _lastMurderReportAtMs <= MurderGunfireSuppressionMs;
                if (!recentMurder && !murderReportedThisTick)
                {
                    _lastGunfireCrimeMs = nowMs;
                    TriggerCrimeReport(nowMs, CrimeEventKind.Gunfire, playerPed, playerPos);
                    return;
                }
            }

            if (_jackCrimeQueued && (nowMs - _lastJackCrimeMs) >= 2500)
            {
                _lastJackCrimeMs = nowMs;
                TriggerCrimeReport(nowMs, CrimeEventKind.VehicleTheft, playerPed, playerPos, preferTryingVehicle: true);
                return;
            }

            if (_assaultCrimeQueued && (nowMs - _lastAssaultCrimeMs) >= 2000)
            {
                _lastAssaultCrimeMs = nowMs;
                TriggerCrimeReport(nowMs, CrimeEventKind.Assault, playerPed, playerPos);
            }

            DetectHitAndRun(nowMs, playerPed, playerPos);
        }

        /// <summary>
        /// Reports a ped killed by the player as Murder so the witness/investigation chain runs
        /// instead of the report-time cop shortcut jumping straight to hot pursuit.
        /// </summary>
        private void DetectPlayerKill(long nowMs, Ped playerPed, Vector3 playerPos)
        {
            PruneReportedMurderVictims();
            int playerHandle = playerPed.Handle;
            for (int i = 0; i < _scanBuffer.Count; i++)
            {
                NpcObservation obs = _scanBuffer[i];
                if (obs.PedHandle == 0 || !obs.IsDeadOrInjured ||
                    _murderReportedVictimHandles.Contains(obs.PedHandle))
                {
                    continue;
                }

                if (!_pedByHandleBuffer.TryGetValue(obs.PedHandle, out Ped victimPed) ||
                    victimPed == null || !victimPed.Exists() || !victimPed.IsDead)
                {
                    continue;
                }

                int sourceOfDeath = EvoVNatives.GetPedSourceOfDeath(obs.PedHandle);
                if (!CrimeWitnessAndBoloEngine.IsPedKilledByPlayer(
                        victimPed.IsDead,
                        sourceOfDeath,
                        playerHandle))
                {
                    continue;
                }

                // Clear the damage record so one body only reports murder once.
                EvoVNatives.ClearEntityLastDamageEntity(obs.PedHandle);
                _murderReportedVictimHandles.Add(obs.PedHandle);
                _lastMurderReportAtMs = nowMs;
                TriggerCrimeReport(
                    nowMs,
                    CrimeEventKind.Murder,
                    playerPed,
                    new Vector3(obs.X, obs.Y, obs.Z),
                    excludedPedHandle: obs.PedHandle);
                return;
            }
        }

        /// <summary>
        /// Drops per-victim murder bookkeeping when the registry prunes the body, so a later
        /// victim can report without waiting on a global cooldown.
        /// </summary>
        private void PruneReportedMurderVictims()
        {
            if (_murderReportedVictimHandles.Count == 0)
            {
                return;
            }

            _murderVictimPruneBuffer.Clear();
            foreach (int handle in _murderReportedVictimHandles)
            {
                if (!_registry.States.ContainsKey(handle))
                {
                    _murderVictimPruneBuffer.Add(handle);
                }
            }

            for (int i = 0; i < _murderVictimPruneBuffer.Count; i++)
            {
                _murderReportedVictimHandles.Remove(_murderVictimPruneBuffer[i]);
            }
        }

        private void DetectHitAndRun(long nowMs, Ped playerPed, Vector3 playerPos)
        {
            int playerHandle = playerPed.Handle;
            Vehicle playerVehicle = playerPed.IsInVehicle() ? playerPed.CurrentVehicle : null;
            int vehicleHandle = playerVehicle != null && playerVehicle.Exists() ? playerVehicle.Handle : 0;
            if (vehicleHandle == 0)
            {
                return;
            }

            for (int i = 0; i < _scanBuffer.Count; i++)
            {
                NpcObservation obs = _scanBuffer[i];
                if (obs.PedHandle == 0 || obs.IsCop)
                {
                    continue;
                }

                bool damagedByPlayer = EvoVNatives.HasEntityBeenDamagedByEntity(obs.PedHandle, playerHandle) ||
                                       EvoVNatives.HasEntityBeenDamagedByEntity(obs.PedHandle, vehicleHandle);
                if (!damagedByPlayer)
                {
                    continue;
                }

                // Clear the damage record so one victim only reports the hit-and-run once.
                EvoVNatives.ClearEntityLastDamageEntity(obs.PedHandle);
                Vector3 hitPos = new Vector3(obs.X, obs.Y, obs.Z);

                if (obs.IsDeadOrInjured)
                {
                    TriggerCrimeReport(nowMs, CrimeEventKind.VehicularAssault, playerPed, hitPos, excludedPedHandle: obs.PedHandle);
                    continue;
                }

                if (!_registry.TryGetState(obs.PedHandle, out NpcTrackedState victimState) ||
                    victimState.CurrentState == NpcBehaviorState.ReportingCrime ||
                    victimState.CurrentState == NpcBehaviorState.Combat)
                {
                    continue;
                }

                ExtortionResolution reaction = NpcExtortionEvaluator.EvaluateExtortion(
                    victimState,
                    victimState.SocioTier,
                    playerHasFirearm: false,
                    hasNearbyAlliesOrCops: HasNearbyAlliesOrCops(victimState, 15f),
                    seed: (int)(nowMs / 250));

                bool retaliate = reaction.Reaction == ExtortionReaction.Retaliate ||
                                 obs.IsGangOrSecurity || obs.HasWeapon;
                if (retaliate)
                {
                    _registry.RequestStateTransition(obs.PedHandle, NpcBehaviorState.Combat, nowMs, 15000, forceOverride: true);
                    TriggerCrimeReport(nowMs, CrimeEventKind.VehicularAssault, playerPed, hitPos, excludedPedHandle: obs.PedHandle);
                    continue;
                }

                victimState.WitnessIntimidateGraceUntilMs = nowMs + 1200;
                _registry.RequestStateTransition(obs.PedHandle, NpcBehaviorState.ReportingCrime, nowMs, 8000, forceOverride: true);
                _crimeEngine.RegisterDirectWitness(
                    nowMs,
                    obs.PedHandle,
                    CrimeEventKind.VehicularAssault,
                    hitPos.X,
                    hitPos.Y,
                    hitPos.Z,
                    CapturePlayerSnapshot(playerPed),
                    _config.EnableWanted);
                TriggerCrimeReport(nowMs, CrimeEventKind.VehicularAssault, playerPed, hitPos, excludedPedHandle: obs.PedHandle);
            }
        }

        private void TriggerCrimeReport(
            long nowMs,
            CrimeEventKind kind,
            Ped playerPed,
            Vector3 crimePos,
            int excludedPedHandle = 0,
            bool preferTryingVehicle = false)
        {
            BuildWitnessCandidates(playerPed, crimePos, kind, excludedPedHandle);
            SuspectAppearanceSnapshot snapshot = CapturePlayerSnapshot(playerPed, preferTryingVehicle);
            _crimeEngine.ReportCrime(
                nowMs,
                kind,
                crimePos.X,
                crimePos.Y,
                crimePos.Z,
                snapshot,
                _witnessBuffer,
                _config.EnableWanted);

            if (_crimeEngine.ActiveWitnessCount > 0)
            {
                IReadOnlyList<int> handles = _crimeEngine.ActiveWitnessPedHandles;
                for (int i = 0; i < handles.Count; i++)
                {
                    _registry.RequestStateTransition(
                        handles[i],
                        NpcBehaviorState.ReportingCrime,
                        nowMs,
                        8000,
                        forceOverride: true);
                }
            }
        }

        private bool IsActiveWitness(int pedHandle)
        {
            IReadOnlyList<int> handles = _crimeEngine.ActiveWitnessPedHandles;
            for (int i = 0; i < handles.Count; i++)
            {
                if (handles[i] == pedHandle)
                {
                    return true;
                }
            }

            return false;
        }

        private void BuildWitnessCandidates(Ped playerPed, Vector3 crimePos, CrimeEventKind kind, int excludedPedHandle)
        {
            _witnessBuffer.Clear();
            float maxCheckDist = kind == CrimeEventKind.Gunfire
                ? Math.Max(CrimeWitnessAndBoloEngine.MaxWitnessSightMeters, CrimeWitnessAndBoloEngine.MaxGunfireAudibleMeters)
                : CrimeWitnessAndBoloEngine.MaxWitnessSightMeters;

            for (int i = 0; i < _scanBuffer.Count; i++)
            {
                NpcObservation obs = _scanBuffer[i];
                if (obs.PedHandle == 0 || obs.PedHandle == excludedPedHandle || obs.IsDeadOrInjured)
                {
                    continue;
                }

                if (!_registry.TryGetState(obs.PedHandle, out NpcTrackedState state))
                {
                    continue;
                }

                if (state.IsSilencedWitness ||
                    state.CurrentState == NpcBehaviorState.Surrendered ||
                    state.CurrentState == NpcBehaviorState.Combat ||
                    state.CurrentState == NpcBehaviorState.ReportingCrime)
                {
                    continue;
                }

                float dist = Vector3.Distance(crimePos, new Vector3(obs.X, obs.Y, obs.Z));
                if (dist > maxCheckDist)
                {
                    continue;
                }

                bool isInVehicle = _pedByHandleBuffer.TryGetValue(obs.PedHandle, out Ped obsPed) && obsPed.IsInVehicle();
                float minDot = isInVehicle
                    ? BoloPatrolPlanner.InVehicleWitnessMinVisionConeDot
                    : BoloPatrolPlanner.MinVisionConeDot;
                int losFlags = isInVehicle ? LosFlagsInVehicle : LosFlagsOnFoot;

                bool hasLos = _pedByHandleBuffer.TryGetValue(obs.PedHandle, out Ped losPed)
                    ? HasPedClearSightToPlayer(losPed, playerPed, dist, minDot)
                    : EvoVNatives.HasEntityClearLosToEntityAdjustForCover(obs.PedHandle, playerPed.Handle, losFlags);
                _witnessBuffer.Add(new WitnessCandidate(
                    obs.PedHandle,
                    obs.X,
                    obs.Y,
                    obs.Z,
                    !obs.IsDeadOrInjured,
                    obs.IsCop,
                    hasLos,
                    dist,
                    isIntimidatedOrBroken: false));
            }
        }

        private void DispatchPendingNpcTasks(long nowMs, Ped playerPed)
        {
            int playerHandle = playerPed.Handle;
            foreach (KeyValuePair<int, NpcTrackedState> pair in _registry.States)
            {
                int handle = pair.Key;
                if (!_registry.NeedsTaskDispatch(handle, out NpcBehaviorState state))
                {
                    continue;
                }

                if (!_pedByHandleBuffer.TryGetValue(handle, out Ped ped) || !ped.Exists() || ped.IsDead)
                {
                    continue;
                }

                // Sticky surrender: while the lock is active only the hands-up task may be dispatched.
                if (_registry.TryGetState(handle, out NpcTrackedState tracked) &&
                    tracked.IsSurrenderLocked(nowMs))
                {
                    EvoVNatives.TaskHandsUp(handle, 9000, playerHandle, 9000);
                    _registry.MarkTaskDispatched(handle, nowMs);
                    continue;
                }

                switch (state)
                {
                    case NpcBehaviorState.Surrendered:
                        EvoVNatives.TaskHandsUp(handle, 9000, playerHandle, 9000);
                        break;
                    case NpcBehaviorState.ReportingCrime:
                        // Flee away from crime scene while call timer counts down (do not overwrite primary flee task with phone task).
                        EvoVNatives.TaskReactAndFleePed(handle, playerHandle);
                        break;
                    case NpcBehaviorState.Fleeing:
                        EvoVNatives.TaskReactAndFleePed(handle, playerHandle);
                        break;
                    case NpcBehaviorState.Combat:
                        EvoVNatives.TaskCombatPed(handle, playerHandle);
                        break;
                }

                _registry.MarkTaskDispatched(handle, nowMs);
            }
        }
    }
}
