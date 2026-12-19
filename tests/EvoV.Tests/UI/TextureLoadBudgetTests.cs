using System;
using System.Collections.Generic;
using EvoV.UI;
using Xunit;

namespace EvoV.Tests.UI
{
    public class TextureLoadBudgetTests
    {
        [Fact]
        public void TryConsumeSlot_AllowsUpToMaxCreatesInSingleFrame()
        {
            var budget = new TextureLoadBudget(3);

            Assert.True(budget.TryConsumeSlot(100));
            Assert.True(budget.TryConsumeSlot(100));
            Assert.True(budget.TryConsumeSlot(100));
            Assert.False(budget.TryConsumeSlot(100));
            Assert.False(budget.TryConsumeSlot(100));
            Assert.Equal(3, budget.CreatedThisFrame);
        }

        [Fact]
        public void TryConsumeSlot_ResetsBudgetOnFrameAdvance()
        {
            var budget = new TextureLoadBudget(3);

            Assert.True(budget.TryConsumeSlot(100));
            Assert.True(budget.TryConsumeSlot(100));
            Assert.True(budget.TryConsumeSlot(100));
            Assert.False(budget.TryConsumeSlot(100));

            Assert.True(budget.TryConsumeSlot(101));
            Assert.Equal(1, budget.CreatedThisFrame);
            Assert.True(budget.TryConsumeSlot(101));
            Assert.True(budget.TryConsumeSlot(101));
            Assert.False(budget.TryConsumeSlot(101));
        }

        [Fact]
        public void TryConsumeSlot_BypassThrottleAlwaysSucceedsEvenWhenBudgetExhausted()
        {
            var budget = new TextureLoadBudget(3);

            Assert.True(budget.TryConsumeSlot(42));
            Assert.True(budget.TryConsumeSlot(42));
            Assert.True(budget.TryConsumeSlot(42));
            Assert.False(budget.TryConsumeSlot(42));

            Assert.True(budget.TryConsumeSlot(42, bypassThrottle: true));
            Assert.False(budget.TryConsumeSlot(42));
            Assert.Equal(3, budget.CreatedThisFrame);
        }

        [Fact]
        public void TryConsumeSlot_BypassThrottleDoesNotConsumeNormalQuota()
        {
            var budget = new TextureLoadBudget(3);

            Assert.True(budget.TryConsumeSlot(55, bypassThrottle: true));
            Assert.Equal(0, budget.CreatedThisFrame);
            Assert.True(budget.TryConsumeSlot(55));
            Assert.True(budget.TryConsumeSlot(55));
            Assert.True(budget.TryConsumeSlot(55));
            Assert.False(budget.TryConsumeSlot(55));
        }

        [Fact]
        public void TryConsumeSlot_SpreadsUncachedIconsAcrossFramesWithoutCachingSkippedAsNull()
        {
            var budget = new TextureLoadBudget(3);
            var cache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var paths = new[]
            {
                @"C:\icons\a.png",
                @"C:\icons\b.png",
                @"C:\icons\c.png",
                @"C:\icons\d.png",
                @"C:\icons\e.png",
                @"C:\icons\f.png",
                @"C:\icons\g.png",
                @"C:\icons\h.png",
                @"C:\icons\i.png",
                @"C:\icons\j.png",
            };

            int loadedPerFrame(int frame)
            {
                int created = 0;
                for (int i = 0; i < paths.Length; i++)
                {
                    string path = paths[i];
                    if (cache.ContainsKey(path))
                    {
                        continue;
                    }

                    if (!budget.TryConsumeSlot(frame))
                    {
                        continue;
                    }

                    cache[path] = "sprite:" + path;
                    created++;
                }

                return created;
            }

            Assert.Equal(3, loadedPerFrame(1));
            Assert.Equal(3, loadedPerFrame(2));
            Assert.Equal(3, loadedPerFrame(3));
            Assert.Equal(1, loadedPerFrame(4));
            Assert.Equal(0, loadedPerFrame(5));
            Assert.Equal(paths.Length, cache.Count);
            Assert.True(cache.ContainsKey(@"c:\ICONS\A.PNG"));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public void Constructor_ClampsNonPositiveBudgetToOne(int requested)
        {
            var budget = new TextureLoadBudget(requested);

            Assert.Equal(1, budget.MaxCreatesPerFrame);
            Assert.True(budget.TryConsumeSlot(1));
            Assert.False(budget.TryConsumeSlot(1));
        }

        [Fact]
        public void Reset_ClearsCurrentFrameUsage()
        {
            var budget = new TextureLoadBudget(2);

            Assert.True(budget.TryConsumeSlot(7));
            Assert.True(budget.TryConsumeSlot(7));
            Assert.False(budget.TryConsumeSlot(7));

            budget.Reset();

            Assert.Equal(0, budget.CreatedThisFrame);
            Assert.True(budget.TryConsumeSlot(7));
            Assert.True(budget.TryConsumeSlot(7));
            Assert.False(budget.TryConsumeSlot(7));
        }
    }
}
