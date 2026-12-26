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
    /// Borderless Sharp Shard unit picker built on <see cref="UiKit"/>
    /// for multi-unit apartment buildings sharing a single entry point.
    /// </summary>
    internal sealed class InteriorUnitPickerUi
    {
        private const float CardWidth = 370f;
        private const float CardRightMargin = 48f;
        private const float CardBottomMargin = 96f;
        private const float HeaderHeight = 36f;
        private const float IdleRowHeight = 28f;
        private const float ActiveRowHeight = 33f;
        private const float RowStep = 34f;
        private const float IdleKeyWidth = 28f;
        private const float ActiveKeyWidth = 32f;
        private const float FooterHeight = 20f;

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();

        public void Draw(string buildingName, IReadOnlyList<BuildingUnitChoice> choices, int selectedIndex)
        {
            if (choices == null || choices.Count == 0)
            {
                return;
            }

            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            int count = choices.Count;
            int clampedSelected = Math.Max(0, Math.Min(count - 1, selectedIndex));
            float rowsHeight = Math.Max(0, count - 1) * RowStep + ActiveRowHeight;
            float totalH = HeaderHeight + UiSpace.Sm + rowsHeight + 10f + FooterHeight;
            float x = screenW - CardWidth - CardRightMargin;
            float y = 1080f - totalH - CardBottomMargin;

            string title = !string.IsNullOrWhiteSpace(buildingName)
                ? buildingName.Trim().ToUpperInvariant()
                : "PILIH UNIT";
            string countPill = count + " UNIT";
            float pillW = _canvas.MeasureTextWidth(countPill, UiType.Caption, Font.ChaletLondon) + 14f;

            // Borderless Sharp Shard header strip + Hot Pink bottom rule + dark count badge
            UiKit.HeaderStrip(
                _canvas,
                x,
                y,
                CardWidth,
                title,
                new UiHeaderProps(
                    height: HeaderHeight,
                    background: UiColors.ShardHeaderBg,
                    textColor: UiColors.Text,
                    textScale: UiType.Title,
                    font: Font.ChaletComprimeCologne,
                    padLeft: 10f,
                    bottomRuleColor: UiColors.Accent,
                    bottomRuleHeight: 2.5f,
                    badgeText: countPill,
                    badgeWidth: pillW,
                    badgeHeight: 21f,
                    badgeProps: new UiBadgeProps(
                        background: UiColors.ShardBadgeBg,
                        textColor: UiColors.Success,
                        textScale: UiType.Caption)));

            // Diagonally staggered floating unit shard rows (zero outer border)
            float baseRowY = y + HeaderHeight + UiSpace.Sm;
            for (int i = 0; i < count; i++)
            {
                BuildingUnitChoice choice = choices[i];
                bool selected = i == clampedSelected;

                float staggerX = i * -4.5f;
                float activePopX = selected ? 10f : 0f;
                float rowH = selected ? ActiveRowHeight : IdleRowHeight;
                float rx = x + staggerX + activePopX;
                float ry = baseRowY + i * RowStep - (selected ? (ActiveRowHeight - IdleRowHeight) * 0.5f : 0f);

                Color accent = choice.Access == PropertyAccessStatus.Owned
                    ? UiColors.Matcha
                    : UiColors.Accent;

                UiKit.ShardRow(
                    _canvas,
                    rx,
                    ry,
                    CardWidth,
                    rowH,
                    (i + 1).ToString(),
                    choice.Spec.Name,
                    new UiShardRowProps(
                        selected: selected,
                        accentColor: accent,
                        isWarning: choice.Access == PropertyAccessStatus.Viewing,
                        isMuted: false,
                        rightTag: choice.AccessBadge,
                        keyWidth: selected ? ActiveKeyWidth : IdleKeyWidth,
                        keyBodyGap: 3f));
            }

            // Minimal borderless key hint below rows
            string hint = $"1-{Math.Min(9, count)} / ENTER Masuk  |  ESC Tutup";
            float hintY = baseRowY + rowsHeight + 6f;
            float hintX = x + (count - 1) * -4.5f;
            _canvas.DrawTextCenteredY(
                hint,
                hintX + 4f,
                hintY,
                FooterHeight,
                UiType.Caption,
                UiColors.TextMuted,
                Alignment.Left,
                Font.ChaletLondon);
        }
    }
}
