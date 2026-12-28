using System;
using System.Collections.Generic;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA.Math;

namespace EvoV.Shops
{
    internal enum ShopRegisterAction
    {
        None = 0,
        OpenShop = 1,
        StartCashierShift = 2,
        ManageBusiness = 3
    }

    internal enum ShopShiftSubmissionKind
    {
        None = 0,
        Cash = 1,
        Edc = 2,
        AllRejected = 3
    }

    internal readonly struct ShopShiftSubmission
    {
        public ShopShiftSubmission(ShopShiftSubmissionKind kind, int amount)
        {
            Kind = kind;
            Amount = amount;
        }

        public ShopShiftSubmissionKind Kind { get; }

        public int Amount { get; }
    }

    /// <summary>
    /// Compact world-anchored [E] floating action menu at retail cash registers (Opsi A):
    /// 1) Belanja, 2) Kerja Kasir. Delegates input &amp; rendering to <see cref="ContextActionMenuController"/>.
    /// </summary>
    internal sealed class ShopRegisterMenuUi
    {
        private readonly ContextActionMenuController _controller = new ContextActionMenuController();
        private readonly List<ContextMenuItem> _drawItems = new List<ContextMenuItem>(3);
        private ShopLocation _store;
        private bool _isPlayerManaged;

        public bool IsOpen => _store != null;

        public ShopLocation ActiveStore => _store;

        public void Open(ShopLocation store, long nowMs, bool isPlayerManaged = false)
        {
            _store = store;
            _isPlayerManaged = isPlayerManaged;
            _controller.Open(nowMs);
        }

        public void Close()
        {
            _store = null;
            _isPlayerManaged = false;
            _controller.Close();
        }

        public void UpdateAndDraw(Vector3 anchorWorldPos, long nowMs, out ShopRegisterAction chosenAction, out bool cancelled)
        {
            chosenAction = ShopRegisterAction.None;
            cancelled = false;

            if (_store == null)
            {
                return;
            }

            _drawItems.Clear();
            _drawItems.Add(new ContextMenuItem("1", "Belanja", UiColors.Accent));
            _drawItems.Add(new ContextMenuItem("2", "Kerja Kasir", UiColors.Matcha));
            _drawItems.Add(new ContextMenuItem("3", _isPlayerManaged ? "Kelola Toko" : "Bisnis Toko", UiColors.CatConsumable));

            _controller.UpdateAndDraw(
                "KASIR",
                _store.Name,
                _drawItems,
                anchorWorldPos,
                nowMs,
                out int chosenIndex,
                out cancelled,
                playConfirmSound: false);

            if (cancelled)
            {
                _store = null;
                return;
            }

            if (chosenIndex >= 0)
            {
                if (chosenIndex == 0)
                {
                    chosenAction = ShopRegisterAction.OpenShop;
                }
                else if (chosenIndex == 1)
                {
                    chosenAction = ShopRegisterAction.StartCashierShift;
                }
                else
                {
                    chosenAction = ShopRegisterAction.ManageBusiness;
                }

                _store = null;
            }
        }
    }

    internal enum ShopSafeAction
    {
        None = 0,
        ManageBusiness = 1,
        OpenWarehouse = 2
    }

    /// <summary>
    /// Compact world-anchored [E] floating action menu at managed store backroom safes:
    /// 1) Kelola Bisnis, 2) Buka Gudang. Delegates input &amp; rendering to <see cref="ContextActionMenuController"/>.
    /// </summary>
    internal sealed class ShopSafeMenuUi
    {
        private readonly ContextActionMenuController _controller = new ContextActionMenuController();
        private readonly List<ContextMenuItem> _drawItems = new List<ContextMenuItem>(2);
        private ShopLocation _store;

        public bool IsOpen => _store != null;

        public ShopLocation ActiveStore => _store;

        public void Open(ShopLocation store, long nowMs)
        {
            _store = store;
            _controller.Open(nowMs);
        }

        public void Close()
        {
            _store = null;
            _controller.Close();
        }

        public void UpdateAndDraw(Vector3 anchorWorldPos, long nowMs, out ShopSafeAction chosenAction, out bool cancelled)
        {
            chosenAction = ShopSafeAction.None;
            cancelled = false;

            if (_store == null)
            {
                return;
            }

            _drawItems.Clear();
            _drawItems.Add(new ContextMenuItem("1", "Kelola Bisnis", UiColors.Accent));
            _drawItems.Add(new ContextMenuItem("2", "Buka Gudang", UiColors.Matcha));

            _controller.UpdateAndDraw(
                "BRANKAS TOKO",
                _store.Name,
                _drawItems,
                anchorWorldPos,
                nowMs,
                out int chosenIndex,
                out cancelled,
                playConfirmSound: false);

            if (cancelled)
            {
                _store = null;
                return;
            }

            if (chosenIndex >= 0)
            {
                chosenAction = chosenIndex == 0
                    ? ShopSafeAction.ManageBusiness
                    : ShopSafeAction.OpenWarehouse;
                _store = null;
            }
        }
    }
}
