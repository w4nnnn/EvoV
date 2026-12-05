using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace EvoV.Core
{
    /// <summary>
    /// Represents a starting world location selectable during character creation.
    /// </summary>
    [DataContract]
    public class SpawnPointPreset
    {
        public SpawnPointPreset()
        {
        }

        public SpawnPointPreset(string id, string name, float x, float y, float z, float heading)
        {
            Id = id;
            Name = name;
            X = x;
            Y = y;
            Z = z;
            Heading = heading;
        }

        [DataMember]
        public string Id { get; set; } = string.Empty;

        [DataMember]
        public string Name { get; set; } = string.Empty;

        [DataMember]
        public float X { get; set; }

        [DataMember]
        public float Y { get; set; }

        [DataMember]
        public float Z { get; set; }

        [DataMember]
        public float Heading { get; set; }
    }

    /// <summary>
    /// Preset starting coordinates across Los Santos and Blaine County.
    /// </summary>
    public static class SpawnPresets
    {
        private static readonly IReadOnlyList<SpawnPointPreset> Presets = Array.AsReadOnly(new[]
        {
            new SpawnPointPreset("lsia", "Los Santos International Airport", -1037.74f, -2737.68f, 20.17f, 329.0f),
            new SpawnPointPreset("legion-square", "Legion Square / Downtown", 215.76f, -810.12f, 30.73f, 160.0f),
            new SpawnPointPreset("vespucci-beach", "Vespucci Beach", -1374.88f, -1398.12f, 4.16f, 110.0f),
            new SpawnPointPreset("sandy-shores", "Sandy Shores Airfield", 1747.82f, 3296.81f, 41.15f, 105.0f),
            new SpawnPointPreset("paleto-bay", "Paleto Bay", -244.65f, 6226.40f, 31.49f, 225.0f)
        });

        public static IReadOnlyList<SpawnPointPreset> All => Presets;

        public static SpawnPointPreset Default => Presets[0];
    }
}
