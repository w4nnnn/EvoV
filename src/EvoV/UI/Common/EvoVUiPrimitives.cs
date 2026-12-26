using System;
using System.Collections.Generic;
using System.Drawing;
using EvoV.GameBridge;
using GTA;
using GTA.UI;
using LemonUI.Elements;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    /// <summary>
    /// Shared Obsidian Glass + Teal Accent color tokens defined in DESIGN.md.
    /// </summary>
    internal static class EvoVUiTheme
    {
        public static readonly Color BackdropDim = Color.FromArgb(120, 0, 0, 0);
        public static readonly Color BgPanel = Color.FromArgb(232, 13, 17, 24);
        public static readonly Color BgHeader = Color.FromArgb(240, 17, 23, 33);
        public static readonly Color BgCard = Color.FromArgb(215, 22, 29, 41);
        public static readonly Color BgCardHover = Color.FromArgb(235, 31, 41, 57);
        public static readonly Color BgControl = Color.FromArgb(230, 34, 44, 62);
        public static readonly Color BgControlHover = Color.FromArgb(245, 48, 63, 88);
        public static readonly Color BgInset = Color.FromArgb(240, 11, 15, 22);
        public static readonly Color AccentTeal = Color.FromArgb(255, 45, 212, 191);
        public static readonly Color AccentTealDim = Color.FromArgb(70, 45, 212, 191);
        public static readonly Color AccentConfirm = Color.FromArgb(235, 16, 185, 129);
        public static readonly Color AccentConfirmHover = Color.FromArgb(255, 34, 211, 153);
        public static readonly Color AccentCancel = Color.FromArgb(215, 127, 29, 39);
        public static readonly Color AccentCancelHover = Color.FromArgb(245, 185, 45, 58);
        public static readonly Color BorderSubtle = Color.FromArgb(140, 56, 70, 92);
        public static readonly Color GridGuide = Color.FromArgb(120, 75, 92, 118);
        public static readonly Color TextPrimary = Color.FromArgb(255, 244, 247, 251);
        public static readonly Color TextMuted = Color.FromArgb(255, 148, 163, 184);
        public static readonly Color TextDisabled = Color.FromArgb(140, 100, 116, 139);
    }

    /// <summary>
    /// Shared zero-GC 2D LemonUI primitive renderer and selective cursor control isolator.
    /// </summary>
    internal sealed class EvoVUiCanvas
    {
        private static readonly Dictionary<string, CustomSprite> _spriteCache =
            new Dictionary<string, CustomSprite>(StringComparer.OrdinalIgnoreCase);
        private static readonly TextureLoadBudget _textureLoadBudget =
            new TextureLoadBudget(TextureLoadBudget.DefaultMaxCreatesPerFrame);

        private const int MaxTextWidthCacheEntries = 512;
        private const int MaxFitTextCacheEntries = 512;
        private const int MaxLineHeightCacheEntries = 64;

        private static readonly Dictionary<TextWidthKey, float> _textWidthCache =
            new Dictionary<TextWidthKey, float>(128);
        private static readonly Dictionary<LineHeightKey, float> _lineHeightCache =
            new Dictionary<LineHeightKey, float>(32);
        private static readonly Dictionary<FitTextKey, string> _fitTextCache =
            new Dictionary<FitTextKey, string>(128);
        private static int _cachedAspectMilli = -1;

        private readonly ScaledRectangle _rect = new ScaledRectangle(PointF.Empty, SizeF.Empty);
        private readonly ScaledText _text = new ScaledText(PointF.Empty, string.Empty, 0.34f, Font.ChaletLondon);
        private readonly Dictionary<string, int> _prevFrameSpriteCounts =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _currFrameSpriteCounts =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private const float VirtualCursorSpeed = 240f;
        private PointF _virtualCursor;
        private bool _virtualCursorInitialized;

        public PointF Cursor { get; private set; }

        public bool LeftJustPressed { get; private set; }

        public bool LeftPressed { get; private set; }

        public bool ScrollUp { get; private set; }

        public bool ScrollDown { get; private set; }

        public string ActiveSliderId { get; set; }

        public void BeginFrame(bool waitAcceptRelease, out bool isAcceptStillHeld, bool useVirtualCursor = false)
        {
            DisableGameplayControlsKeepingCursor();

            if (useVirtualCursor)
            {
                float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
                if (!_virtualCursorInitialized)
                {
                    _virtualCursor = new PointF(screenW * 0.5f, 540f);
                    _virtualCursorInitialized = true;
                }

                float dx = EvoVNatives.GetDisabledControlNormal(0, (int)Control.LookLeftRight);
                float dy = EvoVNatives.GetDisabledControlNormal(0, (int)Control.LookUpDown);
                _virtualCursor = new PointF(
                    EvoVMath.ClampFloat(_virtualCursor.X + dx * VirtualCursorSpeed, 0f, screenW),
                    EvoVMath.ClampFloat(_virtualCursor.Y + dy * VirtualCursorSpeed, 0f, 1080f));
                Cursor = _virtualCursor;
            }
            else
            {
                GameScreen.ShowCursorThisFrame();
                Cursor = GameScreen.Cursor;
            }

            bool rawLeftJustPressed = EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.CursorAccept);
            bool rawLeftPressed = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorAccept);

            if (waitAcceptRelease)
            {
                bool frontendAccept = EvoVNatives.IsDisabledControlPressed(0, (int)Control.FrontendAccept);
                isAcceptStillHeld = rawLeftPressed || frontendAccept;

                LeftJustPressed = false;
                LeftPressed = false;
                ScrollUp = false;
                ScrollDown = false;
                return;
            }

            isAcceptStillHeld = false;
            LeftJustPressed = rawLeftJustPressed;
            LeftPressed = rawLeftPressed;
            ScrollUp = EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.CursorScrollUp);
            ScrollDown = EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.CursorScrollDown);

            if (!LeftPressed)
            {
                ActiveSliderId = null;
            }
        }

        public void ResetInputState()
        {
            ActiveSliderId = null;
            LeftJustPressed = false;
            LeftPressed = false;
            ScrollUp = false;
            ScrollDown = false;
            _virtualCursorInitialized = false;
            FlushAllTrackedSprites();
        }

        /// <summary>
        /// Clears SHVDN3 CustomSprite drawTexture slots (which persist for ~100 ms in ScriptHookV)
        /// for any texture whose per-frame draw count decreased since the previous frame. Call once
        /// at the end of a UI frame after all textures and cursor overlays have been drawn.
        /// </summary>
        public void FlushStaleSprites()
        {
            foreach (KeyValuePair<string, int> kv in _prevFrameSpriteCounts)
            {
                int currCount = _currFrameSpriteCounts.TryGetValue(kv.Key, out int c) ? c : 0;
                int excess = kv.Value - currCount;
                if (excess <= 0)
                {
                    continue;
                }

                if (_spriteCache.TryGetValue(kv.Key, out CustomSprite sprite) && sprite != null)
                {
                    sprite.Centered = false;
                    sprite.Rotation = 0f;
                    sprite.Position = new PointF(-1000f, -1000f);
                    sprite.Size = SizeF.Empty;
                    sprite.Color = Color.Transparent;
                    for (int i = 0; i < excess; i++)
                    {
                        sprite.Draw();
                    }
                }
            }

            _prevFrameSpriteCounts.Clear();
            foreach (KeyValuePair<string, int> kv in _currFrameSpriteCounts)
            {
                _prevFrameSpriteCounts[kv.Key] = kv.Value;
            }

            _currFrameSpriteCounts.Clear();
        }

        /// <summary>
        /// Immediately overwrites every sprite slot drawn on the previous or current frame
        /// with a transparent off-screen draw so closing a UI never leaves 100 ms ghost icons.
        /// </summary>
        public void FlushAllTrackedSprites()
        {
            foreach (KeyValuePair<string, int> kv in _currFrameSpriteCounts)
            {
                if (!_prevFrameSpriteCounts.TryGetValue(kv.Key, out int prev) || kv.Value > prev)
                {
                    _prevFrameSpriteCounts[kv.Key] = kv.Value;
                }
            }

            _currFrameSpriteCounts.Clear();
            FlushStaleSprites();
        }

        private void RecordSpriteDraw(string path)
        {
            if (_currFrameSpriteCounts.TryGetValue(path, out int count))
            {
                _currFrameSpriteCounts[path] = count + 1;
            }
            else
            {
                _currFrameSpriteCounts[path] = 1;
            }
        }

        /// <summary>
        /// Clears process-wide static sprite and text-metric caches during script abort
        /// so no stale SHVDN CustomSprite references linger across AppDomain teardown.
        /// </summary>
        public static void ClearStaticCaches()
        {
            _spriteCache.Clear();
            _textWidthCache.Clear();
            _lineHeightCache.Clear();
            _fitTextCache.Clear();
            _cachedAspectMilli = -1;
        }

        public bool Hit(float x, float y, float w, float h)
        {
            return Cursor.X >= x && Cursor.X <= x + w && Cursor.Y >= y && Cursor.Y <= y + h;
        }

        public void DrawRect(float x, float y, float w, float h, Color color)
        {
            if (w <= 0f || h <= 0f)
            {
                return;
            }

            _rect.Position = new PointF(x, y);
            _rect.Size = new SizeF(w, h);
            _rect.Color = color;
            _rect.Draw();
        }

        /// <summary>
        /// Draws a PNG texture at (x, y) in the 1080-scaled space. Textures are loaded once
        /// into a process-wide shared cache per path (zero allocation per frame); new native
        /// texture creations are throttled to at most 3 per frame to prevent D3D11/DXVK
        /// spikes. A throttled texture is skipped without caching null so it loads on a later
        /// frame; a missing or unloadable file caches null and becomes a silent no-op.
        /// </summary>
        public void DrawTexture(string path, float x, float y, float w, float h, Color color, bool bypassThrottle = false)
        {
            if (string.IsNullOrEmpty(path) || w <= 0f || h <= 0f)
            {
                return;
            }

            CustomSprite sprite = TryResolveSprite(path, color, bypassThrottle);
            if (sprite == null)
            {
                return;
            }

            // CustomSprite.Draw() normalizes by the fixed 1280x720 base while this canvas
            // works in the LemonUI 1080p-scaled space (1080*aspect wide, 1080 tall). Size,
            // position and tint are re-applied on every call because one sprite instance is
            // cached per path and shared across all UIs (hotbar, grid, loot, feedback, drag
            // ghost) in the same frame; construction-time values must never be reused.
            float xScale = 1280f / (1080f * Math.Max(1f, GameScreen.AspectRatio));
            const float yScale = 720f / 1080f;
            sprite.Centered = false;
            sprite.Rotation = 0f;
            sprite.Position = new PointF(x * xScale, y * yScale);
            sprite.Size = new SizeF(w * xScale, h * yScale);
            sprite.Color = color;
            sprite.Draw();
            RecordSpriteDraw(path);
        }

        /// <summary>
        /// Draws a PNG texture centered at (<paramref name="centerX"/>, <paramref name="centerY"/>)
        /// in the 1080-scaled space with clockwise rotation in degrees. Ideal for circular
        /// minigame rings, sweeping needles, arcs, and dials.
        /// </summary>
        public void DrawTextureRotated(
            string path,
            float centerX,
            float centerY,
            float w,
            float h,
            float rotationDeg,
            Color color,
            bool bypassThrottle = false)
        {
            if (string.IsNullOrEmpty(path) || w <= 0f || h <= 0f)
            {
                return;
            }

            CustomSprite sprite = TryResolveSprite(path, color, bypassThrottle);
            if (sprite == null)
            {
                return;
            }

            float xScale = 1280f / (1080f * Math.Max(1f, GameScreen.AspectRatio));
            const float yScale = 720f / 1080f;
            sprite.Centered = true;
            sprite.Rotation = rotationDeg;
            sprite.Position = new PointF(centerX * xScale, centerY * yScale);
            sprite.Size = new SizeF(w * xScale, h * yScale);
            sprite.Color = color;
            sprite.Draw();
            RecordSpriteDraw(path);
        }

        private static CustomSprite TryResolveSprite(string path, Color initialColor, bool bypassThrottle)
        {
            if (_spriteCache.TryGetValue(path, out CustomSprite sprite))
            {
                return sprite;
            }

            if (!System.IO.File.Exists(path))
            {
                _spriteCache[path] = null;
                return null;
            }

            if (!_textureLoadBudget.TryConsumeSlot(Game.FrameCount, bypassThrottle))
            {
                return null;
            }

            try
            {
                sprite = new CustomSprite(path, SizeF.Empty, PointF.Empty, initialColor);
            }
            catch (Exception)
            {
                sprite = null;
            }

            _spriteCache[path] = sprite;
            return sprite;
        }

        /// <summary>
        /// Draws the single CustomSprite cursor at the current virtual pointer position
        /// above all CustomSprite item icons. Call at the very end of the frame when
        /// <see cref="BeginFrame"/> was invoked with <c>useVirtualCursor: true</c>.
        /// Bypasses per-frame texture throttling so the cursor appears on the first frame.
        /// </summary>
        public void DrawCursorOverlay(string cursorPath)
        {
            if (string.IsNullOrEmpty(cursorPath))
            {
                return;
            }

            DrawTexture(cursorPath, Cursor.X, Cursor.Y, 26f, 26f, Color.White, bypassThrottle: true);
        }

        /// <summary>Thin rectangular border built from four filled edges.</summary>
        public void DrawOutline(float x, float y, float w, float h, float thickness, Color color)        {
            if (w <= 0f || h <= 0f || thickness <= 0f)
            {
                return;
            }

            float t = Math.Min(thickness, Math.Min(w, h));
            DrawRect(x, y, w, t, color);
            DrawRect(x, y + h - t, w, t, color);
            DrawRect(x, y + t, t, h - t * 2f, color);
            DrawRect(x + w - t, y + t, t, h - t * 2f, color);
        }

        public float MeasureTextWidth(string content, float scale, Font font)
        {
            string safe = content ?? string.Empty;
            if (safe.Length == 0)
            {
                return 0f;
            }

            EnsureMetricsCacheAspectCurrent();
            TextWidthKey key = new TextWidthKey(safe, (int)Math.Round(scale * 1000f), (int)font);
            if (_textWidthCache.TryGetValue(key, out float cachedWidth))
            {
                return cachedWidth;
            }

            if (!string.Equals(_text.Text, safe, StringComparison.Ordinal))
            {
                _text.Text = safe;
            }

            if (_text.WordWrap != 0f)
            {
                _text.WordWrap = 0f;
            }

            _text.Font = font;
            _text.Scale = scale;
            _text.Alignment = Alignment.Left;
            float width = _text.Width;

            if (_textWidthCache.Count >= MaxTextWidthCacheEntries)
            {
                _textWidthCache.Clear();
            }

            _textWidthCache[key] = width;
            return width;
        }

        public float GetLineHeight(float scale, Font font)
        {
            EnsureMetricsCacheAspectCurrent();
            LineHeightKey key = new LineHeightKey((int)Math.Round(scale * 1000f), (int)font);
            if (_lineHeightCache.TryGetValue(key, out float cachedHeight))
            {
                return cachedHeight;
            }

            _text.Font = font;
            _text.Scale = scale;
            float height = _text.LineHeight;

            if (_lineHeightCache.Count >= MaxLineHeightCacheEntries)
            {
                _lineHeightCache.Clear();
            }

            _lineHeightCache[key] = height;
            return height;
        }

        public string FitTextWithEllipsis(string content, float maxWidth, float scale, Font font)
        {
            string safe = content ?? string.Empty;
            if (safe.Length == 0 || maxWidth <= 0f)
            {
                return string.Empty;
            }

            EnsureMetricsCacheAspectCurrent();
            FitTextKey fitKey = new FitTextKey(safe, (int)Math.Round(maxWidth * 10f), (int)Math.Round(scale * 1000f), (int)font);
            if (_fitTextCache.TryGetValue(fitKey, out string cachedFit))
            {
                return cachedFit;
            }

            string result;
            if (MeasureTextWidth(safe, scale, font) <= maxWidth)
            {
                result = safe;
            }
            else
            {
                const string ellipsis = "...";
                if (MeasureTextWidth(ellipsis, scale, font) > maxWidth)
                {
                    result = string.Empty;
                }
                else
                {
                    int lo = 0;
                    int hi = safe.Length;
                    while (lo < hi)
                    {
                        int mid = (lo + hi + 1) / 2;
                        string candidate = safe.Substring(0, mid).TrimEnd() + ellipsis;
                        if (MeasureTextWidth(candidate, scale, font) <= maxWidth)
                        {
                            lo = mid;
                        }
                        else
                        {
                            hi = mid - 1;
                        }
                    }

                    result = lo > 0 ? safe.Substring(0, lo).TrimEnd() + ellipsis : ellipsis;
                }
            }

            if (_fitTextCache.Count >= MaxFitTextCacheEntries)
            {
                _fitTextCache.Clear();
            }

            _fitTextCache[fitKey] = result;
            return result;
        }

        private static void EnsureMetricsCacheAspectCurrent()
        {
            int aspectMilli = (int)Math.Round(Math.Max(1f, GameScreen.AspectRatio) * 1000f);
            if (aspectMilli != _cachedAspectMilli)
            {
                _cachedAspectMilli = aspectMilli;
                _textWidthCache.Clear();
                _lineHeightCache.Clear();
                _fitTextCache.Clear();
            }
        }

        private readonly struct TextWidthKey : IEquatable<TextWidthKey>
        {
            private readonly string _text;
            private readonly int _scaleMilli;
            private readonly int _font;

            public TextWidthKey(string text, int scaleMilli, int font)
            {
                _text = text;
                _scaleMilli = scaleMilli;
                _font = font;
            }

            public bool Equals(TextWidthKey other)
            {
                return _scaleMilli == other._scaleMilli
                    && _font == other._font
                    && string.Equals(_text, other._text, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return obj is TextWidthKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = StringComparer.Ordinal.GetHashCode(_text);
                    hash = (hash * 397) ^ _scaleMilli;
                    hash = (hash * 397) ^ _font;
                    return hash;
                }
            }
        }

        private readonly struct LineHeightKey : IEquatable<LineHeightKey>
        {
            private readonly int _scaleMilli;
            private readonly int _font;

            public LineHeightKey(int scaleMilli, int font)
            {
                _scaleMilli = scaleMilli;
                _font = font;
            }

            public bool Equals(LineHeightKey other)
            {
                return _scaleMilli == other._scaleMilli && _font == other._font;
            }

            public override bool Equals(object obj)
            {
                return obj is LineHeightKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (_scaleMilli * 397) ^ _font;
                }
            }
        }

        private readonly struct FitTextKey : IEquatable<FitTextKey>
        {
            private readonly string _text;
            private readonly int _maxWidthTenths;
            private readonly int _scaleMilli;
            private readonly int _font;

            public FitTextKey(string text, int maxWidthTenths, int scaleMilli, int font)
            {
                _text = text;
                _maxWidthTenths = maxWidthTenths;
                _scaleMilli = scaleMilli;
                _font = font;
            }

            public bool Equals(FitTextKey other)
            {
                return _maxWidthTenths == other._maxWidthTenths
                    && _scaleMilli == other._scaleMilli
                    && _font == other._font
                    && string.Equals(_text, other._text, StringComparison.Ordinal);
            }

            public override bool Equals(object obj)
            {
                return obj is FitTextKey other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    int hash = StringComparer.Ordinal.GetHashCode(_text);
                    hash = (hash * 397) ^ _maxWidthTenths;
                    hash = (hash * 397) ^ _scaleMilli;
                    hash = (hash * 397) ^ _font;
                    return hash;
                }
            }
        }

        public void DrawText(string content, float x, float y, float scale, Color color, Alignment alignment, Font font)
        {
            string safe = content ?? string.Empty;
            if (!string.Equals(_text.Text, safe, StringComparison.Ordinal))
            {
                _text.Text = safe;
            }

            if (_text.WordWrap != 0f)
            {
                _text.WordWrap = 0f;
            }

            _text.Font = font;
            _text.Scale = scale;
            _text.Color = color;
            _text.Alignment = alignment;
            _text.Position = new PointF(x, y);
            _text.Draw();
        }

        public void DrawTextCenteredY(string content, float x, float rectY, float rectH, float scale, Color color, Alignment alignment, Font font)
        {
            float lineH = GetLineHeight(scale, font);
            float y = rectY + (rectH - lineH) * 0.5f - lineH * 0.22f;
            DrawText(content, x, y, scale, color, alignment, font);
        }

        public void DrawWrappedText(string content, float x, float y, float maxWidth, float scale, Color color, Alignment alignment, Font font)
        {
            string safe = content ?? string.Empty;
            if (!string.Equals(_text.Text, safe, StringComparison.Ordinal))
            {
                _text.Text = safe;
            }

            _text.Font = font;
            _text.Scale = scale;
            _text.Color = color;
            _text.Alignment = alignment;
            _text.Position = new PointF(x, y);
            _text.WordWrap = Math.Max(1f, maxWidth);
            _text.Draw();
            _text.WordWrap = 0f;
        }

        public bool DrawPillButton(string label, float x, float y, float w, float h, bool active)
        {
            bool hovered = Hit(x, y, w, h);
            Color bg = active
                ? EvoVUiTheme.AccentTeal
                : (hovered ? EvoVUiTheme.BgControlHover : EvoVUiTheme.BgControl);
            Color fg = active ? Color.FromArgb(255, 10, 20, 20) : EvoVUiTheme.TextPrimary;

            DrawRect(x, y, w, h, bg);
            DrawText(label, x + w * 0.5f, y + (h - 24f) * 0.5f - 2f, 0.28f, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && LeftJustPressed;
        }

        public bool DrawActionButton(string label, float x, float y, float w, float h, Color normal, Color hover, Color fg, bool enabled = true)
        {
            bool hovered = enabled && Hit(x, y, w, h);
            Color bg = !enabled ? Color.FromArgb(120, 24, 30, 42) : (hovered ? hover : normal);
            Color textCol = !enabled ? EvoVUiTheme.TextDisabled : fg;

            DrawRect(x, y, w, h, bg);
            DrawText(label, x + w * 0.5f, y + (h - 24f) * 0.5f - 2f, 0.29f, textCol, Alignment.Center, Font.ChaletLondon);
            return hovered && LeftJustPressed;
        }

        public bool DrawCompactButton(string label, float x, float y, float w, float h, bool enabled)
        {
            bool hovered = enabled && Hit(x, y, w, h);
            Color bg = !enabled ? Color.FromArgb(120, 24, 30, 42) : (hovered ? EvoVUiTheme.BgControlHover : EvoVUiTheme.BgControl);
            Color fg = !enabled ? EvoVUiTheme.TextDisabled : EvoVUiTheme.TextPrimary;

            DrawRect(x, y, w, h, bg);
            DrawText(label, x + w * 0.5f, y + (h - 22f) * 0.5f - 2f, 0.27f, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && LeftJustPressed;
        }

        public bool DrawSliderRow(
            string sliderId,
            string label,
            float currentValue,
            float min,
            float max,
            bool bipolar,
            int quantizeSteps,
            string valueText,
            float x,
            float y,
            float w,
            out float newValue)
        {
            newValue = currentValue;
            bool rowHover = Hit(x, y, w, 60f);
            bool active = string.Equals(ActiveSliderId, sliderId, StringComparison.Ordinal);

            DrawRect(x, y, w, 60f, (rowHover || active) ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard);
            DrawText(label, x + 12f, y + 7f, 0.29f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
            DrawText(valueText, x + w - 12f, y + 7f, 0.28f, EvoVUiTheme.AccentTeal, Alignment.Right, Font.ChaletLondon);

            float trackX = x + 12f;
            float trackW = w - 24f;
            float trackY = y + 39f;
            float trackH = 8f;

            DrawRect(trackX, trackY, trackW, trackH, EvoVUiTheme.BgInset);

            float norm = max > min ? EvoVMath.ClampFloat((currentValue - min) / (max - min), 0f, 1f) : 0f;
            if (bipolar)
            {
                float midX = trackX + trackW * 0.5f;
                float curX = trackX + trackW * norm;
                float fillX = Math.Min(midX, curX);
                float fillW = Math.Abs(curX - midX);
                if (fillW > 1f)
                {
                    DrawRect(fillX, trackY, fillW, trackH, EvoVUiTheme.AccentTeal);
                }

                DrawRect(midX - 1f, trackY - 3f, 2f, trackH + 6f, EvoVUiTheme.TextMuted);
            }
            else
            {
                DrawRect(trackX, trackY, trackW * norm, trackH, EvoVUiTheme.AccentTeal);
            }

            float thumbX = trackX + trackW * norm - 6f;
            DrawRect(thumbX, trackY - 4f, 12f, trackH + 8f, (active || rowHover) ? EvoVUiTheme.TextPrimary : EvoVUiTheme.AccentTeal);

            if (LeftJustPressed && Hit(trackX - 6f, trackY - 10f, trackW + 12f, trackH + 20f))
            {
                ActiveSliderId = sliderId;
                active = true;
            }

            if (active && LeftPressed)
            {
                float nextNorm = EvoVMath.ClampFloat((Cursor.X - trackX) / trackW, 0f, 1f);
                float next = min + nextNorm * (max - min);
                int steps = Math.Max(1, quantizeSteps);
                next = (float)Math.Round(next * steps, MidpointRounding.AwayFromZero) / steps;
                if (Math.Abs(next) < 0.0001f)
                {
                    next = 0f;
                }

                if (Math.Abs(next - currentValue) >= 0.01f)
                {
                    newValue = next;
                    return true;
                }
            }

            return false;
        }

        public void DrawScrollbar(float x, float y, float h, int scroll, int maxScroll)
        {
            if (maxScroll <= 0)
            {
                return;
            }

            DrawRect(x, y, 4f, h, Color.FromArgb(140, 30, 41, 59));
            float thumbH = Math.Max(36f, h / (maxScroll + 1));
            float thumbY = y + (h - thumbH) * (scroll / (float)maxScroll);
            DrawRect(x, thumbY, 4f, thumbH, EvoVUiTheme.AccentTeal);
        }


        /// <summary>
        /// Keeps Attack / Aim and Pause (ESC) disabled while the post-close grace is active,
        /// holding until both the left mouse button and ESC are released and the grace
        /// deadline has elapsed so closing a custom HUD never leaks into firing or opening
        /// the native GTA pause menu.
        /// </summary>
        public static bool SuppressCombatDuringGrace(ref long combatSuppressUntilMs, long nowMs)
        {
            if (combatSuppressUntilMs == 0)
            {
                return false;
            }

            bool leftHeld = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorAccept);
            bool pauseHeld =
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.FrontendPause) ||
                EvoVNatives.IsDisabledControlPressed(0, (int)Control.FrontendPauseAlternate);
            if (!leftHeld && !pauseHeld && nowMs >= combatSuppressUntilMs)
            {
                combatSuppressUntilMs = 0;
                return false;
            }

            SuppressCombatControls();
            return true;
        }

        /// <summary>
        /// One-frame disable of combat mouse and pause controls. Used on the frame a window
        /// closes (or is force-closed) and during post-close grace so a still-held left click
        /// or ESC keypress cannot leak into weapon fire or the native pause menu.
        /// </summary>
        public static void SuppressCombatControls()
        {
            EvoVNatives.DisableControlAction(0, (int)Control.Attack, true);
            EvoVNatives.DisableControlAction(0, (int)Control.Aim, true);
            EvoVNatives.DisableControlAction(0, (int)Control.Attack2, true);
            EvoVNatives.DisableControlAction(0, (int)Control.FrontendPause, true);
            EvoVNatives.DisableControlAction(0, (int)Control.FrontendPauseAlternate, true);
        }

        private static void DisableGameplayControlsKeepingCursor()
        {
            EvoVNatives.DisableAllControlActions(0);
            // Keep CursorX and CursorY enabled so GameScreen.Cursor & SET_MOUSE_CURSOR_THIS_FRAME track mouse motion.
            EvoVNatives.EnableControlAction(0, (int)Control.CursorX, true);
            EvoVNatives.EnableControlAction(0, (int)Control.CursorY, true);
        }
    }
}
