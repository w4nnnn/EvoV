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
}
