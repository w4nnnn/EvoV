using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Core;
using EvoV.Diagnostics;
using EvoV.GameBridge;
using EvoV.Inventory;
using EvoV.Overlay;
using EvoV.UI;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.Interiors
{
    /// <summary>
    /// Dark Glass Floating Dock dual-grid Stash / Warehouse HUD matching <see cref="InventoryUi"/>:
    /// - Top floating glass header: Back + Title + Category filter pills (SEMUA, SENJATA, KONSUMSI, LAINNYA)
    /// - Left floating glass panel: TAS ANDA (5x4 spaced glass tiles, smooth sub-pixel scroll, weight bar)
    /// - Center floating glass panel: Selected item hero preview + Quantity stepper ([-]/[+], 1/5/1/2/MAX)
    ///   + directional transfer CTA (SIMPAN -> / <- AMBIL) + AMBIL SEMUA
    /// - Right floating glass panel: Dynamic Stash / Warehouse grid (5x4 spaced glass tiles, smooth scroll, weight bar)
    /// - Full 2-way drag-and-drop (honors selected quantity), single-click select, double-click quick transfer,
    ///   and intra-grid rearrange.
    /// </summary>
    internal sealed class StashUi
    {
        private enum GridSide
        {
            None = 0,
            Player = 1,
            Stash = 2
        }

        private readonly struct StashBounds
        {
            public readonly float ScreenW;
            public readonly InventoryUiLayout.RectF Header;
            public readonly InventoryUiLayout.RectF PlayerPanel;
            public readonly InventoryUiLayout.RectF PlayerViewport;
            public readonly InventoryUiLayout.RectF PlayerScrollTrack;
            public readonly InventoryUiLayout.RectF CenterPanel;
            public readonly InventoryUiLayout.RectF StashPanel;
            public readonly InventoryUiLayout.RectF StashViewport;
            public readonly InventoryUiLayout.RectF StashScrollTrack;
            public readonly float CellSize;
            public readonly float SlotGap;

            public StashBounds(
                float screenW,
                InventoryUiLayout.RectF header,
                InventoryUiLayout.RectF playerPanel,
                InventoryUiLayout.RectF playerViewport,
                InventoryUiLayout.RectF playerScrollTrack,
                InventoryUiLayout.RectF centerPanel,
                InventoryUiLayout.RectF stashPanel,
                InventoryUiLayout.RectF stashViewport,
                InventoryUiLayout.RectF stashScrollTrack,
                float cellSize,
                float slotGap)
            {
                ScreenW = screenW;
                Header = header;
                PlayerPanel = playerPanel;
                PlayerViewport = playerViewport;
                PlayerScrollTrack = playerScrollTrack;
                CenterPanel = centerPanel;
                StashPanel = stashPanel;
                StashViewport = stashViewport;
                StashScrollTrack = stashScrollTrack;
                CellSize = cellSize;
                SlotGap = slotGap;
            }
        }

        private const int GridCols = 5;
        private const int VisibleRows = 4;
        private const float SlotGapPx = 8f;
        private const float DragThresholdPx = 6f;
        private const int DoubleClickMs = 350;
        private const float ScrollDampingRate = 16f;

        private static readonly string[] CategoryTabs = { "SEMUA", "SENJATA", "KONSUMSI", "LAINNYA" };

        private readonly InventoryService _inventory;
        private readonly ItemDefCatalog _catalog;
        private readonly EvoVLogger _logger;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();
        private readonly InteractiveOverlaySession _overlaySession = new InteractiveOverlaySession(openTimeScale: 1.0f);
        private readonly int[] _overlayHotbarScratch = new int[InventoryData.HotbarSize];
        private readonly List<int> _filteredPlayerSlots = new List<int>(InventoryData.MaxSlots);
        private readonly List<int> _filteredStashSlots = new List<int>(96);

        private readonly Func<StashContainerData> _getStash;
        private readonly Func<bool> _isBlocked;
        private readonly Func<int, int, int?, bool> _onTransferStashToPlayer;
        private readonly Func<int, int, int?, bool> _onTransferPlayerToStash;
        private readonly Func<int, int, bool> _onMoveStashSlot;
        private readonly Action _onTakeAll;
        private readonly Action _onClose;

        private bool _waitAcceptRelease;
        private int _activeTab;

        private float _playerTargetScroll;
        private float _playerCurrentScroll;
        private bool _draggingPlayerScrollbar;

        private float _stashTargetScroll;
        private float _stashCurrentScroll;
        private bool _draggingStashScrollbar;

        private long _lastScrollFrameMs;

        private GridSide _selectedSide;
        private int _selectedSlot = -1;
        private int _transferQty = 1;

        private GridSide _pressSide;
        private int _pressSlot = -1;
        private PointF _pressCursor;
        private bool _pressArmed;
        private GridSide _dragSide;
        private int _dragSlot = -1;
        private bool _leftHeldPrev;
        private GridSide _lastClickSide;
        private int _lastClickSlot = -1;
        private long _lastClickMs;

        private GridSide _hoverOccupiedSide;
        private int _hoverOccupiedSlot = -1;
        private GridSide _hoverCellSide;
        private int _hoverCellSlot = -1;

        private string _title = "STASH APARTEMEN";
        private string _panelLabel = "STASH APARTEMEN";
        private string _notice = string.Empty;
        private long _noticeUntilMs;
        private long _lastNowMs;

        public StashUi(
            InventoryService inventory,
            ItemDefCatalog catalog,
            Func<StashContainerData> getStash,
            Func<bool> isBlocked,
            Func<int, int, int?, bool> onTransferStashToPlayer,
            Func<int, int, int?, bool> onTransferPlayerToStash,
            Func<int, int, bool> onMoveStashSlot,
            Action onTakeAll,
            Action onClose,
            EvoVLogger logger = null)
        {
            _inventory = inventory;
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _getStash = getStash ?? throw new ArgumentNullException(nameof(getStash));
            _isBlocked = isBlocked;
            _onTransferStashToPlayer = onTransferStashToPlayer;
            _onTransferPlayerToStash = onTransferPlayerToStash;
            _onMoveStashSlot = onMoveStashSlot;
            _onTakeAll = onTakeAll;
            _onClose = onClose;
            _logger = logger;
        }

        public void SetTitle(string title, string panelLabel = null)
        {
            _title = string.IsNullOrWhiteSpace(title) ? "STASH APARTEMEN" : title;
            if (!string.IsNullOrWhiteSpace(panelLabel))
            {
                _panelLabel = panelLabel;
            }
            else if (_title.StartsWith("GUDANG", StringComparison.OrdinalIgnoreCase))
            {
                _panelLabel = "GUDANG STOK";
            }
            else
            {
                _panelLabel = "STASH APARTEMEN";
            }
        }

        public void Notify(string message, long nowMs, long durationMs = 2200)
        {
            _notice = message ?? string.Empty;
            _noticeUntilMs = nowMs + durationMs;
            _overlaySession.InvalidateState();
        }

        public void NotifyOverlayClosed()
        {
            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(_inventory?.OverlayBridge, OverlayInventorySnapshot.ClosedJson(true));
        }

        public void ResetInputState()
        {
            _ui.FlushAllTrackedSprites();
            _ui.ResetInputState();
            _activeTab = 0;
            _playerTargetScroll = 0f;
            _playerCurrentScroll = 0f;
            _draggingPlayerScrollbar = false;
            _stashTargetScroll = 0f;
            _stashCurrentScroll = 0f;
            _draggingStashScrollbar = false;
            _lastScrollFrameMs = 0;
            _selectedSide = GridSide.None;
            _selectedSlot = -1;
            _transferQty = 1;
            _pressSide = GridSide.None;
            _pressSlot = -1;
            _pressArmed = false;
            _dragSide = GridSide.None;
            _dragSlot = -1;
            _leftHeldPrev = false;
            _lastClickSide = GridSide.None;
            _lastClickSlot = -1;
            _lastClickMs = 0;
            _hoverOccupiedSide = GridSide.None;
            _hoverOccupiedSlot = -1;
            _hoverCellSide = GridSide.None;
            _hoverCellSlot = -1;
            _overlaySession.ResetCache();
            _waitAcceptRelease = true;
        }

        private string BuildOverlayStateJson(StashContainerData stash, long nowMs)
        {
            for (int i = 0; i < InventoryData.HotbarSize; i++)
            {
                _overlayHotbarScratch[i] = _inventory.GetHotbarSlot(i);
            }

            float weightGrams = stash.TotalWeightGrams(defName =>
                _catalog != null && _catalog.TryGet(defName, out ItemDef def) ? def.WeightGrams : 0f);

            var container = new OverlayContainerDescriptor
            {
                Mode = "stash",
                Title = _title,
                MaxSlots = stash.MaxSlots,
                WeightGrams = weightGrams,
                MaxWeightGrams = stash.MaxWeightGrams,
                SupportsPartial = true,
                NpcCash = -1,
                Notice = nowMs < _noticeUntilMs ? _notice : string.Empty,
                Items = stash.Items,
            };

            return OverlayInventorySnapshot.BuildOpenStateJson(
                _inventory.Inventory,
                _catalog,
                _inventory.GetCashTotal(),
                _inventory.CurrentBankBalance,
                _inventory.EquippedSlotIndex,
                _overlayHotbarScratch,
                container);
        }

        private bool DrainOverlayCommands(OverlayBridgeServer bridge)
        {
            bool mutated = false;
            while (bridge.TryDequeueCommand(out string cmd))
            {
                if (string.IsNullOrWhiteSpace(cmd) || !InventoryService.TryReadJsonString(cmd, "action", out string action))
                {
                    continue;
                }

                if (string.Equals(action, "close", StringComparison.OrdinalIgnoreCase))
                {
                    _onClose?.Invoke();
                    return true;
                }

                if (string.Equals(action, "take_all", StringComparison.OrdinalIgnoreCase))
                {
                    _onTakeAll?.Invoke();
                    mutated = true;
                    continue;
                }

                if (string.Equals(action, "transfer_to_container", StringComparison.OrdinalIgnoreCase))
                {
                    if (InventoryService.TryReadJsonInt(cmd, "from", out int fromSlot))
                    {
                        int toSlot = InventoryService.TryReadJsonInt(cmd, "to", out int parsedTo) ? parsedTo : -1;
                        int? amount = InventoryService.TryReadJsonInt(cmd, "amount", out int parsedAmt) && parsedAmt > 0
                            ? parsedAmt
                            : (int?)null;
                        if (_onTransferPlayerToStash != null && _onTransferPlayerToStash(fromSlot, toSlot, amount))
                        {
                            mutated = true;
                        }
                    }
                    continue;
                }

                if (string.Equals(action, "transfer_to_player", StringComparison.OrdinalIgnoreCase))
                {
                    if (InventoryService.TryReadJsonInt(cmd, "from", out int fromSlot))
                    {
                        int toSlot = InventoryService.TryReadJsonInt(cmd, "to", out int parsedTo) ? parsedTo : -1;
                        int? amount = InventoryService.TryReadJsonInt(cmd, "amount", out int parsedAmt) && parsedAmt > 0
                            ? parsedAmt
                            : (int?)null;
                        if (_onTransferStashToPlayer != null && _onTransferStashToPlayer(fromSlot, toSlot, amount))
                        {
                            mutated = true;
                        }
                    }
                    continue;
                }

                if (string.Equals(action, "move_player", StringComparison.OrdinalIgnoreCase))
                {
                    if (InventoryService.TryReadJsonInt(cmd, "from", out int fromSlot)
                        && InventoryService.TryReadJsonInt(cmd, "to", out int toSlot)
                        && _inventory.MoveSlot(fromSlot, toSlot))
                    {
                        mutated = true;
                    }
                    continue;
                }

                if (string.Equals(action, "move_container", StringComparison.OrdinalIgnoreCase))
                {
                    if (InventoryService.TryReadJsonInt(cmd, "from", out int fromSlot)
                        && InventoryService.TryReadJsonInt(cmd, "to", out int toSlot)
                        && _onMoveStashSlot != null
                        && _onMoveStashSlot(fromSlot, toSlot))
                    {
                        mutated = true;
                    }
                }
            }

            if (mutated)
            {
                _overlaySession.InvalidateState();
            }

            return false;
        }

        public void UpdateAndDraw(long nowMs)
        {
            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease, useVirtualCursor: true);

            if (EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.FrontendPauseAlternate))
            {
                _ui.FlushAllTrackedSprites();
                _onClose?.Invoke();
                return;
            }

            if (_isBlocked != null && _isBlocked())
            {
                _ui.FlushAllTrackedSprites();
                _onClose?.Invoke();
                return;
            }

            StashContainerData stash = _getStash();
            if (stash == null)
            {
                _ui.FlushAllTrackedSprites();
                _onClose?.Invoke();
                return;
            }

            _lastNowMs = nowMs;
            OverlayBridgeServer bridge = _inventory?.OverlayBridge;
            if (bridge != null && bridge.HasConnectedClients)
            {
                _overlaySession.ApplyGameState(true);
                if (DrainOverlayCommands(bridge))
                {
                    return;
                }

                if (!_waitAcceptRelease && stash.Items.Count > 0 && EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.Jump))
                {
                    _onTakeAll?.Invoke();
                    _overlaySession.InvalidateState();
                }

                float screenW = 1080f * Math.Max(1f, GameScreen.AspectRatio);
                int cx = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.X / screenW) * 10000f), 0, 10000);
                int cy = EvoVMath.ClampInt((int)Math.Round((_ui.Cursor.Y / 1080f) * 10000f), 0, 10000);
                bool lbtn = _ui.LeftPressed;
                bool rbtn = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorCancel);
                int wheel = _ui.ScrollUp ? 120 : (_ui.ScrollDown ? -120 : 0);

                _overlaySession.SyncState(bridge, nowMs, () => BuildOverlayStateJson(stash, nowMs));
                _overlaySession.SyncCursor(bridge, nowMs, cx, cy, lbtn, rbtn, wheel);
                return;
            }

            _overlaySession.ApplyGameState(false);
            _overlaySession.NotifyClosedIfNeeded(bridge, OverlayInventorySnapshot.ClosedJson(true));

            float dtSeconds = _lastScrollFrameMs > 0
                ? EvoVMath.ClampFloat((nowMs - _lastScrollFrameMs) / 1000f, 0.001f, 0.05f)
                : (1f / 60f);
            _lastScrollFrameMs = nowMs;

            StashBounds layout = ComputeStashBounds(GameScreen.AspectRatio);

            UiKit.Backdrop(_ui, layout.ScreenW);

            if (DrawHeader(layout.Header))
            {
                _ui.FlushAllTrackedSprites();
                return;
            }

            ValidateSelection(stash);

            _hoverOccupiedSide = GridSide.None;
            _hoverOccupiedSlot = -1;
            _hoverCellSide = GridSide.None;
            _hoverCellSlot = -1;

            DrawPlayerPanel(layout, dtSeconds);
            DrawCenterControlPanel(layout.CenterPanel, stash);
            DrawStashPanel(layout, stash, dtSeconds);

            DrawNoticeToast(layout);

            HandlePointerGestures(stash, nowMs);
            DrawDragGhost(stash);
            _ui.DrawCursorOverlay(InventorySlotPainter.GetCursorIconPath(_catalog?.CatalogPath));
            _ui.FlushStaleSprites();
        }

        private static StashBounds ComputeStashBounds(float aspectRatio)
        {
            float screenW = InventoryUiLayout.NormalizeScreenWidth(aspectRatio);

            const float headerH = 50f;
            const float headerGap = 14f;
            const float panelGap = 14f;
            const float panelPad = 14f;
            const float subHeaderH = 56f;
            const float scrollGap = 8f;
            const float scrollW = 5f;
            const float centerW = 248f;

            float totalW = Math.Min(1380f, Math.Max(920f, screenW - 64f));
            float sideW = (float)Math.Floor((totalW - centerW - panelGap * 2f) * 0.5f);
            float actualTotalW = sideW * 2f + centerW + panelGap * 2f;

            float viewportAvailW = sideW - panelPad * 2f - scrollGap - scrollW;
            float cellSize = (float)Math.Floor((viewportAvailW - SlotGapPx * (GridCols - 1)) / GridCols);
            float exactGridW = cellSize * GridCols + SlotGapPx * (GridCols - 1);
            float exactGridH = cellSize * VisibleRows + SlotGapPx * (VisibleRows - 1);
            float mainPanelH = subHeaderH + exactGridH + panelPad + 4f;

            float totalH = headerH + headerGap + mainPanelH;
            float startX = Math.Max(20f, (float)Math.Floor((screenW - actualTotalW) * 0.5f));
            float startY = Math.Max(24f, (float)Math.Floor((1080f - totalH) * 0.5f));

            var header = new InventoryUiLayout.RectF(startX, startY, actualTotalW, headerH);
            float mainY = startY + headerH + headerGap;

            var playerPanel = new InventoryUiLayout.RectF(startX, mainY, sideW, mainPanelH);
            float playerVpX = playerPanel.X + (float)Math.Floor((sideW - (exactGridW + scrollGap + scrollW)) * 0.5f);
            float vpY = mainY + subHeaderH;
            var playerViewport = new InventoryUiLayout.RectF(playerVpX, vpY, exactGridW, exactGridH);
            var playerScrollTrack = new InventoryUiLayout.RectF(playerViewport.Right + scrollGap, vpY, scrollW, exactGridH);

            var centerPanel = new InventoryUiLayout.RectF(playerPanel.Right + panelGap, mainY, centerW, mainPanelH);

            var stashPanel = new InventoryUiLayout.RectF(centerPanel.Right + panelGap, mainY, sideW, mainPanelH);
            float stashVpX = stashPanel.X + (float)Math.Floor((sideW - (exactGridW + scrollGap + scrollW)) * 0.5f);
            var stashViewport = new InventoryUiLayout.RectF(stashVpX, vpY, exactGridW, exactGridH);
            var stashScrollTrack = new InventoryUiLayout.RectF(stashViewport.Right + scrollGap, vpY, scrollW, exactGridH);

            return new StashBounds(
                screenW,
                header,
                playerPanel,
                playerViewport,
                playerScrollTrack,
                centerPanel,
                stashPanel,
                stashViewport,
                stashScrollTrack,
                cellSize,
                SlotGapPx);
        }

        private bool DrawHeader(InventoryUiLayout.RectF header)
        {
            InventoryPalette.DrawGlassPanel(_ui, header.X, header.Y, header.W, header.H);

            const float btnH = 32f;
            float btnY = header.Y + (header.H - btnH) * 0.5f;
            if (UiKit.BackButton(_ui, header.X + 10f, btnY, btnH, out float backW, allowClick: !_waitAcceptRelease))
            {
                EvoVNatives.PlaySoundFrontend(-1, "BACK", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                _onClose?.Invoke();
                return true;
            }

            float divX = header.X + 10f + backW + 6f;
            _ui.DrawRect(divX, header.Y + (header.H - 22f) * 0.5f, 1f, 22f, UiColors.Divider);

            // Inline category pills aligned to the right side of the header (matching InventoryUi)
            const float pillH = 28f;
            const float pillGap = 6f;
            float pillY = header.Y + (header.H - pillH) * 0.5f;
            float totalTabsW = 0f;
            float[] tabWidths = new float[CategoryTabs.Length];
            for (int i = 0; i < CategoryTabs.Length; i++)
            {
                float tw = _ui.MeasureTextWidth(CategoryTabs[i], 0.21f, Font.ChaletLondon);
                tabWidths[i] = Math.Max(56f, tw + 20f);
                totalTabsW += tabWidths[i] + (i > 0 ? pillGap : 0f);
            }

            float tabsStartX = header.Right - 14f - totalTabsW;
            float titleX = divX + 12f;
            float titleMaxW = Math.Max(120f, tabsStartX - titleX - 16f);
            string fittedTitle = _ui.FitTextWithEllipsis(_title, titleMaxW, 0.35f, Font.ChaletComprimeCologne);
            _ui.DrawTextCenteredY(fittedTitle, titleX, header.Y, header.H, 0.35f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            float tabX = tabsStartX;
            for (int i = 0; i < CategoryTabs.Length; i++)
            {
                float tw = tabWidths[i];
                bool active = i == _activeTab;
                bool hovered = _ui.Hit(tabX, pillY, tw, pillH);

                Color pillBg = active
                    ? UiColors.AccentSoft
                    : (hovered ? UiColors.SlotHover : UiColors.Slot);
                Color pillBorder = active
                    ? UiColors.Accent
                    : (hovered ? UiColors.GlassBorderHover : UiColors.GlassBorder);
                Color pillFg = active
                    ? UiColors.Accent
                    : (hovered ? UiColors.Text : UiColors.TextSecondary);

                _ui.DrawRect(tabX, pillY, tw, pillH, pillBg);
                _ui.DrawOutline(tabX, pillY, tw, pillH, 1f, pillBorder);
                _ui.DrawTextCenteredY(CategoryTabs[i], tabX + tw * 0.5f, pillY, pillH, 0.21f, pillFg, Alignment.Center, Font.ChaletLondon);

                if (hovered && _ui.LeftJustPressed && _activeTab != i)
                {
                    _activeTab = i;
                    _playerTargetScroll = 0f;
                    _playerCurrentScroll = 0f;
                    _stashTargetScroll = 0f;
                    _stashCurrentScroll = 0f;
                    EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
                }

                tabX += tw + pillGap;
            }

            return false;
        }

        private void DrawPlayerPanel(StashBounds layout, float dtSeconds)
        {
            InventoryUiLayout.RectF panel = layout.PlayerPanel;
            InventoryPalette.DrawGlassPanel(_ui, panel.X, panel.Y, panel.W, panel.H);

            int maxSlots = _inventory?.Inventory.EffectiveMaxSlots ?? InventoryData.MaxSlots;
            int occupiedCount = _inventory?.Inventory.Items.Count ?? 0;
            float totalKg = (_inventory?.Inventory.TotalWeightGrams() ?? 0f) / 1000f;
            float maxKg = InventoryData.MaxWeightKg;
            float fraction = Math.Max(0f, Math.Min(1f, totalKg / maxKg));

            DrawPanelSubHeader(
                layout.PlayerViewport.X,
                layout.PlayerScrollTrack.Right,
                panel.Y,
                "TAS ANDA",
                string.Format(CultureInfo.InvariantCulture, "{0}/{1} SLOT", occupiedCount, maxSlots),
                string.Format(CultureInfo.InvariantCulture, "{0:0.0}/{1:0} kg", totalKg, maxKg),
                fraction,
                UiColors.Success);

            bool unfiltered = _activeTab == 0;
            _filteredPlayerSlots.Clear();
            if (!unfiltered && _inventory != null)
            {
                for (int s = 0; s < maxSlots; s++)
                {
                    InventoryItem it = _inventory.Inventory.GetSlot(s);
                    if (it != null && _catalog.TryGet(it.DefName, out ItemDef def) && MatchesCategory(def))
                    {
                        _filteredPlayerSlots.Add(s);
                    }
                }
            }

            DrawSpacedGlassGrid(
                GridSide.Player,
                panel,
                layout.PlayerViewport,
                layout.PlayerScrollTrack,
                layout.CellSize,
                layout.SlotGap,
                maxSlots,
                unfiltered ? null : _filteredPlayerSlots,
                slot => _inventory?.Inventory.GetSlot(slot),
                ref _playerTargetScroll,
                ref _playerCurrentScroll,
                ref _draggingPlayerScrollbar,
                dtSeconds);
        }

        private void DrawStashPanel(StashBounds layout, StashContainerData stash, float dtSeconds)
        {
            InventoryUiLayout.RectF panel = layout.StashPanel;
            InventoryPalette.DrawGlassPanel(_ui, panel.X, panel.Y, panel.W, panel.H);

            int maxSlots = stash.MaxSlots;
            int occupiedCount = stash.Items?.Count ?? 0;
            float stashKg = stash.TotalWeightGrams(ResolveWeight) / 1000f;
            float maxKg = Math.Max(1f, stash.MaxWeightKg);
            float fraction = Math.Max(0f, Math.Min(1f, stashKg / maxKg));

            DrawPanelSubHeader(
                layout.StashViewport.X,
                layout.StashScrollTrack.Right,
                panel.Y,
                _panelLabel,
                string.Format(CultureInfo.InvariantCulture, "{0}/{1} SLOT", occupiedCount, maxSlots),
                string.Format(CultureInfo.InvariantCulture, "{0:0.0}/{1:0} kg", stashKg, maxKg),
                fraction,
                UiColors.Accent);

            bool unfiltered = _activeTab == 0;
            _filteredStashSlots.Clear();
            if (!unfiltered)
            {
                for (int s = 0; s < maxSlots; s++)
                {
                    InventoryItem it = stash.GetSlot(s);
                    if (it != null && _catalog.TryGet(it.DefName, out ItemDef def) && MatchesCategory(def))
                    {
                        _filteredStashSlots.Add(s);
                    }
                }
            }

            DrawSpacedGlassGrid(
                GridSide.Stash,
                panel,
                layout.StashViewport,
                layout.StashScrollTrack,
                layout.CellSize,
                layout.SlotGap,
                maxSlots,
                unfiltered ? null : _filteredStashSlots,
                slot => stash.GetSlot(slot),
                ref _stashTargetScroll,
                ref _stashCurrentScroll,
                ref _draggingStashScrollbar,
                dtSeconds);
        }

        private void DrawPanelSubHeader(
            float leftX,
            float rightX,
            float panelY,
            string title,
            string slotSummary,
            string weightText,
            float weightFraction,
            Color accentColor)
        {
            float row1Y = panelY + 12f;
            _ui.DrawText(title, leftX, row1Y, 0.25f, UiColors.Text, Alignment.Left, Font.ChaletComprimeCologne);

            // Right side: weight bar + weight text + slot count
            const float barW = 92f;
            const float barH = 5f;
            float barX = rightX - barW;
            float barY = panelY + 36f;

            Color barColor = weightFraction >= 0.85f ? UiColors.Warning : accentColor;
            _ui.DrawText(weightText, rightX, row1Y + 2f, 0.19f, UiColors.TextSecondary, Alignment.Right, Font.ChaletLondon);
            UiKit.ProgressBar(_ui, barX, barY, barW, barH, weightFraction, fillColor: barColor);

            _ui.DrawText(slotSummary, leftX, panelY + 32f, 0.18f, UiColors.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawRect(leftX, panelY + 48f, rightX - leftX, 1f, UiColors.Divider);
        }

        private void DrawCenterControlPanel(InventoryUiLayout.RectF panel, StashContainerData stash)
        {
            InventoryPalette.DrawGlassPanel(_ui, panel.X, panel.Y, panel.W, panel.H);

            const float pad = 14f;
            float ix = panel.X + pad;
            float iw = panel.W - pad * 2f;
            float curY = panel.Y + 14f;

            _ui.DrawText("JUMLAH TRANSFER", panel.X + panel.W * 0.5f, curY, 0.22f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
            curY += 24f;
            _ui.DrawRect(ix, curY, iw, 1f, UiColors.Divider);
            curY += 12f;

            InventoryItem selItem = GetSelectedItem(stash);
            ItemDef selDef = null;
            bool hasSelection = selItem != null && _catalog.TryGet(selItem.DefName, out selDef);
            int maxQty = hasSelection ? Math.Max(1, selItem.Amount) : 1;
            _transferQty = Math.Max(1, Math.Min(maxQty, _transferQty));

            // 1. Selected item hero preview box
            const float heroH = 128f;
            _ui.DrawRect(ix, curY, iw, heroH, UiColors.GlassSlotBg);
            _ui.DrawOutline(ix, curY, iw, heroH, 1f, hasSelection ? UiColors.GlassBorderHover : UiColors.Divider);

            if (hasSelection && selDef != null)
            {
                const float iconSize = 58f;
                float iconX = ix + (iw - iconSize) * 0.5f;
                float iconY = curY + 10f;
                string iconPath = InventorySlotPainter.GetIconPath(selDef, _catalog?.CatalogPath);
                InventorySlotPainter.DrawItemIcon(_ui, selDef, iconX, iconY, iconSize, InventoryPalette.White, iconPath);

                string fittedName = _ui.FitTextWithEllipsis(selDef.Label, iw - 14f, 0.22f, Font.ChaletLondon);
                _ui.DrawText(fittedName, ix + iw * 0.5f, curY + 74f, 0.22f, UiColors.Text, Alignment.Center, Font.ChaletLondon);

                string sideTag = _selectedSide == GridSide.Player ? "DARI TAS" : "DARI GUDANG";
                Color sideCol = _selectedSide == GridSide.Player ? UiColors.Accent : UiColors.Success;
                float unitKg = selDef.WeightGrams / 1000f;
                string meta = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}  |  x{1} ({2:0.0} kg)",
                    sideTag,
                    selItem.Amount,
                    unitKg * _transferQty);
                string fittedMeta = _ui.FitTextWithEllipsis(meta, iw - 12f, 0.17f, Font.ChaletLondon);
                _ui.DrawText(fittedMeta, ix + iw * 0.5f, curY + 99f, 0.17f, sideCol, Alignment.Center, Font.ChaletLondon);
            }
            else
            {
                _ui.DrawText("PILIH ITEM", ix + iw * 0.5f, curY + 38f, 0.26f, UiColors.TextSecondary, Alignment.Center, Font.ChaletComprimeCologne);
                _ui.DrawText("Klik item di kiri/kanan", ix + iw * 0.5f, curY + 70f, 0.18f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
                _ui.DrawText("atau drag langsung", ix + iw * 0.5f, curY + 88f, 0.18f, UiColors.TextMuted, Alignment.Center, Font.ChaletLondon);
            }

            curY += heroH + 14f;

            // 2. Quantity stepper row: [-] [ 12 ] [+]
            const float stepH = 40f;
            const float stepBtnW = 42f;
            const float stepGap = 6f;
            float numW = iw - stepBtnW * 2f - stepGap * 2f;
            float numX = ix + stepBtnW + stepGap;
            float plusX = numX + numW + stepGap;

            bool canDec = hasSelection && _transferQty > 1;
            bool canInc = hasSelection && _transferQty < maxQty;

            if (DrawMiniButton(ix, curY, stepBtnW, stepH, "-", canDec, highlightBorder: UiColors.Accent))
            {
                _transferQty = Math.Max(1, _transferQty - 1);
                EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }

            bool hoverQtyBox = _ui.Hit(numX, curY, numW, stepH);
            _ui.DrawRect(numX, curY, numW, stepH, UiColors.GlassSlotBg);
            _ui.DrawOutline(numX, curY, numW, stepH, 1f, hoverQtyBox && hasSelection ? UiColors.Accent : UiColors.GlassBorder);
            string qtyDisplay = hasSelection ? _transferQty.ToString(CultureInfo.InvariantCulture) : "-";
            _ui.DrawTextCenteredY(qtyDisplay, numX + numW * 0.5f, curY, stepH, 0.34f, hasSelection ? UiColors.Text : UiColors.TextMuted, Alignment.Center, Font.ChaletComprimeCologne);

            if (hoverQtyBox && hasSelection)
            {
                if (_ui.ScrollUp && _transferQty < maxQty)
                {
                    _transferQty++;
                }
                else if (_ui.ScrollDown && _transferQty > 1)
                {
                    _transferQty--;
                }
            }

            if (DrawMiniButton(plusX, curY, stepBtnW, stepH, "+", canInc, highlightBorder: UiColors.Success))
            {
                _transferQty = Math.Min(maxQty, _transferQty + 1);
                EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }

            curY += stepH + 8f;

            // 3. Quick quantity presets: [1] [5] [1/2] [MAX]
            const float presetH = 28f;
            const float presetGap = 5f;
            float presetW = (float)Math.Floor((iw - presetGap * 3f) / 4f);
            int halfQty = Math.Max(1, maxQty / 2);

            if (DrawPresetPill(ix, curY, presetW, presetH, "1", hasSelection, hasSelection && _transferQty == 1))
            {
                _transferQty = 1;
                EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }
            if (DrawPresetPill(ix + (presetW + presetGap), curY, presetW, presetH, "5", hasSelection && maxQty >= 2, hasSelection && _transferQty == Math.Min(5, maxQty) && maxQty >= 5))
            {
                _transferQty = Math.Min(5, maxQty);
                EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }
            if (DrawPresetPill(ix + (presetW + presetGap) * 2f, curY, presetW, presetH, "1/2", hasSelection && maxQty >= 2, hasSelection && _transferQty == halfQty && maxQty >= 2))
            {
                _transferQty = halfQty;
                EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }
            if (DrawPresetPill(ix + (presetW + presetGap) * 3f, curY, iw - (presetW + presetGap) * 3f, presetH, "MAX", hasSelection, hasSelection && _transferQty == maxQty))
            {
                _transferQty = maxQty;
                EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
            }

            curY += presetH + 14f;

            // 4. Primary transfer button
            const float actionH = 42f;
            if (hasSelection && _selectedSide == GridSide.Player)
            {
                string lbl = $"SIMPAN x{_transferQty}";
                if (DrawActionButton(ix, curY, iw, actionH, lbl, UiColors.AccentSoft, UiColors.Accent, true, UiColors.Accent))
                {
                    ExecuteSelectedTransfer(stash);
                }
            }
            else if (hasSelection && _selectedSide == GridSide.Stash)
            {
                string lbl = $"AMBIL x{_transferQty}";
                Color matchaBg = Color.FromArgb(46, UiColors.Success.R, UiColors.Success.G, UiColors.Success.B);
                if (DrawActionButton(ix, curY, iw, actionH, lbl, matchaBg, UiColors.Success, true, UiColors.Success))
                {
                    ExecuteSelectedTransfer(stash);
                }
            }
            else
            {
                DrawActionButton(ix, curY, iw, actionH, "PILIH ITEM DULU", UiColors.Slot, UiColors.TextMuted, false, UiColors.GlassBorder);
            }

            // 5. Bottom utility: AMBIL SEMUA + hint
            const float takeAllH = 38f;
            float takeAllY = panel.Bottom - pad - takeAllH;
            _ui.DrawRect(ix, takeAllY - 12f, iw, 1f, UiColors.Divider);

            bool hasStashItems = stash.Items != null && stash.Items.Count > 0;
            if (DrawActionButton(
                ix,
                takeAllY,
                iw,
                takeAllH,
                "AMBIL SEMUA",
                hasStashItems ? UiColors.SlotHover : UiColors.Slot,
                hasStashItems ? UiColors.Text : UiColors.TextMuted,
                hasStashItems,
                UiColors.Accent))
            {
                _onTakeAll?.Invoke();
                _selectedSide = GridSide.None;
                _selectedSlot = -1;
            }
        }

        private void ExecuteSelectedTransfer(StashContainerData stash)
        {
            if (_selectedSlot < 0)
            {
                return;
            }

            int qty = Math.Max(1, _transferQty);
            if (_selectedSide == GridSide.Player)
            {
                if (_onTransferPlayerToStash != null && _onTransferPlayerToStash(_selectedSlot, -1, qty))
                {
                    InventoryItem rem = _inventory?.Inventory.GetSlot(_selectedSlot);
                    if (rem == null || rem.Amount <= 0)
                    {
                        _selectedSide = GridSide.None;
                        _selectedSlot = -1;
                        _transferQty = 1;
                    }
                    else
                    {
                        _transferQty = Math.Min(_transferQty, rem.Amount);
                    }
                }
            }
            else if (_selectedSide == GridSide.Stash)
            {
                if (_onTransferStashToPlayer != null && _onTransferStashToPlayer(_selectedSlot, -1, qty))
                {
                    InventoryItem rem = stash.GetSlot(_selectedSlot);
                    if (rem == null || rem.Amount <= 0)
                    {
                        _selectedSide = GridSide.None;
                        _selectedSlot = -1;
                        _transferQty = 1;
                    }
                    else
                    {
                        _transferQty = Math.Min(_transferQty, rem.Amount);
                    }
                }
            }
        }

        private void DrawSpacedGlassGrid(
            GridSide side,
            InventoryUiLayout.RectF panel,
            InventoryUiLayout.RectF viewport,
            InventoryUiLayout.RectF scrollTrack,
            float cellSize,
            float slotGap,
            int maxSlots,
            List<int> filteredSlots,
            Func<int, InventoryItem> getSlot,
            ref float targetScrollRow,
            ref float currentScrollRow,
            ref bool draggingTrack,
            float dtSeconds)
        {
            bool unfiltered = filteredSlots == null;
            int totalCells = unfiltered
                ? maxSlots
                : Math.Max(GridCols * VisibleRows, ((filteredSlots.Count + GridCols - 1) / GridCols) * GridCols);
            int totalRows = Math.Max(VisibleRows, (totalCells + GridCols - 1) / GridCols);
            int maxScroll = Math.Max(0, totalRows - VisibleRows);

            bool pointerOverPanel = _ui.Hit(panel.X, panel.Y, panel.W, panel.H);
            if (maxScroll > 0 && pointerOverPanel)
            {
                if (_ui.ScrollUp)
                {
                    targetScrollRow = EvoVMath.ClampFloat(targetScrollRow - 1f, 0f, maxScroll);
                }
                else if (_ui.ScrollDown)
                {
                    targetScrollRow = EvoVMath.ClampFloat(targetScrollRow + 1f, 0f, maxScroll);
                }
            }

            targetScrollRow = EvoVMath.ClampFloat(targetScrollRow, 0f, maxScroll);
            currentScrollRow = EvoVMath.ClampFloat(
                InventoryUiLayout.StepSmoothScroll(currentScrollRow, targetScrollRow, dtSeconds, ScrollDampingRate),
                0f,
                maxScroll);

            float rowPitch = cellSize + slotGap;
            float clipTop = viewport.Y;
            float clipBottom = viewport.Bottom;

            int firstRow = Math.Max(0, (int)Math.Floor(currentScrollRow));
            int lastRow = Math.Min(totalRows - 1, (int)Math.Ceiling(currentScrollRow + VisibleRows));

            for (int row = firstRow; row <= lastRow; row++)
            {
                float sy = clipTop + (row - currentScrollRow) * rowPitch;
                InventoryUiLayout.ComputeClippedRowVisuals(
                    sy,
                    cellSize,
                    clipTop,
                    clipBottom,
                    out float cy,
                    out float ch,
                    out float rowAlpha,
                    out bool drawContent);
                if (ch <= 0.5f || rowAlpha <= 0.02f)
                {
                    continue;
                }

                for (int col = 0; col < GridCols; col++)
                {
                    int cellIdx = row * GridCols + col;
                    int realSlot = unfiltered
                        ? (cellIdx < maxSlots ? cellIdx : -1)
                        : (cellIdx < filteredSlots.Count ? filteredSlots[cellIdx] : -1);

                    float sx = viewport.X + col * (cellSize + slotGap);
                    InventoryItem item = realSlot >= 0 ? getSlot(realSlot) : null;
                    bool hovered = drawContent && _ui.Hit(sx, cy, cellSize, ch);

                    if (hovered && realSlot >= 0)
                    {
                        _hoverCellSide = side;
                        _hoverCellSlot = realSlot;
                        if (item != null)
                        {
                            _hoverOccupiedSide = side;
                            _hoverOccupiedSlot = realSlot;
                        }
                    }

                    bool isSelected = realSlot >= 0 && _selectedSide == side && _selectedSlot == realSlot;
                    bool isDragged = realSlot >= 0 && _dragSide == side && _dragSlot == realSlot;
                    bool isDropTarget = hovered && _dragSide != GridSide.None && realSlot >= 0 && !isDragged;
                    bool isEquipped = side == GridSide.Player && realSlot >= 0 && _inventory != null && _inventory.IsSlotEquipped(realSlot);
                    int hotbarNumber = side == GridSide.Player && realSlot >= 0 ? FindPlayerHotbarNumber(realSlot) : 0;

                    if (item == null)
                    {
                        Color emptyFill = ScaleAlpha(isDropTarget ? InventoryPalette.SlotHover : InventoryPalette.EmptySlot, rowAlpha);
                        _ui.DrawRect(sx, cy, cellSize, ch, emptyFill);
                        if (ch > 3f)
                        {
                            Color emptyBorder = isDropTarget ? InventoryPalette.Accent : UiColors.Divider;
                            _ui.DrawOutline(sx, cy, cellSize, ch, isDropTarget ? 1.5f : 1f, ScaleAlpha(emptyBorder, rowAlpha));
                        }
                        continue;
                    }

                    Color cellFill = ScaleAlpha(
                        isSelected
                            ? InventoryPalette.SlotActive
                            : (hovered ? InventoryPalette.SlotHover : UiColors.GlassSlotBg),
                        rowAlpha);
                    _ui.DrawRect(sx, cy, cellSize, ch, cellFill);

                    if (ch > 4f)
                    {
                        if (isSelected)
                        {
                            _ui.DrawOutline(sx, cy, cellSize, ch, 2f, ScaleAlpha(InventoryPalette.Accent, rowAlpha));
                        }
                        else if (isDropTarget)
                        {
                            _ui.DrawOutline(sx, cy, cellSize, ch, 2f, ScaleAlpha(InventoryPalette.Success, rowAlpha));
                        }
                        else if (isEquipped)
                        {
                            _ui.DrawOutline(sx, cy, cellSize, ch, 2f, ScaleAlpha(InventoryPalette.Success, rowAlpha));
                        }
                        else if (hovered)
                        {
                            _ui.DrawOutline(sx, cy, cellSize, ch, 1f, ScaleAlpha(UiColors.GlassBorderHover, rowAlpha));
                        }
                        else
                        {
                            _ui.DrawOutline(sx, cy, cellSize, ch, 1f, ScaleAlpha(UiColors.GlassBorder, rowAlpha));
                        }
                    }

                    if (!drawContent)
                    {
                        continue;
                    }

                    if (!_catalog.TryGet(item.DefName, out ItemDef def))
                    {
                        _ui.DrawTextCenteredY("?", sx + cellSize * 0.5f, sy, cellSize, 0.32f, ScaleAlpha(InventoryPalette.TextSecondary, rowAlpha), Alignment.Center, Font.ChaletLondon);
                        continue;
                    }

                    if (InventoryUiLayout.ComputeClippedIconBox(
                        sx,
                        sy,
                        cellSize,
                        cy,
                        ch,
                        0.58f,
                        out float iconX,
                        out float iconY,
                        out float iconSize,
                        out float iconAlpha))
                    {
                        Color iconTint = ScaleAlpha(
                            isDragged ? Color.FromArgb(90, 255, 255, 255) : InventoryPalette.White,
                            rowAlpha * iconAlpha);
                        string iconPath = InventorySlotPainter.GetIconPath(def, _catalog?.CatalogPath);
                        InventorySlotPainter.DrawItemIcon(_ui, def, iconX, iconY, iconSize, iconTint, iconPath);
                    }

                    // Top-left hotbar chip (matching InventoryUi)
                    if (hotbarNumber > 0 && sy + 5f >= clipTop && sy + 22f <= clipBottom)
                    {
                        const float hbSize = 17f;
                        _ui.DrawRect(sx + 5f, sy + 5f, hbSize, hbSize, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawOutline(sx + 5f, sy + 5f, hbSize, hbSize, 1f, ScaleAlpha(UiColors.GlassBorder, rowAlpha));
                        _ui.DrawTextCenteredY(hotbarNumber.ToString(CultureInfo.InvariantCulture), sx + 5f + hbSize * 0.5f, sy + 5f, hbSize, 0.16f, ScaleAlpha(InventoryPalette.Accent, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }

                    // Top-right equipped status dot
                    if (isEquipped && sy + 5f >= clipTop && sy + 20f <= clipBottom)
                    {
                        _ui.DrawRect(sx + cellSize - 11f, sy + 5f, 6f, 6f, ScaleAlpha(InventoryPalette.Success, rowAlpha));
                    }

                    // Bottom-right quantity badge (matching InventoryUi)
                    if (sy + cellSize - 23f >= clipTop && sy + cellSize - 4f <= clipBottom)
                    {
                        DrawCellQtyBadge(def, item.Amount, sx, sy, cellSize, rowAlpha);
                    }

                    // Bottom-left weapon ammo badge
                    if (def.IsWeaponType && item.Ammo > 0 && sy + cellSize - 22f >= clipTop && sy + cellSize - 4f <= clipBottom)
                    {
                        string ammoText = item.Ammo.ToString(CultureInfo.InvariantCulture);
                        float aw = Math.Max(22f, _ui.MeasureTextWidth(ammoText, 0.17f, Font.ChaletLondon) + 10f);
                        const float ah = 18f;
                        _ui.DrawRect(sx + 4f, sy + cellSize - ah - 4f, aw, ah, ScaleAlpha(InventoryPalette.BadgeBg, rowAlpha));
                        _ui.DrawTextCenteredY(ammoText, sx + 4f + aw * 0.5f, sy + cellSize - ah - 4f, ah, 0.17f, ScaleAlpha(InventoryPalette.Accent, rowAlpha), Alignment.Center, Font.ChaletLondon);
                    }
                }
            }

            DrawScrollbar(scrollTrack, currentScrollRow, totalRows, maxScroll, ref targetScrollRow, ref draggingTrack);
        }

        private void DrawCellQtyBadge(ItemDef def, int amount, float sx, float sy, float cellSize, float alpha)
        {
            if (def == null || amount <= 1)
            {
                return;
            }

            string qtyText = def.IsMoneyItem ? InventoryPalette.Cash(amount) : $"x{amount}";
            float qw = Math.Max(22f, _ui.MeasureTextWidth(qtyText, 0.17f, Font.ChaletLondon) + 10f);
            const float qh = 18f;
            float qx = sx + cellSize - qw - 4f;
            float qy = sy + cellSize - qh - 4f;
            Color qtyCol = def.IsMoneyItem ? UiColors.Success : InventoryPalette.Text;
            _ui.DrawRect(qx, qy, qw, qh, ScaleAlpha(InventoryPalette.BadgeBg, alpha));
            _ui.DrawTextCenteredY(qtyText, qx + qw * 0.5f, qy, qh, 0.17f, ScaleAlpha(qtyCol, alpha), Alignment.Center, Font.ChaletLondon);
        }

        private void DrawScrollbar(
            InventoryUiLayout.RectF track,
            float currentScroll,
            int totalRows,
            int maxScroll,
            ref float targetScroll,
            ref bool dragging)
        {
            if (maxScroll <= 0)
            {
                dragging = false;
                return;
            }

            _ui.DrawRect(track.X, track.Y, track.W, track.H, InventoryPalette.EmptySlot);

            float thumbH = Math.Max(34f, track.H * (VisibleRows / (float)Math.Max(1, totalRows)));
            float travel = Math.Max(1f, track.H - thumbH);
            float thumbY = track.Y + travel * EvoVMath.ClampFloat(currentScroll / maxScroll, 0f, 1f);

            bool hitTrack = _ui.Hit(track.X - 5f, track.Y, track.W + 10f, track.H);
            if (hitTrack && _ui.LeftJustPressed)
            {
                dragging = true;
            }

            if (dragging)
            {
                if (!_ui.LeftPressed)
                {
                    dragging = false;
                }
                else
                {
                    float norm = EvoVMath.ClampFloat((_ui.Cursor.Y - track.Y - thumbH * 0.5f) / travel, 0f, 1f);
                    targetScroll = norm * maxScroll;
                }
            }

            _ui.DrawRect(track.X, thumbY, track.W, thumbH, (hitTrack || dragging) ? InventoryPalette.AccentHover : InventoryPalette.Accent);
        }

        private void DrawNoticeToast(StashBounds layout)
        {
            if (string.IsNullOrEmpty(_notice) || _lastNowMs > _noticeUntilMs)
            {
                return;
            }

            float ty = layout.PlayerPanel.Bottom + 12f;
            const float th = 36f;
            InventoryPalette.DrawGlassPanel(_ui, layout.Header.X, ty, layout.Header.W, th);
            string fitted = _ui.FitTextWithEllipsis(_notice, layout.Header.W - 28f, 0.21f, Font.ChaletLondon);
            _ui.DrawTextCenteredY(fitted, layout.Header.X + layout.Header.W * 0.5f, ty, th, 0.21f, UiColors.Warning, Alignment.Center, Font.ChaletLondon);
        }

        private void HandlePointerGestures(StashContainerData stash, long nowMs)
        {
            if (_draggingPlayerScrollbar || _draggingStashScrollbar)
            {
                _pressArmed = false;
                _dragSide = GridSide.None;
                _dragSlot = -1;
                _leftHeldPrev = _ui.LeftPressed;
                return;
            }

            if (_ui.LeftJustPressed && _hoverOccupiedSide != GridSide.None)
            {
                _pressArmed = true;
                _pressSide = _hoverOccupiedSide;
                _pressSlot = _hoverOccupiedSlot;
                _pressCursor = _ui.Cursor;
            }

            if (_pressArmed && _ui.LeftPressed && _dragSide == GridSide.None)
            {
                float dx = _ui.Cursor.X - _pressCursor.X;
                float dy = _ui.Cursor.Y - _pressCursor.Y;
                if (dx * dx + dy * dy >= DragThresholdPx * DragThresholdPx)
                {
                    _dragSide = _pressSide;
                    _dragSlot = _pressSlot;
                }
            }

            bool released = _leftHeldPrev && !_ui.LeftPressed;
            if (released)
            {
                if (_dragSide != GridSide.None)
                {
                    CompleteDrop(stash);
                }
                else if (_pressArmed)
                {
                    CompleteClick(stash, nowMs);
                }

                _pressArmed = false;
                _dragSide = GridSide.None;
                _dragSlot = -1;
            }

            _leftHeldPrev = _ui.LeftPressed;
        }

        private void CompleteClick(StashContainerData stash, long nowMs)
        {
            bool isDoubleClick = _lastClickSide == _pressSide
                && _lastClickSlot == _pressSlot
                && (nowMs - _lastClickMs) <= DoubleClickMs;

            _lastClickSide = _pressSide;
            _lastClickSlot = _pressSlot;
            _lastClickMs = nowMs;

            InventoryItem clickedItem = _pressSide == GridSide.Player
                ? _inventory?.Inventory.GetSlot(_pressSlot)
                : stash.GetSlot(_pressSlot);

            if (clickedItem == null)
            {
                return;
            }

            if (isDoubleClick)
            {
                int qty = (_selectedSide == _pressSide && _selectedSlot == _pressSlot)
                    ? Math.Max(1, Math.Min(clickedItem.Amount, _transferQty))
                    : clickedItem.Amount;

                _selectedSide = _pressSide;
                _selectedSlot = _pressSlot;
                _transferQty = qty;
                ExecuteSelectedTransfer(stash);
                _lastClickSlot = -1;
                return;
            }

            _selectedSide = _pressSide;
            _selectedSlot = _pressSlot;
            _transferQty = Math.Max(1, clickedItem.Amount);
            EvoVNatives.PlaySoundFrontend(-1, "NAV_UP_DOWN", "HUD_FRONTEND_DEFAULT_SOUNDSET", true);
        }

        private void CompleteDrop(StashContainerData stash)
        {
            if (_hoverCellSide == GridSide.None || _hoverCellSlot < 0)
            {
                return;
            }

            if (_dragSide == GridSide.Player && _hoverCellSide == GridSide.Player)
            {
                if (_activeTab == 0 && _dragSlot != _hoverCellSlot)
                {
                    _inventory?.MoveSlot(_dragSlot, _hoverCellSlot);
                }
            }
            else if (_dragSide == GridSide.Stash && _hoverCellSide == GridSide.Stash)
            {
                if (_activeTab == 0 && _dragSlot != _hoverCellSlot)
                {
                    _onMoveStashSlot?.Invoke(_dragSlot, _hoverCellSlot);
                }
            }
            else if (_dragSide == GridSide.Player && _hoverCellSide == GridSide.Stash)
            {
                int? qty = (_selectedSide == GridSide.Player && _selectedSlot == _dragSlot) ? _transferQty : (int?)null;
                if (_onTransferPlayerToStash != null && _onTransferPlayerToStash(_dragSlot, _hoverCellSlot, qty))
                {
                    ValidateSelection(stash);
                }
            }
            else if (_dragSide == GridSide.Stash && _hoverCellSide == GridSide.Player)
            {
                int? qty = (_selectedSide == GridSide.Stash && _selectedSlot == _dragSlot) ? _transferQty : (int?)null;
                if (_onTransferStashToPlayer != null && _onTransferStashToPlayer(_dragSlot, _hoverCellSlot, qty))
                {
                    ValidateSelection(stash);
                }
            }
        }

        private void DrawDragGhost(StashContainerData stash)
        {
            if (_dragSide == GridSide.None || _dragSlot < 0)
            {
                return;
            }

            InventoryItem item = _dragSide == GridSide.Player
                ? _inventory?.Inventory.GetSlot(_dragSlot)
                : stash.GetSlot(_dragSlot);
            if (item == null || !_catalog.TryGet(item.DefName, out ItemDef def))
            {
                return;
            }

            int moveQty = (_selectedSide == _dragSide && _selectedSlot == _dragSlot)
                ? Math.Max(1, Math.Min(item.Amount, _transferQty))
                : item.Amount;

            const float ghostSize = 78f;
            float gx = _ui.Cursor.X - ghostSize * 0.5f;
            float gy = _ui.Cursor.Y - ghostSize * 0.5f;
            _ui.DrawRect(gx, gy, ghostSize, ghostSize, InventoryPalette.SlotActive);
            _ui.DrawOutline(gx, gy, ghostSize, ghostSize, 2f, InventoryPalette.Accent);

            float iconSize = ghostSize * 0.60f;
            string iconPath = InventorySlotPainter.GetIconPath(def, _catalog?.CatalogPath);
            InventorySlotPainter.DrawItemIcon(
                _ui,
                def,
                gx + (ghostSize - iconSize) * 0.5f,
                gy + (ghostSize - iconSize) * 0.5f,
                iconSize,
                InventoryPalette.White,
                iconPath);
            DrawCellQtyBadge(def, moveQty, gx, gy, ghostSize, 1f);
        }

        private void ValidateSelection(StashContainerData stash)
        {
            InventoryItem sel = GetSelectedItem(stash);
            if (sel == null || sel.Amount <= 0)
            {
                _selectedSide = GridSide.None;
                _selectedSlot = -1;
                _transferQty = 1;
            }
            else if (_transferQty > sel.Amount)
            {
                _transferQty = sel.Amount;
            }
            else if (_transferQty < 1)
            {
                _transferQty = 1;
            }
        }

        private InventoryItem GetSelectedItem(StashContainerData stash)
        {
            if (_selectedSlot < 0)
            {
                return null;
            }

            if (_selectedSide == GridSide.Player)
            {
                return _inventory?.Inventory.GetSlot(_selectedSlot);
            }

            if (_selectedSide == GridSide.Stash)
            {
                return stash?.GetSlot(_selectedSlot);
            }

            return null;
        }

        private bool MatchesCategory(ItemDef def)
        {
            if (_activeTab == 0)
            {
                return true;
            }

            string cat = CategoryTabs[_activeTab];
            if (cat == "SENJATA")
            {
                return def.IsWeaponType;
            }

            if (cat == "KONSUMSI")
            {
                return def.IsConsumableType;
            }

            return !def.IsWeaponType && !def.IsConsumableType;
        }

        private int FindPlayerHotbarNumber(int realSlot)
        {
            if (_inventory == null || realSlot < 0)
            {
                return 0;
            }

            for (int i = 0; i < InventoryUiLayout.HotbarCount; i++)
            {
                if (_inventory.GetHotbarSlot(i) == realSlot)
                {
                    return i + 1;
                }
            }

            return 0;
        }

        private bool DrawMiniButton(float x, float y, float w, float h, string label, bool enabled, Color highlightBorder)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled ? UiColors.Slot : (hovered ? UiColors.SlotHover : UiColors.GlassSlotBg);
            Color border = !enabled ? UiColors.Divider : (hovered ? highlightBorder : UiColors.GlassBorder);
            Color fg = !enabled ? UiColors.TextMuted : (hovered ? highlightBorder : UiColors.Text);

            _ui.DrawRect(x, y, w, h, bg);
            _ui.DrawOutline(x, y, w, h, 1f, border);
            _ui.DrawTextCenteredY(label, x + w * 0.5f, y, h, 0.30f, fg, Alignment.Center, Font.ChaletComprimeCologne);
            return hovered && _ui.LeftJustPressed;
        }

        private bool DrawPresetPill(float x, float y, float w, float h, string label, bool enabled, bool active)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color bg = !enabled
                ? UiColors.Slot
                : (active ? UiColors.AccentSoft : (hovered ? UiColors.SlotHover : UiColors.GlassSlotBg));
            Color border = !enabled
                ? UiColors.Divider
                : (active ? UiColors.Accent : (hovered ? UiColors.GlassBorderHover : UiColors.GlassBorder));
            Color fg = !enabled
                ? UiColors.TextMuted
                : (active ? UiColors.Accent : (hovered ? UiColors.Text : UiColors.TextSecondary));

            _ui.DrawRect(x, y, w, h, bg);
            _ui.DrawOutline(x, y, w, h, 1f, border);
            _ui.DrawTextCenteredY(label, x + w * 0.5f, y, h, 0.19f, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && _ui.LeftJustPressed;
        }

        private bool DrawActionButton(float x, float y, float w, float h, string label, Color bg, Color fg, bool enabled, Color hoverBorder)
        {
            bool hovered = enabled && _ui.Hit(x, y, w, h);
            Color fill = !enabled ? UiColors.Slot : (hovered ? Color.FromArgb(Math.Min(230, bg.A + 35), bg.R, bg.G, bg.B) : bg);
            Color border = !enabled ? UiColors.Divider : (hovered ? hoverBorder : UiColors.GlassBorder);

            _ui.DrawRect(x, y, w, h, fill);
            _ui.DrawOutline(x, y, w, h, hovered ? 1.5f : 1f, border);
            _ui.DrawTextCenteredY(label, x + w * 0.5f, y, h, 0.22f, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && _ui.LeftJustPressed;
        }

        private static Color ScaleAlpha(Color color, float factor)
        {
            if (factor >= 0.999f)
            {
                return color;
            }

            int a = Math.Max(0, Math.Min(255, (int)Math.Round(color.A * factor)));
            return Color.FromArgb(a, color.R, color.G, color.B);
        }

        private float ResolveWeight(string defName)
        {
            return _catalog != null && _catalog.TryGet(defName, out ItemDef def) ? def.WeightGrams : 0f;
        }
    }
}
