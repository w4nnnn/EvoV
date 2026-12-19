using System;
using EvoV.Inventory;

namespace EvoV.UI
{
    /// <summary>
    /// Pure-C# layout geometry and keybind/option cycling helpers for the F7 Character
    /// Switch &amp; Mod Settings UI (<see cref="MainMenuHubUi"/>).
    /// </summary>
    public static class MainMenuLayout
    {
        public const int SwitchGridCols = 4;
        public const int SwitchVisibleRows = 2;

        public readonly struct SwitchBounds
        {
            public readonly float ScreenW;
            public readonly InventoryUiLayout.RectF Card;
            public readonly InventoryUiLayout.RectF Header;
            public readonly InventoryUiLayout.RectF LeftPanel;
            public readonly InventoryUiLayout.RectF GridArea;
            public readonly InventoryUiLayout.RectF ScrollTrack;
            public readonly InventoryUiLayout.RectF Inspector;
            public readonly float TileSize;
            public readonly float TileGap;

            public SwitchBounds(
                float screenW,
                InventoryUiLayout.RectF card,
                InventoryUiLayout.RectF header,
                InventoryUiLayout.RectF leftPanel,
                InventoryUiLayout.RectF gridArea,
                InventoryUiLayout.RectF scrollTrack,
                InventoryUiLayout.RectF inspector,
                float tileSize,
                float tileGap)
            {
                ScreenW = screenW;
                Card = card;
                Header = header;
                LeftPanel = leftPanel;
                GridArea = gridArea;
                ScrollTrack = scrollTrack;
                Inspector = inspector;
                TileSize = tileSize;
                TileGap = tileGap;
            }
        }

        public readonly struct SettingsBounds
        {
            public readonly float ScreenW;
            public readonly InventoryUiLayout.RectF Card;
            public readonly InventoryUiLayout.RectF Header;
            public readonly InventoryUiLayout.RectF Sidebar;
            public readonly InventoryUiLayout.RectF ContentPanel;
            public readonly InventoryUiLayout.RectF RowsViewport;
            public readonly InventoryUiLayout.RectF ScrollTrack;

            public SettingsBounds(
                float screenW,
                InventoryUiLayout.RectF card,
                InventoryUiLayout.RectF header,
                InventoryUiLayout.RectF sidebar,
                InventoryUiLayout.RectF contentPanel,
                InventoryUiLayout.RectF rowsViewport,
                InventoryUiLayout.RectF scrollTrack)
            {
                ScreenW = screenW;
                Card = card;
                Header = header;
                Sidebar = sidebar;
                ContentPanel = contentPanel;
                RowsViewport = rowsViewport;
                ScrollTrack = scrollTrack;
            }
        }

        public static SwitchBounds ComputeSwitchBounds(float aspectRatio)
        {
            InventoryUiLayout.InventoryBounds baseBounds = InventoryUiLayout.ComputeInventoryBounds(aspectRatio);
            InventoryUiLayout.RectF card = baseBounds.Card;
            InventoryUiLayout.RectF header = baseBounds.Header;

            const float pad = 24f;
            const float colGap = 18f;
            const float panelPad = 16f;
            const float panelTopBarH = 34f;
            const float tileGap = 10f;
            const float scrollGap = 6f;
            const float scrollW = 6f;

            float innerW = card.W - pad * 2f;
            float bodyY = header.Bottom + 16f;
            float bodyH = card.Bottom - pad - bodyY;

            // 1.4fr left grid panel : 0.9fr right inspector panel (matching reference HTML).
            float leftW = (float)Math.Floor((innerW - colGap) * (1.4f / 2.3f));
            float rightW = innerW - colGap - leftW;

            float availGridW = leftW - panelPad * 2f - scrollGap - scrollW;
            float availGridH = bodyH - panelPad * 2f - panelTopBarH - 12f;
            float tileByW = (float)Math.Floor((availGridW - (SwitchGridCols - 1) * tileGap) / SwitchGridCols);
            float tileByH = (float)Math.Floor((availGridH - (SwitchVisibleRows - 1) * tileGap) / SwitchVisibleRows);
            float tileSize = Math.Max(72f, Math.Min(tileByW, tileByH));

            float gridW = tileSize * SwitchGridCols + (SwitchGridCols - 1) * tileGap;
            float gridH = tileSize * SwitchVisibleRows + (SwitchVisibleRows - 1) * tileGap;
            float gridX = card.X + pad + panelPad;
            float gridY = bodyY + panelPad + panelTopBarH + 12f;

            var leftPanel = new InventoryUiLayout.RectF(card.X + pad, bodyY, leftW, bodyH);
            var gridArea = new InventoryUiLayout.RectF(gridX, gridY, gridW, gridH);
            var scrollTrack = new InventoryUiLayout.RectF(gridArea.Right + scrollGap, gridY, scrollW, gridH);
            var inspector = new InventoryUiLayout.RectF(leftPanel.Right + colGap, bodyY, rightW, bodyH);

            return new SwitchBounds(
                baseBounds.ScreenW,
                card,
                header,
                leftPanel,
                gridArea,
                scrollTrack,
                inspector,
                tileSize,
                tileGap);
        }

        public static SettingsBounds ComputeSettingsBounds(float aspectRatio)
        {
            InventoryUiLayout.InventoryBounds baseBounds = InventoryUiLayout.ComputeInventoryBounds(aspectRatio);
            InventoryUiLayout.RectF card = baseBounds.Card;
            InventoryUiLayout.RectF header = baseBounds.Header;

            const float pad = 24f;
            const float colGap = 18f;
            const float sidebarW = 244f;
            const float panelPad = 18f;
            const float panelHeaderH = 56f;
            const float scrollGap = 6f;
            const float scrollW = 6f;

            float innerW = card.W - pad * 2f;
            float bodyY = header.Bottom + 16f;
            float bodyH = card.Bottom - pad - bodyY;

            var sidebar = new InventoryUiLayout.RectF(card.X + pad, bodyY, sidebarW, bodyH);
            float contentX = sidebar.Right + colGap;
            float contentW = innerW - sidebarW - colGap;
            var contentPanel = new InventoryUiLayout.RectF(contentX, bodyY, contentW, bodyH);

            float rowsX = contentX + panelPad;
            float rowsY = bodyY + panelPad + panelHeaderH + 12f;
            float rowsW = contentW - panelPad * 2f - scrollGap - scrollW;
            float rowsH = contentPanel.Bottom - panelPad - rowsY;
            var rowsViewport = new InventoryUiLayout.RectF(rowsX, rowsY, rowsW, rowsH);
            var scrollTrack = new InventoryUiLayout.RectF(rowsViewport.Right + scrollGap, rowsY, scrollW, rowsH);

            return new SettingsBounds(
                baseBounds.ScreenW,
                card,
                header,
                sidebar,
                contentPanel,
                rowsViewport,
                scrollTrack);
        }

        public static string CycleKeyAvoidingCollisions(string current, string[] candidates, string otherKeyA, string otherKeyB)
        {
            return CycleKeyAvoidingCollisions(current, candidates, new[] { otherKeyA, otherKeyB });
        }

        public static string CycleKeyAvoidingCollisions(string current, string[] candidates, params string[] otherKeys)
        {
            if (candidates == null || candidates.Length == 0)
            {
                return current ?? string.Empty;
            }

            int start = 0;
            for (int i = 0; i < candidates.Length; i++)
            {
                if (string.Equals(candidates[i], current, StringComparison.OrdinalIgnoreCase))
                {
                    start = i;
                    break;
                }
            }

            for (int step = 1; step <= candidates.Length; step++)
            {
                string cand = candidates[(start + step) % candidates.Length];
                bool collides = false;
                if (otherKeys != null)
                {
                    for (int k = 0; k < otherKeys.Length; k++)
                    {
                        if (string.Equals(cand, otherKeys[k], StringComparison.OrdinalIgnoreCase))
                        {
                            collides = true;
                            break;
                        }
                    }
                }

                if (!collides)
                {
                    return cand;
                }
            }

            return candidates[0];
        }
    }
}
