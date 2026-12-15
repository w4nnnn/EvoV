using System;
using System.Drawing;
using EvoV.UI;
using GTA.UI;
using Font = GTA.UI.Font;

namespace EvoV.Inventory
{
    /// <summary>
    /// Shared canvas drawing for one inventory slot's item icon. Extracted from
    /// <see cref="InventoryUi"/> so the player grid and the NPC loot window render items
    /// through one implementation.
    /// </summary>
    internal static class InventorySlotPainter
    {
        public static Color GetTypeColor(string type)
        {
            switch (type)
            {
                case ItemDef.TypeWeapon: return Color.FromArgb(255, 239, 68, 68);
                case ItemDef.TypeAmmo: return Color.FromArgb(255, 251, 191, 36);
                case ItemDef.TypeConsumable: return Color.FromArgb(255, 74, 222, 128);
                default: return EvoVUiTheme.AccentTeal;
            }
        }

        /// <summary>
        /// Type-colored initial fallback icon (no asset dependency), matching the existing
        /// player inventory look.
        /// </summary>
        public static void DrawItemIcon(EvoVUiCanvas ui, ItemDef def, float x, float y, float size, Color? tint = null)
        {
            if (ui == null || def == null)
            {
                return;
            }

            Color typeColor = GetTypeColor(def.Type);
            ui.DrawRect(x + 8f, y + 8f, size - 16f, size - 26f, Color.FromArgb(70, typeColor.R, typeColor.G, typeColor.B));
            string initial = string.IsNullOrEmpty(def.Label) ? "?" : def.Label.Substring(0, 1).ToUpperInvariant();
            ui.DrawText(initial, x + size * 0.5f, y + 14f, 0.52f, tint ?? typeColor, Alignment.Center, Font.ChaletComprimeCologne);
        }
    }
}
