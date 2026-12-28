using System;
using System.Drawing;
using System.Globalization;
using EvoV.GameBridge;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Minigames
{
    /// <summary>
    /// Modern circular Tension Ring minigame HUD rendered natively via <see cref="EvoVUiCanvas"/>
    /// using anti-aliased PNG ring textures, vivid high-contrast center typography, a live
    /// line-tension gauge, and GTA frontend audio cues.
    /// </summary>
    internal sealed class TensionRingMinigameUi
    {
        private const float RingDiameter = 180f;
        private const float BarWidth = 252f;
        private const float BarHeight = 10f;
        private const float BarGap = 12f;

        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly TensionRingMinigameState _state = new TensionRingMinigameState();
        private readonly string _storageRoot;
        private readonly string _discPath;
        private readonly string _glowPath;
        private readonly string _trackPath;
        private readonly string _needlePath;

        private string _cachedArcPath = string.Empty;
        private float _cachedArcZoneWidth = -1f;
        private bool _isIllegalAccent;
        private long _lastTickMs;
        private bool _waitAcceptRelease;

        public TensionRingMinigameUi(string storageRoot = null)
        {
            _storageRoot = storageRoot;
            _discPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingDisc);
            _glowPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingGlow);
            _trackPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingTrack);
            _needlePath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingNeedle);
        }

        public bool IsActive => _state.Status == MinigameStatus.Active;

        public MinigameStatus Status => _state.Status;

        public float CatchProgress01 => _state.CatchProgress01;

        public float LineTension01 => _state.LineTension01;

        public void Open(
            string title,
            string subtitle,
            float difficulty01,
            float? zoneWidthDeg,
            long timeLimitMs,
            bool isIllegalAccent,
            long nowMs,
            TensionRingModifiers? modifiers = null)
        {
            _isIllegalAccent = isIllegalAccent;
            _state.Start(difficulty01, zoneWidthDeg, timeLimitMs, modifiers: modifiers);
            _lastTickMs = nowMs;
            _waitAcceptRelease = true;
            _ui.ResetInputState();
        }

        public void Cancel()
        {
            _state.Cancel();
            _ui.ResetInputState();
        }

        public MinigameStatus UpdateAndDraw(long nowMs)
        {
            if (_state.Status != MinigameStatus.Active)
            {
                return _state.Status;
            }

            long dtMs = _lastTickMs > 0 && nowMs >= _lastTickMs ? Math.Min(100, nowMs - _lastTickMs) : 16;
            _lastTickMs = nowMs;

            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: false);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate)
                || EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendCancel))
            {
                _state.Cancel();
                _ui.FlushAllTrackedSprites();
                return _state.Status;
            }

            bool reelHeld = !_waitAcceptRelease && (
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.Jump)
                || EvoVNatives.IsDisabledControlPressed(0, (int)Control.Context)
                || EvoVNatives.IsDisabledControlPressed(0, (int)Control.Attack)
                || EvoVNatives.IsDisabledControlPressed(0, (int)Control.FrontendAccept));

            TensionRingStepEvents events = _state.Step(dtMs, reelHeld);
            if (events.Completed)
            {
                MinigameAudio.PlayUnlockSuccess();
                _ui.FlushAllTrackedSprites();
                return _state.Status;
            }

            if (events.LineSnapped || events.TimedOut)
            {
                MinigameAudio.PlayFailBuzz();
                _ui.FlushAllTrackedSprites();
                return _state.Status;
            }

            if (events.ThrashStarted)
            {
                MinigameAudio.PlayTumblerLock();
            }
            else if (events.EnteredZone)
            {
                MinigameAudio.PlaySweetSpotTick();
            }
            else if (events.TensionWarningTick)
            {
                MinigameAudio.PlayDialClick();
            }

            DrawRingHud(nowMs);
            _ui.FlushStaleSprites();
            return _state.Status;
        }

        private void DrawRingHud(long nowMs)
        {
            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            float baseCx = screenW * 0.5f;
            const float baseCy = 838f;

            bool inZone = _state.IsNeedleInZone();
            bool isThrashing = _state.IsThrashing;
            float progress = Math.Max(0f, Math.Min(1f, _state.CatchProgress01));
            float tension = Math.Max(0f, Math.Min(1f, _state.LineTension01));
            float dangerFlash01 = tension >= TensionRingMinigameState.TensionWarningThreshold
                ? (tension - TensionRingMinigameState.TensionWarningThreshold) / (1f - TensionRingMinigameState.TensionWarningThreshold)
                : 0f;
            float thrashPulse01 = isThrashing ? (0.5f + 0.5f * (float)Math.Sin(nowMs * 0.022)) : 0f;

            MinigameFeedbackMath.ComputeShakeOffset(
                proximity01: 0f,
                inSweetSpot: false,
                missFlash01: Math.Max(dangerFlash01 * 0.85f, isThrashing ? 0.45f : 0f),
                nowMs: nowMs,
                out float shakeDx,
                out float shakeDy);

            float cx = baseCx + shakeDx;
            float cy = baseCy + shakeDy;

            if (Math.Abs(_cachedArcZoneWidth - _state.ZoneWidthDeg) > 0.01f || string.IsNullOrEmpty(_cachedArcPath))
            {
                _cachedArcZoneWidth = _state.ZoneWidthDeg;
                _cachedArcPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.GetArcFileName(_state.ZoneWidthDeg));
            }

            // 1. Matcha Noir dark-glass circular disc backing (World-First: no fullscreen dim).
            _ui.DrawTextureRotated(_discPath, cx, cy, RingDiameter, RingDiameter, 0f, Color.FromArgb(215, 16, 20, 17), bypassThrottle: true);

            // 2. Pulse halo (Hot Pink/Red surge during Thrash, red on critical tension, Matcha green in zone).
            float pulse = MinigameFeedbackMath.ComputePulseScale(_state.GetProximity01(), inZone, nowMs);
            Color glowColor;
            if (isThrashing)
            {
                glowColor = Color.FromArgb((int)(150 + 95 * thrashPulse01), 255, 62, 118);
            }
            else if (dangerFlash01 > 0.1f)
            {
                glowColor = Color.FromArgb((int)(145 + 95 * dangerFlash01), 245, 68, 86);
            }
            else if (inZone)
            {
                glowColor = Color.FromArgb(190, 124, 232, 117);
            }
            else
            {
                glowColor = _isIllegalAccent
                    ? Color.FromArgb(100, 255, 75, 136)
                    : Color.FromArgb(95, 103, 156, 63);
            }

            float glowSize = RingDiameter * pulse;
            _ui.DrawTextureRotated(_glowPath, cx, cy, glowSize, glowSize, 0f, glowColor, bypassThrottle: true);

            // 3. Outer circular ring track.
            _ui.DrawTextureRotated(_trackPath, cx, cy, RingDiameter, RingDiameter, 0f, Color.FromArgb(220, 42, 54, 46), bypassThrottle: true);

            // 4. Moving target zone arc.
            Color arcColor = isThrashing
                ? Color.FromArgb((int)(190 + 65 * thrashPulse01), 255, 68, 122)
                : (inZone ? UiColors.Success : (_isIllegalAccent ? UiColors.Accent : UiColors.Matcha));
            _ui.DrawTextureRotated(_cachedArcPath, cx, cy, RingDiameter, RingDiameter, _state.ZoneCenterDeg, arcColor, bypassThrottle: true);

            // 5. Player reel needle.
            Color needleColor = (isThrashing || dangerFlash01 > 0.25f)
                ? Color.FromArgb(255, 255, 108, 108)
                : (inZone ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(255, 255, 232, 132));
            _ui.DrawTextureRotated(_needlePath, cx, cy, RingDiameter, RingDiameter, _state.NeedleAngleDeg, needleColor, bypassThrottle: true);

            // Minimalist center timer inside ring (+ crisp "LEPAS!" cue during Red Surge / Thrash).
            float secsLeft = _state.TimeRemainingMs / 1000f;
            string timerStr = string.Format(CultureInfo.InvariantCulture, "{0:0.0}s", secsLeft);
            Color timerColor = isThrashing || secsLeft <= 5f || dangerFlash01 > 0.15f
                ? Color.FromArgb(255, 255, 96, 116)
                : (inZone ? UiColors.Success : UiColors.TextSecondary);
            float timerY = isThrashing ? (cy - 24f) : (cy - 16f);
            _ui.DrawTextCenteredY(timerStr, cx, timerY, 32f, 0.32f, timerColor, Alignment.Center, Font.ChaletLondon);
            if (isThrashing)
            {
                _ui.DrawTextCenteredY(
                    "LEPAS!",
                    cx,
                    cy + 6f,
                    22f,
                    0.24f,
                    Color.FromArgb((int)(195 + 60 * thrashPulse01), 255, 78, 132),
                    Alignment.Center,
                    Font.ChaletComprimeCologne);
            }

            float barX = cx - BarWidth * 0.5f;

            // Bar 1: Catch Progress (left -> right) with compact micro-label on left.
            float progressBarY = cy + RingDiameter * 0.5f + 20f;
            _ui.DrawTextCenteredY(
                "PROGRES",
                barX - 10f,
                progressBarY - 2f,
                BarHeight + 4f,
                0.20f,
                inZone ? UiColors.Success : UiColors.TextSecondary,
                Alignment.Right,
                Font.ChaletLondon);

            UiKit.Card(
                _ui,
                barX - 2f,
                progressBarY - 2f,
                BarWidth + 4f,
                BarHeight + 4f,
                new UiCardProps(
                    background: UiColors.BgSolid,
                    borderColor: inZone ? UiColors.Matcha : UiColors.OutlineVariant,
                    borderThickness: 1f));
            UiKit.ProgressBar(
                _ui,
                barX,
                progressBarY,
                BarWidth,
                BarHeight,
                progress,
                fillColor: inZone ? UiColors.Success : UiColors.Matcha,
                trackColor: UiColors.SurfaceElevated);

            // Bar 2: Line Tension (symmetrical center -> outward left & right).
            float tensionBarY = progressBarY + BarHeight + BarGap;
            bool highTension = tension >= TensionRingMinigameState.TensionWarningThreshold;
            _ui.DrawTextCenteredY(
                "TENSI",
                barX - 10f,
                tensionBarY - 2f,
                BarHeight + 4f,
                0.20f,
                highTension ? Color.FromArgb(255, 255, 108, 114) : UiColors.TextSecondary,
                Alignment.Right,
                Font.ChaletLondon);

            UiKit.Card(
                _ui,
                barX - 2f,
                tensionBarY - 2f,
                BarWidth + 4f,
                BarHeight + 4f,
                new UiCardProps(
                    background: UiColors.BgSolid,
                    borderColor: highTension ? Color.FromArgb(255, 245, 74, 88) : UiColors.OutlineVariant,
                    borderThickness: 1f));
            _ui.DrawRect(barX, tensionBarY, BarWidth, BarHeight, UiColors.SurfaceElevated);

            Color tensionFill = highTension
                ? Color.FromArgb(255, 245, 74, 88)
                : (tension >= 0.45f ? Color.FromArgb(255, 250, 198, 72) : UiColors.Success);

            float halfBarW = BarWidth * 0.5f;
            float halfTensionW = halfBarW * tension;
            if (halfTensionW > 0.5f)
            {
                _ui.DrawRect(cx - halfTensionW, tensionBarY, halfTensionW * 2f, BarHeight, tensionFill);
            }

            // Symmetrical warning threshold markers on left & right + subtle center origin tick.
            float warnOffset = halfBarW * TensionRingMinigameState.TensionWarningThreshold;
            Color warnTickCol = Color.FromArgb(210, 255, 110, 120);
            _ui.DrawRect(cx - warnOffset - 1f, tensionBarY - 2f, 2f, BarHeight + 4f, warnTickCol);
            _ui.DrawRect(cx + warnOffset - 1f, tensionBarY - 2f, 2f, BarHeight + 4f, warnTickCol);
            _ui.DrawRect(cx - 1f, tensionBarY - 1f, 2f, BarHeight + 2f, Color.FromArgb(200, 232, 238, 232));
        }
    }
}
