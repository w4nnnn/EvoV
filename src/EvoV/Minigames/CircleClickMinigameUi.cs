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
    /// Modern circular Circle Click / Lockpick Ring minigame HUD inspired by
    /// Gl1tchStudios' glitch-minigames, rendered natively via <see cref="EvoVUiCanvas"/>
    /// using anti-aliased PNG ring textures and GTA frontend audio.
    /// </summary>
    internal sealed class CircleClickMinigameUi
    {
        private const float RingDiameter = 320f;
        private const long FeedbackDurationMs = 950;
        private const long MissShakeDurationMs = 360;

        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly CircleClickMinigameState _state = new CircleClickMinigameState();
        private readonly string _storageRoot;
        private readonly string _discPath;
        private readonly string _glowPath;
        private readonly string _trackPath;
        private readonly string _needlePath;
        private readonly string _dotPath;

        private string _cachedArcPath = string.Empty;
        private float _cachedArcZoneWidth = -1f;
        private string _title = "BONGKAR KASIR";
        private long _lastTickMs;
        private bool _waitAcceptRelease;
        private string _feedback = string.Empty;
        private bool _feedbackIsError;
        private long _feedbackUntilMs;
        private long _missShakeUntilMs;

        public CircleClickMinigameUi(string storageRoot = null)
        {
            _storageRoot = storageRoot;
            _discPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingDisc);
            _glowPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingGlow);
            _trackPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingTrack);
            _needlePath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingNeedle);
            _dotPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingDot);
        }

        public bool IsActive => _state.Status == MinigameStatus.Active;

        public MinigameStatus Status => _state.Status;

        public bool HasLockpick => _state.HasLockpick;

        public void Open(string title, bool hasLockpick, long nowMs)
        {
            _title = string.IsNullOrWhiteSpace(title) ? "BONGKAR KASIR" : title.Trim().ToUpperInvariant();
            _state.Start(hasLockpick);
            _lastTickMs = nowMs;
            _waitAcceptRelease = true;
            _feedback = string.Empty;
            _feedbackIsError = false;
            _feedbackUntilMs = 0;
            _missShakeUntilMs = 0;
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

            if (_state.Status == MinigameStatus.Active && !_waitAcceptRelease)
            {
                bool trigger =
                    EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Jump)
                    || EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Context)
                    || EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendAccept)
                    || _ui.LeftJustPressed;

                if (trigger)
                {
                    CircleClickHitResult res = _state.TryHit();
                    switch (res)
                    {
                        case CircleClickHitResult.StageHit:
                            MinigameAudio.PlayTumblerLock();
                            _feedback = $"PAS! ({_state.CompletedHits}/{_state.RequiredHits})";
                            _feedbackIsError = false;
                            _feedbackUntilMs = nowMs + FeedbackDurationMs;
                            break;
                        case CircleClickHitResult.Completed:
                            MinigameAudio.PlayUnlockSuccess();
                            _ui.FlushAllTrackedSprites();
                            return _state.Status;
                        case CircleClickHitResult.Miss:
                            MinigameAudio.PlayFailBuzz();
                            _feedback = $"MELESET! ({_state.MistakeCount}/{_state.MaxMistakes})";
                            _feedbackIsError = true;
                            _feedbackUntilMs = nowMs + FeedbackDurationMs;
                            _missShakeUntilMs = nowMs + MissShakeDurationMs;
                            break;
                        case CircleClickHitResult.Failed:
                            MinigameAudio.PlayFailBuzz();
                            _ui.FlushAllTrackedSprites();
                            return _state.Status;
                    }
                }
            }

            bool timedOut = _state.Step(dtMs);
            if (timedOut)
            {
                MinigameAudio.PlayFailBuzz();
                _ui.FlushAllTrackedSprites();
                return _state.Status;
            }

            DrawRingHud(nowMs);
            _ui.FlushStaleSprites();
            return _state.Status;
        }

        private void DrawRingHud(long nowMs)
        {
            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            float baseCx = screenW * 0.5f;
            const float baseCy = 520f;

            bool inSweetSpot = _state.IsCursorInSweetSpot();
            float proximity = _state.GetProximity01();
            float missFlash01 = nowMs < _missShakeUntilMs
                ? (_missShakeUntilMs - nowMs) / (float)MissShakeDurationMs
                : 0f;

            MinigameFeedbackMath.ComputeShakeOffset(
                proximity01: 0f,
                inSweetSpot: false,
                missFlash01: missFlash01,
                nowMs: nowMs,
                out float shakeDx,
                out float shakeDy);

            float cx = baseCx + shakeDx;
            float cy = baseCy + shakeDy;

            // Subtle dark vignette backdrop so the ring pops cleanly over the 3D scene.
            _ui.DrawRect(0f, 0f, screenW, 1080f, Color.FromArgb(65, 8, 12, 9));

            if (Math.Abs(_cachedArcZoneWidth - _state.ZoneWidthDeg) > 0.01f || string.IsNullOrEmpty(_cachedArcPath))
            {
                _cachedArcZoneWidth = _state.ZoneWidthDeg;
                _cachedArcPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.GetArcFileName(_state.ZoneWidthDeg));
            }

            // 1. Dark-glass circular disc backing.
            _ui.DrawTextureRotated(_discPath, cx, cy, RingDiameter, RingDiameter, 0f, Color.FromArgb(215, 16, 20, 17), bypassThrottle: true);

            // 2. Soft pulse halo when needle enters sweet spot or jolts red on miss.
            float pulse = MinigameFeedbackMath.ComputePulseScale(proximity, inSweetSpot, nowMs);
            Color glowColor = missFlash01 > 0.05f
                ? Color.FromArgb((int)(210 * missFlash01), 235, 68, 88)
                : (inSweetSpot
                    ? Color.FromArgb(190, 124, 232, 117)
                    : Color.FromArgb((int)(55 + 75 * proximity), 255, 75, 136));
            float glowSize = RingDiameter * pulse;
            _ui.DrawTextureRotated(_glowPath, cx, cy, glowSize, glowSize, 0f, glowColor, bypassThrottle: true);

            // 3. Outer circular ring track.
            _ui.DrawTextureRotated(_trackPath, cx, cy, RingDiameter, RingDiameter, 0f, Color.FromArgb(220, 42, 54, 46), bypassThrottle: true);

            // 4. Sweet-spot arc rotated to ZoneCenterDeg.
            Color arcColor = inSweetSpot
                ? UiColors.Success
                : (_state.HasLockpick ? Color.FromArgb(240, 45, 212, 191) : UiColors.Accent);
            _ui.DrawTextureRotated(_cachedArcPath, cx, cy, RingDiameter, RingDiameter, _state.ZoneCenterDeg, arcColor, bypassThrottle: true);

            // 5. Sweeping radial needle rotated to CursorAngleDeg.
            Color needleColor = inSweetSpot ? Color.White : Color.FromArgb(255, 245, 248, 245);
            _ui.DrawTextureRotated(_needlePath, cx, cy, RingDiameter, RingDiameter, _state.CursorAngleDeg, needleColor, bypassThrottle: true);

            // Center title, mode badge & countdown readout with vivid high-contrast colors.
            string modeLabel = _state.HasLockpick ? "LOCKPICK" : "PAKSA KASIR";
            Color modeColor = _state.HasLockpick
                ? Color.FromArgb(255, 64, 245, 224)
                : Color.FromArgb(255, 255, 92, 152);
            _ui.DrawText(modeLabel, cx, cy - 58f, 0.27f, modeColor, Alignment.Center, Font.ChaletLondon);

            string stageText = $"{_state.CompletedHits}/{_state.RequiredHits}";
            Color stageColor = inSweetSpot
                ? Color.FromArgb(255, 110, 255, 120)
                : Color.FromArgb(255, 255, 255, 255);
            _ui.DrawText(stageText, cx, cy - 32f, 0.78f, stageColor, Alignment.Center, Font.ChaletComprimeCologne);

            float secsLeft = _state.TimeRemainingMs / 1000f;
            string timerStr = string.Format(CultureInfo.InvariantCulture, "{0:0.0}s", secsLeft);
            Color timerColor = secsLeft <= 5f
                ? Color.FromArgb(255, 255, 96, 96)
                : Color.FromArgb(255, 255, 224, 102);
            _ui.DrawText(timerStr, cx, cy + 34f, 0.32f, timerColor, Alignment.Center, Font.ChaletLondon);

            // Stage progress dots below the ring.
            float dotsY = cy + RingDiameter * 0.5f + 22f;
            const float dotSize = 14f;
            const float dotGap = 12f;
            float totalDotsW = _state.RequiredHits * dotSize + (_state.RequiredHits - 1) * dotGap;
            float startDotX = cx - totalDotsW * 0.5f + dotSize * 0.5f;
            for (int i = 0; i < _state.RequiredHits; i++)
            {
                bool done = i < _state.CompletedHits;
                Color dotCol = done ? UiColors.Success : Color.FromArgb(170, 68, 89, 73);
                _ui.DrawTextureRotated(_dotPath, startDotX + i * (dotSize + dotGap), dotsY, dotSize, dotSize, 0f, dotCol, bypassThrottle: true);
            }

            // Header title above ring.
            _ui.DrawText(_title, cx, cy - RingDiameter * 0.5f - 38f, 0.34f, UiColors.Text, Alignment.Center, Font.ChaletComprimeCologne);

            // Feedback or control prompt below dots.
            float hintY = dotsY + 22f;
            if (!string.IsNullOrEmpty(_feedback) && nowMs <= _feedbackUntilMs)
            {
                _ui.DrawText(
                    _feedback,
                    cx,
                    hintY,
                    0.30f,
                    _feedbackIsError ? UiColors.Warning : UiColors.Success,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
            else
            {
                _ui.DrawText(
                    "[SPACE / E / KLIK] Kunci di Zona  •  [ESC] Batal",
                    cx,
                    hintY,
                    0.26f,
                    UiColors.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
        }
    }
}
