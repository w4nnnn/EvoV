using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Character;
using EvoV.Core;
using EvoV.GameBridge;
using EvoV.UI.Kit;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    internal sealed partial class CreatorStudioUi
    {
        private void DrawFaceTab(float y)
        {
            IReadOnlyList<FaceGridZone> zones = CreatorStudioMath.FaceGridZones;
            int safeZoneIdx = EvoVMath.ClampInt(_selectedZoneIndex, 0, zones.Count - 1);

            // Zone selector (2 rows of 3 pills)
            float zoneBtnW = (InnerW - 12f) / 3f;
            float zoneBtnH = 30f;
            for (int i = 0; i < zones.Count; i++)
            {
                int row = i / 3;
                int col = i % 3;
                float zx = InnerX + col * (zoneBtnW + 6f);
                float zy = y + row * (zoneBtnH + 6f);
                if (_ui.DrawPillButton(zones[i].Label, zx, zy, zoneBtnW, zoneBtnH, i == safeZoneIdx))
                {
                    _selectedZoneIndex = i;
                    _isGridDragging = false;
                }
            }

            y += 76f;
            FaceGridZone activeZone = zones[safeZoneIdx];
            float[] morphs = _host.WorkingAppearance.MicroMorphs;

            DrawFaceGridPad(activeZone, morphs, InnerX, y, InnerW, 206f);
            y += 218f;

            // Fine sliders for remaining single-axis morphs
            IReadOnlyList<int> fineIndices = CreatorStudioMath.FineSliderMorphIndices;
            int maxScroll = Math.Max(0, fineIndices.Count - FineSliderVisibleRows);

            if (_ui.Hit(PanelX, y, PanelW, PanelY + PanelH - y - 92f))
            {
                if (_ui.ScrollUp)
                {
                    _fineScroll = Math.Max(0, _fineScroll - 1);
                }
                else if (_ui.ScrollDown)
                {
                    _fineScroll = Math.Min(maxScroll, _fineScroll + 1);
                }
            }

            _ui.DrawText($"FINE SLIDERS ({_fineScroll + 1}-{Math.Min(fineIndices.Count, _fineScroll + FineSliderVisibleRows)} / {fineIndices.Count})",
                InnerX, y + 4f, 0.25f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            if (_ui.DrawCompactButton("Up", InnerX + InnerW - 78f, y, 36f, 26f, _fineScroll > 0))
            {
                _fineScroll = Math.Max(0, _fineScroll - 1);
            }
            if (_ui.DrawCompactButton("Dn", InnerX + InnerW - 38f, y, 36f, 26f, _fineScroll < maxScroll))
            {
                _fineScroll = Math.Min(maxScroll, _fineScroll + 1);
            }

            y += 32f;
            float listTopY = y;

            for (int row = 0; row < FineSliderVisibleRows; row++)
            {
                int listIdx = _fineScroll + row;
                if (listIdx >= fineIndices.Count)
                {
                    break;
                }

                int morphIdx = fineIndices[listIdx];
                string label = morphIdx < MorphNames.Length ? MorphNames[morphIdx] : $"Morph {morphIdx}";
                float val = morphs[morphIdx];
                string valText = FormatSignedMorph(val);

                if (_ui.DrawSliderRow("morph_" + morphIdx.ToString(CultureInfo.InvariantCulture), label, val, -1f, 1f, true, 20,
                    valText, InnerX, y, InnerW - 10f, out float nextVal))
                {
                    morphs[morphIdx] = nextVal;
                    _host.ApplyWorkingAppearance();
                }

                y += 66f;
            }

            _ui.DrawScrollbar(InnerX + InnerW - 4f, listTopY, FineSliderVisibleRows * 66f - 6f, _fineScroll, maxScroll);

            if (_ui.DrawActionButton("Reset All Face Morphs", InnerX, PanelY + PanelH - 134f, InnerW, 38f, EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary))
            {
                for (int i = 0; i < morphs.Length; i++)
                {
                    morphs[i] = 0f;
                }
                _host.ApplyWorkingAppearance();
            }
        }

        private void DrawFaceGridPad(FaceGridZone zone, float[] morphs, float x, float y, float w, float h)
        {
            UiKit.Card(_ui, x, y, w, h, new UiCardProps(background: EvoVUiTheme.BgCard, borderThickness: 0f));

            float gridSize = 180f;
            float gridX = x + 14f;
            float gridY = y + (h - gridSize) * 0.5f;

            UiKit.Card(_ui, gridX, gridY, gridSize, gridSize, new UiCardProps(background: EvoVUiTheme.BgInset, borderThickness: 0f));
            // Crosshair guides
            _ui.DrawRect(gridX + gridSize * 0.5f - 1f, gridY + 4f, 2f, gridSize - 8f, EvoVUiTheme.GridGuide);
            UiKit.Divider(_ui, gridX + 4f, gridY + gridSize * 0.5f - 1f, gridSize - 8f, 2f, EvoVUiTheme.GridGuide);

            // Axis hint labels
            _ui.DrawText(zone.YAxisLabel + " +", gridX + gridSize * 0.5f, gridY + 4f, 0.22f, EvoVUiTheme.TextMuted, Alignment.Center, Font.ChaletLondon);
            _ui.DrawText(zone.YAxisLabel + " -", gridX + gridSize * 0.5f, gridY + gridSize - 22f, 0.22f, EvoVUiTheme.TextMuted, Alignment.Center, Font.ChaletLondon);

            float xMorph = morphs[zone.XMorphIndex];
            float yMorph = morphs[zone.YMorphIndex];
            float normX = CreatorStudioMath.MapMorphToNormalized(xMorph);
            float normY = CreatorStudioMath.MapMorphToNormalized(yMorph);

            float dotSize = 14f;
            float dotX = gridX + normX * gridSize - dotSize * 0.5f;
            float dotY = gridY + (1f - normY) * gridSize - dotSize * 0.5f;
            _ui.DrawRect(dotX - 2f, dotY - 2f, dotSize + 4f, dotSize + 4f, EvoVUiTheme.TextPrimary);
            _ui.DrawRect(dotX, dotY, dotSize, dotSize, EvoVUiTheme.AccentTeal);

            // Right-side telemetry & zone reset
            float infoX = gridX + gridSize + 16f;
            float infoW = x + w - infoX - 12f;
            _ui.DrawText(zone.Label.ToUpperInvariant(), infoX, y + 16f, 0.30f, EvoVUiTheme.AccentTeal, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText($"X ({zone.XAxisLabel}): {FormatSignedMorph(xMorph)}", infoX, y + 54f, 0.28f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText($"Y ({zone.YAxisLabel}): {FormatSignedMorph(yMorph)}", infoX, y + 84f, 0.28f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);

            if (_ui.DrawActionButton("Center 0.0", infoX, y + h - 52f, infoW, 34f, EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary))
            {
                morphs[zone.XMorphIndex] = 0f;
                morphs[zone.YMorphIndex] = 0f;
                _host.ApplyWorkingAppearance();
                return;
            }

            if (_ui.LeftJustPressed && _ui.Hit(gridX - 6f, gridY - 6f, gridSize + 12f, gridSize + 12f))
            {
                _isGridDragging = true;
            }

            if (_isGridDragging && _ui.LeftPressed)
            {
                float nextNormX = EvoVMath.ClampFloat((_ui.Cursor.X - gridX) / gridSize, 0f, 1f);
                float nextNormY = EvoVMath.ClampFloat(1f - (_ui.Cursor.Y - gridY) / gridSize, 0f, 1f);
                float nextX = CreatorStudioMath.MapNormalizedToMorph(nextNormX);
                float nextY = CreatorStudioMath.MapNormalizedToMorph(nextNormY);

                if (Math.Abs(nextX - xMorph) >= 0.01f || Math.Abs(nextY - yMorph) >= 0.01f)
                {
                    morphs[zone.XMorphIndex] = nextX;
                    morphs[zone.YMorphIndex] = nextY;
                    _host.ApplyWorkingAppearance();
                }
            }
        }
    }
}
