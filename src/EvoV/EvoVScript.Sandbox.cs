using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using EvoV.AI;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using EvoV.Sandbox;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;
using GTA.UI;
using LemonUI;

namespace EvoV
{
    public sealed partial class EvoVScript
    {
        private void HandleNewCharacterRequest()
        {
            bool fadedOut = false;
            try
            {
                if (!_isAborting && IsRunning)
                {
                    GTA.UI.Screen.FadeOut(TransitionFadeMs);
                    Wait(TransitionFadeMs + 50);
                    fadedOut = true;
                }

                _mainMenu.BeginNewCharacterCreator();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"HandleNewCharacterRequest failed ({BuildDiagnosticContext()}).", ex);
                Notification.PostTicker("~r~EvoV: Failed to open Character Creator.", false);
            }
            finally
            {
                if (fadedOut && !GTA.UI.Screen.IsFadedIn && !GTA.UI.Screen.IsFadingIn)
                {
                    GTA.UI.Screen.FadeIn(TransitionFadeMs);
                }
            }
        }

        private void HandleEnterSandboxRequest()
        {
            try
            {
                CharacterProfile profile = ResolveInitialProfile();
                if (profile == null)
                {
                    Notification.PostTicker("~y~EvoV: No saved character profile found. Create a new character first.", false);
                    _mainMenu.Open();
                    return;
                }

                EnterSandbox(profile, isNewCharacter: false);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"HandleEnterSandboxRequest failed ({BuildDiagnosticContext()}).", ex);
                Notification.PostTicker("~r~EvoV: Failed to enter Sandbox mode.", false);
            }
        }

        private void HandleOpenEditAppearance(CharacterProfile active)
        {
            if (active == null)
            {
                return;
            }

            try
            {
                // Flush live gameplay state before entering creator preview so an abort never saves preview state.
                _survivalState.ForceAutoSave("pre-edit-appearance");

                _creatorMenu.OpenForEdit(
                    active,
                    updatedProfile =>
                    {
                        CharacterProfile target = updatedProfile ?? active;
                        if (!ReferenceEquals(_survivalState.ActiveProfile, target))
                        {
                            _survivalState.BindProfile(target);
                        }

                        _survivalState.ApplyLoadoutToPed();
                        _survivalState.ForceAutoSave("edit-appearance");
                        Notification.PostTicker("~g~EvoV: Character appearance updated.", false);
                    },
                    () =>
                    {
                        if (_isAborting)
                        {
                            return;
                        }

                        _survivalState.ApplyLoadoutToPed();
                        if (!_mainMenu.IsMenuReopenSuppressed)
                        {
                            _mainMenu.Open();
                        }
                    });
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"HandleOpenEditAppearance failed ({BuildDiagnosticContext()}).", ex);
                Notification.PostTicker("~r~EvoV: Failed to open character appearance editor.", false);
            }
        }

        private void HandleBeforeNewCharacter()
        {
            try
            {
                if (_isSandboxActive)
                {
                    _survivalState.ForceAutoSave("pre-new-character");
                    return;
                }

                if (!_storySnapshot.IsCaptured)
                {
                    CaptureStorySnapshot();
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"HandleBeforeNewCharacter failed ({BuildDiagnosticContext()}).", ex);
            }
        }

        private void HandleCancelNewCharacter()
        {
            if (_isAborting)
            {
                return;
            }

            try
            {
                if (_isSandboxActive)
                {
                    CharacterProfile active = _survivalState.ActiveProfile;
                    if (active != null)
                    {
                        if (_appearanceService.SwitchToFreemodeAndApply(active))
                        {
                            TeleportPedToProfileSpawn(active);
                            _survivalState.ApplyLoadoutToPed();
                        }
                        else
                        {
                            _logger.Warn(ComponentName, $"Failed to restore active Sandbox profile '{active.Id}' after cancelling creator.");
                        }
                    }

                    return;
                }

                if (_storySnapshot.IsCaptured)
                {
                    RestoreStorySnapshot();
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"HandleCancelNewCharacter failed ({BuildDiagnosticContext()}).", ex);
            }
        }

        private void EnterSandbox(CharacterProfile profile, bool isNewCharacter)
        {
            if (profile == null)
            {
                _logger.Warn(ComponentName, "EnterSandbox called with null profile.");
                return;
            }

            bool wasSandboxActive = _isSandboxActive;

            try
            {
                if (wasSandboxActive)
                {
                    // Avoid overwriting the previous profile with the temporary creator preview ped.
                    if (!isNewCharacter)
                    {
                        _survivalState.ForceAutoSave("switch-profile");
                    }
                }
                else if (!_storySnapshot.IsCaptured && !CaptureStorySnapshot())
                {
                    Notification.PostTicker("~r~EvoV: Unable to snapshot Story Mode player state.", false);
                    return;
                }

                bool didFadeOut = GTA.UI.Screen.IsFadedOut || GTA.UI.Screen.IsFadingOut;
                Ped currentPed = Game.Player?.Character;
                if (!didFadeOut && !_isAborting && IsRunning && currentPed != null && currentPed.Exists())
                {
                    float distSq = Vector3.DistanceSquared(
                        currentPed.Position,
                        new Vector3(profile.SpawnX, profile.SpawnY, profile.SpawnZ));
                    if (isNewCharacter || distSq > DistantTeleportFadeThreshold * DistantTeleportFadeThreshold)
                    {
                        GTA.UI.Screen.FadeOut(TransitionFadeMs);
                        Wait(TransitionFadeMs + 50);
                        didFadeOut = true;
                    }
                }

                if (!wasSandboxActive)
                {
                    _walletService.EnterSandboxWallet(profile.Cash, _storySnapshot.ModelHash);
                }

                if (!_appearanceService.SwitchToFreemodeAndApply(profile))
                {
                    if (didFadeOut && !GTA.UI.Screen.IsFadedIn)
                    {
                        GTA.UI.Screen.FadeIn(TransitionFadeMs);
                    }

                    _logger.Error(ComponentName, $"Failed to switch to freemode model for profile '{profile.Id}'.");
                    Notification.PostTicker("~r~EvoV: Failed to load freemode character model.", false);

                    if (!wasSandboxActive && _storySnapshot.IsCaptured)
                    {
                        RestoreStorySnapshot();
                    }

                    if (!wasSandboxActive)
                    {
                        _walletService.ExitSandboxWallet();
                    }

                    return;
                }

                TeleportPedToProfileSpawn(profile);
                if (didFadeOut)
                {
                    WaitForCollisionLoad(Game.Player?.Character, MaxCollisionWaitMs);
                    GTA.UI.Screen.FadeIn(TransitionFadeMs);
                }

                if (wasSandboxActive)
                {
                    // Drop any carried body before the brain resets its registry, otherwise the
                    // attach would survive while the IsBeingCarried flag is wiped.
                    _npcCarryModule?.OnSandboxExit();
                    _npcInteractionModule?.OnSandboxExit();
                    _npcBrainModule?.OnSandboxExit();
                    _npcLootModule?.OnSandboxExit();
                    _propertyModule?.OnSandboxExit();
                    _stashModule?.OnSandboxExit();
                    _interiorModule?.OnSandboxExit();
                    _shopModule?.OnSandboxExit();
                    _fishingModule?.OnSandboxExit();
                    _bankingModule?.OnSandboxExit();
                    _phoneModule?.OnSandboxExit();
                    _respawnManager?.OnSandboxExit();
                    _cashPickupModule?.OnSandboxExit();
                    _inventoryService?.OnSandboxExit();
                    EvoVNatives.ClearPlayerWantedLevel();
                    _npcBrainModule?.OnSandboxEnter();
                    _npcCarryModule?.OnSandboxEnter();
                    _npcLootModule?.OnSandboxEnter();
                    _npcInteractionModule?.OnSandboxEnter();
                }

                _survivalState.BindProfile(profile);
                if (wasSandboxActive)
                {
                    _inventoryService?.OnSandboxEnter();
                    _interiorModule?.OnSandboxEnter();
                    _stashModule?.OnSandboxEnter();
                    _propertyModule?.OnSandboxEnter();
                    _interiorModule?.RestoreInteriorOnSandboxEnter(profile);
                    _shopModule?.OnSandboxEnter();
                    _fishingModule?.OnSandboxEnter();
                    _phoneModule?.OnSandboxEnter();
                    _bankingModule?.OnSandboxEnter();
                    _respawnManager?.OnSandboxEnter();
                    _cashPickupModule?.OnSandboxEnter();
                }

                _survivalState.ApplyLoadoutToPed();

                if (!wasSandboxActive)
                {
                    EvoVNatives.ClearPlayerWantedLevel();
                    _isSandboxActive = true;
                    _scheduler.NotifySandboxEnter();
                    _interiorModule?.RestoreInteriorOnSandboxEnter(profile);
                }

                if (isNewCharacter)
                {
                    _inventoryService?.GrantNewCharacterStarterPack();
                }

                PersistLastActiveProfileId(profile.Id);

                string action = wasSandboxActive
                    ? (isNewCharacter ? "Created and switched to" : "Switched to")
                    : "Entered Sandbox as";
                _logger.Info(ComponentName, $"{action} profile '{profile.Id}' ({profile.Name}, New={isNewCharacter}).");
                Notification.PostTicker($"~g~EvoV: {action} {profile.Name}.", false);
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, $"EnterSandbox failed for profile '{profile.Id}' ({BuildDiagnosticContext()}).", ex);
                Notification.PostTicker("~r~EvoV: Error entering Sandbox mode. Check logs/evov.log.", false);

                if (!wasSandboxActive)
                {
                    _isSandboxActive = false;
                    if (_storySnapshot.IsCaptured)
                    {
                        RestoreStorySnapshot();
                    }

                    _walletService.ExitSandboxWallet();
                }
            }
        }

        private void ExitSandbox(bool skipAutoSave = false)
        {
            if (!_isSandboxActive)
            {
                if (_storySnapshot.IsCaptured)
                {
                    RestoreStorySnapshot();
                }

                return;
            }

            if (!skipAutoSave)
            {
                try
                {
                    _survivalState.ForceAutoSave("exit-sandbox");
                }
                catch (Exception ex)
                {
                    _logger.Error(ComponentName, $"Failed to flush auto-save while exiting Sandbox ({BuildDiagnosticContext()}).", ex);
                }
            }

            _isSandboxActive = false;

            try
            {
                _scheduler.NotifySandboxExit();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error notifying scheduler on Sandbox exit.", ex);
            }

            _survivalState.BindProfile(null);
            _survivalNeedsModule?.ResetRuntimeOverrides();

            try
            {
                EvoVNatives.ClearPlayerWantedLevel();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error clearing wanted level on Sandbox exit.", ex);
            }

            RestoreStorySnapshot();

            try
            {
                _walletService.ExitSandboxWallet();
            }
            catch (Exception ex)
            {
                _logger.Error(ComponentName, "Error restoring Story Mode cash on Sandbox exit.", ex);
            }

            if (!GTA.UI.Screen.IsFadedIn && !GTA.UI.Screen.IsFadingIn)
            {
                GTA.UI.Screen.FadeIn(250);
            }

            _logger.Info(ComponentName, "Exited Sandbox Mode and restored Story Mode.");
            Notification.PostTicker("~b~EvoV: Returned to Story Mode.", false);
        }

        private void WaitForCollisionLoad(Ped ped, int timeoutMs)
        {
            if (ped == null || !ped.Exists() || !IsRunning || _isAborting)
            {
                return;
            }

            long start = _sessionStopwatch.ElapsedMilliseconds;
            while (IsRunning && !_isAborting && ped.Exists() && !EvoVNatives.HasCollisionLoadedAroundEntity(ped.Handle))
            {
                if (_sessionStopwatch.ElapsedMilliseconds - start >= timeoutMs)
                {
                    break;
                }

                Wait(50);
            }
        }
    }
}
