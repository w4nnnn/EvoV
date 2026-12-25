using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Character;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    internal sealed partial class CreatorStudioUi
    {
        private void DrawHairTab(float y)
        {
            CharacterAppearance app = _host.WorkingAppearance;

            if (DrawStepperRow("Hair Style", $"{app.HairDrawable} / {Math.Max(0, _host.MaxHairDrawables - 1)}", InnerX, y, InnerW, out int dStyle))
            {
                _host.SetHairDrawable(CreatorStudioMath.WrapIndex(app.HairDrawable + dStyle, Math.Max(1, _host.MaxHairDrawables)));
            }
            y += 66f;

            if (DrawStepperRow("Hair Texture", $"{app.HairTexture} / {Math.Max(0, _host.MaxHairTextures - 1)}", InnerX, y, InnerW, out int dTex))
            {
                _host.SetHairTexture(CreatorStudioMath.WrapIndex(app.HairTexture + dTex, Math.Max(1, _host.MaxHairTextures)));
            }
            y += 66f;

            // Hair Color Swatches Card
            UiKit.Card(_ui, InnerX, y, InnerW, 92f, new UiCardProps(background: EvoVUiTheme.BgCard, borderThickness: 0f));
            _ui.DrawText($"Hair Color ({app.HairColor})", InnerX + 12f, y + 8f, 0.28f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);

            int maxTints = Math.Max(1, _host.MaxHairTints);
            int maxOffset = Math.Max(0, maxTints - SwatchesPerRow);
            if (_ui.DrawCompactButton("<", InnerX + InnerW - 76f, y + 6f, 32f, 24f, _hairSwatchOffset > 0))
            {
                _hairSwatchOffset = Math.Max(0, _hairSwatchOffset - SwatchesPerRow);
            }
            if (_ui.DrawCompactButton(">", InnerX + InnerW - 40f, y + 6f, 32f, 24f, _hairSwatchOffset < maxOffset))
            {
                _hairSwatchOffset = Math.Min(maxOffset, _hairSwatchOffset + SwatchesPerRow);
            }

            float swatchSize = 27f;
            float swatchGap = 5.8f;
            float swatchStartX = InnerX + 12f;
            float swatchY = y + 40f;

            for (int i = 0; i < SwatchesPerRow; i++)
            {
                int colorIdx = _hairSwatchOffset + i;
                if (colorIdx >= maxTints)
                {
                    break;
                }

                float sx = swatchStartX + i * (swatchSize + swatchGap);
                bool selected = app.HairColor == colorIdx;
                bool hovered = _ui.Hit(sx, swatchY, swatchSize, swatchSize);

                if (selected)
                {
                    _ui.DrawRect(sx - 2f, swatchY - 2f, swatchSize + 4f, swatchSize + 4f, EvoVUiTheme.AccentTeal);
                }
                else if (hovered)
                {
                    _ui.DrawRect(sx - 2f, swatchY - 2f, swatchSize + 4f, swatchSize + 4f, EvoVUiTheme.TextPrimary);
                }

                Color c = colorIdx < _hairPalette.Length ? _hairPalette[colorIdx] : Color.Gray;
                _ui.DrawRect(sx, swatchY, swatchSize, swatchSize, c);

                if (hovered && _ui.LeftJustPressed)
                {
                    app.HairColor = colorIdx;
                    _host.ApplyWorkingAppearance();
                }
            }

            y += 102f;

            Color hlPreview = app.HairHighlightColor >= 0 && app.HairHighlightColor < _hairPalette.Length
                ? _hairPalette[app.HairHighlightColor]
                : Color.Transparent;

            if (DrawStepperRow("Hair Highlight", $"#{app.HairHighlightColor}", InnerX, y, InnerW, out int dHl, hlPreview))
            {
                app.HairHighlightColor = CreatorStudioMath.WrapIndex(app.HairHighlightColor + dHl, maxTints);
                _host.ApplyWorkingAppearance();
            }
            y += 66f;

            if (DrawStepperRow("Eye Color", $"Preset {app.EyeColor}", InnerX, y, InnerW, out int dEye))
            {
                app.EyeColor = CreatorStudioMath.WrapIndex(app.EyeColor + dEye, AppearanceDataValidator.MaxEyeColorIndex + 1);
                _host.ApplyWorkingAppearance();
            }
            y += 72f;

            int slotPos = EvoVMath.ClampInt(_host.SelectedOverlaySlotIndex, 0, OverlayInfos.Length - 1);
            var slotInfo = OverlayInfos[slotPos];
            HeadOverlayEntry ov = app.Overlays[slotInfo.Slot];

            if (DrawStepperRow("Facial Overlay", $"{slotInfo.Name}", InnerX, y, InnerW, out int dSlot))
            {
                _host.SelectedOverlaySlotIndex = CreatorStudioMath.WrapIndex(slotPos + dSlot, OverlayInfos.Length);
            }
            y += 66f;

            int maxOvStyles = Math.Max(1, _host.MaxActiveOverlayStyles);
            string ovLabel = ov.Index == AppearanceDataValidator.DisabledOverlayIndex ? "Off" : $"Style {ov.Index}";
            if (DrawStepperRow("Overlay Style", ovLabel, InnerX, y, InnerW, out int dOvStyle))
            {
                int current = ov.Index == AppearanceDataValidator.DisabledOverlayIndex ? -1 : Math.Min(ov.Index, maxOvStyles - 1);
                int next = CreatorStudioMath.WrapIndex(current + 1 + dOvStyle, maxOvStyles + 1) - 1;
                ov.Index = next < 0 ? AppearanceDataValidator.DisabledOverlayIndex : next;
                ov.ColorType = ov.Index == AppearanceDataValidator.DisabledOverlayIndex ? 0 : slotInfo.ColorType;
                if (ov.Index != AppearanceDataValidator.DisabledOverlayIndex && ov.Opacity <= 0.01f)
                {
                    ov.Opacity = 0.85f;
                }
                _host.ApplyWorkingAppearance();
            }
            y += 66f;

            if (_ui.DrawSliderRow("overlay_opacity", "Overlay Opacity", ov.Opacity, 0f, 1f, false, 20,
                $"{Math.Round(ov.Opacity * 100f)}%", InnerX, y, InnerW, out float nextOpacity))
            {
                ov.Opacity = nextOpacity;
                _host.ApplyWorkingAppearance();
            }
            y += 72f;

            if (slotInfo.ColorType > 0)
            {
                Color[] tintPal = slotInfo.ColorType == 2 ? _makeupPalette : _hairPalette;
                int tintCount = Math.Max(1, tintPal.Length);
                Color ovPreview = ov.ColorId >= 0 && ov.ColorId < tintPal.Length ? tintPal[ov.ColorId] : Color.Gray;

                if (DrawStepperRow("Overlay Tint", $"#{ov.ColorId}", InnerX, y, InnerW, out int dTint, ovPreview))
                {
                    ov.ColorType = slotInfo.ColorType;
                    ov.ColorId = CreatorStudioMath.WrapIndex(ov.ColorId + dTint, tintCount);
                    _host.ApplyWorkingAppearance();
                }
            }
            else
            {
                UiKit.Card(_ui, InnerX, y, InnerW, 56f, new UiCardProps(
                    background: Color.FromArgb(140, 18, 23, 32),
                    borderThickness: 0f));
                _ui.DrawText("Overlay Tint", InnerX + 14f, y + 16f, 0.30f, EvoVUiTheme.TextDisabled, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Not supported for this layer", InnerX + InnerW - 14f, y + 17f, 0.25f, EvoVUiTheme.TextDisabled, Alignment.Right, Font.ChaletLondon);
            }
        }
    }
}
