using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.UI;
using EvoV.UI.Kit;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Interiors
{
    /// <summary>
    /// Compact lower-right Matcha Noir &amp; Hot Pink unit picker built on <see cref="UiKit"/>
    /// for multi-unit apartment buildings sharing a single entry point.
    /// </summary>
    internal sealed class InteriorUnitPickerUi
    {
        private const float CardWidth = 370f;
        private const float CardRightMargin = 48f;
        private const float CardBottomMargin = 96f;
        private const float HeaderHeight = 46f;
        private const float RowHeight = 42f;
        private const float RowGap = UiSpace.Sm;
        private const float CardPad = UiSpace.Lg;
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
            UiKit.Card(
                _canvas,
                x,
                y,
                CardWidth,
                cardH,
                new UiCardProps(
                    background: UiColors.Bg,
                    borderColor: UiColors.OutlineVariant,
                    borderThickness: 1.5f,
                    topAccentColor: UiColors.Accent,
                    topAccentHeight: 2.5f));

            // Header: Building name on left, accessible unit count pill on right
            string title = !string.IsNullOrWhiteSpace(buildingName)
                ? buildingName.ToUpperInvariant()
                : "PILIH UNIT";
            string countPill = count + " UNIT";
            float pillW = _canvas.MeasureTextWidth(countPill, UiType.Small, Font.ChaletLondon) + 16f;
            const float pillH = 22f;
            float pillX = x + CardWidth - CardPad - pillW;
            float pillY = y + (HeaderHeight - pillH) * 0.5f + 1f;

            string fittedTitle = _canvas.FitTextWithEllipsis(title, CardWidth - CardPad * 2f - pillW - 12f, 0.34f, Font.ChaletLondon);
            _canvas.DrawTextCenteredY(fittedTitle, x + CardPad, y + 3f, HeaderHeight - 3f, 0.34f, UiColors.Text, Alignment.Left, Font.ChaletLondon);

            UiKit.Badge(
                _canvas,
                pillX,
                pillY,
                pillW,
                pillH,
                countPill,
                new UiBadgeProps(
                    background: UiColors.Surface,
                    textColor: UiColors.Success,
                    borderColor: UiColors.Matcha,
                    outlineThickness: 1f,
                    textScale: UiType.Small));

            // Header divider
            UiKit.Divider(_canvas, x + CardPad, y + HeaderHeight, CardWidth - CardPad * 2f);

            // Unit rows
            float rowY = y + HeaderHeight + CardPad;
            float rowW = CardWidth - CardPad * 2f;
            for (int i = 0; i < count; i++)
            {
                BuildingUnitChoice choice = choices[i];
                bool selected = i == selectedIndex;

                Color rowBg = selected ? UiColors.SlotActive : UiColors.Surface;
                Color borderCol = selected ? UiColors.Accent : UiColors.OutlineVariant;
                Color labelCol = selected ? UiColors.Text : UiColors.TextSecondary;

                _canvas.DrawRect(x + CardPad, rowY, rowW, RowHeight, rowBg);
                _canvas.DrawOutline(x + CardPad, rowY, rowW, RowHeight, selected ? 1.5f : 1f, borderCol);

                if (selected)
                {
                    _canvas.DrawRect(x + CardPad, rowY, 3.5f, RowHeight, UiColors.Accent);
                }

                // Keycap pill [1]..[N]
                const float keyBoxSize = 24f;
                float keyX = x + CardPad + 10f;
                float keyY = rowY + (RowHeight - keyBoxSize) * 0.5f;
                UiKit.Keycap(
                    _canvas,
                    keyX,
                    keyY,
                    keyBoxSize,
                    keyBoxSize,
                    (i + 1).ToString(),
                    new UiKeycapProps(
                        background: selected ? UiColors.Accent : UiColors.BgSolid,
                        textColor: selected ? UiColors.OnAccent : UiColors.TextMuted,
                        textScale: UiType.Body,
                        font: Font.ChaletLondon));

                // Access badge on right side of row
                string badge = choice.AccessBadge;
                Color badgeTextCol = choice.Access == PropertyAccessStatus.Owned
                    ? UiColors.Success
                    : (choice.Access == PropertyAccessStatus.Viewing
                        ? UiColors.Warning
                        : UiColors.Accent);
                float badgeW = _canvas.MeasureTextWidth(badge, 0.21f, Font.ChaletLondon) + 12f;
                const float badgeH = 20f;
                float badgeX = x + CardPad + rowW - badgeW - 8f;
                float badgeY = rowY + (RowHeight - badgeH) * 0.5f;
                UiKit.Badge(
                    _canvas,
                    badgeX,
                    badgeY,
                    badgeW,
                    badgeH,
                    badge,
                    new UiBadgeProps(
                        background: UiColors.BgSolid,
                        textColor: badgeTextCol,
                        borderColor: UiColors.OutlineVariant,
                        outlineThickness: 1f,
                        textScale: 0.21f));

                // Unit name
                float labelX = keyX + keyBoxSize + 10f;
                float maxLabelW = Math.Max(40f, badgeX - labelX - 8f);
                string fittedName = _canvas.FitTextWithEllipsis(choice.Spec.Name, maxLabelW, UiType.BodyActive, Font.ChaletLondon);
                _canvas.DrawTextCenteredY(fittedName, labelX, rowY, RowHeight, UiType.BodyActive, labelCol, Alignment.Left, Font.ChaletLondon);

                rowY += RowHeight + RowGap;
            }

            // Footer hint
            string hint = $"Atas/Bawah  |  1-{Math.Min(9, count)} / Enter: Masuk  |  Esc: Tutup";
            _canvas.DrawTextCenteredY(
                hint,
                x + CardWidth * 0.5f,
                y + cardH - FooterHeight - 4f,
                FooterHeight,
                UiType.Caption,
                UiColors.TextMuted,
                Alignment.Center,
                Font.ChaletLondon);
        }
    }
}
