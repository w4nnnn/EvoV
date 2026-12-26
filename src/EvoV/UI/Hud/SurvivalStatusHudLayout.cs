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

    public readonly struct HudBarRect
    {
        public HudBarRect(float x, float y, float w, float h)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
        }

        public float X { get; }
        public float Y { get; }
        public float W { get; }
        public float H { get; }
    }

    public readonly struct SurvivalStatusHudLayout
    {
        public const float MinimapWidthPx = 274f;
        public const float MinimapGapPx = 12f;
        public const float BarWidthPx = 186f;
        public const float PrimaryBarHeightPx = 22f;
        public const float NeedBarHeightPx = 18f;
        public const float RowGapPx = 4f;
        public const float GroupGapPx = 6f;
        /// <summary>
        /// Upward lift above GTA V's safe-zone bottom so the 5-bar stack aligns flush with the
        /// visible minimap bottom edge once native health/armor bars are hidden.
        /// </summary>
        public const float BottomOffsetPx = 22f;

        public SurvivalStatusHudLayout(
            HudBarRect healthBar,
            HudBarRect armorBar,
            HudBarRect hungerBar,
            HudBarRect thirstBar,
            HudBarRect energyBar)
        {
            HealthBar = healthBar;
            ArmorBar = armorBar;
            HungerBar = hungerBar;
            ThirstBar = thirstBar;
            EnergyBar = energyBar;
        }

        public HudBarRect HealthBar { get; }
        public HudBarRect ArmorBar { get; }
        public HudBarRect HungerBar { get; }
        public HudBarRect ThirstBar { get; }
        public HudBarRect EnergyBar { get; }

        public float TotalHeight =>
            (PrimaryBarHeightPx * 2f) +
            RowGapPx +
            GroupGapPx +
            (NeedBarHeightPx * 3f) +
            (RowGapPx * 2f);

        /// <summary>
        /// Computes the 5-bar block positioned to the right of the native bottom-left minimap,
        /// aligned with its bottom edge in LemonUI's 1080p-scaled coordinate space.
        /// </summary>
        public static SurvivalStatusHudLayout Compute(
            float safeBottomLeftX,
            float safeBottomLeftY,
            float aspectRatio)
        {
            float safeAspect = (float.IsNaN(aspectRatio) || float.IsInfinity(aspectRatio) || aspectRatio < 1f)
                ? (16f / 9f)
                : aspectRatio;
            float screenW = 1080f * safeAspect;

            float leftX = (float.IsNaN(safeBottomLeftX) || float.IsInfinity(safeBottomLeftX))
                ? 28f
                : EvoVMath.ClampFloat(safeBottomLeftX, 0f, screenW * 0.25f);
            float bottomY = (float.IsNaN(safeBottomLeftY) || float.IsInfinity(safeBottomLeftY))
                ? 1052f
                : EvoVMath.ClampFloat(safeBottomLeftY, 200f, 1080f);

            float x = Math.Min(leftX + MinimapWidthPx + MinimapGapPx, Math.Max(0f, screenW - BarWidthPx - 12f));

            float energyY = bottomY - BottomOffsetPx - NeedBarHeightPx;
            float thirstY = energyY - RowGapPx - NeedBarHeightPx;
            float hungerY = thirstY - RowGapPx - NeedBarHeightPx;
            float armorY = hungerY - GroupGapPx - PrimaryBarHeightPx;
            float healthY = armorY - RowGapPx - PrimaryBarHeightPx;

            return new SurvivalStatusHudLayout(
                new HudBarRect(x, healthY, BarWidthPx, PrimaryBarHeightPx),
                new HudBarRect(x, armorY, BarWidthPx, PrimaryBarHeightPx),
                new HudBarRect(x, hungerY, BarWidthPx, NeedBarHeightPx),
                new HudBarRect(x, thirstY, BarWidthPx, NeedBarHeightPx),
                new HudBarRect(x, energyY, BarWidthPx, NeedBarHeightPx));
        }
    }

    public readonly struct HudCircleSlot
    {
        public HudCircleSlot(float centerX, float centerY, float diameter)
        {
            CenterX = centerX;
            CenterY = centerY;
            Diameter = diameter;
        }

        public float CenterX { get; }
        public float CenterY { get; }
        public float Diameter { get; }
        public float Radius => Diameter * 0.5f;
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

    /// <summary>
    /// Layout geometry for the Borderless Sharp Shard + Circular Radial HUD:
    /// - Top-left: 5 circular survival rings (Health, Armor | Hunger, Thirst, Energy)
    /// - Bottom-left above minimap: Street + Compass/Speedometer strip, with Engine &amp; Fuel rings above it.
    /// </summary>
    public readonly struct SurvivalRadialHudLayout
    {
        public const float TopLeftMarginX = 24f;
        public const float TopLeftMarginY = 20f;
        public const float PrimaryDiameter = 42f;
        public const float NeedDiameter = 35f;
        public const float RingGap = 8f;
        public const float DividerGap = 6f;

        public const float MinimapWidthPx = 270f;
        public const float MinimapHeightPx = 165f;
        public const float MinimapBottomOffsetPx = 22f;
        public const float StreetStripHeightPx = 26f;
        public const float StreetStripGapPx = 3f;
        public const float VehicleRingDiameter = 34f;
        public const float VehiclePillWidthPx = 104f;
        public const float VehiclePillGapPx = 8f;
        public const float VehicleRowGapPx = 6f;

        public SurvivalRadialHudLayout(
            HudCircleSlot health,
            HudCircleSlot armor,
            float dividerX,
            float dividerTopY,
            float dividerHeight,
            HudCircleSlot hunger,
            HudCircleSlot thirst,
            HudCircleSlot energy,
            HudBarRect streetStrip,
            HudBarRect enginePill,
            HudBarRect fuelPill)
        {
            Health = health;
            Armor = armor;
            DividerX = dividerX;
            DividerTopY = dividerTopY;
            DividerHeight = dividerHeight;
            Hunger = hunger;
            Thirst = thirst;
            Energy = energy;
            StreetStrip = streetStrip;
            EnginePill = enginePill;
            FuelPill = fuelPill;
        }

        public HudCircleSlot Health { get; }
        public HudCircleSlot Armor { get; }
        public float DividerX { get; }
        public float DividerTopY { get; }
        public float DividerHeight { get; }
        public HudCircleSlot Hunger { get; }
        public HudCircleSlot Thirst { get; }
        public HudCircleSlot Energy { get; }
        public HudBarRect StreetStrip { get; }
        public HudBarRect EnginePill { get; }
        public HudBarRect FuelPill { get; }

        public static SurvivalRadialHudLayout Compute(
            float safeTopLeftX,
            float safeTopLeftY,
            float safeBottomLeftX,
            float safeBottomLeftY,
            float aspectRatio)
        {
            float safeAspect = (float.IsNaN(aspectRatio) || float.IsInfinity(aspectRatio) || aspectRatio < 1f)
                ? (16f / 9f)
                : aspectRatio;
            float screenW = 1080f * safeAspect;

            float tlX = (float.IsNaN(safeTopLeftX) || float.IsInfinity(safeTopLeftX))
                ? 28f
                : EvoVMath.ClampFloat(safeTopLeftX, 0f, screenW * 0.25f);
            float tlY = (float.IsNaN(safeTopLeftY) || float.IsInfinity(safeTopLeftY))
                ? 28f
                : EvoVMath.ClampFloat(safeTopLeftY, 0f, 300f);

            float blX = (float.IsNaN(safeBottomLeftX) || float.IsInfinity(safeBottomLeftX))
                ? 28f
                : EvoVMath.ClampFloat(safeBottomLeftX, 0f, screenW * 0.25f);
            float blY = (float.IsNaN(safeBottomLeftY) || float.IsInfinity(safeBottomLeftY))
                ? 1052f
                : EvoVMath.ClampFloat(safeBottomLeftY, 300f, 1080f);

            // Top-left 5 circular survival gauges
            float rowCenterY = tlY + TopLeftMarginY + PrimaryDiameter * 0.5f;
            float cursorX = tlX + TopLeftMarginX;

            var health = new HudCircleSlot(cursorX + PrimaryDiameter * 0.5f, rowCenterY, PrimaryDiameter);
            cursorX += PrimaryDiameter + RingGap;

            var armor = new HudCircleSlot(cursorX + PrimaryDiameter * 0.5f, rowCenterY, PrimaryDiameter);
            cursorX += PrimaryDiameter + DividerGap;

            float dividerX = cursorX;
            const float dividerH = 24f;
            float dividerTopY = rowCenterY - dividerH * 0.5f;
            cursorX += 1f + DividerGap;

            var hunger = new HudCircleSlot(cursorX + NeedDiameter * 0.5f, rowCenterY, NeedDiameter);
            cursorX += NeedDiameter + RingGap;

            var thirst = new HudCircleSlot(cursorX + NeedDiameter * 0.5f, rowCenterY, NeedDiameter);
            cursorX += NeedDiameter + RingGap;

            var energy = new HudCircleSlot(cursorX + NeedDiameter * 0.5f, rowCenterY, NeedDiameter);

            // Bottom-left above native minimap: Street + Compass/Speedometer strip
            float minimapTopY = blY - MinimapBottomOffsetPx - MinimapHeightPx;
            float stripY = Math.Max(120f, minimapTopY - StreetStripGapPx - StreetStripHeightPx);
            var streetStrip = new HudBarRect(blX, stripY, MinimapWidthPx, StreetStripHeightPx);

            // Engine & Fuel radial pills directly above the street strip
            float vehPillY = stripY - VehicleRowGapPx - VehicleRingDiameter;
            var enginePill = new HudBarRect(blX, vehPillY, VehiclePillWidthPx, VehicleRingDiameter);
            var fuelPill = new HudBarRect(blX + VehiclePillWidthPx + VehiclePillGapPx, vehPillY, VehiclePillWidthPx, VehicleRingDiameter);

            return new SurvivalRadialHudLayout(
                health,
                armor,
                dividerX,
                dividerTopY,
                dividerH,
                hunger,
                thirst,
                energy,
                streetStrip,
                enginePill,
                fuelPill);
        }
    }
}
