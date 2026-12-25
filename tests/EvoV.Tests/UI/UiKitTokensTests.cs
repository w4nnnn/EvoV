using EvoV.UI.Kit;
using Xunit;

namespace EvoV.Tests.UI
{
    public class UiKitTokensTests
    {
        [Fact]
        public void Resolve_DisabledOverridesAllVariants()
        {
            foreach (UiVariant variant in System.Enum.GetValues(typeof(UiVariant)))
            {
                UiResolvedColors resolved = UiStyleResolver.Resolve(variant, hovered: true, active: true, disabled: true);
                Assert.Equal(UiColors.DisabledBg, resolved.Background);
                Assert.Equal(UiColors.DisabledFg, resolved.Foreground);
            }
        }

        [Fact]
        public void Resolve_AccentVariantTransitionsOnHoverAndActive()
        {
            UiResolvedColors idle = UiStyleResolver.Resolve(UiVariant.Accent);
            UiResolvedColors hovered = UiStyleResolver.Resolve(UiVariant.Accent, hovered: true);
            UiResolvedColors active = UiStyleResolver.Resolve(UiVariant.Accent, active: true);

            Assert.Equal(UiColors.Accent, idle.Background);
            Assert.Equal(UiColors.OnAccent, idle.Foreground);
            Assert.Equal(UiColors.AccentHover, hovered.Background);
            Assert.Equal(UiColors.AccentHover, active.Background);
        }

        [Fact]
        public void Resolve_GhostVariantIsTransparentWhenIdle()
        {
            UiResolvedColors idle = UiStyleResolver.Resolve(UiVariant.Ghost);
            UiResolvedColors hovered = UiStyleResolver.Resolve(UiVariant.Ghost, hovered: true);

            Assert.Equal(0, idle.Background.A);
            Assert.Equal(0, idle.Border.A);
            Assert.Equal(UiColors.Surface, hovered.Background);
        }

        [Fact]
        public void ResolveSize_ScalesMonotonicallyFromSmToLg()
        {
            UiSizeMetrics sm = UiStyleResolver.ResolveSize(UiSize.Sm);
            UiSizeMetrics md = UiStyleResolver.ResolveSize(UiSize.Md);
            UiSizeMetrics lg = UiStyleResolver.ResolveSize(UiSize.Lg);

            Assert.True(sm.Height < md.Height && md.Height < lg.Height);
            Assert.True(sm.PadX < md.PadX && md.PadX < lg.PadX);
            Assert.True(sm.TextScale < md.TextScale && md.TextScale < lg.TextScale);
            Assert.True(sm.KeySize < md.KeySize && md.KeySize < lg.KeySize);
        }

        [Fact]
        public void Motion_EaseOutCubicAndSlideInOffsetStayWithinBounds()
        {
            Assert.Equal(0f, UiMotion.EaseOutCubic(-0.5f));
            Assert.Equal(0f, UiMotion.EaseOutCubic(0f));
            Assert.Equal(1f, UiMotion.EaseOutCubic(1f));
            Assert.Equal(1f, UiMotion.EaseOutCubic(1.5f));
            Assert.True(UiMotion.EaseOutCubic(0.5f) > 0.5f);

            Assert.Equal(-24f, UiMotion.SlideInOffset(0f, 24f));
            Assert.Equal(0f, UiMotion.SlideInOffset(1f, 24f));
        }

        [Fact]
        public void Motion_StaggerProgressRespectsRowDelayAndDuration()
        {
            Assert.Equal(0f, UiMotion.StaggerProgress(elapsedMs: 20, index: 2, staggerMs: 22, durationMs: 140));
            float mid = UiMotion.StaggerProgress(elapsedMs: 114, index: 2, staggerMs: 22, durationMs: 140);
            Assert.InRange(mid, 0.49f, 0.51f);
            Assert.Equal(1f, UiMotion.StaggerProgress(elapsedMs: 300, index: 2, staggerMs: 22, durationMs: 140));
            Assert.Equal(1f, UiMotion.StaggerProgress(elapsedMs: 0, index: 0, staggerMs: 0, durationMs: 0));
        }
    }
}
