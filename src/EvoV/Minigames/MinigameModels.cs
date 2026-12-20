using System;
using System.IO;
using EvoV.Core;

namespace EvoV.Minigames
{
    /// <summary>
    /// Lifecycle status shared across all reusable <c>EvoV.Minigames</c> state machines.
    /// </summary>
    public enum MinigameStatus
    {
        Idle = 0,
        Active = 1,
        Succeeded = 2,
        Failed = 3,
        FailedTimeout = 4,
        Cancelled = 5
    }

    /// <summary>
    /// Outcome of pressing the action key during a <see cref="CircleClickMinigameState"/> run.
    /// </summary>
    public enum CircleClickHitResult
    {
        Ignored = 0,
        Miss = 1,
        StageHit = 2,
        Completed = 3,
        Failed = 4
    }

    /// <summary>
    /// Outcome of pressing the lock key during a <see cref="SafeDialMinigameState"/> run.
    /// </summary>
    public enum SafeDialLockResult
    {
        Ignored = 0,
        Miss = 1,
        PinUnlocked = 2,
        SafeUnlocked = 3,
        FailedTimeout = 4
    }

    /// <summary>
    /// Per-tick discrete audio/feedback events emitted by <see cref="SafeDialMinigameState.Step"/>.
    /// </summary>
    public readonly struct SafeDialStepEvents
    {
        public SafeDialStepEvents(bool dialClicked, bool enteredSweetSpot, bool timedOut)
        {
            DialClicked = dialClicked;
            EnteredSweetSpot = enteredSweetSpot;
            TimedOut = timedOut;
        }

        public bool DialClicked { get; }

        public bool EnteredSweetSpot { get; }

        public bool TimedOut { get; }
    }

    /// <summary>
    /// Pure-C# math helpers for circular angles, shake/pulse feedback, and arc sprite selection.
    /// </summary>
    public static class MinigameFeedbackMath
    {
        public static float WrapAngle360(float deg)
        {
            if (EvoVMath.IsNonFinite(deg))
            {
                return 0f;
            }

            float m = deg % 360f;
            return m < 0f ? m + 360f : m;
        }

        /// <summary>
        /// Shortest unsigned angular distance in degrees [0..180] between two angles on a circle.
        /// </summary>
        public static float CircularAngleDistance(float aDeg, float bDeg)
        {
            float diff = Math.Abs(WrapAngle360(aDeg) - WrapAngle360(bDeg));
            return Math.Min(diff, 360f - diff);
        }

        /// <summary>
        /// Computes tactile screen-space jitter (in 1080p pixels) as the safe dial approaches
        /// its sweet spot or jolts on a missed pin attempt.
        /// </summary>
        public static void ComputeShakeOffset(
            float proximity01,
            bool inSweetSpot,
            float missFlash01,
            long nowMs,
            out float dx,
            out float dy)
        {
            float prox = EvoVMath.ClampFloat(proximity01, 0f, 1f);
            float miss = EvoVMath.ClampFloat(missFlash01, 0f, 1f);

            dx = 0f;
            dy = 0f;

            if (miss > 0.001f)
            {
                float t = nowMs * 0.065f;
                dx += (float)Math.Sin(t) * 7.5f * miss;
                dy += (float)Math.Cos(t * 1.3f) * 2.0f * miss;
            }

            if (prox > 0.25f)
            {
                float strength = inSweetSpot
                    ? 3.2f
                    : ((prox - 0.25f) / 0.75f) * 2.4f;
                float freq = inSweetSpot ? 0.095f : 0.055f + prox * 0.035f;
                float phase = nowMs * freq;
                dx += (float)Math.Sin(phase) * strength;
                dy += (float)Math.Cos(phase * 1.37f) * strength * 0.85f;
            }
        }

        /// <summary>
        /// Computes a smooth 1.0..1.08 radial pulse multiplier for halo/ring feedback.
        /// </summary>
        public static float ComputePulseScale(float proximity01, bool inSweetSpot, long nowMs)
        {
            float prox = EvoVMath.ClampFloat(proximity01, 0f, 1f);
            if (prox <= 0.05f && !inSweetSpot)
            {
                return 1f;
            }

            float freq = inSweetSpot ? 0.014f : 0.006f + prox * 0.006f;
            float wave = 0.5f + 0.5f * (float)Math.Sin(nowMs * freq);
            float amp = inSweetSpot ? 0.065f : prox * 0.04f;
            return 1f + wave * amp;
        }

        /// <summary>
        /// Chooses the closest pre-rendered anti-aliased arc PNG span (15, 24, 34, or 48 degrees).
        /// </summary>
        public static int SelectArcAssetSpan(float zoneWidthDeg)
        {
            if (zoneWidthDeg <= 19f)
            {
                return 15;
            }

            if (zoneWidthDeg <= 29f)
            {
                return 24;
            }

            if (zoneWidthDeg <= 41f)
            {
                return 34;
            }

            return 48;
        }
    }

    /// <summary>
    /// Resolves anti-aliased PNG asset paths for <c>EvoV.Minigames</c> from the runtime
    /// storage root (<c>scripts/EvoV/minigames/assets/</c>).
    /// </summary>
    public static class MinigameAssets
    {
        public const string RingDisc = "ring_disc.png";
        public const string RingTrack = "ring_track.png";
        public const string RingGlow = "ring_glow.png";
        public const string RingTicks = "ring_ticks.png";
        public const string RingKnob = "ring_knob.png";
        public const string RingNeedle = "ring_needle.png";
        public const string RingDot = "ring_dot.png";

        public static string GetArcFileName(float zoneWidthDeg)
        {
            int span = MinigameFeedbackMath.SelectArcAssetSpan(zoneWidthDeg);
            return $"ring_arc_{span}.png";
        }

        public static string ResolveAssetPath(string storageRoot, string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            string root = string.IsNullOrWhiteSpace(storageRoot) ? "scripts/EvoV" : storageRoot;
            return Path.Combine(root, "minigames", "assets", fileName);
        }
    }
}
