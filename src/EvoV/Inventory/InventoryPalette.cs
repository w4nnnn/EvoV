using System.Drawing;
using EvoV.UI;

namespace EvoV.Inventory
{
    /// <summary>
    /// Local Pink/Black palette for the inventory and NPC loot windows only. Deliberately
    /// separate from <see cref="EvoVUiTheme"/> (Obsidian Glass + Teal) so the hub, creator
    /// and HUD keep their global theme while the two inventory surfaces follow the
    /// docs/referensi-ui design system.
    /// </summary>
    internal static class InventoryPalette
    {
        // Surfaces (dark.container tokens from the reference design system).
        public static readonly Color Bg = Color.FromArgb(255, 13, 14, 16);            // container-lowest
        public static readonly Color Surface = Color.FromArgb(255, 27, 28, 30);        // container-low
        public static readonly Color Slot = Color.FromArgb(255, 31, 32, 34);           // container
        public static readonly Color SlotHover = Color.FromArgb(255, 41, 42, 44);      // container-high
        public static readonly Color SlotActive = Color.FromArgb(255, 52, 53, 55);     // container-highest
        public static readonly Color EmptySlot = Color.FromArgb(102, 13, 14, 16);      // container-lowest / 40

        // Text and outlines.
        public static readonly Color Text = Color.FromArgb(255, 227, 226, 228);        // on-surface
        public static readonly Color TextSecondary = Color.FromArgb(255, 225, 190, 196); // on-surface-variant
        public static readonly Color Outline = Color.FromArgb(255, 169, 137, 143);     // outline
        public static readonly Color OutlineVariant = Color.FromArgb(255, 90, 64, 69); // outline-variant
        public static readonly Color Divider = Color.FromArgb(153, 90, 64, 69);        // outline-variant / 60

        // Accent and status.
        public static readonly Color Accent = Color.FromArgb(255, 255, 75, 136);
        public static readonly Color OnAccent = Color.FromArgb(255, 27, 0, 11);
        public static readonly Color Success = Color.FromArgb(255, 96, 224, 108);
        public static readonly Color Destructive = Color.FromArgb(255, 147, 0, 10);
        public static readonly Color OnDestructive = Color.FromArgb(255, 255, 218, 214);
        public static readonly Color Warning = Color.FromArgb(255, 255, 180, 171);

        public static readonly Color White = Color.FromArgb(255, 255, 255, 255);

        /// <summary>Semi-transparent fullscreen backdrop behind the floating card.</summary>
        public static readonly Color Backdrop = Color.FromArgb(140, 0, 0, 0);

        /// <summary>Plain uppercase type label matching the reference category chrome.</summary>
        public static string CategoryLabel(string type)
        {
            if (string.Equals(type, ItemDef.TypeWeapon, System.StringComparison.OrdinalIgnoreCase))
            {
                return "SENJATA";
            }

            if (string.Equals(type, ItemDef.TypeConsumable, System.StringComparison.OrdinalIgnoreCase))
            {
                return "KONSUMSI";
            }

            if (string.Equals(type, ItemDef.TypeAmmo, System.StringComparison.OrdinalIgnoreCase))
            {
                return "AMUNISI";
            }

            return "PERLENGKAPAN";
        }

        /// <summary>Compact cash text, e.g. <c>$24,580</c>.</summary>
        public static string Cash(int value)
        {
            return "$" + System.Math.Max(0, value).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Weight text, e.g. <c>14.2 / 45.0 kg</c>.</summary>
        public static string Weight(float currentKg, float maxKg)
        {
            return string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{0:0.0} / {1:0.0} kg",
                currentKg,
                maxKg);
        }

        /// <summary>Single-line effect summary for the inspector stat row.</summary>
        public static string Effect(ItemDef def)
        {
            if (def == null)
            {
                return "-";
            }

            if (def.HealAmount > 0)
            {
                return "+" + def.HealAmount + " HP";
            }

            if (def.ArmorAmount > 0)
            {
                return "+" + def.ArmorAmount + " AP";
            }

            if (def.IsWeaponType)
            {
                return "SENJATA";
            }

            return "-";
        }

        /// <summary>
        /// Dashed 1px border used for empty loot cells, built from short segments.
        /// </summary>
        public static void DrawDashedOutline(
            EvoVUiCanvas ui,
            float x,
            float y,
            float w,
            float h,
            float thickness,
            Color color,
            float dash = 6f,
            float gap = 5f)
        {
            if (ui == null || w <= 0f || h <= 0f)
            {
                return;
            }

            float step = dash + gap;
            for (float px = x; px < x + w; px += step)
            {
                float seg = System.Math.Min(dash, x + w - px);
                ui.DrawRect(px, y, seg, thickness, color);
                ui.DrawRect(px, y + h - thickness, seg, thickness, color);
            }

            for (float py = y; py < y + h; py += step)
            {
                float seg = System.Math.Min(dash, y + h - py);
                ui.DrawRect(x, py, thickness, seg, color);
                ui.DrawRect(x + w - thickness, py, thickness, seg, color);
            }
        }
    }
}
