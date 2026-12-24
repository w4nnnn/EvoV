using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Inventory;
using EvoV.UI;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Interiors
{
    /// <summary>
    /// Compact lower-right Matcha Noir &amp; Hot Pink unit picker styled identically to
    /// <see cref="AI.NpcInteractionUi"/> for multi-unit apartment buildings sharing a single entry point.
    /// </summary>
    internal sealed class InteriorUnitPickerUi
    {
        private const float CardWidth = 370f;
        private const float CardRightMargin = 48f;
        private const float CardBottomMargin = 96f;
        private const float HeaderHeight = 46f;
        private const float RowHeight = 42f;
        private const float RowGap = 6f;
        private const float CardPad = 12f;
        private const float FooterHeight = 22f;

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();

        public void Draw(string buildingName, IReadOnlyList<BuildingUnitChoice> choices, int selectedIndex)
        {
            if (choices == null || choices.Count == 0)
            {
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            int count = choices.Count;
            float rowsHeight = count * RowHeight + Math.Max(0, count - 1) * RowGap;
            float cardH = HeaderHeight + CardPad + rowsHeight + CardPad + FooterHeight;
            float x = screenW - CardWidth - CardRightMargin;
            float y = 1080f - cardH - CardBottomMargin;

            // Translucent Matcha Noir card shell + subtle moss outline + Hot Pink top accent bar
            _canvas.DrawRect(x, y, CardWidth, cardH, InventoryPalette.Bg);
            _canvas.DrawOutline(x, y, CardWidth, cardH, 1.5f, InventoryPalette.OutlineVariant);
            _canvas.DrawRect(x, y, CardWidth, 2.5f, InventoryPalette.Accent);

            // Header: Building name on left, accessible unit count pill on right
            string title = !string.IsNullOrWhiteSpace(buildingName)
                ? buildingName.ToUpperInvariant()
                : "PILIH UNIT";
            string countPill = count + " UNIT";
            float pillW = _canvas.MeasureTextWidth(countPill, 0.24f, Font.ChaletLondon) + 16f;
            float pillH = 22f;
            float pillX = x + CardWidth - CardPad - pillW;
            float pillY = y + (HeaderHeight - pillH) * 0.5f + 1f;

            string fittedTitle = _canvas.FitTextWithEllipsis(title, CardWidth - CardPad * 2f - pillW - 12f, 0.34f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedTitle, x + CardPad, y + 3f, HeaderHeight - 3f, 0.34f, InventoryPalette.Text, Alignment.Left, Font.ChaletLondon);

            _canvas.DrawRect(pillX, pillY, pillW, pillH, InventoryPalette.Surface);
            _canvas.DrawOutline(pillX, pillY, pillW, pillH, 1f, InventoryPalette.Matcha);
            _canvas.DrawTextCenteredY(countPill, pillX + pillW * 0.5f, pillY, pillH, 0.24f, InventoryPalette.Success, Alignment.Center, Font.ChaletLondon);

            // Header divider
            _canvas.DrawRect(x + CardPad, y + HeaderHeight, CardWidth - CardPad * 2f, 1f, InventoryPalette.Divider);

            // Unit rows
            float rowY = y + HeaderHeight + CardPad;
            float rowW = CardWidth - CardPad * 2f;
            for (int i = 0; i < count; i++)
            {
                BuildingUnitChoice choice = choices[i];
                bool selected = i == selectedIndex;

                Color rowBg = selected ? InventoryPalette.SlotActive : InventoryPalette.Surface;
                Color borderCol = selected ? InventoryPalette.Accent : InventoryPalette.OutlineVariant;
                Color labelCol = selected ? InventoryPalette.Text : InventoryPalette.TextSecondary;

                _canvas.DrawRect(x + CardPad, rowY, rowW, RowHeight, rowBg);
                _canvas.DrawOutline(x + CardPad, rowY, rowW, RowHeight, selected ? 1.5f : 1f, borderCol);

                if (selected)
                {
                    _canvas.DrawRect(x + CardPad, rowY, 3.5f, RowHeight, InventoryPalette.Accent);
                }

                // Keycap pill [1]..[N]
                string keyText = (i + 1).ToString();
                float keyBoxSize = 24f;
                float keyX = x + CardPad + 10f;
                float keyY = rowY + (RowHeight - keyBoxSize) * 0.5f;
                _canvas.DrawRect(
                    keyX,
                    keyY,
                    keyBoxSize,
                    keyBoxSize,
                    selected ? InventoryPalette.Accent : InventoryPalette.BgSolid);
                _canvas.DrawTextCenteredY(
                    keyText,
                    keyX + keyBoxSize * 0.5f,
                    keyY,
                    keyBoxSize,
                    0.26f,
                    selected ? InventoryPalette.OnAccent : InventoryPalette.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);

                // Access badge on right side of row
                string badge = choice.AccessBadge;
                Color badgeTextCol = choice.Access == PropertyAccessStatus.Owned
                    ? InventoryPalette.Success
                    : (choice.Access == PropertyAccessStatus.Viewing
                        ? InventoryPalette.Warning
                        : InventoryPalette.Accent);
                float badgeW = _canvas.MeasureTextWidth(badge, 0.21f, Font.ChaletLondon) + 12f;
                float badgeH = 20f;
                float badgeX = x + CardPad + rowW - badgeW - 8f;
                float badgeY = rowY + (RowHeight - badgeH) * 0.5f;
                _canvas.DrawRect(badgeX, badgeY, badgeW, badgeH, InventoryPalette.BgSolid);
                _canvas.DrawOutline(badgeX, badgeY, badgeW, badgeH, 1f, InventoryPalette.OutlineVariant);
                _canvas.DrawTextCenteredY(badge, badgeX + badgeW * 0.5f, badgeY, badgeH, 0.21f, badgeTextCol, Alignment.Center, Font.ChaletLondon);

                // Unit name
                float labelX = keyX + keyBoxSize + 10f;
                float maxLabelW = Math.Max(40f, badgeX - labelX - 8f);
                string fittedName = _canvas.FitTextWithEllipsis(choice.Spec.Name, maxLabelW, 0.28f, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(fittedName, labelX, rowY, RowHeight, 0.28f, labelCol, Alignment.Left, Font.ChaletLondon);

                rowY += RowHeight + RowGap;
            }

            // Footer hint
            string hint = $"Atas/Bawah  |  1-{Math.Min(9, count)} / Enter: Masuk  |  Esc: Tutup";
            _canvas.DrawTextCenteredY(
                hint,
                x + CardWidth * 0.5f,
                y + cardH - FooterHeight - 4f,
                FooterHeight,
                0.22f,
                InventoryPalette.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }
    }
}
