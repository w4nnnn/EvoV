using System;
using EvoV.Core;

namespace EvoV.Character
{
    /// <summary>
    /// Pure-C# sanitizer and model resolver for GTA Online Freemode character appearance data.
    /// </summary>
    public static class AppearanceDataValidator
    {
        public const int MinHeadBlendId = 0;
        public const int MaxHeadBlendId = 45;
        public const int MaxEyeColorIndex = 31;
        public const int MaxHairTintIndex = 63;
        public const int MaxPaletteId = 3;
        public const int HairComponentSlot = 2;
        public const int DisabledOverlayIndex = 255;

        public const string MaleFreemodeModel = "mp_m_freemode_01";
        public const string FemaleFreemodeModel = "mp_f_freemode_01";

        private static readonly int[] MaxOverlayIndices =
        {
            23, // 0: Blemishes
            28, // 1: Facial Hair
            33, // 2: Eyebrows
            14, // 3: Ageing
            74, // 4: Makeup
            6,  // 5: Blush
            11, // 6: Complexion
            10, // 7: Sun Damage
            9,  // 8: Lipstick
            17, // 9: Moles/Freckles
            16, // 10: Chest Hair
            11, // 11: Body Blemishes
            1   // 12: Add Body Blemishes
        };

        /// <summary>
        /// Maps a <see cref="CharacterGender"/> to its freemode ped model name, falling back to male for unknown values.
        /// </summary>
        public static string GetModelName(CharacterGender gender)
        {
            return gender == CharacterGender.Female ? FemaleFreemodeModel : MaleFreemodeModel;
        }

        /// <summary>
        /// Returns a deep-copied, bounded <see cref="CharacterAppearance"/> safe to pass to native calls and JSON storage.
        /// </summary>
        public static CharacterAppearance Sanitize(CharacterAppearance input)
        {
            if (input == null)
            {
                return CharacterAppearance.CreateDefault();
            }

            int hairDrawable = Math.Max(0, input.HairDrawable);
            int hairTexture = Math.Max(0, input.HairTexture);
            ComponentVariationEntry[] components = SanitizeComponents(input.Components);
            components[HairComponentSlot].DrawableId = hairDrawable;
            components[HairComponentSlot].TextureId = hairTexture;

            return new CharacterAppearance
            {
                HeadBlend = SanitizeHeadBlend(input.HeadBlend),
                MicroMorphs = SanitizeMicroMorphs(input.MicroMorphs),
                HairDrawable = hairDrawable,
                HairTexture = hairTexture,
                HairColor = ClampInt(input.HairColor, 0, MaxHairTintIndex),
                HairHighlightColor = ClampInt(input.HairHighlightColor, 0, MaxHairTintIndex),
                EyeColor = ClampInt(input.EyeColor, 0, MaxEyeColorIndex),
                Overlays = SanitizeOverlays(input.Overlays),
                Components = components,
                Props = SanitizeProps(input.Props)
            };
        }

        private static HeadBlendData SanitizeHeadBlend(HeadBlendData input)
        {
            if (input == null)
            {
                return new HeadBlendData { ShapeMix = 0.5f, SkinMix = 0.5f, ThirdMix = 0.0f };
            }

            return new HeadBlendData
            {
                ShapeFirstId = ClampInt(input.ShapeFirstId, MinHeadBlendId, MaxHeadBlendId),
                ShapeSecondId = ClampInt(input.ShapeSecondId, MinHeadBlendId, MaxHeadBlendId),
                ShapeThirdId = ClampInt(input.ShapeThirdId, MinHeadBlendId, MaxHeadBlendId),
                SkinFirstId = ClampInt(input.SkinFirstId, MinHeadBlendId, MaxHeadBlendId),
                SkinSecondId = ClampInt(input.SkinSecondId, MinHeadBlendId, MaxHeadBlendId),
                SkinThirdId = ClampInt(input.SkinThirdId, MinHeadBlendId, MaxHeadBlendId),
                ShapeMix = ClampFloat(input.ShapeMix, 0.0f, 1.0f, 0.5f),
                SkinMix = ClampFloat(input.SkinMix, 0.0f, 1.0f, 0.5f),
                ThirdMix = ClampFloat(input.ThirdMix, 0.0f, 1.0f, 0.0f)
            };
        }

        private static float[] SanitizeMicroMorphs(float[] input)
        {
            var result = new float[CharacterAppearance.MicroMorphCount];
            if (input == null)
            {
                return result;
            }

            int count = Math.Min(input.Length, CharacterAppearance.MicroMorphCount);
            for (int i = 0; i < count; i++)
            {
                result[i] = ClampFloat(input[i], -1.0f, 1.0f, 0.0f);
            }

            return result;
        }

        private static HeadOverlayEntry[] SanitizeOverlays(HeadOverlayEntry[] input)
        {
            var result = new HeadOverlayEntry[CharacterAppearance.OverlayCount];
            for (int i = 0; i < CharacterAppearance.OverlayCount; i++)
            {
                HeadOverlayEntry src = input != null && i < input.Length ? input[i] : null;
                if (src == null)
                {
                    result[i] = new HeadOverlayEntry { Index = DisabledOverlayIndex, Opacity = 1.0f };
                    continue;
                }

                int index = src.Index < 0 || src.Index >= DisabledOverlayIndex
                    ? DisabledOverlayIndex
                    : ClampInt(src.Index, 0, MaxOverlayIndices[i]);

                result[i] = new HeadOverlayEntry
                {
                    Index = index,
                    Opacity = ClampFloat(src.Opacity, 0.0f, 1.0f, 1.0f),
                    ColorType = ClampInt(src.ColorType, 0, 2),
                    ColorId = ClampInt(src.ColorId, 0, MaxHairTintIndex),
                    SecondColorId = ClampInt(src.SecondColorId, 0, MaxHairTintIndex)
                };
            }

            return result;
        }

        private static ComponentVariationEntry[] SanitizeComponents(ComponentVariationEntry[] input)
        {
            var result = new ComponentVariationEntry[CharacterAppearance.ComponentCount];
            for (int i = 0; i < CharacterAppearance.ComponentCount; i++)
            {
                ComponentVariationEntry src = input != null && i < input.Length ? input[i] : null;
                if (src == null)
                {
                    result[i] = new ComponentVariationEntry();
                    continue;
                }

                result[i] = new ComponentVariationEntry
                {
                    DrawableId = Math.Max(0, src.DrawableId),
                    TextureId = Math.Max(0, src.TextureId),
                    PaletteId = ClampInt(src.PaletteId, 0, MaxPaletteId)
                };
            }

            return result;
        }

        private static PropEntry[] SanitizeProps(PropEntry[] input)
        {
            var result = new PropEntry[CharacterAppearance.PropCount];
            for (int i = 0; i < CharacterAppearance.PropCount; i++)
            {
                PropEntry src = input != null && i < input.Length ? input[i] : null;
                if (src == null || src.DrawableId < 0)
                {
                    result[i] = new PropEntry { DrawableId = -1, TextureId = 0 };
                    continue;
                }

                result[i] = new PropEntry
                {
                    DrawableId = src.DrawableId,
                    TextureId = Math.Max(0, src.TextureId)
                };
            }

            return result;
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }

        private static float ClampFloat(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }
    }
}
