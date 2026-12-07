using System;
using System.Collections.Generic;

namespace EvoV.AI
{
    public sealed partial class CrimeWitnessAndBoloEngine
    {
        public const float FastEscalationDistanceMeters = 195.0f;

        public static bool EvaluateAppearanceMatch(
            SuspectAppearanceSnapshot bolo,
            SuspectAppearanceSnapshot current,
            float distanceToCopMeters,
            bool playerHoldingFirearm)
        {
            return EvaluateAppearanceMatch(bolo, current, distanceToCopMeters, playerHoldingFirearm, fastEscalation: false);
        }

        public static bool EvaluateAppearanceMatch(
            SuspectAppearanceSnapshot bolo,
            SuspectAppearanceSnapshot current,
            float distanceToCopMeters,
            bool playerHoldingFirearm,
            bool fastEscalation)
        {
            float maxDistance = fastEscalation ? FastEscalationDistanceMeters : GeneralBoloLosMeters;
            int maxChanges = fastEscalation ? 3 : 2;

            if (bolo == null || current == null || float.IsNaN(distanceToCopMeters) || float.IsInfinity(distanceToCopMeters) || distanceToCopMeters < 0f || distanceToCopMeters > maxDistance)
            {
                return false;
            }

            if (playerHoldingFirearm && distanceToCopMeters <= OpenWeaponImmediateIdMeters)
            {
                return true;
            }

            if (bolo.WasInVehicle)
            {
                if (current.WasInVehicle)
                {
                    if (IsSameVehicle(bolo, current))
                    {
                        return true;
                    }

                    if (distanceToCopMeters > CloseRangeDriverCheckMeters)
                    {
                        return false;
                    }

                    return EvaluateClothingAndMaskMatch(bolo, current, maxChanges, distanceToCopMeters);
                }

                return EvaluateClothingAndMaskMatch(bolo, current, maxChanges, distanceToCopMeters);
            }

            return EvaluateClothingAndMaskMatch(bolo, current, maxChanges, distanceToCopMeters);
        }

        private static bool IsSameVehicle(SuspectAppearanceSnapshot bolo, SuspectAppearanceSnapshot current)
        {
            if (bolo.VehicleHandle != 0 && current.VehicleHandle != 0)
            {
                return bolo.VehicleHandle == current.VehicleHandle;
            }

            return bolo.VehicleModelHash != 0 &&
                   bolo.VehicleModelHash == current.VehicleModelHash &&
                   bolo.VehiclePrimaryColor == current.VehiclePrimaryColor &&
                   string.Equals(bolo.VehiclePlate, current.VehiclePlate, StringComparison.OrdinalIgnoreCase);
        }

        private static bool EvaluateClothingAndMaskMatch(SuspectAppearanceSnapshot bolo, SuspectAppearanceSnapshot current)
        {
            return EvaluateClothingAndMaskMatch(bolo, current, 2, 0f);
        }

        private static bool EvaluateClothingAndMaskMatch(SuspectAppearanceSnapshot bolo, SuspectAppearanceSnapshot current, int maxChanges, float distanceToCopMeters)
        {
            // Removing a mask only defeats automatic identification at range; up close a cop
            // can still recognise the suspect from the remaining clothing.
            if (bolo.MaskDrawable > 0 && current.MaskDrawable != bolo.MaskDrawable &&
                distanceToCopMeters > CloseRangeDriverCheckMeters)
            {
                return false;
            }

            int changes = 0;
            if (bolo.ModelHash != current.ModelHash)
            {
                changes++;
            }

            if (bolo.TopDrawable != current.TopDrawable || bolo.TopTexture != current.TopTexture)
            {
                changes++;
            }

            if (bolo.PantsDrawable != current.PantsDrawable || bolo.PantsTexture != current.PantsTexture)
            {
                changes++;
            }

            if (bolo.HatProp != current.HatProp)
            {
                changes++;
            }

            if (bolo.GlassesProp != current.GlassesProp)
            {
                changes++;
            }

            if (bolo.MaskDrawable == 0 && current.MaskDrawable > 0)
            {
                changes++;
            }

            return changes < maxChanges;
        }

        private static bool IsValidSpottedCoord(float? x, float? y, float? z)
        {
            if (!x.HasValue || !y.HasValue || !z.HasValue)
            {
                return false;
            }

            float xv = x.Value;
            float yv = y.Value;
            float zv = z.Value;
            if (float.IsNaN(xv) || float.IsInfinity(xv) ||
                float.IsNaN(yv) || float.IsInfinity(yv) ||
                float.IsNaN(zv) || float.IsInfinity(zv))
            {
                return false;
            }

            return Math.Abs(xv) > 0.01f || Math.Abs(yv) > 0.01f || Math.Abs(zv) > 0.01f;
        }

        private static float DistanceSq(float ax, float ay, float az, float bx, float by, float bz)
        {
            float dx = ax - bx;
            float dy = ay - by;
            float dz = az - bz;
            return (dx * dx) + (dy * dy) + (dz * dz);
        }
    }
}
