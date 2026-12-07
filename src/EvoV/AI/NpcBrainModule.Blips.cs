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
        private void SyncWitnessAndBoloBlips()
        {
            IReadOnlyList<int> activeWitnesses = _crimeEngine.ActiveWitnessPedHandles;
            _witnessBlipStaleBuffer.Clear();
            foreach (KeyValuePair<int, int> pair in _activeWitnessBlips)
            {
                bool stillActive = false;
                for (int i = 0; i < activeWitnesses.Count; i++)
                {
                    if (activeWitnesses[i] == pair.Key)
                    {
                        stillActive = true;
                        break;
                    }
                }

                if (!stillActive)
                {
                    _witnessBlipStaleBuffer.Add(pair.Key);
                }
            }

            for (int i = 0; i < _witnessBlipStaleBuffer.Count; i++)
            {
                int pedHandle = _witnessBlipStaleBuffer[i];
                if (_activeWitnessBlips.TryGetValue(pedHandle, out int blip))
                {
                    EvoVNatives.RemoveBlip(blip);
                    _protectedBlipHandles.Remove(blip);
                    _activeWitnessBlips.Remove(pedHandle);
                }
            }

            for (int i = 0; i < activeWitnesses.Count; i++)
            {
                int pedHandle = activeWitnesses[i];
                if (pedHandle == 0 || _activeWitnessBlips.ContainsKey(pedHandle))
                {
                    continue;
                }

                int blip = EvoVNatives.AddBlipForEntity(pedHandle);
                if (blip != 0)
                {
                    EvoVNatives.SetBlipSprite(blip, 280);
                    EvoVNatives.SetBlipColour(blip, 5);
                    _activeWitnessBlips[pedHandle] = blip;
                    _protectedBlipHandles.Add(blip);
                }
            }

            bool wantSearchBlip = _crimeEngine.CurrentBoloPhase == BoloPhase.Investigating ||
                                  _crimeEngine.CurrentBoloPhase == BoloPhase.Searching;
            DpoBulletin activeDpo = _crimeEngine.ActiveDpo;
            bool wantDpoBlip = activeDpo != null && activeDpo.IsActive;
            bool wantRadiusBlip = wantSearchBlip || wantDpoBlip;

            // Prefer the live search position; only fall back to the persisted DPO
            // last-seen when there is no active search (Idle tail).
            bool useDpoPos = wantDpoBlip && !wantSearchBlip;
            float blipX = useDpoPos ? activeDpo.LastSeenX : _crimeEngine.LkpX;
            float blipY = useDpoPos ? activeDpo.LastSeenY : _crimeEngine.LkpY;
            float blipZ = useDpoPos ? activeDpo.LastSeenZ : _crimeEngine.LkpZ;

            bool lkpMoved = _hasSyncedBoloLkp &&
                            (Math.Abs(_syncedBoloLkpX - blipX) > 1.0f ||
                             Math.Abs(_syncedBoloLkpY - blipY) > 1.0f ||
                             Math.Abs(_syncedBoloLkpZ - blipZ) > 1.0f);
            int desiredBlipColour = wantDpoBlip ? 1 : 3;
            float desiredBlipRadius = useDpoPos ? DpoBlipRadiusMeters : InvestigationRadiusMeters;
            bool colourChanged = _hasSyncedBoloLkp && _syncedBoloBlipColour != desiredBlipColour;
            bool radiusChanged = _hasSyncedBoloLkp && Math.Abs(_syncedBoloBlipRadius - desiredBlipRadius) > 0.5f;

            if (wantRadiusBlip && (_boloRadiusBlipHandle == 0 || lkpMoved || colourChanged || radiusChanged))
            {
                if (_boloRadiusBlipHandle != 0)
                {
                    EvoVNatives.RemoveBlip(_boloRadiusBlipHandle);
                    _protectedBlipHandles.Remove(_boloRadiusBlipHandle);
                    _boloRadiusBlipHandle = 0;
                }

                int searchBlip = EvoVNatives.AddBlipForRadius(blipX, blipY, blipZ, desiredBlipRadius);
                if (searchBlip != 0)
                {
                    EvoVNatives.SetBlipColour(searchBlip, desiredBlipColour);
                    EvoVNatives.SetBlipAlpha(searchBlip, 95);
                    _boloRadiusBlipHandle = searchBlip;
                    _protectedBlipHandles.Add(searchBlip);
                    _syncedBoloLkpX = blipX;
                    _syncedBoloLkpY = blipY;
                    _syncedBoloLkpZ = blipZ;
                    _syncedBoloBlipColour = desiredBlipColour;
                    _syncedBoloBlipRadius = desiredBlipRadius;
                    _hasSyncedBoloLkp = true;
                }
            }
            else if (!wantRadiusBlip && _boloRadiusBlipHandle != 0)
            {
                EvoVNatives.RemoveBlip(_boloRadiusBlipHandle);
                _protectedBlipHandles.Remove(_boloRadiusBlipHandle);
                _boloRadiusBlipHandle = 0;
                _hasSyncedBoloLkp = false;
                _syncedBoloBlipColour = 0;
                _syncedBoloBlipRadius = 0f;
            }
        }

        private void AttachPatrolCopBlip(int copHandle)
        {
            // Cops stay fully functional but hidden on the map to raise difficulty.
            _ = copHandle;
        }

        private void RemoveCopBlip(int copHandle)
        {
            if (_spawnedCopBlips.TryGetValue(copHandle, out int blip))
            {
                EvoVNatives.RemoveBlip(blip);
                _protectedBlipHandles.Remove(blip);
                _spawnedCopBlips.Remove(copHandle);
            }
        }

        private SuspectAppearanceSnapshot CapturePlayerSnapshot(Ped playerPed, bool preferTryingVehicle = false)
        {
            int handle = playerPed.Handle;
            uint modelHash = unchecked((uint)playerPed.Model.Hash);
            int maskDrawable = EvoVNatives.GetPedDrawableVariation(handle, 1);
            int topDrawable = EvoVNatives.GetPedDrawableVariation(handle, 11);
            int topTexture = EvoVNatives.GetPedTextureVariation(handle, 11);
            int pantsDrawable = EvoVNatives.GetPedDrawableVariation(handle, 4);
            int pantsTexture = EvoVNatives.GetPedTextureVariation(handle, 4);
            int hatProp = EvoVNatives.GetPedPropIndex(handle, 0);
            int glassesProp = EvoVNatives.GetPedPropIndex(handle, 1);

            Vehicle veh = playerPed.IsInVehicle() ? playerPed.CurrentVehicle : null;
            if (veh == null && preferTryingVehicle)
            {
                veh = playerPed.VehicleTryingToEnter;
            }

            bool inVeh = veh != null && veh.Exists();
            int vehHandle = 0;
            uint vehModel = 0;
            int vehColor = 0;
            string vehPlate = string.Empty;
            if (inVeh)
            {
                vehHandle = veh.Handle;
                vehModel = unchecked((uint)veh.Model.Hash);
                EvoVNatives.GetVehicleColours(vehHandle, out vehColor, out _);
                vehPlate = EvoVNatives.GetVehicleNumberPlateText(vehHandle);
            }

            return new SuspectAppearanceSnapshot(
                modelHash,
                maskDrawable,
                topDrawable,
                topTexture,
                pantsDrawable,
                pantsTexture,
                hatProp,
                glassesProp,
                inVeh,
                vehHandle,
                vehModel,
                vehColor,
                vehPlate);
        }

        private List<WitnessCandidate> BuildActiveWitnessObservations(Vector3 playerPos)
        {
            _activeWitnessObsBuffer.Clear();
            IReadOnlyList<int> handles = _crimeEngine.ActiveWitnessPedHandles;
            for (int i = 0; i < handles.Count; i++)
            {
                WitnessCandidate c = BuildWitnessObservation(handles[i], playerPos);
                if (c.PedHandle != 0)
                {
                    _activeWitnessObsBuffer.Add(c);
                }
            }

            return _activeWitnessObsBuffer;
        }

        private WitnessCandidate BuildWitnessObservation(int wHandle, Vector3 playerPos)
        {
            if (wHandle == 0)
            {
                return default;
            }

            if (_pedByHandleBuffer.TryGetValue(wHandle, out Ped wPed) && wPed.Exists())
            {
                Vector3 pos = wPed.Position;
                bool broken = wPed.IsDead || wPed.IsInjured;
                if (_registry.TryGetState(wHandle, out NpcTrackedState st))
                {
                    broken |= st.IsSilencedWitness || st.CurrentState == NpcBehaviorState.Surrendered;
                }

                return new WitnessCandidate(
                    wHandle,
                    pos.X,
                    pos.Y,
                    pos.Z,
                    !wPed.IsDead,
                    false,
                    true,
                    Vector3.Distance(playerPos, pos),
                    broken);
            }

            // Not in this tick's world scan: report as observed-but-gone so the engine drops it.
            return new WitnessCandidate(wHandle, 0f, 0f, 0f, isAlive: false, false, false, 999f, isIntimidatedOrBroken: false);
        }

        private int FindWitnessForIntimidation(Ped playerPed, Vector3 playerPos, long nowMs)
        {
            IReadOnlyList<int> activeHandles = _crimeEngine.ActiveWitnessPedHandles;
            int bestHandle = 0;
            float bestDist = WitnessIntimidateRangeMeters;
            for (int i = 0; i < activeHandles.Count; i++)
            {
                int wHandle = activeHandles[i];
                if (!_pedByHandleBuffer.TryGetValue(wHandle, out Ped wPed) || !wPed.Exists() || wPed.IsDead)
                {
                    continue;
                }

                if (_registry.TryGetState(wHandle, out NpcTrackedState wState) &&
                    nowMs < wState.WitnessIntimidateGraceUntilMs)
                {
                    continue;
                }

                float dist = Vector3.Distance(playerPos, wPed.Position);
                if (dist <= bestDist &&
                    EvoVNatives.HasEntityClearLosToEntityInFront(playerPed.Handle, wHandle))
                {
                    bestDist = dist;
                    bestHandle = wHandle;
                }
            }

            return bestHandle;
        }

        private int FindClosestEligibleExtortionTarget(Ped playerPed, Vector3 playerPos)
        {
            int bestHandle = 0;
            float bestDist = UnarmedExtortionRangeMeters;

            for (int i = 0; i < _scanBuffer.Count; i++)
            {
                NpcObservation obs = _scanBuffer[i];
                if (obs.IsDeadOrInjured || obs.IsCop)
                {
                    continue;
                }

                if (!_registry.TryGetState(obs.PedHandle, out NpcTrackedState st) ||
                    st.HasBeenExtorted ||
                    st.CurrentState != NpcBehaviorState.Idle)
                {
                    continue;
                }

                float dist = Vector3.Distance(playerPos, new Vector3(obs.X, obs.Y, obs.Z));
                if (dist <= bestDist && EvoVNatives.HasEntityClearLosToEntityInFront(playerPed.Handle, obs.PedHandle))
                {
                    bestDist = dist;
                    bestHandle = obs.PedHandle;
                }
            }

            return bestHandle;
        }

        private bool HasNearbyAlliesOrCops(NpcTrackedState target, float distLimit)
        {
            float limitSq = distLimit * distLimit;
            for (int i = 0; i < _scanBuffer.Count; i++)
            {
                NpcObservation obs = _scanBuffer[i];
                if (obs.PedHandle == target.PedHandle || obs.IsDeadOrInjured)
                {
                    continue;
                }

                if (!obs.IsCop && !(target.IsGangOrSecurity && obs.IsGangOrSecurity))
                {
                    continue;
                }

                float dx = obs.X - target.X;
                float dy = obs.Y - target.Y;
                float dz = obs.Z - target.Z;
                if ((dx * dx + dy * dy + dz * dz) <= limitSq)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsHoldingFirearm(Ped ped)
        {
            Weapon current = ped.Weapons?.Current;
            if (current == null || current.Hash == WeaponHash.Unarmed)
            {
                return false;
            }

            WeaponGroup group = current.Group;
            return group != WeaponGroup.Unarmed &&
                   group != WeaponGroup.Melee &&
                   group != WeaponGroup.Thrown;
        }

        private static bool IsPedHandleAlive(int pedHandle)
        {
            if (pedHandle == 0)
            {
                return false;
            }

            var ped = Entity.FromHandle(pedHandle) as Ped;
            return ped != null && ped.Exists() && !ped.IsDead;
        }

        private void EnsureHashesInitialized()
        {
            if (_hasInitializedHashes)
            {
                return;
            }

            _hasInitializedHashes = true;
            _copModelHash = EvoVNatives.GetHashKey("s_m_y_cop_01");
            _copCarModelHash = EvoVNatives.GetHashKey("police3");

            _copRelHashes = new HashSet<uint>();
            for (int i = 0; i < CopGroupNames.Length; i++)
            {
                _copRelHashes.Add(EvoVNatives.GetHashKey(CopGroupNames[i]));
            }

            _gangRelHashes = new HashSet<uint>();
            for (int i = 0; i < GangOrSecurityGroupNames.Length; i++)
            {
                _gangRelHashes.Add(EvoVNatives.GetHashKey(GangOrSecurityGroupNames[i]));
            }
        }
    }
}
