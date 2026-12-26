using EvoV.Shops;
using EvoV.UI;
using Xunit;

namespace EvoV.Tests.UI
{
    public class EvoVToastTests
    {
        [Theory]
        [InlineData("~g~EvoV: Entered Sandbox as Nomad.", EvoVToastTone.Success, "EVOV", "Entered Sandbox as Nomad.", "OK")]
        [InlineData("~g~EvoV: Target dropped $250.", EvoVToastTone.Success, "EVOV", "Target dropped $250.", "$250")]
        [InlineData("~g~Dynasty 8: Refund +$850 diterima.", EvoVToastTone.Success, "DYNASTY 8", "Refund +$850 diterima.", "+$850")]
        [InlineData("~r~Kelaparan!~s~ Segera makan.", EvoVToastTone.Danger, "BAHAYA", "Kelaparan! Segera makan.", "ALERT")]
        [InlineData("~y~EvoV: Tas penuh — tidak muat.", EvoVToastTone.Warning, "EVOV", "Tas penuh - tidak muat.", "WARN")]
        [InlineData("~o~Perut mulai lapar.~s~ Cari makanan.", EvoVToastTone.Warning, "PERINGATAN", "Perut mulai lapar. Cari makanan.", "WARN")]
        [InlineData("~b~EvoV: Returned to Story Mode.", EvoVToastTone.Info, "EVOV", "Returned to Story Mode.", "INFO")]
        [InlineData("~p~EvoV Mobile: Waypoint ditandai.", EvoVToastTone.Accent, "EVOV MOBILE", "Waypoint ditandai.", "NEW")]
        public void Parser_ExtractsStructuredTitleBodyBadgeAndTone(
            string raw,
            EvoVToastTone expectedTone,
            string expectedTitle,
            string expectedBody,
            string expectedBadge)
        {
            EvoVToastParser.ParseStructured(
                raw,
                out EvoVToastTone tone,
                out string title,
                out string body,
                out string badge);

            Assert.Equal(expectedTone, tone);
            Assert.Equal(expectedTitle, title);
            Assert.Equal(expectedBody, body);
            Assert.Equal(expectedBadge, badge);
        }

        [Fact]
        public void Feed_MaintainsNewestFirstAndCapsAtMaxThreeVisible()
        {
            var feed = new EvoVToastFeed();
            feed.Post("~g~EvoV: One", false, 1000);
            feed.Post("~b~EvoV: Two", false, 1100);
            feed.Post("~y~EvoV: Three", false, 1200);
            feed.Post("~r~EvoV: Four", true, 1300);

            Assert.Equal(3, EvoVToastFeed.MaxVisibleToasts);
            Assert.Equal(EvoVToastFeed.MaxVisibleToasts, feed.Entries.Count);
            Assert.Equal("Four", feed.Entries[0].Message);
            Assert.Equal("Three", feed.Entries[1].Message);
            Assert.Equal("Two", feed.Entries[2].Message);
        }

        [Fact]
        public void Feed_DeduplicatesIdenticalActiveMessageAndRefreshesExpiry()
        {
            var feed = new EvoVToastFeed();
            feed.Post("~y~EvoV: Tas penuh.", false, 1000);
            feed.Post("~g~EvoV: Berhasil.", false, 1500);
            feed.Post("~y~EvoV: Tas penuh.", true, 2000);

            Assert.Equal(2, feed.Entries.Count);
            Assert.Equal("EVOV", feed.Entries[0].Title);
            Assert.Equal("Tas penuh.", feed.Entries[0].Message);
            Assert.Equal(2000 + EvoVToastFeed.ImportantDurationMs, feed.Entries[0].ExpiresAtMs);
        }

        [Fact]
        public void Feed_PrunesExpiredEntriesAndComputesFadeAlpha()
        {
            var feed = new EvoVToastFeed();
            feed.Post("~g~EvoV: Short", false, 1000);
            feed.Post("~r~EvoV: Long", true, 1000);

            Assert.Equal(1f, feed.Entries[1].ComputeAlphaFactor(4000), 3);
            Assert.InRange(feed.Entries[1].ComputeAlphaFactor(5025), 0.4f, 0.6f);

            feed.PruneExpired(1000 + EvoVToastFeed.DefaultDurationMs);

            Assert.Single(feed.Entries);
            Assert.Equal("Long", feed.Entries[0].Message);
        }

        [Fact]
        public void Parser_DoesNotSplitColonInsideParentheses()
        {
            EvoVToastParser.ParseStructured(
                "~g~Dev Pintu DIBUKA (Hash: 1939954886)",
                out EvoVToastTone tone,
                out string title,
                out string body,
                out string badge);

            Assert.Equal(EvoVToastTone.Success, tone);
            Assert.Equal("BERHASIL", title);
            Assert.Equal("Dev Pintu DIBUKA (Hash: 1939954886)", body);
            Assert.Equal("OK", badge);
        }

        [Fact]
        public void ShopCatalog_ResolveDoorDisplayName_ReturnsHumanFriendlyDoorLabel()
        {
            string pharmacyStorageDoor = ShopCatalog.ResolveDoorDisplayName(
                1939954886,
                -660.2747f,
                -873.1987f,
                24.9254f);
            string unknownDoor = ShopCatalog.ResolveDoorDisplayName(
                999999,
                0f,
                0f,
                0f);

            Assert.Equal("Pintu Gudang", pharmacyStorageDoor);
            Assert.Equal("Pintu Terdekat", unknownDoor);
        }
    }
}
