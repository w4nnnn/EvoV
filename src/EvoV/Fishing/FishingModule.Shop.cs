using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.Persistence;
using EvoV.Survival;
using EvoV.UI;
using GTA;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Fishing
{
    public sealed partial class FishingModule
    {
        private void CloseShopUi(long nowMs)
        {
            if (!_shopUi.IsOpen)
            {
                return;
            }

            _shopUi.Close();
            EvoVUiCanvas.SuppressCombatControls();
            _combatSuppressUntilMs = nowMs + CombatSuppressAfterCloseMs;
        }

        private void OnShopCommand(FishBuyerDef buyer, FishingShopCommand cmd)
        {
            HandleShopCommand(buyer, cmd, _shopFramePlayerPos, _shopFrameNowMs);
        }

        private void HandleShopCommand(FishBuyerDef buyer, FishingShopCommand cmd, Vector3 playerPos, long nowMs)
        {
            bool isIllegalFence = buyer.Kind == FishingBuyerKind.IllegalFence;
            // Black Market Fence cannot use bank transfers (cash or dirty money only).
            // Legal Fish Market accepts Cash or BankTransfer (never dirty money).
            FishingPaymentMethod payMethod;
            if (isIllegalFence)
            {
                payMethod = cmd.PaymentMethod == FishingPaymentMethod.DirtyMoney
                    ? FishingPaymentMethod.DirtyMoney
                    : FishingPaymentMethod.Cash;
            }
            else
            {
                payMethod = cmd.PaymentMethod == FishingPaymentMethod.BankTransfer
                    ? FishingPaymentMethod.BankTransfer
                    : FishingPaymentMethod.Cash;
            }

            switch (cmd.Kind)
            {
                case FishingShopActionKind.SellAllFish:
                    ExecuteBuyerSale(buyer, payMethod, playerPos, nowMs);
                    break;
                case FishingShopActionKind.SellSingleSpecies:
                    ExecuteSingleSpeciesSale(buyer, cmd.ItemName, payMethod, playerPos, nowMs);
                    break;
                case FishingShopActionKind.BuyBait:
                    int qty = Math.Max(1, Math.Min(20, cmd.Quantity));
                    string label = _catalog.TryGet(cmd.ItemName, out ItemDef baitDef) ? baitDef.Label : cmd.ItemName;
                    TryBuyBaitPack(cmd.ItemName, label, qty, cmd.UnitPrice * qty, payMethod, nowMs);
                    break;
                case FishingShopActionKind.UpgradeGear:
                    TryPurchaseUpgrade(cmd.UpgradeKind, isIllegalFence, payMethod, nowMs);
                    break;
            }
        }

        private int GetBankBalance()
        {
            CharacterProfile profile = _survivalState?.ActiveProfile;
            return profile != null ? Math.Max(0, profile.BankBalance) : 0;
        }

        private bool TryApplyBankDelta(int delta, string txTitle)
        {
            return _survivalState != null
                && _survivalState.TryApplyBankDelta(delta, "fishing-bank-tx", _onRecordBankTransaction, txTitle);
        }

        private void ExecuteSingleSpeciesSale(
            FishBuyerDef buyer,
            string itemName,
            FishingPaymentMethod paymentMethod,
            Vector3 playerPos,
            long nowMs)
        {
            FishSpeciesDef sp = FishingCatalog.FindSpecies(itemName);
            bool wantIllegal = buyer.Kind == FishingBuyerKind.IllegalFence;
            if (sp == null || sp.IsIllegal != wantIllegal)
            {
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback("Jenis ikan tidak diterima di lokasi ini.", isError: true, nowMs);
                return;
            }

            int qty = _inventory.Inventory.GetTotalAmount(sp.ItemName);
            if (qty <= 0 || !_inventory.Inventory.TryRemoveAmount(sp.ItemName, qty))
            {
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback("Ikan tidak ditemukan di tas.", isError: true, nowMs);
                return;
            }

            int trophies = _stats.ConsumeTrophies(sp.ItemName, qty);
            int payout = qty * sp.SellPrice + trophies * FishingSaleCalculator.GetTrophyUnitBonus(sp);
            bool useTransfer = !wantIllegal && paymentMethod == FishingPaymentMethod.BankTransfer;
            bool paid;
            if (wantIllegal)
            {
                paid = _inventory.AddItem(FishingCatalog.ItemDirtyMoney, payout);
                if (paid)
                {
                    if (_catalog.TryGet(FishingCatalog.ItemDirtyMoney, out ItemDef dirtyDef))
                    {
                        _inventory.NotifyItemToast(dirtyDef, ItemToastKind.Received, $"+${payout:N0}", "Jual Ikan Ilegal");
                    }

                    _inventory.SaveNow("fishing-illegal-sale");
                }
            }
            else if (useTransfer)
            {
                paid = TryApplyBankDelta(payout, $"Jual {qty}x {sp.Label} ({buyer.Name})");
                if (paid)
                {
                    _inventory.SaveNow("fishing-legal-sale-bank");
                }
            }
            else
            {
                // ApplyCashDelta already persists the inventory via SaveNow.
                paid = _inventory.ApplyCashDelta(payout, "fishing-legal-sale");
            }

            if (!paid)
            {
                _inventory.AddItem(sp.ItemName, qty);
                if (trophies > 0)
                {
                    _stats.RestoreTrophies(sp.ItemName, trophies);
                }
                _inventory.SaveNow("fishing-sale-rollback");
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback(
                    useTransfer ? "Transfer bank gagal — saldo bank tidak dapat diperbarui." : "Tas penuh — tidak cukup slot untuk menerima pembayaran.",
                    isError: true,
                    nowMs);
                _logger?.Warn(ModuleName, $"Fishing single sale rollback: failed crediting ${payout} (illegal={wantIllegal}, transfer={useTransfer}).");
                return;
            }

            _stats.RecordSale(payout, wantIllegal);
            SaveStats();
            MinigameAudio.PlayUnlockSuccess();

            bool alertedPolice = false;
            if (wantIllegal && buyer.PoliceAlertChance01 > 0f && _rng.NextDouble() < buyer.PoliceAlertChance01)
            {
                alertedPolice = true;
                _onReportIllegalSale?.Invoke(nowMs, playerPos, false);
            }

            string currency = wantIllegal ? "Dirty Money" : (useTransfer ? "Transfer Bank" : "Tunai");
            string msg = alertedPolice
                ? $"Terjual {qty}x {sp.Label} (+${payout:N0} {currency}). Waspada: polisi dilaporkan!"
                : $"Terjual {qty}x {sp.Label} (+${payout:N0} {currency}).";
            _shopUi.SetFeedback(msg, isError: alertedPolice, nowMs);
        }

        private void TryBuyBaitPack(string itemName, string label, int quantity, int cost, FishingPaymentMethod paymentMethod, long nowMs)
        {
            bool dirtyOnly = FishingUpgradeCatalog.RequiresDirtyMoneyForBait(itemName);
            FishingPaymentMethod effectiveMethod = dirtyOnly ? FishingPaymentMethod.DirtyMoney : paymentMethod;
            string buyerLabel = _shopUi.ActiveBuyer?.Name ?? "Fish Market";

            if (!TryDebitPayment(cost, effectiveMethod, $"Beli {quantity}x {label} ({buyerLabel})", out string paidWith))
            {
                MinigameAudio.PlayFailBuzz();
                string needed = PaymentMethodDisplayName(effectiveMethod);
                _shopUi.SetFeedback($"{needed} tidak cukup (butuh ${cost:N0}).", isError: true, nowMs);
                return;
            }

            if (!_inventory.AddItem(itemName, quantity))
            {
                // Refund on full inventory
                RefundPayment(cost, effectiveMethod, $"Refund {label}");
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback("Tas penuh! Pembelian umpan dibatalkan.", isError: true, nowMs);
                return;
            }

            _inventory.SaveNow("fishing-buy-bait");
            MinigameAudio.PlayUnlockSuccess();
            _shopUi.SetFeedback($"Berhasil membeli {quantity}x {label} (-${cost:N0} {paidWith}).", isError: false, nowMs);
        }

        private void TryPurchaseUpgrade(FishingUpgradeKind kind, bool isIllegalFence, FishingPaymentMethod paymentMethod, long nowMs)
        {
            int curLv = _stats.GetUpgradeLevel(kind);
            int shopMaxLv = FishingUpgradeCatalog.GetMaxLevelForShop(isIllegalFence);
            if (curLv >= shopMaxLv)
            {
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback($"{FishingUpgradeCatalog.UpgradeDisplayName(kind)} sudah level maksimal.", isError: true, nowMs);
                return;
            }

            int cost = FishingUpgradeCatalog.GetUpgradeCost(kind, curLv);
            bool dirtyOnly = FishingUpgradeCatalog.RequiresDirtyMoneyForUpgrade(curLv);
            FishingPaymentMethod effectiveMethod = dirtyOnly ? FishingPaymentMethod.DirtyMoney : paymentMethod;
            int nextLv = curLv + 1;
            string tierName = FishingUpgradeCatalog.TierName(kind, nextLv);

            if (!TryDebitPayment(cost, effectiveMethod, $"Upgrade {tierName} (Lv.{nextLv})", out string paidWith))
            {
                MinigameAudio.PlayFailBuzz();
                string needed = PaymentMethodDisplayName(effectiveMethod);
                _shopUi.SetFeedback($"{needed} tidak cukup untuk upgrade (butuh ${cost:N0} {needed}).", isError: true, nowMs);
                return;
            }

            _stats.SetUpgradeLevel(kind, nextLv);
            SaveStats();
            if (effectiveMethod == FishingPaymentMethod.DirtyMoney)
            {
                _inventory.SaveNow("fishing-upgrade-gear");
            }

            MinigameAudio.PlayUnlockSuccess();
            _shopUi.SetFeedback($"Upgrade berhasil! {tierName} (Lv.{nextLv}) aktif (-${cost:N0} {paidWith}).", isError: false, nowMs);
            _logger?.Info(ModuleName, $"Upgraded {kind} to Lv.{nextLv} for ${cost} ({paidWith}).");
        }

        private static string PaymentMethodDisplayName(FishingPaymentMethod method)
        {
            switch (method)
            {
                case FishingPaymentMethod.DirtyMoney: return "Dirty Money";
                case FishingPaymentMethod.BankTransfer: return "Saldo Bank";
                default: return "Tunai";
            }
        }

        private bool TryDebitPayment(int cost, FishingPaymentMethod paymentMethod, string bankTxTitle, out string paidWith)
        {
            paidWith = paymentMethod == FishingPaymentMethod.DirtyMoney
                ? "Dirty Money"
                : (paymentMethod == FishingPaymentMethod.BankTransfer ? "Transfer Bank" : "Tunai");
            if (cost <= 0)
            {
                return true;
            }

            if (paymentMethod == FishingPaymentMethod.DirtyMoney)
            {
                int dirty = _inventory.Inventory.GetTotalAmount(FishingCatalog.ItemDirtyMoney);
                if (dirty >= cost && _inventory.Inventory.TryRemoveAmount(FishingCatalog.ItemDirtyMoney, cost))
                {
                    paidWith = "Dirty Money";
                    return true;
                }

                return false;
            }

            if (paymentMethod == FishingPaymentMethod.BankTransfer)
            {
                if (GetBankBalance() >= cost && TryApplyBankDelta(-cost, bankTxTitle))
                {
                    paidWith = "Transfer Bank";
                    return true;
                }

                return false;
            }

            if (_inventory.GetCashTotal() >= cost && _inventory.ApplyCashDelta(-cost, "fishing-shop-purchase"))
            {
                paidWith = "Tunai";
                return true;
            }

            return false;
        }

        private void RefundPayment(int cost, FishingPaymentMethod paymentMethod, string bankTxTitle)
        {
            if (cost <= 0)
            {
                return;
            }

            bool refunded;
            if (paymentMethod == FishingPaymentMethod.DirtyMoney)
            {
                refunded = _inventory.AddItem(FishingCatalog.ItemDirtyMoney, cost);
            }
            else if (paymentMethod == FishingPaymentMethod.BankTransfer)
            {
                refunded = TryApplyBankDelta(cost, bankTxTitle);
            }
            else
            {
                refunded = _inventory.ApplyCashDelta(cost, "fishing-shop-refund");
            }

            if (!refunded)
            {
                _logger?.Warn(ModuleName, $"Fishing shop refund failed: could not credit ${cost} ({paymentMethod}).");
            }
        }

        private void ExecuteBuyerSale(FishBuyerDef buyer, FishingPaymentMethod paymentMethod, Vector3 playerPos, long nowMs)
        {
            FishingSaleResult result = FishingSaleCalculator.ExecuteSale(_inventory.Inventory, buyer.Kind, _stats);
            if (!result.Success)
            {
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback(result.Summary, isError: true, nowMs);
                return;
            }

            bool useTransfer = !result.IsDirtyMoney && paymentMethod == FishingPaymentMethod.BankTransfer;
            bool paid;
            if (result.IsDirtyMoney)
            {
                paid = _inventory.AddItem(FishingCatalog.ItemDirtyMoney, result.TotalPayout);
                if (paid)
                {
                    if (_catalog.TryGet(FishingCatalog.ItemDirtyMoney, out ItemDef dirtyDef))
                    {
                        _inventory.NotifyItemToast(dirtyDef, ItemToastKind.Received, $"+${result.TotalPayout:N0}", "Jual Ikan Ilegal");
                    }

                    _inventory.SaveNow("fishing-illegal-sale");
                }
            }
            else if (useTransfer)
            {
                paid = TryApplyBankDelta(result.TotalPayout, $"Jual {result.FishSoldCount} Ikan ({buyer.Name})");
                if (paid)
                {
                    _inventory.SaveNow("fishing-legal-sale-bank");
                }
            }
            else
            {
                // ApplyCashDelta already persists the inventory via SaveNow.
                paid = _inventory.ApplyCashDelta(result.TotalPayout, "fishing-legal-sale");
            }

            if (!paid)
            {
                for (int i = 0; i < result.SoldEntries.Count; i++)
                {
                    FishingSoldSpeciesEntry entry = result.SoldEntries[i];
                    if (entry.Quantity > 0)
                    {
                        _inventory.AddItem(entry.ItemName, entry.Quantity);
                    }

                    if (entry.TrophyCount > 0)
                    {
                        _stats.RestoreTrophies(entry.ItemName, entry.TrophyCount);
                    }
                }

                _inventory.SaveNow("fishing-bulk-sale-rollback");
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback(
                    useTransfer ? "Transfer bank gagal — pembayaran tidak dapat masuk ke rekening." : "Tas penuh — pembayaran gagal masuk ke tas.",
                    isError: true,
                    nowMs);
                _logger?.Warn(ModuleName, $"Fishing bulk sale rollback: failed crediting ${result.TotalPayout} (dirty={result.IsDirtyMoney}, transfer={useTransfer}).");
                return;
            }

            _stats.RecordSale(result.TotalPayout, result.IsDirtyMoney);
            SaveStats();
            MinigameAudio.PlayUnlockSuccess();

            bool alertedPolice = false;
            if (buyer.Kind == FishingBuyerKind.IllegalFence && buyer.PoliceAlertChance01 > 0f)
            {
                if (_rng.NextDouble() < buyer.PoliceAlertChance01)
                {
                    alertedPolice = true;
                    _onReportIllegalSale?.Invoke(nowMs, playerPos, false);
                }
            }

            string summary = useTransfer
                ? $"Terjual {result.FishSoldCount} ekor ikan (+${result.TotalPayout:N0} Transfer Bank)."
                : result.Summary;
            string msg = alertedPolice
                ? $"{summary} Waspada: transaksi ilegal dilaporkan ke polisi!"
                : summary;
            _shopUi.SetFeedback(msg, isError: alertedPolice, nowMs);
            _logger?.Info(ModuleName, $"Sold {result.FishSoldCount} fish at '{buyer.Id}' for ${result.TotalPayout} (dirty={result.IsDirtyMoney}, transfer={useTransfer}, policeAlert={alertedPolice}).");
        }

    }
}
