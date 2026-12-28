using System;
using EvoV.Core;

namespace EvoV.Minigames
{
    /// <summary>
    /// Pure-C# state machine for the Circle Click / Lockpick Ring minigame (inspired by
    /// Gl1tchStudios' glitch-minigames). A needle orbits around a 360-degree ring; pressing
    /// the action button inside the sweet-spot arc locks a stage, reverses direction, and
    /// spawns a new target arc. Having a <c>lockpick</c> widens the sweet spot, reduces
    /// required hits, and slows the needle for a smoother skill check.
    /// </summary>
    public sealed class CircleClickMinigameState
    {
        public const float DefaultZoneWidthDeg = 24f;
        public const float LockpickZoneWidthDeg = 34f;
        public const float DefaultSpeedDegPerSec = 235f;
        public const float LockpickSpeedDegPerSec = 185f;
        public const float SpeedRampPerHitDegPerSec = 18f;
        public const long TrailingGraceMs = 65;
        public const int DefaultRequiredHits = 5;
        public const int LockpickRequiredHits = 4;
        public const int DefaultMaxMistakes = 2;
        public const int LockpickMaxMistakes = 3;
        public const long DefaultTimeLimitMs = 18000;
        public const long LockpickTimeLimitMs = 22000;
        public const float MinZoneSeparationDeg = 95f;

        private Random _rng = EvoV.Core.SharedRng.Instance;
        private long _trailingGraceRemainingMs;

        public MinigameStatus Status { get; private set; } = MinigameStatus.Idle;

        public bool HasLockpick { get; private set; }

        public float CursorAngleDeg { get; private set; }

        public float ZoneCenterDeg { get; private set; }

        public float ZoneWidthDeg { get; private set; }

        public float AngularSpeedDegPerSec { get; private set; }

        /// <summary>+1 for clockwise rotation, -1 for counter-clockwise.</summary>
        public int Direction { get; private set; } = 1;

        public int CompletedHits { get; private set; }

        public int RequiredHits { get; private set; }

        public int MistakeCount { get; private set; }

        public int MaxMistakes { get; private set; }

        public long TimeLimitMs { get; private set; }

        public long TimeRemainingMs { get; private set; }

        public void Start(
            bool hasLockpick,
            long? timeLimitMs = null,
            Random rng = null,
            float? fixedZoneCenterDeg = null,
            float startCursorDeg = 0f)
        {
            _rng = rng ?? EvoV.Core.SharedRng.Instance;
            HasLockpick = hasLockpick;
            ZoneWidthDeg = hasLockpick ? LockpickZoneWidthDeg : DefaultZoneWidthDeg;
            AngularSpeedDegPerSec = hasLockpick ? LockpickSpeedDegPerSec : DefaultSpeedDegPerSec;
            RequiredHits = hasLockpick ? LockpickRequiredHits : DefaultRequiredHits;
            MaxMistakes = hasLockpick ? LockpickMaxMistakes : DefaultMaxMistakes;
            TimeLimitMs = timeLimitMs ?? (hasLockpick ? LockpickTimeLimitMs : DefaultTimeLimitMs);
            TimeRemainingMs = TimeLimitMs;

            CursorAngleDeg = MinigameFeedbackMath.WrapAngle360(startCursorDeg);
            Direction = 1;
            CompletedHits = 0;
            MistakeCount = 0;
            _trailingGraceRemainingMs = 0;
            ZoneCenterDeg = fixedZoneCenterDeg.HasValue
                ? MinigameFeedbackMath.WrapAngle360(fixedZoneCenterDeg.Value)
                : RollNextZoneCenter(CursorAngleDeg);
            Status = MinigameStatus.Active;
        }

        public void Cancel()
        {
            if (Status == MinigameStatus.Active)
            {
                Status = MinigameStatus.Cancelled;
            }
        }

        /// <summary>
        /// Advances the orbiting cursor and countdown timer by <paramref name="dtMs"/>.
        /// Returns true if the timer expired on this step.
        /// </summary>
        public bool Step(long dtMs)
        {
            if (Status != MinigameStatus.Active || dtMs <= 0)
            {
                return false;
            }

            TimeRemainingMs = Math.Max(0, TimeRemainingMs - dtMs);
            if (TimeRemainingMs <= 0)
            {
                _trailingGraceRemainingMs = 0;
                Status = MinigameStatus.FailedTimeout;
                return true;
            }

            bool wasInSweetSpot = IsCursorInSweetSpot();
            float deltaDeg = Direction * AngularSpeedDegPerSec * (dtMs / 1000f);
            CursorAngleDeg = MinigameFeedbackMath.WrapAngle360(CursorAngleDeg + deltaDeg);

            if (IsCursorInSweetSpot())
            {
                _trailingGraceRemainingMs = TrailingGraceMs;
            }
            else if (wasInSweetSpot)
            {
                _trailingGraceRemainingMs = Math.Max(0, TrailingGraceMs - dtMs);
            }
            else if (_trailingGraceRemainingMs > 0)
            {
                _trailingGraceRemainingMs = Math.Max(0, _trailingGraceRemainingMs - dtMs);
            }

            return false;
        }

        public bool IsCursorInSweetSpot()
        {
            if (Status != MinigameStatus.Active)
            {
                return false;
            }

            float halfWidth = ZoneWidthDeg * 0.5f;
            return MinigameFeedbackMath.CircularAngleDistance(CursorAngleDeg, ZoneCenterDeg) <= halfWidth;
        }

        /// <summary>
        /// True when the cursor is inside the sweet spot or still within the brief trailing
        /// coyote-time grace window immediately after exiting the zone.
        /// </summary>
        public bool CanRegisterHit()
        {
            return Status == MinigameStatus.Active
                && (IsCursorInSweetSpot() || _trailingGraceRemainingMs > 0);
        }

        /// <summary>
        /// Normalized 0..1 proximity to the sweet-spot center (1.0 = dead center).
        /// </summary>
        public float GetProximity01()
        {
            if (Status != MinigameStatus.Active)
            {
                return 0f;
            }

            float dist = MinigameFeedbackMath.CircularAngleDistance(CursorAngleDeg, ZoneCenterDeg);
            float senseRadius = ZoneWidthDeg * 1.4f;
            if (dist >= senseRadius || senseRadius <= 0.001f)
            {
                return 0f;
            }

            return EvoVMath.ClampFloat(1f - dist / senseRadius, 0f, 1f);
        }

        public CircleClickHitResult TryHit(float? nextFixedZoneCenterDeg = null)
        {
            if (Status != MinigameStatus.Active)
            {
                return CircleClickHitResult.Ignored;
            }

            if (CanRegisterHit())
            {
                _trailingGraceRemainingMs = 0;
                CompletedHits++;
                if (CompletedHits >= RequiredHits)
                {
                    Status = MinigameStatus.Succeeded;
                    return CircleClickHitResult.Completed;
                }

                Direction = -Direction;
                AngularSpeedDegPerSec += SpeedRampPerHitDegPerSec;
                ZoneCenterDeg = nextFixedZoneCenterDeg.HasValue
                    ? MinigameFeedbackMath.WrapAngle360(nextFixedZoneCenterDeg.Value)
                    : RollNextZoneCenter(CursorAngleDeg);
                return CircleClickHitResult.StageHit;
            }

            _trailingGraceRemainingMs = 0;
            MistakeCount++;
            if (MistakeCount >= MaxMistakes)
            {
                Status = MinigameStatus.Failed;
                return CircleClickHitResult.Failed;
            }

            return CircleClickHitResult.Miss;
        }

        private float RollNextZoneCenter(float avoidAngleDeg)
        {
            for (int attempt = 0; attempt < 16; attempt++)
            {
                float candidate = (float)(_rng.NextDouble() * 360.0);
                if (MinigameFeedbackMath.CircularAngleDistance(candidate, avoidAngleDeg) >= MinZoneSeparationDeg)
                {
                    return MinigameFeedbackMath.WrapAngle360(candidate);
                }
            }

            return MinigameFeedbackMath.WrapAngle360(avoidAngleDeg + 180f);
        }
    }
}
