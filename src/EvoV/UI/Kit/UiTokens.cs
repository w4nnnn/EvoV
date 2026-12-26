using System;
using System.Drawing;

namespace EvoV.UI.Kit
{
    /// <summary>
    /// Semantic visual variants inspired by shadcn/ui.
    /// </summary>
    public enum UiVariant
    {
        Default = 0,
        Secondary = 1,
        Accent = 2,
        Success = 3,
        Warning = 4,
        Destructive = 5,
        Ghost = 6,
        Outline = 7
    }

    /// <summary>
    /// Shared component density presets.
    /// </summary>
    public enum UiSize
    {
        Sm = 0,
        Md = 1,
        Lg = 2
    }

    /// <summary>
    /// Centralized Matcha Noir &amp; Hot Pink color tokens (per DESIGN.md §2.4) shared across EvoV HUDs and menus.
    /// </summary>
    public static class UiColors
    {
        // Translucent Matcha Noir dark-glass surfaces
        public static readonly Color Bg = Color.FromArgb(165, 16, 20, 17);               // #101411 (~65%)
        public static readonly Color BgSolid = Color.FromArgb(215, 16, 20, 17);          // #101411 (~84%)
        public static readonly Color SurfaceElevated = Color.FromArgb(145, 20, 26, 22);  // #141A16 (~57%)
        public static readonly Color Surface = Color.FromArgb(175, 26, 33, 28);          // #1A211C (~69%)
        public static readonly Color Slot = Color.FromArgb(185, 32, 41, 35);             // #202923 (~73%)
        public static readonly Color SlotHover = Color.FromArgb(215, 42, 54, 46);        // #2A362E
        public static readonly Color SlotActive = Color.FromArgb(230, 52, 67, 57);       // #344339
        public static readonly Color EmptySlot = Color.FromArgb(75, 16, 20, 17);         // #101411 (~29%)
        public static readonly Color BadgeBg = Color.FromArgb(215, 14, 18, 15);          // #0E120F (~84%)
        public static readonly Color Backdrop = Color.FromArgb(70, 8, 12, 9);            // #080C09
        public static readonly Color GlassPanelBg = Color.FromArgb(214, 15, 20, 16);     // #0F1410 (~84%) crisp floating panel
        public static readonly Color GlassSlotBg = Color.FromArgb(212, 27, 35, 29);      // #1B231D (~83%) crisp glass tile
        public static readonly Color GlassSheen = Color.FromArgb(16, 232, 238, 232);     // Subtle 1px top-edge sheen
        public static readonly Color GlassBorder = Color.FromArgb(115, 68, 89, 73);      // Understated moss glass stroke
        public static readonly Color GlassBorderHover = Color.FromArgb(205, 103, 156, 63); // Matcha hover stroke
        public static readonly Color AccentSoft = Color.FromArgb(46, 255, 75, 136);      // Soft Hot Pink tint

        // Borderless Persona-inspired shard tokens (Matcha Noir & high-contrast white active)
        public static readonly Color ShardHeaderBg = Color.FromArgb(195, 9, 16, 13);
        public static readonly Color ShardBadgeBg = Color.FromArgb(225, 10, 17, 14);
        public static readonly Color ShardKeyBg = Color.FromArgb(232, 9, 16, 13);
        public static readonly Color ShardBodyBg = Color.FromArgb(218, 14, 24, 19);
        public static readonly Color ShardActiveBg = Color.FromArgb(248, 244, 247, 251);
        public static readonly Color ShardActiveText = Color.FromArgb(255, 10, 17, 14);

        // Text and sage/moss outlines
        public static readonly Color Text = Color.FromArgb(255, 232, 238, 232);          // #E8EEE8
        public static readonly Color TextSecondary = Color.FromArgb(255, 191, 214, 190); // #BFD6BE
        public static readonly Color TextMuted = Color.FromArgb(255, 134, 156, 137);     // #869C89
        public static readonly Color Outline = Color.FromArgb(255, 103, 156, 63);        // #679C3F
        public static readonly Color OutlineVariant = Color.FromArgb(255, 68, 89, 73);   // #445949
        public static readonly Color Divider = Color.FromArgb(153, 68, 89, 73);          // #445949 / 60%

        // Hot Pink primary accent & semantic status colors
        public static readonly Color Accent = Color.FromArgb(255, 255, 75, 136);         // #FF4B88
        public static readonly Color AccentHover = Color.FromArgb(255, 255, 110, 158);   // #FF6E9E
        public static readonly Color OnAccent = Color.FromArgb(255, 27, 0, 11);          // #1B000B
        public static readonly Color Success = Color.FromArgb(255, 124, 232, 117);       // #7CE875
        public static readonly Color Matcha = Color.FromArgb(255, 103, 156, 63);         // #679C3F
        public static readonly Color Destructive = Color.FromArgb(255, 147, 0, 10);      // #93000A
        public static readonly Color DestructiveHover = Color.FromArgb(255, 185, 28, 28); // #B91C1C
        public static readonly Color OnDestructive = Color.FromArgb(255, 255, 218, 214); // #FFDAD6
        public static readonly Color Warning = Color.FromArgb(255, 255, 180, 171);       // #FFB4AB

        // Category accent strips (harmonized with Matcha Noir & Hot Pink)
        public static readonly Color CatWeapon = Color.FromArgb(255, 255, 75, 136);      // #FF4B88 (Hot Pink)
        public static readonly Color CatMedical = Color.FromArgb(255, 124, 232, 117);    // #7CE875 (Mint Success)
        public static readonly Color CatConsumable = Color.FromArgb(255, 137, 212, 207); // #89D4CF (Soft Aqua)
        public static readonly Color CatMoney = Color.FromArgb(255, 103, 156, 63);       // #679C3F (Matcha)
        public static readonly Color CatGear = Color.FromArgb(255, 191, 214, 190);       // #BFD6BE (Sage)

        // Disabled & neutral
        public static readonly Color DisabledBg = Color.FromArgb(255, 34, 42, 36);
        public static readonly Color DisabledFg = Color.FromArgb(255, 108, 124, 112);
        public static readonly Color Transparent = Color.FromArgb(0, 0, 0, 0);
    }

    /// <summary>
    /// Consistent spacing scale in 1080p-normalized UI pixels.
    /// </summary>
    public static class UiSpace
    {
        public const float Xxs = 2f;
        public const float Xs = 4f;
        public const float Sm = 6f;
        public const float Md = 9f;
        public const float Lg = 12f;
        public const float Xl = 16f;
        public const float Xxl = 24f;
    }

    /// <summary>
    /// Shared typography scale tokens for LemonUI ScaledText.
    /// </summary>
    public static class UiType
    {
        public const float Caption = 0.22f;
        public const float Small = 0.24f;
        public const float Body = 0.26f;
        public const float BodyActive = 0.28f;
        public const float Subhead = 0.30f;
        public const float Keycap = 0.33f;
        public const float KeycapActive = 0.38f;
        public const float Title = 0.44f;
    }

    /// <summary>
    /// Zero-allocation motion helpers for staggered slide-in and smooth easing.
    /// </summary>
    public static class UiMotion
    {
        public static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        public static float EaseOutCubic(float t)
        {
            float clamped = Clamp01(t);
            float inv = 1f - clamped;
            return 1f - inv * inv * inv;
        }

        public static float StaggerProgress(int elapsedMs, int index, int staggerMs, int durationMs)
        {
            if (durationMs <= 0)
            {
                return 1f;
            }

            int delay = Math.Max(0, index) * Math.Max(0, staggerMs);
            return Clamp01((elapsedMs - delay) / (float)durationMs);
        }

        public static float SlideInOffset(float progress, float distancePx)
        {
            return -(1f - EaseOutCubic(progress)) * distancePx;
        }
    }

    /// <summary>
    /// Resolved fill, foreground, and border colors for a component state.
    /// </summary>
    public readonly struct UiResolvedColors
    {
        public readonly Color Background;
        public readonly Color Foreground;
        public readonly Color Border;

        public UiResolvedColors(Color background, Color foreground, Color border)
        {
            Background = background;
            Foreground = foreground;
            Border = border;
        }
    }

    /// <summary>
    /// Resolved size metrics for controls and rows.
    /// </summary>
    public readonly struct UiSizeMetrics
    {
        public readonly float Height;
        public readonly float PadX;
        public readonly float TextScale;
        public readonly float KeySize;

        public UiSizeMetrics(float height, float padX, float textScale, float keySize)
        {
            Height = height;
            PadX = padX;
            TextScale = textScale;
            KeySize = keySize;
        }
    }

    /// <summary>
    /// Pure, unit-testable resolver mapping shadcn-style variants and sizes to Matcha Noir tokens.
    /// </summary>
    public static class UiStyleResolver
    {
        public static UiResolvedColors Resolve(
            UiVariant variant,
            bool hovered = false,
            bool active = false,
            bool disabled = false)
        {
            if (disabled)
            {
                return new UiResolvedColors(UiColors.DisabledBg, UiColors.DisabledFg, UiColors.OutlineVariant);
            }

            switch (variant)
            {
                case UiVariant.Accent:
                    return new UiResolvedColors(
                        (hovered || active) ? UiColors.AccentHover : UiColors.Accent,
                        UiColors.OnAccent,
                        UiColors.Accent);

                case UiVariant.Secondary:
                    return new UiResolvedColors(
                        active ? UiColors.SlotActive : (hovered ? UiColors.SlotHover : UiColors.Slot),
                        UiColors.TextSecondary,
                        active ? UiColors.Outline : UiColors.OutlineVariant);

                case UiVariant.Success:
                    return new UiResolvedColors(
                        (hovered || active) ? UiColors.Success : UiColors.Matcha,
                        UiColors.OnAccent,
                        UiColors.Success);

                case UiVariant.Warning:
                    return new UiResolvedColors(
                        UiColors.BadgeBg,
                        UiColors.Warning,
                        UiColors.Warning);

                case UiVariant.Destructive:
                    return new UiResolvedColors(
                        (hovered || active) ? UiColors.DestructiveHover : UiColors.Destructive,
                        UiColors.OnDestructive,
                        UiColors.DestructiveHover);

                case UiVariant.Ghost:
                    return new UiResolvedColors(
                        active ? UiColors.SlotActive : (hovered ? UiColors.Surface : UiColors.Transparent),
                        active ? UiColors.Text : UiColors.TextSecondary,
                        UiColors.Transparent);

                case UiVariant.Outline:
                    return new UiResolvedColors(
                        active ? UiColors.SlotActive : (hovered ? UiColors.Surface : UiColors.BgSolid),
                        UiColors.Text,
                        (hovered || active) ? UiColors.Accent : UiColors.OutlineVariant);

                default:
                    return new UiResolvedColors(
                        active ? UiColors.SlotActive : (hovered ? UiColors.SlotHover : UiColors.Surface),
                        UiColors.Text,
                        active ? UiColors.Accent : UiColors.OutlineVariant);
            }
        }

        public static UiSizeMetrics ResolveSize(UiSize size)
        {
            switch (size)
            {
                case UiSize.Sm:
                    return new UiSizeMetrics(24f, UiSpace.Sm, UiType.Small, 20f);
                case UiSize.Lg:
                    return new UiSizeMetrics(36f, UiSpace.Lg, UiType.Subhead, 28f);
                default:
                    return new UiSizeMetrics(28f, UiSpace.Md, UiType.Body, 22f);
            }
        }
    }
}
