using System.Drawing;
using EvoV.UI;

namespace EvoV.Inventory
{
    /// <summary>
    /// Local Matcha Noir &amp; Hot Pink translucent palette for the inventory and NPC loot HUDs,
    /// documented in DESIGN.md Section 2.4.
    /// </summary>
    internal static class InventoryPalette
    {
        // Translucent Matcha Noir dark-glass surfaces so the 3D world remains visible behind the HUD.
        public static readonly Color Bg = Color.FromArgb(165, 16, 20, 17);            // card shell #101411 (~65%)
        public static readonly Color BgSolid = Color.FromArgb(215, 16, 20, 17);       // preview / badge box #101411
        public static readonly Color SurfaceElevated = Color.FromArgb(145, 20, 26, 22); // grid container #141A16 (~57%)
        public static readonly Color Surface = Color.FromArgb(175, 26, 33, 28);        // panels / pills #1A211C (~69%)
        public static readonly Color Slot = Color.FromArgb(185, 32, 41, 35);           // occupied slot #202923 (~73%)
        public static readonly Color SlotHover = Color.FromArgb(215, 42, 54, 46);      // hovered slot #2A362E
        public static readonly Color SlotActive = Color.FromArgb(230, 52, 67, 57);     // selected slot #344339
        public static readonly Color EmptySlot = Color.FromArgb(75, 16, 20, 17);       // empty slot #101411 (~29%)
        public static readonly Color BadgeBg = Color.FromArgb(215, 14, 18, 15);        // qty pill #0E120F (~84%)

        // Text and sage/moss outlines.
        public static readonly Color Text = Color.FromArgb(255, 232, 238, 232);        // #E8EEE8
        public static readonly Color TextSecondary = Color.FromArgb(255, 191, 214, 190); // #BFD6BE (soft mint)
        public static readonly Color TextMuted = Color.FromArgb(255, 134, 156, 137);   // #869C89 (muted sage)
        public static readonly Color Outline = Color.FromArgb(255, 103, 156, 63);      // #679C3F (matcha green hover)
        public static readonly Color OutlineVariant = Color.FromArgb(255, 68, 89, 73); // #445949 (moss border)
        public static readonly Color Divider = Color.FromArgb(153, 68, 89, 73);        // #445949 / 60%

        // Hot Pink primary accent and Matcha/Mint green status.
        public static readonly Color Accent = Color.FromArgb(255, 255, 75, 136);       // #FF4B88
        public static readonly Color AccentHover = Color.FromArgb(255, 255, 110, 158); // #FF6E9E
        public static readonly Color OnAccent = Color.FromArgb(255, 27, 0, 11);        // #1B000B
        public static readonly Color Success = Color.FromArgb(255, 124, 232, 117);     // #7CE875 (mint-matcha)
        public static readonly Color Matcha = Color.FromArgb(255, 103, 156, 63);       // #679C3F (rich matcha)
        public static readonly Color Destructive = Color.FromArgb(255, 147, 0, 10);    // #93000A
        public static readonly Color DestructiveHover = Color.FromArgb(255, 185, 28, 28);
        public static readonly Color OnDestructive = Color.FromArgb(255, 255, 218, 214); // #FFDAD6
        public static readonly Color Warning = Color.FromArgb(255, 255, 180, 171);     // #FFB4AB

        public static readonly Color ActionDisabledBg = Color.FromArgb(255, 34, 42, 36);
        public static readonly Color ActionDisabledFg = Color.FromArgb(255, 108, 124, 112);

        public static readonly Color White = Color.FromArgb(255, 255, 255, 255);

        /// <summary>Subtle fullscreen tint behind the centered translucent HUD card.</summary>
        public static readonly Color Backdrop = Color.FromArgb(70, 8, 12, 9);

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

        /// <summary>Contextual primary action label matching the reference HUD.</summary>
        public static string ActionLabel(ItemDef def)
        {
            if (def == null || !def.Useable)
            {
                return "TIDAK DAPAT DIPAKAI";
            }

            if (def.IsWeaponType)
            {
                return "LENGKAPI";
            }

            if (def.ArmorAmount > 0)
            {
                return "PASANG ARMOR";
            }

            if (def.HealAmount > 0)
            {
                return "GUNAKAN";
            }

            return "PAKAI";
        }

        /// <summary>Compact cash text, e.g. <c>$24,580</c>.</summary>
        public static string Cash(int value)
        {
            return "$" + System.Math.Max(0, value).ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Compact cell badge text: <c>$1.2K</c> for currency items, <c>x12</c> for normal stacks.</summary>
        public static string FormatCellBadge(ItemDef def, int amount)
        {
            if (def != null && def.IsMoneyItem)
            {
                int safe = System.Math.Max(0, amount);
                if (safe >= 1000000)
                {
                    return string.Format(System.Globalization.CultureInfo.InvariantCulture, "${0:0.#}M", safe / 1000000.0);
                }

                if (safe >= 1000)
                {
                    return string.Format(System.Globalization.CultureInfo.InvariantCulture, "${0:0.#}K", safe / 1000.0);
                }

                return "$" + safe.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return amount > 999 ? "999+" : "x" + System.Math.Max(1, amount);
        }

        /// <summary>Detailed quantity text for inspectors and selection bars.</summary>
        public static string FormatDetailQuantity(ItemDef def, int amount)
        {
            return def != null && def.IsMoneyItem ? Cash(amount) : "x" + amount;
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

        /// <summary>Single-unit weight formatted cleanly in kg or g.</summary>
        public static string UnitWeight(float weightGrams)
        {
            if (weightGrams >= 1000f)
            {
                return string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "{0:0.0} kg",
                    weightGrams / 1000f);
            }

            return string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{0:0} g",
                weightGrams);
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

        /// <summary>Draws a crisp pixel-aligned left chevron without relying on font glyphs.</summary>
        public static void DrawChevronLeft(EvoVUiCanvas ui, float x, float y, Color color)
        {
            if (ui == null)
            {
                return;
            }

            ui.DrawRect(x + 5f, y + 0f, 2f, 2f, color);
            ui.DrawRect(x + 3f, y + 2f, 2f, 2f, color);
            ui.DrawRect(x + 1f, y + 4f, 2f, 3f, color);
            ui.DrawRect(x + 3f, y + 7f, 2f, 2f, color);
            ui.DrawRect(x + 5f, y + 9f, 2f, 2f, color);
        }

        /// <summary>Draws a minimal backpack emblem using primitives.</summary>
        public static void DrawBackpackGlyph(EvoVUiCanvas ui, float x, float y, Color color)
        {
            if (ui == null)
            {
                return;
            }

            ui.DrawOutline(x + 4f, y + 0f, 8f, 4f, 1.5f, color);
            ui.DrawOutline(x + 1f, y + 3f, 14f, 13f, 1.5f, color);
            ui.DrawRect(x + 4f, y + 8f, 8f, 2f, color);
        }

        /// <summary>Draws a minimal target/search emblem using primitives.</summary>
        public static void DrawTargetGlyph(EvoVUiCanvas ui, float x, float y, Color color)
        {
            if (ui == null)
            {
                return;
            }

            ui.DrawOutline(x + 1f, y + 1f, 12f, 12f, 1.5f, color);
            ui.DrawRect(x + 6f, y + 5f, 2f, 4f, color);
            ui.DrawRect(x + 5f, y + 6f, 4f, 2f, color);
            ui.DrawRect(x + 12f, y + 12f, 3f, 3f, color);
        }
    }
}
