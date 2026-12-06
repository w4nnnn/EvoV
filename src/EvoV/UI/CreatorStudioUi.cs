using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Character;
using EvoV.Core;
using EvoV.GameBridge;
using GTA;
using LemonUI.Tools;
using Alignment = GTA.UI.Alignment;
using Font = GTA.UI.Font;

namespace EvoV.UI
{
    internal interface ICreatorStudioHost
    {
        bool IsEditMode { get; }
        bool IsUndressPreviewActive { get; }
        string WorkingName { get; }
        CharacterGender WorkingGender { get; }
        CharacterAppearance WorkingAppearance { get; }
        int SelectedSpawnIndex { get; set; }
        int SelectedPresetIndex { get; }
        int SpawnCount { get; }
        int PresetCount { get; }
        int MaxHairDrawables { get; }
        int MaxHairTextures { get; }
        int MaxHairTints { get; }
        int MaxMakeupTints { get; }
        int MaxActiveOverlayStyles { get; }
        int SelectedOverlaySlotIndex { get; set; }

        string GetSpawnLabel(int index);
        string GetPresetLabel(int index);
        int GetClothingMaxDrawables(int componentId);
        int GetClothingMaxTextures(int componentId);
        int GetPropMaxDrawables(int propId);
        int GetPropMaxTextures(int propId);

        void PromptCharacterName();
        void SetGender(CharacterGender gender);
        void SelectPreset(int index);
        void RandomizeAppearance();
        void ToggleUndressPreview();
        void SetHairDrawable(int drawable);
        void SetHairTexture(int texture);
        void SetClothingDrawable(int componentId, int drawable);
        void SetClothingTexture(int componentId, int texture);
        void SetPropDrawable(int propId, int drawableId);
        void SetPropTexture(int propId, int texture);
        void ApplyWorkingAppearance();
        void ConfirmCreator();
        void CancelCreator();
    }

    /// <summary>
    /// Modern RP-inspired 2D Character Creator UI rendered via shared <see cref="EvoVUiCanvas"/> primitives.
    /// </summary>
    internal sealed class CreatorStudioUi
    {
        private enum StudioTab
        {
            Identity = 0,
            Heritage = 1,
            Face = 2,
            Hair = 3,
            Outfit = 4
        }

        private const float PanelX = 42f;
        private const float PanelY = 36f;
        private const float PanelW = 456f;
        private const float PanelH = 1004f;
        private const float Pad = 20f;
        private const float InnerX = PanelX + Pad;
        private const float InnerW = PanelW - Pad * 2f;

        private const int FineSliderVisibleRows = 5;
        private const int OutfitVisibleRows = 5;
        private const int SwatchesPerRow = 12;

        private static readonly string[] TabLabels = { "Identity", "Heritage", "Face", "Hair", "Outfit" };

        private static readonly string[] MorphNames =
        {
            "Nose Width", "Nose Peak Height", "Nose Peak Length", "Nose Bone Height",
            "Nose Peak Lowering", "Nose Bone Twist", "Eyebrow Height", "Eyebrow Forward",
            "Cheekbone Height", "Cheekbone Width", "Cheeks Width", "Eyes Opening",
            "Lips Thickness", "Jaw Bone Width", "Jaw Bone Back", "Chin Lowering",
            "Chin Length", "Chin Width", "Chin Cleft", "Neck Thickness"
        };

        private static readonly (int Slot, string Name, int ColorType)[] OverlayInfos =
        {
            (0, "Blemishes", 0),
            (1, "Facial Hair", 1),
            (2, "Eyebrows", 1),
            (3, "Ageing", 0),
            (4, "Makeup", 2),
            (5, "Blush", 2),
            (6, "Complexion", 0),
            (7, "Sun Damage", 0),
            (8, "Lipstick", 2),
            (9, "Moles / Freckles", 0),
            (10, "Chest Hair", 1),
            (11, "Body Blemishes", 0),
            (12, "Add Body Blemishes", 0)
        };

        private static readonly (int Id, string Label, bool IsProp)[] OutfitSlots =
        {
            (11, "Top / Jacket", false),
            (1, "Mask", false),
            (8, "Undershirt", false),
            (3, "Torso / Arms", false),
            (4, "Pants", false),
            (6, "Shoes", false),
            (7, "Accessories", false),
            (0, "Hat", true),
            (1, "Glasses", true)
        };

        private readonly ICreatorStudioHost _host;
        private readonly CreatorCameraController _camera;
        private readonly EvoVUiCanvas _ui = new EvoVUiCanvas();

        private bool _isOpen;
        private bool _waitAcceptRelease;
        private StudioTab _activeTab = StudioTab.Identity;
        private int _selectedZoneIndex;
        private int _fineScroll;
        private int _outfitScroll;
        private int _hairSwatchOffset;

        private bool _isGridDragging;
        private bool _isOrbitDragging;
        private float _lastDragX;
        private bool _radarHiddenByCreator;

        private Color[] _hairPalette = Array.Empty<Color>();
        private Color[] _makeupPalette = Array.Empty<Color>();

        public CreatorStudioUi(ICreatorStudioHost host, CreatorCameraController camera)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _camera = camera ?? throw new ArgumentNullException(nameof(camera));
        }

        public bool IsOpen => _isOpen;

        public void Open()
        {
            _isOpen = true;
            _waitAcceptRelease = true;
            _activeTab = StudioTab.Identity;
            _selectedZoneIndex = 0;
            _fineScroll = 0;
            _outfitScroll = 0;
            _hairSwatchOffset = 0;
            _isGridDragging = false;
            _isOrbitDragging = false;
            _ui.ResetInputState();

            RefreshColorPalettes();
            EvoVNatives.DisplayRadar(false);
            _radarHiddenByCreator = true;
        }

        public void Close()
        {
            _isOpen = false;
            _waitAcceptRelease = false;
            _isGridDragging = false;
            _isOrbitDragging = false;
            _ui.ResetInputState();

            if (_radarHiddenByCreator)
            {
                EvoVNatives.DisplayRadar(true);
                _radarHiddenByCreator = false;
            }
        }

        public void UpdateAndDraw()
        {
            if (!_isOpen)
            {
                return;
            }

            _ui.BeginFrame(_waitAcceptRelease, out _waitAcceptRelease);

            if (!_ui.LeftPressed)
            {
                _isGridDragging = false;
                _isOrbitDragging = false;
            }

            // Support Q / E or LB / RB orbit keys while gameplay controls are disabled
            if (EvoVNatives.IsDisabledControlPressed(0, (int)Control.FrontendLb))
            {
                _camera.RotateYaw(-2.0f);
            }
            else if (EvoVNatives.IsDisabledControlPressed(0, (int)Control.FrontendRb))
            {
                _camera.RotateYaw(2.0f);
            }

            float screenW = 1080f * Math.Max(1.0f, GameScreen.AspectRatio);
            ComputeCameraBarBounds(screenW, out float camBarX, out float camBarY, out float camBarW, out float camBarH);

            HandleBackgroundOrbitDrag(camBarX, camBarY, camBarW, camBarH);

            DrawPanelShell();
            DrawHeader();
            DrawTabs();
            DrawActiveTabContent();
            DrawFooterButtons();
            if (!_isOpen)
            {
                return;
            }

            DrawCameraBar(camBarX, camBarY, camBarW, camBarH);
        }

        private void RefreshColorPalettes()
        {
            int hairCount = Math.Max(1, _host.MaxHairTints);
            _hairPalette = new Color[hairCount];
            for (int i = 0; i < hairCount; i++)
            {
                EvoVNatives.GetPedHairTintColor(i, out int r, out int g, out int b);
                _hairPalette[i] = Color.FromArgb(255, r, g, b);
            }

            int makeupCount = Math.Max(1, _host.MaxMakeupTints);
            _makeupPalette = new Color[makeupCount];
            for (int i = 0; i < makeupCount; i++)
            {
                EvoVNatives.GetPedMakeupTintColor(i, out int r, out int g, out int b);
                _makeupPalette[i] = Color.FromArgb(255, r, g, b);
            }
        }

        private void HandleBackgroundOrbitDrag(float camBarX, float camBarY, float camBarW, float camBarH)
        {
            bool insideUi = _ui.Hit(PanelX, PanelY, PanelW, PanelH) || _ui.Hit(camBarX, camBarY, camBarW, camBarH);

            if (_ui.LeftJustPressed && !insideUi && _ui.ActiveSliderId == null && !_isGridDragging)
            {
                _isOrbitDragging = true;
                _lastDragX = _ui.Cursor.X;
            }

            if (_isOrbitDragging && _ui.LeftPressed)
            {
                float deltaX = _ui.Cursor.X - _lastDragX;
                _lastDragX = _ui.Cursor.X;
                if (Math.Abs(deltaX) > 0.05f)
                {
                    _camera.RotateYaw(deltaX * 0.35f);
                }
            }
        }

        private void DrawPanelShell()
        {
            _ui.DrawRect(PanelX, PanelY, PanelW, PanelH, EvoVUiTheme.BgPanel);
            _ui.DrawRect(PanelX, PanelY, PanelW, 132f, EvoVUiTheme.BgHeader);
            _ui.DrawRect(PanelX, PanelY, PanelW, 4f, EvoVUiTheme.AccentTeal);
            _ui.DrawRect(PanelX, PanelY + PanelH - 86f, PanelW, 86f, EvoVUiTheme.BgHeader);
            _ui.DrawRect(PanelX, PanelY + PanelH - 87f, PanelW, 1f, EvoVUiTheme.BorderSubtle);
        }

        private void DrawHeader()
        {
            _ui.DrawText("EVOV STUDIO", InnerX, PanelY + 18f, 0.56f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletComprimeCologne);

            string badge = _host.IsEditMode ? "EDIT APPEARANCE" : "NEW CHARACTER";
            float badgeW = 148f;
            float badgeX = PanelX + PanelW - Pad - badgeW;
            _ui.DrawRect(badgeX, PanelY + 22f, badgeW, 28f, EvoVUiTheme.AccentTealDim);
            _ui.DrawText(badge, badgeX + badgeW * 0.5f, PanelY + 24f, 0.25f, EvoVUiTheme.AccentTeal, Alignment.Center, Font.ChaletLondon);

            // Compact header action pills: Male | Female | Randomize | Lepas Baju
            float pillY = PanelY + 76f;
            float pillH = 38f;
            float gap = 6f;
            float genderW = 90f;
            float randomW = 108f;
            float undressW = InnerW - genderW * 2f - randomW - gap * 3f;

            bool isMale = _host.WorkingGender == CharacterGender.Male;
            float x = InnerX;

            if (_ui.DrawPillButton("Male", x, pillY, genderW, pillH, isMale))
            {
                if (!isMale)
                {
                    _host.SetGender(CharacterGender.Male);
                }
            }

            x += genderW + gap;
            if (_ui.DrawPillButton("Female", x, pillY, genderW, pillH, !isMale))
            {
                if (isMale)
                {
                    _host.SetGender(CharacterGender.Female);
                }
            }

            x += genderW + gap;
            if (_ui.DrawActionButton("Randomize", x, pillY, randomW, pillH, EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary))
            {
                _host.RandomizeAppearance();
            }

            x += randomW + gap;
            if (_ui.DrawPillButton("Lepas Baju", x, pillY, undressW, pillH, _host.IsUndressPreviewActive))
            {
                _host.ToggleUndressPreview();
            }
        }

        private void DrawTabs()
        {
            float tabY = PanelY + 132f;
            float tabH = 44f;
            float tabW = PanelW / TabLabels.Length;

            _ui.DrawRect(PanelX, tabY, PanelW, tabH, Color.FromArgb(240, 15, 20, 29));
            _ui.DrawRect(PanelX, tabY + tabH - 1f, PanelW, 1f, EvoVUiTheme.BorderSubtle);

            for (int i = 0; i < TabLabels.Length; i++)
            {
                float x = PanelX + i * tabW;
                bool active = (int)_activeTab == i;
                bool hovered = _ui.Hit(x, tabY, tabW, tabH);

                if (active)
                {
                    _ui.DrawRect(x, tabY, tabW, tabH, Color.FromArgb(40, 45, 212, 191));
                    _ui.DrawRect(x + 8f, tabY + tabH - 3f, tabW - 16f, 3f, EvoVUiTheme.AccentTeal);
                }
                else if (hovered)
                {
                    _ui.DrawRect(x, tabY, tabW, tabH, Color.FromArgb(90, 35, 45, 62));
                }

                Color labelColor = active
                    ? EvoVUiTheme.TextPrimary
                    : (hovered ? Color.FromArgb(255, 205, 218, 232) : EvoVUiTheme.TextMuted);
                _ui.DrawText(TabLabels[i], x + tabW * 0.5f, tabY + 10f, 0.30f, labelColor, Alignment.Center, Font.ChaletLondon);

                if (hovered && _ui.LeftJustPressed)
                {
                    SwitchTab((StudioTab)i);
                }
            }
        }

        private void SwitchTab(StudioTab next)
        {
            _activeTab = next;
            _ui.ActiveSliderId = null;
            _isGridDragging = false;

            if (next == StudioTab.Heritage || next == StudioTab.Face || next == StudioTab.Hair)
            {
                _camera.SetFocusMode(CreatorCameraFocus.Face);
            }
            else
            {
                _camera.SetFocusMode(CreatorCameraFocus.FullBody);
            }
        }

        private void DrawActiveTabContent()
        {
            float y = PanelY + 194f;

            switch (_activeTab)
            {
                case StudioTab.Identity:
                    DrawIdentityTab(y);
                    break;
                case StudioTab.Heritage:
                    DrawHeritageTab(y);
                    break;
                case StudioTab.Face:
                    DrawFaceTab(y);
                    break;
                case StudioTab.Hair:
                    DrawHairTab(y);
                    break;
                case StudioTab.Outfit:
                    DrawOutfitTab(y);
                    break;
            }
        }

        private void DrawIdentityTab(float y)
        {
            if (!_host.IsEditMode)
            {
                bool nameHover = _ui.Hit(InnerX, y, InnerW, 74f);
                _ui.DrawRect(InnerX, y, InnerW, 74f, nameHover ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard);
                _ui.DrawRect(InnerX, y, 3f, 74f, EvoVUiTheme.AccentTeal);
                _ui.DrawText("CHARACTER NAME", InnerX + 14f, y + 10f, 0.25f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText(_host.WorkingName, InnerX + 14f, y + 34f, 0.38f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Click to edit", InnerX + InnerW - 14f, y + 37f, 0.26f, EvoVUiTheme.AccentTeal, Alignment.Right, Font.ChaletLondon);

                if (nameHover && _ui.LeftJustPressed)
                {
                    _host.PromptCharacterName();
                }

                y += 88f;

                int spawnCount = Math.Max(1, _host.SpawnCount);
                int spawnIdx = EvoVUiCanvas.ClampInt(_host.SelectedSpawnIndex, 0, spawnCount - 1);
                string spawnLabel = _host.GetSpawnLabel(spawnIdx);
                if (DrawWideStepperCard("STARTING SPAWN", spawnLabel, InnerX, y, InnerW, out int spawnDelta))
                {
                    _host.SelectedSpawnIndex = CreatorStudioMath.WrapIndex(spawnIdx + spawnDelta, spawnCount);
                }

                y += 96f;
            }

            int presetCount = Math.Max(1, _host.PresetCount);
            int presetIdx = EvoVUiCanvas.ClampInt(_host.SelectedPresetIndex, 0, presetCount - 1);
            string presetLabel = _host.GetPresetLabel(presetIdx);
            if (DrawStepperRow("Starter Look Preset", presetLabel, InnerX, y, InnerW, out int presetDelta))
            {
                _host.SelectPreset(CreatorStudioMath.WrapIndex(presetIdx + presetDelta, presetCount));
            }

            y += 88f;

            _ui.DrawRect(InnerX, y, InnerW, 152f, Color.FromArgb(180, 18, 24, 34));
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

        private void DrawFaceTab(float y)
        {
            IReadOnlyList<FaceGridZone> zones = CreatorStudioMath.FaceGridZones;
            int safeZoneIdx = EvoVUiCanvas.ClampInt(_selectedZoneIndex, 0, zones.Count - 1);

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
            _ui.DrawRect(x, y, w, h, EvoVUiTheme.BgCard);

            float gridSize = 180f;
            float gridX = x + 14f;
            float gridY = y + (h - gridSize) * 0.5f;

            _ui.DrawRect(gridX, gridY, gridSize, gridSize, EvoVUiTheme.BgInset);
            // Crosshair guides
            _ui.DrawRect(gridX + gridSize * 0.5f - 1f, gridY + 4f, 2f, gridSize - 8f, EvoVUiTheme.GridGuide);
            _ui.DrawRect(gridX + 4f, gridY + gridSize * 0.5f - 1f, gridSize - 8f, 2f, EvoVUiTheme.GridGuide);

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
                float nextNormX = EvoVUiCanvas.ClampFloat((_ui.Cursor.X - gridX) / gridSize, 0f, 1f);
                float nextNormY = EvoVUiCanvas.ClampFloat(1f - (_ui.Cursor.Y - gridY) / gridSize, 0f, 1f);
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

        private void DrawHairTab(float y)
        {
            CharacterAppearance app = _host.WorkingAppearance;

            if (DrawStepperRow("Hair Style", $"{app.HairDrawable} / {Math.Max(0, _host.MaxHairDrawables - 1)}", InnerX, y, InnerW, out int dStyle))
            {
                _host.SetHairDrawable(CreatorStudioMath.WrapIndex(app.HairDrawable + dStyle, Math.Max(1, _host.MaxHairDrawables)));
            }
            y += 66f;

            if (DrawStepperRow("Hair Texture", $"{app.HairTexture} / {Math.Max(0, _host.MaxHairTextures - 1)}", InnerX, y, InnerW, out int dTex))
            {
                _host.SetHairTexture(CreatorStudioMath.WrapIndex(app.HairTexture + dTex, Math.Max(1, _host.MaxHairTextures)));
            }
            y += 66f;

            // Hair Color Swatches Card
            _ui.DrawRect(InnerX, y, InnerW, 92f, EvoVUiTheme.BgCard);
            _ui.DrawText($"Hair Color ({app.HairColor})", InnerX + 12f, y + 8f, 0.28f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);

            int maxTints = Math.Max(1, _host.MaxHairTints);
            int maxOffset = Math.Max(0, maxTints - SwatchesPerRow);
            if (_ui.DrawCompactButton("<", InnerX + InnerW - 76f, y + 6f, 32f, 24f, _hairSwatchOffset > 0))
            {
                _hairSwatchOffset = Math.Max(0, _hairSwatchOffset - SwatchesPerRow);
            }
            if (_ui.DrawCompactButton(">", InnerX + InnerW - 40f, y + 6f, 32f, 24f, _hairSwatchOffset < maxOffset))
            {
                _hairSwatchOffset = Math.Min(maxOffset, _hairSwatchOffset + SwatchesPerRow);
            }

            float swatchSize = 27f;
            float swatchGap = 5.8f;
            float swatchStartX = InnerX + 12f;
            float swatchY = y + 40f;

            for (int i = 0; i < SwatchesPerRow; i++)
            {
                int colorIdx = _hairSwatchOffset + i;
                if (colorIdx >= maxTints)
                {
                    break;
                }

                float sx = swatchStartX + i * (swatchSize + swatchGap);
                bool selected = app.HairColor == colorIdx;
                bool hovered = _ui.Hit(sx, swatchY, swatchSize, swatchSize);

                if (selected)
                {
                    _ui.DrawRect(sx - 2f, swatchY - 2f, swatchSize + 4f, swatchSize + 4f, EvoVUiTheme.AccentTeal);
                }
                else if (hovered)
                {
                    _ui.DrawRect(sx - 2f, swatchY - 2f, swatchSize + 4f, swatchSize + 4f, EvoVUiTheme.TextPrimary);
                }

                Color c = colorIdx < _hairPalette.Length ? _hairPalette[colorIdx] : Color.Gray;
                _ui.DrawRect(sx, swatchY, swatchSize, swatchSize, c);

                if (hovered && _ui.LeftJustPressed)
                {
                    app.HairColor = colorIdx;
                    _host.ApplyWorkingAppearance();
                }
            }

            y += 102f;

            Color hlPreview = app.HairHighlightColor >= 0 && app.HairHighlightColor < _hairPalette.Length
                ? _hairPalette[app.HairHighlightColor]
                : Color.Transparent;

            if (DrawStepperRow("Hair Highlight", $"#{app.HairHighlightColor}", InnerX, y, InnerW, out int dHl, hlPreview))
            {
                app.HairHighlightColor = CreatorStudioMath.WrapIndex(app.HairHighlightColor + dHl, maxTints);
                _host.ApplyWorkingAppearance();
            }
            y += 66f;

            if (DrawStepperRow("Eye Color", $"Preset {app.EyeColor}", InnerX, y, InnerW, out int dEye))
            {
                app.EyeColor = CreatorStudioMath.WrapIndex(app.EyeColor + dEye, AppearanceDataValidator.MaxEyeColorIndex + 1);
                _host.ApplyWorkingAppearance();
            }
            y += 72f;

            int slotPos = EvoVUiCanvas.ClampInt(_host.SelectedOverlaySlotIndex, 0, OverlayInfos.Length - 1);
            var slotInfo = OverlayInfos[slotPos];
            HeadOverlayEntry ov = app.Overlays[slotInfo.Slot];

            if (DrawStepperRow("Facial Overlay", $"{slotInfo.Name}", InnerX, y, InnerW, out int dSlot))
            {
                _host.SelectedOverlaySlotIndex = CreatorStudioMath.WrapIndex(slotPos + dSlot, OverlayInfos.Length);
            }
            y += 66f;

            int maxOvStyles = Math.Max(1, _host.MaxActiveOverlayStyles);
            string ovLabel = ov.Index == AppearanceDataValidator.DisabledOverlayIndex ? "Off" : $"Style {ov.Index}";
            if (DrawStepperRow("Overlay Style", ovLabel, InnerX, y, InnerW, out int dOvStyle))
            {
                int current = ov.Index == AppearanceDataValidator.DisabledOverlayIndex ? -1 : Math.Min(ov.Index, maxOvStyles - 1);
                int next = CreatorStudioMath.WrapIndex(current + 1 + dOvStyle, maxOvStyles + 1) - 1;
                ov.Index = next < 0 ? AppearanceDataValidator.DisabledOverlayIndex : next;
                ov.ColorType = ov.Index == AppearanceDataValidator.DisabledOverlayIndex ? 0 : slotInfo.ColorType;
                if (ov.Index != AppearanceDataValidator.DisabledOverlayIndex && ov.Opacity <= 0.01f)
                {
                    ov.Opacity = 0.85f;
                }
                _host.ApplyWorkingAppearance();
            }
            y += 66f;

            if (_ui.DrawSliderRow("overlay_opacity", "Overlay Opacity", ov.Opacity, 0f, 1f, false, 20,
                $"{Math.Round(ov.Opacity * 100f)}%", InnerX, y, InnerW, out float nextOpacity))
            {
                ov.Opacity = nextOpacity;
                _host.ApplyWorkingAppearance();
            }
            y += 72f;

            if (slotInfo.ColorType > 0)
            {
                Color[] tintPal = slotInfo.ColorType == 2 ? _makeupPalette : _hairPalette;
                int tintCount = Math.Max(1, tintPal.Length);
                Color ovPreview = ov.ColorId >= 0 && ov.ColorId < tintPal.Length ? tintPal[ov.ColorId] : Color.Gray;

                if (DrawStepperRow("Overlay Tint", $"#{ov.ColorId}", InnerX, y, InnerW, out int dTint, ovPreview))
                {
                    ov.ColorType = slotInfo.ColorType;
                    ov.ColorId = CreatorStudioMath.WrapIndex(ov.ColorId + dTint, tintCount);
                    _host.ApplyWorkingAppearance();
                }
            }
            else
            {
                _ui.DrawRect(InnerX, y, InnerW, 56f, Color.FromArgb(140, 18, 23, 32));
                _ui.DrawText("Overlay Tint", InnerX + 14f, y + 16f, 0.30f, EvoVUiTheme.TextDisabled, Alignment.Left, Font.ChaletLondon);
                _ui.DrawText("Not supported for this layer", InnerX + InnerW - 14f, y + 17f, 0.25f, EvoVUiTheme.TextDisabled, Alignment.Right, Font.ChaletLondon);
            }
        }

        private void DrawOutfitTab(float y)
        {
            int maxScroll = Math.Max(0, OutfitSlots.Length - OutfitVisibleRows);

            if (_ui.Hit(PanelX, PanelY + 180f, PanelW, PanelH - 270f))
            {
                if (_ui.ScrollUp)
                {
                    _outfitScroll = Math.Max(0, _outfitScroll - 1);
                }
                else if (_ui.ScrollDown)
                {
                    _outfitScroll = Math.Min(maxScroll, _outfitScroll + 1);
                }
            }

            _ui.DrawText($"CLOTHING & PROPS ({_outfitScroll + 1}-{Math.Min(OutfitSlots.Length, _outfitScroll + OutfitVisibleRows)} / {OutfitSlots.Length})",
                InnerX, y + 4f, 0.25f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            if (_ui.DrawCompactButton("Up", InnerX + InnerW - 78f, y, 36f, 26f, _outfitScroll > 0))
            {
                _outfitScroll = Math.Max(0, _outfitScroll - 1);
            }
            if (_ui.DrawCompactButton("Dn", InnerX + InnerW - 38f, y, 36f, 26f, _outfitScroll < maxScroll))
            {
                _outfitScroll = Math.Min(maxScroll, _outfitScroll + 1);
            }

            y += 36f;

            CharacterAppearance app = _host.WorkingAppearance;
            for (int row = 0; row < OutfitVisibleRows; row++)
            {
                int idx = _outfitScroll + row;
                if (idx >= OutfitSlots.Length)
                {
                    break;
                }

                var slot = OutfitSlots[idx];
                _ui.DrawRect(InnerX, y, InnerW - 10f, 124f, EvoVUiTheme.BgCard);
                _ui.DrawText(slot.Label.ToUpperInvariant(), InnerX + 12f, y + 8f, 0.27f, EvoVUiTheme.AccentTeal, Alignment.Left, Font.ChaletLondon);

                float halfW = (InnerW - 10f - 28f) * 0.5f;
                float subY = y + 38f;

                if (!slot.IsProp)
                {
                    ComponentVariationEntry comp = app.Components[slot.Id];
                    int maxDraw = Math.Max(1, _host.GetClothingMaxDrawables(slot.Id));
                    int maxTex = Math.Max(1, _host.GetClothingMaxTextures(slot.Id));

                    if (DrawMiniStepper("Model", $"{comp.DrawableId}/{maxDraw - 1}", InnerX + 10f, subY, halfW, out int dDraw))
                    {
                        _host.SetClothingDrawable(slot.Id, CreatorStudioMath.WrapIndex(comp.DrawableId + dDraw, maxDraw));
                    }

                    if (DrawMiniStepper("Color", $"{comp.TextureId}/{maxTex - 1}", InnerX + 18f + halfW, subY, halfW, out int dTex))
                    {
                        _host.SetClothingTexture(slot.Id, CreatorStudioMath.WrapIndex(comp.TextureId + dTex, maxTex));
                    }
                }
                else
                {
                    PropEntry prop = app.Props[slot.Id];
                    int maxDraw = Math.Max(0, _host.GetPropMaxDrawables(slot.Id));
                    int maxTex = Math.Max(1, _host.GetPropMaxTextures(slot.Id));
                    string drawLabel = prop.DrawableId < 0 ? "None" : $"{prop.DrawableId}/{Math.Max(0, maxDraw - 1)}";

                    if (DrawMiniStepper("Model", drawLabel, InnerX + 10f, subY, halfW, out int dDraw))
                    {
                        int cur = prop.DrawableId < 0 ? -1 : Math.Min(prop.DrawableId, Math.Max(0, maxDraw - 1));
                        int next = maxDraw > 0 ? CreatorStudioMath.WrapIndex(cur + 1 + dDraw, maxDraw + 1) - 1 : -1;
                        _host.SetPropDrawable(slot.Id, next);
                    }

                    if (DrawMiniStepper("Color", prop.DrawableId < 0 ? "-" : $"{prop.TextureId}/{maxTex - 1}", InnerX + 18f + halfW, subY, halfW, out int dTex))
                    {
                        if (prop.DrawableId >= 0)
                        {
                            _host.SetPropTexture(slot.Id, CreatorStudioMath.WrapIndex(prop.TextureId + dTex, maxTex));
                        }
                    }
                }

                y += 136f;
            }

            _ui.DrawScrollbar(InnerX + InnerW - 4f, PanelY + 230f, OutfitVisibleRows * 136f - 12f, _outfitScroll, maxScroll);
        }

        private void DrawFooterButtons()
        {
            float y = PanelY + PanelH - 64f;
            float cancelW = 132f;
            float confirmW = InnerW - cancelW - 12f;

            if (_ui.DrawActionButton("Cancel", InnerX, y, cancelW, 44f, EvoVUiTheme.AccentCancel, EvoVUiTheme.AccentCancelHover, EvoVUiTheme.TextPrimary))
            {
                _host.CancelCreator();
                return;
            }

            string confirmLabel = _host.IsEditMode ? "Save Changes" : "Save & Spawn";
            if (_ui.DrawActionButton(confirmLabel, InnerX + cancelW + 12f, y, confirmW, 44f, EvoVUiTheme.AccentConfirm, EvoVUiTheme.AccentConfirmHover, Color.FromArgb(255, 10, 20, 18)))
            {
                _host.ConfirmCreator();
            }
        }

        private void DrawCameraBar(float x, float y, float w, float h)
        {
            _ui.DrawRect(x, y, w, h, EvoVUiTheme.BgPanel);
            _ui.DrawRect(x, y, w, 2f, EvoVUiTheme.AccentTeal);

            float btnW = 104f;
            float gap = 8f;
            float bx = x + 12f;
            float by = y + 8f;
            float bh = h - 16f;

            bool isFull = _camera.FocusMode == CreatorCameraFocus.FullBody;
            if (_ui.DrawPillButton("Full Body", bx, by, btnW, bh, isFull))
            {
                _camera.SetFocusMode(CreatorCameraFocus.FullBody);
            }

            bx += btnW + gap;
            if (_ui.DrawPillButton("Face", bx, by, btnW, bh, !isFull))
            {
                _camera.SetFocusMode(CreatorCameraFocus.Face);
            }

            bx += btnW + gap;
            if (_ui.DrawActionButton("<< -30°", bx, by, 108f, bh, EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary))
            {
                _camera.RotateYaw(-30f);
            }

            bx += 108f + gap;
            if (_ui.DrawActionButton("+30° >>", bx, by, 108f, bh, EvoVUiTheme.BgControl, EvoVUiTheme.BgControlHover, EvoVUiTheme.TextPrimary))
            {
                _camera.RotateYaw(30f);
            }

            _ui.DrawText("Drag outside panel to orbit 360°", x + w * 0.5f, y - 28f, 0.26f, Color.FromArgb(215, 226, 232, 240), Alignment.Center, Font.ChaletLondon);
        }

        private bool DrawWideStepperCard(string title, string value, float x, float y, float w, out int delta)
        {
            delta = 0;
            bool rowHover = _ui.Hit(x, y, w, 82f);
            _ui.DrawRect(x, y, w, 82f, rowHover ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard);
            _ui.DrawText(title, x + 14f, y + 10f, 0.25f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            float btnW = 34f;
            float btnH = 34f;
            float btnY = y + 36f;
            float leftBtnX = x + 12f;
            float rightBtnX = x + w - 12f - btnW;

            if (_ui.DrawCompactButton("<", leftBtnX, btnY, btnW, btnH, true))
            {
                delta = -1;
            }

            _ui.DrawText(value, x + w * 0.5f, btnY + 4f, 0.29f, EvoVUiTheme.AccentTeal, Alignment.Center, Font.ChaletLondon);

            if (_ui.DrawCompactButton(">", rightBtnX, btnY, btnW, btnH, true))
            {
                delta = 1;
            }

            return delta != 0;
        }

        private bool DrawStepperRow(string label, string value, float x, float y, float w, out int delta, Color? swatchColor = null)
        {
            delta = 0;
            bool rowHover = _ui.Hit(x, y, w, 58f);
            _ui.DrawRect(x, y, w, 58f, rowHover ? EvoVUiTheme.BgCardHover : EvoVUiTheme.BgCard);
            _ui.DrawText(label, x + 12f, y + 17f, 0.31f, EvoVUiTheme.TextPrimary, Alignment.Left, Font.ChaletLondon);

            float btnW = 34f;
            float btnH = 34f;
            float btnY = y + 12f;
            float rightBtnX = x + w - 10f - btnW;
            float leftBtnX = rightBtnX - 134f;

            if (swatchColor.HasValue && swatchColor.Value.A > 0)
            {
                _ui.DrawRect(leftBtnX - 28f, btnY + 7f, 20f, 20f, swatchColor.Value);
            }

            if (_ui.DrawCompactButton("<", leftBtnX, btnY, btnW, btnH, true))
            {
                delta = -1;
            }

            float valCenterX = leftBtnX + btnW + (rightBtnX - (leftBtnX + btnW)) * 0.5f;
            _ui.DrawText(value, valCenterX, y + 17f, 0.29f, EvoVUiTheme.AccentTeal, Alignment.Center, Font.ChaletLondon);

            if (_ui.DrawCompactButton(">", rightBtnX, btnY, btnW, btnH, true))
            {
                delta = 1;
            }

            return delta != 0;
        }

        private bool DrawMiniStepper(string label, string value, float x, float y, float w, out int delta)
        {
            delta = 0;
            _ui.DrawRect(x, y, w, 68f, EvoVUiTheme.BgHeader);
            _ui.DrawText(label, x + 10f, y + 6f, 0.24f, EvoVUiTheme.TextMuted, Alignment.Left, Font.ChaletLondon);

            float btnW = 30f;
            float btnH = 30f;
            float by = y + 30f;
            float leftX = x + 8f;
            float rightX = x + w - 8f - btnW;

            if (_ui.DrawCompactButton("<", leftX, by, btnW, btnH, true))
            {
                delta = -1;
            }

            _ui.DrawText(value, x + w * 0.5f, by + 3f, 0.27f, EvoVUiTheme.TextPrimary, Alignment.Center, Font.ChaletLondon);

            if (_ui.DrawCompactButton(">", rightX, by, btnW, btnH, true))
            {
                delta = 1;
            }

            return delta != 0;
        }

        private static void ComputeCameraBarBounds(float screenW, out float x, out float y, out float w, out float h)
        {
            float openLeft = PanelX + PanelW + 24f;
            w = 472f;
            h = 50f;
            x = Math.Max(openLeft, openLeft + (screenW - openLeft - w) * 0.5f);
            y = 986f;
        }

        private static string FormatSignedMorph(float val)
        {
            if (Math.Abs(val) < 0.005f)
            {
                return "0.00";
            }

            return val > 0.01f
                ? "+" + val.ToString("0.00", CultureInfo.InvariantCulture)
                : val.ToString("0.00", CultureInfo.InvariantCulture);
        }
    }
}
