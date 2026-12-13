using System;
using EvoV.Diagnostics;
using GTA;

namespace EvoV.AI
{
    /// <summary>
    /// Camera raycast binding for third-eye targeting. Probes from the final rendered camera
    /// position along its forward direction with START_SHAPE_TEST_LOS_PROBE (flag 511, retry
    /// 26 when no entity was hit) and resolves the closest ped hit. Pure probe decisions live
    /// in <see cref="ThirdEyeSpec"/>; this class only binds them to the game runtime.
    /// </summary>
    public sealed partial class ThirdEyeRaycaster
    {
        private const string ModuleName = "ThirdEyeRay";

        /// <summary>
        /// Runtime seam for the shape-test natives so the probe state machine can be unit
        /// tested without the game. Production wiring uses the game-runtime partial adapter.
        /// </summary>
        public interface INativeProbe
        {
            /// <summary>Starts a probe; returns its handle (0 = rejected).</summary>
            int StartProbe(int intersectFlags, int ignoreEntityHandle);

            /// <summary>Polls a probe; returns true when the result is ready.</summary>
            bool TryGetResult(int probeHandle, out bool hit, out int entityHit);
        }

        private readonly EvoVLogger _logger;
        private readonly INativeProbe _probe;

        /// <summary>0 = idle; otherwise a live shape-test handle awaiting its result.</summary>
        private int _probeHandle;
        private bool _probeIsRetryPass;
        private long _probeStartedMs;
        private long _lastCycleStartMs;

        /// <summary>
        /// Result of the latest completed probe cycle: 0 when nothing was hit, otherwise the
        /// ped handle. Stale between cycles; callers re-validate every read.
        /// </summary>
        public int LastHitPedHandle { get; private set; }

        /// <summary>Game-runtime constructor; the probe adapter comes from the Probe partial.</summary>
        internal ThirdEyeRaycaster(EvoVLogger logger, INativeProbe probe)
        {
            _logger = logger;
            _probe = probe;
        }

        /// <summary>
        /// Advances the probe cycle when <paramref name="nowMs"/> is at least
        /// <paramref name="intervalMs"/> past the last cycle start. Returns the hit ped
        /// handle (0 = none) of the most recently completed cycle.
        /// </summary>
        public int Update(long nowMs, int intervalMs, int playerHandle)
        {
            try
            {
                PollPendingProbe(nowMs);
                if (_probeHandle == 0 && nowMs - _lastCycleStartMs >= Math.Max(1, intervalMs))
                {
                    StartCycle(nowMs, playerHandle);
                }
            }
            catch (Exception ex)
            {
                _logger?.Debug(ModuleName, "Third-eye raycast tick failed: " + ex.Message);
                _probeHandle = 0;
                LastHitPedHandle = 0;
            }

            return LastHitPedHandle;
        }

        /// <summary>Resets all probe state; the next Update starts a fresh cycle.</summary>
        public void Reset()
        {
            _probeHandle = 0;
            _probeIsRetryPass = false;
            LastHitPedHandle = 0;
        }

        private void StartCycle(long nowMs, int playerHandle)
        {
            _lastCycleStartMs = nowMs;
            _probeStartedMs = nowMs;
            _probeIsRetryPass = false;
            _probeHandle = _probe.StartProbe(ThirdEyeSpec.IntersectFlagsEverything, playerHandle);
        }

        private void StartRetryPass(long nowMs)
        {
            _probeIsRetryPass = true;
            _probeHandle = _probe.StartProbe(ThirdEyeSpec.IntersectFlagsRetry, 0);
        }

        private void PollPendingProbe(long nowMs)
        {
            if (_probeHandle == 0)
            {
                return;
            }

            if (nowMs - _probeStartedMs > ThirdEyeSpec.ProbeTimeoutMs)
            {
                // A probe that never resolves is dropped: the next cycle re-probes cleanly.
                // The stale hit result is also cleared so a timed-out probe cannot keep a
                // dead/recycled handle locked as the current target.
                _probeHandle = 0;
                LastHitPedHandle = 0;
                return;
            }

            if (!_probe.TryGetResult(_probeHandle, out bool hit, out int entityHit))
            {
                return; // Not ready yet; poll again next tick.
            }

            // The native destroys the request on the ready result, so drop the handle now.
            _probeHandle = 0;

            if (hit && entityHit != 0)
            {
                LastHitPedHandle = ResolvePedHandle(entityHit);
                return;
            }

            if (!_probeIsRetryPass)
            {
                // 511 pass hit world-only: retry with entity-only flags before giving up.
                _probeStartedMs = nowMs;
                StartRetryPass(nowMs);
                return;
            }

            LastHitPedHandle = 0;
        }

        /// <summary>
        /// Returns the handle when the hit entity is a ped, otherwise 0. Ped identity is
        /// re-validated by the caller before any action. The ped type check needs the game
        /// assemblies, so the runtime implementation lives in the Probe partial and the test
        /// compile links its own identity-based implementation.
        /// </summary>
        private static partial int ResolvePedHandle(int entityHandle);
    }
}
