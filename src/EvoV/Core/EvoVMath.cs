using System;
using System.Collections.Generic;

namespace EvoV
{
    /// <summary>Shared small math and spatial helpers used across modules.</summary>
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

        public static bool IsNonFinite(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value);
        }

        public static int ClampInt(int value, int min, int max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        public static float ClampFloat(float value, float min, float max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        public static float ClampFloat(float value, float min, float max, float fallback)
        {
            if (IsNonFinite(value))
            {
                return fallback;
            }

            return ClampFloat(value, min, max);
        }

        /// <summary>
        /// Returns the closest item to the given 3D coordinates using double-precision squared distance,
        /// or <paramref name="fallback"/> if inputs are non-finite or the list is empty.
        /// </summary>
        public static T FindNearest<T>(
            IReadOnlyList<T> items,
            float x,
            float y,
            float z,
            Func<T, float> getX,
            Func<T, float> getY,
            Func<T, float> getZ,
            T fallback)
        {
            if (items == null || items.Count == 0 || IsNonFinite(x) || IsNonFinite(y) || IsNonFinite(z))
            {
                return fallback;
            }

            T nearest = items[0];
            double bestDistanceSq = DistanceSqDouble(x, y, z, getX(nearest), getY(nearest), getZ(nearest));

            for (int i = 1; i < items.Count; i++)
            {
                T candidate = items[i];
                double distanceSq = DistanceSqDouble(x, y, z, getX(candidate), getY(candidate), getZ(candidate));
                if (distanceSq < bestDistanceSq)
                {
                    bestDistanceSq = distanceSq;
                    nearest = candidate;
                }
            }

            return nearest;
        }

        private static double DistanceSqDouble(float ax, float ay, float az, float bx, float by, float bz)
        {
            double dx = ax - bx;
            double dy = ay - by;
            double dz = az - bz;
            return (dx * dx) + (dy * dy) + (dz * dz);
        }
    }
}
