using System.Drawing;
using EvoV.UI;
using EvoV.UI.Kit;

namespace EvoV.Inventory
{
    /// <summary>
    /// Local Matcha Noir &amp; Hot Pink translucent palette for the inventory and NPC loot HUDs,
    /// backed by centralized <see cref="UiColors"/> tokens.
    /// </summary>
    internal static class InventoryPalette
    {
        // Translucent Matcha Noir dark-glass surfaces delegated to UiColors (single source of truth).
        public static readonly Color Bg = UiColors.Bg;
        public static readonly Color BgSolid = UiColors.BgSolid;
        public static readonly Color SurfaceElevated = UiColors.SurfaceElevated;
        public static readonly Color Surface = UiColors.Surface;
        public static readonly Color Slot = UiColors.Slot;
        public static readonly Color SlotHover = UiColors.SlotHover;
        public static readonly Color SlotActive = UiColors.SlotActive;
        public static readonly Color EmptySlot = UiColors.EmptySlot;
        public static readonly Color BadgeBg = UiColors.BadgeBg;

        // Text and sage/moss outlines.
        public static readonly Color Text = UiColors.Text;
        public static readonly Color TextSecondary = UiColors.TextSecondary;
        public static readonly Color TextMuted = UiColors.TextMuted;
        public static readonly Color Outline = UiColors.Outline;
        public static readonly Color OutlineVariant = UiColors.OutlineVariant;
        public static readonly Color Divider = UiColors.Divider;

        // Hot Pink primary accent and Matcha/Mint green status.
        public static readonly Color Accent = UiColors.Accent;
        public static readonly Color AccentHover = UiColors.AccentHover;
        public static readonly Color OnAccent = UiColors.OnAccent;
        public static readonly Color Success = UiColors.Success;
        public static readonly Color Matcha = UiColors.Matcha;
        public static readonly Color Destructive = UiColors.Destructive;
        public static readonly Color DestructiveHover = UiColors.DestructiveHover;
        public static readonly Color OnDestructive = UiColors.OnDestructive;
        public static readonly Color Warning = UiColors.Warning;

        public static readonly Color ActionDisabledBg = UiColors.DisabledBg;
        public static readonly Color ActionDisabledFg = UiColors.DisabledFg;

        public static readonly Color White = Color.FromArgb(255, 255, 255, 255);

        /// <summary>Subtle fullscreen tint behind the centered translucent HUD card.</summary>
        public static readonly Color Backdrop = UiColors.Backdrop;

        /// <summary>Category color strip for Dark Glass item tiles.</summary>
        public static Color CategoryAccent(ItemDef def)
        {
            if (def == null)
            {
                return UiColors.CatGear;
            }

            if (def.IsMoneyItem)
            {
                return UiColors.CatMoney;
            }

            if (def.IsWeaponType)
            {
                return UiColors.CatWeapon;
            }

            if (def.HealAmount > 0)
            {
                return UiColors.CatMedical;
            }

            if (string.Equals(def.Type, ItemDef.TypeConsumable, System.StringComparison.OrdinalIgnoreCase))
            {
                return UiColors.CatConsumable;
            }

            return UiColors.CatGear;
        }

        /// <summary>Draws a floating Dark Glass surface with subtle border and luminous 1px top-edge sheen.</summary>
        public static void DrawGlassPanel(EvoVUiCanvas ui, float x, float y, float w, float h, Color? fill = null, Color? border = null)
        {
            if (ui == null || w <= 0f || h <= 0f)
            {
                return;
            }

            ui.DrawRect(x, y, w, h, fill ?? UiColors.GlassPanelBg);
            ui.DrawOutline(x, y, w, h, 1f, border ?? UiColors.GlassBorder);
            if (w > 4f && h > 2f)
            {
                ui.DrawRect(x + 1f, y + 1f, w - 2f, 1f, UiColors.GlassSheen);
            }
        }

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

                if (safe >= 999950)
                {
                    return "$999.9K";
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
