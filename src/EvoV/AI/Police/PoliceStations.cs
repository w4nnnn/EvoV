using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    /// <summary>
    /// Represents a police station / sheriff office across Los Santos and Blaine County.
    /// </summary>
    public sealed class PoliceStation
    {
        public PoliceStation(string name, float x, float y, float z, float heading)
            : this(string.Empty, name, x, y, z, heading)
        {
        }

        public PoliceStation(string id, string name, float x, float y, float z, float heading)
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
    /// Catalog of police stations and nearest-station lookup used to dispatch investigation units.
    /// </summary>
    public static class PoliceStations
    {
        private static readonly IReadOnlyList<PoliceStation> Facilities = Array.AsReadOnly(new[]
        {
            new PoliceStation("mission-row", "Mission Row Police Station", 441.8f, -982.1f, 30.7f, 180.0f),
            new PoliceStation("vespucci", "Vespucci Police Station", -1092.0f, -828.0f, 19.0f, 130.0f),
            new PoliceStation("la-mesa", "La Mesa Police Station", 826.0f, -1290.0f, 28.0f, 270.0f),
            new PoliceStation("vinewood", "Vinewood Police Station", 638.0f, 1.0f, 82.0f, 20.0f),
            new PoliceStation("paleto-bay", "Paleto Bay Sheriff", -449.0f, 6017.0f, 31.7f, 320.0f),
            new PoliceStation("sandy-shores", "Sandy Shores Sheriff", 1853.0f, 3689.0f, 34.0f, 210.0f)
        });

        public static IReadOnlyList<PoliceStation> All => Facilities;

        public static PoliceStation Default => Facilities[0];

        /// <summary>
        /// Returns the closest police station to the specified world coordinates, falling back to <see cref="Default"/> on non-finite input.
        /// </summary>
        public static PoliceStation FindNearest(float x, float y, float z)
        {
            return EvoVMath.FindNearest(Facilities, x, y, z, s => s.X, s => s.Y, s => s.Z, Default);
        }
    }
}
