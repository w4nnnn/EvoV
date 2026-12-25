using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using EvoV.AI;
using EvoV.GameBridge;
using EvoV.Inventory;
using GTA;
using GTA.Math;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Control = GTA.Control;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    public readonly struct ContextMenuItem
    {
        public ContextMenuItem(
            string keyText,
            string label,
            Color accentColor,
            bool isWarning = false,
            bool isMuted = false,
            string rightTag = "")
        {
            KeyText = string.IsNullOrEmpty(keyText) ? "1" : keyText;
            Label = label ?? string.Empty;
            AccentColor = accentColor;
            IsWarning = isWarning;
            IsMuted = isMuted;
            RightTag = rightTag ?? string.Empty;
        }

        public string KeyText { get; }
        public string Label { get; }
        public Color AccentColor { get; }
        public bool IsWarning { get; }
        public bool IsMuted { get; }
        public string RightTag { get; }
    }

    /// <summary>
    /// Unified world-anchored 3D context action menu shared by NPC interactions,
    /// body-carry/vehicle trunk actions, and cash register menus.
    /// Styled in DESIGN.md Matcha Noir &amp; Hot Pink: auto-fit width, single-line rows,
    /// optional header status badge, and zero footer clutter.
    /// </summary>
    internal sealed class ContextActionMenuUi
    {
        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private bool _hasSmoothedPos;
        private float _smoothedX;
        private float _smoothedY;

        public void ResetSmoothing()
        {
            _hasSmoothedPos = false;
        }

        public void Draw(
            string headerTitle,
            string badgeText,
            Color badgeTextColor,
            Color badgeBorderColor,
            IReadOnlyList<ContextMenuItem> items,
            int selectedIndex,
            bool hasWorldAnchor,
            float worldAnchorX,
            float worldAnchorY,
            float fallbackX = -1f,
            float fallbackY = -1f)
        {
            if (items == null || items.Count == 0)
            {
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            int count = items.Count;
            int clampedSelected = Math.Max(0, Math.Min(count - 1, selectedIndex));

            string safeTitle = string.IsNullOrWhiteSpace(headerTitle) ? "AKSI" : headerTitle.Trim().ToUpperInvariant();
            bool hasBadge = !string.IsNullOrWhiteSpace(badgeText);
            string safeBadge = hasBadge ? badgeText.Trim().ToUpperInvariant() : string.Empty;

            float titleW = _canvas.MeasureTextWidth(safeTitle, 0.30f, Font.ChaletLondon);
            float badgeW = hasBadge ? (_canvas.MeasureTextWidth(safeBadge, 0.22f, Font.ChaletLondon) + 14f) : 0f;

            float maxRowContentW = 0f;
            for (int i = 0; i < count; i++)
            {
                ContextMenuItem item = items[i];
                float labelW = _canvas.MeasureTextWidth(item.Label, 0.27f, Font.ChaletLondon);
                float rightTagW = string.IsNullOrWhiteSpace(item.RightTag)
                    ? 0f
                    : (_canvas.MeasureTextWidth(item.RightTag, 0.22f, Font.ChaletLondon) + 12f);

                // Row interior: 9 (left pad) + 22 (keycap) + 10 (gap) + labelW + rightTagW + 12 (right pad)
                float rowContentW = 9f + ContextActionMenuLayout.KeyBoxSize + 10f + labelW + rightTagW + 12f;
                if (rowContentW > maxRowContentW)
                {
                    maxRowContentW = rowContentW;
                }
            }

            float cardW = ContextActionMenuLayout.ComputeAutoFitWidth(titleW, badgeW, maxRowContentW);
            float cardH = ContextActionMenuLayout.ComputeCardHeight(count);

            float targetX;
            float targetY;
            if (hasWorldAnchor)
            {
                FloatingCardRect rect = NpcInteractionMenuBuilder.ComputeWorldSpaceCardPosition(
                    worldAnchorX,
                    worldAnchorY,
                    cardW,
                    cardH,
                    screenW,
                    1080f);
                targetX = rect.X;
                targetY = rect.Y;
            }
            else if (fallbackX >= 0f && fallbackY >= 0f)
            {
                targetX = fallbackX;
                targetY = fallbackY;
            }
            else
            {
                targetX = screenW - cardW - 48f;
                targetY = 1080f - cardH - 96f;
            }

            FloatingCardRect finalPos = ContextActionMenuLayout.SmoothAnchor(
                _hasSmoothedPos,
                _smoothedX,
                _smoothedY,
                targetX,
                targetY);
            _hasSmoothedPos = true;
            _smoothedX = finalPos.X;
            _smoothedY = finalPos.Y;

            float x = finalPos.X;
            float y = finalPos.Y;

            // Translucent Matcha Noir card shell + subtle moss outline + Hot Pink top bar
            _canvas.DrawRect(x, y, cardW, cardH, InventoryPalette.Bg);
            _canvas.DrawOutline(x, y, cardW, cardH, 1.5f, InventoryPalette.OutlineVariant);
            _canvas.DrawRect(x, y, cardW, 2.5f, InventoryPalette.Accent);

            // Header
            float titleMaxW = hasBadge
                ? Math.Max(48f, cardW - ContextActionMenuLayout.CardPad * 2f - badgeW - 10f)
                : (cardW - ContextActionMenuLayout.CardPad * 2f);
            string fittedTitle = _canvas.FitTextWithEllipsis(safeTitle, titleMaxW, 0.30f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(
                fittedTitle,
                x + ContextActionMenuLayout.CardPad,
                y + 3f,
                ContextActionMenuLayout.HeaderHeight - 3f,
                0.30f,
                InventoryPalette.Text,
                Alignment.Left,
                Font.ChaletLondon);

            if (hasBadge)
            {
                const float badgeH = 22f;
                float badgeX = x + cardW - ContextActionMenuLayout.CardPad - badgeW;
                float badgeY = y + (ContextActionMenuLayout.HeaderHeight - badgeH) * 0.5f + 1f;
                _canvas.DrawRect(badgeX, badgeY, badgeW, badgeH, InventoryPalette.Surface);
                _canvas.DrawOutline(badgeX, badgeY, badgeW, badgeH, 1f, badgeBorderColor);
                _canvas.DrawTextCenteredY(
                    safeBadge,
                    badgeX + badgeW * 0.5f,
                    badgeY,
                    badgeH,
                    0.22f,
                    badgeTextColor,
                    Alignment.Center,
                    Font.ChaletLondon);
            }

            // Header divider
            _canvas.DrawRect(
                x + ContextActionMenuLayout.CardPad,
                y + ContextActionMenuLayout.HeaderHeight,
                cardW - ContextActionMenuLayout.CardPad * 2f,
                1f,
                InventoryPalette.Divider);

            // Single-line compact rows (no footer)
            float rowY = y + ContextActionMenuLayout.HeaderHeight + ContextActionMenuLayout.CardPad;
            float rowW = cardW - ContextActionMenuLayout.CardPad * 2f;
            for (int i = 0; i < count; i++)
            {
                ContextMenuItem item = items[i];
                bool selected = i == clampedSelected;

                Color rowBg = selected ? InventoryPalette.SlotActive : InventoryPalette.Surface;
                Color borderCol = selected ? item.AccentColor : InventoryPalette.OutlineVariant;
                Color labelCol = selected
                    ? InventoryPalette.Text
                    : (item.IsMuted
                        ? InventoryPalette.TextMuted
                        : (item.IsWarning ? InventoryPalette.Warning : InventoryPalette.TextSecondary));

                _canvas.DrawRect(x + ContextActionMenuLayout.CardPad, rowY, rowW, ContextActionMenuLayout.RowHeight, rowBg);
                _canvas.DrawOutline(x + ContextActionMenuLayout.CardPad, rowY, rowW, ContextActionMenuLayout.RowHeight, selected ? 1.5f : 1f, borderCol);

                if (selected)
                {
                    _canvas.DrawRect(x + ContextActionMenuLayout.CardPad, rowY, 3.5f, ContextActionMenuLayout.RowHeight, item.AccentColor);
                }

                float keyX = x + ContextActionMenuLayout.CardPad + 9f;
                float keyY = rowY + (ContextActionMenuLayout.RowHeight - ContextActionMenuLayout.KeyBoxSize) * 0.5f;
                _canvas.DrawRect(
                    keyX,
                    keyY,
                    ContextActionMenuLayout.KeyBoxSize,
                    ContextActionMenuLayout.KeyBoxSize,
                    selected ? item.AccentColor : InventoryPalette.BgSolid);
                _canvas.DrawTextCenteredY(
                    item.KeyText,
                    keyX + ContextActionMenuLayout.KeyBoxSize * 0.5f,
                    keyY,
                    ContextActionMenuLayout.KeyBoxSize,
                    0.24f,
                    selected ? InventoryPalette.OnAccent : InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);

                bool hasRightTag = !string.IsNullOrWhiteSpace(item.RightTag);
                float rightReserve = hasRightTag
                    ? (_canvas.MeasureTextWidth(item.RightTag, 0.22f, Font.ChaletLondon) + 18f)
                    : 10f;
                float labelX = keyX + ContextActionMenuLayout.KeyBoxSize + 10f;
                float maxLabelW = Math.Max(30f, (x + ContextActionMenuLayout.CardPad + rowW) - labelX - rightReserve);
                string fittedLabel = _canvas.FitTextWithEllipsis(item.Label, maxLabelW, 0.27f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(
                    fittedLabel,
                    labelX,
                    rowY,
                    ContextActionMenuLayout.RowHeight,
                    0.27f,
                    labelCol,
                    Alignment.Left,
                    Font.ChaletLondon);

                if (hasRightTag)
                {
                    _canvas.DrawTextCenteredY(
                        item.RightTag,
                        x + ContextActionMenuLayout.CardPad + rowW - 10f,
                        rowY,
                        ContextActionMenuLayout.RowHeight,
                        0.22f,
                        selected ? item.AccentColor : InventoryPalette.TextMuted,
                        Alignment.Right,
                        Font.ChaletLondon);
                }

                rowY += ContextActionMenuLayout.RowHeight + ContextActionMenuLayout.RowGap;
            }
        }
    }

    /// <summary>
    /// Shared world-anchored context menu controller handling control disabling, 160ms open-guard,
    /// W/S/Up/Down/gamepad navigation, Esc/Back cancel, 1-3 quick-pick keys, and 3D-to-2D projection.
    /// </summary>
    internal sealed class ContextActionMenuController
    {
        private const int PlayerControlGroup = 0;

        private readonly ContextActionMenuUi _menuUi = new ContextActionMenuUi();
        private int _selectedIndex;
        private long _openedAtMs;
        private long _lastNavMs;
        private bool _wasUpDown;
        private bool _wasDownDown;
        private bool _wasConfirmDown;
        private bool _wasCancelDown;
        private bool _wasKey1Down;
        private bool _wasKey2Down;
        private bool _wasKey3Down;

        public void Open(long nowMs)
        {
            _selectedIndex = 0;
            _openedAtMs = nowMs;
            _lastNavMs = nowMs;
            _menuUi.ResetSmoothing();
            SyncKeyStates();
            EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
        }

        public void Close()
        {
            _selectedIndex = 0;
            _menuUi.ResetSmoothing();
        }

        public void ClampSelection(int itemCount)
        {
            if (itemCount <= 0)
            {
                _selectedIndex = 0;
            }
            else if (_selectedIndex >= itemCount)
            {
                _selectedIndex = itemCount - 1;
            }
        }

        public void UpdateAndDraw(
            string headerTitle,
            string headerBadge,
            IReadOnlyList<ContextMenuItem> items,
            Vector3 anchorWorldPos,
            long nowMs,
            out int chosenIndex,
            out bool cancelled,
            bool playConfirmSound = true)
        {
            chosenIndex = -1;
            cancelled = false;

            if (items == null || items.Count == 0)
            {
                return;
            }

            int count = items.Count;
            ClampSelection(count);

            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Attack, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Attack2, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Aim, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.Context, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendUp, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendDown, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendAccept, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendCancel, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.FrontendPauseAlternate, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.PhoneUp, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.PhoneDown, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MoveUpOnly, true);
            EvoVNatives.DisableControlAction(PlayerControlGroup, (int)Control.MoveDownOnly, true);

            if (nowMs - _openedAtMs >= 160L)
            {
                bool upNow = Game.IsKeyPressed(Keys.W) || Game.IsKeyPressed(Keys.Up);
                bool downNow = Game.IsKeyPressed(Keys.S) || Game.IsKeyPressed(Keys.Down);
                bool confirmNow = Game.IsKeyPressed(Keys.E) || Game.IsKeyPressed(Keys.Enter);
                bool cancelNow = Game.IsKeyPressed(Keys.Escape) || Game.IsKeyPressed(Keys.Back);
                bool k1 = Game.IsKeyPressed(Keys.D1) || Game.IsKeyPressed(Keys.NumPad1);
                bool k2 = Game.IsKeyPressed(Keys.D2) || Game.IsKeyPressed(Keys.NumPad2);
                bool k3 = Game.IsKeyPressed(Keys.D3) || Game.IsKeyPressed(Keys.NumPad3);
                bool isGamepad = !EvoVNatives.IsUsingKeyboardAndMouse(PlayerControlGroup);

                if (count > 1 && (nowMs - _lastNavMs >= 120L))
                {
                    bool upEdge = upNow && !_wasUpDown;
                    bool downEdge = downNow && !_wasDownDown;

                    if (upEdge || (isGamepad &&
                        EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendUp)))
                    {
                        _selectedIndex = (_selectedIndex - 1 + count) % count;
                        _lastNavMs = nowMs;
                        EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                    }
                    else if (downEdge || (isGamepad &&
                             EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendDown)))
                    {
                        _selectedIndex = (_selectedIndex + 1) % count;
                        _lastNavMs = nowMs;
                        EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                    }
                }

                if ((cancelNow && !_wasCancelDown) ||
                    (isGamepad && EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendCancel)))
                {
                    _wasCancelDown = cancelNow;
                    cancelled = true;
                    EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                    Close();
                    return;
                }

                int quickPick = -1;
                if (k1 && !_wasKey1Down && count >= 1)
                {
                    _wasKey1Down = true;
                    quickPick = 0;
                }
                else if (k2 && !_wasKey2Down && count >= 2)
                {
                    _wasKey2Down = true;
                    quickPick = 1;
                }
                else if (k3 && !_wasKey3Down && count >= 3)
                {
                    _wasKey3Down = true;
                    quickPick = 2;
                }

                if (quickPick >= 0)
                {
                    chosenIndex = quickPick;
                    if (playConfirmSound)
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                    }

                    Close();
                    return;
                }

                if ((confirmNow && !_wasConfirmDown) ||
                    (isGamepad && EvoVNatives.IsDisabledControlJustPressed(PlayerControlGroup, (int)Control.FrontendAccept)))
                {
                    _wasConfirmDown = confirmNow;
                    chosenIndex = _selectedIndex;
                    if (playConfirmSound)
                    {
                        EvoVNatives.PlaySoundFrontend(-1, "SELECT", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                    }

                    Close();
                    return;
                }

                _wasUpDown = upNow;
                _wasDownDown = downNow;
                _wasConfirmDown = confirmNow;
                _wasCancelDown = cancelNow;
                _wasKey1Down = k1;
                _wasKey2Down = k2;
                _wasKey3Down = k3;
            }
            else
            {
                SyncKeyStates();
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            bool hasAnchor = EvoVNatives.TryWorld3DToScreen2D(
                anchorWorldPos.X,
                anchorWorldPos.Y,
                anchorWorldPos.Z,
                out float sx,
                out float sy);

            _menuUi.Draw(
                headerTitle,
                headerBadge,
                InventoryPalette.TextSecondary,
                InventoryPalette.OutlineVariant,
                items,
                _selectedIndex,
                hasAnchor,
                sx * screenW,
                sy * 1080f);
        }

        private void SyncKeyStates()
        {
            _wasUpDown = Game.IsKeyPressed(Keys.W) || Game.IsKeyPressed(Keys.Up);
            _wasDownDown = Game.IsKeyPressed(Keys.S) || Game.IsKeyPressed(Keys.Down);
            _wasConfirmDown = Game.IsKeyPressed(Keys.E) || Game.IsKeyPressed(Keys.Enter);
            _wasCancelDown = Game.IsKeyPressed(Keys.Escape) || Game.IsKeyPressed(Keys.Back);
            _wasKey1Down = Game.IsKeyPressed(Keys.D1) || Game.IsKeyPressed(Keys.NumPad1);
            _wasKey2Down = Game.IsKeyPressed(Keys.D2) || Game.IsKeyPressed(Keys.NumPad2);
            _wasKey3Down = Game.IsKeyPressed(Keys.D3) || Game.IsKeyPressed(Keys.NumPad3);
        }
    }
}
