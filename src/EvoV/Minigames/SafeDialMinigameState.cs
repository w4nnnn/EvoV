using System;
using System.Collections.Generic;
using EvoV.Core;

namespace EvoV.Minigames
{
    /// <summary>
    /// Pure-C# combination dial safe-cracking state machine for the Safe Dial Ring UI.
    /// Tracks 3-4 tumbler pins, alternating CW/CCW direction hints, fine-control turning,
    /// proximity sensing (0..1), discrete integer-tick click events, sweet-spot entry
    /// events, miss time penalties, and dial kickback.
    /// </summary>
    public sealed class SafeDialMinigameState
    {
        public const float DialMax = 100f;
        public const float DegreesPerDialUnit = 3.6f;
        public const float NormalTurnSpeedPerSec = 48f;
        public const float FineTurnSpeedPerSec = 16f;
        public const float SweetSpotTolerance = 1.8f;
        public const float SenseRadius = 14f;
        public const long MissTimePenaltyMs = 4000;
        public const int DefaultMaxMisses = 4;
        public const long DefaultThreePinTimeMs = 26000;
        public const long DefaultFourPinTimeMs = 34000;

        private int[] _targets = Array.Empty<int>();
        private bool[] _unlocked = Array.Empty<bool>();
        private int _lastDialTickInt;
        private bool _wasInSweetSpot;

        public MinigameStatus Status { get; private set; } = MinigameStatus.Idle;

        public float CurrentDial { get; private set; }

        public float DialAngleDeg => CurrentDial * DegreesPerDialUnit;

        public int CurrentPinIndex { get; private set; }

        public long TimeLimitMs { get; private set; }

        public long TimeRemainingMs { get; private set; }

        public int MissCount { get; private set; }

        public int MaxMisses { get; private set; } = DefaultMaxMisses;

        public IReadOnlyList<int> Targets => _targets;

        public IReadOnlyList<bool> UnlockedPins => _unlocked;

        public int PinCount => _targets.Length;

        /// <summary>True when the active pin expects clockwise (D / Right) rotation.</summary>
        public bool ExpectsClockwise => (CurrentPinIndex % 2) == 0;

        public int ActiveTarget =>
            CurrentPinIndex >= 0 && CurrentPinIndex < _targets.Length ? _targets[CurrentPinIndex] : 0;

        public float ActiveTargetAngleDeg => ActiveTarget * DegreesPerDialUnit;

        public void Start(int pinCount, long? timeLimitMs = null, Random rng = null, int[] fixedTargets = null)
        {
            int count = EvoVMath.ClampInt(pinCount, 3, 4);
            Random r = rng ?? EvoV.Core.SharedRng.Instance;

            _targets = new int[count];
            _unlocked = new bool[count];
            for (int i = 0; i < count; i++)
            {
                if (fixedTargets != null && i < fixedTargets.Length)
                {
                    _targets[i] = WrapInt(fixedTargets[i]);
                }
                else
                {
                    int candidate = r.Next(8, 92);
                    if (i > 0 && CircularDistance(candidate, _targets[i - 1]) < 18f)
                    {
                        candidate = WrapInt(candidate + 35);
                    }

                    _targets[i] = candidate;
                }
            }

            CurrentDial = 0f;
            _lastDialTickInt = 0;
            CurrentPinIndex = 0;
            MissCount = 0;
            TimeLimitMs = timeLimitMs ?? (count >= 4 ? DefaultFourPinTimeMs : DefaultThreePinTimeMs);
            TimeRemainingMs = TimeLimitMs;
            Status = MinigameStatus.Active;
            _wasInSweetSpot = IsInSweetSpot();
        }

        public void Cancel()
        {
            if (Status == MinigameStatus.Active)
            {
                Status = MinigameStatus.Cancelled;
            }
        }

        public SafeDialStepEvents Step(long dtMs, float turnInput, bool fineControl)
        {
            if (Status != MinigameStatus.Active || dtMs <= 0)
            {
                return new SafeDialStepEvents(false, false, false);
            }

            TimeRemainingMs = Math.Max(0, TimeRemainingMs - dtMs);
            if (TimeRemainingMs <= 0)
            {
                Status = MinigameStatus.FailedTimeout;
                return new SafeDialStepEvents(false, false, true);
            }

            bool dialClicked = false;
            if (Math.Abs(turnInput) > 0.001f)
            {
                float clamped = EvoVMath.ClampFloat(turnInput, -1f, 1f);
                float speed = fineControl ? FineTurnSpeedPerSec : NormalTurnSpeedPerSec;
                float delta = clamped * speed * (dtMs / 1000f);
                CurrentDial = WrapFloat(CurrentDial + delta);

                int tickInt = WrapInt((int)Math.Floor(CurrentDial));
                if (tickInt != _lastDialTickInt)
                {
                    _lastDialTickInt = tickInt;
                    dialClicked = true;
                }
            }

            bool nowInSweetSpot = IsInSweetSpot();
            bool enteredSweetSpot = nowInSweetSpot && !_wasInSweetSpot;
            _wasInSweetSpot = nowInSweetSpot;

            return new SafeDialStepEvents(dialClicked, enteredSweetSpot, false);
        }

        public bool IsInSweetSpot()
        {
            if (Status != MinigameStatus.Active || CurrentPinIndex >= _targets.Length)
            {
                return false;
            }

            return CircularDistance(CurrentDial, _targets[CurrentPinIndex]) <= SweetSpotTolerance;
        }

        /// <summary>
        /// Normalized 0..1 proximity to the active pin sweet spot (1.0 = dead center).
        /// </summary>
        public float GetProximity01()
        {
            if (Status != MinigameStatus.Active || CurrentPinIndex >= _targets.Length)
            {
                return 0f;
            }

            float dist = CircularDistance(CurrentDial, _targets[CurrentPinIndex]);
            if (dist >= SenseRadius)
            {
                return 0f;
            }

            return EvoVMath.ClampFloat(1f - dist / SenseRadius, 0f, 1f);
        }

        public SafeDialLockResult TryLockCurrentPin()
        {
            if (Status != MinigameStatus.Active || CurrentPinIndex >= _targets.Length)
            {
                return SafeDialLockResult.Ignored;
            }

            if (IsInSweetSpot())
            {
                _unlocked[CurrentPinIndex] = true;
                CurrentPinIndex++;
                if (CurrentPinIndex >= _targets.Length)
                {
                    Status = MinigameStatus.Succeeded;
                    return SafeDialLockResult.SafeUnlocked;
                }

                _wasInSweetSpot = IsInSweetSpot();
                return SafeDialLockResult.PinUnlocked;
            }

            MissCount++;
            TimeRemainingMs = Math.Max(0, TimeRemainingMs - MissTimePenaltyMs);
            CurrentDial = WrapFloat(CurrentDial + (ExpectsClockwise ? -12f : 12f));
            _lastDialTickInt = WrapInt((int)Math.Floor(CurrentDial));
            _wasInSweetSpot = IsInSweetSpot();
            if (TimeRemainingMs <= 0)
            {
                Status = MinigameStatus.FailedTimeout;
                return SafeDialLockResult.FailedTimeout;
            }

            if (MissCount >= MaxMisses)
            {
                Status = MinigameStatus.Failed;
                return SafeDialLockResult.Miss;
            }

            return SafeDialLockResult.Miss;
        }

        public static float CircularDistance(float a, float b)
        {
            float diff = Math.Abs(WrapFloat(a) - WrapFloat(b));
            return Math.Min(diff, DialMax - diff);
        }

        private static float WrapFloat(float v)
        {
            if (EvoVMath.IsNonFinite(v))
            {
                return 0f;
            }

            float m = v % DialMax;
            return m < 0f ? m + DialMax : m;
        }

        private static int WrapInt(int v)
        {
            int m = v % 100;
            return m < 0 ? m + 100 : m;
        }
    }
}
