using System;
using System.Collections.Generic;

namespace EvoV.Interiors
{
    /// <summary>
    /// Action resolved when the player stands at an exterior building/apartment entry point.
    /// </summary>
    public enum BuildingEntryAction
    {
        None = 0,
        Locked = 1,
        DirectEnter = 2,
        OpenUnitSelector = 3
    }

    /// <summary>
    /// One accessible apartment/unit option shown in the multi-unit building picker.
    /// </summary>
    public sealed class BuildingUnitChoice
    {
        public BuildingUnitChoice(InteriorSpec spec, PropertyAccessStatus access)
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            Access = access;
        }

        public InteriorSpec Spec { get; }

        public PropertyAccessStatus Access { get; }

        public string AccessBadge => Access switch
        {
            PropertyAccessStatus.Owned => "MILIK",
            PropertyAccessStatus.Rented => "SEWA",
            PropertyAccessStatus.Viewing => "SURVEI",
            _ => "TERKUNCI"
        };
    }

    /// <summary>
    /// Deterministic resolution of an exterior building entry point for the current player access state.
    /// </summary>
    public sealed class BuildingEntryDecision
    {
        public static readonly BuildingEntryDecision Empty = new BuildingEntryDecision(
            BuildingEntryAction.None,
            string.Empty,
            null,
            PropertyAccessStatus.Locked,
            Array.Empty<BuildingUnitChoice>());

        public BuildingEntryDecision(
            BuildingEntryAction action,
            string buildingDisplayName,
            InteriorSpec directTarget,
            PropertyAccessStatus directTargetAccess,
            IReadOnlyList<BuildingUnitChoice> accessibleUnits)
        {
            Action = action;
            BuildingDisplayName = buildingDisplayName ?? string.Empty;
            DirectTarget = directTarget;
            DirectTargetAccess = directTargetAccess;
            AccessibleUnits = accessibleUnits ?? Array.Empty<BuildingUnitChoice>();
        }

        public BuildingEntryAction Action { get; }

        public string BuildingDisplayName { get; }

        public InteriorSpec DirectTarget { get; }

        public PropertyAccessStatus DirectTargetAccess { get; }

        public IReadOnlyList<BuildingUnitChoice> AccessibleUnits { get; }
    }

    /// <summary>
    /// Deduplicated exterior map blip descriptor representing either a single property or a multi-unit building.
    /// </summary>
    public sealed class BuildingBlipSpec
    {
        public BuildingBlipSpec(InteriorPoint3 position, int sprite, int color, bool shortRange, string label)
        {
            Position = position;
            Sprite = sprite;
            Color = color;
            ShortRange = shortRange;
            Label = label ?? string.Empty;
        }

        public InteriorPoint3 Position { get; }

        public int Sprite { get; }

        public int Color { get; }

        public bool ShortRange { get; }

        public string Label { get; }
    }

    /// <summary>
    /// Pure helper for shared-entry multi-unit buildings:
    /// - 0 accessible units -> Locked prompt
    /// - 1 accessible unit  -> DirectEnter (no selector menu)
    /// - 2+ accessible units -> OpenUnitSelector
    /// Also deduplicates exterior blips to 1 blip per building.
    /// </summary>
    public static class InteriorBuildingEntryEvaluator
    {
        public const int ViewingBlipColor = 46;

        public static BuildingEntryDecision EvaluateEntry(
            IReadOnlyList<InteriorSpec> doorsInRange,
            Func<string, PropertyAccessStatus> getPropertyAccess)
        {
            if (doorsInRange == null || doorsInRange.Count == 0)
            {
                return BuildingEntryDecision.Empty;
            }

            InteriorSpec firstValid = null;
            var accessible = new List<BuildingUnitChoice>(doorsInRange.Count);

            for (int i = 0; i < doorsInRange.Count; i++)
            {
                InteriorSpec spec = doorsInRange[i];
                if (spec == null || !spec.IsValid())
                {
                    continue;
                }

                if (firstValid == null)
                {
                    firstValid = spec;
                }

                PropertyAccessStatus access = PropertyAccessStatus.Owned;
                if (spec.IsManagedProperty && getPropertyAccess != null)
                {
                    access = getPropertyAccess(spec.Id);
                }

                if (access != PropertyAccessStatus.Locked)
                {
                    accessible.Add(new BuildingUnitChoice(spec, access));
                }
            }

            if (firstValid == null)
            {
                return BuildingEntryDecision.Empty;
            }

            string buildingDisplayName = firstValid.EffectiveBuildingDisplayName;

            if (accessible.Count == 0)
            {
                return new BuildingEntryDecision(
                    BuildingEntryAction.Locked,
                    buildingDisplayName,
                    null,
                    PropertyAccessStatus.Locked,
                    Array.Empty<BuildingUnitChoice>());
            }

            if (accessible.Count == 1)
            {
                BuildingUnitChoice only = accessible[0];
                return new BuildingEntryDecision(
                    BuildingEntryAction.DirectEnter,
                    buildingDisplayName,
                    only.Spec,
                    only.Access,
                    accessible.AsReadOnly());
            }

            return new BuildingEntryDecision(
                BuildingEntryAction.OpenUnitSelector,
                buildingDisplayName,
                null,
                PropertyAccessStatus.Locked,
                accessible.AsReadOnly());
        }

        public static IReadOnlyList<BuildingBlipSpec> BuildExteriorBlips(
            IReadOnlyList<InteriorSpec> catalog,
            Func<string, PropertyAccessStatus> getPropertyAccess)
        {
            if (catalog == null || catalog.Count == 0)
            {
                return Array.Empty<BuildingBlipSpec>();
            }

            var groupedManaged = new Dictionary<string, List<BuildingUnitChoice>>(StringComparer.OrdinalIgnoreCase);
            var groupOrder = new List<string>();
            var standaloneBlips = new List<BuildingBlipSpec>();

            for (int i = 0; i < catalog.Count; i++)
            {
                InteriorSpec spec = catalog[i];
                if (spec == null || !spec.IsValid())
                {
                    continue;
                }

                if (spec.IsManagedProperty)
                {
                    PropertyAccessStatus access = getPropertyAccess != null
                        ? getPropertyAccess(spec.Id)
                        : PropertyAccessStatus.Owned;

                    if (access == PropertyAccessStatus.Locked)
                    {
                        continue;
                    }

                    string key = spec.EffectiveBuildingKey;
                    if (!groupedManaged.TryGetValue(key, out List<BuildingUnitChoice> bucket))
                    {
                        bucket = new List<BuildingUnitChoice>();
                        groupedManaged[key] = bucket;
                        groupOrder.Add(key);
                    }

                    bucket.Add(new BuildingUnitChoice(spec, access));
                }
                else if (spec.ShowBlip)
                {
                    standaloneBlips.Add(new BuildingBlipSpec(
                        spec.ExteriorEntryPosition,
                        spec.BlipSprite,
                        spec.BlipColor,
                        spec.BlipShortRange,
                        spec.Name));
                }
            }

            var result = new List<BuildingBlipSpec>(groupOrder.Count + standaloneBlips.Count);

            for (int i = 0; i < groupOrder.Count; i++)
            {
                List<BuildingUnitChoice> units = groupedManaged[groupOrder[i]];
                if (units.Count == 1)
                {
                    BuildingUnitChoice single = units[0];
                    int blipColor = single.Spec.BlipColor;
                    bool shortRange = single.Spec.BlipShortRange;
                    string blipName = single.Spec.Name;

                    if (single.Access == PropertyAccessStatus.Viewing)
                    {
                        blipColor = ViewingBlipColor;
                        shortRange = false;
                        blipName = "[Survei] " + single.Spec.Name;
                    }
                    else if (single.Access == PropertyAccessStatus.Rented)
                    {
                        blipName = "[Sewa] " + single.Spec.Name;
                    }

                    result.Add(new BuildingBlipSpec(
                        single.Spec.ExteriorEntryPosition,
                        single.Spec.BlipSprite,
                        blipColor,
                        shortRange,
                        blipName));
                }
                else
                {
                    // Multiple accessible units in the same building -> 1 consolidated building blip.
                    BuildingUnitChoice primary = units[0];
                    bool hasOwned = false;
                    bool hasRented = false;
                    bool hasViewing = false;

                    for (int u = 0; u < units.Count; u++)
                    {
                        if (units[u].Access == PropertyAccessStatus.Owned)
                        {
                            if (!hasOwned)
                            {
                                primary = units[u];
                            }
                            hasOwned = true;
                        }
                        else if (units[u].Access == PropertyAccessStatus.Rented)
                        {
                            if (!hasOwned && !hasRented)
                            {
                                primary = units[u];
                            }
                            hasRented = true;
                        }
                        else if (units[u].Access == PropertyAccessStatus.Viewing)
                        {
                            hasViewing = true;
                        }
                    }

                    int blipColor = (!hasOwned && !hasRented && hasViewing)
                        ? ViewingBlipColor
                        : primary.Spec.BlipColor;
                    bool shortRange = !hasViewing && primary.Spec.BlipShortRange;
                    string buildingTitle = primary.Spec.EffectiveBuildingDisplayName;
                    string label = $"{buildingTitle} ({units.Count} Unit)";

                    result.Add(new BuildingBlipSpec(
                        primary.Spec.ExteriorEntryPosition,
                        primary.Spec.BlipSprite,
                        blipColor,
                        shortRange,
                        label));
                }
            }

            result.AddRange(standaloneBlips);
            return result;
        }
    }
}
