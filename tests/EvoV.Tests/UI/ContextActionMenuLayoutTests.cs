using EvoV.AI;
using EvoV.UI;
using Xunit;

namespace EvoV.Tests.UI
{
    public class ContextActionMenuLayoutTests
    {
        [Fact]
        public void ComputeAutoFitWidth_FollowsWidestTextWithinBounds()
        {
            // Short text clamps to minimum card width
            float narrow = ContextActionMenuLayout.ComputeAutoFitWidth(40f, 0f, 90f);
            Assert.Equal(ContextActionMenuLayout.MinCardWidth, narrow);

            // Medium text expands dynamically to fit
            float medium = ContextActionMenuLayout.ComputeAutoFitWidth(80f, 70f, 220f);
            Assert.Equal(220f + ContextActionMenuLayout.CardPad * 2f, medium);

            // Very long text clamps to maximum card width
            float wide = ContextActionMenuLayout.ComputeAutoFitWidth(200f, 180f, 500f);
            Assert.Equal(ContextActionMenuLayout.MaxCardWidth, wide);
        }

        [Fact]
        public void ComputeCardHeight_HasNoFooterAndScalesWithRowCount()
        {
            float twoRows = ContextActionMenuLayout.ComputeCardHeight(2);
            float expectedTwoRows = ContextActionMenuLayout.HeaderHeight
                + ContextActionMenuLayout.CardPad
                + (2 * ContextActionMenuLayout.RowHeight + ContextActionMenuLayout.RowGap)
                + ContextActionMenuLayout.CardPad;
            Assert.Equal(expectedTwoRows, twoRows);

            float threeRows = ContextActionMenuLayout.ComputeCardHeight(3);
            Assert.Equal(twoRows + ContextActionMenuLayout.RowHeight + ContextActionMenuLayout.RowGap, threeRows);
        }

        [Fact]
        public void SmoothAnchor_SnapsOnFirstFrameAndLargeJumpsAndLerpsOnSmallMoves()
        {
            // First frame snaps immediately
            FloatingCardRect first = ContextActionMenuLayout.SmoothAnchor(false, 0f, 0f, 500f, 400f);
            Assert.Equal(500f, first.X);
            Assert.Equal(400f, first.Y);

            // Small movement lerps smoothly
            FloatingCardRect lerped = ContextActionMenuLayout.SmoothAnchor(true, 500f, 400f, 520f, 410f, factor: 0.25f);
            Assert.Equal(505f, lerped.X, 3);
            Assert.Equal(402.5f, lerped.Y, 3);

            // Large jump (> snapThreshold) snaps immediately
            FloatingCardRect snapped = ContextActionMenuLayout.SmoothAnchor(true, 500f, 400f, 900f, 400f, factor: 0.25f, snapThresholdPx: 220f);
            Assert.Equal(900f, snapped.X);
            Assert.Equal(400f, snapped.Y);
        }
    }
}
