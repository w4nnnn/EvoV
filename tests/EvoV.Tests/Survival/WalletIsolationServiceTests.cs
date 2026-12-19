using System;
using System.IO;
using EvoV.Core;
using EvoV.Inventory;
using EvoV.Persistence;
using EvoV.Survival;
using Xunit;

namespace EvoV.Tests.Survival
{
    public class WalletIsolationServiceTests
    {
        private static string NewTempPath()
        {
            return Path.Combine(Path.GetTempPath(), $"evov-test-{Guid.NewGuid():N}.json");
        }

        [Fact]
        public void RecoverPendingBackup_RestoresStatsAndDeletesBackupFile()
        {
            string path = NewTempPath();
            try
            {
                var backupStore = new StoryCashBackupStore(path, null);
                backupStore.Save(new StoryCashBackup
                {
                    MichaelCash = 1000,
                    FranklinCash = 2000,
                    TrevorCash = 3000,
                    ActiveSlotIndex = 0,
                    IsActive = true
                });

                var stats = new DictionaryStatStore();
                var service = new WalletIsolationService(backupStore, null, stats: stats);

                service.RecoverPendingBackupIfPresent();

                Assert.Equal(1000, stats.SetValues[0]);
                Assert.Equal(2000, stats.SetValues[1]);
                Assert.Equal(3000, stats.SetValues[2]);
                Assert.Null(backupStore.Load()); // backup deleted after recovery
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void RecoverPendingBackup_DoesNothingWithoutPendingBackup()
        {
            string path = NewTempPath();
            try
            {
                var stats = new DictionaryStatStore();
                var service = new WalletIsolationService(new StoryCashBackupStore(path, null), null, stats: stats);

                service.RecoverPendingBackupIfPresent();

                Assert.Equal(0, stats.Writes);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void CreditPickupCash_SuppressesEchoedStatDeltaWithinWindow()
        {
            string path = NewTempPath();
            try
            {
                var backupStore = new StoryCashBackupStore(path, null);
                var stats = new DictionaryStatStore();
                var service = new WalletIsolationService(backupStore, null, stats: stats);
                var profile = CharacterProfile.CreateNewHardcore("slot-1", "Nomad", CharacterGender.Male, SpawnPresets.Default);

                service.EnterSandboxWallet(initialProfileCash: 0, storyModelHash: 0);

                // Direct pickup credit: game pays +25 through a stat write too, so the next
                // sync observes the same +25 as a stat delta within the echo window.
                Assert.True(service.CreditPickupCash(profile, 25, "test"));
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 25); // the game's stat echo
                bool echoed = service.SyncObservedCashDelta(profile);

                Assert.False(echoed);
                Assert.Equal(25, profile.Cash);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void EnterSandboxWallet_PushesInitialCashAndRestoresOnExit()
        {
            string path = NewTempPath();
            try
            {
                var backupStore = new StoryCashBackupStore(path, null);
                var stats = new DictionaryStatStore();
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 500); // Michael cash
                var service = new WalletIsolationService(backupStore, null, stats: stats);

                service.EnterSandboxWallet(initialProfileCash: 0, storyModelHash: 0);
                Assert.True(service.IsIsolated);
                Assert.Equal(0, stats.SetValues[0]); // sandbox cash pushed into SP0
                Assert.True(stats.SavesBlocked);
                service.ExitSandboxWallet();
                Assert.False(service.IsIsolated);
                Assert.Equal(500, stats.SetValues[0]); // story cash restored
                Assert.False(stats.SavesBlocked);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void CashBridge_PickupAndStatEcho_NeverDuplicatesInventoryCash()
        {
            string path = NewTempPath();
            try
            {
                var inv = new InventoryData();
                var cashDef = new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0 };
                var stats = new DictionaryStatStore();
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 0);
                var service = new WalletIsolationService(new StoryCashBackupStore(path, null), null, stats: stats);
                var profile = CharacterProfile.CreateNewHardcore("slot-1", "Nomad", CharacterGender.Male, SpawnPresets.Default);

                service.BindCashBridge(
                    () => inv.GetTotalAmount(ItemDef.NameCash),
                    (delta, _) => delta > 0
                        ? inv.CanAdd(cashDef, delta) && inv.AddItem(cashDef, delta)
                        : inv.TryRemoveAmount(ItemDef.NameCash, Math.Min(-delta, inv.GetTotalAmount(ItemDef.NameCash))));

                service.EnterSandboxWallet(initialProfileCash: 0, storyModelHash: 0);

                // Direct pickup credits +250 into inventory; native stat echoes +250 on the next tick.
                Assert.True(service.CreditPickupCash(profile, 250, "npc-pickup"));
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 500); // simulates native +250 on top of pushed 250
                bool echoed = service.SyncObservedCashDelta(profile);

                Assert.False(echoed);
                Assert.Equal(250, inv.GetTotalAmount(ItemDef.NameCash));
                Assert.Equal(250, profile.Cash);
                Assert.Equal(250, stats.SetValues[0]);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void CashBridge_DropAndNativeSpend_StayInSyncWithoutDuplication()
        {
            string path = NewTempPath();
            try
            {
                var inv = new InventoryData();
                var cashDef = new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0 };
                var stats = new DictionaryStatStore();
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 0);
                var service = new WalletIsolationService(new StoryCashBackupStore(path, null), null, stats: stats);
                var profile = CharacterProfile.CreateNewHardcore("slot-1", "Nomad", CharacterGender.Male, SpawnPresets.Default);

                service.BindCashBridge(
                    () => inv.GetTotalAmount(ItemDef.NameCash),
                    (delta, _) => delta > 0
                        ? inv.CanAdd(cashDef, delta) && inv.AddItem(cashDef, delta)
                        : inv.TryRemoveAmount(ItemDef.NameCash, Math.Min(-delta, inv.GetTotalAmount(ItemDef.NameCash))));

                inv.AddItem(cashDef, 500);
                inv.SplitStack(0, 200); // slot 0 = 300, slot 1 = 200
                service.EnterSandboxWallet(initialProfileCash: 500, storyModelHash: 0);

                // Drop slot 1 ($200) and mirror baseline immediately.
                inv.RemoveFromSlot(1, 200);
                profile.Cash = inv.GetTotalAmount(ItemDef.NameCash);
                service.PushProfileCash(profile.Cash);

                // Next tick must not echo dropped cash back.
                Assert.False(service.SyncObservedCashDelta(profile));
                Assert.Equal(300, inv.GetTotalAmount(ItemDef.NameCash));

                // Vanilla shop spend of -$120 observed via native stat deducts from inventory cash.
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 180);
                Assert.True(service.SyncObservedCashDelta(profile));
                Assert.Equal(180, inv.GetTotalAmount(ItemDef.NameCash));
                Assert.Equal(180, profile.Cash);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void CashBridge_FullInventoryRejectsPickup_WithoutDesyncingBaseline()
        {
            string path = NewTempPath();
            try
            {
                var inv = new InventoryData();
                var cashDef = new ItemDef { Name = ItemDef.NameCash, Label = "Cash", WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0 };
                var pistol = new ItemDef { Name = "pistol", Label = "Pistol", WeightGrams = 0f, Type = ItemDef.TypeWeapon, Unique = true, MaxStack = 1 };
                for (int i = 0; i < InventoryData.MaxSlots; i++)
                {
                    inv.AddItem(pistol, 1);
                }

                var stats = new DictionaryStatStore();
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 0);
                var service = new WalletIsolationService(new StoryCashBackupStore(path, null), null, stats: stats);
                var profile = CharacterProfile.CreateNewHardcore("slot-1", "Nomad", CharacterGender.Male, SpawnPresets.Default);

                service.BindCashBridge(
                    () => inv.GetTotalAmount(ItemDef.NameCash),
                    (delta, _) => delta > 0
                        ? inv.CanAdd(cashDef, delta) && inv.AddItem(cashDef, delta)
                        : inv.TryRemoveAmount(ItemDef.NameCash, Math.Min(-delta, inv.GetTotalAmount(ItemDef.NameCash))));

                service.EnterSandboxWallet(initialProfileCash: 0, storyModelHash: 0);

                Assert.False(service.CreditPickupCash(profile, 100, "npc-pickup"));
                Assert.Equal(0, inv.GetTotalAmount(ItemDef.NameCash));
                Assert.Equal(0, profile.Cash);
                Assert.Equal(0, stats.SetValues[0]);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void HardcoreDeathPenalty_WipesCashDirtyMoneyAndWeapons_PreservesConsumables()
        {
            var inv = new InventoryData();
            var cashDef = new ItemDef { Name = ItemDef.NameCash, WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0 };
            var dirtyDef = new ItemDef { Name = ItemDef.NameDirtyMoney, WeightGrams = 0f, Type = ItemDef.TypeItem, MaxStack = 0 };
            var waterDef = new ItemDef { Name = "water", WeightGrams = 500f, Type = ItemDef.TypeConsumable, MaxStack = 0 };
            var pistolDef = new ItemDef { Name = "pistol", WeightGrams = 1100f, Type = ItemDef.TypeWeapon, Unique = true, MaxStack = 1 };

            inv.AddItem(cashDef, 2500);
            inv.AddItem(dirtyDef, 1000);
            inv.AddItem(waterDef, 3);
            inv.AddItem(pistolDef, 1);

            var profile = CharacterProfile.CreateNewHardcore("slot-1", "Nomad", CharacterGender.Male, SpawnPresets.Default);
            profile.Cash = 2500;

            DeathPenaltyCalculator.ApplyHardcorePenalty(profile, HospitalLocations.Default, inv);

            Assert.Equal(0, profile.Cash);
            Assert.Equal(0, inv.GetTotalAmount(ItemDef.NameCash));
            Assert.Equal(0, inv.GetTotalAmount(ItemDef.NameDirtyMoney));
            Assert.Single(inv.Items, x => x.DefName == "water" && x.Amount == 3);
        }
    }
}
