using System;

namespace EvoV.UI
{
    /// <summary>
    /// Tracks a per-frame budget for native texture creation (e.g. ScriptHookV createTexture)
    /// so opening an inventory with dozens of uncached icons spreads native allocations across
    /// multiple frames instead of spiking D3D11/DXVK in a single tick.
    /// </summary>
    internal sealed class TextureLoadBudget
    {
        public const int DefaultMaxCreatesPerFrame = 3;

        private readonly int _maxCreatesPerFrame;
        private bool _hasFrame;
        private int _lastFrame;
        private int _createdThisFrame;

        public TextureLoadBudget(int maxCreatesPerFrame = DefaultMaxCreatesPerFrame)
        {
            _maxCreatesPerFrame = Math.Max(1, maxCreatesPerFrame);
        }

        public int MaxCreatesPerFrame => _maxCreatesPerFrame;

        public int CreatedThisFrame => _createdThisFrame;

        /// <summary>
        /// Attempts to reserve one texture creation slot for <paramref name="currentFrame"/>.
        /// Resets the counter automatically whenever <paramref name="currentFrame"/> changes.
        /// Priority callers (such as the cursor overlay) pass <paramref name="bypassThrottle"/> = true
        /// so they always load on the first frame without waiting for quota.
        /// </summary>
        public bool TryConsumeSlot(int currentFrame, bool bypassThrottle = false)
        {
            if (!_hasFrame || currentFrame != _lastFrame)
            {
                _hasFrame = true;
                _lastFrame = currentFrame;
                _createdThisFrame = 0;
            }

            if (bypassThrottle)
            {
                return true;
            }

            if (_createdThisFrame >= _maxCreatesPerFrame)
            {
                return false;
            }

            _createdThisFrame++;
            return true;
        }

        public void Reset()
        {
            _hasFrame = false;
            _lastFrame = 0;
            _createdThisFrame = 0;
        }
    }
}
