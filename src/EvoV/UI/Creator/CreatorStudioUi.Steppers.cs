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
        private bool DrawWideStepperCard(string title, string value, float x, float y, float w, out int delta)
        {
            delta = 0;
            bool rowHover = _ui.Hit(x, y, w, 82f);
            UiKit.Card(_ui, x, y, w, 82f, new UiCardProps(
                background: rowHover ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard,
                borderThickness: 0f));
            _ui.DrawText(title, x + 14f, y + 10f, 0.25f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            float btnW = 34f;
            float btnH = 34f;
            float btnY = y + 36f;
            float leftBtnX = x + 12f;
            float rightBtnX = x + w - 12f - btnW;

            if (_ui.DrawCompactButton("<", leftBtnX, btnY, btnW, btnH, true))
            {
                delta = -1;
            }

            _ui.DrawText(value, x + w * 0.5f, btnY + 4f, 0.29f, EvoVUiTheme.AccentTeal, Alignment.Center, Font.ChaletLondon);

            if (_ui.DrawCompactButton(">", rightBtnX, btnY, btnW, btnH, true))
            {
                delta = 1;
            }

            return delta != 0;
        }

        private bool DrawStepperRow(string label, string value, float x, float y, float w, out int delta, Color? swatchColor = null)
        {
            delta = 0;
            bool rowHover = _ui.Hit(x, y, w, 58f);
            UiKit.Card(_ui, x, y, w, 58f, new UiCardProps(
                background: rowHover ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard,
                borderThickness: 0f));
            _ui.DrawText(label, x + 12f, y + 17f, 0.31f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);

            float btnW = 34f;
            float btnH = 34f;
            float btnY = y + 12f;
            float rightBtnX = x + w - 10f - btnW;
            float leftBtnX = rightBtnX - 134f;

            if (swatchColor.HasValue && swatchColor.Value.A > 0)
            {
                _ui.DrawRect(leftBtnX - 28f, btnY + 7f, 20f, 20f, swatchColor.Value);
            }

            if (_ui.DrawCompactButton("<", leftBtnX, btnY, btnW, btnH, true))
            {
                delta = -1;
            }

            float valCenterX = leftBtnX + btnW + (rightBtnX - (leftBtnX + btnW)) * 0.5f;
            _ui.DrawText(value, valCenterX, y + 17f, 0.29f, EvoVUiTheme.AccentTeal, Alignment.Center, Font.ChaletLondon);

            if (_ui.DrawCompactButton(">", rightBtnX, btnY, btnW, btnH, true))
            {
                delta = 1;
            }

            return delta != 0;
        }

        private bool DrawMiniStepper(string label, string value, float x, float y, float w, out int delta)
        {
            delta = 0;
            UiKit.Card(_ui, x, y, w, 68f, new UiCardProps(
                background: EvoVUiTheme.BgHeader,
                borderThickness: 0f));
            _ui.DrawText(label, x + 10f, y + 6f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            float btnW = 30f;
            float btnH = 30f;
            float by = y + 30f;
            float leftX = x + 8f;
            float rightX = x + w - 8f - btnW;

            if (_ui.DrawCompactButton("<", leftX, by, btnW, btnH, true))
            {
                delta = -1;
            }

            _ui.DrawText(value, x + w * 0.5f, by + 3f, 0.27f, EvoVUiTheme.TextPrimary, Alignment.Center, Font.ChaletLondon);

            if (_ui.DrawCompactButton(">", rightX, by, btnW, btnH, true))
            {
                delta = 1;
            }

            return delta != 0;
        }

        private static string FormatSignedMorph(float val)
        {
            if (Math.Abs(val) < 0.005f)
            {
                return "0.00";
            }

            return val > 0.01f
                ? "+" + val.ToString("0.00", CultureInfo.InvariantCulture)
                : val.ToString("0.00", CultureInfo.InvariantCulture);
        }
    }
}
