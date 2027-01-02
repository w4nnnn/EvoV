using System.Collections.Generic;
using EvoV.Inventory;
using EvoV.Overlay;
using Xunit;

namespace EvoV.Tests.Overlay
{
    public sealed class OverlayShopSnapshotTests
    {
        [Fact]
        public void BuildRetailShopStateJson_IncludesOffersStockAndPharmacyFlag()
        {
            var inv = new InventoryData();
            var shop = new OverlayRetailShopDescriptor
            {
                StoreId = "mlo_pharmacy_downtown",
                Title = "Apotek Pop's Pills",
                IsPharmacy = true,
                Notice = "Pembelian berhasil",
                NoticeIsError = false,
                Offers = new List<OverlayRetailShopOffer>
                {
                    new OverlayRetailShopOffer
                    {
                        ItemName = "medkit",
                        Label = "Medkit",
                        Category = "MEDICAL",
                        Icon = "medkit",
                        Price = 180,
                        WeightGrams = 900f,
                        MaxPerPurchase = 10,
                        Effects = "HP +75",
                        Stock = 14,
                        Capacity = 25
                    }
                }
            };

            string json = OverlayShopSnapshot.BuildRetailShopStateJson(inv, cash: 2500, bank: 9800, shop);

            Assert.Contains("\"type\":\"inventory_state\"", json);
            Assert.Contains("\"interactiveOpen\":true", json);
            Assert.Contains("\"cash\":2500", json);
            Assert.Contains("\"bank\":9800", json);
            Assert.Contains("\"shop\":{", json);
            Assert.Contains("\"isPharmacy\":true", json);
            Assert.Contains("\"itemName\":\"medkit\"", json);
            Assert.Contains("\"stock\":14", json);
            Assert.Contains("\"capacity\":25", json);
            Assert.DoesNotContain("\"container\":{", json);
        }

        [Fact]
        public void BuildFishingShopStateJson_IncludesFishBaitsAndUpgrades()
        {
            var inv = new InventoryData();
            var fishingShop = new OverlayFishingShopDescriptor
            {
                BuyerName = "Black Market Fish Fence",
                IsIllegalFence = true,
                DirtyMoney = 4200,
                TotalFishCount = 3,
                TotalFishPayout = 1960,
                Fish = new List<OverlayFishingFishEntry>
                {
                    new OverlayFishingFishEntry
                    {
                        ItemName = "fish_tiger_shark",
                        Label = "Tiger Shark",
                        Icon = "fish_tiger_shark",
                        Tier = "Rare",
                        IsIllegal = true,
                        Quantity = 2,
                        UnitPrice = 700,
                        TrophyCount = 1,
                        TotalPayout = 1680
                    }
                },
                Baits = new List<OverlayFishingBaitEntry>
                {
                    new OverlayFishingBaitEntry
                    {
                        ItemName = "fishing_bait_chum",
                        Label = "Chum Lure",
                        Icon = "fishing_bait_chum",
                        UnitPrice = 85,
                        OwnedQuantity = 4,
                        DirtyOnly = true
                    }
                },
                Upgrades = new List<OverlayFishingUpgradeEntry>
                {
                    new OverlayFishingUpgradeEntry
                    {
                        Kind = "Rod",
                        DisplayName = "Joran",
                        CurrentLevel = 2,
                        ShopMaxLevel = 5,
                        DisplayMaxLevel = 5,
                        IsMax = false,
                        TierName = "Carbon Rod",
                        NextTierName = "Pro Carbon Rod",
                        Cost = 1200,
                        DirtyOnly = false
                    }
                }
            };

            string json = OverlayShopSnapshot.BuildFishingShopStateJson(inv, cash: 500, bank: 1000, fishingShop);

            Assert.Contains("\"type\":\"inventory_state\"", json);
            Assert.Contains("\"fishingShop\":{", json);
            Assert.Contains("\"isIllegalFence\":true", json);
            Assert.Contains("\"dirtyMoney\":4200", json);
            Assert.Contains("\"itemName\":\"fish_tiger_shark\"", json);
            Assert.Contains("\"itemName\":\"fishing_bait_chum\"", json);
            Assert.Contains("\"kind\":\"Rod\"", json);
            Assert.DoesNotContain("\"container\":{", json);
        }

        [Fact]
        public void BuildCashierShiftStateJson_SerializesCheckoutAndReportModes()
        {
            var inv = new InventoryData();
            var checkout = new OverlayCashierShiftDescriptor
            {
                Mode = "checkout",
                StoreName = "24/7 Supermarket",
                IsNightShift = true,
                NightBonus = 15,
                WagesEarned = 120,
                TipsEarned = 18,
                CustomersServed = 4,
                CurrentStreak = 3,
                Notice = "Barang 21+!",
                NoticeIsPositive = false,
                Order = new OverlayCashierOrderDescriptor
                {
                    Step = "id_verification",
                    PaymentMethod = "cash",
                    ActiveTotalPrice = 35,
                    CashTendered = 50,
                    ActiveExpectedChange = 15,
                    CashDrawerDenominations = new[] { 50, 20, 10, 5, 1 },
                    Items = new List<OverlayCashierCartItemEntry>
                    {
                        new OverlayCashierCartItemEntry
                        {
                            ItemName = "painkillers",
                            Label = "Obat",
                            Icon = "painkillers",
                            Quantity = 1,
                            Subtotal = 35,
                            Barcode = "89910001",
                            IsAgeRestricted = true,
                            IsScanned = true
                        }
                    },
                    CashBills = new List<OverlayCashierCashBillEntry>
                    {
                        new OverlayCashierCashBillEntry { Value = 50, SerialNumber = "SA-1234", IsCounterfeit = true }
                    },
                    IdCard = new OverlayCashierIdCardEntry
                    {
                        FullName = "Marcus",
                        SerialNumber = "SA-88",
                        DobDisplay = "14/08/2003",
                        ExpiryDisplay = "14/08/2029",
                        CurrentYear = 2027
                    }
                }
            };

            string checkoutJson = OverlayShopSnapshot.BuildCashierShiftStateJson(inv, cash: 400, bank: 1200, checkout);
            Assert.Contains("\"type\":\"inventory_state\"", checkoutJson);
            Assert.Contains("\"cashierShift\":{\"mode\":\"checkout\"", checkoutJson);
            Assert.Contains("\"step\":\"id_verification\"", checkoutJson);
            Assert.Contains("\"isAgeRestricted\":true", checkoutJson);
            Assert.Contains("\"isCounterfeit\":true", checkoutJson);
            Assert.Contains("\"fullName\":\"Marcus\"", checkoutJson);
            Assert.Contains("\"report\":null", checkoutJson);

            var report = new OverlayCashierShiftDescriptor
            {
                Mode = "report",
                StoreName = "24/7 Supermarket",
                Report = new OverlayCashierReportDescriptor
                {
                    StoreName = "24/7 Supermarket",
                    EndReasonLabel = "Shift selesai",
                    Grade = "S",
                    CustomersServed = 6,
                    AccurateCount = 6,
                    AccuracyPercent = 100,
                    BestStreak = 6,
                    DurationDisplay = "04m 10d",
                    WagesEarned = 180,
                    WageDestination = "Maze Bank",
                    TipsEarned = 22,
                    TippedCustomersCount = 3,
                    TipDestination = "Tunai",
                    TotalEarned = 202,
                    IdChecksCorrect = 2,
                    CounterfeitsCaught = 1
                }
            };

            string reportJson = OverlayShopSnapshot.BuildCashierShiftStateJson(inv, cash: 400, bank: 1200, report);
            Assert.Contains("\"mode\":\"report\"", reportJson);
            Assert.Contains("\"grade\":\"S\"", reportJson);
            Assert.Contains("\"totalEarned\":202", reportJson);
            Assert.Contains("\"order\":null", reportJson);
        }
    }
}
