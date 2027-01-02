using System;
using System.Collections.Generic;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Minigames;
using EvoV.Overlay;
using EvoV.UI;
using GTA;
using LemonUI.Tools;

namespace EvoV.Fishing
{
    internal enum FishingShopActionKind
    {
        SellAllFish = 0,
        SellSingleSpecies = 1,
        BuyBait = 2,
        UpgradeGear = 3
    }

    internal enum FishingPaymentMethod
    {
        Cash = 0,
        DirtyMoney = 1,
        BankTransfer = 2
    }

    internal readonly struct FishingShopCommand
    {
        public FishingShopCommand(
            FishingShopActionKind kind,
            string itemName = null,
            int quantity = 1,
            int unitPrice = 0,
            FishingUpgradeKind upgradeKind = FishingUpgradeKind.Rod,
            FishingPaymentMethod paymentMethod = FishingPaymentMethod.Cash)
        {
            Kind = kind;
            ItemName = itemName ?? string.Empty;
            Quantity = quantity;
            UnitPrice = unitPrice;
            UpgradeKind = upgradeKind;
            PaymentMethod = paymentMethod;
        }

        public FishingShopActionKind Kind { get; }
        public string ItemName { get; }
        public int Quantity { get; }
        public int UnitPrice { get; }
        public FishingUpgradeKind UpgradeKind { get; }
        public FishingPaymentMethod PaymentMethod { get; }
    }

    /// <summary>
    /// Tackle Shop &amp; Black Market Fish Fence overlay host backed by React FishingShopOverlay.
    /// </summary>
    internal sealed class FishingShopUi
    {
        private const long NoticeDurationMs = 3000;

        private readonly struct BaitOffer
        {
            public BaitOffer(string itemName, string label, int unitPrice, string description, bool illegalOnly)
            {
                ItemName = itemName;
                Label = label;
                UnitPrice = unitPrice;
                Description = description;
                IllegalOnly = illegalOnly;
            }

            public string ItemName { get; }
            public string Label { get; }
            public int UnitPrice { get; }
            public string Description { get; }
            public bool IllegalOnly { get; }
        }

        private static readonly BaitOffer[] AllBaitOffers =
        {
            new BaitOffer(
                FishingUpgradeCatalog.ItemBaitWorm,
                "Basic Worm Bait",
                15,
                "Umpan dasar untuk ikan air tawar & pesisir umum.",
                illegalOnly: false),
            new BaitOffer(
                FishingUpgradeCatalog.ItemBaitDough,
                "Sweet Dough Bait",
                25,
                "Umpan manis spesialis Air Tawar. Meningkatkan peluang Carp, Pike & Sturgeon.",
                illegalOnly: false),
            new BaitOffer(
                FishingUpgradeCatalog.ItemBaitShrimp,
                "Shrimp Bait",
                40,
                "Ikan menyambar 20% lebih cepat. Peluang ikan Uncommon & Rare meningkat.",
                illegalOnly: false),
            new BaitOffer(
                FishingUpgradeCatalog.ItemBaitGlow,
                "Glow Jig Lure",
                60,
                "Lure bercahaya spesialis malam & laut dalam. Boost besar ikan Rare legal (Marlin, Swordfish, Lobster).",
                illegalOnly: false),
            new BaitOffer(
                FishingUpgradeCatalog.ItemBaitChum,
                "Chum Lure",
                85,
                "Umpan predator berbau tajam. Sangat efektif memancing Stingray, Sea Turtle & Hiu.",
                illegalOnly: true)
        };

        private static readonly FishingUpgradeKind[] UpgradeKinds =
        {
            FishingUpgradeKind.Rod,
            FishingUpgradeKind.Line,
            FishingUpgradeKind.Hook,
            FishingUpgradeKind.Bobber
        };

        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private OverlayBridgeServer _lastOverlayBridge;
        private readonly List<FishSpeciesDef> _carriedFish = new List<FishSpeciesDef>(8);
        private readonly List<BaitOffer> _visibleBaits = new List<BaitOffer>(5);

        private FishBuyerDef _activeBuyer;
        private bool _waitAcceptRelease;
        private string _notice = string.Empty;
        private bool _noticeIsError;
        private long _noticeUntilMs;

        public bool IsOpen => _activeBuyer != null;

        public FishBuyerDef ActiveBuyer => _activeBuyer;

        public void Open(FishBuyerDef buyer)
        {
            _activeBuyer = buyer;
            _notice = string.Empty;
            _noticeIsError = false;
            _noticeUntilMs = 0;
            _waitAcceptRelease = true;
            _overlaySession.ResetCache();
            _ui.ResetInputState();
        }

        public void Close()
        {
            _activeBuyer = null;
            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(_lastOverlayBridge, OverlayInventorySnapshot.ClosedJson(true));
            _ui.ResetInputState();
        }

        public void SetFeedback(string message, bool isError, long nowMs)
        {
            _notice = message ?? string.Empty;
            _noticeIsError = isError;
            _noticeUntilMs = nowMs + NoticeDurationMs;
            _overlaySession.InvalidateState();
        }

        public void UpdateAndDraw(
            InventoryService inventory,
            ItemDefCatalog catalog,
            FishingPersistenceData stats,
            long nowMs,
            Action<FishBuyerDef, FishingShopCommand> onCommand,
            int bankBalance = 0)
        {
            if (_activeBuyer == null || inventory == null || catalog == null || stats == null)
            {
                return;
            }

            int safeBankBalance = Math.Max(0, bankBalance);
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate)
                || EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendCancel))
            {
                Close();
                return;
            }

            RebuildTabData(inventory);

            OverlayBridgeServer bridge = inventory.OverlayBridge;
            _lastOverlayBridge = bridge;
            if (bridge != null && bridge.HasConnectedClients)
            {
                _overlaySession.ApplyGameState(true);
                if (DrainOverlayCommands(bridge, onCommand))
                {
                    return;
                }

                float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
                int cx = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.X / screenW) * 10000f), 0, 10000);
                int cy = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.Y / 1080f) * 10000f), 0, 10000);
                bool lbtn = _ui.LeftPressed;
                bool rbtn = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorCancel);
                int wheel = _ui.ScrollUp ? 120 : (_ui.ScrollDown ? -120 : 0);

                _overlaySession.SyncState(bridge, nowMs, () => BuildOverlayStateJson(inventory, catalog, stats, safeBankBalance, nowMs));
                _overlaySession.SyncCursor(bridge, nowMs, cx, cy, lbtn, rbtn, wheel);
                return;
            }

            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(bridge, OverlayInventorySnapshot.ClosedJson(true));
        }

        private void RebuildTabData(InventoryService inventory)
        {
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;

            _carriedFish.Clear();
            for (int i = 0; i < FishingCatalog.Species.Count; i++)
            {
                FishSpeciesDef sp = FishingCatalog.Species[i];
                if (sp.IsIllegal == isFence && inventory.Inventory.GetTotalAmount(sp.ItemName) > 0)
                {
                    _carriedFish.Add(sp);
                }
            }

            _visibleBaits.Clear();
            for (int i = 0; i < AllBaitOffers.Length; i++)
            {
                BaitOffer offer = AllBaitOffers[i];
                if (isFence || !offer.IllegalOnly)
                {
                    _visibleBaits.Add(offer);
                }
            }
        }

        private string BuildOverlayStateJson(
            InventoryService inventory,
            ItemDefCatalog catalog,
            FishingPersistenceData stats,
            int bankBalance,
            long nowMs)
        {
            bool isFence = _activeBuyer.Kind == FishingBuyerKind.IllegalFence;
            FishingSaleCalculator.PreviewSale(inventory.Inventory, _activeBuyer.Kind, out int totalCount, out int totalPayout, stats);

            var fishDtos = new List<OverlayFishingFishEntry>(_carriedFish.Count);
            for (int i = 0; i < _carriedFish.Count; i++)
            {
                FishSpeciesDef sp = _carriedFish[i];
                catalog.TryGet(sp.ItemName, out ItemDef def);
                int qty = inventory.Inventory.GetTotalAmount(sp.ItemName);
                int trophies = stats != null ? Math.Min(qty, stats.GetTrophyCount(sp.ItemName)) : 0;
                int singlePayout = qty * sp.SellPrice + trophies * FishingSaleCalculator.GetTrophyUnitBonus(sp);
                fishDtos.Add(new OverlayFishingFishEntry
                {
                    ItemName = sp.ItemName,
                    Label = sp.Label,
                    Icon = def != null && !string.IsNullOrWhiteSpace(def.IconName) ? def.IconName : sp.ItemName,
                    Description = def != null && !string.IsNullOrWhiteSpace(def.Description)
                        ? def.Description
                        : "Hasil tangkapan segar siap jual.",
                    Tier = sp.Tier.ToString(),
                    IsIllegal = sp.IsIllegal,
                    Quantity = qty,
                    UnitPrice = sp.SellPrice,
                    TrophyCount = trophies,
                    TotalPayout = singlePayout
                });
            }

            var baitDtos = new List<OverlayFishingBaitEntry>(_visibleBaits.Count);
            for (int i = 0; i < _visibleBaits.Count; i++)
            {
                BaitOffer offer = _visibleBaits[i];
                catalog.TryGet(offer.ItemName, out ItemDef def);
                baitDtos.Add(new OverlayFishingBaitEntry
                {
                    ItemName = offer.ItemName,
                    Label = offer.Label,
                    Icon = def != null && !string.IsNullOrWhiteSpace(def.IconName) ? def.IconName : offer.ItemName,
                    Description = offer.Description,
                    UnitPrice = offer.UnitPrice,
                    OwnedQuantity = inventory.Inventory.GetTotalAmount(offer.ItemName),
                    DirtyOnly = offer.IllegalOnly || FishingUpgradeCatalog.RequiresDirtyMoneyForBait(offer.ItemName)
                });
            }

            int shopMaxLv = FishingUpgradeCatalog.GetMaxLevelForShop(isFence);
            var upgradeDtos = new List<OverlayFishingUpgradeEntry>(UpgradeKinds.Length);
            for (int i = 0; i < UpgradeKinds.Length; i++)
            {
                FishingUpgradeKind kind = UpgradeKinds[i];
                int curLv = stats.GetUpgradeLevel(kind);
                int displayMax = Math.Max(shopMaxLv, curLv);
                bool isMax = curLv >= shopMaxLv;
                int nextLv = Math.Min(shopMaxLv, curLv + 1);
                upgradeDtos.Add(new OverlayFishingUpgradeEntry
                {
                    Kind = kind.ToString(),
                    DisplayName = FishingUpgradeCatalog.UpgradeDisplayName(kind),
                    CurrentLevel = curLv,
                    ShopMaxLevel = shopMaxLv,
                    DisplayMaxLevel = displayMax,
                    IsMax = isMax,
                    TierName = FishingUpgradeCatalog.TierName(kind, curLv),
                    NextTierName = isMax ? string.Empty : FishingUpgradeCatalog.TierName(kind, nextLv),
                    CurrentBonus = FishingUpgradeCatalog.TierBonusDescription(kind, curLv),
                    NextBonus = isMax ? string.Empty : FishingUpgradeCatalog.TierBonusDescription(kind, nextLv),
                    Cost = isMax ? 0 : FishingUpgradeCatalog.GetUpgradeCost(kind, curLv),
                    DirtyOnly = !isMax && FishingUpgradeCatalog.RequiresDirtyMoneyForUpgrade(curLv)
                });
            }

            string activeNotice = !string.IsNullOrEmpty(_notice) && nowMs <= _noticeUntilMs ? _notice : string.Empty;
            var desc = new OverlayFishingShopDescriptor
            {
                BuyerName = _activeBuyer.Name ?? (isFence ? "Black Market Fish Fence" : "Toko Pancing"),
                IsIllegalFence = isFence,
                DirtyMoney = inventory.Inventory.GetTotalAmount(FishingCatalog.ItemDirtyMoney),
                TotalFishCount = totalCount,
                TotalFishPayout = totalPayout,
                Notice = activeNotice,
                NoticeIsError = _noticeIsError,
                Fish = fishDtos,
                Baits = baitDtos,
                Upgrades = upgradeDtos
            };

            return OverlayShopSnapshot.BuildFishingShopStateJson(
                inventory.Inventory,
                inventory.GetCashTotal(),
                bankBalance,
                desc);
        }

        private bool DrainOverlayCommands(
            OverlayBridgeServer bridge,
            Action<FishBuyerDef, FishingShopCommand> onCommand)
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
                    Close();
                    return true;
                }

                FishingPaymentMethod payMethod = ParseFishingPaymentMethod(cmd);

                if (string.Equals(action, "sell_all", StringComparison.OrdinalIgnoreCase))
                {
                    onCommand?.Invoke(_activeBuyer, new FishingShopCommand(FishingShopActionKind.SellAllFish, paymentMethod: payMethod));
                    mutated = true;
                    continue;
                }

                if (string.Equals(action, "sell_species", StringComparison.OrdinalIgnoreCase)
                    && InventoryService.TryReadJsonString(cmd, "itemName", out string speciesItem))
                {
                    onCommand?.Invoke(_activeBuyer, new FishingShopCommand(
                        FishingShopActionKind.SellSingleSpecies,
                        itemName: speciesItem,
                        paymentMethod: payMethod));
                    mutated = true;
                    continue;
                }

                if (string.Equals(action, "buy_bait", StringComparison.OrdinalIgnoreCase)
                    && InventoryService.TryReadJsonString(cmd, "itemName", out string baitItem))
                {
                    int qty = InventoryService.TryReadJsonInt(cmd, "qty", out int q) ? Math.Max(1, Math.Min(20, q)) : 1;
                    int unitPrice = 0;
                    for (int i = 0; i < _visibleBaits.Count; i++)
                    {
                        if (string.Equals(_visibleBaits[i].ItemName, baitItem, StringComparison.OrdinalIgnoreCase))
                        {
                            unitPrice = _visibleBaits[i].UnitPrice;
                            break;
                        }
                    }

                    if (unitPrice > 0)
                    {
                        onCommand?.Invoke(_activeBuyer, new FishingShopCommand(
                            FishingShopActionKind.BuyBait,
                            itemName: baitItem,
                            quantity: qty,
                            unitPrice: unitPrice,
                            paymentMethod: payMethod));
                        mutated = true;
                    }
                    continue;
                }

                if (string.Equals(action, "upgrade_gear", StringComparison.OrdinalIgnoreCase)
                    && InventoryService.TryReadJsonString(cmd, "upgradeKind", out string kindStr)
                    && Enum.TryParse(kindStr, ignoreCase: true, out FishingUpgradeKind kind))
                {
                    onCommand?.Invoke(_activeBuyer, new FishingShopCommand(
                        FishingShopActionKind.UpgradeGear,
                        upgradeKind: kind,
                        paymentMethod: payMethod));
                    mutated = true;
                }
            }

            if (mutated)
            {
                _overlaySession.InvalidateState();
            }

            return false;
        }

        private static FishingPaymentMethod ParseFishingPaymentMethod(string json)
        {
            if (InventoryService.TryReadJsonString(json, "paymentMethod", out string pm))
            {
                if (string.Equals(pm, "bank", StringComparison.OrdinalIgnoreCase))
                    return FishingPaymentMethod.BankTransfer;
                if (string.Equals(pm, "dirty", StringComparison.OrdinalIgnoreCase))
                    return FishingPaymentMethod.DirtyMoney;
            }
            return FishingPaymentMethod.Cash;
        }
    }
}
