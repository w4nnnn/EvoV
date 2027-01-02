using System;

namespace EvoV.AI
{
    /// <summary>
    /// Holds active NPC dialogue toast state consumed by the React overlay snapshot.
    /// </summary>
    internal sealed class NpcInteractionUi
    {
        private const long DefaultToastDurationMs = 4800;

        private string _toastSpeaker = string.Empty;
        private string _toastText = string.Empty;
        private string _toastTag = string.Empty;
        private bool _toastIsHostile;
        private long _toastExpireMs;

        public void ShowDialogue(string speaker, string text, long nowMs, string extraTag = null, bool isHostile = false, long durationMs = DefaultToastDurationMs)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            _toastSpeaker = speaker ?? "WARGA";
            _toastText = text.Trim();
            _toastTag = extraTag ?? string.Empty;
            _toastIsHostile = isHostile;
            _toastExpireMs = nowMs + Math.Max(1500, durationMs);
        }

        public void ClearToast()
        {
            _toastExpireMs = 0;
            _toastText = string.Empty;
            _toastTag = string.Empty;
        }

        public bool TryGetActiveToast(long nowMs, out string speaker, out string text, out string tag, out bool isHostile)
        {
            if (_toastExpireMs > nowMs && !string.IsNullOrEmpty(_toastText))
            {
                speaker = _toastSpeaker;
                text = _toastText;
                tag = _toastTag;
                isHostile = _toastIsHostile;
                return true;
            }

            speaker = string.Empty;
            text = string.Empty;
            tag = string.Empty;
            isHostile = false;
            return false;
        }
    }
}
