using System;
using EvoV.AI;

namespace EvoV.UI
{
    /// <summary>
    /// Pure layout math for <see cref="ContextActionMenuUi"/> so unit tests can verify
    /// dynamic auto-fit width, footerless height, and world-space smoothing without GTA natives.
    /// </summary>
    public static class ContextActionMenuLayout
    {
        public const float HeaderHeight = 42f;
        public const float RowHeight = 36f;
        public const float RowGap = 5f;
        public const float CardPad = 12f;
        public const float KeyBoxSize = 22f;
        public const float MinCardWidth = 176f;
        public const float MaxCardWidth = 380f;

        public static float ComputeAutoFitWidth(
            float headerTitleWidth,
            float headerBadgeWidth,
            float maxRowContentWidth)
        {
            float safeTitle = SanitizeWidth(headerTitleWidth);
            float safeBadge = SanitizeWidth(headerBadgeWidth);
            float safeRow = SanitizeWidth(maxRowContentWidth);

            float headerNeeded = CardPad + safeTitle + (safeBadge > 0f ? (14f + safeBadge) : 0f) + CardPad;
            float rowNeeded = CardPad + safeRow + CardPad;
            float raw = Math.Max(headerNeeded, rowNeeded);

            if (raw < MinCardWidth)
            {
                return MinCardWidth;
            }

            if (raw > MaxCardWidth)
            {
                return MaxCardWidth;
            }

            return raw;
        }

        public static float ComputeCardHeight(int rowCount)
        {
            int safeCount = Math.Max(0, rowCount);
            float rowsH = safeCount * RowHeight + Math.Max(0, safeCount - 1) * RowGap;
            return HeaderHeight + CardPad + rowsH + CardPad;
        }

        public static FloatingCardRect SmoothAnchor(
            bool hasPrevious,
            float prevX,
            float prevY,
            float targetX,
            float targetY,
            float factor = 0.28f,
            float snapThresholdPx = 220f)
        {
            if (!hasPrevious)
            {
                return new FloatingCardRect(targetX, targetY);
            }

            float dx = targetX - prevX;
            float dy = targetY - prevY;
            if (dx * dx + dy * dy >= snapThresholdPx * snapThresholdPx)
            {
                return new FloatingCardRect(targetX, targetY);
            }

            return new FloatingCardRect(
                prevX + dx * factor,
                prevY + dy * factor);
        }

        private static float SanitizeWidth(float w)
        {
            return float.IsNaN(w) || float.IsInfinity(w) || w < 0f ? 0f : w;
        }
    }
}
