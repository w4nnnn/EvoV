using System;
using System.Collections.Generic;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.Overlay;
using EvoV.Persistence;
using GTA;
using LemonUI;

namespace EvoV.UI
{
    /// <summary>
    /// Character Creator host driving <see cref="CreatorStudioUi"/> for new freemode profiles and appearance editing.
    /// </summary>
    public sealed partial class CharacterCreatorMenu
    {
        private const string ComponentName = "CharacterCreatorMenu";

        private static readonly int[] OverlayDefaultColorTypes = { 0, 1, 1, 0, 2, 2, 0, 0, 2, 0, 1, 0, 0 };
        private static readonly int[] ClothingComponentIds = { 11, 1, 8, 3, 4, 6, 7 };
        private static readonly int[] PropSlotIds = { 0, 1 };

        private readonly AppearanceService _appearanceService;
        private readonly ProfileStore _profileStore;
        private readonly CreatorCameraController _cameraController;
        private readonly EvoVLogger _logger;
        private readonly CreatorStudioEnvironment _studioEnvironment;
        private readonly CreatorStudioUi _studioUi;
        private readonly Random _rng = new Random();
        private OverlayBridgeServer _overlayBridge;

        private readonly IReadOnlyList<SpawnPointPreset> _spawnOptions = SpawnPresets.All;
        private IReadOnlyList<CreatorPreset> _presetOptions = CreatorPresets.GetPresets(CharacterGender.Male);
        private int _selectedSpawnIndex;
        private int _selectedPresetIndex;
        private int _selectedOverlaySlotIndex;

        private readonly Dictionary<int, (int MaxDrawables, int MaxTextures)> _clothingLimits
            = new Dictionary<int, (int, int)>();
        private readonly Dictionary<int, (int MaxDrawables, int MaxTextures)> _propLimits
            = new Dictionary<int, (int, int)>();

        // Dynamic native bounds
        private int _maxHairDrawables = 1;
        private int _maxHairTextures = 1;
        private int _maxHairTints = AppearanceDataValidator.MaxHairTintIndex + 1;
        private int _maxMakeupTints = AppearanceDataValidator.MaxHairTintIndex + 1;
        private int _maxActiveOverlayStyles = 1;

        // Session state
        private bool _isSessionOpen;
        private bool _isEditMode;
        private bool _isUndressPreviewActive;
        private string _workingName = "Nomad";
        private CharacterGender _workingGender = CharacterGender.Male;
        private CharacterAppearance _workingAppearance = CharacterAppearance.CreateDefault();
        private CharacterProfile _editingProfile;
        private CharacterGender _originalGenderBackup;
        private CharacterAppearance _originalAppearanceBackup;
        private Action<CharacterProfile, SpawnPointPreset> _onConfirmNew;
        private Action<CharacterProfile> _onConfirmEdit;
        private Action _onCancel;

        public CharacterCreatorMenu(
            ObjectPool pool,
            AppearanceService appearanceService,
            ProfileStore profileStore,
            CreatorCameraController cameraController,
            EvoVLogger logger = null)
        {
            if (pool == null)
            {
                throw new ArgumentNullException(nameof(pool));
            }

            _appearanceService = appearanceService ?? throw new ArgumentNullException(nameof(appearanceService));
            _profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
            _cameraController = cameraController ?? throw new ArgumentNullException(nameof(cameraController));
            _logger = logger;

            _studioEnvironment = new CreatorStudioEnvironment(_logger);
            _studioUi = new CreatorStudioUi(this, _cameraController);
        }

        public bool IsOpen => _isSessionOpen;

        internal OverlayBridgeServer OverlayBridge => _overlayBridge;

        public void SetOverlayBridge(OverlayBridgeServer bridge)
        {
            _overlayBridge = bridge;
        }

        public void OpenForNewProfile(Action<CharacterProfile, SpawnPointPreset> onConfirm, Action onCancel = null)
        {
            _isEditMode = false;
            _isUndressPreviewActive = false;
            _editingProfile = null;
            _onConfirmNew = onConfirm;
            _onConfirmEdit = null;
            _onCancel = onCancel;

            _workingGender = CharacterGender.Male;
            _workingName = SuggestDefaultName();
            _selectedSpawnIndex = 0;
            _selectedOverlaySlotIndex = 0;
            RefreshPresetOptions(_workingGender, selectFirst: true);
            _workingAppearance = _presetOptions.Count > 0
                ? _presetOptions[0].Appearance
                : CharacterAppearance.CreateDefault();

            _studioEnvironment.EnterMugshotRoom(captureRestorePosition: true);
            ApplyModelAndAppearancePreview();
            RefreshDynamicLimitsAndSyncUi(Game.Player?.Character);
            BeginCameraAndMenuSession();
        }

        public void OpenForEdit(CharacterProfile existing, Action<CharacterProfile> onConfirm, Action onCancel = null)
        {
            if (existing == null)
            {
                throw new ArgumentNullException(nameof(existing));
            }

            _isEditMode = true;
            _isUndressPreviewActive = false;
            _editingProfile = existing;
            _originalGenderBackup = existing.Gender;
            _originalAppearanceBackup = AppearanceDataValidator.Sanitize(existing.Appearance);

            _onConfirmEdit = onConfirm;
            _onConfirmNew = null;
            _onCancel = onCancel;

            _workingGender = existing.Gender == CharacterGender.Female
                ? CharacterGender.Female
                : CharacterGender.Male;
            _workingName = string.IsNullOrWhiteSpace(existing.Name) ? "Nomad" : existing.Name;
            _workingAppearance = AppearanceDataValidator.Sanitize(existing.Appearance);
            _selectedOverlaySlotIndex = 0;
            RefreshPresetOptions(_workingGender, selectFirst: false);

            Ped currentPed = Game.Player?.Character;
            string targetModel = AppearanceDataValidator.GetModelName(_workingGender);
            uint targetHash = StringHash.AtStringHashUtf8(targetModel);
            if (currentPed == null || !currentPed.Exists() || (uint)currentPed.Model.Hash != targetHash)
            {
                ApplyModelAndAppearancePreview();
            }
            else
            {
                ApplyWorkingAppearanceToPed();
            }

            RefreshDynamicLimitsAndSyncUi(Game.Player?.Character);
            BeginCameraAndMenuSession();
        }

        /// <summary>
        /// Cancels an active creator session, restores original ped state/camera, and closes studio UI.
        /// Invokes <c>onCancel</c> so the host can restore loadout, Story, or active Sandbox state.
        /// </summary>
        public void Dismiss(bool allowWait = true)
        {
            if (!_isSessionOpen)
            {
                _studioEnvironment.ExitStudio(restorePosition: false, allowWait: allowWait);
                return;
            }

            CancelSession(allowWait);
        }

        /// <summary>
        /// Closes the active studio UI on Escape so <see cref="Update"/> cancels the session
        /// cleanly on the next script tick without calling <see cref="Script.Wait"/> inside KeyDown.
        /// </summary>
        public void HandleEscape()
        {
            if (!_isSessionOpen)
            {
                return;
            }

            _studioUi.Close();
        }

        /// <summary>
        /// Drives per-frame creator studio UI, camera lighting, and cancel-on-close cleanup.
        /// </summary>
        public void Update()
        {
            if (!_isSessionOpen)
            {
                return;
            }

            if (_studioUi.IsOpen)
            {
                _studioUi.UpdateAndDraw();
                _cameraController.UpdateTick();
                return;
            }

            CancelSession();
        }

        private void BeginCameraAndMenuSession()
        {
            _isSessionOpen = true;
            _studioUi.Open();

            Ped ped = Game.Player?.Character;
            _cameraController.Open(ped);
            _cameraController.SetFocusMode(CreatorCameraFocus.FullBody);
        }

        private void CancelSession(bool allowWait = true)
        {
            if (!_isSessionOpen)
            {
                return;
            }

            bool fadedOut = false;
            if (allowWait && _studioEnvironment.IsInMugshotRoom && !GTA.UI.Screen.IsFadedOut && !GTA.UI.Screen.IsFadingOut)
            {
                GTA.UI.Screen.FadeOut(250);
                Script.Wait(280);
                fadedOut = true;
            }

            _isSessionOpen = false;
            _isUndressPreviewActive = false;
            _studioUi.Close();
            _cameraController.Close();
            _studioEnvironment.ExitStudio(restorePosition: !_isEditMode, allowWait: allowWait);

            if (_isEditMode && _editingProfile != null)
            {
                _editingProfile.Gender = _originalGenderBackup;
                _editingProfile.Appearance = _originalAppearanceBackup;

                Ped currentPed = Game.Player?.Character;
                uint expectedHash = StringHash.AtStringHashUtf8(AppearanceDataValidator.GetModelName(_originalGenderBackup));
                if (currentPed == null || !currentPed.Exists() || (uint)currentPed.Model.Hash != expectedHash)
                {
                    _appearanceService.SwitchToFreemodeAndApply(_editingProfile);
                }
                else
                {
                    _appearanceService.ApplyAppearance(currentPed, _editingProfile);
                }
            }

            Action cancelCallback = _onCancel;
            ClearSessionCallbacks();
            cancelCallback?.Invoke();

            if (fadedOut && !GTA.UI.Screen.IsFadedIn && !GTA.UI.Screen.IsFadingIn)
            {
                GTA.UI.Screen.FadeIn(250);
            }
        }
    }
}
