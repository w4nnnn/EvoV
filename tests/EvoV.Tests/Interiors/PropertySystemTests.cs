using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Interiors;
using EvoV.Persistence;
using EvoV.Phone;
using Xunit;

namespace EvoV.Tests.Interiors
{
    public class PropertySystemTests
    {
        [Fact]
        public void InteriorCatalog_All22ManagedProperties_HaveValidPricingAccessAndTieredStashes()
        {
            IReadOnlyList<InteriorSpec> managed = InteriorCatalog.GetManagedProperties();
            Assert.Equal(22, managed.Count);

            int motelCount = 0;
            int lowCount = 0;
            int medCount = 0;
            int highCount = 0;
            int stiltCount = 0;
            int dlcPentCount = 0;
            int officeCount = 0;
            int casinoCount = 0;

            foreach (InteriorSpec spec in managed)
            {
                Assert.True(spec.IsManagedProperty);
                Assert.True(spec.HasStash, $"Managed property '{spec.Id}' must have a valid stash position.");
                Assert.True(spec.StashMaxSlots >= 20, $"Managed property '{spec.Id}' stash slots too small.");
                Assert.True(spec.StashMaxWeightKg >= 50f, $"Managed property '{spec.Id}' stash weight too small.");

                switch (spec.PropertyTier)
                {
                    case PropertyTier.Motel:
                        motelCount++;
                        Assert.Equal(PropertyAccessMode.RentOnly, spec.PropertyAccessMode);
                        Assert.True(spec.CanRent && !spec.CanBuy);
                        Assert.Equal(500, spec.RentPrice);
                        Assert.Equal(3, spec.RentDurationInGameDays);
                        Assert.Equal(20, spec.StashMaxSlots);
                        Assert.Equal(50f, spec.StashMaxWeightKg);
                        break;

                    case PropertyTier.LowEnd:
                        lowCount++;
                        Assert.Equal(PropertyAccessMode.RentOrBuy, spec.PropertyAccessMode);
                        Assert.True(spec.CanRent && spec.CanBuy);
                        Assert.Equal(1200, spec.RentPrice);
                        Assert.Equal(7, spec.RentDurationInGameDays);
                        Assert.Equal(25000, spec.BuyPrice);
                        Assert.Equal(60, spec.StashMaxSlots);
                        Assert.Equal(200f, spec.StashMaxWeightKg);
                        break;

                    case PropertyTier.MediumEnd:
                        medCount++;
                        Assert.Equal(PropertyAccessMode.RentOrBuy, spec.PropertyAccessMode);
                        Assert.True(spec.CanRent && spec.CanBuy);
                        Assert.Equal(3000, spec.RentPrice);
                        Assert.Equal(7, spec.RentDurationInGameDays);
                        Assert.Equal(75000, spec.BuyPrice);
                        Assert.Equal(90, spec.StashMaxSlots);
                        Assert.Equal(350f, spec.StashMaxWeightKg);
                        break;

                    case PropertyTier.HighEndClassic:
                        highCount++;
                        Assert.Equal(PropertyAccessMode.BuyOnly, spec.PropertyAccessMode);
                        Assert.True(!spec.CanRent && spec.CanBuy);
                        Assert.Equal(220000, spec.BuyPrice);
                        Assert.Equal(120, spec.StashMaxSlots);
                        Assert.Equal(500f, spec.StashMaxWeightKg);
                        break;

                    case PropertyTier.StiltHouse:
                        stiltCount++;
                        Assert.Equal(PropertyAccessMode.BuyOnly, spec.PropertyAccessMode);
                        Assert.Equal(300000, spec.BuyPrice);
                        Assert.Equal(130, spec.StashMaxSlots);
                        Assert.Equal(550f, spec.StashMaxWeightKg);
                        break;

                    case PropertyTier.DlcPenthouse:
                        dlcPentCount++;
                        Assert.Equal(PropertyAccessMode.BuyOnly, spec.PropertyAccessMode);
                        Assert.Equal(450000, spec.BuyPrice);
                        Assert.Equal(160, spec.StashMaxSlots);
                        Assert.Equal(700f, spec.StashMaxWeightKg);
                        break;

                    case PropertyTier.ExecutiveOffice:
                        officeCount++;
                        Assert.Equal(PropertyAccessMode.BuyOnly, spec.PropertyAccessMode);
                        Assert.Equal(550000, spec.BuyPrice);
                        Assert.Equal(100, spec.StashMaxSlots);
                        Assert.Equal(450f, spec.StashMaxWeightKg);
                        break;

                    case PropertyTier.CasinoPenthouse:
                        casinoCount++;
                        Assert.Equal(PropertyAccessMode.BuyOnly, spec.PropertyAccessMode);
                        Assert.Equal(950000, spec.BuyPrice);
                        Assert.Equal(200, spec.StashMaxSlots);
                        Assert.Equal(1000f, spec.StashMaxWeightKg);
                        break;

                    default:
                        Assert.Fail($"Unexpected tier for '{spec.Id}': {spec.PropertyTier}");
                        break;
                }
            }

            Assert.Equal(1, motelCount);
            Assert.Equal(4, lowCount);
            Assert.Equal(4, medCount);
            Assert.Equal(5, highCount);
            Assert.Equal(2, stiltCount);
            Assert.Equal(3, dlcPentCount);
            Assert.Equal(2, officeCount);
            Assert.Equal(1, casinoCount);
        }

        [Fact]
        public void PropertyService_DefaultLocked_ViewingLifecycleAndDirectBuyUpgrade()
        {
            var service = new PropertyService();
            InteriorSpec lowApt = InteriorCatalog.FindById(InteriorCatalog.LowEndApartmentId);
            InteriorSpec highApt = InteriorCatalog.FindById(InteriorCatalog.HighEndEclipseTowersApt31Id);

            // Default state: all properties locked
            Assert.Equal(PropertyAccessStatus.Locked, service.GetAccessStatus(lowApt.Id));
            Assert.Equal(PropertyAccessStatus.Locked, service.GetAccessStatus(highApt.Id));

            // Start Viewing ("Cek Tempat")
            Assert.True(service.StartViewing(lowApt, out _));
            Assert.Equal(PropertyAccessStatus.Viewing, service.GetAccessStatus(lowApt.Id));
            Assert.Equal(PropertyAccessStatus.Locked, service.GetAccessStatus(highApt.Id));

            // Switching Viewing to another property locks the first one automatically
            Assert.True(service.StartViewing(highApt, out _));
            Assert.Equal(PropertyAccessStatus.Locked, service.GetAccessStatus(lowApt.Id));
            Assert.Equal(PropertyAccessStatus.Viewing, service.GetAccessStatus(highApt.Id));

            // Exiting without buying cancels Viewing and re-locks
            Assert.True(service.CancelViewing(highApt.Id));
            Assert.Equal(PropertyAccessStatus.Locked, service.GetAccessStatus(highApt.Id));

            // Start Viewing again and Buy directly while viewing -> transitions to Owned and clears viewing
            Assert.True(service.StartViewing(lowApt, out _));
            Assert.True(service.TryBuy(lowApt, availableCash: 5000, availableBank: 20000, out int cashDed, out int bankDed, out _));
            Assert.Equal(20000, bankDed);
            Assert.Equal(5000, cashDed);
            Assert.Equal(PropertyAccessStatus.Owned, service.GetAccessStatus(lowApt.Id));
            Assert.Null(service.ActiveViewingInteriorId);
            Assert.Equal(1, service.GetOwnedCount());
        }

        [Fact]
        public void PropertyService_RentalLifecycle_25Percent_10Percent_RemindersAndOptionCExpiry()
        {
            var service = new PropertyService();
            InteriorSpec motel = InteriorCatalog.FindById(InteriorCatalog.MotelHarmonyId);

            // Motel is RentOnly -> Buy must fail
            Assert.False(service.TryBuy(motel, availableCash: 100000, availableBank: 100000, out _, out _, out _));

            // Rent motel for 3 in-game days
            Assert.True(service.TryRentOrExtend(motel, availableCash: 0, availableBank: 500, out int cashDed, out int bankDed, out _));
            Assert.Equal(0, cashDed);
            Assert.Equal(500, bankDed);
            Assert.Equal(PropertyAccessStatus.Rented, service.GetAccessStatus(motel.Id));
            Assert.Equal(1, service.GetRentedCount());

            long totalMs = 3L * PropertyLabels.InGameDayRealMs;
            var events = new List<PropertyTickEvent>();

            // Advance 70% (30% remaining) -> no reminder yet
            service.AdvanceActivePlayTime((long)(totalMs * 0.70), InteriorCatalog.All, events);
            Assert.Empty(events);
            Assert.Equal(PropertyAccessStatus.Rented, service.GetAccessStatus(motel.Id));

            // Advance another 10% (20% remaining <= 25%) -> Reminder25 fires once
            service.AdvanceActivePlayTime((long)(totalMs * 0.10), InteriorCatalog.All, events);
            Assert.Single(events);
            Assert.Equal(PropertyEventKind.Reminder25, events[0].Kind);
            Assert.Equal(motel.Id, events[0].InteriorId);

            // Advance 2% more (18% remaining) -> no duplicate Reminder25
            events.Clear();
            service.AdvanceActivePlayTime((long)(totalMs * 0.02), InteriorCatalog.All, events);
            Assert.Empty(events);

            // Advance 10% more (8% remaining <= 10%) -> Reminder10 fires once
            service.AdvanceActivePlayTime((long)(totalMs * 0.10), InteriorCatalog.All, events);
            Assert.Single(events);
            Assert.Equal(PropertyEventKind.Reminder10, events[0].Kind);

            // Advance remaining 10% -> Option C ExpiredConfiscated fires and property reverts to Locked
            events.Clear();
            service.AdvanceActivePlayTime((long)(totalMs * 0.10), InteriorCatalog.All, events);
            Assert.Single(events);
            Assert.Equal(PropertyEventKind.ExpiredConfiscated, events[0].Kind);
            Assert.Equal(PropertyAccessStatus.Locked, service.GetAccessStatus(motel.Id));
            Assert.Equal(0, service.GetRentedCount());
        }

        [Fact]
        public void PropertyService_ExtendResetsReminders_AndUpgradeRentToOwnedPreservesRecord()
        {
            var service = new PropertyService();
            InteriorSpec medApt = InteriorCatalog.FindById(InteriorCatalog.MediumEndHangmanAve4Id);

            Assert.True(service.TryRentOrExtend(medApt, availableCash: 3000, availableBank: 0, out _, out _, out _));
            long initialMs = 7L * PropertyLabels.InGameDayRealMs;

            // Trigger 25% reminder
            var events = new List<PropertyTickEvent>();
            service.AdvanceActivePlayTime((long)(initialMs * 0.80), InteriorCatalog.All, events);
            Assert.Single(events);
            Assert.Equal(PropertyEventKind.Reminder25, events[0].Kind);

            // Extend rental -> adds +7 days and resets reminder flags
            Assert.True(service.TryRentOrExtend(medApt, availableCash: 0, availableBank: 3000, out _, out _, out _));
            PropertyRecord rec = service.GetRecord(medApt.Id);
            Assert.NotNull(rec);
            Assert.False(rec.SentWarning25);
            Assert.False(rec.SentWarning10);
            Assert.True(rec.RemainingRentMs > initialMs);

            // Upgrade active rental to Owned
            Assert.True(service.TryBuy(medApt, availableCash: 0, availableBank: 75000, out _, out _, out _));
            Assert.Equal(PropertyAccessStatus.Owned, service.GetAccessStatus(medApt.Id));

            // Advancing huge time never expires an Owned property
            events.Clear();
            service.AdvanceActivePlayTime(initialMs * 10L, InteriorCatalog.All, events);
            Assert.Empty(events);
            Assert.Equal(PropertyAccessStatus.Owned, service.GetAccessStatus(medApt.Id));
        }

        [Fact]
        public void PropertyStore_PersistsAndReloadsRoundTrip_AndProfileStashesRemoveWorks()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_prop_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var store = new PropertyStore(tempDir);
                var service = new PropertyService();
                InteriorSpec motel = InteriorCatalog.FindById(InteriorCatalog.MotelHarmonyId);
                InteriorSpec high = InteriorCatalog.FindById(InteriorCatalog.HighEndEclipseTowersApt31Id);

                Assert.True(service.TryRentOrExtend(motel, availableCash: 500, availableBank: 0, out _, out _, out _));
                Assert.True(service.TryBuy(high, availableCash: 0, availableBank: 220000, out _, out _, out _));

                store.Save("slot_prop_01", service.ExportSaveData());

                var reloaded = new PropertyService();
                reloaded.Load(store.Load("slot_prop_01"));
                Assert.Equal(PropertyAccessStatus.Rented, reloaded.GetAccessStatus(motel.Id));
                Assert.Equal(PropertyAccessStatus.Owned, reloaded.GetAccessStatus(high.Id));

                // Verify ProfileStashesData.RemoveStash for Option C confiscation
                var stashes = new ProfileStashesData();
                stashes.GetOrCreate(motel.Id, 20, 50f);
                Assert.Single(stashes.Stashes);
                Assert.True(stashes.RemoveStash(motel.Id));
                Assert.Empty(stashes.Stashes);
                Assert.False(stashes.RemoveStash(motel.Id));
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
        public void PhoneState_Dynasty8Navigation_OpensListDetailAndEmitsPropertyActions()
        {
            var state = new PhoneState();
            state.Open(1000);

            // Navigate Down from Messages (0) to Dynasty 8 (3)
            state.NavigateDown();
            Assert.Equal((int)PhoneAppId.Property, state.HomeSelectedIndex);

            // Enter Dynasty 8 property list directly
            PhoneActionResult openList = state.Activate();
            Assert.Equal(PhoneActionKind.UiClick, openList.Kind);
            Assert.Equal(PhoneScreen.PropertyList, state.CurrentScreen);

            // Scroll down once and open detail
            state.NavigateDown();
            Assert.Equal(1, state.PropertySelectedIndex);
            PhoneActionResult openDetail = state.Activate();
            Assert.Equal(PhoneActionKind.UiClick, openDetail.Kind);
            Assert.Equal(PhoneScreen.PropertyDetail, state.CurrentScreen);
            Assert.False(string.IsNullOrWhiteSpace(state.OpenPropertyId));

            // Button 0 -> Viewing / GPS
            PhoneActionResult actView = state.Activate();
            Assert.Equal(PhoneActionKind.PropertyViewOrWaypoint, actView.Kind);
            Assert.Equal(state.OpenPropertyId, actView.PropertyId);

            // Button 1 -> Rent / Extend
            state.NavigateDown();
            PhoneActionResult actRent = state.Activate();
            Assert.Equal(PhoneActionKind.PropertyRentOrExtend, actRent.Kind);

            // Button 2 -> Buy
            state.NavigateDown();
            PhoneActionResult actBuy = state.Activate();
            Assert.Equal(PhoneActionKind.PropertyBuy, actBuy.Kind);

            // Back -> PropertyList -> Home
            Assert.Equal(PhoneActionKind.UiClick, state.GoBack(2000).Kind);
            Assert.Equal(PhoneScreen.PropertyList, state.CurrentScreen);
            Assert.Equal(PhoneActionKind.UiClick, state.GoBack(2100).Kind);
            Assert.Equal(PhoneScreen.Home, state.CurrentScreen);
        }
    }
}
