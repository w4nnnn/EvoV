using System.Drawing;
using EvoV.Overlay;
using Xunit;

namespace EvoV.Tests
{
    public sealed class OverlayStudioSnapshotTests
    {
        [Fact]
        public void ClosedJson_EmitsStudioStateHidden()
        {
            Assert.Equal("{\"type\":\"studio_state\",\"visible\":false}", OverlayStudioSnapshot.ClosedJson());
        }

        [Fact]
        public void BuildStateJson_SerializesPalettesMorphsAndEscapesStrings()
        {
            var dto = new OverlayStudioStateDto
            {
                IsEditMode = true,
                IsUndressPreview = true,
                ActiveTab = 3,
                IsFaceCamera = true,
                Name = "Raka \"Ace\"",
                IsFemale = false,
                SpawnIndex = 1,
                SpawnCount = 4,
                SpawnLabel = "Pelabuhan",
                PresetIndex = 0,
                PresetCount = 3,
                PresetLabel = "Kasual",
                ShapeFirst = 4,
                ShapeSecond = 21,
                SkinFirst = 5,
                SkinSecond = 12,
                ShapeMix = 0.45f,
                SkinMix = 0.5f,
                MaxParentId = 45,
                Morphs = new[] { -0.5f, 0.25f },
                HairDrawable = 12,
                MaxHairDrawables = 74,
                HairTexture = 1,
                MaxHairTextures = 4,
                HairColor = 2,
                HairHighlightColor = 5,
                EyeColor = 3,
                MaxEyeColor = 31,
                HairPalette = new[] { OverlayStudioSnapshot.FormatHexColor(Color.FromArgb(255, 28, 31, 33)) },
                MakeupPalette = new[] { OverlayStudioSnapshot.FormatHexColor(Color.FromArgb(255, 153, 37, 50)) },
                OverlaySlotIndex = 1,
                OverlayColorType = 1,
                OverlayStyleIndex = -1,
                OverlayMaxStyles = 29,
                OverlayOpacity = 0.75f,
                OverlayColor = 2,
                Outfit = new[]
                {
                    new OverlayStudioOutfitDto(11, "Atasan / Jaket", false, 15, 320, 0, 8),
                    new OverlayStudioOutfitDto(0, "Topi", true, -1, 120, 0, 6)
                }
            };

            string json = OverlayStudioSnapshot.BuildStateJson(dto);

            Assert.Contains("\"type\":\"studio_state\",\"visible\":true", json);
            Assert.Contains("\"isEditMode\":true", json);
            Assert.Contains("\"cameraFocus\":\"face\"", json);
            Assert.Contains("\"name\":\"Raka \\\"Ace\\\"\"", json);
            Assert.Contains("\"hairPalette\":[\"#1c1f21\"]", json);
            Assert.Contains("\"makeupPalette\":[\"#992532\"]", json);
            Assert.Contains("\"morphs\":[-0.5,0.25]", json);
            Assert.Contains("\"styleIndex\":-1", json);
            Assert.Contains("\"label\":\"Topi\",\"isProp\":true,\"drawable\":-1", json);
        }
    }
}
