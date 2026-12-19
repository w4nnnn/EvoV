using System;
using System.Collections.Generic;

namespace EvoV.Interiors
{
    /// <summary>
    /// Runtime-independent 3D coordinate used by interior specifications.
    /// </summary>
    public readonly struct InteriorPoint3
    {
        public InteriorPoint3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }

        public bool IsFinite()
        {
            return !EvoVMath.IsNonFinite(X) && !EvoVMath.IsNonFinite(Y) && !EvoVMath.IsNonFinite(Z);
        }

        public float DistanceTo(float x, float y, float z)
        {
            return EvoVMath.Distance(X, Y, Z, x, y, z);
        }

        public float DistanceTo(InteriorPoint3 other)
        {
            return EvoVMath.Distance(X, Y, Z, other.X, other.Y, other.Z);
        }
    }

    /// <summary>
    /// Defines how the player transitions into an interior.
    /// </summary>
    public enum InteriorEntryMode
    {
        Teleport = 0,
        WalkIn = 1
    }

    /// <summary>
    /// Optional interior entity set entry with optional color/tint index for property upgrades.
    /// </summary>
    public sealed class InteriorEntitySetOption
    {
        public InteriorEntitySetOption(string name, int? tintIndex = null)
        {
            Name = name ?? string.Empty;
            TintIndex = tintIndex;
        }

        public string Name { get; }

        public int? TintIndex { get; }
    }

    /// <summary>
    /// Data-driven specification for an enterable interior (apartments, safehouses, future businesses).
    /// </summary>
    public sealed class InteriorSpec
    {
        public const float DefaultInteractRadiusMeters = 1.8f;
        public const int DefaultSafehouseBlipSprite = 40;
        public const int DefaultSafehouseBlipColor = 2;

        public InteriorSpec(
            string id,
            string name,
            InteriorEntryMode entryMode,
            InteriorPoint3 exteriorEntryPosition,
            float exteriorExitHeading,
            InteriorPoint3 interiorPosition,
            InteriorPoint3 interiorSpawnPosition,
            float interiorSpawnHeading,
            InteriorPoint3 interiorExitPosition,
            IReadOnlyList<string> requiredIpls = null,
            IReadOnlyList<InteriorEntitySetOption> defaultEntitySets = null,
            IReadOnlyList<string> disabledEntitySets = null,
            bool requiresMpMap = false,
            int blipSprite = DefaultSafehouseBlipSprite,
            int blipColor = DefaultSafehouseBlipColor,
            bool blipShortRange = true,
            float interactRadiusMeters = DefaultInteractRadiusMeters)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            EntryMode = entryMode;
            ExteriorEntryPosition = exteriorEntryPosition;
            ExteriorExitHeading = exteriorExitHeading;
            InteriorPosition = interiorPosition;
            InteriorSpawnPosition = interiorSpawnPosition;
            InteriorSpawnHeading = interiorSpawnHeading;
            InteriorExitPosition = interiorExitPosition;
            RequiredIpls = requiredIpls ?? Array.Empty<string>();
            DefaultEntitySets = defaultEntitySets ?? Array.Empty<InteriorEntitySetOption>();
            DisabledEntitySets = disabledEntitySets ?? Array.Empty<string>();
            RequiresMpMap = requiresMpMap;
            BlipSprite = blipSprite;
            BlipColor = blipColor;
            BlipShortRange = blipShortRange;
            InteractRadiusMeters = interactRadiusMeters > 0.25f ? interactRadiusMeters : DefaultInteractRadiusMeters;
        }

        public string Id { get; }

        public string Name { get; }

        public InteriorEntryMode EntryMode { get; }

        public InteriorPoint3 ExteriorEntryPosition { get; }

        public float ExteriorExitHeading { get; }

        public InteriorPoint3 InteriorPosition { get; }

        public InteriorPoint3 InteriorSpawnPosition { get; }

        public float InteriorSpawnHeading { get; }

        public InteriorPoint3 InteriorExitPosition { get; }

        public IReadOnlyList<string> RequiredIpls { get; }

        public IReadOnlyList<InteriorEntitySetOption> DefaultEntitySets { get; }

        public IReadOnlyList<string> DisabledEntitySets { get; }

        public bool RequiresMpMap { get; }

        public int BlipSprite { get; }

        public int BlipColor { get; }

        public bool BlipShortRange { get; }

        public float InteractRadiusMeters { get; }

        public bool IsValid()
        {
            return !string.IsNullOrWhiteSpace(Id) &&
                   !string.IsNullOrWhiteSpace(Name) &&
                   ExteriorEntryPosition.IsFinite() &&
                   !EvoVMath.IsNonFinite(ExteriorExitHeading) &&
                   InteriorPosition.IsFinite() &&
                   InteriorSpawnPosition.IsFinite() &&
                   !EvoVMath.IsNonFinite(InteriorSpawnHeading) &&
                   InteriorExitPosition.IsFinite() &&
                   InteractRadiusMeters > 0.25f &&
                   !EvoVMath.IsNonFinite(InteractRadiusMeters);
        }
    }
}
