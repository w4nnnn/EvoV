using System;
using EvoV.Core;

namespace EvoV.UI
{
    /// <summary>
    /// Normalized 0..1 values for the unified EvoV survival status HUD
    /// (Health, Armor, Hunger, Thirst, Energy).
    /// </summary>
    public readonly struct SurvivalHudSnapshot
    {
        public SurvivalHudSnapshot(
            float healthNorm,
            float armorNorm,
            float hungerNorm,
            float thirstNorm,
            float energyNorm)
        {
            HealthNorm = EvoVMath.ClampFloat(healthNorm, 0f, 1f);
            ArmorNorm = EvoVMath.ClampFloat(armorNorm, 0f, 1f);
            HungerNorm = EvoVMath.ClampFloat(hungerNorm, 0f, 1f);
            ThirstNorm = EvoVMath.ClampFloat(thirstNorm, 0f, 1f);
            EnergyNorm = EvoVMath.ClampFloat(energyNorm, 0f, 1f);
        }

        public float HealthNorm { get; }

        public float ArmorNorm { get; }

        public float HungerNorm { get; }

        public float ThirstNorm { get; }

        public float EnergyNorm { get; }

        /// <summary>
        /// Normalizes GTA V ped health where <= 100 is dead and 200 is standard full health.
        /// </summary>
        public static float NormalizeHealth(int health, int maxHealth)
        {
            const int deadFloor = 100;
            int effectiveMax = maxHealth > deadFloor ? maxHealth : 200;
            if (health <= deadFloor)
            {
                return 0f;
            }

            if (health >= effectiveMax)
            {
                return 1f;
            }

            return (float)(health - deadFloor) / (effectiveMax - deadFloor);
        }

        /// <summary>
        /// Normalizes a 0..100 stat (armor, hunger, thirst, energy) to 0..1, sanitizing non-finite values.
        /// </summary>
        public static float NormalizePercent(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return 0f;
            }

            return EvoVMath.ClampFloat(value / 100f, 0f, 1f);
        }

        public static SurvivalHudSnapshot FromValues(
            int health,
            int maxHealth,
            int armor,
            float hunger,
            float thirst,
            float energy)
        {
            return new SurvivalHudSnapshot(
                NormalizeHealth(health, maxHealth),
                NormalizePercent(armor),
                NormalizePercent(hunger),
                NormalizePercent(thirst),
                NormalizePercent(energy));
        }
    }

    public readonly struct VehicleHudSnapshot
    {
        public VehicleHudSnapshot(
            float engineNorm,
            float fuelNorm,
            int speedKmh,
            string gearLabel)
        {
            EngineNorm = EvoVMath.ClampFloat(engineNorm, 0f, 1f);
            FuelNorm = EvoVMath.ClampFloat(fuelNorm, 0f, 1f);
            SpeedKmh = Math.Max(0, speedKmh);
            GearLabel = string.IsNullOrEmpty(gearLabel) ? "N" : gearLabel;
        }

        public float EngineNorm { get; }
        public float FuelNorm { get; }
        public int SpeedKmh { get; }
        public string GearLabel { get; }
        public int EnginePercent => (int)Math.Round(EngineNorm * 100f);
        public int FuelPercent => (int)Math.Round(FuelNorm * 100f);

        /// <summary>
        /// Normalizes GTA V Vehicle.EngineHealth (typically 0..1000, where <= 0 is destroyed/on fire).
        /// </summary>
        public static float NormalizeEngineHealth(float engineHealth)
        {
            if (float.IsNaN(engineHealth) || float.IsInfinity(engineHealth) || engineHealth <= 0f)
            {
                return 0f;
            }

            return EvoVMath.ClampFloat(engineHealth / 1000f, 0f, 1f);
        }

        /// <summary>
        /// Normalizes GTA V Vehicle.FuelLevel against the vehicle's observed tank capacity (default 65f).
        /// </summary>
        public static float NormalizeFuel(float fuelLevel, float tankCapacity = 65f)
        {
            if (float.IsNaN(fuelLevel) || float.IsInfinity(fuelLevel) || fuelLevel <= 0f)
            {
                return 0f;
            }

            float cap = (float.IsNaN(tankCapacity) || float.IsInfinity(tankCapacity) || tankCapacity <= 1f)
                ? 65f
                : tankCapacity;
            return EvoVMath.ClampFloat(fuelLevel / cap, 0f, 1f);
        }

        public static int ComputeSpeedKmh(float speedMetersPerSec)
        {
            if (float.IsNaN(speedMetersPerSec) || float.IsInfinity(speedMetersPerSec) || speedMetersPerSec <= 0f)
            {
                return 0;
            }

            return (int)Math.Round(speedMetersPerSec * 3.6f);
        }

        public static string FormatGearLabel(int currentGear, float speedMetersPerSec)
        {
            int kmh = ComputeSpeedKmh(speedMetersPerSec);
            if (currentGear == 0)
            {
                return kmh >= 2 ? "R" : "N";
            }

            if (currentGear < 0)
            {
                return "R";
            }

            return currentGear.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Converts GTA V heading degrees (0=N, 90=W, 180=S, 270=E) to 8-point compass label.
        /// </summary>
        public static string FormatCompassHeading(float headingDegrees)
        {
            if (float.IsNaN(headingDegrees) || float.IsInfinity(headingDegrees))
            {
                return "N";
            }

            float norm = headingDegrees % 360f;
            if (norm < 0f)
            {
                norm += 360f;
            }

            // GTA V heading increases counter-clockwise: 0=N, 45=NW, 90=W, 135=SW, 180=S, 225=SE, 270=E, 315=NE
            int idx = ((int)Math.Floor((norm + 22.5f) / 45f)) & 7;
            switch (idx)
            {
                case 0: return "N";
                case 1: return "NW";
                case 2: return "W";
                case 3: return "SW";
                case 4: return "S";
                case 5: return "SE";
                case 6: return "E";
                default: return "NE";
            }
        }
    }
}
