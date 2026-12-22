using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace EvoV.Core
{
    public enum CharacterGender
    {
        Male = 0,
        Female = 1
    }

    [DataContract]
    public class HeadBlendData
    {
        [DataMember]
        public int ShapeFirstId { get; set; }

        [DataMember]
        public int ShapeSecondId { get; set; }

        [DataMember]
        public int ShapeThirdId { get; set; }

        [DataMember]
        public int SkinFirstId { get; set; }

        [DataMember]
        public int SkinSecondId { get; set; }

        [DataMember]
        public int SkinThirdId { get; set; }

        [DataMember]
        public float ShapeMix { get; set; } = 0.5f;

        [DataMember]
        public float SkinMix { get; set; } = 0.5f;

        [DataMember]
        public float ThirdMix { get; set; }
    }

    [DataContract]
    public class HeadOverlayEntry
    {
        [DataMember]
        public int Index { get; set; } = 255;

        [DataMember]
        public float Opacity { get; set; } = 1.0f;

        [DataMember]
        public int ColorType { get; set; }

        [DataMember]
        public int ColorId { get; set; }

        [DataMember]
        public int SecondColorId { get; set; }
    }

    [DataContract]
    public class ComponentVariationEntry
    {
        [DataMember]
        public int DrawableId { get; set; }

        [DataMember]
        public int TextureId { get; set; }

        [DataMember]
        public int PaletteId { get; set; }
    }

    [DataContract]
    public class PropEntry
    {
        [DataMember]
        public int DrawableId { get; set; } = -1;

        [DataMember]
        public int TextureId { get; set; }
    }

    [DataContract]
    public class CharacterAppearance
    {
        public const int MicroMorphCount = 20;
        public const int OverlayCount = 13;
        public const int ComponentCount = 12;
        public const int PropCount = 9;

        [DataMember]
        public HeadBlendData HeadBlend { get; set; } = new HeadBlendData();

        [DataMember]
        public float[] MicroMorphs { get; set; } = new float[MicroMorphCount];

        [DataMember]
        public int HairDrawable { get; set; }

        [DataMember]
        public int HairTexture { get; set; }

        [DataMember]
        public int HairColor { get; set; }

        [DataMember]
        public int HairHighlightColor { get; set; }

        [DataMember]
        public int EyeColor { get; set; }

        [DataMember]
        public HeadOverlayEntry[] Overlays { get; set; } = new HeadOverlayEntry[OverlayCount];

        [DataMember]
        public ComponentVariationEntry[] Components { get; set; } = new ComponentVariationEntry[ComponentCount];

        [DataMember]
        public PropEntry[] Props { get; set; } = new PropEntry[PropCount];

        /// <summary>
        /// Creates a fully initialized appearance container with disabled overlays and empty prop slots.
        /// </summary>
        public static CharacterAppearance CreateDefault()
        {
            var overlays = new HeadOverlayEntry[OverlayCount];
            for (int i = 0; i < overlays.Length; i++)
            {
                overlays[i] = new HeadOverlayEntry { Index = 255, Opacity = 1.0f };
            }

            var components = new ComponentVariationEntry[ComponentCount];
            for (int i = 0; i < components.Length; i++)
            {
                components[i] = new ComponentVariationEntry();
            }

            var props = new PropEntry[PropCount];
            for (int i = 0; i < props.Length; i++)
            {
                props[i] = new PropEntry { DrawableId = -1, TextureId = 0 };
            }

            return new CharacterAppearance
            {
                HeadBlend = new HeadBlendData { ShapeMix = 0.5f, SkinMix = 0.5f, ThirdMix = 0.0f },
                MicroMorphs = new float[MicroMorphCount],
                Overlays = overlays,
                Components = components,
                Props = props
            };
        }
    }

    [DataContract]
    public class WeaponLoadoutEntry
    {
        [DataMember]
        public uint WeaponHash { get; set; }

        [DataMember]
        public int Ammo { get; set; }

        [DataMember]
        public int TintIndex { get; set; }

        [DataMember]
        public List<uint> Components { get; set; } = new List<uint>();
    }

    [DataContract]
    public class CharacterStatsData
    {
        [DataMember]
        public int Deaths { get; set; }

        [DataMember]
        public long PlayTimeSeconds { get; set; }
    }

    /// <summary>
    /// Persistent profile state for an isolated EvoV Sandbox freemode character.
    /// </summary>
    [DataContract]
    public class CharacterProfile
    {
        [DataMember]
        public string Id { get; set; } = string.Empty;

        [DataMember]
        public string Name { get; set; } = string.Empty;

        [DataMember]
        public CharacterGender Gender { get; set; }

        [DataMember]
        public CharacterAppearance Appearance { get; set; } = CharacterAppearance.CreateDefault();

        [DataMember]
        public int Cash { get; set; }

        [DataMember]
        public int BankBalance { get; set; }

        [DataMember]
        public int Health { get; set; } = 200;

        [DataMember]
        public int Armor { get; set; }

        [DataMember]
        public float Hunger { get; set; } = 100f;

        [DataMember]
        public float Thirst { get; set; } = 100f;

        [DataMember]
        public float Energy { get; set; } = 100f;

        [DataMember]
        public float SpawnX { get; set; }

        [DataMember]
        public float SpawnY { get; set; }

        [DataMember]
        public float SpawnZ { get; set; }

        [DataMember]
        public float SpawnHeading { get; set; }

        /// <summary>
        /// Managed teleport interior ID if the character last saved while inside an interior,
        /// or empty string when outdoors. Used to restore IPLs and exit prompts on rejoin.
        /// </summary>
        [DataMember]
        public string ActiveInteriorId { get; set; } = string.Empty;

        [DataMember]
        public List<WeaponLoadoutEntry> Weapons { get; set; } = new List<WeaponLoadoutEntry>();

        [DataMember]
        public CharacterStatsData Stats { get; set; } = new CharacterStatsData();

        [DataMember]
        public bool IsInitialized { get; set; }

        [DataMember]
        public string CreatedUtc { get; set; } = string.Empty;

        [DataMember]
        public string UpdatedUtc { get; set; } = string.Empty;

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            Health = 200;
            Hunger = 100f;
            Thirst = 100f;
            Energy = 100f;
            ActiveInteriorId = string.Empty;
        }

        /// <summary>
        /// Creates a new Hardcore Sandbox character profile starting with $0 cash and empty hands.
        /// </summary>
        public static CharacterProfile CreateNewHardcore(
            string id,
            string name,
            CharacterGender gender,
            SpawnPointPreset spawn)
        {
            SpawnPointPreset targetSpawn = spawn ?? SpawnPresets.Default;
            string nowUtc = DateTime.UtcNow.ToString("O");

            return new CharacterProfile
            {
                Id = id ?? string.Empty,
                Name = string.IsNullOrWhiteSpace(name) ? "Nomad" : name,
                Gender = gender,
                Appearance = CharacterAppearance.CreateDefault(),
                Cash = 0,
                Health = 200,
                Armor = 0,
                Hunger = 100f,
                Thirst = 100f,
                Energy = 100f,
                SpawnX = targetSpawn.X,
                SpawnY = targetSpawn.Y,
                SpawnZ = targetSpawn.Z,
                SpawnHeading = targetSpawn.Heading,
                Weapons = new List<WeaponLoadoutEntry>(),
                Stats = new CharacterStatsData(),
                IsInitialized = false,
                CreatedUtc = nowUtc,
                UpdatedUtc = nowUtc
            };
        }
    }
}
