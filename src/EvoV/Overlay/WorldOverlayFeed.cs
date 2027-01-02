using System;
using System.Collections.Generic;

namespace EvoV.Overlay
{
    /// <summary>
    /// Lightweight per-frame collector that routes non-NPC world prompts (<see cref="EvoV.UI.WorldPromptUi"/>)
    /// and world-anchored context action menus (<see cref="EvoV.UI.ContextActionMenuUi"/>) into the shared
    /// GPU-staged <c>npc_state</c> overlay channel with zero Rust/HLSL changes.
    /// </summary>
    public static class WorldOverlayFeed
    {
        private static bool _overlayActive;
        private static bool _hasPrompt;
        private static OverlayNpcPrompt _prompt;
        private static int _promptAnchorXNorm;
        private static int _promptAnchorYNorm;

        private static bool _hasMenu;
        private static OverlayNpcMenu _menu;
        private static bool _menuHasAnchor;
        private static int _menuAnchorXNorm;
        private static int _menuAnchorYNorm;

        public static bool OverlayActive => _overlayActive;

        public static void BeginFrame(bool overlayActive)
        {
            _overlayActive = overlayActive;
            _hasPrompt = false;
            _prompt = default;
            _promptAnchorXNorm = 5000;
            _promptAnchorYNorm = 5000;

            _hasMenu = false;
            _menu = default;
            _menuHasAnchor = false;
            _menuAnchorXNorm = 5000;
            _menuAnchorYNorm = 5000;
        }

        public static void SubmitPrompt(
            string keyLabel,
            string title,
            string subtitle,
            string tone,
            float anchorX01,
            float anchorY01)
        {
            if (!_overlayActive || _hasPrompt || string.IsNullOrWhiteSpace(title))
            {
                return;
            }

            string key = string.IsNullOrWhiteSpace(keyLabel) ? "!" : keyLabel.Trim().ToUpperInvariant();
            _prompt = new OverlayNpcPrompt(
                visible: true,
                key: key,
                title: title.Trim(),
                subtitle: subtitle != null ? subtitle.Trim() : string.Empty,
                tone: string.IsNullOrWhiteSpace(tone) ? "primary" : tone,
                x: anchorX01,
                y: anchorY01);
            _promptAnchorXNorm = ClampNorm(anchorX01);
            _promptAnchorYNorm = ClampNorm(anchorY01);
            _hasPrompt = true;
        }

        public static void SubmitMenu(
            string title,
            string badge,
            string badgeTone,
            IReadOnlyList<OverlayNpcMenuItem> items,
            int selectedIndex,
            bool hasAnchor,
            float anchorX01,
            float anchorY01)
        {
            if (!_overlayActive || items == null || items.Count == 0)
            {
                return;
            }

            _menu = new OverlayNpcMenu(
                visible: true,
                title: string.IsNullOrWhiteSpace(title) ? "AKSI" : title.Trim().ToUpperInvariant(),
                badge: badge != null ? badge.Trim().ToUpperInvariant() : string.Empty,
                badgeTone: string.IsNullOrWhiteSpace(badgeTone) ? "muted" : badgeTone,
                category: "context",
                selectedIndex: selectedIndex,
                hasAnchor: hasAnchor,
                x: hasAnchor ? anchorX01 : 0.5f,
                y: hasAnchor ? anchorY01 : 0.5f,
                items: items);
            _menuHasAnchor = hasAnchor;
            _menuAnchorXNorm = ClampNorm(hasAnchor ? anchorX01 : 0.5f);
            _menuAnchorYNorm = ClampNorm(hasAnchor ? anchorY01 : 0.5f);
            _hasMenu = true;
        }

        public static bool TryGetPrompt(out OverlayNpcPrompt prompt, out int anchorXNorm, out int anchorYNorm)
        {
            if (_hasPrompt && _prompt.Visible)
            {
                prompt = _prompt;
                anchorXNorm = _promptAnchorXNorm;
                anchorYNorm = _promptAnchorYNorm;
                return true;
            }

            prompt = default;
            anchorXNorm = 5000;
            anchorYNorm = 5000;
            return false;
        }

        public static bool TryGetMenu(out OverlayNpcMenu menu, out bool hasAnchor, out int anchorXNorm, out int anchorYNorm)
        {
            if (_hasMenu && _menu.Visible)
            {
                menu = _menu;
                hasAnchor = _menuHasAnchor;
                anchorXNorm = _menuAnchorXNorm;
                anchorYNorm = _menuAnchorYNorm;
                return true;
            }

            menu = default;
            hasAnchor = false;
            anchorXNorm = 5000;
            anchorYNorm = 5000;
            return false;
        }

        private static int ClampNorm(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return 5000;
            int n = (int)Math.Round(v * 10000f);
            if (n < 0) return 0;
            if (n > 10000) return 10000;
            return n;
        }
    }
}
