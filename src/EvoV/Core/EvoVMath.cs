using System;

namespace EvoV
{
    /// <summary>Shared small math helpers used across modules.</summary>
    internal static class EvoVMath
    {
        /// <summary>Squared distance between two 3D points. Cheaper than the root form.</summary>
        public static float DistanceSq(float ax, float ay, float az, float bx, float by, float bz)
        {
            float dx = ax - bx;
            float dy = ay - by;
            float dz = az - bz;
            return (dx * dx) + (dy * dy) + (dz * dz);
        }

        /// <summary>Distance between two 3D points.</summary>
        public static float Distance(float ax, float ay, float az, float bx, float by, float bz)
        {
            return (float)Math.Sqrt(DistanceSq(ax, ay, az, bx, by, bz));
        }
    }
}
