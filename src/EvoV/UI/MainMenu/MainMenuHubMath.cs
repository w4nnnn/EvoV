using System;
using System.Globalization;
using EvoV.Core;

namespace EvoV.UI
{
    /// <summary>
    /// Pure-C# layout, scroll, density quantization, and formatting helpers for the centered F7 Hub UI.
    /// </summary>
    public static class MainMenuHubMath
    {
        public const float HubWidth = 820f;
        public const float HubHeight = 620f;
        private const float DefaultAspectRatio = 16f / 9f;
        private const float DefaultDensity = 0.7f;

        /// <summary>
        /// Computes 1080p-scaled centered hub coordinates bounded safely within the screen width.
        /// </summary>
        public static (float ScreenW, float CardX, float CardY, float CardW, float CardH) ComputeCenteredBounds(float aspectRatio)
        {
            float safeAspect = (float.IsNaN(aspectRatio) || float.IsInfinity(aspectRatio))
                ? DefaultAspectRatio
                : Math.Max(1.0f, aspectRatio);

            float screenW = 1080f * safeAspect;
            float cardW = Math.Min(HubWidth, Math.Max(320f, screenW - 32f));
            float cardH = HubHeight;
            float cardX = Math.Max(0f, (screenW - cardW) * 0.5f);
            float cardY = Math.Max(0f, (1080f - cardH) * 0.5f);

            return (screenW, cardX, cardY, cardW, cardH);
        }

        public static int ComputeTotalRows(int itemCount, int columns)
        {
            if (itemCount <= 0 || columns <= 0)
            {
                return 0;
            }

            return (itemCount + columns - 1) / columns;
        }

        public static int ClampScrollRow(int scrollRow, int totalRows, int visibleRows)
        {
            int maxScroll = Math.Max(0, totalRows - Math.Max(1, visibleRows));
            if (scrollRow < 0)
            {
                return 0;
            }

            return scrollRow > maxScroll ? maxScroll : scrollRow;
        }

        public static float QuantizeDensity(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return DefaultDensity;
            }

            float clamped = value < 0f ? 0f : (value > 1f ? 1f : value);
            float rounded = (float)Math.Round(clamped * 10f, MidpointRounding.AwayFromZero) / 10f;
            return rounded <= 0f ? 0f : (rounded >= 1f ? 1f : rounded);
        }

        public static string FormatProfileMetaLine(CharacterProfile profile)
        {
            if (profile == null)
            {
                return string.Empty;
            }

            int deaths = profile.Stats != null ? profile.Stats.Deaths : 0;
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} | HP {1} | Armor {2} | Deaths {3}",
                profile.Gender,
                profile.Health,
                profile.Armor,
                deaths);
        }

        public static string TruncateLabel(string text, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(text) || maxChars <= 0)
            {
                return string.Empty;
            }

            string trimmed = text.Trim();
            if (trimmed.Length <= maxChars)
            {
                return trimmed;
            }

            if (maxChars <= 3)
            {
                return trimmed.Substring(0, maxChars);
            }

            return trimmed.Substring(0, maxChars - 3) + "...";
        }
    }
}
