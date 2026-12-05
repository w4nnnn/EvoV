using System;
using EvoV.Core;
using Xunit;

namespace EvoV.Tests.Core
{
    public class TickSchedulerTests
    {
        private sealed class FakeModule : IEvoVModule
        {
            public string Name { get; set; }
            public int IntervalMs { get; set; }
            public int UpdateCount { get; private set; }
            public int EnterCount { get; private set; }
            public int ExitCount { get; private set; }
            public bool ThrowOnUpdate { get; set; }
            public bool ThrowOnEnter { get; set; }
            public bool ThrowOnExit { get; set; }
            public bool Entered => EnterCount > 0;
            public bool Exited => ExitCount > 0;
            public long LastNowMs { get; private set; } = -1;

            public void OnSandboxEnter()
            {
                if (ThrowOnEnter) throw new InvalidOperationException("enter boom");
                EnterCount++;
            }

            public void OnSandboxExit()
            {
                if (ThrowOnExit) throw new InvalidOperationException("exit boom");
                ExitCount++;
            }

            public void Update(long nowMs)
            {
                if (ThrowOnUpdate) throw new InvalidOperationException("boom");
                UpdateCount++;
                LastNowMs = nowMs;
            }
        }

        [Fact]
        public void Tick_RespectsModuleIntervalsAndIsolatesExceptions()
        {
            string erroredModule = null;
            var scheduler = new TickScheduler((name, _) => erroredModule = name);
            var fast = new FakeModule { Name = "fast", IntervalMs = 0 };
            var slow = new FakeModule { Name = "slow", IntervalMs = 500 };
            var broken = new FakeModule { Name = "broken", IntervalMs = 0, ThrowOnUpdate = true };

            scheduler.Register(broken);
            scheduler.Register(fast);
            scheduler.Register(slow);
            scheduler.NotifySandboxEnter();

            scheduler.Tick(1000);
            scheduler.Tick(1200);
            scheduler.Tick(1500);

            Assert.True(fast.Entered && slow.Entered);
            Assert.Equal("broken", erroredModule);
            Assert.Equal(3, fast.UpdateCount);
            Assert.Equal(2, slow.UpdateCount);
            Assert.Contains(scheduler.GetDiagnostics(), d => d.Name == "broken" && d.ErrorCount == 3 && d.LastError.Contains("boom"));
        }

        [Fact]
        public void Tick_RunsFirstTickAtZeroAndResetsIntervalOnSandboxEnter()
        {
            var scheduler = new TickScheduler();
            var slow = new FakeModule { Name = "slow", IntervalMs = 500 };
            scheduler.Register(slow);

            scheduler.NotifySandboxEnter();
            scheduler.Tick(0);
            scheduler.Tick(250);
            Assert.Equal(1, slow.UpdateCount);

            scheduler.NotifySandboxExit();
            scheduler.NotifySandboxEnter();
            scheduler.Tick(300);
            Assert.Equal(2, slow.UpdateCount);
            Assert.Equal(300, slow.LastNowMs);
        }

        [Fact]
        public void LifecycleNotifications_IsolateExceptionsAndContinueToOtherModules()
        {
            int errorCallbackCount = 0;
            var scheduler = new TickScheduler((_, __) => errorCallbackCount++);
            var brokenLifecycle = new FakeModule { Name = "brokenLifecycle", ThrowOnEnter = true, ThrowOnExit = true };
            var healthy = new FakeModule { Name = "healthy" };

            scheduler.Register(brokenLifecycle);
            scheduler.Register(healthy);

            scheduler.NotifySandboxEnter();
            scheduler.NotifySandboxExit();

            Assert.Equal(1, healthy.EnterCount);
            Assert.Equal(1, healthy.ExitCount);
            Assert.Equal(2, errorCallbackCount);
            Assert.Contains(scheduler.GetDiagnostics(), d => d.Name == "brokenLifecycle" && d.ErrorCount == 2 && d.LastError.Contains("exit boom"));
        }

        [Fact]
        public void Register_NullModuleThrowsArgumentNullException()
        {
            var scheduler = new TickScheduler();
            Assert.Throws<ArgumentNullException>(() => scheduler.Register(null));
        }

        [Fact]
        public void GetDiagnostics_TracksLastDurationMsForExecutedModules()
        {
            var scheduler = new TickScheduler();
            var module = new FakeModule { Name = "timed", IntervalMs = 0 };
            scheduler.Register(module);

            scheduler.Tick(100);

            var diag = Assert.Single(scheduler.GetDiagnostics());
            Assert.Equal("timed", diag.Name);
            Assert.Equal(0, diag.ErrorCount);
            Assert.True(diag.LastDurationMs >= 0);
        }

        [Fact]
        public void StorySnapshot_CapturesAndClearsState()
        {
            var snap = new StorySnapshot();
            Assert.False(snap.IsCaptured);
            snap.Capture(12345, 10f, 20f, 30f, 90f, 200, 50);
            Assert.True(snap.IsCaptured);
            Assert.Equal(12345, snap.ModelHash);
            Assert.Equal(10f, snap.X);
            Assert.Equal(20f, snap.Y);
            Assert.Equal(30f, snap.Z);
            Assert.Equal(90f, snap.Heading);
            Assert.Equal(200, snap.Health);
            Assert.Equal(50, snap.Armor);

            snap.Clear();
            Assert.False(snap.IsCaptured);
            Assert.Equal(0, snap.ModelHash);
            Assert.Equal(0f, snap.X);
            Assert.Equal(0f, snap.Y);
            Assert.Equal(0f, snap.Z);
            Assert.Equal(0f, snap.Heading);
            Assert.Equal(0, snap.Health);
            Assert.Equal(0, snap.Armor);
        }
    }
}
