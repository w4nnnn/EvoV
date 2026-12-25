using System;
using System.Collections.Generic;
using EvoV.Inventory;
using EvoV.UI;
using GTA.Math;

namespace EvoV.AI
{
    /// <summary>
    /// World-anchored floating action menu for body-carry actions and vehicle trunk access.
    /// Delegates input &amp; rendering to the shared <see cref="ContextActionMenuController"/>.
    /// </summary>
    internal sealed class NpcCarryMenuUi
    {
        private readonly ContextActionMenuController _controller = new ContextActionMenuController();
        private readonly List<ContextMenuItem> _drawItems = new List<ContextMenuItem>(4);
        private string _headerTitle = string.Empty;
        private string _headerBadge = string.Empty;
        private CarryActionOption[] _options = Array.Empty<CarryActionOption>();

        public bool IsOpen => _options != null && _options.Length > 0;

        public void Open(string headerTitle, string headerBadge, CarryActionOption[] options, long nowMs)
        {
            if (options == null || options.Length == 0)
            {
                Close();
                return;
            }

            _headerTitle = string.IsNullOrWhiteSpace(headerTitle) ? "TUBUH" : headerTitle.Trim();
            _headerBadge = headerBadge ?? string.Empty;
            _options = options;
            _controller.Open(nowMs);
        }

        public void UpdateOptions(string headerTitle, string headerBadge, CarryActionOption[] options)
        {
            if (!IsOpen)
            {
                return;
            }

            if (options == null || options.Length == 0)
            {
                Close();
                return;
            }

            _headerTitle = string.IsNullOrWhiteSpace(headerTitle) ? _headerTitle : headerTitle.Trim();
            _headerBadge = headerBadge ?? string.Empty;
            _options = options;
            _controller.ClampSelection(_options.Length);
        }

        public void Close()
        {
            _options = Array.Empty<CarryActionOption>();
            _headerTitle = string.Empty;
            _headerBadge = string.Empty;
            _controller.Close();
        }

        public void UpdateAndDraw(Vector3 anchorWorldPos, long nowMs, out CarryActionType chosenAction, out bool cancelled)
        {
            chosenAction = CarryActionType.None;
            cancelled = false;

            if (!IsOpen)
            {
                return;
            }

            _drawItems.Clear();
            for (int i = 0; i < _options.Length; i++)
            {
                CarryActionOption opt = _options[i];
                _drawItems.Add(new ContextMenuItem(
                    (i + 1).ToString(),
                    opt.Title,
                    opt.IsWarning ? InventoryPalette.Warning : InventoryPalette.Accent,
                    isWarning: opt.IsWarning));
            }

            _controller.UpdateAndDraw(
                _headerTitle,
                _headerBadge,
                _drawItems,
                anchorWorldPos,
                nowMs,
                out int chosenIndex,
                out cancelled,
                playConfirmSound: true);

            if (cancelled)
            {
                Close();
                return;
            }

            if (chosenIndex >= 0 && chosenIndex < _options.Length)
            {
                chosenAction = _options[chosenIndex].Action;
                Close();
            }
        }
    }
}
