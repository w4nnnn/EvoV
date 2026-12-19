using System;
using GTA;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;

namespace EvoV.Character
{
    /// <summary>
    /// Switches the player ped to a freemode model and applies sanitized <see cref="CharacterAppearance"/> data via Gen9 natives.
    /// </summary>
    public sealed class AppearanceService
    {
        private const string ComponentName = "AppearanceService";
        private const int ModelRequestTimeoutMs = 1000;

        private readonly EvoVLogger _logger;

        public AppearanceService(EvoVLogger logger = null)
        {
            _logger = logger;
        }

        /// <summary>
        /// Switches the local player model to the profile's freemode model, initializes default clothes, and applies appearance.
        /// </summary>
        public bool SwitchToFreemodeAndApply(CharacterProfile profile)
        {
            if (profile == null)
            {
                return false;
            }

            string modelName = AppearanceDataValidator.GetModelName(profile.Gender);
            uint targetHash = StringHash.AtStringHashUtf8(modelName);

            try
            {
                Ped currentPed = Game.Player?.Character;
                if (currentPed != null && currentPed.Exists() && currentPed.IsHuman && (uint)currentPed.Model.Hash == targetHash)
                {
                    ApplyAppearance(currentPed, profile);
                    EvoVNatives.SetPlayerCanCollectDroppedMoney(Game.Player.Handle, true);
                    EvoVNatives.SetAmbientPedsDropMoney(false);
                    return true;
                }

                var model = new Model(modelName);
                if (!model.IsInCdImage || !model.IsPed)
                {
                    _logger?.Warn(ComponentName, $"Freemode model '{modelName}' is not a valid ped model in CD image.");
                    return false;
                }

                if (!model.Request(ModelRequestTimeoutMs))
                {
                    model.MarkAsNoLongerNeeded();
                    _logger?.Warn(ComponentName, $"Timed out streaming freemode model '{modelName}'.");
                    return false;
                }

                if (!Game.Player.ChangeModel(model))
                {
                    model.MarkAsNoLongerNeeded();
                    _logger?.Warn(ComponentName, $"Player.ChangeModel failed for '{modelName}'.");
                    return false;
                }

                Ped ped = Game.Player.Character;
                if (ped == null || !ped.Exists())
                {
                    Script.Yield();
                    ped = Game.Player.Character;
                }

                if (ped == null || !ped.Exists() || !ped.IsHuman)
                {
                    _logger?.Warn(ComponentName, "Player character ped unavailable after ChangeModel.");
                    return false;
                }

                EvoVNatives.SetPedDefaultComponentVariation(ped.Handle);
                ApplyAppearance(ped, profile);
                EvoVNatives.SetPlayerCanCollectDroppedMoney(Game.Player.Handle, true);
                EvoVNatives.SetAmbientPedsDropMoney(false);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, $"SwitchToFreemodeAndApply failed for '{modelName}'.", ex);
                return false;
            }
        }

        /// <summary>
        /// Applies head blend, micro-morphs, overlays, components (including hair), hair/eye tints, and props onto <paramref name="ped"/>.
        /// </summary>
        public void ApplyAppearance(Ped ped, CharacterProfile profile)
        {
            if (ped == null || !ped.Exists() || !ped.IsHuman || profile == null)
            {
                return;
            }

            try
            {
                int pedHandle = ped.Handle;
                CharacterAppearance appearance = AppearanceDataValidator.Sanitize(profile.Appearance);

                ApplyHeadBlendAndMorphs(pedHandle, appearance);
                EvoVNatives.SetHeadBlendEyeColor(pedHandle, appearance.EyeColor);

                int hairTintCount = EvoVNatives.GetNumHairTints();
                int makeupTintCount = EvoVNatives.GetNumMakeupTints();

                ApplyHeadOverlays(pedHandle, appearance.Overlays, hairTintCount, makeupTintCount);
                ApplyComponentsAndHair(pedHandle, appearance, hairTintCount);
                ApplyProps(pedHandle, appearance.Props);
            }
            catch (Exception ex)
            {
                _logger?.Error(ComponentName, "ApplyAppearance failed.", ex);
            }
        }

        private static void ApplyHeadBlendAndMorphs(int pedHandle, CharacterAppearance appearance)
        {
            HeadBlendData hb = appearance.HeadBlend;
            EvoVNatives.SetPedHeadBlendData(
                pedHandle,
                hb.ShapeFirstId,
                hb.ShapeSecondId,
                hb.ShapeThirdId,
                hb.SkinFirstId,
                hb.SkinSecondId,
                hb.SkinThirdId,
                hb.ShapeMix,
                hb.SkinMix,
                hb.ThirdMix,
                false);

            for (int i = 0; i < CharacterAppearance.MicroMorphCount; i++)
            {
                EvoVNatives.SetPedMicroMorph(pedHandle, i, appearance.MicroMorphs[i]);
            }
        }

        private static void ApplyHeadOverlays(
            int pedHandle,
            HeadOverlayEntry[] overlays,
            int hairTintCount,
            int makeupTintCount)
        {
            for (int i = 0; i < CharacterAppearance.OverlayCount; i++)
            {
                HeadOverlayEntry entry = overlays[i];
                if (entry.Index == AppearanceDataValidator.DisabledOverlayIndex)
                {
                    EvoVNatives.SetPedHeadOverlay(pedHandle, i, AppearanceDataValidator.DisabledOverlayIndex, 0.0f);
                    continue;
                }

                int maxOverlays = EvoVNatives.GetHeadOverlayNum(i);
                int safeIndex = maxOverlays > 0 ? Math.Min(entry.Index, maxOverlays - 1) : entry.Index;
                EvoVNatives.SetPedHeadOverlay(pedHandle, i, safeIndex, entry.Opacity);

                if (entry.ColorType > 0)
                {
                    int maxTint = entry.ColorType == 1
                        ? hairTintCount
                        : makeupTintCount;
                    int colorId = maxTint > 0 ? Math.Min(entry.ColorId, maxTint - 1) : entry.ColorId;
                    int secondColorId = maxTint > 0 ? Math.Min(entry.SecondColorId, maxTint - 1) : entry.SecondColorId;
                    EvoVNatives.SetPedHeadOverlayTint(pedHandle, i, entry.ColorType, colorId, secondColorId);
                }
            }
        }

        private static void ApplyComponentsAndHair(int pedHandle, CharacterAppearance appearance, int hairTintCount)
        {
            for (int i = 0; i < CharacterAppearance.ComponentCount; i++)
            {
                ComponentVariationEntry comp = appearance.Components[i];
                int drawableId = comp.DrawableId;
                int textureId = comp.TextureId;
                int paletteId = comp.PaletteId;

                if (i == AppearanceDataValidator.HairComponentSlot)
                {
                    drawableId = appearance.HairDrawable;
                    textureId = appearance.HairTexture;
                }

                ApplySingleComponent(pedHandle, i, drawableId, textureId, paletteId);
            }

            // Apply hair tint after component 2 (Hair) is equipped so the active hair mesh receives the tint.
            int hairColor = hairTintCount > 0
                ? Math.Min(appearance.HairColor, hairTintCount - 1)
                : appearance.HairColor;
            int hairHighlight = hairTintCount > 0
                ? Math.Min(appearance.HairHighlightColor, hairTintCount - 1)
                : appearance.HairHighlightColor;

            EvoVNatives.SetPedHairTint(pedHandle, hairColor, hairHighlight);
        }

        private static void ApplySingleComponent(
            int pedHandle,
            int componentId,
            int drawableId,
            int textureId,
            int paletteId)
        {
            int maxDrawables = EvoVNatives.GetNumDrawableVariations(pedHandle, componentId);
            if (maxDrawables <= 0)
            {
                return;
            }

            int safeDrawable = Math.Min(drawableId, maxDrawables - 1);
            int maxTextures = EvoVNatives.GetNumTextureVariations(pedHandle, componentId, safeDrawable);
            int safeTexture = maxTextures > 0 ? Math.Min(textureId, maxTextures - 1) : 0;

            if (!EvoVNatives.IsPedComponentVariationValid(pedHandle, componentId, safeDrawable, safeTexture))
            {
                if (!EvoVNatives.IsPedComponentVariationValid(pedHandle, componentId, 0, 0))
                {
                    return;
                }

                safeDrawable = 0;
                safeTexture = 0;
            }

            EvoVNatives.SetPedComponentVariation(pedHandle, componentId, safeDrawable, safeTexture, paletteId);
        }

        private static void ApplyProps(int pedHandle, PropEntry[] props)
        {
            for (int i = 0; i < CharacterAppearance.PropCount; i++)
            {
                PropEntry prop = props[i];
                if (prop.DrawableId < 0)
                {
                    EvoVNatives.ClearPedProp(pedHandle, i);
                    continue;
                }

                int maxDrawables = EvoVNatives.GetNumPropDrawableVariations(pedHandle, i);
                if (maxDrawables <= 0)
                {
                    EvoVNatives.ClearPedProp(pedHandle, i);
                    continue;
                }

                int safeDrawable = Math.Min(prop.DrawableId, maxDrawables - 1);
                int maxTextures = EvoVNatives.GetNumPropTextureVariations(pedHandle, i, safeDrawable);
                int safeTexture = maxTextures > 0 ? Math.Min(prop.TextureId, maxTextures - 1) : 0;

                EvoVNatives.SetPedPropIndex(pedHandle, i, safeDrawable, safeTexture, attach: true);
            }
        }
    }
}
