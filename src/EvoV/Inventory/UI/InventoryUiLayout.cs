using System;

namespace EvoV.Inventory
{
    /// <summary>
    /// Pure-C# layout geometry, scroll math, and slot-mapping helpers for the Pink/Black
    /// inventory and NPC loot HUD windows (1080p-scaled LemonUI coordinate space).
    /// Both windows share the exact same outer card dimensions and header frame.
    /// </summary>
    public static class InventoryUiLayout
    {
        public const float DefaultAspectRatio = 16f / 9f;
        public const int GridColumns = 5;
        public const int DockGridColumns = 6;
        public const int DockVisibleRows = 4;
        public const float DockSlotGap = 10f;
        public const float DockGridHeaderHeight = 32f;
        public const int HotbarCount = 5;
        public const int VisibleInventoryRows = 4;
        public const int TotalInventoryRows = 6;
        public const int LootVisibleRows = 5;

        public readonly struct FloatingDockBounds
        {
            public readonly float ScreenW;
            public readonly RectF HeaderLeft;
            public readonly RectF HeaderRight;
            public readonly RectF GridPanel;
            public readonly RectF GridViewport;
            public readonly RectF ScrollTrack;
            public readonly float GridCellSize;
            public readonly float SlotGap;
            public readonly RectF InspectorPanel;
            public readonly RectF HotbarDock;
            public readonly RectF HotbarSlotsArea;
            public readonly float HotbarSlotSize;

            public FloatingDockBounds(
                float screenW,
                RectF headerLeft,
                RectF headerRight,
                RectF gridPanel,
                RectF gridViewport,
                RectF scrollTrack,
                float gridCellSize,
                float slotGap,
                RectF inspectorPanel,
                RectF hotbarDock,
                RectF hotbarSlotsArea,
                float hotbarSlotSize)
            {
                ScreenW = screenW;
                HeaderLeft = headerLeft;
                HeaderRight = headerRight;
                GridPanel = gridPanel;
                GridViewport = gridViewport;
                ScrollTrack = scrollTrack;
                GridCellSize = gridCellSize;
                SlotGap = slotGap;
                InspectorPanel = inspectorPanel;
                HotbarDock = hotbarDock;
                HotbarSlotsArea = hotbarSlotsArea;
                HotbarSlotSize = hotbarSlotSize;
            }
        }

        public readonly struct RectF
        {
            public readonly float X;
            public readonly float Y;
            public readonly float W;
            public readonly float H;

            public RectF(float x, float y, float w, float h)
            {
                X = x;
                Y = y;
                W = w;
                H = h;
            }

            public float Right => X + W;
            public float Bottom => Y + H;

            public bool Contains(float px, float py)
            {
                return px >= X && px <= X + W && py >= Y && py <= Y + H;
            }
        }

        public readonly struct InventoryBounds
        {
            public readonly float ScreenW;
            public readonly RectF Card;
            public readonly RectF Header;
            public readonly RectF LeftColumn;
            public readonly RectF HotbarRow;
            public readonly float HotbarSlotSize;
            public readonly RectF TabsRow;
            public readonly RectF GridBox;
            public readonly RectF ScrollTrack;
            public readonly float GridCellSize;
            public readonly RectF Inspector;

            public InventoryBounds(
                float screenW,
                RectF card,
                RectF header,
                RectF leftColumn,
                RectF hotbarRow,
                float hotbarSlotSize,
                RectF tabsRow,
                RectF gridBox,
                RectF scrollTrack,
                float gridCellSize,
                RectF inspector)
            {
                ScreenW = screenW;
                Card = card;
                Header = header;
                LeftColumn = leftColumn;
                HotbarRow = hotbarRow;
                HotbarSlotSize = hotbarSlotSize;
                TabsRow = tabsRow;
                GridBox = gridBox;
                ScrollTrack = scrollTrack;
                GridCellSize = gridCellSize;
                Inspector = inspector;
            }
        }

        public readonly struct LootBounds
        {
            public readonly float ScreenW;
            public readonly RectF Card;
            public readonly RectF Header;
            public readonly RectF PlayerPanel;
            public readonly RectF NpcPanel;
            public readonly RectF PlayerGrid;
            public readonly RectF PlayerScrollTrack;
            public readonly RectF NpcGrid;
            public readonly RectF NpcScrollTrack;
            public readonly RectF PlayerBottomBar;
            public readonly RectF TakeAllButton;
            public readonly float CellSize;

            public LootBounds(
                float screenW,
                RectF card,
                RectF header,
                RectF playerPanel,
                RectF npcPanel,
                RectF playerGrid,
                RectF playerScrollTrack,
                RectF npcGrid,
                RectF npcScrollTrack,
                RectF playerBottomBar,
                RectF takeAllButton,
                float cellSize)
            {
                ScreenW = screenW;
                Card = card;
                Header = header;
                PlayerPanel = playerPanel;
                NpcPanel = npcPanel;
                PlayerGrid = playerGrid;
                PlayerScrollTrack = playerScrollTrack;
                NpcGrid = npcGrid;
                NpcScrollTrack = npcScrollTrack;
                PlayerBottomBar = playerBottomBar;
                TakeAllButton = takeAllButton;
                CellSize = cellSize;
            }
        }

        public static float NormalizeScreenWidth(float aspectRatio)
        {
            float safeAspect = (float.IsNaN(aspectRatio) || float.IsInfinity(aspectRatio))
                ? DefaultAspectRatio
                : Math.Max(1.0f, aspectRatio);
            return 1080f * safeAspect;
        }

        public static InventoryBounds ComputeInventoryBounds(float aspectRatio)
        {
            float screenW = NormalizeScreenWidth(aspectRatio);

            const float pad = 24f;
            const float headerH = 38f;
            const float headerGap = 16f;
            const float colGap = 24f;
            const float scrollGap = 6f;
            const float scrollW = 6f;
            const float hotbarLabelH = 22f;
            const float sectionGap = 16f;
            const float tabsH = 28f;
            const float tabsGap = 8f;

            float maxCardW = Math.Max(640f, screenW - 48f);
            float cardW = Math.Min(1040f, maxCardW);
            float innerW = cardW - pad * 2f;
            float leftW = (innerW - colGap) * 0.58f;

            float gridOuterW = leftW - scrollGap - scrollW;
            float cellSize = (float)Math.Floor((gridOuterW - 2f) / GridColumns);
            gridOuterW = cellSize * GridColumns + 2f;

            float hotbarStripH = cellSize + 2f;
            float hotbarTotalH = hotbarLabelH + hotbarStripH;
            float gridOuterH = cellSize * VisibleInventoryRows + 2f;
            float leftContentH = hotbarTotalH + sectionGap + tabsH + tabsGap + gridOuterH;
            float cardH = pad + headerH + headerGap + leftContentH + pad;

            if (cardH > 1032f)
            {
                float availLeftH = 1032f - (pad * 2f + headerH + headerGap + hotbarLabelH + sectionGap + tabsH + tabsGap + 4f);
                cellSize = (float)Math.Floor(availLeftH / (1 + VisibleInventoryRows));
                gridOuterW = cellSize * GridColumns + 2f;
                hotbarStripH = cellSize + 2f;
                hotbarTotalH = hotbarLabelH + hotbarStripH;
                gridOuterH = cellSize * VisibleInventoryRows + 2f;
                leftContentH = hotbarTotalH + sectionGap + tabsH + tabsGap + gridOuterH;
                cardH = pad + headerH + headerGap + leftContentH + pad;
            }

            float effectiveLeftW = gridOuterW + scrollGap + scrollW;
            float inspectorW = innerW - colGap - effectiveLeftW;

            float cardX = Math.Max(0f, (screenW - cardW) * 0.5f);
            float cardY = Math.Max(0f, (1080f - cardH) * 0.5f);

            float contentX = cardX + pad;
            float headerY = cardY + pad;
            float bodyY = headerY + headerH + headerGap;

            RectF card = new RectF(cardX, cardY, cardW, cardH);
            RectF header = new RectF(contentX, headerY, innerW, headerH);
            RectF leftCol = new RectF(contentX, bodyY, effectiveLeftW, leftContentH);
            RectF hotbarRow = new RectF(contentX, bodyY + hotbarLabelH, gridOuterW, hotbarStripH);
            float tabsY = bodyY + hotbarTotalH + sectionGap;
            RectF tabsRow = new RectF(contentX, tabsY, gridOuterW, tabsH);
            float gridY = tabsY + tabsH + tabsGap;
            RectF gridBox = new RectF(contentX, gridY, gridOuterW, gridOuterH);
            RectF scrollTrack = new RectF(gridBox.Right + scrollGap, gridY, scrollW, gridOuterH);
            RectF inspector = new RectF(contentX + effectiveLeftW + colGap, bodyY, inspectorW, leftContentH);

            return new InventoryBounds(
                screenW,
                card,
                header,
                leftCol,
                hotbarRow,
                cellSize,
                tabsRow,
                gridBox,
                scrollTrack,
                cellSize,
                inspector);
        }

        public static LootBounds ComputeLootBounds(float aspectRatio)
        {
            // Match the exact outer card frame, padding and header of InventoryUi.
            InventoryBounds inv = ComputeInventoryBounds(aspectRatio);
            RectF card = inv.Card;
            RectF header = inv.Header;

            const float pad = 24f;
            const float colGap = 20f;
            const float panelPad = 18f;
            const float panelHeaderH = 42f;
            const float gridTopGap = 16f;
            const float scrollGap = 6f;
            const float scrollW = 6f;
            const float bottomBarH = 40f;

            float innerW = card.W - pad * 2f;
            float panelW = (innerW - colGap) * 0.5f;
            float panelsY = header.Bottom + 16f;
            float panelH = card.Bottom - pad - panelsY;

            float availGridW = panelW - panelPad * 2f - scrollGap - scrollW;
            float availGridH = panelH - panelPad * 2f - panelHeaderH - gridTopGap - 16f - bottomBarH;
            float cellByW = (float)Math.Floor((availGridW - 2f) / GridColumns);
            float cellByH = (float)Math.Floor((availGridH - 2f) / LootVisibleRows);
            float cellSize = Math.Max(48f, Math.Min(cellByW, cellByH));

            float gridW = cellSize * GridColumns + 2f;
            float gridH = cellSize * LootVisibleRows + 2f;

            float leftPanelX = card.X + pad;
            float rightPanelX = leftPanelX + panelW + colGap;

            float gridBlockW = gridW + scrollGap + scrollW;
            float gridOffsetX = (panelW - gridBlockW) * 0.5f;
            float gridY = panelsY + panelPad + panelHeaderH + gridTopGap;
            float bottomBarY = panelsY + panelH - panelPad - bottomBarH;

            RectF playerGrid = new RectF(leftPanelX + gridOffsetX, gridY, gridW, gridH);
            RectF playerScroll = new RectF(playerGrid.Right + scrollGap, gridY, scrollW, gridH);
            RectF npcGrid = new RectF(rightPanelX + gridOffsetX, gridY, gridW, gridH);
            RectF npcScroll = new RectF(npcGrid.Right + scrollGap, gridY, scrollW, gridH);

            return new LootBounds(
                inv.ScreenW,
                card,
                header,
                new RectF(leftPanelX, panelsY, panelW, panelH),
                new RectF(rightPanelX, panelsY, panelW, panelH),
                playerGrid,
                playerScroll,
                npcGrid,
                npcScroll,
                new RectF(leftPanelX + gridOffsetX, bottomBarY, gridBlockW, bottomBarH),
                new RectF(rightPanelX + gridOffsetX, bottomBarY, gridBlockW, bottomBarH),
                cellSize);
        }

        public static int ComputeMaxScrollRows(int totalItems, int columns, int visibleRows)
        {
            if (totalItems <= 0 || columns <= 0 || visibleRows <= 0)
            {
                return 0;
            }

            int totalRows = (totalItems + columns - 1) / columns;
            return Math.Max(0, totalRows - visibleRows);
        }

        public static int ClampScrollRow(int scrollRow, int totalItems, int columns, int visibleRows)
        {
            int max = ComputeMaxScrollRows(totalItems, columns, visibleRows);
            if (scrollRow < 0)
            {
                return 0;
            }

            return scrollRow > max ? max : scrollRow;
        }

        public static (float ThumbY, float ThumbH) ComputeScrollThumb(float trackY, float trackH, int scrollRow, int totalRows, int visibleRows)
        {
            return ComputeScrollThumbSmooth(trackY, trackH, scrollRow, totalRows, visibleRows);
        }

        public static (float ThumbY, float ThumbH) ComputeScrollThumbSmooth(float trackY, float trackH, float scrollRow, int totalRows, int visibleRows)
        {
            if (totalRows <= visibleRows || visibleRows <= 0 || trackH <= 0f)
            {
                return (trackY, trackH);
            }

            float ratio = (float)visibleRows / totalRows;
            float thumbH = Math.Max(32f, trackH * ratio);
            int maxScroll = totalRows - visibleRows;
            float clampedRow = (float.IsNaN(scrollRow) || float.IsInfinity(scrollRow)) ? 0f : scrollRow;
            float progress = maxScroll > 0 ? Math.Max(0f, Math.Min(1f, clampedRow / maxScroll)) : 0f;
            float thumbY = trackY + (trackH - thumbH) * progress;
            return (thumbY, thumbH);
        }

        public static float StepSmoothScroll(float current, float target, float dtSeconds, float damping = 16f)
        {
            if (float.IsNaN(target) || float.IsInfinity(target))
            {
                return 0f;
            }

            if (float.IsNaN(current) || float.IsInfinity(current))
            {
                return target;
            }

            float dt = (float.IsNaN(dtSeconds) || float.IsInfinity(dtSeconds) || dtSeconds <= 0f)
                ? 0f
                : Math.Min(0.05f, dtSeconds);
            float rate = (float.IsNaN(damping) || float.IsInfinity(damping) || damping <= 0f) ? 16f : damping;
            float alpha = 1f - (float)Math.Exp(-rate * dt);
            float next = current + (target - current) * alpha;
            return Math.Abs(target - next) < 0.002f ? target : next;
        }

        public static void ComputeClippedRowVisuals(
            float rowTopY,
            float cellSize,
            float clipTop,
            float clipBottom,
            out float clippedY,
            out float clippedH,
            out float alpha,
            out bool drawContent)
        {
            float visTop = Math.Max(rowTopY, clipTop);
            float visBot = Math.Min(rowTopY + cellSize, clipBottom);
            clippedY = visTop;
            clippedH = Math.Max(0f, visBot - visTop);
            float visRatio = cellSize > 0f ? clippedH / cellSize : 0f;
            alpha = Math.Max(0f, Math.Min(1f, visRatio * 1.45f));
            drawContent = visRatio >= 0.62f;
        }

        public static bool ComputeClippedIconBox(
            float cellX,
            float cellY,
            float cellSize,
            float clippedY,
            float clippedH,
            float baseIconRatio,
            out float iconX,
            out float iconY,
            out float iconSize,
            out float iconAlpha)
        {
            const float minVisRatio = 0.62f;
            const float fullVisRatio = 0.86f;
            const float edgePad = 4f;

            float visRatio = cellSize > 0f ? clippedH / cellSize : 0f;
            float maxFit = clippedH - edgePad * 2f;
            if (visRatio < minVisRatio || maxFit <= 4f || baseIconRatio <= 0f)
            {
                iconX = 0f;
                iconY = 0f;
                iconSize = 0f;
                iconAlpha = 0f;
                return false;
            }

            float baseSize = cellSize * baseIconRatio;
            if (visRatio >= fullVisRatio)
            {
                iconSize = Math.Min(baseSize, maxFit);
                iconAlpha = 1f;
                iconX = cellX + (cellSize - iconSize) * 0.5f;
                float naturalY = cellY + (cellSize - iconSize) * 0.5f - 2f;
                float minY = clippedY + edgePad;
                float maxY = clippedY + clippedH - iconSize - edgePad;
                iconY = Math.Max(minY, Math.Min(maxY, naturalY));
                return true;
            }

            float t = (visRatio - minVisRatio) / (fullVisRatio - minVisRatio);
            float scale = 0.35f + 0.65f * t;
            iconSize = Math.Min(baseSize * scale, maxFit);
            iconAlpha = t;
            iconX = cellX + (cellSize - iconSize) * 0.5f;
            iconY = clippedY + (clippedH - iconSize) * 0.5f;
            return iconSize > 2f && iconAlpha > 0.02f;
        }

        public static FloatingDockBounds ComputeFloatingDockBounds(float aspectRatio)
        {
            float screenW = NormalizeScreenWidth(aspectRatio);

            const float headerH = 50f;
            const float panelGap = 14f;
            const float panelPad = 16f;
            const float scrollGap = 8f;
            const float scrollW = 5f;
            const float slotGap = DockSlotGap;
            const float gridHeaderH = DockGridHeaderHeight;
            const float dockPadX = 12f;
            const float dockPadY = 10f;

            float totalW = Math.Min(1160f, Math.Max(780f, screenW - 64f));
            float leftPanelW = (float)Math.Floor((totalW - panelGap) * 0.655f);
            float rightPanelW = totalW - panelGap - leftPanelW;

            float availGridW = leftPanelW - panelPad * 2f - scrollGap - scrollW;
            float cellSize = Math.Max(56f, (float)Math.Floor((availGridW - slotGap * (DockGridColumns - 1)) / DockGridColumns));
            float gridViewportW = cellSize * DockGridColumns + slotGap * (DockGridColumns - 1);
            float gridViewportH = cellSize * DockVisibleRows + slotGap * (DockVisibleRows - 1);
            float mainPanelH = gridHeaderH + gridViewportH + panelPad * 2f;

            float hotbarSlotSize = Math.Min(80f, Math.Max(62f, (float)Math.Floor(cellSize * 0.76f)));
            float hotbarSlotsW = hotbarSlotSize * HotbarCount + slotGap * (HotbarCount - 1);
            float dockW = dockPadX * 2f + hotbarSlotsW;
            float dockH = hotbarSlotSize + dockPadY * 2f;

            float totalH = headerH + panelGap + mainPanelH + panelGap + dockH;
            float startX = Math.Max(20f, (float)Math.Floor((screenW - totalW) * 0.5f));
            float startY = Math.Max(20f, (float)Math.Floor((1080f - totalH) * 0.5f));

            RectF headerLeft = new RectF(startX, startY, leftPanelW, headerH);
            RectF headerRight = new RectF(startX + leftPanelW + panelGap, startY, rightPanelW, headerH);

            float mainY = startY + headerH + panelGap;
            RectF gridPanel = new RectF(startX, mainY, leftPanelW, mainPanelH);
            float gridOffsetX = startX + Math.Max(panelPad, (float)Math.Floor((leftPanelW - scrollGap - scrollW - gridViewportW) * 0.5f));
            float gridOffsetY = mainY + panelPad + gridHeaderH;
            RectF gridViewport = new RectF(gridOffsetX, gridOffsetY, gridViewportW, gridViewportH);
            RectF scrollTrack = new RectF(gridViewport.Right + scrollGap, gridViewport.Y, scrollW, gridViewport.H);

            RectF inspectorPanel = new RectF(startX + leftPanelW + panelGap, mainY, rightPanelW, mainPanelH);

            float dockY = mainY + mainPanelH + panelGap;
            float dockX = Math.Max(startX, (float)Math.Floor(startX + (totalW - dockW) * 0.5f));
            RectF hotbarDock = new RectF(dockX, dockY, dockW, dockH);
            RectF hotbarSlotsArea = new RectF(dockX + dockPadX, dockY + dockPadY, hotbarSlotsW, hotbarSlotSize);

            return new FloatingDockBounds(
                screenW,
                headerLeft,
                headerRight,
                gridPanel,
                gridViewport,
                scrollTrack,
                cellSize,
                slotGap,
                inspectorPanel,
                hotbarDock,
                hotbarSlotsArea,
                hotbarSlotSize);
        }
    }
}
