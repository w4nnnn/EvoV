using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using EvoV.AI;
using EvoV.GameBridge;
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
    internal enum ShopRegisterAction
    {
        None = 0,
        OpenShop = 1,
        StartCashierShift = 2
    }

    /// <summary>
    /// Compact world-anchored [E] floating action menu at retail cash registers (Opsi A):
    /// 1) Belanja, 2) Kerja Kasir. Delegates input &amp; rendering to <see cref="ContextActionMenuController"/>.
    /// </summary>
    internal sealed class ShopRegisterMenuUi
    {
        private readonly ContextActionMenuController _controller = new ContextActionMenuController();
        private readonly List<ContextMenuItem> _drawItems = new List<ContextMenuItem>(2);
        private ShopLocation _store;

        public bool IsOpen => _store != null;

        public ShopLocation ActiveStore => _store;

        public void Open(ShopLocation store, long nowMs)
        {
            _store = store;
            _controller.Open(nowMs);
        }

        public void Close()
        {
            _store = null;
            _controller.Close();
        }

        public void UpdateAndDraw(Vector3 anchorWorldPos, long nowMs, out ShopRegisterAction chosenAction, out bool cancelled)
        {
            chosenAction = ShopRegisterAction.None;
            cancelled = false;

            if (_store == null)
            {
                return;
            }

            _drawItems.Clear();
            _drawItems.Add(new ContextMenuItem("1", "Belanja", UiColors.Accent));
            _drawItems.Add(new ContextMenuItem("2", "Kerja Kasir", UiColors.Matcha));

            _controller.UpdateAndDraw(
                "KASIR",
                _store.Name,
                _drawItems,
                anchorWorldPos,
                nowMs,
                out int chosenIndex,
                out cancelled,
                playConfirmSound: false);

            if (cancelled)
            {
                _store = null;
                return;
            }

            if (chosenIndex >= 0)
            {
                chosenAction = chosenIndex == 0
                    ? ShopRegisterAction.OpenShop
                    : ShopRegisterAction.StartCashierShift;
                _store = null;
            }
        }
    }
    /// <summary>
    /// Zero-GC 2D overlay for Tahap 1 Cashier Shift: active shift HUD pill,
    /// interactive cash-register change checkout modal, and brief outcome feedback toast.
    /// Adheres strictly to DESIGN.md (Matcha Noir &amp; Hot Pink, ASCII/Latin glyphs only).
    /// </summary>
    internal sealed class ShopShiftUi
    {
        private const int PlayerControlGroup = 0;

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private int _selectedOptionIndex;
        private bool _wasKey1Down;
        private bool _wasKey2Down;
        private bool _wasKey3Down;
        private bool _wasKey4Down;
        private long _openedAtMs;

        public void ResetSelection(long nowMs)
        {
            _selectedOptionIndex = 0;
            _openedAtMs = nowMs;
            _wasKey1Down = Game.IsKeyPressed(Keys.D1);
            _wasKey2Down = Game.IsKeyPressed(Keys.D2);
            _wasKey3Down = Game.IsKeyPressed(Keys.D3);
            _wasKey4Down = Game.IsKeyPressed(Keys.D4);
        }

        public void DrawShiftHud(ShopShiftSession session, bool isNightShift, string statusLine)
        {
            if (session == null)
            {
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float boxW = 450f;
            const float boxH = 74f;
            float x = (screenW - boxW) * 0.5f;
            const float y = 944f;

            UiKit.Card(
                _canvas,
                x,
                y,
                boxW,
                boxH,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: UiColors.Matcha,
                    borderThickness: 1.25f,
                    topAccentHeight: 0f,
                    leftAccentColor: UiColors.Matcha,
                    leftAccentWidth: 3f));

            string title = "SHIFT KASIR  |  " + session.Store.Name;
            string fittedTitle = _canvas.FitTextWithEllipsis(title, boxW - 125f, 0.27f, Font.ChaletComprimeCologne);
            _canvas.DrawText(fittedTitle, x + 14f, y + 7f, 0.27f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            if (isNightShift)
            {
                const float badgeW = 92f;
                const float badgeH = 18f;
                UiKit.Badge(
                    _canvas,
                    x + boxW - badgeW - 12f,
                    y + 8f,
                    badgeW,
                    badgeH,
                    "MALAM +$15",
                    new UiBadgeProps(
                        variant: UiVariant.Accent,
                        textScale: 0.17f));
            }

            string stats = $"Pelanggan: {session.CustomersServed}   |   Upah: ${session.TotalEarned:N0}   |   Streak: {session.CurrentStreak}x";
            _canvas.DrawText(stats, x + 14f, y + 30f, UiType.Caption, UiColors.Success, Alignment.Left, Font.ChaletLondon);

            string safeStatus = string.IsNullOrWhiteSpace(statusLine) ? "Menunggu pelanggan..." : statusLine;
            string fittedStatus = _canvas.FitTextWithEllipsis(safeStatus, boxW - 140f, 0.20f, Font.ChaletLondon);
            _canvas.DrawText(fittedStatus, x + 14f, y + 51f, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText("[X] Akhiri Shift", x + boxW - 12f, y + 51f, 0.20f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
        }

        public void DrawFeedbackToast(ShiftCheckoutOutcome outcome, long nowMs, long expiresAtMs)
        {
            if (nowMs >= expiresAtMs || string.IsNullOrEmpty(outcome.Title))
            {
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float boxW = 390f;
            const float boxH = 50f;
            float x = (screenW - boxW) * 0.5f;
            const float y = 884f;

            Color accent = outcome.IsCorrect ? UiColors.Success : UiColors.Warning;
            UiKit.Card(
                _canvas,
                x,
                y,
                boxW,
                boxH,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: accent,
                    borderThickness: 1.25f,
                    topAccentHeight: 0f,
                    leftAccentColor: accent,
                    leftAccentWidth: 3f));

            _canvas.DrawText(outcome.Title, x + 14f, y + 6f, 0.25f, accent, Alignment.Left, Font.ChaletComprimeCologne);
            string fittedDetail = _canvas.FitTextWithEllipsis(outcome.Detail, boxW - 26f, 0.20f, Font.ChaletLondon);
            _canvas.DrawText(fittedDetail, x + 14f, y + 27f, 0.20f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
        }

        public void UpdateAndDrawCheckoutModal(
            ShopShiftSession session,
            long nowMs,
            bool isNightShift,
            out int submittedOptionIndex,
            out bool cancelled)
        {
            submittedOptionIndex = -1;
            cancelled = false;

            ShiftCustomerOrder order = session?.ActiveOrder;
            if (order == null)
            {
                cancelled = true;
                return;
            }

            SuppressCheckoutControls();

            int optionCount = order.ChangeOptions.Count;
            if (optionCount > 0)
            {
                _selectedOptionIndex = Math.Max(0, Math.Min(optionCount - 1, _selectedOptionIndex));
            }

            // Input guard: ignore key presses within first 180ms after opening
            if (nowMs - _openedAtMs >= 180L)
            {
                if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendUp) ||
                    EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.PhoneUp))
                {
                    _selectedOptionIndex = (_selectedOptionIndex + optionCount - 1) % optionCount;
                    EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                }
                else if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendDown) ||
                         EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.PhoneDown))
                {
                    _selectedOptionIndex = (_selectedOptionIndex + 1) % optionCount;
                    EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                }

                if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendCancel))
                {
                    cancelled = true;
                    EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                    return;
                }

                int quickPick = ReadQuickNumberKey();
                if (quickPick >= 0 && quickPick < optionCount)
                {
                    submittedOptionIndex = quickPick;
                    return;
                }

                if (EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendAccept))
                {
                    submittedOptionIndex = _selectedOptionIndex;
                    return;
                }
            }
            else
            {
                SyncQuickNumberKeys();
            }

            DrawCheckoutCard(session, order, nowMs, isNightShift);
        }

        private void DrawCheckoutCard(ShopShiftSession session, ShiftCustomerOrder order, long nowMs, bool isNightShift)
        {
            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float cardW = 404f;
            float itemsH = Math.Max(1, order.Items.Count) * 24f + 12f;
            float cardH = 264f + itemsH + order.ChangeOptions.Count * 40f;
            float x = (screenW - cardW) * 0.5f;
            float y = (1080f - cardH) * 0.5f - 20f;

            // Main modal panel
            UiKit.Card(
                _canvas,
                x,
                y,
                cardW,
                cardH,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: UiColors.Accent,
                    borderThickness: 1.5f,
                    topAccentColor: UiColors.Accent,
                    topAccentHeight: 3f));

            // Header
            _canvas.DrawRect(x + 1f, y + 3f, cardW - 2f, 44f, UiColors.Surface);
            _canvas.DrawText("MESIN KASIR", x + 16f, y + 10f, 0.34f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            string storeTag = _canvas.FitTextWithEllipsis(session.Store.Name, 190f, 0.20f, Font.ChaletLondon);
            _canvas.DrawText(storeTag, x + cardW - 16f, y + 16f, 0.20f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            UiKit.Divider(_canvas, x, y + 47f, cardW);

            // Customer & speed tip timer bar
            float curY = y + 56f;
            _canvas.DrawText("Pelanggan: " + order.CustomerName, x + 16f, curY, 0.23f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

            long elapsedMs = Math.Max(0L, nowMs - order.OpenedAtMs);
            string tipStatus = elapsedMs <= ShopShiftSession.FastCheckoutWindowMs
                ? "TIP CEPAT +$15"
                : (elapsedMs <= ShopShiftSession.NormalCheckoutWindowMs ? "TIP +$8" : "TANPA TIP");
            Color tipCol = elapsedMs <= ShopShiftSession.FastCheckoutWindowMs
                ? UiColors.Success
                : (elapsedMs <= ShopShiftSession.NormalCheckoutWindowMs ? UiColors.Warning : UiColors.TextMuted);
            _canvas.DrawText(tipStatus, x + cardW - 16f, curY + 1f, 0.19f, tipCol, Alignment.Right, Font.ChaletLondon);
            curY += 24f;

            float tipProgress = Math.Max(0f, 1f - ((float)elapsedMs / ShopShiftSession.NormalCheckoutWindowMs));
            float barW = cardW - 32f;
            UiKit.ProgressBar(_canvas, x + 16f, curY, barW, 5f, tipProgress, fillColor: tipCol);
            curY += 14f;

            // Scanned items box
            UiKit.Card(
                _canvas,
                x + 16f,
                curY,
                barW,
                itemsH,
                new UiCardProps(
                    background: UiColors.Surface,
                    borderColor: UiColors.Divider,
                    borderThickness: 1f,
                    topAccentHeight: 0f));
            float itemY = curY + 7f;
            for (int i = 0; i < order.Items.Count; i++)
            {
                ShiftCartItem item = order.Items[i];
                string left = _canvas.FitTextWithEllipsis($"{item.Quantity}x {item.Label}", barW - 84f, UiType.Caption, Font.ChaletLondon);
                string right = "$" + item.Subtotal.ToString("N0", CultureInfo.InvariantCulture);
                _canvas.DrawText(left, x + 26f, itemY, UiType.Caption, UiColors.Text, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawText(right, x + 16f + barW - 10f, itemY, UiType.Caption, UiColors.TextSecondary, Alignment.Right, Font.ChaletLondon);
                itemY += 24f;
            }
            curY += itemsH + 12f;

            // Total & Cash Tendered two-column summary
            float halfW = (barW - 10f) * 0.5f;
            const float statH = 52f;
            UiKit.StatBox(
                _canvas,
                x + 16f,
                curY,
                halfW,
                statH,
                "TOTAL BELANJA",
                "$" + order.TotalPrice.ToString("N0", CultureInfo.InvariantCulture));

            float rightBoxX = x + 16f + halfW + 10f;
            UiKit.StatBox(
                _canvas,
                rightBoxX,
                curY,
                halfW,
                statH,
                "UANG TUNAI",
                "$" + order.CashTendered.ToString("N0", CultureInfo.InvariantCulture),
                labelColor: UiColors.Matcha,
                valueColor: UiColors.Success,
                borderColor: UiColors.Matcha);
            curY += statH + 14f;

            // Prompt label
            string prompt = isNightShift ? "PILIH KEMBALIAN (SHIFT MALAM +$15):" : "PILIH KEMBALIAN YANG PAS:";
            _canvas.DrawText(prompt, x + 16f, curY, 0.20f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);
            curY += 22f;

            // 4 Change option buttons
            const float optH = 34f;
            const float optGap = UiSpace.Sm;
            for (int i = 0; i < order.ChangeOptions.Count; i++)
            {
                int val = order.ChangeOptions[i];
                float oy = curY + i * (optH + optGap);
                string label = val == 0
                    ? "$0  (Uang Pas)"
                    : "$" + val.ToString("N0", CultureInfo.InvariantCulture);
                UiKit.ListRow(
                    _canvas,
                    x + 16f,
                    oy,
                    barW,
                    optH,
                    (i + 1).ToString(CultureInfo.InvariantCulture),
                    label,
                    new UiListRowProps(
                        selected: i == _selectedOptionIndex,
                        accentColor: UiColors.Accent,
                        keySize: 20f));
            }

            // Footer
            const float footerH = 26f;
            float footY = y + cardH - footerH;
            _canvas.DrawRect(x, footY, cardW, footerH, Color.FromArgb(235, 14, 19, 16));
            UiKit.Divider(_canvas, x, footY, cardW);
            _canvas.DrawTextCenteredY(
                "[W/S] Pilih  |  [ENTER / 1-4] Konfirmasi  |  [ESC] Tutup",
                x + cardW * 0.5f,
                footY,
                footerH,
                0.18f,
                UiColors.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private int ReadQuickNumberKey()
        {
            bool k1 = Game.IsKeyPressed(Keys.D1) || Game.IsKeyPressed(Keys.NumPad1);
            bool k2 = Game.IsKeyPressed(Keys.D2) || Game.IsKeyPressed(Keys.NumPad2);
            bool k3 = Game.IsKeyPressed(Keys.D3) || Game.IsKeyPressed(Keys.NumPad3);
            bool k4 = Game.IsKeyPressed(Keys.D4) || Game.IsKeyPressed(Keys.NumPad4);

            int picked = -1;
            if (k1 && !_wasKey1Down) picked = 0;
            else if (k2 && !_wasKey2Down) picked = 1;
            else if (k3 && !_wasKey3Down) picked = 2;
            else if (k4 && !_wasKey4Down) picked = 3;

            _wasKey1Down = k1;
            _wasKey2Down = k2;
            _wasKey3Down = k3;
            _wasKey4Down = k4;
            return picked;
        }

        private void SyncQuickNumberKeys()
        {
            _wasKey1Down = Game.IsKeyPressed(Keys.D1) || Game.IsKeyPressed(Keys.NumPad1);
            _wasKey2Down = Game.IsKeyPressed(Keys.D2) || Game.IsKeyPressed(Keys.NumPad2);
            _wasKey3Down = Game.IsKeyPressed(Keys.D3) || Game.IsKeyPressed(Keys.NumPad3);
            _wasKey4Down = Game.IsKeyPressed(Keys.D4) || Game.IsKeyPressed(Keys.NumPad4);
        }

        private static void SuppressCheckoutControls()
        {
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Attack, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Attack2, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Aim, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttackLight, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MeleeAttackHeavy, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MoveUpOnly, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MoveDownOnly, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MoveLeftOnly, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MoveRightOnly, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendUp, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendDown, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendAccept, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendCancel, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendPauseAlternate, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.PhoneUp, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.PhoneDown, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendPause, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendPauseAlternate, true);
        }
    }
}
