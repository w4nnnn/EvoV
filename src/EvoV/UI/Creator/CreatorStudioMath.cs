using System;
using System.Collections.Generic;
using EvoV.Character;
using EvoV.Core;

namespace EvoV.UI
{
    /// <summary>
    /// Describes a paired 2D facial sculpting zone mapped to two GTA Online micro-morph indices.
    /// </summary>
    public readonly struct FaceGridZone
    {
        public FaceGridZone(
            string id,
            string label,
            string xAxisLabel,
            string yAxisLabel,
            int xMorphIndex,
            int yMorphIndex)
        {
            Id = id;
            Label = label;
            XAxisLabel = xAxisLabel;
            YAxisLabel = yAxisLabel;
            XMorphIndex = xMorphIndex;
            YMorphIndex = yMorphIndex;
        }

        public string Id { get; }

        public string Label { get; }

        public string XAxisLabel { get; }

        public string YAxisLabel { get; }

        public int XMorphIndex { get; }

        public int YMorphIndex { get; }
    }

    /// <summary>
    /// Pure-C# helpers for 2D face grid mapping, index wrapping, gender-safe randomization, and undress preview overrides.
    /// </summary>
    public static class CreatorStudioMath
    {
        private static readonly IReadOnlyList<FaceGridZone> Zones = Array.AsReadOnly(new[]
        {
            new FaceGridZone("nose-tip", "Nose Tip", "Width", "Peak Height", 0, 1),
            new FaceGridZone("nose-bridge", "Nose Bridge", "Length", "Lowering", 2, 4),
            new FaceGridZone("brows", "Eyebrows", "Forward", "Height", 7, 6),
            new FaceGridZone("cheeks", "Cheekbones", "Width", "Height", 9, 8),
            new FaceGridZone("jaw", "Jawline", "Width", "Back", 13, 14),
            new FaceGridZone("chin", "Chin", "Width", "Length", 17, 16)
        });

        private static readonly IReadOnlyList<int> FineIndices = Array.AsReadOnly(new[]
        {
            3,  // Nose Bone Height
            5,  // Nose Bone Twist
            10, // Cheeks Width
            11, // Eyes Opening
            12, // Lips Thickness
            15, // Chin Bone Lowering
            18, // Chin Cleft
            19  // Neck Thickness
        });

        private static readonly IReadOnlyDictionary<int, (int DrawableId, int TextureId)> UpperBodyUndressOverrides =
            new Dictionary<int, (int DrawableId, int TextureId)>
            {
                { 11, (15, 0) }, // Top -> bare torso / sports bra
                { 8, (15, 0) },  // Undershirt -> none
                { 3, (15, 0) },  // Torso / Arms -> bare arms
                { 7, (0, 0) }    // Accessories -> none
            };

        public static IReadOnlyList<FaceGridZone> FaceGridZones => Zones;

        public static IReadOnlyList<int> FineSliderMorphIndices => FineIndices;

        /// <summary>
        /// Maps a normalized [0..1] grid coordinate into a quantized [-1..+1] morph value (step 0.05).
        /// </summary>
        public static float MapNormalizedToMorph(float norm01)
        {
            if (float.IsNaN(norm01) || float.IsInfinity(norm01))
            {
                return 0f;
            }

            float clamped = norm01 < 0f ? 0f : (norm01 > 1f ? 1f : norm01);
            float raw = clamped * 2f - 1f;
            float quantized = (float)Math.Round(raw * 20f, MidpointRounding.AwayFromZero) / 20f;
            if (quantized == 0f)
            {
                return 0f;
            }

            return quantized < -1f ? -1f : (quantized > 1f ? 1f : quantized);
        }

        /// <summary>
        /// Maps a [-1..+1] morph value back into a normalized [0..1] grid coordinate.
        /// </summary>
        public static float MapMorphToNormalized(float morph)
        {
            if (float.IsNaN(morph) || float.IsInfinity(morph))
            {
                return 0.5f;
            }

            float clamped = morph < -1f ? -1f : (morph > 1f ? 1f : morph);
            return (clamped + 1f) * 0.5f;
        }

        public static int WrapIndex(int value, int count)
        {
            if (count <= 0)
            {
                return 0;
            }

            return ((value % count) + count) % count;
        }

        /// <summary>
        /// Generates a randomized, gender-safe freemode appearance keeping outfit components from curated presets.
        /// </summary>
        public static CharacterAppearance GenerateRandomAppearance(
            CharacterGender gender,
            int maxHairDrawables,
            int maxHairTextures,
            int maxHairTints,
            int maxMakeupTints,
            Random rng)
        {
            Random random = rng ?? EvoV.Core.SharedRng.Instance;
            IReadOnlyList<CreatorPreset> presets = CreatorPresets.GetPresets(gender);
            CharacterAppearance result = presets.Count > 0
                ? presets[random.Next(presets.Count)].Appearance
                : CharacterAppearance.CreateDefault();

            int parentCount = AppearanceDataValidator.MaxHeadBlendId + 1;
            result.HeadBlend.ShapeFirstId = random.Next(0, parentCount);
            result.HeadBlend.ShapeSecondId = random.Next(0, parentCount);
            result.HeadBlend.SkinFirstId = random.Next(0, parentCount);
            result.HeadBlend.SkinSecondId = random.Next(0, parentCount);
            result.HeadBlend.ShapeMix = QuantizeStep(0.15f + (float)random.NextDouble() * 0.70f, 20);
            result.HeadBlend.SkinMix = QuantizeStep(0.15f + (float)random.NextDouble() * 0.70f, 20);

            for (int i = 0; i < CharacterAppearance.MicroMorphCount; i++)
            {
                float val = -0.75f + (float)random.NextDouble() * 1.50f;
                result.MicroMorphs[i] = QuantizeStep(val, 20);
            }

            int safeHairDraws = Math.Max(1, maxHairDrawables);
            int safeHairTex = Math.Max(1, maxHairTextures);
            int safeHairTints = Math.Max(1, maxHairTints);
            int safeMakeupTints = Math.Max(1, maxMakeupTints);

            result.HairDrawable = random.Next(0, safeHairDraws);
            result.HairTexture = random.Next(0, safeHairTex);
            result.HairColor = random.Next(0, safeHairTints);
            result.HairHighlightColor = random.Next(0, safeHairTints);
            result.EyeColor = random.Next(0, AppearanceDataValidator.MaxEyeColorIndex + 1);

            // Reset gender-sensitive overlays before applying safe ones
            for (int i = 0; i < CharacterAppearance.OverlayCount; i++)
            {
                result.Overlays[i].Index = AppearanceDataValidator.DisabledOverlayIndex;
                result.Overlays[i].Opacity = 0f;
                result.Overlays[i].ColorType = 0;
                result.Overlays[i].ColorId = 0;
                result.Overlays[i].SecondColorId = 0;
            }

            // Eyebrows (slot 2) for both genders
            result.Overlays[2].Index = random.Next(0, 16);
            result.Overlays[2].Opacity = QuantizeStep(0.70f + (float)random.NextDouble() * 0.30f, 10);
            result.Overlays[2].ColorType = 1;
            result.Overlays[2].ColorId = result.HairColor;

            if (gender == CharacterGender.Male)
            {
                if (random.NextDouble() < 0.65)
                {
                    result.Overlays[1].Index = random.Next(0, 19);
                    result.Overlays[1].Opacity = QuantizeStep(0.45f + (float)random.NextDouble() * 0.45f, 10);
                    result.Overlays[1].ColorType = 1;
                    result.Overlays[1].ColorId = result.HairColor;
                }
            }
            else
            {
                if (random.NextDouble() < 0.50)
                {
                    result.Overlays[8].Index = random.Next(0, 8);
                    result.Overlays[8].Opacity = QuantizeStep(0.35f + (float)random.NextDouble() * 0.45f, 10);
                    result.Overlays[8].ColorType = 2;
                    result.Overlays[8].ColorId = random.Next(0, safeMakeupTints);
                }
            }

            return AppearanceDataValidator.Sanitize(result);
        }

        /// <summary>
        /// Returns temporary upper-body clothing overrides for previewing skin/body without altering saved outfit data.
        /// </summary>
        public static IReadOnlyDictionary<int, (int DrawableId, int TextureId)> GetUndressUpperBodyOverrides(CharacterGender gender)
        {
            _ = gender;
            return UpperBodyUndressOverrides;
        }

        /// <summary>
        /// Returns true when confirming an Edit Appearance session must re-apply full clothing/props onto the live ped.
        /// </summary>
        public static bool RequiresLivePedAppearanceRestoreOnConfirm(bool isEditMode, bool wasUndressPreviewActive)
        {
            return isEditMode && wasUndressPreviewActive;
        }

        private static float QuantizeStep(float value, int steps)
        {
            return (float)Math.Round(value * steps, MidpointRounding.AwayFromZero) / steps;
        }
    }
}
