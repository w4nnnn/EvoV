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
    /// Modern circular Safe Dial Ring minigame HUD (replacing the legacy flat box
    /// <c>SafeCrackUi</c>). Renders anti-aliased PNG ring, ticks, rotating dial knob,
    /// needle, proximity halo pulse/shake feedback, pin dots, and GTA frontend audio.
    /// Controls: A/D (or Left/Right) to turn dial, Shift for fine control, Space/E to
    /// lock pin, ESC to cancel.
    /// </summary>
    internal sealed class SafeDialMinigameUi
    {
        private const float DialDiameter = 344f;
        private const long FeedbackDurationMs = 1300;
        private const long MissShakeDurationMs = 420;

        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly SafeDialMinigameState _state = new SafeDialMinigameState();
        private readonly string _storageRoot;
        private readonly string _discPath;
        private readonly string _glowPath;
        private readonly string _trackPath;
        private readonly string _ticksPath;
        private readonly string _knobPath;
        private readonly string _needlePath;
        private readonly string _dotPath;

        private string _title = "BOBOL BRANKAS";
        private long _lastTickMs;
        private bool _waitAcceptRelease;
        private string _feedback = string.Empty;
        private bool _feedbackIsError;
        private long _feedbackUntilMs;
        private long _missShakeUntilMs;

        public SafeDialMinigameUi(string storageRoot = null)
        {
            _storageRoot = storageRoot;
            _discPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingDisc);
            _glowPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingGlow);
            _trackPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingTrack);
            _ticksPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingTicks);
            _knobPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingKnob);
            _needlePath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingNeedle);
            _dotPath = MinigameAssets.ResolveAssetPath(_storageRoot, MinigameAssets.RingDot);
        }

        public bool IsActive => _state.Status == MinigameStatus.Active;

        public MinigameStatus Status => _state.Status;

        public void Open(string title, int pinCount, long nowMs)
        {
            _title = string.IsNullOrWhiteSpace(title) ? "BOBOL BRANKAS" : title.Trim().ToUpperInvariant();
            _state.Start(pinCount);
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

            float moveX = EvoVNatives.GetDisabledControlNormal(0, (int)Control.MoveLeftRight);
            bool fineControl = EvoVNatives.IsDisabledControlPressed(0, (int)Control.Sprint);
            SafeDialStepEvents events = _state.Step(dtMs, moveX, fineControl);

            if (events.TimedOut)
            {
                MinigameAudio.PlayFailBuzz();
                _ui.FlushAllTrackedSprites();
                return _state.Status;
            }

            if (events.EnteredSweetSpot)
            {
                MinigameAudio.PlaySweetSpotTick();
            }
            else if (events.DialClicked)
            {
                MinigameAudio.PlayDialClick();
            }

            if (_state.Status == MinigameStatus.Active && !_waitAcceptRelease)
            {
                bool tryLock =
                    EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Jump)
                    || EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Context)
                    || EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendAccept);

                if (tryLock)
                {
                    SafeDialLockResult res = _state.TryLockCurrentPin();
                    switch (res)
                    {
                        case SafeDialLockResult.PinUnlocked:
                            MinigameAudio.PlayTumblerLock();
                            _feedback = $"KLIK! Pin {_state.CurrentPinIndex} terbuka.";
                            _feedbackIsError = false;
                            _feedbackUntilMs = nowMs + FeedbackDurationMs;
                            break;
                        case SafeDialLockResult.SafeUnlocked:
                            MinigameAudio.PlayUnlockSuccess();
                            _ui.FlushAllTrackedSprites();
                            return _state.Status;
                        case SafeDialLockResult.Miss:
                            MinigameAudio.PlayFailBuzz();
                            if (_state.Status == MinigameStatus.Failed)
                            {
                                _ui.FlushAllTrackedSprites();
                                return _state.Status;
                            }

                            _feedback = $"Meleset! -4s ({_state.MissCount}/{_state.MaxMisses})";
                            _feedbackIsError = true;
                            _feedbackUntilMs = nowMs + FeedbackDurationMs;
                            _missShakeUntilMs = nowMs + MissShakeDurationMs;
                            break;
                        case SafeDialLockResult.FailedTimeout:
                            MinigameAudio.PlayFailBuzz();
                            _ui.FlushAllTrackedSprites();
                            return _state.Status;
                    }
                }
            }

            DrawDialHud(nowMs);
            _ui.FlushStaleSprites();
            return _state.Status;
        }

        private void DrawDialHud(long nowMs)
        {
            float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
            float baseCx = screenW * 0.5f;
            const float baseCy = 520f;

            float prox = _state.GetProximity01();
            bool inSweetSpot = _state.IsInSweetSpot();
            float missFlash01 = nowMs < _missShakeUntilMs
                ? (_missShakeUntilMs - nowMs) / (float)MissShakeDurationMs
                : 0f;

            // Tactile shake increases as the dial approaches the sweet spot or jolts on miss.
            MinigameFeedbackMath.ComputeShakeOffset(prox, inSweetSpot, missFlash01, nowMs, out float shakeDx, out float shakeDy);
            float cx = baseCx + shakeDx;
            float cy = baseCy + shakeDy;

            _ui.DrawRect(0f, 0f, screenW, 1080f, Color.FromArgb(72, 8, 12, 9));

            // 1. Dark-glass circular body.
            _ui.DrawTextureRotated(_discPath, cx, cy, DialDiameter, DialDiameter, 0f, Color.FromArgb(222, 16, 20, 17), bypassThrottle: true);

            // 2. Proximity / sweet-spot pulsing glow halo.
            float pulse = MinigameFeedbackMath.ComputePulseScale(prox, inSweetSpot, nowMs);
            Color glowCol;
            if (missFlash01 > 0.05f)
            {
                glowCol = Color.FromArgb((int)(220 * missFlash01), 235, 68, 88);
            }
            else if (inSweetSpot)
            {
                glowCol = Color.FromArgb(225, 124, 232, 117);
            }
            else if (prox > 0.45f)
            {
                glowCol = Color.FromArgb((int)(85 + 135 * prox), 255, 75, 136);
            }
            else
            {
                glowCol = Color.FromArgb((int)(40 + 90 * prox), 103, 156, 63);
            }

            float glowSize = DialDiameter * pulse;
            _ui.DrawTextureRotated(_glowPath, cx, cy, glowSize, glowSize, 0f, glowCol, bypassThrottle: true);

            // 3. Outer circular bezel track.
            Color trackCol = inSweetSpot
                ? Color.FromArgb(235, 42, 92, 52)
                : Color.FromArgb(220, 42, 54, 46);
            _ui.DrawTextureRotated(_trackPath, cx, cy, DialDiameter, DialDiameter, 0f, trackCol, bypassThrottle: true);

            // 4. Precision 100-division tick ring.
            _ui.DrawTextureRotated(_ticksPath, cx, cy, DialDiameter, DialDiameter, 0f, Color.FromArgb(195, 191, 214, 190), bypassThrottle: true);

            // 5. Rotating center dial knob + indicator needle synced to CurrentDial (0..360 deg).
            float dialDeg = _state.DialAngleDeg;
            Color knobTint = inSweetSpot ? Color.FromArgb(235, 34, 62, 40) : Color.FromArgb(235, 28, 36, 31);
            _ui.DrawTextureRotated(_knobPath, cx, cy, DialDiameter, DialDiameter, dialDeg, knobTint, bypassThrottle: true);

            Color needleTint = inSweetSpot
                ? UiColors.Success
                : (prox > 0.5f ? UiColors.Accent : Color.White);
            _ui.DrawTextureRotated(_needlePath, cx, cy, DialDiameter, DialDiameter, dialDeg, needleTint, bypassThrottle: true);

            // Center dial numeric readout with vivid high-contrast colors.
            int dialNum = ((int)Math.Round(_state.CurrentDial)) % 100;
            if (dialNum < 0)
            {
                dialNum += 100;
            }

            string dialStr = dialNum.ToString("00", CultureInfo.InvariantCulture);
            Color dialNumColor = inSweetSpot
                ? Color.FromArgb(255, 110, 255, 120)
                : (prox > 0.55f ? Color.FromArgb(255, 255, 110, 165) : Color.FromArgb(255, 255, 255, 255));
            _ui.DrawText(
                dialStr,
                cx,
                cy - 38f,
                0.92f,
                dialNumColor,
                Alignment.Center,
                Font.ChaletComprimeCologne);

            float secsLeft = _state.TimeRemainingMs / 1000f;
            string timerStr = string.Format(CultureInfo.InvariantCulture, "{0:0.0}s", secsLeft);
            Color timerCol = secsLeft <= 8f
                ? Color.FromArgb(255, 255, 96, 96)
                : Color.FromArgb(255, 255, 224, 102);
            _ui.DrawText(timerStr, cx, cy + 32f, 0.32f, timerCol, Alignment.Center, Font.ChaletLondon);

            // Header title above dial.
            _ui.DrawText(_title, baseCx, baseCy - DialDiameter * 0.5f - 62f, 0.36f, UiColors.Text, Alignment.Center, Font.ChaletComprimeCologne);

            // Direction / sweet-spot status badge directly above dial.
            string dirText = inSweetSpot
                ? "TITIK PAS! TEKAN [SPACE / E]"
                : (_state.ExpectsClockwise ? "PUTAR KANAN [D]  •  [SHIFT] Pelan" : "PUTAR KIRI [A]  •  [SHIFT] Pelan");
            _ui.DrawText(
                dirText,
                baseCx,
                baseCy - DialDiameter * 0.5f - 30f,
                0.28f,
                inSweetSpot ? UiColors.Success : UiColors.TextSecondary,
                Alignment.Center,
                Font.ChaletLondon);

            // Pin status dots + unlocked numbers below the dial.
            int pinCount = _state.PinCount;
            float pinRowY = baseCy + DialDiameter * 0.5f + 22f;
            const float pinStep = 56f;
            float startPinX = baseCx - (pinCount - 1) * pinStep * 0.5f;

            for (int i = 0; i < pinCount; i++)
            {
                float px = startPinX + i * pinStep;
                bool unlocked = _state.UnlockedPins[i];
                bool current = i == _state.CurrentPinIndex;

                Color dotCol = unlocked
                    ? UiColors.Success
                    : (current ? (inSweetSpot ? UiColors.Success : UiColors.Accent) : Color.FromArgb(165, 68, 89, 73));
                float dotSize = current ? 18f : 14f;
                _ui.DrawTextureRotated(_dotPath, px, pinRowY, dotSize, dotSize, 0f, dotCol, bypassThrottle: true);

                string label = unlocked
                    ? _state.Targets[i].ToString("00", CultureInfo.InvariantCulture)
                    : $"P{i + 1}";
                Color labelCol = unlocked
                    ? UiColors.Success
                    : (current ? UiColors.Text : UiColors.TextMuted);
                _ui.DrawText(label, px, pinRowY + 14f, 0.25f, labelCol, Alignment.Center, Font.ChaletComprimeCologne);
            }

            // Footer feedback / controls.
            float footerY = pinRowY + 42f;
            if (!string.IsNullOrEmpty(_feedback) && nowMs <= _feedbackUntilMs)
            {
                _ui.DrawText(
                    _feedback,
                    baseCx,
                    footerY,
                    0.29f,
                    _feedbackIsError ? UiColors.Warning : UiColors.Success,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
            else
            {
                _ui.DrawText(
                    "[A / D] Putar Dial  •  [SHIFT] Pelan  •  [SPACE / E] Kunci Pin  •  [ESC] Batal",
                    baseCx,
                    footerY,
                    0.25f,
                    UiColors.TextMuted,
                    Alignment.Center,
                    Font.ChaletLondon);
            }
        }
    }
}
