using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.AI;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.UI.Kit;
using GTA;
using GTA.UI;
using LemonUI.Elements;
using LemonUI.Tools;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    /// <summary>
    /// Lightweight zero-GC LemonUI HUD rendering the isolated Sandbox cash counter, badge,
    /// unified survival status bars (Health, Armor, Hunger, Thirst, Energy) beside the minimap,
    /// BOLO status, context prompts, and optional debug telemetry.
    /// </summary>
    public sealed class SurvivalHud
    {
        private const int MaxOverlayLines = 5;
        private const float RightMarginPx = 24f;
        private const float CashTopOffsetPx = 18f;
        private const float BadgeTopOffsetPx = 64f;
        private const float BoloTopOffsetPx = 96f;
        private const float LeftMarginPx = 24f;
        private const float OverlayTopOffsetPx = 24f;
        private const float OverlayLineSpacingPx = 22f;
        private const float OverlayBackdropWidthPx = 620f;
        private const float OverlayPaddingPx = 10f;

        private const int MinimapStyleDefault = 0;
        private const int MinimapStyleHideBars = 3;
        private const int MinimapReapplyIntervalFrames = 30;

        private static readonly Color BarShellBg = Color.FromArgb(215, 13, 17, 24);
        private static readonly Color BarShellBorder = Color.FromArgb(135, 56, 70, 92);
        private static readonly Color BarTrackBg = Color.FromArgb(225, 24, 31, 44);
        private static readonly Color IconColor = Color.FromArgb(245, 244, 247, 251);
        private static readonly Color IconMutedColor = Color.FromArgb(150, 148, 163, 184);

        private static readonly Color HealthNormalColor = Color.FromArgb(255, 46, 204, 113);
        private static readonly Color HealthWarningColor = Color.FromArgb(255, 245, 158, 11);
        private static readonly Color HealthCriticalColor = Color.FromArgb(255, 239, 68, 68);
        private static readonly Color ArmorFillColor = Color.FromArgb(255, 56, 189, 248);
        private static readonly Color HungerNormalColor = Color.FromArgb(255, 245, 158, 11);
        private static readonly Color ThirstNormalColor = Color.FromArgb(255, 45, 212, 191);
        private static readonly Color EnergyNormalColor = Color.FromArgb(255, 74, 222, 128);
        private static readonly Color NeedWarningColor = Color.FromArgb(255, 250, 204, 21);
        private static readonly Color NeedCriticalColor = Color.FromArgb(255, 239, 68, 68);

        private readonly EvoVUiCanvas _canvas = new EvoVUiCanvas();
        private readonly ScaledText _cashText;
        private readonly ScaledText _sandboxBadgeText;
        private readonly ScaledText _boloStatusText;
        private readonly ScaledText _contextPromptText;
        private readonly ScaledRectangle _overlayBackdrop;
        private readonly ScaledText[] _overlayLines;

        private int _minimapScaleformHandle;
        private bool _nativeBarsHidden;
        private int _lastMinimapApplyFrame = -MinimapReapplyIntervalFrames;

        private BoloPhase _cachedBoloPhase = (BoloPhase)(-1);
        private bool _cachedHasWitness;
        private int _cachedBoloSeconds = -1;
        private bool _cachedBoloMatch;
        private string _cachedBoloLine = string.Empty;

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

            _boloStatusText = new ScaledText(PointF.Empty, string.Empty, 0.30f, Font.ChaletLondon)
            {
                Alignment = Alignment.Right,
                Color = EvoVUiTheme.AccentTeal,
                Outline = true,
                Shadow = true
            };

            _contextPromptText = new ScaledText(PointF.Empty, string.Empty, 0.34f, Font.ChaletLondon)
            {
                Alignment = Alignment.Center,
                Color = EvoVUiTheme.TextPrimary,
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
            IReadOnlyList<LogEntry> recentLogs,
            WitnessStatusSnapshot crimeStatus = null,
            string contextPrompt = null,
            bool suppressStatusBars = false)
        {
            SyncNativeMinimapBars(hideNativeBars: isSandboxActive);

            if (isSandboxActive)
            {
                // Suppress Story Mode cash HUD components every frame while Sandbox is active.
                Hud.HideComponentThisFrame(HudComponent.Cash);
                Hud.HideComponentThisFrame(HudComponent.MpCash);
                Hud.HideComponentThisFrame(HudComponent.CashChange);

                if (Hud.IsVisible && !Screen.IsFadedOut)
                {
                    DrawSandboxTopRightHud(activeProfile, crimeStatus);
                    if (!suppressStatusBars)
                    {
                        DrawSurvivalStatusBars(activeProfile);
                    }

                    DrawContextPrompt(contextPrompt);
                }
            }

            if (config != null && config.ShowDebugOverlay && !Screen.IsFadedOut)
            {
                DrawDebugOverlay(isSandboxActive, activeProfile, diagnostics, recentLogs);
            }
        }

        /// <summary>
        /// Restores the stock GTA V minimap health/armor/special bars (called on Sandbox exit and script abort).
        /// </summary>
        public void RestoreNativeMinimapBars()
        {
            if (!_nativeBarsHidden)
            {
                return;
            }

            if (_minimapScaleformHandle <= 0)
            {
                _minimapScaleformHandle = EvoVNatives.RequestScaleformMovie("minimap");
            }

            if (EvoVNatives.SetMinimapHealthArmorStyle(_minimapScaleformHandle, MinimapStyleDefault))
            {
                _nativeBarsHidden = false;
            }
        }

        private void SyncNativeMinimapBars(bool hideNativeBars)
        {
            if (!hideNativeBars)
            {
                if (_nativeBarsHidden)
                {
                    RestoreNativeMinimapBars();
                }

                return;
            }

            int frame = Game.FrameCount;
            if (_nativeBarsHidden && (frame - _lastMinimapApplyFrame) < MinimapReapplyIntervalFrames)
            {
                return;
            }

            if (_minimapScaleformHandle <= 0)
            {
                _minimapScaleformHandle = EvoVNatives.RequestScaleformMovie("minimap");
            }

            if (EvoVNatives.SetMinimapHealthArmorStyle(_minimapScaleformHandle, MinimapStyleHideBars))
            {
                _nativeBarsHidden = true;
                _lastMinimapApplyFrame = frame;
            }
        }

        private void DrawSurvivalStatusBars(CharacterProfile activeProfile)
        {
            Ped ped = Game.Player?.Character;
            int health = 200;
            int maxHealth = 200;
            int armor = 0;
            if (ped != null && ped.Exists())
            {
                health = ped.Health;
                maxHealth = ped.MaxHealth;
                armor = ped.Armor;
            }
            else if (activeProfile != null)
            {
                health = activeProfile.Health;
                armor = activeProfile.Armor;
            }

            float hunger = activeProfile != null ? activeProfile.Hunger : 100f;
            float thirst = activeProfile != null ? activeProfile.Thirst : 100f;
            float energy = activeProfile != null ? activeProfile.Energy : 100f;

            SurvivalHudSnapshot snap = SurvivalHudSnapshot.FromValues(
                health,
                maxHealth,
                armor,
                hunger,
                thirst,
                energy);

            PointF bottomLeft = SafeZone.BottomLeft;
            SurvivalStatusHudLayout layout = SurvivalStatusHudLayout.Compute(
                bottomLeft.X,
                bottomLeft.Y,
                GameScreen.AspectRatio);

            Color healthColor = snap.HealthNorm <= 0.20f
                ? HealthCriticalColor
                : (snap.HealthNorm <= 0.35f ? HealthWarningColor : HealthNormalColor);
            Color hungerColor = snap.HungerNorm <= 0.20f ? NeedCriticalColor : HungerNormalColor;
            Color thirstColor = snap.ThirstNorm <= 0.20f ? NeedCriticalColor : ThirstNormalColor;
            Color energyColor = snap.EnergyNorm <= 0.15f
                ? NeedCriticalColor
                : (snap.EnergyNorm <= 0.25f ? NeedWarningColor : EnergyNormalColor);

            DrawStatusBar(layout.HealthBar, snap.HealthNorm, healthColor, IconKind.Health, trackHeight: 8f);
            DrawStatusBar(layout.ArmorBar, snap.ArmorNorm, ArmorFillColor, IconKind.Armor, trackHeight: 8f);
            DrawStatusBar(layout.HungerBar, snap.HungerNorm, hungerColor, IconKind.Hunger, trackHeight: 6f);
            DrawStatusBar(layout.ThirstBar, snap.ThirstNorm, thirstColor, IconKind.Thirst, trackHeight: 6f);
            DrawStatusBar(layout.EnergyBar, snap.EnergyNorm, energyColor, IconKind.Energy, trackHeight: 6f);
        }

        private enum IconKind
        {
            Health = 0,
            Armor = 1,
            Hunger = 2,
            Thirst = 3,
            Energy = 4
        }

        private void DrawStatusBar(HudBarRect rect, float normalized, Color fillColor, IconKind icon, float trackHeight)
        {
            UiKit.Card(
                _canvas,
                rect.X,
                rect.Y,
                rect.W,
                rect.H,
                new UiCardProps(background: BarShellBg, borderColor: BarShellBorder, borderThickness: 1f));

            float iconCenterX = rect.X + 13f;
            float iconCenterY = rect.Y + rect.H * 0.5f;
            Color iconTint = (icon == IconKind.Armor && normalized <= 0.001f) ? IconMutedColor : IconColor;
            DrawVectorIcon(icon, iconCenterX, iconCenterY, iconTint);

            float trackX = rect.X + 26f;
            float trackW = rect.W - 34f;
            float trackY = rect.Y + (rect.H - trackHeight) * 0.5f;

            UiKit.ProgressBar(
                _canvas,
                trackX,
                trackY,
                trackW,
                trackHeight,
                normalized,
                fillColor: fillColor,
                trackColor: BarTrackBg);
        }

        private void DrawVectorIcon(IconKind kind, float cx, float cy, Color color)
        {
            switch (kind)
            {
                case IconKind.Health:
                    // Crisp medical cross (+)
                    _canvas.DrawRect(cx - 5f, cy - 1.5f, 10f, 3f, color);
                    _canvas.DrawRect(cx - 1.5f, cy - 5f, 3f, 10f, color);
                    break;

                case IconKind.Armor:
                    // Minimalist shield silhouette
                    _canvas.DrawRect(cx - 4.5f, cy - 5f, 9f, 4.5f, color);
                    _canvas.DrawRect(cx - 3.5f, cy - 0.5f, 7f, 2.5f, color);
                    _canvas.DrawRect(cx - 2f, cy + 2f, 4f, 2f, color);
                    _canvas.DrawRect(cx - 1f, cy + 4f, 2f, 1.5f, color);
                    break;

                case IconKind.Hunger:
                    // Minimalist 3-layer burger (top bun, patty, bottom bun)
                    _canvas.DrawRect(cx - 4f, cy - 4.5f, 8f, 2.5f, color);
                    _canvas.DrawRect(cx - 5f, cy - 1f, 10f, 2f, color);
                    _canvas.DrawRect(cx - 4.5f, cy + 2f, 9f, 2f, color);
                    break;

                case IconKind.Thirst:
                    // Minimalist water droplet
                    _canvas.DrawRect(cx - 1f, cy - 5f, 2f, 2f, color);
                    _canvas.DrawRect(cx - 2.5f, cy - 3f, 5f, 2f, color);
                    _canvas.DrawRect(cx - 3.5f, cy - 1f, 7f, 3.5f, color);
                    _canvas.DrawRect(cx - 2.5f, cy + 2.5f, 5f, 1.8f, color);
                    break;

                case IconKind.Energy:
                    // Minimalist lightning bolt
                    _canvas.DrawRect(cx - 1f, cy - 5f, 4f, 2.5f, color);
                    _canvas.DrawRect(cx - 3f, cy - 2.5f, 6f, 2.5f, color);
                    _canvas.DrawRect(cx - 2f, cy, 4.5f, 2.2f, color);
                    _canvas.DrawRect(cx - 3.5f, cy + 2.2f, 3.5f, 2.5f, color);
                    break;
            }
        }

        private void DrawSandboxTopRightHud(CharacterProfile activeProfile, WitnessStatusSnapshot crimeStatus)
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

            string boloLine = ResolveCachedBoloHudLine(crimeStatus);
            if (!string.IsNullOrEmpty(boloLine))
            {
                if (!string.Equals(_boloStatusText.Text, boloLine, StringComparison.Ordinal))
                {
                    _boloStatusText.Text = boloLine;
                }

                if (crimeStatus.Phase == BoloPhase.HotPursuit)
                {
                    _boloStatusText.Color = Color.FromArgb(255, 255, 110, 110);
                }
                else if (crimeStatus.HasActiveWitness)
                {
                    _boloStatusText.Color = Color.FromArgb(255, 255, 215, 105);
                }
                else if (crimeStatus.CurrentAppearanceMatchesBolo)
                {
                    _boloStatusText.Color = Color.FromArgb(255, 255, 165, 95);
                }
                else
                {
                    _boloStatusText.Color = EvoVUiTheme.AccentTeal;
                }

                _boloStatusText.Position = new PointF(rightX, topRight.Y + BoloTopOffsetPx);
                _boloStatusText.Draw();
            }
        }

        private string ResolveCachedBoloHudLine(WitnessStatusSnapshot crimeStatus)
        {
            if (crimeStatus == null)
            {
                return string.Empty;
            }

            int sec = crimeStatus.HasActiveWitness
                ? Math.Max(0, (int)Math.Ceiling(crimeStatus.WitnessRemainingSeconds))
                : (crimeStatus.Phase == BoloPhase.Investigating
                    ? Math.Max(0, (int)Math.Ceiling(crimeStatus.InvestigationRemainingSeconds))
                    : 0);

            if (crimeStatus.Phase != _cachedBoloPhase ||
                crimeStatus.HasActiveWitness != _cachedHasWitness ||
                sec != _cachedBoloSeconds ||
                crimeStatus.CurrentAppearanceMatchesBolo != _cachedBoloMatch)
            {
                _cachedBoloPhase = crimeStatus.Phase;
                _cachedHasWitness = crimeStatus.HasActiveWitness;
                _cachedBoloSeconds = sec;
                _cachedBoloMatch = crimeStatus.CurrentAppearanceMatchesBolo;
                _cachedBoloLine = HudFormatter.FormatPoliceBoloHudLine(crimeStatus);
            }

            return _cachedBoloLine;
        }

        private void DrawContextPrompt(string contextPrompt)
        {
            if (string.IsNullOrEmpty(contextPrompt))
            {
                return;
            }

            if (!string.Equals(_contextPromptText.Text, contextPrompt, StringComparison.Ordinal))
            {
                _contextPromptText.Text = contextPrompt;
            }

            float screenW = 1080f * Math.Max(1.0f, GameScreen.AspectRatio);
            _contextPromptText.Position = new PointF(screenW * 0.5f, 920f);
            _contextPromptText.Draw();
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
