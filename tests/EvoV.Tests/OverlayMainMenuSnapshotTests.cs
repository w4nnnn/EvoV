using System.Collections.Generic;
using EvoV.Overlay;
using Xunit;

namespace EvoV.Tests
{
    public class OverlayMainMenuSnapshotTests
    {
        [Fact]
        public void BuildStateJson_SerializesProfilesConfigAndToast()
        {
            var profiles = new List<OverlayMenuProfileDto>
            {
                new OverlayMenuProfileDto("p1", "Raka \"Boss\"", false, 1200, 9500, "Pria • Paleto", true, false),
                new OverlayMenuProfileDto("p2", "Nadia", true, 50, 0, "Wanita • Baru", false, true)
            };
            var cfg = new OverlayMenuConfigDto
            {
                ToggleMenuKey = "F8",
                PedDensity = 0.7f,
                EnableWanted = false,
                AiProvider = "gemini",
                DevModeEnabled = true
            };

            string json = OverlayMainMenuSnapshot.BuildStateJson(true, profiles, cfg, "TERSIMPAN");

            Assert.Contains("\"type\":\"menu_state\"", json);
            Assert.Contains("\"visible\":true", json);
            Assert.Contains("\"sandbox\":true", json);
            Assert.Contains("\"toast\":\"TERSIMPAN\"", json);
            Assert.Contains("\"name\":\"Raka \\\"Boss\\\"\"", json);
            Assert.Contains("\"gender\":\"female\"", json);
            Assert.Contains("\"toggleMenuKey\":\"F8\"", json);
            Assert.Contains("\"pedDensity\":0.7", json);
            Assert.Contains("\"devModeEnabled\":true", json);
        }

        [Fact]
        public void JsonValueParsers_ParseBoolAndFloatCorrectly()
        {
            const string cmdBool = "{\"action\":\"menu_set_config\",\"key\":\"enableWanted\",\"value\":false}";
            Assert.True(OverlayMainMenuSnapshot.TryReadJsonBool(cmdBool, "value", out bool bVal));
            Assert.False(bVal);

            const string cmdFloat = "{\"action\":\"menu_set_config\",\"key\":\"pedDensity\",\"value\":0.8}";
            Assert.True(OverlayMainMenuSnapshot.TryReadJsonFloat(cmdFloat, "value", out float fVal));
            Assert.Equal(0.8f, fVal, 3);

            Assert.False(OverlayMainMenuSnapshot.TryReadJsonBool(cmdFloat, "value", out _));
            Assert.False(OverlayMainMenuSnapshot.TryReadJsonFloat(cmdBool, "value", out _));
        }
    }
}
