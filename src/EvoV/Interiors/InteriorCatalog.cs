using System;
using System.Collections.Generic;

namespace EvoV.Interiors
{
    /// <summary>
    /// Data-driven catalog of enterable interiors in EvoV (apartments, safehouses, and future businesses).
    /// </summary>
    public static class InteriorCatalog
    {
        public const string LowEndApartmentId = "low_end_apartment_strawberry";

        // Reference: context/bob74_ipl/gta_online/house_low_1.lua (GTAOHouseLow1)
        // Interior center: (261.4586, -998.8196, -99.00863)
        // Exterior door: low-end apartment building in Strawberry / Mission Row near Legion Square.
        private static readonly InteriorSpec LowEndApartmentSpec = new InteriorSpec(
            id: LowEndApartmentId,
            name: "Low-End Apartment",
            entryMode: InteriorEntryMode.Teleport,
            exteriorEntryPosition: new InteriorPoint3(292.53f, -1078.74f, 29.40f),
            exteriorExitHeading: 270.0f,
            interiorPosition: new InteriorPoint3(261.4586f, -998.8196f, -99.00863f),
            interiorSpawnPosition: new InteriorPoint3(265.307f, -1002.802f, -99.0086f),
            interiorSpawnHeading: 0.0f,
            interiorExitPosition: new InteriorPoint3(265.845f, -1007.152f, -100.50f),
            requiredIpls: Array.Empty<string>(),
            defaultEntitySets: Array.Empty<InteriorEntitySetOption>(),
            disabledEntitySets: Array.AsReadOnly(new[]
            {
                "Studio_Lo_Strip_A",
                "Studio_Lo_Strip_B",
                "Studio_Lo_Strip_C",
                "Studio_Lo_Booze_A",
                "Studio_Lo_Booze_B",
                "Studio_Lo_Booze_C",
                "Studio_Lo_Smoke_A",
                "Studio_Lo_Smoke_B",
                "Studio_Lo_Smoke_C"
            }),
            requiresMpMap: false,
            blipSprite: InteriorSpec.DefaultSafehouseBlipSprite,
            blipColor: InteriorSpec.DefaultSafehouseBlipColor,
            blipShortRange: true,
            interactRadiusMeters: 1.8f);

        private static readonly IReadOnlyList<InteriorSpec> Specs = Array.AsReadOnly(new[]
        {
            LowEndApartmentSpec
        });

        public static IReadOnlyList<InteriorSpec> All => Specs;

        public static InteriorSpec DefaultTestApartment => LowEndApartmentSpec;

        public static InteriorSpec FindById(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            for (int i = 0; i < Specs.Count; i++)
            {
                if (string.Equals(Specs[i].Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return Specs[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Finds the closest teleport-entry interior whose exterior door is within its interaction radius.
        /// </summary>
        public static InteriorSpec FindExteriorDoorInRange(float x, float y, float z, IReadOnlyList<InteriorSpec> catalog = null)
        {
            if (EvoVMath.IsNonFinite(x) || EvoVMath.IsNonFinite(y) || EvoVMath.IsNonFinite(z))
            {
                return null;
            }

            IReadOnlyList<InteriorSpec> list = catalog ?? Specs;
            InteriorSpec best = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < list.Count; i++)
            {
                InteriorSpec spec = list[i];
                if (spec == null || !spec.IsValid() || spec.EntryMode != InteriorEntryMode.Teleport)
                {
                    continue;
                }

                float radiusSq = spec.InteractRadiusMeters * spec.InteractRadiusMeters;
                float distSq = EvoVMath.DistanceSq(
                    x,
                    y,
                    z,
                    spec.ExteriorEntryPosition.X,
                    spec.ExteriorEntryPosition.Y,
                    spec.ExteriorEntryPosition.Z);

                if (distSq <= radiusSq && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    best = spec;
                }
            }

            return best;
        }

        /// <summary>
        /// Returns true when the given position is within the active interior's exit interaction radius.
        /// </summary>
        public static bool IsWithinExitRange(InteriorSpec activeInterior, float x, float y, float z)
        {
            if (activeInterior == null ||
                !activeInterior.IsValid() ||
                activeInterior.EntryMode != InteriorEntryMode.Teleport ||
                EvoVMath.IsNonFinite(x) ||
                EvoVMath.IsNonFinite(y) ||
                EvoVMath.IsNonFinite(z))
            {
                return false;
            }

            float radiusSq = activeInterior.InteractRadiusMeters * activeInterior.InteractRadiusMeters;
            float distSq = EvoVMath.DistanceSq(
                x,
                y,
                z,
                activeInterior.InteriorExitPosition.X,
                activeInterior.InteriorExitPosition.Y,
                activeInterior.InteriorExitPosition.Z);

            return distSq <= radiusSq;
        }
    }
}
