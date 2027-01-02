using System;
using System.Collections.Generic;
using EvoV.Character;
using EvoV.Core;
using EvoV.GameBridge;
using GTA;

namespace EvoV.UI
{
    public sealed partial class CharacterCreatorMenu
    {
        internal bool IsEditMode => _isEditMode;
        internal bool IsUndressPreviewActive => _isUndressPreviewActive;
        internal string WorkingName => _workingName;
        internal CharacterGender WorkingGender => _workingGender;
        internal CharacterAppearance WorkingAppearance => _workingAppearance;

        internal int SelectedSpawnIndex
        {
            get => _selectedSpawnIndex;
            set => _selectedSpawnIndex = value >= 0 && value < _spawnOptions.Count ? value : 0;
        }

        internal int SelectedPresetIndex => _selectedPresetIndex;
        internal int SpawnCount => _spawnOptions.Count;
        internal int PresetCount => _presetOptions.Count;
        internal int MaxHairDrawables => _maxHairDrawables;
        internal int MaxHairTextures => _maxHairTextures;
        internal int MaxHairTints => _maxHairTints;
        internal int MaxMakeupTints => _maxMakeupTints;
        internal int MaxActiveOverlayStyles => _maxActiveOverlayStyles;

        internal int SelectedOverlaySlotIndex
        {
            get => _selectedOverlaySlotIndex;
            set
            {
                if (value >= 0 && value < OverlayDefaultColorTypes.Length)
                {
                    _selectedOverlaySlotIndex = value;
                    SyncActiveOverlayBounds();
                }
            }
        }

        internal string GetSpawnLabel(int index)
        {
            return index >= 0 && index < _spawnOptions.Count ? _spawnOptions[index].Name : "Default";
        }

        internal string GetPresetLabel(int index)
        {
            return index >= 0 && index < _presetOptions.Count ? _presetOptions[index].Name : "Default";
        }

        internal int GetClothingMaxDrawables(int componentId)
        {
            return _clothingLimits.TryGetValue(componentId, out var state) ? state.MaxDrawables : 1;
        }

        internal int GetClothingMaxTextures(int componentId)
        {
            return _clothingLimits.TryGetValue(componentId, out var state) ? state.MaxTextures : 1;
        }

        internal int GetPropMaxDrawables(int propId)
        {
            return _propLimits.TryGetValue(propId, out var state) ? state.MaxDrawables : 0;
        }

        internal int GetPropMaxTextures(int propId)
        {
            return _propLimits.TryGetValue(propId, out var state) ? state.MaxTextures : 1;
        }

        internal void PromptCharacterName()
        {
            PromptForCharacterName();
        }

        internal void SetCharacterName(string rawName)
        {
            if (_isEditMode)
            {
                return;
            }

            if (string.IsNullOrEmpty(rawName))
            {
                _workingName = string.Empty;
                return;
            }

            var sb = new System.Text.StringBuilder(Math.Min(rawName.Length, 24));
            for (int i = 0; i < rawName.Length && sb.Length < 24; i++)
            {
                char ch = rawName[i];
                if (!char.IsControl(ch))
                {
                    sb.Append(ch);
                }
            }
            _workingName = sb.ToString();
        }

        internal void SetGender(CharacterGender gender)
        {
            if (gender == _workingGender)
            {
                return;
            }

            _workingGender = gender;
            _isUndressPreviewActive = false;
            RefreshPresetOptions(gender, selectFirst: true);

            _workingAppearance = _presetOptions.Count > 0
                ? _presetOptions[0].Appearance
                : CharacterAppearance.CreateDefault();
            ApplyModelAndAppearancePreview();
            RefreshDynamicLimitsAndSyncUi(Game.Player?.Character);
        }

        internal void SelectPreset(int index)
        {
            if (index < 0 || index >= _presetOptions.Count)
            {
                return;
            }

            _selectedPresetIndex = index;
            CreatorPreset preset = _presetOptions[index];
            if (preset != null)
            {
                _isUndressPreviewActive = false;
                _workingAppearance = preset.Appearance;
                ApplyWorkingAppearanceToPed();
                RefreshDynamicLimitsAndSyncUi(Game.Player?.Character);
            }
        }

        internal void RandomizeAppearance()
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

        internal void ToggleUndressPreview()
        {
            _isUndressPreviewActive = !_isUndressPreviewActive;
            ApplyWorkingAppearanceToPed();
        }

        internal void SetHairDrawable(int drawable)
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

        internal void SetHairTexture(int texture)
        {
            _workingAppearance.HairTexture = texture;
            _workingAppearance.Components[AppearanceDataValidator.HairComponentSlot].TextureId = texture;
            ApplyWorkingAppearanceToPed();
        }

        internal void SetClothingDrawable(int componentId, int drawable)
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

            if (_clothingLimits.TryGetValue(componentId, out var current))
            {
                _clothingLimits[componentId] = (current.MaxDrawables, maxTex);
            }

            ApplyWorkingAppearanceToPed();
        }

        internal void SetClothingTexture(int componentId, int texture)
        {
            _isUndressPreviewActive = false;
            _workingAppearance.Components[componentId].TextureId = texture;
            ApplyWorkingAppearanceToPed();
        }

        internal void SetPropDrawable(int propId, int drawableId)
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

            if (_propLimits.TryGetValue(propId, out var current))
            {
                _propLimits[propId] = (current.MaxDrawables, maxTex);
            }

            ApplyWorkingAppearanceToPed();
        }

        internal void SetPropTexture(int propId, int texture)
        {
            _isUndressPreviewActive = false;
            _workingAppearance.Props[propId].TextureId = texture;
            ApplyWorkingAppearanceToPed();
        }

        internal void ApplyWorkingAppearance()
        {
            ApplyWorkingAppearanceToPed();
        }

        internal void ConfirmCreator()
        {
            ConfirmCurrentSession();
        }

        internal void CancelCreator()
        {
            Dismiss();
        }
    }
}
