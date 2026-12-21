using System;
using EvoV.Core;

namespace EvoV.Minigames
{
    /// <summary>
    /// Per-tick discrete audio/feedback events emitted by <see cref="TensionRingMinigameState.Step"/>.
    /// </summary>
    public readonly struct TensionRingStepEvents
    {
        public TensionRingStepEvents(
            bool enteredZone,
            bool tensionWarningTick,
            bool completed,
            bool lineSnapped,
            bool timedOut)
        {
            EnteredZone = enteredZone;
            TensionWarningTick = tensionWarningTick;
            Completed = completed;
            LineSnapped = lineSnapped;
            TimedOut = timedOut;
        }

        public bool EnteredZone { get; }

        public bool TensionWarningTick { get; }

        public bool Completed { get; }

        public bool LineSnapped { get; }

        public bool TimedOut { get; }
    }

    /// <summary>
    /// Optional gear/upgrade multipliers applied by <see cref="TensionRingMinigameState"/>.
    /// </summary>
    public readonly struct TensionRingModifiers
    {
        public static readonly TensionRingModifiers Default = new TensionRingModifiers(1f, 1f, 1f, 1f, 1f);

        public TensionRingModifiers(
            float progressGainMult = 1f,
            float progressLossMult = 1f,
            float tensionGainMult = 1f,
            float tensionCoolMult = 1f,
            float zoneSpeedMult = 1f)
        {
            ProgressGainMult = progressGainMult > 0.1f ? progressGainMult : 1f;
            ProgressLossMult = progressLossMult > 0.1f ? progressLossMult : 1f;
            TensionGainMult = tensionGainMult > 0.1f ? tensionGainMult : 1f;
            TensionCoolMult = tensionCoolMult > 0.1f ? tensionCoolMult : 1f;
            ZoneSpeedMult = zoneSpeedMult > 0.1f ? zoneSpeedMult : 1f;
        }

        public float ProgressGainMult { get; }
        public float ProgressLossMult { get; }
        public float TensionGainMult { get; }
        public float TensionCoolMult { get; }
        public float ZoneSpeedMult { get; }
    }

    /// <summary>
    /// Pure-C# reusable circular Tension Ring state machine (used for Fishing reel-in and
    /// extensible to any continuous-balance minigame).
    /// <para>
    /// A target arc (<see cref="ZoneCenterDeg"/>, <see cref="ZoneWidthDeg"/>) drifts around the
    /// 360-degree ring, periodically changing direction/speed like a struggling fish. Holding the
    /// reel control drives <see cref="NeedleAngleDeg"/> clockwise; releasing lets it drift
    /// counter-clockwise. Keeping the needle inside the zone builds <see cref="CatchProgress01"/>
    /// and cools down <see cref="LineTension01"/>; drifting outside raises tension (faster if still
    /// forcing the reel) and erodes progress.
    /// </para>
    /// </summary>
    public sealed class TensionRingMinigameState
    {
        public const float DefaultZoneWidthDeg = 42f;
        public const float MinZoneWidthDeg = 22f;
        public const float MaxZoneWidthDeg = 60f;
        public const long DefaultTimeLimitMs = 26000;
        public const float InitialCatchProgress = 0.22f;
        public const float TensionWarningThreshold = 0.72f;
        public const long TensionWarningTickIntervalMs = 280;

        private readonly Random _rng;
        private TensionRingModifiers _modifiers = TensionRingModifiers.Default;
        private float _zoneVelocityDegPerSec;
        private long _nextZoneShiftMs;
        private long _elapsedMs;
        private bool _wasInZone;
        private long _nextTensionTickMs;

        public TensionRingMinigameState(Random rng = null)
        {
            _rng = rng ?? new Random();
        }

        public MinigameStatus Status { get; private set; } = MinigameStatus.Idle;

        /// <summary>Difficulty scalar in [0..1] controlling fish dart speed and tension rate.</summary>
        public float Difficulty { get; private set; }

        public float ZoneCenterDeg { get; private set; }

        public float ZoneWidthDeg { get; private set; } = DefaultZoneWidthDeg;

        public float NeedleAngleDeg { get; private set; }

        /// <summary>Catch completion progress in [0..1]; reaching 1.0 succeeds.</summary>
        public float CatchProgress01 { get; private set; }

        /// <summary>Line tension in [0..1]; reaching 1.0 snaps the line (fails).</summary>
        public float LineTension01 { get; private set; }

        public long TimeRemainingMs { get; private set; }

        public long TimeLimitMs { get; private set; } = DefaultTimeLimitMs;

        public bool IsReeling { get; private set; }

        public void Start(
            float difficulty01 = 0.35f,
            float? zoneWidthDeg = null,
            long? timeLimitMs = null,
            float? initialZoneCenterDeg = null,
            float? initialNeedleAngleDeg = null,
            TensionRingModifiers? modifiers = null)
        {
            _modifiers = modifiers ?? TensionRingModifiers.Default;
            Difficulty = EvoVMath.ClampFloat(difficulty01, 0f, 1f);
            float defaultWidth = 48f - Difficulty * 22f; // 48 deg (easy) -> 26 deg (hard)
            ZoneWidthDeg = EvoVMath.ClampFloat(zoneWidthDeg ?? defaultWidth, MinZoneWidthDeg, MaxZoneWidthDeg);
            TimeLimitMs = timeLimitMs.HasValue && timeLimitMs.Value > 1000 ? timeLimitMs.Value : DefaultTimeLimitMs;
            TimeRemainingMs = TimeLimitMs;

            ZoneCenterDeg = initialZoneCenterDeg.HasValue
                ? MinigameFeedbackMath.WrapAngle360(initialZoneCenterDeg.Value)
                : (float)(_rng.NextDouble() * 360.0);
            NeedleAngleDeg = initialNeedleAngleDeg.HasValue
                ? MinigameFeedbackMath.WrapAngle360(initialNeedleAngleDeg.Value)
                : ZoneCenterDeg;

            CatchProgress01 = InitialCatchProgress;
            LineTension01 = 0.10f;
            IsReeling = false;
            _elapsedMs = 0;
            _wasInZone = IsNeedleInZone();
            _nextTensionTickMs = 0;
            PickNextZoneMotion();

            Status = MinigameStatus.Active;
        }

        public void Cancel()
        {
            if (Status == MinigameStatus.Active)
            {
                Status = MinigameStatus.Cancelled;
            }
        }

        public void Reset()
        {
            Status = MinigameStatus.Idle;
            CatchProgress01 = 0f;
            LineTension01 = 0f;
            TimeRemainingMs = 0;
            IsReeling = false;
            _wasInZone = false;
        }

        public bool IsNeedleInZone()
        {
            return MinigameFeedbackMath.CircularAngleDistance(NeedleAngleDeg, ZoneCenterDeg) <= (ZoneWidthDeg * 0.5f);
        }

        /// <summary>
        /// Normalized proximity [0..1] of the needle to the target zone center (1.0 when inside).
        /// </summary>
        public float GetProximity01()
        {
            float dist = MinigameFeedbackMath.CircularAngleDistance(NeedleAngleDeg, ZoneCenterDeg);
            float half = ZoneWidthDeg * 0.5f;
            if (dist <= half)
            {
                return 1f;
            }

            float senseSpan = 45f;
            float beyond = dist - half;
            return EvoVMath.ClampFloat(1f - (beyond / senseSpan), 0f, 1f);
        }

        /// <summary>
        /// Advances the tension ring by <paramref name="dtMs"/> milliseconds.
        /// </summary>
        public TensionRingStepEvents Step(long dtMs, bool isReelingHeld)
        {
            if (Status != MinigameStatus.Active || dtMs <= 0)
            {
                return default;
            }

            IsReeling = isReelingHeld;
            _elapsedMs += dtMs;
            TimeRemainingMs = Math.Max(0, TimeRemainingMs - dtMs);

            if (TimeRemainingMs <= 0)
            {
                Status = MinigameStatus.FailedTimeout;
                return new TensionRingStepEvents(false, false, false, false, timedOut: true);
            }

            float dtSec = dtMs / 1000f;

            // 1. Move target zone (fish thrashing / swimming).
            if (_elapsedMs >= _nextZoneShiftMs)
            {
                PickNextZoneMotion();
            }

            ZoneCenterDeg = MinigameFeedbackMath.WrapAngle360(ZoneCenterDeg + _zoneVelocityDegPerSec * dtSec);

            // 2. Move player needle: holding reels clockwise, releasing drifts counter-clockwise.
            float reelCwSpeed = 128f + Difficulty * 22f;
            float slackCcwSpeed = 96f + Difficulty * 26f;
            float needleDelta = isReelingHeld ? (reelCwSpeed * dtSec) : (-slackCcwSpeed * dtSec);
            NeedleAngleDeg = MinigameFeedbackMath.WrapAngle360(NeedleAngleDeg + needleDelta);

            // 3. Evaluate zone overlap -> update catch progress & line tension.
            bool inZone = IsNeedleInZone();
            bool enteredZone = inZone && !_wasInZone;
            _wasInZone = inZone;

            if (inZone)
            {
                float progressGainPerSec = (0.24f - Difficulty * 0.075f) * _modifiers.ProgressGainMult;
                float tensionCoolPerSec = 0.26f * _modifiers.TensionCoolMult;
                CatchProgress01 = EvoVMath.ClampFloat(CatchProgress01 + progressGainPerSec * dtSec, 0f, 1f);
                LineTension01 = EvoVMath.ClampFloat(LineTension01 - tensionCoolPerSec * dtSec, 0f, 1f);
            }
            else
            {
                float progressLossPerSec = (0.085f + Difficulty * 0.055f) * _modifiers.ProgressLossMult;
                float tensionGainPerSec = (isReelingHeld
                    ? (0.30f + Difficulty * 0.16f)  // forcing reel outside zone spikes tension
                    : (0.15f + Difficulty * 0.08f)) * _modifiers.TensionGainMult;
                CatchProgress01 = EvoVMath.ClampFloat(CatchProgress01 - progressLossPerSec * dtSec, 0f, 1f);
                LineTension01 = EvoVMath.ClampFloat(LineTension01 + tensionGainPerSec * dtSec, 0f, 1f);
            }

            if (CatchProgress01 >= 1f)
            {
                Status = MinigameStatus.Succeeded;
                return new TensionRingStepEvents(enteredZone, false, completed: true, false, false);
            }

            if (LineTension01 >= 1f)
            {
                Status = MinigameStatus.Failed;
                return new TensionRingStepEvents(enteredZone, false, false, lineSnapped: true, false);
            }

            bool warningTick = false;
            if (LineTension01 >= TensionWarningThreshold && _elapsedMs >= _nextTensionTickMs)
            {
                warningTick = true;
                _nextTensionTickMs = _elapsedMs + TensionWarningTickIntervalMs;
            }

            return new TensionRingStepEvents(enteredZone, warningTick, false, false, false);
        }

        private void PickNextZoneMotion()
        {
            float baseSpeed = (34f + Difficulty * 68f) * _modifiers.ZoneSpeedMult;
            float speedScale = 0.55f + (float)_rng.NextDouble() * 0.75f;
            int dir = _rng.Next(0, 2) == 0 ? 1 : -1;
            _zoneVelocityDegPerSec = dir * baseSpeed * speedScale;

            long minHold = (long)(1350 - Difficulty * 500);
            long maxHold = (long)(2600 - Difficulty * 750);
            if (maxHold <= minHold)
            {
                maxHold = minHold + 250;
            }

            _nextZoneShiftMs = _elapsedMs + _rng.Next((int)minHold, (int)maxHold);
        }
    }
}
