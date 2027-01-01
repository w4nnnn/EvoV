using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Interiors;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.Persistence;
using EvoV.Phone;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    public sealed partial class ShopModule
    {
        public bool TryOpenRemotePortal(string storeId)
        {
            if (string.IsNullOrWhiteSpace(storeId)
                || IsOpen
                || (_isBlocked != null && _isBlocked())
                || _businessService == null
                || !_businessService.IsPlayerManaged(storeId))
            {
                return false;
            }

            ShopLocation store = null;
            for (int i = 0; i < _locations.Count; i++)
            {
                if (_locations[i] != null && string.Equals(_locations[i].Id, storeId, StringComparison.OrdinalIgnoreCase))
                {
                    store = _locations[i];
                    break;
                }
            }

            if (store == null)
            {
                return false;
            }

            _businessUi.OpenRemotePortal(store, _lastNowMs);
            CurrentContextPrompt = string.Empty;
            return true;
        }

        private void CloseBusinessUi()
        {
            if (!_businessUi.IsOpen)
            {
                return;
            }

            _businessUi.Close();
            _combatSuppressUntilMs = _lastNowMs + CombatSuppressAfterCloseMs;
            EvoVUiCanvas.SuppressCombatControls();
        }

        private void OpenWarehouseStash(ShopLocation store, bool returnToBusinessUi = false)
        {
            if (store == null || !_businessService.IsPlayerManaged(store.Id))
            {
                return;
            }

            StashContainerData stash = _businessService.GetOrCreateWarehouseStash(store.Id);
            if (stash == null)
            {
                return;
            }

            _activeWarehouseStore = store;
            _activeWarehouseStash = stash;
            _returnToBusinessUiOnWarehouseClose = returnToBusinessUi;
            _warehouseStashUi.SetTitle($"GUDANG: {store.Name.ToUpperInvariant()}");
            _warehouseStashUi.ResetInputState();
            _isWarehouseOpen = true;
            CurrentContextPrompt = string.Empty;
            EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
        }

        private void CloseWarehouseStash(bool allowReturnToBusiness = false)
        {
            if (!_isWarehouseOpen)
            {
                return;
            }

            ShopLocation closedStore = _activeWarehouseStore;
            bool shouldReturnToBusiness = allowReturnToBusiness && _returnToBusinessUiOnWarehouseClose && closedStore != null;
            string storeId = closedStore?.Id;
            _isWarehouseOpen = false;
            _activeWarehouseStore = null;
            _activeWarehouseStash = null;
            _returnToBusinessUiOnWarehouseClose = false;
            _warehouseStashUi.NotifyOverlayClosed();
            if (!string.IsNullOrWhiteSpace(storeId))
            {
                _businessService.SyncFromWarehouseStash(storeId);
                SaveBusinessState(force: true);
            }

            if (shouldReturnToBusiness)
            {
                _businessUi.Open(closedStore, _lastNowMs);
                return;
            }

            _combatSuppressUntilMs = _lastNowMs + CombatSuppressAfterCloseMs;
            EvoVUiCanvas.SuppressCombatControls();
        }

        private void CommitWarehouseChange()
        {
            if (_activeWarehouseStore != null)
            {
                _businessService.SyncFromWarehouseStash(_activeWarehouseStore.Id);
            }

            SaveBusinessState(force: true);
        }

        private bool HandleWarehousePlayerToStash(int playerSlot, int targetStashSlot, int? amount)
        {
            if (_activeWarehouseStore == null)
            {
                return false;
            }

            return StashUiActions.HandlePlayerToStash(
                _inventory,
                _activeWarehouseStash,
                _warehouseStashUi,
                playerSlot,
                targetStashSlot,
                amount,
                ResolveWarehouseItemDef,
                "Gudang penuh atau melebihi batas berat!",
                "shop-warehouse-deposit",
                _lastNowMs,
                CommitWarehouseChange);
        }

        private bool HandleWarehouseStashToPlayer(int stashSlot, int targetPlayerSlot, int? amount)
        {
            if (_activeWarehouseStore == null)
            {
                return false;
            }

            return StashUiActions.HandleStashToPlayer(
                _inventory,
                _activeWarehouseStash,
                _warehouseStashUi,
                stashSlot,
                targetPlayerSlot,
                amount,
                ResolveWarehouseItemDef,
                "shop-warehouse-withdraw",
                _lastNowMs,
                CommitWarehouseChange);
        }

        private bool HandleWarehouseMoveSlot(int fromSlot, int toSlot)
        {
            if (_activeWarehouseStore == null)
            {
                return false;
            }

            return StashUiActions.HandleMoveSlot(
                _activeWarehouseStash,
                fromSlot,
                toSlot,
                ResolveWarehouseItemDef,
                () => SaveBusinessState(force: true));
        }

        private void HandleWarehouseTakeAll()
        {
            if (_activeWarehouseStore == null)
            {
                return;
            }

            StashUiActions.HandleTakeAll(
                _inventory,
                _activeWarehouseStash,
                _warehouseStashUi,
                ResolveWarehouseItemDef,
                "shop-warehouse-take-all",
                _lastNowMs,
                CommitWarehouseChange);
        }

        private ItemDef ResolveWarehouseItemDef(string defName)
        {
            return _catalog != null && _catalog.TryGet(defName, out ItemDef def) ? def : null;
        }


        private void SaveBusinessState(bool force)
        {
            if (_businessStore == null || string.IsNullOrWhiteSpace(_boundProfileId))
            {
                return;
            }

            if (!force && !_businessService.IsDirty)
            {
                return;
            }

            try
            {
                _businessStore.Save(_boundProfileId, _businessService.Export());
                _businessService.ClearDirty();
            }
            catch (Exception ex)
            {
                _logger?.Error(ModuleName, "Failed saving retail business state.", ex);
            }
        }

        private void HandleBusinessUiAction(ShopLocation store, ShopBusinessUiAction action, List<ShopItemStockEntry> restockCartItems, long nowMs, long nowUnix)
        {
            if (store == null)
            {
                return;
            }

            if (_businessUi.IsRemotePortal
                && action != ShopBusinessUiAction.OrderRestockCart
                && action != ShopBusinessUiAction.StartSelfRestockCart
                && action != ShopBusinessUiAction.CancelSelfRestock
                && action != ShopBusinessUiAction.LeaseOrRenew
                && action != ShopBusinessUiAction.BuyOrUpgrade
                && action != ShopBusinessUiAction.HireStaff
                && action != ShopBusinessUiAction.FireStaff
                && action != ShopBusinessUiAction.RefreshStaffApplicants
                && action != ShopBusinessUiAction.ToggleAutoRestock
                && action != ShopBusinessUiAction.OrderLogisticsRestockCart)
            {
                EvoVNatives.PlaySoundFrontend(-1, "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                _businessUi.PostNotice("Aksi ini hanya tersedia langsung di lokasi toko.", false, nowMs);
                return;
            }

            int bank = GetBankBalance();
            bool ok = false;
            string message = string.Empty;

            switch (action)
            {
                case ShopBusinessUiAction.LeaseOrRenew:
                    ok = _businessService.TryLeaseOrRenew(
                        store.Id,
                        bank,
                        (cost, txTitle) => ApplyBankDelta(-cost, $"Sewa {store.Name}"),
                        out message);
                    break;

                case ShopBusinessUiAction.BuyOrUpgrade:
                    ok = _businessService.TryBuyPermanent(
                        store.Id,
                        bank,
                        (cost, txTitle) => ApplyBankDelta(-cost, $"Beli {store.Name}"),
                        out message);
                    break;

                case ShopBusinessUiAction.OrderRestock:
                    ok = _businessService.TryOrderRestock(
                        store.Id,
                        bank,
                        (cost, txTitle) => ApplyBankDelta(-cost, $"Restok {store.Name}"),
                        out _,
                        out message);
                    break;

                case ShopBusinessUiAction.OrderRestockCart:
                    ok = _missionController.TryStartCourierRestockCart(
                        store,
                        _businessService,
                        restockCartItems,
                        bank,
                        (cost, txTitle) => ApplyBankDelta(-cost, $"Kurir {store.Name}"),
                        nowMs,
                        out message,
                        ResolveWarehouseItemDef);
                    if (ok)
                    {
                        SaveBusinessState(force: true);
                        SyncBlipCooldownVisuals(nowUnix);
                        EvoVNatives.PlaySoundFrontend(-1, "PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET", true);
                        _businessUi.ClearRestockCart();
                        CloseBusinessUi();
                        _logger?.Info(ModuleName, $"Business action {action} dispatched courier at '{store.Id}': {message}");
                        return;
                    }
                    break;

                case ShopBusinessUiAction.CollectSafe:
                    ok = _businessService.TryCollectSafe(
                        store.Id,
                        (amount, txTitle) => ApplyBankDelta(amount, $"Brankas {store.Name}"),
                        out _,
                        out message);
                    break;

                case ShopBusinessUiAction.StartSelfRestock:
                    ok = _missionController.TryStartSelfRestock(store, _businessService, out message);
                    if (ok)
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        CloseBusinessUi();
                        return;
                    }
                    break;

                case ShopBusinessUiAction.StartSelfRestockCart:
                    ok = _missionController.TryStartSelfRestockCart(store, _businessService, restockCartItems, out message, ResolveWarehouseItemDef);
                    if (ok)
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        _businessUi.ClearRestockCart();
                        CloseBusinessUi();
                        return;
                    }
                    break;

                case ShopBusinessUiAction.OpenWarehouseStash:
                    CloseBusinessUi();
                    OpenWarehouseStash(store, returnToBusinessUi: true);
                    return;

                case ShopBusinessUiAction.CancelSelfRestock:
                    if (_missionController.IsMissionForStore(store.Id))
                    {
                        _missionController.CancelRestockMission("dibatalkan dari panel toko", showToast: false);
                        ok = true;
                        message = "Misi antar stok dibatalkan.";
                    }
                    else
                    {
                        message = "Tidak ada misi antar stok aktif untuk toko ini.";
                    }
                    break;

                case ShopBusinessUiAction.HireStaff:
                    ok = _businessService.TryHireApplicant(
                        store.Id,
                        _businessUi.PendingStaffApplicantId,
                        _businessUi.PendingStaffShift,
                        bank,
                        (cost, txTitle) => ApplyBankDelta(-cost, txTitle),
                        out message);
                    if (ok && Game.Player?.Character != null)
                    {
                        SyncNearbyClerks(Game.Player.Character.Position);
                    }
                    break;

                case ShopBusinessUiAction.FireStaff:
                    ok = _businessService.TryFireStaff(
                        store.Id,
                        _businessUi.PendingStaffShift,
                        out message);
                    if (ok && Game.Player?.Character != null)
                    {
                        SyncNearbyClerks(Game.Player.Character.Position);
                    }
                    break;

                case ShopBusinessUiAction.RefreshStaffApplicants:
                    ok = _businessService.TryRefreshApplicants(
                        store.Id,
                        bank,
                        (cost, txTitle) => ApplyBankDelta(-cost, txTitle),
                        _rng,
                        out message);
                    break;

                case ShopBusinessUiAction.ToggleAutoRestock:
                    ok = _businessService.TryToggleAutoRestock(store.Id, out _, out message);
                    break;

                case ShopBusinessUiAction.OrderLogisticsRestockCart:
                    ok = _businessService.TryDispatchLogisticsRestockCart(
                        store.Id,
                        restockCartItems,
                        bank,
                        (cost, txTitle) => ApplyBankDelta(-cost, $"Logistik {store.Name}"),
                        out _,
                        out message,
                        ResolveWarehouseItemDef);
                    if (ok)
                    {
                        _businessUi.ClearRestockCart();
                    }
                    break;
            }

            if (ok)
            {
                SaveBusinessState(force: true);
                SyncBlipCooldownVisuals(nowUnix);
                EvoVNatives.PlaySoundFrontend(-1, "PURCHASE", "HUD_LIQUOR_STORE_SOUNDSET", true);
                _logger?.Info(ModuleName, $"Business action {action} succeeded at '{store.Id}': {message}");
            }
            else
            {
                EvoVNatives.PlaySoundFrontend(-1, "ERROR", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }

            _businessUi.PostNotice(message, ok, nowMs);
        }

        private void HandleBusinessTickEvents(long nowUnix)
        {
            PhoneService phone = _phoneServiceProvider?.Invoke();
            bool blipsChanged = false;

            for (int i = 0; i < _businessTickEvents.Count; i++)
            {
                ShopBusinessTickEvent ev = _businessTickEvents[i];
                ShopLocation loc = FindLocationById(ev.StoreId);
                string storeName = loc?.Name ?? ev.StoreId;
                float wx = loc != null ? loc.CounterX : 0f;
                float wy = loc != null ? loc.CounterY : 0f;

                switch (ev.Kind)
                {
                    case ShopBusinessTickEventKind.LowStock:
                        phone?.PushMessage(
                            "Dynasty 8 Commercial",
                            $"Stok di {storeName} mulai menipis (<=20%). Segera pesan restok kurir agar penjualan tetap berjalan.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        break;

                    case ShopBusinessTickEventKind.OutOfStock:
                        phone?.PushMessage(
                            "Dynasty 8 Commercial",
                            $"Stok di {storeName} HABIS! Penjualan berhenti sementara sampai kamu memesan restok kurir di toko.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        break;

                    case ShopBusinessTickEventKind.SafeFull:
                        phone?.PushMessage(
                            "Dynasty 8 Commercial",
                            $"Brankas di {storeName} sudah PENUH. Datangi toko untuk menarik kas ke Maze Bank agar omzet tidak tertahan.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        break;

                    case ShopBusinessTickEventKind.LeaseReminder25:
                        phone?.PushMessage(
                            "Dynasty 8 Commercial",
                            $"Sisa masa sewa {storeName} tinggal 25%. Kamu bisa memperpanjang sewa atau upgrade ke Milik Penuh di toko.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        break;

                    case ShopBusinessTickEventKind.LeaseReminder10:
                        phone?.PushMessage(
                            "Dynasty 8 Commercial",
                            $"Peringatan: masa sewa {storeName} segera berakhir (<10%). Segera perpanjang di toko.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        break;

                    case ShopBusinessTickEventKind.LeaseExpired:
                        blipsChanged = true;
                        string settleNote = string.Empty;
                        if (ev.SettledSafeCash > 0)
                        {
                            ApplyBankDelta(ev.SettledSafeCash, $"Pelunasan Brankas {storeName}");
                            settleNote = $" Sisa kas brankas +${ev.SettledSafeCash:N0} telah ditransfer ke Maze Bank.";
                        }

                        phone?.PushMessage(
                            "Dynasty 8 Commercial",
                            $"Masa sewa kelola {storeName} telah berakhir.{settleNote}",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        break;

                    case ShopBusinessTickEventKind.EmergencySupplyStarted:
                        phone?.PushMessage(
                            "Manajer " + storeName,
                            $"DARURAT! Pelanggan membludak di {storeName}. Antar stok sendiri atau pesan kurir dalam 8 menit untuk bonus lonjakan omzet!",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        EvoVToast.Post($"~y~EvoV: Event Suplai Darurat aktif di {storeName}! Cek HP untuk GPS.", false);
                        break;

                    case ShopBusinessTickEventKind.ThiefDisturbanceStarted:
                        phone?.PushMessage(
                            "Kasir " + storeName,
                            $"TOLONG! Ada pencuri bersenjata mengacau di {storeName} dan mengincar brankas! Datang dalam 6 menit untuk mengamankan toko.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        EvoVToast.Post($"~r~EvoV: Gangguan pencuri di {storeName}! Segera amankan toko.", false);
                        break;

                    case ShopBusinessTickEventKind.EmergencySupplyExpired:
                        phone?.PushMessage(
                            "Manajer " + storeName,
                            $"Suplai darurat di {storeName} terlewat. Stok berkurang -10% karena lonjakan pembeli tidak tertangani.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        break;

                    case ShopBusinessTickEventKind.ThiefDisturbanceExpired:
                        string lossNote = ev.SettledSafeCash > 0
                            ? $" Pencuri kabur membawa ${ev.SettledSafeCash:N0} dari brankas."
                            : " Untungnya brankas sedang kosong.";
                        phone?.PushMessage(
                            "Kasir " + storeName,
                            $"Pencuri di {storeName} berhasil melarikan diri sebelum kamu tiba.{lossNote}",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        break;

                    case ShopBusinessTickEventKind.StaffPayrollUnpaid:
                        phone?.PushMessage(
                            "Kasir " + storeName,
                            $"Gaji harian {ev.DetailText} (${ev.SettledSafeCash:N0}) gagal dibayar karena brankas & Maze Bank kurang. Jika menunggak lagi besok, karyawan akan resign.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        EvoVToast.Post($"~y~EvoV: Gaji kasir di {storeName} tertunggak!", false);
                        break;

                    case ShopBusinessTickEventKind.StaffResigned:
                        phone?.PushMessage(
                            "Kasir " + storeName,
                            $"{ev.DetailText} mengundurkan diri karena gaji tertunggak 2 hari berturut-turut. Shift kini kosong — rekrut pengganti lewat EvoBiz.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        EvoVToast.Post($"~r~EvoV: Kasir {storeName} resign karena gaji tertunggak!", false);
                        break;

                    case ShopBusinessTickEventKind.StaffTraumaLeaveStarted:
                        phone?.PushMessage(
                            "Kasir " + storeName,
                            $"{ev.DetailText} mengalami syok pasca insiden pencuri dan mengambil cuti {ev.SettledSafeCash} hari in-game. Toko butuh jaga shift manual sementara.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        EvoVToast.Post($"~y~EvoV: Kasir {storeName} cuti trauma {ev.SettledSafeCash} hari!", false);
                        break;

                    case ShopBusinessTickEventKind.StaffTraumaLeaveEnded:
                        phone?.PushMessage(
                            "Kasir " + storeName,
                            $"{ev.DetailText} sudah pulih dari cuti dan kembali bertugas di {storeName}.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        break;

                    case ShopBusinessTickEventKind.LogisticsRestockStarted:
                        phone?.PushMessage(
                            "Logistik " + storeName,
                            $"{ev.DetailText}. Stok akan otomatis diturunkan ke etalase saat tiba.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        break;

                    case ShopBusinessTickEventKind.LogisticsRestockCompleted:
                        phone?.PushMessage(
                            "Logistik " + storeName,
                            $"{ev.DetailText} di {storeName}.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        EvoVToast.Post($"~g~EvoV: {ev.DetailText} ({storeName}).", false);
                        break;

                    case ShopBusinessTickEventKind.LogisticsAutoRestockLowFunds:
                        phone?.PushMessage(
                            "Logistik " + storeName,
                            $"{ev.DetailText}. Saldo brankas & Maze Bank tidak mencukupi.",
                            hasWaypoint: loc != null,
                            waypointX: wx,
                            waypointY: wy,
                            waypointLabel: storeName);
                        EvoVToast.Post($"~y~EvoV: Auto-restock {storeName} tertunda (saldo kurang).", false);
                        break;
                }
            }

            SaveBusinessState(force: true);
            if (blipsChanged)
            {
                SyncBlipCooldownVisuals(nowUnix);
            }
        }

    }
}
