using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    /// <summary>Actions the third-eye option list can offer for a targeted NPC.</summary>
    public enum ThirdEyeOptionKind
    {
        /// <summary>Extort (cash grab) an idle or surrendered NPC via <c>ExtortPed</c>.</summary>
        Extort = 0,

        /// <summary>Threaten an idle NPC via <c>ThreatenPed</c>.</summary>
        Threaten = 1,

        /// <summary>Pick up a surrendered, wounded or dead NPC via the carry module.</summary>
        Carry = 2
    }

    /// <summary>One clickable row of the third-eye option list, in 1080p-scaled screen space.</summary>
    public sealed class ThirdEyeOptionRow
    {
        public ThirdEyeOptionRow(
            ThirdEyeOptionKind kind,
            string label,
            float x,
            float y,
            float width,
            float height)
        {
            Kind = kind;
            Label = label ?? string.Empty;
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public ThirdEyeOptionKind Kind { get; }

        public string Label { get; }

        public float X { get; }

        public float Y { get; }

        public float Width { get; }

        public float Height { get; }
    }

    /// <summary>
    /// Read-only per-frame view of one targeted NPC used for option filtering. Pure data so
    /// the whole filter is unit-testable without the GTA runtime.
    /// </summary>
    public readonly struct ThirdEyeTargetSnapshot
    {
        public ThirdEyeTargetSnapshot(
            int handle,
            bool isCop,
            bool isWounded,
            bool isSurrendered,
            bool isDead,
            bool isBeingCarried,
            NpcBehaviorState state,
            long recentRobberyUntilMs,
            float distance)
        {
            Handle = handle;
            IsCop = isCop;
            IsWounded = isWounded;
            IsSurrendered = isSurrendered;
            IsDead = isDead;
            IsBeingCarried = isBeingCarried;
            State = state;
            RecentRobberyUntilMs = recentRobberyUntilMs;
            Distance = distance;
        }

        public int Handle { get; }

        public bool IsCop { get; }

        public bool IsWounded { get; }

        public bool IsSurrendered { get; }

        public bool IsDead { get; }

        public bool IsBeingCarried { get; }

        public NpcBehaviorState State { get; }

        public long RecentRobberyUntilMs { get; }

        public float Distance { get; }

        public bool IsAlive => !IsDead;
    }

    /// <summary>
    /// Pure decisions and geometry for the ox_target-style third-eye targeting module.
    /// Adapted from the interaction pattern of CommunityOx/ox_target (MIT License);
    /// patterns only, no code copied. This type owns no native state.
    /// </summary>
    public static class ThirdEyeSpec
    {
        /// <summary>Camera raycast cadence in milliseconds.</summary>
        public const int RaycastIntervalMs = 100;

        /// <summary>Raycast length in meters.</summary>
        public const float RaycastRangeMeters = 20f;

        /// <summary>IntersectFlags.Everything: first-pass world probe flags.</summary>
        public const int IntersectFlagsEverything = 511;

        /// <summary>Entity-only retry flags (Vehicles | PedCapsules | Ragdolls | Objects).</summary>
        public const int IntersectFlagsRetry = 26;

        /// <summary>ShapeTestOptions.Default (IgnoreGlass | IgnoreSeeThrough | IgnoreNoCollision).</summary>
        public const int ShapeTestOptionsDefault = 7;

        /// <summary>How long a lost target is tolerated before the mode closes, in ms.</summary>
        public const long TargetLostGraceMs = 250;

        /// <summary>One shape-test phase may wait this long for a result before retry/closing.</summary>
        public const long ProbeTimeoutMs = 200;

        /// <summary>Rampas and Ancam option distance limit in meters.</summary>
        public const float OptionDistanceMeters = 2f;

        /// <summary>Option row width in 1080p-scaled pixels.</summary>
        public const float OptionRowWidth = 160f;

        /// <summary>Option row height in 1080p-scaled pixels.</summary>
        public const float OptionRowHeight = 36f;

        /// <summary>Vertical gap between option rows in 1080p-scaled pixels.</summary>
        public const float OptionRowGap = 6f;

        /// <summary>Horizontal offset of the option list from the screen center.</summary>
        public const float OptionListOffsetX = 60f;

        /// <summary>Center dot size when nothing is targeted.</summary>
        public const float EyeDotSize = 5f;

        /// <summary>Center dot size when an NPC is targeted.</summary>
        public const float EyeDotSizeActive = 7f;

        /// <summary>Re-entry block after an executed option, so a held Alt does not instantly reopen.</summary>
        public const long ReenterBlockMs = 400;

        /// <summary>
        /// Converts final rendered camera rotation (degrees) into a forward direction.
        /// Rotation order 2: X = pitch, Z = yaw. Pitch 0 / yaw 0 faces +Y.
        /// </summary>
        public static void DirectionFromCameraRotation(
            float pitchDeg,
            float yawDeg,
            out float dirX,
            out float dirY,
            out float dirZ)
        {
            double pitch = (double)pitchDeg * Math.PI / 180.0;
            double yaw = (double)yawDeg * Math.PI / 180.0;
            dirX = (float)(-Math.Sin(yaw) * Math.Cos(pitch));
            dirY = (float)(Math.Cos(yaw) * Math.Cos(pitch));
            dirZ = (float)Math.Sin(pitch);
        }

        /// <summary>
        /// Filters the option list for one targeted NPC, in display order. Rampas requires an
        /// alive, non-cop, non-carried, non-wounded NPC in Idle or Surrendered state with an
        /// expired robbery latch; Ancam requires an alive idle NPC that is also not robbery
        /// latched (ThreatenPed rejects latched targets, so the option would be a silent
        /// no-op); Gendong requires a valid carry pose (surrendered, wounded or dead) and the
        /// body-carry feature enabled. Each option is also distance-gated.
        /// </summary>
        public static List<ThirdEyeOptionKind> BuildOptions(
            ThirdEyeTargetSnapshot target,
            long nowMs,
            float gendongDistanceMeters,
            bool isCarryEnabled = true)
        {
            var options = new List<ThirdEyeOptionKind>(3);
            if (target.Handle == 0)
            {
                return options;
            }

            float distance = float.IsNaN(target.Distance) || float.IsInfinity(target.Distance) || target.Distance < 0f
                ? float.MaxValue
                : target.Distance;
            float gendongLimit = float.IsNaN(gendongDistanceMeters) || float.IsInfinity(gendongDistanceMeters) || gendongDistanceMeters < 0f
                ? 0f
                : gendongDistanceMeters;
            bool alive = target.IsAlive;
            bool latchActive = target.RecentRobberyUntilMs > nowMs;

            if (alive && !target.IsCop && !target.IsWounded && !target.IsBeingCarried && !latchActive &&
                distance <= OptionDistanceMeters &&
                (target.State == NpcBehaviorState.Idle || target.State == NpcBehaviorState.Surrendered))
            {
                options.Add(ThirdEyeOptionKind.Extort);
            }

            if (alive && !target.IsCop && !target.IsWounded && !target.IsBeingCarried && !latchActive &&
                distance <= OptionDistanceMeters &&
                target.State == NpcBehaviorState.Idle)
            {
                options.Add(ThirdEyeOptionKind.Threaten);
            }

            if (isCarryEnabled && !target.IsBeingCarried &&
                distance <= gendongLimit &&
                NpcCarryEvaluator.ChoosePose(
                    alive,
                    target.IsWounded,
                    target.IsSurrendered,
                    target.IsDead,
                    target.IsCop) != CarryPose.None)
            {
                options.Add(ThirdEyeOptionKind.Carry);
            }

            return options;
        }

        /// <summary>Bracketed display label for an option kind, matching the spec wording.</summary>
        public static string LabelFor(ThirdEyeOptionKind kind)
        {
            switch (kind)
            {
                case ThirdEyeOptionKind.Extort:
                    return "[Rampas]";
                case ThirdEyeOptionKind.Threaten:
                    return "[Ancam]";
                default:
                    return "[Gendong]";
            }
        }

        /// <summary>
        /// Lays out option rows centered vertically at screen center-right (1080p-scaled space).
        /// </summary>
        public static List<ThirdEyeOptionRow> LayoutRows(
            IReadOnlyList<ThirdEyeOptionKind> options,
            float screenW)
        {
            var rows = new List<ThirdEyeOptionRow>(options == null ? 0 : options.Count);
            if (options == null || options.Count == 0)
            {
                return rows;
            }

            float listX = screenW * 0.5f + OptionListOffsetX;
            float totalH = options.Count * OptionRowHeight + (options.Count - 1) * OptionRowGap;
            float startY = 540f - totalH * 0.5f;

            for (int i = 0; i < options.Count; i++)
            {
                float y = startY + i * (OptionRowHeight + OptionRowGap);
                rows.Add(new ThirdEyeOptionRow(
                    options[i],
                    LabelFor(options[i]),
                    listX,
                    y,
                    OptionRowWidth,
                    OptionRowHeight));
            }

            return rows;
        }

        /// <summary>
        /// Returns the index of the row containing the cursor point, or -1 when none.
        /// </summary>
        public static int HitTest(
            IReadOnlyList<ThirdEyeOptionRow> rows,
            float cursorX,
            float cursorY)
        {
            if (rows == null)
            {
                return -1;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                ThirdEyeOptionRow row = rows[i];
                if (cursorX >= row.X && cursorX <= row.X + row.Width &&
                    cursorY >= row.Y && cursorY <= row.Y + row.Height)
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
