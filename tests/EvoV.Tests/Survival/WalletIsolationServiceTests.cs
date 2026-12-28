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
        public void HardcoreDeathPenalty_WipesAllInventoryItemsCashAndWeapons()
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
            Assert.Empty(inv.Items);
        }

        [Fact]
        public void EnterSandboxWallet_UnreadStorySlots_AreNotOverwrittenOnPushOrRestore()
        {
            string path = NewTempPath();
            try
            {
                var backupStore = new StoryCashBackupStore(path, null);
                var stats = new DictionaryStatStore { FailReads = true };
                var service = new WalletIsolationService(backupStore, null, stats: stats);

                service.EnterSandboxWallet(initialProfileCash: 0, storyModelHash: 0);

                // Reads recover later: SP0 must still not be overwritten because it was never backed up.
                stats.FailReads = false;
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 77777);
                service.PushProfileCash(0);
                Assert.True(stats.TryGetInt(WalletIsolationMath.TrackedCashStats[0], out int duringSandbox));
                Assert.Equal(77777, duringSandbox);

                service.ExitSandboxWallet();
                Assert.True(stats.TryGetInt(WalletIsolationMath.TrackedCashStats[0], out int afterExit));
                Assert.Equal(77777, afterExit);
                Assert.False(stats.SetValues.ContainsKey(0));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void EnterAndExitSandboxWallet_BacksUpAndRestoresMp0WalletBalance()
        {
            string path = NewTempPath();
            try
            {
                var backupStore = new StoryCashBackupStore(path, null);
                var stats = new DictionaryStatStore();
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 500);
                stats.Set(WalletIsolationMath.TrackedCashStats[3], 12345);
                var service = new WalletIsolationService(backupStore, null, stats: stats);

                service.EnterSandboxWallet(initialProfileCash: 0, storyModelHash: 0);
                Assert.Equal(0, stats.SetValues[3]);

                service.ExitSandboxWallet();
                Assert.Equal(500, stats.SetValues[0]);
                Assert.Equal(12345, stats.SetValues[3]);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void ExitSandboxWallet_WhenNotIsolated_PreservesPendingBackupOnDisk()
        {
            string path = NewTempPath();
            try
            {
                var backupStore = new StoryCashBackupStore(path, null);
                backupStore.Save(new StoryCashBackup
                {
                    MichaelCash = 9999,
                    IsActive = true
                });

                var service = new WalletIsolationService(backupStore, null, stats: new DictionaryStatStore());
                service.ExitSandboxWallet();

                StoryCashBackup stillPresent = backupStore.Load();
                Assert.NotNull(stillPresent);
                Assert.Equal(9999, stillPresent.MichaelCash);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void PushProfileCash_ReadbackFailure_DoesNotSeedStaleStoryBaseline()
        {
            string path = NewTempPath();
            try
            {
                var backupStore = new StoryCashBackupStore(path, null);
                var stats = new FailReadbackAfterWriteStatStore();
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 50000);
                var service = new WalletIsolationService(backupStore, null, stats: stats);
                var profile = CharacterProfile.CreateNewHardcore("slot-1", "Nomad", CharacterGender.Male, SpawnPresets.Default);

                // First enter succeeds backup; fail readback during PushProfileCash.
                service.EnterSandboxWallet(initialProfileCash: 0, storyModelHash: 0);
                stats.FailNextRead = false;

                // Next poll sees SP0 = 0 (the pushed value): must calibrate baseline instead of emitting -$50,000 delta.
                Assert.False(service.SyncObservedCashDelta(profile));
                Assert.Equal(0, profile.Cash);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void BindCashBridge_WhenSuppressProfileCashMirrorTrue_DoesNotLeakDevCashIntoProfile()
        {
            string path = NewTempPath();
            try
            {
                var backupStore = new StoryCashBackupStore(path, null);
                var stats = new DictionaryStatStore();
                stats.Set(WalletIsolationMath.TrackedCashStats[0], 0);
                var service = new WalletIsolationService(backupStore, null, stats: stats);
                var profile = CharacterProfile.CreateNewHardcore("slot-dev", "Tester", CharacterGender.Male, SpawnPresets.Default);
                profile.Cash = 500;

                bool devModeActive = true;
                int bridgeCash = 999999;
                service.BindCashBridge(
                    getCash: () => bridgeCash,
                    applyDelta: (delta, _) => true,
                    suppressProfileCashMirror: () => devModeActive);

                service.EnterSandboxWallet(initialProfileCash: 500, storyModelHash: 0);
                service.PushProfileCash(bridgeCash);

                // Observed stat delta during Dev Mode must not overwrite profile.Cash with $999,999.
                stats.Set(WalletIsolationMath.TrackedCashStats[0], bridgeCash + 25);
                Assert.True(service.SyncObservedCashDelta(profile));
                Assert.Equal(500, profile.Cash);

                // Direct NPC pickup during Dev Mode must also keep real profile.Cash untouched.
                Assert.True(service.CreditPickupCash(profile, 40, "npc-pickup"));
                Assert.Equal(500, profile.Cash);

                // Turning Dev Mode off restores normal profile.Cash mirroring.
                devModeActive = false;
                bridgeCash = 560;
                service.PushProfileCash(bridgeCash);
                Assert.True(service.CreditPickupCash(profile, 60, "npc-pickup-normal"));
                Assert.Equal(560, profile.Cash);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private sealed class FailReadbackAfterWriteStatStore : IStatStore
        {
            private readonly DictionaryStatStore _inner = new DictionaryStatStore();
            public bool FailNextRead { get; set; }

            public void Set(uint statHash, int value) => _inner.Set(statHash, value);
            public void SetBlockSaves(bool toggle) => _inner.SetBlockSaves(toggle);
            public void SetPedMoneyCollectionEnabled(bool toggle) => _inner.SetPedMoneyCollectionEnabled(toggle);

            public bool TryGetInt(uint statHash, out int value)
            {
                if (FailNextRead)
                {
                    FailNextRead = false;
                    value = 0;
                    return false;
                }

                return _inner.TryGetInt(statHash, out value);
            }

            public bool SetInt(uint statHash, int value, bool save)
            {
                FailNextRead = true;
                return _inner.SetInt(statHash, value, save);
            }
        }
    }
}
