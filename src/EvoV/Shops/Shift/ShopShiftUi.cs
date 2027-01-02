using System;
using System.Collections.Generic;
using System.Windows.Forms;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.UI;
using GTA;
using LemonUI.Tools;
using Control = GTA.Control;

namespace EvoV.Shops
{
    /// <summary>
    /// Cashier Shift POS &amp; Report overlay host backed by React CashierShiftOverlay.
    /// </summary>
    internal sealed partial class ShopShiftUi
    {
        private const int PlayerControlGroup = 0;
        private const long StepNoticeDurationMs = 3400L;

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);

        private bool _waitAcceptRelease;
        private long _openedAtMs;
        private string _stepNotice = string.Empty;
        private bool _stepNoticePositive = true;
        private long _stepNoticeUntilMs;
        private ShiftCheckoutStep _lastStep = ShiftCheckoutStep.Scanning;
        private bool _wasEnterDown;
        private long _reportOpenedAtMs;

        public void OpenReport(long nowMs)
        {
            _reportOpenedAtMs = nowMs;
            _waitAcceptRelease = true;
            _canvas.ResetInputState();
            _overlaySession.ResetCache();
            SyncKeys();
        }

        public void ResetSelection(long nowMs)
        {
            _openedAtMs = nowMs;
            _stepNotice = string.Empty;
            _stepNoticeUntilMs = 0L;
            _lastStep = ShiftCheckoutStep.Scanning;
            _waitAcceptRelease = true;
            _canvas.ResetInputState();
            _overlaySession.ResetCache();
            SyncKeys();
        }

        public void NotifyOverlayClosed(OverlayBridgeServer bridge)
        {
            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(bridge, OverlayInventorySnapshot.ClosedJson(true));
        }

        public void FlushSprites()
        {
            _canvas.FlushAllTrackedSprites();
        }

        public void UpdateAndDrawCheckoutModal(
            ShopShiftSession session,
            ItemDefCatalog catalog,
            Random rng,
            long nowMs,
            bool isNightShift,
            out ShopShiftSubmission submission,
            out bool cancelled,
            InventoryService inventory = null)
        {
            submission = new ShopShiftSubmission(ShopShiftSubmissionKind.None, 0);
            cancelled = false;

            OverlayBridgeServer bridge = inventory?.OverlayBridge;
            ShiftCustomerOrder order = session?.ActiveOrder;
            if (order == null)
            {
                NotifyOverlayClosed(bridge);
                cancelled = true;
                return;
            }

            _canvas.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);
            SuppressExtraKeys();

            bool inputReady = nowMs - _openedAtMs >= 180L;
            if (inputReady &&
                (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendPauseAlternate) ||
                 EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendCancel)))
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                NotifyOverlayClosed(bridge);
                cancelled = true;
                return;
            }

            if (bridge != null && bridge.HasConnectedClients)
            {
                _overlaySession.ApplyGameState(true);
                if (order.CurrentStep != _lastStep)
                {
                    if (order.CurrentStep == ShiftCheckoutStep.CashPayment || order.CurrentStep == ShiftCheckoutStep.EdcPayment)
                    {
                        _stepNotice = string.Empty;
                        _stepNoticeUntilMs = 0L;
                    }

                    _lastStep = order.CurrentStep;
                    _overlaySession.InvalidateState();
                }

                if (DrainCheckoutOverlayCommands(bridge, session, rng, nowMs, ref submission, out bool closedByOverlay))
                {
                    NotifyOverlayClosed(bridge);
                    if (closedByOverlay)
                    {
                        cancelled = true;
                    }
                    return;
                }

                SyncOverlayCursor(bridge, nowMs);
                _overlaySession.SyncState(bridge, nowMs, () => BuildCheckoutOverlayJson(inventory, session, catalog, nowMs, isNightShift));
                return;
            }

            NotifyOverlayClosed(bridge);
        }

        private void PostStepNotice(string msg, bool isPositive, long nowMs)
        {
            _stepNotice = msg ?? string.Empty;
            _stepNoticePositive = isPositive;
            _stepNoticeUntilMs = nowMs + StepNoticeDurationMs;
        }

        private bool IsEnterJustPressed()
        {
            bool down = Game.IsKeyPressed(Keys.Enter) || Game.IsKeyPressed(Keys.Return);
            return down && !_wasEnterDown;
        }

        private void SyncKeys()
        {
            _wasEnterDown = Game.IsKeyPressed(Keys.Enter) || Game.IsKeyPressed(Keys.Return);
        }

        private static void SuppressExtraKeys()
        {
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendPause, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendPauseAlternate, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendCancel, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
        }

        private void SyncOverlayCursor(OverlayBridgeServer bridge, long nowMs)
        {
            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            int cx = EvoVMath.ClampInt((int)Math.Round((_canvas.Cursor.X / screenW) * 10000f), 0, 10000);
            int cy = EvoVMath.ClampInt((int)Math.Round((_canvas.Cursor.Y / 1080f) * 10000f), 0, 10000);
            bool lbtn = _canvas.LeftPressed;
            bool rbtn = EvoVNatives.IsDisabledControlPressed(PlayerControlGroup, (int)Control.CursorCancel);
            int wheel = _canvas.ScrollUp ? 120 : (_canvas.ScrollDown ? -120 : 0);
            _overlaySession.SyncCursor(bridge, nowMs, cx, cy, lbtn, rbtn, wheel);
        }

        private bool DrainCheckoutOverlayCommands(
            OverlayBridgeServer bridge,
            ShopShiftSession session,
            Random rng,
            long nowMs,
            ref ShopShiftSubmission submission,
            out bool closedByOverlay)
        {
            closedByOverlay = false;
            bool mutated = false;

            while (bridge.TryDequeueCommand(out string cmd))
            {
                if (string.IsNullOrWhiteSpace(cmd) || !InventoryService.TryReadJsonString(cmd, "action", out string action))
                {
                    continue;
                }

                if (string.Equals(action, "close", StringComparison.OrdinalIgnoreCase))
                {
                    EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                    closedByOverlay = true;
                    return true;
                }

                if (string.Equals(action, "scan", StringComparison.OrdinalIgnoreCase))
                {
                    if (InventoryService.TryReadJsonInt(cmd, "index", out int idx) &&
                        session.TryScanItem(idx, out bool requiresId, out bool allEmpty))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        if (requiresId)
                        {
                            PostStepNotice("Barang 21+! Periksa KTP pelanggan di bawah.", false, nowMs);
                        }
                        else if (allEmpty)
                        {
                            submission = new ShopShiftSubmission(ShopShiftSubmissionKind.AllRejected, 0);
                            return true;
                        }
                        mutated = true;
                    }
                    continue;
                }

                if (string.Equals(action, "id_approve", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(action, "id_reject", StringComparison.OrdinalIgnoreCase))
                {
                    bool approve = string.Equals(action, "id_approve", StringComparison.OrdinalIgnoreCase);
                    ShiftStepFeedback fb = session.ResolveIdCheck(approve, rng, out bool readyEmpty);
                    PostStepNotice(fb.Message, fb.IsPositive, nowMs);
                    EvoVNatives.PlaySoundFrontend(
                        -1,
                        fb.IsPositive ? "PICK_UP" : "CHECKPOINT_MISSED",
                        fb.IsPositive ? "HUD_FRONTEND_DEFAULT_SOUNDSET" : "HUD_MINI_GAME_SOUNDSET",
                        true);
                    if (readyEmpty)
                    {
                        submission = new ShopShiftSubmission(ShopShiftSubmissionKind.AllRejected, 0);
                        return true;
                    }
                    mutated = true;
                    continue;
                }

                if (string.Equals(action, "reject_fake", StringComparison.OrdinalIgnoreCase))
                {
                    ShiftStepFeedback fb = session.RejectCounterfeitCash(rng);
                    PostStepNotice(fb.Message, fb.IsPositive, nowMs);
                    EvoVNatives.PlaySoundFrontend(
                        -1,
                        fb.IsPositive ? "PICK_UP" : "CHECKPOINT_MISSED",
                        fb.IsPositive ? "HUD_FRONTEND_DEFAULT_SOUNDSET" : "HUD_MINI_GAME_SOUNDSET",
                        true);
                    mutated = true;
                    continue;
                }

                if (string.Equals(action, "submit_cash", StringComparison.OrdinalIgnoreCase))
                {
                    int amount = InventoryService.TryReadJsonInt(cmd, "amount", out int parsed) ? Math.Max(0, parsed) : 0;
                    submission = new ShopShiftSubmission(ShopShiftSubmissionKind.Cash, amount);
                    return true;
                }

                if (string.Equals(action, "submit_edc", StringComparison.OrdinalIgnoreCase))
                {
                    int amount = InventoryService.TryReadJsonInt(cmd, "amount", out int parsed) ? Math.Max(0, parsed) : 0;
                    submission = new ShopShiftSubmission(ShopShiftSubmissionKind.Edc, amount);
                    return true;
                }
            }

            if (mutated)
            {
                _overlaySession.InvalidateState();
            }

            return false;
        }

        private string BuildCheckoutOverlayJson(
            InventoryService inventory,
            ShopShiftSession session,
            ItemDefCatalog catalog,
            long nowMs,
            bool isNightShift)
        {
            ShiftCustomerOrder order = session.ActiveOrder;
            var itemDtos = new List<OverlayCashierCartItemEntry>(order.Items.Count);
            for (int i = 0; i < order.Items.Count; i++)
            {
                ShiftCartItem it = order.Items[i];
                ItemDef def = null;
                if (catalog != null) catalog.TryGet(it.ItemName, out def);
                itemDtos.Add(new OverlayCashierCartItemEntry
                {
                    ItemName = it.ItemName,
                    Label = it.Label,
                    Icon = def != null && !string.IsNullOrWhiteSpace(def.IconName) ? def.IconName : it.ItemName,
                    Quantity = it.Quantity,
                    Subtotal = it.Subtotal,
                    Barcode = it.Barcode,
                    IsAgeRestricted = it.IsAgeRestricted,
                    IsScanned = it.IsScanned,
                    IsRejected = it.IsRejected
                });
            }

            var billDtos = new List<OverlayCashierCashBillEntry>(order.CashBills.Count);
            for (int i = 0; i < order.CashBills.Count; i++)
            {
                ShiftCashBill b = order.CashBills[i];
                billDtos.Add(new OverlayCashierCashBillEntry
                {
                    Value = b.Value,
                    SerialNumber = b.SerialNumber,
                    IsCounterfeit = b.IsCounterfeit
                });
            }

            OverlayCashierIdCardEntry idDto = order.IdCard != null
                ? new OverlayCashierIdCardEntry
                {
                    FullName = order.IdCard.FullName,
                    SerialNumber = order.IdCard.SerialNumber,
                    DobDisplay = order.IdCard.DobDisplay,
                    ExpiryDisplay = order.IdCard.ExpiryDisplay,
                    CurrentYear = ShopShiftSession.CurrentYear
                }
                : null;

            string activeNotice = nowMs < _stepNoticeUntilMs && !string.IsNullOrEmpty(_stepNotice) ? _stepNotice : string.Empty;
            string storeName = !string.IsNullOrWhiteSpace(session.Store?.Name)
                ? session.Store.Name.ToUpperInvariant()
                : "24/7 SUPERMARKET";

            var desc = new OverlayCashierShiftDescriptor
            {
                Mode = "checkout",
                StoreName = storeName,
                IsNightShift = isNightShift,
                NightBonus = ShopShiftSession.NightShiftBonus,
                WagesEarned = session.WagesEarned,
                TipsEarned = session.TipsEarned,
                CustomersServed = session.CustomersServed,
                CurrentStreak = session.CurrentStreak,
                Notice = activeNotice,
                NoticeIsPositive = _stepNoticePositive,
                Order = new OverlayCashierOrderDescriptor
                {
                    Step = MapCheckoutStepKey(order.CurrentStep),
                    PaymentMethod = order.PaymentMethod == ShiftPaymentMethod.EdcCard ? "edc" : "cash",
                    Items = itemDtos,
                    ActiveTotalPrice = order.ActiveTotalPrice,
                    CashTendered = order.CashTendered,
                    ActiveExpectedChange = order.ActiveExpectedChange,
                    IsKeepTheChangeActive = order.IsKeepTheChangeActive,
                    ActiveTipAmount = order.ActiveTipAmount,
                    CashBills = billDtos,
                    CashDrawerDenominations = ShopShiftSession.CashDrawerDenominations,
                    IdCard = idDto
                }
            };

            return OverlayShopSnapshot.BuildCashierShiftStateJson(
                inventory?.Inventory,
                inventory != null ? inventory.GetCashTotal() : 0,
                inventory != null ? inventory.CurrentBankBalance : 0,
                desc);
        }

        private static string MapCheckoutStepKey(ShiftCheckoutStep step)
        {
            switch (step)
            {
                case ShiftCheckoutStep.IdVerification: return "id_verification";
                case ShiftCheckoutStep.CashPayment: return "cash_payment";
                case ShiftCheckoutStep.EdcPayment: return "edc_payment";
                default: return "scanning";
            }
        }
    }
}
