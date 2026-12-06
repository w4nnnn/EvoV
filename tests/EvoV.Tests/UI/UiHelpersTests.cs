using System;
using System.Collections.Generic;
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
    }
}
