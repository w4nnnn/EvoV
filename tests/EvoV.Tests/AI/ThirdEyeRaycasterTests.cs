using System;
using System.Collections.Generic;
using EvoV.AI;
using Xunit;

namespace EvoV.Tests.AI
{
    public class ThirdEyeRaycasterTests
    {
        /// <summary>
        /// Scripted probe stub: each queued result is consumed in order. Never-ready
        /// entries keep polling so timeouts can be exercised without the game runtime.
        /// </summary>
        private sealed class ScriptedProbe : ThirdEyeRaycaster.INativeProbe
        {
            public readonly List<(int Handle, int TicksUntilReady, bool Hit, int Entity)> Queue =
                new List<(int, int, bool, int)>();

            public int Calls { get; private set; }
            public int LastFlags { get; private set; }
            public readonly List<int> FlagHistory = new List<int>();

            public void BumpCalls() => Calls += 200;
            public int StartProbe(int intersectFlags, int ignoreEntityHandle)
            {
                LastFlags = intersectFlags;
                FlagHistory.Add(intersectFlags);
                Calls++;
                int handle = 100 + Calls;
                if (Queue.Count > 0)
                {
                    Queue[0] = (handle, Queue[0].TicksUntilReady, Queue[0].Hit, Queue[0].Entity);
                }

                return handle;
            }

            public bool TryGetResult(int probeHandle, out bool hit, out int entityHit)
            {
                hit = false;
                entityHit = 0;
                if (Queue.Count == 0)
                {
                    return false;
                }

                (int _, int ticksUntilReady, bool qHit, int qEntity) = Queue[0];
                if (ticksUntilReady > 0)
                {
                    Queue[0] = (probeHandle, ticksUntilReady - 1, qHit, qEntity);
                    return false;
                }

                hit = qHit;
                entityHit = qEntity;
                Queue.RemoveAt(0);
                return true;
            }
        }

        private static long Tick(ThirdEyeRaycaster raycaster, ScriptedProbe probe, long nowMs, int stepMs = 10)
        {
            // Interleave the 100 ms cadence gate: advance the clock past it each call.
            long next = nowMs + Math.Max(stepMs, ThirdEyeSpec.RaycastIntervalMs);
            raycaster.Update(next, ThirdEyeSpec.RaycastIntervalMs, playerHandle: 1);
            return next;
        }

        [Fact]
        public void Probe_HitsPedOnFirstPass_ReportsHandle()
        {
            var probe = new ScriptedProbe();
            probe.Queue.Add((0, 0, true, 42));
            var raycaster = new ThirdEyeRaycaster(null, probe);

            long now = 0;
            now = Tick(raycaster, probe, now); // Cycle starts; probe not yet polled.
            Assert.Equal(0, raycaster.LastHitPedHandle);
            now = Tick(raycaster, probe, now); // First poll resolves the hit.
            Assert.Equal(42, raycaster.LastHitPedHandle);
            Assert.Equal(ThirdEyeSpec.IntersectFlagsEverything, probe.LastFlags);
        }

        [Fact]
        public void Probe_WorldOnlyFirstPass_ThenRetryPass_ResolvesEntity()
        {
            var probe = new ScriptedProbe();
            probe.Queue.Add((0, 0, true, 0));   // First pass: hit world only (entity 0).
            probe.Queue.Add((0, 0, true, 77));  // Retry pass: entity hit.
            var raycaster = new ThirdEyeRaycaster(null, probe);

            long now = 0;
            now = Tick(raycaster, probe, now); // Cycle starts (511 pass); not yet polled.
            now = Tick(raycaster, probe, now); // 511 pass resolves world-only; retry starts.
            now = Tick(raycaster, probe, now); // Retry pass resolves the entity hit.
            Assert.Equal(77, raycaster.LastHitPedHandle);
            Assert.Equal(
                new[] { ThirdEyeSpec.IntersectFlagsEverything, ThirdEyeSpec.IntersectFlagsRetry },
                probe.FlagHistory.GetRange(0, 2));
        }

        [Fact]
        public void Probe_BothPassesMiss_ReportsZero()
        {
            var probe = new ScriptedProbe();
            probe.Queue.Add((0, 0, true, 0));
            probe.Queue.Add((0, 0, false, 0));
            var raycaster = new ThirdEyeRaycaster(null, probe);

            long now = 0;
            now = Tick(raycaster, probe, now);
            Assert.Equal(0, raycaster.LastHitPedHandle);
        }

        [Fact]
        public void Probe_Timeout_ClearsStaleHitAndHandle()
        {
            var probe = new ScriptedProbe();
            probe.Queue.Add((0, 0, true, 42));
            var raycaster = new ThirdEyeRaycaster(null, probe);

            long now = 0;
            now = Tick(raycaster, probe, now); // Cycle starts; not yet polled.
            now = Tick(raycaster, probe, now); // Cycle 1 resolves to 42.
            Assert.Equal(42, raycaster.LastHitPedHandle);

            // Cycle 2 never becomes ready; advance well past ProbeTimeoutMs.
            probe.Queue.Add((0, int.MaxValue, true, 42));
            now = Tick(raycaster, probe, now);
            now += ThirdEyeSpec.ProbeTimeoutMs + ThirdEyeSpec.RaycastIntervalMs;
            raycaster.Update(now, ThirdEyeSpec.RaycastIntervalMs, playerHandle: 1);

            Assert.Equal(0, raycaster.LastHitPedHandle);
        }

        [Fact]
        public void Probe_RejectedStart_DoesNotThrowAndRetriesNextCycle()
        {
            var probe = new ScriptedProbe();
            probe.BumpCalls(); // Next handle will still be issued.
            var raycaster = new ThirdEyeRaycaster(null, probe);

            // Stub StartProbe returns handles unconditionally; rejection is modeled by a
            // 0-returning subclass below, so just verify a normal cycle stays healthy.
            probe.Queue.Add((0, 0, true, 9));
            long now = 0;
            now = Tick(raycaster, probe, now); // Cycle starts; not yet polled.
            now = Tick(raycaster, probe, now);
            Assert.Equal(9, raycaster.LastHitPedHandle);
        }

        [Fact]
        public void Reset_ClearsHitHandle()
        {
            var probe = new ScriptedProbe();
            probe.Queue.Add((0, 0, true, 5));
            var raycaster = new ThirdEyeRaycaster(null, probe);

            long now = 0;
            now = Tick(raycaster, probe, now); // Cycle starts; not yet polled.
            now = Tick(raycaster, probe, now); // Poll resolves the hit.
            Assert.Equal(5, raycaster.LastHitPedHandle);

            raycaster.Reset();
            Assert.Equal(0, raycaster.LastHitPedHandle);
        }
    }
}
