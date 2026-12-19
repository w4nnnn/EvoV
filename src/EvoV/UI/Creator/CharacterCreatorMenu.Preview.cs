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

            SyncActiveOverlayBounds();

            for (int i = 0; i < ClothingComponentIds.Length; i++)
            {
                int slot = ClothingComponentIds[i];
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

                _clothingLimits[slot] = (maxDraw, maxTex);
            }

            for (int i = 0; i < PropSlotIds.Length; i++)
            {
                int propId = PropSlotIds[i];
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

                _propLimits[propId] = (maxDraw, maxTex);
            }
        }

        private void SyncActiveOverlayBounds()
        {
            int nativeCount = EvoVNatives.GetHeadOverlayNum(_selectedOverlaySlotIndex);
            _maxActiveOverlayStyles = Math.Max(1, nativeCount);
        }

        private void RefreshPresetOptions(CharacterGender gender, bool selectFirst)
        {
            _presetOptions = CreatorPresets.GetPresets(gender);
            if (selectFirst || _selectedPresetIndex >= _presetOptions.Count)
            {
                _selectedPresetIndex = 0;
            }
        }
    }
}
