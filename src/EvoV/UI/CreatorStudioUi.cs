using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using EvoV.Character;
using EvoV.Core;
using EvoV.GameBridge;
using GTA;
using LemonUI.Elements;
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
    /// Modern RP-inspired 2D Character Creator UI rendered with LemonUI primitives and selective cursor control isolation.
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

        private static readonly Control[] DisabledControls = BuildDisabledControls();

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
            (8, "Undershirt", false),
            (3, "Torso / Arms", false),
            (4, "Pants", false),
            (6, "Shoes", false),
            (7, "Accessories", false),
            (0, "Hat", true),
            (1, "Glasses", true)
        };

        // Palette: Obsidian glass + crisp Teal/Cyan RP accent
        private static readonly Color BgPanel = Color.FromArgb(232, 13, 17, 24);
        private static readonly Color BgHeader = Color.FromArgb(240, 17, 23, 33);
        private static readonly Color BgCard = Color.FromArgb(215, 22, 29, 41);
        private static readonly Color BgCardHover = Color.FromArgb(235, 31, 41, 57);
        private static readonly Color BgControl = Color.FromArgb(230, 34, 44, 62);
        private static readonly Color BgControlHover = Color.FromArgb(245, 48, 63, 88);
        private static readonly Color BgInset = Color.FromArgb(240, 11, 15, 22);
        private static readonly Color AccentTeal = Color.FromArgb(255, 45, 212, 191);
        private static readonly Color AccentTealDim = Color.FromArgb(70, 45, 212, 191);
        private static readonly Color AccentConfirm = Color.FromArgb(235, 16, 185, 129);
        private static readonly Color AccentConfirmHover = Color.FromArgb(255, 34, 211, 153);
        private static readonly Color AccentCancel = Color.FromArgb(215, 127, 29, 39);
        private static readonly Color AccentCancelHover = Color.FromArgb(245, 185, 45, 58);
        private static readonly Color BorderSubtle = Color.FromArgb(140, 56, 70, 92);
        private static readonly Color GridGuide = Color.FromArgb(120, 75, 92, 118);
        private static readonly Color TextPrimary = Color.FromArgb(255, 244, 247, 251);
        private static readonly Color TextMuted = Color.FromArgb(255, 148, 163, 184);
        private static readonly Color TextDisabled = Color.FromArgb(140, 100, 116, 139);

        private readonly ICreatorStudioHost _host;
        private readonly CreatorCameraController _camera;

        // Reusable zero-GC draw primitives
        private readonly ScaledRectangle _rect = new ScaledRectangle(PointF.Empty, SizeF.Empty);
        private readonly ScaledText _text = new ScaledText(PointF.Empty, string.Empty, 0.34f, Font.ChaletLondon);

        private bool _isOpen;
        private bool _waitAcceptRelease;
        private StudioTab _activeTab = StudioTab.Identity;
        private int _selectedZoneIndex;
        private int _fineScroll;
        private int _outfitScroll;
        private int _hairSwatchOffset;

        private string _activeSliderId;
        private bool _isGridDragging;
        private bool _isOrbitDragging;
        private float _lastDragX;
        private bool _radarHiddenByCreator;

        private PointF _cursor;
        private bool _leftJustPressed;
        private bool _leftPressed;
        private bool _scrollUp;
        private bool _scrollDown;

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
            _activeSliderId = null;
            _isGridDragging = false;
            _isOrbitDragging = false;

            RefreshColorPalettes();
            EvoVNatives.DisplayRadar(false);
            _radarHiddenByCreator = true;
        }

        public void Close()
        {
            _isOpen = false;
            _waitAcceptRelease = false;
            _activeSliderId = null;
            _isGridDragging = false;
            _isOrbitDragging = false;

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

            DisableGameplayControlsKeepingCursor();
            GameScreen.ShowCursorThisFrame();

            _cursor = GameScreen.Cursor;

            bool rawLeftJustPressed = EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.CursorAccept);
            bool rawLeftPressed = EvoVNatives.IsDisabledControlPressed(0, (int)Control.CursorAccept);

            if (_waitAcceptRelease)
            {
                bool frontendAccept = EvoVNatives.IsDisabledControlPressed(0, (int)Control.FrontendAccept);
                if (!rawLeftPressed && !frontendAccept)
                {
                    _waitAcceptRelease = false;
                }

                _leftJustPressed = false;
                _leftPressed = false;
                _scrollUp = false;
                _scrollDown = false;
            }
            else
            {
                _leftJustPressed = rawLeftJustPressed;
                _leftPressed = rawLeftPressed;
                _scrollUp = EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.CursorScrollUp);
                _scrollDown = EvoVNatives.IsDisabledControlJustPressed(0, (int)Control.CursorScrollDown);
            }

            if (!_leftPressed)
            {
                _activeSliderId = null;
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

        private static Control[] BuildDisabledControls()
        {
            var all = (Control[])Enum.GetValues(typeof(Control));
            var list = new List<Control>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                Control ctrl = all[i];
                // Keep CursorX and CursorY enabled so GameScreen.Cursor & SET_MOUSE_CURSOR_THIS_FRAME track mouse motion.
                if (ctrl == Control.CursorX || ctrl == Control.CursorY)
                {
                    continue;
                }

                list.Add(ctrl);
            }

            return list.ToArray();
        }

        private static void DisableGameplayControlsKeepingCursor()
        {
            for (int i = 0; i < DisabledControls.Length; i++)
            {
                EvoVNatives.DisableControlAction(0, (int)DisabledControls[i], true);
            }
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
            bool insideUi = Hit(PanelX, PanelY, PanelW, PanelH) || Hit(camBarX, camBarY, camBarW, camBarH);

            if (_leftJustPressed && !insideUi && _activeSliderId == null && !_isGridDragging)
            {
                _isOrbitDragging = true;
                _lastDragX = _cursor.X;
            }

            if (_isOrbitDragging && _leftPressed)
            {
                float deltaX = _cursor.X - _lastDragX;
                _lastDragX = _cursor.X;
                if (Math.Abs(deltaX) > 0.05f)
                {
                    _camera.RotateYaw(deltaX * 0.35f);
                }
            }
        }

        private void DrawPanelShell()
        {
            DrawRect(PanelX, PanelY, PanelW, PanelH, BgPanel);
            DrawRect(PanelX, PanelY, PanelW, 132f, BgHeader);
            DrawRect(PanelX, PanelY, PanelW, 4f, AccentTeal);
            DrawRect(PanelX, PanelY + PanelH - 86f, PanelW, 86f, BgHeader);
            DrawRect(PanelX, PanelY + PanelH - 87f, PanelW, 1f, BorderSubtle);
        }

        private void DrawHeader()
        {
            DrawText("EVOV STUDIO", InnerX, PanelY + 18f, 0.56f, TextPrimary, Alignment.Left, Font.ChaletComprimeCologne);

            string badge = _host.IsEditMode ? "EDIT APPEARANCE" : "NEW CHARACTER";
            float badgeW = 148f;
            float badgeX = PanelX + PanelW - Pad - badgeW;
            DrawRect(badgeX, PanelY + 22f, badgeW, 28f, AccentTealDim);
            DrawText(badge, badgeX + badgeW * 0.5f, PanelY + 24f, 0.25f, AccentTeal, Alignment.Center, Font.ChaletLondon);

            // Compact header action pills: Male | Female | Randomize | Lepas Baju
            float pillY = PanelY + 76f;
            float pillH = 38f;
            float gap = 6f;
            float genderW = 90f;
            float randomW = 108f;
            float undressW = InnerW - genderW * 2f - randomW - gap * 3f;

            bool isMale = _host.WorkingGender == CharacterGender.Male;
            float x = InnerX;

            if (DrawPillButton("Male", x, pillY, genderW, pillH, isMale))
            {
                if (!isMale)
                {
                    _host.SetGender(CharacterGender.Male);
                }
            }

            x += genderW + gap;
            if (DrawPillButton("Female", x, pillY, genderW, pillH, !isMale))
            {
                if (isMale)
                {
                    _host.SetGender(CharacterGender.Female);
                }
            }

            x += genderW + gap;
            if (DrawActionButton("Randomize", x, pillY, randomW, pillH, BgControl, BgControlHover, TextPrimary))
            {
                _host.RandomizeAppearance();
            }

            x += randomW + gap;
            if (DrawPillButton("Lepas Baju", x, pillY, undressW, pillH, _host.IsUndressPreviewActive))
            {
                _host.ToggleUndressPreview();
            }
        }

        private void DrawTabs()
        {
            float tabY = PanelY + 132f;
            float tabH = 44f;
            float tabW = PanelW / TabLabels.Length;

            DrawRect(PanelX, tabY, PanelW, tabH, Color.FromArgb(240, 15, 20, 29));
            DrawRect(PanelX, tabY + tabH - 1f, PanelW, 1f, BorderSubtle);

            for (int i = 0; i < TabLabels.Length; i++)
            {
                float x = PanelX + i * tabW;
                bool active = (int)_activeTab == i;
                bool hovered = Hit(x, tabY, tabW, tabH);

                if (active)
                {
                    DrawRect(x, tabY, tabW, tabH, Color.FromArgb(40, 45, 212, 191));
                    DrawRect(x + 8f, tabY + tabH - 3f, tabW - 16f, 3f, AccentTeal);
                }
                else if (hovered)
                {
                    DrawRect(x, tabY, tabW, tabH, Color.FromArgb(90, 35, 45, 62));
                }

                Color labelColor = active ? TextPrimary : (hovered ? Color.FromArgb(255, 205, 218, 232) : TextMuted);
                DrawText(TabLabels[i], x + tabW * 0.5f, tabY + 10f, 0.30f, labelColor, Alignment.Center, Font.ChaletLondon);

                if (hovered && _leftJustPressed)
                {
                    SwitchTab((StudioTab)i);
                }
            }
        }

        private void SwitchTab(StudioTab next)
        {
            _activeTab = next;
            _activeSliderId = null;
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
                bool nameHover = Hit(InnerX, y, InnerW, 74f);
                DrawRect(InnerX, y, InnerW, 74f, nameHover ? BgCardHover : BgCard);
                DrawRect(InnerX, y, 3f, 74f, AccentTeal);
                DrawText("CHARACTER NAME", InnerX + 14f, y + 10f, 0.25f, TextMuted, Alignment.Left, Font.ChaletLondon);
                DrawText(_host.WorkingName, InnerX + 14f, y + 34f, 0.38f, TextPrimary, Alignment.Left, Font.ChaletLondon);
                DrawText("Click to edit", InnerX + InnerW - 14f, y + 37f, 0.26f, AccentTeal, Alignment.Right, Font.ChaletLondon);

                if (nameHover && _leftJustPressed)
                {
                    _host.PromptCharacterName();
                }

                y += 88f;

                int spawnCount = Math.Max(1, _host.SpawnCount);
                int spawnIdx = ClampInt(_host.SelectedSpawnIndex, 0, spawnCount - 1);
                string spawnLabel = _host.GetSpawnLabel(spawnIdx);
                if (DrawWideStepperCard("STARTING SPAWN", spawnLabel, InnerX, y, InnerW, out int spawnDelta))
                {
                    _host.SelectedSpawnIndex = CreatorStudioMath.WrapIndex(spawnIdx + spawnDelta, spawnCount);
                }

                y += 96f;
            }

            int presetCount = Math.Max(1, _host.PresetCount);
            int presetIdx = ClampInt(_host.SelectedPresetIndex, 0, presetCount - 1);
            string presetLabel = _host.GetPresetLabel(presetIdx);
            if (DrawStepperRow("Starter Look Preset", presetLabel, InnerX, y, InnerW, out int presetDelta))
            {
                _host.SelectPreset(CreatorStudioMath.WrapIndex(presetIdx + presetDelta, presetCount));
            }

            y += 88f;

            DrawRect(InnerX, y, InnerW, 152f, Color.FromArgb(180, 18, 24, 34));
            DrawText("STUDIO CONTROLS", InnerX + 14f, y + 12f, 0.26f, AccentTeal, Alignment.Left, Font.ChaletLondon);
            DrawText("• Drag outside panel to orbit 360°", InnerX + 14f, y + 40f, 0.27f, TextMuted, Alignment.Left, Font.ChaletLondon);
            DrawText("• Face tab: drag 2D Grid or fine sliders", InnerX + 14f, y + 66f, 0.27f, TextMuted, Alignment.Left, Font.ChaletLondon);
            DrawText("• Lepas Baju toggles temporary body preview", InnerX + 14f, y + 92f, 0.27f, TextMuted, Alignment.Left, Font.ChaletLondon);
            DrawText("• Scroll wheel scrolls Face & Outfit lists", InnerX + 14f, y + 118f, 0.27f, TextMuted, Alignment.Left, Font.ChaletLondon);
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

            if (DrawSliderRow("heritage_shape_mix", "Shape Resemblance", blend.ShapeMix, 0f, 1f, false,
                $"{Math.Round(blend.ShapeMix * 100f)}%", InnerX, y, InnerW, out float nextShapeMix))
            {
                blend.ShapeMix = nextShapeMix;
                _host.ApplyWorkingAppearance();
            }
            y += 82f;

            if (DrawSliderRow("heritage_skin_mix", "Skin Tone Mix", blend.SkinMix, 0f, 1f, false,
                $"{Math.Round(blend.SkinMix * 100f)}%", InnerX, y, InnerW, out float nextSkinMix))
            {
                blend.SkinMix = nextSkinMix;
                _host.ApplyWorkingAppearance();
            }
        }

        private void DrawFaceTab(float y)
        {
            IReadOnlyList<FaceGridZone> zones = CreatorStudioMath.FaceGridZones;
            int safeZoneIdx = ClampInt(_selectedZoneIndex, 0, zones.Count - 1);

            // Zone selector (2 rows of 3 pills)
            float zoneBtnW = (InnerW - 12f) / 3f;
            float zoneBtnH = 30f;
            for (int i = 0; i < zones.Count; i++)
            {
                int row = i / 3;
                int col = i % 3;
                float zx = InnerX + col * (zoneBtnW + 6f);
                float zy = y + row * (zoneBtnH + 6f);
                if (DrawPillButton(zones[i].Label, zx, zy, zoneBtnW, zoneBtnH, i == safeZoneIdx))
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

            if (Hit(PanelX, y, PanelW, PanelH - y - 92f))
            {
                if (_scrollUp)
                {
                    _fineScroll = Math.Max(0, _fineScroll - 1);
                }
                else if (_scrollDown)
                {
                    _fineScroll = Math.Min(maxScroll, _fineScroll + 1);
                }
            }

            DrawText($"FINE SLIDERS ({_fineScroll + 1}-{Math.Min(fineIndices.Count, _fineScroll + FineSliderVisibleRows)} / {fineIndices.Count})",
                InnerX, y + 4f, 0.25f, TextMuted, Alignment.Left, Font.ChaletLondon);

            if (DrawCompactButton("Up", InnerX + InnerW - 78f, y, 36f, 26f, _fineScroll > 0))
            {
                _fineScroll = Math.Max(0, _fineScroll - 1);
            }
            if (DrawCompactButton("Dn", InnerX + InnerW - 38f, y, 36f, 26f, _fineScroll < maxScroll))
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

                if (DrawSliderRow("morph_" + morphIdx.ToString(CultureInfo.InvariantCulture), label, val, -1f, 1f, true,
                    valText, InnerX, y, InnerW - 10f, out float nextVal))
                {
                    morphs[morphIdx] = nextVal;
                    _host.ApplyWorkingAppearance();
                }

                y += 66f;
            }

            DrawScrollbar(InnerX + InnerW - 4f, listTopY, FineSliderVisibleRows * 66f - 6f, _fineScroll, maxScroll);

            if (DrawActionButton("Reset All Face Morphs", InnerX, PanelY + PanelH - 134f, InnerW, 38f, BgControl, BgControlHover, TextPrimary))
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
            DrawRect(x, y, w, h, BgCard);

            float gridSize = 180f;
            float gridX = x + 14f;
            float gridY = y + (h - gridSize) * 0.5f;

            DrawRect(gridX, gridY, gridSize, gridSize, BgInset);
            // Crosshair guides
            DrawRect(gridX + gridSize * 0.5f - 1f, gridY + 4f, 2f, gridSize - 8f, GridGuide);
            DrawRect(gridX + 4f, gridY + gridSize * 0.5f - 1f, gridSize - 8f, 2f, GridGuide);

            // Axis hint labels
            DrawText(zone.YAxisLabel + " +", gridX + gridSize * 0.5f, gridY + 4f, 0.22f, TextMuted, Alignment.Center, Font.ChaletLondon);
            DrawText(zone.YAxisLabel + " -", gridX + gridSize * 0.5f, gridY + gridSize - 22f, 0.22f, TextMuted, Alignment.Center, Font.ChaletLondon);

            float xMorph = morphs[zone.XMorphIndex];
            float yMorph = morphs[zone.YMorphIndex];
            float normX = CreatorStudioMath.MapMorphToNormalized(xMorph);
            float normY = CreatorStudioMath.MapMorphToNormalized(yMorph);

            float dotSize = 14f;
            float dotX = gridX + normX * gridSize - dotSize * 0.5f;
            float dotY = gridY + (1f - normY) * gridSize - dotSize * 0.5f;
            DrawRect(dotX - 2f, dotY - 2f, dotSize + 4f, dotSize + 4f, TextPrimary);
            DrawRect(dotX, dotY, dotSize, dotSize, AccentTeal);

            // Right-side telemetry & zone reset
            float infoX = gridX + gridSize + 16f;
            float infoW = x + w - infoX - 12f;
            DrawText(zone.Label.ToUpperInvariant(), infoX, y + 16f, 0.30f, AccentTeal, Alignment.Left, Font.ChaletLondon);
            DrawText($"X ({zone.XAxisLabel}): {FormatSignedMorph(xMorph)}", infoX, y + 54f, 0.28f, TextPrimary, Alignment.Left, Font.ChaletLondon);
            DrawText($"Y ({zone.YAxisLabel}): {FormatSignedMorph(yMorph)}", infoX, y + 84f, 0.28f, TextPrimary, Alignment.Left, Font.ChaletLondon);

            if (DrawActionButton("Center 0.0", infoX, y + h - 52f, infoW, 34f, BgControl, BgControlHover, TextPrimary))
            {
                morphs[zone.XMorphIndex] = 0f;
                morphs[zone.YMorphIndex] = 0f;
                _host.ApplyWorkingAppearance();
                return;
            }

            if (_leftJustPressed && Hit(gridX - 6f, gridY - 6f, gridSize + 12f, gridSize + 12f))
            {
                _isGridDragging = true;
            }

            if (_isGridDragging && _leftPressed)
            {
                float nextNormX = ClampFloat((_cursor.X - gridX) / gridSize, 0f, 1f);
                float nextNormY = ClampFloat(1f - (_cursor.Y - gridY) / gridSize, 0f, 1f);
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
            DrawRect(InnerX, y, InnerW, 92f, BgCard);
            DrawText($"Hair Color ({app.HairColor})", InnerX + 12f, y + 8f, 0.28f, TextPrimary, Alignment.Left, Font.ChaletLondon);

            int maxTints = Math.Max(1, _host.MaxHairTints);
            int maxOffset = Math.Max(0, maxTints - SwatchesPerRow);
            if (DrawCompactButton("<", InnerX + InnerW - 76f, y + 6f, 32f, 24f, _hairSwatchOffset > 0))
            {
                _hairSwatchOffset = Math.Max(0, _hairSwatchOffset - SwatchesPerRow);
            }
            if (DrawCompactButton(">", InnerX + InnerW - 40f, y + 6f, 32f, 24f, _hairSwatchOffset < maxOffset))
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
                bool hovered = Hit(sx, swatchY, swatchSize, swatchSize);

                if (selected)
                {
                    DrawRect(sx - 2f, swatchY - 2f, swatchSize + 4f, swatchSize + 4f, AccentTeal);
                }
                else if (hovered)
                {
                    DrawRect(sx - 2f, swatchY - 2f, swatchSize + 4f, swatchSize + 4f, TextPrimary);
                }

                Color c = colorIdx < _hairPalette.Length ? _hairPalette[colorIdx] : Color.Gray;
                DrawRect(sx, swatchY, swatchSize, swatchSize, c);

                if (hovered && _leftJustPressed)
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

            int slotPos = ClampInt(_host.SelectedOverlaySlotIndex, 0, OverlayInfos.Length - 1);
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

            if (DrawSliderRow("overlay_opacity", "Overlay Opacity", ov.Opacity, 0f, 1f, false,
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
                DrawRect(InnerX, y, InnerW, 56f, Color.FromArgb(140, 18, 23, 32));
                DrawText("Overlay Tint", InnerX + 14f, y + 16f, 0.30f, TextDisabled, Alignment.Left, Font.ChaletLondon);
                DrawText("Not supported for this layer", InnerX + InnerW - 14f, y + 17f, 0.25f, TextDisabled, Alignment.Right, Font.ChaletLondon);
            }
        }

        private void DrawOutfitTab(float y)
        {
            int maxScroll = Math.Max(0, OutfitSlots.Length - OutfitVisibleRows);

            if (Hit(PanelX, PanelY + 180f, PanelW, PanelH - 270f))
            {
                if (_scrollUp)
                {
                    _outfitScroll = Math.Max(0, _outfitScroll - 1);
                }
                else if (_scrollDown)
                {
                    _outfitScroll = Math.Min(maxScroll, _outfitScroll + 1);
                }
            }

            DrawText($"CLOTHING & PROPS ({_outfitScroll + 1}-{Math.Min(OutfitSlots.Length, _outfitScroll + OutfitVisibleRows)} / {OutfitSlots.Length})",
                InnerX, y + 4f, 0.25f, TextMuted, Alignment.Left, Font.ChaletLondon);

            if (DrawCompactButton("Up", InnerX + InnerW - 78f, y, 36f, 26f, _outfitScroll > 0))
            {
                _outfitScroll = Math.Max(0, _outfitScroll - 1);
            }
            if (DrawCompactButton("Dn", InnerX + InnerW - 38f, y, 36f, 26f, _outfitScroll < maxScroll))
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
                DrawRect(InnerX, y, InnerW - 10f, 124f, BgCard);
                DrawText(slot.Label.ToUpperInvariant(), InnerX + 12f, y + 8f, 0.27f, AccentTeal, Alignment.Left, Font.ChaletLondon);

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

            DrawScrollbar(InnerX + InnerW - 4f, PanelY + 230f, OutfitVisibleRows * 136f - 12f, _outfitScroll, maxScroll);
        }

        private void DrawFooterButtons()
        {
            float y = PanelY + PanelH - 64f;
            float cancelW = 132f;
            float confirmW = InnerW - cancelW - 12f;

            if (DrawActionButton("Cancel", InnerX, y, cancelW, 44f, AccentCancel, AccentCancelHover, TextPrimary))
            {
                _host.CancelCreator();
                return;
            }

            string confirmLabel = _host.IsEditMode ? "Save Changes" : "Save & Spawn";
            if (DrawActionButton(confirmLabel, InnerX + cancelW + 12f, y, confirmW, 44f, AccentConfirm, AccentConfirmHover, Color.FromArgb(255, 10, 20, 18)))
            {
                _host.ConfirmCreator();
            }
        }

        private void DrawCameraBar(float x, float y, float w, float h)
        {
            DrawRect(x, y, w, h, BgPanel);
            DrawRect(x, y, w, 2f, AccentTeal);

            float btnW = 104f;
            float gap = 8f;
            float bx = x + 12f;
            float by = y + 8f;
            float bh = h - 16f;

            bool isFull = _camera.FocusMode == CreatorCameraFocus.FullBody;
            if (DrawPillButton("Full Body", bx, by, btnW, bh, isFull))
            {
                _camera.SetFocusMode(CreatorCameraFocus.FullBody);
            }

            bx += btnW + gap;
            if (DrawPillButton("Face", bx, by, btnW, bh, !isFull))
            {
                _camera.SetFocusMode(CreatorCameraFocus.Face);
            }

            bx += btnW + gap;
            if (DrawActionButton("<< -30°", bx, by, 108f, bh, BgControl, BgControlHover, TextPrimary))
            {
                _camera.RotateYaw(-30f);
            }

            bx += 108f + gap;
            if (DrawActionButton("+30° >>", bx, by, 108f, bh, BgControl, BgControlHover, TextPrimary))
            {
                _camera.RotateYaw(30f);
            }

            DrawText("Drag outside panel to orbit 360°", x + w * 0.5f, y - 28f, 0.26f, Color.FromArgb(215, 226, 232, 240), Alignment.Center, Font.ChaletLondon);
        }

        private bool DrawPillButton(string label, float x, float y, float w, float h, bool active)
        {
            bool hovered = Hit(x, y, w, h);
            Color bg = active
                ? AccentTeal
                : (hovered ? BgControlHover : BgControl);
            Color fg = active ? Color.FromArgb(255, 10, 20, 20) : TextPrimary;

            DrawRect(x, y, w, h, bg);
            DrawText(label, x + w * 0.5f, y + (h - 24f) * 0.5f - 2f, 0.28f, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && _leftJustPressed;
        }

        private bool DrawActionButton(string label, float x, float y, float w, float h, Color normal, Color hover, Color fg)
        {
            bool hovered = Hit(x, y, w, h);
            DrawRect(x, y, w, h, hovered ? hover : normal);
            DrawText(label, x + w * 0.5f, y + (h - 24f) * 0.5f - 2f, 0.29f, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && _leftJustPressed;
        }

        private bool DrawCompactButton(string label, float x, float y, float w, float h, bool enabled)
        {
            bool hovered = enabled && Hit(x, y, w, h);
            Color bg = !enabled ? Color.FromArgb(120, 24, 30, 42) : (hovered ? BgControlHover : BgControl);
            Color fg = !enabled ? TextDisabled : TextPrimary;

            DrawRect(x, y, w, h, bg);
            DrawText(label, x + w * 0.5f, y + (h - 22f) * 0.5f - 2f, 0.27f, fg, Alignment.Center, Font.ChaletLondon);
            return hovered && _leftJustPressed;
        }

        private bool DrawWideStepperCard(string title, string value, float x, float y, float w, out int delta)
        {
            delta = 0;
            bool rowHover = Hit(x, y, w, 82f);
            DrawRect(x, y, w, 82f, rowHover ? BgCardHover : BgCard);
            DrawText(title, x + 14f, y + 10f, 0.25f, TextMuted, Alignment.Left, Font.ChaletLondon);

            float btnW = 34f;
            float btnH = 34f;
            float btnY = y + 36f;
            float leftBtnX = x + 12f;
            float rightBtnX = x + w - 12f - btnW;

            if (DrawCompactButton("<", leftBtnX, btnY, btnW, btnH, true))
            {
                delta = -1;
            }

            DrawText(value, x + w * 0.5f, btnY + 4f, 0.29f, AccentTeal, Alignment.Center, Font.ChaletLondon);

            if (DrawCompactButton(">", rightBtnX, btnY, btnW, btnH, true))
            {
                delta = 1;
            }

            return delta != 0;
        }

        private bool DrawStepperRow(string label, string value, float x, float y, float w, out int delta, Color? swatchColor = null)
        {
            delta = 0;
            bool rowHover = Hit(x, y, w, 58f);
            DrawRect(x, y, w, 58f, rowHover ? BgCardHover : BgCard);
            DrawText(label, x + 12f, y + 17f, 0.31f, TextPrimary, Alignment.Left, Font.ChaletLondon);

            float btnW = 34f;
            float btnH = 34f;
            float btnY = y + 12f;
            float rightBtnX = x + w - 10f - btnW;
            float leftBtnX = rightBtnX - 134f;

            if (swatchColor.HasValue && swatchColor.Value.A > 0)
            {
                DrawRect(leftBtnX - 28f, btnY + 7f, 20f, 20f, swatchColor.Value);
            }

            if (DrawCompactButton("<", leftBtnX, btnY, btnW, btnH, true))
            {
                delta = -1;
            }

            float valCenterX = leftBtnX + btnW + (rightBtnX - (leftBtnX + btnW)) * 0.5f;
            DrawText(value, valCenterX, y + 17f, 0.29f, AccentTeal, Alignment.Center, Font.ChaletLondon);

            if (DrawCompactButton(">", rightBtnX, btnY, btnW, btnH, true))
            {
                delta = 1;
            }

            return delta != 0;
        }

        private bool DrawMiniStepper(string label, string value, float x, float y, float w, out int delta)
        {
            delta = 0;
            DrawRect(x, y, w, 68f, BgHeader);
            DrawText(label, x + 10f, y + 6f, 0.24f, TextMuted, Alignment.Left, Font.ChaletLondon);

            float btnW = 30f;
            float btnH = 30f;
            float by = y + 30f;
            float leftX = x + 8f;
            float rightX = x + w - 8f - btnW;

            if (DrawCompactButton("<", leftX, by, btnW, btnH, true))
            {
                delta = -1;
            }

            DrawText(value, x + w * 0.5f, by + 3f, 0.27f, TextPrimary, Alignment.Center, Font.ChaletLondon);

            if (DrawCompactButton(">", rightX, by, btnW, btnH, true))
            {
                delta = 1;
            }

            return delta != 0;
        }

        private bool DrawSliderRow(
            string sliderId,
            string label,
            float currentValue,
            float min,
            float max,
            bool bipolar,
            string valueText,
            float x,
            float y,
            float w,
            out float newValue)
        {
            newValue = currentValue;
            bool rowHover = Hit(x, y, w, 60f);
            bool active = string.Equals(_activeSliderId, sliderId, StringComparison.Ordinal);

            DrawRect(x, y, w, 60f, (rowHover || active) ? BgCardHover : BgCard);
            DrawText(label, x + 12f, y + 7f, 0.29f, TextPrimary, Alignment.Left, Font.ChaletLondon);
            DrawText(valueText, x + w - 12f, y + 7f, 0.28f, AccentTeal, Alignment.Right, Font.ChaletLondon);

            float trackX = x + 12f;
            float trackW = w - 24f;
            float trackY = y + 39f;
            float trackH = 8f;

            DrawRect(trackX, trackY, trackW, trackH, BgInset);

            float norm = max > min ? ClampFloat((currentValue - min) / (max - min), 0f, 1f) : 0f;
            if (bipolar)
            {
                float midX = trackX + trackW * 0.5f;
                float curX = trackX + trackW * norm;
                float fillX = Math.Min(midX, curX);
                float fillW = Math.Abs(curX - midX);
                if (fillW > 1f)
                {
                    DrawRect(fillX, trackY, fillW, trackH, AccentTeal);
                }
                DrawRect(midX - 1f, trackY - 3f, 2f, trackH + 6f, TextMuted);
            }
            else
            {
                DrawRect(trackX, trackY, trackW * norm, trackH, AccentTeal);
            }

            float thumbX = trackX + trackW * norm - 6f;
            DrawRect(thumbX, trackY - 4f, 12f, trackH + 8f, (active || rowHover) ? TextPrimary : AccentTeal);

            if (_leftJustPressed && Hit(trackX - 6f, trackY - 10f, trackW + 12f, trackH + 20f))
            {
                _activeSliderId = sliderId;
                active = true;
            }

            if (active && _leftPressed)
            {
                float nextNorm = ClampFloat((_cursor.X - trackX) / trackW, 0f, 1f);
                float next = min + nextNorm * (max - min);
                next = (float)Math.Round(next * 20f, MidpointRounding.AwayFromZero) / 20f;
                if (Math.Abs(next - currentValue) >= 0.01f)
                {
                    newValue = next;
                    return true;
                }
            }

            return false;
        }

        private void DrawScrollbar(float x, float y, float h, int scroll, int maxScroll)
        {
            if (maxScroll <= 0)
            {
                return;
            }

            DrawRect(x, y, 4f, h, Color.FromArgb(140, 30, 41, 59));
            float thumbH = Math.Max(36f, h / (maxScroll + 1));
            float thumbY = y + (h - thumbH) * (scroll / (float)maxScroll);
            DrawRect(x, thumbY, 4f, thumbH, AccentTeal);
        }

        private bool Hit(float x, float y, float w, float h)
        {
            return _cursor.X >= x && _cursor.X <= x + w && _cursor.Y >= y && _cursor.Y <= y + h;
        }

        private void DrawRect(float x, float y, float w, float h, Color color)
        {
            if (w <= 0f || h <= 0f)
            {
                return;
            }

            _rect.Position = new PointF(x, y);
            _rect.Size = new SizeF(w, h);
            _rect.Color = color;
            _rect.Draw();
        }

        private void DrawText(string content, float x, float y, float scale, Color color, Alignment alignment, Font font)
        {
            string safe = content ?? string.Empty;
            if (!string.Equals(_text.Text, safe, StringComparison.Ordinal))
            {
                _text.Text = safe;
            }

            _text.Font = font;
            _text.Scale = scale;
            _text.Color = color;
            _text.Alignment = alignment;
            _text.Position = new PointF(x, y);
            _text.Draw();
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

        private static int ClampInt(int value, int min, int max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        private static float ClampFloat(float value, float min, float max)
        {
            return value < min ? min : (value > max ? max : value);
        }
    }
}
