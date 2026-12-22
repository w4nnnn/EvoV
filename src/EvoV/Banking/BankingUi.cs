using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EvoV.Inventory;
using EvoV.UI;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Banking
{
    internal enum BankingUiMode
    {
        None = 0,
        Atm = 1,
        Launder = 2
    }

    /// <summary>
    /// 2D Matcha Noir &amp; Hot Pink overlay for both Maze Bank ATM (Deposit / Withdraw)
    /// and underground Money Laundering drop-off terminals.
    /// </summary>
    internal sealed class BankingUi
    {
        private const int MaxInputDigits = 9;
        private static readonly int[] AtmPresetAmounts = { 100, 500, 1000, 5000, 10000, 50000 };
        private static readonly int[] LaunderPresetAmounts = { 1000, 5000, 10000, 25000, 50000 };

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private bool _atmDepositTab = true;
        private string _manualInput = string.Empty;
        private bool _inputFocused = true;
        private string _toastText = string.Empty;
        private Color _toastColor = InventoryPalette.Success;
        private long _toastExpireMs;

        public BankingUiMode Mode { get; private set; } = BankingUiMode.None;

        public bool IsOpen => Mode != BankingUiMode.None;

        public void OpenAtm()
        {
            Mode = BankingUiMode.Atm;
            _atmDepositTab = true;
            _manualInput = string.Empty;
            _inputFocused = true;
            _toastText = string.Empty;
        }

        public void OpenLaunder()
        {
            Mode = BankingUiMode.Launder;
            _manualInput = string.Empty;
            _inputFocused = true;
            _toastText = string.Empty;
        }

        public void Close()
        {
            Mode = BankingUiMode.None;
            _manualInput = string.Empty;
            _inputFocused = false;
            _toastText = string.Empty;
        }

        public bool HandleKeyDown(
            Keys key,
            Action<int> onAtmDeposit,
            Action<int> onAtmWithdraw,
            Action<int> onSubmitLaunder)
        {
            if (!IsOpen)
            {
                return false;
            }

            if (key == Keys.Back)
            {
                if (_manualInput.Length > 0)
                {
                    _manualInput = _manualInput.Substring(0, _manualInput.Length - 1);
                }

                _inputFocused = true;
                return true;
            }

            if (key == Keys.Delete)
            {
                _manualInput = string.Empty;
                _inputFocused = true;
                return true;
            }

            if (key == Keys.Enter || key == Keys.Return)
            {
                int amt = ParseManualAmount();
                if (amt > 0)
                {
                    if (Mode == BankingUiMode.Atm)
                    {
                        if (_atmDepositTab)
                        {
                            onAtmDeposit?.Invoke(amt);
                        }
                        else
                        {
                            onAtmWithdraw?.Invoke(amt);
                        }
                    }
                    else if (Mode == BankingUiMode.Launder)
                    {
                        onSubmitLaunder?.Invoke(amt);
                    }

                    _manualInput = string.Empty;
                }

                return true;
            }

            char digit = MapDigitKey(key);
            if (digit != '\0')
            {
                _inputFocused = true;
                if (_manualInput.Length == 0 && digit == '0')
                {
                    return true;
                }

                if (_manualInput.Length < MaxInputDigits)
                {
                    _manualInput += digit;
                }

                return true;
            }

            return false;
        }

        private int ParseManualAmount()
        {
            if (string.IsNullOrEmpty(_manualInput))
            {
                return 0;
            }

            if (int.TryParse(_manualInput, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int val) && val > 0)
            {
                return val;
            }

            return 0;
        }

        private static char MapDigitKey(Keys key)
        {
            if (key >= Keys.D0 && key <= Keys.D9)
            {
                return (char)('0' + (key - Keys.D0));
            }

            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                return (char)('0' + (key - Keys.NumPad0));
            }

            return '\0';
        }

        public void ShowToast(string text, Color color, long nowMs, long durationMs = 2600L)
        {
            _toastText = text ?? string.Empty;
            _toastColor = color;
            _toastExpireMs = nowMs + Math.Max(500L, durationMs);
        }

        public void Render(
            long nowMs,
            int cashBalance,
            int bankBalance,
            int dirtyMoneyBalance,
            LaunderSpotSpec activeSpot,
            IReadOnlyList<LaunderBatchRecord> activeBatches,
            Action<int> onAtmDeposit,
            Action<int> onAtmWithdraw,
            Action<int> onSubmitLaunder,
            Action onClose)
        {
            if (!IsOpen)
            {
                return;
            }

            _canvas.BeginFrame(waitAcceptRelease: false, out _);

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            const float panelW = 540f;
            float panelH = Mode == BankingUiMode.Atm ? 436f : 498f;
            float px = (screenW - panelW) * 0.5f;
            float py = (1080f - panelH) * 0.5f;

            _canvas.DrawRect(0f, 0f, screenW, 1080f, InventoryPalette.Backdrop);
            _canvas.DrawRect(px, py, panelW, panelH, InventoryPalette.Bg);
            _canvas.DrawOutline(px, py, panelW, panelH, 1.5f, InventoryPalette.OutlineVariant);

            if (Mode == BankingUiMode.Atm)
            {
                DrawAtmPanel(px, py, panelW, panelH, nowMs, cashBalance, bankBalance, onAtmDeposit, onAtmWithdraw, onClose);
            }
            else
            {
                DrawLaunderPanel(px, py, panelW, panelH, nowMs, dirtyMoneyBalance, bankBalance, activeSpot, activeBatches, onSubmitLaunder, onClose);
            }

            DrawFloatingToast(px, py + panelH + 12f, panelW, nowMs);
        }

        private void DrawAtmPanel(
            float px,
            float py,
            float pw,
            float ph,
            long nowMs,
            int cashBalance,
            int bankBalance,
            Action<int> onDeposit,
            Action<int> onWithdraw,
            Action onClose)
        {
            const float pad = 20f;
            const float headerH = 56f;

            if (DrawModalHeader(px, py, pw, headerH, "MAZE BANK ATM", null))
            {
                onClose?.Invoke();
                return;
            }

            // Balance summary cards
            float cardY = py + headerH + 16f;
            float cardW = (pw - pad * 2f - 12f) * 0.5f;
            const float cardH = 66f;

            _canvas.DrawRect(px + pad, cardY, cardW, cardH, InventoryPalette.Surface);
            _canvas.DrawOutline(px + pad, cardY, cardW, cardH, 1f, InventoryPalette.OutlineVariant);
            _canvas.DrawText("SALDO MAZE BANK", px + pad + 12f, cardY + 9f, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(BankingLabels.FormatCash(bankBalance), px + pad + 12f, cardY + 29f, 0.34f, InventoryPalette.Success, Alignment.Left, Font.ChaletLondon);

            float card2X = px + pad + cardW + 12f;
            _canvas.DrawRect(card2X, cardY, cardW, cardH, InventoryPalette.Surface);
            _canvas.DrawOutline(card2X, cardY, cardW, cardH, 1f, InventoryPalette.OutlineVariant);
            _canvas.DrawText("CASH DI DOMPET", card2X + 12f, cardY + 9f, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(BankingLabels.FormatCash(cashBalance), card2X + 12f, cardY + 29f, 0.34f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

            // Deposit / Withdraw tab toggle
            float tabY = cardY + cardH + 16f;
            const float tabH = 36f;
            if (DrawTabButton("SETOR KE BANK", px + pad, tabY, cardW, tabH, _atmDepositTab))
            {
                _atmDepositTab = true;
                _inputFocused = true;
            }

            if (DrawTabButton("TARIK TUNAI", card2X, tabY, cardW, tabH, !_atmDepositTab))
            {
                _atmDepositTab = false;
                _inputFocused = true;
            }

            // Inline manual amount input
            float inputY = tabY + tabH + 14f;
            const float inputH = 42f;
            int maxAvailable = _atmDepositTab ? Math.Max(0, cashBalance) : Math.Max(0, bankBalance);
            int manualAmt = ParseManualAmount();
            bool manualValid = manualAmt > 0 && manualAmt <= maxAvailable;
            string submitLabel = _atmDepositTab ? "SETOR" : "TARIK";
            if (DrawManualInputRow(
                px + pad,
                inputY,
                pw - pad * 2f,
                inputH,
                nowMs,
                placeholder: "Ketik nominal (0-9)...",
                submitLabel: submitLabel,
                submitEnabled: manualValid,
                isPositive: _atmDepositTab))
            {
                if (_atmDepositTab)
                {
                    onDeposit?.Invoke(manualAmt);
                }
                else
                {
                    onWithdraw?.Invoke(manualAmt);
                }

                _manualInput = string.Empty;
            }

            // Preset amount grid (3x2)
            float gridY = inputY + inputH + 14f;
            const float gap = 10f;
            float btnW = (pw - pad * 2f - gap * 2f) / 3f;
            const float btnH = 44f;

            for (int i = 0; i < AtmPresetAmounts.Length; i++)
            {
                int col = i % 3;
                int row = i / 3;
                float bx = px + pad + col * (btnW + gap);
                float by = gridY + row * (btnH + gap);
                int amt = AtmPresetAmounts[i];
                bool enabled = maxAvailable >= amt;
                string label = (_atmDepositTab ? "+ " : "- ") + BankingLabels.FormatCash(amt);

                if (DrawPresetButton(label, bx, by, btnW, btnH, enabled, _atmDepositTab))
                {
                    if (_atmDepositTab)
                    {
                        onDeposit?.Invoke(amt);
                    }
                    else
                    {
                        onWithdraw?.Invoke(amt);
                    }
                }
            }

            // Full-width "SEMUA" button
            float allY = gridY + 2f * (btnH + gap) + 4f;
            string allLabel = _atmDepositTab
                ? "SETOR SEMUA (" + BankingLabels.FormatCash(cashBalance) + ")"
                : "TARIK SEMUA (" + BankingLabels.FormatCash(bankBalance) + ")";

            if (DrawPresetButton(allLabel, px + pad, allY, pw - pad * 2f, 44f, maxAvailable > 0, _atmDepositTab))
            {
                if (_atmDepositTab)
                {
                    onDeposit?.Invoke(cashBalance);
                }
                else
                {
                    onWithdraw?.Invoke(bankBalance);
                }
            }
        }

        private void DrawLaunderPanel(
            float px,
            float py,
            float pw,
            float ph,
            long nowMs,
            int dirtyMoneyBalance,
            int bankBalance,
            LaunderSpotSpec spot,
            IReadOnlyList<LaunderBatchRecord> activeBatches,
            Action<int> onSubmitLaunder,
            Action onClose)
        {
            const float pad = 20f;
            const float headerH = 58f;

            string title = spot != null ? spot.Name.ToUpperInvariant() : "PENCUCIAN UANG";
            string sub = spot != null
                ? $"Potongan {spot.FeePercent}% | Min {BankingLabels.FormatCash(spot.MinAmount)} | Proses {BankingLabels.FormatRemainingTime(spot.DurationMs)}"
                : null;

            if (DrawModalHeader(px, py, pw, headerH, title, sub))
            {
                onClose?.Invoke();
                return;
            }

            // Summary cards: Dirty Money & Maze Bank
            float cardY = py + headerH + 14f;
            float cardW = (pw - pad * 2f - 12f) * 0.5f;
            const float cardH = 62f;

            _canvas.DrawRect(px + pad, cardY, cardW, cardH, InventoryPalette.Surface);
            _canvas.DrawOutline(px + pad, cardY, cardW, cardH, 1f, InventoryPalette.OutlineVariant);
            _canvas.DrawText("DIRTY MONEY DI TAS", px + pad + 12f, cardY + 8f, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(BankingLabels.FormatCash(dirtyMoneyBalance), px + pad + 12f, cardY + 27f, 0.32f, InventoryPalette.Warning, Alignment.Left, Font.ChaletLondon);

            float card2X = px + pad + cardW + 12f;
            _canvas.DrawRect(card2X, cardY, cardW, cardH, InventoryPalette.Surface);
            _canvas.DrawOutline(card2X, cardY, cardW, cardH, 1f, InventoryPalette.OutlineVariant);
            _canvas.DrawText("SALDO MAZE BANK", card2X + 12f, cardY + 8f, 0.19f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(BankingLabels.FormatCash(bankBalance), card2X + 12f, cardY + 27f, 0.32f, InventoryPalette.Success, Alignment.Left, Font.ChaletLondon);

            // Inline manual amount input
            int batchCount = activeBatches != null ? activeBatches.Count : 0;
            bool hasBatchSlot = batchCount < BankingService.MaxActiveLaunderBatches;
            int minAmount = spot != null ? spot.MinAmount : 500;

            float inputY = cardY + cardH + 14f;
            const float inputH = 42f;
            int manualAmt = ParseManualAmount();
            bool manualValid = hasBatchSlot && manualAmt >= minAmount && dirtyMoneyBalance >= manualAmt;
            if (DrawManualInputRow(
                px + pad,
                inputY,
                pw - pad * 2f,
                inputH,
                nowMs,
                placeholder: $"Ketik nominal min {BankingLabels.FormatCash(minAmount)}...",
                submitLabel: "CUCI",
                submitEnabled: manualValid,
                isPositive: true))
            {
                onSubmitLaunder?.Invoke(manualAmt);
                _manualInput = string.Empty;
            }

            // Preset submit buttons
            float gridY = inputY + inputH + 14f;
            const float gap = 8f;
            float btnW = (pw - pad * 2f - gap * 2f) / 3f;
            const float btnH = 40f;

            for (int i = 0; i < LaunderPresetAmounts.Length; i++)
            {
                int col = i % 3;
                int row = i / 3;
                float bx = px + pad + col * (btnW + gap);
                float by = gridY + row * (btnH + gap);
                int amt = LaunderPresetAmounts[i];
                bool enabled = hasBatchSlot && amt >= minAmount && dirtyMoneyBalance >= amt;

                if (DrawPresetButton(BankingLabels.FormatCash(amt), bx, by, btnW, btnH, enabled, isPositive: false))
                {
                    onSubmitLaunder?.Invoke(amt);
                }
            }

            // 6th cell: CUCI SEMUA
            float allX = px + pad + 2 * (btnW + gap);
            float allY = gridY + (btnH + gap);
            bool allEnabled = hasBatchSlot && dirtyMoneyBalance >= minAmount;
            if (DrawPresetButton("CUCI SEMUA", allX, allY, btnW, btnH, allEnabled, isPositive: true))
            {
                onSubmitLaunder?.Invoke(dirtyMoneyBalance);
            }

            // Active batches list
            float listTitleY = gridY + 2f * (btnH + gap) + 12f;
            string headerLabel = $"PROSES AKTIF ({batchCount}/{BankingService.MaxActiveLaunderBatches})";
            _canvas.DrawText(headerLabel, px + pad, listTitleY, 0.20f, InventoryPalette.TextSecondary, Alignment.Left, Font.ChaletLondon);

            float rowY = listTitleY + 22f;
            float rowW = pw - pad * 2f;
            const float rowH = 44f;

            if (batchCount == 0)
            {
                _canvas.DrawRect(px + pad, rowY, rowW, rowH, InventoryPalette.Surface);
                _canvas.DrawText("Belum ada dana yang sedang diproses.", px + pad + 12f, rowY + 13f, 0.21f, InventoryPalette.TextMuted, Alignment.Left, Font.ChaletLondon);
            }
            else
            {
                int count = Math.Min(batchCount, BankingService.MaxActiveLaunderBatches);
                for (int i = 0; i < count; i++)
                {
                    LaunderBatchRecord batch = activeBatches[i];
                    float ry = rowY + i * (rowH + 6f);
                    _canvas.DrawRect(px + pad, ry, rowW, rowH, InventoryPalette.Surface);
                    _canvas.DrawOutline(px + pad, ry, rowW, rowH, 1f, InventoryPalette.OutlineVariant);

                    string leftText = $"{BankingLabels.FormatCash(batch.GrossAmount)} -> {BankingLabels.FormatCash(batch.NetAmount)} bersih";
                    string rightText = BankingLabels.FormatRemainingTime(batch.RemainingMs);
                    _canvas.DrawText(leftText, px + pad + 10f, ry + 6f, 0.21f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);
                    _canvas.DrawText(rightText, px + pad + rowW - 10f, ry + 7f, 0.21f, InventoryPalette.Accent, Alignment.Right, Font.ChaletLondon);

                    // Progress bar at bottom of row
                    float total = Math.Max(1f, batch.TotalDurationMs);
                    float progress = Math.Max(0f, Math.Min(1f, 1f - (batch.RemainingMs / total)));
                    float barX = px + pad + 10f;
                    float barY = ry + rowH - 10f;
                    float barW = rowW - 20f;
                    _canvas.DrawRect(barX, barY, barW, 4f, InventoryPalette.Slot);
                    if (progress > 0.01f)
                    {
                        _canvas.DrawRect(barX, barY, barW * progress, 4f, InventoryPalette.Success);
                    }
                }
            }
        }

        private bool DrawModalHeader(float px, float py, float pw, float headerH, string title, string subtitle)
        {
            const float pad = 20f;
            _canvas.DrawRect(px, py, pw, headerH, InventoryPalette.BgSolid);
            _canvas.DrawRect(px, py + headerH - 2f, pw, 2f, InventoryPalette.Accent);

            // Standard DESIGN.md borderless "< Kembali" back control + vertical divider
            const float backW = 86f;
            float backX = px + pad;
            bool backHover = _canvas.Hit(backX - 4f, py + 8f, backW + 4f, headerH - 16f);
            Color backColor = backHover ? InventoryPalette.Accent : InventoryPalette.TextSecondary;
            InventoryPalette.DrawChevronLeft(_canvas, backX, py + (headerH - 11f) * 0.5f, backColor);
            _canvas.DrawTextCenteredY(
                "Kembali",
                backX + 14f,
                py,
                headerH,
                0.28f,
                backColor,
                Alignment.Left,
                Font.ChaletComprimeCologne);

            float divX = backX + backW + 6f;
            _canvas.DrawRect(divX, py + (headerH - 22f) * 0.5f, 1f, 22f, InventoryPalette.Divider);

            float titleX = divX + 12f;
            float titleMaxW = (px + pw - pad) - titleX;
            if (string.IsNullOrEmpty(subtitle))
            {
                _canvas.DrawTextCenteredY(
                    _canvas.FitTextWithEllipsis(title, titleMaxW, 0.34f, Font.ChaletComprimeCologne),
                    titleX,
                    py,
                    headerH,
                    0.34f,
                    InventoryPalette.Text,
                    Alignment.Left,
                    Font.ChaletComprimeCologne);
            }
            else
            {
                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(title, titleMaxW, 0.31f, Font.ChaletComprimeCologne),
                    titleX,
                    py + 9f,
                    0.31f,
                    InventoryPalette.Text,
                    Alignment.Left,
                    Font.ChaletComprimeCologne);
                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(subtitle, titleMaxW, 0.19f, Font.ChaletLondon),
                    titleX,
                    py + 34f,
                    0.19f,
                    InventoryPalette.TextMuted,
                    Alignment.Left,
                    Font.ChaletLondon);
            }

            return backHover && _canvas.LeftJustPressed;
        }

        private void DrawFloatingToast(float px, float toastY, float pw, long nowMs)
        {
            if (string.IsNullOrEmpty(_toastText) || nowMs >= _toastExpireMs)
            {
                return;
            }

            const float toastH = 34f;
            string fitted = _canvas.FitTextWithEllipsis(_toastText, pw - 40f, 0.22f, Font.ChaletLondon);
            float textW = _canvas.MeasureTextWidth(fitted, 0.22f, Font.ChaletLondon);
            float pillW = Math.Min(pw, Math.Max(220f, textW + 36f));
            float pillX = px + (pw - pillW) * 0.5f;

            _canvas.DrawRect(pillX, toastY, pillW, toastH, InventoryPalette.BgSolid);
            _canvas.DrawOutline(pillX, toastY, pillW, toastH, 1f, InventoryPalette.OutlineVariant);
            _canvas.DrawTextCenteredY(
                fitted,
                pillX + pillW * 0.5f,
                toastY,
                toastH,
                0.22f,
                _toastColor,
                Alignment.Center,
                Font.ChaletLondon);
        }

        private bool DrawTabButton(string label, float x, float y, float w, float h, bool active)
        {
            bool hovered = _canvas.Hit(x, y, w, h);
            Color bg = active
                ? InventoryPalette.Accent
                : (hovered ? InventoryPalette.SlotHover : InventoryPalette.Surface);
            Color fg = active ? Color.FromArgb(255, 18, 12, 22) : InventoryPalette.Text;

            _canvas.DrawRect(x, y, w, h, bg);
            _canvas.DrawOutline(x, y, w, h, 1f, active ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
            _canvas.DrawText(label, x + w * 0.5f, y + 9f, 0.22f, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && _canvas.LeftJustPressed;
        }

        private bool DrawManualInputRow(
            float x,
            float y,
            float totalW,
            float h,
            long nowMs,
            string placeholder,
            string submitLabel,
            bool submitEnabled,
            bool isPositive)
        {
            const float gap = 10f;
            const float submitW = 122f;
            float boxW = totalW - submitW - gap;

            bool boxHovered = _canvas.Hit(x, y, boxW, h);
            if (boxHovered && _canvas.LeftJustPressed)
            {
                _inputFocused = true;
            }

            Color boxBorder = _inputFocused
                ? InventoryPalette.Accent
                : (boxHovered ? InventoryPalette.Outline : InventoryPalette.OutlineVariant);
            _canvas.DrawRect(x, y, boxW, h, InventoryPalette.BgSolid);
            _canvas.DrawOutline(x, y, boxW, h, _inputFocused ? 1.5f : 1f, boxBorder);

            bool showCaret = _inputFocused && ((nowMs / 450L) % 2L == 0L);
            const float textOffsetX = 12f;
            if (string.IsNullOrEmpty(_manualInput))
            {
                _canvas.DrawText(
                    _canvas.FitTextWithEllipsis(placeholder, boxW - 24f, 0.23f, Font.ChaletLondon),
                    x + textOffsetX,
                    y + (h - 19f) * 0.5f,
                    0.23f,
                    InventoryPalette.TextMuted,
                    Alignment.Left,
                    Font.ChaletLondon);

                if (showCaret)
                {
                    _canvas.DrawRect(x + textOffsetX - 2f, y + 10f, 2f, h - 20f, InventoryPalette.Accent);
                }
            }
            else
            {
                int parsed = ParseManualAmount();
                string formatted = parsed > 0 ? BankingLabels.FormatCash(parsed) : ("$" + _manualInput);
                string fitted = _canvas.FitTextWithEllipsis(formatted, boxW - 26f, 0.24f, Font.ChaletLondon);

                _canvas.DrawText(
                    fitted,
                    x + textOffsetX,
                    y + (h - 19f) * 0.5f,
                    0.24f,
                    InventoryPalette.Text,
                    Alignment.Left,
                    Font.ChaletLondon);

                if (showCaret)
                {
                    float textW = _canvas.MeasureTextWidth(fitted, 0.24f, Font.ChaletLondon);
                    float caretX = Math.Min(x + boxW - 10f, x + textOffsetX + textW + 2f);
                    _canvas.DrawRect(caretX, y + 10f, 2f, h - 20f, InventoryPalette.Accent);
                }
            }

            return DrawPresetButton(submitLabel, x + boxW + gap, y, submitW, h, submitEnabled, isPositive);
        }

        private bool DrawPresetButton(string label, float x, float y, float w, float h, bool enabled, bool isPositive)
        {
            bool hovered = enabled && _canvas.Hit(x, y, w, h);
            Color bg;
            if (!enabled)
            {
                bg = Color.FromArgb(110, 22, 26, 36);
            }
            else if (hovered)
            {
                bg = isPositive ? Color.FromArgb(225, 22, 130, 95) : Color.FromArgb(225, 195, 50, 120);
            }
            else
            {
                bg = InventoryPalette.Surface;
            }

            Color border = !enabled
                ? Color.FromArgb(70, 56, 70, 92)
                : (hovered ? InventoryPalette.Accent : InventoryPalette.OutlineVariant);
            Color fg = enabled ? InventoryPalette.Text : InventoryPalette.TextMuted;

            _canvas.DrawRect(x, y, w, h, bg);
            _canvas.DrawOutline(x, y, w, h, 1f, border);
            _canvas.DrawText(label, x + w * 0.5f, y + (h - 18f) * 0.5f, 0.22f, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && _canvas.LeftJustPressed;
        }
    }
}
