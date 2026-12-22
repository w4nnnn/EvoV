using System;

namespace EvoV.Interiors
{
    public enum InteriorTransitionPhase
    {
        Idle = 0,
        FadingOut = 1,
        LoadingTarget = 2,
        FadingIn = 3
    }

    public enum InteriorTransitionDirection
    {
        None = 0,
        Entering = 1,
        Exiting = 2
    }

    public enum InteriorTransitionAction
    {
        None = 0,
        PrepareAndTeleportToInterior = 1,
        TeleportToExterior = 2,
        PollTargetStreaming = 3,
        FinishLoadAndFadeIn = 4,
        Completed = 5
    }

    /// <summary>
    /// Non-blocking, tick-driven state machine for door-teleport interior transitions.
    /// Prevents button spam, enforces bounded timeouts, and guarantees screen fade recovery.
    /// </summary>
    public sealed class InteriorTransitionStateMachine
    {
        public const int DefaultFadeDurationMs = 450;
        public const long FadeOutTimeoutMs = 1500;
        public const long EnterLoadTimeoutMs = 2500;
        public const long ExitCollisionTimeoutMs = 1000;
        public const long FadeInTimeoutMs = 1500;
        public const long TransitionCooldownMs = 600;

        private long _phaseStartedMs;
        private long _lastCompletedMs = long.MinValue / 2;

        public InteriorTransitionPhase Phase { get; private set; } = InteriorTransitionPhase.Idle;

        public InteriorTransitionDirection Direction { get; private set; } = InteriorTransitionDirection.None;

        public InteriorSpec ActiveInterior { get; private set; }

        public InteriorSpec TargetInterior { get; private set; }

        public bool IsTransitioning => Phase != InteriorTransitionPhase.Idle;

        public bool IsInsideInterior => ActiveInterior != null;

        public bool IsInCooldown(long nowMs)
        {
            return nowMs >= _lastCompletedMs && (nowMs - _lastCompletedMs) < TransitionCooldownMs;
        }

        /// <summary>
        /// Immediately restores the state machine to an active interior (e.g., when rejoining
        /// Sandbox after exiting or reloading while inside a teleport interior).
        /// </summary>
        public bool TryRestoreInside(InteriorSpec spec)
        {
            if (spec == null || !spec.IsValid() || spec.EntryMode != InteriorEntryMode.Teleport)
            {
                return false;
            }

            ActiveInterior = spec;
            TargetInterior = null;
            Direction = InteriorTransitionDirection.None;
            Phase = InteriorTransitionPhase.Idle;
            return true;
        }

        /// <summary>
        /// Attempts to start an enter transition. Returns false if busy, in cooldown, or spec is invalid.
        /// </summary>
        public bool TryBeginEnter(InteriorSpec spec, long nowMs)
        {
            if (IsTransitioning || IsInCooldown(nowMs) || spec == null || !spec.IsValid())
            {
                return false;
            }

            if (spec.EntryMode != InteriorEntryMode.Teleport)
            {
                return false;
            }

            TargetInterior = spec;
            Direction = InteriorTransitionDirection.Entering;
            Phase = InteriorTransitionPhase.FadingOut;
            _phaseStartedMs = nowMs;
            return true;
        }

        /// <summary>
        /// Attempts to start an exit transition from the active interior.
        /// </summary>
        public bool TryBeginExit(long nowMs)
        {
            if (IsTransitioning || IsInCooldown(nowMs) || ActiveInterior == null)
            {
                return false;
            }

            TargetInterior = ActiveInterior;
            Direction = InteriorTransitionDirection.Exiting;
            Phase = InteriorTransitionPhase.FadingOut;
            _phaseStartedMs = nowMs;
            return true;
        }

        /// <summary>
        /// Advances the transition state machine by one tick.
        /// </summary>
        public InteriorTransitionAction Step(
            long nowMs,
            bool isScreenFadedOut,
            bool isScreenFadingIn,
            bool isTargetReady)
        {
            if (Phase == InteriorTransitionPhase.Idle)
            {
                return InteriorTransitionAction.None;
            }

            long elapsedMs = nowMs >= _phaseStartedMs ? nowMs - _phaseStartedMs : 0;

            switch (Phase)
            {
                case InteriorTransitionPhase.FadingOut:
                    if (isScreenFadedOut || elapsedMs >= FadeOutTimeoutMs)
                    {
                        Phase = InteriorTransitionPhase.LoadingTarget;
                        _phaseStartedMs = nowMs;
                        return Direction == InteriorTransitionDirection.Entering
                            ? InteriorTransitionAction.PrepareAndTeleportToInterior
                            : InteriorTransitionAction.TeleportToExterior;
                    }

                    return InteriorTransitionAction.None;

                case InteriorTransitionPhase.LoadingTarget:
                    long maxLoadMs = Direction == InteriorTransitionDirection.Entering
                        ? EnterLoadTimeoutMs
                        : ExitCollisionTimeoutMs;

                    if (isTargetReady || elapsedMs >= maxLoadMs)
                    {
                        if (Direction == InteriorTransitionDirection.Entering)
                        {
                            ActiveInterior = TargetInterior;
                        }
                        else if (Direction == InteriorTransitionDirection.Exiting)
                        {
                            ActiveInterior = null;
                        }

                        Phase = InteriorTransitionPhase.FadingIn;
                        _phaseStartedMs = nowMs;
                        return InteriorTransitionAction.FinishLoadAndFadeIn;
                    }

                    return InteriorTransitionAction.PollTargetStreaming;

                case InteriorTransitionPhase.FadingIn:
                    if ((!isScreenFadedOut && !isScreenFadingIn) || elapsedMs >= FadeInTimeoutMs)
                    {
                        Phase = InteriorTransitionPhase.Idle;
                        Direction = InteriorTransitionDirection.None;
                        TargetInterior = null;
                        _lastCompletedMs = nowMs;
                        return InteriorTransitionAction.Completed;
                    }

                    return InteriorTransitionAction.None;

                default:
                    Phase = InteriorTransitionPhase.Idle;
                    Direction = InteriorTransitionDirection.None;
                    TargetInterior = null;
                    return InteriorTransitionAction.None;
            }
        }

        /// <summary>
        /// Resets any in-flight transition (and optionally clears active interior) on death, error, or abort.
        /// Returns true if the caller should trigger a recovery fade-in.
        /// </summary>
        public bool ForceAbort(bool clearActiveInterior, bool isScreenFadedOut, bool isScreenFadingOut)
        {
            bool wasTransitioning = IsTransitioning;
            Phase = InteriorTransitionPhase.Idle;
            Direction = InteriorTransitionDirection.None;
            TargetInterior = null;

            if (clearActiveInterior)
            {
                ActiveInterior = null;
            }

            return wasTransitioning || isScreenFadedOut || isScreenFadingOut;
        }
    }
}
