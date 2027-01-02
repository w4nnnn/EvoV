using System;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using Control = GTA.Control;

namespace EvoV.Shops
{
    internal sealed partial class ShopShiftUi
    {
        public bool UpdateAndDrawShiftReportModal(
            ShopShiftReport report,
            ItemDefCatalog catalog,
            long nowMs,
            InventoryService inventory = null)
        {
            OverlayBridgeServer bridge = inventory?.OverlayBridge;
            if (report == null)
            {
                NotifyOverlayClosed(bridge);
                return true;
            }

            _canvas.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);
            SuppressExtraKeys();

            bool inputReady = nowMs - _reportOpenedAtMs >= 240L;
            if (inputReady &&
                (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendPauseAlternate) ||
                 EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendCancel) ||
                 EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.Context) ||
                 IsEnterJustPressed()))
            {
                EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                NotifyOverlayClosed(bridge);
                SyncKeys();
                return true;
            }

            if (bridge != null && bridge.HasConnectedClients)
            {
                _overlaySession.ApplyGameState(true);
                while (bridge.TryDequeueCommand(out string cmd))
                {
                    if (!string.IsNullOrWhiteSpace(cmd) &&
                        InventoryService.TryReadJsonString(cmd, "action", out string action) &&
                        (string.Equals(action, "close_report", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(action, "close", StringComparison.OrdinalIgnoreCase)))
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                        NotifyOverlayClosed(bridge);
                        SyncKeys();
                        return true;
                    }
                }

                SyncKeys();
                SyncOverlayCursor(bridge, nowMs);
                _overlaySession.SyncState(bridge, nowMs, () => BuildReportOverlayJson(inventory, report));
                return false;
            }

            SyncKeys();
            NotifyOverlayClosed(bridge);
            return false;
        }

        private static string BuildReportOverlayJson(InventoryService inventory, ShopShiftReport report)
        {
            var desc = new OverlayCashierShiftDescriptor
            {
                Mode = "report",
                StoreName = report.StoreName.ToUpperInvariant(),
                WagesEarned = report.WagesEarned,
                TipsEarned = report.TipsEarned,
                CustomersServed = report.CustomersServed,
                CurrentStreak = report.BestStreak,
                Report = new OverlayCashierReportDescriptor
                {
                    StoreName = report.StoreName.ToUpperInvariant(),
                    EndReasonLabel = report.EndReasonLabel,
                    Grade = report.Grade,
                    CustomersServed = report.CustomersServed,
                    AccurateCount = report.AccurateCount,
                    AccuracyPercent = report.AccuracyPercent,
                    BestStreak = report.BestStreak,
                    DurationDisplay = report.DurationDisplay,
                    WagesEarned = report.WagesEarned,
                    WageDestination = report.WageDestination,
                    TipsEarned = report.TipsEarned,
                    TippedCustomersCount = report.TippedCustomersCount,
                    TipDestination = report.TipDestination,
                    TotalEarned = report.TotalEarned,
                    IdChecksCorrect = report.IdChecksCorrect,
                    CounterfeitsCaught = report.CounterfeitsCaught
                }
            };

            return OverlayShopSnapshot.BuildCashierShiftStateJson(
                inventory?.Inventory,
                inventory != null ? inventory.GetCashTotal() : 0,
                inventory != null ? inventory.CurrentBankBalance : 0,
                desc);
        }
    }
}
