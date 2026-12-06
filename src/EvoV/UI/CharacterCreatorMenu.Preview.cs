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
    }
}
