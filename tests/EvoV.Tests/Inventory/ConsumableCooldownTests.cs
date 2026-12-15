using System;
using EvoV.Inventory;
using Xunit;

namespace EvoV.Tests.Inventory
{
    public class ConsumableCooldownTests
    {
        private static long Ticks(int ms) => new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).Ticks;

        [Fact]
        public void FirstUse_IsAllowed()
        {
            var cd = new ConsumableCooldown(1000);

            Assert.True(cd.TryBegin(Ticks(0)));
        }

        [Fact]
        public void SecondUse_WithinWindow_IsBlocked()
        {
            var cd = new ConsumableCooldown(1000);
            Assert.True(cd.TryBegin(Ticks(0)));

            Assert.False(cd.TryBegin(Ticks(500)));
            Assert.False(cd.TryBegin(Ticks(999)));
        }

        [Fact]
        public void Use_AfterWindowElapsed_IsAllowed()
        {
            var cd = new ConsumableCooldown(1000);
            Assert.True(cd.TryBegin(Ticks(0)));

            Assert.True(cd.TryBegin(Ticks(1000)));
        }

        [Fact]
        public void BlockedUse_DoesNotRestartCooldown()
        {
            var cd = new ConsumableCooldown(1000);
            Assert.True(cd.TryBegin(Ticks(0)));
            Assert.False(cd.TryBegin(Ticks(100)));

            // The blocked attempt must not extend the window; the original expiry holds.
            Assert.True(cd.TryBegin(Ticks(1000)));
            Assert.False(cd.TryBegin(Ticks(1500)));
        }

        [Fact]
        public void RemainingMs_DecreasesAndReachesZero()
        {
            var cd = new ConsumableCooldown(1000);
            cd.Reset(Ticks(0));

            Assert.Equal(1000, cd.RemainingMs(Ticks(0)));
            Assert.Equal(500, cd.RemainingMs(Ticks(500)));
            Assert.Equal(0, cd.RemainingMs(Ticks(1000)));
        }

        [Fact]
        public void NegativeCooldown_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ConsumableCooldown(-1));
        }
    }
}
