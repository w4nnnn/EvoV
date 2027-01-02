using System;
using System.Collections.Generic;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.UI;
using GTA;
using LemonUI.Tools;

namespace EvoV.Shops
{
    /// <summary>
    /// Retail store overlay host backed by React RetailShopOverlay.
    /// </summary>
    internal sealed class ShopUi
    {
        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private readonly Func<bool> _isBlocked;
        private readonly Func<ShopOffer, int, ShopPaymentMethod, ShopPurchaseResult> _onPurchase;
        private readonly Action _onClose;
        private readonly Func<int> _getBankBalance;
        private readonly Func<ShopLocation, string, int> _getItemStock;
        private readonly Func<ShopLocation, string, int> _getItemCapacity;

        private ShopLocation _activeStore;
        private bool _waitAcceptRelease;
        private string _notice = string.Empty;
        private bool _noticeIsError;
        private long _noticeUntilMs;

        public ShopUi(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<bool> isBlocked,
            Func<ShopOffer, int, ShopPaymentMethod, ShopPurchaseResult> onPurchase,
            Action onClose,
            Func<int> getBankBalance = null,
            EvoVLogger logger = null,
            Func<ShopLocation, string, int> getItemStock = null,
            Func<ShopLocation, string, int> getItemCapacity = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _isBlocked = isBlocked;
            _onPurchase = onPurchase ?? throw new ArgumentNullException(nameof(onPurchase));
            _onClose = onClose ?? throw new ArgumentNullException(nameof(onClose));
            _getBankBalance = getBankBalance;
            _logger = logger;
            _getItemStock = getItemStock;
            _getItemCapacity = getItemCapacity;
        }

        public void OpenForStore(ShopLocation store)
        {
            _activeStore = store;
            _notice = string.Empty;
            _noticeIsError = false;
            _noticeUntilMs = 0;
            _ui.ResetInputState();
            _overlaySession.ResetCache();
            _waitAcceptRelease = true;
        }

        public void NotifyOverlayClosed()
        {
            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(_inventory?.OverlayBridge, OverlayInventorySnapshot.ClosedJson(true));
        }

        public void ResetInputState()
        {
            _ui.ResetInputState();
            _waitAcceptRelease = true;
        }

        public void UpdateAndDraw(long nowMs)
        {
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate))
            {
                _onClose();
                return;
            }

            if (_isBlocked != null && _isBlocked())
            {
                _onClose();
                return;
            }

            OverlayBridgeServer bridge = _inventory?.OverlayBridge;
            if (bridge != null && bridge.HasConnectedClients)
            {
                _overlaySession.ApplyGameState(true);
                if (DrainOverlayCommands(bridge, nowMs))
                {
                    return;
                }

                float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
                int cx = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.X / screenW) * 10000f), 0, 10000);
                int cy = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.Y / 1080f) * 10000f), 0, 10000);
                bool lbtn = _ui.LeftPressed;
                bool rbtn = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorCancel);
                int wheel = _ui.ScrollUp ? 120 : (_ui.ScrollDown ? -120 : 0);

                _overlaySession.SyncState(bridge, nowMs, () => BuildOverlayStateJson(nowMs));
                _overlaySession.SyncCursor(bridge, nowMs, cx, cy, lbtn, rbtn, wheel);
                return;
            }

            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(bridge, OverlayInventorySnapshot.ClosedJson(true));
        }

        private int GetBankBalance()
        {
            return _getBankBalance != null ? Math.Max(0, _getBankBalance()) : 0;
        }

        private int GetLiveStock(string itemName, out int capacity)
        {
            if (_activeStore == null || _getItemStock == null || _getItemCapacity == null)
            {
                capacity = 0;
                return int.MaxValue;
            }

            capacity = Math.Max(0, _getItemCapacity(_activeStore, itemName));
            return Math.Max(0, _getItemStock(_activeStore, itemName));
        }

        private static string BuildEffectsSummary(ItemDef def)
        {
            if (def == null)
            {
                return string.Empty;
            }

            var parts = new List<string>(4);
            if (def.HealAmount > 0) parts.Add("HP +" + def.HealAmount);
            if (def.ArmorAmount > 0) parts.Add("Armor +" + def.ArmorAmount);
            if (def.HungerAmount > 0) parts.Add("Lapar +" + def.HungerAmount);
            if (def.ThirstAmount > 0) parts.Add("Haus +" + def.ThirstAmount);
            else if (def.ThirstAmount < 0) parts.Add("Haus " + def.ThirstAmount);
            if (def.EnergyAmount > 0) parts.Add("Energi +" + def.EnergyAmount);

            return parts.Count > 0 ? string.Join("  |  ", parts) : string.Empty;
        }

        private string BuildOverlayStateJson(long nowMs)
        {
            IReadOnlyList<ShopOffer> sourceOffers = ShopCatalog.OffersForBrand(_activeStore?.Brand ?? ShopBrand.Store247);
            var offerDtos = new List<OverlayRetailShopOffer>(sourceOffers.Count);

            for (int i = 0; i < sourceOffers.Count; i++)
            {
                ShopOffer offer = sourceOffers[i];
                if (offer == null) continue;
                _catalog.TryGet(offer.ItemName, out ItemDef def);
                int stock = GetLiveStock(offer.ItemName, out int capacity);
                offerDtos.Add(new OverlayRetailShopOffer
                {
                    ItemName = offer.ItemName,
                    Label = def != null && !string.IsNullOrWhiteSpace(def.Label) ? def.Label : offer.ItemName,
                    Category = MapCategoryKey(offer.Category),
                    Icon = def != null && !string.IsNullOrWhiteSpace(def.IconName) ? def.IconName : offer.ItemName,
                    Price = offer.Price,
                    WeightGrams = def != null ? def.WeightGrams : 0f,
                    MaxPerPurchase = Math.Max(1, offer.MaxPerPurchase),
                    Effects = BuildEffectsSummary(def),
                    Description = def != null ? (def.Description ?? string.Empty) : string.Empty,
                    Stock = stock,
                    Capacity = capacity
                });
            }

            string activeNotice = !string.IsNullOrEmpty(_notice) && nowMs <= _noticeUntilMs ? _notice : string.Empty;
            var desc = new OverlayRetailShopDescriptor
            {
                StoreId = _activeStore?.Id ?? string.Empty,
                Title = _activeStore != null && !string.IsNullOrWhiteSpace(_activeStore.Name)
                    ? _activeStore.Name
                    : "Toko 24/7",
                IsPharmacy = _activeStore != null && _activeStore.Brand == ShopBrand.HospitalPharmacy,
                Notice = activeNotice,
                NoticeIsError = _noticeIsError,
                Offers = offerDtos
            };

            return OverlayShopSnapshot.BuildRetailShopStateJson(
                _inventory.Inventory,
                _inventory.GetCashTotal(),
                GetBankBalance(),
                desc);
        }

        private bool DrainOverlayCommands(OverlayBridgeServer bridge, long nowMs)
        {
            bool mutated = false;
            while (bridge.TryDequeueCommand(out string cmd))
            {
                if (string.IsNullOrWhiteSpace(cmd) || !InventoryService.TryReadJsonString(cmd, "action", out string action))
                {
                    continue;
                }

                if (string.Equals(action, "close", StringComparison.OrdinalIgnoreCase))
                {
                    _onClose?.Invoke();
                    return true;
                }

                if (string.Equals(action, "checkout", StringComparison.OrdinalIgnoreCase))
                {
                    ShopPaymentMethod method = ShopPaymentMethod.Cash;
                    if (InventoryService.TryReadJsonString(cmd, "paymentMethod", out string pm)
                        && string.Equals(pm, "bank", StringComparison.OrdinalIgnoreCase))
                    {
                        method = ShopPaymentMethod.BankTransfer;
                    }

                    if (InventoryService.TryReadJsonString(cmd, "cart", out string cartSpec) && !string.IsNullOrWhiteSpace(cartSpec))
                    {
                        ExecuteOverlayCheckout(cartSpec, method, nowMs);
                        mutated = true;
                    }
                }
            }

            if (mutated)
            {
                _overlaySession.InvalidateState();
            }

            return false;
        }

        private void ExecuteOverlayCheckout(string cartSpec, ShopPaymentMethod method, long nowMs)
        {
            IReadOnlyList<ShopOffer> sourceOffers = ShopCatalog.OffersForBrand(_activeStore?.Brand ?? ShopBrand.Store247);
            int boughtUnits = 0;
            int spentCash = 0;
            string lastError = string.Empty;

            string[] pairs = cartSpec.Split(',');
            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i];
                int sep = pair.IndexOf(':');
                if (sep <= 0 || sep >= pair.Length - 1) continue;

                string itemName = pair.Substring(0, sep).Trim();
                if (!int.TryParse(pair.Substring(sep + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int qty) || qty <= 0)
                {
                    continue;
                }

                ShopOffer matched = null;
                for (int j = 0; j < sourceOffers.Count; j++)
                {
                    if (string.Equals(sourceOffers[j].ItemName, itemName, StringComparison.OrdinalIgnoreCase))
                    {
                        matched = sourceOffers[j];
                        break;
                    }
                }

                if (matched == null) continue;

                ShopPurchaseResult res = _onPurchase(matched, qty, method);
                if (res.Success)
                {
                    boughtUnits += qty;
                    spentCash += matched.Price * qty;
                }
                else
                {
                    lastError = res.Message;
                    break;
                }
            }

            string methodLabel = method == ShopPaymentMethod.BankTransfer ? "Transfer Bank" : "Tunai";
            if (string.IsNullOrEmpty(lastError) && boughtUnits > 0)
            {
                _notice = $"Pembelian berhasil: {boughtUnits} item ({InventoryPalette.Cash(spentCash)} {methodLabel})";
                _noticeIsError = false;
            }
            else if (boughtUnits > 0)
            {
                _notice = $"Sebagian dibeli ({boughtUnits} item) · {lastError}";
                _noticeIsError = true;
            }
            else if (!string.IsNullOrEmpty(lastError))
            {
                _notice = lastError;
                _noticeIsError = true;
            }

            _noticeUntilMs = nowMs + 2800;
        }

        private static string MapCategoryKey(ShopCategory cat)
        {
            switch (cat)
            {
                case ShopCategory.FoodAndDrink: return "FOOD";
                case ShopCategory.Medical: return "MEDICAL";
                case ShopCategory.Utility: return "UTILITY";
                default: return "ALL";
            }
        }
    }
}
