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
    public sealed class CharacterCreatorMenu : ICreatorStudioHost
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

        private void RebuildRootItems(bool includeNewCharacterItems)
        {
            RootMenu.Clear();

            if (includeNewCharacterItems)
            {
                RootMenu.Add(_nameItem);
                RootMenu.Add(_spawnItem);
            }

            RootMenu.Add(_genderItem);
            RootMenu.Add(_presetItem);
            RootMenu.Add(_heritageSubmenuItem);
            RootMenu.Add(_morphSubmenuItem);
            RootMenu.Add(_hairOverlaysSubmenuItem);
            RootMenu.Add(_clothingSubmenuItem);
            RootMenu.Add(_cameraZoomItem);
            RootMenu.Add(_rotateLeftItem);
            RootMenu.Add(_rotateRightItem);
            RootMenu.Add(_confirmItem);
        }

        private void BuildHeritageMenu()
        {
            _shapeFirstItem = CreateCyclicIntItem("Mother / Shape 1", "Primary head shape parent (0..45).", 0, () => AppearanceDataValidator.MaxHeadBlendId + 1, v =>
            {
                _workingAppearance.HeadBlend.ShapeFirstId = v;
                ApplyWorkingAppearanceToPed();
            });
            _shapeSecondItem = CreateCyclicIntItem("Father / Shape 2", "Secondary head shape parent (0..45).", 0, () => AppearanceDataValidator.MaxHeadBlendId + 1, v =>
            {
                _workingAppearance.HeadBlend.ShapeSecondId = v;
                ApplyWorkingAppearanceToPed();
            });
            _skinFirstItem = CreateCyclicIntItem("Skin Tone 1", "Primary skin tone parent (0..45).", 0, () => AppearanceDataValidator.MaxHeadBlendId + 1, v =>
            {
                _workingAppearance.HeadBlend.SkinFirstId = v;
                ApplyWorkingAppearanceToPed();
            });
            _skinSecondItem = CreateCyclicIntItem("Skin Tone 2", "Secondary skin tone parent (0..45).", 0, () => AppearanceDataValidator.MaxHeadBlendId + 1, v =>
            {
                _workingAppearance.HeadBlend.SkinSecondId = v;
                ApplyWorkingAppearanceToPed();
            });

            _shapeMixItem = new NativeDynamicItem<PercentStep>("Shape Mix", "Blend between Shape 1 (0.00) and Shape 2 (1.00).", new PercentStep(10, 20));
            _shapeMixItem.ItemChanged += (_, e) =>
            {
                PercentStep next = e.Object.Step(e.Direction);
                e.Object = next;
                _workingAppearance.HeadBlend.ShapeMix = next.Value;
                ApplyWorkingAppearanceToPed();
            };

            _skinMixItem = new NativeDynamicItem<PercentStep>("Skin Mix", "Blend between Skin 1 (0.00) and Skin 2 (1.00).", new PercentStep(10, 20));
            _skinMixItem.ItemChanged += (_, e) =>
            {
                PercentStep next = e.Object.Step(e.Direction);
                e.Object = next;
                _workingAppearance.HeadBlend.SkinMix = next.Value;
                ApplyWorkingAppearanceToPed();
            };

            _heritageMenu.Add(_shapeFirstItem);
            _heritageMenu.Add(_shapeSecondItem);
            _heritageMenu.Add(_skinFirstItem);
            _heritageMenu.Add(_skinSecondItem);
            _heritageMenu.Add(_shapeMixItem);
            _heritageMenu.Add(_skinMixItem);
        }

        private void BuildMorphMenu()
        {
            for (int i = 0; i < CharacterAppearance.MicroMorphCount; i++)
            {
                int morphIndex = i;
                string label = i < MicroMorphNames.Length ? MicroMorphNames[i] : $"Morph {i}";
                var item = new NativeDynamicItem<MorphStep>(label, $"Adjust {label} (-1.0 to +1.0).", new MorphStep(0));
                item.ItemChanged += (_, e) =>
                {
                    MorphStep next = e.Object.Step(e.Direction);
                    e.Object = next;
                    _workingAppearance.MicroMorphs[morphIndex] = next.Value;
                    ApplyWorkingAppearanceToPed();
                };

                _morphItems[i] = item;
                _morphMenu.Add(item);
            }
        }

        private void BuildHairOverlaysMenu()
        {
            _hairDrawableItem = CreateCyclicIntItem("Hair Style", "Select hair drawable index.", 0, () => _maxHairDrawables, v =>
            {
                _workingAppearance.HairDrawable = v;
                _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].DrawableId = v;

                Ped ped = Game.Player?.Character;
                int pedHandle = ped != null && ped.Exists() ? ped.Handle : 0;
                _maxHairTextures = Math.Max(1, EvoVNatives.GetNumTextureVariations(pedHandle, AppearanceDataValidator.HairComponentSlot, v));
                if (_workingAppearance.HairTexture >= _maxHairTextures)
                {
                    _workingAppearance.HairTexture = 0;
                    _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].TextureId = 0;
                }

                _hairTextureItem.SelectedItem = _workingAppearance.HairTexture;
                ApplyWorkingAppearanceToPed();
            });

            _hairTextureItem = CreateCyclicIntItem("Hair Texture", "Select hair texture variation.", 0, () => _maxHairTextures, v =>
            {
                _workingAppearance.HairTexture = v;
                _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].TextureId = v;
                ApplyWorkingAppearanceToPed();
            });

            _hairColorItem = CreateCyclicIntItem("Hair Color", "Primary hair tint index.", 0, () => _maxHairTints, v =>
            {
                _workingAppearance.HairColor = v;
                ApplyWorkingAppearanceToPed();
            });

            _hairHighlightItem = CreateCyclicIntItem("Hair Highlight", "Secondary hair highlight tint index.", 0, () => _maxHairTints, v =>
            {
                _workingAppearance.HairHighlightColor = v;
                ApplyWorkingAppearanceToPed();
            });

            _eyeColorItem = CreateCyclicIntItem("Eye Color", "Eye iris preset (0..31).", 0, () => AppearanceDataValidator.MaxEyeColorIndex + 1, v =>
            {
                _workingAppearance.EyeColor = v;
                ApplyWorkingAppearanceToPed();
            });

            _overlaySlotItem = new NativeListItem<OverlaySlotInfo>("Overlay Slot", "Choose which of the 13 head overlay layers to edit.", OverlaySlots);
            _overlaySlotItem.ItemChanged += (_, _) =>
            {
                if (!_suppressEvents)
                {
                    SyncActiveOverlayControls();
                }
            };

            _overlayStyleItem = new NativeDynamicItem<OverlayStyleOption>("Overlay Style", "Select overlay variation or Off.", OverlayStyleOption.Disabled);
            _overlayStyleItem.ItemChanged += (_, e) =>
            {
                OverlaySlotInfo slot = _overlaySlotItem.SelectedItem;
                int maxStyles = Math.Max(0, _maxActiveOverlayStyles);
                OverlayStyleOption next = e.Object.Step(e.Direction, maxStyles);
                e.Object = next;

                HeadOverlayEntry entry = _workingAppearance.Overlays[slot.SlotIndex];
                entry.Index = next.Index;
                entry.ColorType = next.Index == AppearanceDataValidator.DisabledOverlayIndex ? 0 : slot.DefaultColorType;
                if (next.Index != AppearanceDataValidator.DisabledOverlayIndex && entry.Opacity <= 0.01f)
                {
                    entry.Opacity = 0.85f;
                    _overlayOpacityItem.SelectedItem = PercentStep.FromFloat(entry.Opacity, 10);
                }

                ApplyWorkingAppearanceToPed();
            };

            _overlayOpacityItem = new NativeDynamicItem<PercentStep>("Overlay Opacity", "Opacity for the selected overlay (0.0 to 1.0).", new PercentStep(10, 10));
            _overlayOpacityItem.ItemChanged += (_, e) =>
            {
                OverlaySlotInfo slot = _overlaySlotItem.SelectedItem;
                PercentStep next = e.Object.Step(e.Direction);
                e.Object = next;
                _workingAppearance.Overlays[slot.SlotIndex].Opacity = next.Value;
                ApplyWorkingAppearanceToPed();
            };

            _overlayColorItem = CreateCyclicIntItem("Overlay Primary Tint", "Primary tint for hair/makeup overlays.", 0, GetActiveOverlayMaxTints, v =>
            {
                OverlaySlotInfo slot = _overlaySlotItem.SelectedItem;
                HeadOverlayEntry entry = _workingAppearance.Overlays[slot.SlotIndex];
                entry.ColorType = slot.DefaultColorType;
                entry.ColorId = v;
                ApplyWorkingAppearanceToPed();
            });

            _overlaySecondColorItem = CreateCyclicIntItem("Overlay Secondary Tint", "Secondary tint for supported overlays.", 0, GetActiveOverlayMaxTints, v =>
            {
                OverlaySlotInfo slot = _overlaySlotItem.SelectedItem;
                HeadOverlayEntry entry = _workingAppearance.Overlays[slot.SlotIndex];
                entry.ColorType = slot.DefaultColorType;
                entry.SecondColorId = v;
                ApplyWorkingAppearanceToPed();
            });

            _hairOverlaysMenu.Add(_hairDrawableItem);
            _hairOverlaysMenu.Add(_hairTextureItem);
            _hairOverlaysMenu.Add(_hairColorItem);
            _hairOverlaysMenu.Add(_hairHighlightItem);
            _hairOverlaysMenu.Add(_eyeColorItem);
            _hairOverlaysMenu.Add(_overlaySlotItem);
            _hairOverlaysMenu.Add(_overlayStyleItem);
            _hairOverlaysMenu.Add(_overlayOpacityItem);
            _hairOverlaysMenu.Add(_overlayColorItem);
            _hairOverlaysMenu.Add(_overlaySecondColorItem);
        }

        private void BuildClothingMenu()
        {
            for (int i = 0; i < ClothingSlots.Length; i++)
            {
                ClothingSlotInfo slot = ClothingSlots[i];
                var texItem = CreateCyclicIntItem(
                    slot.Label + " Texture",
                    $"Texture variation for {slot.Label}.",
                    0,
                    () => _clothingControls.TryGetValue(slot.ComponentId, out var state) ? Math.Max(1, state.MaxTextures) : 1,
                    v =>
                    {
                        _workingAppearance.Components[slot.ComponentId].TextureId = v;
                        ApplyWorkingAppearanceToPed();
                    });

                var drawItem = CreateCyclicIntItem(
                    slot.Label + " Drawable",
                    $"Drawable variation for {slot.Label}.",
                    0,
                    () => _clothingControls.TryGetValue(slot.ComponentId, out var state) ? Math.Max(1, state.MaxDrawables) : 1,
                    v =>
                    {
                        ComponentVariationEntry entry = _workingAppearance.Components[slot.ComponentId];
                        entry.DrawableId = v;

                        Ped ped = Game.Player?.Character;
                        int pedHandle = ped != null && ped.Exists() ? ped.Handle : 0;
                        int maxTex = Math.Max(1, EvoVNatives.GetNumTextureVariations(pedHandle, slot.ComponentId, v));

                        if (entry.TextureId >= maxTex)
                        {
                            entry.TextureId = 0;
                        }

                        var current = _clothingControls[slot.ComponentId];
                        _clothingControls[slot.ComponentId] = (current.Drawable, current.Texture, current.MaxDrawables, maxTex);
                        texItem.SelectedItem = entry.TextureId;
                        ApplyWorkingAppearanceToPed();
                    });

                _clothingControls[slot.ComponentId] = (drawItem, texItem, 1, 1);
                _clothingMenu.Add(drawItem);
                _clothingMenu.Add(texItem);
            }

            for (int i = 0; i < PropSlots.Length; i++)
            {
                PropSlotInfo slot = PropSlots[i];
                var texItem = CreateCyclicIntItem(
                    slot.Label + " Texture",
                    $"Texture variation for {slot.Label}.",
                    0,
                    () => _propControls.TryGetValue(slot.PropId, out var state) ? Math.Max(1, state.MaxTextures) : 1,
                    v =>
                    {
                        _workingAppearance.Props[slot.PropId].TextureId = v;
                        ApplyWorkingAppearanceToPed();
                    });

                var drawItem = new NativeDynamicItem<PropDrawableOption>(
                    slot.Label + " Drawable",
                    $"Select {slot.Label} drawable or None.",
                    PropDrawableOption.None);

                drawItem.ItemChanged += (_, e) =>
                {
                    int maxDraw = _propControls.TryGetValue(slot.PropId, out var state) ? Math.Max(0, state.MaxDrawables) : 0;
                    PropDrawableOption next = e.Object.Step(e.Direction, maxDraw);
                    e.Object = next;

                    PropEntry prop = _workingAppearance.Props[slot.PropId];
                    prop.DrawableId = next.DrawableId;

                    int maxTex = 1;
                    if (next.DrawableId >= 0)
                    {
                        Ped ped = Game.Player?.Character;
                        int pedHandle = ped != null && ped.Exists() ? ped.Handle : 0;
                        maxTex = Math.Max(1, EvoVNatives.GetNumPropTextureVariations(pedHandle, slot.PropId, next.DrawableId));
                    }

                    if (prop.DrawableId < 0 || prop.TextureId >= maxTex)
                    {
                        prop.TextureId = 0;
                    }

                    var current = _propControls[slot.PropId];
                    _propControls[slot.PropId] = (current.Drawable, current.Texture, current.MaxDrawables, maxTex);
                    texItem.SelectedItem = prop.TextureId;
                    ApplyWorkingAppearanceToPed();
                };

                _propControls[slot.PropId] = (drawItem, texItem, 0, 1);
                _clothingMenu.Add(drawItem);
                _clothingMenu.Add(texItem);
            }
        }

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

        private void ApplyModelAndAppearancePreview()
        {
            var preview = new CharacterProfile
            {
                Gender = _workingGender,
                Appearance = AppearanceDataValidator.Sanitize(_workingAppearance)
            };

            _appearanceService.SwitchToFreemodeAndApply(preview);
            _studioEnvironment.EnsurePedAtStudioAnchor(Game.Player?.Character);
            _cameraController.SetTarget(Game.Player?.Character);
        }

        private void ApplyWorkingAppearanceToPed()
        {
            Ped ped = Game.Player?.Character;
            if (ped == null || !ped.Exists())
            {
                return;
            }

            var preview = new CharacterProfile
            {
                Gender = _workingGender,
                Appearance = AppearanceDataValidator.Sanitize(_workingAppearance)
            };

            _appearanceService.ApplyAppearance(ped, preview);

            if (_isUndressPreviewActive)
            {
                IReadOnlyDictionary<int, (int DrawableId, int TextureId)> overrides =
                    CreatorStudioMath.GetUndressUpperBodyOverrides(_workingGender);
                foreach (KeyValuePair<int, (int DrawableId, int TextureId)> entry in overrides)
                {
                    EvoVNatives.SetPedComponentVariation(ped.Handle, entry.Key, entry.Value.DrawableId, entry.Value.TextureId, 0);
                }

                EvoVNatives.ClearPedProp(ped.Handle, 0);
                EvoVNatives.ClearPedProp(ped.Handle, 1);
            }
        }

        private void RefreshDynamicLimitsAndSyncUi(Ped ped)
        {
            int pedHandle = ped != null && ped.Exists() ? ped.Handle : 0;

            int hairTints = EvoVNatives.GetNumHairTints();
            _maxHairTints = hairTints > 0 ? hairTints : AppearanceDataValidator.MaxHairTintIndex + 1;

            int makeupTints = EvoVNatives.GetNumMakeupTints();
            _maxMakeupTints = makeupTints > 0 ? makeupTints : AppearanceDataValidator.MaxHairTintIndex + 1;

            _maxHairDrawables = Math.Max(1, EvoVNatives.GetNumDrawableVariations(pedHandle, AppearanceDataValidator.HairComponentSlot));
            if (_workingAppearance.HairDrawable >= _maxHairDrawables)
            {
                _workingAppearance.HairDrawable = 0;
                _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].DrawableId = 0;
            }

            _maxHairTextures = Math.Max(1, EvoVNatives.GetNumTextureVariations(pedHandle, AppearanceDataValidator.HairComponentSlot, _workingAppearance.HairDrawable));
            if (_workingAppearance.HairTexture >= _maxHairTextures)
            {
                _workingAppearance.HairTexture = 0;
                _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].TextureId = 0;
            }

            // Heritage sync
            _shapeFirstItem.SelectedItem = _workingAppearance.HeadBlend.ShapeFirstId;
            _shapeSecondItem.SelectedItem = _workingAppearance.HeadBlend.ShapeSecondId;
            _skinFirstItem.SelectedItem = _workingAppearance.HeadBlend.SkinFirstId;
            _skinSecondItem.SelectedItem = _workingAppearance.HeadBlend.SkinSecondId;
            _shapeMixItem.SelectedItem = PercentStep.FromFloat(_workingAppearance.HeadBlend.ShapeMix, 20);
            _skinMixItem.SelectedItem = PercentStep.FromFloat(_workingAppearance.HeadBlend.SkinMix, 20);

            // Morph sync
            for (int i = 0; i < CharacterAppearance.MicroMorphCount; i++)
            {
                _morphItems[i].SelectedItem = MorphStep.FromFloat(_workingAppearance.MicroMorphs[i]);
            }

            // Hair & eye sync
            _hairDrawableItem.SelectedItem = _workingAppearance.HairDrawable;
            _hairTextureItem.SelectedItem = _workingAppearance.HairTexture;
            _hairColorItem.SelectedItem = Math.Min(_workingAppearance.HairColor, _maxHairTints - 1);
            _hairHighlightItem.SelectedItem = Math.Min(_workingAppearance.HairHighlightColor, _maxHairTints - 1);
            _eyeColorItem.SelectedItem = _workingAppearance.EyeColor;

            SyncActiveOverlayControls();

            // Clothing sync
            for (int i = 0; i < ClothingSlots.Length; i++)
            {
                int slot = ClothingSlots[i].ComponentId;
                ComponentVariationEntry comp = _workingAppearance.Components[slot];

                int maxDraw = Math.Max(1, EvoVNatives.GetNumDrawableVariations(pedHandle, slot));
                if (comp.DrawableId >= maxDraw)
                {
                    comp.DrawableId = 0;
                }

                int maxTex = Math.Max(1, EvoVNatives.GetNumTextureVariations(pedHandle, slot, comp.DrawableId));
                if (comp.TextureId >= maxTex)
                {
                    comp.TextureId = 0;
                }

                var controls = _clothingControls[slot];
                _clothingControls[slot] = (controls.Drawable, controls.Texture, maxDraw, maxTex);
                controls.Drawable.SelectedItem = comp.DrawableId;
                controls.Texture.SelectedItem = comp.TextureId;
            }

            // Prop sync
            for (int i = 0; i < PropSlots.Length; i++)
            {
                int propId = PropSlots[i].PropId;
                PropEntry prop = _workingAppearance.Props[propId];

                int maxDraw = Math.Max(0, EvoVNatives.GetNumPropDrawableVariations(pedHandle, propId));
                if (prop.DrawableId >= maxDraw)
                {
                    prop.DrawableId = -1;
                    prop.TextureId = 0;
                }

                int maxTex = prop.DrawableId >= 0
                    ? Math.Max(1, EvoVNatives.GetNumPropTextureVariations(pedHandle, propId, prop.DrawableId))
                    : 1;
                if (prop.TextureId >= maxTex)
                {
                    prop.TextureId = 0;
                }

                var controls = _propControls[propId];
                _propControls[propId] = (controls.Drawable, controls.Texture, maxDraw, maxTex);
                controls.Drawable.SelectedItem = new PropDrawableOption(prop.DrawableId);
                controls.Texture.SelectedItem = prop.TextureId;
            }
        }

        private void SyncActiveOverlayControls()
        {
            OverlaySlotInfo slot = _overlaySlotItem.SelectedItem;
            int nativeCount = EvoVNatives.GetHeadOverlayNum(slot.SlotIndex);
            _maxActiveOverlayStyles = Math.Max(1, nativeCount);

            HeadOverlayEntry entry = _workingAppearance.Overlays[slot.SlotIndex];
            _overlayStyleItem.SelectedItem = new OverlayStyleOption(entry.Index);
            _overlayOpacityItem.SelectedItem = PercentStep.FromFloat(entry.Opacity, 10);

            int maxTints = GetActiveOverlayMaxTints();
            bool supportsTint = slot.DefaultColorType > 0;
            _overlayColorItem.Enabled = supportsTint;
            _overlaySecondColorItem.Enabled = supportsTint;
            _overlayColorItem.SelectedItem = entry.ColorId >= 0 && entry.ColorId < maxTints ? entry.ColorId : 0;
            _overlaySecondColorItem.SelectedItem = entry.SecondColorId >= 0 && entry.SecondColorId < maxTints ? entry.SecondColorId : 0;
        }

        private int GetActiveOverlayMaxTints()
        {
            OverlaySlotInfo slot = _overlaySlotItem.SelectedItem;
            if (slot.DefaultColorType == 2)
            {
                return Math.Max(1, _maxMakeupTints);
            }

            return Math.Max(1, _maxHairTints);
        }

        private void RefreshPresetOptions(CharacterGender gender, bool selectFirst)
        {
            PresetOption[] options = BuildPresetOptions(gender);
            _presetItem.Items = new List<PresetOption>(options);
            if (selectFirst && options.Length > 0)
            {
                _presetItem.SelectedIndex = 0;
            }
        }

        private void SetFocusAndSyncUi(CreatorCameraFocus focus)
        {
            _cameraController.SetFocusMode(focus);
            _suppressEvents = true;
            try
            {
                _cameraZoomItem.SelectedIndex = focus == CreatorCameraFocus.Face ? 1 : 0;
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private bool IsAnyCreatorMenuVisible()
        {
            return RootMenu.Visible
                || _heritageMenu.Visible
                || _morphMenu.Visible
                || _hairOverlaysMenu.Visible
                || _clothingMenu.Visible;
        }

        private void HideAllCreatorMenus()
        {
            RootMenu.Visible = false;
            _heritageMenu.Visible = false;
            _morphMenu.Visible = false;
            _hairOverlaysMenu.Visible = false;
            _clothingMenu.Visible = false;
        }

        private string SuggestDefaultName()
        {
            var existingIds = CollectExistingProfileIds();
            if (!existingIds.Contains("nomad"))
            {
                return "Nomad";
            }

            for (int n = 2; n < 1000; n++)
            {
                string candidate = "Nomad " + n.ToString(CultureInfo.InvariantCulture);
                if (!existingIds.Contains(ProfileStore.SanitizeProfileId(candidate)))
                {
                    return candidate;
                }
            }

            return "Nomad";
        }

        private string GenerateUniqueProfileId(string rawName)
        {
            string baseId = ProfileStore.SanitizeProfileId(rawName);
            var existingIds = CollectExistingProfileIds();
            if (!existingIds.Contains(baseId))
            {
                return baseId;
            }

            for (int suffix = 2; suffix < 10000; suffix++)
            {
                string candidate = ProfileStore.SanitizeProfileId(baseId + "-" + suffix.ToString(CultureInfo.InvariantCulture));
                if (!existingIds.Contains(candidate))
                {
                    return candidate;
                }
            }

            return ProfileStore.SanitizeProfileId(baseId + "-" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
        }

        private HashSet<string> CollectExistingProfileIds()
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IReadOnlyList<CharacterProfile> profiles = _profileStore.ListProfiles();
            for (int i = 0; i < profiles.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(profiles[i].Id))
                {
                    ids.Add(profiles[i].Id);
                }
            }

            return ids;
        }

        private static NativeDynamicItem<int> CreateCyclicIntItem(
            string title,
            string description,
            int initialValue,
            Func<int> getCount,
            Action<int> onChanged)
        {
            var item = new NativeDynamicItem<int>(title, description, initialValue);
            item.ItemChanged += (_, e) =>
            {
                int count = Math.Max(1, getCount());
                int delta = e.Direction == Direction.Left ? -1 : 1;
                int next = ((e.Object % count) + count + delta) % count;
                e.Object = next;
                onChanged(next);
            };
            return item;
        }

        private static SpawnPresetOption[] BuildSpawnOptions()
        {
            IReadOnlyList<SpawnPointPreset> presets = SpawnPresets.All;
            var result = new SpawnPresetOption[presets.Count];
            for (int i = 0; i < presets.Count; i++)
            {
                result[i] = new SpawnPresetOption(presets[i]);
            }

            return result;
        }

        private static PresetOption[] BuildPresetOptions(CharacterGender gender)
        {
            IReadOnlyList<CreatorPreset> presets = CreatorPresets.GetPresets(gender);
            var result = new PresetOption[presets.Count];
            for (int i = 0; i < presets.Count; i++)
            {
                result[i] = new PresetOption(presets[i]);
            }

            return result;
        }

        bool ICreatorStudioHost.IsEditMode => _isEditMode;
        bool ICreatorStudioHost.IsUndressPreviewActive => _isUndressPreviewActive;
        string ICreatorStudioHost.WorkingName => _workingName;
        CharacterGender ICreatorStudioHost.WorkingGender => _workingGender;
        CharacterAppearance ICreatorStudioHost.WorkingAppearance => _workingAppearance;

        int ICreatorStudioHost.SelectedSpawnIndex
        {
            get => _spawnItem.SelectedIndex;
            set => _spawnItem.SelectedIndex = value;
        }

        int ICreatorStudioHost.SelectedPresetIndex => _presetItem.SelectedIndex;
        int ICreatorStudioHost.SpawnCount => _spawnItem.Items.Count;
        int ICreatorStudioHost.PresetCount => _presetItem.Items.Count;
        int ICreatorStudioHost.MaxHairDrawables => _maxHairDrawables;
        int ICreatorStudioHost.MaxHairTextures => _maxHairTextures;
        int ICreatorStudioHost.MaxHairTints => _maxHairTints;
        int ICreatorStudioHost.MaxMakeupTints => _maxMakeupTints;
        int ICreatorStudioHost.MaxActiveOverlayStyles => _maxActiveOverlayStyles;

        int ICreatorStudioHost.SelectedOverlaySlotIndex
        {
            get => _overlaySlotItem.SelectedIndex;
            set
            {
                if (value >= 0 && value < _overlaySlotItem.Items.Count)
                {
                    _overlaySlotItem.SelectedIndex = value;
                    SyncActiveOverlayControls();
                }
            }
        }

        string ICreatorStudioHost.GetSpawnLabel(int index)
        {
            return index >= 0 && index < _spawnItem.Items.Count ? _spawnItem.Items[index].ToString() : "Default";
        }

        string ICreatorStudioHost.GetPresetLabel(int index)
        {
            return index >= 0 && index < _presetItem.Items.Count ? _presetItem.Items[index].ToString() : "Default";
        }

        int ICreatorStudioHost.GetClothingMaxDrawables(int componentId)
        {
            return _clothingControls.TryGetValue(componentId, out var state) ? state.MaxDrawables : 1;
        }

        int ICreatorStudioHost.GetClothingMaxTextures(int componentId)
        {
            return _clothingControls.TryGetValue(componentId, out var state) ? state.MaxTextures : 1;
        }

        int ICreatorStudioHost.GetPropMaxDrawables(int propId)
        {
            return _propControls.TryGetValue(propId, out var state) ? state.MaxDrawables : 0;
        }

        int ICreatorStudioHost.GetPropMaxTextures(int propId)
        {
            return _propControls.TryGetValue(propId, out var state) ? state.MaxTextures : 1;
        }

        void ICreatorStudioHost.PromptCharacterName()
        {
            OnNameItemActivated(this, EventArgs.Empty);
        }

        void ICreatorStudioHost.SetGender(CharacterGender gender)
        {
            if (gender == _workingGender)
            {
                return;
            }

            _workingGender = gender;
            _isUndressPreviewActive = false;
            _suppressEvents = true;
            try
            {
                _genderItem.SelectedItem = gender;
                RefreshPresetOptions(gender, selectFirst: true);
            }
            finally
            {
                _suppressEvents = false;
            }

            IReadOnlyList<CreatorPreset> presets = CreatorPresets.GetPresets(gender);
            _workingAppearance = presets.Count > 0 ? presets[0].Appearance : CharacterAppearance.CreateDefault();
            ApplyModelAndAppearancePreview();
            RefreshDynamicLimitsAndSyncUi(Game.Player?.Character);
        }

        void ICreatorStudioHost.SelectPreset(int index)
        {
            if (index < 0 || index >= _presetItem.Items.Count)
            {
                return;
            }

            _suppressEvents = true;
            try
            {
                _presetItem.SelectedIndex = index;
            }
            finally
            {
                _suppressEvents = false;
            }

            PresetOption opt = _presetItem.Items[index];
            if (opt?.Preset != null)
            {
                _isUndressPreviewActive = false;
                _workingAppearance = opt.Preset.Appearance;
                ApplyWorkingAppearanceToPed();
                RefreshDynamicLimitsAndSyncUi(Game.Player?.Character);
            }
        }

        void ICreatorStudioHost.RandomizeAppearance()
        {
            _isUndressPreviewActive = false;
            _workingAppearance = CreatorStudioMath.GenerateRandomAppearance(
                _workingGender,
                _maxHairDrawables,
                _maxHairTextures,
                _maxHairTints,
                _maxMakeupTints,
                _rng);
            ApplyWorkingAppearanceToPed();
            RefreshDynamicLimitsAndSyncUi(Game.Player?.Character);
        }

        void ICreatorStudioHost.ToggleUndressPreview()
        {
            _isUndressPreviewActive = !_isUndressPreviewActive;
            ApplyWorkingAppearanceToPed();
        }

        void ICreatorStudioHost.SetHairDrawable(int drawable)
        {
            _workingAppearance.HairDrawable = drawable;
            _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].DrawableId = drawable;

            Ped ped = Game.Player?.Character;
            int pedHandle = ped != null && ped.Exists() ? ped.Handle : 0;
            _maxHairTextures = Math.Max(1, EvoVNatives.GetNumTextureVariations(pedHandle, AppearanceDataValidator.HairComponentSlot, drawable));
            if (_workingAppearance.HairTexture >= _maxHairTextures)
            {
                _workingAppearance.HairTexture = 0;
                _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].TextureId = 0;
            }

            ApplyWorkingAppearanceToPed();
        }

        void ICreatorStudioHost.SetHairTexture(int texture)
        {
            _workingAppearance.HairTexture = texture;
            _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].TextureId = texture;
            ApplyWorkingAppearanceToPed();
        }

        void ICreatorStudioHost.SetClothingDrawable(int componentId, int drawable)
        {
            _isUndressPreviewActive = false;
            ComponentVariationEntry entry = _workingAppearance.Components[componentId];
            entry.DrawableId = drawable;

            Ped ped = Game.Player?.Character;
            int pedHandle = ped != null && ped.Exists() ? ped.Handle : 0;
            int maxTex = Math.Max(1, EvoVNatives.GetNumTextureVariations(pedHandle, componentId, drawable));
            if (entry.TextureId >= maxTex)
            {
                entry.TextureId = 0;
            }

            if (_clothingControls.TryGetValue(componentId, out var current))
            {
                _clothingControls[componentId] = (current.Drawable, current.Texture, current.MaxDrawables, maxTex);
            }

            ApplyWorkingAppearanceToPed();
        }

        void ICreatorStudioHost.SetClothingTexture(int componentId, int texture)
        {
            _isUndressPreviewActive = false;
            _workingAppearance.Components[componentId].TextureId = texture;
            ApplyWorkingAppearanceToPed();
        }

        void ICreatorStudioHost.SetPropDrawable(int propId, int drawableId)
        {
            _isUndressPreviewActive = false;
            PropEntry prop = _workingAppearance.Props[propId];
            prop.DrawableId = drawableId;

            int maxTex = 1;
            if (drawableId >= 0)
            {
                Ped ped = Game.Player?.Character;
                int pedHandle = ped != null && ped.Exists() ? ped.Handle : 0;
                maxTex = Math.Max(1, EvoVNatives.GetNumPropTextureVariations(pedHandle, propId, drawableId));
            }

            if (prop.DrawableId < 0 || prop.TextureId >= maxTex)
            {
                prop.TextureId = 0;
            }

            if (_propControls.TryGetValue(propId, out var current))
            {
                _propControls[propId] = (current.Drawable, current.Texture, current.MaxDrawables, maxTex);
            }

            ApplyWorkingAppearanceToPed();
        }

        void ICreatorStudioHost.SetPropTexture(int propId, int texture)
        {
            _isUndressPreviewActive = false;
            _workingAppearance.Props[propId].TextureId = texture;
            ApplyWorkingAppearanceToPed();
        }

        void ICreatorStudioHost.ApplyWorkingAppearance()
        {
            ApplyWorkingAppearanceToPed();
        }

        void ICreatorStudioHost.ConfirmCreator()
        {
            OnConfirmActivated(this, EventArgs.Empty);
        }

        void ICreatorStudioHost.CancelCreator()
        {
            Dismiss();
        }

        private sealed class SpawnPresetOption
        {
            public SpawnPresetOption(SpawnPointPreset preset)
            {
                Preset = preset;
            }

            public SpawnPointPreset Preset { get; }

            public override string ToString() => Preset.Name;
        }

        private sealed class PresetOption
        {
            public PresetOption(CreatorPreset preset)
            {
                Preset = preset;
            }

            public CreatorPreset Preset { get; }

            public override string ToString() => Preset.Name;
        }

        private readonly struct CameraFocusOption
        {
            public CameraFocusOption(CreatorCameraFocus focus)
            {
                Focus = focus;
            }

            public CreatorCameraFocus Focus { get; }

            public override string ToString() => Focus == CreatorCameraFocus.Face ? "Face" : "Full Body";
        }

        private readonly struct OverlaySlotInfo
        {
            public OverlaySlotInfo(int slotIndex, string name, int defaultColorType)
            {
                SlotIndex = slotIndex;
                Name = name;
                DefaultColorType = defaultColorType;
            }

            public int SlotIndex { get; }

            public string Name { get; }

            public int DefaultColorType { get; }

            public override string ToString() => $"{SlotIndex}: {Name}";
        }

        private readonly struct ClothingSlotInfo
        {
            public ClothingSlotInfo(int componentId, string label)
            {
                ComponentId = componentId;
                Label = label;
            }

            public int ComponentId { get; }

            public string Label { get; }
        }

        private readonly struct PropSlotInfo
        {
            public PropSlotInfo(int propId, string label)
            {
                PropId = propId;
                Label = label;
            }

            public int PropId { get; }

            public string Label { get; }
        }

        private readonly struct PercentStep
        {
            public PercentStep(int stepIndex, int maxSteps)
            {
                MaxSteps = Math.Max(1, maxSteps);
                StepIndex = stepIndex < 0 ? 0 : (stepIndex > MaxSteps ? MaxSteps : stepIndex);
            }

            public int StepIndex { get; }

            public int MaxSteps { get; }

            public float Value => StepIndex / (float)MaxSteps;

            public PercentStep Step(Direction direction)
            {
                int delta = direction == Direction.Left ? -1 : 1;
                return new PercentStep(StepIndex + delta, MaxSteps);
            }

            public static PercentStep FromFloat(float value, int maxSteps)
            {
                float clamped = float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(0f, Math.Min(1f, value));
                int index = (int)Math.Round(clamped * maxSteps, MidpointRounding.AwayFromZero);
                return new PercentStep(index, maxSteps);
            }

            public override string ToString()
            {
                return MaxSteps >= 20
                    ? Value.ToString("0.00", CultureInfo.InvariantCulture)
                    : Value.ToString("0.0", CultureInfo.InvariantCulture);
            }
        }

        private readonly struct MorphStep
        {
            private const int MaxAbsSteps = 10;

            public MorphStep(int stepIndex)
            {
                StepIndex = stepIndex < -MaxAbsSteps ? -MaxAbsSteps : (stepIndex > MaxAbsSteps ? MaxAbsSteps : stepIndex);
            }

            public int StepIndex { get; }

            public float Value => StepIndex / 10.0f;

            public MorphStep Step(Direction direction)
            {
                int delta = direction == Direction.Left ? -1 : 1;
                return new MorphStep(StepIndex + delta);
            }

            public static MorphStep FromFloat(float value)
            {
                float clamped = float.IsNaN(value) || float.IsInfinity(value) ? 0f : Math.Max(-1f, Math.Min(1f, value));
                int index = (int)Math.Round(clamped * MaxAbsSteps, MidpointRounding.AwayFromZero);
                return new MorphStep(index);
            }

            public override string ToString()
            {
                return StepIndex > 0
                    ? "+" + Value.ToString("0.0", CultureInfo.InvariantCulture)
                    : Value.ToString("0.0", CultureInfo.InvariantCulture);
            }
        }

        private readonly struct OverlayStyleOption
        {
            public static readonly OverlayStyleOption Disabled = new OverlayStyleOption(AppearanceDataValidator.DisabledOverlayIndex);

            public OverlayStyleOption(int index)
            {
                Index = index;
            }

            public int Index { get; }

            public OverlayStyleOption Step(Direction direction, int maxStyles)
            {
                if (maxStyles <= 0)
                {
                    return Disabled;
                }

                // Ring order: Disabled (255) <-> 0 .. maxStyles - 1
                int currentSlot = Index == AppearanceDataValidator.DisabledOverlayIndex ? -1 : Math.Min(Index, maxStyles - 1);
                int totalSlots = maxStyles + 1;
                int normalized = currentSlot + 1;
                int delta = direction == Direction.Left ? -1 : 1;
                int nextNormalized = ((normalized + delta) % totalSlots + totalSlots) % totalSlots;
                int nextIndex = nextNormalized == 0 ? AppearanceDataValidator.DisabledOverlayIndex : nextNormalized - 1;
                return new OverlayStyleOption(nextIndex);
            }

            public override string ToString()
            {
                return Index == AppearanceDataValidator.DisabledOverlayIndex
                    ? "Off"
                    : Index.ToString(CultureInfo.InvariantCulture);
            }
        }

        private readonly struct PropDrawableOption
        {
            public static readonly PropDrawableOption None = new PropDrawableOption(-1);

            public PropDrawableOption(int drawableId)
            {
                DrawableId = drawableId;
            }

            public int DrawableId { get; }

            public PropDrawableOption Step(Direction direction, int maxDrawables)
            {
                if (maxDrawables <= 0)
                {
                    return None;
                }

                int current = DrawableId < 0 ? -1 : Math.Min(DrawableId, maxDrawables - 1);
                int total = maxDrawables + 1;
                int normalized = current + 1;
                int delta = direction == Direction.Left ? -1 : 1;
                int nextNormalized = ((normalized + delta) % total + total) % total;
                return new PropDrawableOption(nextNormalized - 1);
            }

            public override string ToString()
            {
                return DrawableId < 0 ? "None" : DrawableId.ToString(CultureInfo.InvariantCulture);
            }
        }
    }
}
