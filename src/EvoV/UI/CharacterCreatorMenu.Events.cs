using System;
using System.Collections.Generic;
using System.Globalization;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Persistence;
using GTA;
using GTA.UI;
using LemonUI;
using LemonUI.Menus;
using Direction = LemonUI.Menus.Direction;

namespace EvoV.UI
{
    public sealed partial class CharacterCreatorMenu
    {
        private void OnNameItemActivated(object sender, EventArgs e)
        {
            try
            {
                string entered = Game.GetUserInput(WindowTitle.EnterChallengeName, _workingName, 24);
                if (!string.IsNullOrWhiteSpace(entered))
                {
                    _workingName = entered.Trim();
                    _nameItem.AltTitle = _workingName;
                }
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "Failed reading on-screen character name input.", ex);
            }
        }

        private void OnGenderChanged(object sender, ItemChangedEventArgs<CharacterGender> e)
        {
            if (_suppressEvents)
            {
                return;
            }

            CharacterGender newGender = e.Object;
            if (newGender == _workingGender)
            {
                return;
            }

            _workingGender = newGender;
            _suppressEvents = true;
            try
            {
                RefreshPresetOptions(newGender, selectFirst: true);
            }
            finally
            {
                _suppressEvents = false;
            }

            IReadOnlyList<CreatorPreset> presets = CreatorPresets.GetPresets(newGender);
            _workingAppearance = presets.Count > 0 ? presets[0].Appearance : CharacterAppearance.CreateDefault();

            ApplyModelAndAppearancePreview();
            RefreshDynamicLimitsAndSyncUi(Game.Player?.Character);
        }

        private void OnPresetChanged(object sender, ItemChangedEventArgs<PresetOption> e)
        {
            if (_suppressEvents || e.Object == null || e.Object.Preset == null)
            {
                return;
            }

            _workingAppearance = e.Object.Preset.Appearance;
            ApplyWorkingAppearanceToPed();
            RefreshDynamicLimitsAndSyncUi(Game.Player?.Character);
        }

        private void OnCameraZoomChanged(object sender, ItemChangedEventArgs<CameraFocusOption> e)
        {
            if (_suppressEvents)
            {
                return;
            }

            _cameraController.SetFocusMode(e.Object.Focus);
        }

        private void OnConfirmActivated(object sender, EventArgs e)
        {
            _workingAppearance = AppearanceDataValidator.Sanitize(_workingAppearance);

            if (!_isEditMode)
            {
                SpawnPointPreset selectedSpawn = _spawnItem.SelectedItem != null
                    ? _spawnItem.SelectedItem.Preset
                    : SpawnPresets.Default;

                string safeName = string.IsNullOrWhiteSpace(_workingName) ? "Nomad" : _workingName.Trim();
                string uniqueId = GenerateUniqueProfileId(safeName);

                // sinkronkan display name dengan unique id agar kartu menu tidak identik
                string baseSlug = ProfileStore.SanitizeProfileId(safeName);
                if (!string.Equals(uniqueId, baseSlug, StringComparison.OrdinalIgnoreCase))
                {
                    string tail = uniqueId.Substring(baseSlug.Length).TrimStart('-');
                    safeName = $"{safeName} {tail}";
                }

                CharacterProfile profile = CharacterProfile.CreateNewHardcore(uniqueId, safeName, _workingGender, selectedSpawn);
                profile.Appearance = _workingAppearance;
                profile.IsInitialized = true;

                try
                {
                    _profileStore.SaveProfile(profile);
                }
                catch (Exception ex)
                {
                    _logger?.Error(ComponentName, $"Failed saving new profile '{profile.Id}'.", ex);
                    Notification.PostTicker("~r~EvoV: Failed to save new character profile.", true);
                    return;
                }

                if (_studioEnvironment.IsInMugshotRoom && !GTA.UI.Screen.IsFadedOut && !GTA.UI.Screen.IsFadingOut)
                {
                    GTA.UI.Screen.FadeOut(250);
                    Script.Wait(280);
                }

                Action<CharacterProfile, SpawnPointPreset> confirmNew = _onConfirmNew;
                FinishSessionAndCloseCamera();
                confirmNew?.Invoke(profile, selectedSpawn);
                return;
            }

            if (_editingProfile == null)
            {
                FinishSessionAndCloseCamera();
                return;
            }

            _editingProfile.Gender = _workingGender;
            _editingProfile.Appearance = _workingAppearance;
            _editingProfile.IsInitialized = true;

            try
            {
                _profileStore.SaveProfile(_editingProfile);
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"Failed saving edited profile '{_editingProfile.Id}'.", ex);
                Notification.PostTicker("~r~EvoV: Failed to save character appearance.", true);
                return;
            }

            CharacterProfile edited = _editingProfile;
            Action<CharacterProfile> confirmEdit = _onConfirmEdit;
            bool restoreLivePed = CreatorStudioMath.RequiresLivePedAppearanceRestoreOnConfirm(_isEditMode, _isUndressPreviewActive);
            FinishSessionAndCloseCamera();
            if (restoreLivePed)
            {
                ApplyWorkingAppearanceToPed();
            }

            confirmEdit?.Invoke(edited);
        }

        private void FinishSessionAndCloseCamera()
        {
            _isSessionOpen = false;
            _isUndressPreviewActive = false;
            _studioUi.Close();
            _cameraController.Close();
            _studioEnvironment.ExitStudio(restorePosition: false, allowWait: false);
            HideAllCreatorMenus();
            ClearSessionCallbacks();
        }

        private void ClearSessionCallbacks()
        {
            _onConfirmNew = null;
            _onConfirmEdit = null;
            _onCancel = null;
        }
    }
}
