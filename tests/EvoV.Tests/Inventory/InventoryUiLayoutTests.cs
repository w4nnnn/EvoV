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
        public void ClampPopupToScreen_PreventsEdgeOverflow()
        {
            InventoryUiLayout.RectF r = InventoryUiLayout.ClampPopupToScreen(1900f, 1050f, 240f, 280f, 1920f, 1080f);
            Assert.True(r.Right <= 1920f);
            Assert.True(r.Bottom <= 1080f);
            Assert.True(r.X >= 8f && r.Y >= 8f);
        }
    }
}
