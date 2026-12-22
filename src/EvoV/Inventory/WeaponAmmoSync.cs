using System;
using System.Collections.Generic;

namespace EvoV.Inventory
{
    /// <summary>
    /// Pure, runtime-independent live-sync rules connecting equipped firearms to inventory
    /// ammo items: <see cref="InventoryItem.Ammo"/> stores only rounds loaded in the weapon's
    /// magazine, while reserve rounds live as stackable <c>ammo_*</c> items in
    /// <see cref="InventoryData"/>.
    /// </summary>
    public static class WeaponAmmoSync
    {
        public const int DefaultMaxTotalAmmo = 9999;
        public const uint UnarmedWeaponHash = 0xA2719263U;

        /// <summary>
        /// Returns every weapon hash present on the ped that is not <c>Unarmed</c> and does
        /// not match the single inventory-equipped weapon (blocking native world/NPC weapon pickups).
        /// </summary>
        public static List<uint> FindUnauthorizedWeapons(
            IReadOnlyList<uint> pedWeaponHashes,
            bool hasEquippedWeapon,
            uint equippedWeaponHash)
        {
            var unauthorized = new List<uint>();
            if (pedWeaponHashes == null || pedWeaponHashes.Count == 0)
            {
                return unauthorized;
            }

            for (int i = 0; i < pedWeaponHashes.Count; i++)
            {
                uint hash = pedWeaponHashes[i];
                if (hash == 0 || hash == UnarmedWeaponHash)
                {
                    continue;
                }

                if (hasEquippedWeapon && hash == equippedWeaponHash)
                {
                    continue;
                }

                unauthorized.Add(hash);
            }

            return unauthorized;
        }

        /// <summary>
        /// Resolves the inventory ammo item definition name for a weapon, or <c>null</c> for
        /// melee / non-ammo weapons (e.g., knife, bat, crowbar, flashlight, stungun).
        /// </summary>
        public static string ResolveAmmoDefName(ItemDef weaponDef)
        {
            if (weaponDef == null || !weaponDef.IsWeaponType)
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(weaponDef.AmmoItemName))
            {
                return weaponDef.AmmoItemName.Trim();
            }

            if (string.IsNullOrWhiteSpace(weaponDef.Name))
            {
                return null;
            }

            switch (weaponDef.Name.Trim().ToLowerInvariant())
            {
                case "pistol":
                    return "ammo_pistol";
                case "microsmg":
                case "smg":
                    return "ammo_smg";
                case "carbine":
                case "assaultrifle":
                case "sniperrifle":
                    return "ammo_rifle";
                case "pumpshotgun":
                    return "ammo_shotgun";
                default:
                    return null;
            }
        }

        /// <summary>
        /// Prepares initial magazine + reserve values when equipping a firearm. If a legacy
        /// save stored more rounds in <paramref name="weaponItem"/>.<see cref="InventoryItem.Ammo"/>
        /// than <paramref name="maxClip"/>, excess rounds are migrated into <paramref name="inventory"/>
        /// as <paramref name="ammoDef"/> (as many as space/weight allows) and any unmigrated
        /// remainder stays on <paramref name="weaponItem"/>.<see cref="InventoryItem.Ammo"/> so bullets are never lost.
        /// </summary>
        public static void PrepareEquip(
            InventoryItem weaponItem,
            int maxClip,
            int maxTotal,
            InventoryData inventory,
            ItemDef ammoDef,
            out int clip,
            out int pedTotal,
            out int pedReserve)
        {
            int rawAmmo = weaponItem != null ? Math.Max(0, weaponItem.Ammo) : 0;
            int effectiveMaxTotal = maxTotal > 0 ? maxTotal : DefaultMaxTotalAmmo;

            int unmigrated = 0;
            if (maxClip > 0 && rawAmmo > maxClip)
            {
                int excess = rawAmmo - maxClip;
                clip = maxClip;
                if (inventory != null && ammoDef != null && excess > 0)
                {
                    if (!inventory.AddItem(ammoDef, excess))
                    {
                        unmigrated = excess;
                        int fit = ammoDef.WeightGrams > 0f
                            ? Math.Min(excess, (int)Math.Floor((InventoryData.MaxWeightGrams - inventory.TotalWeightGrams() + 0.0001f) / ammoDef.WeightGrams))
                            : excess;
                        if (fit > 0 && inventory.CanAdd(ammoDef, fit) && inventory.AddItem(ammoDef, fit))
                        {
                            unmigrated = excess - fit;
                        }
                    }
                }
                else
                {
                    unmigrated = excess;
                }
            }
            else
            {
                clip = rawAmmo;
            }

            if (weaponItem != null)
            {
                weaponItem.Ammo = clip + unmigrated;
            }

            int invReserve = (inventory != null && ammoDef != null)
                ? inventory.GetTotalAmount(ammoDef.Name)
                : 0;

            int clampedClip = Math.Min(clip, effectiveMaxTotal);
            int maxReserveAllowed = Math.Max(0, effectiveMaxTotal - clampedClip);
            pedReserve = Math.Min(invReserve, maxReserveAllowed);
            pedTotal = clampedClip + pedReserve;
            clip = clampedClip;
        }

        /// <summary>
        /// Reconciles live GTA ped weapon ammo with inventory reserve stacks on each tick:
        /// - Firing only reduces <paramref name="newClip"/> (magazine).
        /// - Reloading (ped reserve decreases) deducts the exact delta from <paramref name="inventory"/>.
        /// - Inventory is the sole source of truth for reserve increases: any discrepancy
        ///   (inventory drop/loot/transfer, or transient GTA reserve spikes) is pushed back onto the ped
        ///   without ever crediting unverified rounds into the inventory.
        /// </summary>
        public static void ReconcileTick(
            int liveTotal,
            int liveClip,
            int maxTotal,
            int lastPedReserve,
            InventoryData inventory,
            ItemDef ammoDef,
            out int newClip,
            out int newPedReserve,
            out bool shouldApplyToPed,
            out int applyTotal,
            out int applyClip,
            out bool inventoryMutated)
        {
            int safeClip = Math.Max(0, liveClip);
            int safeTotal = Math.Max(safeClip, liveTotal);
            int liveReserve = safeTotal - safeClip;
            int effectiveMaxTotal = maxTotal > 0 ? maxTotal : DefaultMaxTotalAmmo;

            inventoryMutated = false;

            if (inventory != null && ammoDef != null)
            {
                int pedReserveDelta = liveReserve - Math.Max(0, lastPedReserve);
                if (pedReserveDelta < 0)
                {
                    int consumed = -pedReserveDelta;
                    int available = inventory.GetTotalAmount(ammoDef.Name);
                    int toRemove = Math.Min(consumed, available);
                    if (toRemove > 0 && inventory.TryRemoveAmount(ammoDef.Name, toRemove))
                    {
                        inventoryMutated = true;
                    }
                }
            }

            int currentInvReserve = (inventory != null && ammoDef != null)
                ? inventory.GetTotalAmount(ammoDef.Name)
                : 0;

            int maxReserveAllowed = Math.Max(0, effectiveMaxTotal - safeClip);
            int expectedPedReserve = Math.Min(currentInvReserve, maxReserveAllowed);

            newClip = safeClip;
            newPedReserve = expectedPedReserve;

            if (expectedPedReserve != liveReserve)
            {
                shouldApplyToPed = true;
                applyClip = safeClip;
                applyTotal = safeClip + expectedPedReserve;
            }
            else
            {
                shouldApplyToPed = false;
                applyClip = safeClip;
                applyTotal = safeTotal;
            }
        }
    }
}
