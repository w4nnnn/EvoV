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
        private void DrawIdentityTab(float y)
        {
            if (!_host.IsEditMode)
            {
                bool nameHover = _ui.Hit(InnerX, y, InnerW, 74f);
                UiKit.Card(_ui, InnerX, y, InnerW, 74f, new UiCardProps(
                    background: nameHover ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard,
                    borderThickness: 0f,
                    leftAccentColor: EvoVUiTheme.AccentTeal,
                    leftAccentWidth: 3f));
                _ui.DrawText("CHARACTER NAME", InnerX + 14f, y + 10f, 0.25f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(_host.WorkingName, InnerX + 14f, y + 34f, 0.38f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Click to edit", InnerX + InnerW - 14f, y + 37f, 0.26f, EvoVUiTheme.AccentTeal, Alignment.Right, Font.ChaletLondon);

                if (nameHover && _ui.LeftJustPressed)
                {
                    _host.PromptCharacterName();
                }

                y += 88f;

                int spawnCount = Math.Max(1, _host.SpawnCount);
                int spawnIdx = EvoVMath.ClampInt(_host.SelectedSpawnIndex, 0, spawnCount - 1);
                string spawnLabel = _host.GetSpawnLabel(spawnIdx);
                if (DrawWideStepperCard("STARTING SPAWN", spawnLabel, InnerX, y, InnerW, out int spawnDelta))
                {
                    _host.SelectedSpawnIndex = CreatorStudioMath.WrapIndex(spawnIdx + spawnDelta, spawnCount);
                }

                y += 96f;
            }

            int presetCount = Math.Max(1, _host.PresetCount);
            int presetIdx = EvoVMath.ClampInt(_host.SelectedPresetIndex, 0, presetCount - 1);
            string presetLabel = _host.GetPresetLabel(presetIdx);
            if (DrawStepperRow("Starter Look Preset", presetLabel, InnerX, y, InnerW, out int presetDelta))
            {
                _host.SelectPreset(CreatorStudioMath.WrapIndex(presetIdx + presetDelta, presetCount));
            }

            y += 88f;

            UiKit.Card(_ui, InnerX, y, InnerW, 152f, new UiCardProps(
                background: Color.FromArgb(180, 18, 24, 34),
                borderThickness: 0f));
            _ui.DrawText("STUDIO CONTROLS", InnerX + 14f, y + 12f, 0.26f, EvoVUiTheme.AccentTeal, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText("• Drag outside panel to orbit 360°", InnerX + 14f, y + 40f, 0.27f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText("• Face tab: drag 2D Grid or fine sliders", InnerX + 14f, y + 66f, 0.27f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText("• Lepas Baju toggles temporary body preview", InnerX + 14f, y + 92f, 0.27f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
            _ui.DrawText("• Scroll wheel scrolls Face & Outfit lists", InnerX + 14f, y + 118f, 0.27f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
        }

        private void DrawHeritageTab(float y)
        {
            HeadBlendData blend = _host.WorkingAppearance.HeadBlend;
            int maxParentCount = AppearanceDataValidator.MaxHeadBlendId + 1;

            if (DrawStepperRow("Mother / Shape 1", $"ID {blend.ShapeFirstId}", InnerX, y, InnerW, out int d1))
            {
                blend.ShapeFirstId = CreatorStudioMath.WrapIndex(blend.ShapeFirstId + d1, maxParentCount);
                _host.ApplyWorkingAppearance();
            }
            y += 72f;

            if (DrawStepperRow("Father / Shape 2", $"ID {blend.ShapeSecondId}", InnerX, y, InnerW, out int d2))
            {
                blend.ShapeSecondId = CreatorStudioMath.WrapIndex(blend.ShapeSecondId + d2, maxParentCount);
                _host.ApplyWorkingAppearance();
            }
            y += 72f;

            if (DrawStepperRow("Skin Tone 1", $"ID {blend.SkinFirstId}", InnerX, y, InnerW, out int d3))
            {
                blend.SkinFirstId = CreatorStudioMath.WrapIndex(blend.SkinFirstId + d3, maxParentCount);
                _host.ApplyWorkingAppearance();
            }
            y += 72f;

            if (DrawStepperRow("Skin Tone 2", $"ID {blend.SkinSecondId}", InnerX, y, InnerW, out int d4))
            {
                blend.SkinSecondId = CreatorStudioMath.WrapIndex(blend.SkinSecondId + d4, maxParentCount);
                _host.ApplyWorkingAppearance();
            }
            y += 82f;

            if (_ui.DrawSliderRow("heritage_shape_mix", "Shape Resemblance", blend.ShapeMix, 0f, 1f, false, 20,
                $"{Math.Round(blend.ShapeMix * 100f)}%", InnerX, y, InnerW, out float nextShapeMix))
            {
                blend.ShapeMix = nextShapeMix;
                _host.ApplyWorkingAppearance();
            }
            y += 82f;

            if (_ui.DrawSliderRow("heritage_skin_mix", "Skin Tone Mix", blend.SkinMix, 0f, 1f, false, 20,
                $"{Math.Round(blend.SkinMix * 100f)}%", InnerX, y, InnerW, out float nextSkinMix))
            {
                blend.SkinMix = nextSkinMix;
                _host.ApplyWorkingAppearance();
            }
        }
    }
}
