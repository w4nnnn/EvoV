using System;
using EvoV.GameBridge;
using GTA;

namespace EvoV.Overlay
{
    /// <summary>
    /// Reusable lifecycle & bridge-deduplication helper for interactive 3D Cockpit overlays
    /// (Player Inventory, Stash, NPC Loot, Shop).
    /// Handles slow-motion time scale, minimap suppression, deduplicated state JSON broadcasts,
    /// and lightweight cursor-only packets so GTA V stays at full FPS.
    /// </summary>
    public sealed class InteractiveOverlaySession
    {
        public const float DefaultOpenTimeScale = 0.15f;
        public const long DefaultStateCheckIntervalMs = 120;
        public const long DefaultCursorHeartbeatMs = 200;

        private readonly float _openTimeScale;
        private readonly long _stateCheckIntervalMs;
        private readonly long _cursorHeartbeatMs;

        private bool _gameStateApplied;
        private bool _overlayWasOpen;
        private string _lastStateJson;
        private long _lastStateCheckMs;
        private long _lastCursorSentMs;
        private int _lastCursorX = int.MinValue;
        private int _lastCursorY = int.MinValue;
        private bool _lastLeftDown;
        private bool _lastRightDown;

        public InteractiveOverlaySession(
            float openTimeScale = DefaultOpenTimeScale,
            long stateCheckIntervalMs = DefaultStateCheckIntervalMs,
            long cursorHeartbeatMs = DefaultCursorHeartbeatMs)
        {
            _openTimeScale = openTimeScale;
            _stateCheckIntervalMs = stateCheckIntervalMs;
            _cursorHeartbeatMs = cursorHeartbeatMs;
        }

        public bool WasOverlayOpen => _overlayWasOpen;

        /// <summary>
        /// Applies or restores GTA V slow-motion and minimap visibility for an interactive overlay.
        /// Safe to call every tick while open; restores cleanly once on close.
        /// </summary>
        public void ApplyGameState(bool active)
        {
            bool shouldModifyTimeScale = _openTimeScale < 0.999f;
            if (active)
            {
                if (shouldModifyTimeScale)
                {
                    Game.TimeScale = _openTimeScale;
                }
                EvoVNatives.DisplayRadar(false);
                _gameStateApplied = true;
            }
            else if (_gameStateApplied)
            {
                if (shouldModifyTimeScale)
                {
                    Game.TimeScale = 1.0f;
                }
                EvoVNatives.DisplayRadar(true);
                _gameStateApplied = false;
            }
        }

        /// <summary>Forces the next <see cref="SyncState"/> call to rebuild and broadcast immediately.</summary>
        public void InvalidateState()
        {
            _lastStateCheckMs = 0;
        }

        /// <summary>Clears cached state and cursor tracking (call on open/close).</summary>
        public void ResetCache()
        {
            _lastStateJson = null;
            _lastStateCheckMs = 0;
            _lastCursorSentMs = 0;
            _lastCursorX = int.MinValue;
            _lastCursorY = int.MinValue;
            _lastLeftDown = false;
            _lastRightDown = false;
        }

        /// <summary>
        /// Rebuilds and broadcasts state JSON only when the check interval has elapsed (or after
        /// <see cref="InvalidateState"/>) AND the serialized JSON differs from the previous broadcast.
        /// </summary>
        public void SyncState(OverlayBridgeServer bridge, long nowMs, Func<string> buildStateJson)
        {
            if (bridge == null || buildStateJson == null)
            {
                return;
            }

            if (_lastStateJson == null || nowMs - _lastStateCheckMs >= _stateCheckIntervalMs)
            {
                string nextJson = buildStateJson();
                _lastStateCheckMs = nowMs;

                if (!string.Equals(nextJson, _lastStateJson, StringComparison.Ordinal))
                {
                    _lastStateJson = nextJson;
                    bridge.BroadcastJson(nextJson);
                }
            }

            _overlayWasOpen = true;
        }

        /// <summary>
        /// Sends a lightweight cursor-only packet (~65 bytes) when cursor/buttons/wheel change
        /// or when the keepalive heartbeat interval elapses.
        /// </summary>
        public void SyncCursor(
            OverlayBridgeServer bridge,
            long nowMs,
            int cursorXNorm,
            int cursorYNorm,
            bool leftDown,
            bool rightDown,
            int wheelDelta)
        {
            if (bridge == null)
            {
                return;
            }

            bool changed =
                cursorXNorm != _lastCursorX ||
                cursorYNorm != _lastCursorY ||
                leftDown != _lastLeftDown ||
                rightDown != _lastRightDown ||
                wheelDelta != 0;

            if (changed || nowMs - _lastCursorSentMs >= _cursorHeartbeatMs)
            {
                _lastCursorX = cursorXNorm;
                _lastCursorY = cursorYNorm;
                _lastLeftDown = leftDown;
                _lastRightDown = rightDown;
                _lastCursorSentMs = nowMs;
                bridge.BroadcastJson(
                    OverlayInventorySnapshot.BuildCursorOnlyJson(
                        cursorXNorm,
                        cursorYNorm,
                        leftDown,
                        rightDown,
                        wheelDelta));
            }

            _overlayWasOpen = true;
        }

        /// <summary>
        /// Broadcasts the closed packet once if the overlay was previously open, and resets cache.
        /// </summary>
        public void NotifyClosedIfNeeded(OverlayBridgeServer bridge, string closedJson)
        {
            if (!_overlayWasOpen)
            {
                return;
            }

            _overlayWasOpen = false;
            ResetCache();
            if (bridge != null && !string.IsNullOrEmpty(closedJson))
            {
                bridge.BroadcastJson(closedJson);
            }
        }
    }
}
