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
    internal sealed partial class CreatorStudioUi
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













    }
}
