using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using EvoV.AI;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Control = GTA.Control;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    /// <summary>
    /// Compact Dark Glass Floating Dock POS overlay for Cashier Shift, unified with InventoryUi and ShopUi.
    /// Features enlarged legible typography, fuller tactile item cards with complete barcode laser sweep
    /// before stage transitions (including the last item), progressive stage collapse, and clean click-first UI.
    /// Strictly Matcha Noir &amp; Hot Pink (ASCII/Latin glyphs only, no timer).
    /// </summary>
    internal sealed partial class ShopShiftUi
    {
        private const int PlayerControlGroup = 0;
        private const long ScanFlashDurationMs = 260L;
        private const long StepNoticeDurationMs = 3400L;

        // Subtle fill-first tints strictly within Matcha Noir, Hot Pink & Soft Aqua
        private static readonly Color ScannedTileBg = Color.FromArgb(185, 22, 40, 28);
        private static readonly Color RejectedTileBg = Color.FromArgb(180, 48, 22, 26);
        private static readonly Color MatchaSoftBg = Color.FromArgb(42, 103, 156, 63);
        private static readonly Color AquaSoftBg = Color.FromArgb(36, 137, 212, 207);
        private static readonly Color UvGenuineOverlayBg = Color.FromArgb(145, 16, 22, 38);
        private static readonly Color UvFakeOverlayBg = Color.FromArgb(170, 18, 18, 22);
        private static readonly Color UvStripGlow = Color.FromArgb(52, 137, 212, 207);
        private static readonly Color UvStripCore = Color.FromArgb(235, 137, 212, 207);
        private static readonly Color UvStripViolet = Color.FromArgb(175, 178, 128, 255);
        private static readonly Color UvGenuineBorder = Color.FromArgb(165, 137, 212, 207);
        private static readonly Color UvFakeBorder = Color.FromArgb(72, 110, 112, 122);
        private static readonly Color BillGenuineBg = Color.FromArgb(208, 22, 34, 26);
        private static readonly Color SubtleSurfaceBg = Color.FromArgb(180, 12, 16, 13);

        private readonly struct ShiftBounds
        {
            public readonly float ScreenW;
            public readonly InventoryUiLayout.RectF HeaderLeft;
            public readonly InventoryUiLayout.RectF HeaderRight;
            public readonly InventoryUiLayout.RectF MainPanel;
            public readonly InventoryUiLayout.RectF ReceiptPanel;

            public ShiftBounds(
                float screenW,
                InventoryUiLayout.RectF headerLeft,
                InventoryUiLayout.RectF headerRight,
                InventoryUiLayout.RectF mainPanel,
                InventoryUiLayout.RectF receiptPanel)
            {
                ScreenW = screenW;
                HeaderLeft = headerLeft;
                HeaderRight = headerRight;
                MainPanel = mainPanel;
                ReceiptPanel = receiptPanel;
            }
        }

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private readonly List<int> _changeTray = new List<int>(16);
        private readonly bool[] _wasDigitDown = new bool[10];

        private bool _waitAcceptRelease;
        private long _openedAtMs;
        private bool _uvActive;
        private string _edcInput = string.Empty;
        private int _lastScannedItemIndex = -1;
        private long _scanFlashUntilMs;
        private int _pendingScanIndex = -1;
        private long _pendingScanCommitAtMs;
        private string _stepNotice = string.Empty;
        private bool _stepNoticePositive = true;
        private long _stepNoticeUntilMs;
        private ShiftCheckoutStep _lastStep = ShiftCheckoutStep.Scanning;

        private bool _wasUKeyDown;
        private bool _wasRKeyDown;
        private bool _wasFKeyDown;
        private bool _wasBackDown;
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
            _uvActive = false;
            _changeTray.Clear();
            _edcInput = string.Empty;
            _lastScannedItemIndex = -1;
            _scanFlashUntilMs = 0L;
            _pendingScanIndex = -1;
            _pendingScanCommitAtMs = 0L;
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

        public void DrawShiftHud(ShopShiftSession session, bool isNightShift, string statusLine)
        {
            if (session == null)
            {
                return;
            }

            float screenW = InventoryUiLayout.NormalizeScreenWidth(GameScreen.AspectRatio);
            const float barW = 640f;
            const float barH = 54f;
            float x = (screenW - barW) * 0.5f;
            const float y = 996f;

            // Slim floating caption row above the glass metric bar
            float capY = y - 24f;
            string storeName = !string.IsNullOrWhiteSpace(session.Store.Name)
                ? session.Store.Name.ToUpperInvariant()
                : "24/7 SUPERMARKET";
            float storeMaxW = isNightShift ? 260f : 360f;
            string fittedStore = _canvas.FitTextWithEllipsis(storeName, storeMaxW, 0.25f, Font.ChaletComprimeCologne);
            _canvas.DrawText(fittedStore, x + 2f, capY, 0.25f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            if (isNightShift)
            {
                float storeW = _canvas.MeasureTextWidth(fittedStore, 0.25f, Font.ChaletComprimeCologne);
                DrawFlatPill(x + 10f + storeW, capY + 1f, 84f, 18f, $"MALAM +${ShopShiftSession.NightShiftBonus}", UiColors.AccentSoft, UiColors.Accent, 0.17f);
            }

            string safeStatus = string.IsNullOrWhiteSpace(statusLine) ? "Menunggu pelanggan..." : statusLine;
            string fittedStatus = _canvas.FitTextWithEllipsis(safeStatus, 260f, 0.20f, Font.ChaletLondon);
            _canvas.DrawText(fittedStatus, x + barW - 2f, capY + 2f, 0.20f, UiColors.TextSecondary, Alignment.Right, Font.ChaletLondon);

            // Main Dark Glass Floating Metric Bar (no vertical border strip)
            InventoryPalette.DrawGlassPanel(_canvas, x, y, barW, barH);

            // Column 1: Upah Shift
            float col1X = x + 18f;
            _canvas.DrawText("UPAH SHIFT", col1X, y + 6f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(InventoryPalette.Cash(session.WagesEarned), col1X, y + 21f, 0.32f, UiColors.Success, Alignment.Left, Font.ChaletComprimeCologne);

            // Divider 1
            float div1X = x + 130f;
            _canvas.DrawRect(div1X, y + 12f, 1f, barH - 24f, UiColors.Divider);

            // Column 2: Tip Jar
            float col2X = div1X + 18f;
            _canvas.DrawText("TIP JAR", col2X, y + 6f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(
                InventoryPalette.Cash(session.TipsEarned),
                col2X,
                y + 21f,
                0.32f,
                session.TipsEarned > 0 ? UiColors.Accent : UiColors.TextSecondary,
                Alignment.Left,
                Font.ChaletComprimeCologne);

            // Divider 2
            float div2X = x + 248f;
            _canvas.DrawRect(div2X, y + 12f, 1f, barH - 24f, UiColors.Divider);

            // Column 3: Pelanggan
            float col3X = div2X + 18f;
            _canvas.DrawText("PELANGGAN", col3X, y + 6f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(session.CustomersServed.ToString(CultureInfo.InvariantCulture), col3X, y + 21f, 0.32f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            // Divider 3
            float div3X = x + 366f;
            _canvas.DrawRect(div3X, y + 12f, 1f, barH - 24f, UiColors.Divider);

            // Column 4: Streak
            float col4X = div3X + 18f;
            _canvas.DrawText("STREAK", col4X, y + 6f, 0.17f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(session.CurrentStreak.ToString(CultureInfo.InvariantCulture) + "x", col4X, y + 21f, 0.32f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            // Right flat hint pill: [X] Akhiri Shift
            const float exitW = 124f;
            const float exitH = 28f;
            DrawFlatPill(
                x + barW - 14f - exitW,
                y + (barH - exitH) * 0.5f,
                exitW,
                exitH,
                "[X] Akhiri Shift",
                UiColors.Slot,
                UiColors.TextSecondary,
                0.19f);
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
                _canvas.FlushAllTrackedSprites();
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
                _canvas.FlushAllTrackedSprites();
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

            ShiftBounds layout = ComputeShiftBounds(GameScreen.AspectRatio);
            UiKit.Backdrop(_canvas, layout.ScreenW);

            // 1. Split Floating Glass Header
            if (DrawHeader(layout.HeaderLeft, layout.HeaderRight, session, order, isNightShift, inputReady))
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                _canvas.FlushAllTrackedSprites();
                cancelled = true;
                return;
            }

            // 2. Left Floating Glass Workstation (Progressive Stage Focus)
            DrawWorkstationPanel(
                layout.MainPanel,
                session,
                order,
                catalog,
                rng,
                nowMs,
                inputReady,
                ref submission);

            if (submission.Kind != ShopShiftSubmissionKind.None)
            {
                _canvas.FlushAllTrackedSprites();
                return;
            }

            // 3. Right Floating Glass Receipt Dock
            DrawReceiptDock(layout.ReceiptPanel, session, order);

            // Sync keyboard edge states after handling frame inputs
            SyncKeys();

            // Draw cursor above everything and flush stale textures
            _canvas.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(catalog?.CatalogPath));
            _canvas.FlushStaleSprites();
        }

        private static ShiftBounds ComputeShiftBounds(float aspectRatio)
        {
            float screenW = InventoryUiLayout.NormalizeScreenWidth(aspectRatio);

            const float headerH = 58f;
            const float panelGap = 14f;
            const float mainPanelH = 434f;

            float totalW = Math.Min(920f, Math.Max(780f, screenW - 80f));
            float leftPanelW = (float)Math.Floor((totalW - panelGap) * 0.645f);
            float rightPanelW = totalW - panelGap - leftPanelW;

            float totalH = headerH + panelGap + mainPanelH;
            float startX = Math.Max(20f, (float)Math.Floor((screenW - totalW) * 0.5f));
            float startY = Math.Max(20f, (float)Math.Floor((1080f - totalH) * 0.5f));

            var headerLeft = new InventoryUiLayout.RectF(startX, startY, leftPanelW, headerH);
            var headerRight = new InventoryUiLayout.RectF(startX + leftPanelW + panelGap, startY, rightPanelW, headerH);

            float mainY = startY + headerH + panelGap;
            var mainPanel = new InventoryUiLayout.RectF(startX, mainY, leftPanelW, mainPanelH);
            var receiptPanel = new InventoryUiLayout.RectF(startX + leftPanelW + panelGap, mainY, rightPanelW, mainPanelH);

            return new ShiftBounds(screenW, headerLeft, headerRight, mainPanel, receiptPanel);
        }

        private bool DrawHeader(
            InventoryUiLayout.RectF left,
            InventoryUiLayout.RectF right,
            ShopShiftSession session,
            ShiftCustomerOrder order,
            bool isNightShift,
            bool inputReady)
        {
            // Left Floating Header: Back + Store Name + Customer Quote + Phase Pill
            InventoryPalette.DrawGlassPanel(_canvas, left.X, left.Y, left.W, left.H);

            const float backBtnH = 32f;
            float backBtnY = left.Y + (left.H - backBtnH) * 0.5f;
            if (UiKit.BackButton(_canvas, left.X + 10f, backBtnY, backBtnH, out float backW, allowClick: inputReady))
            {
                return true;
            }

            float divX = left.X + 10f + backW + 8f;
            _canvas.DrawRect(divX, left.Y + (left.H - 24f) * 0.5f, 1f, 24f, UiColors.Divider);

            float titleX = divX + 12f;
            float titleMaxW = Math.Max(120f, left.Right - titleX - 14f);
            string storeName = !string.IsNullOrWhiteSpace(session.Store.Name)
                ? session.Store.Name.ToUpperInvariant()
                : "24/7 SUPERMARKET";
            string fittedStore = _canvas.FitTextWithEllipsis(storeName, titleMaxW, 0.34f, Font.ChaletComprimeCologne);
            _canvas.DrawText(fittedStore, titleX, left.Y + 5f, 0.34f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            string quoteLine = $"{order.CustomerName}  -  \"{order.Quote}\"";
            string fittedQuote = _canvas.FitTextWithEllipsis(quoteLine, titleMaxW, 0.21f, Font.ChaletLondon);
            _canvas.DrawText(fittedQuote, titleX, left.Y + 32f, 0.21f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);

            // Right Floating Header: Upah Shift + Streak (+ optional Night Bonus)
            InventoryPalette.DrawGlassPanel(_canvas, right.X, right.Y, right.W, right.H);

            float wageX = right.X + 14f;
            _canvas.DrawText("UPAH SHIFT", wageX, right.Y + 7f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(InventoryPalette.Cash(session.TotalEarned), wageX, right.Y + 23f, 0.30f, UiColors.Success, Alignment.Left, Font.ChaletComprimeCologne);

            float midDivX = right.X + 114f;
            _canvas.DrawRect(midDivX, right.Y + (right.H - 26f) * 0.5f, 1f, 26f, UiColors.Divider);

            float streakX = midDivX + 12f;
            _canvas.DrawText("STREAK", streakX, right.Y + 7f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            string streakVal = session.CurrentStreak.ToString(CultureInfo.InvariantCulture) + "x";
            _canvas.DrawText(streakVal, streakX, right.Y + 23f, 0.30f, session.CurrentStreak >= 1 ? UiColors.Text : UiColors.TextSecondary, Alignment.Left, Font.ChaletComprimeCologne);

            if (isNightShift)
            {
                const float nightW = 92f;
                DrawFlatPill(
                    right.Right - 12f - nightW,
                    right.Y + (right.H - 24f) * 0.5f,
                    nightW,
                    24f,
                    $"MALAM +${ShopShiftSession.NightShiftBonus}",
                    UiColors.AccentSoft,
                    UiColors.Accent,
                    0.18f);
            }

            return false;
        }

        private void DrawFlatPill(
            float x,
            float y,
            float w,
            float h,
            string text,
            Color bg,
            Color fg,
            float scale)
        {
            _canvas.DrawRect(x, y, w, h, bg);
            _canvas.DrawTextCenteredY(text, x + w * 0.5f, y, h, scale, fg, Alignment.Center, Font.ChaletLondon);
        }

        private bool DrawCleanButton(
            float x,
            float y,
            float w,
            float h,
            string label,
            Color bg,
            Color fg,
            bool inputReady,
            Color hoverBg = default,
            Color hoverFg = default,
            Color activeBorder = default,
            Color hoverBorder = default,
            float textScale = 0.23f)
        {
            bool hovered = _canvas.Hit(x, y, w, h);
            Color resolvedBg = hovered
                ? (hoverBg.IsEmpty
                    ? Color.FromArgb(
                        Math.Min(255, bg.A + 28),
                        Math.Min(255, bg.R + 18),
                        Math.Min(255, bg.G + 18),
                        Math.Min(255, bg.B + 18))
                    : hoverBg)
                : bg;
            Color resolvedFg = (hovered && !hoverFg.IsEmpty) ? hoverFg : fg;

            _canvas.DrawRect(x, y, w, h, resolvedBg);
            _canvas.DrawRect(x, y, w, 1f, UiColors.GlassSheen);

            if (hovered)
            {
                Color stroke = hoverBorder.IsEmpty ? UiColors.GlassBorderHover : hoverBorder;
                _canvas.DrawOutline(x, y, w, h, 1.25f, stroke);
            }
            else if (!activeBorder.IsEmpty)
            {
                _canvas.DrawOutline(x, y, w, h, 1f, activeBorder);
            }

            _canvas.DrawTextCenteredY(label, x + w * 0.5f, y, h, textScale, resolvedFg, Alignment.Center, Font.ChaletLondon);
            return inputReady && hovered && _canvas.LeftJustPressed;
        }

        private static void GetPhasePillStyle(
            ShiftCheckoutStep step,
            out string text,
            out Color bg,
            out Color fg)
        {
            switch (step)
            {
                case ShiftCheckoutStep.IdVerification:
                    text = "CEK KTP 21+";
                    bg = UiColors.AccentSoft;
                    fg = UiColors.Accent;
                    break;
                case ShiftCheckoutStep.CashPayment:
                    text = "TUNAI & UV";
                    bg = MatchaSoftBg;
                    fg = UiColors.Success;
                    break;
                case ShiftCheckoutStep.EdcPayment:
                    text = "KARTU EDC";
                    bg = AquaSoftBg;
                    fg = UiColors.CatConsumable;
                    break;
                default:
                    text = "SCAN BARANG";
                    bg = MatchaSoftBg;
                    fg = UiColors.Success;
                    break;
            }
        }

        private int GetTrayTotal()
        {
            int sum = 0;
            for (int i = 0; i < _changeTray.Count; i++) sum += _changeTray[i];
            return sum;
        }

        private void PostStepNotice(string msg, bool isPositive, long nowMs)
        {
            _stepNotice = msg ?? string.Empty;
            _stepNoticePositive = isPositive;
            _stepNoticeUntilMs = nowMs + StepNoticeDurationMs;
        }

        private bool IsDigitJustPressed(int digit)
        {
            if (digit < 0 || digit > 9) return false;
            bool down = IsDigitDown(digit);
            return down && !_wasDigitDown[digit];
        }

        private static bool IsDigitDown(int digit)
        {
            Keys top = (Keys)((int)Keys.D0 + digit);
            Keys pad = (Keys)((int)Keys.NumPad0 + digit);
            return Game.IsKeyPressed(top) || Game.IsKeyPressed(pad);
        }

        private static bool IsKeyJustPressed(Keys key, ref bool wasDown)
        {
            bool down = Game.IsKeyPressed(key);
            return down && !wasDown;
        }

        private bool IsEnterJustPressed()
        {
            bool down = Game.IsKeyPressed(Keys.Enter) || Game.IsKeyPressed(Keys.Return);
            return down && !_wasEnterDown;
        }

        private void SyncKeys()
        {
            for (int d = 0; d <= 9; d++)
            {
                _wasDigitDown[d] = IsDigitDown(d);
            }

            _wasUKeyDown = Game.IsKeyPressed(Keys.U);
            _wasRKeyDown = Game.IsKeyPressed(Keys.R);
            _wasFKeyDown = Game.IsKeyPressed(Keys.F);
            _wasBackDown = Game.IsKeyPressed(Keys.Back);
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
