using System.Collections.Generic;
using EvoV.Overlay;
using Xunit;

namespace EvoV.Tests.Overlay
{
    public sealed class WorldOverlayFeedTests
    {
        [Fact]
        public void SubmitPrompt_RecordsFirstPromptAndUsesBangForKeylessWarning()
        {
            WorldOverlayFeed.BeginFrame(overlayActive: true);

            WorldOverlayFeed.SubmitPrompt(string.Empty, "Turun Kendaraan", "24/7 Downtown", "warning", 0.42f, 0.58f);
            WorldOverlayFeed.SubmitPrompt("E", "Masuk", "Diabaikan", "primary", 0.1f, 0.1f);

            Assert.True(WorldOverlayFeed.TryGetPrompt(out OverlayNpcPrompt prompt, out int xNorm, out int yNorm));
            Assert.Equal("!", prompt.Key);
            Assert.Equal("Turun Kendaraan", prompt.Title);
            Assert.Equal("24/7 Downtown", prompt.Subtitle);
            Assert.Equal("warning", prompt.Tone);
            Assert.Equal(4200, xNorm);
            Assert.Equal(5800, yNorm);

            WorldOverlayFeed.BeginFrame(overlayActive: false);
            Assert.False(WorldOverlayFeed.TryGetPrompt(out _, out _, out _));
        }

        [Fact]
        public void SubmitMenu_RecordsContextMenuAndAnchor()
        {
            WorldOverlayFeed.BeginFrame(overlayActive: true);

            var items = new List<OverlayNpcMenuItem>
            {
                new OverlayNpcMenuItem("1", "Buka Kasir", false, false, false, ""),
                new OverlayNpcMenuItem("2", "Bobol Kasir", false, false, true, "Lockpick")
            };

            WorldOverlayFeed.SubmitMenu("Mesin Kasir", "TERKUNCI", "warning", items, 1, true, 0.65f, 0.45f);

            Assert.True(WorldOverlayFeed.TryGetMenu(out OverlayNpcMenu menu, out bool hasAnchor, out int xNorm, out int yNorm));
            Assert.Equal("MESIN KASIR", menu.Title);
            Assert.Equal("TERKUNCI", menu.Badge);
            Assert.Equal("warning", menu.BadgeTone);
            Assert.Equal(1, menu.SelectedIndex);
            Assert.Equal(2, menu.Items.Count);
            Assert.True(hasAnchor);
            Assert.Equal(6500, xNorm);
            Assert.Equal(4500, yNorm);
        }

        [Fact]
        public void OverlayHudSnapshot_SerializesContextPromptWhenPresent()
        {
            var snap = new OverlayHudSnapshot(
                visible: true,
                isSandboxActive: true,
                health: 1f,
                armor: 0f,
                hunger: 1f,
                thirst: 1f,
                energy: 1f,
                cash: 100,
                bank: 200,
                street: "Vinewood",
                zone: "Downtown",
                compass: "N",
                inVehicle: false,
                speedKmh: 0,
                gear: "1",
                engine: 1f,
                fuel: 1f,
                enginePercent: 100,
                fuelPercent: 100,
                boloTag: "",
                boloText: "",
                boloSeverity: "none",
                vitalsAlpha: 1f,
                moneyAlpha: 1f,
                streetAlpha: 1f,
                contextPrompt: "Tekan [E] untuk berinteraksi");

            string json = snap.ToJson();
            Assert.Contains("\"contextPrompt\":\"Tekan [E] untuk berinteraksi\"", json);
        }
    }
}
