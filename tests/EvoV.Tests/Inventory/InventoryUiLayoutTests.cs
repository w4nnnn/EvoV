using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.Inventory
{
    public class InventoryUiLayoutTests
    {
        [Theory]
        [InlineData(4f / 3f)]
        [InlineData(16f / 9f)]
        [InlineData(21f / 9f)]
        [InlineData(float.NaN)]
        public void ComputeInventoryBounds_FitsWithinScreenAndNeverOverlaps(float aspectRatio)
        {
            InventoryUiLayout.InventoryBounds b = InventoryUiLayout.ComputeInventoryBounds(aspectRatio);

            Assert.True(b.Card.X >= 0f);
            Assert.True(b.Card.Y >= 0f);
            Assert.True(b.Card.Right <= b.ScreenW + 0.01f);
            Assert.True(b.Card.Bottom <= 1080f + 0.01f);

            // Header sits strictly above both LeftColumn and Inspector.
            Assert.True(b.Header.Bottom < b.LeftColumn.Y);
            Assert.True(b.Header.Bottom < b.Inspector.Y);

            // LeftColumn and Inspector sit side-by-side without overlapping.
            Assert.True(b.LeftColumn.Right < b.Inspector.X);
            Assert.Equal(b.LeftColumn.Y, b.Inspector.Y);
            Assert.Equal(b.LeftColumn.H, b.Inspector.H);

            // Hotbar and Grid share exact horizontal alignment and cell width.
            Assert.Equal(b.HotbarRow.X, b.GridBox.X);
            Assert.Equal(b.HotbarRow.W, b.GridBox.W);
            Assert.Equal(b.HotbarSlotSize, b.GridCellSize);
            Assert.True(b.HotbarRow.Bottom < b.TabsRow.Y);
            Assert.True(b.TabsRow.Bottom < b.GridBox.Y);
            Assert.True(b.GridBox.Right < b.ScrollTrack.X);
            Assert.True(b.ScrollTrack.Right <= b.Inspector.X);
        }

        [Theory]
        [InlineData(4f / 3f)]
        [InlineData(16f / 9f)]
        [InlineData(21f / 9f)]
        public void ComputeLootBounds_SymmetricPanelsWithZeroDeadSpace(float aspectRatio)
        {
            InventoryUiLayout.InventoryBounds inv = InventoryUiLayout.ComputeInventoryBounds(aspectRatio);
            InventoryUiLayout.LootBounds b = InventoryUiLayout.ComputeLootBounds(aspectRatio);

            // Loot window shares the exact same outer card size & position as InventoryUi.
            Assert.Equal(inv.Card.X, b.Card.X);
            Assert.Equal(inv.Card.Y, b.Card.Y);
            Assert.Equal(inv.Card.W, b.Card.W);
            Assert.Equal(inv.Card.H, b.Card.H);

            Assert.True(b.Card.X >= 0f);
            Assert.True(b.Card.Y >= 0f);
            Assert.True(b.Card.Right <= b.ScreenW + 0.01f);
            Assert.True(b.Card.Bottom <= 1080f + 0.01f);

            Assert.True(b.Header.Bottom < b.PlayerPanel.Y);
            Assert.True(b.PlayerPanel.Right < b.NpcPanel.X);
            Assert.Equal(b.PlayerPanel.W, b.NpcPanel.W);
            Assert.Equal(b.PlayerPanel.H, b.NpcPanel.H);
            Assert.True(b.PlayerGrid.Right < b.PlayerScrollTrack.X);
            Assert.True(b.NpcGrid.Right < b.NpcScrollTrack.X);
            Assert.True(b.NpcGrid.Bottom < b.TakeAllButton.Y);
            Assert.True(b.TakeAllButton.Bottom <= b.NpcPanel.Bottom);
            Assert.Equal(b.PlayerGrid.W, b.NpcGrid.W);
            Assert.Equal(b.PlayerBottomBar.W, b.TakeAllButton.W);
        }

        [Fact]
        public void ScrollClampAndThumb_StayWithinTrack()
        {
            Assert.Equal(2, InventoryUiLayout.ComputeMaxScrollRows(30, 5, 4));
            Assert.Equal(0, InventoryUiLayout.ComputeMaxScrollRows(12, 5, 4));
            Assert.Equal(0, InventoryUiLayout.ClampScrollRow(-3, 30, 5, 4));
            Assert.Equal(2, InventoryUiLayout.ClampScrollRow(9, 30, 5, 4));

            var (ty0, th0) = InventoryUiLayout.ComputeScrollThumb(100f, 400f, 0, 6, 4);
            var (ty2, th2) = InventoryUiLayout.ComputeScrollThumb(100f, 400f, 2, 6, 4);
            Assert.Equal(100f, ty0);
            Assert.True(th0 > 32f && th0 < 400f);
            Assert.Equal(th0, th2);
            Assert.Equal(500f, ty2 + th2, 3);
        }

        [Fact]
        public void SmoothScroll_DampsTowardTargetAndClipsEdgeRowsCleanly()
        {
            float mid = InventoryUiLayout.StepSmoothScroll(0f, 2f, 1f / 60f, 16f);
            Assert.True(mid > 0f && mid < 2f);

            float snapped = InventoryUiLayout.StepSmoothScroll(1.999f, 2f, 1f / 60f, 16f);
            Assert.Equal(2f, snapped);

            var (tyHalf, thHalf) = InventoryUiLayout.ComputeScrollThumbSmooth(100f, 400f, 1.0f, 6, 4);
            var (tyZero, _) = InventoryUiLayout.ComputeScrollThumbSmooth(100f, 400f, 0.0f, 6, 4);
            var (tyMax, _) = InventoryUiLayout.ComputeScrollThumbSmooth(100f, 400f, 2.0f, 6, 4);
            Assert.Equal((tyZero + tyMax) * 0.5f, tyHalf, 3);
            Assert.True(thHalf >= 32f);

            // Row mostly inside clip bounds draws full content.
            InventoryUiLayout.ComputeClippedRowVisuals(100f, 90f, 100f, 460f, out float cyFull, out float chFull, out float aFull, out bool drawFull);
            Assert.Equal(100f, cyFull);
            Assert.Equal(90f, chFull);
            Assert.Equal(1f, aFull);
            Assert.True(drawFull);

            // Row mostly clipped past top edge fades and suppresses icons/text so nothing bleeds over tabs.
            InventoryUiLayout.ComputeClippedRowVisuals(40f, 90f, 100f, 460f, out float cyPart, out float chPart, out float aPart, out bool drawPart);
            Assert.Equal(100f, cyPart);
            Assert.Equal(30f, chPart);
            Assert.InRange(aPart, 0.1f, 0.9f);
            Assert.False(drawPart);
        }

        [Fact]
        public void ComputeClippedIconBox_ShrinksInsideVisibleSliceAndNeverBleedsPastClipEdges()
        {
            const float clipTop = 100f;
            const float clipBottom = 460f;
            const float cellSize = 100f;

            // Fully visible cell renders full icon inside bounds.
            bool drawnFull = InventoryUiLayout.ComputeClippedIconBox(
                50f, 100f, cellSize, 100f, 100f, 0.60f,
                out _, out float yFull, out float sFull, out float aFull);
            Assert.True(drawnFull);
            Assert.Equal(60f, sFull, 3);
            Assert.Equal(1f, aFull, 3);
            Assert.True(yFull >= clipTop + 4f && yFull + sFull <= clipBottom - 4f);

            // Partially clipped cell (74% visible) shrinks icon and keeps it strictly inside [clipTop, clipBottom].
            bool drawnPartial = InventoryUiLayout.ComputeClippedIconBox(
                50f, 386f, cellSize, 386f, 74f, 0.60f,
                out _, out float yPart, out float sPart, out float aPart);
            Assert.True(drawnPartial);
            Assert.True(sPart < 60f && sPart > 10f);
            Assert.InRange(aPart, 0.1f, 0.9f);
            Assert.True(yPart >= 386f + 4f && yPart + sPart <= clipBottom - 4f);

            // Heavily clipped cell (< 62% visible) hides icon cleanly.
            bool drawnHidden = InventoryUiLayout.ComputeClippedIconBox(
                50f, 410f, cellSize, 410f, 50f, 0.60f,
                out _, out _, out float sHidden, out float aHidden);
            Assert.False(drawnHidden);
            Assert.Equal(0f, sHidden);
            Assert.Equal(0f, aHidden);
        }

        [Theory]
        [InlineData(4f / 3f)]
        [InlineData(16f / 9f)]
        [InlineData(21f / 9f)]
        [InlineData(float.NaN)]
        public void ComputeFloatingDockBounds_FitsWithinScreenAndSeparatesFloatingPanels(float aspectRatio)
        {
            InventoryUiLayout.FloatingDockBounds b = InventoryUiLayout.ComputeFloatingDockBounds(aspectRatio);

            Assert.True(b.HeaderLeft.X >= 0f);
            Assert.True(b.HeaderLeft.Y >= 0f);
            Assert.True(b.HeaderRight.Right <= b.ScreenW + 0.01f);
            Assert.True(b.HotbarDock.Bottom <= 1080f + 0.01f);

            // Split top bar sits strictly above main panels with a visible gap.
            Assert.True(b.HeaderLeft.Right < b.HeaderRight.X);
            Assert.True(b.HeaderLeft.Bottom < b.GridPanel.Y);
            Assert.True(b.HeaderRight.Bottom < b.InspectorPanel.Y);

            // GridPanel and InspectorPanel sit side-by-side without overlapping.
            Assert.True(b.GridPanel.Right < b.InspectorPanel.X);
            Assert.Equal(b.GridPanel.Y, b.InspectorPanel.Y);
            Assert.Equal(b.GridPanel.H, b.InspectorPanel.H);

            // Grid viewport and scrollbar fit cleanly inside GridPanel.
            Assert.True(b.GridViewport.X >= b.GridPanel.X);
            Assert.True(b.GridViewport.Right < b.ScrollTrack.X);
            Assert.True(b.ScrollTrack.Right <= b.GridPanel.Right);

            // Floating hotbar dock sits strictly below main panels and fits 5 symmetrically padded slots.
            Assert.True(b.HotbarDock.Y > b.GridPanel.Bottom);
            Assert.True(b.HotbarSlotsArea.Right <= b.HotbarDock.Right);
            Assert.Equal(b.HotbarSlotsArea.X - b.HotbarDock.X, b.HotbarDock.Right - b.HotbarSlotsArea.Right, 2);
            Assert.True(b.HotbarSlotSize >= 62f);
        }
    }
}
