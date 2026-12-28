using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.UI;
using EvoV.UI.Kit;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Shops
{
    internal sealed partial class ShopShiftUi
    {
        private void DrawWorkstationPanel(
            InventoryUiLayout.RectF panel,
            ShopShiftSession session,
            ShiftCustomerOrder order,
            ItemDefCatalog catalog,
            Random rng,
            long nowMs,
            bool inputReady,
            ref ShopShiftSubmission submission)
        {
            InventoryPalette.DrawGlassPanel(_canvas, panel.X, panel.Y, panel.W, panel.H);

            // Auto-clear stale stage notices (e.g. "Lanjutkan scan") once checkout advances to payment
            if (order.CurrentStep != _lastStep)
            {
                if (order.CurrentStep == ShiftCheckoutStep.CashPayment || order.CurrentStep == ShiftCheckoutStep.EdcPayment)
                {
                    _stepNotice = string.Empty;
                    _stepNoticeUntilMs = 0L;
                }

                _lastStep = order.CurrentStep;
            }

            const float pad = 16f;
            float innerX = panel.X + pad;
            float innerW = panel.W - pad * 2f;
            float curY = panel.Y + pad;
            float contentBottom = panel.Bottom - pad;

            // Optional inline notice bar pinned cleanly to bottom of workstation panel
            if (nowMs < _stepNoticeUntilMs && !string.IsNullOrEmpty(_stepNotice))
            {
                const float noticeH = 28f;
                float ny = contentBottom - noticeH;
                Color nCol = _stepNoticePositive ? UiColors.Success : UiColors.Warning;
                _canvas.DrawRect(innerX, ny, innerW, noticeH, SubtleSurfaceBg);
                string fitted = _canvas.FitTextWithEllipsis(_stepNotice, innerW - 20f, 0.21f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(fitted, innerX + 10f, ny, noticeH, 0.21f, nCol, Alignment.Left, Font.ChaletLondon);
                contentBottom = ny - 8f;
            }

            if (order.CurrentStep == ShiftCheckoutStep.Scanning)
            {
                DrawScanningStage(
                    innerX,
                    curY,
                    innerW,
                    contentBottom - curY,
                    session,
                    order,
                    catalog,
                    nowMs,
                    inputReady,
                    ref submission);
                return;
            }

            float stageH = contentBottom - curY;
            switch (order.CurrentStep)
            {
                case ShiftCheckoutStep.IdVerification:
                    DrawIdVerificationStage(innerX, curY, innerW, stageH, session, order, rng, nowMs, inputReady, ref submission);
                    break;
                case ShiftCheckoutStep.CashPayment:
                    DrawCashPaymentStage(innerX, curY, innerW, stageH, session, order, rng, nowMs, inputReady, ref submission);
                    break;
                case ShiftCheckoutStep.EdcPayment:
                    DrawEdcPaymentStage(innerX, curY, innerW, stageH, order, nowMs, inputReady, ref submission);
                    break;
            }
        }

        private void DrawScanningStage(
            float x,
            float y,
            float w,
            float h,
            ShopShiftSession session,
            ShiftCustomerOrder order,
            ItemDefCatalog catalog,
            long nowMs,
            bool inputReady,
            ref ShopShiftSubmission submission)
        {
            // Commit pending scan ONLY after the barcode laser sweep finishes so even the last item animates cleanly!
            if (_pendingScanIndex >= 0 && nowMs >= _pendingScanCommitAtMs)
            {
                int commitIdx = _pendingScanIndex;
                _pendingScanIndex = -1;
                _pendingScanCommitAtMs = 0L;

                if (session.TryScanItem(commitIdx, out bool requiresId, out bool allEmpty))
                {
                    if (requiresId)
                    {
                        PostStepNotice("Barang 21+! Periksa KTP pelanggan di bawah.", false, nowMs);
                    }
                    else if (allEmpty)
                    {
                        submission = new ShopShiftSubmission(ShopShiftSubmissionKind.AllRejected, 0);
                        return;
                    }
                }

                // If committing the scan moved us out of Scanning, stop drawing scan cards this frame
                if (order.CurrentStep != ShiftCheckoutStep.Scanning)
                {
                    return;
                }
            }

            int processed = 0;
            for (int i = 0; i < order.Items.Count; i++)
            {
                if (order.Items[i].IsScanned || order.Items[i].IsRejected) processed++;
            }

            _canvas.DrawText("MEJA KASIR", x, y, 0.26f, UiColors.TextSecondary, Alignment.Left, Font.ChaletComprimeCologne);
            _canvas.DrawText($"{processed} / {order.Items.Count} diproses", x + w, y + 2f, 0.22f, processed == order.Items.Count ? UiColors.Success : UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);

            // Proportional, fuller card geometry (large & tactile without stretching 1 item across 100% width)
            int itemCount = Math.Max(1, Math.Min(3, order.Items.Count));
            const float gap = 14f;
            float cardW;
            if (itemCount == 1)
            {
                cardW = Math.Min(260f, w * 0.52f);
            }
            else if (itemCount == 2)
            {
                cardW = (float)Math.Floor(Math.Min(246f, (w - gap) * 0.5f));
            }
            else
            {
                cardW = (float)Math.Floor((w - gap * 2f) / 3f);
            }

            const float cardH = 266f;
            float cardY = y + 36f;
            float groupW = itemCount * cardW + Math.Max(0, itemCount - 1) * gap;
            float startX = x + (float)Math.Floor((w - groupW) * 0.5f);

            for (int i = 0; i < order.Items.Count; i++)
            {
                ShiftCartItem item = order.Items[i];
                float cx = startX + i * (cardW + gap);
                bool isAnimatingThis = _pendingScanIndex == i;
                bool canScan = _pendingScanIndex < 0 && !item.IsScanned && !item.IsRejected;
                bool hovered = canScan && _canvas.Hit(cx, cardY, cardW, cardH);

                if (inputReady && canScan && hovered && _canvas.LeftJustPressed)
                {
                    _pendingScanIndex = i;
                    _lastScannedItemIndex = i;
                    _scanFlashUntilMs = nowMs + ScanFlashDurationMs;
                    _pendingScanCommitAtMs = nowMs + ScanFlashDurationMs;
                    EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                }

                // Fill-first card: border only on hover, active laser sweep, or completed state
                Color tileBg = item.IsScanned
                    ? ScannedTileBg
                    : (item.IsRejected ? RejectedTileBg : ((hovered || isAnimatingThis) ? UiColors.SlotHover : UiColors.GlassSlotBg));
                _canvas.DrawRect(cx, cardY, cardW, cardH, tileBg);
                _canvas.DrawRect(cx, cardY, cardW, 1f, UiColors.GlassSheen);

                if (isAnimatingThis)
                {
                    _canvas.DrawOutline(cx, cardY, cardW, cardH, 1.5f, UiColors.Accent);
                }
                else if (hovered)
                {
                    _canvas.DrawOutline(cx, cardY, cardW, cardH, 1.5f, UiColors.GlassBorderHover);
                }
                else if (item.IsScanned)
                {
                    _canvas.DrawRect(cx, cardY, cardW, 2f, UiColors.Matcha);
                }
                else if (item.IsRejected)
                {
                    _canvas.DrawRect(cx, cardY, cardW, 2f, UiColors.DestructiveHover);
                }

                // Top metadata row: status only once scanned/rejected (no [1]/[2] keybind clutter)
                if (item.IsScanned || item.IsRejected)
                {
                    string statusText = item.IsScanned ? "SCAN OK" : "DITOLAK";
                    Color statusCol = item.IsScanned ? UiColors.Success : UiColors.Warning;
                    _canvas.DrawText(statusText, cx + 12f, cardY + 10f, 0.21f, statusCol, Alignment.Left, Font.ChaletLondon);
                }

                if (item.IsAgeRestricted)
                {
                    DrawFlatPill(cx + cardW - 48f, cardY + 10f, 36f, 20f, "21+", UiColors.AccentSoft, UiColors.Accent, 0.18f);
                }

                // Large centered PNG icon
                const float iconSize = 96f;
                float iconX = cx + (cardW - iconSize) * 0.5f;
                float iconY = cardY + 42f;
                ItemDef def = null;
                if (catalog != null) catalog.TryGet(item.ItemName, out def);
                string iconPath = def != null ? InventorySlotPainter.GetIconPath(def, catalog.CatalogPath) : null;
                Color iconTint = item.IsScanned ? Color.FromArgb(155, 255, 255, 255) : Color.White;
                InventorySlotPainter.DrawItemIcon(_canvas, def, iconX, iconY, iconSize, iconTint, iconPath);

                // Enlarged item title, price & barcode
                string itemTitle = _canvas.FitTextWithEllipsis($"{item.Quantity}x {item.Label}", cardW - 22f, 0.26f, Font.ChaletLondon);
                _canvas.DrawText(itemTitle, cx + cardW * 0.5f, cardY + 154f, 0.26f, UiColors.Text, Alignment.Center, Font.ChaletLondon);

                _canvas.DrawText(InventoryPalette.Cash(item.Subtotal), cx + cardW * 0.5f, cardY + 188f, 0.34f, UiColors.Success, Alignment.Center, Font.ChaletComprimeCologne);
                _canvas.DrawText("|||| " + item.Barcode, cx + cardW * 0.5f, cardY + 230f, 0.18f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);

                // Hot Pink barcode laser sweep
                if (_lastScannedItemIndex == i && nowMs < _scanFlashUntilMs)
                {
                    float t = 1f - ((float)(_scanFlashUntilMs - nowMs) / ScanFlashDurationMs);
                    float laserY = cardY + 8f + t * (cardH - 16f);
                    _canvas.DrawRect(cx + 8f, laserY, cardW - 16f, 3f, UiColors.Accent);
                }
            }

            // Tight, clean scanner prompt right below cards
            float promptY = cardY + cardH + 22f;
            if (promptY + 48f <= y + h)
            {
                _canvas.DrawText("SCANNER BARCODE SIAP", x + w * 0.5f, promptY, 0.30f, UiColors.Text, Alignment.Center, Font.ChaletComprimeCologne);
                _canvas.DrawText(
                    "Klik kartu barang di atas untuk memindai.",
                    x + w * 0.5f,
                    promptY + 28f,
                    0.23f,
                    UiColors.TextSecondary,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
        }

        private void DrawIdVerificationStage(
            float x,
            float y,
            float w,
            float h,
            ShopShiftSession session,
            ShiftCustomerOrder order,
            Random rng,
            long nowMs,
            bool inputReady,
            ref ShopShiftSubmission submission)
        {
            ShiftCustomerIdCard id = order.IdCard;
            if (id == null)
            {
                return;
            }

            _canvas.DrawText("VERIFIKASI KTP SAN ANDREAS", x, y, 0.27f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);
            _canvas.DrawText(
                $"Min. 21 thn & aktif (Tahun {ShopShiftSession.CurrentYear})",
                x + w,
                y + 3f,
                0.20f,
                UiColors.TextMuted,
                Alignment.Right,
                Font.ChaletLondon);

            // Stylized borderless Dark Glass ID Card with top Hot Pink bar
            float cardW = Math.Min(w, 500f);
            float cardX = x + (w - cardW) * 0.5f;
            float cardY = y + 38f;
            const float cardH = 180f;

            _canvas.DrawRect(cardX, cardY, cardW, cardH, UiColors.GlassSlotBg);
            _canvas.DrawRect(cardX, cardY, cardW, 2f, UiColors.Accent);

            _canvas.DrawText("STATE OF SAN ANDREAS  |  ID CARD", cardX + 16f, cardY + 13f, 0.21f, UiColors.Accent, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(id.SerialNumber, cardX + cardW - 16f, cardY + 13f, 0.20f, UiColors.TextMuted, Alignment.Right, Font.ChaletLondon);
            _canvas.DrawRect(cardX + 16f, cardY + 40f, cardW - 32f, 1f, UiColors.Divider);

            // Clean Monogram Tile
            _canvas.DrawRect(cardX + 16f, cardY + 52f, 90f, 108f, SubtleSurfaceBg);
            string init = id.FullName.Substring(0, 1).ToUpperInvariant();
            _canvas.DrawText(init, cardX + 61f, cardY + 74f, 0.68f, UiColors.TextSecondary, Alignment.Center, Font.ChaletComprimeCologne);

            // ID Fields
            float fx = cardX + 122f;
            _canvas.DrawText("NAMA LENGKAP", fx, cardY + 52f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(id.FullName, fx, cardY + 70f, 0.32f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            _canvas.DrawText("TANGGAL LAHIR", fx, cardY + 112f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(id.DobDisplay, fx, cardY + 130f, 0.30f, UiColors.Warning, Alignment.Left, Font.ChaletComprimeCologne);

            _canvas.DrawText("BERLAKU S/D", fx + 170f, cardY + 112f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(id.ExpiryDisplay, fx + 170f, cardY + 130f, 0.30f, UiColors.CatConsumable, Alignment.Left, Font.ChaletComprimeCologne);

            // Decision Buttons (clean labels, no keybind prefixes)
            float btnY = cardY + cardH + 22f;
            float btnW = (cardW - 14f) * 0.5f;
            const float btnH = 44f;

            bool approveClicked = DrawCleanButton(cardX, btnY, btnW, btnH, "LOLOSKAN ID (SAH)", UiColors.Matcha, UiColors.OnAccent, inputReady, hoverBorder: UiColors.Success);
            bool rejectClicked = DrawCleanButton(cardX + btnW + 14f, btnY, btnW, btnH, "TOLAK BARANG 21+", UiColors.Slot, UiColors.Warning, inputReady, hoverBg: UiColors.DestructiveHover, hoverFg: UiColors.OnDestructive, hoverBorder: UiColors.Warning);

            if (approveClicked || rejectClicked)
            {
                ShiftStepFeedback fb = session.ResolveIdCheck(approveClicked, rng, out bool readyEmpty);
                PostStepNotice(fb.Message, fb.IsPositive, nowMs);
                EvoVNatives.PlaySoundFrontend(
                    -1,
                    fb.IsPositive ? "PICK_UP" : "CHECKPOINT_MISSED",
                    fb.IsPositive ? "HUD_FRONTEND_DEFAULT_SOUNDSET" : "HUD_MINI_GAME_SOUNDSET",
                    true);

                if (readyEmpty)
                {
                    submission = new ShopShiftSubmission(ShopShiftSubmissionKind.AllRejected, 0);
                }
            }
        }

        private void DrawCashPaymentStage(
            float x,
            float y,
            float w,
            float h,
            ShopShiftSession session,
            ShiftCustomerOrder order,
            Random rng,
            long nowMs,
            bool inputReady,
            ref ShopShiftSubmission submission)
        {
            // Top bar: Title + clean UV & Reject Fake toggles
            _canvas.DrawText($"UANG TUNAI ({InventoryPalette.Cash(order.CashTendered)})", x, y + 3f, 0.27f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            bool uvClicked = DrawCleanButton(
                x + w - 252f,
                y,
                120f,
                30f,
                _uvActive ? "UV: AKTIF" : "LAMPU UV",
                _uvActive ? UiColors.AccentSoft : UiColors.Slot,
                _uvActive ? UiColors.Accent : UiColors.TextSecondary,
                inputReady,
                activeBorder: _uvActive ? UiColors.Accent : Color.Empty,
                hoverBorder: UiColors.Accent,
                textScale: 0.21f) || (inputReady && IsKeyJustPressed(Keys.U, ref _wasUKeyDown));

            if (uvClicked)
            {
                _uvActive = !_uvActive;
                EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }

            bool rejectFakeClicked = DrawCleanButton(
                x + w - 124f,
                y,
                124f,
                30f,
                "TOLAK PALSU",
                UiColors.Slot,
                UiColors.Warning,
                inputReady,
                hoverBg: UiColors.DestructiveHover,
                hoverFg: UiColors.OnDestructive,
                hoverBorder: UiColors.Warning,
                textScale: 0.21f) || (inputReady && IsKeyJustPressed(Keys.R, ref _wasRKeyDown));

            if (rejectFakeClicked)
            {
                ShiftStepFeedback fb = session.RejectCounterfeitCash(rng);
                PostStepNotice(fb.Message, fb.IsPositive, nowMs);
                _uvActive = false;
                EvoVNatives.PlaySoundFrontend(
                    -1,
                    fb.IsPositive ? "PICK_UP" : "CHECKPOINT_MISSED",
                    fb.IsPositive ? "HUD_FRONTEND_DEFAULT_SOUNDSET" : "HUD_MINI_GAME_SOUNDSET",
                    true);
            }

            // Clean stacked Banknote cards (never collide or overflow even with 4 bills)
            float billY = y + 42f;
            const float billH = 92f;
            int billCount = Math.Max(1, order.CashBills.Count);
            float billW = Math.Min(182f, (w - (billCount - 1) * 10f) / billCount);

            for (int i = 0; i < order.CashBills.Count; i++)
            {
                ShiftCashBill bill = order.CashBills[i];
                float bx = x + i * (billW + 10f);
                bool revealGenuine = _uvActive && !bill.IsCounterfeit;

                _canvas.DrawRect(bx, billY, billW, billH, BillGenuineBg);
                _canvas.DrawRect(bx, billY, billW, 1f, UiColors.GlassSheen);
                if (_uvActive)
                {
                    _canvas.DrawRect(bx + 1f, billY + 1f, billW - 2f, billH - 2f, revealGenuine ? UvGenuineOverlayBg : UvFakeOverlayBg);
                    _canvas.DrawOutline(bx, billY, billW, billH, 1f, revealGenuine ? UvGenuineBorder : UvFakeBorder);

                    // Realistic luminous vertical UV security thread + subtle edge glow ONLY on genuine notes
                    if (revealGenuine)
                    {
                        _canvas.DrawRect(bx + 1f, billY + 1f, billW - 2f, 2f, UvStripGlow);
                        _canvas.DrawRect(bx + 1f, billY + billH - 3f, billW - 2f, 2f, UvStripGlow);

                        float threadX = bx + billW - 22f;
                        _canvas.DrawRect(threadX - 4f, billY + 6f, 11f, billH - 12f, UvStripGlow);
                        _canvas.DrawRect(threadX, billY + 8f, 3f, billH - 16f, UvStripCore);
                        _canvas.DrawRect(threadX + 3f, billY + 8f, 1f, billH - 16f, UvStripViolet);
                    }
                }

                // Vertically centered denomination & serial (no status text clutter)
                _canvas.DrawText(InventoryPalette.Cash(bill.Value), bx + billW * 0.5f, billY + 22f, 0.34f, UiColors.Success, Alignment.Center, Font.ChaletComprimeCologne);
                string serialText = _canvas.FitTextWithEllipsis(bill.SerialNumber, billW - 14f, 0.19f, Font.ChaletLondon);
                _canvas.DrawText(serialText, bx + billW * 0.5f, billY + 55f, 0.19f, UiColors.TextSecondary, Alignment.Center, Font.ChaletLondon);
            }

            // Natural Cashier Tip: "Keep the Change" skips change assembly and adds change directly to the shift Tip Jar
            float trayY = billY + billH + 16f;
            if (order.IsKeepTheChangeActive)
            {
                if (_changeTray.Count > 0)
                {
                    _changeTray.Clear();
                }

                const float tipCardH = 138f;
                int tipVal = order.ActiveTipAmount;
                _canvas.DrawRect(x, trayY, w, tipCardH, SubtleSurfaceBg);
                _canvas.DrawRect(x, trayY, w, tipCardH, MatchaSoftBg);

                _canvas.DrawText("TIP PELANGGAN - AMBIL KEMBALIAN", x + 16f, trayY + 14f, 0.24f, UiColors.Success, Alignment.Left, Font.ChaletComprimeCologne);
                _canvas.DrawText($"+{InventoryPalette.Cash(tipVal)}", x + w - 16f, trayY + 12f, 0.44f, UiColors.Success, Alignment.Right, Font.ChaletComprimeCologne);

                _canvas.DrawText("\"Kembaliannya ambil aja ya, buat tip.\"", x + 16f, trayY + 52f, 0.25f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawRect(x + 16f, trayY + 90f, w - 32f, 1f, UiColors.Divider);
                _canvas.DrawText(
                    "Tidak perlu kembalian. Langsung masuk Tip Jar shift (tetap bisa cek UV).",
                    x + 16f,
                    trayY + 102f,
                    0.20f,
                    UiColors.TextSecondary,
                    Alignment.Left,
                    Font.ChaletLondon);

                float keepSubY = trayY + tipCardH + 18f;
                const float keepCtaH = 44f;
                bool keepSubmitClicked = DrawCleanButton(
                    x,
                    keepSubY,
                    w,
                    keepCtaH,
                    $"TERIMA & SIMPAN TIP (+{InventoryPalette.Cash(tipVal)})",
                    UiColors.Accent,
                    UiColors.OnAccent,
                    inputReady,
                    hoverBg: UiColors.AccentHover,
                    hoverFg: UiColors.OnAccent,
                    hoverBorder: UiColors.AccentHover,
                    textScale: 0.25f) || (inputReady && IsEnterJustPressed());

                if (keepSubmitClicked)
                {
                    submission = new ShopShiftSubmission(ShopShiftSubmissionKind.Cash, 0);
                }

                return;
            }

            // Change Tray (clean dark surface, single-source change readout)
            int due = order.ActiveExpectedChange;
            int trayTotal = GetTrayTotal();
            bool exact = trayTotal == due;
            const float trayH = 74f;
            _canvas.DrawRect(x, trayY, w, trayH, SubtleSurfaceBg);

            _canvas.DrawText("TRAY KEMBALIAN", x + 12f, trayY + 8f, 0.23f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText($"Terpasang: {InventoryPalette.Cash(trayTotal)}", x + w - 82f, trayY + 4f, 0.31f, exact ? UiColors.Success : UiColors.Warning, Alignment.Right, Font.ChaletComprimeCologne);

            bool clearClicked = DrawCleanButton(x + w - 68f, trayY + 7f, 60f, 24f, "Reset", UiColors.Slot, UiColors.TextSecondary, inputReady, textScale: 0.19f)
                                || (inputReady && IsKeyJustPressed(Keys.Back, ref _wasBackDown));
            if (clearClicked && _changeTray.Count > 0)
            {
                _changeTray.Clear();
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }

            // Clickable bill chips inside tray
            float chipX = x + 12f;
            float chipY = trayY + 42f;
            if (_changeTray.Count == 0)
            {
                _canvas.DrawText("Klik pecahan di bawah untuk merakit kembalian.", chipX, chipY, 0.21f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            }
            else
            {
                int removeIdx = -1;
                for (int i = 0; i < _changeTray.Count && chipX < x + w - 60f; i++)
                {
                    string lbl = $"${_changeTray[i]} x";
                    const float cw = 52f;
                    bool hitChip = _canvas.Hit(chipX, chipY - 2f, cw, 24f);
                    _canvas.DrawRect(chipX, chipY - 2f, cw, 24f, hitChip ? UiColors.DestructiveHover : UiColors.SlotActive);
                    _canvas.DrawTextCenteredY(lbl, chipX + cw * 0.5f, chipY - 2f, 24f, 0.20f, UiColors.Text, Alignment.Center, Font.ChaletLondon);
                    if (inputReady && hitChip && _canvas.LeftJustPressed)
                    {
                        removeIdx = i;
                    }

                    chipX += cw + 6f;
                }

                if (removeIdx >= 0)
                {
                    _changeTray.RemoveAt(removeIdx);
                    EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                }
            }

            // Cash Drawer denomination buttons ($50, $20, $10, $5, $1) — pure click, clean larger text
            float drawerY = trayY + trayH + 16f;
            const float denomH = 48f;
            int[] denoms = ShopShiftSession.CashDrawerDenominations;
            float denomW = (w - (denoms.Length - 1) * 10f) / denoms.Length;
            for (int i = 0; i < denoms.Length; i++)
            {
                float dx = x + i * (denomW + 10f);
                string label = $"+${denoms[i]}";
                bool added = DrawCleanButton(dx, drawerY, denomW, denomH, label, UiColors.GlassSlotBg, UiColors.Success, inputReady, hoverBorder: UiColors.GlassBorderHover, textScale: 0.26f);
                if (added && _changeTray.Count < 16)
                {
                    _changeTray.Add(denoms[i]);
                    EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                }
            }

            // Clean full-width CTA button (color signals exactness without redundant status copy)
            float subY = drawerY + denomH + 18f;
            const float ctaH = 44f;

            bool submitClicked = DrawCleanButton(
                x,
                subY,
                w,
                ctaH,
                $"SERAHKAN ({InventoryPalette.Cash(trayTotal)})",
                exact ? UiColors.Accent : UiColors.Slot,
                exact ? UiColors.OnAccent : UiColors.TextMuted,
                inputReady,
                hoverBg: exact ? UiColors.AccentHover : UiColors.SlotHover,
                hoverFg: exact ? UiColors.OnAccent : UiColors.TextSecondary,
                hoverBorder: exact ? UiColors.AccentHover : UiColors.GlassBorderHover,
                textScale: 0.25f) || (inputReady && IsEnterJustPressed());

            if (submitClicked)
            {
                submission = new ShopShiftSubmission(ShopShiftSubmissionKind.Cash, trayTotal);
            }
        }

        private void DrawEdcPaymentStage(
            float x,
            float y,
            float w,
            float h,
            ShiftCustomerOrder order,
            long nowMs,
            bool inputReady,
            ref ShopShiftSubmission submission)
        {
            int targetTotal = order.ActiveTotalPrice;
            _canvas.DrawText("MESIN EDC FLEECA", x, y, 0.28f, UiColors.CatConsumable, Alignment.Left, Font.ChaletComprimeCologne);

            float padW = Math.Min(w, 376f);
            float px = x + (w - padW) * 0.5f;
            float dispY = y + 36f;

            // Digital readout
            _canvas.DrawRect(px, dispY, padW, 56f, SubtleSurfaceBg);
            _canvas.DrawRect(px, dispY, padW, 2f, UiColors.CatConsumable);
            string displayVal = string.IsNullOrEmpty(_edcInput) ? "$0" : "$" + _edcInput;
            _canvas.DrawText("NOMINAL INPUT", px + 14f, dispY + 8f, 0.19f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(displayVal, px + padW - 14f, dispY + 11f, 0.42f, UiColors.CatConsumable, Alignment.Right, Font.ChaletComprimeCologne);

            // 3x4 Borderless Glass Keypad (spacious tactile keys)
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "C", "0", "DEL" };
            float kw = (padW - 16f) / 3f;
            const float kh = 42f;
            const float kGap = 8f;
            float kyStart = dispY + 66f;

            for (int i = 0; i < keys.Length; i++)
            {
                int col = i % 3;
                int row = i / 3;
                float kx = px + col * (kw + 8f);
                float ky = kyStart + row * (kh + kGap);
                string k = keys[i];

                if (DrawCleanButton(kx, ky, kw, kh, k, UiColors.GlassSlotBg, UiColors.Text, inputReady, hoverBorder: UiColors.GlassBorderHover, textScale: 0.27f))
                {
                    ApplyEdcKey(k);
                }
            }

            // Keyboard digits for EDC
            if (inputReady)
            {
                for (int d = 0; d <= 9; d++)
                {
                    if (IsDigitJustPressed(d))
                    {
                        ApplyEdcKey(d.ToString(CultureInfo.InvariantCulture));
                    }
                }

                if (IsKeyJustPressed(Keys.Back, ref _wasBackDown))
                {
                    ApplyEdcKey("DEL");
                }
            }

            int entered = 0;
            int.TryParse(_edcInput, NumberStyles.Integer, CultureInfo.InvariantCulture, out entered);
            bool exact = entered > 0 && entered == targetTotal;

            // Full-width Submit CTA (neutral until exact amount is entered, then vivid Hot Pink)
            float actY = kyStart + 4f * (kh + kGap) + 10f;
            bool submitClicked = DrawCleanButton(
                px,
                actY,
                padW,
                44f,
                "PROSES KARTU",
                exact ? UiColors.Accent : UiColors.Slot,
                exact ? UiColors.OnAccent : UiColors.TextMuted,
                inputReady,
                hoverBg: exact ? UiColors.AccentHover : UiColors.SlotHover,
                hoverFg: exact ? UiColors.OnAccent : UiColors.TextSecondary,
                hoverBorder: exact ? UiColors.AccentHover : UiColors.GlassBorderHover,
                textScale: 0.25f) || (inputReady && IsEnterJustPressed());
            if (submitClicked)
            {
                submission = new ShopShiftSubmission(ShopShiftSubmissionKind.Edc, entered);
            }
        }

        private void ApplyEdcKey(string key)
        {
            EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            if (key == "C")
            {
                _edcInput = string.Empty;
            }
            else if (key == "DEL")
            {
                if (_edcInput.Length > 0) _edcInput = _edcInput.Substring(0, _edcInput.Length - 1);
            }
            else if (_edcInput.Length < 4)
            {
                _edcInput += key;
            }
        }

        private void DrawReceiptDock(
            InventoryUiLayout.RectF panel,
            ShopShiftSession session,
            ShiftCustomerOrder order)
        {
            InventoryPalette.DrawGlassPanel(_canvas, panel.X, panel.Y, panel.W, panel.H);

            const float pad = 16f;
            float innerX = panel.X + pad;
            float innerW = panel.W - pad * 2f;
            float curY = panel.Y + pad;

            // Dock Header: STRUK KASIR + flat payment pill
            _canvas.DrawText("STRUK KASIR", innerX, curY - 2f, 0.30f, UiColors.TextSecondary, Alignment.Left, Font.ChaletComprimeCologne);

            bool isEdc = order.PaymentMethod == ShiftPaymentMethod.EdcCard;
            string payText = isEdc ? "KARTU EDC" : "TUNAI";
            float payW = isEdc ? 98f : 72f;
            DrawFlatPill(
                innerX + innerW - payW,
                curY,
                payW,
                24f,
                payText,
                isEdc ? AquaSoftBg : MatchaSoftBg,
                isEdc ? UiColors.CatConsumable : UiColors.Success,
                0.21f);

            curY += 32f;
            _canvas.DrawRect(innerX, curY, innerW, 1f, UiColors.Divider);
            curY += 12f;

            // Scanned item rows (larger legible rows)
            float bottomBlockH = isEdc ? 104f : 136f;
            float listH = Math.Max(80f, panel.Bottom - pad - bottomBlockH - curY);

            int shown = 0;
            const float rowH = 44f;
            const float rowGap = 8f;
            float ry = curY;

            for (int i = 0; i < order.Items.Count; i++)
            {
                ShiftCartItem item = order.Items[i];
                if (!item.IsScanned || item.IsRejected) continue;

                _canvas.DrawRect(innerX, ry, innerW, rowH, UiColors.Slot);
                string leftText = _canvas.FitTextWithEllipsis($"{item.Quantity}x {item.Label}", innerW - 92f, 0.27f, Font.ChaletLondon);
                string rightText = InventoryPalette.Cash(item.Subtotal);
                _canvas.DrawTextCenteredY(leftText, innerX + 12f, ry, rowH, 0.27f, UiColors.Text, Alignment.Left, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(rightText, innerX + innerW - 12f, ry, rowH, 0.29f, UiColors.Success, Alignment.Right, Font.ChaletLondon);
                ry += rowH + rowGap;
                shown++;
            }

            if (shown == 0)
            {
                float emptyH = Math.Min(listH, 130f);
                _canvas.DrawRect(innerX, curY, innerW, emptyH, UiColors.EmptySlot);
                _canvas.DrawTextCenteredY(
                    "Belum ada barang discan",
                    innerX + innerW * 0.5f,
                    curY,
                    emptyH,
                    0.26f,
                    UiColors.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
            }

            // Clean Bottom Summary Block
            float sumY = panel.Bottom - pad - bottomBlockH + 8f;
            _canvas.DrawRect(innerX, sumY, innerW, 1f, UiColors.Divider);
            sumY += 14f;

            _canvas.DrawText("Total Belanja", innerX, sumY + 3f, 0.28f, UiColors.TextSecondary, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(InventoryPalette.Cash(order.ActiveTotalPrice), innerX + innerW, sumY, 0.38f, UiColors.Text, Alignment.Right, Font.ChaletComprimeCologne);
            sumY += 38f;

            string paidLabel = order.CurrentStep == ShiftCheckoutStep.CashPayment
                ? InventoryPalette.Cash(order.CashTendered)
                : (order.CurrentStep == ShiftCheckoutStep.EdcPayment ? "KARTU EDC" : "-");
            string dueLabel = order.CurrentStep == ShiftCheckoutStep.CashPayment
                ? InventoryPalette.Cash(order.ActiveExpectedChange)
                : (order.CurrentStep == ShiftCheckoutStep.EdcPayment ? "$0" : "-");

            _canvas.DrawText("Dibayar Pelanggan", innerX, sumY, 0.25f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _canvas.DrawText(paidLabel, innerX + innerW, sumY, 0.27f, UiColors.TextSecondary, Alignment.Right, Font.ChaletLondon);

            if (!isEdc)
            {
                sumY += 30f;
                if (order.CurrentStep == ShiftCheckoutStep.CashPayment && order.IsKeepTheChangeActive)
                {
                    _canvas.DrawText("Tip Kembalian", innerX, sumY, 0.25f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                    _canvas.DrawText($"+{InventoryPalette.Cash(order.ActiveTipAmount)}", innerX + innerW, sumY - 2f, 0.33f, UiColors.Accent, Alignment.Right, Font.ChaletComprimeCologne);
                }
                else
                {
                    _canvas.DrawText("Kembalian Wajib", innerX, sumY, 0.25f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
                    _canvas.DrawText(dueLabel, innerX + innerW, sumY - 2f, 0.33f, UiColors.Success, Alignment.Right, Font.ChaletComprimeCologne);
                }
            }
        }
    }
}
