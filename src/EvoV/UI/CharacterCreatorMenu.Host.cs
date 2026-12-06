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
    }
}
