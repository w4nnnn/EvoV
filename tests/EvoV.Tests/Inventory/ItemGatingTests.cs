using System;
using System.IO;
using EvoV.AI;
using EvoV.Inventory;
using EvoV.Phone;
using EvoV.Shops;
using Xunit;

namespace EvoV.Tests.Inventory
{
    public sealed class ItemGatingTests
    {
        [Fact]
        public void ItemDefCatalog_IncludesRopeAndConvenienceShopSellsRopeNotLockpick()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_item_gating_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var catalog = new ItemDefCatalog(tempDir);
                catalog.Load();

                Assert.True(catalog.TryGet("rope", out ItemDef rope));
                Assert.Equal("Tali", rope.Label);
                Assert.Equal("rope", rope.IconName);

                var convenienceOffers = ShopCatalog.OffersForBrand(ShopBrand.Store247);
                Assert.Contains(convenienceOffers, o => o.ItemName == "rope");
                Assert.Contains(convenienceOffers, o => o.ItemName == "phone");
                Assert.DoesNotContain(convenienceOffers, o => o.ItemName == "lockpick");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        }

        [Fact]
        public void NpcRestrainSpec_SelectRestraintItem_PrefersHandcuffsThenRopeThenNull()
        {
            Assert.Equal("handcuffs", NpcRestrainSpec.SelectRestraintItem(handcuffsCount: 1, ropeCount: 2));
            Assert.Equal("rope", NpcRestrainSpec.SelectRestraintItem(handcuffsCount: 0, ropeCount: 1));
            Assert.Null(NpcRestrainSpec.SelectRestraintItem(handcuffsCount: 0, ropeCount: 0));
            Assert.Equal("Borgol", NpcRestrainSpec.FormatRestraintItemLabel("handcuffs"));
            Assert.Equal("Tali", NpcRestrainSpec.FormatRestraintItemLabel("rope"));
        }

        [Fact]
        public void PhoneService_WithoutPhoneItem_MutesNotificationAndTone()
        {
            bool hasPhone = false;
            int tonesPlayed = 0;
            var state = new PhoneState();
            var service = new PhoneService(
                state,
                clockProvider: () => "12:00",
                nowMsProvider: () => 5000L,
                onPlayTone: _ => tonesPlayed++,
                hasPhoneProvider: () => hasPhone);

            Assert.False(service.HasPhone);
            service.PushMessage("Kontak", "Halo bro!");
            Assert.Equal(0, tonesPlayed);
            Assert.Null(state.GetActiveBanner(5100L));

            hasPhone = true;
            Assert.True(service.HasPhone);
            service.PushMessage("Kontak", "Pesan kedua!");
            Assert.Equal(1, tonesPlayed);
            Assert.NotNull(state.GetActiveBanner(5100L));
        }

        [Fact]
        public void ActiveRobberySession_ShouldBreakLockpickOnFailure_RespectsThresholds()
        {
            Assert.True(ActiveRobberySession.ShouldBreakLockpickOnFailure(0.10, timedOut: false));
            Assert.False(ActiveRobberySession.ShouldBreakLockpickOnFailure(0.85, timedOut: false));
            Assert.True(ActiveRobberySession.ShouldBreakLockpickOnFailure(0.25, timedOut: true));
            Assert.False(ActiveRobberySession.ShouldBreakLockpickOnFailure(0.60, timedOut: true));
        }
    }
}
