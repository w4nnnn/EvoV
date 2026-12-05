using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.Core;
using EvoV.Diagnostics;
using GTA;
using GTA.UI;
using LemonUI.Elements;
using LemonUI.Tools;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    /// <summary>
    /// Lightweight LemonUI HUD rendering the isolated Sandbox cash counter, badge, and optional debug telemetry.
    /// </summary>
    public sealed class SurvivalHud
    {
        private const int MaxOverlayLines = 5;
        private const float RightMarginPx = 24f;
        private const float CashTopOffsetPx = 18f;
        private const float BadgeTopOffsetPx = 64f;
        private const float LeftMarginPx = 24f;
        private const float OverlayTopOffsetPx = 24f;
        private const float OverlayLineSpacingPx = 22f;
        private const float OverlayBackdropWidthPx = 620f;
        private const float OverlayPaddingPx = 10f;

        private readonly ScaledText _cashText;
        private readonly ScaledText _sandboxBadgeText;
        private readonly ScaledRectangle _overlayBackdrop;
        private readonly ScaledText[] _overlayLines;

        public SurvivalHud()
        {
            _cashText = new ScaledText(PointF.Empty, "$0", 0.65f, Font.Pricedown)
            {
                Alignment = Alignment.Right,
                Color = Color.FromArgb(255, 114, 204, 114),
                Outline = true,
                Shadow = true
            };

            _sandboxBadgeText = new ScaledText(PointF.Empty, "[EVOV SANDBOX]", 0.36f, Font.ChaletComprimeCologne)
            {
                Alignment = Alignment.Right,
                Color = Color.FromArgb(235, 240, 210, 120),
                Outline = true,
                Shadow = true
            };

            _overlayBackdrop = new ScaledRectangle(PointF.Empty, SizeF.Empty)
            {
                Color = Color.FromArgb(140, 10, 14, 20)
            };

            _overlayLines = new ScaledText[MaxOverlayLines];
            for (int i = 0; i < MaxOverlayLines; i++)
            {
                _overlayLines[i] = new ScaledText(PointF.Empty, string.Empty, 0.32f, Font.ChaletLondon)
                {
                    Alignment = Alignment.Left,
                    Color = Color.FromArgb(245, 235, 240, 245),
                    Outline = true,
                    Shadow = true
                };
            }
        }

        public void Draw(
            bool isSandboxActive,
            CharacterProfile activeProfile,
            EvoVConfig config,
            IReadOnlyList<ModuleDiagnostics> diagnostics,
            IReadOnlyList<LogEntry> recentLogs)
        {
            if (isSandboxActive)
            {
                // Suppress Story Mode cash HUD components every frame while Sandbox is active.
                Hud.HideComponentThisFrame(HudComponent.Cash);
                Hud.HideComponentThisFrame(HudComponent.MpCash);
                Hud.HideComponentThisFrame(HudComponent.CashChange);

                if (Hud.IsVisible && !Screen.IsFadedOut)
                {
                    DrawSandboxTopRightHud(activeProfile);
                }
            }

            if (config != null && config.ShowDebugOverlay && !Screen.IsFadedOut)
            {
                DrawDebugOverlay(isSandboxActive, activeProfile, diagnostics, recentLogs);
            }
        }

        private void DrawSandboxTopRightHud(CharacterProfile activeProfile)
        {
            PointF topRight = SafeZone.TopRight;
            float rightX = topRight.X - RightMarginPx;

            string cashFormatted = HudFormatter.FormatCash(activeProfile != null ? activeProfile.Cash : 0);
            if (!string.Equals(_cashText.Text, cashFormatted, StringComparison.Ordinal))
            {
                _cashText.Text = cashFormatted;
            }

            _cashText.Position = new PointF(rightX, topRight.Y + CashTopOffsetPx);
            _cashText.Draw();

            string badgeText = HudFormatter.FormatSandboxBadge(true);
            if (!string.Equals(_sandboxBadgeText.Text, badgeText, StringComparison.Ordinal))
            {
                _sandboxBadgeText.Text = badgeText;
            }

            _sandboxBadgeText.Position = new PointF(rightX, topRight.Y + BadgeTopOffsetPx);
            _sandboxBadgeText.Draw();
        }

        private void DrawDebugOverlay(
            bool isSandboxActive,
            CharacterProfile activeProfile,
            IReadOnlyList<ModuleDiagnostics> diagnostics,
            IReadOnlyList<LogEntry> recentLogs)
        {
            Ped ped = Game.Player?.Character;
            int pedHandle = 0;
            int modelHash = 0;
            if (ped != null && ped.Exists())
            {
                pedHandle = ped.Handle;
                modelHash = ped.Model.Hash;
            }

            IReadOnlyList<string> lines = HudFormatter.FormatDebugOverlayLines(
                isSandboxActive,
                activeProfile,
                pedHandle,
                modelHash,
                diagnostics,
                recentLogs);

            int drawCount = Math.Min(lines.Count, MaxOverlayLines);
            if (drawCount <= 0)
            {
                return;
            }

            PointF topLeft = SafeZone.TopLeft;
            float x = topLeft.X + LeftMarginPx;
            float y = topLeft.Y + OverlayTopOffsetPx;

            _overlayBackdrop.Position = new PointF(x - OverlayPaddingPx, y - 6f);
            _overlayBackdrop.Size = new SizeF(OverlayBackdropWidthPx, drawCount * OverlayLineSpacingPx + 12f);
            _overlayBackdrop.Draw();

            for (int i = 0; i < drawCount; i++)
            {
                ScaledText lineText = _overlayLines[i];
                string content = lines[i] ?? string.Empty;
                if (!string.Equals(lineText.Text, content, StringComparison.Ordinal))
                {
                    lineText.Text = content;
                }

                lineText.Color = content.StartsWith("[ERR]", StringComparison.Ordinal)
                    ? Color.FromArgb(255, 255, 115, 115)
                    : content.StartsWith("[WRN]", StringComparison.Ordinal)
                        ? Color.FromArgb(255, 255, 220, 120)
                        : Color.FromArgb(245, 235, 240, 245);

                lineText.Position = new PointF(x, y + i * OverlayLineSpacingPx);
                lineText.Draw();
            }
        }
    }
}
