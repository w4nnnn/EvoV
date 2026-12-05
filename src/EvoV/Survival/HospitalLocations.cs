using System;
using System.Collections.Generic;

namespace EvoV.Survival
{
    /// <summary>
    /// Represents a hospital exterior respawn facility across Los Santos and Blaine County.
    /// </summary>
    public sealed class HospitalLocation
    {
        public HospitalLocation(string name, float x, float y, float z, float heading)
            : this(string.Empty, name, x, y, z, heading)
        {
        }

        public HospitalLocation(string id, string name, float x, float y, float z, float heading)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            X = x;
            Y = y;
            Z = z;
            Heading = heading;
        }

        public string Id { get; }

        public string Name { get; }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }

        public float Heading { get; }
    }

    /// <summary>
    /// Catalog of outdoor hospital respawn locations and nearest-facility lookup.
    /// </summary>
    public static class HospitalLocations
    {
        private static readonly IReadOnlyList<HospitalLocation> Facilities = Array.AsReadOnly(new[]
        {
            new HospitalLocation("pillbox-hill", "Pillbox Hill Medical", 357.43f, -593.36f, 28.79f, 250.0f),
            new HospitalLocation("central-ls", "Central Los Santos Medical", 339.85f, -1394.96f, 32.51f, 50.0f),
            new HospitalLocation("mount-zonah", "Mount Zonah Medical", -449.67f, -340.83f, 34.50f, 80.0f),
            new HospitalLocation("sandy-shores", "Sandy Shores Medical", 1839.41f, 3672.90f, 34.28f, 210.0f),
            new HospitalLocation("paleto-bay", "Paleto Bay Medical", -247.76f, 6331.23f, 32.43f, 315.0f)
        });

        public static IReadOnlyList<HospitalLocation> All => Facilities;

        public static HospitalLocation Default => Facilities[0];

        /// <summary>
        /// Returns the closest hospital facility to the specified world coordinates, falling back to <see cref="Default"/> on non-finite input.
        /// </summary>
        public static HospitalLocation FindNearest(float x, float y, float z)
        {
            if (IsNonFinite(x) || IsNonFinite(y) || IsNonFinite(z))
            {
                return Default;
            }

            HospitalLocation nearest = Facilities[0];
            double bestDistanceSq = DistanceSquared(x, y, z, nearest);

            for (int i = 1; i < Facilities.Count; i++)
            {
                HospitalLocation candidate = Facilities[i];
                double distanceSq = DistanceSquared(x, y, z, candidate);
                if (distanceSq < bestDistanceSq)
                {
                    bestDistanceSq = distanceSq;
                    nearest = candidate;
                }
            }

            return nearest;
        }

        private static double DistanceSquared(float x, float y, float z, HospitalLocation hospital)
        {
            double dx = x - hospital.X;
            double dy = y - hospital.Y;
            double dz = z - hospital.Z;
            return (dx * dx) + (dy * dy) + (dz * dz);
        }

        private static bool IsNonFinite(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value);
        }
    }
}
