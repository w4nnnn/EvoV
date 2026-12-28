using System;
using System.Collections.Generic;
using System.IO;
using EvoV.Banking;
using EvoV.Persistence;
using Xunit;

namespace EvoV.Tests.Banking
{
    public sealed class BankingSystemTests
    {
        [Fact]
        public void EvaluateDeposit_ValidatesAmountAndTransfersCashToBank()
        {
            AtmOperationResult ok = BankingService.EvaluateDeposit(2500, currentCash: 5000, currentBank: 1000);
            Assert.True(ok.Succeeded);
            Assert.Equal(2500, ok.Amount);
            Assert.Equal(2500, ok.NewCash);
            Assert.Equal(3500, ok.NewBank);

            AtmOperationResult insufficient = BankingService.EvaluateDeposit(6000, currentCash: 5000, currentBank: 1000);
            Assert.Equal(AtmOperationStatus.InsufficientCash, insufficient.Status);

            AtmOperationResult invalid = BankingService.EvaluateDeposit(0, currentCash: 5000, currentBank: 1000);
            Assert.Equal(AtmOperationStatus.InvalidAmount, invalid.Status);

            AtmOperationResult overflow = BankingService.EvaluateDeposit(100, currentCash: 500, currentBank: int.MaxValue);
            Assert.Equal(AtmOperationStatus.BankOverflow, overflow.Status);
        }

        [Fact]
        public void EvaluateWithdraw_ValidatesAmountAndTransfersBankToCash()
        {
            AtmOperationResult ok = BankingService.EvaluateWithdraw(4000, currentCash: 500, currentBank: 10000);
            Assert.True(ok.Succeeded);
            Assert.Equal(4000, ok.Amount);
            Assert.Equal(4500, ok.NewCash);
            Assert.Equal(6000, ok.NewBank);

            AtmOperationResult insufficient = BankingService.EvaluateWithdraw(15000, currentCash: 500, currentBank: 10000);
            Assert.Equal(AtmOperationStatus.InsufficientBankBalance, insufficient.Status);

            AtmOperationResult negative = BankingService.EvaluateWithdraw(-100, currentCash: 500, currentBank: 10000);
            Assert.Equal(AtmOperationStatus.InvalidAmount, negative.Status);
        }

        [Fact]
        public void LaunderCatalog_HasThreeDistinctTiersAndProximityLookup()
        {
            Assert.Equal(3, LaunderSpotCatalog.All.Count);

            LaunderSpotSpec mirrorPark = LaunderSpotCatalog.FindById(LaunderSpotCatalog.MirrorParkLaundromatId);
            LaunderSpotSpec laMesa = LaunderSpotCatalog.FindById(LaunderSpotCatalog.LaMesaWarehouseId);
            LaunderSpotSpec paleto = LaunderSpotCatalog.FindById(LaunderSpotCatalog.PaletoBackroomId);

            Assert.NotNull(mirrorPark);
            Assert.NotNull(laMesa);
            Assert.NotNull(paleto);

            // Farther spots offer lower broker fees in exchange for higher minimums.
            Assert.True(mirrorPark.FeeRate > laMesa.FeeRate);
            Assert.True(laMesa.FeeRate > paleto.FeeRate);
            Assert.True(mirrorPark.MinAmount < laMesa.MinAmount);
            Assert.True(laMesa.MinAmount < paleto.MinAmount);

            LaunderSpotSpec near = LaunderSpotCatalog.FindNearestWithin(mirrorPark.X + 0.5f, mirrorPark.Y - 0.5f, mirrorPark.Z);
            Assert.Equal(mirrorPark.Id, near?.Id);
            Assert.Null(LaunderSpotCatalog.FindNearestWithin(0f, 0f, 0f));
        }

        [Fact]
        public void LaunderBatch_SubmitEnforcesLimitsAndCompletesOnTick()
        {
            var service = new BankingService();
            LaunderSpotSpec mirrorPark = LaunderSpotCatalog.FindById(LaunderSpotCatalog.MirrorParkLaundromatId);
            LaunderSpotSpec laMesa = LaunderSpotCatalog.FindById(LaunderSpotCatalog.LaMesaWarehouseId);

            // Below minimum rejected
            LaunderSubmitResult tooSmall = service.TrySubmitLaunderBatch(laMesa, 1000, availableDirtyMoney: 10000);
            Assert.Equal(LaunderSubmitStatus.BelowMinimumAmount, tooSmall.Status);

            // Insufficient dirty money rejected
            LaunderSubmitResult notEnough = service.TrySubmitLaunderBatch(mirrorPark, 5000, availableDirtyMoney: 2000);
            Assert.Equal(LaunderSubmitStatus.InsufficientDirtyMoney, notEnough.Status);

            // Valid submit at 20% fee: 10,000 -> 2,000 fee + 8,000 net
            LaunderSubmitResult ok1 = service.TrySubmitLaunderBatch(mirrorPark, 10000, availableDirtyMoney: 50000);
            Assert.True(ok1.Succeeded);
            Assert.Equal(2000, ok1.FeeAmount);
            Assert.Equal(8000, ok1.NetAmount);
            Assert.Single(service.ActiveBatches);
            Assert.Equal(8000, service.GetTotalPendingNetAmount());

            // Fill up to max active batches (3), 4th rejected
            Assert.True(service.TrySubmitLaunderBatch(mirrorPark, 1000, 50000).Succeeded);
            Assert.True(service.TrySubmitLaunderBatch(mirrorPark, 1000, 50000).Succeeded);
            LaunderSubmitResult capped = service.TrySubmitLaunderBatch(mirrorPark, 1000, 50000);
            Assert.Equal(LaunderSubmitStatus.MaxActiveBatchesReached, capped.Status);

            // Advance half duration -> none completed yet
            Assert.Null(service.Tick(mirrorPark.DurationMs / 2));
            Assert.Equal(3, service.ActiveBatches.Count);

            // Advance remaining duration -> all 3 complete and are removed
            List<LaunderBatchRecord> completed = service.Tick(mirrorPark.DurationMs);
            Assert.NotNull(completed);
            Assert.Equal(3, completed.Count);
            Assert.Empty(service.ActiveBatches);
        }

        [Fact]
        public void LaunderIntroSms_TriggersOnceWhenThresholdReached()
        {
            var service = new BankingService();
            Assert.False(service.TryMarkLaunderIntroSmsSent(BankingService.LaunderIntroMinDirtyMoney - 1));
            Assert.True(service.TryMarkLaunderIntroSmsSent(BankingService.LaunderIntroMinDirtyMoney));
            Assert.False(service.TryMarkLaunderIntroSmsSent(50000));
            Assert.True(service.HasReceivedLaunderIntroSms);
        }

        [Fact]
        public void BankingStore_PersistsAndRestoresBatchesRoundTrip()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "evov_banking_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new BankingStore(tempDir);
                var service = new BankingService();
                LaunderSpotSpec paleto = LaunderSpotCatalog.FindById(LaunderSpotCatalog.PaletoBackroomId);

                Assert.True(service.TryMarkLaunderIntroSmsSent(12000));
                Assert.True(service.TrySubmitLaunderBatch(paleto, 10000, 20000).Succeeded);
                service.Tick(60000L);

                store.Save("nomad", service.Export());

                var reloaded = new BankingService();
                reloaded.Load(store.Load("nomad"));

                Assert.True(reloaded.HasReceivedLaunderIntroSms);
                Assert.Single(reloaded.ActiveBatches);
                Assert.Equal(8800, reloaded.ActiveBatches[0].NetAmount);
                Assert.Equal(paleto.DurationMs - 60000L, reloaded.ActiveBatches[0].RemainingMs);

                store.Delete("nomad");
                Assert.False(File.Exists(store.GetPath("nomad")));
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
        public void LaunderBatch_TickMarksDirtyAndReloadPreventsDuplicateBatchIds()
        {
            var service = new BankingService();
            LaunderSpotSpec mirrorPark = LaunderSpotCatalog.FindById(LaunderSpotCatalog.MirrorParkLaundromatId);
            LaunderSpotSpec paleto = LaunderSpotCatalog.FindById(LaunderSpotCatalog.PaletoBackroomId);

            LaunderSubmitResult first = service.TrySubmitLaunderBatch(mirrorPark, 2000, availableDirtyMoney: 50000);
            LaunderSubmitResult second = service.TrySubmitLaunderBatch(paleto, 10000, availableDirtyMoney: 50000);
            Assert.True(first.Succeeded);
            Assert.True(second.Succeeded);
            Assert.Equal("LND-1", first.Batch.BatchId);
            Assert.Equal("LND-2", second.Batch.BatchId);

            // Simulate post-submit save clearing dirty flag, then partial countdown tick
            service.ClearDirty();
            Assert.False(service.IsDirty);
            Assert.Null(service.Tick(5000L));
            Assert.True(service.IsDirty);

            // Finish LND-1 while LND-2 (longer Paleto duration) remains active
            List<LaunderBatchRecord> done = service.Tick(mirrorPark.DurationMs);
            Assert.NotNull(done);
            Assert.Single(done);
            Assert.Equal("LND-1", done[0].BatchId);
            Assert.Single(service.ActiveBatches);
            Assert.Equal("LND-2", service.ActiveBatches[0].BatchId);

            // Reload and submit a new batch -> must receive LND-3, never colliding with LND-2
            var reloaded = new BankingService();
            reloaded.Load(service.Export());
            LaunderSubmitResult third = reloaded.TrySubmitLaunderBatch(mirrorPark, 2000, availableDirtyMoney: 50000);
            Assert.True(third.Succeeded);
            Assert.Equal("LND-3", third.Batch.BatchId);
            Assert.NotEqual(reloaded.ActiveBatches[0].BatchId, third.Batch.BatchId);
        }
    }
}
