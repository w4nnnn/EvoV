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
        private void DrawHeader()
        {
            _ui.DrawText("EVOV STUDIO", InnerX, PanelY + 18f, 0.56f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletComprimeCologne);

            string badge = _host.IsEditMode ? "EDIT APPEARANCE" : "NEW CHARACTER";
            float badgeW = 148f;
            float badgeX = PanelX + PanelW - Pad - badgeW;
            UiKit.Badge(
                _ui,
                badgeX,
                PanelY + 22f,
                badgeW,
                28f,
                badge,
                new UiBadgeProps(
                    background: EvoVUiTheme.AccentTealDim,
                    textColor: EvoVUiTheme.AccentTeal,
                    textScale: 0.25f));

            // Compact header action pills: Male | Female | Randomize | Lepas Baju
            float pillY = PanelY + 76f;
            float pillH = 38f;
            float gap = 6f;
            float genderW = 90f;
            float randomW = 108f;
            float undressW = InnerW - genderW * 2f - randomW - gap * 3f;

            bool isMale = _host.WorkingGender == CharacterGender.Male;
            float x = InnerX;

            if (_ui.DrawPillButton("Male", x, pillY, genderW, pillH, isMale))
            {
                if (!isMale)
                {
                    _host.SetGender(CharacterGender.Male);
                }
            }

            x += genderW + gap;
            if (_ui.DrawPillButton("Female", x, pillY, genderW, pillH, !isMale))
            {
                if (isMale)
                {
                    _host.SetGender(CharacterGender.Female);
                }
            }

            x += genderW + gap;
            if (_ui.DrawActionButton("Randomize", x, pillY, randomW, pillH, EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary))
            {
                _host.RandomizeAppearance();
            }

            x += randomW + gap;
            if (_ui.DrawPillButton("Lepas Baju", x, pillY, undressW, pillH, _host.IsUndressPreviewActive))
            {
                _host.ToggleUndressPreview();
            }
        }

        private void DrawTabs()
        {
            float tabY = PanelY + 132f;
            float tabH = 44f;
            float tabW = PanelW / TabLabels.Length;

            _ui.DrawRect(PanelX, tabY, PanelW, tabH, Color.FromArgb(240, 15, 20, 29));
            UiKit.Divider(_ui, PanelX, tabY + tabH - 1f, PanelW, 1f, EvoVUiTheme.BorderSubtle);

            for (int i = 0; i < TabLabels.Length; i++)
            {
                float x = PanelX + i * tabW;
                bool active = (int)_activeTab == i;
                bool hovered = _ui.Hit(x, tabY, tabW, tabH);

                if (active)
                {
                    _ui.DrawRect(x, tabY, tabW, tabH, Color.FromArgb(40, 45, 212, 191));
                    _ui.DrawRect(x + 8f, tabY + tabH - 3f, tabW - 16f, 3f, EvoVUiTheme.AccentTeal);
                }
                else if (hovered)
                {
                    _ui.DrawRect(x, tabY, tabW, tabH, Color.FromArgb(90, 35, 45, 62));
                }

                Color labelColor = active
                    ? EvoVUiTheme.TextPrimary
                    : (hovered ? Color.FromArgb(255, 205, 218, 232) : EvoVUiTheme.TextMuted);
                _ui.DrawText(TabLabels[i], x + tabW * 0.5f, tabY + 10f, 0.30f, labelColor, Alignment.Center, Font.ChaletLondon);

                if (hovered && _ui.LeftJustPressed)
                {
                    SwitchTab((StudioTab)i);
                }
            }
        }

        private void DrawFooterButtons()
        {
            float y = PanelY + PanelH - 64f;
            float cancelW = 132f;
            float confirmW = InnerW - cancelW - 12f;

            if (_ui.DrawActionButton("Cancel", InnerX, y, cancelW, 44f, EvoVUiTheme.AccentCancel, EvoVUiTheme.AccentCancelHover, EvoVUiTheme.TextPrimary))
            {
                _host.CancelCreator();
                return;
            }

            string confirmLabel = _host.IsEditMode ? "Save Changes" : "Save & Spawn";
            if (_ui.DrawActionButton(confirmLabel, InnerX + cancelW + 12f, y, confirmW, 44f, EvoVUiTheme.AccentConfirm, EvoVUiTheme.AccentConfirmHover, Color.FromArgb(255, 10, 20, 18)))
            {
                _host.ConfirmCreator();
            }
        }

        private void DrawCameraBar(float x, float y, float w, float h)
        {
            UiKit.Card(
                _ui,
                x,
                y,
                w,
                h,
                new UiCardProps(
                    background: EvoVUiTheme.BgPanel,
                    borderThickness: 0f,
                    topAccentColor: EvoVUiTheme.AccentTeal,
                    topAccentHeight: 2f));

            float btnW = 104f;
            float gap = 8f;
            float bx = x + 12f;
            float by = y + 8f;
            float bh = h - 16f;

            bool isFull = _camera.FocusMode == CreatorCameraFocus.FullBody;
            if (_ui.DrawPillButton("Full Body", bx, by, btnW, bh, isFull))
            {
                _camera.SetFocusMode(CreatorCameraFocus.FullBody);
            }

            bx += btnW + gap;
            if (_ui.DrawPillButton("Face", bx, by, btnW, bh, !isFull))
            {
                _camera.SetFocusMode(CreatorCameraFocus.Face);
            }

            bx += btnW + gap;
            if (_ui.DrawActionButton("<< -30°", bx, by, 108f, bh, EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary))
            {
                _camera.RotateYaw(-30f);
            }

            bx += 108f + gap;
            if (_ui.DrawActionButton("+30° >>", bx, by, 108f, bh, EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary))
            {
                _camera.RotateYaw(30f);
            }

            _ui.DrawText("Drag outside panel to orbit 360°", x + w * 0.5f, y - 28f, 0.26f, Color.FromArgb(215, 226, 232, 240), Alignment.Center, Font.ChaletLondon);
        }

        private static void ComputeCameraBarBounds(float screenW, out float x, out float y, out float w, out float h)
        {
            float openLeft = PanelX + PanelW + 24f;
            w = 472f;
            h = 50f;
            x = Math.Max(openLeft, openLeft + (screenW - openLeft - w) * 0.5f);
            y = 986f;
        }
    }
}
