using System;
using System.IO;
using EvoV.Minigames;
using EvoV.Shops;
using Xunit;

namespace EvoV.Tests.Minigames
{
    public sealed class MinigameTests
    {
        [Fact]
        public void CircleClick_LockpickGrantsWiderSweetSpotSlowerSpeedAndFewerHits()
        {
            var standard = new CircleClickMinigameState();
            standard.Start(hasLockpick: false, rng: new Random(7), fixedZoneCenterDeg: 180f);

            var lockpick = new CircleClickMinigameState();
            lockpick.Start(hasLockpick: true, rng: new Random(7), fixedZoneCenterDeg: 180f);

            Assert.Equal(MinigameStatus.Active, standard.Status);
            Assert.Equal(MinigameStatus.Active, lockpick.Status);
            Assert.True(lockpick.ZoneWidthDeg > standard.ZoneWidthDeg);
            Assert.True(lockpick.AngularSpeedDegPerSec < standard.AngularSpeedDegPerSec);
            Assert.True(lockpick.RequiredHits < standard.RequiredHits);
            Assert.True(lockpick.MaxMistakes > standard.MaxMistakes);
        }

        [Fact]
        public void CircleClick_FullCompletionReversesDirectionAndSucceeds()
        {
            var game = new CircleClickMinigameState();
            game.Start(hasLockpick: true, timeLimitMs: 20000, rng: new Random(12), fixedZoneCenterDeg: 90f, startCursorDeg: 90f);

            Assert.True(game.IsCursorInSweetSpot());
            Assert.Equal(1, game.Direction);

            // Hit 1 -> direction flips to -1, speed ramps up.
            float speedBefore = game.AngularSpeedDegPerSec;
            Assert.Equal(CircleClickHitResult.StageHit, game.TryHit(nextFixedZoneCenterDeg: 270f));
            Assert.Equal(1, game.CompletedHits);
            Assert.Equal(-1, game.Direction);
            Assert.True(game.AngularSpeedDegPerSec > speedBefore);

            // Step until cursor enters zone at 270 deg.
            for (int i = 0; i < 400 && !game.IsCursorInSweetSpot(); i++)
            {
                game.Step(20);
            }

            Assert.True(game.IsCursorInSweetSpot());
            Assert.Equal(CircleClickHitResult.StageHit, game.TryHit(nextFixedZoneCenterDeg: 45f));
            Assert.Equal(2, game.CompletedHits);
            Assert.Equal(1, game.Direction);

            // Step until cursor enters zone 3 at 45 deg.
            for (int i = 0; i < 400 && !game.IsCursorInSweetSpot(); i++)
            {
                game.Step(20);
            }

            Assert.True(game.IsCursorInSweetSpot());
            Assert.Equal(CircleClickHitResult.StageHit, game.TryHit(nextFixedZoneCenterDeg: 210f));
            Assert.Equal(3, game.CompletedHits);
            Assert.Equal(-1, game.Direction);

            // Step until cursor enters final zone 4 at 210 deg.
            for (int i = 0; i < 400 && !game.IsCursorInSweetSpot(); i++)
            {
                game.Step(20);
            }

            Assert.True(game.IsCursorInSweetSpot());
            Assert.Equal(CircleClickHitResult.Completed, game.TryHit());
            Assert.Equal(MinigameStatus.Succeeded, game.Status);
        }

        [Fact]
        public void CircleClick_MissesFailAtMaxMistakesAndTimeoutExpires()
        {
            var game = new CircleClickMinigameState();
            game.Start(hasLockpick: false, timeLimitMs: 20000, fixedZoneCenterDeg: 180f, startCursorDeg: 0f);
            Assert.False(game.IsCursorInSweetSpot());

            Assert.Equal(CircleClickHitResult.Miss, game.TryHit());
            Assert.Equal(1, game.MistakeCount);
            Assert.Equal(MinigameStatus.Active, game.Status);

            Assert.Equal(CircleClickHitResult.Failed, game.TryHit());
            Assert.Equal(MinigameStatus.Failed, game.Status);

            // Timeout path.
            game.Start(hasLockpick: true, timeLimitMs: 1000, fixedZoneCenterDeg: 180f, startCursorDeg: 0f);
            Assert.True(game.Step(1000));
            Assert.Equal(MinigameStatus.FailedTimeout, game.Status);

            // Cancel path.
            game.Start(hasLockpick: true, timeLimitMs: 5000, fixedZoneCenterDeg: 180f, startCursorDeg: 0f);
            game.Cancel();
            Assert.Equal(MinigameStatus.Cancelled, game.Status);
        }

        [Fact]
        public void CircleClick_TrailingGraceAllowsLateClickImmediatelyAfterExitAndExpiresAfterWindow()
        {
            // Default zone is 24 deg (+/-12 deg around 90 => [78, 102]).
            Assert.Equal(24f, CircleClickMinigameState.DefaultZoneWidthDeg);
            Assert.Equal(24, MinigameFeedbackMath.SelectArcAssetSpan(CircleClickMinigameState.DefaultZoneWidthDeg));
            Assert.Equal(18f, CircleClickMinigameState.SpeedRampPerHitDegPerSec);

            var game = new CircleClickMinigameState();
            // Place cursor near trailing edge (101 deg) moving clockwise at 235 deg/sec.
            game.Start(hasLockpick: false, timeLimitMs: 18000, fixedZoneCenterDeg: 90f, startCursorDeg: 101f);
            Assert.True(game.IsCursorInSweetSpot());

            // One 16ms tick moves cursor ~3.76 deg to ~104.76 deg (just outside 102 deg),
            // but still within the 65ms trailing coyote-time grace window.
            game.Step(16);
            Assert.False(game.IsCursorInSweetSpot());
            Assert.True(game.CanRegisterHit());
            Assert.Equal(CircleClickHitResult.StageHit, game.TryHit(nextFixedZoneCenterDeg: 270f));
            Assert.Equal(1, game.CompletedHits);
            // Grace must reset immediately after a stage hit so the new zone doesn't inherit it.
            Assert.False(game.CanRegisterHit());

            // Verify grace expires cleanly once time exceeds TrailingGraceMs.
            game.Start(hasLockpick: false, timeLimitMs: 18000, fixedZoneCenterDeg: 90f, startCursorDeg: 101f);
            game.Step(16);
            Assert.True(game.CanRegisterHit());
            game.Step(CircleClickMinigameState.TrailingGraceMs);
            Assert.False(game.CanRegisterHit());
            Assert.Equal(CircleClickHitResult.Miss, game.TryHit());
        }

        [Fact]
        public void SafeDial_EmitsDialClickAndSweetSpotEntryEventsAndUnlocksAllPins()
        {
            var dial = new SafeDialMinigameState();
            dial.Start(pinCount: 3, timeLimitMs: 40000, fixedTargets: new[] { 12, 48, 82 });

            Assert.Equal(MinigameStatus.Active, dial.Status);
            Assert.Equal(3, dial.PinCount);
            Assert.True(dial.ExpectsClockwise);

            // Miss at 0 (target 12) applies 4000ms time penalty.
            Assert.Equal(SafeDialLockResult.Miss, dial.TryLockCurrentPin());
            Assert.Equal(1, dial.MissCount);
            Assert.Equal(36000, dial.TimeRemainingMs);

            bool sawClick = false;
            bool sawSweetSpotEntry = false;

            for (int pin = 0; pin < 3; pin++)
            {
                for (int step = 0; step < 400 && !dial.IsInSweetSpot(); step++)
                {
                    SafeDialStepEvents ev = dial.Step(40, turnInput: 1f, fineControl: false);
                    if (ev.DialClicked) sawClick = true;
                    if (ev.EnteredSweetSpot) sawSweetSpotEntry = true;
                }

                Assert.True(dial.IsInSweetSpot());
                Assert.True(dial.GetProximity01() > 0.8f);
                SafeDialLockResult res = dial.TryLockCurrentPin();
                Assert.Equal(pin == 2 ? SafeDialLockResult.SafeUnlocked : SafeDialLockResult.PinUnlocked, res);
            }

            Assert.True(sawClick);
            Assert.True(sawSweetSpotEntry);
            Assert.Equal(MinigameStatus.Succeeded, dial.Status);
        }

        [Fact]
        public void SafeDial_FineControlTurnsSlowerAndTimeoutSetsFailedTimeout()
        {
            var normal = new SafeDialMinigameState();
            normal.Start(pinCount: 3, timeLimitMs: 10000, fixedTargets: new[] { 30, 60, 90 });
            normal.Step(500, turnInput: 1f, fineControl: false);

            var fine = new SafeDialMinigameState();
            fine.Start(pinCount: 3, timeLimitMs: 10000, fixedTargets: new[] { 30, 60, 90 });
            fine.Step(500, turnInput: 1f, fineControl: true);

            Assert.True(fine.CurrentDial < normal.CurrentDial);
            Assert.Equal(fine.CurrentDial * SafeDialMinigameState.DegreesPerDialUnit, fine.DialAngleDeg, 3);

            SafeDialStepEvents timeoutEv = fine.Step(10000, turnInput: 0f, fineControl: false);
            Assert.True(timeoutEv.TimedOut);
            Assert.Equal(MinigameStatus.FailedTimeout, fine.Status);
        }

        [Fact]
        public void MinigameFeedbackMath_ShakePulseArcSelectionAndAssetsResolveCleanly()
        {
            Assert.Equal(10f, MinigameFeedbackMath.CircularAngleDistance(355f, 5f), 3);
            Assert.Equal(180f, MinigameFeedbackMath.CircularAngleDistance(0f, 180f), 3);

            // Far from sweet spot -> zero shake, neutral pulse.
            MinigameFeedbackMath.ComputeShakeOffset(0f, false, 0f, 100, out float dxFar, out float dyFar);
            Assert.Equal(0f, dxFar);
            Assert.Equal(0f, dyFar);
            Assert.Equal(1f, MinigameFeedbackMath.ComputePulseScale(0f, false, 100), 3);

            // Near/inside sweet spot -> non-zero shake and pulse > 1.
            MinigameFeedbackMath.ComputeShakeOffset(1f, true, 0f, 15, out float dxNear, out float dyNear);
            Assert.True(Math.Abs(dxNear) > 0f || Math.Abs(dyNear) > 0f);
            Assert.True(MinigameFeedbackMath.ComputePulseScale(1f, true, 110) >= 1f);

            // Arc asset selection covers all widths cleanly.
            Assert.Equal(15, MinigameFeedbackMath.SelectArcAssetSpan(14f));
            Assert.Equal(24, MinigameFeedbackMath.SelectArcAssetSpan(CircleClickMinigameState.DefaultZoneWidthDeg));
            Assert.Equal(34, MinigameFeedbackMath.SelectArcAssetSpan(CircleClickMinigameState.LockpickZoneWidthDeg));
            Assert.Equal(48, MinigameFeedbackMath.SelectArcAssetSpan(48f));

            string resolved = MinigameAssets.ResolveAssetPath("/tmp/evov", MinigameAssets.RingDisc);
            Assert.EndsWith(Path.Combine("minigames", "assets", "ring_disc.png"), resolved);
        }

        [Fact]
        public void ActiveRobberySession_CompleteRegisterLootMarksLootedAndTriggersAlarm()
        {
            ShopLocation store = ShopCatalog.DefaultLocations[0];
            var session = new ActiveRobberySession(store, startedAtMs: 0);

            Assert.True(session.CompleteRegisterLoot());
            Assert.True(session.RegisterLooted);
            Assert.Equal(1f, session.RegisterProgress, 3);
            Assert.True(session.AlarmTriggered);
            Assert.True(session.ConsumeAlarmTrigger());
            // Idempotent second call returns false.
            Assert.False(session.CompleteRegisterLoot());
        }
    }
}
