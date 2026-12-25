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
            FishingPaymentMethod payMethod = isIllegalFence ? cmd.PaymentMethod : FishingPaymentMethod.Cash;

            switch (cmd.Kind)
            {
                case FishingShopActionKind.SellAllFish:
                    ExecuteBuyerSale(buyer, playerPos, nowMs);
                    break;
                case FishingShopActionKind.SellSingleSpecies:
                    ExecuteSingleSpeciesSale(buyer, cmd.ItemName, playerPos, nowMs);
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

        private void ExecuteSingleSpeciesSale(FishBuyerDef buyer, string itemName, Vector3 playerPos, long nowMs)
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
            else
            {
                // ApplyCashDelta already persists the inventory via SaveNow.
                paid = _inventory.ApplyCashDelta(payout, "fishing-legal-sale");
            }

            if (!paid)
            {
                _inventory.AddItem(sp.ItemName, qty);
                _inventory.SaveNow("fishing-sale-rollback");
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback("Tas penuh — tidak cukup slot untuk menerima pembayaran.", isError: true, nowMs);
                _logger?.Warn(ModuleName, $"Fishing single sale rollback: failed crediting ${payout} (illegal={wantIllegal}).");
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

            string currency = wantIllegal ? "Dirty Money" : "Tunai";
            string msg = alertedPolice
                ? $"Terjual {qty}x {sp.Label} (+${payout:N0} {currency}). Waspada: polisi dilaporkan!"
                : $"Terjual {qty}x {sp.Label} (+${payout:N0} {currency}).";
            _shopUi.SetFeedback(msg, isError: alertedPolice, nowMs);
        }

        private void TryBuyBaitPack(string itemName, string label, int quantity, int cost, FishingPaymentMethod paymentMethod, long nowMs)
        {
            bool dirtyOnly = FishingUpgradeCatalog.RequiresDirtyMoneyForBait(itemName);
            FishingPaymentMethod effectiveMethod = dirtyOnly ? FishingPaymentMethod.DirtyMoney : paymentMethod;

            if (!TryDebitPayment(cost, effectiveMethod, out string paidWith))
            {
                MinigameAudio.PlayFailBuzz();
                string needed = effectiveMethod == FishingPaymentMethod.DirtyMoney ? "Dirty Money" : "Tunai";
                _shopUi.SetFeedback($"{needed} tidak cukup (butuh ${cost:N0}).", isError: true, nowMs);
                return;
            }

            if (!_inventory.AddItem(itemName, quantity))
            {
                // Refund on full inventory
                RefundPayment(cost, paidWith);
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

            if (!TryDebitPayment(cost, effectiveMethod, out string paidWith))
            {
                MinigameAudio.PlayFailBuzz();
                string needed = effectiveMethod == FishingPaymentMethod.DirtyMoney ? "Dirty Money" : "Tunai";
                _shopUi.SetFeedback($"{needed} tidak cukup untuk upgrade (butuh ${cost:N0} {needed}).", isError: true, nowMs);
                return;
            }

            int nextLv = curLv + 1;
            _stats.SetUpgradeLevel(kind, nextLv);
            SaveStats();
            if (string.Equals(paidWith, "Dirty Money", StringComparison.Ordinal))
            {
                _inventory.SaveNow("fishing-upgrade-gear");
            }

            MinigameAudio.PlayUnlockSuccess();
            string tierName = FishingUpgradeCatalog.TierName(kind, nextLv);
            _shopUi.SetFeedback($"Upgrade berhasil! {tierName} (Lv.{nextLv}) aktif (-${cost:N0} {paidWith}).", isError: false, nowMs);
            _logger?.Info(ModuleName, $"Upgraded {kind} to Lv.{nextLv} for ${cost} ({paidWith}).");
        }

        private bool TryDebitPayment(int cost, FishingPaymentMethod paymentMethod, out string paidWith)
        {
            paidWith = paymentMethod == FishingPaymentMethod.DirtyMoney ? "Dirty Money" : "Tunai";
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

            if (_inventory.GetCashTotal() >= cost && _inventory.ApplyCashDelta(-cost, "fishing-shop-purchase"))
            {
                paidWith = "Tunai";
                return true;
            }

            return false;
        }

        private void RefundPayment(int cost, string paidWith)
        {
            if (cost <= 0)
            {
                return;
            }

            bool refunded = string.Equals(paidWith, "Dirty Money", StringComparison.Ordinal)
                ? _inventory.AddItem(FishingCatalog.ItemDirtyMoney, cost)
                : _inventory.ApplyCashDelta(cost, "fishing-shop-refund");
            if (!refunded)
            {
                _logger?.Warn(ModuleName, $"Fishing shop refund failed: could not credit ${cost} ({paidWith}).");
            }
        }

        private void ExecuteBuyerSale(FishBuyerDef buyer, Vector3 playerPos, long nowMs)
        {
            FishingSaleResult result = FishingSaleCalculator.ExecuteSale(_inventory.Inventory, buyer.Kind, _stats);
            if (!result.Success)
            {
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback(result.Summary, isError: true, nowMs);
                return;
            }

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
            else
            {
                // ApplyCashDelta already persists the inventory via SaveNow.
                paid = _inventory.ApplyCashDelta(result.TotalPayout, "fishing-legal-sale");
            }

            if (!paid)
            {
                MinigameAudio.PlayFailBuzz();
                _shopUi.SetFeedback("Tas penuh — pembayaran gagal masuk ke tas.", isError: true, nowMs);
                _logger?.Warn(ModuleName, $"Fishing bulk sale credit failed: ${result.TotalPayout} (dirty={result.IsDirtyMoney}).");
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

            string msg = alertedPolice
                ? $"{result.Summary} Waspada: transaksi ilegal dilaporkan ke polisi!"
                : result.Summary;
            _shopUi.SetFeedback(msg, isError: alertedPolice, nowMs);
            _logger?.Info(ModuleName, $"Sold {result.FishSoldCount} fish at '{buyer.Id}' for ${result.TotalPayout} (dirty={result.IsDirtyMoney}, policeAlert={alertedPolice}).");
        }

    }
}
