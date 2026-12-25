using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.UI;
using GTA;
using GTA.Math;
using Keys = System.Windows.Forms.Keys;

namespace EvoV.Interiors
{
    public sealed partial class InteriorModule
    {
        /// <summary>
        /// Clears ambient GTA V scenario peds (such as PROP_HUMAN_SEAT_CHAIR spawns on High-End apartment toilets/chairs)
        /// that share the player's active safehouse interior handle.
        /// </summary>
        private void SweepStraySafehousePeds(Ped playerPed, InteriorSpec spec, long nowMs, bool force)
        {
            if (playerPed == null || !playerPed.Exists() || spec == null || spec.Category != InteriorCategory.Safehouse)
            {
                return;
            }

            if (!force && nowMs - _lastSafehousePedSweepMs < SafehousePedSweepIntervalMs)
            {
                return;
            }

            _lastSafehousePedSweepMs = nowMs;

            int activeInteriorId = _pinnedInteriorId;
            if (activeInteriorId <= 0)
            {
                activeInteriorId = EvoVNatives.GetInteriorFromEntity(playerPed.Handle);
            }

            if (activeInteriorId <= 0)
            {
                return;
            }

            Ped[] nearbyPeds = World.GetNearbyPeds(playerPed, SafehousePedSweepRadiusMeters);
            if (nearbyPeds == null || nearbyPeds.Length == 0)
            {
                return;
            }

            int removedCount = 0;
            for (int i = 0; i < nearbyPeds.Length; i++)
            {
                Ped ped = nearbyPeds[i];
                if (ped == null || !ped.Exists() || ped.Handle == playerPed.Handle || ped.IsPlayer)
                {
                    continue;
                }

                if (_isProtectedPed != null && _isProtectedPed(ped.Handle))
                {
                    continue;
                }

                if (EvoVNatives.GetInteriorFromEntity(ped.Handle) != activeInteriorId)
                {
                    continue;
                }

                try
                {
                    ped.Delete();
                    removedCount++;
                }
                catch
                {
                    // Ignore transient entity deletion errors.
                }
            }

            if (removedCount > 0)
            {
                _logger?.Debug(ModuleName, $"Removed {removedCount} stray scenario ped(s) inside safehouse '{spec.Id}'.");
            }
        }

        private void BeginFadeOut()
        {
            EvoVNatives.DoScreenFadeOut(InteriorTransitionStateMachine.DefaultFadeDurationMs);
        }

        private void EnsureMpMapEnabled()
        {
            if (_mpMapActivated)
            {
                return;
            }

            EvoVNatives.OnEnterMp();
            EvoVNatives.SetInstancePriorityMode(1);
            _mpMapActivated = true;
            _logger?.Info(ModuleName, "Activated MP map instance priority for GTAO interior streaming.");
        }

        private void ApplyIplRules(InteriorSpec spec, bool trackForRestore)
        {
            IReadOnlyList<string> removedIpls = spec.RemovedIpls;
            if (removedIpls != null)
            {
                for (int i = 0; i < removedIpls.Count; i++)
                {
                    string ipl = removedIpls[i];
                    if (string.IsNullOrWhiteSpace(ipl))
                    {
                        continue;
                    }

                    if (EvoVNatives.IsIplActive(ipl))
                    {
                        EvoVNatives.RemoveIpl(ipl);
                        if (trackForRestore)
                        {
                            _walkInTracker.RecordIplRemoved(ipl);
                        }
                    }
                }
            }

            IReadOnlyList<string> requiredIpls = spec.RequiredIpls;
            if (requiredIpls != null)
            {
                for (int i = 0; i < requiredIpls.Count; i++)
                {
                    string ipl = requiredIpls[i];
                    if (string.IsNullOrWhiteSpace(ipl))
                    {
                        continue;
                    }

                    if (!EvoVNatives.IsIplActive(ipl))
                    {
                        EvoVNatives.RequestIpl(ipl);
                        if (trackForRestore)
                        {
                            _walkInTracker.RecordIplRequested(ipl);
                        }
                    }
                }
            }
        }

        private static void ApplyEntitySets(int interiorId, InteriorSpec spec)
        {
            IReadOnlyList<string> disabled = spec.DisabledEntitySets;
            if (disabled != null)
            {
                for (int i = 0; i < disabled.Count; i++)
                {
                    string setName = disabled[i];
                    if (!string.IsNullOrWhiteSpace(setName) && EvoVNatives.IsInteriorEntitySetActive(interiorId, setName))
                    {
                        EvoVNatives.DeactivateInteriorEntitySet(interiorId, setName);
                    }
                }
            }

            IReadOnlyList<InteriorEntitySetOption> defaults = spec.DefaultEntitySets;
            if (defaults != null)
            {
                for (int i = 0; i < defaults.Count; i++)
                {
                    InteriorEntitySetOption option = defaults[i];
                    if (option == null || string.IsNullOrWhiteSpace(option.Name))
                    {
                        continue;
                    }

                    if (!EvoVNatives.IsInteriorEntitySetActive(interiorId, option.Name))
                    {
                        EvoVNatives.ActivateInteriorEntitySet(interiorId, option.Name);
                    }

                    if (option.TintIndex.HasValue)
                    {
                        EvoVNatives.SetInteriorEntitySetTintIndex(interiorId, option.Name, option.TintIndex.Value);
                    }
                }
            }
        }

        private void SetPlayerFrozen(Ped playerPed, bool frozen)
        {
            if (playerPed != null && playerPed.Exists())
            {
                EvoVNatives.FreezeEntityPosition(playerPed.Handle, frozen);
            }

            _playerFrozenByTransition = frozen;
        }

        internal static InteriorPoint3 ComputeCompanionWarpPosition(InteriorPoint3 anchor, float headingDegrees, int slotIndex)
        {
            float sideSign = (slotIndex % 2 == 0) ? 0.65f : -0.65f;
            float sideScale = 1.0f + (slotIndex / 2) * 0.5f;
            float lateral = sideSign * sideScale;
            double rad = headingDegrees * (Math.PI / 180.0);
            float rightX = (float)Math.Cos(rad);
            float rightY = (float)Math.Sin(rad);
            return new InteriorPoint3(
                anchor.X + rightX * lateral,
                anchor.Y + rightY * lateral,
                anchor.Z);
        }

        private void WarpFollowingCompanions(InteriorPoint3 anchor, float headingDegrees, bool freeze)
        {
            if (_getFollowingCompanionHandles == null)
            {
                return;
            }

            IReadOnlyList<int> handles = _getFollowingCompanionHandles();
            if (handles == null || handles.Count == 0)
            {
                return;
            }

            int warped = 0;
            for (int i = 0; i < handles.Count; i++)
            {
                int handle = handles[i];
                if (handle == 0)
                {
                    continue;
                }

                try
                {
                    Ped ped = Entity.FromHandle(handle) as Ped;
                    if (ped == null || !ped.Exists() || ped.IsDead)
                    {
                        continue;
                    }

                    InteriorPoint3 slotPos = ComputeCompanionWarpPosition(anchor, headingDegrees, warped);
                    EvoVNatives.ClearPedTasksImmediately(handle);
                    if (freeze)
                    {
                        EvoVNatives.FreezeEntityPosition(handle, true);
                        if (!_frozenCompanionHandles.Contains(handle))
                        {
                            _frozenCompanionHandles.Add(handle);
                        }
                    }

                    EvoVNatives.SetEntityCoordsNoOffset(handle, slotPos.X, slotPos.Y, slotPos.Z);
                    EvoVNatives.SetEntityHeading(handle, headingDegrees);
                    warped++;
                }
                catch
                {
                    // Non-fatal companion warp error
                }
            }

            if (warped > 0)
            {
                _logger?.Debug(ModuleName, $"Warped {warped} following companion(s) with player during interior transition.");
            }
        }

        private void UnfreezeTransitionCompanions()
        {
            if (_frozenCompanionHandles.Count == 0)
            {
                return;
            }

            for (int i = 0; i < _frozenCompanionHandles.Count; i++)
            {
                int handle = _frozenCompanionHandles[i];
                try
                {
                    Ped ped = Entity.FromHandle(handle) as Ped;
                    if (ped != null && ped.Exists())
                    {
                        EvoVNatives.FreezeEntityPosition(handle, false);
                    }
                }
                catch
                {
                    // Non-fatal unfreeze error
                }
            }

            _frozenCompanionHandles.Clear();
        }

        private void UnpinCurrentInterior()
        {
            if (_pinnedInteriorId <= 0)
            {
                return;
            }

            try
            {
                EvoVNatives.UnpinInterior(_pinnedInteriorId);
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, $"Failed unpinning interior {_pinnedInteriorId}.", ex);
            }
            finally
            {
                _pinnedInteriorId = 0;
            }
        }

        private void RecoverAndReset(bool clearActiveInterior, string reason)
        {
            CloseUnitPicker();

            bool isFadedOut = false;
            bool isFadingOut = false;
            try
            {
                isFadedOut = EvoVNatives.IsScreenFadedOut();
                isFadingOut = EvoVNatives.IsScreenFadingOut();
            }
            catch
            {
                // Ignore native probe errors during script abort.
            }

            bool needsFadeIn = _stateMachine.ForceAbort(clearActiveInterior, isFadedOut, isFadingOut);

            if (_playerFrozenByTransition)
            {
                try
                {
                    Ped ped = Game.Player?.Character;
                    SetPlayerFrozen(ped, false);
                }
                catch
                {
                    _playerFrozenByTransition = false;
                }
            }

            UnfreezeTransitionCompanions();

            if (clearActiveInterior)
            {
                UnpinCurrentInterior();
            }

            if (needsFadeIn)
            {
                try
                {
                    EvoVNatives.DoScreenFadeIn(InteriorTransitionStateMachine.DefaultFadeDurationMs);
                    _logger?.Warn(ModuleName, $"Recovered screen fade-in during interior reset (reason={reason}).");
                }
                catch (Exception ex)
                {
                    _logger?.Error(ModuleName, $"Failed recovering screen fade-in (reason={reason}).", ex);
                }
            }
        }

        private void SyncBlips()
        {
            bool shouldShowBlips = _config.EnableInteriors && _config.ShowInteriorBlips;
            if (shouldShowBlips && !_blipsCreated)
            {
                CreateBlips();
            }
            else if (!shouldShowBlips && _blipsCreated)
            {
                RemoveAllBlips();
            }
        }

        private void CreateBlips()
        {
            RemoveAllBlips();

            IReadOnlyList<BuildingBlipSpec> blips = InteriorBuildingEntryEvaluator.BuildExteriorBlips(_catalog, _getPropertyAccess);
            for (int i = 0; i < blips.Count; i++)
            {
                BuildingBlipSpec blipSpec = blips[i];
                int blip = EvoVNatives.AddBlipForCoord(
                    blipSpec.Position.X,
                    blipSpec.Position.Y,
                    blipSpec.Position.Z);
                if (blip == 0)
                {
                    continue;
                }

                EvoVNatives.SetBlipSprite(blip, blipSpec.Sprite);
                EvoVNatives.SetBlipColour(blip, blipSpec.Color);
                EvoVNatives.SetBlipScale(blip, 0.85f);
                EvoVNatives.SetBlipAsShortRange(blip, blipSpec.ShortRange);
                EvoVNatives.SetBlipName(blip, blipSpec.Label);
                _blipHandles.Add(blip);
            }

            _blipsCreated = true;
        }

        private void RemoveAllBlips()
        {
            if (_blipHandles.Count > 0)
            {
                foreach (int blip in _blipHandles)
                {
                    try
                    {
                        if (EvoVNatives.DoesBlipExist(blip))
                        {
                            EvoVNatives.RemoveBlip(blip);
                        }
                    }
                    catch
                    {
                        // Ignore cleanup errors during abort.
                    }
                }

                _blipHandles.Clear();
            }

            _blipsCreated = false;
        }
    }
}
