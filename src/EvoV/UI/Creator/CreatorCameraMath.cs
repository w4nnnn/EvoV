using System;

namespace EvoV.UI
{
    /// <summary>
    /// Camera framing presets for the Character Creator preview camera.
    /// </summary>
    public enum CreatorCameraFocus
    {
        FullBody = 0,
        Face = 1
    }

    /// <summary>
    /// Framing offsets and lens settings for a <see cref="CreatorCameraFocus"/> mode.
    /// </summary>
    public readonly struct CreatorFocusParameters
    {
        public CreatorFocusParameters(float distance, float heightOffset, float lookHeightOffset, float fieldOfView)
        {
            Distance = distance;
            HeightOffset = heightOffset;
            LookHeightOffset = lookHeightOffset;
            FieldOfView = fieldOfView;
        }

        public float Distance { get; }

        public float HeightOffset { get; }

        public float LookHeightOffset { get; }

        public float FieldOfView { get; }
    }

    /// <summary>
    /// Pure-C# orbit camera math aligned with GTA V heading conventions (0 deg = +Y, 90 deg = -X).
    /// </summary>
    public static class CreatorCameraMath
    {
        public static (float X, float Y, float Z) ComputeOrbitPosition(
            float px,
            float py,
            float pz,
            float headingDeg,
            float yawOffsetDeg,
            float distance,
            float heightOffset)
        {
            float safePx = SanitizeFinite(px);
            float safePy = SanitizeFinite(py);
            float safePz = SanitizeFinite(pz);
            float safeHeading = SanitizeFinite(headingDeg);
            float safeYaw = SanitizeFinite(yawOffsetDeg);
            float safeDistance = Math.Max(0f, SanitizeFinite(distance));
            float safeHeight = SanitizeFinite(heightOffset);

            double rad = ((double)safeHeading + safeYaw) * Math.PI / 180.0;
            float x = safePx - (float)Math.Sin(rad) * safeDistance;
            float y = safePy + (float)Math.Cos(rad) * safeDistance;
            float z = safePz + safeHeight;

            return (x, y, z);
        }

        public static float NormalizeYawOffset(float yawDeg)
        {
            float safeYaw = SanitizeFinite(yawDeg);
            float normalized = ((safeYaw % 360f) + 540f) % 360f - 180f;
            return normalized;
        }

        public static CreatorFocusParameters GetFocusParameters(CreatorCameraFocus focus)
        {
            if (focus == CreatorCameraFocus.Face)
            {
                return new CreatorFocusParameters(
                    distance: 0.85f,
                    heightOffset: 0.03f,
                    lookHeightOffset: 0.01f,
                    fieldOfView: 38.0f);
            }

            return new CreatorFocusParameters(
                distance: 2.40f,
                heightOffset: 0.25f,
                lookHeightOffset: 0.10f,
                fieldOfView: 45.0f);
        }

        private static float SanitizeFinite(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        }
    }
}
