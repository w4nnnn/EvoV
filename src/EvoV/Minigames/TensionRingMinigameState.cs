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
            bool timedOut,
            bool thrashStarted = false)
        {
            EnteredZone = enteredZone;
            TensionWarningTick = tensionWarningTick;
            Completed = completed;
            LineSnapped = lineSnapped;
            TimedOut = timedOut;
            ThrashStarted = thrashStarted;
        }

        public bool EnteredZone { get; }

        public bool TensionWarningTick { get; }

        public bool Completed { get; }

        public bool LineSnapped { get; }

        public bool TimedOut { get; }

        public bool ThrashStarted { get; }
    }

    /// <summary>
    /// Optional gear/upgrade multipliers applied by <see cref="TensionRingMinigameState"/>.
    /// </summary>
    public readonly struct TensionRingModifiers
    {
        public static readonly TensionRingModifiers Default = new TensionRingModifiers(1f, 1f, 1f, 1f, 1f, 1f);

        public TensionRingModifiers(
            float progressGainMult = 1f,
            float progressLossMult = 1f,
            float tensionGainMult = 1f,
            float tensionCoolMult = 1f,
            float zoneSpeedMult = 1f,
            float thrashTensionMult = 1f)
        {
            ProgressGainMult = progressGainMult > 0.1f ? progressGainMult : 1f;
            ProgressLossMult = progressLossMult > 0.1f ? progressLossMult : 1f;
            TensionGainMult = tensionGainMult > 0.1f ? tensionGainMult : 1f;
            TensionCoolMult = tensionCoolMult > 0.1f ? tensionCoolMult : 1f;
            ZoneSpeedMult = zoneSpeedMult > 0.1f ? zoneSpeedMult : 1f;
            ThrashTensionMult = thrashTensionMult > 0.1f ? thrashTensionMult : 1f;
        }

        public float ProgressGainMult { get; }
        public float ProgressLossMult { get; }
        public float TensionGainMult { get; }
        public float TensionCoolMult { get; }
        public float ZoneSpeedMult { get; }
        public float ThrashTensionMult { get; }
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
        public const float MinZoneWidthDeg = 20f;
        public const float MaxZoneWidthDeg = 60f;
        public const long DefaultTimeLimitMs = 26000;
        public const float InitialCatchProgress = 0.12f;
        public const float TensionWarningThreshold = 0.72f;
        public const long TensionWarningTickIntervalMs = 280;
        public const float ThrashMinDifficulty = 0.40f;
        public const float LastStandMinDifficulty = 0.60f;
        public const float LastStandProgressThreshold = 0.70f;
        private const float NeedleAccelerationDegPerSecSq = 560f;

        private readonly Random _rng;
        private TensionRingModifiers _modifiers = TensionRingModifiers.Default;
        private float _zoneVelocityDegPerSec;
        private float _needleVelocityDegPerSec;
        private long _nextZoneShiftMs;
        private long _nextThrashMs;
        private long _thrashRemainingMs;
        private long _elapsedMs;
        private bool _wasInZone;
        private long _nextTensionTickMs;

        public TensionRingMinigameState(Random rng = null)
        {
            _rng = rng ?? EvoV.Core.SharedRng.Instance;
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

        /// <summary>True during a fish Red Surge / Thrash burst when holding reel rapidly spikes tension.</summary>
        public bool IsThrashing => _thrashRemainingMs > 0;

        /// <summary>True when a Rare/Illegal fish enters its final high-aggression Last Stand (&gt;= 70% progress).</summary>
        public bool IsLastStand => Difficulty >= LastStandMinDifficulty && CatchProgress01 >= LastStandProgressThreshold;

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

            if (initialNeedleAngleDeg.HasValue)
            {
                NeedleAngleDeg = MinigameFeedbackMath.WrapAngle360(initialNeedleAngleDeg.Value);
            }
            else if (Difficulty >= ThrashMinDifficulty)
            {
                float sign = _rng.Next(2) == 0 ? -1f : 1f;
                NeedleAngleDeg = MinigameFeedbackMath.WrapAngle360(ZoneCenterDeg + sign * (ZoneWidthDeg * 0.36f));
            }
            else
            {
                NeedleAngleDeg = ZoneCenterDeg;
            }

            CatchProgress01 = InitialCatchProgress;
            LineTension01 = 0.10f;
            IsReeling = false;
            _needleVelocityDegPerSec = 0f;
            _elapsedMs = 0;
            _wasInZone = IsNeedleInZone();
            _nextTensionTickMs = 0;
            _thrashRemainingMs = 0;
            ScheduleNextThrash();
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
            _needleVelocityDegPerSec = 0f;
            _thrashRemainingMs = 0;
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

            // 0. Update fish Thrash (Red Surge) state for Uncommon+ fish.
            bool thrashStarted = false;
            if (_thrashRemainingMs > 0)
            {
                _thrashRemainingMs = Math.Max(0, _thrashRemainingMs - dtMs);
                if (_thrashRemainingMs == 0)
                {
                    ScheduleNextThrash();
                }
            }
            else if (Difficulty >= ThrashMinDifficulty && _elapsedMs >= _nextThrashMs)
            {
                long dur = (long)(1400 + (Difficulty - ThrashMinDifficulty) * 1400 + _rng.Next(0, 350));
                _thrashRemainingMs = Math.Min(2500, dur);
                thrashStarted = true;
                PickNextZoneMotion();
            }

            // 1. Move target zone (fish thrashing / swimming, faster in Last Stand).
            if (_elapsedMs >= _nextZoneShiftMs)
            {
                PickNextZoneMotion();
            }

            float zoneVel = _zoneVelocityDegPerSec;
            if (IsLastStand)
            {
                zoneVel *= 1.25f;
            }

            if (IsThrashing)
            {
                zoneVel *= 1.15f;
            }

            ZoneCenterDeg = MinigameFeedbackMath.WrapAngle360(ZoneCenterDeg + zoneVel * dtSec);

            // 2. Move player needle with momentum/inertia: holding accelerates clockwise,
            // releasing accelerates counter-clockwise so narrow zones reward smooth feathering.
            float reelCwSpeed = 128f + Difficulty * 22f;
            float slackCcwSpeed = 96f + Difficulty * 26f;
            float targetVel = isReelingHeld ? reelCwSpeed : -slackCcwSpeed;
            float maxDeltaVel = NeedleAccelerationDegPerSecSq * dtSec;
            float velDiff = targetVel - _needleVelocityDegPerSec;
            if (Math.Abs(velDiff) <= maxDeltaVel)
            {
                _needleVelocityDegPerSec = targetVel;
            }
            else
            {
                _needleVelocityDegPerSec += Math.Sign(velDiff) * maxDeltaVel;
            }

            NeedleAngleDeg = MinigameFeedbackMath.WrapAngle360(NeedleAngleDeg + _needleVelocityDegPerSec * dtSec);

            // 3. Evaluate zone overlap + Thrash surge -> update catch progress & line tension.
            bool inZone = IsNeedleInZone();
            bool enteredZone = inZone && !_wasInZone;
            _wasInZone = inZone;

            if (IsThrashing)
            {
                if (isReelingHeld)
                {
                    // Forcing the reel while fish thrashes rapidly spikes line tension (~2.2x), dampened by Lv.4-5 rods.
                    float thrashTension = (0.36f + Difficulty * 0.22f) * 2.2f * _modifiers.TensionGainMult * _modifiers.ThrashTensionMult;
                    LineTension01 = EvoVMath.ClampFloat(LineTension01 + thrashTension * dtSec, 0f, 1f);
                    if (inZone)
                    {
                        float reducedGain = (0.10f - Difficulty * 0.03f) * _modifiers.ProgressGainMult;
                        CatchProgress01 = EvoVMath.ClampFloat(CatchProgress01 + Math.Max(0.02f, reducedGain) * dtSec, 0f, 1f);
                    }
                }
                else
                {
                    // Letting go during Thrash safely bleeds tension and holds progress steady.
                    float safeCool = 0.22f * _modifiers.TensionCoolMult;
                    LineTension01 = EvoVMath.ClampFloat(LineTension01 - safeCool * dtSec, 0f, 1f);
                    float lightLoss = (inZone ? 0.01f : 0.04f) * _modifiers.ProgressLossMult;
                    CatchProgress01 = EvoVMath.ClampFloat(CatchProgress01 - lightLoss * dtSec, 0f, 1f);
                }
            }
            else if (inZone)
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
                return new TensionRingStepEvents(enteredZone, false, completed: true, false, false, thrashStarted);
            }

            if (LineTension01 >= 1f)
            {
                Status = MinigameStatus.Failed;
                return new TensionRingStepEvents(enteredZone, false, false, lineSnapped: true, false, thrashStarted);
            }

            bool warningTick = false;
            if (LineTension01 >= TensionWarningThreshold && _elapsedMs >= _nextTensionTickMs)
            {
                warningTick = true;
                _nextTensionTickMs = _elapsedMs + TensionWarningTickIntervalMs;
            }

            return new TensionRingStepEvents(enteredZone, warningTick, false, false, false, thrashStarted);
        }

        private void ScheduleNextThrash()
        {
            if (Difficulty < ThrashMinDifficulty)
            {
                _nextThrashMs = long.MaxValue;
                return;
            }

            // Higher difficulty triggers Thrash bursts more frequently (approx every 3.5s..6.5s).
            float t = EvoVMath.ClampFloat((Difficulty - ThrashMinDifficulty) / (1f - ThrashMinDifficulty), 0f, 1f);
            int minGap = (int)(5200 - t * 2200);
            int maxGap = (int)(7600 - t * 2600);
            _nextThrashMs = _elapsedMs + _rng.Next(minGap, Math.Max(minGap + 400, maxGap));
        }

        private void PickNextZoneMotion()
        {
            float baseSpeed = (34f + Difficulty * 68f) * _modifiers.ZoneSpeedMult;
            float speedScale = 0.55f + (float)_rng.NextDouble() * 0.75f;
            int dir = _rng.Next(0, 2) == 0 ? 1 : -1;
            _zoneVelocityDegPerSec = dir * baseSpeed * speedScale;

            long minHold = (long)(1350 - Difficulty * 500);
            long maxHold = (long)(2600 - Difficulty * 750);
            if (IsLastStand)
            {
                minHold = (long)(minHold * 0.62f);
                maxHold = (long)(maxHold * 0.62f);
            }

            if (maxHold <= minHold)
            {
                maxHold = minHold + 250;
            }

            _nextZoneShiftMs = _elapsedMs + _rng.Next((int)minHold, (int)maxHold);
        }
    }
}
