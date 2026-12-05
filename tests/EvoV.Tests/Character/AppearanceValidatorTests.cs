using System.Collections.Generic;
using EvoV.Character;
using EvoV.Core;
using Xunit;

namespace EvoV.Tests.Character
{
    public class AppearanceValidatorTests
    {
        [Fact]
        public void Sanitize_ClampsOutOfRangeAndNaNValues()
        {
            var raw = new CharacterAppearance
            {
                HeadBlend = new HeadBlendData { ShapeFirstId = -5, ShapeSecondId = 999, ShapeMix = float.NaN, SkinMix = 2.5f, ThirdMix = -1.0f },
                MicroMorphs = new[] { 3.5f, -4.0f, float.PositiveInfinity },
                Overlays = null,
                Components = null,
                Props = null
            };

            CharacterAppearance clean = AppearanceDataValidator.Sanitize(raw);

            Assert.InRange(clean.HeadBlend.ShapeFirstId, 0, 45);
            Assert.InRange(clean.HeadBlend.ShapeSecondId, 0, 45);
            Assert.Equal(0.5f, clean.HeadBlend.ShapeMix);
            Assert.Equal(1.0f, clean.HeadBlend.SkinMix);
            Assert.Equal(0.0f, clean.HeadBlend.ThirdMix);
            Assert.Equal(20, clean.MicroMorphs.Length);
            Assert.Equal(1.0f, clean.MicroMorphs[0]);
            Assert.Equal(-1.0f, clean.MicroMorphs[1]);
            Assert.Equal(0.0f, clean.MicroMorphs[2]);
            Assert.Equal(13, clean.Overlays.Length);
            Assert.Equal(12, clean.Components.Length);
            Assert.Equal(9, clean.Props.Length);
        }

        [Fact]
        public void Sanitize_HandlesNullAppearanceInput()
        {
            CharacterAppearance clean = AppearanceDataValidator.Sanitize(null);

            Assert.NotNull(clean);
            Assert.NotNull(clean.HeadBlend);
            Assert.Equal(20, clean.MicroMorphs.Length);
            Assert.Equal(13, clean.Overlays.Length);
            Assert.Equal(12, clean.Components.Length);
            Assert.Equal(9, clean.Props.Length);
            Assert.All(clean.Overlays, o => Assert.Equal(255, o.Index));
            Assert.All(clean.Props, p => Assert.Equal(-1, p.DrawableId));
        }

        [Fact]
        public void Sanitize_NormalizesRemainingBlendHairEyeAndInfinityMorphs()
        {
            var raw = new CharacterAppearance
            {
                HeadBlend = new HeadBlendData
                {
                    ShapeFirstId = 10,
                    ShapeSecondId = 21,
                    ShapeThirdId = -3,
                    SkinFirstId = 100,
                    SkinSecondId = -1,
                    SkinThirdId = 46,
                    ShapeMix = float.NegativeInfinity,
                    SkinMix = float.NaN,
                    ThirdMix = float.PositiveInfinity
                },
                MicroMorphs = new[] { float.NegativeInfinity, float.NaN },
                HairDrawable = -4,
                HairTexture = -2,
                HairColor = 120,
                HairHighlightColor = -10,
                EyeColor = 99
            };

            CharacterAppearance clean = AppearanceDataValidator.Sanitize(raw);

            Assert.Equal(0, clean.HeadBlend.ShapeThirdId);
            Assert.Equal(45, clean.HeadBlend.SkinFirstId);
            Assert.Equal(0, clean.HeadBlend.SkinSecondId);
            Assert.Equal(45, clean.HeadBlend.SkinThirdId);
            Assert.Equal(0.5f, clean.HeadBlend.ShapeMix);
            Assert.Equal(0.5f, clean.HeadBlend.SkinMix);
            Assert.Equal(0.0f, clean.HeadBlend.ThirdMix);
            Assert.Equal(0.0f, clean.MicroMorphs[0]);
            Assert.Equal(0.0f, clean.MicroMorphs[1]);
            Assert.Equal(0, clean.HairDrawable);
            Assert.Equal(0, clean.HairTexture);
            Assert.Equal(63, clean.HairColor);
            Assert.Equal(0, clean.HairHighlightColor);
            Assert.Equal(31, clean.EyeColor);
        }

        [Fact]
        public void Sanitize_NormalizesInvalidOverlaysComponentsAndProps()
        {
            var raw = new CharacterAppearance
            {
                Overlays = new[]
                {
                    new HeadOverlayEntry { Index = 99, Opacity = float.NaN, ColorType = 5, ColorId = -2, SecondColorId = 999 },
                    new HeadOverlayEntry { Index = -1, Opacity = -0.5f, ColorType = -1, ColorId = 10, SecondColorId = 5 },
                    new HeadOverlayEntry { Index = 300, Opacity = 2.0f, ColorType = 1, ColorId = 4, SecondColorId = 8 },
                    null
                },
                Components = new[]
                {
                    new ComponentVariationEntry { DrawableId = -3, TextureId = -1, PaletteId = 9 },
                    null
                },
                Props = new[]
                {
                    new PropEntry { DrawableId = -10, TextureId = 7 },
                    new PropEntry { DrawableId = 3, TextureId = -4 },
                    null
                }
            };

            CharacterAppearance clean = AppearanceDataValidator.Sanitize(raw);

            Assert.Equal(13, clean.Overlays.Length);
            Assert.Equal(23, clean.Overlays[0].Index);
            Assert.Equal(1.0f, clean.Overlays[0].Opacity);
            Assert.Equal(2, clean.Overlays[0].ColorType);
            Assert.Equal(0, clean.Overlays[0].ColorId);
            Assert.Equal(63, clean.Overlays[0].SecondColorId);

            Assert.Equal(255, clean.Overlays[1].Index);
            Assert.Equal(0.0f, clean.Overlays[1].Opacity);
            Assert.Equal(0, clean.Overlays[1].ColorType);

            Assert.Equal(255, clean.Overlays[2].Index);
            Assert.Equal(1.0f, clean.Overlays[2].Opacity);

            Assert.Equal(255, clean.Overlays[3].Index);

            Assert.Equal(12, clean.Components.Length);
            Assert.Equal(0, clean.Components[0].DrawableId);
            Assert.Equal(0, clean.Components[0].TextureId);
            Assert.Equal(3, clean.Components[0].PaletteId);
            Assert.NotNull(clean.Components[1]);

            Assert.Equal(9, clean.Props.Length);
            Assert.Equal(-1, clean.Props[0].DrawableId);
            Assert.Equal(0, clean.Props[0].TextureId);
            Assert.Equal(3, clean.Props[1].DrawableId);
            Assert.Equal(0, clean.Props[1].TextureId);
            Assert.Equal(-1, clean.Props[2].DrawableId);
        }

        [Theory]
        [InlineData(CharacterGender.Male, "mp_m_freemode_01")]
        [InlineData(CharacterGender.Female, "mp_f_freemode_01")]
        [InlineData((CharacterGender)99, "mp_m_freemode_01")]
        public void GetModelName_MapsGenderToFreemodeModel(CharacterGender gender, string expected)
        {
            Assert.Equal(expected, AppearanceDataValidator.GetModelName(gender));
        }

        [Fact]
        public void CreatorPresets_ProvideValidPresetsForBothGenders()
        {
            IReadOnlyList<CreatorPreset> male = CreatorPresets.GetPresets(CharacterGender.Male);
            IReadOnlyList<CreatorPreset> female = CreatorPresets.GetPresets(CharacterGender.Female);

            Assert.NotEmpty(male);
            Assert.NotEmpty(female);

            ValidatePresetList(male, CharacterGender.Male);
            ValidatePresetList(female, CharacterGender.Female);
        }

        [Fact]
        public void CreatorPresets_ReturnIndependentClonedAppearances()
        {
            CreatorPreset preset = CreatorPresets.GetPresets(CharacterGender.Male)[0];
            CharacterAppearance first = preset.Appearance;
            int originalHair = first.HairDrawable;
            first.HairDrawable = 999;

            CharacterAppearance second = preset.Appearance;
            Assert.Equal(originalHair, second.HairDrawable);
        }

        [Fact]
        public void Sanitize_SynchronizesHairSlotTwoFromAuthoritativeHairFields()
        {
            CharacterAppearance baldWithStaleSlot = CreatorPresets.GetPresets(CharacterGender.Male)[0].Appearance;
            baldWithStaleSlot.Components[2] = new ComponentVariationEntry { DrawableId = 12, TextureId = 2, PaletteId = 1 };
            baldWithStaleSlot.HairDrawable = 0;
            baldWithStaleSlot.HairTexture = 0;

            CharacterAppearance cleanBald = AppearanceDataValidator.Sanitize(baldWithStaleSlot);

            Assert.Equal(0, cleanBald.HairDrawable);
            Assert.Equal(0, cleanBald.HairTexture);
            Assert.Equal(0, cleanBald.Components[2].DrawableId);
            Assert.Equal(0, cleanBald.Components[2].TextureId);
            Assert.Equal(1, cleanBald.Components[2].PaletteId);

            cleanBald.HairDrawable = 14;
            cleanBald.HairTexture = 3;
            CharacterAppearance cleanUpdated = AppearanceDataValidator.Sanitize(cleanBald);

            Assert.Equal(14, cleanUpdated.Components[2].DrawableId);
            Assert.Equal(3, cleanUpdated.Components[2].TextureId);
        }

        private static void ValidatePresetList(IReadOnlyList<CreatorPreset> presets, CharacterGender expectedGender)
        {
            foreach (CreatorPreset preset in presets)
            {
                Assert.False(string.IsNullOrWhiteSpace(preset.Id));
                Assert.False(string.IsNullOrWhiteSpace(preset.Name));
                Assert.Equal(expectedGender, preset.Gender);

                CharacterAppearance app = preset.Appearance;
                Assert.InRange(app.HeadBlend.ShapeFirstId, 0, 45);
                Assert.InRange(app.HeadBlend.ShapeSecondId, 0, 45);
                Assert.InRange(app.HeadBlend.ShapeMix, 0.0f, 1.0f);
                Assert.InRange(app.HeadBlend.SkinMix, 0.0f, 1.0f);
                Assert.InRange(app.HairColor, 0, 63);
                Assert.InRange(app.EyeColor, 0, 31);
                Assert.Equal(20, app.MicroMorphs.Length);
                Assert.Equal(13, app.Overlays.Length);
                Assert.Equal(12, app.Components.Length);
                Assert.Equal(9, app.Props.Length);
                Assert.Equal(app.HairDrawable, app.Components[2].DrawableId);
                Assert.Equal(app.HairTexture, app.Components[2].TextureId);
            }
        }
    }
}
