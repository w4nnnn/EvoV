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
    /// <summary>
    /// LemonUI Character Creator handling new freemode profile creation and existing appearance editing.
    /// </summary>
    public sealed partial class CharacterCreatorMenu : ICreatorStudioHost
    {
        private const string ComponentName = "CharacterCreatorMenu";
        private const float QuickRotateStepDeg = 30f;
        private const float ContinuousRotateDegPerTick = 2.0f;

        private static readonly string[] MicroMorphNames =
        {
            "Nose Width",
            "Nose Peak Height",
            "Nose Peak Length",
            "Nose Bone Height",
            "Nose Peak Lowering",
            "Nose Bone Twist",
            "Eyebrow Height",
            "Eyebrow Forward",
            "Cheekbone Height",
            "Cheekbone Width",
            "Cheeks Width",
            "Eyes Opening",
            "Lips Thickness",
            "Jaw Bone Width",
            "Jaw Bone Back Length",
            "Chin Bone Lowering",
            "Chin Bone Length",
            "Chin Bone Width",
            "Chin Cleft",
            "Neck Thickness"
        };

        private static readonly OverlaySlotInfo[] OverlaySlots =
        {
            new OverlaySlotInfo(0, "Blemishes", 0),
            new OverlaySlotInfo(1, "Facial Hair", 1),
            new OverlaySlotInfo(2, "Eyebrows", 1),
            new OverlaySlotInfo(3, "Ageing", 0),
            new OverlaySlotInfo(4, "Makeup", 2),
            new OverlaySlotInfo(5, "Blush", 2),
            new OverlaySlotInfo(6, "Complexion", 0),
            new OverlaySlotInfo(7, "Sun Damage", 0),
            new OverlaySlotInfo(8, "Lipstick", 2),
            new OverlaySlotInfo(9, "Moles / Freckles", 0),
            new OverlaySlotInfo(10, "Chest Hair", 1),
            new OverlaySlotInfo(11, "Body Blemishes", 0),
            new OverlaySlotInfo(12, "Add Body Blemishes", 0)
        };

        private static readonly ClothingSlotInfo[] ClothingSlots =
        {
            new ClothingSlotInfo(11, "Top"),
            new ClothingSlotInfo(1, "Mask"),
            new ClothingSlotInfo(8, "Undershirt"),
            new ClothingSlotInfo(3, "Torso / Arms"),
            new ClothingSlotInfo(4, "Pants"),
            new ClothingSlotInfo(6, "Shoes"),
            new ClothingSlotInfo(7, "Accessories")
        };

        private static readonly PropSlotInfo[] PropSlots =
        {
            new PropSlotInfo(0, "Hat"),
            new PropSlotInfo(1, "Glasses")
        };

        private readonly ObjectPool _pool;
        private readonly AppearanceService _appearanceService;
        private readonly ProfileStore _profileStore;
        private readonly CreatorCameraController _cameraController;
        private readonly EvoVLogger _logger;
        private readonly CreatorStudioEnvironment _studioEnvironment;
        private readonly CreatorStudioUi _studioUi;
        private readonly Random _rng = new Random();

        private readonly NativeMenu _heritageMenu;
        private readonly NativeMenu _morphMenu;
        private readonly NativeMenu _hairOverlaysMenu;
        private readonly NativeMenu _clothingMenu;

        private readonly NativeItem _nameItem;
        private readonly NativeListItem<SpawnPresetOption> _spawnItem;
        private readonly NativeListItem<CharacterGender> _genderItem;
        private readonly NativeListItem<PresetOption> _presetItem;
        private readonly NativeSubmenuItem _heritageSubmenuItem;
        private readonly NativeSubmenuItem _morphSubmenuItem;
        private readonly NativeSubmenuItem _hairOverlaysSubmenuItem;
        private readonly NativeSubmenuItem _clothingSubmenuItem;
        private readonly NativeListItem<CameraFocusOption> _cameraZoomItem;
        private readonly NativeItem _rotateLeftItem;
        private readonly NativeItem _rotateRightItem;
        private readonly NativeItem _confirmItem;

        // Heritage controls
        private NativeDynamicItem<int> _shapeFirstItem;
        private NativeDynamicItem<int> _shapeSecondItem;
        private NativeDynamicItem<int> _skinFirstItem;
        private NativeDynamicItem<int> _skinSecondItem;
        private NativeDynamicItem<PercentStep> _shapeMixItem;
        private NativeDynamicItem<PercentStep> _skinMixItem;

        // Micro-morph controls (0..19)
        private readonly NativeDynamicItem<MorphStep>[] _morphItems = new NativeDynamicItem<MorphStep>[CharacterAppearance.MicroMorphCount];

        // Hair, Eyes & Overlays controls
        private NativeDynamicItem<int> _hairDrawableItem;
        private NativeDynamicItem<int> _hairTextureItem;
        private NativeDynamicItem<int> _hairColorItem;
        private NativeDynamicItem<int> _hairHighlightItem;
        private NativeDynamicItem<int> _eyeColorItem;
        private NativeListItem<OverlaySlotInfo> _overlaySlotItem;
        private NativeDynamicItem<OverlayStyleOption> _overlayStyleItem;
        private NativeDynamicItem<PercentStep> _overlayOpacityItem;
        private NativeDynamicItem<int> _overlayColorItem;
        private NativeDynamicItem<int> _overlaySecondColorItem;

        // Clothing & Props dynamic trackers
        private readonly Dictionary<int, (NativeDynamicItem<int> Drawable, NativeDynamicItem<int> Texture, int MaxDrawables, int MaxTextures)> _clothingControls
            = new Dictionary<int, (NativeDynamicItem<int>, NativeDynamicItem<int>, int, int)>();
        private readonly Dictionary<int, (NativeDynamicItem<PropDrawableOption> Drawable, NativeDynamicItem<int> Texture, int MaxDrawables, int MaxTextures)> _propControls
            = new Dictionary<int, (NativeDynamicItem<PropDrawableOption>, NativeDynamicItem<int>, int, int)>();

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
        private bool _suppressEvents;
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
            _pool = pool ?? throw new ArgumentNullException(nameof(pool));
            _appearanceService = appearanceService ?? throw new ArgumentNullException(nameof(appearanceService));
            _profileStore = profileStore ?? throw new ArgumentNullException(nameof(profileStore));
            _cameraController = cameraController ?? throw new ArgumentNullException(nameof(cameraController));
            _logger = logger;

            RootMenu = new NativeMenu("EVOV CREATOR", "CHARACTER CREATOR", "Customize your Sandbox character.");
            _heritageMenu = new NativeMenu("EVOV CREATOR", "HERITAGE", "Parent shape & skin tone genetics.");
            _morphMenu = new NativeMenu("EVOV CREATOR", "FACE MICRO-MORPHS", "Fine facial bone sculpting (20 GTAO morphs).");
            _hairOverlaysMenu = new NativeMenu("EVOV CREATOR", "HAIR, EYES & OVERLAYS", "Hair style, tints, eye color, and facial overlays.");
            _clothingMenu = new NativeMenu("EVOV CREATOR", "CLOTHING & PROPS", "Tops, pants, shoes, accessories, hats, and glasses.");

            _nameItem = new NativeItem("Character Name", "Press Select to enter a custom character name.", _workingName);
            _nameItem.Activated += OnNameItemActivated;

            _spawnItem = new NativeListItem<SpawnPresetOption>("Starting Spawn", "Choose where your new survivor wakes up.", BuildSpawnOptions());
            _spawnItem.ItemChanged += (_, _) => { };

            _genderItem = new NativeListItem<CharacterGender>("Gender", "Switch between Male and Female freemode models.", CharacterGender.Male, CharacterGender.Female);
            _genderItem.ItemChanged += OnGenderChanged;

            _presetItem = new NativeListItem<PresetOption>("Starter Preset", "Load a starter look for the selected gender.", BuildPresetOptions(CharacterGender.Male));
            _presetItem.ItemChanged += OnPresetChanged;

            _heritageSubmenuItem = new NativeSubmenuItem(_heritageMenu, RootMenu);
            _morphSubmenuItem = new NativeSubmenuItem(_morphMenu, RootMenu);
            _hairOverlaysSubmenuItem = new NativeSubmenuItem(_hairOverlaysMenu, RootMenu);
            _clothingSubmenuItem = new NativeSubmenuItem(_clothingMenu, RootMenu);

            _cameraZoomItem = new NativeListItem<CameraFocusOption>(
                "Camera Zoom",
                "Switch camera framing between Full Body and Face close-up.",
                new CameraFocusOption(CreatorCameraFocus.FullBody),
                new CameraFocusOption(CreatorCameraFocus.Face));
            _cameraZoomItem.ItemChanged += OnCameraZoomChanged;

            _rotateLeftItem = new NativeItem("Rotate Left", "Orbit camera 30° counter-clockwise (or hold Q / LB).");
            _rotateLeftItem.Activated += (_, _) => _cameraController.RotateYaw(-QuickRotateStepDeg);

            _rotateRightItem = new NativeItem("Rotate Right", "Orbit camera 30° clockwise (or hold E / RB).");
            _rotateRightItem.Activated += (_, _) => _cameraController.RotateYaw(QuickRotateStepDeg);

            _confirmItem = new NativeItem("Confirm & Save", "Finalize character appearance and save profile.");
            _confirmItem.Activated += OnConfirmActivated;

            BuildHeritageMenu();
            BuildMorphMenu();
            BuildHairOverlaysMenu();
            BuildClothingMenu();

            _heritageMenu.Shown += (_, _) => SetFocusAndSyncUi(CreatorCameraFocus.Face);
            _morphMenu.Shown += (_, _) => SetFocusAndSyncUi(CreatorCameraFocus.Face);
            _hairOverlaysMenu.Shown += (_, _) => SetFocusAndSyncUi(CreatorCameraFocus.Face);
            _clothingMenu.Shown += (_, _) => SetFocusAndSyncUi(CreatorCameraFocus.FullBody);

            // Register every menu and submenu in the single shared ObjectPool once.
            _pool.Add(RootMenu);
            _pool.Add(_heritageMenu);
            _pool.Add(_morphMenu);
            _pool.Add(_hairOverlaysMenu);
            _pool.Add(_clothingMenu);

            RebuildRootItems(includeNewCharacterItems: true);
            _studioEnvironment = new CreatorStudioEnvironment(_logger);
            _studioUi = new CreatorStudioUi(this, _cameraController);
        }

        public NativeMenu RootMenu { get; }

        public bool IsOpen => _isSessionOpen;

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
            IReadOnlyList<CreatorPreset> presets = CreatorPresets.GetPresets(_workingGender);
            _workingAppearance = presets.Count > 0 ? presets[0].Appearance : CharacterAppearance.CreateDefault();

            RebuildRootItems(includeNewCharacterItems: true);

            _suppressEvents = true;
            try
            {
                _nameItem.AltTitle = _workingName;
                _spawnItem.SelectedIndex = 0;
                _genderItem.SelectedItem = _workingGender;
                RefreshPresetOptions(_workingGender, selectFirst: true);
                _cameraZoomItem.SelectedIndex = 0;
            }
            finally
            {
                _suppressEvents = false;
            }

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

            RebuildRootItems(includeNewCharacterItems: false);

            _suppressEvents = true;
            try
            {
                _genderItem.SelectedItem = _workingGender;
                RefreshPresetOptions(_workingGender, selectFirst: false);
                _cameraZoomItem.SelectedIndex = 0;
            }
            finally
            {
                _suppressEvents = false;
            }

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
        /// Cancels an active creator session, restores original ped state/camera, and hides all creator menus.
        /// Invokes <c>onCancel</c> so the host can restore loadout, Story, or active Sandbox state.
        /// </summary>
        public void Dismiss(bool allowWait = true)
        {
            if (!_isSessionOpen)
            {
                _studioEnvironment.ExitStudio(restorePosition: false, allowWait: allowWait);
                HideAllCreatorMenus();
                return;
            }

            CancelSession(allowWait);
            HideAllCreatorMenus();
        }

        /// <summary>
        /// Drives per-frame creator camera lighting, quick Q/E orbit input, and cancel-on-close cleanup.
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

            if (!IsAnyCreatorMenuVisible())
            {
                CancelSession();
                return;
            }

            if (Game.IsControlPressed(Control.FrontendLb))
            {
                _cameraController.RotateYaw(-ContinuousRotateDegPerTick);
            }
            else if (Game.IsControlPressed(Control.FrontendRb))
            {
                _cameraController.RotateYaw(ContinuousRotateDegPerTick);
            }

            _cameraController.UpdateTick();
        }

        private void BeginCameraAndMenuSession()
        {
            _isSessionOpen = true;
            HideAllCreatorMenus();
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
