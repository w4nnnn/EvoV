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
    /// High-level functional category for an enterable interior.
    /// </summary>
    public enum InteriorCategory
    {
        Safehouse = 0,
        Public = 1,
        Business = 2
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
    /// Explicit door definition for unlocking a specific GTA V door prop via SET_LOCKED_UNSTREAMED_IN_DOOR_OF_TYPE.
    /// </summary>
    public sealed class InteriorDoorLockSpec
    {
        public InteriorDoorLockSpec(int modelHash, InteriorPoint3 position, float heading = 0.0f)
        {
            ModelHash = modelHash;
            Position = position;
            Heading = heading;
        }

        public int ModelHash { get; }

        public InteriorPoint3 Position { get; }

        public float Heading { get; }

        public bool IsValid()
        {
            return ModelHash != 0 && Position.IsFinite() && !EvoVMath.IsNonFinite(Heading);
        }
    }

    /// <summary>
    /// Data-driven specification for an enterable interior (apartments, safehouses, public walk-ins, and future businesses).
    /// </summary>
    public sealed class InteriorSpec
    {
        public const float DefaultInteractRadiusMeters = 1.8f;
        public const float DefaultWalkInActivationRadiusMeters = 120.0f;
        public const float DefaultDoorUnlockRadiusMeters = 75.0f;
        public const int DefaultSafehouseBlipSprite = 40;
        public const int DefaultSafehouseBlipColor = 2;
        public const int DefaultStashMaxSlots = 60;
        public const float DefaultStashMaxWeightKg = 200.0f;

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
            float interactRadiusMeters = DefaultInteractRadiusMeters,
            IReadOnlyList<string> removedIpls = null,
            InteriorCategory category = InteriorCategory.Safehouse,
            bool showBlip = true,
            float walkInActivationRadiusMeters = DefaultWalkInActivationRadiusMeters,
            float doorUnlockRadiusMeters = DefaultDoorUnlockRadiusMeters,
            IReadOnlyList<int> unlockedDoorSystemHashes = null,
            IReadOnlyList<InteriorDoorLockSpec> unlockedDoors = null,
            InteriorPoint3? stashPosition = null,
            float stashInteractRadiusMeters = DefaultInteractRadiusMeters,
            int stashMaxSlots = DefaultStashMaxSlots,
            float stashMaxWeightKg = DefaultStashMaxWeightKg,
            IReadOnlyList<int> exteriorCullModelHashes = null,
            bool disableOcclusionWhenInside = false,
            PropertyTier propertyTier = PropertyTier.None,
            PropertyAccessMode propertyAccessMode = PropertyAccessMode.None,
            int rentPrice = 0,
            int rentDurationInGameDays = 0,
            int buyPrice = 0,
            string buildingId = null,
            string buildingName = null)
        {
            Id = id ?? string.Empty;
            Name = name ?? string.Empty;
            BuildingId = buildingId ?? string.Empty;
            BuildingName = buildingName ?? string.Empty;
            EntryMode = entryMode;
            ExteriorEntryPosition = exteriorEntryPosition;
            ExteriorExitHeading = exteriorExitHeading;
            InteriorPosition = interiorPosition;
            InteriorSpawnPosition = interiorSpawnPosition;
            InteriorSpawnHeading = interiorSpawnHeading;
            InteriorExitPosition = interiorExitPosition;
            RequiredIpls = requiredIpls ?? Array.Empty<string>();
            RemovedIpls = removedIpls ?? Array.Empty<string>();
            DefaultEntitySets = defaultEntitySets ?? Array.Empty<InteriorEntitySetOption>();
            DisabledEntitySets = disabledEntitySets ?? Array.Empty<string>();
            RequiresMpMap = requiresMpMap;
            BlipSprite = blipSprite;
            BlipColor = blipColor;
            BlipShortRange = blipShortRange;
            InteractRadiusMeters = interactRadiusMeters > 0.25f ? interactRadiusMeters : DefaultInteractRadiusMeters;
            Category = category;
            ShowBlip = showBlip;
            WalkInActivationRadiusMeters = walkInActivationRadiusMeters > 5.0f
                ? walkInActivationRadiusMeters
                : DefaultWalkInActivationRadiusMeters;
            DoorUnlockRadiusMeters = doorUnlockRadiusMeters > 5.0f
                ? doorUnlockRadiusMeters
                : DefaultDoorUnlockRadiusMeters;
            UnlockedDoorSystemHashes = unlockedDoorSystemHashes ?? Array.Empty<int>();
            UnlockedDoors = unlockedDoors ?? Array.Empty<InteriorDoorLockSpec>();
            HasStash = stashPosition.HasValue && stashPosition.Value.IsFinite();
            StashPosition = stashPosition ?? default;
            StashInteractRadiusMeters = stashInteractRadiusMeters > 0.25f ? stashInteractRadiusMeters : DefaultInteractRadiusMeters;
            StashMaxSlots = stashMaxSlots > 0 ? stashMaxSlots : DefaultStashMaxSlots;
            StashMaxWeightKg = stashMaxWeightKg > 1.0f ? stashMaxWeightKg : DefaultStashMaxWeightKg;
            ExteriorCullModelHashes = exteriorCullModelHashes ?? Array.Empty<int>();
            DisableOcclusionWhenInside = disableOcclusionWhenInside;
            PropertyTier = propertyTier;
            PropertyAccessMode = propertyAccessMode;
            RentPrice = Math.Max(0, rentPrice);
            RentDurationInGameDays = Math.Max(0, rentDurationInGameDays);
            BuyPrice = Math.Max(0, buyPrice);
        }

        public string Id { get; }

        public string Name { get; }

        public string BuildingId { get; }

        public string BuildingName { get; }

        public string EffectiveBuildingKey => !string.IsNullOrWhiteSpace(BuildingId) ? BuildingId : Id;

        public string EffectiveBuildingDisplayName => !string.IsNullOrWhiteSpace(BuildingName) ? BuildingName : Name;

        public InteriorEntryMode EntryMode { get; }

        public InteriorCategory Category { get; }

        public InteriorPoint3 ExteriorEntryPosition { get; }

        public float ExteriorExitHeading { get; }

        public InteriorPoint3 InteriorPosition { get; }

        public InteriorPoint3 InteriorSpawnPosition { get; }

        public bool HasStash { get; }

        public InteriorPoint3 StashPosition { get; }

        public float StashInteractRadiusMeters { get; }

        public int StashMaxSlots { get; }

        public float StashMaxWeightKg { get; }

        public float InteriorSpawnHeading { get; }

        public InteriorPoint3 InteriorExitPosition { get; }

        public IReadOnlyList<string> RequiredIpls { get; }

        public IReadOnlyList<string> RemovedIpls { get; }

        public IReadOnlyList<InteriorEntitySetOption> DefaultEntitySets { get; }

        public IReadOnlyList<string> DisabledEntitySets { get; }

        public bool RequiresMpMap { get; }

        public int BlipSprite { get; }

        public int BlipColor { get; }

        public bool BlipShortRange { get; }

        public bool ShowBlip { get; }

        public float InteractRadiusMeters { get; }

        public float WalkInActivationRadiusMeters { get; }

        public float DoorUnlockRadiusMeters { get; }

        public IReadOnlyList<int> UnlockedDoorSystemHashes { get; }

        public IReadOnlyList<InteriorDoorLockSpec> UnlockedDoors { get; }

        public IReadOnlyList<int> ExteriorCullModelHashes { get; }

        public bool DisableOcclusionWhenInside { get; }

        public PropertyTier PropertyTier { get; }

        public PropertyAccessMode PropertyAccessMode { get; }

        public int RentPrice { get; }

        public int RentDurationInGameDays { get; }

        public int BuyPrice { get; }

        public bool IsManagedProperty =>
            Category == InteriorCategory.Safehouse &&
            EntryMode == InteriorEntryMode.Teleport &&
            PropertyAccessMode != PropertyAccessMode.None;

        public bool CanRent =>
            PropertyAccessMode == PropertyAccessMode.RentOnly ||
            PropertyAccessMode == PropertyAccessMode.RentOrBuy;

        public bool CanBuy =>
            PropertyAccessMode == PropertyAccessMode.BuyOnly ||
            PropertyAccessMode == PropertyAccessMode.RentOrBuy;

        public bool HasIplRules => RequiredIpls.Count > 0 || RemovedIpls.Count > 0;

        public bool HasEntitySetRules => DefaultEntitySets.Count > 0 || DisabledEntitySets.Count > 0;

        public bool HasDoorUnlockRules => UnlockedDoorSystemHashes.Count > 0 || UnlockedDoors.Count > 0;

        public bool HasExteriorCulling => ExteriorCullModelHashes.Count > 0 || DisableOcclusionWhenInside;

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
                   !EvoVMath.IsNonFinite(InteractRadiusMeters) &&
                   WalkInActivationRadiusMeters > 5.0f &&
                   !EvoVMath.IsNonFinite(WalkInActivationRadiusMeters) &&
                   DoorUnlockRadiusMeters > 5.0f &&
                   !EvoVMath.IsNonFinite(DoorUnlockRadiusMeters);
        }
    }
}
