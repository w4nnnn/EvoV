using System;
using System.Collections.Generic;
using EvoV.Core;

namespace EvoV.Character
{
    /// <summary>
    /// Starter freemode preset definition returned by <see cref="CreatorPresets"/>.
    /// </summary>
    public sealed class CreatorPreset
    {
        private readonly CharacterAppearance _appearance;

        public CreatorPreset(string id, string name, CharacterGender gender, CharacterAppearance appearance)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            Gender = gender;
            _appearance = AppearanceDataValidator.Sanitize(appearance);
        }

        public string Id { get; }

        public string Name { get; }

        public CharacterGender Gender { get; }

        /// <summary>
        /// Returns an independent sanitized copy of the preset appearance so menu edits never mutate shared preset state.
        /// </summary>
        public CharacterAppearance Appearance => AppearanceDataValidator.Sanitize(_appearance);
    }

    /// <summary>
    /// Ready-to-use Male and Female GTA Online freemode starter presets for the Character Creator.
    /// </summary>
    public static class CreatorPresets
    {
        private static readonly IReadOnlyList<CreatorPreset> MalePresets = Array.AsReadOnly(new[]
        {
            BuildPreset(
                "male-nomad",
                "Nomad",
                CharacterGender.Male,
                shapeFirst: 4,
                shapeSecond: 24,
                skinFirst: 4,
                skinSecond: 24,
                shapeMix: 0.45f,
                skinMix: 0.4f,
                hairDrawable: 12,
                hairColor: 2,
                hairHighlight: 4,
                eyeColor: 3,
                eyebrowIndex: 1,
                facialHairIndex: 1,
                facialHairOpacity: 0.65f,
                torsoDrawable: 0,
                legsDrawable: 1,
                shoesDrawable: 1,
                undershirtDrawable: 15,
                topDrawable: 1),
            BuildPreset(
                "male-street",
                "Street",
                CharacterGender.Male,
                shapeFirst: 6,
                shapeSecond: 22,
                skinFirst: 7,
                skinSecond: 22,
                shapeMix: 0.6f,
                skinMix: 0.55f,
                hairDrawable: 2,
                hairColor: 1,
                hairHighlight: 1,
                eyeColor: 4,
                eyebrowIndex: 4,
                facialHairIndex: 10,
                facialHairOpacity: 0.45f,
                torsoDrawable: 1,
                legsDrawable: 0,
                shoesDrawable: 1,
                undershirtDrawable: 15,
                topDrawable: 3),
            BuildPreset(
                "male-cleancut",
                "Clean Cut",
                CharacterGender.Male,
                shapeFirst: 12,
                shapeSecond: 27,
                skinFirst: 12,
                skinSecond: 27,
                shapeMix: 0.35f,
                skinMix: 0.45f,
                hairDrawable: 4,
                hairColor: 8,
                hairHighlight: 10,
                eyeColor: 7,
                eyebrowIndex: 2,
                facialHairIndex: AppearanceDataValidator.DisabledOverlayIndex,
                facialHairOpacity: 0.0f,
                torsoDrawable: 0,
                legsDrawable: 4,
                shoesDrawable: 3,
                undershirtDrawable: 15,
                topDrawable: 0)
        });

        private static readonly IReadOnlyList<CreatorPreset> FemalePresets = Array.AsReadOnly(new[]
        {
            BuildPreset(
                "female-nomad",
                "Nomad",
                CharacterGender.Female,
                shapeFirst: 21,
                shapeSecond: 2,
                skinFirst: 21,
                skinSecond: 2,
                shapeMix: 0.45f,
                skinMix: 0.4f,
                hairDrawable: 4,
                hairColor: 4,
                hairHighlight: 6,
                eyeColor: 6,
                eyebrowIndex: 2,
                facialHairIndex: AppearanceDataValidator.DisabledOverlayIndex,
                facialHairOpacity: 0.0f,
                torsoDrawable: 0,
                legsDrawable: 0,
                shoesDrawable: 1,
                undershirtDrawable: 15,
                topDrawable: 0),
            BuildPreset(
                "female-urban",
                "Urban",
                CharacterGender.Female,
                shapeFirst: 23,
                shapeSecond: 7,
                skinFirst: 23,
                skinSecond: 7,
                shapeMix: 0.6f,
                skinMix: 0.55f,
                hairDrawable: 10,
                hairColor: 1,
                hairHighlight: 2,
                eyeColor: 4,
                eyebrowIndex: 6,
                facialHairIndex: AppearanceDataValidator.DisabledOverlayIndex,
                facialHairOpacity: 0.0f,
                torsoDrawable: 0,
                legsDrawable: 1,
                shoesDrawable: 1,
                undershirtDrawable: 15,
                topDrawable: 2),
            BuildPreset(
                "female-classic",
                "Classic",
                CharacterGender.Female,
                shapeFirst: 31,
                shapeSecond: 9,
                skinFirst: 31,
                skinSecond: 9,
                shapeMix: 0.35f,
                skinMix: 0.35f,
                hairDrawable: 14,
                hairColor: 11,
                hairHighlight: 13,
                eyeColor: 7,
                eyebrowIndex: 1,
                facialHairIndex: AppearanceDataValidator.DisabledOverlayIndex,
                facialHairOpacity: 0.0f,
                torsoDrawable: 0,
                legsDrawable: 0,
                shoesDrawable: 1,
                undershirtDrawable: 15,
                topDrawable: 1)
        });

        public static IReadOnlyList<CreatorPreset> GetPresets(CharacterGender gender)
        {
            return gender == CharacterGender.Female ? FemalePresets : MalePresets;
        }

        private static CreatorPreset BuildPreset(
            string id,
            string name,
            CharacterGender gender,
            int shapeFirst,
            int shapeSecond,
            int skinFirst,
            int skinSecond,
            float shapeMix,
            float skinMix,
            int hairDrawable,
            int hairColor,
            int hairHighlight,
            int eyeColor,
            int eyebrowIndex,
            int facialHairIndex,
            float facialHairOpacity,
            int torsoDrawable,
            int legsDrawable,
            int shoesDrawable,
            int undershirtDrawable,
            int topDrawable)
        {
            CharacterAppearance app = CharacterAppearance.CreateDefault();
            app.HeadBlend = new HeadBlendData
            {
                ShapeFirstId = shapeFirst,
                ShapeSecondId = shapeSecond,
                ShapeThirdId = 0,
                SkinFirstId = skinFirst,
                SkinSecondId = skinSecond,
                SkinThirdId = 0,
                ShapeMix = shapeMix,
                SkinMix = skinMix,
                ThirdMix = 0.0f
            };

            app.HairDrawable = hairDrawable;
            app.HairTexture = 0;
            app.HairColor = hairColor;
            app.HairHighlightColor = hairHighlight;
            app.EyeColor = eyeColor;

            // Keep slot 2 (Hair) aligned with HairDrawable/HairTexture.
            app.Components[2] = new ComponentVariationEntry { DrawableId = hairDrawable, TextureId = 0, PaletteId = 0 };
            app.Components[3] = new ComponentVariationEntry { DrawableId = torsoDrawable, TextureId = 0, PaletteId = 0 };
            app.Components[4] = new ComponentVariationEntry { DrawableId = legsDrawable, TextureId = 0, PaletteId = 0 };
            app.Components[6] = new ComponentVariationEntry { DrawableId = shoesDrawable, TextureId = 0, PaletteId = 0 };
            app.Components[8] = new ComponentVariationEntry { DrawableId = undershirtDrawable, TextureId = 0, PaletteId = 0 };
            app.Components[11] = new ComponentVariationEntry { DrawableId = topDrawable, TextureId = 0, PaletteId = 0 };

            // Facial hair (slot 1) & Eyebrows (slot 2) use Hair ColorType = 1.
            if (facialHairIndex != AppearanceDataValidator.DisabledOverlayIndex)
            {
                app.Overlays[1] = new HeadOverlayEntry
                {
                    Index = facialHairIndex,
                    Opacity = facialHairOpacity,
                    ColorType = 1,
                    ColorId = hairColor,
                    SecondColorId = hairColor
                };
            }

            app.Overlays[2] = new HeadOverlayEntry
            {
                Index = eyebrowIndex,
                Opacity = 0.85f,
                ColorType = 1,
                ColorId = hairColor,
                SecondColorId = hairColor
            };

            return new CreatorPreset(id, name, gender, app);
        }
    }
}
