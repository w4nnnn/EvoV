using System;
using System.IO;
using EvoV.Core;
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
    }
}
