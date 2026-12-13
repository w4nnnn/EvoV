using System;
using System.Collections.Generic;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public class CarryLoadTrackerTests
    {
        [Fact]
        public void EmptyTracker_IsLoaded_AndNeverExpiredWithoutBegin()
        {
            var tracker = new CarryLoadTracker();
            Assert.True(tracker.AllLoaded);
            Assert.False(tracker.HasExpired(long.MaxValue));
            Assert.Empty(tracker.GetUnloadedDicts());
        }

        [Fact]
        public void Begin_TracksEachRequestedDictionaryOnce()
        {
            var tracker = new CarryLoadTracker();
            tracker.Begin(1000, 2000, new[] { "a", "b", "a", null, "" });

            Assert.False(tracker.AllLoaded);
            Assert.Equal(
                new[] { "a", "b" },
                tracker.GetUnloadedDicts());
        }

        [Fact]
        public void AllLoaded_RequiresEveryDictionary()
        {
            var tracker = new CarryLoadTracker();
            tracker.Begin(1000, 2000, new[] { "a", "b" });

            tracker.MarkLoaded("a");
            Assert.False(tracker.AllLoaded);

            tracker.MarkLoaded("b");
            Assert.True(tracker.AllLoaded);
        }

        [Theory]
        [InlineData(2999, false)]
        [InlineData(3000, true)]
        [InlineData(3001, true)]
        public void HasExpired_UsesBoundedDeadline(long nowMs, bool expected)
        {
            var tracker = new CarryLoadTracker();
            tracker.Begin(1000, 2000, new[] { "a" });

            Assert.Equal(expected, tracker.HasExpired(nowMs));
        }

        [Fact]
        public void Reset_ClearsTrackingState()
        {
            var tracker = new CarryLoadTracker();
            tracker.Begin(1000, 2000, new[] { "a" });
            tracker.Reset();

            Assert.True(tracker.AllLoaded);
            Assert.Empty(tracker.GetUnloadedDicts());
            Assert.False(tracker.IsLoaded("a"));
        }

        [Fact]
        public void GetUnloadedDicts_SkipsLoadedEntries()
        {
            var tracker = new CarryLoadTracker();
            tracker.Begin(0, 100, new[] { "carrier", "carried" });
            tracker.MarkLoaded("carried");

            Assert.Equal(
                new[] { "carrier" },
                tracker.GetUnloadedDicts());
        }
    }
}
