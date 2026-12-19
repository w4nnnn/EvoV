using System;
using System.Drawing;
using System.IO;
using EvoV.UI;
using GTA.UI;
using Font = GTA.UI.Font;

namespace EvoV.Inventory
{
    /// <summary>
    /// Shared canvas drawing for one inventory slot's item icon. Extracted from
    /// <see cref="InventoryUi"/> so the player grid and the NPC loot window render items
    /// through one implementation. Prefers the PNG icon from
    /// <c>scripts/EvoV/inventory/icons/&lt;IconName&gt;.png</c> and falls back to the
    /// type-colored initial when no icon is available.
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
                default: return InventoryPalette.Accent;
            }
        }

        /// <summary>
        /// Resolves the absolute path of an item's PNG icon relative to the items.json
        /// catalog folder, or null when the item has no icon name.
        /// </summary>
        public static string GetIconPath(ItemDef def, string catalogPath)
        {
            if (def == null || string.IsNullOrWhiteSpace(def.IconName) ||
                string.IsNullOrWhiteSpace(catalogPath))
            {
                return null;
            }

            string catalogDir = Path.GetDirectoryName(Path.GetFullPath(catalogPath));
            if (string.IsNullOrEmpty(catalogDir))
            {
                return null;
            }

            return Path.Combine(
                catalogDir,
                "icons",
                def.IconName.Trim() + ".png");
        }

        /// <summary>
        /// Resolves the CustomSprite cursor overlay icon path (<c>icons/cursor.png</c>)
        /// next to the item catalog so the pointer renders above CustomSprite item icons.
        /// </summary>
        public static string GetCursorIconPath(string catalogPath)
        {
            if (string.IsNullOrWhiteSpace(catalogPath))
            {
                return null;
            }

            string catalogDir = Path.GetDirectoryName(Path.GetFullPath(catalogPath));
            if (string.IsNullOrEmpty(catalogDir))
            {
                return null;
            }

            return Path.Combine(catalogDir, "icons", "cursor.png");
        }

        /// <summary>
        /// Draws the item icon: PNG texture when the def has an IconName and the texture
        /// exists, otherwise the type-colored initial fallback (no asset dependency).
        /// </summary>
        public static void DrawItemIcon(EvoVUiCanvas ui, ItemDef def, float x, float y, float size, Color? tint = null, string iconPath = null)
        {
            if (ui == null || def == null)
            {
                return;
            }

            Color typeColor = GetTypeColor(def.Type);
            Color iconTint = tint ?? InventoryPalette.White;

            if (!string.IsNullOrEmpty(iconPath))
            {
                ui.DrawTexture(iconPath, x, y, size, size, iconTint);
                return;
            }

            ui.DrawRect(x + 8f, y + 8f, size - 16f, size - 26f, Color.FromArgb(70, typeColor.R, typeColor.G, typeColor.B));
            string initial = string.IsNullOrEmpty(def.Label) ? "?" : def.Label.Substring(0, 1).ToUpperInvariant();
            ui.DrawText(initial, x + size * 0.5f, y + 14f, 0.52f, typeColor, Alignment.Center, Font.ChaletComprimeCologne);
        }
    }
}
