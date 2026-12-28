using System;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;

namespace EvoV.Interiors
{
    /// <summary>
    /// Shared UI action helpers for stash transfer flows (property stashes and 24/7 shop warehouses)
    /// to avoid duplicating weapon holstering, weight notifications, cash mirror sync, and sound cues.
    /// </summary>
    internal static class StashUiActions
    {
        public static bool HandlePlayerToStash(
            InventoryService inventoryService,
            StashContainerData stash,
            StashUi ui,
            int playerSlot,
            int targetStashSlot,
            int? amount,
            Func<string, ItemDef> resolveDef,
            string fullMessage,
            string saveReason,
            long nowMs,
            Action onCommitted)
        {
            if (inventoryService == null || stash == null)
            {
                return false;
            }

            if (inventoryService.Inventory.InfiniteMode)
            {
                ui?.Notify("Transfer stash dinonaktifkan saat Dev Mode aktif.", nowMs);
                return false;
            }

            if (inventoryService.IsSlotEquipped(playerSlot))
            {
                inventoryService.HolsterActiveWeapon();
            }

            bool ok = StashTransferEngine.TransferPlayerToStash(
                inventoryService.Inventory,
                stash,
                playerSlot,
                targetStashSlot,
                resolveDef,
                amount);

            if (!ok)
            {
                ui?.Notify(fullMessage, nowMs);
                return false;
            }

            inventoryService.SyncCashMirror();
            inventoryService.SaveNow(saveReason);
            onCommitted?.Invoke();
            EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            return true;
        }

        public static bool HandleStashToPlayer(
            InventoryService inventoryService,
            StashContainerData stash,
            StashUi ui,
            int stashSlot,
            int targetPlayerSlot,
            int? amount,
            Func<string, ItemDef> resolveDef,
            string saveReason,
            long nowMs,
            Action onCommitted)
        {
            if (inventoryService == null || stash == null)
            {
                return false;
            }

            if (inventoryService.Inventory.InfiniteMode)
            {
                ui?.Notify("Transfer stash dinonaktifkan saat Dev Mode aktif.", nowMs);
                return false;
            }

            bool ok = StashTransferEngine.TransferStashToPlayer(
                stash,
                inventoryService.Inventory,
                stashSlot,
                targetPlayerSlot,
                resolveDef,
                amount);

            if (!ok)
            {
                ui?.Notify("Tas penuh atau melebihi batas berat 45 kg!", nowMs);
                return false;
            }

            inventoryService.SyncCashMirror();
            inventoryService.SaveNow(saveReason);
            onCommitted?.Invoke();
            EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            return true;
        }

        public static bool HandleMoveSlot(
            StashContainerData stash,
            int fromSlot,
            int toSlot,
            Func<string, ItemDef> resolveDef,
            Action onCommitted)
        {
            if (stash == null)
            {
                return false;
            }

            bool ok = stash.MoveOrSwapSlot(fromSlot, toSlot, resolveDef);
            if (ok)
            {
                onCommitted?.Invoke();
            }

            return ok;
        }

        public static void HandleTakeAll(
            InventoryService inventoryService,
            StashContainerData stash,
            StashUi ui,
            Func<string, ItemDef> resolveDef,
            string saveReason,
            long nowMs,
            Action onCommitted)
        {
            if (inventoryService == null || stash == null)
            {
                return;
            }

            if (inventoryService.Inventory.InfiniteMode)
            {
                ui?.Notify("Transfer stash dinonaktifkan saat Dev Mode aktif.", nowMs);
                return;
            }

            int moved = StashTransferEngine.TakeAllFromStash(stash, inventoryService.Inventory, resolveDef);
            if (moved > 0)
            {
                inventoryService.SyncCashMirror();
                inventoryService.SaveNow(saveReason);
                onCommitted?.Invoke();
                ui?.Notify($"Mengambil {moved} tumpukan barang.", nowMs);
                EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }
            else
            {
                ui?.Notify("Tas terlalu penuh untuk mengambil barang!", nowMs);
            }
        }
    }
}
