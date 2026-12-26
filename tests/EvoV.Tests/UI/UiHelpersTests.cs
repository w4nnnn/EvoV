using System;
using System.Collections.Generic;
using System.Linq;
using EvoV.Character;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.UI;
using Xunit;

namespace EvoV.Tests.UI
{
    public class UiHelpersTests
    {
        [Theory]
        [InlineData(0, "$0")]
        [InlineData(1250, "$1,250")]
        [InlineData(-50, "$0")]
        [InlineData(1000000, "$1,000,000")]
        public void FormatCash_FormatsIsolatedWalletSafely(long cash, string expected)
        {
            Assert.Equal(expected, HudFormatter.FormatCash(cash));
        }

        [Fact]
        public void FormatSandboxBadge_ReflectsSandboxState()
        {
            Assert.Equal("[EVOV SANDBOX]", HudFormatter.FormatSandboxBadge(true));
            Assert.Equal(string.Empty, HudFormatter.FormatSandboxBadge(false));
        }

        [Fact]
        public void ComputeOrbitPosition_PlacesCameraAtExpectedDistanceAndHeight()
        {
            var (x, y, z) = CreatorCameraMath.ComputeOrbitPosition(0f, 0f, 10f, 0f, 0f, 2.0f, 0.6f);
            Assert.Equal(0f, x, 3);
            Assert.Equal(2.0f, y, 3);
            Assert.Equal(10.6f, z, 3);
        }

        [Theory]
        [InlineData(90f, 0f, 2.0f, -2.0f, 0.0f)]
        [InlineData(0f, 180f, 2.0f, 0.0f, -2.0f)]
        [InlineData(45f, 45f, 2.0f, -2.0f, 0.0f)]
        [InlineData(270f, 0f, 2.0f, 2.0f, 0.0f)]
        public void ComputeOrbitPosition_RespectsGtaHeadingAndYawOffset(
            float headingDeg,
            float yawOffsetDeg,
            float distance,
            float expectedX,
            float expectedY)
        {
            var (x, y, z) = CreatorCameraMath.ComputeOrbitPosition(0f, 0f, 5f, headingDeg, yawOffsetDeg, distance, 0.25f);
            Assert.Equal(expectedX, x, 3);
            Assert.Equal(expectedY, y, 3);
            Assert.Equal(5.25f, z, 3);
        }

        [Fact]
        public void ComputeOrbitPosition_SanitizesNonFiniteInputs()
        {
            var (x, y, z) = CreatorCameraMath.ComputeOrbitPosition(float.NaN, 1f, float.PositiveInfinity, float.NaN, 0f, -3f, float.NegativeInfinity);
            Assert.False(float.IsNaN(x) || float.IsInfinity(x));
            Assert.False(float.IsNaN(y) || float.IsInfinity(y));
            Assert.False(float.IsNaN(z) || float.IsInfinity(z));
        }

        [Fact]
        public void GetFocusParameters_ReturnsCloserDistanceForFaceThanFullBody()
        {
            CreatorFocusParameters face = CreatorCameraMath.GetFocusParameters(CreatorCameraFocus.Face);
            CreatorFocusParameters body = CreatorCameraMath.GetFocusParameters(CreatorCameraFocus.FullBody);

            Assert.True(face.Distance > 0f && face.Distance < body.Distance);
            Assert.True(face.FieldOfView > 0f && body.FieldOfView > 0f);
        }

        [Fact]
        public void FormatDebugOverlayLines_IncludesTelemetryAndAtMostThreeRecentWarningsOrErrors()
        {
            var profile = CharacterProfile.CreateNewHardcore("nomad", "Nomad", CharacterGender.Male, SpawnPresets.Default);
            var diagnostics = new List<ModuleDiagnostics>
            {
                new ModuleDiagnostics("StoryIsolation", 1, "Blip error", 2),
                new ModuleDiagnostics("SurvivalState", 2, "Save error", 4)
            };

            DateTime t = new DateTime(2026, 12, 6, 1, 0, 0, DateTimeKind.Utc);
            var logs = new List<LogEntry>
            {
                new LogEntry(t, LogLevel.Info, "Core", "Should be ignored"),
                new LogEntry(t.AddSeconds(1), LogLevel.Warn, "ModA", "Warn 1"),
                new LogEntry(t.AddSeconds(2), LogLevel.Debug, "ModB", "Debug ignored"),
                new LogEntry(t.AddSeconds(3), LogLevel.Error, "ModC", "Error 2"),
                new LogEntry(t.AddSeconds(4), LogLevel.Warn, "ModD", "Warn 3"),
                new LogEntry(t.AddSeconds(5), LogLevel.Error, "ModE", "Error 4")
            };

            IReadOnlyList<string> lines = HudFormatter.FormatDebugOverlayLines(
                isSandboxActive: true,
                activeProfile: profile,
                pedHandle: 1234,
                modelHash: unchecked((int)0x705E61F2),
                diagnostics: diagnostics,
                recentLogs: logs);

            string joined = string.Join("\n", lines);
            Assert.Contains("SANDBOX: ACTIVE", joined);
            Assert.Contains("Nomad", joined);
            Assert.Contains("1234", joined);
            Assert.Contains("0x705E61F2", joined);
            Assert.Contains("Tick: 6ms", joined);
            Assert.Contains("ModErrors: 3", joined);
            Assert.DoesNotContain("Should be ignored", joined);
            Assert.DoesNotContain("Debug ignored", joined);
            Assert.DoesNotContain("Warn 1", joined);
            Assert.Contains("Error 2", joined);
            Assert.Contains("Warn 3", joined);
            Assert.Contains("Error 4", joined);
        }

        [Fact]
        public void FormatDebugOverlayLines_HandlesNullInputsSafely()
        {
            IReadOnlyList<string> lines = HudFormatter.FormatDebugOverlayLines(
                isSandboxActive: false,
                activeProfile: null,
                pedHandle: 0,
                modelHash: 0,
                diagnostics: null,
                recentLogs: null);

            Assert.NotEmpty(lines);
            Assert.Contains("SANDBOX: STORY", lines[0]);
            Assert.Contains("Tick: 0ms", lines[1]);
        }

        [Theory]
        [InlineData(0.0f, -1.0f)]
        [InlineData(0.5f, 0.0f)]
        [InlineData(1.0f, 1.0f)]
        [InlineData(-2.0f, -1.0f)]
        [InlineData(2.5f, 1.0f)]
        [InlineData(float.NaN, 0.0f)]
        [InlineData(float.PositiveInfinity, 0.0f)]
        public void MapNormalizedToMorph_ClampsQuantizesAndSanitizesNonFinite(float inputNorm, float expectedMorph)
        {
            float morph = CreatorStudioMath.MapNormalizedToMorph(inputNorm);
            Assert.Equal(expectedMorph, morph, 3);

            float back = CreatorStudioMath.MapMorphToNormalized(morph);
            Assert.InRange(back, 0.0f, 1.0f);
            if (!float.IsNaN(inputNorm) && !float.IsInfinity(inputNorm) && inputNorm >= 0f && inputNorm <= 1f)
            {
                Assert.Equal(inputNorm, back, 2);
            }
        }

        [Fact]
        public void FaceGridZones_And_FineSliderMorphIndices_CoverAllTwentyMorphsWithoutDuplicates()
        {
            var seen = new HashSet<int>();
            foreach (FaceGridZone zone in CreatorStudioMath.FaceGridZones)
            {
                Assert.InRange(zone.XMorphIndex, 0, CharacterAppearance.MicroMorphCount - 1);
                Assert.InRange(zone.YMorphIndex, 0, CharacterAppearance.MicroMorphCount - 1);
                Assert.NotEqual(zone.XMorphIndex, zone.YMorphIndex);
                Assert.True(seen.Add(zone.XMorphIndex), $"Duplicate morph index {zone.XMorphIndex}");
                Assert.True(seen.Add(zone.YMorphIndex), $"Duplicate morph index {zone.YMorphIndex}");
            }

            foreach (int fineIdx in CreatorStudioMath.FineSliderMorphIndices)
            {
                Assert.InRange(fineIdx, 0, CharacterAppearance.MicroMorphCount - 1);
                Assert.True(seen.Add(fineIdx), $"Duplicate morph index {fineIdx}");
            }

            Assert.Equal(CharacterAppearance.MicroMorphCount, seen.Count);
        }

        [Theory]
        [InlineData(CharacterGender.Male)]
        [InlineData(CharacterGender.Female)]
        public void GenerateRandomAppearance_RespectsGenderOverlaysBoundsAndValidOutfit(CharacterGender gender)
        {
            var rng = new Random(42 + (int)gender);
            IReadOnlyList<CreatorPreset> presets = CreatorPresets.GetPresets(gender);

            for (int iter = 0; iter < 15; iter++)
            {
                CharacterAppearance app = CreatorStudioMath.GenerateRandomAppearance(
                    gender,
                    maxHairDrawables: 20,
                    maxHairTextures: 4,
                    maxHairTints: 32,
                    maxMakeupTints: 16,
                    rng: rng);

                Assert.InRange(app.HeadBlend.ShapeFirstId, 0, AppearanceDataValidator.MaxHeadBlendId);
                Assert.InRange(app.HeadBlend.ShapeSecondId, 0, AppearanceDataValidator.MaxHeadBlendId);
                Assert.InRange(app.HeadBlend.SkinFirstId, 0, AppearanceDataValidator.MaxHeadBlendId);
                Assert.InRange(app.HeadBlend.SkinSecondId, 0, AppearanceDataValidator.MaxHeadBlendId);
                Assert.InRange(app.HairDrawable, 0, 19);
                Assert.InRange(app.HairTexture, 0, 3);
                Assert.InRange(app.HairColor, 0, 31);
                Assert.InRange(app.HairHighlightColor, 0, 31);
                Assert.InRange(app.EyeColor, 0, AppearanceDataValidator.MaxEyeColorIndex);

                for (int m = 0; m < CharacterAppearance.MicroMorphCount; m++)
                {
                    Assert.InRange(app.MicroMorphs[m], -0.75f, 0.75f);
                }

                if (gender == CharacterGender.Male)
                {
                    Assert.Equal(AppearanceDataValidator.DisabledOverlayIndex, app.Overlays[4].Index);
                    Assert.Equal(AppearanceDataValidator.DisabledOverlayIndex, app.Overlays[5].Index);
                    Assert.Equal(AppearanceDataValidator.DisabledOverlayIndex, app.Overlays[8].Index);
                }
                else
                {
                    Assert.Equal(AppearanceDataValidator.DisabledOverlayIndex, app.Overlays[1].Index);
                    Assert.Equal(AppearanceDataValidator.DisabledOverlayIndex, app.Overlays[10].Index);
                }

                bool matchesCuratedOutfit = presets.Any(p =>
                    p.Appearance.Components[11].DrawableId == app.Components[11].DrawableId &&
                    p.Appearance.Components[8].DrawableId == app.Components[8].DrawableId &&
                    p.Appearance.Components[3].DrawableId == app.Components[3].DrawableId &&
                    p.Appearance.Components[4].DrawableId == app.Components[4].DrawableId &&
                    p.Appearance.Components[6].DrawableId == app.Components[6].DrawableId);
                Assert.True(matchesCuratedOutfit);
            }
        }

        [Theory]
        [InlineData(CharacterGender.Male)]
        [InlineData(CharacterGender.Female)]
        public void GetUndressUpperBodyOverrides_CoversUpperBodySlotsWithoutMutatingProfile(CharacterGender gender)
        {
            CharacterAppearance original = CreatorPresets.GetPresets(gender)[0].Appearance;
            int origTop = original.Components[11].DrawableId;
            int origUndershirt = original.Components[8].DrawableId;

            IReadOnlyDictionary<int, (int DrawableId, int TextureId)> overrides =
                CreatorStudioMath.GetUndressUpperBodyOverrides(gender);

            Assert.True(overrides.ContainsKey(11));
            Assert.True(overrides.ContainsKey(8));
            Assert.True(overrides.ContainsKey(3));
            Assert.True(overrides.ContainsKey(7));
            Assert.Equal(origTop, original.Components[11].DrawableId);
            Assert.Equal(origUndershirt, original.Components[8].DrawableId);
        }

        [Theory]
        [InlineData(true, true, true)]
        [InlineData(true, false, false)]
        [InlineData(false, true, false)]
        [InlineData(false, false, false)]
        public void RequiresLivePedAppearanceRestoreOnConfirm_ReturnsTrueWhenUndressPreviewActiveInEditMode(
            bool isEditMode,
            bool wasUndressPreviewActive,
            bool expectedRestore)
        {
            Assert.Equal(
                expectedRestore,
                CreatorStudioMath.RequiresLivePedAppearanceRestoreOnConfirm(isEditMode, wasUndressPreviewActive));
        }

        [Theory]
        [InlineData(16f / 9f, 1920f, 550f, 230f, 820f, 620f)]
        [InlineData(21f / 9f, 2520f, 850f, 230f, 820f, 620f)]
        [InlineData(0f, 1080f, 130f, 230f, 820f, 620f)]
        [InlineData(float.NaN, 1920f, 550f, 230f, 820f, 620f)]
        public void ComputeCenteredBounds_HandlesStandardUltrawideAndInvalidAspectRatios(
            float aspect,
            float expectedScreenW,
            float expectedX,
            float expectedY,
            float expectedW,
            float expectedH)
        {
            var (screenW, x, y, w, h) = MainMenuHubMath.ComputeCenteredBounds(aspect);
            Assert.Equal(expectedScreenW, screenW, 1);
            Assert.Equal(expectedX, x, 1);
            Assert.Equal(expectedY, y, 1);
            Assert.Equal(expectedW, w, 1);
            Assert.Equal(expectedH, h, 1);
            Assert.True(x >= 0f && y >= 0f);
        }

        [Theory]
        [InlineData(0, 2, 0)]
        [InlineData(1, 2, 1)]
        [InlineData(4, 2, 2)]
        [InlineData(5, 2, 3)]
        [InlineData(3, 0, 0)]
        public void ComputeTotalRows_HandlesEmptyExactAndOverflowCounts(
            int count,
            int cols,
            int expectedRows)
        {
            Assert.Equal(expectedRows, MainMenuHubMath.ComputeTotalRows(count, cols));
        }

        [Theory]
        [InlineData(-0.2f, 0.0f)]
        [InlineData(0.74f, 0.7f)]
        [InlineData(0.76f, 0.8f)]
        [InlineData(1.5f, 1.0f)]
        [InlineData(float.NaN, 0.7f)]
        [InlineData(float.PositiveInfinity, 0.7f)]
        public void QuantizeDensity_ClampsRoundsToTenthsAndSanitizesNonFinite(float input, float expected)
        {
            Assert.Equal(expected, MainMenuHubMath.QuantizeDensity(input), 3);
        }

        [Fact]
        public void FormatProfileMetaLine_FormatsGenderHealthArmorDeathsAndHandlesNull()
        {
            CharacterProfile profile = CharacterProfile.CreateNewHardcore("nomad", "Nomad", CharacterGender.Male, SpawnPresets.Default);
            profile.Health = 200;
            profile.Armor = 50;
            profile.Stats.Deaths = 2;

            Assert.Equal("Male | HP 200 | Armor 50 | Deaths 2", MainMenuHubMath.FormatProfileMetaLine(profile));
            Assert.Equal(string.Empty, MainMenuHubMath.FormatProfileMetaLine(null));
        }

        [Theory]
        [InlineData("Nomad", 18, "Nomad")]
        [InlineData("  Alex Vance  ", 18, "Alex Vance")]
        [InlineData("Alexander Bartholomew Vance", 18, "Alexander Barth...")]
        [InlineData("ABCDEF", 3, "ABC")]
        [InlineData("", 18, "")]
        [InlineData(null, 18, "")]
        [InlineData("Test", 0, "")]
        public void TruncateLabel_BoundsLongNamesWithAsciiEllipsisAndTrimsWhitespace(
            string input,
            int maxChars,
            string expected)
        {
            Assert.Equal(expected, MainMenuHubMath.TruncateLabel(input, maxChars));
        }

        [Fact]
        public void AppearanceDataValidator_PreservesMaskComponentAcrossSanitizeAndUndressOverrides()
        {
            CharacterAppearance app = CharacterAppearance.CreateDefault();
            app.Components[1] = new ComponentVariationEntry { DrawableId = 12, TextureId = 2 };

            CharacterAppearance sanitized = AppearanceDataValidator.Sanitize(app);
            Assert.Equal(12, sanitized.Components[1].DrawableId);
            Assert.Equal(2, sanitized.Components[1].TextureId);

            IReadOnlyDictionary<int, (int DrawableId, int TextureId)> undress =
                CreatorStudioMath.GetUndressUpperBodyOverrides(CharacterGender.Male);
            Assert.False(undress.ContainsKey(1));
        }

        [Fact]
        public void FormatPoliceBoloHudLine_FormatsWitnessSearchPursuitAndEmptyCleanly()
        {
            Assert.Equal(string.Empty, HudFormatter.FormatPoliceBoloHudLine(null));
            Assert.Equal(string.Empty, HudFormatter.FormatPoliceBoloHudLine(EvoV.AI.WitnessStatusSnapshot.Empty));

            var witness = new EvoV.AI.WitnessStatusSnapshot(
                EvoV.AI.BoloPhase.Idle,
                hasActiveWitness: true,
                witnessRemainingSeconds: 4.2f,
                investigationRemainingSeconds: 0f,
                currentAppearanceMatchesBolo: false);
            Assert.Equal("WITNESS: Reporting (5s)", HudFormatter.FormatPoliceBoloHudLine(witness));

            var multiWitness = new EvoV.AI.WitnessStatusSnapshot(
                EvoV.AI.BoloPhase.Idle,
                hasActiveWitness: true,
                witnessRemainingSeconds: 4.2f,
                investigationRemainingSeconds: 0f,
                currentAppearanceMatchesBolo: false,
                activeWitnessCount: 3);
            Assert.Equal("WITNESSES: 3 Reporting (5s)", HudFormatter.FormatPoliceBoloHudLine(multiWitness));

            var boloMatch = new EvoV.AI.WitnessStatusSnapshot(
                EvoV.AI.BoloPhase.Investigating,
                hasActiveWitness: false,
                witnessRemainingSeconds: 0f,
                investigationRemainingSeconds: 33.4f,
                currentAppearanceMatchesBolo: true);
            Assert.Equal("BOLO SEARCH: Suspect Match (34s)", HudFormatter.FormatPoliceBoloHudLine(boloMatch));

            var boloDisguise = new EvoV.AI.WitnessStatusSnapshot(
                EvoV.AI.BoloPhase.Investigating,
                hasActiveWitness: false,
                witnessRemainingSeconds: 0f,
                investigationRemainingSeconds: 33.4f,
                currentAppearanceMatchesBolo: false);
            Assert.Equal("BOLO SEARCH: Disguise Active (34s)", HudFormatter.FormatPoliceBoloHudLine(boloDisguise));

            var pursuit = new EvoV.AI.WitnessStatusSnapshot(
                EvoV.AI.BoloPhase.HotPursuit,
                hasActiveWitness: false,
                witnessRemainingSeconds: 0f,
                investigationRemainingSeconds: 0f,
                currentAppearanceMatchesBolo: true);
            Assert.Equal("PURSUIT: Suspect Identified", HudFormatter.FormatPoliceBoloHudLine(pursuit));
        }

        [Theory]
        [InlineData(4f / 3f)]
        [InlineData(16f / 9f)]
        [InlineData(21f / 9f)]
        public void MainMenuLayout_SwitchAndSettingsBoundsFitAndMatchInventoryCard(float aspectRatio)
        {
            EvoV.Inventory.InventoryUiLayout.InventoryBounds inv = EvoV.Inventory.InventoryUiLayout.ComputeInventoryBounds(aspectRatio);
            MainMenuLayout.SwitchBounds sw = MainMenuLayout.ComputeSwitchBounds(aspectRatio);
            MainMenuLayout.SettingsBounds st = MainMenuLayout.ComputeSettingsBounds(aspectRatio);

            Assert.Equal(inv.Card.X, sw.Card.X);
            Assert.Equal(inv.Card.Y, sw.Card.Y);
            Assert.Equal(inv.Card.W, sw.Card.W);
            Assert.Equal(inv.Card.H, sw.Card.H);
            Assert.Equal(inv.Card.W, st.Card.W);
            Assert.Equal(inv.Card.H, st.Card.H);

            Assert.True(sw.Header.Bottom < sw.LeftPanel.Y);
            Assert.True(sw.LeftPanel.Right < sw.Inspector.X);
            Assert.True(sw.GridArea.Right < sw.ScrollTrack.X);
            Assert.True(sw.ScrollTrack.Right < sw.LeftPanel.Right);
            Assert.Equal(2, MainMenuLayout.SwitchGridCols);
            Assert.Equal(3, MainMenuLayout.SwitchVisibleRows);
            Assert.True(sw.TileW > sw.TileH);
            Assert.True(sw.Header.X >= sw.Card.X && sw.Header.Right <= sw.Card.Right);

            Assert.True(st.Header.Bottom < st.Sidebar.Y);
            Assert.True(st.Sidebar.Right < st.ContentPanel.X);
            Assert.True(st.RowsViewport.Right < st.ScrollTrack.X);
            Assert.True(st.ScrollTrack.Right < st.ContentPanel.Right);
        }

        [Fact]
        public void MainMenuLayout_CycleKeyAvoidingCollisions_SkipsTakenKeys()
        {
            string[] candidates = { "F7", "F8", "F9" };
            Assert.Equal("F9", MainMenuLayout.CycleKeyAvoidingCollisions("F7", candidates, "F8", "I"));
            Assert.Equal("F7", MainMenuLayout.CycleKeyAvoidingCollisions("F9", candidates, "F8", "I"));
        }
    }
}
