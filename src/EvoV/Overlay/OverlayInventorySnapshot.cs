using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EvoV.Inventory;

namespace EvoV.Overlay
{
    /// <summary>
    /// Describes the right-wing secondary container (safehouse stash, shop warehouse, or NPC loot)
    /// serialized alongside player inventory inside <see cref="OverlayInventorySnapshot"/>.
    /// </summary>
    public sealed class OverlayContainerDescriptor
    {
        public string Mode { get; set; } = "stash";
        public string Title { get; set; } = string.Empty;
        public int MaxSlots { get; set; }
        public float WeightGrams { get; set; }
        public float MaxWeightGrams { get; set; }
        public bool SupportsPartial { get; set; } = true;
        public int NpcCash { get; set; } = -1;
        public string Notice { get; set; } = string.Empty;
        public IReadOnlyList<InventoryItem> Items { get; set; }
    }

    /// <summary>
    /// Serializes live player inventory state + normalized cursor coordinates for the
    /// React + Ultralight interactive overlay (Phase 1 read-only view + close command).
    /// </summary>
    public static class OverlayInventorySnapshot
    {
        public static string ClosedJson(bool isSandboxActive = true)
        {
            return isSandboxActive
                ? "{\"type\":\"inventory_state\",\"sandbox\":true,\"interactiveOpen\":false}"
                : "{\"type\":\"inventory_state\",\"sandbox\":false,\"interactiveOpen\":false}";
        }

        public static string BuildCursorOnlyJson(
            int cursorXNorm,
            int cursorYNorm,
            bool leftDown,
            bool rightDown,
            int wheelDelta)
        {
            var sb = new StringBuilder(96);
            sb.Append("{\"type\":\"cursor_state\",\"sandbox\":true,\"interactiveOpen\":true,\"cursor\":[")
              .Append(cursorXNorm.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(cursorYNorm.ToString(CultureInfo.InvariantCulture)).Append(',')
              .Append(leftDown ? '1' : '0').Append(',')
              .Append(rightDown ? '1' : '0').Append(',')
              .Append(wheelDelta.ToString(CultureInfo.InvariantCulture)).Append("]}");
            return sb.ToString();
        }

        public static string BuildOpenStateJson(
            InventoryData inventory,
            ItemDefCatalog catalog,
            int cash,
            int bank,
            int equippedSlot,
            int[] hotbarSlots,
            OverlayContainerDescriptor container = null)
        {
            return BuildOpenJsonCore(
                inventory,
                catalog,
                cash,
                bank,
                equippedSlot,
                hotbarSlots,
                includeCursor: false,
                cursorXNorm: 0,
                cursorYNorm: 0,
                leftDown: false,
                rightDown: false,
                wheelDelta: 0,
                container: container);
        }

        public static string BuildOpenJson(
            InventoryData inventory,
            ItemDefCatalog catalog,
            int cash,
            int bank,
            int equippedSlot,
            int[] hotbarSlots,
            int cursorXNorm,
            int cursorYNorm,
            bool leftDown,
            bool rightDown,
            int wheelDelta,
            OverlayContainerDescriptor container = null)
        {
            return BuildOpenJsonCore(
                inventory,
                catalog,
                cash,
                bank,
                equippedSlot,
                hotbarSlots,
                includeCursor: true,
                cursorXNorm: cursorXNorm,
                cursorYNorm: cursorYNorm,
                leftDown: leftDown,
                rightDown: rightDown,
                wheelDelta: wheelDelta,
                container: container);
        }

        private static string BuildOpenJsonCore(
            InventoryData inventory,
            ItemDefCatalog catalog,
            int cash,
            int bank,
            int equippedSlot,
            int[] hotbarSlots,
            bool includeCursor,
            int cursorXNorm,
            int cursorYNorm,
            bool leftDown,
            bool rightDown,
            int wheelDelta,
            OverlayContainerDescriptor container)
        {
            var sb = new StringBuilder(container != null ? 8192 : 4096);
            int maxSlots = inventory != null ? inventory.EffectiveMaxSlots : InventoryData.MaxSlots;
            float totalWeight = inventory != null ? inventory.TotalWeightGrams() : 0f;
            float maxWeight = InventoryData.MaxWeightGrams;
            bool infinite = inventory != null && inventory.InfiniteMode;

            sb.Append("{\"type\":\"inventory_state\",\"sandbox\":true,\"interactiveOpen\":true");
            if (includeCursor)
            {
                sb.Append(",\"cursor\":[")
                  .Append(cursorXNorm.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(cursorYNorm.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(leftDown ? '1' : '0').Append(',')
                  .Append(rightDown ? '1' : '0').Append(',')
                  .Append(wheelDelta.ToString(CultureInfo.InvariantCulture)).Append(']');
            }

            sb.Append(",\"maxSlots\":").Append(maxSlots.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"weightGrams\":").Append(totalWeight.ToString("0.#", CultureInfo.InvariantCulture));
            sb.Append(",\"maxWeightGrams\":").Append(maxWeight.ToString("0.#", CultureInfo.InvariantCulture));
            sb.Append(",\"infiniteMode\":").Append(infinite ? "true" : "false");
            sb.Append(",\"cash\":").Append(cash.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"bank\":").Append(bank.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"equippedSlot\":").Append(equippedSlot.ToString(CultureInfo.InvariantCulture));

            sb.Append(",\"hotbar\":[");
            if (hotbarSlots != null)
            {
                for (int i = 0; i < hotbarSlots.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(hotbarSlots[i].ToString(CultureInfo.InvariantCulture));
                }
            }
            sb.Append(']');

            sb.Append(",\"items\":[");
            AppendItemsJson(sb, inventory != null ? inventory.Items : null, catalog, equippedSlot);
            sb.Append(']');

            if (container != null)
            {
                sb.Append(",\"container\":{\"mode\":");
                OverlayHudSnapshot.AppendJsonString(sb, container.Mode ?? "stash");
                sb.Append(",\"title\":");
                OverlayHudSnapshot.AppendJsonString(sb, container.Title ?? string.Empty);
                sb.Append(",\"maxSlots\":").Append(container.MaxSlots.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"weightGrams\":").Append(container.WeightGrams.ToString("0.#", CultureInfo.InvariantCulture));
                sb.Append(",\"maxWeightGrams\":").Append(container.MaxWeightGrams.ToString("0.#", CultureInfo.InvariantCulture));
                sb.Append(",\"supportsPartial\":").Append(container.SupportsPartial ? "true" : "false");
                sb.Append(",\"npcCash\":").Append(container.NpcCash.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"notice\":");
                OverlayHudSnapshot.AppendJsonString(sb, container.Notice ?? string.Empty);
                sb.Append(",\"items\":[");
                AppendItemsJson(sb, container.Items, catalog, equippedSlot: -1);
                sb.Append("]}");
            }

            sb.Append('}');
            return sb.ToString();
        }

        private static void AppendItemsJson(
            StringBuilder sb,
            IReadOnlyList<InventoryItem> items,
            ItemDefCatalog catalog,
            int equippedSlot)
        {
            if (items == null)
            {
                return;
            }

            bool first = true;
            for (int i = 0; i < items.Count; i++)
            {
                InventoryItem item = items[i];
                if (item == null || item.Amount <= 0 || string.IsNullOrEmpty(item.DefName))
                {
                    continue;
                }

                ItemDef def = null;
                catalog?.TryGet(item.DefName, out def);

                string label = def != null && !string.IsNullOrWhiteSpace(def.Label) ? def.Label : item.DefName;
                string desc = def != null ? (def.Description ?? string.Empty) : string.Empty;
                string type = def != null && !string.IsNullOrWhiteSpace(def.Type) ? def.Type : ItemDef.TypeItem;
                string icon = def != null && !string.IsNullOrWhiteSpace(def.IconName) ? def.IconName : item.DefName;
                float unitWeight = def != null ? def.WeightGrams : 0f;
                int maxStack = def != null ? def.MaxStack : 0;
                bool unique = def != null && def.Unique;
                bool useable = def != null && def.Useable;
                bool isEquipped = equippedSlot >= 0 && item.Slot == equippedSlot;

                if (!first) sb.Append(',');
                first = false;

                sb.Append("{\"slot\":").Append(item.Slot.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"defName\":");
                OverlayHudSnapshot.AppendJsonString(sb, item.DefName);
                sb.Append(",\"label\":");
                OverlayHudSnapshot.AppendJsonString(sb, label);
                sb.Append(",\"description\":");
                OverlayHudSnapshot.AppendJsonString(sb, desc);
                sb.Append(",\"type\":");
                OverlayHudSnapshot.AppendJsonString(sb, type);
                sb.Append(",\"icon\":");
                OverlayHudSnapshot.AppendJsonString(sb, icon);
                sb.Append(",\"amount\":").Append(item.Amount.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"weightGrams\":").Append(unitWeight.ToString("0.#", CultureInfo.InvariantCulture));
                sb.Append(",\"maxStack\":").Append(maxStack.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"unique\":").Append(unique ? "true" : "false");
                sb.Append(",\"useable\":").Append(useable ? "true" : "false");
                sb.Append(",\"equipped\":").Append(isEquipped ? "true" : "false");
                sb.Append(",\"serial\":");
                OverlayHudSnapshot.AppendJsonString(sb, item.Serial ?? string.Empty);
                sb.Append(",\"ammo\":").Append(item.Ammo.ToString(CultureInfo.InvariantCulture));
                int? durability = item.Durability;
                if (!durability.HasValue && (type == ItemDef.TypeWeapon || item.IsWeaponItem))
                {
                    durability = 100;
                }
                if (durability.HasValue)
                {
                    int clamped = durability.Value < 0 ? 0 : (durability.Value > 100 ? 100 : durability.Value);
                    sb.Append(",\"durability\":").Append(clamped.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    sb.Append(",\"durability\":null");
                }
                sb.Append(",\"heal\":").Append((def != null ? def.HealAmount : 0).ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"armor\":").Append((def != null ? def.ArmorAmount : 0).ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"hunger\":").Append((def != null ? def.HungerAmount : 0).ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"thirst\":").Append((def != null ? def.ThirstAmount : 0).ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"energy\":").Append((def != null ? def.EnergyAmount : 0).ToString(CultureInfo.InvariantCulture));
                sb.Append('}');
            }
        }
    }
}
